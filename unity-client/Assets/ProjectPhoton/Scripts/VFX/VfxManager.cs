using ProjectPhoton.Config;
using ProjectPhoton.Core.UI;
using UnityEngine;

namespace ProjectPhoton.VFX
{
    /// <summary>
    /// Object-pooled VFX coordinator spawning virtual laser beams, muzzle flashes,
    /// impact particles, and holographic shield ripples without GC spikes on mobile.
    /// </summary>
    public class VfxManager : MonoBehaviour
    {
        [SerializeField] private PhotonVisualTheme _theme;
        [SerializeField] private Material _laserMaterial;
        [SerializeField] private Material _glowMaterial;
        [SerializeField] private Material _hologramMaterial;

        private GenericObjectPool<LaserBeamVfx> _laserPool;
        private GenericObjectPool<MuzzleFlashVfx> _muzzlePool;
        private GenericObjectPool<ImpactParticleVfx> _impactPool;
        private GenericObjectPool<ShieldEffectVfx> _shieldPool;

        public int AvailableBeams => _laserPool?.AvailableCount ?? 0;
        public int AvailableImpacts => _impactPool?.AvailableCount ?? 0;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void Configure(PhotonVisualTheme theme, Material laserMat = null, Material glowMat = null, Material holoMat = null)
        {
            _theme = theme;
            if (laserMat != null) _laserMaterial = laserMat;
            if (glowMat != null) _glowMaterial = glowMat;
            if (holoMat != null) _hologramMaterial = holoMat;
            EnsureInitialized(force: true);
        }

        public void PlayLaserShot(Vector3 startWorld, Vector3 endWorld, Color beamColor, float duration = 0.12f)
        {
            EnsureInitialized();
            LaserBeamVfx beam = _laserPool.Rent();
            beam.Play(startWorld, endWorld, beamColor, duration, b => _laserPool.Return(b));
        }

        public void PlayMuzzleFlash(Vector3 position, Quaternion rotation, Color flashColor)
        {
            EnsureInitialized();
            MuzzleFlashVfx flash = _muzzlePool.Rent();
            flash.Play(position, rotation, flashColor, 0.22f, 0.07f, f => _muzzlePool.Return(f));
        }

        public void PlayImpact(Vector3 position, Color sparkColor)
        {
            EnsureInitialized();
            ImpactParticleVfx impact = _impactPool.Rent();
            impact.Play(position, sparkColor, p => _impactPool.Return(p));
        }

        public void PlayShieldHit(Vector3 position, Color shieldColor, float radius = 0.55f)
        {
            EnsureInitialized();
            ShieldEffectVfx shield = _shieldPool.Rent();
            shield.Play(position, shieldColor, radius, 0.30f, s => _shieldPool.Return(s));
        }

        private void EnsureInitialized(bool force = false)
        {
            if (_laserPool != null && !force) return;

            if (_theme == null)
            {
                _theme = Resources.Load<PhotonVisualTheme>("DefaultVisualTheme") ?? PhotonVisualTheme.CreateRuntimeDefault();
            }

            if (_laserMaterial == null) _laserMaterial = CreateFallbackMaterial("ProjectPhoton/URP/PhotonLaserBeam", "Sprites/Default");
            if (_glowMaterial == null) _glowMaterial = CreateFallbackMaterial("ProjectPhoton/URP/PhotonImpactGlow", "Sprites/Default");
            if (_hologramMaterial == null) _hologramMaterial = CreateFallbackMaterial("ProjectPhoton/URP/PhotonHologramPanel", "Universal Render Pipeline/Unlit");

            _laserPool = new GenericObjectPool<LaserBeamVfx>(
                () =>
                {
                    var go = new GameObject("PooledLaserBeam");
                    go.transform.SetParent(transform, false);
                    var comp = go.AddComponent<LaserBeamVfx>();
                    comp.Setup(_laserMaterial);
                    return comp;
                },
                initialCount: Mathf.Min(6, _theme.LaserBeamPoolSize),
                maxPoolSize: _theme.LaserBeamPoolSize,
                onReturn: b => b.gameObject.SetActive(false));

            _muzzlePool = new GenericObjectPool<MuzzleFlashVfx>(
                () =>
                {
                    var go = new GameObject("PooledMuzzleFlash");
                    go.transform.SetParent(transform, false);
                    var comp = go.AddComponent<MuzzleFlashVfx>();
                    comp.Setup(_glowMaterial);
                    return comp;
                },
                initialCount: Mathf.Min(4, _theme.MuzzleFlashPoolSize),
                maxPoolSize: _theme.MuzzleFlashPoolSize,
                onReturn: m => m.gameObject.SetActive(false));

            _impactPool = new GenericObjectPool<ImpactParticleVfx>(
                () =>
                {
                    var go = new GameObject("PooledImpactBurst");
                    go.transform.SetParent(transform, false);
                    var comp = go.AddComponent<ImpactParticleVfx>();
                    comp.Setup(_glowMaterial, _theme.MaxParticlesPerImpact);
                    return comp;
                },
                initialCount: Mathf.Min(6, _theme.ImpactBurstPoolSize),
                maxPoolSize: _theme.ImpactBurstPoolSize,
                onReturn: p => p.gameObject.SetActive(false));

            _shieldPool = new GenericObjectPool<ShieldEffectVfx>(
                () =>
                {
                    var go = new GameObject("PooledShieldRipple");
                    go.transform.SetParent(transform, false);
                    var comp = go.AddComponent<ShieldEffectVfx>();
                    comp.Setup(_hologramMaterial);
                    return comp;
                },
                initialCount: Mathf.Min(3, _theme.ShieldRipplePoolSize),
                maxPoolSize: _theme.ShieldRipplePoolSize,
                onReturn: s => s.gameObject.SetActive(false));
        }

        private static Material CreateFallbackMaterial(string primaryShader, string fallbackShader)
        {
            Shader s = Shader.Find(primaryShader) ?? Shader.Find(fallbackShader);
            return s != null ? new Material(s) : null;
        }
    }
}
