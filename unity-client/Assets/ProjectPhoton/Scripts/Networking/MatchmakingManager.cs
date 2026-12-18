using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Builds validated Local Wi-Fi (LAN dedicated server) and Internet (cloud-hosted dedicated Unity server)
    /// connection descriptors and manages private room codes without conflating Photon Cloud with dedicated hosting.
    /// </summary>
    public class MatchmakingManager : MonoBehaviour, IMatchmakingService
    {
        [SerializeField] private NetworkConfiguration _networkConfig;

        public string CurrentRoomCode { get; private set; } = string.Empty;
        public NetworkEnvironmentMode CurrentEnvironment { get; private set; } = NetworkEnvironmentMode.LocalWifi;

        public void Configure(NetworkConfiguration config)
        {
            _networkConfig = config;
        }

        public string CreatePrivateRoomCode()
        {
            int length = _networkConfig != null ? _networkConfig.Data.RoomCodeLength : 6;
            CurrentRoomCode = RoomCodeGenerator.Generate(length);
            return CurrentRoomCode;
        }

        public MatchSessionRequest BuildClientJoinRequest(
            NetworkEnvironmentMode environment,
            string roomCode,
            string playerId,
            string displayName,
            string authToken,
            string serverAddressOverride = null,
            ushort portOverride = 0)
        {
            NetworkConfigData data = _networkConfig != null ? _networkConfig.Data : new NetworkConfigData();
            data.ValidateAndClamp();

            string normalizedRoom = RoomCodeGenerator.Normalize(roomCode);
            if (data.RequireRoomCode && !RoomCodeGenerator.IsValid(normalizedRoom))
            {
                throw new ArgumentException($"Invalid room code '{roomCode}'. Expected 4-10 alphanumeric characters.", nameof(roomCode));
            }

            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Authenticated PlayerId is required to join a match.", nameof(playerId));
            }

            NetworkEndpointProfile baseProfile = data.GetProfile(environment);
            var effectiveProfile = new NetworkEndpointProfile
            {
                ProfileName = baseProfile.ProfileName,
                ServerAddress = string.IsNullOrWhiteSpace(serverAddressOverride) ? baseProfile.ServerAddress : serverAddressOverride.Trim(),
                ServerPort = portOverride > 0 ? portOverride : baseProfile.ServerPort,
                BindAddress = baseProfile.BindAddress,
                MatchmakingApiBaseUrl = baseProfile.MatchmakingApiBaseUrl,
                PhotonRegion = baseProfile.PhotonRegion,
                UsePhotonSessionRouting = baseProfile.UsePhotonSessionRouting,
                AllowInsecureLocalAuth = baseProfile.AllowInsecureLocalAuth
            };

            if (!effectiveProfile.IsValidClientEndpoint(out string endpointError))
            {
                throw new InvalidOperationException($"Invalid {environment} endpoint configuration: {endpointError}");
            }

            CurrentEnvironment = environment;
            CurrentRoomCode = normalizedRoom;

            return new MatchSessionRequest
            {
                Role = NetworkPeerRole.Client,
                EnvironmentMode = environment,
                Endpoint = effectiveProfile,
                RoomCode = normalizedRoom,
                MaxPlayers = data.MaxPlayers,
                Handshake = new ConnectionHandshakePayload
                {
                    ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                    PlayerId = playerId,
                    DisplayName = string.IsNullOrWhiteSpace(displayName) ? playerId : displayName,
                    RoomCode = normalizedRoom,
                    AuthToken = authToken ?? string.Empty,
                    EnvironmentMode = environment
                }
            };
        }

        public MatchSessionRequest BuildDedicatedServerRequest(
            NetworkEnvironmentMode environment,
            string roomCode,
            int maxPlayers,
            string bindAddressOverride = null,
            ushort portOverride = 0)
        {
            NetworkConfigData data = _networkConfig != null ? _networkConfig.Data : new NetworkConfigData();
            data.ValidateAndClamp();

            string normalizedRoom = string.IsNullOrWhiteSpace(roomCode)
                ? CreatePrivateRoomCode()
                : RoomCodeGenerator.Normalize(roomCode);

            int clampedMax = Mathf.Clamp(maxPlayers > 0 ? maxPlayers : data.MaxPlayers, 2, 16);
            NetworkEndpointProfile baseProfile = data.GetProfile(environment);

            var effectiveProfile = new NetworkEndpointProfile
            {
                ProfileName = baseProfile.ProfileName,
                ServerAddress = baseProfile.ServerAddress,
                ServerPort = portOverride > 0 ? portOverride : baseProfile.ServerPort,
                BindAddress = string.IsNullOrWhiteSpace(bindAddressOverride) ? baseProfile.BindAddress : bindAddressOverride.Trim(),
                MatchmakingApiBaseUrl = baseProfile.MatchmakingApiBaseUrl,
                PhotonRegion = baseProfile.PhotonRegion,
                UsePhotonSessionRouting = baseProfile.UsePhotonSessionRouting,
                AllowInsecureLocalAuth = baseProfile.AllowInsecureLocalAuth
            };

            CurrentEnvironment = environment;
            CurrentRoomCode = normalizedRoom;

            return new MatchSessionRequest
            {
                Role = NetworkPeerRole.DedicatedServer,
                EnvironmentMode = environment,
                Endpoint = effectiveProfile,
                RoomCode = normalizedRoom,
                MaxPlayers = clampedMax
            };
        }
    }
}
