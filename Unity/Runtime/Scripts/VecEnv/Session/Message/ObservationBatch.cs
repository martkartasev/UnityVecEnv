using System;
using System.Collections.Generic;

namespace Scripts.VecEnv.Message
{
    public sealed class ObservationBatch
    {
        public ObservationBatch(
            int agentCount,
            int continuousSize,
            int discreteSize,
            IReadOnlyList<VisualObservationDescription> visualDescriptions = null)
        {
            AgentCount = agentCount;
            ContinuousSize = continuousSize;
            DiscreteSize = discreteSize;
            Continuous = new float[agentCount * continuousSize];
            Discrete = new int[agentCount * discreteSize];
            Visual = new VisualObservationBatch[visualDescriptions?.Count ?? 0];
            for (var index = 0; index < Visual.Length; index++)
            {
                Visual[index] = new VisualObservationBatch(visualDescriptions[index], agentCount);
            }
        }

        public static ObservationBatch For(EnvironmentDescription description, int agentCount)
        {
            return new ObservationBatch(
                agentCount,
                description.ContinuousObservations,
                description.DiscreteObservations?.Length ?? 0,
                description.VisualObservations);
        }

        public int AgentCount { get; }
        public int ContinuousSize { get; }
        public int DiscreteSize { get; }
        public float[] Continuous { get; }
        public int[] Discrete { get; }
        public VisualObservationBatch[] Visual { get; }

        public Span<float> ContinuousRow(int agentIndex) => Continuous.AsSpan(agentIndex * ContinuousSize, ContinuousSize);

        public Span<int> DiscreteRow(int agentIndex) => Discrete.AsSpan(agentIndex * DiscreteSize, DiscreteSize);
    }

    public sealed class VisualObservationBatch
    {
        public VisualObservationBatch(VisualObservationDescription description, int agentCount)
        {
            Description = description;
            FrameByteCount = description.FrameByteCount;
            Data = new byte[agentCount * FrameByteCount];
        }

        public VisualObservationDescription Description { get; }
        public string Name => Description.Name;
        public int FrameByteCount { get; }
        public byte[] Data { get; }

        public Span<byte> Frame(int agentIndex) => Data.AsSpan(agentIndex * FrameByteCount, FrameByteCount);
    }
}
