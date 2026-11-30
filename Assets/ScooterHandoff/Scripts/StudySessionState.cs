namespace ScooterHandoff
{
    public static class StudySessionState
    {
        public static StudyCondition SelectedCondition { get; private set; } = StudyCondition.UserControlled;

        public static void SelectCondition(StudyCondition condition)
        {
            SelectedCondition = condition;
        }
    }
}
