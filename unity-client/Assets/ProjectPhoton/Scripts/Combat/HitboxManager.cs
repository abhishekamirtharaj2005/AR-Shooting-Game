using System.Collections.Generic;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Manages arena-space player hitbox geometry (anchored relative to tracked camera pose)
    /// and physical cover/obstacle AABBs for permitted line-of-sight checks.
    /// </summary>
    public class HitboxManager : MonoBehaviour
    {
        [SerializeField] private WeaponConfiguration _weaponConfiguration;
        [SerializeField] private List<ArenaObstacleBox> _arenaObstacles = new List<ArenaObstacleBox>();

        public PlayerHitboxDefinition HitboxDefinition => _weaponConfiguration != null
            ? _weaponConfiguration.HitboxDefinition
            : new PlayerHitboxDefinition();

        public IReadOnlyList<ArenaObstacleBox> ArenaObstacles => _arenaObstacles;

        public void Configure(WeaponConfiguration config)
        {
            _weaponConfiguration = config;
        }

        public void SetObstacles(IEnumerable<ArenaObstacleBox> obstacles)
        {
            _arenaObstacles.Clear();
            if (obstacles != null)
            {
                _arenaObstacles.AddRange(obstacles);
            }
        }

        public void RegisterObstacle(ArenaObstacleBox obstacle)
        {
            _arenaObstacles.Add(obstacle);
        }

        public void ClearObstacles()
        {
            _arenaObstacles.Clear();
        }
    }
}
