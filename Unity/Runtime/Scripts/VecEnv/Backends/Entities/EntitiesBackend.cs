using System;
using System.Collections.Generic;
using Scripts.VecEnv.Diagnostics;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Session;
using Unity.Collections;
using Unity.Entities;

namespace Scripts.VecEnv.Backends.Entities
{
    public sealed class EntitiesBackend : IVecEnvBackend
    {
        private readonly World _world;
        private readonly List<Entity> _agents = new();
        private readonly EntityQuery _specQuery;
        private readonly EntityQuery _prefabQuery;
        private VecEnvBatches _batches;
        private Entity _batchesEntity;

        public EntitiesBackend(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _specQuery = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<VecEnvSpec>());
            _prefabQuery = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<VecEnvAgentPrefab>());
        }

        public int AgentCount => _agents.Count;

        private EntityManager EntityManager => _world.EntityManager;

        private VecEnvSpec Spec
        {
            get
            {
                if (_specQuery.IsEmpty)
                {
                    throw new InvalidOperationException(
                        $"World '{_world.Name}' has no {nameof(VecEnvSpec)} singleton; create one before Python initializes.");
                }

                return _specQuery.GetSingleton<VecEnvSpec>();
            }
        }

        public EnvironmentDescription Describe()
        {
            var spec = Spec;
            return new EnvironmentDescription
            {
                ContinuousObservations = spec.ContinuousObservations,
                DiscreteObservations = Array.Empty<int>(),
                VisualObservations = Array.Empty<VisualObservationDescription>(),
                ContinuousActions = spec.ContinuousActions,
                DiscreteActions = Array.Empty<int>(),
                Parameters = Array.Empty<EnvironmentParameter>(),
                AgentCount = AgentCount
            };
        }

        public IBackendOperation LoadScene(InitializeRequest request)
        {
            if (request.ReloadScene || !string.IsNullOrWhiteSpace(request.SceneName))
            {
                VecEnvLog.Warning("The Entities backend keeps the current world; it ignores scene selection and reloads.");
            }

            return CompletedOperation.Instance;
        }

        public IBackendOperation SpawnAgents(int requestedAgentCount)
        {
            var spec = Spec;
            var agentCount = requestedAgentCount > 0 ? requestedAgentCount
                : spec.DefaultAgentCount > 0 ? spec.DefaultAgentCount
                : _agents.Count;

            DestroyAgents();
            var prefab = AgentPrefab();
            using var spawned = EntityManager.Instantiate(prefab, agentCount, Allocator.Temp);
            for (var index = 0; index < spawned.Length; index++)
            {
                var agent = spawned[index];
                EntityManager.SetComponentData(agent, new VecEnvAgent { Index = index });
                EntityManager.SetComponentEnabled<ResetEpisodeRequest>(agent, false);
                _agents.Add(agent);
            }

            AllocateBatches(agentCount, spec);
            return CompletedOperation.Instance;
        }

        public void InitializeAgents()
        {
        }

        public void PrepareReset()
        {
        }

        public void ApplyStep(StepRequest request)
        {
            if (request.TimeScale.HasValue) UnityEngine.Time.timeScale = request.TimeScale.Value;

            CompleteBatchJobs();
            _batches.Actions.CopyFrom(request.Actions.Continuous);
        }

        public void BeginObservationCapture()
        {
        }

        public void CollectRewards(float[] rewards)
        {
            UpdateGroup<VecEnvEpisodeSystemGroup>();
            CompleteBatchJobs();
            _batches.Rewards.CopyTo(rewards);
        }

        public void AdvanceEpisodes(EnvironmentState[] states)
        {
            var maxEpisodeSteps = Spec.MaxEpisodeSteps;
            var episodeSteps = _batches.EpisodeSteps.AsSpan();
            var episodeStates = _batches.States.AsSpan();
            for (var agentIndex = 0; agentIndex < _agents.Count; agentIndex++)
            {
                var stepCount = ++episodeSteps[agentIndex];
                ref var state = ref episodeStates[agentIndex];
                if (state == EnvironmentState.Running && maxEpisodeSteps > 0 && stepCount >= maxEpisodeSteps)
                {
                    state = EnvironmentState.Truncated;
                }

                states[agentIndex] = state;
            }
        }

        public void CollectObservations(ObservationBatch observations)
        {
            UpdateGroup<VecEnvObservationSystemGroup>();
            CompleteBatchJobs();
            _batches.Observations.CopyTo(observations.Continuous);
        }

        public void CollectInfo(CustomInfoBatch info)
        {
        }

        public void ResetEpisodes(IReadOnlyList<int> agentIndices, IReadOnlyList<int?> seedsByAgent)
        {
            CompleteBatchJobs();
            foreach (var agentIndex in agentIndices)
            {
                var agent = _agents[agentIndex];
                var seed = seedsByAgent?[agentIndex];
                EntityManager.SetComponentData(agent, new ResetEpisodeRequest { Seed = (uint)seed.GetValueOrDefault(), HasSeed = seed.HasValue });
                EntityManager.SetComponentEnabled<ResetEpisodeRequest>(agent, true);
                _batches.States[agentIndex] = EnvironmentState.Running;
                _batches.EpisodeSteps[agentIndex] = 0;
                _batches.Rewards[agentIndex] = 0f;
            }

            UpdateGroup<VecEnvResetSystemGroup>();

            foreach (var agentIndex in agentIndices)
            {
                EntityManager.SetComponentEnabled<ResetEpisodeRequest>(_agents[agentIndex], false);
            }
        }

        public void Shutdown()
        {
            ReleaseBatches();
        }

        private Entity AgentPrefab()
        {
            if (_prefabQuery.IsEmpty)
            {
                throw new InvalidOperationException(
                    $"World '{_world.Name}' has no {nameof(VecEnvAgentPrefab)} singleton; create one before Python initializes.");
            }

            var prefab = _prefabQuery.GetSingleton<VecEnvAgentPrefab>().Prefab;
            AddAgentComponents(prefab);
            return prefab;
        }

        private void AddAgentComponents(Entity prefab)
        {
            EntityManager.AddComponent(prefab, new ComponentTypeSet(
                ComponentType.ReadWrite<VecEnvAgent>(),
                ComponentType.ReadWrite<ResetEpisodeRequest>()));
        }

        private void AllocateBatches(int agentCount, VecEnvSpec spec)
        {
            ReleaseBatches();
            _batches = new VecEnvBatches(agentCount, spec);
            _batchesEntity = EntityManager.CreateSingleton(_batches);
        }

        private void ReleaseBatches()
        {
            if (!_batches.IsCreated) return;

            if (_world.IsCreated)
            {
                EntityManager.CompleteAllTrackedJobs();
                EntityManager.DestroyEntity(_batchesEntity);
            }

            _batches.Dispose();
            _batches = default;
        }

        private void CompleteBatchJobs()
        {
            EntityManager.CompleteDependencyBeforeRW<VecEnvBatches>();
        }

        private void DestroyAgents()
        {
            foreach (var agent in _agents)
            {
                if (EntityManager.Exists(agent)) EntityManager.DestroyEntity(agent);
            }

            _agents.Clear();
        }

        private void UpdateGroup<TGroup>() where TGroup : OnDemandSystemGroup
        {
            _world.GetExistingSystemManaged<TGroup>()?.UpdateNow();
        }
    }
}
