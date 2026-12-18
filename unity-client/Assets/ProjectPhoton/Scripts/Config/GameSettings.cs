using System;
using ProjectPhoton.Core;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// Configurable ScriptableObject holding runtime camera, HUD, and local weapon display settings.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultGameSettings", menuName = "Project Photon/Game Settings", order = 1)]
    public class GameSettings : ScriptableObject
    {
        [Header("Mobile Rendering & Rear Camera")]
        [SerializeField] private GameSettingsData _data = new GameSettingsData();

        public GameSettingsData Data
        {
            get
            {
                if (_data == null)
                {
                    _data = new GameSettingsData();
                }

                _data.ValidateAndClamp();
                return _data;
            }
        }

        public event Action SettingsChanged;

        private void OnValidate()
        {
            if (_data == null)
            {
                _data = new GameSettingsData();
            }

            _data.ValidateAndClamp();
            SettingsChanged?.Invoke();
        }

        /// <summary>
        /// Replaces settings data at runtime and clamps values to safe bounds.
        /// </summary>
        public void ApplyData(GameSettingsData updated)
        {
            _data = updated ?? new GameSettingsData();
            _data.ValidateAndClamp();
            SettingsChanged?.Invoke();
        }

        /// <summary>
        /// Creates an in-memory default instance when no asset is assigned or found in Resources.
        /// </summary>
        public static GameSettings CreateRuntimeDefault()
        {
            var instance = CreateInstance<GameSettings>();
            instance._data = new GameSettingsData();
            instance._data.ValidateAndClamp();
            return instance;
        }
    }
}
