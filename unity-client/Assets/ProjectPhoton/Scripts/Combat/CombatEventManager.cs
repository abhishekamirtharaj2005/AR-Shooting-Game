using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Broadcasts and deduplicates server-confirmed combat events (hit confirmation, damage alerts,
    /// eliminations, respawns, shot rejections) for HUD, VFX, and audio listeners.
    /// </summary>
    public class CombatEventManager : MonoBehaviour
    {
        private readonly HashSet<string> _seenShotIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenOrder = new Queue<string>(256);
        private const int MaxSeenHistory = 512;

        public event Action<ShotResolutionResult> ShotResolved;
        public event Action<ShotResolutionResult> HitConfirmed;
        public event Action<string, string, int, int> DamageNotificationReceived; // (victimId, attackerId, shieldDmg, healthDmg)
        public event Action<string, string, double> PlayerEliminated; // (victimId, attackerId, respawnAt)
        public event Action<string> PlayerRespawned;

        public void PublishShotResolution(ShotResolutionResult result)
        {
            if (!string.IsNullOrWhiteSpace(result.ShotId))
            {
                if (!_seenShotIds.Add(result.ShotId))
                {
                    return;
                }

                _seenOrder.Enqueue(result.ShotId);
                while (_seenOrder.Count > MaxSeenHistory)
                {
                    _seenShotIds.Remove(_seenOrder.Dequeue());
                }
            }

            ShotResolved?.Invoke(result);

            if (result.Accepted && result.DidHit)
            {
                HitConfirmed?.Invoke(result);
                if (result.Damage.Applied)
                {
                    DamageNotificationReceived?.Invoke(
                        result.HitPlayerId,
                        result.ShooterPlayerId,
                        result.Damage.ShieldDamage,
                        result.Damage.HealthDamage);
                }
            }
        }

        public void PublishElimination(string victimId, string attackerId, double respawnAtSeconds)
        {
            PlayerEliminated?.Invoke(victimId, attackerId, respawnAtSeconds);
        }

        public void PublishRespawn(string playerId)
        {
            PlayerRespawned?.Invoke(playerId);
        }

        public void ClearHistory()
        {
            _seenShotIds.Clear();
            _seenOrder.Clear();
        }
    }
}
