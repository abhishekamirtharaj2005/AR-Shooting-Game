using System;

namespace ProjectPhoton.Core.Combat
{
    /// <summary>
    /// Authoritative shield-first health/shield state machine with recharge delay and spawn invulnerability.
    /// </summary>
    public sealed class HealthShieldCore
    {
        private readonly int _maxHealth;
        private readonly int _maxShield;
        private readonly float _shieldRechargeDelaySeconds;
        private readonly float _shieldRechargeRatePerSecond;

        private float _shieldAccumulator;
        private double _lastDamageTimeSeconds = -1000.0;
        private double _invulnerableUntilSeconds = -1.0;

        public int MaxHealth => _maxHealth;
        public int MaxShield => _maxShield;
        public int CurrentHealth { get; private set; }
        public int CurrentShield { get; private set; }
        public bool IsAlive => CurrentHealth > 0;

        public bool IsInvulnerableAt(double nowSeconds) => nowSeconds < _invulnerableUntilSeconds;

        public HealthShieldCore(int maxHealth, int maxShield, float rechargeDelaySeconds, float rechargeRatePerSecond)
        {
            _maxHealth = Math.Max(1, maxHealth);
            _maxShield = Math.Max(0, maxShield);
            _shieldRechargeDelaySeconds = Math.Max(0.5f, rechargeDelaySeconds);
            _shieldRechargeRatePerSecond = Math.Max(0f, rechargeRatePerSecond);
            CurrentHealth = _maxHealth;
            CurrentShield = _maxShield;
        }

        public DamageApplicationResult ApplyDamage(int rawDamage, double nowSeconds)
        {
            if (!IsAlive || rawDamage <= 0)
            {
                return new DamageApplicationResult
                {
                    Applied = false,
                    RawDamage = rawDamage,
                    RemainingShield = CurrentShield,
                    RemainingHealth = CurrentHealth,
                    Eliminated = false
                };
            }

            if (IsInvulnerableAt(nowSeconds))
            {
                return new DamageApplicationResult
                {
                    Applied = false,
                    RawDamage = rawDamage,
                    RemainingShield = CurrentShield,
                    RemainingHealth = CurrentHealth,
                    Eliminated = false,
                    BlockedByInvulnerability = true
                };
            }

            _lastDamageTimeSeconds = nowSeconds;
            _shieldAccumulator = 0f;

            int shieldDmg = Math.Min(CurrentShield, rawDamage);
            CurrentShield -= shieldDmg;

            int overflow = rawDamage - shieldDmg;
            int healthDmg = Math.Min(CurrentHealth, overflow);
            CurrentHealth -= healthDmg;

            bool eliminated = CurrentHealth <= 0;
            return new DamageApplicationResult
            {
                Applied = true,
                RawDamage = rawDamage,
                ShieldDamage = shieldDmg,
                HealthDamage = healthDmg,
                RemainingShield = CurrentShield,
                RemainingHealth = CurrentHealth,
                Eliminated = eliminated
            };
        }

        public void TickShieldRecharge(double nowSeconds, float deltaSeconds)
        {
            if (!IsAlive || deltaSeconds <= 0f || _shieldRechargeRatePerSecond <= 0f || CurrentShield >= _maxShield)
            {
                return;
            }

            if (nowSeconds - _lastDamageTimeSeconds < _shieldRechargeDelaySeconds)
            {
                return;
            }

            _shieldAccumulator += _shieldRechargeRatePerSecond * deltaSeconds;
            int whole = (int)_shieldAccumulator;
            if (whole > 0)
            {
                _shieldAccumulator -= whole;
                CurrentShield = Math.Min(_maxShield, CurrentShield + whole);
            }
        }

        public void ResetForRespawn(double nowSeconds, float spawnProtectionSeconds)
        {
            CurrentHealth = _maxHealth;
            CurrentShield = _maxShield;
            _shieldAccumulator = 0f;
            _lastDamageTimeSeconds = nowSeconds - _shieldRechargeDelaySeconds;
            _invulnerableUntilSeconds = spawnProtectionSeconds > 0f ? nowSeconds + spawnProtectionSeconds : -1.0;
        }
    }

    /// <summary>
    /// Authoritative magazine ammo, weapon cooldown, and reload progress controller.
    /// </summary>
    public sealed class ReloadAndAmmoCore
    {
        public int MagazineSize { get; private set; }
        public int CurrentAmmo { get; private set; }
        public float FireCooldownSeconds { get; private set; }
        public float ReloadDurationSeconds { get; private set; }
        public bool IsReloading { get; private set; }

        private double _lastFireTimeSeconds = -1000.0;
        private double _reloadStartedAtSeconds;

        public ReloadAndAmmoCore(WeaponDefinition weapon)
        {
            ApplyWeapon(weapon ?? new WeaponDefinition());
        }

        public void ApplyWeapon(WeaponDefinition weapon)
        {
            weapon.ValidateAndClamp();
            MagazineSize = weapon.MagazineSize;
            CurrentAmmo = MagazineSize;
            FireCooldownSeconds = weapon.FireCooldownSeconds;
            ReloadDurationSeconds = weapon.ReloadDurationSeconds;
            IsReloading = false;
            _lastFireTimeSeconds = -1000.0;
        }

        public float GetReloadProgress01(double nowSeconds)
        {
            if (!IsReloading || ReloadDurationSeconds <= 0f) return 0f;
            double elapsed = Math.Max(0.0, nowSeconds - _reloadStartedAtSeconds);
            return (float)Math.Min(1.0, elapsed / ReloadDurationSeconds);
        }

        public ShotRejectReason ValidateCanFire(double nowSeconds, float cooldownTolerance = 0.95f)
        {
            if (IsReloading)
            {
                return ShotRejectReason.Reloading;
            }

            if (CurrentAmmo <= 0)
            {
                return ShotRejectReason.EmptyMagazine;
            }

            double minRequiredGap = FireCooldownSeconds * cooldownTolerance;
            if (nowSeconds - _lastFireTimeSeconds < minRequiredGap)
            {
                return ShotRejectReason.CooldownActive;
            }

            return ShotRejectReason.None;
        }

        public void ConsumeShot(double nowSeconds)
        {
            if (CurrentAmmo > 0) CurrentAmmo--;
            _lastFireTimeSeconds = nowSeconds;
        }

        public bool TryStartReload(double nowSeconds)
        {
            if (IsReloading || CurrentAmmo >= MagazineSize)
            {
                return false;
            }

            IsReloading = true;
            _reloadStartedAtSeconds = nowSeconds;
            return true;
        }

        public bool TickReload(double nowSeconds)
        {
            if (!IsReloading)
            {
                return false;
            }

            if (nowSeconds - _reloadStartedAtSeconds >= ReloadDurationSeconds)
            {
                IsReloading = false;
                CurrentAmmo = MagazineSize;
                return true;
            }

            return false;
        }

        public void RefillInstant()
        {
            IsReloading = false;
            CurrentAmmo = MagazineSize;
        }
    }
}
