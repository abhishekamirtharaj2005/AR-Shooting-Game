# Unity 6 LTS Setup Guide — Project Photon

This document describes the exact steps to configure the `unity-client/` project in **Unity 6 LTS** for Android ARCore + Photon Fusion 2 + Firebase Authentication.

---

## 1. Prerequisites
- **Unity Hub** with **Unity 6 LTS** (e.g., `6000.0.x`) and the **Android Build Support** module (including Android SDK & NDK Tools and OpenJDK).
- **Photon Fusion 2** SDK package (downloaded from the Photon Engine dashboard / Asset Store) and a Photon Fusion AppId.
- **Firebase Unity SDK** (`FirebaseAuth.unitypackage` from the official Firebase Unity SDK release) and a `google-services.json` from your Firebase Console (never commit `google-services.json` to Git).
- An **ARCore-compatible Android device** with Developer Options & USB Debugging enabled.

---

## 2. Create / Open the Unity Project
1. Open **Unity Hub** -> **New Project** -> select **Universal 3D (URP)** template using **Unity 6 LTS**.
2. Set Project Name to `ProjectPhoton` and Location to `c:\VS CODE\AR Game\unity-client` (or open the existing `unity-client/` folder once populated).

---

## 3. Install Required Packages (Package Manager)
Open **Window -> Package Manager** and install/verify the following from **Unity Registry**:
1. **Universal RP** (`com.unity.render-pipelines.universal`) — included with URP template.
2. **AR Foundation** (`com.unity.xr.arfoundation`) — version `6.x` compatible with your Unity 6 LTS editor.
3. **Google ARCore XR Plugin** (`com.unity.xr.arcore`) — matching `6.x` version for AR Foundation 6.x.
4. **XR Plugin Management** (`com.unity.xr.management`) — installed automatically with ARCore XR Plugin.
5. **Input System** (`com.unity.inputsystem`) — recommended for IMU / gyroscope / touchscreen input.
6. **Test Framework** (`com.unity.test-framework`) — required for EditMode and PlayMode tests.

Optional (when Cloud Anchors or Geospatial features are needed):
- **ARCore Extensions for AR Foundation** (via Google's UPM / Git URL).

Third-Party SDKs (imported via `.unitypackage` or local package):
- **Photon Fusion 2** (`Assets/Photon/Fusion/...`)
- **Firebase Authentication** (`Assets/Firebase/...`)

---

## 4. Configure XR & URP for ARCore
1. **Edit -> Project Settings -> XR Plug-in Management -> Android tab**:
   - Enable **Google ARCore**.
2. **Edit -> Project Settings -> Graphics / Quality**:
   - Locate the active **URP Renderer** asset (`PC_Renderer` / `Mobile_Renderer`).
   - Click **Add Renderer Feature -> AR Background Renderer Feature** so the rear camera feed renders behind the 3D scene and HUD.
3. **Scene Camera**:
   - Use an **XR Origin (AR)** with `ARSession` and `ARCameraManager` + `ARCameraBackground` + `ARTrackedImageManager`.

---

## 5. Android Player Settings
Open **Edit -> Project Settings -> Player -> Android tab**:
- **Other Settings**:
  - **Scripting Backend**: `IL2CPP`
  - **Target Architectures**: Check `ARM64` (required by ARCore & Google Play)
  - **Minimum API Level**: `Android 8.0 'Oreo' (API level 26)` or higher (verify against your installed ARCore XR Plugin minimum)
  - **Graphics APIs**: Remove `Vulkan` if ARCore background rendering requires `OpenGLES3`, or verify URP + ARCore Vulkan compatibility on your target Unity 6 LTS patch.
  - **Active Input Handling**: `Both` or `Input System Package (New)`
- **Publishing Settings / AndroidManifest**:
  - Ensure `android.permission.CAMERA` and `android.permission.INTERNET` / `ACCESS_NETWORK_STATE` / `ACCESS_WIFI_STATE` are declared (ARCore XR Plugin merges `CAMERA` automatically; runtime permission is still requested in C# before starting the feed).

---

## 6. Secrets & Configuration
- Never commit `google-services.json`, Photon AppId files with production secrets, or `.keystore` files.
- Store environment-specific backend URLs and Photon AppIds in gitignored local config or build-time environment injection.
