using System;
using System.Text;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Networking
{
    public enum NetworkEnvironmentMode
    {
        LocalWifi = 0,
        Internet = 1
    }

    public enum NetworkPeerRole
    {
        Client = 0,
        DedicatedServer = 1
    }

    public enum PlayerTeam
    {
        None = 0,
        Alpha = 1,
        Beta = 2
    }

    public enum MatchPhase
    {
        WaitingForPlayers = 0,
        Warmup = 1,
        Countdown = 2,
        Active = 3,
        Paused = 4,
        PostMatch = 5
    }

    public enum NetworkConnectionState
    {
        Disconnected = 0,
        Authenticating = 1,
        Connecting = 2,
        Connected = 3,
        Reconnecting = 4,
        ShuttingDown = 5,
        Failed = 6
    }

    public enum ConnectionQualityGrade
    {
        Unknown = 0,
        Excellent = 1,
        Good = 2,
        Fair = 3,
        Poor = 4,
        Lost = 5
    }

    public enum NetworkCombatEventType
    {
        None = 0,
        FireIntent = 1,
        ReloadStarted = 2,
        ReloadCompleted = 3,
        TrackingStateChanged = 4,
        MatchPhaseChanged = 5,
        PlayerJoined = 6,
        PlayerLeft = 7,
        PlayerReconnected = 8
    }

    public enum HandshakeRejectReason
    {
        None = 0,
        InvalidPayload = 1,
        ProtocolVersionMismatch = 2,
        MissingAuthentication = 3,
        InvalidRoomCode = 4,
        ServerFull = 5,
        BannedOrRevoked = 6
    }

    /// <summary>
    /// Independent endpoint configuration for either a Local Wi-Fi dedicated server
    /// or a cloud-hosted Internet dedicated Unity server build.
    /// </summary>
    [Serializable]
    public class NetworkEndpointProfile
    {
        public string ProfileName = "Local Wi-Fi Dedicated Server";
        public string ServerAddress = "192.168.1.100";
        public ushort ServerPort = 27015;
        public string BindAddress = "0.0.0.0";
        public string MatchmakingApiBaseUrl = string.Empty;
        public string PhotonRegion = string.Empty;
        public bool UsePhotonSessionRouting = false;
        public bool AllowInsecureLocalAuth = false;

        public void ValidateAndClamp()
        {
            if (string.IsNullOrWhiteSpace(ServerAddress))
            {
                ServerAddress = "127.0.0.1";
            }

            if (ServerPort == 0)
            {
                ServerPort = 27015;
            }

            if (string.IsNullOrWhiteSpace(BindAddress))
            {
                BindAddress = "0.0.0.0";
            }
        }

        public bool IsValidClientEndpoint(out string error)
        {
            ValidateAndClamp();
            if (UsePhotonSessionRouting)
            {
                if (string.IsNullOrWhiteSpace(PhotonRegion))
                {
                    error = "Photon region must be configured when Photon session routing is enabled.";
                    return false;
                }

                error = string.Empty;
                return true;
            }

            if (string.IsNullOrWhiteSpace(ServerAddress) || ServerPort == 0)
            {
                error = "Dedicated server IP/host and port must be configured.";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }

    /// <summary>
    /// Platform-independent multiplayer configuration supporting 2-4, 8, or 16 players,
    /// 15-20 Hz pose synchronization, interpolation, reconnection, and independent Local/Internet profiles.
    /// </summary>
    [Serializable]
    public class NetworkConfigData
    {
        public const int CurrentProtocolVersion = 1;

        public NetworkEnvironmentMode ActiveEnvironment = NetworkEnvironmentMode.LocalWifi;
        public int MaxPlayers = 4; // Initial target 2-4; configurable up to 8 and 16.
        public int MinPlayersToStart = 2;
        public int PoseSyncRateHz = 20; // Target 15-20 updates/sec.
        public float RemoteInterpolationBackTimeSeconds = 0.12f;
        public float MaxExtrapolationSeconds = 0.08f;
        public float ReconnectGraceSeconds = 30.0f;
        public float MaxReconnectAttempts = 5;
        public float BaseReconnectDelaySeconds = 1.0f;
        public float MaxReconnectDelaySeconds = 12.0f;
        public float HeartbeatTimeoutSeconds = 6.0f;
        public bool RequireAuthentication = true;
        public bool RequireRoomCode = true;
        public int RoomCodeLength = 6;

        public NetworkEndpointProfile LocalWifiProfile = new NetworkEndpointProfile
        {
            ProfileName = "Local Wi-Fi (LAN Dedicated Server)",
            ServerAddress = "192.168.1.100",
            ServerPort = 27015,
            BindAddress = "0.0.0.0",
            MatchmakingApiBaseUrl = "http://192.168.1.100:8000",
            PhotonRegion = string.Empty,
            UsePhotonSessionRouting = false,
            AllowInsecureLocalAuth = false
        };

        public NetworkEndpointProfile InternetProfile = new NetworkEndpointProfile
        {
            ProfileName = "Internet (Cloud Dedicated Unity Server)",
            ServerAddress = "arena.example.invalid",
            ServerPort = 27015,
            BindAddress = "0.0.0.0",
            MatchmakingApiBaseUrl = "https://api.example.invalid",
            PhotonRegion = "us",
            UsePhotonSessionRouting = false,
            AllowInsecureLocalAuth = false
        };

        public void ValidateAndClamp()
        {
            MaxPlayers = ClampInt(MaxPlayers, 2, 16);
            MinPlayersToStart = ClampInt(MinPlayersToStart, 1, MaxPlayers);
            PoseSyncRateHz = ClampInt(PoseSyncRateHz, 10, 60);
            RemoteInterpolationBackTimeSeconds = ClampFloat(RemoteInterpolationBackTimeSeconds, 0.05f, 0.5f);
            MaxExtrapolationSeconds = ClampFloat(MaxExtrapolationSeconds, 0f, 0.25f);
            ReconnectGraceSeconds = ClampFloat(ReconnectGraceSeconds, 5f, 180f);
            MaxReconnectAttempts = ClampFloat(MaxReconnectAttempts, 1f, 20f);
            BaseReconnectDelaySeconds = ClampFloat(BaseReconnectDelaySeconds, 0.25f, 10f);
            MaxReconnectDelaySeconds = ClampFloat(MaxReconnectDelaySeconds, BaseReconnectDelaySeconds, 60f);
            HeartbeatTimeoutSeconds = ClampFloat(HeartbeatTimeoutSeconds, 2f, 30f);
            RoomCodeLength = ClampInt(RoomCodeLength, 4, 10);

            if (LocalWifiProfile == null) LocalWifiProfile = new NetworkEndpointProfile();
            if (InternetProfile == null) InternetProfile = new NetworkEndpointProfile();
            LocalWifiProfile.ValidateAndClamp();
            InternetProfile.ValidateAndClamp();
        }

        public NetworkEndpointProfile GetProfile(NetworkEnvironmentMode mode)
        {
            return mode == NetworkEnvironmentMode.Internet ? InternetProfile : LocalWifiProfile;
        }

        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        private static float ClampFloat(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// Synchronized authoritative snapshot of one player's networked state in Shared Arena coordinates.
    /// </summary>
    [Serializable]
    public struct PlayerNetworkSnapshot
    {
        public string PlayerId;
        public string DisplayName;
        public int SlotIndex;
        public Vec3 ArenaPosition;
        public Quat ArenaRotation;
        public TrackingHealthState TrackingStatus;
        public bool IsCalibrated;
        public bool IsCombatAllowed;
        public int Health;
        public int MaxHealth;
        public int Shield;
        public int MaxShield;
        public int Ammunition;
        public int MagazineSize;
        public bool IsAlive;
        public PlayerTeam Team;
        public MatchPhase MatchStatus;
        public bool IsConnected;
        public double ServerTimestampSeconds;
        public uint SequenceNumber;
    }

    /// <summary>
    /// Time-stamped pose update sent at 15-20 Hz in Shared Arena coordinates.
    /// </summary>
    public struct PoseSyncSample
    {
        public string PlayerId;
        public Vec3 ArenaPosition;
        public Quat ArenaRotation;
        public TrackingHealthState TrackingStatus;
        public bool IsCalibrated;
        public bool IsCombatAllowed;
        public double TimestampSeconds;
        public uint SequenceNumber;
    }

    /// <summary>
    /// Immediate combat or lifecycle event transmitted independently of the 15-20 Hz pose cadence.
    /// Clients only send intent (never damage or hit results).
    /// </summary>
    public struct NetworkCombatEvent
    {
        public string EventId;
        public NetworkCombatEventType EventType;
        public string SourcePlayerId;
        public string TargetPlayerId;
        public string WeaponId;
        public Vec3 ArenaOrigin;
        public Vec3 ArenaDirection;
        public double ServerTimestampSeconds;
        public uint SequenceNumber;
    }

    /// <summary>
    /// Authenticated handshake payload serialized into Fusion's ConnectionToken byte[].
    /// Never exposes raw AuthToken in ToString()/logs.
    /// </summary>
    public sealed class ConnectionHandshakePayload
    {
        public int ProtocolVersion = NetworkConfigData.CurrentProtocolVersion;
        public string PlayerId = string.Empty;
        public string DisplayName = string.Empty;
        public string RoomCode = string.Empty;
        public string AuthToken = string.Empty;
        public NetworkEnvironmentMode EnvironmentMode = NetworkEnvironmentMode.LocalWifi;

        public byte[] ToUtf8Bytes()
        {
            string safe = string.Join("|",
                ProtocolVersion,
                Escape(PlayerId),
                Escape(DisplayName),
                Escape(RoomCode),
                Escape(AuthToken),
                (int)EnvironmentMode);
            return Encoding.UTF8.GetBytes(safe);
        }

        public static bool TryParse(byte[] tokenBytes, out ConnectionHandshakePayload payload)
        {
            payload = null;
            if (tokenBytes == null || tokenBytes.Length == 0 || tokenBytes.Length > 4096)
            {
                return false;
            }

            string raw = Encoding.UTF8.GetString(tokenBytes);
            string[] parts = raw.Split('|');
            if (parts.Length != 6)
            {
                return false;
            }

            if (!int.TryParse(parts[0], out int version) ||
                !int.TryParse(parts[5], out int envInt) ||
                !Enum.IsDefined(typeof(NetworkEnvironmentMode), envInt))
            {
                return false;
            }

            payload = new ConnectionHandshakePayload
            {
                ProtocolVersion = version,
                PlayerId = Unescape(parts[1]),
                DisplayName = Unescape(parts[2]),
                RoomCode = Unescape(parts[3]),
                AuthToken = Unescape(parts[4]),
                EnvironmentMode = (NetworkEnvironmentMode)envInt
            };
            return true;
        }

        public override string ToString()
        {
            string tokenState = string.IsNullOrEmpty(AuthToken) ? "<empty>" : "<redacted>";
            return $"Handshake(v={ProtocolVersion}, PlayerId='{PlayerId}', Room='{RoomCode}', Env={EnvironmentMode}, Token={tokenState})";
        }

        private static string Escape(string s) =>
            string.IsNullOrEmpty(s) ? string.Empty : Uri.EscapeDataString(s);

        private static string Unescape(string s) =>
            string.IsNullOrEmpty(s) ? string.Empty : Uri.UnescapeDataString(s);
    }

    /// <summary>
    /// Descriptor passed to the transport layer when starting a dedicated server or connecting a client.
    /// </summary>
    public sealed class MatchSessionRequest
    {
        public NetworkPeerRole Role;
        public NetworkEnvironmentMode EnvironmentMode;
        public NetworkEndpointProfile Endpoint;
        public string RoomCode = string.Empty;
        public int MaxPlayers = 4;
        public ConnectionHandshakePayload Handshake;
    }

    public struct ConnectionQualitySnapshot
    {
        public float RttMs;
        public float JitterMs;
        public float PacketLossPercent;
        public float SecondsSinceLastPacket;
        public ConnectionQualityGrade Grade;
        public int ReconnectAttempt;
    }
}
