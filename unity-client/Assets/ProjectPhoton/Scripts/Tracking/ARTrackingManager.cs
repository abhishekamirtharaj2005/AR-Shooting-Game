using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Central coordinator for Project Photon's hybrid AR tracking subsystem.
    /// Uses ARCore visual-inertial tracking as the continuous pose source between marker observations,
    /// anchors/re-localizes against fixed visual markers in shared Arena coordinates, fuses IMU samples,
    /// monitors lighting & tracking degradation, and gates combat when localization is unreliable.
    /// </summary>
    public class ARTrackingManager : MonoBehaviour, IARTrackingService
    {
        [Header("Configuration")]
        [SerializeField] private TrackingSettings _trackingSettings;
        [SerializeField] private bool _autoStartCalibrationOnAwake = true;

        [Header("AR Foundation References")]
        [SerializeField] private ARCameraManager _arCameraManager;
        [SerializeField] private UnityEngine.Camera _trackedCamera;

        [Header("Tracking Subsystem Components")]
        [SerializeField] private ArenaCoordinateSystem _arenaCoordinateSystem;
        [SerializeField] private MarkerTrackingManager _markerTrackingManager;
        [SerializeField] private MarkerPoseEstimator _markerPoseEstimator;
        [SerializeField] private SensorManager _sensorManager;
        [SerializeField] private PoseFusionManager _poseFusionManager;
        [SerializeField] private TrackingConfidenceManager _confidenceManager;
        [SerializeField] private ArenaCalibrationManager _calibrationManager;

        [Header("Debug Cadence")]
        [SerializeField] private float _diagnosticsPublishIntervalSeconds = 0.05f;

        private IArenaCoordinateSystem _coordinateSystem;
        private IMarkerTrackingService _markerTracking;
        private IMarkerPoseEstimator _poseEstimator;
        private ISensorProvider _sensorProvider;
        private IPoseFusionService _poseFusion;
        private ITrackingConfidenceService _confidence;
        private IArenaCalibrationService _calibration;

        private float _latestAmbientBrightness = 1.0f;
        private bool _hasAmbientBrightness;
        private float _lastDriftMeters;
        private float _lastDriftDegrees;
        private bool _lastCombatAllowed;
        private float _publishTimer;
        private bool _eventsSubscribed;
        private int _lastCalibrationCompleteFrame = -1;

        public TrackingDiagnosticsSnapshot CurrentDiagnostics { get; private set; }
        public bool IsCombatAllowed => _confidence != null && _confidence.IsCombatAllowed;
        public bool IsCalibrated => _coordinateSystem != null && _coordinateSystem.IsCalibrated;
        public RigidPose CurrentArenaPose => _poseFusion != null ? _poseFusion.FusedArenaPose : RigidPose.Identity;

        public event Action<TrackingDiagnosticsSnapshot> DiagnosticsUpdated;
        public event Action<bool, string> CombatAvailabilityChanged;

        private void Awake()
        {
            ResolveDependencies();
            LoadDefaultSettingsIfMissing();
            ApplySettingsToSubsystems();
            ConfigureLightEstimationForLowLightDetection();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeEvents();
        }

        private void Start()
        {
            if (_autoStartCalibrationOnAwake && _calibration != null && !IsCalibrated)
            {
                _calibration.BeginCalibration();
            }
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                _poseFusion?.ResetFilter();
            }
        }

        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Time.unscaledDeltaTime;

            ArSessionTrackingMode sessionMode = ReadArSessionTrackingMode(out string notTrackingLabel);
            bool poseValid = TryReadArCoreLocalPose(sessionMode, out RigidPose localPose);
            SensorSample sensorSample = _sensorProvider != null ? _sensorProvider.LatestSample : default;

            _poseFusion?.UpdatePose(localPose, poseValid, sensorSample, now, dt);

            _confidence?.Evaluate(
                currentTimeSeconds: now,
                deltaSeconds: dt,
                isCalibrated: IsCalibrated,
                hasValidFusedPose: _poseFusion != null && _poseFusion.HasValidPose,
                sessionMode: sessionMode,
                notTrackingReasonLabel: notTrackingLabel,
                lastMarkerTimestamp: _markerTracking != null ? _markerTracking.LastValidObservationTimestamp : -1.0,
                activeMarkerCount: _markerTracking != null ? _markerTracking.ActiveMarkerCount : 0,
                occludedMarkerCount: _markerTracking != null ? _markerTracking.OccludedMarkerCount : 0,
                ambientBrightness: _latestAmbientBrightness,
                hasAmbientBrightness: _hasAmbientBrightness,
                isExcessiveMotion: sensorSample.IsExcessiveMotion,
                lastDriftMeters: _lastDriftMeters,
                lastDriftDegrees: _lastDriftDegrees);

            bool combatNow = IsCombatAllowed;
            if (combatNow != _lastCombatAllowed)
            {
                _lastCombatAllowed = combatNow;
                CombatAvailabilityChanged?.Invoke(combatNow, _confidence?.StatusMessage ?? string.Empty);
            }

            _publishTimer += dt;
            if (_publishTimer >= _diagnosticsPublishIntervalSeconds)
            {
                _publishTimer = 0f;
                PublishDiagnostics(now, sessionMode, notTrackingLabel);
            }
        }

        public void Configure(
            TrackingSettings settings,
            IArenaCoordinateSystem coordinateSystem,
            IMarkerTrackingService markerTracking,
            IMarkerPoseEstimator poseEstimator,
            ISensorProvider sensorProvider,
            IPoseFusionService poseFusion,
            ITrackingConfidenceService confidence,
            IArenaCalibrationService calibration)
        {
            UnsubscribeEvents();
            _trackingSettings = settings;
            _coordinateSystem = coordinateSystem;
            _markerTracking = markerTracking;
            _poseEstimator = poseEstimator;
            _sensorProvider = sensorProvider;
            _poseFusion = poseFusion;
            _confidence = confidence;
            _calibration = calibration;

            if (isActiveAndEnabled)
            {
                SubscribeEvents();
            }
        }

        public void StartCalibration()
        {
            _lastDriftMeters = 0f;
            _lastDriftDegrees = 0f;
            _calibration?.BeginCalibration();
        }

        public void TriggerRecalibration()
        {
            _lastDriftMeters = 0f;
            _lastDriftDegrees = 0f;
            _poseFusion?.ResetFilter();
            _calibration?.TriggerRecalibration();
        }

        /// <summary>
        /// Allows automated tests to feed ambient brightness without hardware light estimation.
        /// </summary>
        public void SetAmbientBrightnessOverride(float brightness)
        {
            _latestAmbientBrightness = Mathf.Clamp01(brightness);
            _hasAmbientBrightness = true;
        }

        private void HandleMarkerObserved(MarkerObservation observation)
        {
            // When already calibrated (and not mid-recalibration), use new marker observations for drift validation & gentle correction.
            if (!IsCalibrated ||
                (_calibration != null && _calibration.IsCalibrating) ||
                Time.frameCount == _lastCalibrationCompleteFrame)
            {
                return;
            }

            if (_poseEstimator == null || _coordinateSystem == null)
            {
                return;
            }

            double now = observation.TimestampSeconds > 0 ? observation.TimestampSeconds : Time.realtimeSinceStartupAsDouble;
            if (!_poseEstimator.TryEstimateAlignment(observation, now, out RigidPose candidate, out float quality) ||
                quality < 0.35f)
            {
                return;
            }

            bool withinThreshold = _poseEstimator.ValidateResidual(
                _coordinateSystem.AlignmentTransform,
                candidate,
                out float transError,
                out float yawError);

            _lastDriftMeters = transError;
            _lastDriftDegrees = yawError;

            if (withinThreshold)
            {
                TrackingQualityPolicy policy = _trackingSettings != null
                    ? _trackingSettings.Policy
                    : new TrackingQualityPolicy();
                float gain = policy.DriftCorrectionGain * quality;
                _coordinateSystem.ApplyBoundedDriftCorrection(candidate, gain, gain);
            }
            else
            {
                Debug.LogWarning($"[ARTrackingManager] High arena drift detected on '{observation.MarkerId}': Δp={transError:F2}m, Δθ={yawError:F1}°. Recalibration required.");
            }
        }

        private void HandleCalibrationCompleted(RigidPose consensusAlignment)
        {
            _lastCalibrationCompleteFrame = Time.frameCount;
            _lastDriftMeters = 0f;
            _lastDriftDegrees = 0f;
            Debug.Log($"[ARTrackingManager] Arena calibration locked: {consensusAlignment}");
        }

        private void HandleCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            if (args.lightEstimation.averageBrightness.HasValue)
            {
                _latestAmbientBrightness = args.lightEstimation.averageBrightness.Value;
                _hasAmbientBrightness = true;
            }
        }

        private void ConfigureLightEstimationForLowLightDetection()
        {
            if (_arCameraManager == null)
            {
                return;
            }

            _arCameraManager.requestedLightEstimation = LightEstimation.AmbientIntensity;
        }

        private ArSessionTrackingMode ReadArSessionTrackingMode(out string notTrackingReasonLabel)
        {
            notTrackingReasonLabel = ARSession.notTrackingReason.ToString();

#if UNITY_EDITOR
            // Allow Editor PlayMode inspection when no AR subsystem loader is running.
            if (_arCameraManager == null || _arCameraManager.subsystem == null)
            {
                notTrackingReasonLabel = "EditorSimulatedVIO";
                return ArSessionTrackingMode.Tracking;
            }
#endif

            return ARSession.state switch
            {
                ARSessionState.SessionTracking => ArSessionTrackingMode.Tracking,
                ARSessionState.SessionInitializing => ArSessionTrackingMode.Initializing,
                ARSessionState.CheckingAvailability => ArSessionTrackingMode.Initializing,
                ARSessionState.Installing => ArSessionTrackingMode.Initializing,
                ARSessionState.NeedsInstall => ArSessionTrackingMode.Unsupported,
                ARSessionState.Unsupported => ArSessionTrackingMode.Unsupported,
                ARSessionState.Ready => ARSessionTrackingMode.Limited,
                _ => ArSessionTrackingMode.Lost
            };
        }

        private bool TryReadArCoreLocalPose(ArSessionTrackingMode sessionMode, out RigidPose localPose)
        {
            if (_trackedCamera == null)
            {
                localPose = RigidPose.Identity;
                return false;
            }

            if (sessionMode == ArSessionTrackingMode.Lost ||
                sessionMode == ArSessionTrackingMode.Unsupported ||
                sessionMode == ArSessionTrackingMode.None)
            {
                localPose = RigidPose.Identity;
                return false;
            }

            localPose = UnityPoseConversion.ToCore(_trackedCamera.transform);
            return localPose.IsValid();
        }

        private void PublishDiagnostics(double now, ArSessionTrackingMode sessionMode, string notTrackingLabel)
        {
            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();

            double lastMarkerTs = _markerTracking != null ? _markerTracking.LastValidObservationTimestamp : -1.0;
            float markerAge = lastMarkerTs >= 0.0 ? (float)Math.Max(0.0, now - lastMarkerTs) : -1f;

            var snapshot = new TrackingDiagnosticsSnapshot
            {
                LocalPose = _poseFusion != null ? _poseFusion.FusedLocalPose : RigidPose.Identity,
                ArenaPose = _poseFusion != null ? _poseFusion.FusedArenaPose : RigidPose.Identity,
                AlignmentTransform = _coordinateSystem != null ? _coordinateSystem.AlignmentTransform : RigidPose.Identity,
                IsCalibrated = IsCalibrated,
                IsCombatAllowed = IsCombatAllowed,
                Confidence01 = _confidence != null ? _confidence.Confidence01 : 0f,
                HealthState = _confidence != null ? _confidence.HealthState : TrackingHealthState.Uninitialized,
                DegradationFlags = _confidence != null ? _confidence.ActiveFlags : TrackingDegradationFlags.Uncalibrated,
                SessionMode = sessionMode,
                NotTrackingReasonLabel = notTrackingLabel,
                LastMarkerId = _markerTracking != null ? _markerTracking.LastDetectedMarkerId : string.Empty,
                SecondsSinceLastMarker = markerAge,
                ActiveMarkerCount = _markerTracking != null ? _markerTracking.ActiveMarkerCount : 0,
                OccludedMarkerCount = _markerTracking != null ? _markerTracking.OccludedMarkerCount : 0,
                AmbientBrightness = _latestAmbientBrightness,
                IsLowLight = _hasAmbientBrightness && _latestAmbientBrightness < policy.MinLightingBrightness,
                IsCalibrating = _calibration != null && _calibration.IsCalibrating,
                CalibrationProgress01 = _calibration != null ? _calibration.Progress01 : 0f,
                CalibrationSampleCount = _calibration != null ? _calibration.AcceptedSampleCount : 0,
                IsUwbAvailable = _sensorProvider != null && _sensorProvider.IsUwbAvailable,
                LastDriftMeters = _lastDriftMeters,
                LastDriftDegrees = _lastDriftDegrees,
                StatusMessage = _confidence != null ? _confidence.StatusMessage : string.Empty
            };

            CurrentDiagnostics = snapshot;
            DiagnosticsUpdated?.Invoke(snapshot);
        }

        private void LoadDefaultSettingsIfMissing()
        {
            if (_trackingSettings == null)
            {
                _trackingSettings = Resources.Load<TrackingSettings>("DefaultTrackingSettings");
            }

            if (_trackingSettings == null)
            {
                _trackingSettings = TrackingSettings.CreateRuntimeDefault();
            }
        }

        private void ApplySettingsToSubsystems()
        {
            _markerPoseEstimator?.Configure(_trackingSettings);
            _sensorManager?.Configure(_trackingSettings);
            _poseFusionManager?.Configure(_trackingSettings, _coordinateSystem);
            _confidenceManager?.Configure(_trackingSettings);
            _calibrationManager?.Configure(_trackingSettings, _markerTracking, _poseEstimator, _coordinateSystem);
        }

        private void ResolveDependencies()
        {
            if (_arCameraManager == null)
            {
                _arCameraManager = FindFirstObjectByType<ARCameraManager>();
            }

            if (_trackedCamera == null && _arCameraManager != null)
            {
                _trackedCamera = _arCameraManager.GetComponent<UnityEngine.Camera>();
            }

            if (_coordinateSystem == null)
            {
                if (_arenaCoordinateSystem == null) _arenaCoordinateSystem = GetComponentInChildren<ArenaCoordinateSystem>() ?? FindFirstObjectByType<ArenaCoordinateSystem>();
                _coordinateSystem = _arenaCoordinateSystem;
            }

            if (_markerTracking == null)
            {
                if (_markerTrackingManager == null) _markerTrackingManager = GetComponentInChildren<MarkerTrackingManager>() ?? FindFirstObjectByType<MarkerTrackingManager>();
                _markerTracking = _markerTrackingManager;
            }

            if (_poseEstimator == null)
            {
                if (_markerPoseEstimator == null) _markerPoseEstimator = GetComponentInChildren<MarkerPoseEstimator>() ?? FindFirstObjectByType<MarkerPoseEstimator>();
                _poseEstimator = _markerPoseEstimator;
            }

            if (_sensorProvider == null)
            {
                if (_sensorManager == null) _sensorManager = GetComponentInChildren<SensorManager>() ?? FindFirstObjectByType<SensorManager>();
                _sensorProvider = _sensorManager;
            }

            if (_poseFusion == null)
            {
                if (_poseFusionManager == null) _poseFusionManager = GetComponentInChildren<PoseFusionManager>() ?? FindFirstObjectByType<PoseFusionManager>();
                _poseFusion = _poseFusionManager;
            }

            if (_confidence == null)
            {
                if (_confidenceManager == null) _confidenceManager = GetComponentInChildren<TrackingConfidenceManager>() ?? FindFirstObjectByType<TrackingConfidenceManager>();
                _confidence = _confidenceManager;
            }

            if (_calibration == null)
            {
                if (_calibrationManager == null) _calibrationManager = GetComponentInChildren<ArenaCalibrationManager>() ?? FindFirstObjectByType<ArenaCalibrationManager>();
                _calibration = _calibrationManager;
            }
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed)
            {
                return;
            }

            if (_arCameraManager != null)
            {
                _arCameraManager.frameReceived += HandleCameraFrameReceived;
            }

            if (_markerTracking != null)
            {
                _markerTracking.MarkerObserved += HandleMarkerObserved;
            }

            if (_calibration != null)
            {
                _calibration.CalibrationCompleted += HandleCalibrationCompleted;
            }

            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed)
            {
                return;
            }

            if (_arCameraManager != null)
            {
                _arCameraManager.frameReceived -= HandleCameraFrameReceived;
            }

            if (_markerTracking != null)
            {
                _markerTracking.MarkerObserved -= HandleMarkerObserved;
            }

            if (_calibration != null)
            {
                _calibration.CalibrationCompleted -= HandleCalibrationCompleted;
            }

            _eventsSubscribed = false;
        }
    }
}
