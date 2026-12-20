using System;
using System.Linq;
using Google.Protobuf.Collections;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Protocol.Protobuf
{
    public static class ProtobufMessageMapper
    {
        public const uint SupportedProtocolVersion = (uint)Wire.ProtocolVersion.Current;

        public static InitializeRequest ToInitializeRequest(Wire.InitializeRequest request)
        {
            if (request.ProtocolVersion != SupportedProtocolVersion)
            {
                throw new ProtocolMismatchException(request.ProtocolVersion, SupportedProtocolVersion);
            }

            return new InitializeRequest
            {
                AutoResetMode = ToAutoResetMode(request.AutoResetMode),
                AgentCount = request.NumEnvs,
                Parameters = request.Parameters.Select(ToEnvironmentParameter).ToArray(),
                SceneName = request.SceneName ?? string.Empty,
                ReloadScene = request.ReloadScene
            };
        }

        public static ResetRequest ToResetRequest(Wire.ResetRequest request)
        {
            return new ResetRequest
            {
                ReloadScene = request.ReloadScene,
                Episodes = request.EnvsToReset.Select(ToEpisodeReset).ToArray()
            };
        }

        public static StepRequest ToStepRequest(Wire.StepRequest request)
        {
            return new StepRequest
            {
                Actions = ToActionBatch(request.Actions),
                PhysicsSteps = request.PhysicsSteps,
                TimeScale = request.HasTimeScale ? request.TimeScale : null,
                ApplyActionEveryPhysicsStep = request.ApplyActionEveryPhysicsStep,
                UiStrings = request.UiStrings.ToArray()
            };
        }

        public static Wire.InitializeResponse ToInitializeResponse(EnvironmentDescription description)
        {
            var response = new Wire.InitializeResponse
            {
                ProtocolVersion = SupportedProtocolVersion,
                NumEnvs = description.AgentCount
            };

            var actionSpace = new Wire.Space { ContinuousSize = description.ContinuousActions };
            actionSpace.DiscreteSizes.AddRange(description.DiscreteActions ?? Array.Empty<int>());
            response.SingleActionSpace.Add(actionSpace);

            var visualObservations = description.VisualObservations ?? Array.Empty<VisualObservationDescription>();
            var observationSpace = new Wire.Space
            {
                Name = visualObservations.Length > 0 ? "state" : string.Empty,
                ContinuousSize = description.ContinuousObservations
            };
            observationSpace.DiscreteSizes.AddRange(description.DiscreteObservations ?? Array.Empty<int>());
            response.SingleObservationSpace.Add(observationSpace);

            response.SingleVisualObservationSpace.AddRange(visualObservations.Select(ToVisualObservationSpace));
            response.Parameters.AddRange((description.Parameters ?? Array.Empty<EnvironmentParameter>()).Select(ToWireParameter));
            return response;
        }

        public static Wire.ResetResponse ToResetResponse(ResetResult result)
        {
            var customIndices = BatchedCustomInfoEncoder.BuildIndices(result.Info);
            return new Wire.ResetResponse
            {
                Observation = BatchedObservationEncoder.Encode(result.Observations),
                CustomIndicesI32 = ByteStringUtils.IntArrayToByteString(customIndices),
                Custom = BatchedCustomInfoEncoder.Encode(result.Info, customIndices)
            };
        }

        public static Wire.StepResponse ToStepResponse(StepResult result)
        {
            var customIndices = BatchedCustomInfoEncoder.BuildIndices(result.Info);
            var finalIndices = BatchedObservationEncoder.BuildFinalIndices(result.States);
            return new Wire.StepResponse
            {
                Observation = BatchedObservationEncoder.Encode(result.Observations),
                RewardsF32 = ByteStringUtils.FloatArrayToByteString(result.Rewards),
                Dones = ByteStringUtils.StateArrayToByteString(result.States, EnvironmentState.Done),
                Truncates = ByteStringUtils.StateArrayToByteString(result.States, EnvironmentState.Truncated),
                CustomIndicesI32 = ByteStringUtils.IntArrayToByteString(customIndices),
                Custom = BatchedCustomInfoEncoder.Encode(result.Info, customIndices),
                FinalIndicesI32 = ByteStringUtils.IntArrayToByteString(finalIndices),
                FinalInfo = BatchedObservationEncoder.EncodeFinalInfo(result.FinalObservations, finalIndices)
            };
        }

        private static EnvironmentAutoResetMode ToAutoResetMode(Wire.AutoResetMode mode)
        {
            return mode switch
            {
                Wire.AutoResetMode.NextStep => EnvironmentAutoResetMode.NextStep,
                Wire.AutoResetMode.SameStep => EnvironmentAutoResetMode.SameStep,
                _ => throw new NotSupportedException($"Auto-reset mode {mode} is not supported.")
            };
        }

        private static EpisodeReset ToEpisodeReset(Wire.ResetParameters parameters)
        {
            return new EpisodeReset
            {
                AgentIndex = parameters.Index,
                Seed = parameters.HasSeed ? parameters.Seed : null,
                Continuous = parameters.Continuous.ToArray()
            };
        }

        private static ActionBatch ToActionBatch(RepeatedField<Wire.Action> actions)
        {
            var continuousSize = actions.Count > 0 ? actions[0].Continuous.Count : 0;
            var discreteSize = actions.Count > 0 ? actions[0].Discrete.Count : 0;
            var batch = new ActionBatch(actions.Count, continuousSize, discreteSize);
            for (var agentIndex = 0; agentIndex < actions.Count; agentIndex++)
            {
                var action = actions[agentIndex];
                if (action.Continuous.Count != continuousSize || action.Discrete.Count != discreteSize)
                {
                    throw new RequestRejectedException(
                        $"Action {agentIndex} has {action.Continuous.Count} continuous and {action.Discrete.Count} discrete values, " +
                        $"expected {continuousSize} and {discreteSize} like action 0.");
                }

                action.Continuous.CopyTo(batch.Continuous, agentIndex * continuousSize);
                action.Discrete.CopyTo(batch.Discrete, agentIndex * discreteSize);
            }

            return batch;
        }

        private static EnvironmentParameter ToEnvironmentParameter(Wire.EnvironmentParameter parameter)
        {
            var key = parameter.Key ?? string.Empty;
            return parameter.ValueCase switch
            {
                Wire.EnvironmentParameter.ValueOneofCase.StringValue => new EnvironmentParameter
                {
                    Key = key,
                    ValueType = EnvironmentParameterValueType.String,
                    StringValue = parameter.StringValue ?? string.Empty
                },
                Wire.EnvironmentParameter.ValueOneofCase.FloatValue => new EnvironmentParameter
                {
                    Key = key,
                    ValueType = EnvironmentParameterValueType.Float,
                    FloatValue = parameter.FloatValue
                },
                Wire.EnvironmentParameter.ValueOneofCase.IntValue => new EnvironmentParameter
                {
                    Key = key,
                    ValueType = EnvironmentParameterValueType.Int,
                    IntValue = parameter.IntValue
                },
                _ => throw new InvalidOperationException($"Environment parameter '{key}' is missing a typed value.")
            };
        }

        private static Wire.EnvironmentParameter ToWireParameter(EnvironmentParameter parameter)
        {
            var wireParameter = new Wire.EnvironmentParameter { Key = parameter.Key ?? string.Empty };
            switch (parameter.ValueType)
            {
                case EnvironmentParameterValueType.String:
                    wireParameter.StringValue = parameter.StringValue ?? string.Empty;
                    break;
                case EnvironmentParameterValueType.Float:
                    wireParameter.FloatValue = parameter.FloatValue;
                    break;
                case EnvironmentParameterValueType.Int:
                    wireParameter.IntValue = parameter.IntValue;
                    break;
            }

            return wireParameter;
        }

        private static Wire.VisualObservationSpace ToVisualObservationSpace(VisualObservationDescription visualObservation)
        {
            var visualSpace = new Wire.VisualObservationSpace
            {
                Name = visualObservation.Name ?? string.Empty,
                DataType = visualObservation.DataType == VisualObservationDataType.Float32
                    ? Wire.VisualObservationDataType.Float32
                    : Wire.VisualObservationDataType.Uint8,
                Low = visualObservation.Low,
                High = visualObservation.High
            };
            visualSpace.Shape.AddRange(visualObservation.Shape ?? Array.Empty<int>());
            return visualSpace;
        }
    }
}
