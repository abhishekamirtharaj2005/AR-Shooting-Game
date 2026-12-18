using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Manages configurable virtual laser-tag weapons, active loadout selection, and weapon catalog lookup.
    /// </summary>
    public class WeaponManager : MonoBehaviour
    {
        [SerializeField] private WeaponConfiguration _weaponConfiguration;
        [SerializeField] private int _defaultWeaponIndex;

        private WeaponDefinition _activeWeapon;

        public WeaponConfiguration Configuration => _weaponConfiguration;
        public WeaponDefinition ActiveWeapon
        {
            get
            {
                EnsureInitialized();
                return _activeWeapon;
            }
        }

        public event Action<WeaponDefinition> ActiveWeaponChanged;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void Configure(WeaponConfiguration config)
        {
            _weaponConfiguration = config;
            _activeWeapon = null;
            EnsureInitialized();
        }

        public bool SelectWeaponById(string weaponId)
        {
            EnsureInitialized();
            if (_weaponConfiguration != null && _weaponConfiguration.TryGetWeapon(weaponId, out WeaponDefinition found))
            {
                _activeWeapon = found;
                ActiveWeaponChanged?.Invoke(_activeWeapon);
                return true;
            }

            return false;
        }

        public bool TryGetWeapon(string weaponId, out WeaponDefinition weapon)
        {
            EnsureInitialized();
            if (_weaponConfiguration != null)
            {
                return _weaponConfiguration.TryGetWeapon(weaponId, out weapon);
            }

            weapon = null;
            return false;
        }

        private void EnsureInitialized()
        {
            if (_weaponConfiguration == null)
            {
                _weaponConfiguration = Resources.Load<WeaponConfiguration>("DefaultWeaponConfiguration")
                                         ?? WeaponConfiguration.CreateRuntimeDefault();
            }

            if (_activeWeapon == null)
            {
                if (_weaponConfiguration.Weapons.Count > 0)
                {
                    int idx = Mathf.Clamp(_defaultWeaponIndex, 0, _weaponConfiguration.Weapons.Count - 1);
                    _activeWeapon = _weaponConfiguration.Weapons[idx];
                }
                else
                {
                    _activeWeapon = new WeaponDefinition();
                }
            }
        }
    }
}
