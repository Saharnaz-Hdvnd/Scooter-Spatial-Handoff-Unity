using System.Collections;
using UnityEngine;

namespace ScooterHandoff
{
    /// <summary>Places the instruction card once from the participant's initial view.
    /// The card is then fixed in room space and does not follow head movement.
    /// </summary>
    public sealed class WorldAnchoredInstructionPanel : MonoBehaviour
    {
        [Min(0.8f)] public float distanceMeters = 1.75f;
        [Tooltip("Negative values place the panel to the participant's initial left.")]
        public float lateralOffsetMeters = -1.05f;
        public float heightOffsetMeters = -0.18f;

        private IEnumerator Start()
        {
            Camera camera = Camera.main;
            if (camera == null) yield break;
            yield return WaitForInitialHeadsetPose(camera);
            AnchorAtInitialView(transform, camera, distanceMeters, lateralOffsetMeters, heightOffsetMeters);
        }

        public static IEnumerator WaitForInitialHeadsetPose(Camera camera)
        {
            // The task scene can start before OpenXR has applied the first tracked
            // head pose. Wait up to two seconds so we do not anchor UI at floor level.
            for (int frame = 0; frame < 120; frame++)
            {
                if (camera != null)
                {
                    float y = camera.transform.position.y;
                    if (y >= 0.8f && y <= 2.5f) yield break;
                }
                yield return null;
            }
        }

        public static void AnchorAtInitialView(Transform panel, Camera camera,
            float distanceMeters, float lateralOffsetMeters, float heightOffsetMeters)
        {
            if (panel == null || camera == null) return;

            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            // Detach before setting the pose so the panel remains fixed in room space
            // when the participant turns or recenters the headset.
            panel.SetParent(null, true);
            Vector3 viewPosition = camera.transform.position;
            // With floor-origin tracking, an uninitialized camera remains at y=0.
            // Use a standing eye-height fallback if pose tracking did not arrive in
            // time; the resulting card center is still around chest/eye height.
            if (viewPosition.y < 0.8f || viewPosition.y > 2.5f)
                viewPosition.y = 1.6f;

            panel.position = viewPosition + forward * distanceMeters +
                right * lateralOffsetMeters + Vector3.up * heightOffsetMeters;
            panel.rotation = Quaternion.LookRotation(-forward, Vector3.up);
        }
    }
}
