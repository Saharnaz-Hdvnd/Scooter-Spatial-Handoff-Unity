using UnityEngine;

namespace ScooterHandoff
{
    /// <summary>Lets the participant reposition a scene object with a held controller ray.</summary>
    public sealed class QuestDraggablePlacement : MonoBehaviour
    {
        [Tooltip("Optional collider used for grabbing. A bounds collider is created when empty.")]
        public Collider grabCollider;
        public Transform scooterModel;

        private void Awake()
        {
            if (scooterModel != null && StudySessionState.SelectedCondition == StudyCondition.UserControlled)
                scooterModel.Rotate(Vector3.up, 180f, Space.World);
            if (grabCollider == null) grabCollider = GetComponent<Collider>();
            if (grabCollider == null)
            {
                var box = gameObject.AddComponent<BoxCollider>();
                Bounds bounds = default;
                bool hasBounds = false;
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled) continue;
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }

                if (hasBounds)
                {
                    box.center = transform.InverseTransformPoint(bounds.center);
                    Vector3 size = transform.InverseTransformVector(bounds.size);
                    box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                }
                else box.size = Vector3.one * 0.15f;
                grabCollider = box;
            }
        }

        public bool Contains(Collider collider)
        {
            return collider != null && (collider == grabCollider || collider.transform.IsChildOf(transform));
        }
    }
}
