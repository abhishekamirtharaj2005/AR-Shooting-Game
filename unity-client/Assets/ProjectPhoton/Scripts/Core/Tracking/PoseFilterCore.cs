using System;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Adaptive One-Euro-inspired pose filter with short-horizon IMU gyroscope fusion.
    /// ARCore visual-inertial tracking remains the continuous primary source between marker observations.
    /// </summary>
    public sealed class PoseFilterCore
    {
        private TrackingQualityPolicy _policy;
        private RigidPose _lastRawLocalPose = RigidPose.Identity;
        private RigidPose _filteredLocalPose = RigidPose.Identity;
        private bool _hasPose;
        private int _consecutiveSpikeRejections;
        private const int MaxConsecutiveSpikeRejections = 5;

        public RigidPose FilteredLocalPose => _filteredLocalPose;
        public bool HasValidPose => _hasPose;

        public PoseFilterCore(TrackingQualityPolicy policy = null)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void SetPolicy(TrackingQualityPolicy policy)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void Reset()
        {
            _hasPose = false;
            _consecutiveSpikeRejections = 0;
            _lastRawLocalPose = RigidPose.Identity;
            _filteredLocalPose = RigidPose.Identity;
        }

        public bool Update(
            RigidPose arCoreLocalPose,
            bool arCorePoseValid,
            SensorSample sensorSample,
            float deltaSeconds)
        {
            float dt = deltaSeconds > 0f ? Math.Min(deltaSeconds, 0.25f) : (1f / 60f);

            if (!arCorePoseValid || !arCoreLocalPose.IsValid())
            {
                // Between valid ARCore frames, keep last pose and optionally apply tiny clamped gyro prediction.
                if (_hasPose && _policy.EnableImuOrientationPrediction && sensorSample.HasGyroscope && deltaSeconds > 0f && deltaSeconds <= 0.1f)
                {
                    Quat predicted = ApplyGyroDelta(_filteredLocalPose.Rotation, sensorSample.AngularVelocityRadPerSec, deltaSeconds);
                    if (predicted.IsValidRotation())
                    {
                        _filteredLocalPose = new RigidPose(_filteredLocalPose.Position, predicted);
                    }
                }

                return _hasPose;
            }

            RigidPose raw = arCoreLocalPose.Normalized();

            if (!_hasPose)
            {
                _filteredLocalPose = raw;
                _lastRawLocalPose = raw;
                _hasPose = true;
                return true;
            }

            // Reject physically implausible single-frame spikes (likely corrupted tracking packet),
            // without poisoning _lastRawLocalPose; allow recovery after sustained relocation.
            float jumpDistance = Vec3.Distance(_lastRawLocalPose.Position, raw.Position);
            float maxJump = Math.Max(0.5f, _policy.MaxTranslationSpeedMetersPerSec * Math.Max(dt, 0.05f));
            if (jumpDistance > maxJump && dt < 0.15f && _consecutiveSpikeRejections < MaxConsecutiveSpikeRejections)
            {
                _consecutiveSpikeRejections++;
                return true;
            }

            _consecutiveSpikeRejections = 0;
            _lastRawLocalPose = raw;

            // Adaptive position smoothing (low jitter when stationary, fast response during motion).
            float posSpeed = Vec3.Distance(_filteredLocalPose.Position, raw.Position) / Math.Max(dt, 1e-4f);
            float posCutoff = _policy.PositionMinCutoffHz + _policy.PositionBeta * posSpeed;
            float posAlpha = ComputeAlpha(posCutoff, dt);
            Vec3 filteredPos = Vec3.Lerp(_filteredLocalPose.Position, raw.Position, posAlpha);

            // Adaptive rotation smoothing + optional complementary IMU gyro delta blend.
            Quat targetRot = raw.Rotation;
            if (_policy.EnableImuOrientationPrediction && sensorSample.HasGyroscope && !sensorSample.IsExcessiveMotion)
            {
                Quat gyroPredicted = ApplyGyroDelta(_filteredLocalPose.Rotation, sensorSample.AngularVelocityRadPerSec, dt);
                targetRot = Quat.Slerp(raw.Rotation, gyroPredicted, _policy.ImuPredictionWeight * 0.25f);
            }

            float rotSpeedRad = Quat.AngleDegrees(_filteredLocalPose.Rotation, targetRot) * (float)(Math.PI / 180.0) / Math.Max(dt, 1e-4f);
            float rotCutoff = _policy.RotationMinCutoffHz + _policy.RotationBeta * rotSpeedRad;
            float rotAlpha = ComputeAlpha(rotCutoff, dt);
            Quat filteredRot = Quat.Slerp(_filteredLocalPose.Rotation, targetRot, rotAlpha);

            _filteredLocalPose = new RigidPose(filteredPos, filteredRot);
            return true;
        }

        private static Quat ApplyGyroDelta(Quat current, Vec3 angularVelRadPerSec, float dt)
        {
            float omega = angularVelRadPerSec.Magnitude;
            if (!angularVelRadPerSec.IsFinite || omega < 1e-4f || dt <= 0f)
            {
                return current;
            }

            Vec3 axis = angularVelRadPerSec * (1f / omega);
            Quat delta = Quat.FromAxisAngle(axis, omega * dt);
            return (current * delta).Normalized();
        }

        private static float ComputeAlpha(float cutoffHz, float dt)
        {
            double tau = 1.0 / (2.0 * Math.PI * Math.Max(0.1, cutoffHz));
            return (float)(1.0 / (1.0 + tau / Math.Max(1e-5, dt)));
        }
    }
}
