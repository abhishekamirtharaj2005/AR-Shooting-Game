using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Detects fixed visual arena reference markers using AR Foundation 6 ARTrackedImageManager.trackablesChanged.
    /// Tracks marker occlusion, staleness, and unique reference IDs.
    /// NOTE: Marker observations only anchor and recover localization; ARCore VIO handles continuous tracking between observations.
    /// </summary>
    public class MarkerTrackingManager : MonoBehaviour, IMarkerTrackingService
    {
        [Header("AR Foundation 6 Image Tracking")]
        [SerializeField] private ARTrackedImageManager _trackedImageManager;
        [SerializeField] private XRReferenceImageLibrary _referenceLibrary;

        [Header("Observation Settings")]
        [SerializeField] private float _occlusionTimeoutSeconds = 1.5f;

        private readonly Dictionary<string, MarkerObservation> _activeObservations =
            new Dictionary<string, MarkerObservation>(StringComparer.Ordinal);
        private readonly Dictionary<TrackableId, string> _trackableIdToMarkerId =
            new Dictionary<TrackableId, string>();
        private readonly HashSet<string> _occludedMarkers = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _staleKeysBuffer = new List<string>(8);

        public int ActiveMarkerCount => _activeObservations.Count;
        public int OccludedMarkerCount => _occludedMarkers.Count;
        public string LastDetectedMarkerId { get; private set; } = string.Empty;
        public double LastValidObservationTimestamp { get; private set; } = -1.0;

        public event Action<MarkerObservation> MarkerObserved;
        public event Action<string> MarkerOccludedOrLost;

        private void Awake()
        {
            if (_trackedImageManager == null)
            {
                _trackedImageManager = FindFirstObjectByType<ARTrackedImageManager>();
            }

            ConfigureTrackedImageManager();
        }

        private void OnEnable()
        {
            if (_trackedImageManager != null)
            {
                _trackedImageManager.trackablesChanged.AddListener(OnTrackablesChanged);
            }
        }

        private void OnDisable()
        {
            if (_trackedImageManager != null)
            {
                _trackedImageManager.trackablesChanged.RemoveListener(OnTrackablesChanged);
            }
        }

        private void Update()
        {
            PruneStaleOrOccludedObservations(Time.realtimeSinceStartupAsDouble);
        }

        public void Configure(ARTrackedImageManager trackedImageManager, XRReferenceImageLibrary referenceLibrary = null)
        {
            if (_trackedImageManager != null && isActiveAndEnabled)
            {
                _trackedImageManager.trackablesChanged.RemoveListener(OnTrackablesChanged);
            }

            _trackedImageManager = trackedImageManager;
            if (referenceLibrary != null)
            {
                _referenceLibrary = referenceLibrary;
            }

            ConfigureTrackedImageManager();

            if (_trackedImageManager != null && isActiveAndEnabled)
            {
                _trackedImageManager.trackablesChanged.AddListener(OnTrackablesChanged);
            }
        }

        public IReadOnlyCollection<MarkerObservation> GetActiveObservations() => _activeObservations.Values;

        /// <summary>
        /// Allows deterministic unit/PlayMode testing or future external marker detectors (e.g., AprilTag/OpenCV).
        /// </summary>
        public void InjectSyntheticObservation(MarkerObservation observation)
        {
            ProcessObservation(observation);
        }

        public void ClearObservations()
        {
            _activeObservations.Clear();
            _occludedMarkers.Clear();
            _trackableIdToMarkerId.Clear();
            LastDetectedMarkerId = string.Empty;
            LastValidObservationTimestamp = -1.0;
        }

        private void ConfigureTrackedImageManager()
        {
            if (_trackedImageManager == null)
            {
                return;
            }

            // Arena markers are fixed in the physical venue; zero moving images minimizes mobile CPU cost.
            _trackedImageManager.requestedMaxNumberOfMovingImages = 0;

            if (_referenceLibrary != null)
            {
                _trackedImageManager.referenceLibrary = _referenceLibrary;
            }
        }

        private void OnTrackablesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> eventArgs)
        {
            double now = Time.realtimeSinceStartupAsDouble;

            for (int i = 0; i < eventArgs.added.Count; i++)
            {
                HandleTrackedImage(eventArgs.added[i], now);
            }

            for (int i = 0; i < eventArgs.updated.Count; i++)
            {
                HandleTrackedImage(eventArgs.updated[i], now);
            }

            foreach (KeyValuePair<TrackableId, ARTrackedImage> removedPair in eventArgs.removed)
            {
                string markerId = null;
                if (removedPair.Value != null && removedPair.Value.referenceImage != null)
                {
                    markerId = removedPair.Value.referenceImage.name;
                }
                else if (_trackableIdToMarkerId.TryGetValue(removedPair.Key, out string cachedId))
                {
                    markerId = cachedId;
                }

                _trackableIdToMarkerId.Remove(removedPair.Key);

                if (!string.IsNullOrWhiteSpace(markerId))
                {
                    MarkMarkerOccludedOrLost(markerId);
                }
            }
        }

        private void HandleTrackedImage(ARTrackedImage image, double now)
        {
            if (image == null || image.referenceImage == null)
            {
                return;
            }

            string markerId = image.referenceImage.name;
            if (string.IsNullOrWhiteSpace(markerId))
            {
                return;
            }

            _trackableIdToMarkerId[image.trackableId] = markerId;

            MarkerTrackingQuality quality = MapTrackingState(image.trackingState);
            bool isOccluded = image.trackingState != TrackingState.Tracking;

            var observation = new MarkerObservation
            {
                MarkerId = markerId,
                LocalPose = UnityPoseConversion.ToCore(image.transform),
                Quality = quality,
                TimestampSeconds = now,
                Confidence01 = quality == MarkerTrackingQuality.Full ? 0.95f : (quality == MarkerTrackingQuality.Limited ? 0.45f : 0f),
                IsOccluded = isOccluded
            };

            ProcessObservation(observation);
        }

        private void ProcessObservation(MarkerObservation observation)
        {
            if (string.IsNullOrWhiteSpace(observation.MarkerId))
            {
                return;
            }

            if (observation.IsOccluded || observation.Quality == MarkerTrackingQuality.None || !observation.LocalPose.IsValid())
            {
                MarkMarkerOccludedOrLost(observation.MarkerId);
                return;
            }

            _occludedMarkers.Remove(observation.MarkerId);
            _activeObservations[observation.MarkerId] = observation;
            LastDetectedMarkerId = observation.MarkerId;
            LastValidObservationTimestamp = observation.TimestampSeconds;

            MarkerObserved?.Invoke(observation);
        }

        private void MarkMarkerOccludedOrLost(string markerId)
        {
            bool removed = _activeObservations.Remove(markerId);
            bool newlyOccluded = _occludedMarkers.Add(markerId);
            if (removed || newlyOccluded)
            {
                MarkerOccludedOrLost?.Invoke(markerId);
            }
        }

        private void PruneStaleOrOccludedObservations(double now)
        {
            if (_activeObservations.Count == 0)
            {
                return;
            }

            _staleKeysBuffer.Clear();
            foreach (KeyValuePair<string, MarkerObservation> kvp in _activeObservations)
            {
                if (now - kvp.Value.TimestampSeconds > _occlusionTimeoutSeconds)
                {
                    _staleKeysBuffer.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _staleKeysBuffer.Count; i++)
            {
                MarkMarkerOccludedOrLost(_staleKeysBuffer[i]);
            }
        }

        private static MarkerTrackingQuality MapTrackingState(TrackingState state)
        {
            return state switch
            {
                TrackingState.Tracking => MarkerTrackingQuality.Full,
                TrackingState.Limited => MarkerTrackingQuality.Limited,
                _ => MarkerTrackingQuality.None
            };
        }
    }
}
