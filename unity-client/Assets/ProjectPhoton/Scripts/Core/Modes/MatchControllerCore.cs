using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Modes
{
    /// <summary>
    /// Server-authoritative match lifecycle controller managing any IGameModeRule:
    /// timers, team assignment, scores, kills/deaths, respawn eligibility, victory enforcement,
    /// and trusted XP/results generation.
    /// </summary>
    public sealed class MatchControllerCore
    {
        private readonly Dictionary<string, ModePlayerStats> _players =
            new Dictionary<string, ModePlayerStats>(StringComparer.Ordinal);
        private readonly Dictionary<PlayerTeam, int> _teamScores = new Dictionary<PlayerTeam, int>
        {
            [PlayerTeam.Alpha] = 0,
            [PlayerTeam.Beta] = 0
        };

        private IGameModeRule _rule;

        public string MatchId { get; private set; } = string.Empty;
        public string RoomCode { get; private set; } = string.Empty;
        public MatchPhase Phase { get; private set; } = MatchPhase.WaitingForPlayers;
        public float ElapsedSeconds { get; private set; }
        public float RemainingSeconds => _rule != null ? Math.Max(0f, _rule.Config.MatchDurationSeconds - ElapsedSeconds) : 0f;
        public IGameModeRule ActiveRule => _rule;
        public IReadOnlyCollection<ModePlayerStats> Players => _players.Values;
        public IReadOnlyDictionary<PlayerTeam, int> TeamScores => _teamScores;
        public MatchResultsSnapshot FinalResults { get; private set; }

        public event Action MatchStarted;
        public event Action<MatchResultsSnapshot> MatchCompleted;

        public void CreateMatch(string matchId, string roomCode, GameModeConfig config)
        {
            MatchId = string.IsNullOrWhiteSpace(matchId) ? Guid.NewGuid().ToString("N") : matchId;
            RoomCode = roomCode ?? string.Empty;
            _rule = GameModeFactory.Create(config);
            _players.Clear();
            _teamScores[PlayerTeam.Alpha] = 0;
            _teamScores[PlayerTeam.Beta] = 0;
            ElapsedSeconds = 0f;
            FinalResults = null;
            Phase = MatchPhase.WaitingForPlayers;
        }

        public ModePlayerStats RegisterPlayer(string playerId)
        {
            if (_rule == null || string.IsNullOrWhiteSpace(playerId))
            {
                return null;
            }

            if (_players.TryGetValue(playerId, out ModePlayerStats existing))
            {
                return existing;
            }

            var stats = new ModePlayerStats
            {
                PlayerId = playerId,
                Team = _rule.AssignTeam(_players.Values)
            };
            _rule.InitializePlayer(stats);
            _players[playerId] = stats;
            return stats;
        }

        public bool TryStartMatch()
        {
            if (_rule == null || Phase != MatchPhase.WaitingForPlayers || !_rule.CanStart(_players.Count))
            {
                return false;
            }

            Phase = MatchPhase.Active;
            ElapsedSeconds = 0f;
            MatchStarted?.Invoke();
            return true;
        }

        public bool RecordElimination(string attackerPlayerId, string victimPlayerId, double serverNowSeconds)
        {
            if (Phase != MatchPhase.Active || _rule == null)
            {
                return false;
            }

            _players.TryGetValue(attackerPlayerId ?? string.Empty, out ModePlayerStats attacker);
            _players.TryGetValue(victimPlayerId ?? string.Empty, out ModePlayerStats victim);
            if (victim == null)
            {
                return false;
            }

            _rule.OnElimination(attacker, victim, _teamScores);
            EvaluateVictory(serverNowSeconds);
            return true;
        }

        public bool ShouldRespawnPlayer(string playerId)
        {
            if (_rule == null || !_players.TryGetValue(playerId, out ModePlayerStats p))
            {
                return false;
            }

            return _rule.ShouldRespawn(p);
        }

        public void MarkPlayerRespawned(string playerId)
        {
            if (_players.TryGetValue(playerId, out ModePlayerStats p) && !p.IsEliminatedOut)
            {
                p.IsAlive = true;
            }
        }

        public void Tick(float deltaSeconds, double serverNowSeconds, IReadOnlyDictionary<string, Vec3> playerArenaPositions = null)
        {
            if (Phase != MatchPhase.Active || _rule == null || deltaSeconds <= 0f)
            {
                return;
            }

            ElapsedSeconds += deltaSeconds;
            _rule.Tick(deltaSeconds, _players.Values, playerArenaPositions, _teamScores);
            EvaluateVictory(serverNowSeconds);
        }

        private void EvaluateVictory(double serverNowSeconds)
        {
            if (Phase != MatchPhase.Active || _rule == null)
            {
                return;
            }

            if (_rule.CheckVictory(ElapsedSeconds, _players.Values, _teamScores, out VictoryReason reason, out string winnerPlayerId, out PlayerTeam winnerTeam))
            {
                Phase = MatchPhase.PostMatch;
                var xpAwards = new Dictionary<string, int>(StringComparer.Ordinal);
                var resultsList = new List<ModePlayerStats>(_players.Count);

                foreach (ModePlayerStats p in _players.Values)
                {
                    bool isWinner = _rule.Config.UseTeams
                        ? (winnerTeam != PlayerTeam.None && p.Team == winnerTeam)
                        : string.Equals(p.PlayerId, winnerPlayerId, StringComparison.Ordinal);

                    xpAwards[p.PlayerId] = ProgressionCalculator.ComputeMatchXpReward(p.Kills, p.ZoneCaptures, isWinner, matchCompleted: true);
                    resultsList.Add(p);
                }

                FinalResults = new MatchResultsSnapshot
                {
                    MatchId = MatchId,
                    RoomCode = RoomCode,
                    ModeType = _rule.Config.ModeType,
                    ElapsedSeconds = ElapsedSeconds,
                    WinnerPlayerId = winnerPlayerId,
                    WinnerTeam = winnerTeam,
                    Reason = reason,
                    TeamScores = new Dictionary<PlayerTeam, int>(_teamScores),
                    PlayerResults = resultsList,
                    XpAwards = xpAwards,
                    ServerTimestampSeconds = serverNowSeconds
                };

                MatchCompleted?.Invoke(FinalResults);
            }
        }
    }
}
