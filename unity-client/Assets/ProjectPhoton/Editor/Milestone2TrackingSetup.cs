using System;
using System.IO;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Game;
using ProjectPhoton.Tracking;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Idempotent Unity 6 Editor setup tool for Milestone 2 (Hybrid AR Tracking):
    /// creates DefaultTrackingSettings, ArenaReferenceImages library asset, attaches all tracking components
    /// + ARTrackedImageManager to PhotonCoreRig.prefab, and adds TrackingDebugUI to ArenaCalibration & Gameplay scenes.
    /// </summary>
    public static class Milestone2TrackingSetup
    {
        private const string SettingsFolder = "Assets/ProjectPhoton/Settings";
        private const string ResourcesFolder = "Assets/ProjectPhoton/Resources";
        private const string ScenesFolder = "Assets/ProjectPhoton/Scenes";
        private const string ArtUiFolder = "Assets/ProjectPhoton/Art/UI";

        private const string TrackingSettingsPath = ResourcesFolder + "/DefaultTrackingSettings.asset";
        private const string ReferenceLibraryPath = SettingsFolder + "/ArenaReferenceImages.asset";
        private const string CoreRigPrefabPath = ResourcesFolder + "/PhotonCoreRig.prefab";
        private const string WhiteSpritePath = ArtUiFolder + "/PhotonWhitePixel.png";
        private const string FallbackFontPath = SettingsFolder + "/PhotonFallbackTMPFont.asset";

        [MenuItem("Project Photon/Milestone 2/Add Hybrid Tracking to Rig & Scenes", false, 2)]
        public static void AddHybridTrackingToProject()
        {
            if (!File.Exists(CoreRigPrefabPath))
            {
                Debug.LogError("[Milestone2TrackingSetup] PhotonCoreRig.prefab not found. Run 'Project Photon/Milestone 1/Build Project Setup & Scenes' first.");
                return;
            }

            TrackingSettings trackingSettings = EnsureTrackingSettings();
            XRReferenceImageLibrary referenceLibrary = EnsureReferenceImageLibrary();
            AttachTrackingSubsystemToCoreRig(trackingSettings, referenceLibrary);

            Sprite whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
            TMP_FontAsset font = TMP_Settings.defaultFontAsset != null
                ? TMP_Settings.defaultFontAsset
                : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FallbackFontPath);

            AddDebugUiToScene($"{ScenesFolder}/{SceneNames.ArenaCalibration}.unity", visibleOnStart: true, whiteSprite, font);
            AddDebugUiToScene($"{ScenesFolder}/{SceneNames.Gameplay}.unity", visibleOnStart: false, whiteSprite, font);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Milestone2TrackingSetup] Hybrid AR tracking subsystem added to PhotonCoreRig and scenes.");
        }

        public static void RunBatchSetup()
        {
            AddHybridTrackingToProject();
        }

        private static TrackingSettings EnsureTrackingSettings()
        {
            TrackingSettings existing = AssetDatabase.LoadAssetAtPath<TrackingSettings>(TrackingSettingsPath);
            if (existing != null)
            {
                return existing;
            }

            TrackingSettings created = ScriptableObject.CreateInstance<TrackingSettings>();
            created.ApplyData(new TrackingQualityPolicy(), TrackingSettings.CreateDefaultArenaMarkers(), enableUwb: false);
            AssetDatabase.CreateAsset(created, TrackingSettingsPath);
            EditorUtility.SetDirty(created);
            return created;
        }

        private static XRReferenceImageLibrary EnsureReferenceImageLibrary()
        {
            XRReferenceImageLibrary existing = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(ReferenceLibraryPath);
            if (existing != null)
            {
                return existing;
            }

            XRReferenceImageLibrary created = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
            AssetDatabase.CreateAsset(created, ReferenceLibraryPath);
            EditorUtility.SetDirty(created);
            Debug.Log("[Milestone2TrackingSetup] Created ArenaReferenceImages.asset. Add your printed marker textures with names matching DefaultTrackingSettings MarkerIds (e.g., PHOTON_MARKER_ORIGIN_N) and physical sizes in meters.");
            return created;
        }

        private static void AttachTrackingSubsystemToCoreRig(TrackingSettings settings, XRReferenceImageLibrary library)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CoreRigPrefabPath);
            try
            {
                XROrigin xrOrigin = root.GetComponentInChildren<XROrigin>(true);
                ARCameraManager arCameraManager = root.GetComponentInChildren<ARCameraManager>(true);
                UnityEngine.Camera arCamera = arCameraManager != null ? arCameraManager.GetComponent<UnityEngine.Camera>() : null;
                GameManager gameManager = root.GetComponent<GameManager>();

                ARTrackedImageManager trackedImageManager = null;
                if (xrOrigin != null)
                {
                    trackedImageManager = xrOrigin.GetComponent<ARTrackedImageManager>();
                    if (trackedImageManager == null)
                    {
                        trackedImageManager = xrOrigin.gameObject.AddComponent<ARTrackedImageManager>();
                    }

                    trackedImageManager.requestedMaxNumberOfMovingImages = 0;
                    if (library != null)
                    {
                        trackedImageManager.referenceLibrary = library;
                    }
                }

                Transform existingChild = root.transform.Find("TrackingSubsystem");
                GameObject trackingGo = existingChild != null ? existingChild.gameObject : new GameObject("TrackingSubsystem");
                trackingGo.transform.SetParent(root.transform, false);

                ArenaCoordinateSystem coordSys = GetOrAdd<ArenaCoordinateSystem>(trackingGo);
                MarkerTrackingManager markerTracking = GetOrAdd<MarkerTrackingManager>(trackingGo);
                MarkerPoseEstimator poseEstimator = GetOrAdd<MarkerPoseEstimator>(trackingGo);
                SensorManager sensorManager = GetOrAdd<SensorManager>(trackingGo);
                PoseFusionManager poseFusion = GetOrAdd<PoseFusionManager>(trackingGo);
                TrackingConfidenceManager confidence = GetOrAdd<TrackingConfidenceManager>(trackingGo);
                ArenaCalibrationManager calibration = GetOrAdd<ArenaCalibrationManager>(trackingGo);
                ARTrackingManager trackingManager = GetOrAdd<ARTrackingManager>(trackingGo);

                SetObjectRef(markerTracking, "_trackedImageManager", trackedImageManager);
                SetObjectRef(markerTracking, "_referenceLibrary", library);

                SetObjectRef(poseEstimator, "_trackingSettings", settings);
                SetObjectRef(sensorManager, "_trackingSettings", settings);

                SetObjectRef(poseFusion, "_trackingSettings", settings);
                SetObjectRef(poseFusion, "_arenaCoordinateSystem", coordSys);

                SetObjectRef(confidence, "_trackingSettings", settings);

                SetObjectRef(calibration, "_trackingSettings", settings);
                SetObjectRef(calibration, "_markerTrackingManager", markerTracking);
                SetObjectRef(calibration, "_markerPoseEstimator", poseEstimator);
                SetObjectRef(calibration, "_arenaCoordinateSystem", coordSys);

                SetObjectRef(trackingManager, "_trackingSettings", settings);
                SetObjectRef(trackingManager, "_arCameraManager", arCameraManager);
                SetObjectRef(trackingManager, "_trackedCamera", arCamera);
                SetObjectRef(trackingManager, "_arenaCoordinateSystem", coordSys);
                SetObjectRef(trackingManager, "_markerTrackingManager", markerTracking);
                SetObjectRef(trackingManager, "_markerPoseEstimator", poseEstimator);
                SetObjectRef(trackingManager, "_sensorManager", sensorManager);
                SetObjectRef(trackingManager, "_poseFusionManager", poseFusion);
                SetObjectRef(trackingManager, "_confidenceManager", confidence);
                SetObjectRef(trackingManager, "_calibrationManager", calibration);

                if (gameManager != null)
                {
                    SetObjectRef(gameManager, "_trackingManager", trackingManager);
                }

                PrefabUtility.SaveAsPrefabAsset(root, CoreRigPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AddDebugUiToScene(string scenePath, bool visibleOnStart, Sprite sprite, TMP_FontAsset font)
        {
            if (!File.Exists(scenePath))
            {
                Debug.LogWarning($"[Milestone2TrackingSetup] Scene not found, skipping TrackingDebugUI: {scenePath}");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (UnityEngine.Object.FindFirstObjectByType<TrackingDebugUI>() != null)
            {
                return;
            }

            Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (canvas == null)
            {
                Debug.LogWarning($"[Milestone2TrackingSetup] No Canvas found in {scenePath}.");
                return;
            }

            GameObject debugHost = new GameObject("TrackingDebugUI", typeof(RectTransform));
            debugHost.transform.SetParent(canvas.transform, false);
            RectTransform hostRt = debugHost.GetComponent<RectTransform>();
            hostRt.anchorMin = Vector2.zero;
            hostRt.anchorMax = Vector2.one;
            hostRt.offsetMin = Vector2.zero;
            hostRt.offsetMax = Vector2.zero;

            TrackingDebugUI debugUi = debugHost.AddComponent<TrackingDebugUI>();
            SetBool(debugUi, "_visibleOnStart", visibleOnStart);

            // Toggle & Recalibrate buttons (bottom-center/top-right compact strip)
            Button toggleBtn = CreateButton(debugHost.transform, "ToggleTrackingDebugBtn", "DEBUG", new Vector2(0.5f, 0.04f), new Vector2(-110f, 0f), new Vector2(180f, 44f), new Color(0.03f, 0.08f, 0.14f, 0.78f), new Color(0.05f, 0.88f, 1.0f, 1f), sprite, font);
            Button recalBtn = CreateButton(debugHost.transform, "RecalibrateBtn", "RECALIBRATE", new Vector2(0.5f, 0.04f), new Vector2(110f, 0f), new Vector2(220f, 44f), new Color(0.05f, 0.35f, 0.50f, 0.85f), Color.white, sprite, font);

            // Semi-transparent diagnostic panel (top-right area)
            GameObject panel = new GameObject("DiagnosticsPanel", typeof(RectTransform));
            panel.transform.SetParent(debugHost.transform, false);
            RectTransform panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(1f, 0.5f);
            panelRt.anchorMax = new Vector2(1f, 0.5f);
            panelRt.pivot = new Vector2(1f, 0.5f);
            panelRt.anchoredPosition = new Vector2(-24f, 40f);
            panelRt.sizeDelta = new Vector2(540f, 340f);
            Image panelImg = panel.AddComponent<Image>();
            panelImg.sprite = sprite;
            panelImg.color = new Color(0.02f, 0.06f, 0.12f, 0.78f);
            panelImg.raycastTarget = false;

            TMP_Text header = CreateText(panel.transform, "HealthHeader", "TRACKING: INITIALIZING", 22, Color.yellow, new Vector2(16f, -14f), new Vector2(508f, 32f), TextAlignmentOptions.Left, font);

            GameObject barBg = new GameObject("ConfidenceBarBG", typeof(RectTransform));
            barBg.transform.SetParent(panel.transform, false);
            RectTransform barBgRt = barBg.GetComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0f, 1f);
            barBgRt.anchorMax = new Vector2(0f, 1f);
            barBgRt.pivot = new Vector2(0f, 1f);
            barBgRt.anchoredPosition = new Vector2(16f, -50f);
            barBgRt.sizeDelta = new Vector2(508f, 14f);
            Image bgImg = barBg.AddComponent<Image>();
            bgImg.sprite = sprite;
            bgImg.color = new Color(0.1f, 0.16f, 0.24f, 0.9f);
            bgImg.raycastTarget = false;

            GameObject barFillObj = new GameObject("ConfidenceBarFill", typeof(RectTransform));
            barFillObj.transform.SetParent(barBg.transform, false);
            RectTransform fillRt = barFillObj.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            Image barFill = barFillObj.AddComponent<Image>();
            barFill.sprite = sprite;
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            barFill.fillOrigin = 0;
            barFill.fillAmount = 0f;
            barFill.color = Color.yellow;
            barFill.raycastTarget = false;

            TMP_Text combatGate = CreateText(panel.transform, "CombatGateText", "COMBAT: LOCKED", 18, Color.red, new Vector2(16f, -72f), new Vector2(508f, 28f), TextAlignmentOptions.Left, font);
            TMP_Text body = CreateText(panel.transform, "DiagnosticsBody", "Awaiting ARCore tracking data...", 16, Color.white, new Vector2(16f, -106f), new Vector2(508f, 222f), TextAlignmentOptions.TopLeft, font);

            debugUi.AssignViewReferences(panel, header, barFill, body, combatGate, toggleBtn, recalBtn);
            EditorUtility.SetDirty(debugUi);
            EditorSceneManager.SaveScene(scene);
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

        private static void SetBool(UnityEngine.Object target, string fieldName, bool value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.boolValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static TMP_Text CreateText(Transform parent, string name, string content, float size, Color color, Vector2 pos, Vector2 dims, TextAlignmentOptions align, TMP_FontAsset font)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = dims;

            TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;
            return tmp;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color bgColor, Color textColor, Sprite sprite, TMP_FontAsset font)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Image img = obj.AddComponent<Image>();
            img.sprite = sprite;
            img.color = bgColor;

            Button btn = obj.AddComponent<Button>();
            btn.targetGraphic = img;

            GameObject txtObj = new GameObject("Label", typeof(RectTransform));
            txtObj.transform.SetParent(obj.transform, false);
            RectTransform txtRt = txtObj.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            TextMeshProUGUI tmp = txtObj.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 18;
            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;

            return btn;
        }
    }
}
