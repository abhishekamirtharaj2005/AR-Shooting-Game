using System.IO;
using ProjectPhoton.Combat;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Input;
using ProjectPhoton.Networking;
using ProjectPhoton.Tracking;
using UnityEditor;
using UnityEngine;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Idempotent Unity 6 Editor setup tool for Milestone 4 (Virtual Laser-Tag Shooting & Combat Engine):
    /// creates DefaultWeaponConfiguration.asset and attaches CombatSubsystem to PhotonCoreRig.prefab.
    /// </summary>
    public static class Milestone4CombatSetup
    {
        private const string ResourcesFolder = "Assets/ProjectPhoton/Resources";
        private const string WeaponConfigPath = ResourcesFolder + "/DefaultWeaponConfiguration.asset";
        private const string CoreRigPrefabPath = ResourcesFolder + "/PhotonCoreRig.prefab";

        [MenuItem("Project Photon/Milestone 4/Add Combat Engine to Rig", false, 4)]
        public static void AddCombatToProject()
        {
            if (!File.Exists(CoreRigPrefabPath))
            {
                Debug.LogError("[Milestone4CombatSetup] PhotonCoreRig.prefab not found. Run Milestone 1 setup first.");
                return;
            }

            WeaponConfiguration weaponConfig = EnsureWeaponConfiguration();
            AttachCombatSubsystem(weaponConfig);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Milestone4CombatSetup] Virtual laser-tag combat engine added to PhotonCoreRig.prefab.");
        }

        public static void RunBatchSetup()
        {
            AddCombatToProject();
        }

        private static WeaponConfiguration EnsureWeaponConfiguration()
        {
            WeaponConfiguration existing = AssetDatabase.LoadAssetAtPath<WeaponConfiguration>(WeaponConfigPath);
            if (existing != null)
            {
                return existing;
            }

            WeaponConfiguration created = ScriptableObject.CreateInstance<WeaponConfiguration>();
            created.ApplyData(new CombatPolicy(), new PlayerHitboxDefinition(), WeaponConfiguration.CreateDefaultWeapons());
            AssetDatabase.CreateAsset(created, WeaponConfigPath);
            EditorUtility.SetDirty(created);
            return created;
        }

        private static void AttachCombatSubsystem(WeaponConfiguration config)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CoreRigPrefabPath);
            try
            {
                Transform existing = root.transform.Find("CombatSubsystem");
                GameObject combatGo = existing != null ? existing.gameObject : new GameObject("CombatSubsystem");
                combatGo.transform.SetParent(root.transform, false);

                WeaponManager weaponMgr = GetOrAdd<WeaponManager>(combatGo);
                ReloadManager reloadMgr = GetOrAdd<ReloadManager>(combatGo);
                HealthManager healthMgr = GetOrAdd<HealthManager>(combatGo);
                ShieldManager shieldMgr = GetOrAdd<ShieldManager>(combatGo);
                DamageManager damageMgr = GetOrAdd<DamageManager>(combatGo);
                HitboxManager hitboxMgr = GetOrAdd<HitboxManager>(combatGo);
                HitDetectionSystem hitDetection = GetOrAdd<HitDetectionSystem>(combatGo);
                RespawnManager respawnMgr = GetOrAdd<RespawnManager>(combatGo);
                CombatEventManager combatEvents = GetOrAdd<CombatEventManager>(combatGo);
                ShootingController shooter = GetOrAdd<ShootingController>(combatGo);

                SetObjectRef(weaponMgr, "_weaponConfiguration", config);
                SetObjectRef(hitboxMgr, "_weaponConfiguration", config);
                SetObjectRef(hitDetection, "_hitboxManager", hitboxMgr);

                SetObjectRef(shooter, "_weaponManager", weaponMgr);
                SetObjectRef(shooter, "_reloadManager", reloadMgr);
                SetObjectRef(shooter, "_healthManager", healthMgr);
                SetObjectRef(shooter, "_shieldManager", shieldMgr);
                SetObjectRef(shooter, "_damageManager", damageMgr);
                SetObjectRef(shooter, "_hitboxManager", hitboxMgr);
                SetObjectRef(shooter, "_hitDetectionSystem", hitDetection);
                SetObjectRef(shooter, "_respawnManager", respawnMgr);
                SetObjectRef(shooter, "_combatEventManager", combatEvents);

                SetObjectRef(shooter, "_inputManager", root.GetComponentInChildren<InputManager>(true));
                SetObjectRef(shooter, "_trackingManager", root.GetComponentInChildren<ARTrackingManager>(true));
                SetObjectRef(shooter, "_arenaCoordinateSystem", root.GetComponentInChildren<ArenaCoordinateSystem>(true));
                SetObjectRef(shooter, "_networkManager", root.GetComponentInChildren<NetworkManager>(true));

                PrefabUtility.SaveAsPrefabAsset(root, CoreRigPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            return comp != null ? comp : go.AddComponent<T>();
        }

        private static void SetObjectRef(UnityEngine.Object target, string fieldName, UnityEngine.Object value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
