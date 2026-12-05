using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Management;
using UnityEngine.XR;

namespace ScooterHandoff
{
    /// <summary>Invisible right-controller pointer with trigger selection; hand pinch remains a fallback.</summary>
    public sealed class QuestRayInteractor : MonoBehaviour
    {
        private static QuestRayInteractor activeInteractor;
        public Transform xrOrigin;
        public float rayLength = 5f;
        [Range(0.01f, 0.08f)] public float pinchDistanceMeters = 0.035f;
        private InputAction controllerPosition;
        private InputAction controllerRotation;
        private InputAction trigger;
        private InputAction controllerTracked;
        private QuestRayButton hovered;
        private QuestDraggablePlacement dragging;
        private float dragDistance;
        private Vector3 dragOffset;
        private Quaternion trackedRotation, initialControllerRotation, initialObjectRotation;
        private readonly List<XRHandSubsystem> handSubsystems = new List<XRHandSubsystem>();
        private XRHandSubsystem handSubsystem;
        private bool previousPinch;
        private bool taskSelectionArmed;
        private float neutralDuration;
        private bool previousControllerTrigger;
        private UnityEngine.XR.InputDevice rightController;

        private void Awake()
        {
            if (activeInteractor != null && activeInteractor != this)
            {
                Debug.LogWarning("Duplicate Quest option interactor removed; keeping one.");
                Destroy(gameObject);
                return;
            }
            activeInteractor = this;
        }

        private void OnEnable()
        {
            controllerPosition = new InputAction("Right controller position", InputActionType.Value,
                "<XRController>{RightHand}/devicePosition", expectedControlType: "Vector3");
            controllerRotation = new InputAction("Right controller rotation", InputActionType.Value,
                "<XRController>{RightHand}/deviceRotation", expectedControlType: "Quaternion");
            trigger = new InputAction("Right trigger selects option", InputActionType.Button,
                "<XRController>{RightHand}/triggerPressed");
            controllerTracked = new InputAction("Right controller tracking state", InputActionType.Value,
                "<XRController>{RightHand}/isTracked", expectedControlType: "Button");
            controllerPosition.Enable();
            controllerRotation.Enable();
            trigger.Enable();
            controllerTracked.Enable();
        }

        private void Start()
        {
            if (xrOrigin == null && Camera.main != null) xrOrigin = Camera.main.transform.parent;
            // Deliberately draw no line. The controller still raycasts the buttons and
            // highlights the one it points at; pulling the trigger selects it.
        }

        private void OnDestroy()
        {
            if (activeInteractor == this) activeInteractor = null;
        }

        private void OnDisable()
        {
            controllerPosition?.Dispose();
            controllerRotation?.Dispose();
            trigger?.Dispose();
            controllerTracked?.Dispose();
            if (hovered != null) hovered.SetHighlighted(false);
            hovered = null;
        }

        private void Update()
        {
            bool controllerSelect;
            bool controllerSelectHeld;
            Vector3 controllerOrigin, controllerDirection;
            bool controllerTracked = TryGetControllerRay(out controllerOrigin, out controllerDirection,
                out controllerSelect, out controllerSelectHeld);
            QuestRayButton controllerTarget = controllerTracked ? RaycastTarget(controllerOrigin, controllerDirection) : null;

            if (controllerTracked && controllerSelectHeld)
            {
                if (dragging == null && controllerSelect && controllerTarget == null)
                {
                    QuestDraggablePlacement candidate = RaycastPlacement(controllerOrigin, controllerDirection);
                    if (candidate != null) BeginDrag(candidate, controllerOrigin, controllerDirection);
                }
                if (dragging != null) UpdateDrag(controllerOrigin, controllerDirection);
            }
            else if (dragging != null)
            {
                dragging = null;
            }

            bool handPinching;
            Vector3 handOrigin, handDirection, pinchCenter;
            QuestRayButton handRayTarget;
            bool handTracked = TryGetTrackedHandInput(out handOrigin, out handDirection, out handPinching,
                out pinchCenter, out handRayTarget);
            QuestRayButton handTarget = handTracked
                ? (handRayTarget ?? (handPinching ? FindButtonNear(pinchCenter, 0.11f) : null))
                : null;

            // Keep both input paths active. Direct pinch proximity supports selection
            // when the fingertip reaches the virtual panel plane and an aim ray passes it.
            QuestRayButton nextHover = controllerTarget ?? handTarget;
            SetHovered(nextHover);
            if (!taskSelectionArmed && gameObject.scene.name == "task_selection")
            {
                bool neutral = (controllerTracked || handTracked) && !controllerSelectHeld &&
                    !controllerSelect && !handPinching && (trigger == null || !trigger.IsPressed());
                neutralDuration = neutral ? neutralDuration + Time.unscaledDeltaTime : 0f;
                taskSelectionArmed = neutralDuration >= 0.3f;
                previousPinch = handTracked && handPinching;
                return;
            }
            if (controllerSelect && controllerTarget != null) controllerTarget.Select();
            else if (handPinching && handTarget != null && !previousPinch) handTarget.Select();
            previousPinch = handTracked && handPinching;
        }

        private bool TryGetControllerRay(out Vector3 origin, out Vector3 direction, out bool select,
            out bool selectHeld)
        {
            origin = default;
            direction = default;
            select = false;
            selectHeld = false;

            Vector3 localPosition = Vector3.zero;
            Quaternion localRotation = Quaternion.identity;
            bool ovrTracked = OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch);
            if (!rightController.isValid) rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            bool hasPosition = rightController.isValid && rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out localPosition);
            bool hasRotation = rightController.isValid && rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out localRotation);
            bool inputTracked = controllerTracked != null && controllerTracked.ReadValue<float>() > 0.5f;
            if (ovrTracked)
            {
                // Use Meta's tracked Touch pose when available; XRNode.RightHand may
                // represent the hand tracker instead of the physical controller.
                localPosition = OVRInput.GetLocalControllerPosition(OVRInput.Controller.RTouch);
                localRotation = OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch);
            }
            else if (!hasPosition || !hasRotation)
            {
                if (controllerPosition == null || controllerRotation == null ||
                    controllerPosition.activeControl == null || controllerRotation.activeControl == null)
                    return false;
                localPosition = controllerPosition.ReadValue<Vector3>();
                localRotation = controllerRotation.ReadValue<Quaternion>();
            }
            else if (!inputTracked && !rightController.isValid) return false;

            origin = xrOrigin != null ? xrOrigin.TransformPoint(localPosition) : localPosition;
            Quaternion worldRotation = xrOrigin != null ? xrOrigin.rotation * localRotation : localRotation;
            trackedRotation = worldRotation;
            direction = worldRotation * Vector3.forward;
            bool triggerPressed = false;
            if (rightController.isValid) rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out triggerPressed);
            float triggerValue;
            if (!triggerPressed && rightController.isValid && rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out triggerValue))
                triggerPressed = triggerValue >= 0.75f;
            triggerPressed |= OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, OVRInput.Controller.RTouch) >= 0.75f;
            bool triggerDown = triggerPressed && !previousControllerTrigger;
            previousControllerTrigger = triggerPressed;
            selectHeld = triggerPressed;
            select = triggerDown || (trigger != null && trigger.WasPressedThisFrame()) ||
                OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
            return direction.sqrMagnitude > 0.5f;
        }

        private QuestDraggablePlacement RaycastPlacement(Vector3 origin, Vector3 direction)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, rayLength, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                QuestDraggablePlacement placement = hit.collider.GetComponentInParent<QuestDraggablePlacement>();
                if (placement != null && placement.Contains(hit.collider)) return placement;
            }
            return null;
        }

        private void BeginDrag(QuestDraggablePlacement placement, Vector3 origin, Vector3 direction)
        {
            Ray ray = new Ray(origin, direction);
            if (placement.grabCollider == null || !placement.grabCollider.Raycast(ray, out RaycastHit hit, rayLength))
                return;
            dragging = placement;
            initialControllerRotation = trackedRotation;
            initialObjectRotation = placement.transform.rotation;
            dragDistance = hit.distance;
            dragOffset = placement.transform.position - hit.point;
        }

        private void UpdateDrag(Vector3 origin, Vector3 direction)
        {
            if (dragging == null) return;
            Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch);
            if (Mathf.Abs(stick.y) > 0.15f)
                dragDistance = Mathf.Clamp(dragDistance + stick.y * Time.unscaledDeltaTime, 0.12f, rayLength);
            Quaternion delta = trackedRotation * Quaternion.Inverse(initialControllerRotation);
            dragging.transform.SetPositionAndRotation(origin + direction * dragDistance + delta * dragOffset,
                delta * initialObjectRotation);
        }

        private bool TryGetTrackedHandInput(out Vector3 origin, out Vector3 direction, out bool pinching,
            out Vector3 pinchCenter, out QuestRayButton rayTarget)
        {
            origin = default;
            direction = default;
            pinching = false;
            pinchCenter = default;
            rayTarget = null;
            if (handSubsystem == null || !handSubsystem.running)
            {
                handSubsystems.Clear();
                SubsystemManager.GetSubsystems(handSubsystems);
                handSubsystem = handSubsystems.Find(s => s != null && s.running);
            }
            if (handSubsystem == null || !handSubsystem.rightHand.isTracked) return false;

            XRHand hand = handSubsystem.rightHand;
            if (!hand.GetJoint(XRHandJointID.IndexDistal).TryGetPose(out Pose distal) ||
                !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip) ||
                !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out Pose thumb)) return false;

            origin = xrOrigin != null ? xrOrigin.TransformPoint(tip.position) : tip.position;
            Vector3 localDirection = (tip.position - distal.position).normalized;
            direction = xrOrigin != null ? xrOrigin.TransformDirection(localDirection).normalized : localDirection;
            pinching = Vector3.Distance(tip.position, thumb.position) <= pinchDistanceMeters;
            Vector3 localPinchCenter = (tip.position + thumb.position) * 0.5f;
            pinchCenter = xrOrigin != null ? xrOrigin.TransformPoint(localPinchCenter) : localPinchCenter;
            rayTarget = RaycastTarget(origin, direction);
            return direction.sqrMagnitude > 0.5f;
        }

        private QuestRayButton RaycastTarget(Vector3 origin, Vector3 direction)
        {
            QuestRayButton target = RaycastTargetInDirection(origin, direction);
            // Some controller profiles expose the grip pose with the opposite forward
            // axis from the pointer pose. Retry only when the expected direction misses.
            return target != null ? target : RaycastTargetInDirection(origin, -direction);
        }

        private QuestRayButton RaycastTargetInDirection(Vector3 origin, Vector3 direction)
        {
            // A small sphere tolerance makes narrow button cards easier to point at.
            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.025f, direction, rayLength, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                QuestRayButton candidate = hit.collider.GetComponentInParent<QuestRayButton>();
                if (candidate != null) return candidate;
            }
            return null;
        }

        private static QuestRayButton FindButtonNear(Vector3 point, float radius)
        {
            Collider[] nearby = Physics.OverlapSphere(point, radius, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            QuestRayButton best = null;
            float bestDistance = float.MaxValue;
            foreach (Collider collider in nearby)
            {
                QuestRayButton button = collider.GetComponentInParent<QuestRayButton>();
                if (button == null) continue;
                float distance = (collider.ClosestPoint(point) - point).sqrMagnitude;
                if (distance < bestDistance) { bestDistance = distance; best = button; }
            }
            return best;
        }

        private void SetHovered(QuestRayButton next)
        {
            if (hovered == next) return;
            if (hovered != null) hovered.SetHighlighted(false);
            hovered = next;
            if (hovered != null) hovered.SetHighlighted(true);
        }
    }
}
