using System.Collections.Generic;
using UnityEngine;

namespace ScooterHandoff
{
    // Uses head orientation as a coarse target-acquisition signal. It is not eye gaze,
    // attention, or proof that the participant recognized the object.
    public class HeadPoseTargetAcquisition : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public Transform headPose;
        public SpatialTargetAnchor[] registeredTargets;
        [Range(1f, 45f)] public float acquisitionConeDegrees = 14f;
        [Min(0.1f)] public float maximumDistanceMeters = 3f;
        [Min(0.1f)] public float dwellSeconds = 0.7f;

        private readonly Dictionary<string, float> dwellByTarget = new Dictionary<string, float>();
        private readonly HashSet<string> reportedThisAction = new HashSet<string>();
        private string lastActionId;

        private void Update()
        {
            if (runner == null || headPose == null || runner.CurrentPhase != GuidancePhase.Find) return;
            TaskAction action = runner.CurrentAction;
            if (action == null) return;

            if (action.actionId != lastActionId)
            {
                lastActionId = action.actionId;
                dwellByTarget.Clear();
                reportedThisAction.Clear();
            }

            if (registeredTargets == null) return;
            for (int i = 0; i < registeredTargets.Length; i++)
            {
                SpatialTargetAnchor target = registeredTargets[i];
                if (target == null || !runner.IsActiveTarget(target.targetId) ||
                    reportedThisAction.Contains(target.targetId)) continue;

                Vector3 toTarget = target.WorldCenter - headPose.position;
                float distance = toTarget.magnitude;
                float angle = Vector3.Angle(headPose.forward, toTarget);
                bool inside = distance <= maximumDistanceMeters && angle <= acquisitionConeDegrees;

                if (!inside)
                {
                    dwellByTarget[target.targetId] = 0f;
                    continue;
                }

                float dwell = 0f;
                dwellByTarget.TryGetValue(target.targetId, out dwell);
                dwell += Time.deltaTime;
                dwellByTarget[target.targetId] = dwell;
                if (dwell >= dwellSeconds)
                {
                    reportedThisAction.Add(target.targetId);
                    runner.ReportTargetSeen(target.targetId);
                }
            }
        }
    }
}
