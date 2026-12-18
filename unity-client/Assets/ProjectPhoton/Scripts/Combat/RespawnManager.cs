using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Tracks authoritative respawn timers for eliminated players and triggers respawn callbacks.
    /// </summary>
    public class RespawnManager : MonoBehaviour
    {
        private readonly Dictionary<string, double> _pendingRespawns = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly List<string> _readyBuffer = new List<string>(8);

        public event Action<string, double> RespawnScheduled; // (playerId, respawnAtServerSeconds)
        public event Action<string> PlayerReadyToRespawn;

        public void ScheduleRespawn(string playerId, double respawnAtSeconds)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return;
            }

            _pendingRespawns[playerId] = respawnAtSeconds;
            RespawnScheduled?.Invoke(playerId, respawnAtSeconds);
        }

        public void CancelRespawn(string playerId)
        {
            if (!string.IsNullOrWhiteSpace(playerId))
            {
                _pendingRespawns.Remove(playerId);
            }
        }

        public float GetRemainingRespawnSeconds(string playerId, double nowSeconds)
        {
            if (string.IsNullOrWhiteSpace(playerId) || !_pendingRespawns.TryGetValue(playerId, out double respawnAt))
            {
                return 0f;
            }

            return (float)Math.Max(0.0, respawnAt - nowSeconds);
        }

        public void Tick(double nowSeconds)
        {
            if (_pendingRespawns.Count == 0)
            {
                return;
            }

            _readyBuffer.Clear();
            foreach (KeyValuePair<string, double> kvp in _pendingRespawns)
            {
                if (nowSeconds >= kvp.Value)
                {
                    _readyBuffer.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _readyBuffer.Count; i++)
            {
                string id = _readyBuffer[i];
                _pendingRespawns.Remove(id);
                PlayerReadyToRespawn?.Invoke(id);
            }
        }
    }
}
