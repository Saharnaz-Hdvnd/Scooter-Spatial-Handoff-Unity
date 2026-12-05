using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScooterHandoff
{
    public class TaskGraphRunner : MonoBehaviour
    {
        public StudyCondition condition = StudyCondition.UserControlled;
        public TaskPlanAsset taskPlanAsset;
        public StudyEventLogger eventLogger;

        public event Action StateChanged;
        public event Action<string> InstructionChanged;

        private TaskPlan plan;
        private readonly HashSet<string> completedActions = new HashSet<string>();
        private readonly HashSet<string> seenTargets = new HashSet<string>();
        private readonly HashSet<string> pickupCandidates = new HashSet<string>();
        private int currentActionIndex = -1;
        private GuidancePhase phase = GuidancePhase.Find;
        private GuidancePhase phaseBeforeRecover = GuidancePhase.Find;
        private bool phaseReady;
        private bool guidancePinned;
        private bool safetyNoteVisible;
        private bool initialized;
        private bool paused;
        private bool helpRequested;

        public GuidancePhase CurrentPhase { get { return phase; } }
        public TaskAction CurrentAction
        {
            get
            {
                if (plan == null || currentActionIndex < 0 || currentActionIndex >= plan.actions.Length) return null;
                return plan.actions[currentActionIndex];
            }
        }
        public bool IsFinalInstruction => CurrentAction != null && currentActionIndex == plan.actions.Length - 1;
        public bool IsReady { get { return phaseReady; } }
        public bool IsPaused { get { return paused; } }
        public bool IsHelpRequested { get { return helpRequested; } }
        public bool IsGuidancePinned { get { return guidancePinned; } }
        public bool IsSafetyNoteVisible { get { return safetyNoteVisible; } }
        public string CurrentSafetyNote { get { return CurrentAction == null ? "" : CurrentAction.safetyNote; } }
        public string DisplayInstruction { get { return CurrentInstruction; } }
        public string CurrentInstruction
        {
            get
            {
                TaskAction action = CurrentAction;
                if (action == null) return phase == GuidancePhase.Complete ? "Task complete." : "";
                if (paused) return "Paused. Select Pause again to continue.";
                if (helpRequested) return "Need help finding the current tool or part? Recheck the step, then ask the facilitator if needed.";
                if (safetyNoteVisible && !string.IsNullOrWhiteSpace(action.safetyNote)) return action.safetyNote;
                switch (phase)
                {
                    case GuidancePhase.Find: return action.findPrompt;
                    case GuidancePhase.Align: return action.alignPrompt;
                    case GuidancePhase.Work: return action.workPrompt;
                    case GuidancePhase.Recover: return "Pause. Check the current action and ask the study facilitator if unsure.";
                    default: return action.instruction;
                }
            }
        }

        private void Start()
        {
            InitializeSession();
        }

        public void InitializeSession()
        {
            if (initialized) return;
            initialized = true;
            condition = StudySessionState.SelectedCondition;
            if (taskPlanAsset == null)
            {
                Debug.LogError("TaskGraphRunner: assign TaskPlanAsset.", this);
                enabled = false;
                return;
            }

            plan = taskPlanAsset.Load();
            if (plan == null)
            {
                enabled = false;
                return;
            }

            if (condition == StudyCondition.ComputerControlled)
                ConfigureMarkerInstructions();

            if (eventLogger != null)
            {
                eventLogger.BeginSession(condition.ToString(), plan.taskId);
                eventLogger.Record("TaskStarted", "",
                    GuidancePhase.Work.ToString(), plan.taskName);
            }
            SelectNextExecutableAction();
        }

        private void ConfigureMarkerInstructions()
        {
            if (plan.taskId == "folding_latch")
            {
                plan.actions = new[] {
                    MarkerStep("F1_open_folding_latch", "folding_latch", "Find the folding latch and open it."),
                    MarkerStep("F2_find_pusher", "rounded_tip_pusher", "Find the rounded-tip pusher tool."),
                    MarkerStep("F2_press_recessed_pin", "recessed_release_pin", "Find the pin and push it with the rounded-tip tool."),
                    MarkerStep("F3_fold_handlebar", "folding_handlebar", "Find the handlebar and fold it toward the scooter body.")
                };
            }
            else if (plan.taskId == "saddle_assembly")
            {
                plan.actions = new[] {
                    MarkerStep("S1_open_seat_post_clamp", "seat_post_clamp", "Find the seat-post clamp and open it."),
                    MarkerStep("S2_position_seat_post", "seat_post", "Find the seat post and position it so the white safety line is covered."),
                    MarkerStep("S3_close_seat_post_clamp", "seat_post_clamp", "Find the seat-post clamp again and close it.")
                };
            }
        }

        private static TaskAction MarkerStep(string id, string marker, string prompt)
        {
            return new TaskAction { actionId = id, targetIds = new[] { marker }, workPrompt = prompt,
                instruction = prompt, completionCriterion = "Instruction advanced for " + marker,
                requiresObserverConfirmation = false };
        }

        public bool IsReviewingCompletedAction => CurrentAction != null && completedActions.Contains(CurrentAction.actionId);

        public string[] GetActiveTargetIds()
        {
            TaskAction action = CurrentAction;
            return action == null || phase == GuidancePhase.Complete
                ? Array.Empty<string>()
                : action.targetIds ?? Array.Empty<string>();
        }

        public bool IsActiveTarget(string targetId)
        {
            string[] ids = GetActiveTargetIds();
            for (int i = 0; i < ids.Length; i++)
                if (string.Equals(ids[i], targetId, StringComparison.Ordinal)) return true;
            return false;
        }

        // Called by a registered-target/head-pose detector. This means "target acquired",
        // not that the user understands it or has completed the physical action.
        public void ReportTargetSeen(string targetId)
        {
            if (phase != GuidancePhase.Find || !IsActiveTarget(targetId)) return;
            if (!seenTargets.Add(targetId)) return;
            Log(StudyEventKind.TargetSeen, targetId);
            EvaluateFindReadiness();
        }

        public void ReportPickupCandidate(string targetId, float distanceMeters)
        {
            TaskAction action = CurrentAction;
            if (phase != GuidancePhase.Find || action == null || !IsActiveTarget(targetId)) return;
            if (action.pickupTargetIds == null || Array.IndexOf(action.pickupTargetIds, targetId) < 0) return;
            if (!pickupCandidates.Add(targetId)) return;
            Log(StudyEventKind.PickupCandidate, targetId + " distance=" + distanceMeters.ToString("F3") + "m");
            EvaluateFindReadiness();
        }

        private void EvaluateFindReadiness()
        {
            string[] ids = GetActiveTargetIds();
            bool allSeen = ids.Length > 0;
            for (int i = 0; i < ids.Length; i++) allSeen &= seenTargets.Contains(ids[i]);

            TaskAction action = CurrentAction;
            bool pickupsDone = action == null || action.pickupTargetIds == null;
            if (action != null && action.pickupTargetIds != null)
            {
                pickupsDone = true;
                for (int i = 0; i < action.pickupTargetIds.Length; i++)
                    pickupsDone &= pickupCandidates.Contains(action.pickupTargetIds[i]);
            }

            if (allSeen && pickupsDone) SetReady(true, "active targets acquired; required pickup candidates observed");
        }

        // Called by an alignment detector or facilitator after the pre-defined criterion.
        public void ReportAlignmentReady(string evidence)
        {
            if (phase != GuidancePhase.Align) return;
            SetReady(true, evidence);
        }

        // Completion evidence must be explicit. Hand distance/pickup alone must never call this.
        public void ReportValidatedCompletion(CompletionEvidence evidence, string note)
        {
            if (phase != GuidancePhase.Work) return;
            TaskAction action = CurrentAction;
            if (action != null && action.requiresObserverConfirmation &&
                evidence != CompletionEvidence.ObserverConfirmed)
            {
                Log(StudyEventKind.ReadinessChanged, "completion needs observer confirmation: " + evidence);
                return;
            }

            SetReady(true, evidence + ": " + note);
        }

        public void RequestComputerControlNext()
        {
            if (condition != StudyCondition.ComputerControlled || paused || phase != GuidancePhase.Work) return;
            TaskAction action = CurrentAction;
            if (action == null) return;

            if (completedActions.Contains(action.actionId))
            {
                Log(StudyEventKind.UserAdvanced, "A pressed: return to next incomplete instruction");
                SelectNextExecutableAction();
                return;
            }

            Log(StudyEventKind.UserAdvanced, "A pressed: manual continuation without QR verification");
            ReportValidatedCompletion(CompletionEvidence.ParticipantConfirmed,
                "Participant pressed Quest A to continue without QR verification.");
        }

        // B displays the preceding action, including the final action after completion.
        // Reopen the instruction so it can be completed again by QR or controller.
        public void RequestComputerControlBack()
        {
            if (condition == StudyCondition.ComputerControlled) ReopenPreviousInstruction();
        }

        private void ReopenPreviousInstruction()
        {
            if (paused || plan == null || plan.actions == null) return;

            int searchFrom = phase == GuidancePhase.Complete ? plan.actions.Length : currentActionIndex;
            if (phase != GuidancePhase.Complete && phase != GuidancePhase.Work) return;
            int previousIndex = -1;
            for (int i = searchFrom - 1; i >= 0; i--)
            {
                if (plan.actions[i] != null)
                {
                    previousIndex = i;
                    break;
                }
            }

            if (previousIndex < 0)
            {
                Log(StudyEventKind.UserBack, "B pressed: already at the first instruction");
                return;
            }

            GuidancePhase oldPhase = phase;
            completedActions.Remove(plan.actions[previousIndex].actionId);
            currentActionIndex = previousIndex;
            phase = GuidancePhase.Work;
            phaseReady = false;
            safetyNoteVisible = false;
            helpRequested = false;
            Log(StudyEventKind.UserBack, "show previous instruction");
            Log(StudyEventKind.PhaseChanged, oldPhase + "->Work;trigger=" + TransitionTrigger() + "-back");
            NotifyState();
        }

        public void ConfirmCurrentPhaseReady()
        {
            if (paused || phase == GuidancePhase.Complete || phase == GuidancePhase.Recover) return;
            helpRequested = false;
            if (phase == GuidancePhase.Find)
                SetReady(true, "participant manually confirmed target found; no automatic detection");
            else if (phase == GuidancePhase.Align)
                SetReady(true, "participant manually confirmed alignment; no automatic alignment detection");
            else if (phase == GuidancePhase.Work)
                ReportValidatedCompletion(CompletionEvidence.ParticipantConfirmed,
                    "Participant reported action complete; no automatic physical verification");
        }

        public void TogglePause()
        {
            paused = !paused;
            Log(StudyEventKind.PauseToggled, paused ? "paused" : "resumed");
            NotifyState();
        }

        public void RequestHelp()
        {
            helpRequested = true;
            Log(StudyEventKind.HelpRequested, "participant requested target/tool help");
            NotifyState();
        }

        public void RequestAdvance()
        {
            if (paused) return;
            if (phase == GuidancePhase.Recover)
            {
                ResumeFromRecover();
                return;
            }
            if (phase == GuidancePhase.Complete || !phaseReady) return;
            Log(StudyEventKind.UserAdvanced, CurrentAction == null ? "" : CurrentAction.actionId);
            AdvancePhaseOrAction();
        }

        // Back moves to the preceding instruction phase/action. Pause remains a separate control.
        public void RequestBack()
        {
            if (phase == GuidancePhase.Recover) ResumeFromRecover();
            else ReopenPreviousInstruction();
        }

        // Kept as a compatibility entry point for older input bindings.
        public void RequestBackOrRecover() { RequestBack(); }

        public void ResumeFromRecover()
        {
            if (phase != GuidancePhase.Recover) return;
            phase = phaseBeforeRecover;
            phaseReady = false;
            Log(StudyEventKind.RecoveryResumed, "resumed " + phase);
            Log(StudyEventKind.PhaseChanged, "Recover->" + phase + ";trigger=user");
            NotifyState();
        }

        public void ToggleSafetyNote()
        {
            if (string.IsNullOrWhiteSpace(CurrentSafetyNote)) return;
            safetyNoteVisible = !safetyNoteVisible;
            Log(StudyEventKind.SafetyNoteToggled, safetyNoteVisible ? "shown" : "hidden");
            NotifyState();
        }

        public void TogglePinGuidance()
        {
            guidancePinned = !guidancePinned;
            Log(StudyEventKind.GuidancePinned, guidancePinned.ToString());
            NotifyState();
        }

        public void RepeatInstruction()
        {
            if (InstructionChanged != null) InstructionChanged(DisplayInstruction);
            Log(StudyEventKind.InstructionRepeated, DisplayInstruction);
        }

        private void SetReady(bool ready, string evidence)
        {
            if (phaseReady == ready) return;
            phaseReady = ready;
            Log(StudyEventKind.ReadinessChanged, evidence);
            NotifyState();
            if (ready && condition == StudyCondition.ComputerControlled)
                AdvancePhaseOrAction();
        }

        private void AdvancePhaseOrAction()
        {
            phaseReady = false;
            safetyNoteVisible = false;
            helpRequested = false;
            if (phase == GuidancePhase.Find)
            {
                phase = GuidancePhase.Align;
                Log(StudyEventKind.PhaseChanged, "Find->Align;trigger=" + TransitionTrigger());
            }
            else if (phase == GuidancePhase.Align)
            {
                phase = GuidancePhase.Work;
                Log(StudyEventKind.PhaseChanged, "Align->Work;trigger=" + TransitionTrigger());
            }
            else if (phase == GuidancePhase.Work)
            {
                TaskAction finished = CurrentAction;
                if (finished != null)
                {
                    completedActions.Add(finished.actionId);
                    Log(StudyEventKind.ActionCompleted, finished.completionCriterion);
                }
                SelectNextExecutableAction();
                Log(StudyEventKind.PhaseChanged, "Work->" + phase + ";trigger=" + TransitionTrigger());
                return;
            }
            NotifyState();
        }

        private void SelectNextExecutableAction()
        {
            if (plan == null)
            {
                phase = GuidancePhase.Complete;
                NotifyState();
                return;
            }

            for (int i = 0; i < plan.actions.Length; i++)
            {
                TaskAction candidate = plan.actions[i];
                if (candidate == null || completedActions.Contains(candidate.actionId)) continue;
                if (PrerequisitesMet(candidate))
                {
                    int previousIndex = currentActionIndex;
                    currentActionIndex = i;
                    // Computer-controlled sessions present the action instruction
                    // directly. A validated marker-state event advances the graph;
                    // participants do not need Next/Back/Complete controls.
                    phase = GuidancePhase.Work;
                    phaseReady = false;
                    if (previousIndex >= 0)
                        Log(StudyEventKind.PhaseChanged, "nextAction=" + candidate.actionId + ";phase=" + phase + ";trigger=" + TransitionTrigger());
                    seenTargets.Clear();
                    pickupCandidates.Clear();
                    NotifyState();
                    return;
                }
            }

            currentActionIndex = -1;
            phase = GuidancePhase.Complete;
            phaseReady = false;
            Log(StudyEventKind.TaskCompleted, plan.taskName);
            NotifyState();
        }

        private bool PrerequisitesMet(TaskAction candidate)
        {
            if (candidate.prerequisiteActionIds == null) return true;
            for (int i = 0; i < candidate.prerequisiteActionIds.Length; i++)
                if (!completedActions.Contains(candidate.prerequisiteActionIds[i])) return false;
            return true;
        }

        private string TransitionTrigger()
        {
            return condition == StudyCondition.ComputerControlled ? "computer" : "user";
        }

        private void NotifyState()
        {
            if (StateChanged != null) StateChanged();
            if (InstructionChanged != null) InstructionChanged(DisplayInstruction);
        }

        private void Log(StudyEventKind kind, string details)
        {
            if (eventLogger != null)
                eventLogger.Record(kind.ToString(),
                    CurrentAction == null ? "" : CurrentAction.actionId,
                    phase.ToString(), details);
        }
    }
}
