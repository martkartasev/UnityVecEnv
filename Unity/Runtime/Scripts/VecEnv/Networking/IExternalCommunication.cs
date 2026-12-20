using System;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Networking
{
    public interface IExternalCommunication : IDisposable
    {
        public Reset? FetchReset();
        public Step? FetchNextStep();
        public InitializeEnvironment? FetchInitialize();
        public bool WaitForNextMessage(int timeoutMilliseconds);
        public void StepCompleted(AgentObservation[] agentObservations, EnvironmentState[] dones, float[] rewards, Info[] infos);
        public void ResetCompleted(AgentObservation[] agentObservations, Info[] infos);
        public void InitializeCompleted(EnvironmentDescription initialize);
    }
}
