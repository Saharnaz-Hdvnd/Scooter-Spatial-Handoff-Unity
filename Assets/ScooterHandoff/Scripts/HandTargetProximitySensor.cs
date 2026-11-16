using UnityEngine;
using UnityEngine.Events;

namespace ScooterHandoff
{
    [System.Serializable]
    public class TargetCandidateEvent : UnityEvent<string> { }

    public class HandTargetProximitySensor : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public Transform handPosition;
        [Min(0.01f)] public float pickupCandidateDistanceMeters = 0.12f;
        [Tooltip("Set by a hand/controller adapter. Proximity by itself is not a grasp.")]
        public bool graspSignal;
        public TargetCandidateEvent onPickupCandidate = new TargetCandidateEvent();

        private string lastCandidate;
        private bool wasCloseAndGrasping;
        private SpatialTargetAnchor[] registeredTargets;

        private void Awake()
        {
            registeredTargets = FindObjectsByType<SpatialTargetAnchor>(FindObjectsSortMode.None);
        }

        public void SetGraspSignal(bool isGrasping)
        {
            graspSignal = isGrasping;
        }

        private void Update()
        {
            if (runner == null || handPosition == null || !graspSignal)
            {
                wasCloseAndGrasping = false;
                lastCandidate = null;
                return;
            }

            float nearestDistance = float.MaxValue;
            SpatialTargetAnchor nearest = null;
            if (registeredTargets == null)
                registeredTargets = FindObjectsByType<SpatialTargetAnchor>(FindObjectsSortMode.None);
            for (int i = 0; i < registeredTargets.Length; i++)
            {
                SpatialTargetAnchor candidate = registeredTargets[i];
                if (candidate == null || !runner.IsActiveTarget(candidate.targetId)) continue;
                float distance = Vector3.Distance(handPosition.position, candidate.WorldCenter);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = candidate;
                }
            }

            bool closeAndGrasping = nearest != null && nearestDistance <= pickupCandidateDistanceMeters;
            if (closeAndGrasping && (!wasCloseAndGrasping || nearest.targetId != lastCandidate))
            {
                lastCandidate = nearest.targetId;
                runner.ReportPickupCandidate(lastCandidate, nearestDistance);
                onPickupCandidate.Invoke(lastCandidate);
                Debug.Log("Pickup candidate only: " + lastCandidate + " at " +
                    nearestDistance.ToString("F3") + " m. This does not mark the task complete.");
            }

            wasCloseAndGrasping = closeAndGrasping;
        }
    }
}
