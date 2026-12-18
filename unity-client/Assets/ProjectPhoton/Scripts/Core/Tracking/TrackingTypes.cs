using System;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Platform-independent 3D vector for validated spatial math and shared arena coordinates.
    /// </summary>
    [Serializable]
    public struct Vec3 : IEquatable<Vec3>
    {
        public float X;
        public float Y;
        public float Z;

        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);
        public static readonly Vec3 Up = new Vec3(0f, 1f, 0f);
        public static readonly Vec3 Forward = new Vec3(0f, 0f, 1f);

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsFinite => IsFiniteFloat(X) && IsFiniteFloat(Y) && IsFiniteFloat(Z);

        public float SqrMagnitude => X * X + Y * Y + Z * Z;
        public float Magnitude => (float)Math.Sqrt(SqrMagnitude);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 v) => new Vec3(-v.X, -v.Y, -v.Z);
        public static Vec3 operator *(Vec3 v, float s) => new Vec3(v.X * s, v.Y * s, v.Z * s);
        public static Vec3 operator *(float s, Vec3 v) => new Vec3(v.X * s, v.Y * s, v.Z * s);

        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static float Distance(Vec3 a, Vec3 b) => (a - b).Magnitude;

        public static Vec3 Lerp(Vec3 a, Vec3 b, float t)
        {
            float c = Clamp01(t);
            return new Vec3(
                a.X + (b.X - a.X) * c,
                a.Y + (b.Y - a.Y) * c,
                a.Z + (b.Z - a.Z) * c);
        }

        public bool Equals(Vec3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Vec3 other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + X.GetHashCode();
                hash = hash * 31 + Y.GetHashCode();
                hash = hash * 31 + Z.GetHashCode();
                return hash;
            }
        }
        public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3})";

        internal static bool IsFiniteFloat(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        internal static float Clamp01(float v) => float.IsNaN(v) || v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>
    /// Platform-independent quaternion supporting validated rigid rotations, yaw extraction, and SLERP.
    /// Uses Unity's left-handed Y-up convention (X right, Y up, Z forward).
    /// </summary>
    [Serializable]
    public struct Quat : IEquatable<Quat>
    {
        public float X;
        public float Y;
        public float Z;
        public float W;

        public static readonly Quat Identity = new Quat(0f, 0f, 0f, 1f);

        public Quat(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public bool IsFinite =>
            Vec3.IsFiniteFloat(X) && Vec3.IsFiniteFloat(Y) &&
            Vec3.IsFiniteFloat(Z) && Vec3.IsFiniteFloat(W);

        public float SqrMagnitude => X * X + Y * Y + Z * Z + W * W;
        public float Magnitude => (float)Math.Sqrt(SqrMagnitude);

        public bool IsValidRotation(float tolerance = 0.05f)
        {
            if (!IsFinite) return false;
            float mag = Magnitude;
            return mag > 0.0001f && Math.Abs(mag - 1f) <= tolerance;
        }

        public Quat Normalized()
        {
            float mag = Magnitude;
            if (!IsFinite || mag < 1e-6f)
            {
                return Identity;
            }

            float inv = 1f / mag;
            return new Quat(X * inv, Y * inv, Z * inv, W * inv);
        }

        public Quat Conjugate() => new Quat(-X, -Y, -Z, W);

        public Quat Inverse()
        {
            float sqr = SqrMagnitude;
            if (!IsFinite || sqr < 1e-8f)
            {
                return Identity;
            }

            float inv = 1f / sqr;
            return new Quat(-X * inv, -Y * inv, -Z * inv, W * inv);
        }

        public static Quat operator *(Quat a, Quat b)
        {
            return new Quat(
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        }

        public static Vec3 operator *(Quat q, Vec3 v)
        {
            Quat n = q.Normalized();
            float tx = 2f * (n.Y * v.Z - n.Z * v.Y);
            float ty = 2f * (n.Z * v.X - n.X * v.Z);
            float tz = 2f * (n.X * v.Y - n.Y * v.X);

            return new Vec3(
                v.X + n.W * tx + (n.Y * tz - n.Z * ty),
                v.Y + n.W * ty + (n.Z * tx - n.X * tz),
                v.Z + n.W * tz + (n.X * ty - n.Y * tx));
        }

        public static float Dot(Quat a, Quat b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;

        public static Quat FromYawDegrees(float yawDegrees)
        {
            double halfRad = yawDegrees * (Math.PI / 180.0) * 0.5;
            return new Quat(0f, (float)Math.Sin(halfRad), 0f, (float)Math.Cos(halfRad));
        }

        public static Quat FromAxisAngle(Vec3 axis, float angleRadians)
        {
            float mag = axis.Magnitude;
            if (!axis.IsFinite || mag < 1e-6f || !Vec3.IsFiniteFloat(angleRadians))
            {
                return Identity;
            }

            float half = angleRadians * 0.5f;
            float s = (float)Math.Sin(half) / mag;
            return new Quat(axis.X * s, axis.Y * s, axis.Z * s, (float)Math.Cos(half)).Normalized();
        }

        /// <summary>
        /// Projects the quaternion's forward vector onto the horizontal XZ plane to extract a gravity-aligned yaw rotation.
        /// Falls back to Identity if forward is nearly vertical (gimbal singularity).
        /// </summary>
        public Quat ToYawOnly()
        {
            Vec3 fwd = this * Vec3.Forward;
            float horizMag = (float)Math.Sqrt(fwd.X * fwd.X + fwd.Z * fwd.Z);
            if (horizMag < 1e-4f)
            {
                // Fallback to right vector when looking straight up or down.
                Vec3 right = this * new Vec3(1f, 0f, 0f);
                float rightHoriz = (float)Math.Sqrt(right.X * right.X + right.Z * right.Z);
                if (rightHoriz < 1e-4f)
                {
                    return Identity;
                }

                float rightYawDeg = (float)(Math.Atan2(-right.Z, right.X) * (180.0 / Math.PI));
                return FromYawDegrees(rightYawDeg);
            }

            float yawDeg = (float)(Math.Atan2(fwd.X, fwd.Z) * (180.0 / Math.PI));
            return FromYawDegrees(yawDeg);
        }

        public float GetYawDegrees()
        {
            Vec3 fwd = ToYawOnly() * Vec3.Forward;
            return (float)(Math.Atan2(fwd.X, fwd.Z) * (180.0 / Math.PI));
        }

        public static float AngleDegrees(Quat a, Quat b)
        {
            Quat na = a.Normalized();
            Quat nb = b.Normalized();
            float dot = Math.Abs(Dot(na, nb));
            if (dot > 1f) dot = 1f;
            return (float)(2.0 * Math.Acos(dot) * (180.0 / Math.PI));
        }

        public static Quat Slerp(Quat a, Quat b, float t)
        {
            float c = Vec3.Clamp01(t);
            Quat na = a.Normalized();
            Quat nb = b.Normalized();

            float dot = Dot(na, nb);
            if (dot < 0f)
            {
                nb = new Quat(-nb.X, -nb.Y, -nb.Z, -nb.W);
                dot = -dot;
            }

            if (dot > 0.9995f)
            {
                return new Quat(
                    na.X + (nb.X - na.X) * c,
                    na.Y + (nb.Y - na.Y) * c,
                    na.Z + (nb.Z - na.Z) * c,
                    na.W + (nb.W - na.W) * c).Normalized();
            }

            double theta0 = Math.Acos(dot);
            double theta = theta0 * c;
            double sinTheta = Math.Sin(theta);
            double sinTheta0 = Math.Sin(theta0);

            float s0 = (float)(Math.Cos(theta) - dot * sinTheta / sinTheta0);
            float s1 = (float)(sinTheta / sinTheta0);

            return new Quat(
                na.X * s0 + nb.X * s1,
                na.Y * s0 + nb.Y * s1,
                na.Z * s0 + nb.Z * s1,
                na.W * s0 + nb.W * s1).Normalized();
        }

        public bool Equals(Quat other) =>
            X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z) && W.Equals(other.W);

        public override bool Equals(object obj) => obj is Quat other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + X.GetHashCode();
                hash = hash * 31 + Y.GetHashCode();
                hash = hash * 31 + Z.GetHashCode();
                hash = hash * 31 + W.GetHashCode();
                return hash;
            }
        }
        public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3}, {W:F3})";
    }

    /// <summary>
    /// Validated 6-DoF rigid transform (SE(3): translation + unit quaternion rotation, uniform scale = 1).
    /// </summary>
    [Serializable]
    public struct RigidPose
    {
        public Vec3 Position;
        public Quat Rotation;

        public static readonly RigidPose Identity = new RigidPose(Vec3.Zero, Quat.Identity);

        public RigidPose(Vec3 position, Quat rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        public bool IsValid(float quatTolerance = 0.05f) =>
            Position.IsFinite && Rotation.IsValidRotation(quatTolerance);

        public RigidPose Normalized() => new RigidPose(Position, Rotation.Normalized());

        /// <summary>
        /// Composes two rigid transforms: returns T_parent_from_child * T_child_from_target.
        /// </summary>
        public static RigidPose Compose(RigidPose outer, RigidPose inner)
        {
            Quat nOuter = outer.Rotation.Normalized();
            Quat nInner = inner.Rotation.Normalized();
            return new RigidPose(
                outer.Position + nOuter * inner.Position,
                (nOuter * nInner).Normalized());
        }

        public RigidPose Inverse()
        {
            Quat invRot = Rotation.Normalized().Conjugate();
            return new RigidPose(invRot * (-Position), invRot);
        }

        public Vec3 TransformPoint(Vec3 point) => Position + Rotation.Normalized() * point;

        public Vec3 TransformDirection(Vec3 direction) => Rotation.Normalized() * direction;

        public static RigidPose LerpSlerp(RigidPose a, RigidPose b, float posT, float rotT)
        {
            return new RigidPose(
                Vec3.Lerp(a.Position, b.Position, posT),
                Quat.Slerp(a.Rotation, b.Rotation, rotT));
        }

        public override string ToString() => $"Pos{Position} Yaw={Rotation.GetYawDegrees():F1}°";
    }

    public enum TrackingHealthState
    {
        Uninitialized = 0,
        AwaitingCalibration = 1,
        Tracking = 2,
        Limited = 3,
        LowLight = 4,
        Relocalizing = 5,
        Degraded = 6,
        Lost = 7
    }

    [Flags]
    public enum TrackingDegradationFlags
    {
        None = 0,
        Uncalibrated = 1 << 0,
        InsufficientFeatures = 1 << 1,
        ExcessiveMotion = 1 << 2,
        LowLight = 1 << 3,
        MarkerOccluded = 1 << 4,
        MarkerStale = 1 << 5,
        SessionLost = 1 << 6,
        CameraUnavailable = 1 << 7,
        InvalidPose = 1 << 8,
        HighDriftResidual = 1 << 9
    }

    public enum MarkerTrackingQuality
    {
        None = 0,
        Limited = 1,
        Full = 2
    }

    public enum ArSessionTrackingMode
    {
        None = 0,
        Initializing = 1,
        Tracking = 2,
        Limited = 3,
        Lost = 4,
        Unsupported = 5
    }

    /// <summary>
    /// Known physical arena marker definition with unique ID and ground-truth Arena Space pose.
    /// </summary>
    [Serializable]
    public class MarkerReferenceDefinition
    {
        public string MarkerId = string.Empty;
        public string DisplayName = string.Empty;
        public RigidPose ArenaPose = RigidPose.Identity;
        public float PhysicalWidthMeters = 0.25f;
        public float PhysicalHeightMeters = 0.25f;
        public float ReliabilityWeight = 1.0f;
        public bool IsPrimaryOrigin;

        public bool IsValidDefinition()
        {
            return !string.IsNullOrWhiteSpace(MarkerId) &&
                   ArenaPose.IsValid() &&
                   PhysicalWidthMeters > 0.01f &&
                   PhysicalHeightMeters > 0.01f &&
                   ReliabilityWeight > 0f;
        }
    }

    /// <summary>
    /// A single camera observation of a reference marker in device-local AR coordinates.
    /// </summary>
    public struct MarkerObservation
    {
        public string MarkerId;
        public RigidPose LocalPose;
        public MarkerTrackingQuality Quality;
        public double TimestampSeconds;
        public float Confidence01;
        public bool IsOccluded;

        public bool IsUsable =>
            !string.IsNullOrWhiteSpace(MarkerId) &&
            !IsOccluded &&
            Quality != MarkerTrackingQuality.None &&
            LocalPose.IsValid() &&
            Confidence01 > 0f;
    }

    /// <summary>
    /// High-frequency motion sensor sample from gyroscope, accelerometer, and attitude sensors.
    /// </summary>
    public struct SensorSample
    {
        public Vec3 AccelerationMs2;
        public Vec3 AngularVelocityRadPerSec;
        public Quat Attitude;
        public bool HasAccelerometer;
        public bool HasGyroscope;
        public bool HasAttitude;
        public double TimestampSeconds;
        public bool IsExcessiveMotion;
    }

    /// <summary>
    /// Optional ultra-wideband (UWB) ranging measurement for future centimeter-level arena anchor fusion.
    /// </summary>
    public struct UwbRangeMeasurement
    {
        public string AnchorId;
        public float DistanceMeters;
        public float AccuracySigmaMeters;
        public bool HasAngleOfArrival;
        public float AzimuthDegrees;
        public float ElevationDegrees;
        public double TimestampSeconds;
    }

    /// <summary>
    /// Configurable tracking quality, filtering, lighting, and combat-gating policy.
    /// </summary>
    [Serializable]
    public class TrackingQualityPolicy
    {
        // Calibration & Alignment
        public bool RequireMarkerCalibrationForCombat = true;
        public bool LockGravityUp = true;
        public int MinCalibrationObservations = 3;
        public float CalibrationMaxOutlierMeters = 0.35f;
        public float CalibrationMaxOutlierDegrees = 12.0f;

        // Drift & Residual Validation
        public float MaxAllowedDriftMeters = 0.75f;
        public float MaxAllowedDriftDegrees = 20.0f;
        public float DriftCorrectionGain = 0.25f;

        // Filtering (One-Euro inspired adaptive low-pass)
        public float PositionMinCutoffHz = 2.5f;
        public float PositionBeta = 0.4f;
        public float RotationMinCutoffHz = 4.0f;
        public float RotationBeta = 0.5f;
        public bool EnableImuOrientationPrediction = true;
        public float ImuPredictionWeight = 0.35f;

        // Environmental & Degradation Thresholds
        public float MinLightingBrightness = 0.22f;
        public float LowLightConfidencePenalty = 0.30f;
        public float MarkerFreshnessSeconds = 20.0f;
        public float MarkerStaleWarningSeconds = 45.0f;
        public float MaxMarkerObservationAgeSeconds = 1.5f;
        public float MaxAngularVelocityRadPerSec = 5.5f;
        public float MaxLinearAccelerationMs2 = 22.0f;
        public float MaxTranslationSpeedMetersPerSec = 10.0f;

        // Combat Safety Gate (with hysteresis to avoid rapid toggle flicker)
        public bool DisableCombatWhenUnreliable = true;
        public float MinCombatConfidence = 0.55f;
        public float CombatRecoveryConfidence = 0.65f;
        public float TrackingLossGraceSeconds = 0.6f;

        public void ValidateAndClamp()
        {
            MinCalibrationObservations = ClampInt(MinCalibrationObservations, 1, 30);
            CalibrationMaxOutlierMeters = ClampFloat(CalibrationMaxOutlierMeters, 0.05f, 5.0f);
            CalibrationMaxOutlierDegrees = ClampFloat(CalibrationMaxOutlierDegrees, 1.0f, 60.0f);
            MaxAllowedDriftMeters = ClampFloat(MaxAllowedDriftMeters, 0.05f, 10.0f);
            MaxAllowedDriftDegrees = ClampFloat(MaxAllowedDriftDegrees, 1.0f, 90.0f);
            DriftCorrectionGain = ClampFloat(DriftCorrectionGain, 0.01f, 1.0f);

            PositionMinCutoffHz = ClampFloat(PositionMinCutoffHz, 0.2f, 30.0f);
            PositionBeta = ClampFloat(PositionBeta, 0f, 10.0f);
            RotationMinCutoffHz = ClampFloat(RotationMinCutoffHz, 0.5f, 60.0f);
            RotationBeta = ClampFloat(RotationBeta, 0f, 10.0f);
            ImuPredictionWeight = ClampFloat(ImuPredictionWeight, 0f, 0.9f);

            MinLightingBrightness = ClampFloat(MinLightingBrightness, 0.01f, 0.8f);
            LowLightConfidencePenalty = ClampFloat(LowLightConfidencePenalty, 0f, 0.9f);
            MarkerFreshnessSeconds = ClampFloat(MarkerFreshnessSeconds, 2.0f, 300.0f);
            MarkerStaleWarningSeconds = ClampFloat(MarkerStaleWarningSeconds, MarkerFreshnessSeconds, 600.0f);
            MaxMarkerObservationAgeSeconds = ClampFloat(MaxMarkerObservationAgeSeconds, 0.1f, 10.0f);
            MaxAngularVelocityRadPerSec = ClampFloat(MaxAngularVelocityRadPerSec, 1.0f, 30.0f);
            MaxLinearAccelerationMs2 = ClampFloat(MaxLinearAccelerationMs2, 11.0f, 80.0f);
            MaxTranslationSpeedMetersPerSec = ClampFloat(MaxTranslationSpeedMetersPerSec, 1.0f, 30.0f);

            MinCombatConfidence = ClampFloat(MinCombatConfidence, 0.1f, 0.95f);
            CombatRecoveryConfidence = ClampFloat(CombatRecoveryConfidence, MinCombatConfidence, 1.0f);
            TrackingLossGraceSeconds = ClampFloat(TrackingLossGraceSeconds, 0f, 5.0f);
        }

        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        private static float ClampFloat(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// Diagnostic telemetry snapshot consumed by TrackingDebugUI and HUD status indicators.
    /// </summary>
    public struct TrackingDiagnosticsSnapshot
    {
        public RigidPose LocalPose;
        public RigidPose ArenaPose;
        public RigidPose AlignmentTransform;
        public bool IsCalibrated;
        public bool IsCombatAllowed;
        public float Confidence01;
        public TrackingHealthState HealthState;
        public TrackingDegradationFlags DegradationFlags;
        public ArSessionTrackingMode SessionMode;
        public string NotTrackingReasonLabel;
        public string LastMarkerId;
        public float SecondsSinceLastMarker;
        public int ActiveMarkerCount;
        public int OccludedMarkerCount;
        public float AmbientBrightness;
        public bool IsLowLight;
        public bool IsCalibrating;
        public float CalibrationProgress01;
        public int CalibrationSampleCount;
        public bool IsUwbAvailable;
        public float LastDriftMeters;
        public float LastDriftDegrees;
        public string StatusMessage;
    }
}
