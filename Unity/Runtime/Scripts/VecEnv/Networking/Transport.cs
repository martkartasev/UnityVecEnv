using System.Threading;
using System.Threading.Tasks;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Networking
{
    public abstract class Transport : IExternalCommunication
    {
        private readonly object _lock = new();
        private readonly ManualResetEventSlim _requestAvailable = new(false);
        private readonly PendingRequest<InitializeEnvironment, EnvironmentDescription> _initialize = new();
        private readonly PendingRequest<Reset, ResetResult> _reset = new();
        private readonly PendingRequest<Step, StepResult> _step = new();
        private volatile bool _isDisposed;

        protected bool IsDisposed => _isDisposed;

        public InitializeEnvironment? FetchInitialize() => Take(_initialize);

        public Reset? FetchReset() => Take(_reset);

        public Step? FetchNextStep() => Take(_step);

        public bool WaitForNextMessage(int timeoutMilliseconds)
        {
            if (_isDisposed)
            {
                return false;
            }

            if (timeoutMilliseconds <= 0)
            {
                _requestAvailable.Wait();
                return true;
            }

            return _requestAvailable.Wait(timeoutMilliseconds);
        }

        public void InitializeCompleted(EnvironmentDescription description)
        {
            Complete(_initialize, description);
        }

        public void ResetCompleted(AgentObservation[] agentObservations, Info[] infos)
        {
            Complete(_reset, new ResetResult(agentObservations, infos));
        }

        public void StepCompleted(AgentObservation[] agentObservations, EnvironmentState[] dones, float[] rewards, Info[] infos)
        {
            Complete(_step, new StepResult(agentObservations, dones, rewards, infos));
        }

        protected Task<EnvironmentDescription> SubmitInitialize(InitializeEnvironment request) => Submit(_initialize, request);

        protected Task<ResetResult> SubmitReset(Reset request) => Submit(_reset, request);

        protected Task<StepResult> SubmitStep(Step request) => Submit(_step, request);

        protected abstract void StopReceiving();

        public void Dispose()
        {
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _initialize.Cancel();
                _reset.Cancel();
                _step.Cancel();
                _requestAvailable.Set();
            }

            StopReceiving();
            _requestAvailable.Dispose();
        }

        private Task<TResult> Submit<TRequest, TResult>(PendingRequest<TRequest, TResult> pending, TRequest request)
            where TRequest : struct
        {
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return Task.FromCanceled<TResult>(new CancellationToken(true));
                }

                var result = pending.Submit(request);
                _requestAvailable.Set();
                return result;
            }
        }

        private TRequest? Take<TRequest, TResult>(PendingRequest<TRequest, TResult> pending)
            where TRequest : struct
        {
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return null;
                }

                var request = pending.Take();
                if (!AnyRequestPending)
                {
                    _requestAvailable.Reset();
                }

                return request;
            }
        }

        private void Complete<TRequest, TResult>(PendingRequest<TRequest, TResult> pending, TResult result)
            where TRequest : struct
        {
            lock (_lock)
            {
                if (!_isDisposed)
                {
                    pending.Complete(result);
                }
            }
        }

        private bool AnyRequestPending => _initialize.HasRequest || _reset.HasRequest || _step.HasRequest;
    }
}
