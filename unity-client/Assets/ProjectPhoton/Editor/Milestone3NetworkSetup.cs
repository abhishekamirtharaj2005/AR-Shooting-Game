using System.IO;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Networking;
using UnityEditor;
using UnityEngine;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Idempotent Unity 6 Editor setup helper for Milestone 3 (Multiplayer Networking):
    /// creates DefaultNetworkConfiguration.asset and attaches the networking subsystem to PhotonCoreRig.prefab.
    /// </summary>
    public static class Milestone3NetworkSetup
    {
        private const string ResourcesFolder = "Assets/ProjectPhoton/Resources";
        private const string NetworkConfigPath = ResourcesFolder + "/DefaultNetworkConfiguration.asset";
        private const string CoreRigPrefabPath = ResourcesFolder + "/PhotonCoreRig.prefab";

        [MenuItem("Project Photon/Milestone 3/Add Multiplayer Networking to Rig", false, 3)]
        public static void AddNetworkingToProject()
        {
            if (!File.Exists(CoreRigPrefabPath))
            {
                Debug.LogError("[Milestone3NetworkSetup] PhotonCoreRig.prefab not found. Run Milestone 1 setup first.");
                return;
            }

            NetworkConfiguration config = EnsureNetworkConfiguration();
            AttachNetworkingSubsystem(config);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Milestone3NetworkSetup] Networking subsystem added to PhotonCoreRig.prefab. See docs/MULTIPLAYER_SETUP.md to enable PHOTON_FUSION_2.");
        }

        public static void RunBatchSetup()
        {
            AddNetworkingToProject();
        }

        private static NetworkConfiguration EnsureNetworkConfiguration()
        {
            NetworkConfiguration existing = AssetDatabase.LoadAssetAtPath<NetworkConfiguration>(NetworkConfigPath);
            if (existing != null)
            {
                return existing;
            }

            NetworkConfiguration created = ScriptableObject.CreateInstance<NetworkConfiguration>();
            created.ApplyData(new NetworkConfigData());
            AssetDatabase.CreateAsset(created, NetworkConfigPath);
            EditorUtility.SetDirty(created);
            return created;
        }

        private static void AttachNetworkingSubsystem(NetworkConfiguration config)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CoreRigPrefabPath);
            try
            {
                Transform existing = root.transform.Find("NetworkSubsystem");
                GameObject netGo = existing != null ? existing.gameObject : new GameObject("NetworkSubsystem");
                netGo.transform.SetParent(root.transform, false);

                NetworkSessionManager sessionMgr = GetOrAdd<NetworkSessionManager>(netGo);
                MatchmakingManager matchmakingMgr = GetOrAdd<MatchmakingManager>(netGo);
                NetworkEventManager eventMgr = GetOrAdd<NetworkEventManager>(netGo);
                ConnectionQualityMonitor qualityMon = GetOrAdd<ConnectionQualityMonitor>(netGo);
                FusionNetworkManager fusionMgr = GetOrAdd<FusionNetworkManager>(netGo);
                NetworkManager networkMgr = GetOrAdd<NetworkManager>(netGo);

                SetObjectRef(sessionMgr, "_networkConfig", config);
                SetObjectRef(matchmakingMgr, "_networkConfig", config);
                SetObjectRef(qualityMon, "_networkConfig", config);
                SetObjectRef(fusionMgr, "_sessionManager", sessionMgr);

                SetObjectRef(networkMgr, "_networkConfig", config);
                SetObjectRef(networkMgr, "_fusionTransport", fusionMgr);
                SetObjectRef(networkMgr, "_sessionManager", sessionMgr);
                SetObjectRef(networkMgr, "_matchmakingManager", matchmakingMgr);
                SetObjectRef(networkMgr, "_eventManager", eventMgr);
                SetObjectRef(networkMgr, "_qualityMonitor", qualityMon);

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
