namespace ProjectPhoton.Core
{
    /// <summary>
    /// High-level application lifecycle states managed by the game coordinator.
    /// </summary>
    public enum GameFlowState
    {
        Bootstrapping = 0,
        RequestingPermission = 1,
        PermissionBlocked = 2,
        InitializingCamera = 3,
        CameraFailed = 4,
        MainMenu = 5,
        ArenaCalibration = 6,
        Gameplay = 7,
        Paused = 8,
        Results = 9
    }

    /// <summary>
    /// Platform-agnostic camera authorization status (Android Runtime Permissions / future iOS AVCapture).
    /// </summary>
    public enum CameraPermissionStatus
    {
        Unknown = 0,
        Checking = 1,
        Granted = 2,
        Denied = 3,
        DeniedPermanently = 4
    }

    /// <summary>
    /// Lifecycle states for the rear AR camera feed.
    /// </summary>
    public enum CameraFeedState
    {
        Uninitialized = 0,
        CheckingAvailability = 1,
        NeedsARSoftwareInstall = 2,
        Unsupported = 3,
        Initializing = 4,
        Streaming = 5,
        Paused = 6,
        Failed = 7
    }

    /// <summary>
    /// Categorized camera initialization or runtime failure reasons for user-facing diagnostics.
    /// </summary>
    public enum CameraFailureReason
    {
        None = 0,
        PermissionDenied = 1,
        DeviceUnsupported = 2,
        SoftwareInstallRequired = 3,
        NoRearCameraFound = 4,
        InitializationTimeout = 5,
        SessionError = 6,
        SubsystemUnavailable = 7
    }

    /// <summary>
    /// Preferred URP camera background render stage mapped to ARCameraManager.requestedBackgroundRenderingMode.
    /// </summary>
    public enum CameraRenderOrderPreference
    {
        BeforeOpaques = 0,
        AfterOpaques = 1,
        PlatformDefault = 2
    }
}
