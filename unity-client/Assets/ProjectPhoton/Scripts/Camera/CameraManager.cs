using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ProjectPhoton.Camera
{
    /// <summary>
    /// Manages AR Foundation / ARCore rear-camera initialization, mobile configuration optimization,
    /// failure recovery, and pause/resume lifecycle while keeping the live feed visible behind the HUD.
    /// </summary>
    public class CameraManager : MonoBehaviour, ICameraFeedProvider
    {
        [Header("AR Foundation References")]
        [SerializeField] private ARSession _arSession;
        [SerializeField] private ARCameraManager _arCameraManager;
        [SerializeField] private ARCameraBackground _arCameraBackground;
        [SerializeField] private UnityEngine.Camera _arCamera;

        [Header("Dependencies")]
        [SerializeField] private CameraPermissionManager _permissionManager;
        [SerializeField] private GameSettings _gameSettings;

        private CameraLifecycleStateMachine _lifecycle;
        private ICameraPermissionService _permissionService;
        private TaskCompletionSource<bool> _initCompletionSource;
        private Coroutine _initCoroutine;
        private bool _appliedMobileConfig;
        private bool _isShutDown;

        public CameraFeedState State => _lifecycle?.State ?? CameraFeedState.Uninitialized;
        public CameraFailureReason LastFailureReason => _lifecycle?.FailureReason ?? CameraFailureReason.None;
        public string LastErrorMessage => _lifecycle?.ErrorMessage ?? string.Empty;
        public bool IsStreaming => _lifecycle != null && _lifecycle.IsStreaming;

        public event Action<CameraFeedState> StateChanged;
        public event Action<CameraFailureReason, string> CameraFailed;
        public event Action FirstFrameReceived;

        private GameSettingsData SettingsData => _gameSettings != null
            ? _gameSettings.Data
            : new GameSettingsData();

        private void Awake()
        {
            InitializeLifecycleIfNeeded();
            AutoResolveSceneReferences();
        }

        private void OnEnable()
        {
            ARSession.stateChanged += OnARSessionStateChanged;
            if (_arCameraManager != null)
            {
                _arCameraManager.frameReceived += OnCameraFrameReceived;
            }
        }

        private void OnDisable()
        {
            ARSession.stateChanged -= OnARSessionStateChanged;
            if (_arCameraManager != null)
            {
                _arCameraManager.frameReceived -= OnCameraFrameReceived;
            }
        }

        private void Update()
        {
            if (_lifecycle == null || _isShutDown)
            {
                return;
            }

            _lifecycle.Tick(Time.unscaledDeltaTime);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (_isShutDown || _lifecycle == null)
            {
                return;
            }

            if (pauseStatus)
            {
                PauseCamera();
            }
            else
            {
                ResumeCamera();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (_isShutDown || _lifecycle == null)
            {
                return;
            }

            if (hasFocus && _lifecycle.State == CameraFeedState.Paused)
            {
                ResumeCamera();
            }
        }

        private void OnDestroy()
        {
            ShutdownCamera();
            if (_lifecycle != null)
            {
                _lifecycle.StateChanged -= HandleLifecycleStateChanged;
                _lifecycle.Failed -= HandleLifecycleFailed;
            }
        }

        /// <summary>
        /// Allows explicit dependency injection (e.g., from GameManager or PlayMode tests).
        /// </summary>
        public void ConfigureDependencies(
            ICameraPermissionService permissionService,
            GameSettings gameSettings,
            ARSession arSession = null,
            ARCameraManager arCameraManager = null,
            ARCameraBackground arCameraBackground = null,
            UnityEngine.Camera arCamera = null)
        {
            _permissionService = permissionService;
            if (gameSettings != null)
            {
                _gameSettings = gameSettings;
            }

            if (arSession != null) _arSession = arSession;
            if (arCameraManager != null)
            {
                if (_arCameraManager != null && isActiveAndEnabled)
                {
                    _arCameraManager.frameReceived -= OnCameraFrameReceived;
                }

                _arCameraManager = arCameraManager;
                if (isActiveAndEnabled)
                {
                    _arCameraManager.frameReceived += OnCameraFrameReceived;
                }
            }

            if (arCameraBackground != null) _arCameraBackground = arCameraBackground;
            if (arCamera != null) _arCamera = arCamera;

            AutoResolveSceneReferences();
            InitializeLifecycleIfNeeded(forceRecreate: true);
        }

        public async Task<bool> InitializeRearCameraAsync(CancellationToken cancellationToken = default)
        {
            _isShutDown = false;
            InitializeLifecycleIfNeeded();
            AutoResolveSceneReferences();

            if (_permissionService == null)
            {
                _permissionService = _permissionManager;
            }

            if (_permissionService == null || !_permissionService.HasPermission)
            {
                _lifecycle.MarkFailure(
                    CameraFailureReason.PermissionDenied,
                    "Camera permission is required to activate the rear AR feed.");
                return false;
            }

            if (_arSession == null || _arCameraManager == null || _arCameraBackground == null)
            {
                _lifecycle.MarkFailure(
                    CameraFailureReason.SubsystemUnavailable,
                    "AR Session, ARCameraManager, or ARCameraBackground is missing from the active scene.");
                return false;
            }

            if (_initCoroutine != null)
            {
                StopCoroutine(_initCoroutine);
                _initCoroutine = null;
            }

            _initCompletionSource?.TrySetCanceled();
            _initCompletionSource = new TaskCompletionSource<bool>();
            _appliedMobileConfig = false;

            _initCoroutine = StartCoroutine(InitializeRearCameraCoroutine());

            using (cancellationToken.Register(() =>
            {
                if (_initCoroutine != null)
                {
                    StopCoroutine(_initCoroutine);
                    _initCoroutine = null;
                }

                _initCompletionSource?.TrySetCanceled();
            }))
            {
                return await _initCompletionSource.Task;
            }
        }

        public void PauseCamera()
        {
            if (_lifecycle == null)
            {
                return;
            }

            if (_lifecycle.HandleApplicationPause(true))
            {
                if (_arCameraManager != null)
                {
                    _arCameraManager.enabled = false;
                }

                if (_arSession != null)
                {
                    _arSession.enabled = false;
                }
            }
        }

        public void ResumeCamera()
        {
            if (_isShutDown || _lifecycle == null)
            {
                return;
            }

            if (_permissionService != null && !_permissionService.HasPermission)
            {
                _lifecycle.MarkFailure(
                    CameraFailureReason.PermissionDenied,
                    "Camera permission was revoked while the application was backgrounded.");
                return;
            }

            if (_lifecycle.HandleApplicationPause(false))
            {
                if (_arSession != null)
                {
                    _arSession.enabled = true;
                }

                if (_arCameraManager != null)
                {
                    ConfigureRearCameraParameters();
                    _arCameraManager.enabled = true;
                }

                if (_arCameraBackground != null)
                {
                    _arCameraBackground.enabled = true;
                }

#if UNITY_EDITOR
                // In Unity Editor without XR Simulation device frames, treat resumed enabled camera as streaming.
                if (_arCameraManager != null && _arCameraManager.subsystem == null)
                {
                    _lifecycle.MarkFirstFrameReceived();
                }
#endif
            }
        }

        public void ShutdownCamera()
        {
            _isShutDown = true;
            if (_initCoroutine != null)
            {
                StopCoroutine(_initCoroutine);
                _initCoroutine = null;
            }

            _initCompletionSource?.TrySetResult(false);
            _initCompletionSource = null;

            if (_arCameraBackground != null)
            {
                _arCameraBackground.enabled = false;
            }

            if (_arCameraManager != null)
            {
                _arCameraManager.enabled = false;
            }

            if (_arSession != null)
            {
                _arSession.enabled = false;
            }

            _lifecycle?.Reset();
        }

        private IEnumerator InitializeRearCameraCoroutine()
        {
            _lifecycle.BeginAvailabilityCheck();

#if UNITY_EDITOR
            // In Editor without an active AR loader/XR Simulation, avoid stalling startup when no subsystem exists.
            if (_arCameraManager.subsystem == null)
            {
                ConfigureRearCameraParameters();
                ConfigureCameraForARBackground();
                _lifecycle.BeginInitializingRearCamera();
                _lifecycle.MarkFirstFrameReceived();
                _initCompletionSource?.TrySetResult(true);
                _initCoroutine = null;
                yield break;
            }
#endif

            if (ARSession.state == ARSessionState.None ||
                ARSession.state == ARSessionState.CheckingAvailability)
            {
                yield return ARSession.CheckAvailability();
            }

            if (ARSession.state == ARSessionState.Unsupported)
            {
                _lifecycle.MarkUnsupported("ARCore is unsupported on this Android hardware or OS build.");
                _initCompletionSource?.TrySetResult(false);
                _initCoroutine = null;
                yield break;
            }

            if (ARSession.state == ARSessionState.NeedsInstall)
            {
                _lifecycle.MarkNeedsSoftwareInstall();
                yield return ARSession.Install();

                if (ARSession.state == ARSessionState.Unsupported ||
                    ARSession.state == ARSessionState.NeedsInstall)
                {
                    _lifecycle.MarkFailure(
                        CameraFailureReason.SoftwareInstallRequired,
                        "Google Play Services for AR is required to use the rear AR camera.");
                    _initCompletionSource?.TrySetResult(false);
                    _initCoroutine = null;
                    yield break;
                }
            }

            _lifecycle.BeginInitializingRearCamera();
            ConfigureCameraForARBackground();
            ConfigureRearCameraParameters();

            _arSession.enabled = true;
            _arCameraManager.enabled = true;
            _arCameraBackground.enabled = true;

            while (_lifecycle.State == CameraFeedState.Initializing)
            {
                yield return null;
            }

            _initCompletionSource?.TrySetResult(_lifecycle.IsStreaming);
            _initCoroutine = null;
        }

        private void ConfigureCameraForARBackground()
        {
            if (_arCamera == null)
            {
                return;
            }

            // Ensure the AR camera never overwrites the passthrough feed with a solid skybox.
            _arCamera.clearFlags = CameraClearFlags.SolidColor;
            _arCamera.backgroundColor = Color.black;
        }

        private void ConfigureRearCameraParameters()
        {
            if (_arCameraManager == null)
            {
                return;
            }

            GameSettingsData settings = SettingsData;

            // Lock to the world/rear camera for sci-fi arena combat.
            _arCameraManager.requestedFacingDirection = CameraFacingDirection.World;
            _arCameraManager.autoFocusRequested = settings.EnableAutoFocus;
            _arCameraManager.requestedBackgroundRenderingMode = MapRenderMode(settings.BackgroundRenderOrder);
        }

        private void ApplyOptimalMobileCameraConfiguration()
        {
            if (_appliedMobileConfig || _arCameraManager == null || _arCameraManager.subsystem == null)
            {
                return;
            }

            _appliedMobileConfig = true;
            GameSettingsData settings = SettingsData;

            try
            {
                using (NativeArray<XRCameraConfiguration> configurations = _arCameraManager.GetConfigurations(Allocator.Temp))
                {
                    if (!configurations.IsCreated || configurations.Length == 0)
                    {
                        return;
                    }

                    XRCameraConfiguration best = configurations[0];
                    int bestScore = int.MaxValue;

                    for (int i = 0; i < configurations.Length; i++)
                    {
                        XRCameraConfiguration candidate = configurations[i];
                        int widthDiff = Math.Abs(candidate.width - settings.PreferredCameraWidth);
                        int heightDiff = Math.Abs(candidate.height - settings.PreferredCameraHeight);
                        int candidateFps = candidate.framerate.HasValue ? candidate.framerate.Value : 30;
                        int fpsPenalty = Math.Abs(candidateFps - settings.PreferredCameraFps) * 25;

                        int score = widthDiff + heightDiff + fpsPenalty;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            best = candidate;
                        }
                    }

                    _arCameraManager.currentConfiguration = best;
                }
            }
            catch (Exception ex) when (
                ex is NotSupportedException ||
                ex is InvalidOperationException ||
                ex is ArgumentException)
            {
                Debug.LogWarning($"[CameraManager] Could not override XRCameraConfiguration; using device default. {ex.Message}");
            }
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            if (_lifecycle == null || _isShutDown)
            {
                return;
            }

            if (_arCameraManager != null &&
                _arCameraManager.currentFacingDirection == CameraFacingDirection.User)
            {
                _lifecycle.MarkFailure(
                    CameraFailureReason.NoRearCameraFound,
                    "Device activated front camera instead of required rear camera.");
                return;
            }

            ApplyOptimalMobileCameraConfiguration();

            bool wasNotStreaming = !_lifecycle.IsStreaming;
            _lifecycle.MarkFirstFrameReceived();
            if (wasNotStreaming && _lifecycle.IsStreaming)
            {
                FirstFrameReceived?.Invoke();
                _initCompletionSource?.TrySetResult(true);
            }
        }

        private void OnARSessionStateChanged(ARSessionStateChangedEventArgs args)
        {
            if (_lifecycle == null || _isShutDown)
            {
                return;
            }

            if (args.state == ARSessionState.Unsupported)
            {
                _lifecycle.MarkUnsupported("AR session transitioned to Unsupported.");
                _initCompletionSource?.TrySetResult(false);
            }
        }

        private void AutoResolveSceneReferences()
        {
            if (_arSession == null)
            {
                _arSession = FindFirstObjectByType<ARSession>();
            }

            if (_arCameraManager == null)
            {
                _arCameraManager = FindFirstObjectByType<ARCameraManager>();
            }

            if (_arCameraBackground == null)
            {
                _arCameraBackground = FindFirstObjectByType<ARCameraBackground>();
            }

            if (_arCamera == null && _arCameraManager != null)
            {
                _arCamera = _arCameraManager.GetComponent<UnityEngine.Camera>();
            }

            if (_permissionManager == null)
            {
                _permissionManager = FindFirstObjectByType<CameraPermissionManager>();
            }

            if (_permissionService == null)
            {
                _permissionService = _permissionManager;
            }
        }

        private void InitializeLifecycleIfNeeded(bool forceRecreate = false)
        {
            if (_lifecycle != null && !forceRecreate)
            {
                return;
            }

            if (_lifecycle != null)
            {
                _lifecycle.StateChanged -= HandleLifecycleStateChanged;
                _lifecycle.Failed -= HandleLifecycleFailed;
            }

            _lifecycle = new CameraLifecycleStateMachine(SettingsData.CameraInitTimeoutSeconds);
            _lifecycle.StateChanged += HandleLifecycleStateChanged;
            _lifecycle.Failed += HandleLifecycleFailed;
        }

        private void HandleLifecycleStateChanged(CameraFeedState nextState)
        {
            StateChanged?.Invoke(nextState);
        }

        private void HandleLifecycleFailed(CameraFailureReason reason, string message)
        {
            Debug.LogError($"[CameraManager] Camera failure ({reason}): {message}");
            CameraFailed?.Invoke(reason, message);
            _initCompletionSource?.TrySetResult(false);
        }

        private static CameraBackgroundRenderingMode MapRenderMode(CameraRenderOrderPreference preference)
        {
            return preference switch
            {
                CameraRenderOrderPreference.AfterOpaques => CameraBackgroundRenderingMode.AfterOpaques,
                CameraRenderOrderPreference.PlatformDefault => CameraBackgroundRenderingMode.Any,
                _ => CameraBackgroundRenderingMode.BeforeOpaques
            };
        }
    }
}
