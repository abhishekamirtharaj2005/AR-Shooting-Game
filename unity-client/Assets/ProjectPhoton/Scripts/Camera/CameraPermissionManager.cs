using System;
using System.Threading;
using System.Threading.Tasks;
using ProjectPhoton.Core;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace ProjectPhoton.Camera
{
    /// <summary>
    /// Cross-platform camera permission manager implementing Android runtime PermissionCallbacks
    /// and exposing a clean abstraction for future iOS authorization support.
    /// </summary>
    public class CameraPermissionManager : MonoBehaviour, ICameraPermissionService
    {
        [Header("Editor Testing Simulation")]
        [SerializeField] private bool _simulateDeniedInEditor;
        [SerializeField] private bool _simulateDontAskAgainInEditor;

        private readonly CameraPermissionStateMachine _stateMachine = new CameraPermissionStateMachine();
        private TaskCompletionSource<CameraPermissionStatus> _pendingRequestTcs;

        public CameraPermissionStatus CurrentStatus => _stateMachine.Status;
        public bool HasPermission => _stateMachine.Status == CameraPermissionStatus.Granted;

        public event Action<CameraPermissionStatus> StatusChanged;

        private void Awake()
        {
            _stateMachine.StatusChanged += HandleStateMachineStatusChanged;
            CheckPermissionStatus();
        }

        private void OnDestroy()
        {
            _stateMachine.StatusChanged -= HandleStateMachineStatusChanged;
            _pendingRequestTcs?.TrySetCanceled();
            _pendingRequestTcs = null;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                return;
            }

            // Re-check OS permission when returning from Android Settings or system dialogs.
            _stateMachine.HandleApplicationResumed(HasSystemCameraPermission());
        }

        public CameraPermissionStatus CheckPermissionStatus()
        {
            bool granted = HasSystemCameraPermission();
            _stateMachine.SyncSystemStatus(granted);
            return _stateMachine.Status;
        }

        public async Task<CameraPermissionStatus> RequestCameraPermissionAsync(CancellationToken cancellationToken = default)
        {
            if (HasSystemCameraPermission())
            {
                _stateMachine.HandleGranted();
                return _stateMachine.Status;
            }

            if (_pendingRequestTcs != null && !_pendingRequestTcs.Task.IsCompleted)
            {
                using (cancellationToken.Register(() => _pendingRequestTcs?.TrySetCanceled()))
                {
                    return await _pendingRequestTcs.Task;
                }
            }

            _pendingRequestTcs = new TaskCompletionSource<CameraPermissionStatus>();
            _stateMachine.BeginRequest();

#if UNITY_ANDROID && !UNITY_EDITOR
            RequestAndroidPermission();
#elif UNITY_IOS && !UNITY_EDITOR
            _ = RequestIosPermissionAsync();
#else
            ResolveEditorSimulatedPermission();
#endif

            using (cancellationToken.Register(() => _pendingRequestTcs?.TrySetCanceled()))
            {
                return await _pendingRequestTcs.Task;
            }
        }

        public bool OpenApplicationSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                {
                    string packageName = currentActivity.Call<string>("getPackageName");
                    using (var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", packageName, null))
                    using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                    {
                        intent.Call<AndroidJavaObject>("addCategory", "android.intent.category.DEFAULT");
                        intent.Call<AndroidJavaObject>("addFlags", 0x10000000); // FLAG_ACTIVITY_NEW_TASK
                        currentActivity.Call("startActivity", intent);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CameraPermissionManager] Failed to open Android app settings: {ex.Message}");
                return false;
            }
#else
            Debug.Log("[CameraPermissionManager] OpenApplicationSettings invoked outside Android runtime.");
            return false;
#endif
        }

        private bool HasSystemCameraPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Permission.HasUserAuthorizedPermission(Permission.Camera);
#elif UNITY_IOS && !UNITY_EDITOR
            return Application.HasUserAuthorization(UserAuthorization.WebCam);
#else
            return !_simulateDeniedInEditor;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void RequestAndroidPermission()
        {
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ =>
            {
                _stateMachine.HandleGranted();
                _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
            };
            callbacks.PermissionDenied += _ =>
            {
                _stateMachine.HandleDenied(dontAskAgain: false);
                _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
            };
            callbacks.PermissionDeniedAndDontAskAgain += _ =>
            {
                _stateMachine.HandleDenied(dontAskAgain: true);
                _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
            };
            callbacks.PermissionRequestDismissed += _ =>
            {
                _stateMachine.HandleRequestDismissed(Permission.HasUserAuthorizedPermission(Permission.Camera));
                _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
            };

            Permission.RequestUserPermission(Permission.Camera, callbacks);
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        private async Task RequestIosPermissionAsync()
        {
            AsyncOperation op = Application.RequestUserAuthorization(UserAuthorization.WebCam);
            while (!op.isDone)
            {
                await Task.Yield();
            }

            if (Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                _stateMachine.HandleGranted();
            }
            else
            {
                _stateMachine.HandleDenied(dontAskAgain: true);
            }

            _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
        }
#endif

        private void ResolveEditorSimulatedPermission()
        {
            if (!_simulateDeniedInEditor)
            {
                _stateMachine.HandleGranted();
            }
            else
            {
                _stateMachine.HandleDenied(_simulateDontAskAgainInEditor);
            }

            _pendingRequestTcs?.TrySetResult(_stateMachine.Status);
        }

        private void HandleStateMachineStatusChanged(CameraPermissionStatus status)
        {
            StatusChanged?.Invoke(status);
        }
    }
}
