using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// Configurable virtual laser-tag weapon catalog, hitbox geometry, and authoritative combat policy.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultWeaponConfiguration", menuName = "Project Photon/Weapon Configuration", order = 4)]
    public class WeaponConfiguration : ScriptableObject
    {
        [Header("Authoritative Combat & Lag Compensation Policy")]
        [SerializeField] private CombatPolicy _combatPolicy = new CombatPolicy();

        [Header("Player Hitbox Dimensions (Relative to Tracked Camera Pose)")]
        [SerializeField] private PlayerHitboxDefinition _hitboxDefinition = new PlayerHitboxDefinition();

        [Header("Virtual Laser-Tag Weapons")]
        [SerializeField] private List<WeaponDefinition> _weapons = new List<WeaponDefinition>();

        public CombatPolicy CombatPolicy
        {
            get
            {
                if (_combatPolicy == null) _combatPolicy = new CombatPolicy();
                _combatPolicy.ValidateAndClamp();
                return _combatPolicy;
            }
        }

        public PlayerHitboxDefinition HitboxDefinition
        {
            get
            {
                if (_hitboxDefinition == null) _hitboxDefinition = new PlayerHitboxDefinition();
                _hitboxDefinition.ValidateAndClamp();
                return _hitboxDefinition;
            }
        }

        public IReadOnlyList<WeaponDefinition> Weapons => _weapons;

        public event Action ConfigurationChanged;

        private void OnValidate()
        {
            if (_combatPolicy == null) _combatPolicy = new CombatPolicy();
            _combatPolicy.ValidateAndClamp();

            if (_hitboxDefinition == null) _hitboxDefinition = new PlayerHitboxDefinition();
            _hitboxDefinition.ValidateAndClamp();

            if (_weapons != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < _weapons.Count; i++)
                {
                    if (_weapons[i] == null) continue;
                    _weapons[i].ValidateAndClamp();
                    if (!seen.Add(_weapons[i].WeaponId))
                    {
                        Debug.LogWarning($"[WeaponConfiguration] Duplicate WeaponId '{_weapons[i].WeaponId}' detected.");
                    }
                }
            }

            ConfigurationChanged?.Invoke();
        }

        public void ApplyData(CombatPolicy policy, PlayerHitboxDefinition hitbox, IEnumerable<WeaponDefinition> weapons)
        {
            _combatPolicy = policy ?? new CombatPolicy();
            _combatPolicy.ValidateAndClamp();

            _hitboxDefinition = hitbox ?? new PlayerHitboxDefinition();
            _hitboxDefinition.ValidateAndClamp();

            _weapons = new List<WeaponDefinition>();
            if (weapons != null)
            {
                foreach (WeaponDefinition w in weapons)
                {
                    if (w == null) continue;
                    w.ValidateAndClamp();
                    _weapons.Add(w);
                }
            }

            ConfigurationChanged?.Invoke();
        }

        public bool TryGetWeapon(string weaponId, out WeaponDefinition weapon)
        {
            if (_weapons != null && !string.IsNullOrWhiteSpace(weaponId))
            {
                for (int i = 0; i < _weapons.Count; i++)
                {
                    if (_weapons[i] != null && string.Equals(_weapons[i].WeaponId, weaponId, StringComparison.Ordinal))
                    {
                        weapon = _weapons[i];
                        return true;
                    }
                }
            }

            weapon = null;
            return false;
        }

        public static List<WeaponDefinition> CreateDefaultWeapons()
        {
            return new List<WeaponDefinition>
            {
                new WeaponDefinition
                {
                    WeaponId = "PHOTON_PULSE_MK1",
                    DisplayName = "PHOTON PULSE MK-I",
                    BaseDamage = 25,
                    HeadshotMultiplier = 1.5f,
                    LimbMultiplier = 0.75f,
                    MagazineSize = 12,
                    FireCooldownSeconds = 0.20f,
                    ReloadDurationSeconds = 1.50f,
                    MaxRangeMeters = 35.0f,
                    BeamDurationSeconds = 0.12f,
                    BeamColorHex = "#0CE0FF",
                    AllowAutoFire = false
                },
                new WeaponDefinition
                {
                    WeaponId = "ION_LANCE_V2",
                    DisplayName = "ION LANCE V2",
                    BaseDamage = 45,
                    HeadshotMultiplier = 1.75f,
                    LimbMultiplier = 0.75f,
                    MagazineSize = 6,
                    FireCooldownSeconds = 0.65f,
                    ReloadDurationSeconds = 2.10f,
                    MaxRangeMeters = 55.0f,
                    BeamDurationSeconds = 0.18f,
                    BeamColorHex = "#FF623D",
                    AllowAutoFire = false
                },
                new WeaponDefinition
                {
                    WeaponId = "NOVA_CARBINE_X",
                    DisplayName = "NOVA CARBINE X",
                    BaseDamage = 15,
                    HeadshotMultiplier = 1.4f,
                    LimbMultiplier = 0.8f,
                    MagazineSize = 24,
                    FireCooldownSeconds = 0.10f,
                    ReloadDurationSeconds = 1.75f,
                    MaxRangeMeters = 25.0f,
                    BeamDurationSeconds = 0.08f,
                    BeamColorHex = "#48FF9E",
                    AllowAutoFire = true
                }
            };
        }

        public static WeaponConfiguration CreateRuntimeDefault()
        {
            var instance = CreateInstance<WeaponConfiguration>();
            instance.ApplyData(new CombatPolicy(), new PlayerHitboxDefinition(), CreateDefaultWeapons());
            return instance;
        }
    }
}
