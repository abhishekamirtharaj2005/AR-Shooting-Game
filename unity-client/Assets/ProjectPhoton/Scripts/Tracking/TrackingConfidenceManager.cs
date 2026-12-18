using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Evaluates localization confidence, detects degradation (low light, occlusion, excessive motion,
    /// drift residuals, tracking loss), and enforces the configurable combat safety policy.
    /// </summary>
    public class TrackingConfidenceManager : MonoBehaviour, ITrackingConfidenceService
    {
        [SerializeField] private TrackingSettings _trackingSettings;

        private TrackingConfidenceCore _core;

        public float Confidence01 => _core?.Confidence01 ?? 0f;
        public TrackingHealthState HealthState => _core?.HealthState ?? TrackingHealthState.Uninitialized;
        public TrackingDegradationFlags ActiveFlags => _core?.ActiveFlags ?? TrackingDegradationFlags.Uncalibrated;
        public bool IsCombatAllowed => _core != null && _core.IsCombatAllowed;
        public string StatusMessage => _core?.StatusMessage ?? "Tracking uninitialized.";

        private void Awake()
        {
            InitializeCore();
        }

        public void Configure(TrackingSettings settings)
        {
            _trackingSettings = settings;
            InitializeCore();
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
            EnsureCore();
            _core.Evaluate(
                currentTimeSeconds,
                deltaSeconds,
                isCalibrated,
                hasValidFusedPose,
                sessionMode,
                notTrackingReasonLabel,
                lastMarkerTimestamp,
                activeMarkerCount,
                occludedMarkerCount,
                ambientBrightness,
                hasAmbientBrightness,
                isExcessiveMotion,
                lastDriftMeters,
                lastDriftDegrees);
        }

        private void InitializeCore()
        {
            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();
            _core = new TrackingConfidenceCore(policy);
        }

        private void EnsureCore()
        {
            if (_core == null)
            {
                InitializeCore();
            }
        }
    }
}
