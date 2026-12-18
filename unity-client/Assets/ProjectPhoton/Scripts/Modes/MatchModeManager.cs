using System;
using System.Collections.Generic;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Modes;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Modes
{
    /// <summary>
    /// Server-authoritative match lifecycle coordinator running any registered IGameModeRule
    /// without coupling combat or networking systems to specific mode rules.
    /// </summary>
    public class MatchModeManager : MonoBehaviour
    {
        [SerializeField] private GameModeConfiguration _modeConfiguration;
        [SerializeField] private bool _isServerAuthority;

        private readonly MatchControllerCore _controller = new MatchControllerCore();
        private readonly Dictionary<string, Vec3> _latestPlayerArenaPositions =
            new Dictionary<string, Vec3>(StringComparer.Ordinal);

        public MatchPhase CurrentPhase => _controller.Phase;
        public float RemainingSeconds => _controller.RemainingSeconds;
        public float ElapsedSeconds => _controller.ElapsedSeconds;
        public MatchResultsSnapshot FinalResults => _controller.FinalResults;
        public ZoneRuntimeState ZoneState => _controller.ActiveRule != null ? _controller.ActiveRule.CurrentZoneState : default;

        public event Action MatchStarted;
        public event Action<MatchResultsSnapshot> MatchCompleted;

        private void Awake()
        {
            if (_modeConfiguration == null)
            {
                _modeConfiguration = Resources.Load<GameModeConfiguration>("DefaultGameModeConfiguration")
                                     ?? GameModeConfiguration.CreateRuntimeDefault();
            }

            _controller.MatchStarted += () => MatchStarted?.Invoke();
            _controller.MatchCompleted += results => MatchCompleted?.Invoke(results);
        }

        private void Update()
        {
            if (!_isServerAuthority || _controller.Phase != MatchPhase.Active)
            {
                return;
            }

            _controller.Tick(Time.unscaledDeltaTime, Time.realtimeSinceStartupAsDouble, _latestPlayerArenaPositions);
        }

        public void Configure(GameModeConfiguration config, bool isServerAuthority)
        {
            _modeConfiguration = config;
            _isServerAuthority = isServerAuthority;
        }

        public void CreateServerMatch(string matchId, string roomCode, GameModeType modeType)
        {
            if (!_isServerAuthority)
            {
                Debug.LogWarning("[MatchModeManager] Ignored CreateServerMatch on non-server peer.");
                return;
            }

            GameModeConfig preset = _modeConfiguration != null
                ? _modeConfiguration.GetPreset(modeType)
                : GameModeConfig.CreateDefault(modeType);
            _controller.CreateMatch(matchId, roomCode, preset);
            _latestPlayerArenaPositions.Clear();
        }

        public ModePlayerStats RegisterPlayer(string playerId) => _controller.RegisterPlayer(playerId);

        public bool TryStartMatch() => _isServerAuthority && _controller.TryStartMatch();

        public void UpdatePlayerArenaPosition(string playerId, Vec3 arenaPosition)
        {
            if (!string.IsNullOrWhiteSpace(playerId) && arenaPosition.IsFinite)
            {
                _latestPlayerArenaPositions[playerId] = arenaPosition;
            }
        }

        public bool RecordElimination(string attackerId, string victimId)
        {
            if (!_isServerAuthority)
            {
                return false;
            }

            return _controller.RecordElimination(attackerId, victimId, Time.realtimeSinceStartupAsDouble);
        }

        public bool ShouldRespawnPlayer(string playerId) => _controller.ShouldRespawnPlayer(playerId);

        public void MarkPlayerRespawned(string playerId) => _controller.MarkPlayerRespawned(playerId);
    }
}
