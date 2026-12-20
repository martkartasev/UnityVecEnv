using System;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Session
{
    internal sealed class SessionBuffers
    {
        public static readonly SessionBuffers Empty = new(default, 0);

        private ObservationBatch _observationsAfterReset;

        public SessionBuffers(EnvironmentDescription description, int agentCount)
        {
            description.AgentCount = agentCount;
            Description = description;
            AgentCount = agentCount;
            Observations = ObservationBatch.For(description, agentCount);
            LocalActions = ActionBatch.For(description, agentCount);
            Rewards = new float[agentCount];
            States = new EnvironmentState[agentCount];
            Info = new CustomInfoBatch(agentCount);
            Seeds = new int?[agentCount];
            SeedListed = new bool[agentCount];
            AllAgents = new int[agentCount];
            for (var index = 0; index < agentCount; index++)
            {
                AllAgents[index] = index;
            }
        }

        public EnvironmentDescription Description { get; }
        public int AgentCount { get; }
        public ObservationBatch Observations { get; }
        public ObservationBatch ObservationsAfterReset => _observationsAfterReset ??= ObservationBatch.For(Description, AgentCount);
        public ActionBatch LocalActions { get; }
        public float[] Rewards { get; }
        public EnvironmentState[] States { get; }
        public CustomInfoBatch Info { get; }
        public int?[] Seeds { get; }
        public bool[] SeedListed { get; }
        public int[] AllAgents { get; }

        public void ClearSeeds()
        {
            Array.Clear(Seeds, 0, Seeds.Length);
            Array.Clear(SeedListed, 0, SeedListed.Length);
        }
    }
}
