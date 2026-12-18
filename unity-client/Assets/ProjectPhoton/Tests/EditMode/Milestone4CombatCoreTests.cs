using NUnit.Framework;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone4CombatCoreTests
    {
        private static AuthoritativeCombatEngine CreateStandardEngine(out WeaponDefinition pulse)
        {
            pulse = new WeaponDefinition
            {
                WeaponId = "PHOTON_PULSE_MK1",
                DisplayName = "PHOTON PULSE MK-I",
                BaseDamage = 30,
                HeadshotMultiplier = 1.5f,
                MagazineSize = 3,
                FireCooldownSeconds = 0.25f,
                ReloadDurationSeconds = 1.0f,
                MaxRangeMeters = 30.0f
            };

            var policy = new CombatPolicy
            {
                DefaultMaxHealth = 100,
                DefaultMaxShield = 40,
                RespawnDelaySeconds = 3.0f,
                SpawnProtectionSeconds = 1.5f,
                ShieldRechargeDelaySeconds = 2.0f,
                ShieldRechargeRatePerSecond = 20.0f,
                AllowFriendlyFire = false,
                MaxLagCompensationSeconds = 0.35f,
                MaxFutureTimestampSkewSeconds = 0.10f,
                MaxAimOriginDeviationMeters = 0.35f
            };

            var engine = new AuthoritativeCombatEngine(policy, new PlayerHitboxDefinition(), new[] { pulse });
            engine.RegisterPlayer("player_a", PlayerTeam.Alpha, pulse.WeaponId, isAuthenticated: true);
            engine.RegisterPlayer("player_b", PlayerTeam.Beta, pulse.WeaponId, isAuthenticated: true);

            // Place Player A at (0, 1.3, 0) facing +Z, Player B at (0, 1.3, 6) facing -Z
            engine.RecordAcceptedPlayerPose("player_a", 10.0, new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity), true, true);
            engine.RecordAcceptedPlayerPose("player_b", 10.0, new RigidPose(new Vec3(0f, 1.3f, 6f), Quat.FromYawDegrees(180f)), true, true);
            return engine;
        }

        [Test]
        public void PlayerA_ShootsPlayerB_ValidHitReducesShieldThenHealth()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);

            // Shot 1: torso hit (30 dmg) -> reduces shield 40->10, health stays 100
            ShotResolutionResult r1 = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "shot_1",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, -0.02f, 1f)
            }, serverNowSeconds: 10.0);

            Assert.IsTrue(r1.Accepted);
            Assert.IsTrue(r1.DidHit);
            Assert.AreEqual("player_b", r1.HitPlayerId);
            Assert.AreEqual(30, r1.Damage.ShieldDamage);
            Assert.AreEqual(0, r1.Damage.HealthDamage);
            Assert.AreEqual(10, r1.Damage.RemainingShield);
            Assert.AreEqual(100, r1.Damage.RemainingHealth);

            // Shot 2 after cooldown: 30 dmg -> remaining shield 10->0, health 100->80
            ShotResolutionResult r2 = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "shot_2",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.30,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, -0.02f, 1f)
            }, serverNowSeconds: 10.30);

            Assert.IsTrue(r2.Accepted);
            Assert.IsTrue(r2.DidHit);
            Assert.AreEqual(10, r2.Damage.ShieldDamage);
            Assert.AreEqual(20, r2.Damage.HealthDamage);
            Assert.AreEqual(0, r2.Damage.RemainingShield);
            Assert.AreEqual(80, r2.Damage.RemainingHealth);
        }

        [Test]
        public void ModifiedClientDamage_CannotAlterServerCalculatedDamage()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out WeaponDefinition pulse);
            // Notice ShotRequestData has NO trusted damage field; server always enforces WeaponDefinition.BaseDamage (30).
            ShotResolutionResult result = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "tamper_check_1",
                ShooterPlayerId = "player_a",
                WeaponId = pulse.WeaponId,
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, serverNowSeconds: 10.0);

            Assert.IsTrue(result.Accepted);
            Assert.IsTrue(result.DidHit);
            Assert.AreEqual(pulse.BaseDamage, result.Damage.RawDamage);
            Assert.AreEqual(100, result.Damage.RemainingHealth);
        }

        [Test]
        public void DuplicateShot_AndInvalidWeapon_AndCooldown_AreRejected()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);

            var validShot = new ShotRequestData
            {
                ShotId = "dup_id",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            };

            Assert.IsTrue(engine.ProcessShotRequest(validShot, 10.0).Accepted);

            // Duplicate ShotId rejected
            ShotResolutionResult dup = engine.ProcessShotRequest(validShot, 10.30);
            Assert.IsFalse(dup.Accepted);
            Assert.AreEqual(ShotRejectReason.DuplicateShot, dup.RejectReason);

            // Invalid weapon ID rejected
            ShotResolutionResult badWeapon = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "bad_wep",
                ShooterPlayerId = "player_a",
                WeaponId = "FAKE_ONE_SHOT_GUN",
                ClientTimestampSeconds = 10.30,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.30);
            Assert.IsFalse(badWeapon.Accepted);
            Assert.AreEqual(ShotRejectReason.InvalidWeaponId, badWeapon.RejectReason);

            // Impossible firing frequency rejected by cooldown (0.05s < 0.25s * 0.95)
            ShotResolutionResult tooFast = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "too_fast",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.05,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.05);
            Assert.IsFalse(tooFast.Accepted);
            Assert.AreEqual(ShotRejectReason.CooldownActive, tooFast.RejectReason);
        }

        [Test]
        public void EmptyMagazine_PreventsFiring_AndReloadRestoresAmmo()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);

            // Fire all 3 rounds in magazine
            for (uint i = 1; i <= 3; i++)
            {
                double t = 10.0 + (i - 1) * 0.30;
                ShotResolutionResult res = engine.ProcessShotRequest(new ShotRequestData
                {
                    ShotId = $"mag_{i}",
                    ShooterPlayerId = "player_a",
                    WeaponId = "PHOTON_PULSE_MK1",
                    ClientTimestampSeconds = t,
                    SequenceNumber = i,
                    AimOriginArena = new Vec3(0f, 1.3f, 0f),
                    AimDirectionArena = new Vec3(1f, 0f, 0f) // miss
                }, t);
                Assert.IsTrue(res.Accepted);
            }

            // 4th shot blocked by empty magazine
            ShotResolutionResult empty = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "mag_4",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 11.0,
                SequenceNumber = 4,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(1f, 0f, 0f)
            }, 11.0);
            Assert.IsFalse(empty.Accepted);
            Assert.AreEqual(ShotRejectReason.EmptyMagazine, empty.RejectReason);

            // Start reload -> blocked while reloading -> completes after 1.0s
            Assert.IsTrue(engine.TryStartReload("player_a", 11.0));
            ShotResolutionResult reloading = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "mag_5",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 11.5,
                SequenceNumber = 5,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(1f, 0f, 0f)
            }, 11.5);
            Assert.IsFalse(reloading.Accepted);
            Assert.AreEqual(ShotRejectReason.Reloading, reloading.RejectReason);

            engine.Tick(12.1, 0.1f);
            Assert.IsTrue(engine.TryGetPlayerState("player_a", out _, out _, out int ammo, out _, out bool isReloading));
            Assert.IsFalse(isReloading);
            Assert.AreEqual(3, ammo);
        }

        [Test]
        public void EliminationAndRespawn_RestoresVitalsAmmo_AndGrantsSpawnProtection()
        {
            var sniper = new WeaponDefinition
            {
                WeaponId = "SNIPER",
                BaseDamage = 150,
                MagazineSize = 4,
                FireCooldownSeconds = 0.2f,
                ReloadDurationSeconds = 1.0f,
                MaxRangeMeters = 40f
            };
            var policy = new CombatPolicy { DefaultMaxHealth = 100, DefaultMaxShield = 40, RespawnDelaySeconds = 2.0f, SpawnProtectionSeconds = 1.5f };
            var engine = new AuthoritativeCombatEngine(policy, new PlayerHitboxDefinition(), new[] { sniper });

            engine.RegisterPlayer("a", PlayerTeam.Alpha, sniper.WeaponId);
            engine.RegisterPlayer("b", PlayerTeam.Beta, sniper.WeaponId);
            engine.RecordAcceptedPlayerPose("a", 1.0, new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity), true, true);
            engine.RecordAcceptedPlayerPose("b", 1.0, new RigidPose(new Vec3(0f, 1.3f, 5f), Quat.Identity), true, true);

            bool eliminatedFired = false;
            bool respawnedFired = false;
            engine.PlayerEliminated += (victim, attacker, _) => eliminatedFired = victim == "b" && attacker == "a";
            engine.PlayerRespawned += player => respawnedFired = player == "b";

            ShotResolutionResult kill = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "kill_1",
                ShooterPlayerId = "a",
                WeaponId = "SNIPER",
                ClientTimestampSeconds = 1.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 1.0);

            Assert.IsTrue(kill.Damage.Eliminated);
            Assert.IsTrue(eliminatedFired);

            // Advance past respawn delay
            engine.Tick(3.2, 0.1f);
            Assert.IsTrue(respawnedFired);
            Assert.IsTrue(engine.TryGetPlayerState("b", out int hp, out int sh, out int ammo, out bool alive, out _));
            Assert.IsTrue(alive);
            Assert.AreEqual(100, hp);
            Assert.AreEqual(40, sh);
            Assert.AreEqual(4, ammo);

            // Expired timestamp (1.0 vs serverNow 2.0 exceeds 0.35s lag comp window) rejected cleanly
            ShotResolutionResult expiredTimestamp = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "prot_1",
                ShooterPlayerId = "a",
                WeaponId = "SNIPER",
                ClientTimestampSeconds = 1.0,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 2.0);
            Assert.IsFalse(expiredTimestamp.Accepted);
            Assert.AreEqual(ShotRejectReason.TimestampOutOfRange, expiredTimestamp.RejectReason);

            engine.RecordAcceptedPlayerPose("a", 3.5, new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity), true, true);
            engine.RecordAcceptedPlayerPose("b", 3.5, new RigidPose(new Vec3(0f, 1.3f, 5f), Quat.Identity), true, true);
            ShotResolutionResult shieldedBySpawn = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "prot_2",
                ShooterPlayerId = "a",
                WeaponId = "SNIPER",
                ClientTimestampSeconds = 3.5,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 3.5);
            Assert.IsTrue(shieldedBySpawn.Damage.BlockedByInvulnerability);
            Assert.AreEqual(ShotRejectReason.TargetInvulnerable, shieldedBySpawn.RejectReason);
        }

        [Test]
        public void LineOfSightObstacle_AndUnreliableTracking_AndOriginCheat_AreBlocked()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);

            // Wall placed between Player A (z=0) and Player B (z=6)
            engine.SetObstacles(new[] { new ArenaObstacleBox("wall_center", new Vec3(-2f, 0f, 2.8f), new Vec3(2f, 3f, 3.2f)) });

            ShotResolutionResult blocked = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "los_1",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.0);
            Assert.IsTrue(blocked.Accepted);
            Assert.IsFalse(blocked.DidHit);
            Assert.AreEqual(ShotRejectReason.ObstructedByCover, blocked.RejectReason);

            // Teleported aim origin cheat (trying to fire from z=5.8 next to Player B)
            engine.SetObstacles(null);
            ShotResolutionResult teleportCheat = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "cheat_origin",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.3,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 5.8f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.3);
            Assert.IsFalse(teleportCheat.Accepted);
            Assert.AreEqual(ShotRejectReason.InvalidAimPose, teleportCheat.RejectReason);

            // Unreliable tracking blocks shooting
            engine.RecordAcceptedPlayerPose("player_a", 10.6, new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity), isCalibrated: true, isCombatAllowed: false);
            ShotResolutionResult badTrack = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "bad_track",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.6,
                SequenceNumber = 3,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.6);
            Assert.IsFalse(badTrack.Accepted);
            Assert.AreEqual(ShotRejectReason.UnreliableTracking, badTrack.RejectReason);
        }

        [Test]
        public void LagCompensation_RewindsTargetPose_AndRejectsExpiredTimestamps()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);

            // Player B was at x=0 at t=10.0, then walked right to x=3 at t=10.2
            engine.RecordAcceptedPlayerPose("player_b", 10.2, new RigidPose(new Vec3(3f, 1.3f, 6f), Quat.Identity), true, true);
            engine.RecordAcceptedPlayerPose("player_a", 10.2, new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity), true, true);

            // Shot stamped at t=10.0 (within 0.35s lag comp window) aiming at x=0 hits Player B's rewound pose!
            ShotResolutionResult rewound = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "lag_1",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, serverNowSeconds: 10.2);
            Assert.IsTrue(rewound.Accepted);
            Assert.IsTrue(rewound.DidHit);

            // Expired timestamp (t=9.0 vs now=10.2) rejected
            ShotResolutionResult expired = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "lag_old",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 9.0,
                SequenceNumber = 2,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, serverNowSeconds: 10.2);
            Assert.IsFalse(expired.Accepted);
            Assert.AreEqual(ShotRejectReason.TimestampOutOfRange, expired.RejectReason);
        }

        [Test]
        public void FriendlyFireDisabled_BlocksTeammateDamage_AndShieldRecharges()
        {
            AuthoritativeCombatEngine engine = CreateStandardEngine(out _);
            engine.RegisterPlayer("player_c", PlayerTeam.Alpha, "PHOTON_PULSE_MK1");
            engine.RecordAcceptedPlayerPose("player_c", 10.0, new RigidPose(new Vec3(0f, 1.3f, 4f), Quat.Identity), true, true);

            // Teammate player_c stands right in front of player_b; shot passes through teammate and hits enemy player_b
            ShotResolutionResult res = engine.ProcessShotRequest(new ShotRequestData
            {
                ShotId = "ff_1",
                ShooterPlayerId = "player_a",
                WeaponId = "PHOTON_PULSE_MK1",
                ClientTimestampSeconds = 10.0,
                SequenceNumber = 1,
                AimOriginArena = new Vec3(0f, 1.3f, 0f),
                AimDirectionArena = new Vec3(0f, 0f, 1f)
            }, 10.0);

            Assert.IsTrue(res.DidHit);
            Assert.AreEqual("player_b", res.HitPlayerId);

            // Verify shield recharge after delay (2.0s delay, 20/sec)
            engine.Tick(12.5, 0.5f);
            Assert.IsTrue(engine.TryGetPlayerState("player_b", out _, out int shieldAfterDelay, out _, out _, out _));
            Assert.AreEqual(20, shieldAfterDelay); // 10 + 10
        }
    }
}
