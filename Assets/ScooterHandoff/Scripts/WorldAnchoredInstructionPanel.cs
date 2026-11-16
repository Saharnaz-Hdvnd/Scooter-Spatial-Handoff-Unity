using UnityEngine;

namespace ScooterHandoff
{
    /// <summary>Places the guidance card in front of the participant once at task start.
    /// It remains fixed in room/world space; it is not attached to a scooter part.
    /// </summary>
    public sealed class WorldAnchoredInstructionPanel : MonoBehaviour
    {
        [Min(0.6f)] public float distanceMeters = 1.15f;
        public float heightOffsetMeters = -0.08f;

        private void Start()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 horizontalForward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (horizontalForward.sqrMagnitude < 0.001f) horizontalForward = Vector3.forward;
            Vector3 position = camera.transform.position + horizontalForward * 1.42f
                - camera.transform.right * 0.38f + Vector3.up * 0.26f;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(-horizontalForward, Vector3.up));
        }
    }
}
