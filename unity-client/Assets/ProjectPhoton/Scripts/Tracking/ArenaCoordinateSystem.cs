using System;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Single source of truth for converting device-local ARCore coordinates into Project Photon's
    /// shared Arena Coordinate System using validated rigid SE(3) transforms.
    /// </summary>
    public class ArenaCoordinateSystem : MonoBehaviour, IArenaCoordinateSystem
    {
        private readonly ArenaCoordinateCore _core = new ArenaCoordinateCore();

        public bool IsCalibrated => _core.IsCalibrated;
        public RigidPose AlignmentTransform => _core.AlignmentTransform;

        public event Action<RigidPose> AlignmentChanged;
        public event Action AlignmentInvalidated;

        private void Awake()
        {
            _core.AlignmentChanged += HandleAlignmentChanged;
            _core.AlignmentInvalidated += HandleAlignmentInvalidated;
        }

        private void OnDestroy()
        {
            _core.AlignmentChanged -= HandleAlignmentChanged;
            _core.AlignmentInvalidated -= HandleAlignmentInvalidated;
        }

        public bool TrySetAlignment(RigidPose arenaFromLocal) => _core.TrySetAlignment(arenaFromLocal);

        public bool ApplyBoundedDriftCorrection(RigidPose targetArenaFromLocal, float positionGain, float rotationGain) =>
            _core.ApplyBoundedDriftCorrection(targetArenaFromLocal, positionGain, rotationGain);

        public bool TryTransformPoseToArena(RigidPose localPose, out RigidPose arenaPose) =>
            _core.TryTransformPoseToArena(localPose, out arenaPose);

        public bool TryTransformPoseToLocal(RigidPose arenaPose, out RigidPose localPose) =>
            _core.TryTransformPoseToLocal(arenaPose, out localPose);

        public bool TryTransformPointToArena(Vec3 localPoint, out Vec3 arenaPoint) =>
            _core.TryTransformPointToArena(localPoint, out arenaPoint);

        public bool TryTransformPointToLocal(Vec3 arenaPoint, out Vec3 localPoint) =>
            _core.TryTransformPointToLocal(arenaPoint, out localPoint);

        public bool TryTransformUnityPoseToArena(Pose localPose, out Pose arenaPose)
        {
            if (_core.TryTransformPoseToArena(UnityPoseConversion.ToCore(localPose), out RigidPose converted))
            {
                arenaPose = UnityPoseConversion.ToUnityPose(converted);
                return true;
            }

            arenaPose = Pose.identity;
            return false;
        }

        public bool TryTransformUnityPoseToLocal(Pose arenaPose, out Pose localPose)
        {
            if (_core.TryTransformPoseToLocal(UnityPoseConversion.ToCore(arenaPose), out RigidPose converted))
            {
                localPose = UnityPoseConversion.ToUnityPose(converted);
                return true;
            }

            localPose = Pose.identity;
            return false;
        }

        public void InvalidateAlignment() => _core.InvalidateAlignment();

        private void HandleAlignmentChanged(RigidPose pose) => AlignmentChanged?.Invoke(pose);
        private void HandleAlignmentInvalidated() => AlignmentInvalidated?.Invoke();

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!IsCalibrated)
            {
                return;
            }

            if (TryTransformUnityPoseToLocal(Pose.identity, out Pose localOrigin))
            {
                Gizmos.color = Color.red;
                Gizmos.DrawRay(localOrigin.position, localOrigin.rotation * Vector3.right * 0.5f);
                Gizmos.color = Color.green;
                Gizmos.DrawRay(localOrigin.position, localOrigin.rotation * Vector3.up * 0.5f);
                Gizmos.color = Color.blue;
                Gizmos.DrawRay(localOrigin.position, localOrigin.rotation * Vector3.forward * 0.5f);
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(localOrigin.position, 0.08f);
            }
        }
#endif
    }
}
