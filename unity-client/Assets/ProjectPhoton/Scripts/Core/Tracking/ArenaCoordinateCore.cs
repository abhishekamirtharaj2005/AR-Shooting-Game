using System;

namespace ProjectPhoton.Core.Tracking
{
    /// <summary>
    /// Pure-C# validated rigid coordinate conversion engine mapping device-local AR poses
    /// into the shared arena coordinate system (T_arena_from_local).
    /// Never compares raw device-local coordinates across devices.
    /// </summary>
    public sealed class ArenaCoordinateCore : IArenaCoordinateSystem
    {
        private RigidPose _arenaFromLocal = RigidPose.Identity;
        private RigidPose _localFromArena = RigidPose.Identity;

        public bool IsCalibrated { get; private set; }
        public RigidPose AlignmentTransform => _arenaFromLocal;

        public event Action<RigidPose> AlignmentChanged;
        public event Action AlignmentInvalidated;

        public bool TrySetAlignment(RigidPose arenaFromLocal)
        {
            if (!arenaFromLocal.IsValid())
            {
                return false;
            }

            _arenaFromLocal = arenaFromLocal.Normalized();
            _localFromArena = _arenaFromLocal.Inverse();
            IsCalibrated = true;
            AlignmentChanged?.Invoke(_arenaFromLocal);
            return true;
        }

        public bool ApplyBoundedDriftCorrection(RigidPose targetArenaFromLocal, float positionGain, float rotationGain)
        {
            if (!IsCalibrated || !targetArenaFromLocal.IsValid())
            {
                return false;
            }

            RigidPose normalizedTarget = targetArenaFromLocal.Normalized();
            RigidPose corrected = RigidPose.LerpSlerp(_arenaFromLocal, normalizedTarget, positionGain, rotationGain);
            if (!corrected.IsValid())
            {
                return false;
            }

            _arenaFromLocal = corrected.Normalized();
            _localFromArena = _arenaFromLocal.Inverse();
            AlignmentChanged?.Invoke(_arenaFromLocal);
            return true;
        }

        public bool TryTransformPoseToArena(RigidPose localPose, out RigidPose arenaPose)
        {
            if (!IsCalibrated || !localPose.IsValid())
            {
                arenaPose = RigidPose.Identity;
                return false;
            }

            arenaPose = RigidPose.Compose(_arenaFromLocal, localPose.Normalized());
            return arenaPose.IsValid();
        }

        public bool TryTransformPoseToLocal(RigidPose arenaPose, out RigidPose localPose)
        {
            if (!IsCalibrated || !arenaPose.IsValid())
            {
                localPose = RigidPose.Identity;
                return false;
            }

            localPose = RigidPose.Compose(_localFromArena, arenaPose.Normalized());
            return localPose.IsValid();
        }

        public bool TryTransformPointToArena(Vec3 localPoint, out Vec3 arenaPoint)
        {
            if (!IsCalibrated || !localPoint.IsFinite)
            {
                arenaPoint = Vec3.Zero;
                return false;
            }

            arenaPoint = _arenaFromLocal.TransformPoint(localPoint);
            return arenaPoint.IsFinite;
        }

        public bool TryTransformPointToLocal(Vec3 arenaPoint, out Vec3 localPoint)
        {
            if (!IsCalibrated || !arenaPoint.IsFinite)
            {
                localPoint = Vec3.Zero;
                return false;
            }

            localPoint = _localFromArena.TransformPoint(arenaPoint);
            return localPoint.IsFinite;
        }

        public void InvalidateAlignment()
        {
            if (!IsCalibrated && _arenaFromLocal.Position.SqrMagnitude < 1e-10f)
            {
                return;
            }

            IsCalibrated = false;
            _arenaFromLocal = RigidPose.Identity;
            _localFromArena = RigidPose.Identity;
            AlignmentInvalidated?.Invoke();
        }
    }
}
