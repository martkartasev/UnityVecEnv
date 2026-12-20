using System;
using Scripts.VecEnv.Diagnostics;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Networking;
using Scripts.VecEnv.Session;
using UnityEngine;

namespace Scripts.VecEnv.Core
{
    public delegate IDisposable SessionDriverFactory(VecEnvSession session);

    public static class GymVecEnv
    {
        private static readonly SessionEvents SharedEvents = new();
        private static IDisposable _driver;

        public static VecEnvSession Session { get; private set; }

        public static bool IsRunning => Session != null && Session.State != SessionState.ShutDown;

        public static SessionSettings Settings { get; private set; } = CreateDefaultSettings();

        public static EnvironmentParameters Parameters => Session?.Parameters ?? EnvironmentParameters.Empty;

        public static event Action PreInitialize { add => SharedEvents.PreInitialize += value; remove => SharedEvents.PreInitialize -= value; }
        public static event Action PostInitialize { add => SharedEvents.PostInitialize += value; remove => SharedEvents.PostInitialize -= value; }
        public static event Action PreStep { add => SharedEvents.PreStep += value; remove => SharedEvents.PreStep -= value; }
        public static event Action EarlyObservation { add => SharedEvents.EarlyObservation += value; remove => SharedEvents.EarlyObservation -= value; }
        public static event Action PreObservation { add => SharedEvents.PreObservation += value; remove => SharedEvents.PreObservation -= value; }
        public static event Action PostObservation { add => SharedEvents.PostObservation += value; remove => SharedEvents.PostObservation -= value; }
        public static event Action PreStepReset { add => SharedEvents.PreStepReset += value; remove => SharedEvents.PreStepReset -= value; }
        public static event Action PostStepReset { add => SharedEvents.PostStepReset += value; remove => SharedEvents.PostStepReset -= value; }
        public static event Action PostStep { add => SharedEvents.PostStep += value; remove => SharedEvents.PostStep -= value; }

        public static VecEnvSession Start(
            IVecEnvBackend backend,
            SessionDriverFactory attachDriver = null,
            IExternalCommunication transport = null)
        {
            if (Session != null)
            {
                throw new InvalidOperationException("A GymVecEnv session is already running; call GymVecEnv.Stop() first.");
            }

            VecEnvLog.Sink = UnityLogSink.Instance;
            Session = new VecEnvSession(backend, transport ?? TransportRegistry.Open(Bootstrap.TransportSettings), Settings, SharedEvents);
            Session.ShutdownRequested += QuitApplication;
            _driver = (attachDriver ?? FixedUpdateDriver.Attach)(Session);
            Application.quitting += Stop;
            return Session;
        }

        public static void Stop()
        {
            Application.quitting -= Stop;
            var session = Session;
            var driver = _driver;
            Session = null;
            _driver = null;
            driver?.Dispose();
            session?.Dispose();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Stop();
            SharedEvents.RemoveAllHandlers();
            Settings = CreateDefaultSettings();
        }

        private static SessionSettings CreateDefaultSettings()
        {
            return new SessionSettings { AllowLocalStepping = Application.isEditor };
        }

        private static void QuitApplication(string reason)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
