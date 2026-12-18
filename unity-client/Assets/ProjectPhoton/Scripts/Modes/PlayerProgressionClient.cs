using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Modes;
using UnityEngine;

namespace ProjectPhoton.Modes
{
    /// <summary>
    /// Read-only client cache mirroring backend-verified player progression (XP, level, unlocked weapons, stats).
    /// Intentionally exposes NO client methods to award XP, set level, or unlock weapons arbitrarily.
    /// </summary>
    public class PlayerProgressionClient : MonoBehaviour
    {
        public int VerifiedXp { get; private set; }
        public int VerifiedLevel { get; private set; } = 1;
        public int NextLevelXpThreshold { get; private set; } = 100;
        public int TotalMatches { get; private set; }
        public int TotalWins { get; private set; }
        public int TotalKills { get; private set; }
        public int TotalDeaths { get; private set; }

        private readonly HashSet<string> _unlockedWeaponCodes = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlyCollection<string> UnlockedWeaponCodes => _unlockedWeaponCodes;

        public event Action ProgressionUpdated;

        public void ApplyVerifiedBackendSnapshot(
            int xp,
            int level,
            int nextLevelXp,
            int totalMatches,
            int totalWins,
            int totalKills,
            int totalDeaths,
            IEnumerable<string> unlockedWeaponCodes)
        {
            VerifiedXp = Math.Max(0, xp);
            VerifiedLevel = Math.Max(1, level);
            NextLevelXpThreshold = Math.Max(1, nextLevelXp);
            TotalMatches = Math.Max(0, totalMatches);
            TotalWins = Math.Max(0, totalWins);
            TotalKills = Math.Max(0, totalKills);
            TotalDeaths = Math.Max(0, totalDeaths);

            _unlockedWeaponCodes.Clear();
            if (unlockedWeaponCodes != null)
            {
                foreach (string code in unlockedWeaponCodes)
                {
                    if (!string.IsNullOrWhiteSpace(code))
                    {
                        _unlockedWeaponCodes.Add(code);
                    }
                }
            }

            ProgressionUpdated?.Invoke();
        }

        public bool IsWeaponUnlocked(string weaponCode, int requiredLevelFallback = 1)
        {
            if (_unlockedWeaponCodes.Count > 0 && !string.IsNullOrWhiteSpace(weaponCode))
            {
                return _unlockedWeaponCodes.Contains(weaponCode);
            }

            return ProgressionCalculator.IsWeaponUnlocked(VerifiedLevel, requiredLevelFallback);
        }
    }
}
