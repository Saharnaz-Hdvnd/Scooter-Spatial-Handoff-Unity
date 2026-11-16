using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.SceneManagement;

namespace ScooterHandoff
{
    /// <summary>
    /// Quest controller adapter for the headset pilot. A confirms/advances a ready phase,
    /// B enters or exits recovery, X pins guidance, Y reveals the current safety note, and
    /// holding the right grip near an active target reports a pickup candidate. A records the
    /// participant's report; facilitator observation is a separate study record.
    /// </summary>
    public sealed class QuestControllerStudyInput : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public HandTargetProximitySensor proximitySensor;
        public Transform xrOrigin;
        public Transform handProxy;

        private InputAction rightPosition;
        private InputAction rightGrip;
        private InputAction confirm;
        private InputAction recover;
        private InputAction pin;
        private InputAction safetyNote;

        private void OnEnable()
        {
            rightPosition = new InputAction("Quest Right Controller Position", InputActionType.Value,
                "<XRController>{RightHand}/devicePosition", expectedControlType: "Vector3");
            rightGrip = new InputAction("Quest Right Grip", InputActionType.Button,
                "<XRController>{RightHand}/gripPressed");
            confirm = new InputAction("Quest A", InputActionType.Button,
                "<XRController>{RightHand}/primaryButton");
            recover = new InputAction("Quest B", InputActionType.Button,
                "<XRController>{RightHand}/secondaryButton");
            pin = new InputAction("Quest X", InputActionType.Button,
                "<XRController>{LeftHand}/primaryButton");
            safetyNote = new InputAction("Quest Y safety note", InputActionType.Button,
                "<XRController>{LeftHand}/secondaryButton");

            rightPosition.Enable();
            rightGrip.Enable();
            confirm.Enable();
            recover.Enable();
            pin.Enable();
            safetyNote.Enable();
        }

        private void OnDisable()
        {
            rightPosition?.Dispose();
            rightGrip?.Dispose();
            confirm?.Dispose();
            recover?.Dispose();
            pin?.Dispose();
            safetyNote?.Dispose();
        }

        private void Update()
        {
            if (handProxy != null && rightPosition != null && rightPosition.enabled &&
                rightPosition.activeControl != null && xrOrigin != null)
            {
                handProxy.position = xrOrigin.TransformPoint(rightPosition.ReadValue<Vector3>());
            }

            if (proximitySensor != null && rightGrip != null)
                proximitySensor.SetGraspSignal(rightGrip.IsPressed());

            if (runner == null) return;
            if (pin != null && pin.WasPressedThisFrame()) runner.TogglePinGuidance();
            if (safetyNote != null && safetyNote.WasPressedThisFrame()) runner.ToggleSafetyNote();

            if (recover != null && recover.WasPressedThisFrame())
            {
                if (runner.CurrentPhase == GuidancePhase.Recover) runner.ResumeFromRecover();
                else runner.RequestBackOrRecover();
            }

            if (confirm == null || !confirm.WasPressedThisFrame()) return;
            if (runner.CurrentPhase == GuidancePhase.Complete)
            {
                SceneManager.LoadScene("task_selection");
                return;
            }
            if (runner.CurrentPhase == GuidancePhase.Align)
            {
                runner.ReportAlignmentReady("Facilitator/participant confirmed alignment with Quest A");
                if (runner.condition == StudyCondition.UserControlled) runner.RequestAdvance();
            }
            else if (runner.CurrentPhase == GuidancePhase.Work)
            {
                runner.ReportValidatedCompletion(CompletionEvidence.ParticipantConfirmed,
                    "Participant reported this action complete with Quest A; facilitator observation is recorded separately");
                if (runner.condition == StudyCondition.UserControlled) runner.RequestAdvance();
            }
            else if (runner.CurrentPhase == GuidancePhase.Recover)
            {
                runner.ResumeFromRecover();
            }
            else if (runner.IsReady && runner.condition == StudyCondition.UserControlled)
            {
                runner.RequestAdvance();
            }
        }
    }
}
