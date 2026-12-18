using System.Collections.Generic;
using NUnit.Framework;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Core.UI;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone6VisualCoreTests
    {
        [Test]
        public void AccessibilitySettings_ClampsBounds_AndBoostsOutdoorAlpha()
        {
            var data = new AccessibilitySettingsData
            {
                BrightnessBoost = 5.0f,
                UiScale = 0.2f,
                MasterVolume = -1.0f,
                HighContrastOutdoorMode = true
            };
            data.ValidateAndClamp();

            Assert.AreEqual(1.4f, data.BrightnessBoost, 0.001f);
            Assert.AreEqual(0.8f, data.UiScale, 0.001f);
            Assert.AreEqual(0.0f, data.MasterVolume, 0.001f);

            float outdoorAlpha = data.ComputeEffectivePanelAlpha(0.65f);
            Assert.IsTrue(outdoorAlpha > 0.80f);
        }

        [Test]
        public void KillFeedBuffer_CapsEntries_AndExpiresOldOnes()
        {
            var feed = new KillFeedBuffer(maxEntries: 3, entryLifetimeSeconds: 5.0f);
            feed.Push(new KillFeedEntry { Id = "1", KillerName = "A", VictimName = "B", TimestampSeconds = 1.0 });
            feed.Push(new KillFeedEntry { Id = "2", KillerName = "C", VictimName = "D", TimestampSeconds = 2.0 });
            feed.Push(new KillFeedEntry { Id = "3", KillerName = "E", VictimName = "F", TimestampSeconds = 3.0 });
            feed.Push(new KillFeedEntry { Id = "4", KillerName = "G", VictimName = "H", TimestampSeconds = 4.0 });

            Assert.AreEqual(3, feed.Entries.Count);
            Assert.AreEqual("4", feed.Entries[0].Id);

            Assert.IsTrue(feed.PruneExpired(7.5)); // entries <= 2.5 pruned (id "2")
            Assert.AreEqual(2, feed.Entries.Count);
        }

        [Test]
        public void SpatialIndicatorMath_ProjectsFrontOnScreen_AndClampsBehindTargetsToEdge()
        {
            SpatialIndicatorResult front = SpatialIndicatorMath.ProjectTarget(new Vec3(0f, 0f, 5f), 68f, 42f, 0.08f);
            Assert.IsTrue(front.IsInFront);
            Assert.IsTrue(front.IsOnScreen);
            Assert.AreEqual(0.5f, front.ViewportX, 0.01f);
            Assert.AreEqual(0.5f, front.ViewportY, 0.01f);
            Assert.AreEqual(5.0f, front.DistanceMeters, 0.01f);

            SpatialIndicatorResult behindRight = SpatialIndicatorMath.ProjectTarget(new Vec3(2f, 0f, -5f), 68f, 42f, 0.08f);
            Assert.IsFalse(behindRight.IsInFront);
            Assert.IsFalse(behindRight.IsOnScreen);
            Assert.IsTrue(behindRight.ViewportX <= 0.921f && behindRight.ViewportX >= 0.079f);
        }

        [Test]
        public void ScoreboardSorter_RanksAndComputesAccuracySafely()
        {
            List<ScoreboardRowData> sorted = ScoreboardSorter.SortAndRank(new[]
            {
                new ScoreboardRowData { PlayerId = "p1", DisplayName = "Bravo", Kills = 3, Deaths = 2, ShotsFired = 0, ShotsHit = 0 },
                new ScoreboardRowData { PlayerId = "p2", DisplayName = "Alpha", Kills = 5, Deaths = 1, ShotsFired = 10, ShotsHit = 6 },
                new ScoreboardRowData { PlayerId = "p3", DisplayName = "Echo", Kills = 5, Deaths = 0, ShotsFired = 8, ShotsHit = 4 },
            });

            Assert.AreEqual("Echo", sorted[0].DisplayName);
            Assert.AreEqual(1, sorted[0].Rank);
            Assert.AreEqual(50f, sorted[0].AccuracyPercent, 0.01f);

            Assert.AreEqual("Alpha", sorted[1].DisplayName);
            Assert.AreEqual(60f, sorted[1].AccuracyPercent, 0.01f);

            Assert.AreEqual(0f, sorted[2].AccuracyPercent, 0.01f);
        }

        [Test]
        public void GenericObjectPool_ReusesInstances_AndBlocksDoubleReturn()
        {
            var pool = new GenericObjectPool<object>(() => new object(), initialCount: 2, maxPoolSize: 3);
            Assert.AreEqual(2, pool.AvailableCount);
            Assert.AreEqual(2, pool.TotalCreatedCount);

            object a = pool.Rent();
            object b = pool.Rent();
            Assert.AreEqual(0, pool.AvailableCount);

            Assert.IsTrue(pool.Return(a));
            Assert.IsFalse(pool.Return(a)); // double-return blocked!
            Assert.IsTrue(pool.Return(b));
            Assert.AreEqual(2, pool.AvailableCount);
            Assert.AreEqual(2, pool.TotalCreatedCount); // zero extra allocations!
        }
    }
}
