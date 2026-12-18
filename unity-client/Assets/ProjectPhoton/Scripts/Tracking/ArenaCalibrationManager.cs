using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Orchestrates multi-observation arena calibration and recalibration using MarkerTrackingManager,
    /// MarkerPoseEstimator, and ArenaCoordinateSystem. Rejects outlier observations to ensure repeatability.
    /// </summary>
    public class ArenaCalibrationManager : MonoBehaviour, IArenaCalibrationService
    {
        [SerializeField] private TrackingSettings _trackingSettings;
        [SerializeField] private MarkerTrackingManager _markerTrackingManager;
        [SerializeField] private MarkerPoseEstimator _markerPoseEstimator;
        [SerializeField] private ArenaCoordinateSystem _arenaCoordinateSystem;

        private IMarkerTrackingService _markerTracking;
        private IMarkerPoseEstimator _poseEstimator;
        private IArenaCoordinateSystem _coordinateSystem;
        private CalibrationSampleAccumulator _accumulator;
        private bool _isSubscribed;

        public bool IsCalibrating { get; private set; }
        public float Progress01 => _accumulator?.Progress01 ?? 0f;
        public int AcceptedSampleCount => _accumulator?.AcceptedCount ?? 0;
        public string LastRejectionReason { get; private set; } = string.Empty;

        public event Action CalibrationStarted;
        public event Action<RigidPose> CalibrationCompleted;
        public event Action<string> CalibrationFailed;

        private void Awake()
        {
            ResolveDependencies();
            CreateAccumulator();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeMarkerEvents();
        }

        private void OnDisable()
        {
            UnsubscribeMarkerEvents();
        }

        public void Configure(
            TrackingSettings settings,
            IMarkerTrackingService markerTracking,
            IMarkerPoseEstimator poseEstimator,
            IArenaCoordinateSystem coordinateSystem)
        {
            UnsubscribeMarkerEvents();
            _trackingSettings = settings;
            _markerTracking = markerTracking;
            _poseEstimator = poseEstimator;
            _coordinateSystem = coordinateSystem;
            CreateAccumulator();
            if (isActiveAndEnabled)
            {
                SubscribeMarkerEvents();
            }
        }

        public void BeginCalibration()
        {
            ResolveDependencies();
            CreateAccumulator();
            _accumulator.Reset();
            LastRejectionReason = string.Empty;
            IsCalibrating = true;
            CalibrationStarted?.Invoke();
        }

        public void TriggerRecalibration()
        {
            ResolveDependencies();
            _coordinateSystem?.InvalidateAlignment();
            BeginCalibration();
        }

        public void CancelCalibration()
        {
            IsCalibrating = false;
            _accumulator?.Reset();
        }

        private void HandleMarkerObserved(MarkerObservation observation)
        {
            if (!IsCalibrating || _poseEstimator == null || _coordinateSystem == null)
            {
                return;
            }

            double now = observation.TimestampSeconds > 0 ? observation.TimestampSeconds : Time.realtimeSinceStartupAsDouble;
            if (!_poseEstimator.TryEstimateAlignment(observation, now, out RigidPose candidate, out float quality))
            {
                LastRejectionReason = $"Marker '{observation.MarkerId}' ignored (unregistered, stale, or invalid pose).";
                return;
            }

            if (!_accumulator.TryAddSample(candidate, quality, out string rejection))
            {
                LastRejectionReason = rejection;
                return;
            }

            LastRejectionReason = string.Empty;

            if (_accumulator.IsReady)
            {
                if (_accumulator.TryComputeConsensusPose(out RigidPose consensus) &&
                    _coordinateSystem.TrySetAlignment(consensus))
                {
                    IsCalibrating = false;
                    CalibrationCompleted?.Invoke(consensus);
                }
                else
                {
                    IsCalibrating = false;
                    const string err = "Failed to commit consensus arena alignment transform.";
                    LastRejectionReason = err;
                    CalibrationFailed?.Invoke(err);
                }
            }
        }

        private void CreateAccumulator()
        {
            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();
            policy.ValidateAndClamp();

            _accumulator = new CalibrationSampleAccumulator(
                policy.MinCalibrationObservations,
                policy.CalibrationMaxOutlierMeters,
                policy.CalibrationMaxOutlierDegrees);
        }

        private void ResolveDependencies()
        {
            if (_markerTracking == null)
            {
                if (_markerTrackingManager == null) _markerTrackingManager = FindFirstObjectByType<MarkerTrackingManager>();
                _markerTracking = _markerTrackingManager;
            }

            if (_poseEstimator == null)
            {
                if (_markerPoseEstimator == null) _markerPoseEstimator = FindFirstObjectByType<MarkerPoseEstimator>();
                _poseEstimator = _markerPoseEstimator;
            }

            if (_coordinateSystem == null)
            {
                if (_arenaCoordinateSystem == null) _arenaCoordinateSystem = FindFirstObjectByType<ArenaCoordinateSystem>();
                _coordinateSystem = _arenaCoordinateSystem;
            }
        }

        private void SubscribeMarkerEvents()
        {
            if (_isSubscribed || _markerTracking == null)
            {
                return;
            }

            _markerTracking.MarkerObserved += HandleMarkerObserved;
            _isSubscribed = true;
        }

        private void UnsubscribeMarkerEvents()
        {
            if (!_isSubscribed || _markerTracking == null)
            {
                return;
            }

            _markerTracking.MarkerObserved -= HandleMarkerObserved;
            _isSubscribed = false;
        }
    }
}
