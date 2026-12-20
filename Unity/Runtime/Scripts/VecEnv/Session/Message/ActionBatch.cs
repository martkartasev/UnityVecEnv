using System;

namespace Scripts.VecEnv.Message
{
    public sealed class ActionBatch
    {
        public ActionBatch(int agentCount, int continuousSize, int discreteSize)
        {
            AgentCount = agentCount;
            ContinuousSize = continuousSize;
            DiscreteSize = discreteSize;
            Continuous = new float[agentCount * continuousSize];
            Discrete = new int[agentCount * discreteSize];
        }

        public static ActionBatch For(EnvironmentDescription description, int agentCount)
        {
            return new ActionBatch(agentCount, description.ContinuousActions, description.DiscreteActions?.Length ?? 0);
        }

        public int AgentCount { get; }
        public int ContinuousSize { get; }
        public int DiscreteSize { get; }
        public float[] Continuous { get; }
        public int[] Discrete { get; }

        public Span<float> ContinuousRow(int agentIndex) => Continuous.AsSpan(agentIndex * ContinuousSize, ContinuousSize);

        public Span<int> DiscreteRow(int agentIndex) => Discrete.AsSpan(agentIndex * DiscreteSize, DiscreteSize);
    }

    public struct AgentAction
    {
        public float[] Continuous;
        public int[] Discrete;

        public AgentAction(int continuousSize, int discreteSize)
        {
            Continuous = new float[continuousSize];
            Discrete = new int[discreteSize];
        }
    }
}
