using Unity.Entities;
using Unity.Mathematics;

namespace Scripts.VecEnv.Samples.EntitiesBallChase
{
    public struct BallChaseAgent : IComponentData
    {
        public float3 Origin;
        public float3 Target;
        public Random Random;
    }

    internal static class BallChaseRules
    {
        public const int ContinuousObservations = 4;
        public const int ContinuousActions = 2;
        public const float BallRadius = 0.5f;
        public const float ArenaHalfSize = 5f;
        public const float EnvironmentSpacing = 14f;
        public const int EnvironmentsPerRow = 10;
        public const float Acceleration = 8f;
        public const float MaxSpeed = 6f;
        public const float SuccessDistance = 0.75f;
        public const float SuccessReward = 1f;
        public const float DistancePenaltyPerStep = 0.01f;

        public static float3 OriginOf(int agentIndex)
        {
            return new float3(agentIndex % EnvironmentsPerRow, 0f, agentIndex / EnvironmentsPerRow) * EnvironmentSpacing;
        }

        public static float3 RandomPointInArena(ref Random random)
        {
            var point = random.NextFloat2(-ArenaHalfSize, ArenaHalfSize);
            return new float3(point.x, 0f, point.y);
        }
    }
}
