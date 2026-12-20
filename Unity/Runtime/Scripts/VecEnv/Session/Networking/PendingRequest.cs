using System;
using System.Threading.Tasks;
using Scripts.VecEnv.Protocol;

namespace Scripts.VecEnv.Networking
{
    internal sealed class PendingRequest<TRequest> where TRequest : struct
    {
        private TRequest? _request;
        private TaskCompletionSource<ISerializedMessage> _completion;

        public bool HasRequest => _request.HasValue;

        public Task<ISerializedMessage> Submit(TRequest request)
        {
            _completion?.TrySetCanceled();
            _completion = new TaskCompletionSource<ISerializedMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _request = request;
            return _completion.Task;
        }

        public TRequest? Take()
        {
            var request = _request;
            _request = null;
            return request;
        }

        public void Complete(ISerializedMessage response)
        {
            _completion?.TrySetResult(response);
        }

        public void Fail(Exception error)
        {
            _completion?.TrySetException(error);
        }

        public void Cancel()
        {
            _request = null;
            _completion?.TrySetCanceled();
        }
    }
}
