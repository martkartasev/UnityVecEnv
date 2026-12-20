using Scripts.VecEnv.Core;
using Unity.Entities;
using UnityEngine;

namespace Scripts.VecEnv.Backends.Entities
{
    public sealed class VecEnvEntitiesBootstrap : MonoBehaviour
    {
        private void Start()
        {
            if (GymVecEnv.Session != null)
            {
                Debug.LogWarning("A GymVecEnv session is already running; the Entities bootstrap leaves it in place.", this);
                return;
            }

            GymVecEnv.Start(new EntitiesBackend(World.DefaultGameObjectInjectionWorld), EntitiesFixedStepDriver.Attach);
        }
    }
}
