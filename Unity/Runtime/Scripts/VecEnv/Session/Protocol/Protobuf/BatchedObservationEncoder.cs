using System;
using System.Collections.Generic;
using Google.Protobuf;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Protocol.Protobuf.Wire;

namespace Scripts.VecEnv.Protocol.Protobuf
{
    public static class BatchedObservationEncoder
    {
        public static BatchedObservation Encode(ObservationBatch observations)
        {
            var batchedObservation = new BatchedObservation();
            if (observations == null || observations.AgentCount == 0)
            {
                return batchedObservation;
            }

            batchedObservation.NumEnvs = observations.AgentCount;
            batchedObservation.ContinuousSize = observations.ContinuousSize;
            batchedObservation.DiscreteSize = observations.DiscreteSize;
            batchedObservation.ContinuousF32 = ByteStringUtils.FloatArrayToByteString(observations.Continuous);
            batchedObservation.DiscreteI32 = ByteStringUtils.IntArrayToByteString(observations.Discrete);
            foreach (var visual in observations.Visual)
            {
                batchedObservation.Visual.Add(new BatchedVisualObservation
                {
                    Name = visual.Name ?? string.Empty,
                    Data = ByteString.CopyFrom(visual.Data)
                });
            }

            return batchedObservation;
        }

        public static int[] BuildFinalIndices(EnvironmentState[] states)
        {
            if (states == null || states.Length == 0)
            {
                return Array.Empty<int>();
            }

            var indices = new List<int>(states.Length);
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] == EnvironmentState.Done || states[i] == EnvironmentState.Truncated)
                {
                    indices.Add(i);
                }
            }

            return indices.ToArray();
        }

        public static BatchedFinalInfo EncodeFinalInfo(ObservationBatch finalObservations, int[] indices)
        {
            var batchedFinalInfo = new BatchedFinalInfo();
            if (indices == null || indices.Length == 0)
            {
                return batchedFinalInfo;
            }

            var finalObservation = new BatchedObservation
            {
                NumEnvs = indices.Length,
                ContinuousSize = finalObservations.ContinuousSize,
                DiscreteSize = finalObservations.DiscreteSize,
                ContinuousF32 = ByteStringUtils.GatherRows(finalObservations.Continuous, finalObservations.ContinuousSize * sizeof(float), indices),
                DiscreteI32 = ByteStringUtils.GatherRows(finalObservations.Discrete, finalObservations.DiscreteSize * sizeof(int), indices)
            };

            foreach (var visual in finalObservations.Visual)
            {
                finalObservation.Visual.Add(new BatchedVisualObservation
                {
                    Name = visual.Name ?? string.Empty,
                    Data = ByteStringUtils.GatherRows(visual.Data, visual.FrameByteCount, indices)
                });
            }

            batchedFinalInfo.FinalObservation = finalObservation;
            return batchedFinalInfo;
        }
    }
}
