using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Optional Ultra-Wideband (UWB) hardware extension hook for future anchor-based ranging fusion.
    /// </summary>
    public interface IUwbRangingProvider
    {
        bool IsAvailable { get; }
        bool IsRangingActive { get; }
        event Action<UwbRangeMeasurement> MeasurementReceived;

        void StartRanging();
        void StopRanging();
    }

    /// <summary>
    /// Validated rigid coordinate transformation between device-local AR space and shared arena space.
    /// </summary>
    public interface IArenaCoordinateSystem
    {
        bool IsCalibrated { get; }
        RigidPose AlignmentTransform { get; }
        event Action<RigidPose> AlignmentChanged;
        event Action AlignmentInvalidated;

        bool TrySetAlignment(RigidPose arenaFromLocal);
        bool ApplyBoundedDriftCorrection(RigidPose targetArenaFromLocal, float positionGain, float rotationGain);
        bool TryTransformPoseToArena(RigidPose localPose, out RigidPose arenaPose);
        bool TryTransformPoseToLocal(RigidPose arenaPose, out RigidPose localPose);
        bool TryTransformPointToArena(Vec3 localPoint, out Vec3 arenaPoint);
        bool TryTransformPointToLocal(Vec3 arenaPoint, out Vec3 localPoint);
        void InvalidateAlignment();
    }

    public interface IMarkerPoseEstimator
    {
        void SetReferenceMarkers(IEnumerable<MarkerReferenceDefinition> markers);
        bool TryGetReferenceMarker(string markerId, out MarkerReferenceDefinition definition);
        bool TryEstimateAlignment(
            MarkerObservation observation,
            double currentTimeSeconds,
            out RigidPose candidateArenaFromLocal,
            out float qualityScore01);
        bool ValidateResidual(
            RigidPose currentAlignment,
            RigidPose candidateAlignment,
            out float translationErrorMeters,
            out float yawErrorDegrees);
    }

    public interface IMarkerTrackingService
    {
        int ActiveMarkerCount { get; }
        int OccludedMarkerCount { get; }
        string LastDetectedMarkerId { get; }
        double LastValidObservationTimestamp { get; }

        event Action<MarkerObservation> MarkerObserved;
        event Action<string> MarkerOccludedOrLost;

        IReadOnlyCollection<MarkerObservation> GetActiveObservations();
        void InjectSyntheticObservation(MarkerObservation observation);
        void ClearObservations();
    }

    public interface ISensorProvider
    {
        SensorSample LatestSample { get; }
        bool HasGyroscope { get; }
        bool HasAccelerometer { get; }
        bool HasAttitudeSensor { get; }
        bool IsUwbAvailable { get; }

        void SetSensorsEnabled(bool enabled);
    }

    public interface IPoseFusionService
    {
        RigidPose FusedLocalPose { get; }
        RigidPose FusedArenaPose { get; }
        bool HasValidPose { get; }

        void ResetFilter();
        bool UpdatePose(
            RigidPose arCoreLocalPose,
            bool arCorePoseValid,
            SensorSample sensorSample,
            double currentTimeSeconds,
            float deltaSeconds);
    }

    public interface ITrackingConfidenceService
    {
        float Confidence01 { get; }
        TrackingHealthState HealthState { get; }
        TrackingDegradationFlags ActiveFlags { get; }
        bool IsCombatAllowed { get; }
        string StatusMessage { get; }

        void Evaluate(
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
            float lastDriftDegrees);
    }

    public interface IArenaCalibrationService
    {
        bool IsCalibrating { get; }
        float Progress01 { get; }
        int AcceptedSampleCount { get; }

        event Action CalibrationStarted;
        event Action<RigidPose> CalibrationCompleted;
        event Action<string> CalibrationFailed;

        void BeginCalibration();
        void TriggerRecalibration();
        void CancelCalibration();
    }

    /// <summary>
    /// Top-level spatial tracking service contract consumed by GameManager, Combat, Networking, and UI.
    /// </summary>
    public interface IARTrackingService
    {
        TrackingDiagnosticsSnapshot CurrentDiagnostics { get; }
        bool IsCombatAllowed { get; }
        bool IsCalibrated { get; }
        RigidPose CurrentArenaPose { get; }

        event Action<TrackingDiagnosticsSnapshot> DiagnosticsUpdated;
        event Action<bool, string> CombatAvailabilityChanged;

        void StartCalibration();
        void TriggerRecalibration();
    }
}
