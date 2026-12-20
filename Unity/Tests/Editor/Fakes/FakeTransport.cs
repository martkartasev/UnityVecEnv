using System.Collections.Generic;
using System.Linq;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Networking;

namespace Scripts.VecEnv.Tests.Fakes
{
    internal sealed class FakeTransport : IExternalCommunication
    {
        private readonly List<string> _log;
        private InitializeRequest? _initialize;
        private ResetRequest? _reset;
        private StepRequest? _step;

        public FakeTransport(List<string> log)
        {
            _log = log;
        }

        public bool TimesOut { get; set; }
        public bool IsDisposed { get; private set; }
        public EnvironmentDescription? InitializeResponse { get; private set; }
        public List<RecordedResult> ResetResponses { get; } = new();
        public List<RecordedResult> StepResponses { get; } = new();
        public List<(RequestKind Request, string Reason)> Rejections { get; } = new();

        public void Send(InitializeRequest request) => _initialize = request;

        public void Send(ResetRequest request) => _reset = request;

        public void Send(StepRequest request) => _step = request;

        public bool WaitForRequest(int timeoutMilliseconds) => !TimesOut;

        public InitializeRequest? TakeInitialize() => Take(ref _initialize);

        public ResetRequest? TakeReset() => Take(ref _reset);

        public StepRequest? TakeStep() => Take(ref _step);

        public void CompleteInitialize(EnvironmentDescription description)
        {
            _log.Add("CompleteInitialize");
            InitializeResponse = description;
        }

        public void CompleteReset(ResetResult result)
        {
            _log.Add("CompleteReset");
            ResetResponses.Add(new RecordedResult(result.Observations, result.Observations, null, null, result.Info));
        }

        public void CompleteStep(StepResult result)
        {
            _log.Add("CompleteStep");
            StepResponses.Add(new RecordedResult(result.Observations, result.FinalObservations, result.Rewards, result.States, result.Info));
        }

        public void Reject(RequestKind request, string reason)
        {
            _log.Add($"Reject{request}");
            Rejections.Add((request, reason));
        }

        public void Dispose() => IsDisposed = true;

        private static T? Take<T>(ref T? slot) where T : struct
        {
            var request = slot;
            slot = null;
            return request;
        }
    }

    internal sealed class RecordedResult
    {
        public RecordedResult(
            ObservationBatch observations,
            ObservationBatch finalObservations,
            float[] rewards,
            EnvironmentState[] states,
            CustomInfoBatch info)
        {
            Observations = observations.Continuous.ToArray();
            FinalObservations = finalObservations.Continuous.ToArray();
            Rewards = rewards?.ToArray();
            States = states?.ToArray();
            InfoKeys = info.Columns.Select(column => column.Key).ToArray();
            AgentsWithInfo = Enumerable.Range(0, info.AgentCount).Where(info.HasValues).ToArray();
        }

        public float[] Observations { get; }
        public float[] FinalObservations { get; }
        public float[] Rewards { get; }
        public EnvironmentState[] States { get; }
        public string[] InfoKeys { get; }
        public int[] AgentsWithInfo { get; }
    }
}
