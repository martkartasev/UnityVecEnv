using System;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Core
{
    [Obsolete("Use the static GymVecEnv class instead.")]
    public sealed class GymVecEnvManager
    {
        private GymVecEnvManager()
        {
        }

        public static GymVecEnvManager Instance { get; } = new();

        public static bool IsInitialized => GymVecEnv.IsRunning;

        public int physicsStepsPerGymStep
        {
            get => GymVecEnv.Settings.PhysicsStepsPerGymStep;
            set => GymVecEnv.Settings.PhysicsStepsPerGymStep = value;
        }

        public int timeoutMilliseconds
        {
            get => GymVecEnv.Settings.TimeoutMilliseconds;
            set => GymVecEnv.Settings.TimeoutMilliseconds = value;
        }

        public event Action PreInitialize { add => GymVecEnv.PreInitialize += value; remove => GymVecEnv.PreInitialize -= value; }
        public event Action PostInitialize { add => GymVecEnv.PostInitialize += value; remove => GymVecEnv.PostInitialize -= value; }
        public event Action PreStep { add => GymVecEnv.PreStep += value; remove => GymVecEnv.PreStep -= value; }
        public event Action EarlyObservation { add => GymVecEnv.EarlyObservation += value; remove => GymVecEnv.EarlyObservation -= value; }
        public event Action PreObservation { add => GymVecEnv.PreObservation += value; remove => GymVecEnv.PreObservation -= value; }
        public event Action PostObservation { add => GymVecEnv.PostObservation += value; remove => GymVecEnv.PostObservation -= value; }
        public event Action PreStepReset { add => GymVecEnv.PreStepReset += value; remove => GymVecEnv.PreStepReset -= value; }
        public event Action PostStepReset { add => GymVecEnv.PostStepReset += value; remove => GymVecEnv.PostStepReset -= value; }
        public event Action PostStep { add => GymVecEnv.PostStep += value; remove => GymVecEnv.PostStep -= value; }

        public bool TryGetInitializationParameter(string key, out EnvironmentParameter parameter)
        {
            return GymVecEnv.Parameters.TryGet(key, out parameter);
        }

        public string GetInitializationString(string key, string defaultValue = "")
        {
            return GymVecEnv.Parameters.GetString(key, defaultValue);
        }

        public float GetInitializationFloat(string key, float defaultValue = 0f)
        {
            return GymVecEnv.Parameters.GetFloat(key, defaultValue);
        }

        public int GetInitializationInt(string key, int defaultValue = 0)
        {
            return GymVecEnv.Parameters.GetInt(key, defaultValue);
        }
    }
}
