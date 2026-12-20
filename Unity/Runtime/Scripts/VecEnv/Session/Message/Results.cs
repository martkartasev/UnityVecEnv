namespace Scripts.VecEnv.Message
{
    public readonly struct StepResult
    {
        public StepResult(
            ObservationBatch observations,
            ObservationBatch finalObservations,
            float[] rewards,
            EnvironmentState[] states,
            CustomInfoBatch info)
        {
            Observations = observations;
            FinalObservations = finalObservations;
            Rewards = rewards;
            States = states;
            Info = info;
        }

        public ObservationBatch Observations { get; }
        public ObservationBatch FinalObservations { get; }
        public float[] Rewards { get; }
        public EnvironmentState[] States { get; }
        public CustomInfoBatch Info { get; }
    }

    public readonly struct ResetResult
    {
        public ResetResult(ObservationBatch observations, CustomInfoBatch info)
        {
            Observations = observations;
            Info = info;
        }

        public ObservationBatch Observations { get; }
        public CustomInfoBatch Info { get; }
    }
}
