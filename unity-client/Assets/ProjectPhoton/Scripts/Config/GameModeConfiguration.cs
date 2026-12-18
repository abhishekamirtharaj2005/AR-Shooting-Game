using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Modes;
using UnityEngine;

namespace ProjectPhoton.Config
{
    [Serializable]
    public struct WeaponUnlockEntry
    {
        public string WeaponId;
        public int RequiredLevel;
    }

    /// <summary>
    /// Configurable game mode presets (Free For All, Team Deathmatch, Capture The Zone, Survival)
    /// and server-mirrored weapon unlock levels.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultGameModeConfiguration", menuName = "Project Photon/Game Mode Configuration", order = 6)]
    public class GameModeConfiguration : ScriptableObject
    {
        [SerializeField] private List<GameModeConfig> _modePresets = new List<GameModeConfig>();
        [SerializeField] private List<WeaponUnlockEntry> _weaponUnlocks = new List<WeaponUnlockEntry>();

        public IReadOnlyList<GameModeConfig> ModePresets => _modePresets;
        public IReadOnlyList<WeaponUnlockEntry> WeaponUnlocks => _weaponUnlocks;

        private void OnValidate()
        {
            for (int i = 0; i < _modePresets.Count; i++)
            {
                _modePresets[i]?.ValidateAndClamp();
            }
        }

        public GameModeConfig GetPreset(GameModeType modeType)
        {
            for (int i = 0; i < _modePresets.Count; i++)
            {
                if (_modePresets[i] != null && _modePresets[i].ModeType == modeType)
                {
                    _modePresets[i].ValidateAndClamp();
                    return _modePresets[i];
                }
            }

            return GameModeConfig.CreateDefault(modeType);
        }

        public int GetRequiredUnlockLevel(string weaponId)
        {
            for (int i = 0; i < _weaponUnlocks.Count; i++)
            {
                if (string.Equals(_weaponUnlocks[i].WeaponId, weaponId, StringComparison.Ordinal))
                {
                    return Math.Max(1, _weaponUnlocks[i].RequiredLevel);
                }
            }

            return 1;
        }

        public static GameModeConfiguration CreateRuntimeDefault()
        {
            var cfg = CreateInstance<GameModeConfiguration>();
            cfg._modePresets = new List<GameModeConfig>
            {
                GameModeConfig.CreateDefault(GameModeType.FreeForAll),
                GameModeConfig.CreateDefault(GameModeType.TeamDeathmatch),
                GameModeConfig.CreateDefault(GameModeType.CaptureTheZone),
                GameModeConfig.CreateDefault(GameModeType.Survival)
            };
            cfg._weaponUnlocks = new List<WeaponUnlockEntry>
            {
                new WeaponUnlockEntry { WeaponId = "PHOTON_PULSE_MK1", RequiredLevel = 1 },
                new WeaponUnlockEntry { WeaponId = "NOVA_CARBINE_X", RequiredLevel = 2 },
                new WeaponUnlockEntry { WeaponId = "ION_LANCE_V2", RequiredLevel = 3 }
            };
            return cfg;
        }
    }
}
