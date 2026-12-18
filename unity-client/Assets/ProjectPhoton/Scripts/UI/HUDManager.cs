using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// Controls the futuristic sci-fi HUD overlay: centered crosshair, health/shield bars,
    /// ammunition/reload indicator, weapon metadata, fire/reload touch buttons, and permission/camera overlays.
    /// </summary>
    public class HUDManager : MonoBehaviour
    {
        [Header("Responsive Canvas")]
        [SerializeField] private Canvas _hudCanvas;
        [SerializeField] private CanvasScaler _canvasScaler;

        [Header("Centered Crosshair")]
        [SerializeField] private RectTransform _crosshairRoot;
        [SerializeField] private RectTransform _crosshairTopArm;
        [SerializeField] private RectTransform _crosshairBottomArm;
        [SerializeField] private RectTransform _crosshairLeftArm;
        [SerializeField] private RectTransform _crosshairRightArm;
        [SerializeField] private float _baseCrosshairGap = 14f;

        [Header("Vitals (Health & Shield)")]
        [SerializeField] private Image _healthBarFill;
        [SerializeField] private TMP_Text _healthValueText;
        [SerializeField] private Image _shieldBarFill;
        [SerializeField] private TMP_Text _shieldValueText;

        [Header("Weapon & Ammunition")]
        [SerializeField] private TMP_Text _weaponNameText;
        [SerializeField] private TMP_Text _fireModeText;
        [SerializeField] private TMP_Text _ammoText;
        [SerializeField] private Image _reloadProgressFill;
        [SerializeField] private GameObject _reloadIndicatorRoot;

        [Header("Action Controls")]
        [SerializeField] private Button _fireButton;
        [SerializeField] private Button _reloadButton;

        [Header("Camera & Error Overlays")]
        [SerializeField] private TMP_Text _cameraStatusBadgeText;
        [SerializeField] private GameObject _permissionOverlayRoot;
        [SerializeField] private TMP_Text _permissionMessageText;
        [SerializeField] private Button _retryPermissionButton;
        [SerializeField] private Button _openSettingsButton;
        [SerializeField] private GameObject _cameraFailureOverlayRoot;
        [SerializeField] private TMP_Text _cameraFailureMessageText;
        [SerializeField] private Button _retryCameraButton;

        private IInputService _inputService;
        private GameSettingsData _settings = new GameSettingsData();
        private float _currentRecoilOffset;
        private bool _buttonsBound;
        private bool _isCombatLocked;

        public RectTransform CrosshairRoot => _crosshairRoot;
        public CanvasScaler CanvasScaler => _canvasScaler;
        public bool IsPermissionOverlayVisible => _permissionOverlayRoot != null && _permissionOverlayRoot.activeSelf;
        public bool IsCameraFailureOverlayVisible => _cameraFailureOverlayRoot != null && _cameraFailureOverlayRoot.activeSelf;
        public bool IsCombatLocked => _isCombatLocked;

        public event Action RetryPermissionClicked;
        public event Action OpenSettingsClicked;
        public event Action RetryCameraClicked;

        private void Awake()
        {
            ResolveCanvasReferences();
            ConfigureResponsiveScaler(_settings);
            EnsureCrosshairCentered();
            BindControlButtons();
            HideAllOverlays();
        }

        private void Update()
        {
            UpdateCrosshairRecoil(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            UnbindControlButtons();
        }

        /// <summary>
        /// Assigns runtime references (useful for both scene serialization and PlayMode tests).
        /// </summary>
        public void ConfigureRuntime(IInputService inputService, GameSettings gameSettings)
        {
            _inputService = inputService;
            if (gameSettings != null)
            {
                _settings = gameSettings.Data;
            }

            ConfigureResponsiveScaler(_settings);
            EnsureCrosshairCentered();
            BindControlButtons();
        }

        /// <summary>
        /// Assigns UI component references programmatically (used by Editor scene builder and PlayMode tests).
        /// </summary>
        public void AssignViewReferences(
            Canvas hudCanvas,
            CanvasScaler canvasScaler,
            RectTransform crosshairRoot,
            RectTransform topArm,
            RectTransform bottomArm,
            RectTransform leftArm,
            RectTransform rightArm,
            Image healthFill,
            TMP_Text healthText,
            Image shieldFill,
            TMP_Text shieldText,
            TMP_Text weaponNameText,
            TMP_Text fireModeText,
            TMP_Text ammoText,
            Image reloadFill,
            GameObject reloadIndicatorRoot,
            Button fireButton,
            Button reloadButton,
            TMP_Text cameraStatusBadgeText,
            GameObject permissionOverlayRoot,
            TMP_Text permissionMessageText,
            Button retryPermissionButton,
            Button openSettingsButton,
            GameObject cameraFailureOverlayRoot,
            TMP_Text cameraFailureMessageText,
            Button retryCameraButton)
        {
            _hudCanvas = hudCanvas;
            _canvasScaler = canvasScaler;
            _crosshairRoot = crosshairRoot;
            _crosshairTopArm = topArm;
            _crosshairBottomArm = bottomArm;
            _crosshairLeftArm = leftArm;
            _crosshairRightArm = rightArm;
            _healthBarFill = healthFill;
            _healthValueText = healthText;
            _shieldBarFill = shieldFill;
            _shieldValueText = shieldText;
            _weaponNameText = weaponNameText;
            _fireModeText = fireModeText;
            _ammoText = ammoText;
            _reloadProgressFill = reloadFill;
            _reloadIndicatorRoot = reloadIndicatorRoot;
            _fireButton = fireButton;
            _reloadButton = reloadButton;
            _cameraStatusBadgeText = cameraStatusBadgeText;
            _permissionOverlayRoot = permissionOverlayRoot;
            _permissionMessageText = permissionMessageText;
            _retryPermissionButton = retryPermissionButton;
            _openSettingsButton = openSettingsButton;
            _cameraFailureOverlayRoot = cameraFailureOverlayRoot;
            _cameraFailureMessageText = cameraFailureMessageText;
            _retryCameraButton = retryCameraButton;

            ConfigureResponsiveScaler(_settings);
            EnsureCrosshairCentered();
            BindControlButtons();
        }

        public void ConfigureResponsiveScaler(GameSettingsData settings)
        {
            if (_canvasScaler == null)
            {
                return;
            }

            GameSettingsData safe = settings ?? new GameSettingsData();
            safe.ValidateAndClamp();

            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(safe.ReferenceResolutionWidth, safe.ReferenceResolutionHeight);
            _canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _canvasScaler.matchWidthOrHeight = safe.ScreenMatchWidthOrHeight;
        }

        public void EnsureCrosshairCentered()
        {
            if (_crosshairRoot == null)
            {
                return;
            }

            _crosshairRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _crosshairRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _crosshairRoot.pivot = new Vector2(0.5f, 0.5f);
            _crosshairRoot.anchoredPosition = Vector2.zero;
        }

        public void UpdateSnapshot(HudStatusSnapshot snapshot)
        {
            if (_healthBarFill != null)
            {
                _healthBarFill.fillAmount = Mathf.Clamp01(snapshot.Health01);
            }

            if (_healthValueText != null)
            {
                _healthValueText.text = $"{snapshot.HealthValue}/{snapshot.MaxHealthValue}";
            }

            if (_shieldBarFill != null)
            {
                _shieldBarFill.fillAmount = Mathf.Clamp01(snapshot.Shield01);
            }

            if (_shieldValueText != null)
            {
                _shieldValueText.text = $"{snapshot.ShieldValue}/{snapshot.MaxShieldValue}";
            }

            if (_weaponNameText != null)
            {
                _weaponNameText.text = snapshot.WeaponName;
            }

            if (_fireModeText != null)
            {
                _fireModeText.text = snapshot.FireModeLabel;
            }

            if (_ammoText != null)
            {
                _ammoText.text = snapshot.IsReloading
                    ? "RELOADING"
                    : $"{snapshot.CurrentAmmo:00} / {snapshot.MagazineSize:00}";
            }

            if (_reloadIndicatorRoot != null)
            {
                _reloadIndicatorRoot.SetActive(snapshot.IsReloading);
            }

            if (_reloadProgressFill != null)
            {
                _reloadProgressFill.fillAmount = Mathf.Clamp01(snapshot.ReloadProgress01);
            }

            UpdateCameraStatus(snapshot.CameraState);
        }

        public void PlayFireFeedback()
        {
            if (_isCombatLocked)
            {
                return;
            }

            _currentRecoilOffset = _settings != null ? _settings.CrosshairRecoilKickPixels : 14f;
            ApplyCrosshairSpread(_baseCrosshairGap + _currentRecoilOffset);
        }

        /// <summary>
        /// Visually locks or unlocks weapon firing UI when hybrid AR tracking becomes unreliable.
        /// </summary>
        public void SetCombatLockout(bool locked, string reason = "")
        {
            _isCombatLocked = locked;

            if (_fireButton != null)
            {
                _fireButton.interactable = !locked;
            }

            SetCrosshairTint(locked
                ? new Color(1.0f, 0.28f, 0.28f, 0.55f)
                : new Color(0.05f, 0.88f, 1.0f, 0.95f));

            if (locked && _cameraStatusBadgeText != null && !string.IsNullOrWhiteSpace(reason))
            {
                _cameraStatusBadgeText.text = $"WEAPONS LOCKED: {reason}";
            }
        }

        private void SetCrosshairTint(Color color)
        {
            ApplyImageColor(_crosshairTopArm, color);
            ApplyImageColor(_crosshairBottomArm, color);
            ApplyImageColor(_crosshairLeftArm, color);
            ApplyImageColor(_crosshairRightArm, color);
        }

        private static void ApplyImageColor(RectTransform arm, Color color)
        {
            if (arm == null)
            {
                return;
            }

            Image img = arm.GetComponent<Image>();
            if (img != null)
            {
                img.color = color;
            }
        }

        public void UpdateCameraStatus(CameraFeedState state)
        {
            if (_cameraStatusBadgeText == null)
            {
                return;
            }

            _cameraStatusBadgeText.text = state switch
            {
                CameraFeedState.Streaming => "OPTICS: LIVE REAR FEED",
                CameraFeedState.Initializing => "OPTICS: INITIALIZING...",
                CameraFeedState.CheckingAvailability => "OPTICS: CHECKING ARCORE...",
                CameraFeedState.NeedsARSoftwareInstall => "OPTICS: AR SERVICES UPDATE",
                CameraFeedState.Paused => "OPTICS: STANDBY",
                CameraFeedState.Unsupported => "OPTICS: AR UNSUPPORTED",
                CameraFeedState.Failed => "OPTICS: FEED OFFLINE",
                _ => "OPTICS: IDLE"
            };
        }

        public void ShowPermissionDeniedOverlay(CameraPermissionStatus status)
        {
            if (_cameraFailureOverlayRoot != null)
            {
                _cameraFailureOverlayRoot.SetActive(false);
            }

            if (_permissionOverlayRoot != null)
            {
                _permissionOverlayRoot.SetActive(true);
            }

            bool permanent = status == CameraPermissionStatus.DeniedPermanently;

            if (_permissionMessageText != null)
            {
                _permissionMessageText.text = permanent
                    ? "Camera access was permanently denied.\nOpen Android App Settings to allow Camera permission for Project Photon."
                    : "Project Photon requires rear camera access to render the live AR combat feed.";
            }

            if (_openSettingsButton != null)
            {
                _openSettingsButton.gameObject.SetActive(permanent);
            }

            if (_retryPermissionButton != null)
            {
                _retryPermissionButton.gameObject.SetActive(true);
            }
        }

        public void ShowCameraFailureOverlay(CameraFailureReason reason, string message)
        {
            if (_permissionOverlayRoot != null)
            {
                _permissionOverlayRoot.SetActive(false);
            }

            if (_cameraFailureOverlayRoot != null)
            {
                _cameraFailureOverlayRoot.SetActive(true);
            }

            if (_cameraFailureMessageText != null)
            {
                _cameraFailureMessageText.text = $"Camera Initialization Error ({reason})\n{message}";
            }
        }

        public void HideAllOverlays()
        {
            if (_permissionOverlayRoot != null)
            {
                _permissionOverlayRoot.SetActive(false);
            }

            if (_cameraFailureOverlayRoot != null)
            {
                _cameraFailureOverlayRoot.SetActive(false);
            }
        }

        private void UpdateCrosshairRecoil(float deltaTime)
        {
            if (_currentRecoilOffset <= 0.01f)
            {
                _currentRecoilOffset = 0f;
                ApplyCrosshairSpread(_baseCrosshairGap);
                return;
            }

            float recovery = _settings != null ? _settings.CrosshairRecoverySpeed : 12f;
            _currentRecoilOffset = Mathf.MoveTowards(_currentRecoilOffset, 0f, recovery * 10f * deltaTime);
            ApplyCrosshairSpread(_baseCrosshairGap + _currentRecoilOffset);
        }

        private void ApplyCrosshairSpread(float gapPixels)
        {
            if (_crosshairTopArm != null)
            {
                _crosshairTopArm.anchoredPosition = new Vector2(0f, gapPixels);
            }

            if (_crosshairBottomArm != null)
            {
                _crosshairBottomArm.anchoredPosition = new Vector2(0f, -gapPixels);
            }

            if (_crosshairLeftArm != null)
            {
                _crosshairLeftArm.anchoredPosition = new Vector2(-gapPixels, 0f);
            }

            if (_crosshairRightArm != null)
            {
                _crosshairRightArm.anchoredPosition = new Vector2(gapPixels, 0f);
            }
        }

        private void BindControlButtons()
        {
            if (_buttonsBound)
            {
                return;
            }

            if (_fireButton != null)
            {
                _fireButton.onClick.AddListener(HandleFireButtonTriggered);
            }

            if (_reloadButton != null)
            {
                _reloadButton.onClick.AddListener(HandleReloadButtonTriggered);
            }

            if (_retryPermissionButton != null)
            {
                _retryPermissionButton.onClick.AddListener(HandleRetryPermissionClicked);
            }

            if (_openSettingsButton != null)
            {
                _openSettingsButton.onClick.AddListener(HandleOpenSettingsClicked);
            }

            if (_retryCameraButton != null)
            {
                _retryCameraButton.onClick.AddListener(HandleRetryCameraClicked);
            }

            _buttonsBound = true;
        }

        private void UnbindControlButtons()
        {
            if (!_buttonsBound)
            {
                return;
            }

            if (_fireButton != null)
            {
                _fireButton.onClick.RemoveListener(HandleFireButtonTriggered);
            }

            if (_reloadButton != null)
            {
                _reloadButton.onClick.RemoveListener(HandleReloadButtonTriggered);
            }

            if (_retryPermissionButton != null)
            {
                _retryPermissionButton.onClick.RemoveListener(HandleRetryPermissionClicked);
            }

            if (_openSettingsButton != null)
            {
                _openSettingsButton.onClick.RemoveListener(HandleOpenSettingsClicked);
            }

            if (_retryCameraButton != null)
            {
                _retryCameraButton.onClick.RemoveListener(HandleRetryCameraClicked);
            }

            _buttonsBound = false;
        }

        private void HandleFireButtonTriggered()
        {
            _inputService?.TriggerFire();
        }

        private void HandleReloadButtonTriggered()
        {
            _inputService?.TriggerReload();
        }

        private void HandleRetryPermissionClicked()
        {
            RetryPermissionClicked?.Invoke();
        }

        private void HandleOpenSettingsClicked()
        {
            OpenSettingsClicked?.Invoke();
        }

        private void HandleRetryCameraClicked()
        {
            RetryCameraClicked?.Invoke();
        }

        private void ResolveCanvasReferences()
        {
            if (_hudCanvas == null)
            {
                _hudCanvas = GetComponentInParent<Canvas>();
            }

            if (_canvasScaler == null && _hudCanvas != null)
            {
                _canvasScaler = _hudCanvas.GetComponent<CanvasScaler>();
            }
        }
    }
}
