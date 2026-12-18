using UnityEngine;

namespace ProjectPhoton.VFX
{
    /// <summary>
    /// Procedural spring-based sci-fi weapon animation controller (recoil kick, reload dip/tilt,
    /// idle holographic breath sway) with zero Animator state-machine overhead on mobile.
    /// </summary>
    public class WeaponAnimationController : MonoBehaviour
    {
        [SerializeField] private Transform _weaponPivot;
        [SerializeField] private float _recoilKickZ = -0.06f;
        [SerializeField] private float _recoilPitchDeg = -6.0f;
        [SerializeField] private float _recoverySpeed = 14.0f;
        [SerializeField] private float _idleSwayAmplitude = 0.004f;
        [SerializeField] private float _idleSwayFrequency = 2.0f;

        private Vector3 _baseLocalPosition;
        private Quaternion _baseLocalRotation;
        private Vector3 _recoilOffset;
        private float _recoilPitch;
        private float _reloadTiltTarget;
        private float _reloadTiltCurrent;

        private void Awake()
        {
            if (_weaponPivot == null) _weaponPivot = transform;
            _baseLocalPosition = _weaponPivot.localPosition;
            _baseLocalRotation = _weaponPivot.localRotation;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _recoilOffset = Vector3.Lerp(_recoilOffset, Vector3.zero, dt * _recoverySpeed);
            _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, dt * _recoverySpeed);
            _reloadTiltCurrent = Mathf.Lerp(_reloadTiltCurrent, _reloadTiltTarget, dt * 8f);

            float swayY = Mathf.Sin(Time.unscaledTime * _idleSwayFrequency) * _idleSwayAmplitude;
            _weaponPivot.localPosition = _baseLocalPosition + _recoilOffset + new Vector3(0f, swayY, 0f);
            _weaponPivot.localRotation = _baseLocalRotation * Quaternion.Euler(_recoilPitch + _reloadTiltCurrent, 0f, _reloadTiltCurrent * 0.45f);
        }

        public void TriggerRecoil()
        {
            _recoilOffset = new Vector3(0f, 0.015f, _recoilKickZ);
            _recoilPitch = _recoilPitchDeg;
        }

        public void SetReloading(bool isReloading)
        {
            _reloadTiltTarget = isReloading ? 24f : 0f;
        }
    }
}
