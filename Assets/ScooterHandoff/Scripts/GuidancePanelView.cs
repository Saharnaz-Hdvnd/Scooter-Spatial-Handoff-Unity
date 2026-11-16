using UnityEngine;

namespace ScooterHandoff
{
    public class GuidancePanelView : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public TextMesh instructionText;
        public TextMesh statusText;
        public TextMesh controlsText;
        private Transform optionPanel;

        private void OnEnable()
        {
            if (runner != null)
            {
                runner.StateChanged += Refresh;
                runner.InstructionChanged += SetInstruction;
            }
        }

        private void Start()
        {
            BuildOptionPanel();
            Refresh();
        }

        private void OnDisable()
        {
            if (runner != null)
            {
                runner.StateChanged -= Refresh;
                runner.InstructionChanged -= SetInstruction;
            }
        }

        public void Refresh()
        {
            if (runner == null) return;
            SetInstruction(runner.DisplayInstruction);
            if (statusText != null)
            {
                string ready = runner.IsReady ? "READY — press A to continue" : "FOLLOW THE INSTRUCTION, THEN PRESS A";
                string state = runner.IsPaused ? "PAUSED" : runner.IsHelpRequested ? "HELP REQUESTED" : ready;
                statusText.text = runner.condition + " · " + runner.CurrentPhase + "\n" + state;
            }
            if (controlsText != null)
                controlsText.text = "Point with right controller; pull trigger to choose.\nA/B/X/Y and stick clicks are also available.\nPart recognition and alignment are manual.";
            RefreshOptionPanel();
        }

        private void BuildOptionPanel()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            Vector3 center = camera.transform.position + forward * 1.30f + camera.transform.right * -0.36f + Vector3.up * 0.20f;
            optionPanel = new GameObject("Participant Options Panel").transform;
            optionPanel.SetPositionAndRotation(center, Quaternion.LookRotation(-forward, Vector3.up));
            GameObject backing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backing.name = "Options Panel Backing";
            backing.transform.SetParent(optionPanel, false);
            backing.transform.localPosition = Vector3.zero;
            backing.transform.localScale = new Vector3(0.72f, 0.40f, 0.025f);
            Renderer renderer = backing.GetComponent<Renderer>();
            Shader glassShader = Shader.Find("Unlit/Transparent");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            renderer.material = new Material(glassShader);
            renderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.78f);
            Collider collider = backing.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        private void RefreshOptionPanel()
        {
            if (optionPanel == null || runner == null) return;
            for (int i = optionPanel.childCount - 1; i >= 0; i--)
            {
                Transform child = optionPanel.GetChild(i);
                if (child.name.StartsWith("Option - ")) Destroy(child.gameObject);
            }
            Color normal = new Color(0.05f, 0.40f, 0.37f);
            Color hover = new Color(0.02f, 0.62f, 0.54f);
            string primary = runner.CurrentPhase == GuidancePhase.Work ? "Complete" :
                runner.CurrentPhase == GuidancePhase.Complete ? "Choose task" : "Next";
            AddOption(primary, new Vector3(-0.18f, 0.105f, 0.035f), () =>
            {
                if (runner.CurrentPhase == GuidancePhase.Complete) UnityEngine.SceneManagement.SceneManager.LoadScene("task_selection");
                else
                {
                    runner.ConfirmCurrentPhaseReady();
                    if (runner.condition == StudyCondition.UserControlled && runner.IsReady) runner.RequestAdvance();
                }
            }, normal, hover);
            AddOption(runner.CurrentPhase == GuidancePhase.Recover ? "Resume" : "Back / recover",
                new Vector3(0.18f, 0.105f, 0.035f), () =>
                {
                    if (runner.CurrentPhase == GuidancePhase.Recover) runner.ResumeFromRecover();
                    else runner.RequestBackOrRecover();
                }, normal, hover);
            AddOption(runner.IsPaused ? "Resume" : "Pause", new Vector3(-0.18f, -0.01f, 0.035f),
                runner.TogglePause, normal, hover);
            AddOption("Safety notes", new Vector3(0.18f, -0.01f, 0.035f), runner.ToggleSafetyNote, normal, hover);
            AddOption("Restart", new Vector3(-0.18f, -0.125f, 0.035f), () =>
            {
                runner.eventLogger?.Record(StudyEventKind.TaskRestarted.ToString(),
                    runner.CurrentAction == null ? "" : runner.CurrentAction.actionId, runner.CurrentPhase.ToString(), "participant restarted task");
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            }, normal, hover);
            AddOption("Can't find tool/part", new Vector3(0.18f, -0.125f, 0.035f), runner.RequestHelp, normal, hover);
        }

        private void AddOption(string label, Vector3 position, System.Action action, Color normal, Color hover)
        {
            QuestRayButton.Create(optionPanel, label, position, new Vector3(0.31f, 0.085f, 0.025f), action, normal, hover);
        }

        private void SetInstruction(string instruction)
        {
            if (instructionText != null) instructionText.text = instruction ?? "";
        }
    }
}
