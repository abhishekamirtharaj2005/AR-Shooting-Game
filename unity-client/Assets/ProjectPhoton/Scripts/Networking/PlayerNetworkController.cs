using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Tracking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Coordinates one networked player entity (local or remote): binds NetworkPlayerState,
    /// NetworkPoseSync, immediate combat event submission (intent-only, never damage!),
    /// and graceful disconnect/rejoin visibility handling.
    /// </summary>
    [RequireComponent(typeof(NetworkPlayerState))]
    [RequireComponent(typeof(NetworkPoseSync))]
    public class PlayerNetworkController : MonoBehaviour
    {
        [SerializeField] private NetworkPlayerState _playerState;
        [SerializeField] private NetworkPoseSync _poseSync;
        [SerializeField] private GameObject _remoteAvatarVisual;

        private INetworkManagerService _networkManager;
        private bool _isLocalPlayer;

        public NetworkPlayerState PlayerState => _playerState;
        public NetworkPoseSync PoseSync => _poseSync;
        public string PlayerId => _playerState != null ? _playerState.PlayerId : string.Empty;
        public bool IsLocalPlayer => _isLocalPlayer;

        private void Awake()
        {
            if (_playerState == null) _playerState = GetComponent<NetworkPlayerState>();
            if (_poseSync == null) _poseSync = GetComponent<NetworkPoseSync>();
        }

        public void Initialize(
            PlayerNetworkSnapshot initialSnapshot,
            bool isLocalPlayer,
            NetworkConfiguration config,
            INetworkManagerService networkManager,
            INetworkTransport transport,
            IARTrackingService trackingService,
            IArenaCoordinateSystem coordinateSystem)
        {
            _isLocalPlayer = isLocalPlayer;
            _networkManager = networkManager;

            if (_playerState == null) _playerState = GetComponent<NetworkPlayerState>();
            if (_poseSync == null) _poseSync = GetComponent<NetworkPoseSync>();

            _playerState.ApplySnapshot(initialSnapshot);
            _poseSync.Configure(
                config,
                initialSnapshot.PlayerId,
                isLocalPlayer,
                transport,
                trackingService,
                coordinateSystem,
                _remoteAvatarVisual != null ? _remoteAvatarVisual.transform : transform);

            UpdateRemoteVisibility(initialSnapshot);
        }

        public void ApplyAuthoritativeSnapshot(PlayerNetworkSnapshot snapshot)
        {
            if (_playerState == null || !_playerState.ApplySnapshot(snapshot))
            {
                return;
            }

            if (!_isLocalPlayer && snapshot.IsConnected && snapshot.IsCalibrated)
            {
                _poseSync?.PushRemotePoseSample(new PoseSyncSample
                {
                    PlayerId = snapshot.PlayerId,
                    ArenaPosition = snapshot.ArenaPosition,
                    ArenaRotation = snapshot.ArenaRotation,
                    TrackingStatus = snapshot.TrackingStatus,
                    IsCalibrated = snapshot.IsCalibrated,
                    IsCombatAllowed = snapshot.IsCombatAllowed,
                    TimestampSeconds = snapshot.ServerTimestampSeconds,
                    SequenceNumber = snapshot.SequenceNumber
                });
            }

            UpdateRemoteVisibility(snapshot);
        }

        /// <summary>
        /// Submits local player's fire intent in Shared Arena Coordinates.
        /// Never reports client-calculated hit results or damage.
        /// </summary>
        public void SubmitFireIntent(string weaponId, Vec3 arenaOrigin, Vec3 arenaDirection)
        {
            if (!_isLocalPlayer || _networkManager == null)
            {
                return;
            }

            if (!arenaOrigin.IsFinite || !arenaDirection.IsFinite)
            {
                return;
            }

            _networkManager.SubmitCombatEvent(new NetworkCombatEvent
            {
                EventId = Guid.NewGuid().ToString("N"),
                EventType = NetworkCombatEventType.FireIntent,
                SourcePlayerId = PlayerId,
                WeaponId = weaponId ?? string.Empty,
                ArenaOrigin = arenaOrigin,
                ArenaDirection = arenaDirection
            });
        }

        private void UpdateRemoteVisibility(PlayerNetworkSnapshot snapshot)
        {
            if (_remoteAvatarVisual != null)
            {
                _remoteAvatarVisual.SetActive(!_isLocalPlayer && snapshot.IsConnected && snapshot.IsAlive);
            }
        }
    }
}
