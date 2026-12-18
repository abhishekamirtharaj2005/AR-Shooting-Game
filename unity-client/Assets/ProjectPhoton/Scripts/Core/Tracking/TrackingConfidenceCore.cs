using System;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Pure-C# localization confidence evaluator and combat safety gate.
    /// Evaluates ARCore VIO health, marker calibration/freshness, occlusion, lighting, and IMU motion
    /// with configurable thresholds and hysteresis.
    /// </summary>
    public sealed class TrackingConfidenceCore : ITrackingConfidenceService
    {
        private TrackingQualityPolicy _policy;
        private float _unreliableDurationSeconds;
        private bool _combatAllowed = false;

        public float Confidence01 { get; private set; }
        public TrackingHealthState HealthState { get; private set; } = TrackingHealthState.Uninitialized;
        public TrackingDegradationFlags ActiveFlags { get; private set; } = TrackingDegradationFlags.Uncalibrated;
        public bool IsCombatAllowed => _combatAllowed;
        public string StatusMessage { get; private set; } = "Tracking uninitialized.";

        public TrackingConfidenceCore(TrackingQualityPolicy policy = null)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void SetPolicy(TrackingQualityPolicy policy)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();
        }

        public void Evaluate(
            double currentTimeSeconds,
            float deltaSeconds,
            bool isCalibrated,
            bool hasValidFusedPose,
            ArSessionTrackingMode sessionMode,
            string notTrackingReasonLabel,
            double lastMarkerTimestamp,
            int activeMarkerCount,
            int occludedMarkerCount,
            float ambientBrightness,
            bool hasAmbientBrightness,
            bool isExcessiveMotion,
            float lastDriftMeters,
            float lastDriftDegrees)
        {
            TrackingDegradationFlags flags = TrackingDegradationFlags.None;
            float score = 1.0f;

            if (!isCalibrated)
            {
                flags |= TrackingDegradationFlags.Uncalibrated;
                if (_policy.RequireMarkerCalibrationForCombat)
                {
                    score = 0f;
                }
                else
                {
                    score *= 0.45f;
                }
            }

            if (!hasValidFusedPose)
            {
                flags |= TrackingDegradationFlags.InvalidPose;
                score = 0f;
            }

            switch (sessionMode)
            {
                case ArSessionTrackingMode.Tracking:
                    break;
                case ArSessionTrackingMode.Limited:
                    flags |= TrackingDegradationFlags.InsufficientFeatures;
                    score *= 0.45f;
                    break;
                case ArSessionTrackingMode.Initializing:
                    flags |= TrackingDegradationFlags.SessionLost;
                    score *= 0.15f;
                    break;
                case ArSessionTrackingMode.Lost:
                case ArSessionTrackingMode.Unsupported:
                case ArSessionTrackingMode.None:
                default:
                    flags |= TrackingDegradationFlags.SessionLost;
                    score = 0f;
                    break;
            }

            if (!string.IsNullOrEmpty(notTrackingReasonLabel))
            {
                if (notTrackingReasonLabel.IndexOf("CameraUnavailable", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    flags |= TrackingDegradationFlags.CameraUnavailable;
                    score = 0f;
                }
                else if (notTrackingReasonLabel.IndexOf("InsufficientFeatures", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    flags |= TrackingDegradationFlags.InsufficientFeatures;
                }
                else if (notTrackingReasonLabel.IndexOf("ExcessiveMotion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    flags |= TrackingDegradationFlags.ExcessiveMotion;
                    score *= 0.55f;
                }
            }

            if (isExcessiveMotion)
            {
                flags |= TrackingDegradationFlags.ExcessiveMotion;
                score *= 0.65f;
            }

            if (hasAmbientBrightness && ambientBrightness < _policy.MinLightingBrightness)
            {
                flags |= TrackingDegradationFlags.LowLight;
                score -= _policy.LowLightConfidencePenalty;
            }

            if (occludedMarkerCount > 0 && activeMarkerCount == 0)
            {
                flags |= TrackingDegradationFlags.MarkerOccluded;
                // Occlusion alone does NOT immediately kill VIO tracking if ARCore stays healthy.
                if (sessionMode != ArSessionTrackingMode.Tracking)
                {
                    score *= 0.5f;
                }
            }

            if (isCalibrated && lastMarkerTimestamp >= 0.0)
            {
                double markerAge = Math.Max(0.0, currentTimeSeconds - lastMarkerTimestamp);
                if (markerAge > _policy.MarkerStaleWarningSeconds)
                {
                    flags |= TrackingDegradationFlags.MarkerStale;
                    float extraDecay = (float)Math.Min(0.35, (markerAge - _policy.MarkerStaleWarningSeconds) / 120.0);
                    score -= extraDecay;
                }
                else if (markerAge > _policy.MarkerFreshnessSeconds)
                {
                    float mildDecay = (float)Math.Min(0.12, (markerAge - _policy.MarkerFreshnessSeconds) / Math.Max(1f, _policy.MarkerStaleWarningSeconds - _policy.MarkerFreshnessSeconds) * 0.12);
                    score -= mildDecay;
                }
            }

            if (lastDriftMeters > _policy.MaxAllowedDriftMeters || lastDriftDegrees > _policy.MaxAllowedDriftDegrees)
            {
                flags |= TrackingDegradationFlags.HighDriftResidual;
                score *= 0.5f;
            }

            Confidence01 = Vec3.Clamp01(score);
            ActiveFlags = flags;

            HealthState = ClassifyHealthState(isCalibrated, sessionMode, flags, Confidence01);
            StatusMessage = BuildStatusMessage(HealthState, flags, notTrackingReasonLabel);
            UpdateCombatGate(deltaSeconds);
        }

        private TrackingHealthState ClassifyHealthState(
            bool isCalibrated,
            ArSessionTrackingMode sessionMode,
            TrackingDegradationFlags flags,
            float confidence)
        {
            if (sessionMode == ArSessionTrackingMode.None || sessionMode == ArSessionTrackingMode.Initializing)
            {
                return TrackingHealthState.Uninitialized;
            }

            if (sessionMode == ArSessionTrackingMode.Lost ||
                sessionMode == ArSessionTrackingMode.Unsupported ||
                (flags & TrackingDegradationFlags.CameraUnavailable) != 0)
            {
                return TrackingHealthState.Lost;
            }

            if (!isCalibrated && _policy.RequireMarkerCalibrationForCombat)
            {
                return TrackingHealthState.AwaitingCalibration;
            }

            if ((flags & TrackingDegradationFlags.LowLight) != 0)
            {
                return TrackingHealthState.LowLight;
            }

            if (sessionMode == ArSessionTrackingMode.Limited)
            {
                return TrackingHealthState.Limited;
            }

            if (confidence >= _policy.MinCombatConfidence &&
                (flags & TrackingDegradationFlags.InvalidPose) == 0 &&
                (flags & TrackingDegradationFlags.HighDriftResidual) == 0)
            {
                return TrackingHealthState.Tracking;
            }

            return TrackingHealthState.Degraded;
        }

        private void UpdateCombatGate(float deltaSeconds)
        {
            if (!_policy.DisableCombatWhenUnreliable)
            {
                _combatAllowed = true;
                _unreliableDurationSeconds = 0f;
                return;
            }

            bool hardInvalid =
                HealthState == TrackingHealthState.Lost ||
                HealthState == TrackingHealthState.Uninitialized ||
                HealthState == TrackingHealthState.AwaitingCalibration ||
                (ActiveFlags & TrackingDegradationFlags.InvalidPose) != 0 ||
                (ActiveFlags & TrackingDegradationFlags.CameraUnavailable) != 0;

            if (hardInvalid)
            {
                _combatAllowed = false;
                _unreliableDurationSeconds = _policy.TrackingLossGraceSeconds;
                return;
            }

            if (_combatAllowed)
            {
                if (Confidence01 < _policy.MinCombatConfidence)
                {
                    _unreliableDurationSeconds += Math.Max(0f, deltaSeconds);
                    if (_unreliableDurationSeconds >= _policy.TrackingLossGraceSeconds)
                    {
                        _combatAllowed = false;
                    }
                }
                else
                {
                    _unreliableDurationSeconds = 0f;
                }
            }
            else
            {
                if (Confidence01 >= _policy.CombatRecoveryConfidence &&
                    (ActiveFlags & TrackingDegradationFlags.HighDriftResidual) == 0)
                {
                    _combatAllowed = true;
                    _unreliableDurationSeconds = 0f;
                }
            }
        }

        private static string BuildStatusMessage(
            TrackingHealthState state,
            TrackingDegradationFlags flags,
            string notTrackingReasonLabel)
        {
            return state switch
            {
                TrackingHealthState.Tracking => "ARCore VIO + Arena Frame LOCKED",
                TrackingHealthState.AwaitingCalibration => "Scan an arena marker to establish shared coordinates.",
                TrackingHealthState.LowLight => "Low light detected — tracking accuracy degraded. Move to brighter lighting.",
                TrackingHealthState.Limited => $"Limited tracking ({notTrackingReasonLabel}). Scan textured area or arena marker.",
                TrackingHealthState.Lost => "Tracking LOST — weapons locked. Recalibrate on an arena marker.",
                TrackingHealthState.Degraded => (flags & TrackingDegradationFlags.HighDriftResidual) != 0
                    ? "Arena drift exceeded threshold — recalibration required."
                    : "Localization unreliable — weapons locked until tracking recovers.",
                _ => "Initializing ARCore spatial tracking..."
            };
        }
    }
}
