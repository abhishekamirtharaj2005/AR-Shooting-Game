using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core.Performance
{
    public enum DevicePerformanceTier
    {
        Unsupported = 0,
        Low = 1,
        Balanced = 2,
        High = 3
    }

    public enum ArSupportStatus
    {
        Unknown = 0,
        SupportedInstalled = 1,
        SupportedNeedsInstall = 2,
        UnsupportedDevice = 3
    }

    public enum ThermalStatusLevel
    {
        Nominal = 0,
        Moderate = 1,
        Severe = 2,
        Critical = 3
    }

    public struct DeviceCapabilityProfile
    {
        public ArSupportStatus ArSupport;
        public int SystemMemoryMb;
        public int CpuCoreCount;
        public int ScreenWidth;
        public int ScreenHeight;
        public float ScreenDpi;
        public bool HasRearCamera;
        public bool HasGyroscope;
        public float BatteryLevel01; // 0..1, or -1 if unknown
        public bool IsCharging;
        public ThermalStatusLevel ThermalStatus;
    }

    public struct DeviceCompatibilityResult
    {
        public bool CanRunArMatch;
        public DevicePerformanceTier InitialTier;
        public string UserMessage;
        public string TechnicalReason;
    }

    public struct QualityProfileData
    {
        public DevicePerformanceTier Tier;
        public int TargetFrameRate;
        public float UrpRenderScale;
        public int PoseSyncHz;
        public float MarkerDetectionIntervalSeconds;
        public int VfxPoolCapacityPerType;
        public bool EnableShadows;
        public bool EnableAntiAliasing;
        public int MaxSimultaneousTargetIndicators;

        public static QualityProfileData ForTier(DevicePerformanceTier tier)
        {
            return tier switch
            {
                DevicePerformanceTier.High => new QualityProfileData
                {
                    Tier = tier,
                    TargetFrameRate = 60,
                    UrpRenderScale = 1.0f,
                    PoseSyncHz = 20,
                    MarkerDetectionIntervalSeconds = 0.25f,
                    VfxPoolCapacityPerType = 24,
                    EnableShadows = false, // AR camera feed stays crisp without costly mobile shadows
                    EnableAntiAliasing = false,
                    MaxSimultaneousTargetIndicators = 16
                },
                DevicePerformanceTier.Balanced => new QualityProfileData
                {
                    Tier = tier,
                    TargetFrameRate = 60,
                    UrpRenderScale = 0.85f,
                    PoseSyncHz = 18,
                    MarkerDetectionIntervalSeconds = 0.35f,
                    VfxPoolCapacityPerType = 16,
                    EnableShadows = false,
                    EnableAntiAliasing = false,
                    MaxSimultaneousTargetIndicators = 12
                },
                DevicePerformanceTier.Low => new QualityProfileData
                {
                    Tier = tier,
                    TargetFrameRate = 30,
                    UrpRenderScale = 0.72f,
                    PoseSyncHz = 15,
                    MarkerDetectionIntervalSeconds = 0.50f,
                    VfxPoolCapacityPerType = 10,
                    EnableShadows = false,
                    EnableAntiAliasing = false,
                    MaxSimultaneousTargetIndicators = 8
                },
                _ => new QualityProfileData
                {
                    Tier = DevicePerformanceTier.Unsupported,
                    TargetFrameRate = 30,
                    UrpRenderScale = 0.70f,
                    PoseSyncHz = 15,
                    MarkerDetectionIntervalSeconds = 1.0f,
                    VfxPoolCapacityPerType = 0,
                    EnableShadows = false,
                    EnableAntiAliasing = false,
                    MaxSimultaneousTargetIndicators = 0
                }
            };
        }
    }

    public static class UnsupportedDevicePolicy
    {
        public const int MinRequiredRamMb = 2560;
        public const int BalancedRamMb = 4096;
        public const int HighRamMb = 6144;

        public static DeviceCompatibilityResult Evaluate(DeviceCapabilityProfile profile)
        {
            if (!profile.HasRearCamera)
            {
                return new DeviceCompatibilityResult
                {
                    CanRunArMatch = false,
                    InitialTier = DevicePerformanceTier.Unsupported,
                    UserMessage = "A rear-facing camera is required to play Project Photon.",
                    TechnicalReason = "No rear camera detected."
                };
            }

            if (profile.ArSupport == ArSupportStatus.UnsupportedDevice)
            {
                return new DeviceCompatibilityResult
                {
                    CanRunArMatch = false,
                    InitialTier = DevicePerformanceTier.Unsupported,
                    UserMessage = "This Android device does not support Google ARCore.",
                    TechnicalReason = "ARCore capability check returned UnsupportedDevice."
                };
            }

            if (profile.SystemMemoryMb > 0 && profile.SystemMemoryMb < MinRequiredRamMb)
            {
                return new DeviceCompatibilityResult
                {
                    CanRunArMatch = false,
                    InitialTier = DevicePerformanceTier.Unsupported,
                    UserMessage = "This device has insufficient memory for stable multiplayer AR tracking.",
                    TechnicalReason = $"System RAM ({profile.SystemMemoryMb} MB) below minimum ({MinRequiredRamMb} MB)."
                };
            }

            if (profile.ArSupport == ArSupportStatus.SupportedNeedsInstall)
            {
                return new DeviceCompatibilityResult
                {
                    CanRunArMatch = false,
                    InitialTier = DevicePerformanceTier.Balanced,
                    UserMessage = "Please install or update Google Play Services for AR (ARCore) before starting a match.",
                    TechnicalReason = "ARCore runtime needs install or update."
                };
            }

            if (!profile.HasGyroscope)
            {
                return new DeviceCompatibilityResult
                {
                    CanRunArMatch = false,
                    InitialTier = DevicePerformanceTier.Unsupported,
                    UserMessage = "A gyroscope sensor is required for hybrid AR aiming.",
                    TechnicalReason = "Device lacks gyroscope sensor."
                };
            }

            DevicePerformanceTier tier;
            if (profile.SystemMemoryMb >= HighRamMb && profile.CpuCoreCount >= 8)
            {
                tier = DevicePerformanceTier.High;
            }
            else if (profile.SystemMemoryMb >= BalancedRamMb && profile.CpuCoreCount >= 6)
            {
                tier = DevicePerformanceTier.Balanced;
            }
            else
            {
                tier = DevicePerformanceTier.Low;
            }

            return new DeviceCompatibilityResult
            {
                CanRunArMatch = true,
                InitialTier = tier,
                UserMessage = "Device compatible with Project Photon AR.",
                TechnicalReason = $"Tier={tier}, RAM={profile.SystemMemoryMb}MB, Cores={profile.CpuCoreCount}."
            };
        }
    }

    /// <summary>
    /// Hysteresis-guarded adaptive battery & thermal governor preventing rapid quality flapping
    /// while controlling device temperature, GPU cost, and battery drain during outdoor AR matches.
    /// </summary>
    public sealed class ThermalAndBatteryGovernor
    {
        private readonly DevicePerformanceTier _baselineTier;
        private readonly double _stepUpCooldownSeconds;
        private double _lastStepChangeTime = -999.0;

        public DevicePerformanceTier CurrentTier { get; private set; }
        public QualityProfileData CurrentProfile => QualityProfileData.ForTier(CurrentTier);

        public ThermalAndBatteryGovernor(DevicePerformanceTier baselineTier, double stepUpCooldownSeconds = 15.0)
        {
            _baselineTier = baselineTier == DevicePerformanceTier.Unsupported
                ? DevicePerformanceTier.Low
                : baselineTier;
            CurrentTier = _baselineTier;
            _stepUpCooldownSeconds = Math.Max(5.0, stepUpCooldownSeconds);
        }

        public bool UpdateConditions(
            ThermalStatusLevel thermal,
            float batteryLevel01,
            bool isCharging,
            double nowSeconds)
        {
            DevicePerformanceTier target = _baselineTier;

            if (thermal >= ThermalStatusLevel.Critical)
            {
                target = DevicePerformanceTier.Low;
            }
            else if (thermal == ThermalStatusLevel.Severe)
            {
                target = (DevicePerformanceTier)Math.Max((int)DevicePerformanceTier.Low, (int)_baselineTier - 1);
            }
            else if (!isCharging && batteryLevel01 >= 0f && batteryLevel01 <= 0.15f)
            {
                target = DevicePerformanceTier.Low;
            }
            else if (!isCharging && batteryLevel01 >= 0f && batteryLevel01 <= 0.25f)
            {
                target = (DevicePerformanceTier)Math.Max((int)DevicePerformanceTier.Low, (int)_baselineTier - 1);
            }

            if (target == CurrentTier)
            {
                return false;
            }

            // Step down immediately to protect device thermals/battery; step up only after cooldown hysteresis.
            if (target < CurrentTier)
            {
                CurrentTier = target;
                _lastStepChangeTime = nowSeconds;
                return true;
            }

            if (nowSeconds - _lastStepChangeTime >= _stepUpCooldownSeconds)
            {
                CurrentTier = (DevicePerformanceTier)((int)CurrentTier + 1);
                _lastStepChangeTime = nowSeconds;
                return true;
            }

            return false;
        }
    }

    public struct BandwidthEstimate
    {
        public int PlayerCount;
        public int PoseSyncHz;
        public float PerClientDownlinkKbps;
        public float PerClientUplinkKbps;
        public float ServerTotalEgressKbps;
    }

    public static class NetworkBandwidthBudgetCalculator
    {
        // Compact quantized pose update + UDP/Fusion header overhead
        public const int PosePayloadBytes = 40;
        public const int UdpHeaderBytes = 28;
        public const int CombatEventAverageBytes = 64;
        public const float ExpectedCombatEventsPerSecondPerPlayer = 1.5f;

        public static BandwidthEstimate Estimate(int playerCount, int poseSyncHz)
        {
            int players = Math.Max(2, Math.Min(16, playerCount));
            int hz = Math.Max(10, Math.Min(30, poseSyncHz));

            float posePacketBits = (PosePayloadBytes + UdpHeaderBytes) * 8f;
            float eventBitsPerPlayer = (CombatEventAverageBytes + UdpHeaderBytes) * 8f * ExpectedCombatEventsPerSecondPerPlayer;

            float uplinkBps = hz * posePacketBits + eventBitsPerPlayer;
            float downlinkBps = (players - 1) * (hz * posePacketBits + eventBitsPerPlayer);
            float serverEgressBps = players * downlinkBps;

            return new BandwidthEstimate
            {
                PlayerCount = players,
                PoseSyncHz = hz,
                PerClientUplinkKbps = uplinkBps / 1000f,
                PerClientDownlinkKbps = downlinkBps / 1000f,
                ServerTotalEgressKbps = serverEgressBps / 1000f
            };
        }
    }

    /// <summary>
    /// Deterministic pure-C# packet loss, latency, jitter, and reordering simulator
    /// used in automated networking stress tests (no OS sockets required).
    /// </summary>
    public sealed class DeterministicNetworkChannel<T>
    {
        private readonly struct InFlightPacket
        {
            public readonly double DeliverAt;
            public readonly T Payload;

            public InFlightPacket(double deliverAt, T payload)
            {
                DeliverAt = deliverAt;
                Payload = payload;
            }
        }

        private readonly List<InFlightPacket> _queue = new List<InFlightPacket>();
        private readonly Random _rng;
        public float PacketLossRate { get; set; }
        public double BaseLatencySeconds { get; set; }
        public double MaxJitterSeconds { get; set; }
        public int TotalSent { get; private set; }
        public int TotalDropped { get; private set; }

        public DeterministicNetworkChannel(
            float packetLossRate,
            double baseLatencySeconds,
            double maxJitterSeconds,
            int seed = 1337)
        {
            PacketLossRate = Math.Max(0f, Math.Min(0.95f, packetLossRate));
            BaseLatencySeconds = Math.Max(0.0, baseLatencySeconds);
            MaxJitterSeconds = Math.Max(0.0, maxJitterSeconds);
            _rng = new Random(seed);
        }

        public bool Enqueue(T payload, double sendTimeSeconds)
        {
            TotalSent++;
            if (_rng.NextDouble() < PacketLossRate)
            {
                TotalDropped++;
                return false;
            }

            double jitter = (_rng.NextDouble() * 2.0 - 1.0) * MaxJitterSeconds;
            double deliverAt = Math.Max(sendTimeSeconds, sendTimeSeconds + BaseLatencySeconds + jitter);
            _queue.Add(new InFlightPacket(deliverAt, payload));
            return true;
        }

        public List<T> DrainReady(double nowSeconds)
        {
            var ready = new List<T>();
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_queue[i].DeliverAt <= nowSeconds)
                {
                    ready.Add(_queue[i].Payload);
                    _queue.RemoveAt(i);
                }
            }
            return ready;
        }
    }
}
