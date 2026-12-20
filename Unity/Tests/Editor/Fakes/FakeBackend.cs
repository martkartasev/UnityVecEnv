using System;
using System.Collections.Generic;
using System.Linq;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Session;

namespace Scripts.VecEnv.Tests.Fakes
{
    internal sealed class FakeBackend : IVecEnvBackend, ILocalSteppingBackend
    {
        private readonly List<string> _log;
        private int _observationCollections;

        public FakeBackend(List<string> log, int agentCount)
        {
            _log = log;
            AgentCount = agentCount;
        }

        public int AgentCount { get; set; }
        public int ContinuousObservations { get; set; } = 2;
        public int ContinuousActions { get; set; } = 1;
        public FakeOperation SceneLoad { get; set; } = FakeOperation.Completed();
        public FakeOperation Spawn { get; set; } = FakeOperation.Completed();
        public Func<int, EnvironmentState> EpisodeStateOf { get; set; } = _ => EnvironmentState.Running;
        public Func<int, float> RewardOf { get; set; } = agentIndex => agentIndex + 0.5f;
        public Action<int, CustomInfoBatch> InfoOf { get; set; } = (_, _) => { };
        public Exception CollectObservationsFailure { get; set; }
        public bool HasLocalAgents { get; set; } = true;
        public float LocalActionValue { get; set; } = 7f;

        public List<StepRequest> AppliedSteps { get; } = new();
        public List<(int[] Agents, int?[] Seeds)> Resets { get; } = new();
        public int ShutdownCount { get; private set; }

        public EnvironmentDescription Describe()
        {
            _log.Add("Describe");
            return new EnvironmentDescription
            {
                ContinuousObservations = ContinuousObservations,
                DiscreteObservations = Array.Empty<int>(),
                VisualObservations = Array.Empty<VisualObservationDescription>(),
                ContinuousActions = ContinuousActions,
                DiscreteActions = Array.Empty<int>(),
                Parameters = Array.Empty<EnvironmentParameter>(),
                AgentCount = AgentCount
            };
        }

        public IBackendOperation LoadScene(InitializeRequest request)
        {
            _log.Add("LoadScene");
            return SceneLoad;
        }

        public IBackendOperation SpawnAgents(int requestedAgentCount)
        {
            _log.Add($"SpawnAgents({requestedAgentCount})");
            if (requestedAgentCount > 0) AgentCount = requestedAgentCount;
            return Spawn;
        }

        public void InitializeAgents() => _log.Add("InitializeAgents");

        public void PrepareReset() => _log.Add("PrepareReset");

        public void ApplyStep(StepRequest request)
        {
            _log.Add("ApplyStep");
            AppliedSteps.Add(request);
        }

        public void BeginObservationCapture() => _log.Add("BeginObservationCapture");

        public void CollectRewards(float[] rewards)
        {
            _log.Add("CollectRewards");
            for (var agentIndex = 0; agentIndex < rewards.Length; agentIndex++) rewards[agentIndex] = RewardOf(agentIndex);
        }

        public void AdvanceEpisodes(EnvironmentState[] states)
        {
            _log.Add("AdvanceEpisodes");
            for (var agentIndex = 0; agentIndex < states.Length; agentIndex++) states[agentIndex] = EpisodeStateOf(agentIndex);
        }

        public void CollectObservations(ObservationBatch observations)
        {
            _log.Add("CollectObservations");
            if (CollectObservationsFailure != null) throw CollectObservationsFailure;

            _observationCollections++;
            for (var agentIndex = 0; agentIndex < observations.AgentCount; agentIndex++)
            {
                var row = observations.ContinuousRow(agentIndex);
                for (var column = 0; column < row.Length; column++) row[column] = _observationCollections * 100 + agentIndex * 10 + column;
            }
        }

        public void CollectInfo(CustomInfoBatch info)
        {
            _log.Add("CollectInfo");
            for (var agentIndex = 0; agentIndex < info.AgentCount; agentIndex++) InfoOf(agentIndex, info);
        }

        public void ResetEpisodes(IReadOnlyList<int> agentIndices, IReadOnlyList<int?> seedsByAgent)
        {
            _log.Add($"ResetEpisodes({string.Join(",", agentIndices)})");
            Resets.Add((agentIndices.ToArray(), seedsByAgent?.ToArray()));
        }

        public void Shutdown()
        {
            _log.Add("Shutdown");
            ShutdownCount++;
        }

        public bool TryBeginLocalStepping()
        {
            _log.Add("TryBeginLocalStepping");
            return HasLocalAgents;
        }

        public void ProduceLocalActions(ObservationBatch latestObservations, ActionBatch actions)
        {
            _log.Add("ProduceLocalActions");
            Array.Fill(actions.Continuous, LocalActionValue);
        }

        public void EndLocalStepping() => _log.Add("EndLocalStepping");
    }

    internal sealed class FakeOperation : IBackendOperation
    {
        public static FakeOperation Completed() => new() { IsCompleted = true };

        public bool IsCompleted { get; private set; }
        public Exception Failure { get; private set; }
        public bool Cancelled { get; private set; }

        public void Complete() => IsCompleted = true;

        public void Fail(Exception failure)
        {
            Failure = failure;
            IsCompleted = true;
        }

        public void Cancel() => Cancelled = true;
    }
}
