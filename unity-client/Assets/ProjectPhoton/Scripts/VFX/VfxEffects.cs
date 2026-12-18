using System;
using UnityEngine;

namespace ProjectPhoton.VFX
{
    /// <summary>
    /// Pooled lightweight virtual laser beam effect driven by ProjectPhoton/URP/PhotonLaserBeam.
    /// </summary>
    public class LaserBeamVfx : MonoBehaviour
    {
        private LineRenderer _line;
        private float _elapsed;
        private float _duration;
        private Color _baseColor;
        private bool _active;
        private Action<LaserBeamVfx> _onComplete;

        public void Setup(Material material, float width = 0.03f)
        {
            _line = GetComponent<LineRenderer>();
            if (_line == null) _line = gameObject.AddComponent<LineRenderer>();
            _line.positionCount = 2;
            _line.useWorldSpace = true;
            _line.startWidth = width;
            _line.endWidth = width * 0.45f;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            if (material != null) _line.sharedMaterial = material;
            gameObject.SetActive(false);
        }

        public void Play(Vector3 start, Vector3 end, Color color, float duration, Action<LaserBeamVfx> onComplete)
        {
            _onComplete = onComplete;
            _duration = Mathf.Max(0.04f, duration);
            _elapsed = 0f;
            _baseColor = color;
            _active = true;

            _line.SetPosition(0, start);
            _line.SetPosition(1, end);
            _line.startColor = color;
            _line.endColor = color;
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_active) return;

            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            Color faded = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 1f - t);
            _line.startColor = faded;
            _line.endColor = faded;

            if (_elapsed >= _duration)
            {
                _active = false;
                _onComplete?.Invoke(this);
            }
        }
    }

    /// <summary>
    /// Pooled lightweight muzzle flash billboard effect.
    /// </summary>
    public class MuzzleFlashVfx : MonoBehaviour
    {
        private MeshRenderer _renderer;
        private float _elapsed;
        private float _duration;
        private bool _active;
        private Action<MuzzleFlashVfx> _onComplete;
        private MaterialPropertyBlock _mpb;
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");

        public void Setup(Material material)
        {
            _mpb = new MaterialPropertyBlock();
            _renderer = GetComponent<MeshRenderer>();
            if (_renderer == null)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(transform, false);
                _renderer = quad.GetComponent<MeshRenderer>();
            }
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            if (material != null) _renderer.sharedMaterial = material;
            gameObject.SetActive(false);
        }

        public void Play(Vector3 position, Quaternion rotation, Color color, float scale = 0.22f, float duration = 0.07f, Action<MuzzleFlashVfx> onComplete = null)
        {
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = Vector3.one * scale;
            _duration = Mathf.Max(0.03f, duration);
            _elapsed = 0f;
            _active = true;
            _onComplete = onComplete;

            _mpb.SetColor(TintColorId, color);
            _renderer.SetPropertyBlock(_mpb);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_active) return;

            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            transform.localScale = Vector3.one * Mathf.Lerp(0.24f, 0.02f, t);

            if (_elapsed >= _duration)
            {
                _active = false;
                _onComplete?.Invoke(this);
            }
        }
    }

    /// <summary>
    /// Pooled mobile-budgeted impact spark particle burst (low maxParticles cap).
    /// </summary>
    public class ImpactParticleVfx : MonoBehaviour
    {
        private ParticleSystem _ps;
        private float _elapsed;
        private float _duration;
        private bool _active;
        private Action<ImpactParticleVfx> _onComplete;

        public void Setup(Material material, int maxParticles = 12)
        {
            _ps = GetComponent<ParticleSystem>();
            if (_ps == null) _ps = gameObject.AddComponent<ParticleSystem>();

            var main = _ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = Mathf.Clamp(maxParticles, 4, 24);
            main.startLifetime = 0.28f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(maxParticles, 4, 16)) });

            var shape = _ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;

            var renderer = _ps.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (material != null) renderer.sharedMaterial = material;

            gameObject.SetActive(false);
        }

        public void Play(Vector3 position, Color color, Action<ImpactParticleVfx> onComplete)
        {
            transform.position = position;
            var main = _ps.main;
            main.startColor = color;
            _duration = 0.35f;
            _elapsed = 0f;
            _active = true;
            _onComplete = onComplete;

            gameObject.SetActive(true);
            _ps.Clear();
            _ps.Play();
        }

        private void Update()
        {
            if (!_active) return;

            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed >= _duration)
            {
                _active = false;
                _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _onComplete?.Invoke(this);
            }
        }
    }

    /// <summary>
    /// Pooled holographic shield ripple bubble rendered with ProjectPhoton/URP/PhotonHologramPanel.
    /// </summary>
    public class ShieldEffectVfx : MonoBehaviour
    {
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _mpb;
        private float _elapsed;
        private float _duration;
        private bool _active;
        private Action<ShieldEffectVfx> _onComplete;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");

        public void Setup(Material material)
        {
            _mpb = new MaterialPropertyBlock();
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(transform, false);
            _renderer = sphere.GetComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            if (material != null) _renderer.sharedMaterial = material;
            gameObject.SetActive(false);
        }

        public void Play(Vector3 position, Color shieldColor, float radius = 0.55f, float duration = 0.30f, Action<ShieldEffectVfx> onComplete = null)
        {
            transform.position = position;
            transform.localScale = Vector3.one * (radius * 2f);
            _duration = Mathf.Max(0.10f, duration);
            _elapsed = 0f;
            _active = true;
            _onComplete = onComplete;

            _mpb.SetColor(BaseColorId, shieldColor);
            _mpb.SetFloat(HitFlashId, 1f);
            _renderer.SetPropertyBlock(_mpb);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_active) return;

            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            _mpb.SetFloat(HitFlashId, 1f - t);
            _renderer.SetPropertyBlock(_mpb);

            if (_elapsed >= _duration)
            {
                _active = false;
                _onComplete?.Invoke(this);
            }
        }
    }
}
