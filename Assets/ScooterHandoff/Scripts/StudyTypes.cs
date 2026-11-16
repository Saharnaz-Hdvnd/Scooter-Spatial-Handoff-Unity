namespace ScooterHandoff
{
    public enum StudyCondition
    {
        ComputerControlled,
        UserControlled
    }

    public enum GuidancePhase
    {
        Find,
        Align,
        Work,
        Recover,
        Complete
    }

    public enum StudyEventKind
    {
        PhaseChanged,
        TargetSeen,
        PickupCandidate,
        ReadinessChanged,
        UserAdvanced,
        UserBack,
        GuidancePinned,
        SafetyNoteToggled,
        InstructionRepeated,
        ActionCompleted,
        RecoveryResumed,
        TaskCompleted,
        PauseToggled,
        HelpRequested,
        TaskRestarted
    }

    public enum CompletionEvidence
    {
        ObserverConfirmed,
        ParticipantConfirmed,
        ValidatedSensor
    }
}
