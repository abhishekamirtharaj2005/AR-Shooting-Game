using System;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Tracks synchronized shield energy for UI/VFX feedback and delayed shield recharge visualization.
    /// Authoritative damage absorption occurs exclusively on the server.
    /// </summary>
    public class ShieldManager : MonoBehaviour
    {
        [SerializeField] private int _maxShield = 50;
        [SerializeField] private int _currentShield = 50;

        public int MaxShield => _maxShield;
        public int CurrentShield => _currentShield;
        public float Shield01 => _maxShield > 0 ? Mathf.Clamp01((float)_currentShield / _maxShield) : 0f;

        public event Action<int, int> ShieldChanged; // (current, max)
        public event Action ShieldDepleted;

        public void Initialize(int maxShield)
        {
            _maxShield = Math.Max(0, maxShield);
            _currentShield = _maxShield;
            ShieldChanged?.Invoke(_currentShield, _maxShield);
        }

        public void ApplyAuthoritativeValue(int remainingShield, int maxShield = -1)
        {
            if (maxShield >= 0)
            {
                _maxShield = maxShield;
            }

            bool wasPositive = _currentShield > 0;
            _currentShield = Mathf.Clamp(remainingShield, 0, _maxShield);
            ShieldChanged?.Invoke(_currentShield, _maxShield);

            if (wasPositive && _currentShield == 0)
            {
                ShieldDepleted?.Invoke();
            }
        }
    }
}
