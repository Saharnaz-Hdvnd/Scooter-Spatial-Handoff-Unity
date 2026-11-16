using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ScooterHandoff
{
    /// <summary>
    /// Offline Quest controls for the user-controlled condition. A records the participant's
    /// readiness/completion report. No controller input is treated as automatic part detection.
    /// </summary>
    public sealed class QuestControllerStudyInput : MonoBehaviour
    {
        public TaskGraphRunner runner;
        private InputAction confirm;
        private InputAction recover;
        private InputAction pause;
        private InputAction safetyNote;
        private InputAction restart;
        private InputAction help;

        private void OnEnable()
        {
            confirm = new InputAction("Quest A Next Complete", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
            recover = new InputAction("Quest B Back Recover", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
            pause = new InputAction("Quest X Pause", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
            safetyNote = new InputAction("Quest Y Safety Notes", InputActionType.Button, "<XRController>{LeftHand}/secondaryButton");
            restart = new InputAction("Quest Left Stick Restart", InputActionType.Button, "<XRController>{LeftHand}/primary2DAxisClick");
            help = new InputAction("Quest Right Stick Help", InputActionType.Button, "<XRController>{RightHand}/primary2DAxisClick");
            confirm.Enable(); recover.Enable(); pause.Enable(); safetyNote.Enable(); restart.Enable(); help.Enable();
        }

        private void OnDisable()
        {
            confirm?.Dispose(); recover?.Dispose(); pause?.Dispose(); safetyNote?.Dispose(); restart?.Dispose(); help?.Dispose();
        }

        private void Update()
        {
            if (runner == null) return;
            if (pause.WasPressedThisFrame()) runner.TogglePause();
            if (safetyNote.WasPressedThisFrame()) runner.ToggleSafetyNote();
            if (help.WasPressedThisFrame()) runner.RequestHelp();
            if (restart.WasPressedThisFrame())
            {
                runner.eventLogger?.Record(StudyEventKind.TaskRestarted.ToString(),
                    runner.CurrentAction == null ? "" : runner.CurrentAction.actionId, runner.CurrentPhase.ToString(), "participant restarted task");
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                return;
            }
            if (recover.WasPressedThisFrame())
            {
                if (runner.CurrentPhase == GuidancePhase.Recover) runner.ResumeFromRecover();
                else runner.RequestBackOrRecover();
            }
            if (confirm.WasPressedThisFrame())
            {
                if (runner.CurrentPhase == GuidancePhase.Complete) SceneManager.LoadScene("task_selection");
                else if (runner.CurrentPhase == GuidancePhase.Recover) runner.ResumeFromRecover();
                else
                {
                    runner.ConfirmCurrentPhaseReady();
                    if (runner.condition == StudyCondition.UserControlled && runner.IsReady) runner.RequestAdvance();
                }
            }
        }
    }
}
