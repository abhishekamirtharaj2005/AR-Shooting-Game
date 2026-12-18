using System;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Pure-C# state machine governing camera permission lifecycle and denial recovery.
    /// </summary>
    public sealed class CameraPermissionStateMachine
    {
        public CameraPermissionStatus Status { get; private set; }
        public int DenialCount { get; private set; }
        public bool ShouldShowSettingsPrompt => Status == CameraPermissionStatus.DeniedPermanently;

        public event Action<CameraPermissionStatus> StatusChanged;

        public CameraPermissionStateMachine(CameraPermissionStatus initialStatus = CameraPermissionStatus.Unknown)
        {
            Status = initialStatus;
        }

        public void SyncSystemStatus(bool isGranted)
        {
            if (isGranted)
            {
                TransitionTo(CameraPermissionStatus.Granted);
                return;
            }

            // Preserve DeniedPermanently if user still has not granted access in OS settings.
            if (Status == CameraPermissionStatus.DeniedPermanently)
            {
                return;
            }

            TransitionTo(Status == CameraPermissionStatus.Unknown
                ? CameraPermissionStatus.Unknown
                : CameraPermissionStatus.Denied);
        }

        public void BeginRequest()
        {
            if (Status == CameraPermissionStatus.Granted)
            {
                return;
            }

            TransitionTo(CameraPermissionStatus.Checking);
        }

        public void HandleGranted()
        {
            DenialCount = 0;
            TransitionTo(CameraPermissionStatus.Granted);
        }

        public void HandleDenied(bool dontAskAgain)
        {
            DenialCount++;
            if (dontAskAgain)
            {
                TransitionTo(CameraPermissionStatus.DeniedPermanently);
            }
            else
            {
                TransitionTo(CameraPermissionStatus.Denied);
            }
        }

        public void HandleRequestDismissed(bool isCurrentlyGranted)
        {
            if (isCurrentlyGranted)
            {
                HandleGranted();
            }
            else
            {
                // Treat an explicit prompt dismissal without granting as a soft denial so the user gets a retry UI.
                HandleDenied(dontAskAgain: false);
            }
        }

        public void HandleApplicationResumed(bool isNowGranted)
        {
            if (isNowGranted)
            {
                HandleGranted();
            }
        }

        private void TransitionTo(CameraPermissionStatus nextStatus)
        {
            if (Status == nextStatus)
            {
                return;
            }

            Status = nextStatus;
            StatusChanged?.Invoke(Status);
        }
    }
}
