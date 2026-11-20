using System;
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

}
