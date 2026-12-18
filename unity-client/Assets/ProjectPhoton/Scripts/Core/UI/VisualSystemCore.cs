using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.UI
{
    /// <summary>
    /// Canonical Project Photon sci-fi design palette constants.
    /// </summary>
    public static class PhotonColorPalette
    {
        public const string DarkBaseHex = "#060D1A";
        public const string ElectricCyanHex = "#0CE0FF";
        public const string NeonBlueHex = "#2B9BFF";
        public const string VioletHex = "#9C5CFF";
        public const string CombatAlertRedHex = "#FF3B4D";
        public const string ShieldBlueHex = "#33C2FF";
        public const string HealthGreenHex = "#2BF28F";
        public const string WarningAmberHex = "#FFB82E";
    }

    /// <summary>
    /// Configurable accessibility and outdoor readability settings.
    /// </summary>
    [Serializable]
    public class AccessibilitySettingsData
    {
        public float BrightnessBoost = 1.0f; // 0.6..1.4
        public float UiScale = 1.0f;         // 0.8..1.3
        public float MasterVolume = 0.8f;    // 0.0..1.0
        public bool SoundEnabled = true;
        public bool HapticsEnabled = true;
        public bool HighContrastOutdoorMode = false;

        public void ValidateAndClamp()
        {
            BrightnessBoost = ClampFloat(BrightnessBoost, 0.6f, 1.4f);
            UiScale = ClampFloat(UiScale, 0.8f, 1.3f);
            MasterVolume = ClampFloat(MasterVolume, 0.0f, 1.0f);
        }

        /// <summary>
        /// Computes translucent panel backdrop alpha boosted automatically in high-contrast outdoor mode.
        /// </summary>
        public float ComputeEffectivePanelAlpha(float baseAlpha = 0.65f)
        {
            float clampedBase = ClampFloat(baseAlpha, 0.1f, 0.95f);
            return HighContrastOutdoorMode ? Math.Min(0.92f, clampedBase + 0.22f) : clampedBase;
        }

        private static float ClampFloat(float v, float min, float max) =>
            float.IsNaN(v) || v < min ? min : (v > max ? max : v);
    }

    public struct KillFeedEntry
    {
        public string Id;
        public string KillerName;
        public string VictimName;
        public string WeaponName;
        public bool IsHeadshot;
        public double TimestampSeconds;
    }

    /// <summary>
    /// Bounded rolling kill-feed queue with deterministic expiry.
    /// </summary>
    public sealed class KillFeedBuffer
    {
        private readonly List<KillFeedEntry> _entries = new List<KillFeedEntry>(8);
        private readonly int _maxEntries;
        private readonly float _entryLifetimeSeconds;

        public IReadOnlyList<KillFeedEntry> Entries => _entries;

        public KillFeedBuffer(int maxEntries = 4, float entryLifetimeSeconds = 5.0f)
        {
            _maxEntries = Math.Max(1, maxEntries);
            _entryLifetimeSeconds = Math.Max(1.0f, entryLifetimeSeconds);
        }

        public void Push(KillFeedEntry entry)
        {
            _entries.Insert(0, entry);
            while (_entries.Count > _maxEntries)
            {
                _entries.RemoveAt(_entries.Count - 1);
            }
        }

        public bool PruneExpired(double nowSeconds)
        {
            int before = _entries.Count;
            _entries.RemoveAll(e => nowSeconds - e.TimestampSeconds >= _entryLifetimeSeconds);
            return _entries.Count != before;
        }

        public void Clear() => _entries.Clear();
    }

    public struct SpatialIndicatorResult
    {
        public bool IsInFront;
        public bool IsOnScreen;
        public float ViewportX;
        public float ViewportY;
        public float EdgeAngleDegrees;
        public float DistanceMeters;
    }

    /// <summary>
    /// Pure-C# projection math placing spatial opponent lock-on indicators on-screen or clamped
    /// to safe-area screen edges with directional arrow rotation.
    /// </summary>
    public static class SpatialIndicatorMath
    {
        public static SpatialIndicatorResult ProjectTarget(
            Vec3 targetPositionLocalToCamera,
            float horizontalFovDegrees,
            float verticalFovDegrees,
            float edgePadding = 0.08f)
        {
            float dist = targetPositionLocalToCamera.Magnitude;
            if (!targetPositionLocalToCamera.IsFinite || dist < 0.001f)
            {
                return new SpatialIndicatorResult { IsInFront = false, IsOnScreen = false, ViewportX = 0.5f, ViewportY = 0.5f };
            }

            float pad = Math.Max(0.02f, Math.Min(0.25f, edgePadding));
            bool inFront = targetPositionLocalToCamera.Z > 0.05f;

            float halfTanH = (float)Math.Tan(Math.Max(10f, Math.Min(160f, horizontalFovDegrees)) * 0.5 * Math.PI / 180.0);
            float halfTanV = (float)Math.Tan(Math.Max(10f, Math.Min(160f, verticalFovDegrees)) * 0.5 * Math.PI / 180.0);

            float zRef = Math.Max(0.05f, Math.Abs(targetPositionLocalToCamera.Z));
            float ndcX = targetPositionLocalToCamera.X / (zRef * halfTanH);
            float ndcY = targetPositionLocalToCamera.Y / (zRef * halfTanV);

            if (!inFront)
            {
                // Flip off-screen behind targets so arrow points toward the direction player should turn.
                ndcX = -ndcX;
                ndcY = -ndcY;
            }

            float vx = 0.5f + ndcX * 0.5f;
            float vy = 0.5f + ndcY * 0.5f;
            bool onScreen = inFront && vx >= pad && vx <= 1f - pad && vy >= pad && vy <= 1f - pad;

            float clampedX = vx;
            float clampedY = vy;
            if (!onScreen)
            {
                float dx = vx - 0.5f;
                float dy = vy - 0.5f;
                if (Math.Abs(dx) < 1e-4f && Math.Abs(dy) < 1e-4f)
                {
                    dx = 1f;
                }

                float maxExtent = 0.5f - pad;
                float scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
                clampedX = 0.5f + (dx / scale) * maxExtent;
                clampedY = 0.5f + (dy / scale) * maxExtent;
            }

            float angleDeg = (float)(Math.Atan2(clampedY - 0.5f, clampedX - 0.5f) * (180.0 / Math.PI));

            return new SpatialIndicatorResult
            {
                IsInFront = inFront,
                IsOnScreen = onScreen,
                ViewportX = Clamp01(clampedX),
                ViewportY = Clamp01(clampedY),
                EdgeAngleDegrees = angleDeg,
                DistanceMeters = dist
            };
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public struct ScoreboardRowData
    {
        public int Rank;
        public string PlayerId;
        public string DisplayName;
        public string TeamLabel;
        public int Kills;
        public int Deaths;
        public int ShotsFired;
        public int ShotsHit;
        public int DamageDealt;
        public bool IsConnected;
        public float AccuracyPercent;
    }

    public static class ScoreboardSorter
    {
        public static List<ScoreboardRowData> SortAndRank(IEnumerable<ScoreboardRowData> rows)
        {
            var list = new List<ScoreboardRowData>();
            if (rows != null)
            {
                foreach (ScoreboardRowData r in rows)
                {
                    ScoreboardRowData copy = r;
                    copy.AccuracyPercent = r.ShotsFired > 0
                        ? (float)Math.Min(100.0, (double)r.ShotsHit / r.ShotsFired * 100.0)
                        : 0f;
                    list.Add(copy);
                }
            }

            list.Sort((a, b) =>
            {
                int cmp = b.Kills.CompareTo(a.Kills);
                if (cmp != 0) return cmp;
                cmp = a.Deaths.CompareTo(b.Deaths);
                if (cmp != 0) return cmp;
                cmp = b.DamageDealt.CompareTo(a.DamageDealt);
                if (cmp != 0) return cmp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            for (int i = 0; i < list.Count; i++)
            {
                ScoreboardRowData row = list[i];
                row.Rank = i + 1;
                list[i] = row;
            }

            return list;
        }
    }

    /// <summary>
    /// Bounded, double-return-safe generic object pool eliminating GC spikes from frequent VFX spawning.
    /// </summary>
    public sealed class GenericObjectPool<T> where T : class
    {
        private readonly Func<T> _factory;
        private readonly Action<T> _onRent;
        private readonly Action<T> _onReturn;
        private readonly Stack<T> _available = new Stack<T>();
        private readonly HashSet<T> _inPool = new HashSet<T>();
        private readonly int _maxPoolSize;

        public int AvailableCount => _available.Count;
        public int TotalCreatedCount { get; private set; }
        public int MaxPoolSize => _maxPoolSize;

        public GenericObjectPool(
            Func<T> factory,
            int initialCount = 0,
            int maxPoolSize = 32,
            Action<T> onRent = null,
            Action<T> onReturn = null)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _maxPoolSize = Math.Max(1, maxPoolSize);
            _onRent = onRent;
            _onReturn = onReturn;

            int prewarm = Math.Min(_maxPoolSize, Math.Max(0, initialCount));
            for (int i = 0; i < prewarm; i++)
            {
                T item = CreateItem();
                _onReturn?.Invoke(item);
                _available.Push(item);
                _inPool.Add(item);
            }
        }

        public T Rent()
        {
            T item;
            if (_available.Count > 0)
            {
                item = _available.Pop();
                _inPool.Remove(item);
            }
            else
            {
                item = CreateItem();
            }

            _onRent?.Invoke(item);
            return item;
        }

        public bool Return(T item)
        {
            if (item == null || _inPool.Contains(item))
            {
                return false;
            }

            _onReturn?.Invoke(item);

            if (_available.Count >= _maxPoolSize)
            {
                return false;
            }

            _available.Push(item);
            _inPool.Add(item);
            return true;
        }

        private T CreateItem()
        {
            TotalCreatedCount++;
            return _factory();
        }
    }
}
