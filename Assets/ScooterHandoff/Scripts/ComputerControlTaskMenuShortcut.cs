using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ScooterHandoff
{
    /// <summary>Maps Quest A/B to computer-controlled instruction navigation and X to task selection.</summary>
    public sealed class ComputerControlTaskMenuShortcut : MonoBehaviour
    {
        public TaskGraphRunner runner;

        private InputAction returnToTasks;
        private InputAction nextInstruction;
        private InputAction previousInstruction;

        private void OnEnable()
        {
            // Quest left-controller primaryButton is X.
            returnToTasks = new InputAction("Return to task selection", InputActionType.Button,
                "<XRController>{LeftHand}/primaryButton");
            // Quest right-controller primary/secondary buttons are A and B.
            nextInstruction = new InputAction("Next computer-controlled instruction", InputActionType.Button,
                "<XRController>{RightHand}/primaryButton");
            previousInstruction = new InputAction("Previous computer-controlled instruction", InputActionType.Button,
                "<XRController>{RightHand}/secondaryButton");
            returnToTasks.Enable();
            nextInstruction.Enable();
            previousInstruction.Enable();
        }

        private void OnDisable()
        {
            returnToTasks?.Dispose();
            returnToTasks = null;
            nextInstruction?.Dispose();
            nextInstruction = null;
            previousInstruction?.Dispose();
            previousInstruction = null;
        }

        private void Update()
        {
            if (StudySessionState.SelectedCondition != StudyCondition.ComputerControlled) return;

            if (returnToTasks != null && returnToTasks.WasPressedThisFrame())
            {
                SceneManager.LoadScene("task_selection");
                return;
            }

            if (runner == null) return;
            if (nextInstruction != null && nextInstruction.WasPressedThisFrame())
                runner.RequestComputerControlNext();
            if (previousInstruction != null && previousInstruction.WasPressedThisFrame())
                runner.RequestComputerControlBack();
        }
    }
}
