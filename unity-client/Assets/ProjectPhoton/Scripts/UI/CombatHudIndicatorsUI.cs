using System;
using System.Collections;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// 8. Weapon selection card display & equip interface driven by WeaponConfiguration.
    /// </summary>
    public class WeaponSelectionUI : MonoBehaviour
    {
        [SerializeField] private WeaponConfiguration _weaponConfig;
        [SerializeField] private TMP_Text _weaponNameText;
        [SerializeField] private TMP_Text _statsText;
        [SerializeField] private Image _beamColorSwatch;
        [SerializeField] private Button _prevButton;
        [SerializeField] private Button _nextButton;
        [SerializeField] private Button _equipButton;

        private int _selectedIndex;
        public event Action<WeaponDefinition> WeaponEquipped;

        private void OnEnable()
        {
            if (_prevButton != null) _prevButton.onClick.AddListener(() => Step(-1));
            if (_nextButton != null) _nextButton.onClick.AddListener(() => Step(1));
            if (_equipButton != null) _equipButton.onClick.AddListener(HandleEquip);
            Refresh();
        }

        private void OnDisable()
        {
            if (_prevButton != null) _prevButton.onClick.RemoveAllListeners();
            if (_nextButton != null) _nextButton.onClick.RemoveAllListeners();
            if (_equipButton != null) _equipButton.onClick.RemoveAllListeners();
        }

        public void SetConfiguration(WeaponConfiguration config)
        {
            _weaponConfig = config;
            _selectedIndex = 0;
            Refresh();
        }

        private void Step(int delta)
        {
            if (_weaponConfig == null || _weaponConfig.Weapons.Count == 0) return;
            int count = _weaponConfig.Weapons.Count;
            _selectedIndex = (_selectedIndex + delta + count) % count;
            Refresh();
        }

        private void HandleEquip()
        {
            if (_weaponConfig == null || _weaponConfig.Weapons.Count == 0) return;
            WeaponEquipped?.Invoke(_weaponConfig.Weapons[_selectedIndex]);
        }

        private void Refresh()
        {
            if (_weaponConfig == null || _weaponConfig.Weapons.Count == 0) return;
            WeaponDefinition w = _weaponConfig.Weapons[_selectedIndex];
            if (_weaponNameText != null) _weaponNameText.text = w.DisplayName;
            if (_statsText != null)
            {
                _statsText.text = $"DMG: {w.BaseDamage}  |  MAG: {w.MagazineSize}  |  RANGE: {w.MaxRangeMeters:F0}m\nCD: {w.FireCooldownSeconds:F2}s  |  RELOAD: {w.ReloadDurationSeconds:F1}s";
            }

            if (_beamColorSwatch != null && ColorUtility.TryParseHtmlString(w.BeamColorHex, out Color col))
            {
                _beamColorSwatch.color = col;
            }
        }
    }

    /// <summary>
    /// 9. Radial/linear holographic reload indicator.
    /// </summary>
    public class ReloadIndicatorUI : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Image _radialFill;
        [SerializeField] private TMP_Text _label;

        public void SetState(bool isReloading, float progress01)
        {
            if (_root != null) _root.SetActive(isReloading);
            if (_radialFill != null) _radialFill.fillAmount = Mathf.Clamp01(progress01);
            if (_label != null && isReloading) _label.text = $"RELOADING {progress01 * 100f:F0}%";
        }
    }

    /// <summary>
    /// 10. High-contrast outdoor health & shield indicators with critical pulse.
    /// </summary>
    public class VitalsIndicatorUI : MonoBehaviour
    {
        [SerializeField] private Image _healthFill;
        [SerializeField] private Image _shieldFill;
        [SerializeField] private TMP_Text _healthText;
        [SerializeField] private TMP_Text _shieldText;

        private bool _lowHealth;
        private readonly Color _normalHealthColor = new Color(0.169f, 0.949f, 0.561f, 1f);
        private readonly Color _criticalHealthColor = new Color(1.0f, 0.231f, 0.302f, 1f);

        private void Update()
        {
            if (_lowHealth && _healthFill != null)
            {
                float pulse = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f));
                _healthFill.color = new Color(_criticalHealthColor.r, _criticalHealthColor.g, _criticalHealthColor.b, pulse);
            }
        }

        public void UpdateVitals(int health, int maxHealth, int shield, int maxShield)
        {
            float h01 = maxHealth > 0 ? Mathf.Clamp01((float)health / maxHealth) : 0f;
            float s01 = maxShield > 0 ? Mathf.Clamp01((float)shield / maxShield) : 0f;
            _lowHealth = h01 <= 0.30f && h01 > 0f;

            if (_healthFill != null)
            {
                _healthFill.fillAmount = h01;
                if (!_lowHealth) _healthFill.color = _normalHealthColor;
            }
            if (_shieldFill != null) _shieldFill.fillAmount = s01;
            if (_healthText != null) _healthText.text = $"{health}/{maxHealth}";
            if (_shieldText != null) _shieldText.text = $"{shield}/{maxShield}";
        }
    }

    /// <summary>
    /// 11. Animated X-bracket hit confirmation marker around the centered crosshair.
    /// </summary>
    public class HitMarkerUI : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private Image[] _markerArms = Array.Empty<Image>();
        [SerializeField] private float _displayDurationSeconds = 0.18f;

        private Coroutine _routine;

        public void ShowHit(HitboxZone zone, bool isElimination)
        {
            Color col = isElimination
                ? new Color(1.0f, 0.231f, 0.302f, 1f) // combat alert red
                : (zone == HitboxZone.Head
                    ? new Color(0.612f, 0.361f, 1.0f, 1f) // violet headshot
                    : new Color(0.047f, 0.878f, 1.0f, 1f)); // electric cyan

            for (int i = 0; i < _markerArms.Length; i++)
            {
                if (_markerArms[i] != null) _markerArms[i].color = col;
            }

            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(FlashRoutine());
        }

        private IEnumerator FlashRoutine()
        {
            if (_canvasGroup == null) yield break;
            float elapsed = 0f;
            _canvasGroup.alpha = 1f;
            while (elapsed < _displayDurationSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                _canvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / _displayDurationSeconds);
                yield return null;
            }
            _canvasGroup.alpha = 0f;
            _routine = null;
        }
    }

    /// <summary>
    /// 12. Holographic elimination notification banner with respawn countdown.
    /// </summary>
    public class EliminationBannerUI : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private TMP_Text _headlineText;
        [SerializeField] private TMP_Text _detailText;

        private float _hideAt;
        private bool _autoHide;

        private void Update()
        {
            if (_autoHide && Time.unscaledTime >= _hideAt && _root != null)
            {
                _autoHide = false;
                _root.SetActive(false);
            }
        }

        public void ShowEliminatedTarget(string targetName, float durationSeconds = 2.0f)
        {
            if (_root != null) _root.SetActive(true);
            if (_headlineText != null) _headlineText.text = "TARGET ELIMINATED";
            if (_detailText != null) _detailText.text = targetName;
            _hideAt = Time.unscaledTime + durationSeconds;
            _autoHide = true;
        }

        public void ShowLocalEliminated(string attackerName, float respawnSecondsRemaining)
        {
            if (_root != null) _root.SetActive(true);
            if (_headlineText != null) _headlineText.text = $"TAGGED BY {attackerName.ToUpperInvariant()}";
            if (_detailText != null) _detailText.text = $"RESPAWNING IN {respawnSecondsRemaining:F1}s";
            _autoHide = false;
        }

        public void Hide()
        {
            _autoHide = false;
            if (_root != null) _root.SetActive(false);
        }
    }
}
