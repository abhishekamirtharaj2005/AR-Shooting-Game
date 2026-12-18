using System;
using System.Collections.Generic;
using System.Text;
using ProjectPhoton.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// 13. Bounded rolling kill feed overlay (max 4 entries, auto-expiry).
    /// </summary>
    public class KillFeedUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text _feedText;
        [SerializeField] private int _maxEntries = 4;
        [SerializeField] private float _entryLifetimeSeconds = 5.0f;

        private KillFeedBuffer _buffer;

        private void Awake()
        {
            _buffer = new KillFeedBuffer(_maxEntries, _entryLifetimeSeconds);
        }

        private void Update()
        {
            if (_buffer != null && _buffer.PruneExpired(Time.unscaledTime))
            {
                Render();
            }
        }

        public void AddEntry(string killerName, string victimName, string weaponName, bool isHeadshot = false)
        {
            _buffer ??= new KillFeedBuffer(_maxEntries, _entryLifetimeSeconds);
            _buffer.Push(new KillFeedEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                KillerName = killerName,
                VictimName = victimName,
                WeaponName = weaponName,
                IsHeadshot = isHeadshot,
                TimestampSeconds = Time.unscaledTime
            });
            Render();
        }

        private void Render()
        {
            if (_feedText == null) return;
            var sb = new StringBuilder();
            for (int i = 0; i < _buffer.Entries.Count; i++)
            {
                KillFeedEntry e = _buffer.Entries[i];
                string tag = e.IsHeadshot ? " [CRIT]" : string.Empty;
                sb.AppendLine($"{e.KillerName} [{e.WeaponName}]{tag} > {e.VictimName}");
            }
            _feedText.text = sb.ToString();
        }
    }

    /// <summary>
    /// 14. Toggleable Alpha vs Beta match scoreboard sorted via ScoreboardSorter.
    /// </summary>
    public class ScoreboardUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TMP_Text _tableBodyText;
        [SerializeField] private Button _toggleButton;

        private void OnEnable()
        {
            if (_toggleButton != null) _toggleButton.onClick.AddListener(Toggle);
        }

        private void OnDisable()
        {
            if (_toggleButton != null) _toggleButton.onClick.RemoveListener(Toggle);
        }

        public void Toggle()
        {
            if (_panelRoot != null) _panelRoot.SetActive(!_panelRoot.activeSelf);
        }

        public void RenderScoreboard(IEnumerable<ScoreboardRowData> rows)
        {
            if (_tableBodyText == null) return;
            List<ScoreboardRowData> sorted = ScoreboardSorter.SortAndRank(rows);
            var sb = new StringBuilder();
            sb.AppendLine("#  PLAYER         TEAM   K/D     ACC%   DMG");
            for (int i = 0; i < sorted.Count; i++)
            {
                ScoreboardRowData r = sorted[i];
                string status = r.IsConnected ? "" : " (DC)";
                sb.AppendLine($"{r.Rank,-2} {r.DisplayName,-14} {r.TeamLabel,-6} {r.Kills}/{r.Deaths,-4} {r.AccuracyPercent,5:F0}%  {r.DamageDealt}{status}");
            }
            _tableBodyText.text = sb.ToString();
        }
    }

    /// <summary>
    /// 15. Post-match results screen displaying Victory/Defeat state, MVP summary, and XP gain.
    /// </summary>
    public class ResultsScreenUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text _outcomeHeaderText;
        [SerializeField] private TMP_Text _summaryBodyText;
        [SerializeField] private Button _playAgainButton;
        [SerializeField] private Button _mainMenuButton;

        public event Action PlayAgainClicked;
        public event Action MainMenuClicked;

        private void OnEnable()
        {
            if (_playAgainButton != null) _playAgainButton.onClick.AddListener(() => PlayAgainClicked?.Invoke());
            if (_mainMenuButton != null) _mainMenuButton.onClick.AddListener(() => MainMenuClicked?.Invoke());
        }

        private void OnDisable()
        {
            if (_playAgainButton != null) _playAgainButton.onClick.RemoveAllListeners();
            if (_mainMenuButton != null) _mainMenuButton.onClick.RemoveAllListeners();
        }

        public void RenderResults(bool isVictory, int kills, int deaths, float accuracyPercent, int xpEarned)
        {
            if (_outcomeHeaderText != null)
            {
                _outcomeHeaderText.text = isVictory ? "VICTORY" : "MATCH COMPLETE";
                _outcomeHeaderText.color = isVictory
                    ? new Color(0.047f, 0.878f, 1.0f, 1f)
                    : new Color(0.612f, 0.361f, 1.0f, 1f);
            }

            if (_summaryBodyText != null)
            {
                _summaryBodyText.text =
                    $"KILLS: {kills}   |   DEATHS: {deaths}\n" +
                    $"ACCURACY: {accuracyPercent:F1}%\n" +
                    $"XP EARNED: +{xpEarned}";
            }
        }
    }

    /// <summary>
    /// 16. Accessibility & audio/haptic settings screen wired to PhotonAccessibilitySettings.
    /// </summary>
    public class SettingsUI : MonoBehaviour
    {
        [SerializeField] private PhotonAccessibilitySettings _accessibility;
        [SerializeField] private Slider _brightnessSlider;
        [SerializeField] private Slider _uiScaleSlider;
        [SerializeField] private Slider _volumeSlider;
        [SerializeField] private Toggle _soundToggle;
        [SerializeField] private Toggle _hapticsToggle;
        [SerializeField] private Toggle _outdoorContrastToggle;
        [SerializeField] private Button _testHapticButton;

        private void OnEnable()
        {
            SyncControlsFromModel();
            if (_brightnessSlider != null) _brightnessSlider.onValueChanged.AddListener(_ => Commit());
            if (_uiScaleSlider != null) _uiScaleSlider.onValueChanged.AddListener(_ => Commit());
            if (_volumeSlider != null) _volumeSlider.onValueChanged.AddListener(_ => Commit());
            if (_soundToggle != null) _soundToggle.onValueChanged.AddListener(_ => Commit());
            if (_hapticsToggle != null) _hapticsToggle.onValueChanged.AddListener(_ => Commit());
            if (_outdoorContrastToggle != null) _outdoorContrastToggle.onValueChanged.AddListener(_ => Commit());
            if (_testHapticButton != null) _testHapticButton.onClick.AddListener(() => _accessibility?.TriggerHapticFeedback());
        }

        private void OnDisable()
        {
            if (_brightnessSlider != null) _brightnessSlider.onValueChanged.RemoveAllListeners();
            if (_uiScaleSlider != null) _uiScaleSlider.onValueChanged.RemoveAllListeners();
            if (_volumeSlider != null) _volumeSlider.onValueChanged.RemoveAllListeners();
            if (_soundToggle != null) _soundToggle.onValueChanged.RemoveAllListeners();
            if (_hapticsToggle != null) _hapticsToggle.onValueChanged.RemoveAllListeners();
            if (_outdoorContrastToggle != null) _outdoorContrastToggle.onValueChanged.RemoveAllListeners();
            if (_testHapticButton != null) _testHapticButton.onClick.RemoveAllListeners();
        }

        private void SyncControlsFromModel()
        {
            if (_accessibility == null) return;
            AccessibilitySettingsData d = _accessibility.Current;
            if (_brightnessSlider != null) _brightnessSlider.value = d.BrightnessBoost;
            if (_uiScaleSlider != null) _uiScaleSlider.value = d.UiScale;
            if (_volumeSlider != null) _volumeSlider.value = d.MasterVolume;
            if (_soundToggle != null) _soundToggle.isOn = d.SoundEnabled;
            if (_hapticsToggle != null) _hapticsToggle.isOn = d.HapticsEnabled;
            if (_outdoorContrastToggle != null) _outdoorContrastToggle.isOn = d.HighContrastOutdoorMode;
        }

        private void Commit()
        {
            if (_accessibility == null) return;
            _accessibility.UpdateSettings(new AccessibilitySettingsData
            {
                BrightnessBoost = _brightnessSlider != null ? _brightnessSlider.value : 1.0f,
                UiScale = _uiScaleSlider != null ? _uiScaleSlider.value : 1.0f,
                MasterVolume = _volumeSlider != null ? _volumeSlider.value : 0.8f,
                SoundEnabled = _soundToggle == null || _soundToggle.isOn,
                HapticsEnabled = _hapticsToggle == null || _hapticsToggle.isOn,
                HighContrastOutdoorMode = _outdoorContrastToggle != null && _outdoorContrastToggle.isOn
            });
        }
    }
}
