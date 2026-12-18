using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Fuses ARCore 6DoF visual-inertial pose (primary continuous source between marker observations)
    /// with high-frequency IMU gyroscope deltas and the validated ArenaCoordinateSystem transform.
    /// </summary>
    public class PoseFusionManager : MonoBehaviour, IPoseFusionService
    {
        [SerializeField] private TrackingSettings _trackingSettings;
        [SerializeField] private ArenaCoordinateSystem _arenaCoordinateSystem;

        private PoseFilterCore _filter;
        private IArenaCoordinateSystem _coordinateSystem;
        private RigidPose _fusedArenaPose = RigidPose.Identity;
        private bool _hasValidArenaPose;

        public RigidPose FusedLocalPose => _filter != null ? _filter.FilteredLocalPose : RigidPose.Identity;
        public RigidPose FusedArenaPose => _hasValidArenaPose ? _fusedArenaPose : RigidPose.Identity;
        public bool HasValidPose => _filter != null && _filter.HasValidPose;
        public bool HasValidArenaPose => _hasValidArenaPose;

        private void Awake()
        {
            if (_arenaCoordinateSystem == null)
            {
                _arenaCoordinateSystem = FindFirstObjectByType<ArenaCoordinateSystem>();
            }

            _coordinateSystem ??= _arenaCoordinateSystem;
            InitializeFilter();
        }

        public void Configure(TrackingSettings settings, IArenaCoordinateSystem coordinateSystem)
        {
            _trackingSettings = settings;
            _coordinateSystem = coordinateSystem;
            InitializeFilter();
        }

        public void ResetFilter()
        {
            _filter?.Reset();
            _fusedArenaPose = RigidPose.Identity;
            _hasValidArenaPose = false;
        }

        public bool UpdatePose(
            RigidPose arCoreLocalPose,
            bool arCorePoseValid,
            SensorSample sensorSample,
            double currentTimeSeconds,
            float deltaSeconds)
        {
            EnsureFilter();
            bool validLocal = _filter.Update(arCoreLocalPose, arCorePoseValid, sensorSample, deltaSeconds);
            if (!validLocal)
            {
                _hasValidArenaPose = false;
                return false;
            }

            if (_coordinateSystem != null &&
                _coordinateSystem.TryTransformPoseToArena(_filter.FilteredLocalPose, out RigidPose arenaPose))
            {
                _fusedArenaPose = arenaPose;
                _hasValidArenaPose = true;
            }
            else
            {
                _fusedArenaPose = RigidPose.Identity;
                _hasValidArenaPose = false;
            }

            return true;
        }

        private void InitializeFilter()
        {
            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();
            _filter = new PoseFilterCore(policy);
        }

        private void EnsureFilter()
        {
            if (_filter == null)
            {
                InitializeFilter();
            }
        }
    }
}
