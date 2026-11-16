using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScooterHandoff
{
    [Serializable]
    public class TaskAction
    {
        public string actionId;
        [TextArea] public string instruction;
        public string[] prerequisiteActionIds;
        [Tooltip("Only these registered objects are cued for this action.")]
        public string[] targetIds;
        [Tooltip("Targets that must produce a grasp-and-proximity candidate before Find is ready.")]
        public string[] pickupTargetIds;
        [TextArea] public string findPrompt;
        [TextArea] public string alignPrompt;
        [TextArea] public string workPrompt;
        [TextArea] public string completionCriterion;
        [TextArea] public string safetyNote;
        [Tooltip("Mechanical correctness and safety must be confirmed outside visual proximity.")]
        public bool requiresObserverConfirmation = true;
    }

    [Serializable]
    public class TaskPlan
    {
        public string taskId;
        public string taskName;
        public TaskAction[] actions;
    }

    public class TaskPlanAsset : MonoBehaviour
    {
        [Tooltip("Assign a JSON TextAsset with one TaskPlan object.")]
        public TextAsset taskPlanJson;

        public TaskPlan Load()
        {
            if (taskPlanJson == null)
            {
                Debug.LogError("TaskPlanAsset: assign a task-plan JSON TextAsset.", this);
                return null;
            }

            TaskPlan plan;
            try
            {
                plan = JsonUtility.FromJson<TaskPlan>(taskPlanJson.text);
            }
            catch (Exception exception)
            {
                Debug.LogError("TaskPlanAsset: could not parse JSON: " + exception.Message, this);
                return null;
            }

            if (plan == null || string.IsNullOrWhiteSpace(plan.taskId) ||
                string.IsNullOrWhiteSpace(plan.taskName) || plan.actions == null || plan.actions.Length == 0)
            {
                Debug.LogError("TaskPlanAsset: plan needs an ID, a name, and at least one action.", this);
                return null;
            }

            HashSet<string> actionIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.actions.Length; i++)
            {
                TaskAction action = plan.actions[i];
                if (action == null || string.IsNullOrWhiteSpace(action.actionId) ||
                    !actionIds.Add(action.actionId) || action.targetIds == null || action.targetIds.Length == 0 ||
                    string.IsNullOrWhiteSpace(action.instruction) || string.IsNullOrWhiteSpace(action.findPrompt) ||
                    string.IsNullOrWhiteSpace(action.alignPrompt) || string.IsNullOrWhiteSpace(action.workPrompt) ||
                    string.IsNullOrWhiteSpace(action.completionCriterion))
                {
                    Debug.LogError("TaskPlanAsset: action " + i + " is null, duplicated, or missing required fields.", this);
                    return null;
                }

                HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
                foreach (string targetId in action.targetIds)
                    if (string.IsNullOrWhiteSpace(targetId) || !targets.Add(targetId))
                    {
                        Debug.LogError("TaskPlanAsset: action " + action.actionId + " has an empty or duplicate target ID.", this);
                        return null;
                    }
                if (action.pickupTargetIds != null)
                    foreach (string pickupId in action.pickupTargetIds)
                        if (!targets.Contains(pickupId))
                        {
                            Debug.LogError("TaskPlanAsset: pickup target " + pickupId + " is not in action " + action.actionId + " targetIds.", this);
                            return null;
                        }
            }

            for (int i = 0; i < plan.actions.Length; i++)
            {
                TaskAction action = plan.actions[i];
                if (action.prerequisiteActionIds == null) continue;
                foreach (string prerequisite in action.prerequisiteActionIds)
                    if (prerequisite == action.actionId || !actionIds.Contains(prerequisite))
                    {
                        Debug.LogError("TaskPlanAsset: action " + action.actionId + " has an invalid prerequisite " + prerequisite + ".", this);
                        return null;
                    }
            }

            return plan;
        }
    }
}
