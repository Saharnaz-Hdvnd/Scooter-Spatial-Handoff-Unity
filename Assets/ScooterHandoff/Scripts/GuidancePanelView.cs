using UnityEngine;

namespace ScooterHandoff
{
    public class GuidancePanelView : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public TextMesh instructionText;
        public TextMesh statusText;
        public TextMesh controlsText;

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
            if (instructionText != null)
                instructionText.gameObject.SetActive(runner.CurrentPhase != GuidancePhase.Work || runner.IsGuidancePinned);
            if (statusText != null)
            {
                string ready = runner.IsReady ? "READY" : "WAITING";
                string pinned = runner.IsGuidancePinned ? " · PINNED" : "";
                statusText.text = runner.condition + " · " + runner.CurrentPhase + " · " + ready + pinned;
            }
        }

        private void SetInstruction(string instruction)
        {
            if (instructionText != null) instructionText.text = instruction ?? "";
        }
    }
}
