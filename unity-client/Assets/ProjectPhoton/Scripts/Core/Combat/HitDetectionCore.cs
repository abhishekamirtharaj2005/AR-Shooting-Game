using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Combat
{
    public struct TargetHitboxVolume
    {
        public string PlayerId;
        public RigidPose ArenaPose;
    }

    /// <summary>
    /// Deterministic analytic ray intersection tests (Sphere, Vertical Capsule, and AABB)
    /// in Shared Arena Coordinates for server-authoritative hit detection and LOS checks.
    /// </summary>
    public static class HitDetectionCore
    {
        public static bool TryNormalizeDirection(Vec3 dir, out Vec3 normalized)
        {
            if (!dir.IsFinite)
            {
                normalized = Vec3.Zero;
                return false;
            }

            float mag = dir.Magnitude;
            if (mag < 1e-5f)
            {
                normalized = Vec3.Zero;
                return false;
            }

            normalized = dir * (1f / mag);
            return normalized.IsFinite;
        }

        public static HitDetectionResult EvaluateShotRay(
            Vec3 origin,
            Vec3 unitDir,
            float maxRangeMeters,
            PlayerHitboxDefinition hitbox,
            IReadOnlyList<TargetHitboxVolume> targets,
            IReadOnlyList<ArenaObstacleBox> obstacles)
        {
            hitbox ??= new PlayerHitboxDefinition();

            float closestObstacleDist = maxRangeMeters + 1f;
            string hitObstacleId = string.Empty;

            if (obstacles != null)
            {
                for (int i = 0; i < obstacles.Count; i++)
                {
                    if (IntersectRayAabb(origin, unitDir, obstacles[i].Min, obstacles[i].Max, maxRangeMeters, out float d) &&
                        d < closestObstacleDist)
                    {
                        closestObstacleDist = d;
                        hitObstacleId = obstacles[i].ObstacleId;
                    }
                }
            }

            float closestTargetDist = maxRangeMeters + 1f;
            string hitPlayerId = string.Empty;
            HitboxZone hitZone = HitboxZone.Torso;

            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    TargetHitboxVolume target = targets[i];
                    if (string.IsNullOrWhiteSpace(target.PlayerId) || !target.ArenaPose.IsValid())
                    {
                        continue;
                    }

                    // Head sphere (checked relative to tracked camera pose)
                    Vec3 headCenter = target.ArenaPose.Position + new Vec3(0f, hitbox.HeadOffsetY, 0f);
                    if (IntersectRaySphere(origin, unitDir, headCenter, hitbox.HeadRadius, maxRangeMeters, out float headDist) &&
                        headDist < closestTargetDist)
                    {
                        closestTargetDist = headDist;
                        hitPlayerId = target.PlayerId;
                        hitZone = HitboxZone.Head;
                    }

                    // Torso vertical capsule
                    Vec3 bottom = target.ArenaPose.Position + new Vec3(0f, hitbox.TorsoBottomOffsetY, 0f);
                    Vec3 top = target.ArenaPose.Position + new Vec3(0f, hitbox.TorsoTopOffsetY, 0f);
                    if (IntersectRayVerticalCapsule(origin, unitDir, bottom, top, hitbox.TorsoRadius, maxRangeMeters, out float torsoDist) &&
                        torsoDist < closestTargetDist)
                    {
                        closestTargetDist = torsoDist;
                        hitPlayerId = target.PlayerId;
                        hitZone = HitboxZone.Torso;
                    }
                }
            }

            bool hitObstacleFirst = !string.IsNullOrEmpty(hitObstacleId) && closestObstacleDist <= closestTargetDist;
            if (hitObstacleFirst)
            {
                return new HitDetectionResult
                {
                    DidHitPlayer = false,
                    BlockedByObstacle = true,
                    ObstacleId = hitObstacleId,
                    DistanceMeters = closestObstacleDist,
                    HitPointArena = origin + unitDir * closestObstacleDist
                };
            }

            if (!string.IsNullOrEmpty(hitPlayerId) && closestTargetDist <= maxRangeMeters)
            {
                return new HitDetectionResult
                {
                    DidHitPlayer = true,
                    BlockedByObstacle = false,
                    TargetPlayerId = hitPlayerId,
                    HitZone = hitZone,
                    DistanceMeters = closestTargetDist,
                    HitPointArena = origin + unitDir * closestTargetDist
                };
            }

            return new HitDetectionResult
            {
                DidHitPlayer = false,
                BlockedByObstacle = false,
                DistanceMeters = maxRangeMeters,
                HitPointArena = origin + unitDir * maxRangeMeters
            };
        }

        public static bool IntersectRaySphere(Vec3 origin, Vec3 unitDir, Vec3 center, float radius, float maxDist, out float tHit)
        {
            tHit = 0f;
            Vec3 oc = origin - center;
            float b = Vec3.Dot(oc, unitDir);
            float c = Vec3.Dot(oc, oc) - radius * radius;
            float disc = b * b - c;
            if (disc < 0f)
            {
                return false;
            }

            float sqrtD = (float)Math.Sqrt(disc);
            float t = -b - sqrtD;
            if (t < 0f)
            {
                t = -b + sqrtD;
            }

            if (t < 0f || t > maxDist)
            {
                return false;
            }

            tHit = t;
            return true;
        }

        public static bool IntersectRayVerticalCapsule(Vec3 origin, Vec3 unitDir, Vec3 bottom, Vec3 top, float radius, float maxDist, out float tHit)
        {
            tHit = float.MaxValue;
            bool found = false;

            // End-cap spheres
            if (IntersectRaySphere(origin, unitDir, bottom, radius, maxDist, out float tBottom) && tBottom < tHit)
            {
                tHit = tBottom;
                found = true;
            }

            if (IntersectRaySphere(origin, unitDir, top, radius, maxDist, out float tTop) && tTop < tHit)
            {
                tHit = tTop;
                found = true;
            }

            // Infinite vertical cylinder around X/Z axis clamped to [bottom.Y, top.Y]
            float ox = origin.X - bottom.X;
            float oz = origin.Z - bottom.Z;
            float a = unitDir.X * unitDir.X + unitDir.Z * unitDir.Z;
            if (a > 1e-6f)
            {
                float b = 2f * (ox * unitDir.X + oz * unitDir.Z);
                float c = ox * ox + oz * oz - radius * radius;
                float disc = b * b - 4f * a * c;
                if (disc >= 0f)
                {
                    float sqrtD = (float)Math.Sqrt(disc);
                    float t0 = (-b - sqrtD) / (2f * a);
                    float t1 = (-b + sqrtD) / (2f * a);

                    if (TryCheckCylinderHit(origin, unitDir, bottom.Y, top.Y, t0, maxDist) && t0 < tHit)
                    {
                        tHit = t0;
                        found = true;
                    }

                    if (TryCheckCylinderHit(origin, unitDir, bottom.Y, top.Y, t1, maxDist) && t1 < tHit)
                    {
                        tHit = t1;
                        found = true;
                    }
                }
            }

            return found;
        }

        private static bool TryCheckCylinderHit(Vec3 origin, Vec3 unitDir, float minY, float maxY, float t, float maxDist)
        {
            if (t < 0f || t > maxDist)
            {
                return false;
            }

            float y = origin.Y + unitDir.Y * t;
            return y >= minY && y <= maxY;
        }

        public static bool IntersectRayAabb(Vec3 origin, Vec3 unitDir, Vec3 min, Vec3 max, float maxDist, out float tHit)
        {
            tHit = 0f;
            float tMin = 0f;
            float tMax = maxDist;

            if (!SlabCheck(origin.X, unitDir.X, min.X, max.X, ref tMin, ref tMax)) return false;
            if (!SlabCheck(origin.Y, unitDir.Y, min.Y, max.Y, ref tMin, ref tMax)) return false;
            if (!SlabCheck(origin.Z, unitDir.Z, min.Z, max.Z, ref tMin, ref tMax)) return false;

            tHit = tMin;
            return tMin >= 0f && tMin <= maxDist;
        }

        private static bool SlabCheck(float o, float d, float min, float max, ref float tMin, ref float tMax)
        {
            if (Math.Abs(d) < 1e-6f)
            {
                return o >= min && o <= max;
            }

            float invD = 1f / d;
            float t1 = (min - o) * invD;
            float t2 = (max - o) * invD;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }

            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            return tMin <= tMax;
        }
    }
}
