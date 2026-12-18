# Project Photon — Multiplayer Setup Guide (Photon Fusion 2 Client-Server)

## 1. Network Topology

Project Photon uses **Photon Fusion 2 Client-Server** mode (`GameMode.Server` + `GameMode.Client`):

- **Dedicated Unity Server (`GameMode.Server`):**
  - Authoritative match state, player registry, sequence numbers/timestamps, authentication validation, and combat adjudication.
  - For **local Wi-Fi testing**: run a headless Dedicated Server build on a laptop or mini-PC on the same Wi-Fi network as the Android phones.
  - For **internet matches**: deploy headless Linux Unity Dedicated Server builds on cloud infrastructure (e.g., containers/VMs or game-server orchestration services).
  - **Important:** Photon Cloud is **not** automatic dedicated Unity game server hosting. It may only be used for optional session/matchmaking/NAT routing when explicitly enabled (`UsePhotonSessionRouting`).
- **Android Smartphones (`GameMode.Client`):**
  - Mobile phones always run as clients in production and connect with an authenticated `ConnectionHandshakePayload` passed in `StartGameArgs.ConnectionToken`.

---

## 2. Installing Photon Fusion 2 SDK

1. Download **Photon Fusion 2** from the Photon Engine dashboard and import the `.unitypackage` into `unity-client/`.
2. Open **Edit -> Project Settings -> Player -> Scripting Define Symbols** (for Android and Standalone/Dedicated Server targets) and add:
   - `PHOTON_FUSION_2`
   - Also add `FUSION_2_1_OR_NEWER` if you imported Photon Fusion **2.1+**.
3. Open [ProjectPhoton.Networking.asmdef](../unity-client/Assets/ProjectPhoton/Scripts/Networking/ProjectPhoton.Networking.asmdef) and add Fusion's runtime assembly references if your Fusion package uses explicit `.asmdef` boundaries (e.g., `Fusion.Runtime`, `Fusion.Realtime`).
4. Configure your Photon AppId locally (do **not** commit production keys or secrets to Git).
5. Run **Project Photon -> Milestone 3 -> Add Multiplayer Networking to Rig**.

---

## 3. Configuring Local Wi-Fi vs. Internet Independently

Select `Assets/ProjectPhoton/Resources/DefaultNetworkConfiguration.asset`:

- **`LocalWifiProfile`**
  - `ServerAddress`: LAN IPv4 of your laptop/mini-PC dedicated server (e.g., `192.168.1.100`)
  - `ServerPort`: UDP port (default `27015`, allow inbound UDP on laptop firewall)
  - `BindAddress`: `0.0.0.0`
  - `UsePhotonSessionRouting`: `false` (direct LAN connection)
- **`InternetProfile`**
  - `ServerAddress`: Public hostname/IP of your cloud-hosted dedicated Unity server build
  - `ServerPort`: Public UDP port (default `27015`)
  - `MatchmakingApiBaseUrl`: HTTPS FastAPI matchmaking/config service URL
  - `PhotonRegion`: Optional region identifier if `UsePhotonSessionRouting = true`
- **Scaling Players:** Set `MaxPlayers` to `4` (initial target 2–4), `8`, or `16`.
- **Pose Sync Rate:** Default `20 Hz` (range `15–20 Hz`). Combat events (`FireIntent`, `Reload`, `MatchPhaseChanged`, join/leave/reconnect) bypass the rate limiter and transmit immediately.

---

## 4. Running a Local Dedicated Server Test (Two Phones + Laptop)

1. Build `unity-client/` for **Windows/Linux Dedicated Server** (`File -> Build Profiles -> Dedicated Server`) and start it with `NetworkManager.StartDedicatedServerAsync(NetworkEnvironmentMode.LocalWifi, "ARENA1")`.
2. Verify UDP port `27015` is allowed through the laptop firewall on the local Wi-Fi network.
3. Build and install the Android Client APK onto two ARCore phones connected to the same Wi-Fi network.
4. Set `LocalWifiProfile.ServerAddress` to the laptop's Wi-Fi IP and join room code `ARENA1` on both phones using distinct authenticated `PlayerId` values.
5. Verify:
   - Both clients appear in `ActivePlayers` and see the correct opponent.
   - Calibrated `ArenaPose` updates synchronize at 15–20 Hz with smooth remote interpolation.
   - Disabling Wi-Fi on Phone B marks Phone B disconnected on Phone A without terminating the match.
   - Re-enabling Wi-Fi and rejoining Phone B rebinds its existing player slot (no duplicate player created).
