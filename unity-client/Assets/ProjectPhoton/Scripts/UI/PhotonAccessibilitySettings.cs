using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// Persists and applies accessibility & outdoor readability settings:
    /// Brightness/Contrast boost, UI Scale, Sound enable/volume, Haptic feedback, and High-Contrast Outdoor Mode.
    /// </summary>
    public class PhotonAccessibilitySettings : MonoBehaviour
    {
        private const string PrefsKey = "ProjectPhoton_Accessibility_v1";

        [SerializeField] private PhotonVisualTheme _theme;
        [SerializeField] private CanvasScaler _targetScaler;
        [SerializeField] private Image[] _themedBackdropPanels = Array.Empty<Image>();

        private AccessibilitySettingsData _current = new AccessibilitySettingsData();
        private Vector2 _baseReferenceResolution = new Vector2(1920f, 1080f);

        public AccessibilitySettingsData Current => _current;
        public event Action<AccessibilitySettingsData> SettingsApplied;

        private void Awake()
        {
            if (_targetScaler != null)
            {
                _baseReferenceResolution = _targetScaler.referenceResolution;
            }

            Load();
            Apply();
        }

        public void Load()
        {
            if (PlayerPrefs.HasKey(PrefsKey))
            {
                string json = PlayerPrefs.GetString(PrefsKey, string.Empty);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    _current = JsonUtility.FromJson<AccessibilitySettingsData>(json) ?? new AccessibilitySettingsData();
                }
            }
            else if (_theme != null && _theme.DefaultAccessibility != null)
            {
                _current = new AccessibilitySettingsData
                {
                    BrightnessBoost = _theme.DefaultAccessibility.BrightnessBoost,
                    UiScale = _theme.DefaultAccessibility.UiScale,
                    MasterVolume = _theme.DefaultAccessibility.MasterVolume,
                    SoundEnabled = _theme.DefaultAccessibility.SoundEnabled,
                    HapticsEnabled = _theme.DefaultAccessibility.HapticsEnabled,
                    HighContrastOutdoorMode = _theme.DefaultAccessibility.HighContrastOutdoorMode
                };
            }

            _current.ValidateAndClamp();
        }

        public void Save()
        {
            _current.ValidateAndClamp();
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(_current));
            PlayerPrefs.Save();
        }

        public void UpdateSettings(AccessibilitySettingsData updated, bool persist = true)
        {
            _current = updated ?? new AccessibilitySettingsData();
            _current.ValidateAndClamp();
            Apply();
            if (persist) Save();
        }

        public void Apply()
        {
            _current.ValidateAndClamp();

            // Audio volume & mute
            AudioListener.volume = _current.SoundEnabled ? _current.MasterVolume : 0f;

            // UI scale adjustment (higher UI scale lowers reference resolution so elements appear larger cleanly).
            if (_targetScaler != null && _current.UiScale > 0.01f)
            {
                _targetScaler.referenceResolution = _baseReferenceResolution / _current.UiScale;
            }

            // Outdoor contrast & brightness boost on translucent holographic backdrops
            if (_theme != null && _themedBackdropPanels != null)
            {
                Color baseCol = _theme.GetBackdropWithAccessibility(_current);
                Color boosted = new Color(
                    Mathf.Clamp01(baseCol.r * _current.BrightnessBoost),
                    Mathf.Clamp01(baseCol.g * _current.BrightnessBoost),
                    Mathf.Clamp01(baseCol.b * _current.BrightnessBoost),
                    baseCol.a);

                for (int i = 0; i < _themedBackdropPanels.Length; i++)
                {
                    if (_themedBackdropPanels[i] != null)
                    {
                        _themedBackdropPanels[i].color = boosted;
                    }
                }
            }

            SettingsApplied?.Invoke(_current);
        }

        public void TriggerHapticFeedback()
        {
            if (!_current.HapticsEnabled)
            {
                return;
            }

#if UNITY_ANDROID || UNITY_IOS
            Handheld.Vibrate();
#endif
        }
    }
}
