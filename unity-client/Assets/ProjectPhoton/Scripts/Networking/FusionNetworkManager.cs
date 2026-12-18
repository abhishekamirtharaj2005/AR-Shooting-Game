using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ProjectPhoton.Core.Networking;
using UnityEngine;
#if PHOTON_FUSION_2
using Fusion;
using Fusion.Photon.Realtime;
using Fusion.Sockets;
using UnityEngine.SceneManagement;
#endif

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Photon Fusion 2 Client-Server transport adapter implementing INetworkTransport.
    /// - Local testing: GameMode.Server on laptop/mini-PC + GameMode.Client on Android phones.
    /// - Internet: cloud-hosted dedicated Unity server build (GameMode.Server) + mobile Clients.
    /// Note: Photon Cloud is NOT treated as automatic dedicated game server hosting.
    /// Define scripting symbol PHOTON_FUSION_2 after importing the Photon Fusion 2 SDK package.
    /// </summary>
    public class FusionNetworkManager : MonoBehaviour, INetworkTransport
#if PHOTON_FUSION_2
        , INetworkRunnerCallbacks
#endif
    {
        [Header("Session Binding")]
        [SerializeField] private NetworkSessionManager _sessionManager;

        private NetworkConnectionState _connectionState = NetworkConnectionState.Disconnected;
        private NetworkPeerRole _role = NetworkPeerRole.Client;
        private string _activeRoomCode = string.Empty;

#if PHOTON_FUSION_2
        private NetworkRunner _runner;
        private readonly Dictionary<string, PlayerRef> _peerKeyToPlayerRef = new Dictionary<string, PlayerRef>(StringComparer.Ordinal);
        private static readonly ReliableKey PoseStreamKey = ReliableKey.FromInts(1, 0, 0, 0);
        private static readonly ReliableKey CombatEventStreamKey = ReliableKey.FromInts(2, 0, 0, 0);
        private static readonly ReliableKey PlayerSnapshotStreamKey = ReliableKey.FromInts(3, 0, 0, 0);

        public bool IsSdkAvailable => true;
        public double ServerTimeSeconds => _runner != null ? _runner.SimulationTime : Time.realtimeSinceStartupAsDouble;
        public float LocalRttMs => _runner != null && _runner.IsRunning
            ? (float)(_runner.GetPlayerRtt(PlayerRef.None) * 1000.0)
            : -1f;
#else
        public bool IsSdkAvailable => false;
        public double ServerTimeSeconds => Time.realtimeSinceStartupAsDouble;
        public float LocalRttMs => -1f;
#endif

        public NetworkConnectionState ConnectionState => _connectionState;
        public NetworkPeerRole Role => _role;
        public string ActiveRoomCode => _activeRoomCode;

        public event Action<NetworkConnectionState> ConnectionStateChanged;
        public event Action<string, string> PlayerPeerConnected;
        public event Action<string> PlayerPeerDisconnected;
        public event Action<PoseSyncSample> PoseSampleReceived;
        public event Action<PlayerNetworkSnapshot> PlayerSnapshotReceived;
        public event Action<NetworkCombatEvent> CombatEventReceived;
        public event Action<string> TransportError;

        public void SetSessionManager(NetworkSessionManager sessionManager)
        {
            _sessionManager = sessionManager;
        }

        public async Task<bool> StartDedicatedServerAsync(MatchSessionRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null || request.Endpoint == null)
            {
                RaiseError("MatchSessionRequest and Endpoint are required.");
                return false;
            }

            _role = NetworkPeerRole.DedicatedServer;
            _activeRoomCode = request.RoomCode;

#if PHOTON_FUSION_2
            SetConnectionState(NetworkConnectionState.Connecting);
            CleanupRunner();

            _runner = gameObject.AddComponent<NetworkRunner>();
            _runner.ProvideInput = false; // Dedicated server does not provide local player input.
            _runner.AddCallbacks(this);

            NetAddress bindAddress = NetAddress.CreateFromIpPort(request.Endpoint.BindAddress, request.Endpoint.ServerPort);
            var startArgs = new StartGameArgs
            {
                GameMode = GameMode.Server,
                SessionName = request.RoomCode,
                PlayerCount = request.MaxPlayers,
                Address = bindAddress,
                Scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex),
                SceneManager = gameObject.GetComponent<NetworkSceneManagerDefault>() ?? gameObject.AddComponent<NetworkSceneManagerDefault>()
            };

            if (request.Endpoint.UsePhotonSessionRouting && !string.IsNullOrWhiteSpace(request.Endpoint.ServerAddress))
            {
                startArgs.CustomPublicAddress = NetAddress.CreateFromIpPort(request.Endpoint.ServerAddress, request.Endpoint.ServerPort);
            }

            StartGameResult result = await _runner.StartGame(startArgs);
            if (!result.Ok)
            {
                RaiseError($"Fusion dedicated server failed to start: {result.ShutdownReason} ({result.ErrorMessage})");
                SetConnectionState(NetworkConnectionState.Failed);
                return false;
            }

            SetConnectionState(NetworkConnectionState.Connected);
            return true;
#else
            await Task.CompletedTask;
            RaiseError("Photon Fusion 2 SDK is not imported or PHOTON_FUSION_2 scripting define is missing. See docs/MULTIPLAYER_SETUP.md.");
            SetConnectionState(NetworkConnectionState.Failed);
            return false;
#endif
        }

        public async Task<bool> ConnectClientAsync(MatchSessionRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null || request.Endpoint == null || request.Handshake == null)
            {
                RaiseError("MatchSessionRequest, Endpoint, and Handshake are required to connect as client.");
                return false;
            }

            _role = NetworkPeerRole.Client;
            _activeRoomCode = request.RoomCode;

#if PHOTON_FUSION_2
            SetConnectionState(NetworkConnectionState.Connecting);
            CleanupRunner();

            _runner = gameObject.AddComponent<NetworkRunner>();
            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);

            var startArgs = new StartGameArgs
            {
                GameMode = GameMode.Client,
                SessionName = request.RoomCode,
                ConnectionToken = request.Handshake.ToUtf8Bytes(),
                SceneManager = gameObject.GetComponent<NetworkSceneManagerDefault>() ?? gameObject.AddComponent<NetworkSceneManagerDefault>()
            };

            if (!request.Endpoint.UsePhotonSessionRouting)
            {
                // Direct connection to dedicated server IP:Port (local Wi-Fi mini-PC/laptop or cloud VM/container).
                startArgs.Address = NetAddress.CreateFromIpPort(request.Endpoint.ServerAddress, request.Endpoint.ServerPort);
            }

            if (!string.IsNullOrWhiteSpace(request.Handshake.AuthToken))
            {
                var authValues = new AuthenticationValues
                {
                    AuthType = CustomAuthenticationType.Custom,
                    UserId = request.Handshake.PlayerId
                };
                authValues.AddAuthParameter("token", request.Handshake.AuthToken);
                startArgs.AuthValues = authValues;
            }

            StartGameResult result = await _runner.StartGame(startArgs);
            if (!result.Ok)
            {
                RaiseError($"Fusion client failed to connect: {result.ShutdownReason} ({result.ErrorMessage})");
                SetConnectionState(NetworkConnectionState.Failed);
                return false;
            }

            SetConnectionState(NetworkConnectionState.Connected);
            return true;
#else
            await Task.CompletedTask;
            RaiseError("Photon Fusion 2 SDK is not imported or PHOTON_FUSION_2 scripting define is missing. See docs/MULTIPLAYER_SETUP.md.");
            SetConnectionState(NetworkConnectionState.Failed);
            return false;
#endif
        }

        public async Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
#if PHOTON_FUSION_2
            SetConnectionState(NetworkConnectionState.ShuttingDown);
            if (_runner != null)
            {
                await _runner.Shutdown();
                CleanupRunner();
            }
            _peerKeyToPlayerRef.Clear();
#else
            await Task.CompletedTask;
#endif
            _activeRoomCode = string.Empty;
            SetConnectionState(NetworkConnectionState.Disconnected);
        }

        public void SendPoseSample(PoseSyncSample sample)
        {
#if PHOTON_FUSION_2
            if (_runner == null || !_runner.IsRunning)
            {
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new SerializedPosePacket(sample)));
            if (_role == NetworkPeerRole.DedicatedServer)
            {
                foreach (PlayerRef peer in _runner.ActivePlayers)
                {
                    _runner.SendReliableDataToPlayer(peer, PoseStreamKey, bytes);
                }
            }
            else
            {
                _runner.SendReliableDataToServer(PoseStreamKey, bytes);
            }
#endif
        }

        public void SendCombatEvent(NetworkCombatEvent combatEvent)
        {
#if PHOTON_FUSION_2
            if (_runner == null || !_runner.IsRunning)
            {
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new SerializedCombatEventPacket(combatEvent)));
            if (_role == NetworkPeerRole.DedicatedServer)
            {
                foreach (PlayerRef peer in _runner.ActivePlayers)
                {
                    _runner.SendReliableDataToPlayer(peer, CombatEventStreamKey, bytes);
                }
            }
            else
            {
                _runner.SendReliableDataToServer(CombatEventStreamKey, bytes);
            }
#endif
        }

        public void BroadcastPlayerSnapshot(PlayerNetworkSnapshot snapshot)
        {
#if PHOTON_FUSION_2
            if (_runner == null || !_runner.IsRunning || _role != NetworkPeerRole.DedicatedServer)
            {
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(snapshot));
            foreach (PlayerRef peer in _runner.ActivePlayers)
            {
                _runner.SendReliableDataToPlayer(peer, PlayerSnapshotStreamKey, bytes);
            }
#endif
        }

        private void SetConnectionState(NetworkConnectionState next)
        {
            if (_connectionState == next)
            {
                return;
            }

            _connectionState = next;
            ConnectionStateChanged?.Invoke(_connectionState);
        }

        private void RaiseError(string message)
        {
            Debug.LogError($"[FusionNetworkManager] {message}");
            TransportError?.Invoke(message);
        }

#if PHOTON_FUSION_2
        private void CleanupRunner()
        {
            if (_runner != null)
            {
                _runner.RemoveCallbacks(this);
                Destroy(_runner);
                _runner = null;
            }
        }

        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            if (!ConnectionHandshakePayload.TryParse(token, out ConnectionHandshakePayload handshake))
            {
                request.Refuse();
                return;
            }

            if (_sessionManager != null)
            {
                HandshakeRejectReason reason = _sessionManager.ValidateIncomingHandshake(handshake);
                if (reason != HandshakeRejectReason.None)
                {
                    Debug.LogWarning($"[FusionNetworkManager] Refused connection from '{handshake}': {reason}");
                    request.Refuse();
                    return;
                }
            }

            request.Accept();
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            string peerKey = player.PlayerId.ToString();
            _peerKeyToPlayerRef[peerKey] = player;

            string playerId = peerKey;
            if (runner.IsServer)
            {
                byte[] token = runner.GetPlayerConnectionToken(player);
                if (ConnectionHandshakePayload.TryParse(token, out ConnectionHandshakePayload handshake))
                {
                    playerId = handshake.PlayerId;
                    _sessionManager?.ServerRegisterOrReconnect(
                        peerKey,
                        handshake,
                        runner.SimulationTime,
                        out _,
                        out _,
                        out _);
                }
            }

            PlayerPeerConnected?.Invoke(peerKey, playerId);
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            string peerKey = player.PlayerId.ToString();
            _peerKeyToPlayerRef.Remove(peerKey);
            if (runner.IsServer)
            {
                _sessionManager?.ServerHandlePeerDisconnected(peerKey, runner.SimulationTime, out _);
            }

            PlayerPeerDisconnected?.Invoke(peerKey);
        }

        public void OnConnectedToServer(NetworkRunner runner) => SetConnectionState(NetworkConnectionState.Connected);

        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            Debug.LogWarning($"[FusionNetworkManager] Disconnected from server: {reason}");
            SetConnectionState(NetworkConnectionState.Disconnected);
        }

        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            RaiseError($"Connection failed to {remoteAddress}: {reason}");
            SetConnectionState(NetworkConnectionState.Failed);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            if (shutdownReason != ShutdownReason.Ok)
            {
                RaiseError($"Fusion runner shutdown: {shutdownReason}");
            }
            SetConnectionState(NetworkConnectionState.Disconnected);
        }

        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }

#if FUSION_2_1_OR_NEWER
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            HandleReliablePayload(key, Encoding.UTF8.GetString(data));
        }
#else
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data)
        {
            HandleReliablePayload(key, Encoding.UTF8.GetString(data.Array, data.Offset, data.Count));
        }
#endif

        private void HandleReliablePayload(ReliableKey key, string json)
        {
            if (key.Equals(PoseStreamKey))
            {
                var pkt = JsonUtility.FromJson<SerializedPosePacket>(json);
                PoseSampleReceived?.Invoke(pkt.ToSample());
            }
            else if (key.Equals(CombatEventStreamKey))
            {
                var pkt = JsonUtility.FromJson<SerializedCombatEventPacket>(json);
                CombatEventReceived?.Invoke(pkt.ToEvent());
            }
            else if (key.Equals(PlayerSnapshotStreamKey))
            {
                var snap = JsonUtility.FromJson<PlayerNetworkSnapshot>(json);
                PlayerSnapshotReceived?.Invoke(snap);
            }
        }

        [Serializable]
        private struct SerializedPosePacket
        {
            public PoseSyncSample Sample;
            public SerializedPosePacket(PoseSyncSample s) { Sample = s; }
            public PoseSyncSample ToSample() => Sample;
        }

        [Serializable]
        private struct SerializedCombatEventPacket
        {
            public NetworkCombatEvent Event;
            public SerializedCombatEventPacket(NetworkCombatEvent e) { Event = e; }
            public NetworkCombatEvent ToEvent() => Event;
        }
#endif
    }
}
