using System;
using System.Collections;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Input;
using ProjectPhoton.Networking;
using ProjectPhoton.Tracking;
using ProjectPhoton.UI;
using UnityEngine;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Connects camera-centered aiming, fire/reload input, virtual laser-beam VFX,
    /// WeaponManager, ReloadManager, Health/Shield/Respawn managers, and ShotRequest submission
    /// to either a networked dedicated server or an authoritative local AuthoritativeCombatEngine instance.
    /// All weapons and beams are purely virtual software effects (camera-based laser-tag).
    /// </summary>
    public class ShootingController : MonoBehaviour
    {
        [Header("Combat Subsystem Dependencies")]
        [SerializeField] private WeaponManager _weaponManager;
        [SerializeField] private ReloadManager _reloadManager;
        [SerializeField] private HealthManager _healthManager;
        [SerializeField] private ShieldManager _shieldManager;
        [SerializeField] private DamageManager _damageManager;
        [SerializeField] private HitboxManager _hitboxManager;
        [SerializeField] private HitDetectionSystem _hitDetectionSystem;
        [SerializeField] private RespawnManager _respawnManager;
        [SerializeField] private CombatEventManager _combatEventManager;

        [Header("External Scene Services")]
        [SerializeField] private InputManager _inputManager;
        [SerializeField] private ARTrackingManager _trackingManager;
        [SerializeField] private ArenaCoordinateSystem _arenaCoordinateSystem;
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private HUDManager _hudManager;

        [Header("Virtual Laser Beam VFX")]
        [SerializeField] private LineRenderer _beamLineRenderer;
        [SerializeField] private float _beamWidth = 0.025f;

        private IInputService _inputService;
        private IARTrackingService _trackingService;
        private IArenaCoordinateSystem _coordinateSystem;
        private INetworkManagerService _networkService;
        private AuthoritativeCombatEngine _serverCombatEngine;

        private string _localPlayerId = string.Empty;
        private uint _shotSequence;
        private bool _eventsSubscribed;
        private Coroutine _beamFadeCoroutine;

        public event Action<ShotRequest> ShotSubmitted;
        public event Action<ShotRejectReason> LocalShotBlocked;

        private void Awake()
        {
            ResolveDependencies();
            ConfigureLocalWeapon();
            EnsureBeamRenderer();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (_serverCombatEngine != null)
            {
                _serverCombatEngine.Tick(now, Time.unscaledDeltaTime);
            }

            _respawnManager?.Tick(now);
        }

        public void ConfigureServices(
            string localPlayerId,
            WeaponManager weaponManager,
            ReloadManager reloadManager,
            HealthManager healthManager,
            ShieldManager shieldManager,
            CombatEventManager combatEventManager,
            IInputService inputService,
            IARTrackingService trackingService,
            IArenaCoordinateSystem coordinateSystem,
            INetworkManagerService networkService,
            HUDManager hudManager = null,
            AuthoritativeCombatEngine serverEngine = null)
        {
            UnsubscribeEvents();
            _localPlayerId = localPlayerId ?? string.Empty;
            _weaponManager = weaponManager;
            _reloadManager = reloadManager;
            _healthManager = healthManager;
            _shieldManager = shieldManager;
            _combatEventManager = combatEventManager;
            _inputService = inputService;
            _trackingService = trackingService;
            _coordinateSystem = coordinateSystem;
            _networkService = networkService;
            _hudManager = hudManager;
            _serverCombatEngine = serverEngine;

            ConfigureLocalWeapon();
            if (isActiveAndEnabled)
            {
                SubscribeEvents();
            }
        }

        public void AttachAuthoritativeServerEngine(AuthoritativeCombatEngine engine)
        {
            if (_serverCombatEngine != null)
            {
                _serverCombatEngine.ShotResolved -= HandleServerShotResolved;
                _serverCombatEngine.PlayerEliminated -= HandleServerPlayerEliminated;
                _serverCombatEngine.PlayerRespawned -= HandleServerPlayerRespawned;
            }

            _serverCombatEngine = engine;
            if (_serverCombatEngine != null)
            {
                _serverCombatEngine.ShotResolved += HandleServerShotResolved;
                _serverCombatEngine.PlayerEliminated += HandleServerPlayerEliminated;
                _serverCombatEngine.PlayerRespawned += HandleServerPlayerRespawned;
            }
        }

        /// <summary>
        /// Evaluates local camera-centered fire input and submits a ShotRequest to the server.
        /// Never calculates or trusts client-side damage.
        /// </summary>
        public bool TryFireFromCamera()
        {
            if (_healthManager != null && !_healthManager.IsAlive)
            {
                LocalShotBlocked?.Invoke(ShotRejectReason.PlayerEliminated);
                return false;
            }

            if (_trackingService != null && !_trackingService.IsCombatAllowed)
            {
                LocalShotBlocked?.Invoke(ShotRejectReason.UnreliableTracking);
                return false;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if (_reloadManager != null)
            {
                ShotRejectReason localGate = _reloadManager.CanFire(now);
                if (localGate != ShotRejectReason.None)
                {
                    if (localGate == ShotRejectReason.EmptyMagazine)
                    {
                        TryReload();
                    }

                    LocalShotBlocked?.Invoke(localGate);
                    return false;
                }
            }

            WeaponDefinition activeWeapon = _weaponManager != null ? _weaponManager.ActiveWeapon : new WeaponDefinition();
            RigidPose cameraArenaPose = _trackingService != null ? _trackingService.CurrentArenaPose : RigidPose.Identity;
            if (!cameraArenaPose.IsValid())
            {
                LocalShotBlocked?.Invoke(ShotRejectReason.InvalidAimPose);
                return false;
            }

            string playerId = !string.IsNullOrWhiteSpace(_localPlayerId)
                ? _localPlayerId
                : (_networkService != null ? _networkService.LocalPlayerId : "local_player");

            ShotRequest request = ShotRequest.CreateFromCameraPose(
                playerId,
                activeWeapon.WeaponId,
                cameraArenaPose,
                now,
                ++_shotSequence);

            _reloadManager?.RegisterShotConsumed(now);
            _hudManager?.PlayFireFeedback();
            PlayLocalBeamEffect(request.AimOriginArena, request.AimOriginArena + request.AimDirectionArena * activeWeapon.MaxRangeMeters, activeWeapon);
            ShotSubmitted?.Invoke(request);

            // Submit to dedicated server over network transport (or directly to attached authoritative engine in tests/server).
            if (_networkService != null && _networkService.ConnectionState == NetworkConnectionState.Connected)
            {
                _networkService.SubmitCombatEvent(request.ToNetworkEvent());
            }
            else if (_serverCombatEngine != null)
            {
                _serverCombatEngine.ProcessShotRequest(request.ToCoreData(), now);
            }

            PushHudUpdate();
            return true;
        }

        public bool TryReload()
        {
            if (_reloadManager == null || (_healthManager != null && !_healthManager.IsAlive))
            {
                return false;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            bool started = _reloadManager.TryStartReload(now);
            if (!started)
            {
                return false;
            }

            string playerId = !string.IsNullOrWhiteSpace(_localPlayerId)
                ? _localPlayerId
                : (_networkService != null ? _networkService.LocalPlayerId : "local_player");

            if (_networkService != null && _networkService.ConnectionState == NetworkConnectionState.Connected)
            {
                _networkService.SubmitCombatEvent(new NetworkCombatEvent
                {
                    EventId = Guid.NewGuid().ToString("N"),
                    EventType = NetworkCombatEventType.ReloadStarted,
                    SourcePlayerId = playerId,
                    WeaponId = _weaponManager != null ? _weaponManager.ActiveWeapon.WeaponId : string.Empty,
                    ServerTimestampSeconds = now
                });
            }
            else if (_serverCombatEngine != null)
            {
                _serverCombatEngine.TryStartReload(playerId, now);
            }

            PushHudUpdate();
            return true;
        }

        private void PlayLocalBeamEffect(Vec3 startArena, Vec3 endArena, WeaponDefinition weapon)
        {
            if (_beamLineRenderer == null)
            {
                return;
            }

            Vector3 startLocal = UnityPoseConversion.ToUnity(startArena);
            Vector3 endLocal = UnityPoseConversion.ToUnity(endArena);

            if (_coordinateSystem != null && _coordinateSystem.IsCalibrated)
            {
                if (_coordinateSystem.TryTransformPointToLocal(startArena, out Vec3 convertedStart))
                {
                    startLocal = UnityPoseConversion.ToUnity(convertedStart);
                }
                if (_coordinateSystem.TryTransformPointToLocal(endArena, out Vec3 convertedEnd))
                {
                    endLocal = UnityPoseConversion.ToUnity(convertedEnd);
                }
            }

            Color beamColor = Color.cyan;
            if (weapon != null && ColorUtility.TryParseHtmlString(weapon.BeamColorHex, out Color parsed))
            {
                beamColor = parsed;
            }

            if (_beamFadeCoroutine != null)
            {
                StopCoroutine(_beamFadeCoroutine);
            }

            float duration = weapon != null ? weapon.BeamDurationSeconds : 0.12f;
            _beamFadeCoroutine = StartCoroutine(AnimateBeamCoroutine(startLocal, endLocal, beamColor, duration));
        }

        private IEnumerator AnimateBeamCoroutine(Vector3 startPos, Vector3 endPos, Color baseColor, float duration)
        {
            _beamLineRenderer.positionCount = 2;
            _beamLineRenderer.SetPosition(0, startPos);
            _beamLineRenderer.SetPosition(1, endPos);
            _beamLineRenderer.startWidth = _beamWidth;
            _beamLineRenderer.endWidth = _beamWidth * 0.4f;
            _beamLineRenderer.enabled = true;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Clamp01(1f - elapsed / Math.Max(0.01f, duration));
                Color c = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
                _beamLineRenderer.startColor = c;
                _beamLineRenderer.endColor = c;
                yield return null;
            }

            _beamLineRenderer.enabled = false;
            _beamFadeCoroutine = null;
        }

        private void HandleServerShotResolved(ShotResolutionResult result)
        {
            _combatEventManager?.PublishShotResolution(result);
            if (result.Accepted && result.DidHit && result.Damage.Applied)
            {
                _damageManager?.NotifyDamageApplied(result.HitPlayerId, result.ShooterPlayerId, result.Damage, result.HitZone);
            }
        }

        private void HandleServerPlayerEliminated(string victimId, string attackerId, double respawnAtSeconds)
        {
            _respawnManager?.ScheduleRespawn(victimId, respawnAtSeconds);
            _combatEventManager?.PublishElimination(victimId, attackerId, respawnAtSeconds);
        }

        private void HandleServerPlayerRespawned(string playerId)
        {
            _combatEventManager?.PublishRespawn(playerId);
            if (string.Equals(playerId, _localPlayerId, StringComparison.Ordinal))
            {
                _healthManager?.ApplyAuthoritativeValue(_healthManager.MaxHealth);
                _shieldManager?.ApplyAuthoritativeValue(_shieldManager.MaxShield);
                _reloadManager?.RefillInstant();
                PushHudUpdate();
            }
        }

        private void HandleFireInput() => TryFireFromCamera();
        private void HandleReloadInput() => TryReload();

        private void ConfigureLocalWeapon()
        {
            WeaponDefinition weapon = _weaponManager != null ? _weaponManager.ActiveWeapon : new WeaponDefinition();
            _reloadManager?.ConfigureWeapon(weapon);
        }

        private void PushHudUpdate()
        {
            if (_hudManager == null)
            {
                return;
            }

            WeaponDefinition weapon = _weaponManager != null ? _weaponManager.ActiveWeapon : new WeaponDefinition();
            int health = _healthManager != null ? _healthManager.CurrentHealth : 100;
            int maxHealth = _healthManager != null ? _healthManager.MaxHealth : 100;
            int shield = _shieldManager != null ? _shieldManager.CurrentShield : 50;
            int maxShield = _shieldManager != null ? _shieldManager.MaxShield : 50;
            int ammo = _reloadManager != null ? _reloadManager.CurrentAmmo : weapon.MagazineSize;
            bool reloading = _reloadManager != null && _reloadManager.IsReloading;
            float reloadProg = _reloadManager != null ? _reloadManager.ReloadProgress01 : 0f;

            _hudManager.UpdateSnapshot(new HudStatusSnapshot
            {
                WeaponName = weapon.DisplayName,
                FireModeLabel = weapon.AllowAutoFire ? "AUTO" : "SEMI-AUTO",
                CurrentAmmo = ammo,
                MagazineSize = weapon.MagazineSize,
                IsReloading = reloading,
                ReloadProgress01 = reloadProg,
                HealthValue = health,
                MaxHealthValue = maxHealth,
                Health01 = maxHealth > 0 ? (float)health / maxHealth : 0f,
                ShieldValue = shield,
                MaxShieldValue = maxShield,
                Shield01 = maxShield > 0 ? (float)shield / maxShield : 0f,
                CameraState = CameraFeedState.Streaming
            });
        }

        private void EnsureBeamRenderer()
        {
            if (_beamLineRenderer != null)
            {
                _beamLineRenderer.enabled = false;
                return;
            }

            GameObject beamObj = new GameObject("VirtualLaserBeam");
            beamObj.transform.SetParent(transform, false);
            _beamLineRenderer = beamObj.AddComponent<LineRenderer>();
            _beamLineRenderer.positionCount = 2;
            _beamLineRenderer.useWorldSpace = true;
            Shader beamShader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (beamShader != null)
            {
                _beamLineRenderer.material = new Material(beamShader);
            }
            _beamLineRenderer.enabled = false;
        }

        private void ResolveDependencies()
        {
            if (_weaponManager == null) _weaponManager = GetComponentInChildren<WeaponManager>() ?? FindFirstObjectByType<WeaponManager>();
            if (_reloadManager == null) _reloadManager = GetComponentInChildren<ReloadManager>() ?? FindFirstObjectByType<ReloadManager>();
            if (_healthManager == null) _healthManager = GetComponentInChildren<HealthManager>() ?? FindFirstObjectByType<HealthManager>();
            if (_shieldManager == null) _shieldManager = GetComponentInChildren<ShieldManager>() ?? FindFirstObjectByType<ShieldManager>();
            if (_damageManager == null) _damageManager = GetComponentInChildren<DamageManager>() ?? FindFirstObjectByType<DamageManager>();
            if (_hitboxManager == null) _hitboxManager = GetComponentInChildren<HitboxManager>() ?? FindFirstObjectByType<HitboxManager>();
            if (_hitDetectionSystem == null) _hitDetectionSystem = GetComponentInChildren<HitDetectionSystem>() ?? FindFirstObjectByType<HitDetectionSystem>();
            if (_respawnManager == null) _respawnManager = GetComponentInChildren<RespawnManager>() ?? FindFirstObjectByType<RespawnManager>();
            if (_combatEventManager == null) _combatEventManager = GetComponentInChildren<CombatEventManager>() ?? FindFirstObjectByType<CombatEventManager>();

            if (_inputService == null)
            {
                if (_inputManager == null) _inputManager = FindFirstObjectByType<InputManager>();
                _inputService = _inputManager;
            }

            if (_trackingService == null)
            {
                if (_trackingManager == null) _trackingManager = FindFirstObjectByType<ARTrackingManager>();
                _trackingService = _trackingManager;
            }

            if (_coordinateSystem == null)
            {
                if (_arenaCoordinateSystem == null) _arenaCoordinateSystem = FindFirstObjectByType<ArenaCoordinateSystem>();
                _coordinateSystem = _arenaCoordinateSystem;
            }

            if (_networkService == null)
            {
                if (_networkManager == null) _networkManager = FindFirstObjectByType<NetworkManager>();
                _networkService = _networkManager;
            }

            if (_hudManager == null)
            {
                _hudManager = FindFirstObjectByType<HUDManager>();
            }
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed) return;

            if (_inputService != null)
            {
                _inputService.FirePressed += HandleFireInput;
                _inputService.ReloadPressed += HandleReloadInput;
            }

            if (_reloadManager != null)
            {
                _reloadManager.AmmoChanged += PushHudUpdate;
                _reloadManager.ReloadCompleted += PushHudUpdate;
            }

            if (_serverCombatEngine != null)
            {
                _serverCombatEngine.ShotResolved += HandleServerShotResolved;
                _serverCombatEngine.PlayerEliminated += HandleServerPlayerEliminated;
                _serverCombatEngine.PlayerRespawned += HandleServerPlayerRespawned;
            }

            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed) return;

            if (_inputService != null)
            {
                _inputService.FirePressed -= HandleFireInput;
                _inputService.ReloadPressed -= HandleReloadInput;
            }

            if (_reloadManager != null)
            {
                _reloadManager.AmmoChanged -= PushHudUpdate;
                _reloadManager.ReloadCompleted -= PushHudUpdate;
            }

            if (_serverCombatEngine != null)
            {
                _serverCombatEngine.ShotResolved -= HandleServerShotResolved;
                _serverCombatEngine.PlayerEliminated -= HandleServerPlayerEliminated;
                _serverCombatEngine.PlayerRespawned -= HandleServerPlayerRespawned;
            }

            _eventsSubscribed = false;
        }
    }
}
