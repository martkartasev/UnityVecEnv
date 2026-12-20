using System;
using System.Collections.Generic;
using Scripts.VecEnv.Inference;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Observation;
using Unity.InferenceEngine;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Scripts.VecEnv.Core
{
    [DefaultExecutionOrder(-50)]
    public abstract class GymAgent : MonoBehaviour
    {
        [Header("Observation Specification")] public int continuousObservations = 0;
        public List<int> discreteObservations = new();
        [SerializeField] private List<AgentVisualObservationSource> visualObservationSources = new();

        [Header("Action Specification")] public int continuousActions = 0;
        public List<int> discreteActions = new();

        [Header("Inference")] public ModelAsset inferencePolicy;
        protected bool InferenceEnabled;
        protected EnvironmentState TimeoutStatus = EnvironmentState.Truncated;
        private InferenceHelper _model;
        private AgentVisualObservationSource[] _visualObservationSources = Array.Empty<AgentVisualObservationSource>();
        private VisualObservationDescription[] _visualObservationDescriptions = Array.Empty<VisualObservationDescription>();
        private bool _visualObservationSourcesInitialized;

        [Header("Agent")]
        [Min(0)]
        [Tooltip("Maximum steps per episode. Set to 0 to disable automatic truncation.")]
        public int gymSteps;

        protected int CurrentStep;
        protected EnvironmentState DoneStatus;
        protected float EpisodeReward;
        protected float PreviousEpisodeReward;
        private readonly AgentObservation _observation = new(0, 0);
        private bool _incompleteObservationReported;
        private readonly CustomInfoBuilder _infoBuilder = new();
        private Random.State _resetRandomState;
        private bool _hasResetRandomState;

        internal int AgentIndex { get; private set; } = -1;
        internal float LatestStepReward { get; private set; }
        internal float LastEpisodeReward => PreviousEpisodeReward;
        internal AgentAction LatestAction { get; private set; }
        internal ReadOnlySpan<float> LatestContinuousObservation => _observation.Continuous;
        internal IReadOnlyList<AgentVisualObservationSource> VisualObservationSources => visualObservationSources;

        public int GetGymAgentIndex()
        {
            if (AgentIndex < 0) Bootstrap.RegisterAgent(this);
            return AgentIndex;
        }

        protected virtual void Initialize()
        {
        }

        protected abstract void GymReset();
        protected abstract void SetAction(AgentAction agentAction);
        protected abstract void CollectObservation(ref AgentObservation observation);
        protected abstract float CollectReward();
        protected abstract EnvironmentState GymStep();

        protected virtual void CollectInfo(CustomInfoBuilder info)
        {
        }

        protected virtual void CollectEnvironmentParameters(EnvironmentParameterCollector parameters)
        {
        }

        protected virtual AgentAction ProduceDummyAction(AgentAction dummyAgentAction)
        {
            return dummyAgentAction;
        }

        public EnvironmentState IsDone()
        {
            return DoneStatus;
        }

        public float GetEpisodeReward()
        {
            return EpisodeReward;
        }

        public int GetCurrentStep()
        {
            return CurrentStep;
        }

        internal void AssignIndex(int index)
        {
            AgentIndex = index;
        }

        internal void DoInitialize()
        {
            EnsureVisualObservationSourcesInitialized();
            Initialize();
        }

        internal EnvironmentDescription DescribeEnvironment(int agentCount)
        {
            EnsureVisualObservationSourcesInitialized();
            var parameters = new EnvironmentParameterCollector();
            CollectEnvironmentParameters(parameters);
            return new EnvironmentDescription
            {
                ContinuousObservations = continuousObservations,
                DiscreteObservations = discreteObservations.ToArray(),
                VisualObservations = _visualObservationDescriptions,
                ContinuousActions = continuousActions,
                DiscreteActions = discreteActions.ToArray(),
                Parameters = parameters.ToArray(),
                AgentCount = agentCount
            };
        }

        internal void WriteObservation(ObservationBatch batch, int row)
        {
            _observation.BindTo(batch, row);
            var observation = _observation;
            CollectObservation(ref observation);
            if (observation != _observation) observation.CopyValuesTo(_observation);
            if (!observation.IsComplete) ReportIncompleteObservation(observation);
            WriteVisualObservations(batch, row);
        }

        internal void WriteInfo(CustomInfoBatch batch, int row)
        {
            _infoBuilder.Bind(batch, row);
            CollectInfo(_infoBuilder);
        }

        internal float DoCollectReward()
        {
            LatestStepReward = CollectReward();
            EpisodeReward += LatestStepReward;
            return LatestStepReward;
        }

        internal EnvironmentState DoGymStep()
        {
            CurrentStep++;
            DoneStatus = GymStep();
            if (DoneStatus == EnvironmentState.Running && gymSteps > 0 && CurrentStep >= gymSteps) DoneStatus = TimeoutStatus;
            return DoneStatus;
        }

        internal void DoReset(int? seed)
        {
            PreviousEpisodeReward = EpisodeReward;
            var sharedRandomState = Random.state;
            try
            {
                if (seed.HasValue)
                {
                    Random.InitState(seed.Value);
                }
                else if (_hasResetRandomState)
                {
                    Random.state = _resetRandomState;
                }
                else
                {
                    Random.InitState(Math.Max(AgentIndex, 0));
                }

                GymReset();
                _resetRandomState = Random.state;
                _hasResetRandomState = true;
            }
            finally
            {
                Random.state = sharedRandomState;
            }

            EpisodeReward = 0;
            LatestStepReward = 0;
            CurrentStep = 0;
            DoneStatus = EnvironmentState.Running;
        }

        internal void DoSetAction(AgentAction agentAction)
        {
            LatestAction = agentAction;
            SetAction(agentAction);
        }

        internal void BeginVisualObservationCapture()
        {
            EnsureVisualObservationSourcesInitialized();
            foreach (var source in _visualObservationSources)
            {
                source.BeginAsyncCapture();
            }
        }

        internal AgentAction ProduceLocalAction(ObservationBatch observations, int row)
        {
            if (inferencePolicy == null)
            {
                DisposeInferenceHelper();
                InferenceEnabled = false;
                return ProduceDummyAction(new AgentAction(continuousActions, discreteActions.Count));
            }

            if (_model == null || _model.PolicyAsset != inferencePolicy)
            {
                DisposeInferenceHelper();
                EnsureVisualObservationSourcesInitialized();
                _model = new InferenceHelper(inferencePolicy, _visualObservationDescriptions);
            }

            InferenceEnabled = true;
            return _model.DoInference(observations, row);
        }

        private void ReportIncompleteObservation(AgentObservation observation)
        {
            if (_incompleteObservationReported) return;

            _incompleteObservationReported = true;
            Debug.LogWarning(
                $"GymAgent '{name}' appended {observation.Progress} observations; values that were not set are sent as zero. " +
                "This warning is shown once per agent.",
                this);
        }

        private void WriteVisualObservations(ObservationBatch batch, int row)
        {
            EnsureVisualObservationSourcesInitialized();
            if (_visualObservationSources.Length != batch.Visual.Length)
            {
                throw new InvalidOperationException(
                    $"GymAgent '{name}' has {_visualObservationSources.Length} visual observation sources, " +
                    $"but the environment describes {batch.Visual.Length}. All agents must share one observation specification.");
            }

            for (var index = 0; index < _visualObservationSources.Length; index++)
            {
                var source = _visualObservationSources[index];
                var stream = batch.Visual[index];
                if (source.ObservationName != stream.Name)
                {
                    throw new InvalidOperationException(
                        $"GymAgent '{name}' visual observation {index} is named '{source.ObservationName}', " +
                        $"but the environment describes '{stream.Name}'. All agents must share one observation specification.");
                }

                source.WriteObservation(stream.Frame(row));
            }
        }

        private void DisposeInferenceHelper()
        {
            _model?.Dispose();
            _model = null;
        }

        private void EnsureVisualObservationSourcesInitialized()
        {
            if (_visualObservationSourcesInitialized)
            {
                return;
            }

            _visualObservationSources = (visualObservationSources ?? new List<AgentVisualObservationSource>()).ToArray();
            _visualObservationDescriptions = new VisualObservationDescription[_visualObservationSources.Length];
            var usedNames = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < _visualObservationSources.Length; i++)
            {
                _visualObservationDescriptions[i] = InitializeVisualObservationSource(_visualObservationSources[i], i, usedNames);
            }

            _visualObservationSourcesInitialized = true;
        }

        private VisualObservationDescription InitializeVisualObservationSource(
            AgentVisualObservationSource source,
            int index,
            HashSet<string> usedNames)
        {
            if (source == null)
            {
                throw new InvalidOperationException(
                    $"GymAgent '{name}' has a missing visual observation source reference at index {index}. " +
                    "Remove null entries or assign a valid AgentVisualObservationSource in the Observation Specification.");
            }

            if (source.transform != transform && !source.transform.IsChildOf(transform))
            {
                throw new InvalidOperationException(
                    $"GymAgent '{name}' references visual observation source '{source.name}' that is not part of the agent hierarchy. " +
                    "Assign only AgentVisualObservationSource components on this agent or its children.");
            }

            source.InitializeSource(this, index);
            var description = source.GetDescription();
            if (!usedNames.Add(description.Name))
            {
                throw new InvalidOperationException(
                    $"GymAgent '{name}' has duplicate visual observation name '{description.Name}'. " +
                    "Visual observation source names must be unique per agent.");
            }

            return description;
        }

        private void OnDestroy()
        {
            DisposeInferenceHelper();

            if (_visualObservationSourcesInitialized)
            {
                foreach (var source in _visualObservationSources)
                {
                    source.ShutdownSource();
                }
            }
        }
    }
}
