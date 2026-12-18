using System.IO;
using ProjectPhoton.Config;
using ProjectPhoton.VFX;
using UnityEditor;
using UnityEngine;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Idempotent Unity 6 Editor setup tool for Milestone 6 (Sci-Fi Visual System):
    /// creates DefaultVisualTheme.asset, lightweight mobile URP materials for the 3 custom shaders,
    /// and attaches VfxManager (object-pooled VFX) to PhotonCoreRig.prefab.
    /// </summary>
    public static class Milestone6VisualSetup
    {
        private const string ResourcesFolder = "Assets/ProjectPhoton/Resources";
        private const string MaterialsFolder = "Assets/ProjectPhoton/Materials/VFX";
        private const string ThemePath = ResourcesFolder + "/DefaultVisualTheme.asset";
        private const string CoreRigPrefabPath = ResourcesFolder + "/PhotonCoreRig.prefab";

        [MenuItem("Project Photon/Milestone 6/Setup Sci-Fi Visual System & VFX", false, 6)]
        public static void SetupVisualSystem()
        {
            EnsureFolder(MaterialsFolder);
            PhotonVisualTheme theme = EnsureThemeAsset();

            Material laserMat = EnsureMaterial(MaterialsFolder + "/Mat_PhotonLaserBeam.mat", "ProjectPhoton/URP/PhotonLaserBeam");
            Material glowMat = EnsureMaterial(MaterialsFolder + "/Mat_PhotonImpactGlow.mat", "ProjectPhoton/URP/PhotonImpactGlow");
            Material holoMat = EnsureMaterial(MaterialsFolder + "/Mat_PhotonHologramPanel.mat", "ProjectPhoton/URP/PhotonHologramPanel");

            AttachVfxManager(theme, laserMat, glowMat, holoMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Milestone6VisualSetup] Sci-Fi theme, mobile URP shader materials, and pooled VfxManager configured.");
        }

        public static void RunBatchSetup()
        {
            SetupVisualSystem();
        }

        private static PhotonVisualTheme EnsureThemeAsset()
        {
            PhotonVisualTheme existing = AssetDatabase.LoadAssetAtPath<PhotonVisualTheme>(ThemePath);
            if (existing != null) return existing;

            PhotonVisualTheme created = ScriptableObject.CreateInstance<PhotonVisualTheme>();
            AssetDatabase.CreateAsset(created, ThemePath);
            EditorUtility.SetDirty(created);
            return created;
        }

        private static Material EnsureMaterial(string assetPath, string shaderName)
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null) return existing;

            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"[Milestone6VisualSetup] Shader '{shaderName}' not found yet; material creation skipped for {assetPath}.");
                return null;
            }

            Material mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, assetPath);
            return mat;
        }

        private static void AttachVfxManager(PhotonVisualTheme theme, Material laserMat, Material glowMat, Material holoMat)
        {
            if (!File.Exists(CoreRigPrefabPath))
            {
                Debug.LogWarning("[Milestone6VisualSetup] PhotonCoreRig.prefab not found. Run Milestone 1 setup first.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(CoreRigPrefabPath);
            try
            {
                Transform existing = root.transform.Find("VfxSubsystem");
                GameObject vfxGo = existing != null ? existing.gameObject : new GameObject("VfxSubsystem");
                vfxGo.transform.SetParent(root.transform, false);

                VfxManager mgr = vfxGo.GetComponent<VfxManager>() ?? vfxGo.AddComponent<VfxManager>();
                SerializedObject so = new SerializedObject(mgr);
                so.FindProperty("_theme").objectReferenceValue = theme;
                so.FindProperty("_laserMaterial").objectReferenceValue = laserMat;
                so.FindProperty("_glowMaterial").objectReferenceValue = glowMat;
                so.FindProperty("_hologramMaterial").objectReferenceValue = holoMat;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, CoreRigPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
