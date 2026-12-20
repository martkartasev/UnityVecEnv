using System;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Networking
{
    public enum RequestKind
    {
        Initialize,
        Reset,
        Step
    }

    public interface IExternalCommunication : IDisposable
    {
        bool WaitForRequest(int timeoutMilliseconds);
        InitializeRequest? TakeInitialize();
        ResetRequest? TakeReset();
        StepRequest? TakeStep();
        void CompleteInitialize(EnvironmentDescription description);
        void CompleteReset(ResetResult result);
        void CompleteStep(StepResult result);
        void Reject(RequestKind request, string reason);
    }
}
