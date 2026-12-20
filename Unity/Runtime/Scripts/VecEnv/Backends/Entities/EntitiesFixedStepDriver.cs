using System;
using Scripts.VecEnv.Session;
using Unity.Entities;

namespace Scripts.VecEnv.Backends.Entities
{
    public sealed class EntitiesFixedStepDriver : IDisposable
    {
        private readonly World _world;
        private readonly FixedStepSimulationSystemGroup _fixedStepGroup;
        private readonly VecEnvTickSystem _tick;
        private readonly VecEnvPhysicsStepCompletedSystem _physicsStepCompleted;

        private EntitiesFixedStepDriver(World world, VecEnvSession session)
        {
            _world = world ?? throw new InvalidOperationException("No Entities world exists to drive the GymVecEnv session.");
            _fixedStepGroup = world.GetOrCreateSystemManaged<FixedStepSimulationSystemGroup>();
            _tick = world.CreateSystemManaged<VecEnvTickSystem>();
            _tick.Session = session;
            _physicsStepCompleted = world.CreateSystemManaged<VecEnvPhysicsStepCompletedSystem>();
            _physicsStepCompleted.Session = session;
            _fixedStepGroup.AddSystemToUpdateList(_tick);
            _fixedStepGroup.AddSystemToUpdateList(_physicsStepCompleted);
            _fixedStepGroup.SortSystems();
        }

        public static IDisposable Attach(VecEnvSession session)
        {
            return new EntitiesFixedStepDriver(World.DefaultGameObjectInjectionWorld, session);
        }

        public void Dispose()
        {
            _tick.Session = null;
            _physicsStepCompleted.Session = null;
            if (!_world.IsCreated) return;

            _fixedStepGroup.RemoveSystemFromUpdateList(_tick);
            _fixedStepGroup.RemoveSystemFromUpdateList(_physicsStepCompleted);
            _world.DestroySystemManaged(_tick);
            _world.DestroySystemManaged(_physicsStepCompleted);
        }
    }

    [DisableAutoCreation]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderFirst = true)]
    internal partial class VecEnvTickSystem : SystemBase
    {
        private bool _sessionStarted;

        public VecEnvSession Session { get; set; }

        protected override void OnUpdate()
        {
            if (Session == null) return;

            if (!_sessionStarted)
            {
                _sessionStarted = true;
                Session.Start();
            }

            Session.Tick();
        }
    }

    [DisableAutoCreation]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    internal partial class VecEnvPhysicsStepCompletedSystem : SystemBase
    {
        public VecEnvSession Session { get; set; }

        protected override void OnUpdate()
        {
            Session?.OnPhysicsStepCompleted();
        }
    }
}
