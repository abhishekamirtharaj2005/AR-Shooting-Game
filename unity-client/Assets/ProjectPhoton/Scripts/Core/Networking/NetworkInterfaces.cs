using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectPhoton.Core.Networking
{
    /// <summary>
    /// Supplies authenticated player identity and session tokens (Firebase Auth / FastAPI backend).
    /// </summary>
    public interface INetworkAuthProvider
    {
        bool IsAuthenticated { get; }
        string PlayerId { get; }
        string DisplayName { get; }

        Task<string> GetValidAuthTokenAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Common networking transport abstraction decoupling gameplay from Photon Fusion 2.
    /// </summary>
    public interface INetworkTransport
    {
        bool IsSdkAvailable { get; }
        NetworkConnectionState ConnectionState { get; }
        NetworkPeerRole Role { get; }
        string ActiveRoomCode { get; }
        double ServerTimeSeconds { get; }
        float LocalRttMs { get; }

        event Action<NetworkConnectionState> ConnectionStateChanged;
        event Action<string, string> PlayerPeerConnected; // (peerKey, playerId)
        event Action<string> PlayerPeerDisconnected; // (peerKey)
        event Action<PoseSyncSample> PoseSampleReceived;
        event Action<PlayerNetworkSnapshot> PlayerSnapshotReceived;
        event Action<NetworkCombatEvent> CombatEventReceived;
        event Action<string> TransportError;

        Task<bool> StartDedicatedServerAsync(MatchSessionRequest request, CancellationToken cancellationToken = default);
        Task<bool> ConnectClientAsync(MatchSessionRequest request, CancellationToken cancellationToken = default);
        Task DisconnectAsync(CancellationToken cancellationToken = default);

        void SendPoseSample(PoseSyncSample sample);
        void SendCombatEvent(NetworkCombatEvent combatEvent);
        void BroadcastPlayerSnapshot(PlayerNetworkSnapshot snapshot);
    }

    public interface INetworkEventBus
    {
        event Action<NetworkCombatEvent> CombatEventReceived;
        void DispatchLocalOrInbound(NetworkCombatEvent combatEvent);
    }

    public interface IConnectionQualityService
    {
        ConnectionQualitySnapshot CurrentQuality { get; }
        event Action<ConnectionQualitySnapshot> QualityUpdated;
        void RecordRttSample(float rttMs, double nowSeconds);
        void RecordPacketLoss(bool dropped);
        void RecordServerPacketReceived(double nowSeconds);
    }

    public interface IMatchmakingService
    {
        string CurrentRoomCode { get; }
        NetworkEnvironmentMode CurrentEnvironment { get; }
        string CreatePrivateRoomCode();
        MatchSessionRequest BuildClientJoinRequest(
            NetworkEnvironmentMode environment,
            string roomCode,
            string playerId,
            string displayName,
            string authToken,
            string serverAddressOverride = null,
            ushort portOverride = 0);
        MatchSessionRequest BuildDedicatedServerRequest(
            NetworkEnvironmentMode environment,
            string roomCode,
            int maxPlayers,
            string bindAddressOverride = null,
            ushort portOverride = 0);
    }

    public interface INetworkManagerService
    {
        NetworkConnectionState ConnectionState { get; }
        NetworkPeerRole Role { get; }
        NetworkEnvironmentMode ActiveEnvironment { get; }
        string ActiveRoomCode { get; }
        string LocalPlayerId { get; }
        IReadOnlyCollection<PlayerNetworkSnapshot> ActivePlayers { get; }

        event Action<NetworkConnectionState> ConnectionStateChanged;
        event Action<IReadOnlyCollection<PlayerNetworkSnapshot>> RosterChanged;
        event Action<NetworkCombatEvent> CombatEventReceived;

        Task<bool> StartDedicatedServerAsync(NetworkEnvironmentMode mode, string roomCode = null, int maxPlayersOverride = 0);
        Task<bool> JoinMatchAsync(NetworkEnvironmentMode mode, string roomCode, string serverAddressOverride = null, ushort portOverride = 0);
        Task LeaveMatchAsync();
        void SubmitCombatEvent(NetworkCombatEvent combatEvent);
    }
}
