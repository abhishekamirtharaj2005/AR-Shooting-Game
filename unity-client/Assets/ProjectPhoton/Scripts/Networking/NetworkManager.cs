using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// High-level multiplayer coordinator unifying NetworkConfiguration, FusionNetworkManager
    /// (via INetworkTransport), NetworkSessionManager, MatchmakingManager, NetworkEventManager,
    /// ConnectionQualityMonitor, authentication provider, and automatic reconnection recovery.
    /// </summary>
    public class NetworkManager : MonoBehaviour, INetworkManagerService
    {
        public static NetworkManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private NetworkConfiguration _networkConfig;

        [Header("Subsystem References")]
        [SerializeField] private FusionNetworkManager _fusionTransport;
        [SerializeField] private NetworkSessionManager _sessionManager;
        [SerializeField] private MatchmakingManager _matchmakingManager;
        [SerializeField] private NetworkEventManager _eventManager;
        [SerializeField] private ConnectionQualityMonitor _qualityMonitor;

        private INetworkTransport _transport;
        private INetworkAuthProvider _authProvider;
        private CancellationTokenSource _reconnectCts;
        private MatchSessionRequest _lastClientRequest;
        private bool _intentionalDisconnect;
        private int _reconnectAttempts;
        private bool _eventsSubscribed;

        public NetworkConnectionState ConnectionState => _transport?.ConnectionState ?? NetworkConnectionState.Disconnected;
        public NetworkPeerRole Role => _transport?.Role ?? NetworkPeerRole.Client;
        public NetworkEnvironmentMode ActiveEnvironment { get; private set; } = NetworkEnvironmentMode.LocalWifi;
        public string ActiveRoomCode => _transport?.ActiveRoomCode ?? string.Empty;
        public string LocalPlayerId => _authProvider?.PlayerId ?? string.Empty;
        public IReadOnlyCollection<PlayerNetworkSnapshot> ActivePlayers =>
            _sessionManager != null ? _sessionManager.CurrentRoster : Array.Empty<PlayerNetworkSnapshot>();
        public INetworkTransport ActiveTransport => _transport;

        public event Action<NetworkConnectionState> ConnectionStateChanged;
        public event Action<IReadOnlyCollection<PlayerNetworkSnapshot>> RosterChanged;
        public event Action<NetworkCombatEvent> CombatEventReceived;
        public event Action<string> NetworkError;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResolveDependencies();
            SubscribeEvents();
        }

        private void OnDestroy()
        {
            _reconnectCts?.Cancel();
            _reconnectCts?.Dispose();
            UnsubscribeEvents();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ConfigureServices(
            NetworkConfiguration config,
            INetworkTransport transport,
            NetworkSessionManager sessionManager,
            MatchmakingManager matchmakingManager,
            NetworkEventManager eventManager,
            ConnectionQualityMonitor qualityMonitor,
            INetworkAuthProvider authProvider)
        {
            UnsubscribeEvents();

            _networkConfig = config != null ? config : NetworkConfiguration.CreateRuntimeDefault();
            _transport = transport;
            _sessionManager = sessionManager;
            _matchmakingManager = matchmakingManager;
            _eventManager = eventManager;
            _qualityMonitor = qualityMonitor;
            _authProvider = authProvider;

            _sessionManager?.Configure(_networkConfig);
            _matchmakingManager?.Configure(_networkConfig);
            _qualityMonitor?.Configure(_networkConfig, _transport);
            _eventManager?.Configure(_transport);

            SubscribeEvents();
        }

        public void SetAuthProvider(INetworkAuthProvider authProvider)
        {
            _authProvider = authProvider;
        }

        public async Task<bool> StartDedicatedServerAsync(
            NetworkEnvironmentMode mode,
            string roomCode = null,
            int maxPlayersOverride = 0)
        {
            ResolveDependencies();
            _intentionalDisconnect = false;
            ActiveEnvironment = mode;

            MatchSessionRequest req = _matchmakingManager.BuildDedicatedServerRequest(mode, roomCode, maxPlayersOverride);
            _sessionManager.InitializeServerSession(req.RoomCode, req.MaxPlayers);

            bool ok = await _transport.StartDedicatedServerAsync(req);
            if (!ok)
            {
                _sessionManager.ShutdownSession();
            }

            return ok;
        }

        public async Task<bool> JoinMatchAsync(
            NetworkEnvironmentMode mode,
            string roomCode,
            string serverAddressOverride = null,
            ushort portOverride = 0)
        {
            ResolveDependencies();
            _intentionalDisconnect = false;
            _reconnectAttempts = 0;
            ActiveEnvironment = mode;

            NetworkConfigData configData = _networkConfig.Data;
            string playerId;
            string displayName;
            string authToken;

            if (_authProvider != null && _authProvider.IsAuthenticated)
            {
                playerId = _authProvider.PlayerId;
                displayName = _authProvider.DisplayName;
                authToken = await _authProvider.GetValidAuthTokenAsync();
            }
            else if (!configData.RequireAuthentication || configData.GetProfile(mode).AllowInsecureLocalAuth)
            {
                playerId = SystemInfo.deviceUniqueIdentifier;
                displayName = $"Local_{playerId.Substring(0, Math.Min(6, playerId.Length))}";
                authToken = string.Empty;
            }
            else
            {
                const string authErr = "Authentication required before joining a match. Sign in via Firebase Auth first.";
                NetworkError?.Invoke(authErr);
                Debug.LogError($"[NetworkManager] {authErr}");
                return false;
            }

            MatchSessionRequest req = _matchmakingManager.BuildClientJoinRequest(
                mode, roomCode, playerId, displayName, authToken, serverAddressOverride, portOverride);
            _lastClientRequest = req;

            return await _transport.ConnectClientAsync(req);
        }

        public async Task LeaveMatchAsync()
        {
            _intentionalDisconnect = true;
            _reconnectCts?.Cancel();
            _reconnectAttempts = 0;
            _lastClientRequest = null;

            if (_transport != null)
            {
                await _transport.DisconnectAsync();
            }

            _sessionManager?.ShutdownSession();
        }

        public void SubmitCombatEvent(NetworkCombatEvent combatEvent)
        {
            if (_eventManager != null)
            {
                _eventManager.TransmitImmediate(combatEvent);
            }
            else
            {
                _transport?.SendCombatEvent(combatEvent);
            }
        }

        private void HandleTransportConnectionStateChanged(NetworkConnectionState next)
        {
            ConnectionStateChanged?.Invoke(next);

            if (next == NetworkConnectionState.Connected)
            {
                _reconnectAttempts = 0;
                _qualityMonitor?.SetReconnectAttempt(0);
                return;
            }

            if (next == NetworkConnectionState.Disconnected &&
                !_intentionalDisconnect &&
                Role == NetworkPeerRole.Client &&
                _lastClientRequest != null)
            {
                _ = AttemptReconnectAsync();
            }
        }

        private async Task AttemptReconnectAsync()
        {
            NetworkConfigData data = _networkConfig != null ? _networkConfig.Data : new NetworkConfigData();
            if (_reconnectAttempts >= data.MaxReconnectAttempts)
            {
                NetworkError?.Invoke($"Reconnect failed after {_reconnectAttempts} attempts.");
                return;
            }

            _reconnectCts?.Cancel();
            _reconnectCts = new CancellationTokenSource();
            CancellationToken token = _reconnectCts.Token;

            float delay = ConnectionQualityCore.ComputeReconnectBackoffSeconds(
                _reconnectAttempts, data.BaseReconnectDelaySeconds, data.MaxReconnectDelaySeconds);
            _reconnectAttempts++;
            _qualityMonitor?.SetReconnectAttempt(_reconnectAttempts);
            ConnectionStateChanged?.Invoke(NetworkConnectionState.Reconnecting);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay), token);
                if (token.IsCancellationRequested || _intentionalDisconnect || _lastClientRequest == null)
                {
                    return;
                }

                // Refresh auth token before rejoining so expired tokens do not break reconnect.
                if (_authProvider != null && _authProvider.IsAuthenticated)
                {
                    _lastClientRequest.Handshake.AuthToken = await _authProvider.GetValidAuthTokenAsync(token);
                }

                await _transport.ConnectClientAsync(_lastClientRequest, token);
            }
            catch (OperationCanceledException)
            {
                // Cancelled by intentional disconnect or destroy.
            }
        }

        private void HandlePoseSampleReceived(PoseSyncSample sample)
        {
            double now = _transport != null ? _transport.ServerTimeSeconds : Time.realtimeSinceStartupAsDouble;
            _qualityMonitor?.RecordServerPacketReceived(now);

            if (_sessionManager != null && _sessionManager.IsServerAuthorityActive)
            {
                if (_sessionManager.ServerApplyPoseSample(sample, now, out PlayerNetworkSnapshot updated))
                {
                    _transport?.BroadcastPlayerSnapshot(updated);
                }
            }
        }

        private void HandlePlayerSnapshotReceived(PlayerNetworkSnapshot snapshot)
        {
            double now = _transport != null ? _transport.ServerTimeSeconds : Time.realtimeSinceStartupAsDouble;
            _qualityMonitor?.RecordServerPacketReceived(now);
            _sessionManager?.ClientApplySnapshot(snapshot);
        }

        private void HandleCombatEventReceived(NetworkCombatEvent ev)
        {
            double now = _transport != null ? _transport.ServerTimeSeconds : Time.realtimeSinceStartupAsDouble;
            _qualityMonitor?.RecordServerPacketReceived(now);
            _eventManager?.DispatchLocalOrInbound(ev);
            CombatEventReceived?.Invoke(ev);
        }

        private void HandleServerPlayerJoinedOrReconnected(PlayerNetworkSnapshot snapshot, bool isReconnect)
        {
            _transport?.BroadcastPlayerSnapshot(snapshot);
            SubmitCombatEvent(new NetworkCombatEvent
            {
                EventId = Guid.NewGuid().ToString("N"),
                EventType = isReconnect ? NetworkCombatEventType.PlayerReconnected : NetworkCombatEventType.PlayerJoined,
                SourcePlayerId = snapshot.PlayerId,
                ServerTimestampSeconds = snapshot.ServerTimestampSeconds,
                SequenceNumber = snapshot.SequenceNumber
            });
        }

        private void HandleServerPlayerDisconnected(PlayerNetworkSnapshot snapshot)
        {
            _transport?.BroadcastPlayerSnapshot(snapshot);
            SubmitCombatEvent(new NetworkCombatEvent
            {
                EventId = Guid.NewGuid().ToString("N"),
                EventType = NetworkCombatEventType.PlayerLeft,
                SourcePlayerId = snapshot.PlayerId,
                ServerTimestampSeconds = snapshot.ServerTimestampSeconds,
                SequenceNumber = snapshot.SequenceNumber
            });
        }

        private void HandleRosterChanged(IReadOnlyCollection<PlayerNetworkSnapshot> roster)
        {
            RosterChanged?.Invoke(roster);
        }

        private void HandleTransportError(string message)
        {
            NetworkError?.Invoke(message);
        }

        private void HandleConnectionTimedOut()
        {
            if (!_intentionalDisconnect && Role == NetworkPeerRole.Client && _lastClientRequest != null)
            {
                _ = AttemptReconnectAsync();
            }
        }

        private void ResolveDependencies()
        {
            if (_networkConfig == null)
            {
                _networkConfig = Resources.Load<NetworkConfiguration>("DefaultNetworkConfiguration")
                                 ?? NetworkConfiguration.CreateRuntimeDefault();
            }

            if (_sessionManager == null) _sessionManager = GetComponentInChildren<NetworkSessionManager>() ?? gameObject.AddComponent<NetworkSessionManager>();
            if (_matchmakingManager == null) _matchmakingManager = GetComponentInChildren<MatchmakingManager>() ?? gameObject.AddComponent<MatchmakingManager>();
            if (_eventManager == null) _eventManager = GetComponentInChildren<NetworkEventManager>() ?? gameObject.AddComponent<NetworkEventManager>();
            if (_qualityMonitor == null) _qualityMonitor = GetComponentInChildren<ConnectionQualityMonitor>() ?? gameObject.AddComponent<ConnectionQualityMonitor>();
            if (_fusionTransport == null) _fusionTransport = GetComponentInChildren<FusionNetworkManager>() ?? gameObject.AddComponent<FusionNetworkManager>();

            _transport ??= _fusionTransport;
            _fusionTransport.SetSessionManager(_sessionManager);
            _sessionManager.Configure(_networkConfig);
            _matchmakingManager.Configure(_networkConfig);
            _qualityMonitor.Configure(_networkConfig, _transport);
            _eventManager.Configure(_transport);
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed)
            {
                return;
            }

            if (_transport != null)
            {
                _transport.ConnectionStateChanged += HandleTransportConnectionStateChanged;
                _transport.PoseSampleReceived += HandlePoseSampleReceived;
                _transport.PlayerSnapshotReceived += HandlePlayerSnapshotReceived;
                _transport.CombatEventReceived += HandleCombatEventReceived;
                _transport.TransportError += HandleTransportError;
            }

            if (_sessionManager != null)
            {
                _sessionManager.PlayerJoinedOrReconnected += HandleServerPlayerJoinedOrReconnected;
                _sessionManager.PlayerDisconnected += HandleServerPlayerDisconnected;
                _sessionManager.RosterChanged += HandleRosterChanged;
            }

            if (_qualityMonitor != null)
            {
                _qualityMonitor.ConnectionTimedOut += HandleConnectionTimedOut;
            }

            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed)
            {
                return;
            }

            if (_transport != null)
            {
                _transport.ConnectionStateChanged -= HandleTransportConnectionStateChanged;
                _transport.PoseSampleReceived -= HandlePoseSampleReceived;
                _transport.PlayerSnapshotReceived -= HandlePlayerSnapshotReceived;
                _transport.CombatEventReceived -= HandleCombatEventReceived;
                _transport.TransportError -= HandleTransportError;
            }

            if (_sessionManager != null)
            {
                _sessionManager.PlayerJoinedOrReconnected -= HandleServerPlayerJoinedOrReconnected;
                _sessionManager.PlayerDisconnected -= HandleServerPlayerDisconnected;
                _sessionManager.RosterChanged -= HandleRosterChanged;
            }

            if (_qualityMonitor != null)
            {
                _qualityMonitor.ConnectionTimedOut -= HandleConnectionTimedOut;
            }

            _eventsSubscribed = false;
        }
    }
}
