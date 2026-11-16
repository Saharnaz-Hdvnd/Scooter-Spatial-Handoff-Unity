using UnityEngine;
using UnityEngine.InputSystem;

namespace ScooterHandoff
{
    /// <summary>Shows a world-space ray from the right Quest controller and selects 3D options with its trigger.</summary>
    public sealed class QuestRayInteractor : MonoBehaviour
    {
        public Transform xrOrigin;
        public float rayLength = 5f;
        private InputAction controllerPosition;
        private InputAction controllerRotation;
        private InputAction trigger;
        private LineRenderer beam;
        private QuestRayButton hovered;

        private void OnEnable()
        {
            controllerPosition = new InputAction("Right controller position for option ray", InputActionType.Value, "<XRController>{RightHand}/devicePosition", expectedControlType: "Vector3");
            controllerRotation = new InputAction("Right controller rotation for option ray", InputActionType.Value, "<XRController>{RightHand}/deviceRotation", expectedControlType: "Quaternion");
            trigger = new InputAction("Right trigger selects option", InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
            controllerPosition.Enable(); controllerRotation.Enable(); trigger.Enable();
        }

        private void Start()
        {
            if (xrOrigin == null && Camera.main != null) xrOrigin = Camera.main.transform.parent;
            GameObject beamObject = new GameObject("Quest Option Ray");
            beamObject.transform.SetParent(transform, false);
            beam = beamObject.AddComponent<LineRenderer>();
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.startWidth = 0.004f;
            beam.endWidth = 0.002f;
            beam.material = new Material(Shader.Find("Unlit/Color"));
            beam.startColor = new Color(0.12f, 0.95f, 0.78f);
            beam.endColor = new Color(0.12f, 0.95f, 0.78f, 0.35f);
            beam.enabled = false;
        }

        private void OnDisable()
        {
            controllerPosition?.Dispose(); controllerRotation?.Dispose(); trigger?.Dispose();
            if (hovered != null) hovered.SetHighlighted(false);
        }

        private void Update()
        {
            if (beam == null || controllerPosition == null || controllerRotation == null ||
                controllerPosition.activeControl == null || controllerRotation.activeControl == null)
            {
                if (beam != null) beam.enabled = false;
                if (hovered != null) { hovered.SetHighlighted(false); hovered = null; }
                return;
            }
            Vector3 rawPosition = controllerPosition.ReadValue<Vector3>();
            Quaternion rawRotation = controllerRotation.ReadValue<Quaternion>();
            Vector3 origin = xrOrigin != null ? xrOrigin.TransformPoint(rawPosition) : rawPosition;
            Quaternion rotation = xrOrigin != null ? xrOrigin.rotation * rawRotation : rawRotation;
            Vector3 direction = rotation * Vector3.forward;
            beam.enabled = true;
            beam.SetPosition(0, origin);

            QuestRayButton nextHover = null;
            RaycastHit hit;
            Vector3 end = origin + direction * rayLength;
            if (Physics.Raycast(origin, direction, out hit, rayLength))
            {
                end = hit.point;
                nextHover = hit.collider.GetComponentInParent<QuestRayButton>();
                if (trigger.WasPressedThisFrame() && nextHover != null) nextHover.Select();
            }
            beam.SetPosition(1, end);
            if (hovered != nextHover)
            {
                if (hovered != null) hovered.SetHighlighted(false);
                hovered = nextHover;
                if (hovered != null) hovered.SetHighlighted(true);
            }
        }
    }
}
