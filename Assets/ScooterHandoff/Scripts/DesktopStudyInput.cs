using UnityEngine;

namespace ScooterHandoff
{
    // Keyboard-only pilot adapter. Replace with a Quest controller/hand input adapter after
    // the desktop state flow and scene target registration have been checked.
    public class DesktopStudyInput : MonoBehaviour
    {
        public TaskGraphRunner runner;

        private void Update()
        {
            if (runner == null) return;

            if (Input.GetKeyDown(KeyCode.F) && runner.CurrentPhase == GuidancePhase.Find)
            {
                string[] ids = runner.GetActiveTargetIds();
                for (int i = 0; i < ids.Length; i++) runner.ReportTargetSeen(ids[i]);
            }
            if (Input.GetKeyDown(KeyCode.G) && runner.CurrentPhase == GuidancePhase.Find &&
                runner.CurrentAction != null && runner.CurrentAction.pickupTargetIds != null)
            {
                string[] pickupIds = runner.CurrentAction.pickupTargetIds;
                for (int i = 0; i < pickupIds.Length; i++)
                    runner.ReportPickupCandidate(pickupIds[i], 0f);
            }
            if (Input.GetKeyDown(KeyCode.L) && runner.CurrentPhase == GuidancePhase.Align)
                runner.ReportAlignmentReady("desktop pilot alignment confirmation");
            if (Input.GetKeyDown(KeyCode.C) && runner.CurrentPhase == GuidancePhase.Work)
                runner.ReportValidatedCompletion(CompletionEvidence.ObserverConfirmed,
                    "desktop pilot observer confirmation");

            if (Input.GetKeyDown(KeyCode.Space)) runner.RequestAdvance();
            if (Input.GetKeyDown(KeyCode.Escape)) runner.RequestBackOrRecover();
            if (Input.GetKeyDown(KeyCode.Return) && runner.CurrentPhase == GuidancePhase.Recover)
                runner.ResumeFromRecover();
            if (Input.GetKeyDown(KeyCode.P)) runner.TogglePinGuidance();
            if (Input.GetKeyDown(KeyCode.R)) runner.RepeatInstruction();
        }
    }
}
