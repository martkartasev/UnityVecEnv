using Scripts.VecEnv.Backends.Entities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using Material = UnityEngine.Material;
using SphereCollider = Unity.Physics.SphereCollider;

namespace Scripts.VecEnv.Samples.EntitiesBallChase
{
    public sealed class BallChaseSetup : MonoBehaviour
    {
        [SerializeField] private Mesh ballMesh;
        [SerializeField] private Material ballMaterial;
        [SerializeField, Min(1)] private int defaultAgentCount = 16;
        [SerializeField, Min(0)] private int maxEpisodeSteps = 500;
        private BlobAssetReference<Unity.Physics.Collider> _ballCollider;

        private void Awake()
        {
            var entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            var settings = entityManager.CreateEntity();
            entityManager.AddComponentData(settings, new VecEnvSpec
            {
                ContinuousObservations = BallChaseRules.ContinuousObservations,
                ContinuousActions = BallChaseRules.ContinuousActions,
                DefaultAgentCount = defaultAgentCount,
                MaxEpisodeSteps = maxEpisodeSteps
            });
            entityManager.AddComponentData(settings, new VecEnvAgentPrefab { Prefab = CreateBallPrefab(entityManager) });
        }

        private void OnDestroy()
        {
            DestroyBalls(World.DefaultGameObjectInjectionWorld);
            if (_ballCollider.IsCreated) _ballCollider.Dispose();
        }

        private static void DestroyBalls(World world)
        {
            if (world is not { IsCreated: true }) return;

            using var balls = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<BallChaseAgent>()
                .WithOptions(EntityQueryOptions.IncludePrefab)
                .Build(world.EntityManager);
            world.EntityManager.DestroyEntity(balls);
        }

        private Entity CreateBallPrefab(EntityManager entityManager)
        {
            var prefab = entityManager.CreateEntity();
            entityManager.AddComponent<Prefab>(prefab);
            entityManager.AddComponent<BallChaseAgent>(prefab);
            entityManager.AddComponentData(prefab, LocalTransform.Identity);
            entityManager.AddComponent<LocalToWorld>(prefab);

            _ballCollider = SphereCollider.Create(new SphereGeometry { Center = float3.zero, Radius = BallChaseRules.BallRadius });
            entityManager.AddComponentData(prefab, new PhysicsCollider { Value = _ballCollider });
            entityManager.AddComponentData(prefab, PhysicsMass.CreateDynamic(_ballCollider.Value.MassProperties, 1f));
            entityManager.AddComponentData(prefab, new PhysicsVelocity());
            entityManager.AddComponentData(prefab, new PhysicsDamping { Linear = 0.5f, Angular = 0.5f });
            entityManager.AddComponentData(prefab, new PhysicsGravityFactor { Value = 0f });
            entityManager.AddSharedComponent(prefab, new PhysicsWorldIndex());

            RenderMeshUtility.AddComponents(
                prefab,
                entityManager,
                new RenderMeshDescription(ShadowCastingMode.On, receiveShadows: true),
                new RenderMeshArray(new[] { ballMaterial }, new[] { ballMesh }),
                MaterialMeshInfo.FromRenderMeshArrayIndices(0, 0));
            return prefab;
        }
    }
}
