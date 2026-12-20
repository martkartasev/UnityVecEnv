using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using Scripts.VecEnv.Diagnostics;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Networking;

namespace Scripts.VecEnv.Session
{
    public sealed class VecEnvSession : IDisposable
    {
        private enum InitializationPhase
        {
            LoadingScene,
            SpawningAgents
        }

        private readonly IVecEnvBackend _backend;
        private readonly IExternalCommunication _transport;
        private readonly List<int> _endedEpisodes = new();
        private SessionBuffers _buffers = SessionBuffers.Empty;
        private EnvironmentAutoResetMode _autoResetMode = EnvironmentAutoResetMode.NextStep;
        private InitializeRequest _initializeRequest;
        private IBackendOperation _initialization;
        private InitializationPhase _initializationPhase;
        private int _physicsStepsInStep;
        private int _physicsStepsCompleted;
        private bool _localSteppingFailed;
        private bool _disposed;

        public VecEnvSession(
            IVecEnvBackend backend,
            IExternalCommunication transport,
            SessionSettings settings = null,
            SessionEvents events = null)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            Settings = settings ?? new SessionSettings();
            Events = events ?? new SessionEvents();
        }

        public event Action<string> ShutdownRequested;

        public SessionState State { get; private set; } = SessionState.Idle;
        public SessionSettings Settings { get; }
        public SessionEvents Events { get; }
        public IVecEnvBackend Backend => _backend;
        public EnvironmentParameters Parameters { get; private set; } = EnvironmentParameters.Empty;
        public EnvironmentDescription Description => _buffers.Description;

        public void Start()
        {
            _backend.InitializeAgents();
            Events.RaisePostInitialize();
        }

        public void Tick()
        {
            if (State == SessionState.ShutDown) return;

            try
            {
                if (TryBeginControlRequest()) return;

                if (State is not (SessionState.Ready or SessionState.Stepping or SessionState.Resetting))
                {
                    RejectPendingStep($"Step requested while the session is {State}; initialize and reset first.");
                }

                switch (State)
                {
                    case SessionState.Idle:
                        if (Settings.AllowLocalStepping && !_localSteppingFailed) TryBeginLocalStepping();
                        break;
                    case SessionState.Initializing:
                        AdvanceInitialization();
                        break;
                    case SessionState.Ready:
                        AwaitStepRequest();
                        break;
                }
            }
            catch (Exception e)
            {
                FailCurrentWork(e);
            }
        }

        public void OnPhysicsStepCompleted()
        {
            try
            {
                switch (State)
                {
                    case SessionState.Resetting:
                        CompleteReset();
                        break;
                    case SessionState.Stepping:
                    case SessionState.LocalStepping:
                        AdvanceStep();
                        break;
                }
            }
            catch (Exception e)
            {
                FailCurrentWork(e);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            CancelInitialization();
            if (State == SessionState.LocalStepping) EndLocalStepping();
            State = SessionState.ShutDown;
            _backend.Shutdown();
            _transport.Dispose();
        }

        private bool TryBeginControlRequest()
        {
            var initialize = _transport.TakeInitialize();
            if (initialize.HasValue)
            {
                BeginInitialize(initialize.Value);
                return true;
            }

            var reset = _transport.TakeReset();
            if (reset.HasValue)
            {
                BeginReset(reset.Value);
                return true;
            }

            return false;
        }

        private void BeginInitialize(InitializeRequest request)
        {
            AbandonCurrentWork(RequestKind.Initialize);
            State = SessionState.Initializing;
            _initializeRequest = request;
            _autoResetMode = request.AutoResetMode;
            Parameters = new EnvironmentParameters(request.Parameters);
            _initializationPhase = InitializationPhase.LoadingScene;
            _initialization = _backend.LoadScene(request);
            AdvanceInitialization();
        }

        private void AdvanceInitialization()
        {
            while (State == SessionState.Initializing && _initialization.IsCompleted)
            {
                if (_initialization.Failure != null)
                {
                    ExceptionDispatchInfo.Capture(_initialization.Failure).Throw();
                }

                if (_initializationPhase == InitializationPhase.LoadingScene)
                {
                    Events.RaisePreInitialize();
                    _initializationPhase = InitializationPhase.SpawningAgents;
                    _initialization = _backend.SpawnAgents(_initializeRequest.AgentCount);
                    continue;
                }

                _initialization = null;
                _backend.InitializeAgents();
                Events.RaisePostInitialize();
                AllocateBuffers();
                State = SessionState.AwaitingReset;
                _transport.CompleteInitialize(Description);
            }
        }

        private void BeginReset(ResetRequest request)
        {
            if (State is SessionState.Idle or SessionState.LocalStepping or SessionState.Initializing)
            {
                Reject(RequestKind.Reset, $"Reset requested while the session is {State}; initialize first.");
                return;
            }

            AbandonCurrentWork(RequestKind.Reset);
            State = SessionState.Resetting;
            _backend.PrepareReset();
            if (_backend.AgentCount != _buffers.AgentCount) AllocateBuffers();

            if (!TryAssignSeeds(request.Episodes, out var problem))
            {
                State = SessionState.AwaitingReset;
                Reject(RequestKind.Reset, problem);
            }
        }

        private bool TryAssignSeeds(EpisodeReset[] episodes, out string problem)
        {
            _buffers.ClearSeeds();
            foreach (var episode in episodes ?? Array.Empty<EpisodeReset>())
            {
                var agentIndex = episode.AgentIndex;
                if (agentIndex < 0 || agentIndex >= _buffers.AgentCount)
                {
                    problem = $"Reset parameter agent index {agentIndex} is outside the valid range 0..{_buffers.AgentCount - 1}.";
                    return false;
                }

                if (_buffers.SeedListed[agentIndex])
                {
                    problem = $"Reset parameters contain duplicate agent index {agentIndex}.";
                    return false;
                }

                _buffers.SeedListed[agentIndex] = true;
                _buffers.Seeds[agentIndex] = episode.Seed;
            }

            problem = null;
            return true;
        }

        private void CompleteReset()
        {
            ResetEpisodes(_buffers.AllAgents, _buffers.Seeds);
            Events.RaisePreObservation();
            _backend.CollectObservations(_buffers.Observations);
            CollectInfo();
            State = SessionState.Ready;
            _transport.CompleteReset(new ResetResult(_buffers.Observations, _buffers.Info));
            Events.RaisePostObservation();
        }

        private void AwaitStepRequest()
        {
            if (!_transport.WaitForRequest(Settings.TimeoutMilliseconds))
            {
                Shutdown($"No step request within {Settings.TimeoutMilliseconds} ms; shutting down. " +
                         "Raise the timeout with the -timeout argument if Python needs longer between steps.");
                return;
            }

            if (TryBeginControlRequest()) return;

            var request = _transport.TakeStep();
            if (request.HasValue) BeginRemoteStep(request.Value);
        }

        private void BeginRemoteStep(StepRequest request)
        {
            var problem = DescribeActionMismatch(request.Actions);
            if (problem != null)
            {
                Reject(RequestKind.Step, problem);
                return;
            }

            BeginStep(request, SessionState.Stepping);
        }

        private string DescribeActionMismatch(ActionBatch actions)
        {
            if (actions == null) return "Step request carries no actions.";
            if (actions.AgentCount != _buffers.AgentCount)
            {
                return $"Step request has actions for {actions.AgentCount} agents, expected {_buffers.AgentCount}.";
            }

            if (actions.AgentCount == 0) return null;

            var description = _buffers.Description;
            var discreteSize = description.DiscreteActions?.Length ?? 0;
            if (actions.ContinuousSize != description.ContinuousActions || actions.DiscreteSize != discreteSize)
            {
                return $"Step request has {actions.ContinuousSize} continuous and {actions.DiscreteSize} discrete action values per agent, " +
                       $"expected {description.ContinuousActions} and {discreteSize}.";
            }

            return null;
        }

        private void BeginStep(StepRequest request, SessionState steppingState)
        {
            State = steppingState;
            _physicsStepsInStep = request.PhysicsSteps > 0 ? request.PhysicsSteps : Math.Max(1, Settings.PhysicsStepsPerGymStep);
            _physicsStepsCompleted = 0;
            _backend.ApplyStep(request);
            Events.RaisePreStep();
            if (_physicsStepsInStep / 2 == 0) BeginEarlyObservation();
        }

        private void AdvanceStep()
        {
            _physicsStepsCompleted++;
            if (_physicsStepsCompleted < _physicsStepsInStep)
            {
                if (_physicsStepsCompleted == _physicsStepsInStep / 2) BeginEarlyObservation();
                return;
            }

            FinishStep();
        }

        private void BeginEarlyObservation()
        {
            Events.RaiseEarlyObservation();
            _backend.BeginObservationCapture();
        }

        private void FinishStep()
        {
            var reportsToPython = State == SessionState.Stepping;
            var buffers = _buffers;

            _backend.CollectRewards(buffers.Rewards);
            _backend.AdvanceEpisodes(buffers.States);
            CollectEndedEpisodes(buffers.States);

            Events.RaisePreObservation();
            _backend.CollectObservations(buffers.Observations);
            if (reportsToPython) CollectInfo();
            Events.RaisePostObservation();

            if (reportsToPython && _autoResetMode == EnvironmentAutoResetMode.SameStep && _endedEpisodes.Count > 0)
            {
                ResetEpisodes(_endedEpisodes, null);
                Events.RaisePreObservation();
                _backend.CollectObservations(buffers.ObservationsAfterReset);
                Events.RaisePostObservation();
                State = SessionState.Ready;
                _transport.CompleteStep(new StepResult(
                    buffers.ObservationsAfterReset, buffers.Observations, buffers.Rewards, buffers.States, buffers.Info));
            }
            else
            {
                if (reportsToPython)
                {
                    State = SessionState.Ready;
                    _transport.CompleteStep(new StepResult(
                        buffers.Observations, buffers.Observations, buffers.Rewards, buffers.States, buffers.Info));
                }

                ResetEpisodes(_endedEpisodes, null);
            }

            Events.RaisePostStep();
            if (!reportsToPython) BeginLocalStep((ILocalSteppingBackend)_backend);
        }

        private void CollectEndedEpisodes(EnvironmentState[] states)
        {
            _endedEpisodes.Clear();
            for (var agentIndex = 0; agentIndex < states.Length; agentIndex++)
            {
                if (states[agentIndex] != EnvironmentState.Running) _endedEpisodes.Add(agentIndex);
            }
        }

        private void CollectInfo()
        {
            _buffers.Info.Clear();
            _backend.CollectInfo(_buffers.Info);
        }

        private void ResetEpisodes(IReadOnlyList<int> agentIndices, IReadOnlyList<int?> seedsByAgent)
        {
            if (agentIndices.Count == 0) return;

            Events.RaisePreStepReset();
            _backend.ResetEpisodes(agentIndices, seedsByAgent);
            Events.RaisePostStepReset();
        }

        private void TryBeginLocalStepping()
        {
            if (_backend is not ILocalSteppingBackend local) return;

            State = SessionState.LocalStepping;
            if (!local.TryBeginLocalStepping())
            {
                State = SessionState.Idle;
                return;
            }

            AllocateBuffers();
            ResetEpisodes(_buffers.AllAgents, null);
            Events.RaisePreObservation();
            _backend.CollectObservations(_buffers.Observations);
            Events.RaisePostObservation();
            BeginLocalStep(local);
        }

        private void BeginLocalStep(ILocalSteppingBackend local)
        {
            if (_backend.AgentCount != _buffers.AgentCount) AllocateBuffers();

            local.ProduceLocalActions(_buffers.Observations, _buffers.LocalActions);
            BeginStep(new StepRequest { Actions = _buffers.LocalActions }, SessionState.LocalStepping);
        }

        private void EndLocalStepping()
        {
            if (_backend is ILocalSteppingBackend local) local.EndLocalStepping();
        }

        private void AllocateBuffers()
        {
            _buffers = new SessionBuffers(_backend.Describe(), _backend.AgentCount);
        }

        private void AbandonCurrentWork(RequestKind incoming)
        {
            switch (State)
            {
                case SessionState.Initializing:
                    CancelInitialization();
                    break;
                case SessionState.Resetting when incoming != RequestKind.Reset:
                    Reject(RequestKind.Reset, $"The reset was interrupted by a new {incoming} request.");
                    break;
                case SessionState.Stepping:
                    Reject(RequestKind.Step, $"The step was interrupted by a new {incoming} request.");
                    break;
                case SessionState.LocalStepping:
                    EndLocalStepping();
                    break;
            }
        }

        private void CancelInitialization()
        {
            _initialization?.Cancel();
            _initialization = null;
        }

        private void FailCurrentWork(Exception exception)
        {
            VecEnvLog.Exception(exception);
            var reason = $"{exception.GetType().Name}: {exception.Message}";
            switch (State)
            {
                case SessionState.Initializing:
                    CancelInitialization();
                    State = SessionState.Idle;
                    _transport.Reject(RequestKind.Initialize, reason);
                    break;
                case SessionState.Resetting:
                    State = SessionState.AwaitingReset;
                    _transport.Reject(RequestKind.Reset, reason);
                    break;
                case SessionState.Stepping:
                    State = SessionState.AwaitingReset;
                    _transport.Reject(RequestKind.Step, reason);
                    break;
                case SessionState.LocalStepping:
                    EndLocalStepping();
                    _localSteppingFailed = true;
                    State = SessionState.Idle;
                    break;
            }
        }

        private void RejectPendingStep(string reason)
        {
            if (_transport.TakeStep().HasValue) Reject(RequestKind.Step, reason);
        }

        private void Reject(RequestKind request, string reason)
        {
            VecEnvLog.Warning($"Rejected the {request} request: {reason}");
            _transport.Reject(request, reason);
        }

        private void Shutdown(string reason)
        {
            VecEnvLog.Info(reason);
            Dispose();
            ShutdownRequested?.Invoke(reason);
        }
    }
}
