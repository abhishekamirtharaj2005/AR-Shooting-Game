using System;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// Configurable multiplayer asset separating Local Wi-Fi dedicated server settings
    /// from cloud-hosted Internet dedicated server settings.
    /// Photon Cloud is NOT assumed to provide dedicated Unity server hosting.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultNetworkConfiguration", menuName = "Project Photon/Network Configuration", order = 3)]
    public class NetworkConfiguration : ScriptableObject
    {
        [SerializeField] private NetworkConfigData _data = new NetworkConfigData();

        public NetworkConfigData Data
        {
            get
            {
                if (_data == null)
                {
                    _data = new NetworkConfigData();
                }

                _data.ValidateAndClamp();
                return _data;
            }
        }

        public event Action ConfigurationChanged;

        private void OnValidate()
        {
            if (_data == null)
            {
                _data = new NetworkConfigData();
            }

            _data.ValidateAndClamp();
            ConfigurationChanged?.Invoke();
        }

        public void ApplyData(NetworkConfigData updated)
        {
            _data = updated ?? new NetworkConfigData();
            _data.ValidateAndClamp();
            ConfigurationChanged?.Invoke();
        }

        public NetworkEndpointProfile GetEndpointProfile(NetworkEnvironmentMode mode)
        {
            return Data.GetProfile(mode);
        }

        /// <summary>
        /// Convenience preset helper for scaling matches across 4, 8, or 16 players.
        /// </summary>
        public void SetMaxPlayersPreset(int preset)
        {
            if (preset != 4 && preset != 8 && preset != 16)
            {
                Debug.LogWarning($"[NetworkConfiguration] Non-standard player preset {preset}; clamping within [2..16].");
            }

            Data.MaxPlayers = preset;
            Data.ValidateAndClamp();
            ConfigurationChanged?.Invoke();
        }

        public static NetworkConfiguration CreateRuntimeDefault()
        {
            var instance = CreateInstance<NetworkConfiguration>();
            instance.ApplyData(new NetworkConfigData());
            return instance;
        }
    }
}
