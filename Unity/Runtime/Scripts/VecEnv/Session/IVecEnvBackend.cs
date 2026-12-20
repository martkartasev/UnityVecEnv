using System;
using System.Collections.Generic;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Session
{
    public interface IVecEnvBackend
    {
        int AgentCount { get; }
        EnvironmentDescription Describe();
        IBackendOperation LoadScene(InitializeRequest request);
        IBackendOperation SpawnAgents(int requestedAgentCount);
        void InitializeAgents();
        void PrepareReset();
        void ApplyStep(StepRequest request);
        void BeginObservationCapture();
        void CollectRewards(float[] rewards);
        void AdvanceEpisodes(EnvironmentState[] states);
        void CollectObservations(ObservationBatch observations);
        void CollectInfo(CustomInfoBatch info);
        void ResetEpisodes(IReadOnlyList<int> agentIndices, IReadOnlyList<int?> seedsByAgent);
        void Shutdown();
    }

    public interface ILocalSteppingBackend
    {
        bool TryBeginLocalStepping();
        void ProduceLocalActions(ObservationBatch latestObservations, ActionBatch actions);
        void EndLocalStepping();
    }

    public interface IBackendOperation
    {
        bool IsCompleted { get; }
        Exception Failure { get; }
        void Cancel();
    }

    public sealed class CompletedOperation : IBackendOperation
    {
        public static readonly IBackendOperation Instance = new CompletedOperation();

        private CompletedOperation()
        {
        }

        public bool IsCompleted => true;
        public Exception Failure => null;

        public void Cancel()
        {
        }
    }
}
