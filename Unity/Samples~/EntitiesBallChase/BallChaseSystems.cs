using Scripts.VecEnv.Backends.Entities;
using Scripts.VecEnv.Message;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Scripts.VecEnv.Samples.EntitiesBallChase
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    [BurstCompile]
    public partial struct BallChaseActionSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VecEnvBatches>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new PushBalls
            {
                Actions = SystemAPI.GetSingleton<VecEnvBatches>().Actions,
                DeltaTime = SystemAPI.Time.DeltaTime
            }.ScheduleParallel();
        }

        [BurstCompile]
        [WithAll(typeof(BallChaseAgent))]
        private partial struct PushBalls : IJobEntity
        {
            [ReadOnly] public AgentRows Actions;
            public float DeltaTime;

            private void Execute(in VecEnvAgent agent, ref PhysicsVelocity velocity)
            {
                var action = Actions.ReadableRow(agent.Index);
                var push = math.clamp(new float3(action[0], 0f, action[1]), -1f, 1f);
                var linear = velocity.Linear + push * BallChaseRules.Acceleration * DeltaTime;
                var speed = math.length(linear);
                velocity.Linear = speed > BallChaseRules.MaxSpeed ? linear * (BallChaseRules.MaxSpeed / speed) : linear;
            }
        }
    }

    [UpdateInGroup(typeof(VecEnvEpisodeSystemGroup))]
    [BurstCompile]
    public partial struct BallChaseEpisodeSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VecEnvBatches>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var batches = SystemAPI.GetSingletonRW<VecEnvBatches>().ValueRW;
            new ScoreBalls { Rewards = batches.Rewards, States = batches.States }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct ScoreBalls : IJobEntity
        {
            public AgentValues<float> Rewards;
            public AgentValues<EnvironmentState> States;

            private void Execute(in VecEnvAgent agent, in LocalTransform transform, in BallChaseAgent ball)
            {
                var distance = math.distance(transform.Position.xz, ball.Target.xz);
                var reachedTarget = distance < BallChaseRules.SuccessDistance;
                Rewards[agent.Index] = -BallChaseRules.DistancePenaltyPerStep * distance
                                       + (reachedTarget ? BallChaseRules.SuccessReward : 0f);
                if (reachedTarget) States[agent.Index] = EnvironmentState.Done;
            }
        }
    }

    [UpdateInGroup(typeof(VecEnvObservationSystemGroup))]
    [BurstCompile]
    public partial struct BallChaseObservationSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VecEnvBatches>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new ObserveBalls { Observations = SystemAPI.GetSingletonRW<VecEnvBatches>().ValueRW.Observations }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct ObserveBalls : IJobEntity
        {
            public AgentRows Observations;

            private void Execute(in VecEnvAgent agent, in LocalTransform transform, in PhysicsVelocity velocity, in BallChaseAgent ball)
            {
                var toTarget = (ball.Target - transform.Position).xz / (2f * BallChaseRules.ArenaHalfSize);
                var velocityRatio = velocity.Linear.xz / BallChaseRules.MaxSpeed;
                var observation = Observations.WritableRow(agent.Index);
                observation[0] = toTarget.x;
                observation[1] = toTarget.y;
                observation[2] = velocityRatio.x;
                observation[3] = velocityRatio.y;
            }
        }
    }

    [UpdateInGroup(typeof(VecEnvResetSystemGroup))]
    [BurstCompile]
    public partial struct BallChaseResetSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (request, agent, ball, transform, velocity) in SystemAPI
                         .Query<RefRO<ResetEpisodeRequest>, RefRO<VecEnvAgent>, RefRW<BallChaseAgent>, RefRW<LocalTransform>, RefRW<PhysicsVelocity>>())
            {
                ref var chase = ref ball.ValueRW;
                if (request.ValueRO.HasSeed) chase.Random = Random.CreateFromIndex(request.ValueRO.Seed);
                else if (chase.Random.state == 0) chase.Random = Random.CreateFromIndex((uint)agent.ValueRO.Index);

                chase.Origin = BallChaseRules.OriginOf(agent.ValueRO.Index);
                transform.ValueRW = LocalTransform.FromPosition(chase.Origin + BallChaseRules.RandomPointInArena(ref chase.Random));
                chase.Target = chase.Origin + BallChaseRules.RandomPointInArena(ref chase.Random);
                velocity.ValueRW = default;
            }
        }
    }
}
