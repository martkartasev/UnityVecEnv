using System;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Tests.Golden
{
    internal static class GoldenFixtures
    {
        public const int AgentCount = 3;

        public static readonly VisualObservationDescription Camera = new()
        {
            Name = "camera",
            Shape = new[] { 2, 2, 1 },
            DataType = VisualObservationDataType.UInt8,
            Low = 0,
            High = 255
        };

        public static readonly VisualObservationDescription Depth = new()
        {
            Name = "depth",
            Shape = new[] { 1, 2, 1 },
            DataType = VisualObservationDataType.Float32,
            Low = 0,
            High = 10
        };

        public static EnvironmentDescription Description()
        {
            return new EnvironmentDescription
            {
                ContinuousActions = 2,
                DiscreteActions = new[] { 3, 2 },
                ContinuousObservations = 2,
                DiscreteObservations = new[] { 4 },
                VisualObservations = new[] { Camera, Depth },
                Parameters = new[]
                {
                    new EnvironmentParameter { Key = "mode", ValueType = EnvironmentParameterValueType.String, StringValue = "race" },
                    new EnvironmentParameter { Key = "gravity", ValueType = EnvironmentParameterValueType.Float, FloatValue = 9.81f },
                    new EnvironmentParameter { Key = "laps", ValueType = EnvironmentParameterValueType.Int, IntValue = 3 }
                },
                AgentCount = AgentCount
            };
        }

        public static ObservationBatch Observations(float offset)
        {
            var batch = ObservationBatch.For(Description(), AgentCount);
            for (var agent = 0; agent < AgentCount; agent++)
            {
                batch.ContinuousRow(agent)[0] = offset + agent + 0.25f;
                batch.ContinuousRow(agent)[1] = -(offset + agent + 0.5f);
                batch.DiscreteRow(agent)[0] = agent + (int)offset;
                var camera = batch.Visual[0].Frame(agent);
                for (var pixel = 0; pixel < camera.Length; pixel++) camera[pixel] = (byte)(offset + agent * 10 + pixel + 1);
                var depth = batch.Visual[1].Frame(agent);
                BitConverter.GetBytes(offset + agent).CopyTo(depth.Slice(0, 4));
                BitConverter.GetBytes(offset + agent + 0.5f).CopyTo(depth.Slice(4, 4));
            }

            return batch;
        }

        public static StepResult StepResult()
        {
            var info = new CustomInfoBatch(AgentCount);
            info.Add(0, "distance", 1.5f);
            info.Add(0, "lap", 3);
            info.Add(2, "success", true);
            info.AddVector3(2, "position", 1, 2, 3);
            info.AddQuaternion(2, "rotation", 0, 0, 0, 1);
            info.Add(2, "distance", 4f);

            return new StepResult(
                Observations(0),
                Observations(100),
                new[] { 0.5f, -1f, 2.25f },
                new[] { EnvironmentState.Running, EnvironmentState.Done, EnvironmentState.Truncated },
                info);
        }

        public static ResetResult ResetResult()
        {
            var info = new CustomInfoBatch(AgentCount);
            info.Add(1, "spawn", 7);
            return new ResetResult(Observations(0), info);
        }
    }
}
