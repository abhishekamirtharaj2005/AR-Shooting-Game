using System;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Security
{
    public enum SecurityEventSeverity
    {
        Info = 0,
        Warning = 1,
        High = 2,
        Critical = 3
    }

    public enum SecurityEventType
    {
        ForgedDamageAttempt = 0,
        InvalidFireRate = 1,
        DuplicateShotEvent = 2,
        InvalidShotSequence = 3,
        InvalidWeaponId = 4,
        OutOfAmmoAttempt = 5,
        ReplayAttackDetected = 6,
        UnauthorizedJoinAttempt = 7,
        RateLimitExceeded = 8,
        ImpossiblePoseJump = 9,
        InconsistentMovementPattern = 10,
        PoseTimestampInvalid = 11,
        TrackingConfidenceFailure = 12,
        ArenaBoundaryViolation = 13,
        DisconnectAbuseDetected = 14,
        MatchMembershipDenied = 15,
        EmergencyStopActivated = 16,
        ManualPauseActivated = 17,
        LookUpSafetyWarning = 18
    }

    /// <summary>
    /// Recommended server response. Notice there is intentionally NO automatic permanent ban action:
    /// tracking/AR anomalies escalate to FlagForAdminReview for human review.
    /// </summary>
    public enum SecurityAction
    {
        LogOnly = 0,
        RejectRequest = 1,
        PauseCombat = 2,
        TempThrottle = 3,
        FlagForAdminReview = 4
    }

    [Flags]
    public enum SafetyPauseReason
    {
        None = 0,
        TrackingUnreliable = 1 << 0,
        OutOfBounds = 1 << 1,
        LookUpWarning = 1 << 2,
        PlayerEmergencyStop = 1 << 3,
        PlayerPaused = 1 << 4
    }

    /// <summary>
    /// Axis-aligned approved physical arena boundary in shared arena coordinates (meters).
    /// </summary>
    [Serializable]
    public struct ArenaBoundaryBox
    {
        public float MinX;
        public float MaxX;
        public float MinZ;
        public float MaxZ;
        public float MinY;
        public float MaxY;
        public float WarningMarginMeters;
        public bool EnforceHeightBounds;

        public static ArenaBoundaryBox CreateDefault(float widthMeters = 10f, float lengthMeters = 10f)
        {
            float hx = Math.Max(1f, widthMeters * 0.5f);
            float hz = Math.Max(1f, lengthMeters * 0.5f);
            return new ArenaBoundaryBox
            {
                MinX = -hx,
                MaxX = hx,
                MinZ = -hz,
                MaxZ = hz,
                MinY = 0.0f,
                MaxY = 3.0f,
                WarningMarginMeters = 0.75f,
                EnforceHeightBounds = false
            };
        }

        public void ValidateAndClamp()
        {
            if (MinX > MaxX) { float t = MinX; MinX = MaxX; MaxX = t; }
            if (MinZ > MaxZ) { float t = MinZ; MinZ = MaxZ; MaxZ = t; }
            if (MinY > MaxY) { float t = MinY; MinY = MaxY; MaxY = t; }
            WarningMarginMeters = Math.Max(0.1f, Math.Min(3.0f, WarningMarginMeters));
        }

        public bool Contains(Vec3 pos)
        {
            if (!pos.IsFinite) return false;
            bool insideXZ = pos.X >= MinX && pos.X <= MaxX && pos.Z >= MinZ && pos.Z <= MaxZ;
            if (!EnforceHeightBounds) return insideXZ;
            return insideXZ && pos.Y >= MinY && pos.Y <= MaxY;
        }

        public bool IsInWarningZone(Vec3 pos)
        {
            if (!Contains(pos)) return false;
            float m = WarningMarginMeters;
            return pos.X < MinX + m || pos.X > MaxX - m || pos.Z < MinZ + m || pos.Z > MaxZ - m;
        }

        public float DistanceOutsideMeters(Vec3 pos)
        {
            if (!pos.IsFinite) return float.PositiveInfinity;
            float dx = pos.X < MinX ? MinX - pos.X : (pos.X > MaxX ? pos.X - MaxX : 0f);
            float dz = pos.Z < MinZ ? MinZ - pos.Z : (pos.Z > MaxZ ? pos.Z - MaxZ : 0f);
            float dy = 0f;
            if (EnforceHeightBounds)
            {
                dy = pos.Y < MinY ? MinY - pos.Y : (pos.Y > MaxY ? pos.Y - MaxY : 0f);
            }
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    /// <summary>
    /// Configurable security, anti-cheat, tracking anomaly, disconnect abuse, and arena safety policy.
    /// </summary>
    [Serializable]
    public class SecurityPolicyConfig
    {
        // Confidence-aware tracking anomaly thresholds
        public float MinConfidenceForAnomalyScoring = 0.65f;
        public float PostRecoveryGraceSeconds = 1.5f;
        public float MaxHumanSpeedMetersPerSec = 9.0f;
        public float MaxInstantTeleportMeters = 2.5f;
        public float MaxAngularSpeedDegPerSec = 720.0f;
        public int MaxDirectionReversalsPerWindow = 5;
        public float ReversalWindowSeconds = 2.0f;
        public float MinSpeedForReversalCheck = 1.8f;

        // Suspicion decay & review escalation (NO auto-ban on single sample)
        public float AnomalyScorePerHighSample = 1.0f;
        public float AnomalyScoreDecayPerSecond = 0.08f;
        public float WarningAnomalyScoreThreshold = 2.0f;
        public float AdminReviewAnomalyScoreThreshold = 5.0f;

        // Pose timestamp bounds
        public float MaxPosePastLagSeconds = 0.60f;
        public float MaxPoseFutureSkewSeconds = 0.15f;
        public float MinPoseDeltaSeconds = 0.005f;

        // Replay & rate limiting
        public double ReplayNonceTtlSeconds = 30.0;
        public int MaxTrackedNonces = 2048;
        public int MaxShotRequestsPerSecond = 10;
        public int MaxPoseUpdatesPerSecond = 30;
        public int MaxControlRequestsPerSecond = 12;

        // Disconnect abuse protection
        public int MaxDisconnectsBeforeFlag = 3;
        public double DisconnectWindowSeconds = 60.0;
        public double DisconnectRejoinCooldownSeconds = 10.0;

        // Audit & safety
        public int MaxAuditLogEntries = 1024;
        public bool PauseCombatOnBoundaryViolation = true;
        public bool PauseCombatOnUnreliableTracking = true;
        public float BoundaryViolationGraceSeconds = 0.25f;
        public bool RequireLookUpSafetyAcknowledgement = true;

        public void ValidateAndClamp()
        {
            MinConfidenceForAnomalyScoring = Clamp(MinConfidenceForAnomalyScoring, 0.1f, 0.99f);
            PostRecoveryGraceSeconds = Clamp(PostRecoveryGraceSeconds, 0f, 10f);
            MaxHumanSpeedMetersPerSec = Clamp(MaxHumanSpeedMetersPerSec, 2f, 25f);
            MaxInstantTeleportMeters = Clamp(MaxInstantTeleportMeters, 0.5f, 15f);
            MaxAngularSpeedDegPerSec = Clamp(MaxAngularSpeedDegPerSec, 180f, 2000f);
            MaxDirectionReversalsPerWindow = Math.Max(2, Math.Min(30, MaxDirectionReversalsPerWindow));
            ReversalWindowSeconds = Clamp(ReversalWindowSeconds, 0.5f, 10f);
            MinSpeedForReversalCheck = Clamp(MinSpeedForReversalCheck, 0.5f, 10f);
            AnomalyScorePerHighSample = Clamp(AnomalyScorePerHighSample, 0.25f, 5f);
            AnomalyScoreDecayPerSecond = Clamp(AnomalyScoreDecayPerSecond, 0.01f, 1f);
            WarningAnomalyScoreThreshold = Clamp(WarningAnomalyScoreThreshold, 1.5f, 20f);
            AdminReviewAnomalyScoreThreshold = Math.Max(WarningAnomalyScoreThreshold + 1f, Clamp(AdminReviewAnomalyScoreThreshold, 2.5f, 50f));
            MaxPosePastLagSeconds = Clamp(MaxPosePastLagSeconds, 0.1f, 3f);
            MaxPoseFutureSkewSeconds = Clamp(MaxPoseFutureSkewSeconds, 0.02f, 1f);
            MinPoseDeltaSeconds = Clamp(MinPoseDeltaSeconds, 0.001f, 0.2f);
            ReplayNonceTtlSeconds = Math.Max(5.0, Math.Min(300.0, ReplayNonceTtlSeconds));
            MaxTrackedNonces = Math.Max(128, Math.Min(32768, MaxTrackedNonces));
            MaxShotRequestsPerSecond = Math.Max(1, Math.Min(60, MaxShotRequestsPerSecond));
            MaxPoseUpdatesPerSecond = Math.Max(5, Math.Min(120, MaxPoseUpdatesPerSecond));
            MaxControlRequestsPerSecond = Math.Max(1, Math.Min(60, MaxControlRequestsPerSecond));
            MaxDisconnectsBeforeFlag = Math.Max(2, Math.Min(20, MaxDisconnectsBeforeFlag));
            DisconnectWindowSeconds = Math.Max(10.0, Math.Min(600.0, DisconnectWindowSeconds));
            DisconnectRejoinCooldownSeconds = Math.Max(0.0, Math.Min(120.0, DisconnectRejoinCooldownSeconds));
            MaxAuditLogEntries = Math.Max(64, Math.Min(16384, MaxAuditLogEntries));
            BoundaryViolationGraceSeconds = Clamp(BoundaryViolationGraceSeconds, 0f, 5f);
        }

        private static float Clamp(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// Wire envelope representing an untrusted shot submission received from a client.
    /// Includes optional replay nonce and client-claimed damage solely so the server can detect
    /// and log tampering attempts — ClaimedClientDamage is NEVER forwarded to damage calculation.
    /// </summary>
    public struct UntrustedShotEnvelope
    {
        public string MatchId;
        public string ReplayNonce;
        public ShotRequestData ShotRequest;
        public bool HasClientClaimedDamage;
        public int ClaimedClientDamage;
    }

    public struct SecurityAuditRecord
    {
        public string EventId;
        public string MatchId;
        public string PlayerId;
        public SecurityEventType EventType;
        public SecurityEventSeverity Severity;
        public float TrackingConfidence;
        public SecurityAction RecommendedAction;
        public string Description;
        public double TimestampSeconds;
    }

    public struct MovementCheckResult
    {
        public bool IsPlausible;
        public bool SkippedLowConfidence;
        public bool FlaggedForAdminReview;
        public float MeasuredSpeedMetersPerSec;
        public float MeasuredDistanceJumpMeters;
        public float CurrentAnomalyScore;
        public SecurityEventType? DetectedEventType;
        public SecurityAction RecommendedAction;
        public string Reason;
    }

    public struct SafetyEvaluationResult
    {
        public bool IsCombatPaused;
        public bool IsInBoundaryWarningZone;
        public bool IsOutOfBounds;
        public bool LookUpWarningActive;
        public float DistanceOutsideMeters;
        public SafetyPauseReason ActiveReasons;
        public string StatusMessage;
    }
}
