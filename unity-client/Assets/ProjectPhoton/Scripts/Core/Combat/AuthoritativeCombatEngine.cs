using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Combat
{
    /// <summary>
    /// Complete server-authoritative virtual laser-tag combat adjudication engine.
    /// Executes the full validation pipeline: auth -> alive -> dedupe -> weapon catalog ->
    /// timestamp -> cooldown -> ammo/reload -> tracking quality -> accepted pose deviation ->
    /// lag-compensated ray intersection -> LOS obstacle check -> server-calculated damage ->
    /// shield-first health update -> elimination & respawn scheduling.
    /// </summary>
    public sealed class AuthoritativeCombatEngine
    {
        private sealed class PlayerCombatRecord
        {
            public string PlayerId;
            public PlayerTeam Team;
            public bool IsAuthenticated;
            public bool IsConnected;
            public string EquippedWeaponId;
            public HealthShieldCore Vitals;
            public ReloadAndAmmoCore Ammo;
            public PoseHistoryBuffer PoseHistory;
            public uint LastAcceptedSequence;
            public double RespawnAtSeconds = -1.0;
        }

        private readonly Dictionary<string, WeaponDefinition> _weapons =
            new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerCombatRecord> _players =
            new Dictionary<string, PlayerCombatRecord>(StringComparer.Ordinal);
        private readonly List<ArenaObstacleBox> _obstacles = new List<ArenaObstacleBox>();
        private readonly HashSet<string> _seenShotIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenShotOrder = new Queue<string>();

        private readonly CombatPolicy _policy;
        private readonly PlayerHitboxDefinition _hitbox;

        public event Action<ShotResolutionResult> ShotResolved;
        public event Action<string, string, double> PlayerEliminated; // (victimId, attackerId, respawnAtSeconds)
        public event Action<string> PlayerRespawned;

        public AuthoritativeCombatEngine(
            CombatPolicy policy = null,
            PlayerHitboxDefinition hitbox = null,
            IEnumerable<WeaponDefinition> weapons = null)
        {
            _policy = policy ?? new CombatPolicy();
            _policy.ValidateAndClamp();

            _hitbox = hitbox ?? new PlayerHitboxDefinition();
            _hitbox.ValidateAndClamp();

            if (weapons != null)
            {
                foreach (WeaponDefinition w in weapons)
                {
                    RegisterWeapon(w);
                }
            }

            if (_weapons.Count == 0)
            {
                RegisterWeapon(new WeaponDefinition());
            }
        }

        public void RegisterWeapon(WeaponDefinition weapon)
        {
            if (weapon == null) return;
            weapon.ValidateAndClamp();
            _weapons[weapon.WeaponId] = weapon;
        }

        public bool TryGetWeapon(string weaponId, out WeaponDefinition weapon)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                weapon = null;
                return false;
            }

            return _weapons.TryGetValue(weaponId, out weapon);
        }

        public void SetObstacles(IEnumerable<ArenaObstacleBox> obstacles)
        {
            _obstacles.Clear();
            if (obstacles != null)
            {
                _obstacles.AddRange(obstacles);
            }
        }

        public void RegisterPlayer(string playerId, PlayerTeam team, string weaponId, bool isAuthenticated = true)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return;
            }

            WeaponDefinition weapon = ResolveWeaponOrDefault(weaponId);
            _players[playerId] = new PlayerCombatRecord
            {
                PlayerId = playerId,
                Team = team,
                IsAuthenticated = isAuthenticated,
                IsConnected = true,
                EquippedWeaponId = weapon.WeaponId,
                Vitals = new HealthShieldCore(_policy.DefaultMaxHealth, _policy.DefaultMaxShield, _policy.ShieldRechargeDelaySeconds, _policy.ShieldRechargeRatePerSecond),
                Ammo = new ReloadAndAmmoCore(weapon),
                PoseHistory = new PoseHistoryBuffer(_policy.PoseHistoryDurationSeconds, _policy.MaxPoseHistoryPerPlayer)
            };
        }

        public void SetPlayerConnected(string playerId, bool connected)
        {
            if (_players.TryGetValue(playerId, out PlayerCombatRecord rec))
            {
                rec.IsConnected = connected;
            }
        }

        public void RecordAcceptedPlayerPose(string playerId, double serverTimeSeconds, RigidPose arenaPose, bool isCalibrated, bool isCombatAllowed)
        {
            if (_players.TryGetValue(playerId, out PlayerCombatRecord rec))
            {
                rec.PoseHistory.RecordPose(serverTimeSeconds, arenaPose, isCalibrated, isCombatAllowed);
            }
        }

        public bool TryStartReload(string playerId, double serverNowSeconds)
        {
            if (!_players.TryGetValue(playerId, out PlayerCombatRecord rec) || !rec.IsAuthenticated || !rec.Vitals.IsAlive)
            {
                return false;
            }

            return rec.Ammo.TryStartReload(serverNowSeconds);
        }

        public bool TryGetPlayerState(string playerId, out int health, out int shield, out int ammo, out bool isAlive, out bool isReloading)
        {
            if (_players.TryGetValue(playerId, out PlayerCombatRecord rec))
            {
                health = rec.Vitals.CurrentHealth;
                shield = rec.Vitals.CurrentShield;
                ammo = rec.Ammo.CurrentAmmo;
                isAlive = rec.Vitals.IsAlive;
                isReloading = rec.Ammo.IsReloading;
                return true;
            }

            health = 0;
            shield = 0;
            ammo = 0;
            isAlive = false;
            isReloading = false;
            return false;
        }

        public void Tick(double serverNowSeconds, float deltaSeconds)
        {
            foreach (PlayerCombatRecord rec in _players.Values)
            {
                rec.Ammo.TickReload(serverNowSeconds);
                rec.Vitals.TickShieldRecharge(serverNowSeconds, deltaSeconds);

                if (!rec.Vitals.IsAlive && rec.RespawnAtSeconds >= 0.0 && serverNowSeconds >= rec.RespawnAtSeconds)
                {
                    rec.RespawnAtSeconds = -1.0;
                    rec.Vitals.ResetForRespawn(serverNowSeconds, _policy.SpawnProtectionSeconds);
                    rec.Ammo.RefillInstant();
                    PlayerRespawned?.Invoke(rec.PlayerId);
                }
            }
        }

        /// <summary>
        /// Processes a shot request using strictly server-authoritative weapon damage and lag-compensated pose history.
        /// Note: Even if an untrusted transport frame appends a client-claimed damage value, this API has no parameter to honor it.
        /// </summary>
        public ShotResolutionResult ProcessShotRequest(ShotRequestData request, double serverNowSeconds)
        {
            // 1. Authenticated player check
            if (string.IsNullOrWhiteSpace(request.ShooterPlayerId) ||
                !_players.TryGetValue(request.ShooterPlayerId, out PlayerCombatRecord shooter) ||
                !shooter.IsAuthenticated ||
                !shooter.IsConnected)
            {
                return Reject(request, ShotRejectReason.Unauthenticated, serverNowSeconds, 0);
            }

            // 2. Alive check
            if (!shooter.Vitals.IsAlive)
            {
                return Reject(request, ShotRejectReason.PlayerEliminated, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 3. Duplicate shot ID & sequence check
            if (string.IsNullOrWhiteSpace(request.ShotId) || !_seenShotIds.Add(request.ShotId))
            {
                return Reject(request, ShotRejectReason.DuplicateShot, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            _seenShotOrder.Enqueue(request.ShotId);
            while (_seenShotOrder.Count > _policy.DuplicateShotHistorySize)
            {
                _seenShotIds.Remove(_seenShotOrder.Dequeue());
            }

            if (request.SequenceNumber != 0 && request.SequenceNumber <= shooter.LastAcceptedSequence)
            {
                return Reject(request, ShotRejectReason.InvalidSequence, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 4. Weapon catalog validation
            if (!_weapons.TryGetValue(request.WeaponId ?? string.Empty, out WeaponDefinition weapon))
            {
                return Reject(request, ShotRejectReason.InvalidWeaponId, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 5. Timestamp validation & lag-compensation window
            double minAllowedTime = serverNowSeconds - _policy.MaxLagCompensationSeconds;
            double maxAllowedTime = serverNowSeconds + _policy.MaxFutureTimestampSkewSeconds;
            if (request.ClientTimestampSeconds < minAllowedTime || request.ClientTimestampSeconds > maxAllowedTime)
            {
                return Reject(request, ShotRejectReason.TimestampOutOfRange, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 6. Cooldown, reload & ammo check (with tick advancement first)
            shooter.Ammo.TickReload(serverNowSeconds);
            ShotRejectReason fireGate = shooter.Ammo.ValidateCanFire(serverNowSeconds, _policy.CooldownJitterTolerance);
            if (fireGate != ShotRejectReason.None)
            {
                return Reject(request, fireGate, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 7. Validate firing ray direction
            if (!HitDetectionCore.TryNormalizeDirection(request.AimDirectionArena, out Vec3 unitDir))
            {
                return Reject(request, ShotRejectReason.InvalidDirection, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // 8. Validate accepted camera pose & tracking quality at clamped rewind time
            double rewindTime = Math.Max(minAllowedTime, Math.Min(serverNowSeconds, request.ClientTimestampSeconds));
            if (!shooter.PoseHistory.TrySampleAt(rewindTime, out PoseHistoryBuffer.Entry shooterPoseEntry))
            {
                return Reject(request, ShotRejectReason.InvalidAimPose, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            if (!shooterPoseEntry.IsCalibrated || !shooterPoseEntry.IsCombatAllowed)
            {
                return Reject(request, ShotRejectReason.UnreliableTracking, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            if (!request.AimOriginArena.IsFinite ||
                Vec3.Distance(request.AimOriginArena, shooterPoseEntry.ArenaPose.Position) > _policy.MaxAimOriginDeviationMeters)
            {
                return Reject(request, ShotRejectReason.InvalidAimPose, serverNowSeconds, shooter.Ammo.CurrentAmmo);
            }

            // Shot is accepted: consume ammo & stamp cooldown/sequence on server!
            shooter.Ammo.ConsumeShot(serverNowSeconds);
            if (request.SequenceNumber > 0)
            {
                shooter.LastAcceptedSequence = request.SequenceNumber;
            }

            // 9. Build lag-compensated target hitbox volumes for all eligible opponents
            var targetVolumes = new List<TargetHitboxVolume>(_players.Count);
            foreach (PlayerCombatRecord candidate in _players.Values)
            {
                if (candidate.PlayerId == shooter.PlayerId || !candidate.IsConnected || !candidate.Vitals.IsAlive)
                {
                    continue;
                }

                if (!_policy.AllowFriendlyFire &&
                    shooter.Team != PlayerTeam.None &&
                    candidate.Team == shooter.Team)
                {
                    continue;
                }

                if (candidate.PoseHistory.TrySampleAt(rewindTime, out PoseHistoryBuffer.Entry targetPoseEntry))
                {
                    targetVolumes.Add(new TargetHitboxVolume
                    {
                        PlayerId = candidate.PlayerId,
                        ArenaPose = targetPoseEntry.ArenaPose
                    });
                }
            }

            // 10. Analytic hit detection + permitted line-of-sight obstacle check
            HitDetectionResult hit = HitDetectionCore.EvaluateShotRay(
                request.AimOriginArena,
                unitDir,
                weapon.MaxRangeMeters,
                _hitbox,
                targetVolumes,
                _obstacles);

            var resolution = new ShotResolutionResult
            {
                ShotId = request.ShotId,
                ShooterPlayerId = shooter.PlayerId,
                WeaponId = weapon.WeaponId,
                Accepted = true,
                RejectReason = hit.BlockedByObstacle ? ShotRejectReason.ObstructedByCover : (hit.DidHitPlayer ? ShotRejectReason.None : ShotRejectReason.NoTargetHit),
                DidHit = hit.DidHitPlayer,
                HitPlayerId = hit.TargetPlayerId ?? string.Empty,
                HitZone = hit.HitZone,
                RayStartArena = request.AimOriginArena,
                RayEndArena = hit.HitPointArena,
                ShooterRemainingAmmo = shooter.Ammo.CurrentAmmo,
                ServerTimestampSeconds = serverNowSeconds
            };

            // 11. Authoritative server-calculated damage & elimination scheduling
            if (hit.DidHitPlayer && _players.TryGetValue(hit.TargetPlayerId, out PlayerCombatRecord victim))
            {
                int serverDamage = weapon.ComputeAuthoritativeDamage(hit.HitZone);
                DamageApplicationResult dmgResult = victim.Vitals.ApplyDamage(serverDamage, serverNowSeconds);
                resolution.Damage = dmgResult;

                if (dmgResult.BlockedByInvulnerability)
                {
                    resolution.RejectReason = ShotRejectReason.TargetInvulnerable;
                }

                if (dmgResult.Eliminated)
                {
                    victim.RespawnAtSeconds = serverNowSeconds + _policy.RespawnDelaySeconds;
                    PlayerEliminated?.Invoke(victim.PlayerId, shooter.PlayerId, victim.RespawnAtSeconds);
                }
            }

            ShotResolved?.Invoke(resolution);
            return resolution;
        }

        private WeaponDefinition ResolveWeaponOrDefault(string weaponId)
        {
            if (!string.IsNullOrWhiteSpace(weaponId) && _weapons.TryGetValue(weaponId, out WeaponDefinition found))
            {
                return found;
            }

            foreach (WeaponDefinition any in _weapons.Values)
            {
                return any;
            }

            var fallback = new WeaponDefinition();
            RegisterWeapon(fallback);
            return fallback;
        }

        private ShotResolutionResult Reject(ShotRequestData req, ShotRejectReason reason, double serverNowSeconds, int remainingAmmo)
        {
            var result = new ShotResolutionResult
            {
                ShotId = req.ShotId ?? string.Empty,
                ShooterPlayerId = req.ShooterPlayerId ?? string.Empty,
                WeaponId = req.WeaponId ?? string.Empty,
                Accepted = false,
                RejectReason = reason,
                DidHit = false,
                ShooterRemainingAmmo = remainingAmmo,
                ServerTimestampSeconds = serverNowSeconds
            };
            ShotResolved?.Invoke(result);
            return result;
        }
    }
}
