using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Networking
{
    /// <summary>
    /// Authoritative server-side player registry enforcing authentication, room codes,
    /// player limits (2-16), duplicate-free reconnection, balanced team assignment,
    /// disconnect grace expiry, and server-controlled sequence numbers/timestamps.
    /// </summary>
    public sealed class ServerPlayerRegistry
    {
        private sealed class PlayerRecord
        {
            public PlayerNetworkSnapshot Snapshot;
            public string ActivePeerKey;
            public double DisconnectedAtSeconds = -1.0;
        }

        private readonly Dictionary<string, PlayerRecord> _playersById =
            new Dictionary<string, PlayerRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _peerToPlayerId =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private readonly NetworkConfigData _config;
        private readonly string _expectedRoomCode;
        private uint _serverSequence;

        public MatchPhase CurrentMatchPhase { get; private set; } = MatchPhase.WaitingForPlayers;
        public int TotalSlotCount => _playersById.Count;
        public int ConnectedPlayerCount
        {
            get
            {
                int count = 0;
                foreach (PlayerRecord rec in _playersById.Values)
                {
                    if (rec.Snapshot.IsConnected) count++;
                }
                return count;
            }
        }

        public event Action<PlayerNetworkSnapshot, bool> PlayerRegisteredOrReconnected; // (snapshot, isReconnect)
        public event Action<PlayerNetworkSnapshot> PlayerDisconnected;
        public event Action<string> PlayerExpiredRemoved;
        public event Action<MatchPhase> MatchPhaseChanged;

        public ServerPlayerRegistry(NetworkConfigData config, string expectedRoomCode)
        {
            _config = config ?? new NetworkConfigData();
            _config.ValidateAndClamp();
            _expectedRoomCode = RoomCodeGenerator.Normalize(expectedRoomCode);
        }

        public HandshakeRejectReason ValidateHandshake(ConnectionHandshakePayload handshake, bool allowLocalInsecureAuth)
        {
            if (handshake == null || string.IsNullOrWhiteSpace(handshake.PlayerId))
            {
                return HandshakeRejectReason.InvalidPayload;
            }

            if (handshake.ProtocolVersion != NetworkConfigData.CurrentProtocolVersion)
            {
                return HandshakeRejectReason.ProtocolVersionMismatch;
            }

            if (_config.RequireAuthentication && !allowLocalInsecureAuth && string.IsNullOrWhiteSpace(handshake.AuthToken))
            {
                return HandshakeRejectReason.MissingAuthentication;
            }

            if (_config.RequireRoomCode && !string.IsNullOrEmpty(_expectedRoomCode))
            {
                string requestedRoom = RoomCodeGenerator.Normalize(handshake.RoomCode);
                if (!string.Equals(_expectedRoomCode, requestedRoom, StringComparison.Ordinal))
                {
                    return HandshakeRejectReason.InvalidRoomCode;
                }
            }

            // Existing player rejoining reuses slot without hitting MaxPlayers cap.
            if (!_playersById.ContainsKey(handshake.PlayerId) && _playersById.Count >= _config.MaxPlayers)
            {
                return HandshakeRejectReason.ServerFull;
            }

            return HandshakeRejectReason.None;
        }

        public bool TryRegisterOrReconnectPlayer(
            string peerKey,
            ConnectionHandshakePayload handshake,
            double serverNowSeconds,
            out PlayerNetworkSnapshot result,
            out bool isReconnect,
            out HandshakeRejectReason rejectReason,
            bool allowLocalInsecureAuth = false)
        {
            result = default;
            isReconnect = false;
            rejectReason = ValidateHandshake(handshake, allowLocalInsecureAuth);
            if (rejectReason != HandshakeRejectReason.None || string.IsNullOrWhiteSpace(peerKey))
            {
                if (rejectReason == HandshakeRejectReason.None)
                {
                    rejectReason = HandshakeRejectReason.InvalidPayload;
                }
                return false;
            }

            // Rejoin path: rebind peer key to existing player slot without creating duplicates!
            if (_playersById.TryGetValue(handshake.PlayerId, out PlayerRecord existing))
            {
                if (!string.IsNullOrEmpty(existing.ActivePeerKey))
                {
                    _peerToPlayerId.Remove(existing.ActivePeerKey);
                }

                existing.ActivePeerKey = peerKey;
                existing.DisconnectedAtSeconds = -1.0;
                existing.Snapshot.IsConnected = true;
                existing.Snapshot.ServerTimestampSeconds = serverNowSeconds;
                existing.Snapshot.SequenceNumber = ++_serverSequence;
                existing.Snapshot.MatchStatus = CurrentMatchPhase;
                if (!string.IsNullOrWhiteSpace(handshake.DisplayName))
                {
                    existing.Snapshot.DisplayName = handshake.DisplayName;
                }

                _peerToPlayerId[peerKey] = handshake.PlayerId;
                result = existing.Snapshot;
                isReconnect = true;
                PlayerRegisteredOrReconnected?.Invoke(result, true);
                return true;
            }

            int slotIndex = AllocateSlotIndex();
            PlayerTeam team = AssignBalancedTeam();

            var snapshot = new PlayerNetworkSnapshot
            {
                PlayerId = handshake.PlayerId,
                DisplayName = string.IsNullOrWhiteSpace(handshake.DisplayName) ? handshake.PlayerId : handshake.DisplayName,
                SlotIndex = slotIndex,
                ArenaPosition = Vec3.Zero,
                ArenaRotation = Quat.Identity,
                TrackingStatus = TrackingHealthState.AwaitingCalibration,
                IsCalibrated = false,
                IsCombatAllowed = false,
                Health = 100,
                MaxHealth = 100,
                Shield = 50,
                MaxShield = 50,
                Ammunition = 24,
                MagazineSize = 24,
                IsAlive = true,
                Team = team,
                MatchStatus = CurrentMatchPhase,
                IsConnected = true,
                ServerTimestampSeconds = serverNowSeconds,
                SequenceNumber = ++_serverSequence
            };

            _playersById[handshake.PlayerId] = new PlayerRecord
            {
                Snapshot = snapshot,
                ActivePeerKey = peerKey,
                DisconnectedAtSeconds = -1.0
            };
            _peerToPlayerId[peerKey] = handshake.PlayerId;

            result = snapshot;
            isReconnect = false;
            PlayerRegisteredOrReconnected?.Invoke(result, false);
            return true;
        }

        public bool HandlePeerDisconnected(string peerKey, double serverNowSeconds, out PlayerNetworkSnapshot disconnectedSnapshot)
        {
            disconnectedSnapshot = default;
            if (string.IsNullOrWhiteSpace(peerKey) || !_peerToPlayerId.TryGetValue(peerKey, out string playerId))
            {
                return false;
            }

            _peerToPlayerId.Remove(peerKey);
            if (!_playersById.TryGetValue(playerId, out PlayerRecord rec))
            {
                return false;
            }

            rec.ActivePeerKey = string.Empty;
            rec.DisconnectedAtSeconds = serverNowSeconds;
            rec.Snapshot.IsConnected = false;
            rec.Snapshot.IsCombatAllowed = false;
            rec.Snapshot.ServerTimestampSeconds = serverNowSeconds;
            rec.Snapshot.SequenceNumber = ++_serverSequence;

            disconnectedSnapshot = rec.Snapshot;
            PlayerDisconnected?.Invoke(disconnectedSnapshot);
            return true;
        }

        public bool TryApplyPoseUpdate(PoseSyncSample sample, double serverNowSeconds, out PlayerNetworkSnapshot updated)
        {
            updated = default;
            if (string.IsNullOrWhiteSpace(sample.PlayerId) ||
                !sample.ArenaPosition.IsFinite ||
                !sample.ArenaRotation.IsValidRotation())
            {
                return false;
            }

            if (!_playersById.TryGetValue(sample.PlayerId, out PlayerRecord rec) || !rec.Snapshot.IsConnected)
            {
                return false;
            }

            // Reject stale/out-of-order updates by client sequence number.
            if (sample.SequenceNumber != 0 && sample.SequenceNumber <= rec.Snapshot.SequenceNumber && rec.Snapshot.SequenceNumber > 0)
            {
                return false;
            }

            rec.Snapshot.ArenaPosition = sample.ArenaPosition;
            rec.Snapshot.ArenaRotation = sample.ArenaRotation.Normalized();
            rec.Snapshot.TrackingStatus = sample.TrackingStatus;
            rec.Snapshot.IsCalibrated = sample.IsCalibrated;
            rec.Snapshot.IsCombatAllowed = sample.IsCombatAllowed && rec.Snapshot.IsAlive;
            rec.Snapshot.ServerTimestampSeconds = serverNowSeconds;
            rec.Snapshot.SequenceNumber = Math.Max(++_serverSequence, sample.SequenceNumber);

            updated = rec.Snapshot;
            return true;
        }

        public void PruneExpiredDisconnections(double serverNowSeconds)
        {
            var expired = new List<string>();
            foreach (KeyValuePair<string, PlayerRecord> kvp in _playersById)
            {
                if (!kvp.Value.Snapshot.IsConnected &&
                    kvp.Value.DisconnectedAtSeconds >= 0.0 &&
                    serverNowSeconds - kvp.Value.DisconnectedAtSeconds >= _config.ReconnectGraceSeconds)
                {
                    expired.Add(kvp.Key);
                }
            }

            for (int i = 0; i < expired.Count; i++)
            {
                _playersById.Remove(expired[i]);
                PlayerExpiredRemoved?.Invoke(expired[i]);
            }
        }

        public void SetMatchPhase(MatchPhase nextPhase, double serverNowSeconds)
        {
            if (CurrentMatchPhase == nextPhase)
            {
                return;
            }

            CurrentMatchPhase = nextPhase;
            foreach (PlayerRecord rec in _playersById.Values)
            {
                rec.Snapshot.MatchStatus = nextPhase;
                rec.Snapshot.ServerTimestampSeconds = serverNowSeconds;
                rec.Snapshot.SequenceNumber = ++_serverSequence;
            }

            MatchPhaseChanged?.Invoke(nextPhase);
        }

        public List<PlayerNetworkSnapshot> GetAllSnapshots()
        {
            var list = new List<PlayerNetworkSnapshot>(_playersById.Count);
            foreach (PlayerRecord rec in _playersById.Values)
            {
                list.Add(rec.Snapshot);
            }
            return list;
        }

        public List<PlayerNetworkSnapshot> GetOpponentsFor(string localPlayerId)
        {
            var opponents = new List<PlayerNetworkSnapshot>();
            foreach (PlayerRecord rec in _playersById.Values)
            {
                if (!string.Equals(rec.Snapshot.PlayerId, localPlayerId, StringComparison.Ordinal))
                {
                    opponents.Add(rec.Snapshot);
                }
            }
            return opponents;
        }

        private int AllocateSlotIndex()
        {
            var used = new HashSet<int>();
            foreach (PlayerRecord rec in _playersById.Values)
            {
                used.Add(rec.Snapshot.SlotIndex);
            }

            for (int i = 0; i < _config.MaxPlayers; i++)
            {
                if (!used.Contains(i)) return i;
            }

            return _playersById.Count;
        }

        private PlayerTeam AssignBalancedTeam()
        {
            int alpha = 0;
            int beta = 0;
            foreach (PlayerRecord rec in _playersById.Values)
            {
                if (rec.Snapshot.Team == PlayerTeam.Alpha) alpha++;
                else if (rec.Snapshot.Team == PlayerTeam.Beta) beta++;
            }

            return alpha <= beta ? PlayerTeam.Alpha : PlayerTeam.Beta;
        }
    }
}
