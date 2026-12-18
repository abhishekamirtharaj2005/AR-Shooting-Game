using System;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Local weapon HUD and fire/reload responsiveness state for Milestone 1.
    /// Does NOT compute damage, ballistics, or multiplayer replication.
    /// </summary>
    public sealed class WeaponDisplayState
    {
        private float _cooldownRemaining;
        private float _reloadElapsed;

        public string WeaponName { get; private set; }
        public string FireModeLabel { get; private set; }
        public int MagazineSize { get; private set; }
        public int CurrentAmmo { get; private set; }
        public float FireCooldownSeconds { get; private set; }
        public float ReloadDurationSeconds { get; private set; }
        public bool IsReloading { get; private set; }
        public int ShotCounter { get; private set; }
        public int MaxHealth { get; private set; }
        public int CurrentHealth { get; private set; }
        public int MaxShield { get; private set; }
        public int CurrentShield { get; private set; }

        public float ReloadProgress01 => IsReloading && ReloadDurationSeconds > 0f
            ? Math.Min(1f, Math.Max(0f, _reloadElapsed / ReloadDurationSeconds))
            : 0f;

        public event Action Fired;
        public event Action EmptyFireAttempted;
        public event Action ReloadStarted;
        public event Action ReloadCompleted;
        public event Action Changed;

        public WeaponDisplayState(GameSettingsData settings)
        {
            ApplySettings(settings ?? new GameSettingsData());
        }

        public void ApplySettings(GameSettingsData settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.ValidateAndClamp();

            WeaponName = settings.WeaponName;
            FireModeLabel = settings.FireModeLabel;
            MagazineSize = settings.MagazineSize;
            CurrentAmmo = MagazineSize;
            FireCooldownSeconds = settings.FireCooldownSeconds;
            ReloadDurationSeconds = settings.ReloadDurationSeconds;
            MaxHealth = settings.DefaultMaxHealth;
            CurrentHealth = MaxHealth;
            MaxShield = settings.DefaultMaxShield;
            CurrentShield = MaxShield;
            IsReloading = false;
            _cooldownRemaining = 0f;
            _reloadElapsed = 0f;
            Changed?.Invoke();
        }

        public bool TryFire()
        {
            if (IsReloading || _cooldownRemaining > 0f)
            {
                return false;
            }

            if (CurrentAmmo <= 0)
            {
                EmptyFireAttempted?.Invoke();
                TryStartReload();
                return false;
            }

            CurrentAmmo--;
            ShotCounter++;
            _cooldownRemaining = FireCooldownSeconds;

            Fired?.Invoke();
            Changed?.Invoke();
            return true;
        }

        public bool TryStartReload()
        {
            if (IsReloading || CurrentAmmo >= MagazineSize)
            {
                return false;
            }

            IsReloading = true;
            _reloadElapsed = 0f;
            ReloadStarted?.Invoke();
            Changed?.Invoke();
            return true;
        }

        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
            {
                return;
            }

            bool dirty = false;

            if (_cooldownRemaining > 0f)
            {
                _cooldownRemaining = Math.Max(0f, _cooldownRemaining - deltaSeconds);
            }

            if (IsReloading)
            {
                _reloadElapsed += deltaSeconds;
                if (_reloadElapsed >= ReloadDurationSeconds)
                {
                    IsReloading = false;
                    _reloadElapsed = 0f;
                    CurrentAmmo = MagazineSize;
                    ReloadCompleted?.Invoke();
                }

                dirty = true;
            }

            if (dirty)
            {
                Changed?.Invoke();
            }
        }

        public HudStatusSnapshot CreateSnapshot(CameraFeedState cameraState)
        {
            return new HudStatusSnapshot
            {
                WeaponName = WeaponName,
                FireModeLabel = FireModeLabel,
                CurrentAmmo = CurrentAmmo,
                MagazineSize = MagazineSize,
                IsReloading = IsReloading,
                ReloadProgress01 = ReloadProgress01,
                Health01 = MaxHealth > 0 ? (float)CurrentHealth / MaxHealth : 0f,
                Shield01 = MaxShield > 0 ? (float)CurrentShield / MaxShield : 0f,
                HealthValue = CurrentHealth,
                MaxHealthValue = MaxHealth,
                ShieldValue = CurrentShield,
                MaxShieldValue = MaxShield,
                CameraState = cameraState
            };
        }
    }
}
