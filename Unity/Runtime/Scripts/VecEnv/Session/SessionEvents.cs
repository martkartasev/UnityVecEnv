using System;

namespace Scripts.VecEnv.Session
{
    public sealed class SessionEvents
    {
        public event Action PreInitialize;
        public event Action PostInitialize;
        public event Action PreStep;
        public event Action EarlyObservation;
        public event Action PreObservation;
        public event Action PostObservation;
        public event Action PreStepReset;
        public event Action PostStepReset;
        public event Action PostStep;

        public void RemoveAllHandlers()
        {
            PreInitialize = null;
            PostInitialize = null;
            PreStep = null;
            EarlyObservation = null;
            PreObservation = null;
            PostObservation = null;
            PreStepReset = null;
            PostStepReset = null;
            PostStep = null;
        }

        internal void RaisePreInitialize() => PreInitialize?.Invoke();
        internal void RaisePostInitialize() => PostInitialize?.Invoke();
        internal void RaisePreStep() => PreStep?.Invoke();
        internal void RaiseEarlyObservation() => EarlyObservation?.Invoke();
        internal void RaisePreObservation() => PreObservation?.Invoke();
        internal void RaisePostObservation() => PostObservation?.Invoke();
        internal void RaisePreStepReset() => PreStepReset?.Invoke();
        internal void RaisePostStepReset() => PostStepReset?.Invoke();
        internal void RaisePostStep() => PostStep?.Invoke();
    }
}
