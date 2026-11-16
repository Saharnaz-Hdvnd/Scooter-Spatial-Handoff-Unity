#if UNITY_EDITOR
using System;
using ScooterHandoff;
using UnityEditor;
using UnityEngine;

public static class StudyFlowSmokeTest
{
    [MenuItem("Scooter Handoff/Run Flow Smoke Check")]
    public static void RunAll()
    {
        Verify("Assets/ScooterHandoff/TaskData/FoldingLatch.json", StudyCondition.ComputerControlled);
        Verify("Assets/ScooterHandoff/TaskData/FoldingLatch.json", StudyCondition.UserControlled);
        Verify("Assets/ScooterHandoff/TaskData/SaddleAssembly.json", StudyCondition.ComputerControlled);
        Verify("Assets/ScooterHandoff/TaskData/SaddleAssembly.json", StudyCondition.UserControlled);
        Debug.Log("Study flow smoke check passed for folding latch and saddle in both conditions.");
    }

    private static void Verify(string planPath, StudyCondition condition)
    {
        TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(planPath);
        if (json == null) throw new Exception("Missing task plan: " + planPath);

        GameObject host = new GameObject("Study Flow Smoke Check");
        try
        {
            TaskPlanAsset asset = host.AddComponent<TaskPlanAsset>();
            asset.taskPlanJson = json;
            TaskGraphRunner runner = host.AddComponent<TaskGraphRunner>();
            runner.taskPlanAsset = asset;
            runner.condition = condition;
            runner.InitializeSession();

            int guard = 0;
            while (runner.CurrentPhase != GuidancePhase.Complete && guard++ < 100)
            {
                if (runner.CurrentPhase == GuidancePhase.Find)
                {
                    TaskAction action = runner.CurrentAction;
                    foreach (string id in runner.GetActiveTargetIds()) runner.ReportTargetSeen(id);
                    if (action.pickupTargetIds != null)
                        foreach (string id in action.pickupTargetIds) runner.ReportPickupCandidate(id, 0.05f);
                    if (condition == StudyCondition.UserControlled)
                    {
                        Require(runner.IsReady, "Find did not become ready: " + action.actionId);
                        Require(runner.CurrentPhase == GuidancePhase.Find, "User-controlled Find advanced without consent.");
                        runner.RequestAdvance();
                    }
                    Require(runner.CurrentPhase == GuidancePhase.Align, "Find did not transition to Align.");
                }

                if (runner.CurrentPhase == GuidancePhase.Align)
                {
                    runner.ReportAlignmentReady("smoke check");
                    if (condition == StudyCondition.UserControlled)
                    {
                        Require(runner.IsReady, "Align did not become ready.");
                        Require(runner.CurrentPhase == GuidancePhase.Align, "User-controlled Align advanced without consent.");
                        runner.RequestAdvance();
                    }
                    Require(runner.CurrentPhase == GuidancePhase.Work, "Align did not transition to Work.");
                }

                if (runner.CurrentPhase == GuidancePhase.Work)
                {
                    runner.ReportValidatedCompletion(CompletionEvidence.ParticipantConfirmed, "must be rejected");
                    Require(!runner.IsReady, "Participant confirmation bypassed observer confirmation.");
                    runner.ReportValidatedCompletion(CompletionEvidence.ObserverConfirmed, "smoke check facilitator confirmation");
                    if (condition == StudyCondition.UserControlled)
                    {
                        Require(runner.IsReady, "Observer confirmation did not make Work ready.");
                        Require(runner.CurrentPhase == GuidancePhase.Work, "User-controlled Work advanced without consent.");
                        runner.RequestAdvance();
                    }
                }
            }

            Require(guard < 100, "Task did not terminate within the smoke-check guard.");
            Require(runner.CurrentPhase == GuidancePhase.Complete, "Task did not reach Complete.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
#endif
