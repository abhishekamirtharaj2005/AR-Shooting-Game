using System;
using System.Threading.Tasks;
using ProjectPhoton.Camera;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Input;
using ProjectPhoton.Tracking;
using ProjectPhoton.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectPhoton.Game
{
    /// <summary>
    /// Persistent top-level game coordinator for Milestone 1:
    /// orchestrates mobile rendering configuration, camera permissions, rear AR camera initialization,
    /// responsive HUD updates, local fire/reload responsiveness, and scene transitions.
    /// </summary>
    public class GameManager : MonoBehaviour, IGameStateService
    {
        public static GameManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private GameSettings _gameSettings;

        [Header("Core Services (Optional Scene Assignment)")]
        [SerializeField] private CameraPermissionManager _permissionManager;
        [SerializeField] private CameraManager _cameraManager;
        [SerializeField] private ARTrackingManager _trackingManager;
        [SerializeField] private InputManager _inputManager;
        [SerializeField] private SceneLoader _sceneLoader;

        private ICameraPermissionService _permissionService;
        private ICameraFeedProvider _cameraFeed;
        private IARTrackingService _trackingService;
        private IInputService _inputService;
        private ISceneLoader _sceneLoaderService;

        private WeaponDisplayState _weaponDisplayState;
        private HUDManager _activeHud;
        private bool _isInitialized;
        private bool _isShuttingDown;

        public GameFlowState CurrentFlowState { get; private set; } = GameFlowState.Bootstrapping;

        public event Action<GameFlowState> FlowStateChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            ResolveSettingsAndServices();
            ApplyMobilePerformanceSettings();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private async void Start()
        {
            if (!_isInitialized)
            {
                await InitializeBootstrapSequenceAsync();
            }
        }

        private void Update()
        {
            if (_weaponDisplayState != null)
            {
                _weaponDisplayState.Tick(Time.unscaledDeltaTime);
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (_isShuttingDown)
            {
                return;
            }

            if (pauseStatus)
            {
                if (_inputService != null)
                {
                    _inputService.IsInputEnabled = false;
                }

                if (CurrentFlowState == GameFlowState.Gameplay)
                {
                    SetFlowState(GameFlowState.Paused);
                }
            }
            else
            {
                if (CurrentFlowState == GameFlowState.Paused)
                {
                    SetFlowState(GameFlowState.Gameplay);
                }

                RefreshInputAndHudOverlays();
            }
        }

        private void OnDestroy()
        {
            _isShuttingDown = true;
            UnbindServiceEvents();
            UnbindActiveHud();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Allows dependency injection for PlayMode integration tests without relying on scene singletons.
        /// </summary>
        public void ConfigureServices(
            GameSettings gameSettings,
            ICameraPermissionService permissionService,
            ICameraFeedProvider cameraFeed,
            IInputService inputService,
            ISceneLoader sceneLoader,
            IARTrackingService trackingService = null)
        {
            UnbindServiceEvents();

            _gameSettings = gameSettings != null ? gameSettings : GameSettings.CreateRuntimeDefault();
            _permissionService = permissionService;
            _cameraFeed = cameraFeed;
            _trackingService = trackingService;
            _inputService = inputService;
            _sceneLoaderService = sceneLoader;

            _weaponDisplayState = new WeaponDisplayState(_gameSettings.Data);
            BindServiceEvents();
            ApplyMobilePerformanceSettings();
            _isInitialized = true;
        }

        public async Task InitializeBootstrapSequenceAsync()
        {
            _isInitialized = true;
            ResolveSettingsAndServices();
            BindServiceEvents();
            BindSceneUiForActiveScene();

            SetFlowState(GameFlowState.RequestingPermission);
            CameraPermissionStatus permissionStatus = await _permissionService.RequestCameraPermissionAsync();

            if (permissionStatus != CameraPermissionStatus.Granted)
            {
                SetFlowState(GameFlowState.PermissionBlocked);
                _activeHud?.ShowPermissionDeniedOverlay(permissionStatus);
                RefreshInputAndHudOverlays();
                return;
            }

            bool cameraOk = await StartRearCameraAsync();
            if (!cameraOk)
            {
                return;
            }

            // Advance from Bootstrap to MainMenu once rear camera is streaming.
            if (string.Equals(SceneManager.GetActiveScene().name, SceneNames.Bootstrap, StringComparison.Ordinal))
            {
                await NavigateToSceneAsync(SceneNames.MainMenu);
            }
            else
            {
                UpdateFlowStateForScene(SceneManager.GetActiveScene().name);
            }
        }

        public async Task NavigateToSceneAsync(string sceneName)
        {
            if (_sceneLoaderService == null)
            {
                Debug.LogError("[GameManager] SceneLoader service is missing.");
                return;
            }

            await _sceneLoaderService.LoadSceneAsync(sceneName);
            UpdateFlowStateForScene(sceneName);
        }

        public async Task RetryCameraInitializationAsync()
        {
            if (_permissionService == null)
            {
                return;
            }

            _activeHud?.HideAllOverlays();
            CameraPermissionStatus status = _permissionService.CheckPermissionStatus();
            if (status != CameraPermissionStatus.Granted)
            {
                SetFlowState(GameFlowState.RequestingPermission);
                status = await _permissionService.RequestCameraPermissionAsync();
            }

            if (status != CameraPermissionStatus.Granted)
            {
                SetFlowState(GameFlowState.PermissionBlocked);
                _activeHud?.ShowPermissionDeniedOverlay(status);
                RefreshInputAndHudOverlays();
                return;
            }

            bool started = await StartRearCameraAsync();
            if (started && string.Equals(SceneManager.GetActiveScene().name, SceneNames.Bootstrap, StringComparison.Ordinal))
            {
                await NavigateToSceneAsync(SceneNames.MainMenu);
            }
        }

        private async Task<bool> StartRearCameraAsync()
        {
            if (_cameraFeed == null)
            {
                SetFlowState(GameFlowState.CameraFailed);
                _activeHud?.ShowCameraFailureOverlay(CameraFailureReason.SubsystemUnavailable, "CameraManager service is unavailable.");
                RefreshInputAndHudOverlays();
                return false;
            }

            SetFlowState(GameFlowState.InitializingCamera);
            bool success = await _cameraFeed.InitializeRearCameraAsync();
            if (!success)
            {
                SetFlowState(GameFlowState.CameraFailed);
                _activeHud?.ShowCameraFailureOverlay(_cameraFeed.LastFailureReason, _cameraFeed.LastErrorMessage);
                RefreshInputAndHudOverlays();
                return false;
            }

            _activeHud?.HideAllOverlays();
            RefreshInputAndHudOverlays();
            return true;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Each AR scene hosts its own XROrigin / ARCameraManager; rebind CameraManager if needed.
            if (_cameraManager == null)
            {
                _cameraManager = FindFirstObjectByType<CameraManager>();
                if (_cameraManager != null)
                {
                    _cameraFeed = _cameraManager;
                }
            }

            BindSceneUiForActiveScene();
            UpdateFlowStateForScene(scene.name);

            // Re-ensure rear camera feed stays active in the new scene behind the interface.
            if (_cameraFeed != null &&
                _permissionService != null &&
                _permissionService.HasPermission &&
                !_cameraFeed.IsStreaming &&
                _cameraFeed.State != CameraFeedState.Initializing)
            {
                _ = StartRearCameraAsync();
            }
        }

        /// <summary>
        /// Explicitly binds an active HUDManager in the current scene (also used by PlayMode tests).
        /// </summary>
        public void BindSceneHud(HUDManager hudOverride = null)
        {
            UnbindActiveHud();

            _activeHud = hudOverride != null ? hudOverride : FindFirstObjectByType<HUDManager>();
            if (_activeHud != null)
            {
                _activeHud.ConfigureRuntime(_inputService, _gameSettings);
                _activeHud.RetryPermissionClicked += HandleRetryPermissionRequested;
                _activeHud.OpenSettingsClicked += HandleOpenSettingsRequested;
                _activeHud.RetryCameraClicked += HandleRetryCameraRequested;
                PushHudSnapshot();
            }

            MenuNavigationController[] navigators = FindObjectsByType<MenuNavigationController>(FindObjectsSortMode.None);
            for (int i = 0; i < navigators.Length; i++)
            {
                navigators[i].SetGameStateService(this);
            }

            RefreshInputAndHudOverlays();
        }

        private void BindSceneUiForActiveScene()
        {
            BindSceneHud();
        }

        private void UnbindActiveHud()
        {
            if (_activeHud == null)
            {
                return;
            }

            _activeHud.RetryPermissionClicked -= HandleRetryPermissionRequested;
            _activeHud.OpenSettingsClicked -= HandleOpenSettingsRequested;
            _activeHud.RetryCameraClicked -= HandleRetryCameraRequested;
            _activeHud = null;
        }

        private void ResolveSettingsAndServices()
        {
            if (_gameSettings == null)
            {
                _gameSettings = Resources.Load<GameSettings>("DefaultGameSettings");
            }

            if (_gameSettings == null)
            {
                _gameSettings = GameSettings.CreateRuntimeDefault();
            }

            if (_weaponDisplayState == null)
            {
                _weaponDisplayState = new WeaponDisplayState(_gameSettings.Data);
            }

            if (_permissionManager == null)
            {
                _permissionManager = GetComponentInChildren<CameraPermissionManager>() ?? gameObject.AddComponent<CameraPermissionManager>();
            }
            _permissionService ??= _permissionManager;

            if (_cameraManager == null)
            {
                _cameraManager = GetComponentInChildren<CameraManager>() ?? FindFirstObjectByType<CameraManager>();
            }
            if (_cameraManager != null)
            {
                _cameraManager.ConfigureDependencies(_permissionService, _gameSettings);
                _cameraFeed ??= _cameraManager;
            }

            if (_trackingManager == null)
            {
                _trackingManager = GetComponentInChildren<ARTrackingManager>() ?? FindFirstObjectByType<ARTrackingManager>();
            }
            if (_trackingManager != null)
            {
                _trackingService ??= _trackingManager;
            }

            if (_inputManager == null)
            {
                _inputManager = GetComponentInChildren<InputManager>() ?? gameObject.AddComponent<InputManager>();
            }
            _inputService ??= _inputManager;

            if (_sceneLoader == null)
            {
                _sceneLoader = GetComponentInChildren<SceneLoader>() ?? gameObject.AddComponent<SceneLoader>();
            }
            _sceneLoaderService ??= _sceneLoader;
        }

        private void BindServiceEvents()
        {
            if (_permissionService != null)
            {
                _permissionService.StatusChanged += HandlePermissionStatusChanged;
            }

            if (_cameraFeed != null)
            {
                _cameraFeed.StateChanged += HandleCameraStateChanged;
                _cameraFeed.CameraFailed += HandleCameraFailed;
            }

            if (_trackingService != null)
            {
                _trackingService.CombatAvailabilityChanged += HandleCombatAvailabilityChanged;
            }

            if (_inputService != null)
            {
                _inputService.FirePressed += HandleFirePressed;
                _inputService.ReloadPressed += HandleReloadPressed;
            }

            if (_weaponDisplayState != null)
            {
                _weaponDisplayState.Fired += HandleWeaponFired;
                _weaponDisplayState.Changed += PushHudSnapshot;
            }
        }

        private void UnbindServiceEvents()
        {
            if (_permissionService != null)
            {
                _permissionService.StatusChanged -= HandlePermissionStatusChanged;
            }

            if (_cameraFeed != null)
            {
                _cameraFeed.StateChanged -= HandleCameraStateChanged;
                _cameraFeed.CameraFailed -= HandleCameraFailed;
            }

            if (_trackingService != null)
            {
                _trackingService.CombatAvailabilityChanged -= HandleCombatAvailabilityChanged;
            }

            if (_inputService != null)
            {
                _inputService.FirePressed -= HandleFirePressed;
                _inputService.ReloadPressed -= HandleReloadPressed;
            }

            if (_weaponDisplayState != null)
            {
                _weaponDisplayState.Fired -= HandleWeaponFired;
                _weaponDisplayState.Changed -= PushHudSnapshot;
            }
        }

        private void ApplyMobilePerformanceSettings()
        {
            GameSettingsData settings = _gameSettings != null ? _gameSettings.Data : new GameSettingsData();
            Application.targetFrameRate = settings.TargetFrameRate;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        private void HandlePermissionStatusChanged(CameraPermissionStatus status)
        {
            if (status == CameraPermissionStatus.Granted && CurrentFlowState == GameFlowState.PermissionBlocked)
            {
                _ = RetryCameraInitializationAsync();
            }
            else if (status != CameraPermissionStatus.Granted &&
                     (status == CameraPermissionStatus.Denied || status == CameraPermissionStatus.DeniedPermanently))
            {
                SetFlowState(GameFlowState.PermissionBlocked);
                _activeHud?.ShowPermissionDeniedOverlay(status);
                RefreshInputAndHudOverlays();
            }
        }

        private void HandleCameraStateChanged(CameraFeedState nextState)
        {
            _activeHud?.UpdateCameraStatus(nextState);
            if (nextState == CameraFeedState.Streaming)
            {
                _activeHud?.HideAllOverlays();
                UpdateFlowStateForScene(SceneManager.GetActiveScene().name);
                RefreshInputAndHudOverlays();
            }
        }

        private void HandleCameraFailed(CameraFailureReason reason, string message)
        {
            SetFlowState(GameFlowState.CameraFailed);
            _activeHud?.ShowCameraFailureOverlay(reason, message);
            RefreshInputAndHudOverlays();
        }

        private void HandleCombatAvailabilityChanged(bool combatAllowed, string statusMessage)
        {
            RefreshInputAndHudOverlays();
            if (combatAllowed)
            {
                PushHudSnapshot();
            }
        }

        private void HandleFirePressed()
        {
            // Enforce tracking quality policy: never allow shooting when localization is unreliable.
            if (_trackingService != null && !_trackingService.IsCombatAllowed)
            {
                string reason = _trackingService.CurrentDiagnostics.StatusMessage;
                _activeHud?.SetCombatLockout(true, reason);
                Debug.LogWarning($"[GameManager] Fire blocked due to unreliable tracking: {reason}");
                return;
            }

            _weaponDisplayState?.TryFire();
        }

        private void HandleReloadPressed()
        {
            _weaponDisplayState?.TryStartReload();
        }

        private void HandleWeaponFired()
        {
            _activeHud?.PlayFireFeedback();
        }

        private void HandleRetryPermissionRequested()
        {
            _ = RetryCameraInitializationAsync();
        }

        private void HandleOpenSettingsRequested()
        {
            _permissionService?.OpenApplicationSettings();
        }

        private void HandleRetryCameraRequested()
        {
            _ = RetryCameraInitializationAsync();
        }

        private void PushHudSnapshot()
        {
            if (_activeHud == null || _weaponDisplayState == null)
            {
                return;
            }

            CameraFeedState camState = _cameraFeed != null ? _cameraFeed.State : CameraFeedState.Uninitialized;
            _activeHud.UpdateSnapshot(_weaponDisplayState.CreateSnapshot(camState));
        }

        private void RefreshInputAndHudOverlays()
        {
            bool overlayBlocking = _activeHud != null &&
                                   (_activeHud.IsPermissionOverlayVisible || _activeHud.IsCameraFailureOverlayVisible);

            bool trackingLocked = _trackingService != null && !_trackingService.IsCombatAllowed;
            if (_activeHud != null)
            {
                string lockReason = trackingLocked ? _trackingService.CurrentDiagnostics.HealthState.ToString().ToUpperInvariant() : string.Empty;
                _activeHud.SetCombatLockout(trackingLocked, lockReason);
            }

            if (_inputService == null)
            {
                return;
            }

            _inputService.IsInputEnabled = !overlayBlocking && CurrentFlowState == GameFlowState.Gameplay;
        }

        private void UpdateFlowStateForScene(string sceneName)
        {
            GameFlowState mapped = sceneName switch
            {
                SceneNames.MainMenu => GameFlowState.MainMenu,
                SceneNames.ArenaCalibration => GameFlowState.ArenaCalibration,
                SceneNames.Gameplay => GameFlowState.Gameplay,
                SceneNames.Results => GameFlowState.Results,
                _ => CurrentFlowState
            };

            SetFlowState(mapped);
            RefreshInputAndHudOverlays();
        }

        private void SetFlowState(GameFlowState nextState)
        {
            if (CurrentFlowState == nextState)
            {
                return;
            }

            CurrentFlowState = nextState;
            FlowStateChanged?.Invoke(CurrentFlowState);
        }
    }
}
