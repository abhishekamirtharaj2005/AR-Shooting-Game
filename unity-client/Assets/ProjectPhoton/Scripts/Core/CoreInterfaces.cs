using System;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Snapshot of weapon and player vitals rendered by the sci-fi HUD.
    /// </summary>
    public struct HudStatusSnapshot
    {
        public string WeaponName;
        public string FireModeLabel;
        public int CurrentAmmo;
        public int MagazineSize;
        public bool IsReloading;
        public float ReloadProgress01;
        public float Health01;
        public float Shield01;
        public int HealthValue;
        public int MaxHealthValue;
        public int ShieldValue;
        public int MaxShieldValue;
        public CameraFeedState CameraState;
    }

    /// <summary>
    /// Platform-agnostic camera permission interface (Android runtime permissions now, iOS AVAuthorization later).
    /// </summary>
    public interface ICameraPermissionService
    {
        CameraPermissionStatus CurrentStatus { get; }
        bool HasPermission { get; }

        event Action<CameraPermissionStatus> StatusChanged;

        CameraPermissionStatus CheckPermissionStatus();
        Task<CameraPermissionStatus> RequestCameraPermissionAsync(CancellationToken cancellationToken = default);
        bool OpenApplicationSettings();
    }

    /// <summary>
    /// Platform-agnostic rear camera and AR background feed provider.
    /// </summary>
    public interface ICameraFeedProvider
    {
        CameraFeedState State { get; }
        CameraFailureReason LastFailureReason { get; }
        string LastErrorMessage { get; }
        bool IsStreaming { get; }

        event Action<CameraFeedState> StateChanged;
        event Action<CameraFailureReason, string> CameraFailed;
        event Action FirstFrameReceived;

        Task<bool> InitializeRearCameraAsync(CancellationToken cancellationToken = default);
        void PauseCamera();
        void ResumeCamera();
        void ShutdownCamera();
    }

    /// <summary>
    /// Unified gameplay input abstraction (on-screen buttons, Unity Input System actions, Editor shortcuts).
    /// </summary>
    public interface IInputService
    {
        bool IsInputEnabled { get; set; }

        event Action FirePressed;
        event Action ReloadPressed;

        void TriggerFire();
        void TriggerReload();
    }

    /// <summary>
    /// Asynchronous scene loading service for Project Photon flow transitions.
    /// </summary>
    public interface ISceneLoader
    {
        string ActiveSceneName { get; }
        bool IsLoading { get; }

        event Action<string> SceneLoadStarted;
        event Action<float> SceneLoadProgress;
        event Action<string> SceneLoadCompleted;

        Task LoadSceneAsync(string sceneName, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// High-level game flow coordinator contract.
    /// </summary>
    public interface IGameStateService
    {
        GameFlowState CurrentFlowState { get; }
        event Action<GameFlowState> FlowStateChanged;

        Task NavigateToSceneAsync(string sceneName);
        Task RetryCameraInitializationAsync();
    }
}
