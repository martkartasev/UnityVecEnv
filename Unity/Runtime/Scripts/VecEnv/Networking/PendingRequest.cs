using System.Threading.Tasks;

namespace Scripts.VecEnv.Networking
{
    internal sealed class PendingRequest<TRequest, TResult> where TRequest : struct
    {
        private TRequest? _request;
        private TaskCompletionSource<TResult> _completion;

        public bool HasRequest => _request.HasValue;

        public Task<TResult> Submit(TRequest request)
        {
            _completion?.TrySetCanceled();
            _completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            _request = request;
            return _completion.Task;
        }

        public TRequest? Take()
        {
            var request = _request;
            _request = null;
            return request;
        }

        public void Complete(TResult result)
        {
            _completion?.TrySetResult(result);
        }

        public void Cancel()
        {
            _request = null;
            _completion?.TrySetCanceled();
        }
    }
}
