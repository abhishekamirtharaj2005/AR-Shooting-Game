using System.Collections.Generic;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Server-side lag-compensated hit detection and line-of-sight verification system
    /// backed by PoseHistoryBuffer and analytic HitDetectionCore intersection math.
    /// </summary>
    public class HitDetectionSystem : MonoBehaviour
    {
        [SerializeField] private HitboxManager _hitboxManager;

        private readonly Dictionary<string, PoseHistoryBuffer> _poseHistories =
            new Dictionary<string, PoseHistoryBuffer>();

        private void Awake()
        {
            if (_hitboxManager == null)
            {
                _hitboxManager = GetComponentInChildren<HitboxManager>() ?? FindFirstObjectByType<HitboxManager>();
            }
        }

        public void Configure(HitboxManager hitboxManager)
        {
            _hitboxManager = hitboxManager;
        }

        public void RecordServerAcceptedPose(
            string playerId,
            double serverTimestampSeconds,
            RigidPose arenaPose,
            bool isCalibrated,
            bool isCombatAllowed,
            float maxHistorySeconds = 1.0f,
            int maxHistorySamples = 64)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return;
            }

            if (!_poseHistories.TryGetValue(playerId, out PoseHistoryBuffer buffer))
            {
                buffer = new PoseHistoryBuffer(maxHistorySeconds, maxHistorySamples);
                _poseHistories[playerId] = buffer;
            }

            buffer.RecordPose(serverTimestampSeconds, arenaPose, isCalibrated, isCombatAllowed);
        }

        public HitDetectionResult EvaluateLagCompensatedShot(
            string shooterPlayerId,
            Vec3 originArena,
            Vec3 directionArena,
            float maxRangeMeters,
            double rewindTimestampSeconds,
            IEnumerable<string> eligibleTargetIds)
        {
            if (!HitDetectionCore.TryNormalizeDirection(directionArena, out Vec3 unitDir))
            {
                return new HitDetectionResult { DidHitPlayer = false };
            }

            var targets = new List<TargetHitboxVolume>();
            if (eligibleTargetIds != null)
            {
                foreach (string targetId in eligibleTargetIds)
                {
                    if (string.Equals(targetId, shooterPlayerId, System.StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (_poseHistories.TryGetValue(targetId, out PoseHistoryBuffer history) &&
                        history.TrySampleAt(rewindTimestampSeconds, out PoseHistoryBuffer.Entry entry))
                    {
                        targets.Add(new TargetHitboxVolume
                        {
                            PlayerId = targetId,
                            ArenaPose = entry.ArenaPose
                        });
                    }
                }
            }

            PlayerHitboxDefinition hitbox = _hitboxManager != null ? _hitboxManager.HitboxDefinition : new PlayerHitboxDefinition();
            IReadOnlyList<ArenaObstacleBox> obstacles = _hitboxManager != null ? _hitboxManager.ArenaObstacles : null;

            return HitDetectionCore.EvaluateShotRay(originArena, unitDir, maxRangeMeters, hitbox, targets, obstacles);
        }

        public void ClearHistories()
        {
            _poseHistories.Clear();
        }
    }
}
