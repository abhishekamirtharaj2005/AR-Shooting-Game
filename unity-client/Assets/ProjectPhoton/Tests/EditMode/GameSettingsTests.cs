using NUnit.Framework;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using UnityEngine;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class GameSettingsTests
    {
        [Test]
        public void CreateRuntimeDefault_ReturnsValidClampedSettings()
        {
            GameSettings settings = GameSettings.CreateRuntimeDefault();
            Assert.IsNotNull(settings);
            Assert.AreEqual(60, settings.Data.TargetFrameRate);
            Assert.AreEqual(24, settings.Data.MagazineSize);

            Object.DestroyImmediate(settings);
        }

        [Test]
        public void ApplyData_InvokesSettingsChanged_AndClampsValues()
        {
            GameSettings settings = GameSettings.CreateRuntimeDefault();
            bool eventRaised = false;
            settings.SettingsChanged += () => eventRaised = true;

            settings.ApplyData(new GameSettingsData
            {
                TargetFrameRate = 500,
                MagazineSize = 0
            });

            Assert.IsTrue(eventRaised);
            Assert.AreEqual(120, settings.Data.TargetFrameRate);
            Assert.AreEqual(1, settings.Data.MagazineSize);

            Object.DestroyImmediate(settings);
        }
    }
}
