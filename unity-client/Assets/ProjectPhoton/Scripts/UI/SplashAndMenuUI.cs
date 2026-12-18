using System;
using ProjectPhoton.VFX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// 1. Splash screen with animated holographic logo pulse and initialization progress readout.
    /// </summary>
    public class SplashScreenController : MonoBehaviour
    {
        [SerializeField] private HolographicTransition _transition;
        [SerializeField] private Image _logoGlow;
        [SerializeField] private Image _loadingBarFill;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private float _pulseSpeed = 2.4f;

        private void Update()
        {
            if (_logoGlow != null)
            {
                float alpha = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * _pulseSpeed);
                Color c = _logoGlow.color;
                _logoGlow.color = new Color(c.r, c.g, c.b, alpha);
            }
        }

        public void SetProgress(float progress01, string message)
        {
            if (_loadingBarFill != null) _loadingBarFill.fillAmount = Mathf.Clamp01(progress01);
            if (_statusText != null) _statusText.text = message ?? string.Empty;
        }

        public void Dismiss(Action onComplete = null)
        {
            if (_transition != null) _transition.Hide(onComplete);
            else
            {
                gameObject.SetActive(false);
                onComplete?.Invoke();
            }
        }
    }

    /// <summary>
    /// 2. Futuristic main menu kept translucent and non-obstructing over the live AR camera feed.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [SerializeField] private Button _playButton;
        [SerializeField] private Button _matchmakingButton;
        [SerializeField] private Button _privateRoomButton;
        [SerializeField] private Button _weaponsButton;
        [SerializeField] private Button _calibrationButton;
        [SerializeField] private Button _profileButton;
        [SerializeField] private Button _settingsButton;

        public event Action PlayClicked;
        public event Action MatchmakingClicked;
        public event Action PrivateRoomClicked;
        public event Action WeaponsClicked;
        public event Action CalibrationClicked;
        public event Action ProfileClicked;
        public event Action SettingsClicked;

        private void OnEnable()
        {
            Bind(_playButton, () => PlayClicked?.Invoke());
            Bind(_matchmakingButton, () => MatchmakingClicked?.Invoke());
            Bind(_privateRoomButton, () => PrivateRoomClicked?.Invoke());
            Bind(_weaponsButton, () => WeaponsClicked?.Invoke());
            Bind(_calibrationButton, () => CalibrationClicked?.Invoke());
            Bind(_profileButton, () => ProfileClicked?.Invoke());
            Bind(_settingsButton, () => SettingsClicked?.Invoke());
        }

        private void OnDisable()
        {
            Unbind(_playButton);
            Unbind(_matchmakingButton);
            Unbind(_privateRoomButton);
            Unbind(_weaponsButton);
            Unbind(_calibrationButton);
            Unbind(_profileButton);
            Unbind(_settingsButton);
        }

        private static void Bind(Button btn, UnityEngine.Events.UnityAction handler)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(handler);
        }

        private static void Unbind(Button btn)
        {
            if (btn != null) btn.onClick.RemoveAllListeners();
        }
    }
}
