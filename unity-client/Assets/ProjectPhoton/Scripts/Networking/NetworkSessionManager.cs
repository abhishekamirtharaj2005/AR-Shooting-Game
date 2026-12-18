using System;
using System.Collections.Generic;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Manages session-level player registry, authentication handshake validation,
    /// disconnect grace timers, duplicate-free player rejoin, and authoritative MatchPhase transitions.
    /// </summary>
    public class NetworkSessionManager : MonoBehaviour
    {
        [SerializeField] private NetworkConfiguration _networkConfig;
        [SerializeField] private float _pruneIntervalSeconds = 1.0f;

        private ServerPlayerRegistry _serverRegistry;
        private readonly Dictionary<string, PlayerNetworkSnapshot> _clientRoster =
            new Dictionary<string, PlayerNetworkSnapshot>(StringComparer.Ordinal);
        private float _pruneTimer;

        public MatchPhase CurrentMatchPhase => _serverRegistry != null ? _serverRegistry.CurrentMatchPhase : _clientMatchPhase;
        public bool IsServerAuthorityActive => _serverRegistry != null;
        public IReadOnlyCollection<PlayerNetworkSnapshot> CurrentRoster =>
            _serverRegistry != null ? _serverRegistry.GetAllSnapshots() : _clientRoster.Values;

        private MatchPhase _clientMatchPhase = MatchPhase.WaitingForPlayers;

        public event Action<IReadOnlyCollection<PlayerNetworkSnapshot>> RosterChanged;
        public event Action<PlayerNetworkSnapshot, bool> PlayerJoinedOrReconnected;
        public event Action<PlayerNetworkSnapshot> PlayerDisconnected;
        public event Action<string> PlayerRemovedAfterGrace;
        public event Action<MatchPhase> MatchPhaseChanged;

        private void Update()
        {
            if (_serverRegistry == null)
            {
                return;
            }

            _pruneTimer += Time.unscaledDeltaTime;
            if (_pruneTimer >= _pruneIntervalSeconds)
            {
                _pruneTimer = 0f;
                _serverRegistry.PruneExpiredDisconnections(Time.realtimeSinceStartupAsDouble);
            }
        }

        public void Configure(NetworkConfiguration config)
        {
            _networkConfig = config;
        }

        public void InitializeServerSession(string roomCode, int maxPlayersOverride = 0)
        {
            ShutdownSession();
            NetworkConfigData data = _networkConfig != null ? _networkConfig.Data : new NetworkConfigData();
            var sessionConfig = new NetworkConfigData
            {
                ActiveEnvironment = data.ActiveEnvironment,
                MaxPlayers = maxPlayersOverride > 0 ? maxPlayersOverride : data.MaxPlayers,
                MinPlayersToStart = data.MinPlayersToStart,
                PoseSyncRateHz = data.PoseSyncRateHz,
                ReconnectGraceSeconds = data.ReconnectGraceSeconds,
                RequireAuthentication = data.RequireAuthentication,
                RequireRoomCode = data.RequireRoomCode,
                RoomCodeLength = data.RoomCodeLength,
                LocalWifiProfile = data.LocalWifiProfile,
                InternetProfile = data.InternetProfile
            };
            sessionConfig.ValidateAndClamp();

            _serverRegistry = new ServerPlayerRegistry(sessionConfig, roomCode);
            _serverRegistry.PlayerRegisteredOrReconnected += HandleServerPlayerRegistered;
            _serverRegistry.PlayerDisconnected += HandleServerPlayerDisconnected;
            _serverRegistry.PlayerExpiredRemoved += HandleServerPlayerExpired;
            _serverRegistry.MatchPhaseChanged += HandleServerMatchPhaseChanged;
        }

        public void ShutdownSession()
        {
            if (_serverRegistry != null)
            {
                _serverRegistry.PlayerRegisteredOrReconnected -= HandleServerPlayerRegistered;
                _serverRegistry.PlayerDisconnected -= HandleServerPlayerDisconnected;
                _serverRegistry.PlayerExpiredRemoved -= HandleServerPlayerExpired;
                _serverRegistry.MatchPhaseChanged -= HandleServerMatchPhaseChanged;
                _serverRegistry = null;
            }

            _clientRoster.Clear();
            _clientMatchPhase = MatchPhase.WaitingForPlayers;
            RosterChanged?.Invoke(CurrentRoster);
        }

        public HandshakeRejectReason ValidateIncomingHandshake(ConnectionHandshakePayload handshake, bool allowLocalInsecureAuth = false)
        {
            if (_serverRegistry == null)
            {
                return HandshakeRejectReason.InvalidPayload;
            }

            return _serverRegistry.ValidateHandshake(handshake, allowLocalInsecureAuth);
        }

        public bool ServerRegisterOrReconnect(
            string peerKey,
            ConnectionHandshakePayload handshake,
            double serverNowSeconds,
            out PlayerNetworkSnapshot snapshot,
            out bool isReconnect,
            out HandshakeRejectReason rejectReason,
            bool allowLocalInsecureAuth = false)
        {
            if (_serverRegistry == null)
            {
                snapshot = default;
                isReconnect = false;
                rejectReason = HandshakeRejectReason.InvalidPayload;
                return false;
            }

            return _serverRegistry.TryRegisterOrReconnectPlayer(
                peerKey, handshake, serverNowSeconds, out snapshot, out isReconnect, out rejectReason, allowLocalInsecureAuth);
        }

        public bool ServerHandlePeerDisconnected(string peerKey, double serverNowSeconds, out PlayerNetworkSnapshot snapshot)
        {
            if (_serverRegistry == null)
            {
                snapshot = default;
                return false;
            }

            return _serverRegistry.HandlePeerDisconnected(peerKey, serverNowSeconds, out snapshot);
        }

        public bool ServerApplyPoseSample(PoseSyncSample sample, double serverNowSeconds, out PlayerNetworkSnapshot updated)
        {
            if (_serverRegistry == null)
            {
                updated = default;
                return false;
            }

            bool applied = _serverRegistry.TryApplyPoseUpdate(sample, serverNowSeconds, out updated);
            return applied;
        }

        public void ServerSetMatchPhase(MatchPhase phase)
        {
            _serverRegistry?.SetMatchPhase(phase, Time.realtimeSinceStartupAsDouble);
        }

        public void ClientApplySnapshot(PlayerNetworkSnapshot snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot.PlayerId))
            {
                return;
            }

            if (_clientRoster.TryGetValue(snapshot.PlayerId, out PlayerNetworkSnapshot existing) &&
                snapshot.SequenceNumber < existing.SequenceNumber)
            {
                return;
            }

            _clientRoster[snapshot.PlayerId] = snapshot;
            if (snapshot.MatchStatus != _clientMatchPhase)
            {
                _clientMatchPhase = snapshot.MatchStatus;
                MatchPhaseChanged?.Invoke(_clientMatchPhase);
            }

            RosterChanged?.Invoke(_clientRoster.Values);
        }

        public void ClientRemovePlayer(string playerId)
        {
            if (!string.IsNullOrWhiteSpace(playerId) && _clientRoster.Remove(playerId))
            {
                RosterChanged?.Invoke(_clientRoster.Values);
            }
        }

        public List<PlayerNetworkSnapshot> GetOpponentsFor(string localPlayerId)
        {
            if (_serverRegistry != null)
            {
                return _serverRegistry.GetOpponentsFor(localPlayerId);
            }

            var opponents = new List<PlayerNetworkSnapshot>();
            foreach (PlayerNetworkSnapshot snap in _clientRoster.Values)
            {
                if (!string.Equals(snap.PlayerId, localPlayerId, StringComparison.Ordinal))
                {
                    opponents.Add(snap);
                }
            }
            return opponents;
        }

        private void HandleServerPlayerRegistered(PlayerNetworkSnapshot snapshot, bool isReconnect)
        {
            PlayerJoinedOrReconnected?.Invoke(snapshot, isReconnect);
            RosterChanged?.Invoke(_serverRegistry.GetAllSnapshots());
        }

        private void HandleServerPlayerDisconnected(PlayerNetworkSnapshot snapshot)
        {
            PlayerDisconnected?.Invoke(snapshot);
            RosterChanged?.Invoke(_serverRegistry.GetAllSnapshots());
        }

        private void HandleServerPlayerExpired(string playerId)
        {
            PlayerRemovedAfterGrace?.Invoke(playerId);
            RosterChanged?.Invoke(_serverRegistry.GetAllSnapshots());
        }

        private void HandleServerMatchPhaseChanged(MatchPhase phase)
        {
            MatchPhaseChanged?.Invoke(phase);
            RosterChanged?.Invoke(_serverRegistry.GetAllSnapshots());
        }
    }
}
