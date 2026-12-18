using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Monitors connection RTT, jitter, packet loss, and heartbeat staleness in real time,
    /// raising alerts when the connection degrades or times out.
    /// </summary>
    public class ConnectionQualityMonitor : MonoBehaviour, IConnectionQualityService
    {
        [SerializeField] private NetworkConfiguration _networkConfig;
        [SerializeField] private float _sampleIntervalSeconds = 0.5f;

        private ConnectionQualityCore _core;
        private INetworkTransport _transport;
        private float _sampleTimer;
        private int _reconnectAttempt;

        public ConnectionQualitySnapshot CurrentQuality => _core != null ? _core.CurrentQuality : default;

        public event Action<ConnectionQualitySnapshot> QualityUpdated;
        public event Action ConnectionTimedOut;

        private void Awake()
        {
            InitializeCore();
        }

        private void Update()
        {
            if (_transport == null || _transport.ConnectionState != NetworkConnectionState.Connected)
            {
                return;
            }

            _sampleTimer += Time.unscaledDeltaTime;
            if (_sampleTimer < _sampleIntervalSeconds)
            {
                return;
            }

            _sampleTimer = 0f;
            double now = Time.realtimeSinceStartupAsDouble;
            float rtt = _transport.LocalRttMs;
            if (rtt >= 0f)
            {
                _core.RecordRttSample(rtt, now);
            }
            else
            {
                _core.Evaluate(now, _reconnectAttempt);
            }

            if (_core.CurrentQuality.Grade == ConnectionQualityGrade.Lost)
            {
                ConnectionTimedOut?.Invoke();
            }
        }

        public void Configure(NetworkConfiguration config, INetworkTransport transport)
        {
            _networkConfig = config;
            _transport = transport;
            InitializeCore();
        }

        public void SetReconnectAttempt(int attempt)
        {
            _reconnectAttempt = attempt;
            _core?.Evaluate(Time.realtimeSinceStartupAsDouble, _reconnectAttempt);
        }

        public void RecordRttSample(float rttMs, double nowSeconds)
        {
            EnsureCore();
            _core.RecordRttSample(rttMs, nowSeconds);
        }

        public void RecordPacketLoss(bool dropped)
        {
            EnsureCore();
            _core.RecordPacketLoss(dropped);
        }

        public void RecordServerPacketReceived(double nowSeconds)
        {
            EnsureCore();
            _core.RecordServerPacketReceived(nowSeconds);
        }

        private void InitializeCore()
        {
            if (_core != null)
            {
                _core.QualityUpdated -= HandleQualityUpdated;
            }

            float timeout = _networkConfig != null ? _networkConfig.Data.HeartbeatTimeoutSeconds : 6.0f;
            _core = new ConnectionQualityCore(timeout);
            _core.QualityUpdated += HandleQualityUpdated;
        }

        private void EnsureCore()
        {
            if (_core == null)
            {
                InitializeCore();
            }
        }

        private void HandleQualityUpdated(ConnectionQualitySnapshot snapshot)
        {
            QualityUpdated?.Invoke(snapshot);
        }

        private void OnDestroy()
        {
            if (_core != null)
            {
                _core.QualityUpdated -= HandleQualityUpdated;
            }
        }
    }
}
