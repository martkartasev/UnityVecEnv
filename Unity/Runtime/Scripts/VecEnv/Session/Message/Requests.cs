namespace Scripts.VecEnv.Message
{
    public struct InitializeRequest
    {
        public EnvironmentAutoResetMode AutoResetMode;
        public int AgentCount;
        public EnvironmentParameter[] Parameters;
        public string SceneName;
        public bool ReloadScene;
    }

    public struct ResetRequest
    {
        public EpisodeReset[] Episodes;
        public bool ReloadScene;
    }

    public struct EpisodeReset
    {
        public int AgentIndex;
        public int? Seed;
        public float[] Continuous;
    }

    public struct StepRequest
    {
        public ActionBatch Actions;
        public int PhysicsSteps;
        public float? TimeScale;
        public bool ApplyActionEveryPhysicsStep;
        public string[] UiStrings;
    }
}
