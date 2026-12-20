namespace Scripts.VecEnv.Message
{
    public enum EnvironmentState
    {
        Running,
        Done,
        Truncated
    }

    public enum EnvironmentAutoResetMode
    {
        NextStep,
        SameStep
    }
}
