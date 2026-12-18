using System;
using ProjectPhoton.Core.Combat;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Manages local weapon magazine count, fire cooldown enforcement, and reload timing UX.
    /// Final authoritative ammo/cooldown validation always happens on the server.
    /// </summary>
    public class ReloadManager : MonoBehaviour
    {
        private ReloadAndAmmoCore _core;

        public int CurrentAmmo => _core?.CurrentAmmo ?? 0;
        public int MagazineSize => _core?.MagazineSize ?? 0;
        public bool IsReloading => _core != null && _core.IsReloading;
        public float ReloadProgress01 => _core?.GetReloadProgress01(Time.realtimeSinceStartupAsDouble) ?? 0f;

        public event Action ReloadStarted;
        public event Action ReloadCompleted;
        public event Action AmmoChanged;

        private void Update()
        {
            Tick(Time.realtimeSinceStartupAsDouble);
        }

        public void ConfigureWeapon(WeaponDefinition weapon)
        {
            _core = new ReloadAndAmmoCore(weapon ?? new WeaponDefinition());
            AmmoChanged?.Invoke();
        }

        public ShotRejectReason CanFire(double nowSeconds, float tolerance = 0.98f)
        {
            EnsureCore();
            return _core.ValidateCanFire(nowSeconds, tolerance);
        }

        public void RegisterShotConsumed(double nowSeconds)
        {
            EnsureCore();
            _core.ConsumeShot(nowSeconds);
            AmmoChanged?.Invoke();
        }

        public bool TryStartReload(double nowSeconds)
        {
            EnsureCore();
            if (!_core.TryStartReload(nowSeconds))
            {
                return false;
            }

            ReloadStarted?.Invoke();
            AmmoChanged?.Invoke();
            return true;
        }

        public void Tick(double nowSeconds)
        {
            if (_core != null && _core.TickReload(nowSeconds))
            {
                ReloadCompleted?.Invoke();
                AmmoChanged?.Invoke();
            }
        }

        public void RefillInstant()
        {
            EnsureCore();
            _core.RefillInstant();
            AmmoChanged?.Invoke();
        }

        private void EnsureCore()
        {
            if (_core == null)
            {
                _core = new ReloadAndAmmoCore(new WeaponDefinition());
            }
        }
    }
}
