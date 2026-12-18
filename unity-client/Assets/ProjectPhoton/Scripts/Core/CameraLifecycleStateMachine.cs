using System;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Pure-C# state machine for AR rear-camera lifecycle, initialization timeout, and pause/resume recovery.
    /// </summary>
    public sealed class CameraLifecycleStateMachine
    {
        private readonly float _initTimeoutSeconds;
        private float _elapsedInitSeconds;
        private bool _wasStreamingBeforePause;

        public CameraFeedState State { get; private set; } = CameraFeedState.Uninitialized;
        public CameraFailureReason FailureReason { get; private set; } = CameraFailureReason.None;
        public string ErrorMessage { get; private set; } = string.Empty;
        public bool IsStreaming => State == CameraFeedState.Streaming;

        public event Action<CameraFeedState> StateChanged;
        public event Action<CameraFailureReason, string> Failed;

        public CameraLifecycleStateMachine(float initTimeoutSeconds = 12.0f)
        {
            _initTimeoutSeconds = initTimeoutSeconds < 1.0f ? 1.0f : initTimeoutSeconds;
        }

        public void BeginAvailabilityCheck()
        {
            FailureReason = CameraFailureReason.None;
            ErrorMessage = string.Empty;
            _elapsedInitSeconds = 0f;
            _wasStreamingBeforePause = false;
            TransitionTo(CameraFeedState.CheckingAvailability);
        }

        public void MarkNeedsSoftwareInstall(string message = "Google Play Services for AR update required.")
        {
            FailureReason = CameraFailureReason.SoftwareInstallRequired;
            ErrorMessage = message;
            TransitionTo(CameraFeedState.NeedsARSoftwareInstall);
        }

        public void MarkUnsupported(string message = "This device does not support ARCore rear-camera tracking.")
        {
            SetFailure(CameraFailureReason.DeviceUnsupported, message, CameraFeedState.Unsupported);
        }

        public void BeginInitializingRearCamera()
        {
            FailureReason = CameraFailureReason.None;
            ErrorMessage = string.Empty;
            _elapsedInitSeconds = 0f;
            TransitionTo(CameraFeedState.Initializing);
        }

        public void MarkFirstFrameReceived()
        {
            if (State == CameraFeedState.Paused || State == CameraFeedState.Failed || State == CameraFeedState.Unsupported)
            {
                return;
            }

            _elapsedInitSeconds = 0f;
            FailureReason = CameraFailureReason.None;
            ErrorMessage = string.Empty;
            TransitionTo(CameraFeedState.Streaming);
        }

        public void MarkFailure(CameraFailureReason reason, string message)
        {
            SetFailure(reason, message, CameraFeedState.Failed);
        }

        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
            {
                return;
            }

            if (State == CameraFeedState.Initializing || State == CameraFeedState.CheckingAvailability)
            {
                _elapsedInitSeconds += deltaSeconds;
                if (_elapsedInitSeconds >= _initTimeoutSeconds)
                {
                    SetFailure(
                        CameraFailureReason.InitializationTimeout,
                        "Camera initialization timed out. Ensure no other app is locking the rear camera.",
                        CameraFeedState.Failed);
                }
            }
        }

        public bool HandleApplicationPause(bool isPaused)
        {
            if (isPaused)
            {
                if (State == CameraFeedState.Streaming || State == CameraFeedState.Initializing)
                {
                    _wasStreamingBeforePause = true;
                    TransitionTo(CameraFeedState.Paused);
                    return true;
                }

                return false;
            }

            if (State == CameraFeedState.Paused && _wasStreamingBeforePause)
            {
                _wasStreamingBeforePause = false;
                _elapsedInitSeconds = 0f;
                TransitionTo(CameraFeedState.Initializing);
                return true;
            }

            return false;
        }

        public void Reset()
        {
            _elapsedInitSeconds = 0f;
            _wasStreamingBeforePause = false;
            FailureReason = CameraFailureReason.None;
            ErrorMessage = string.Empty;
            TransitionTo(CameraFeedState.Uninitialized);
        }

        private void SetFailure(CameraFailureReason reason, string message, CameraFeedState targetState)
        {
            FailureReason = reason;
            ErrorMessage = string.IsNullOrWhiteSpace(message) ? reason.ToString() : message;
            TransitionTo(targetState);
            Failed?.Invoke(FailureReason, ErrorMessage);
        }

        private void TransitionTo(CameraFeedState nextState)
        {
            if (State == nextState)
            {
                return;
            }

            State = nextState;
            StateChanged?.Invoke(State);
        }
    }
}
