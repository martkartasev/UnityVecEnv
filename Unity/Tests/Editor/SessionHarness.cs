using System;
using System.Collections.Generic;
using System.Linq;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Session;
using Scripts.VecEnv.Tests.Fakes;

namespace Scripts.VecEnv.Tests
{
    internal sealed class SessionHarness
    {
        public SessionHarness(int agentCount = 2, SessionSettings settings = null)
        {
            Backend = new FakeBackend(Log, agentCount);
            Transport = new FakeTransport(Log);
            Session = new VecEnvSession(Backend, Transport, settings ?? new SessionSettings(), Events);
            Session.ShutdownRequested += reason => ShutdownReasons.Add(reason);
            Events.PreInitialize += () => Log.Add("event:PreInitialize");
            Events.PostInitialize += () => Log.Add("event:PostInitialize");
            Events.PreStep += () => Log.Add("event:PreStep");
            Events.EarlyObservation += () => Log.Add("event:EarlyObservation");
            Events.PreObservation += () => Log.Add("event:PreObservation");
            Events.PostObservation += () => Log.Add("event:PostObservation");
            Events.PreStepReset += () => Log.Add("event:PreStepReset");
            Events.PostStepReset += () => Log.Add("event:PostStepReset");
            Events.PostStep += () => Log.Add("event:PostStep");
        }

        public List<string> Log { get; } = new();
        public List<string> ShutdownReasons { get; } = new();
        public SessionEvents Events { get; } = new();
        public FakeBackend Backend { get; }
        public FakeTransport Transport { get; }
        public VecEnvSession Session { get; }

        public void Initialize(EnvironmentAutoResetMode mode = EnvironmentAutoResetMode.NextStep, int agentCount = 0)
        {
            Transport.Send(new InitializeRequest { AutoResetMode = mode, AgentCount = agentCount });
            Session.Tick();
        }

        public void Reset(params EpisodeReset[] episodes)
        {
            Transport.Send(new ResetRequest { Episodes = episodes });
            Session.Tick();
            PhysicsStep();
        }

        public void InitializeAndReset(EnvironmentAutoResetMode mode = EnvironmentAutoResetMode.NextStep)
        {
            Initialize(mode);
            Reset();
        }

        public void SendStep(int physicsSteps)
        {
            Transport.Send(new StepRequest
            {
                Actions = new ActionBatch(Backend.AgentCount, Backend.ContinuousActions, 0),
                PhysicsSteps = physicsSteps
            });
        }

        public void Step(int physicsSteps)
        {
            SendStep(physicsSteps);
            Session.Tick();
            for (var step = 0; step < physicsSteps; step++) PhysicsStep();
        }

        public void PhysicsStep()
        {
            Log.Add("physics");
            Session.OnPhysicsStepCompleted();
        }

        public void ClearLog() => Log.Clear();

        public string[] EventsAndCompletions()
        {
            return Log.Where(entry => entry.StartsWith("event:") || entry.StartsWith("Complete") || entry.StartsWith("Reject") || entry == "physics")
                .ToArray();
        }
    }
}
