using System;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Combat
{
    public enum HitboxZone
    {
        Torso = 0,
        Head = 1,
        Limb = 2
    }

    public enum ShotRejectReason
    {
        None = 0,
        Unauthenticated = 1,
        PlayerEliminated = 2,
        DuplicateShot = 3,
        InvalidSequence = 4,
        InvalidWeaponId = 5,
        TimestampOutOfRange = 6,
        CooldownActive = 7,
        Reloading = 8,
        EmptyMagazine = 9,
        UnreliableTracking = 10,
        InvalidAimPose = 11,
        InvalidDirection = 12,
        FriendlyFireBlocked = 13,
        ObstructedByCover = 14,
        TargetInvulnerable = 15,
        NoTargetHit = 16
    }

    public enum CombatNotificationType
    {
        ShotFired = 0,
        ShotRejected = 1,
        HitConfirmed = 2,
        DamageApplied = 3,
        PlayerEliminated = 4,
        PlayerRespawned = 5,
        ReloadStarted = 6,
        ReloadCompleted = 7
    }

    /// <summary>
    /// Configurable virtual laser-tag weapon definition (authoritative on server).
    /// </summary>
    [Serializable]
    public class WeaponDefinition
    {
        public string WeaponId = "PHOTON_PULSE_MK1";
        public string DisplayName = "PHOTON PULSE MK-I";
        public int BaseDamage = 25;
        public float HeadshotMultiplier = 1.5f;
        public float LimbMultiplier = 0.75f;
        public int MagazineSize = 12;
        public float FireCooldownSeconds = 0.20f;
        public float ReloadDurationSeconds = 1.50f;
        public float MaxRangeMeters = 35.0f;
        public float BeamDurationSeconds = 0.12f;
        public string BeamColorHex = "#0CE0FF";
        public bool AllowAutoFire = false;

        public bool IsValid() =>
            !string.IsNullOrWhiteSpace(WeaponId) &&
            BaseDamage > 0 &&
            MagazineSize > 0 &&
            FireCooldownSeconds >= 0.04f &&
            ReloadDurationSeconds >= 0.2f &&
            MaxRangeMeters >= 1.0f;

        public void ValidateAndClamp()
        {
            if (string.IsNullOrWhiteSpace(WeaponId)) WeaponId = "PHOTON_PULSE_MK1";
            if (string.IsNullOrWhiteSpace(DisplayName)) DisplayName = WeaponId;
            BaseDamage = ClampInt(BaseDamage, 1, 500);
            HeadshotMultiplier = ClampFloat(HeadshotMultiplier, 1.0f, 3.0f);
            LimbMultiplier = ClampFloat(LimbMultiplier, 0.25f, 1.5f);
            MagazineSize = ClampInt(MagazineSize, 1, 200);
            FireCooldownSeconds = ClampFloat(FireCooldownSeconds, 0.04f, 5.0f);
            ReloadDurationSeconds = ClampFloat(ReloadDurationSeconds, 0.2f, 10.0f);
            MaxRangeMeters = ClampFloat(MaxRangeMeters, 1.0f, 200.0f);
            BeamDurationSeconds = ClampFloat(BeamDurationSeconds, 0.04f, 1.0f);
            if (string.IsNullOrWhiteSpace(BeamColorHex)) BeamColorHex = "#0CE0FF";
        }

        public int ComputeAuthoritativeDamage(HitboxZone zone)
        {
            float mult = zone switch
            {
                HitboxZone.Head => HeadshotMultiplier,
                HitboxZone.Limb => LimbMultiplier,
                _ => 1.0f
            };
            return Math.Max(1, (int)Math.Round(BaseDamage * mult));
        }

        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        private static float ClampFloat(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// Simplified player hitbox geometry anchored relative to the player's tracked camera pose
    /// (smartphone AR laser-tag: phone camera is roughly at chest/eye height).
    /// </summary>
    [Serializable]
    public class PlayerHitboxDefinition
    {
        public float HeadOffsetY = 0.22f;
        public float HeadRadius = 0.16f;
        public float TorsoTopOffsetY = 0.05f;
        public float TorsoBottomOffsetY = -0.85f;
        public float TorsoRadius = 0.28f;

        public void ValidateAndClamp()
        {
            HeadRadius = Math.Max(0.05f, Math.Min(0.5f, HeadRadius));
            TorsoRadius = Math.Max(0.10f, Math.Min(0.8f, TorsoRadius));
            if (TorsoBottomOffsetY > TorsoTopOffsetY - 0.1f)
            {
                TorsoBottomOffsetY = TorsoTopOffsetY - 0.1f;
            }
        }
    }

    /// <summary>
    /// Axis-aligned arena obstacle box used for server-side permitted line-of-sight checks.
    /// </summary>
    [Serializable]
    public struct ArenaObstacleBox
    {
        public string ObstacleId;
        public Vec3 Min;
        public Vec3 Max;

        public ArenaObstacleBox(string id, Vec3 min, Vec3 max)
        {
            ObstacleId = id;
            Min = new Vec3(Math.Min(min.X, max.X), Math.Min(min.Y, max.Y), Math.Min(min.Z, max.Z));
            Max = new Vec3(Math.Max(min.X, max.X), Math.Max(min.Y, max.Y), Math.Max(min.Z, max.Z));
        }
    }

    /// <summary>
    /// Authoritative combat, security, lag compensation, shield, and respawn parameters.
    /// </summary>
    [Serializable]
    public class CombatPolicy
    {
        public int DefaultMaxHealth = 100;
        public int DefaultMaxShield = 50;
        public float ShieldRechargeDelaySeconds = 4.0f;
        public float ShieldRechargeRatePerSecond = 15.0f;
        public float RespawnDelaySeconds = 4.0f;
        public float SpawnProtectionSeconds = 1.5f;
        public bool AllowFriendlyFire = false;

        // Server validation & lag compensation
        public float MaxLagCompensationSeconds = 0.35f;
        public float MaxFutureTimestampSkewSeconds = 0.10f;
        public float CooldownJitterTolerance = 0.95f;
        public float MaxAimOriginDeviationMeters = 0.40f;
        public float PoseHistoryDurationSeconds = 1.0f;
        public int MaxPoseHistoryPerPlayer = 64;
        public int DuplicateShotHistorySize = 512;

        public void ValidateAndClamp()
        {
            DefaultMaxHealth = Math.Max(1, DefaultMaxHealth);
            DefaultMaxShield = Math.Max(0, DefaultMaxShield);
            ShieldRechargeDelaySeconds = Math.Max(0.5f, ShieldRechargeDelaySeconds);
            ShieldRechargeRatePerSecond = Math.Max(0f, ShieldRechargeRatePerSecond);
            RespawnDelaySeconds = Math.Max(0.5f, RespawnDelaySeconds);
            SpawnProtectionSeconds = Math.Max(0f, SpawnProtectionSeconds);
            MaxLagCompensationSeconds = Math.Max(0f, Math.Min(1.0f, MaxLagCompensationSeconds));
            MaxFutureTimestampSkewSeconds = Math.Max(0f, Math.Min(0.5f, MaxFutureTimestampSkewSeconds));
            CooldownJitterTolerance = Math.Max(0.8f, Math.Min(1.0f, CooldownJitterTolerance));
            MaxAimOriginDeviationMeters = Math.Max(0.05f, Math.Min(2.0f, MaxAimOriginDeviationMeters));
            PoseHistoryDurationSeconds = Math.Max(0.2f, Math.Min(3.0f, PoseHistoryDurationSeconds));
            MaxPoseHistoryPerPlayer = Math.Max(8, Math.Min(256, MaxPoseHistoryPerPlayer));
            DuplicateShotHistorySize = Math.Max(32, Math.Min(4096, DuplicateShotHistorySize));
        }
    }

    public struct HitDetectionResult
    {
        public bool DidHitPlayer;
        public bool BlockedByObstacle;
        public string TargetPlayerId;
        public string ObstacleId;
        public HitboxZone HitZone;
        public float DistanceMeters;
        public Vec3 HitPointArena;
    }

    public struct DamageApplicationResult
    {
        public bool Applied;
        public int RawDamage;
        public int ShieldDamage;
        public int HealthDamage;
        public int RemainingShield;
        public int RemainingHealth;
        public bool Eliminated;
        public bool BlockedByInvulnerability;
    }

    public struct ShotRequestData
    {
        public string ShotId;
        public string ShooterPlayerId;
        public string WeaponId;
        public double ClientTimestampSeconds;
        public uint SequenceNumber;
        public Vec3 AimOriginArena;
        public Vec3 AimDirectionArena;
    }

    public struct ShotResolutionResult
    {
        public string ShotId;
        public string ShooterPlayerId;
        public string WeaponId;
        public bool Accepted;
        public ShotRejectReason RejectReason;
        public bool DidHit;
        public string HitPlayerId;
        public HitboxZone HitZone;
        public DamageApplicationResult Damage;
        public Vec3 RayStartArena;
        public Vec3 RayEndArena;
        public int ShooterRemainingAmmo;
        public double ServerTimestampSeconds;
    }
}
