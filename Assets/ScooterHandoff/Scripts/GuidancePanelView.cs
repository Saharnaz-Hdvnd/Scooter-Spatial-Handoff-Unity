using System.Collections;
using UnityEngine;

namespace ScooterHandoff
{
    public class GuidancePanelView : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public TextMesh instructionText;
        public TextMesh statusText;
        public TextMesh controlsText;
        public QrMarkerStepProgress qrMarkerProgress;
        private Transform optionPanel;

        private void OnEnable()
        {
            if (runner != null)
            {
                runner.StateChanged += Refresh;
                runner.InstructionChanged += SetInstruction;
            }
        }

        private IEnumerator Start()
        {
            Camera camera = Camera.main;
            if (camera == null) yield break;
            yield return WorldAnchoredInstructionPanel.WaitForInitialHeadsetPose(camera);
            if (StudySessionState.SelectedCondition != StudyCondition.ComputerControlled)
                BuildOptionPanel(camera);
            Refresh();
        }

        private void Update()
        {
            if (statusText == null || qrMarkerProgress == null) return;
            string status = qrMarkerProgress.StatusMessage;
            if (statusText.text != status) statusText.text = status;
            bool showStatus = StudySessionState.SelectedCondition == StudyCondition.ComputerControlled;
            if (statusText.gameObject.activeSelf != showStatus) statusText.gameObject.SetActive(showStatus);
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
            string instruction = runner.DisplayInstruction;
            if (string.IsNullOrWhiteSpace(instruction))
            {
                instruction = "The task guide did not load. Return to the task menu and try again.";
                Debug.LogError("GuidancePanelView has no current instruction. Check the task-plan asset and scene wiring.", this);
            }
            SetInstruction(instruction);
            if (statusText != null)
            {
                bool computerControlled = StudySessionState.SelectedCondition == StudyCondition.ComputerControlled;
                statusText.gameObject.SetActive(computerControlled);
                if (computerControlled && qrMarkerProgress != null) statusText.text = qrMarkerProgress.StatusMessage;
            }
            if (controlsText != null)
            {
                controlsText.text = "";
                controlsText.gameObject.SetActive(false);
            }
            RefreshOptionPanel();
        }

        private void BuildOptionPanel(Camera camera)
        {
            if (camera == null) return;
            optionPanel = new GameObject("Participant Options Panel").transform;
            // The controls sit to the participant's initial right, separated from
            // the instruction card and outside the central scooter sightline.
            WorldAnchoredInstructionPanel.AnchorAtInitialView(optionPanel, camera,
                1.75f, 1.05f, -0.18f);
            GameObject backing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backing.name = "Options Panel Backing";
            backing.transform.SetParent(optionPanel, false);
            backing.transform.localPosition = Vector3.zero;
            backing.transform.localScale = new Vector3(0.78f, 0.48f, 0.025f);
            Renderer renderer = backing.GetComponent<Renderer>();
            Shader glassShader = Shader.Find("Unlit/Transparent");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            renderer.material = new Material(glassShader);
            // Let the passthrough controller/hand remain visible through the panel.
            renderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.22f);
            Destroy(backing.GetComponent<Collider>());
            var grabSurface = optionPanel.gameObject.AddComponent<BoxCollider>();
            grabSurface.size = backing.transform.localScale;
            optionPanel.gameObject.AddComponent<QuestDraggablePlacement>();
        }

        private void RefreshOptionPanel()
        {
            if (StudySessionState.SelectedCondition == StudyCondition.ComputerControlled) return;
            if (optionPanel == null || runner == null) return;
            for (int i = optionPanel.childCount - 1; i >= 0; i--)
            {
                Transform child = optionPanel.GetChild(i);
                if (child.name.StartsWith("Option - ")) Destroy(child.gameObject);
            }
            Color normal = new Color(0.05f, 0.40f, 0.37f);
            Color hover = new Color(0.02f, 0.62f, 0.54f);
            string primary = runner.IsFinalInstruction ? "Complete" :
                runner.CurrentPhase == GuidancePhase.Complete ? "Choose task" : "Next";
            AddOption(primary, new Vector3(-0.19f, 0.15f, 0.035f), () =>
            {
                if (runner.CurrentPhase == GuidancePhase.Complete) UnityEngine.SceneManagement.SceneManager.LoadScene("task_selection");
                else
                {
                    runner.ConfirmCurrentPhaseReady();
                    if (runner.condition == StudyCondition.UserControlled && runner.IsReady) runner.RequestAdvance();
                }
            }, normal, hover);
            AddOption(runner.CurrentPhase == GuidancePhase.Recover ? "Resume" : "Back",
                new Vector3(0.19f, 0.15f, 0.035f), () =>
                {
                    if (runner.CurrentPhase == GuidancePhase.Recover) runner.ResumeFromRecover();
                    else runner.RequestBack();
                }, normal, hover);
            AddOption(runner.IsPaused ? "Resume" : "Pause", new Vector3(-0.19f, 0.04f, 0.035f),
                runner.TogglePause, normal, hover);
            AddOption("Safety notes", new Vector3(0.19f, 0.04f, 0.035f), runner.ToggleSafetyNote, normal, hover);
            AddOption("Restart", new Vector3(-0.19f, -0.07f, 0.035f), () =>
            {
                runner.eventLogger?.Record(StudyEventKind.TaskRestarted.ToString(),
                    runner.CurrentAction == null ? "" : runner.CurrentAction.actionId, runner.CurrentPhase.ToString(), "participant restarted task");
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            }, normal, hover);
            AddOption("Can't find tool/part", new Vector3(0.19f, -0.07f, 0.035f), runner.RequestHelp, normal, hover);
        }

        private void AddOption(string label, Vector3 position, System.Action action, Color normal, Color hover)
        {
            QuestRayButton.Create(optionPanel, label, position, new Vector3(0.34f, 0.075f, 0.025f), action, normal, hover);
        }

        private void SetInstruction(string instruction)
        {
            if (instructionText != null) instructionText.text = WrapText(instruction ?? "", 26);
        }

        private static string WrapText(string value, int maxCharacters)
        {
            string[] words = value.Split(' ');
            var lines = new System.Collections.Generic.List<string>();
            string line = "";
            foreach (string word in words)
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > maxCharacters)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = line.Length == 0 ? word : line + " " + word;
            }
            if (line.Length > 0) lines.Add(line);
            return string.Join("\n", lines);
        }
    }
}
