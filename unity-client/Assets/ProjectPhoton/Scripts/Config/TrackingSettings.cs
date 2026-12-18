using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// Configurable ScriptableObject defining the arena's reference markers (unique IDs + Arena poses),
    /// hybrid pose filter settings, lighting/degradation thresholds, and combat safety policy.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultTrackingSettings", menuName = "Project Photon/Tracking Settings", order = 2)]
    public class TrackingSettings : ScriptableObject
    {
        [Header("Tracking Quality & Filtering Policy")]
        [SerializeField] private TrackingQualityPolicy _policy = new TrackingQualityPolicy();

        [Header("Fixed Visual Arena Markers (Unique IDs)")]
        [SerializeField] private List<MarkerReferenceDefinition> _referenceMarkers = new List<MarkerReferenceDefinition>();

        [Header("Optional Hardware Extensions")]
        [SerializeField] private bool _enableOptionalUwbExtension;

        public TrackingQualityPolicy Policy
        {
            get
            {
                if (_policy == null)
                {
                    _policy = new TrackingQualityPolicy();
                }

                _policy.ValidateAndClamp();
                return _policy;
            }
        }

        public IReadOnlyList<MarkerReferenceDefinition> ReferenceMarkers => _referenceMarkers;
        public bool EnableOptionalUwbExtension => _enableOptionalUwbExtension;

        public event Action SettingsChanged;

        private void OnValidate()
        {
            if (_policy == null)
            {
                _policy = new TrackingQualityPolicy();
            }

            _policy.ValidateAndClamp();
            WarnOnDuplicateMarkerIds();
            SettingsChanged?.Invoke();
        }

        public void ApplyData(TrackingQualityPolicy policy, IEnumerable<MarkerReferenceDefinition> markers, bool enableUwb = false)
        {
            _policy = policy ?? new TrackingQualityPolicy();
            _policy.ValidateAndClamp();

            _referenceMarkers = new List<MarkerReferenceDefinition>();
            if (markers != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (MarkerReferenceDefinition def in markers)
                {
                    if (def == null || !def.IsValidDefinition())
                    {
                        continue;
                    }

                    if (!seen.Add(def.MarkerId))
                    {
                        Debug.LogWarning($"[TrackingSettings] Duplicate marker ID '{def.MarkerId}' skipped.");
                        continue;
                    }

                    _referenceMarkers.Add(def);
                }
            }

            _enableOptionalUwbExtension = enableUwb;
            SettingsChanged?.Invoke();
        }

        /// <summary>
        /// Creates a default 4-marker 10m x 10m indoor/outdoor arena definition for testing and calibration.
        /// </summary>
        public static List<MarkerReferenceDefinition> CreateDefaultArenaMarkers()
        {
            return new List<MarkerReferenceDefinition>
            {
                new MarkerReferenceDefinition
                {
                    MarkerId = "PHOTON_MARKER_ORIGIN_N",
                    DisplayName = "North Origin Anchor",
                    ArenaPose = new RigidPose(new Vec3(0f, 1.2f, 5.0f), Quat.FromYawDegrees(180f)),
                    PhysicalWidthMeters = 0.25f,
                    PhysicalHeightMeters = 0.25f,
                    ReliabilityWeight = 1.0f,
                    IsPrimaryOrigin = true
                },
                new MarkerReferenceDefinition
                {
                    MarkerId = "PHOTON_MARKER_EAST",
                    DisplayName = "East Wall Anchor",
                    ArenaPose = new RigidPose(new Vec3(5.0f, 1.2f, 0f), Quat.FromYawDegrees(-90f)),
                    PhysicalWidthMeters = 0.25f,
                    PhysicalHeightMeters = 0.25f,
                    ReliabilityWeight = 1.0f,
                    IsPrimaryOrigin = false
                },
                new MarkerReferenceDefinition
                {
                    MarkerId = "PHOTON_MARKER_SOUTH",
                    DisplayName = "South Wall Anchor",
                    ArenaPose = new RigidPose(new Vec3(0f, 1.2f, -5.0f), Quat.FromYawDegrees(0f)),
                    PhysicalWidthMeters = 0.25f,
                    PhysicalHeightMeters = 0.25f,
                    ReliabilityWeight = 1.0f,
                    IsPrimaryOrigin = false
                },
                new MarkerReferenceDefinition
                {
                    MarkerId = "PHOTON_MARKER_WEST",
                    DisplayName = "West Wall Anchor",
                    ArenaPose = new RigidPose(new Vec3(-5.0f, 1.2f, 0f), Quat.FromYawDegrees(90f)),
                    PhysicalWidthMeters = 0.25f,
                    PhysicalHeightMeters = 0.25f,
                    ReliabilityWeight = 1.0f,
                    IsPrimaryOrigin = false
                }
            };
        }

        public static TrackingSettings CreateRuntimeDefault()
        {
            var instance = CreateInstance<TrackingSettings>();
            instance.ApplyData(new TrackingQualityPolicy(), CreateDefaultArenaMarkers(), enableUwb: false);
            return instance;
        }

        private void WarnOnDuplicateMarkerIds()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _referenceMarkers.Count; i++)
            {
                MarkerReferenceDefinition def = _referenceMarkers[i];
                if (def == null || string.IsNullOrWhiteSpace(def.MarkerId))
                {
                    continue;
                }

                if (!seen.Add(def.MarkerId))
                {
                    Debug.LogWarning($"[TrackingSettings] Duplicate MarkerId detected: '{def.MarkerId}'. Each reference marker must have a unique ID.");
                }
            }
        }
    }
}
