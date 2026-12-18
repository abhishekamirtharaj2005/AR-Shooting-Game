using System;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Server-authoritative damage calculator applying weapon damage strictly from WeaponDefinition
    /// (ignoring any client-claimed damage values) and broadcasting damage notifications.
    /// </summary>
    public class DamageManager : MonoBehaviour
    {
        public event Action<string, string, DamageApplicationResult, HitboxZone> DamageApplied; // (victimId, attackerId, result, zone)

        /// <summary>
        /// Computes authoritative damage strictly from the server's WeaponDefinition and hitbox zone.
        /// </summary>
        public int CalculateAuthoritativeDamage(WeaponDefinition serverWeapon, HitboxZone zone)
        {
            if (serverWeapon == null)
            {
                return 0;
            }

            return serverWeapon.ComputeAuthoritativeDamage(zone);
        }

        public void NotifyDamageApplied(string victimId, string attackerId, DamageApplicationResult result, HitboxZone zone)
        {
            if (result.Applied)
            {
                DamageApplied?.Invoke(victimId, attackerId, result, zone);
            }
        }
    }
}
