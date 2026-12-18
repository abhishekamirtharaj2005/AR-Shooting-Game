using System;
using System.Collections;
using NUnit.Framework;
using ProjectPhoton.Combat;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Input;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectPhoton.Tests.PlayMode
{
    public class Milestone4CombatIntegrationTests
    {
        private sealed class FakeTrackingService : IARTrackingService
        {
            public TrackingDiagnosticsSnapshot CurrentDiagnostics { get; private set; }
            public bool IsCombatAllowed => true;
            public bool IsCalibrated => true;
            public RigidPose CurrentArenaPose { get; set; }
            public event Action<TrackingDiagnosticsSnapshot> DiagnosticsUpdated { add { } remove { } }
            public event Action<bool, string> CombatAvailabilityChanged { add { } remove { } }
            public void StartCalibration() { }
            public void TriggerRecalibration() { }
        }

        [UnityTest]
        public IEnumerator ShootingController_FiresCameraRay_ConfirmsHit_AndDecrementsAmmo()
        {
            var weaponConfig = WeaponConfiguration.CreateRuntimeDefault();
            var serverEngine = new AuthoritativeCombatEngine(
                weaponConfig.CombatPolicy,
                weaponConfig.HitboxDefinition,
                weaponConfig.Weapons);

            double now = Time.realtimeSinceStartupAsDouble;
            var shooterPose = new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity);
            var targetPose = new RigidPose(new Vec3(0f, 1.3f, 5f), Quat.FromYawDegrees(180f));

            serverEngine.RegisterPlayer("pA", PlayerTeam.Alpha, "PHOTON_PULSE_MK1");
            serverEngine.RegisterPlayer("pB", PlayerTeam.Beta, "PHOTON_PULSE_MK1");
            serverEngine.RecordAcceptedPlayerPose("pA", now, shooterPose, true, true);
            serverEngine.RecordAcceptedPlayerPose("pB", now, targetPose, true, true);

            var go = new GameObject("CombatIntegrationHost");
            var weaponMgr = go.AddComponent<WeaponManager>();
            var reloadMgr = go.AddComponent<ReloadManager>();
            var healthMgr = go.AddComponent<HealthManager>();
            var shieldMgr = go.AddComponent<ShieldManager>();
            var combatEvents = go.AddComponent<CombatEventManager>();
            var inputMgr = go.AddComponent<InputManager>();
            var shooter = go.AddComponent<ShootingController>();

            weaponMgr.Configure(weaponConfig);
            healthMgr.Initialize(100);
            shieldMgr.Initialize(50);

            var tracking = new FakeTrackingService { CurrentArenaPose = shooterPose };
            shooter.ConfigureServices(
                "pA",
                weaponMgr,
                reloadMgr,
                healthMgr,
                shieldMgr,
                combatEvents,
                inputMgr,
                tracking,
                coordinateSystem: null,
                networkService: null,
                hudManager: null,
                serverEngine: serverEngine);

            bool hitConfirmed = false;
            combatEvents.HitConfirmed += res => hitConfirmed = res.HitPlayerId == "pB";

            yield return null;

            bool fired = shooter.TryFireFromCamera();
            yield return null;

            Assert.IsTrue(fired);
            Assert.IsTrue(hitConfirmed);
            Assert.AreEqual(11, reloadMgr.CurrentAmmo);
            Assert.IsTrue(serverEngine.TryGetPlayerState("pB", out int hp, out int sh, out _, out _, out _));
            Assert.AreEqual(100, hp);
            Assert.AreEqual(25, sh);

            UnityEngine.Object.Destroy(go);
        }
    }
}
