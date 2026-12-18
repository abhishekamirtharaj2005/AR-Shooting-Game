using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Tracking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Synchronizes player poses in Shared Arena Coordinates at a configurable 15-20 Hz cadence
    /// for local players, and smoothly interpolates remote players with bounded extrapolation.
    /// </summary>
    public class NetworkPoseSync : MonoBehaviour
    {
        [SerializeField] private NetworkConfiguration _networkConfig;
        [SerializeField] private bool _isLocalPlayer;
        [SerializeField] private Transform _remoteVisualRoot;

        private INetworkTransport _transport;
        private IARTrackingService _trackingService;
        private IArenaCoordinateSystem _coordinateSystem;
        private PoseRateLimiter _rateLimiter;
        private RemotePoseInterpolator _interpolator;
        private string _playerId = string.Empty;
        private uint _localSequence;

        public RigidPose LatestInterpolatedArenaPose { get; private set; } = RigidPose.Identity;
        public bool HasRemoteInterpolatedPose { get; private set; }

        private void Awake()
        {
            InitializeSyncHelpers();
        }

        private void Update()
        {
            if (_isLocalPlayer)
            {
                TryTransmitLocalPose();
            }
            else
            {
                UpdateRemoteInterpolation();
            }
        }

        public void Configure(
            NetworkConfiguration config,
            string playerId,
            bool isLocalPlayer,
            INetworkTransport transport,
            IARTrackingService trackingService,
            IArenaCoordinateSystem coordinateSystem,
            Transform remoteVisualRoot = null)
        {
            _networkConfig = config;
            _playerId = playerId ?? string.Empty;
            _isLocalPlayer = isLocalPlayer;
            _transport = transport;
            _trackingService = trackingService;
            _coordinateSystem = coordinateSystem;
            if (remoteVisualRoot != null)
            {
                _remoteVisualRoot = remoteVisualRoot;
            }

            InitializeSyncHelpers();
        }

        public bool PushRemotePoseSample(PoseSyncSample sample)
        {
            InitializeSyncHelpersIfNeeded();
            return _interpolator.PushSample(sample);
        }

        public void TryTransmitLocalPose()
        {
            if (!_isLocalPlayer || _transport == null || _trackingService == null ||
                _transport.ConnectionState != NetworkConnectionState.Connected ||
                string.IsNullOrWhiteSpace(_playerId))
            {
                return;
            }

            InitializeSyncHelpersIfNeeded();
            double now = _transport.ServerTimeSeconds;
            if (!_rateLimiter.ShouldSend(now))
            {
                return;
            }

            TrackingDiagnosticsSnapshot diag = _trackingService.CurrentDiagnostics;
            if (!diag.IsCalibrated || !diag.ArenaPose.IsValid())
            {
                return; // Never transmit uncalibrated device-local coordinates as arena poses!
            }

            var sample = new PoseSyncSample
            {
                PlayerId = _playerId,
                ArenaPosition = diag.ArenaPose.Position,
                ArenaRotation = diag.ArenaPose.Rotation.Normalized(),
                TrackingStatus = diag.HealthState,
                IsCalibrated = diag.IsCalibrated,
                IsCombatAllowed = diag.IsCombatAllowed,
                TimestampSeconds = now,
                SequenceNumber = ++_localSequence
            };

            _transport.SendPoseSample(sample);
        }

        public void UpdateRemoteInterpolation()
        {
            if (_isLocalPlayer || _interpolator == null)
            {
                return;
            }

            double serverNow = _transport != null ? _transport.ServerTimeSeconds : Time.realtimeSinceStartupAsDouble;
            if (!_interpolator.TrySampleInterpolatedPose(serverNow, out RigidPose arenaPose))
            {
                HasRemoteInterpolatedPose = false;
                return;
            }

            LatestInterpolatedArenaPose = arenaPose;
            HasRemoteInterpolatedPose = true;

            if (_remoteVisualRoot != null &&
                _coordinateSystem != null &&
                _coordinateSystem.TryTransformPoseToLocal(arenaPose, out RigidPose localPose))
            {
                _remoteVisualRoot.SetPositionAndRotation(
                    UnityPoseConversion.ToUnity(localPose.Position),
                    UnityPoseConversion.ToUnity(localPose.Rotation));
            }
        }

        public void ClearInterpolationBuffer()
        {
            _interpolator?.Clear();
            HasRemoteInterpolatedPose = false;
        }

        private void InitializeSyncHelpers()
        {
            NetworkConfigData data = _networkConfig != null ? _networkConfig.Data : new NetworkConfigData();
            data.ValidateAndClamp();

            _rateLimiter = new PoseRateLimiter(data.PoseSyncRateHz);
            _interpolator = new RemotePoseInterpolator(
                data.RemoteInterpolationBackTimeSeconds,
                data.MaxExtrapolationSeconds);
        }

        private void InitializeSyncHelpersIfNeeded()
        {
            if (_rateLimiter == null || _interpolator == null)
            {
                InitializeSyncHelpers();
            }
        }
    }
}
