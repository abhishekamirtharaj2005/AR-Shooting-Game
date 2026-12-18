using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Modes
{
    public interface IGameModeRule
    {
        GameModeConfig Config { get; }
        ZoneRuntimeState CurrentZoneState { get; }

        bool CanStart(int connectedPlayerCount);
        PlayerTeam AssignTeam(IReadOnlyCollection<ModePlayerStats> existingPlayers);
        void InitializePlayer(ModePlayerStats player);
        bool ShouldRespawn(ModePlayerStats player);
        void OnElimination(ModePlayerStats attacker, ModePlayerStats victim, Dictionary<PlayerTeam, int> teamScores);
        void Tick(float deltaSeconds, IReadOnlyCollection<ModePlayerStats> players, IReadOnlyDictionary<string, Vec3> playerArenaPositions, Dictionary<PlayerTeam, int> teamScores);
        bool CheckVictory(float elapsedSeconds, IReadOnlyCollection<ModePlayerStats> players, Dictionary<PlayerTeam, int> teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam);
    }

    /// <summary>
    /// Extensible factory allowing new game modes to be registered without modifying combat or networking code.
    /// </summary>
    public static class GameModeFactory
    {
        private static readonly Dictionary<GameModeType, Func<GameModeConfig, IGameModeRule>> Creators =
            new Dictionary<GameModeType, Func<GameModeConfig, IGameModeRule>>
            {
                [GameModeType.FreeForAll] = cfg => new FreeForAllModeRule(cfg),
                [GameModeType.TeamDeathmatch] = cfg => new TeamDeathmatchModeRule(cfg),
                [GameModeType.CaptureTheZone] = cfg => new CaptureTheZoneModeRule(cfg),
                [GameModeType.Survival] = cfg => new SurvivalModeRule(cfg),
            };

        public static void Register(GameModeType modeType, Func<GameModeConfig, IGameModeRule> creator)
        {
            if (creator == null) throw new ArgumentNullException(nameof(creator));
            Creators[modeType] = creator;
        }

        public static IGameModeRule Create(GameModeConfig config)
        {
            GameModeConfig safe = config ?? new GameModeConfig();
            safe.ValidateAndClamp();

            if (Creators.TryGetValue(safe.ModeType, out Func<GameModeConfig, IGameModeRule> creator))
            {
                return creator(safe);
            }

            return new FreeForAllModeRule(safe);
        }
    }

    public abstract class BaseGameModeRule : IGameModeRule
    {
        public GameModeConfig Config { get; }
        public virtual ZoneRuntimeState CurrentZoneState { get; protected set; }

        protected BaseGameModeRule(GameModeConfig config)
        {
            Config = config ?? new GameModeConfig();
            Config.ValidateAndClamp();
        }

        public virtual bool CanStart(int connectedPlayerCount) => connectedPlayerCount >= Config.MinPlayersToStart;

        public virtual PlayerTeam AssignTeam(IReadOnlyCollection<ModePlayerStats> existingPlayers)
        {
            if (!Config.UseTeams)
            {
                return PlayerTeam.None;
            }

            int alpha = 0;
            int beta = 0;
            foreach (ModePlayerStats p in existingPlayers)
            {
                if (p.Team == PlayerTeam.Alpha) alpha++;
                else if (p.Team == PlayerTeam.Beta) beta++;
            }

            return alpha <= beta ? PlayerTeam.Alpha : PlayerTeam.Beta;
        }

        public virtual void InitializePlayer(ModePlayerStats player)
        {
            player.Score = 0;
            player.Kills = 0;
            player.Deaths = 0;
            player.ZoneCaptures = 0;
            player.TimeAliveSeconds = 0f;
            player.RemainingLives = Config.LivesPerPlayer;
            player.IsAlive = true;
            player.IsEliminatedOut = false;
        }

        public virtual bool ShouldRespawn(ModePlayerStats player) => Config.RespawnEnabled && !player.IsEliminatedOut;

        public virtual void OnElimination(ModePlayerStats attacker, ModePlayerStats victim, Dictionary<PlayerTeam, int> teamScores)
        {
            if (victim != null)
            {
                victim.Deaths++;
                victim.IsAlive = false;
            }

            if (attacker != null && victim != null && !string.Equals(attacker.PlayerId, victim.PlayerId, StringComparison.Ordinal))
            {
                attacker.Kills++;
                attacker.Score++;
                if (Config.UseTeams && attacker.Team != PlayerTeam.None)
                {
                    teamScores[attacker.Team] = GetTeamScore(teamScores, attacker.Team) + 1;
                }
            }
        }

        public virtual void Tick(float deltaSeconds, IReadOnlyCollection<ModePlayerStats> players, IReadOnlyDictionary<string, Vec3> playerArenaPositions, Dictionary<PlayerTeam, int> teamScores)
        {
            foreach (ModePlayerStats p in players)
            {
                if (p.IsAlive && !p.IsEliminatedOut)
                {
                    p.TimeAliveSeconds += Math.Max(0f, deltaSeconds);
                }
            }
        }

        public abstract bool CheckVictory(
            float elapsedSeconds,
            IReadOnlyCollection<ModePlayerStats> players,
            Dictionary<PlayerTeam, int> teamScores,
            out VictoryReason reason,
            out string winnerPlayerId,
            out PlayerTeam winnerTeam);

        protected static int GetTeamScore(Dictionary<PlayerTeam, int> teamScores, PlayerTeam team)
        {
            return teamScores != null && teamScores.TryGetValue(team, out int score) ? score : 0;
        }

        protected static string FindTopPlayer(IReadOnlyCollection<ModePlayerStats> players)
        {
            ModePlayerStats best = null;
            foreach (ModePlayerStats p in players)
            {
                if (best == null ||
                    p.Score > best.Score ||
                    (p.Score == best.Score && p.Kills > best.Kills) ||
                    (p.Score == best.Score && p.Kills == best.Kills && p.Deaths < best.Deaths))
                {
                    best = p;
                }
            }

            return best?.PlayerId ?? string.Empty;
        }
    }

    public sealed class FreeForAllModeRule : BaseGameModeRule
    {
        public FreeForAllModeRule(GameModeConfig config) : base(config) { }

        public override bool CheckVictory(float elapsedSeconds, IReadOnlyCollection<ModePlayerStats> players, Dictionary<PlayerTeam, int> teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam)
        {
            winnerTeam = PlayerTeam.None;
            foreach (ModePlayerStats p in players)
            {
                if (p.Score >= Config.ScoreLimit)
                {
                    reason = VictoryReason.ScoreLimitReached;
                    winnerPlayerId = p.PlayerId;
                    return true;
                }
            }

            if (elapsedSeconds >= Config.MatchDurationSeconds)
            {
                reason = VictoryReason.TimeLimitExpired;
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            reason = VictoryReason.None;
            winnerPlayerId = string.Empty;
            return false;
        }
    }

    public sealed class TeamDeathmatchModeRule : BaseGameModeRule
    {
        public TeamDeathmatchModeRule(GameModeConfig config) : base(config) { }

        public override bool CheckVictory(float elapsedSeconds, IReadOnlyCollection<ModePlayerStats> players, Dictionary<PlayerTeam, int> teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam)
        {
            int alpha = GetTeamScore(teamScores, PlayerTeam.Alpha);
            int beta = GetTeamScore(teamScores, PlayerTeam.Beta);

            if (alpha >= Config.ScoreLimit || beta >= Config.ScoreLimit)
            {
                reason = VictoryReason.ScoreLimitReached;
                winnerTeam = alpha >= beta ? PlayerTeam.Alpha : PlayerTeam.Beta;
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            if (elapsedSeconds >= Config.MatchDurationSeconds)
            {
                reason = VictoryReason.TimeLimitExpired;
                winnerTeam = alpha > beta ? PlayerTeam.Alpha : (beta > alpha ? PlayerTeam.Beta : PlayerTeam.None);
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            reason = VictoryReason.None;
            winnerPlayerId = string.Empty;
            winnerTeam = PlayerTeam.None;
            return false;
        }
    }

    public sealed class CaptureTheZoneModeRule : BaseGameModeRule
    {
        private float _alphaPointBuffer;
        private float _betaPointBuffer;
        private ZoneRuntimeState _zone;

        public override ZoneRuntimeState CurrentZoneState => _zone;

        public CaptureTheZoneModeRule(GameModeConfig config) : base(config)
        {
            _zone = new ZoneRuntimeState
            {
                ZoneId = "ZONE_ALPHA_CORE",
                CenterArena = Config.ZoneCenterArena,
                RadiusMeters = Config.ZoneRadiusMeters,
                OwnerTeam = PlayerTeam.None,
                CapturingTeam = PlayerTeam.None,
                CaptureProgress01 = 0f,
                IsContested = false
            };
        }

        public override void Tick(float deltaSeconds, IReadOnlyCollection<ModePlayerStats> players, IReadOnlyDictionary<string, Vec3> playerArenaPositions, Dictionary<PlayerTeam, int> teamScores)
        {
            base.Tick(deltaSeconds, players, playerArenaPositions, teamScores);
            if (deltaSeconds <= 0f) return;

            bool alphaIn = false;
            bool betaIn = false;
            var capturers = new List<ModePlayerStats>();

            if (playerArenaPositions != null)
            {
                foreach (ModePlayerStats p in players)
                {
                    if (!p.IsAlive || p.IsEliminatedOut) continue;
                    if (!playerArenaPositions.TryGetValue(p.PlayerId, out Vec3 pos)) continue;

                    float dx = pos.X - _zone.CenterArena.X;
                    float dz = pos.Z - _zone.CenterArena.Z;
                    if (dx * dx + dz * dz <= _zone.RadiusMeters * _zone.RadiusMeters)
                    {
                        if (p.Team == PlayerTeam.Alpha) { alphaIn = true; capturers.Add(p); }
                        else if (p.Team == PlayerTeam.Beta) { betaIn = true; capturers.Add(p); }
                    }
                }
            }

            _zone.IsContested = alphaIn && betaIn;
            if (!_zone.IsContested)
            {
                PlayerTeam activeTeam = alphaIn ? PlayerTeam.Alpha : (betaIn ? PlayerTeam.Beta : PlayerTeam.None);
                if (activeTeam != PlayerTeam.None && activeTeam != _zone.OwnerTeam)
                {
                    if (_zone.CapturingTeam != activeTeam)
                    {
                        _zone.CapturingTeam = activeTeam;
                        _zone.CaptureProgress01 = 0f;
                    }

                    _zone.CaptureProgress01 = Math.Min(1f, _zone.CaptureProgress01 + deltaSeconds / Config.ZoneCaptureTimeSeconds);
                    if (_zone.CaptureProgress01 >= 1f)
                    {
                        _zone.OwnerTeam = activeTeam;
                        _zone.CapturingTeam = PlayerTeam.None;
                        _zone.CaptureProgress01 = 0f;
                        for (int i = 0; i < capturers.Count; i++)
                        {
                            capturers[i].ZoneCaptures++;
                            capturers[i].Score += 5;
                        }
                    }
                }
            }

            // Held zone continuously generates team score
            if (_zone.OwnerTeam == PlayerTeam.Alpha)
            {
                _alphaPointBuffer += Config.ZoneHoldPointsPerSecond * deltaSeconds;
                int pts = (int)_alphaPointBuffer;
                if (pts > 0)
                {
                    _alphaPointBuffer -= pts;
                    teamScores[PlayerTeam.Alpha] = GetTeamScore(teamScores, PlayerTeam.Alpha) + pts;
                }
            }
            else if (_zone.OwnerTeam == PlayerTeam.Beta)
            {
                _betaPointBuffer += Config.ZoneHoldPointsPerSecond * deltaSeconds;
                int pts = (int)_betaPointBuffer;
                if (pts > 0)
                {
                    _betaPointBuffer -= pts;
                    teamScores[PlayerTeam.Beta] = GetTeamScore(teamScores, PlayerTeam.Beta) + pts;
                }
            }
        }

        public override bool CheckVictory(float elapsedSeconds, IReadOnlyCollection<ModePlayerStats> players, Dictionary<PlayerTeam, int> teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam)
        {
            int alpha = GetTeamScore(teamScores, PlayerTeam.Alpha);
            int beta = GetTeamScore(teamScores, PlayerTeam.Beta);

            if (alpha >= Config.ScoreLimit || beta >= Config.ScoreLimit)
            {
                reason = VictoryReason.ScoreLimitReached;
                winnerTeam = alpha >= beta ? PlayerTeam.Alpha : PlayerTeam.Beta;
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            if (elapsedSeconds >= Config.MatchDurationSeconds)
            {
                reason = VictoryReason.TimeLimitExpired;
                winnerTeam = alpha > beta ? PlayerTeam.Alpha : (beta > alpha ? PlayerTeam.Beta : PlayerTeam.None);
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            reason = VictoryReason.None;
            winnerPlayerId = string.Empty;
            winnerTeam = PlayerTeam.None;
            return false;
        }
    }

    public sealed class SurvivalModeRule : BaseGameModeRule
    {
        public SurvivalModeRule(GameModeConfig config) : base(config) { }

        public override void InitializePlayer(ModePlayerStats player)
        {
            base.InitializePlayer(player);
            player.RemainingLives = Math.Max(1, Config.LivesPerPlayer > 0 ? Config.LivesPerPlayer : 1);
        }

        public override void OnElimination(ModePlayerStats attacker, ModePlayerStats victim, Dictionary<PlayerTeam, int> teamScores)
        {
            base.OnElimination(attacker, victim, teamScores);
            if (victim != null)
            {
                victim.RemainingLives = Math.Max(0, victim.RemainingLives - 1);
                if (victim.RemainingLives == 0)
                {
                    victim.IsEliminatedOut = true;
                }
            }
        }

        public override bool CheckVictory(float elapsedSeconds, IReadOnlyCollection<ModePlayerStats> players, Dictionary<PlayerTeam, int> teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam)
        {
            winnerTeam = PlayerTeam.None;
            int activeSurvivors = 0;
            string lastSurvivorId = string.Empty;

            foreach (ModePlayerStats p in players)
            {
                if (!p.IsEliminatedOut)
                {
                    activeSurvivors++;
                    lastSurvivorId = p.PlayerId;
                }
            }

            if (players.Count >= 2 && activeSurvivors <= 1)
            {
                reason = VictoryReason.LastPlayerStanding;
                winnerPlayerId = activeSurvivors == 1 ? lastSurvivorId : FindTopPlayer(players);
                return true;
            }

            if (elapsedSeconds >= Config.MatchDurationSeconds)
            {
                reason = VictoryReason.TimeLimitExpired;
                winnerPlayerId = FindTopPlayer(players);
                return true;
            }

            reason = VictoryReason.None;
            winnerPlayerId = string.Empty;
            return false;
        }
    }
}
