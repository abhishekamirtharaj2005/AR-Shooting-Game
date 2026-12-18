using System;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// 3. Player profile display showing identity, stats, accuracy, XP bar, and unlocked achievements.
    /// </summary>
    public class PlayerProfileUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text _usernameText;
        [SerializeField] private TMP_Text _displayNameText;
        [SerializeField] private TMP_Text _statsSummaryText;
        [SerializeField] private TMP_Text _achievementsText;
        [SerializeField] private Image _xpBarFill;

        public void RenderProfile(string username, string displayName, int matches, int wins, int kills, int deaths, int shotsFired, int shotsHit, int xp, int xpForNextLevel, string[] unlockedAchievementTitles)
        {
            if (_usernameText != null) _usernameText.text = $"@{username}";
            if (_displayNameText != null) _displayNameText.text = displayName;

            float accuracy = shotsFired > 0 ? Mathf.Clamp(shotsHit / (float)shotsFired * 100f, 0f, 100f) : 0f;
            float kd = deaths > 0 ? kills / (float)deaths : kills;

            if (_statsSummaryText != null)
            {
                _statsSummaryText.text =
                    $"MATCHES: {matches}  |  WINS: {wins}\n" +
                    $"KILLS: {kills}  |  DEATHS: {deaths}  |  K/D: {kd:F2}\n" +
                    $"ACCURACY: {accuracy:F1}%  |  XP: {xp}";
            }

            if (_xpBarFill != null)
            {
                _xpBarFill.fillAmount = xpForNextLevel > 0 ? Mathf.Clamp01((xp % xpForNextLevel) / (float)xpForNextLevel) : 1f;
            }

            if (_achievementsText != null)
            {
                _achievementsText.text = unlockedAchievementTitles != null && unlockedAchievementTitles.Length > 0
                    ? string.Join("\n", unlockedAchievementTitles)
                    : "No achievements unlocked yet.";
            }
        }
    }

    /// <summary>
    /// 4. Matchmaking screen supporting independent Local Wi-Fi / Internet selection and 4/8/16 player presets.
    /// </summary>
    public class MatchmakingUI : MonoBehaviour
    {
        [SerializeField] private Button _localWifiButton;
        [SerializeField] private Button _internetButton;
        [SerializeField] private Button _findMatchButton;
        [SerializeField] private TMP_Text _environmentLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text _playerCapLabel;

        public NetworkEnvironmentMode SelectedEnvironment { get; private set; } = NetworkEnvironmentMode.LocalWifi;
        public int SelectedMaxPlayers { get; private set; } = 4;

        public event Action<NetworkEnvironmentMode, int> FindMatchRequested;

        private void OnEnable()
        {
            if (_localWifiButton != null) _localWifiButton.onClick.AddListener(() => SelectEnvironment(NetworkEnvironmentMode.LocalWifi));
            if (_internetButton != null) _internetButton.onClick.AddListener(() => SelectEnvironment(NetworkEnvironmentMode.Internet));
            if (_findMatchButton != null) _findMatchButton.onClick.AddListener(() => FindMatchRequested?.Invoke(SelectedEnvironment, SelectedMaxPlayers));
            RefreshLabels();
        }

        private void OnDisable()
        {
            if (_localWifiButton != null) _localWifiButton.onClick.RemoveAllListeners();
            if (_internetButton != null) _internetButton.onClick.RemoveAllListeners();
            if (_findMatchButton != null) _findMatchButton.onClick.RemoveAllListeners();
        }

        public void SelectEnvironment(NetworkEnvironmentMode mode)
        {
            SelectedEnvironment = mode;
            RefreshLabels();
        }

        public void SelectMaxPlayersPreset(int preset)
        {
            SelectedMaxPlayers = preset == 16 ? 16 : (preset == 8 ? 8 : 4);
            RefreshLabels();
        }

        public void SetStatus(string status)
        {
            if (_statusLabel != null) _statusLabel.text = status ?? string.Empty;
        }

        private void RefreshLabels()
        {
            if (_environmentLabel != null)
            {
                _environmentLabel.text = SelectedEnvironment == NetworkEnvironmentMode.LocalWifi
                    ? "MODE: LOCAL WI-FI (DEDICATED LAN)"
                    : "MODE: INTERNET (CLOUD DEDICATED)";
            }

            if (_playerCapLabel != null)
            {
                _playerCapLabel.text = $"MAX PLAYERS: {SelectedMaxPlayers}";
            }
        }
    }

    /// <summary>
    /// 5. Private room interface for generating/entering room codes and inspecting connected teams.
    /// </summary>
    public class PrivateRoomUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text _generatedCodeText;
        [SerializeField] private TMP_InputField _joinCodeInput;
        [SerializeField] private Button _createRoomButton;
        [SerializeField] private Button _joinRoomButton;
        [SerializeField] private TMP_Text _rosterText;
        [SerializeField] private TMP_Text _feedbackText;

        public event Action CreateRoomRequested;
        public event Action<string> JoinRoomRequested;

        private void OnEnable()
        {
            if (_createRoomButton != null) _createRoomButton.onClick.AddListener(() => CreateRoomRequested?.Invoke());
            if (_joinRoomButton != null) _joinRoomButton.onClick.AddListener(HandleJoinClicked);
        }

        private void OnDisable()
        {
            if (_createRoomButton != null) _createRoomButton.onClick.RemoveAllListeners();
            if (_joinRoomButton != null) _joinRoomButton.onClick.RemoveAllListeners();
        }

        public void SetRoomCode(string roomCode)
        {
            if (_generatedCodeText != null) _generatedCodeText.text = string.IsNullOrWhiteSpace(roomCode) ? "------" : roomCode.ToUpperInvariant();
        }

        public void SetFeedback(string message)
        {
            if (_feedbackText != null) _feedbackText.text = message ?? string.Empty;
        }

        public void RenderRoster(string formattedRoster)
        {
            if (_rosterText != null) _rosterText.text = formattedRoster ?? string.Empty;
        }

        private void HandleJoinClicked()
        {
            string raw = _joinCodeInput != null ? _joinCodeInput.text : string.Empty;
            if (!RoomCodeGenerator.IsValid(raw))
            {
                SetFeedback("Enter a valid 4-10 character room code.");
                return;
            }

            SetFeedback(string.Empty);
            JoinRoomRequested?.Invoke(RoomCodeGenerator.Normalize(raw));
        }
    }

    /// <summary>
    /// 6. Minimal non-obstructing arena calibration interface rendered over live AR camera feed.
    /// </summary>
    public class ArenaCalibrationUI : MonoBehaviour
    {
        [SerializeField] private Image _progressFill;
        [SerializeField] private TMP_Text _instructionText;
        [SerializeField] private TMP_Text _markerStatusText;
        [SerializeField] private Button _recalibrateButton;
        [SerializeField] private Button _continueButton;

        public event Action RecalibrateClicked;
        public event Action ContinueClicked;

        private void OnEnable()
        {
            if (_recalibrateButton != null) _recalibrateButton.onClick.AddListener(() => RecalibrateClicked?.Invoke());
            if (_continueButton != null) _continueButton.onClick.AddListener(() => ContinueClicked?.Invoke());
        }

        private void OnDisable()
        {
            if (_recalibrateButton != null) _recalibrateButton.onClick.RemoveAllListeners();
            if (_continueButton != null) _continueButton.onClick.RemoveAllListeners();
        }

        public void RenderDiagnostics(TrackingDiagnosticsSnapshot snapshot)
        {
            if (_progressFill != null)
            {
                _progressFill.fillAmount = snapshot.IsCalibrated ? 1f : Mathf.Clamp01(snapshot.CalibrationProgress01);
            }

            if (_instructionText != null)
            {
                _instructionText.text = snapshot.IsCalibrated
                    ? "ARENA COORDINATES LOCKED — READY"
                    : (snapshot.IsLowLight ? "LOW LIGHT: MOVE TO BRIGHTER AREA" : "ALIGN CAMERA WITH FIXED ARENA MARKER");
            }

            if (_markerStatusText != null)
            {
                string id = string.IsNullOrWhiteSpace(snapshot.LastMarkerId) ? "Scanning..." : snapshot.LastMarkerId;
                _markerStatusText.text = $"MARKER: {id}  |  CONF: {snapshot.Confidence01 * 100f:F0}%";
            }

            if (_continueButton != null)
            {
                _continueButton.interactable = snapshot.IsCalibrated;
            }
        }
    }
}
