using System;
using Scripts.VecEnv.Message;
using Unity.Collections;
using Unity.Entities;

namespace Scripts.VecEnv.Backends.Entities
{
    public struct VecEnvBatches : IComponentData
    {
        public AgentRows Actions;
        public AgentRows Observations;
        public AgentValues<float> Rewards;
        public AgentValues<EnvironmentState> States;
        public AgentValues<int> EpisodeSteps;

        internal VecEnvBatches(int agentCount, VecEnvSpec spec)
        {
            Actions = new AgentRows(agentCount, spec.ContinuousActions);
            Observations = new AgentRows(agentCount, spec.ContinuousObservations);
            Rewards = new AgentValues<float>(agentCount);
            States = new AgentValues<EnvironmentState>(agentCount);
            EpisodeSteps = new AgentValues<int>(agentCount);
        }

        internal bool IsCreated => Rewards.IsCreated;

        internal void Dispose()
        {
            Actions.Dispose();
            Observations.Dispose();
            Rewards.Dispose();
            States.Dispose();
            EpisodeSteps.Dispose();
        }
    }

    public struct AgentRows
    {
        [NativeDisableParallelForRestriction] private NativeArray<float> _values;
        private readonly int _rowLength;

        internal AgentRows(int agentCount, int rowLength)
        {
            _values = new NativeArray<float>(agentCount * rowLength, Allocator.Persistent);
            _rowLength = rowLength;
        }

        public Span<float> WritableRow(int agentIndex)
        {
            return _values.AsSpan().Slice(agentIndex * _rowLength, _rowLength);
        }

        public ReadOnlySpan<float> ReadableRow(int agentIndex)
        {
            return _values.AsReadOnlySpan().Slice(agentIndex * _rowLength, _rowLength);
        }

        internal void CopyFrom(float[] source) => _values.CopyFrom(source);

        internal void CopyTo(float[] destination) => _values.CopyTo(destination);

        internal void Dispose() => _values.Dispose();
    }

    public struct AgentValues<T> where T : unmanaged
    {
        [NativeDisableParallelForRestriction] private NativeArray<T> _values;

        internal AgentValues(int agentCount)
        {
            _values = new NativeArray<T>(agentCount, Allocator.Persistent);
        }

        public T this[int agentIndex]
        {
            get => _values[agentIndex];
            set => _values[agentIndex] = value;
        }

        internal bool IsCreated => _values.IsCreated;

        internal Span<T> AsSpan() => _values.AsSpan();

        internal void CopyTo(T[] destination) => _values.CopyTo(destination);

        internal void Dispose() => _values.Dispose();
    }
}
