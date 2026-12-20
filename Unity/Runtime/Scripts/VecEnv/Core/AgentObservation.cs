using System;
using UnityEngine;

namespace Scripts.VecEnv.Message
{
    public sealed class AgentObservation
    {
        private int _continuousAppended;
        private int _discreteAppended;

        public AgentObservation(int continuousSize, int discreteSize)
        {
            BindTo(new ObservationBatch(1, continuousSize, discreteSize), 0);
        }

        public Span<float> Continuous => Batch.ContinuousRow(Row);
        public Span<int> Discrete => Batch.DiscreteRow(Row);

        internal ObservationBatch Batch { get; private set; }
        internal int Row { get; private set; }
        internal bool IsComplete => _continuousAppended == Batch.ContinuousSize && _discreteAppended == Batch.DiscreteSize;

        internal string Progress =>
            $"{_continuousAppended} of {Batch.ContinuousSize} continuous and {_discreteAppended} of {Batch.DiscreteSize} discrete";

        public AgentObservation AppendContinuous(float value)
        {
            var row = Continuous;
            if (_continuousAppended >= row.Length) throw Overflow("continuous", row.Length);
            row[_continuousAppended++] = value;
            return this;
        }

        public AgentObservation AppendContinuous(ReadOnlySpan<float> values)
        {
            var row = Continuous;
            if (_continuousAppended + values.Length > row.Length) throw Overflow("continuous", row.Length);
            values.CopyTo(row.Slice(_continuousAppended));
            _continuousAppended += values.Length;
            return this;
        }

        public AgentObservation AppendContinuous(Vector3 value)
        {
            return AppendContinuous(value.x).AppendContinuous(value.y).AppendContinuous(value.z);
        }

        public AgentObservation AppendContinuous(Quaternion value)
        {
            return AppendContinuous(value.x).AppendContinuous(value.y).AppendContinuous(value.z).AppendContinuous(value.w);
        }

        public AgentObservation AppendDiscrete(int value)
        {
            var row = Discrete;
            if (_discreteAppended >= row.Length) throw Overflow("discrete", row.Length);
            row[_discreteAppended++] = value;
            return this;
        }

        internal void BindTo(ObservationBatch batch, int row)
        {
            Batch = batch;
            Row = row;
            _continuousAppended = 0;
            _discreteAppended = 0;
            Continuous.Clear();
            Discrete.Clear();
        }

        internal void CopyValuesTo(AgentObservation destination)
        {
            Continuous.CopyTo(destination.Continuous);
            Discrete.CopyTo(destination.Discrete);
        }

        private static InvalidOperationException Overflow(string kind, int declared)
        {
            return new InvalidOperationException($"Appended more {kind} observations than the {declared} the agent declares.");
        }
    }
}
