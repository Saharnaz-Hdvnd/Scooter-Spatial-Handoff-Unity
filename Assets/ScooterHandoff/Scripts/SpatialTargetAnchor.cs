using UnityEngine;

namespace ScooterHandoff
{
    public class SpatialTargetAnchor : MonoBehaviour
    {
        public string targetId;
        public string displayName;
        [Tooltip("Optional child positioned at the semantic center. If empty, bounds center is used.")]
        public Transform centerOverride;
        public Collider targetCollider;
        public Renderer targetRenderer;
        [Tooltip("Optional world-space frame/label object. It is shown only while this target is active.")]
        public GameObject cueRoot;
        public TextMesh label;

        public Vector3 WorldCenter
        {
            get
            {
                if (centerOverride != null) return centerOverride.position;
                if (targetCollider != null) return targetCollider.bounds.center;
                if (targetRenderer != null) return targetRenderer.bounds.center;
                return transform.position;
            }
        }

        public void SetCueActive(bool active)
        {
            if (targetRenderer != null) targetRenderer.enabled = active;
            if (cueRoot != null) cueRoot.SetActive(active);
            if (label != null)
            {
                label.text = displayName;
                label.gameObject.SetActive(active);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(WorldCenter, 0.025f);
        }
    }
}
