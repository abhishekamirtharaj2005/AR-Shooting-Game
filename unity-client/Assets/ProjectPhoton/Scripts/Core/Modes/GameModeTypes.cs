using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Modes
{
    public enum GameModeType
    {
        FreeForAll = 0,
        TeamDeathmatch = 1,
        CaptureTheZone = 2,
        Survival = 3
    }

    public enum VictoryReason
    {
        None = 0,
        ScoreLimitReached = 1,
        TimeLimitExpired = 2,
        LastPlayerStanding = 3,
        ManualAbort = 4
    }

    /// <summary>
    /// Configurable parameters for any modular Project Photon game mode.
    /// </summary>
    [Serializable]
    public class GameModeConfig
    {
        public GameModeType ModeType = GameModeType.FreeForAll;
        public string DisplayName = "FREE FOR ALL";
        public float MatchDurationSeconds = 300.0f;
        public int ScoreLimit = 20;
        public int MinPlayersToStart = 2;
        public int MaxPlayers = 4;
        public bool UseTeams = false;
        public bool AllowFriendlyFire = false;
        public bool RespawnEnabled = true;
        public float RespawnDelaySeconds = 4.0f;
        public int LivesPerPlayer = 0; // 0 = unlimited (used by Survival when > 0)

        // Capture The Zone settings
        public Vec3 ZoneCenterArena = Vec3.Zero;
        public float ZoneRadiusMeters = 2.5f;
        public float ZoneCaptureTimeSeconds = 4.0f;
        public float ZoneHoldPointsPerSecond = 2.0f;

        public void ValidateAndClamp()
        {
            if (string.IsNullOrWhiteSpace(DisplayName)) DisplayName = ModeType.ToString();
            MatchDurationSeconds = ClampFloat(MatchDurationSeconds, 10f, 3600f);
            ScoreLimit = Math.Max(1, Math.Min(1000, ScoreLimit));
            MaxPlayers = Math.Max(2, Math.Min(16, MaxPlayers));
            MinPlayersToStart = Math.Max(1, Math.Min(MaxPlayers, MinPlayersToStart));
            RespawnDelaySeconds = ClampFloat(RespawnDelaySeconds, 0.5f, 30f);
            LivesPerPlayer = Math.Max(0, Math.Min(20, LivesPerPlayer));
            ZoneRadiusMeters = ClampFloat(ZoneRadiusMeters, 0.5f, 25f);
            ZoneCaptureTimeSeconds = ClampFloat(ZoneCaptureTimeSeconds, 0.5f, 30f);
            ZoneHoldPointsPerSecond = ClampFloat(ZoneHoldPointsPerSecond, 0.1f, 25f);
        }

        public static GameModeConfig CreateDefault(GameModeType mode)
        {
            return mode switch
            {
                GameModeType.TeamDeathmatch => new GameModeConfig
                {
                    ModeType = GameModeType.TeamDeathmatch,
                    DisplayName = "TEAM DEATHMATCH",
                    MatchDurationSeconds = 300f,
                    ScoreLimit = 30,
                    UseTeams = true,
                    AllowFriendlyFire = false,
                    RespawnEnabled = true,
                    RespawnDelaySeconds = 4f
                },
                GameModeType.CaptureTheZone => new GameModeConfig
                {
                    ModeType = GameModeType.CaptureTheZone,
                    DisplayName = "CAPTURE THE ZONE",
                    MatchDurationSeconds = 300f,
                    ScoreLimit = 100,
                    UseTeams = true,
                    AllowFriendlyFire = false,
                    RespawnEnabled = true,
                    RespawnDelaySeconds = 4f,
                    ZoneCenterArena = Vec3.Zero,
                    ZoneRadiusMeters = 2.5f,
                    ZoneCaptureTimeSeconds = 4.0f,
                    ZoneHoldPointsPerSecond = 2.0f
                },
                GameModeType.Survival => new GameModeConfig
                {
                    ModeType = GameModeType.Survival,
                    DisplayName = "SURVIVAL",
                    MatchDurationSeconds = 240f,
                    ScoreLimit = 100,
                    UseTeams = false,
                    AllowFriendlyFire = true,
                    RespawnEnabled = true,
                    RespawnDelaySeconds = 3f,
                    LivesPerPlayer = 2
                },
                _ => new GameModeConfig
                {
                    ModeType = GameModeType.FreeForAll,
                    DisplayName = "FREE FOR ALL",
                    MatchDurationSeconds = 240f,
                    ScoreLimit = 15,
                    UseTeams = false,
                    AllowFriendlyFire = true,
                    RespawnEnabled = true,
                    RespawnDelaySeconds = 3.5f
                }
            };
        }

        private static float ClampFloat(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    public struct ZoneRuntimeState
    {
        public string ZoneId;
        public Vec3 CenterArena;
        public float RadiusMeters;
        public PlayerTeam OwnerTeam;
        public PlayerTeam CapturingTeam;
        public float CaptureProgress01;
        public bool IsContested;
    }

    public sealed class ModePlayerStats
    {
        public string PlayerId = string.Empty;
        public PlayerTeam Team = PlayerTeam.None;
        public int Score;
        public int Kills;
        public int Deaths;
        public int ZoneCaptures;
        public float TimeAliveSeconds;
        public int RemainingLives;
        public bool IsAlive = true;
        public bool IsEliminatedOut;
    }

    public sealed class MatchResultsSnapshot
    {
        public string MatchId = string.Empty;
        public string RoomCode = string.Empty;
        public GameModeType ModeType;
        public float ElapsedSeconds;
        public string WinnerPlayerId = string.Empty;
        public PlayerTeam WinnerTeam = PlayerTeam.None;
        public VictoryReason Reason = VictoryReason.None;
        public Dictionary<PlayerTeam, int> TeamScores = new Dictionary<PlayerTeam, int>();
        public List<ModePlayerStats> PlayerResults = new List<ModePlayerStats>();
        public Dictionary<string, int> XpAwards = new Dictionary<string, int>(StringComparer.Ordinal);
        public double ServerTimestampSeconds;
    }

    /// <summary>
    /// Shared deterministic progression math (mirrors backend Python formula 1-to-1).
    /// Only server/backend may apply the resulting XP and level values.
    /// </summary>
    public static class ProgressionCalculator
    {
        public static int ComputeLevelForXp(int totalXp)
        {
            if (totalXp <= 0) return 1;
            return 1 + (int)Math.Floor(Math.Sqrt(totalXp / 100.0));
        }

        public static int XpRequiredForLevel(int level)
        {
            if (level <= 1) return 0;
            int n = level - 1;
            return 100 * n * n;
        }

        public static int ComputeMatchXpReward(int kills, int zoneCaptures, bool isWinner, bool matchCompleted)
        {
            int xp = matchCompleted ? 50 : 0;
            xp += Math.Max(0, kills) * 25;
            xp += Math.Max(0, zoneCaptures) * 35;
            if (isWinner) xp += 100;
            return xp;
        }

        public static bool IsWeaponUnlocked(int playerLevel, int requiredUnlockLevel)
        {
            return Math.Max(1, playerLevel) >= Math.Max(1, requiredUnlockLevel);
        }
    }
}
