using System.Collections.Generic;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Estimates arena alignment transforms from observed visual markers with known unique IDs
    /// and Arena Space poses, validating residuals against drift policy thresholds.
    /// </summary>
    public class MarkerPoseEstimator : MonoBehaviour, IMarkerPoseEstimator
    {
        [SerializeField] private TrackingSettings _trackingSettings;

        private MarkerPoseEstimatorCore _core;

        private void Awake()
        {
            InitializeFromSettings();
        }

        public void Configure(TrackingSettings settings)
        {
            _trackingSettings = settings;
            InitializeFromSettings();
        }

        public void SetReferenceMarkers(IEnumerable<MarkerReferenceDefinition> markers)
        {
            EnsureCore();
            _core.SetReferenceMarkers(markers);
        }

        public bool TryGetReferenceMarker(string markerId, out MarkerReferenceDefinition definition)
        {
            EnsureCore();
            return _core.TryGetReferenceMarker(markerId, out definition);
        }

        public bool TryEstimateAlignment(
            MarkerObservation observation,
            double currentTimeSeconds,
            out RigidPose candidateArenaFromLocal,
            out float qualityScore01)
        {
            EnsureCore();
            return _core.TryEstimateAlignment(observation, currentTimeSeconds, out candidateArenaFromLocal, out qualityScore01);
        }

        public bool ValidateResidual(
            RigidPose currentAlignment,
            RigidPose candidateAlignment,
            out float translationErrorMeters,
            out float yawErrorDegrees)
        {
            EnsureCore();
            return _core.ValidateResidual(currentAlignment, candidateAlignment, out translationErrorMeters, out yawErrorDegrees);
        }

        private void InitializeFromSettings()
        {
            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();

            _core = new MarkerPoseEstimatorCore(policy);

            if (_trackingSettings != null && _trackingSettings.ReferenceMarkers != null && _trackingSettings.ReferenceMarkers.Count > 0)
            {
                _core.SetReferenceMarkers(_trackingSettings.ReferenceMarkers);
            }
            else
            {
                _core.SetReferenceMarkers(TrackingSettings.CreateDefaultArenaMarkers());
            }
        }

        private void EnsureCore()
        {
            if (_core == null)
            {
                InitializeFromSettings();
            }
        }
    }
}
