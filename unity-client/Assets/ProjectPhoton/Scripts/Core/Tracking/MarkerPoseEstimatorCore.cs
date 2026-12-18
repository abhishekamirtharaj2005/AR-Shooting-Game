using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Pure-C# robust marker pose alignment estimator and multi-sample calibration accumulator.
    /// Computes T_arena_from_local = T_arena_from_marker * inverse(T_local_from_marker),
    /// with optional gravity-up yaw-only locking to eliminate marker tilt jitter.
    /// </summary>
    public sealed class MarkerPoseEstimatorCore : IMarkerPoseEstimator
    {
        private readonly Dictionary<string, MarkerReferenceDefinition> _markers =
            new Dictionary<string, MarkerReferenceDefinition>(StringComparer.Ordinal);
        private TrackingQualityPolicy _policy;

        public MarkerPoseEstimatorCore(TrackingQualityPolicy policy = null)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void SetPolicy(TrackingQualityPolicy policy)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void SetReferenceMarkers(IEnumerable<MarkerReferenceDefinition> markers)
        {
            _markers.Clear();
            if (markers == null)
            {
                return;
            }

            foreach (MarkerReferenceDefinition def in markers)
            {
                if (def != null && def.IsValidDefinition())
                {
                    _markers[def.MarkerId] = def;
                }
            }
        }

        public bool TryGetReferenceMarker(string markerId, out MarkerReferenceDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(markerId))
            {
                definition = null;
                return false;
            }

            return _markers.TryGetValue(markerId, out definition);
        }

        public bool TryEstimateAlignment(
            MarkerObservation observation,
            double currentTimeSeconds,
            out RigidPose candidateArenaFromLocal,
            out float qualityScore01)
        {
            candidateArenaFromLocal = RigidPose.Identity;
            qualityScore01 = 0f;

            if (!observation.IsUsable)
            {
                return false;
            }

            double age = currentTimeSeconds - observation.TimestampSeconds;
            if (age < -0.5 || age > _policy.MaxMarkerObservationAgeSeconds)
            {
                return false;
            }

            if (!_markers.TryGetValue(observation.MarkerId, out MarkerReferenceDefinition reference))
            {
                return false;
            }

            RigidPose arenaFromMarker = reference.ArenaPose.Normalized();
            RigidPose localFromMarker = observation.LocalPose.Normalized();

            if (_policy.LockGravityUp)
            {
                // Preserve ARCore's gravity-aligned Y axis while solving horizontal heading & translation.
                Quat rawRelRot = (arenaFromMarker.Rotation * localFromMarker.Rotation.Inverse()).Normalized();
                Quat yawOnlyRot = rawRelRot.ToYawOnly();
                Vec3 translation = arenaFromMarker.Position - yawOnlyRot * localFromMarker.Position;
                candidateArenaFromLocal = new RigidPose(translation, yawOnlyRot);
            }
            else
            {
                candidateArenaFromLocal = RigidPose.Compose(arenaFromMarker, localFromMarker.Inverse());
            }

            if (!candidateArenaFromLocal.IsValid())
            {
                return false;
            }

            float trackingFactor = observation.Quality == MarkerTrackingQuality.Full ? 1.0f : 0.55f;
            float recencyFactor = (float)Math.Max(0.25, 1.0 - Math.Max(0.0, age) / _policy.MaxMarkerObservationAgeSeconds);
            qualityScore01 = Vec3.Clamp01(observation.Confidence01 * trackingFactor * recencyFactor * Math.Min(1f, reference.ReliabilityWeight));
            return true;
        }

        public bool ValidateResidual(
            RigidPose currentAlignment,
            RigidPose candidateAlignment,
            out float translationErrorMeters,
            out float yawErrorDegrees)
        {
            if (!currentAlignment.IsValid() || !candidateAlignment.IsValid())
            {
                translationErrorMeters = float.MaxValue;
                yawErrorDegrees = 180f;
                return false;
            }

            translationErrorMeters = Vec3.Distance(currentAlignment.Position, candidateAlignment.Position);
            yawErrorDegrees = Quat.AngleDegrees(
                currentAlignment.Rotation.ToYawOnly(),
                candidateAlignment.Rotation.ToYawOnly());

            return translationErrorMeters <= _policy.MaxAllowedDriftMeters &&
                   yawErrorDegrees <= _policy.MaxAllowedDriftDegrees;
        }
    }

    /// <summary>
    /// Accumulates multiple marker alignment candidates, rejects outliers, and produces a
    /// consistent averaged rigid alignment transform for repeatable arena calibration.
    /// </summary>
    public sealed class CalibrationSampleAccumulator
    {
        private readonly List<(RigidPose pose, float weight)> _samples = new List<(RigidPose, float)>();
        private readonly int _requiredSamples;
        private readonly float _maxOutlierMeters;
        private readonly float _maxOutlierDegrees;

        public int AcceptedCount => _samples.Count;
        public int RequiredCount => _requiredSamples;
        public float Progress01 => _requiredSamples > 0
            ? Math.Min(1f, (float)_samples.Count / _requiredSamples)
            : 1f;
        public bool IsReady => _samples.Count >= _requiredSamples;

        public CalibrationSampleAccumulator(int requiredSamples, float maxOutlierMeters, float maxOutlierDegrees)
        {
            _requiredSamples = Math.Max(1, requiredSamples);
            _maxOutlierMeters = Math.Max(0.05f, maxOutlierMeters);
            _maxOutlierDegrees = Math.Max(1f, maxOutlierDegrees);
        }

        public void Reset() => _samples.Clear();

        public bool TryAddSample(RigidPose candidatePose, float weight, out string rejectionReason)
        {
            if (!candidatePose.IsValid() || weight <= 0f)
            {
                rejectionReason = "Invalid candidate pose or weight.";
                return false;
            }

            RigidPose normalized = candidatePose.Normalized();

            if (_samples.Count > 0)
            {
                RigidPose runningAvg = ComputeWeightedAverage();
                float dist = Vec3.Distance(runningAvg.Position, normalized.Position);
                float angle = Quat.AngleDegrees(runningAvg.Rotation, normalized.Rotation);
                if (dist > _maxOutlierMeters || angle > _maxOutlierDegrees)
                {
                    rejectionReason = $"Outlier rejected (Δp={dist:F2}m, Δθ={angle:F1}°).";
                    return false;
                }
            }

            _samples.Add((normalized, weight));
            rejectionReason = string.Empty;
            return true;
        }

        public bool TryComputeConsensusPose(out RigidPose consensusPose)
        {
            if (_samples.Count < _requiredSamples)
            {
                consensusPose = RigidPose.Identity;
                return false;
            }

            consensusPose = ComputeWeightedAverage();
            return consensusPose.IsValid();
        }

        private RigidPose ComputeWeightedAverage()
        {
            float totalWeight = 0f;
            float px = 0f, py = 0f, pz = 0f;
            float qx = 0f, qy = 0f, qz = 0f, qw = 0f;
            Quat reference = _samples[0].pose.Rotation;

            for (int i = 0; i < _samples.Count; i++)
            {
                RigidPose p = _samples[i].pose;
                float w = _samples[i].weight;
                totalWeight += w;

                px += p.Position.X * w;
                py += p.Position.Y * w;
                pz += p.Position.Z * w;

                // Ensure same quaternion hemisphere to avoid cancellation during averaging.
                Quat q = Quat.Dot(reference, p.Rotation) < 0f
                    ? new Quat(-p.Rotation.X, -p.Rotation.Y, -p.Rotation.Z, -p.Rotation.W)
                    : p.Rotation;

                qx += q.X * w;
                qy += q.Y * w;
                qz += q.Z * w;
                qw += q.W * w;
            }

            float invW = totalWeight > 1e-6f ? 1f / totalWeight : 1f;
            Vec3 avgPos = new Vec3(px * invW, py * invW, pz * invW);
            Quat avgRot = new Quat(qx, qy, qz, qw).Normalized();
            return new RigidPose(avgPos, avgRot);
        }
    }
}
