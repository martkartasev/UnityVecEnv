using System;
using System.Collections;
using System.Collections.Generic;
using Scripts.VecEnv.Core;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace Scripts.VecEnv.Backends.GameObjects
{
    public sealed class GameObjectBackend : IVecEnvBackend, ILocalSteppingBackend
    {
        private const int MaxAgentRegistrationFrames = 8;

        private readonly GameObjectBackendHost _host;
        private readonly Func<IEnvironmentSpawner> _findSpawner;
        private readonly List<GymAgent> _registeredAgents = new();
        private readonly List<GymAgent> _localAgents = new();
        private List<GymAgent> _steppedAgents;
        private IEnvironmentSpawner _spawner;
        private int _requestedAgentCount;
        private bool _shutDown;

        public GameObjectBackend(int defaultAgentCount = 0, Func<IEnvironmentSpawner> findSpawner = null)
        {
            _requestedAgentCount = defaultAgentCount;
            _findSpawner = findSpawner ?? EnvironmentSpawners.FindInLoadedScenes;
            _steppedAgents = _registeredAgents;
            _host = GameObjectBackendHost.Create();
        }

        public int AgentCount => _steppedAgents.Count;

        public IReadOnlyList<GymAgent> Agents => _steppedAgents;

        private GymAgent DescriptionAgent
        {
            get
            {
                var spawnerAgent = _spawner?.DescriptionAgent;
                if (spawnerAgent != null) return spawnerAgent;
                return _registeredAgents.Count > 0 ? _registeredAgents[0] : null;
            }
        }

        public void HandleSceneLoaded()
        {
            _spawner = _findSpawner();
            if (_spawner != null && _spawner.Spawn(_requestedAgentCount) > 0) RegisterAgents();
        }

        public void HandleSceneUnloaded()
        {
            _spawner = null;
            _registeredAgents.Clear();
        }

        public EnvironmentDescription Describe()
        {
            var agent = DescriptionAgent;
            if (agent != null) return agent.DescribeEnvironment(AgentCount);

            return new EnvironmentDescription
            {
                DiscreteObservations = Array.Empty<int>(),
                VisualObservations = Array.Empty<VisualObservationDescription>(),
                DiscreteActions = Array.Empty<int>(),
                Parameters = Array.Empty<EnvironmentParameter>(),
                AgentCount = AgentCount
            };
        }

        public IBackendOperation LoadScene(InitializeRequest request)
        {
            _host.ClearUserStrings();
            return _host.Run(LoadSceneRoutine(request.SceneName, request.ReloadScene));
        }

        public IBackendOperation SpawnAgents(int requestedAgentCount)
        {
            if (requestedAgentCount > 0) _requestedAgentCount = requestedAgentCount;
            return _host.Run(SpawnAgentsRoutine(requestedAgentCount));
        }

        public void InitializeAgents()
        {
            foreach (var agent in _registeredAgents) agent.DoInitialize();
        }

        public void PrepareReset()
        {
            _host.ClearUserStrings();
            RegisterAgents();
        }

        public void ApplyStep(StepRequest request)
        {
            _host.ShowUserStrings(request.UiStrings);
            if (request.TimeScale.HasValue) Time.timeScale = request.TimeScale.Value;

            var actions = request.Actions;
            for (var agentIndex = 0; agentIndex < _steppedAgents.Count; agentIndex++)
            {
                var action = new AgentAction(actions.ContinuousSize, actions.DiscreteSize);
                actions.ContinuousRow(agentIndex).CopyTo(action.Continuous);
                actions.DiscreteRow(agentIndex).CopyTo(action.Discrete);
                _steppedAgents[agentIndex].DoSetAction(action);
            }
        }

        public void BeginObservationCapture()
        {
            foreach (var agent in _steppedAgents) agent.BeginVisualObservationCapture();
        }

        public void CollectRewards(float[] rewards)
        {
            for (var agentIndex = 0; agentIndex < _steppedAgents.Count; agentIndex++)
            {
                rewards[agentIndex] = _steppedAgents[agentIndex].DoCollectReward();
            }
        }

        public void AdvanceEpisodes(EnvironmentState[] states)
        {
            for (var agentIndex = 0; agentIndex < _steppedAgents.Count; agentIndex++)
            {
                states[agentIndex] = _steppedAgents[agentIndex].DoGymStep();
            }
        }

        public void CollectObservations(ObservationBatch observations)
        {
            for (var agentIndex = 0; agentIndex < _steppedAgents.Count; agentIndex++)
            {
                _steppedAgents[agentIndex].WriteObservation(observations, agentIndex);
            }
        }

        public void CollectInfo(CustomInfoBatch info)
        {
            for (var agentIndex = 0; agentIndex < _steppedAgents.Count; agentIndex++)
            {
                _steppedAgents[agentIndex].WriteInfo(info, agentIndex);
            }
        }

        public void ResetEpisodes(IReadOnlyList<int> agentIndices, IReadOnlyList<int?> seedsByAgent)
        {
            foreach (var agentIndex in agentIndices)
            {
                _steppedAgents[agentIndex].DoReset(seedsByAgent?[agentIndex]);
            }

            Physics.SyncTransforms();
        }

        public void Shutdown()
        {
            if (_shutDown) return;

            _shutDown = true;
            _host.Close();
        }

        public bool TryBeginLocalStepping()
        {
            if (_registeredAgents.Count == 0) RegisterAgents();

            _localAgents.Clear();
            foreach (var agent in _registeredAgents)
            {
                if (agent.isActiveAndEnabled) _localAgents.Add(agent);
            }

            if (_localAgents.Count == 0) return false;

            _steppedAgents = _localAgents;
            foreach (var agent in _localAgents) agent.DoInitialize();
            return true;
        }

        public void ProduceLocalActions(ObservationBatch latestObservations, ActionBatch actions)
        {
            for (var agentIndex = 0; agentIndex < _localAgents.Count; agentIndex++)
            {
                var agent = _localAgents[agentIndex];
                var action = agent.ProduceLocalAction(latestObservations, agentIndex);
                CopyLocalAction(agent, "continuous", action.Continuous, actions.ContinuousRow(agentIndex));
                CopyLocalAction(agent, "discrete", action.Discrete, actions.DiscreteRow(agentIndex));
            }
        }

        public void EndLocalStepping()
        {
            _steppedAgents = _registeredAgents;
            _localAgents.Clear();
        }

        private IEnumerator LoadSceneRoutine(string requestedScene, bool reloadScene)
        {
            while (!Bootstrap.LoadingDone) yield return new WaitForFixedUpdate();

            var activeScene = SceneManager.GetActiveScene().name;
            var targetScene = string.IsNullOrWhiteSpace(requestedScene) ? activeScene : requestedScene.Trim();
            if (!reloadScene && targetScene == activeScene) yield break;

            if (Application.isEditor && targetScene != activeScene)
            {
                Debug.LogWarning(
                    $"Ignoring requested scene '{targetScene}' in the editor; open it manually. " +
                    "Scene switching over the initialize endpoint applies to player builds.");
                yield break;
            }

            Debug.Log($"Reloading scene '{targetScene}' for initialization (was '{activeScene}').");

            Resources.UnloadUnusedAssets();
            Random.InitState(0);
            HandleSceneUnloaded();
            Bootstrap.SceneToLoad = targetScene;
            Bootstrap.LoadingDone = false;

            var load = SceneManager.LoadSceneAsync(targetScene, LoadSceneMode.Single);
            if (load == null)
            {
                Bootstrap.SceneToLoad = activeScene;
                Bootstrap.LoadingDone = true;
                Debug.LogError(
                    $"Scene '{targetScene}' could not be loaded; add it to the build settings. " +
                    "Continuing without a reload, so this initialization does NOT start from a clean scene.");
                yield break;
            }

            yield return load;
            while (!Bootstrap.LoadingDone) yield return new WaitForFixedUpdate();

            yield return new WaitForFixedUpdate();
        }

        private IEnumerator SpawnAgentsRoutine(int requestedAgentCount)
        {
            _spawner ??= _findSpawner();
            var expectedAgentCount = _spawner?.Spawn(requestedAgentCount) ?? _registeredAgents.Count;

            for (var frame = 0; frame < MaxAgentRegistrationFrames; frame++)
            {
                RegisterAgents();
                if (expectedAgentCount <= 0 || _registeredAgents.Count >= expectedAgentCount) yield break;

                yield return null;
            }

            RegisterAgents();
            if (_registeredAgents.Count < expectedAgentCount)
            {
                Debug.LogWarning(
                    $"Expected {expectedAgentCount} agents during initialization, but only found {_registeredAgents.Count}. " +
                    $"Environments that spawn GymAgents asynchronously must create them within {MaxAgentRegistrationFrames} frames.");
            }
        }

        internal void RegisterAgent(GymAgent agent)
        {
            if (_registeredAgents.Contains(agent)) return;

            agent.AssignIndex(_registeredAgents.Count);
            _registeredAgents.Add(agent);
        }

        private void RegisterAgents()
        {
            var agents = SceneHierarchy.FindOrdered<GymAgent>();
            if (agents.Length == 0 && DescriptionAgent == null) return;

            _registeredAgents.Clear();
            _registeredAgents.AddRange(agents);
            for (var index = 0; index < _registeredAgents.Count; index++)
            {
                _registeredAgents[index].AssignIndex(index);
            }
        }

        private static void CopyLocalAction<T>(GymAgent agent, string kind, T[] produced, Span<T> destination)
        {
            var producedLength = produced?.Length ?? 0;
            if (producedLength != destination.Length)
            {
                throw new InvalidOperationException(
                    $"GymAgent '{agent.name}' produced {producedLength} {kind} action values, but it declares {destination.Length}.");
            }

            produced.AsSpan().CopyTo(destination);
        }
    }
}
