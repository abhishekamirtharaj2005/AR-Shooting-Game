using System;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Tracks synchronized player health and elimination/respawn state for HUD/VFX.
    /// Clients never modify authoritative health directly.
    /// </summary>
    public class HealthManager : MonoBehaviour
    {
        [SerializeField] private int _maxHealth = 100;
        [SerializeField] private int _currentHealth = 100;

        public int MaxHealth => _maxHealth;
        public int CurrentHealth => _currentHealth;
        public bool IsAlive => _currentHealth > 0;
        public float Health01 => _maxHealth > 0 ? Mathf.Clamp01((float)_currentHealth / _maxHealth) : 0f;

        public event Action<int, int> HealthChanged; // (current, max)
        public event Action Eliminated;
        public event Action Respawned;

        public void Initialize(int maxHealth)
        {
            _maxHealth = Math.Max(1, maxHealth);
            _currentHealth = _maxHealth;
            HealthChanged?.Invoke(_currentHealth, _maxHealth);
        }

        public void ApplyAuthoritativeValue(int remainingHealth, int maxHealth = -1)
        {
            if (maxHealth > 0)
            {
                _maxHealth = maxHealth;
            }

            bool wasAlive = IsAlive;
            _currentHealth = Mathf.Clamp(remainingHealth, 0, _maxHealth);
            HealthChanged?.Invoke(_currentHealth, _maxHealth);

            if (wasAlive && !IsAlive)
            {
                Eliminated?.Invoke();
            }
            else if (!wasAlive && IsAlive)
            {
                Respawned?.Invoke();
            }
        }
    }
}
