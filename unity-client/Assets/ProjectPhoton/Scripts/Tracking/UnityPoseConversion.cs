using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Converts between UnityEngine spatial types and platform-independent ProjectPhoton.Core.Tracking types.
    /// </summary>
    public static class UnityPoseConversion
    {
        public static Vec3 ToCore(Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        public static Quat ToCore(Quaternion q) => new Quat(q.x, q.y, q.z, q.w);
        public static Quaternion ToUnity(Quat q) => new Quaternion(q.X, q.Y, q.Z, q.W);

        public static RigidPose ToCore(Pose pose) => new RigidPose(ToCore(pose.position), ToCore(pose.rotation));
        public static RigidPose ToCore(Transform transform) =>
            new RigidPose(ToCore(transform.position), ToCore(transform.rotation));

        public static Pose ToUnityPose(RigidPose pose) => new Pose(ToUnity(pose.Position), ToUnity(pose.Rotation));
    }
}
