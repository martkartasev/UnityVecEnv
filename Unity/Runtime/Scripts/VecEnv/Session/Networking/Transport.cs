using System;
using System.Threading;
using System.Threading.Tasks;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Protocol;

namespace Scripts.VecEnv.Networking
{
    public abstract class Transport : IExternalCommunication
    {
        private readonly object _lock = new();
        private readonly ManualResetEventSlim _requestAvailable = new(false);
        private readonly PendingRequest<InitializeRequest> _initialize = new();
        private readonly PendingRequest<ResetRequest> _reset = new();
        private readonly PendingRequest<StepRequest> _step = new();
        private volatile bool _isDisposed;

        protected Transport(IMessageSerializer serializer)
        {
            Serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        }

        protected IMessageSerializer Serializer { get; }

        protected bool IsDisposed => _isDisposed;

        public InitializeRequest? TakeInitialize() => Take(_initialize);

        public ResetRequest? TakeReset() => Take(_reset);

        public StepRequest? TakeStep() => Take(_step);

        public bool WaitForRequest(int timeoutMilliseconds)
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

        public void CompleteInitialize(EnvironmentDescription description)
        {
            Complete(_initialize, () => Serializer.SerializeInitializeResponse(description));
        }

        public void CompleteReset(ResetResult result)
        {
            Complete(_reset, () => Serializer.SerializeResetResponse(result));
        }

        public void CompleteStep(StepResult result)
        {
            Complete(_step, () => Serializer.SerializeStepResponse(result));
        }

        public void Reject(RequestKind request, string reason)
        {
            var error = new RequestRejectedException(reason);
            switch (request)
            {
                case RequestKind.Initialize:
                    Fail(_initialize, error);
                    break;
                case RequestKind.Reset:
                    Fail(_reset, error);
                    break;
                case RequestKind.Step:
                    Fail(_step, error);
                    break;
            }
        }

        protected Task<ISerializedMessage> SubmitInitialize(InitializeRequest request) => Submit(_initialize, request);

        protected Task<ISerializedMessage> SubmitReset(ResetRequest request) => Submit(_reset, request);

        protected Task<ISerializedMessage> SubmitStep(StepRequest request) => Submit(_step, request);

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

        private Task<ISerializedMessage> Submit<TRequest>(PendingRequest<TRequest> pending, TRequest request)
            where TRequest : struct
        {
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return Task.FromCanceled<ISerializedMessage>(new CancellationToken(true));
                }

                var result = pending.Submit(request);
                _requestAvailable.Set();
                return result;
            }
        }

        private TRequest? Take<TRequest>(PendingRequest<TRequest> pending)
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

        private void Complete<TRequest>(PendingRequest<TRequest> pending, Func<ISerializedMessage> serialize)
            where TRequest : struct
        {
            if (_isDisposed)
            {
                return;
            }

            ISerializedMessage response;
            try
            {
                response = serialize();
            }
            catch (Exception e)
            {
                Fail(pending, e);
                throw;
            }

            lock (_lock)
            {
                if (!_isDisposed)
                {
                    pending.Complete(response);
                }
            }
        }

        private void Fail<TRequest>(PendingRequest<TRequest> pending, Exception error)
            where TRequest : struct
        {
            lock (_lock)
            {
                if (!_isDisposed)
                {
                    pending.Fail(error);
                }
            }
        }

        private bool AnyRequestPending => _initialize.HasRequest || _reset.HasRequest || _step.HasRequest;
    }
}
