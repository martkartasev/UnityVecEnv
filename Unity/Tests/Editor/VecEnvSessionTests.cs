using System;
using System.Linq;
using NUnit.Framework;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Networking;
using Scripts.VecEnv.Session;
using Scripts.VecEnv.Tests.Fakes;

namespace Scripts.VecEnv.Tests
{
    public class VecEnvSessionTests
    {
        [Test]
        public void StartInitializesSceneAgentsAndRaisesPostInitialize()
        {
            var harness = new SessionHarness();

            harness.Session.Start();

            Assert.That(harness.Log, Is.EqualTo(new[] { "InitializeAgents", "event:PostInitialize" }));
        }

        [Test]
        public void InitializeLoadsSceneThenSpawnsThenReportsTheDescription()
        {
            var harness = new SessionHarness(agentCount: 2);

            harness.Initialize(agentCount: 3);

            Assert.That(harness.Log, Is.EqualTo(new[]
            {
                "LoadScene", "event:PreInitialize", "SpawnAgents(3)", "InitializeAgents", "event:PostInitialize", "Describe",
                "CompleteInitialize"
            }));
            Assert.That(harness.Transport.InitializeResponse?.AgentCount, Is.EqualTo(3));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.AwaitingReset));
        }

        [Test]
        public void InitializeWaitsForSlowSceneLoadsAndSpawns()
        {
            var harness = new SessionHarness();
            var sceneLoad = new FakeOperation();
            var spawn = new FakeOperation();
            harness.Backend.SceneLoad = sceneLoad;
            harness.Backend.Spawn = spawn;

            harness.Initialize();
            harness.Session.Tick();
            Assert.That(harness.Log, Does.Not.Contain("event:PreInitialize"));

            sceneLoad.Complete();
            harness.Session.Tick();
            Assert.That(harness.Log, Does.Contain("event:PreInitialize"));
            Assert.That(harness.Log, Does.Not.Contain("event:PostInitialize"));

            spawn.Complete();
            harness.Session.Tick();
            Assert.That(harness.Transport.InitializeResponse.HasValue, Is.True);
        }

        [Test]
        public void FailedSceneLoadRejectsInitialize()
        {
            var harness = new SessionHarness();
            var sceneLoad = new FakeOperation();
            harness.Backend.SceneLoad = sceneLoad;
            harness.Initialize();

            sceneLoad.Fail(new InvalidOperationException("scene missing"));
            harness.Session.Tick();

            Assert.That(harness.Transport.Rejections.Single().Request, Is.EqualTo(RequestKind.Initialize));
            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain("scene missing"));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.Idle));
        }

        [Test]
        public void DuplicateInitializationParametersRejectInitialize()
        {
            var harness = new SessionHarness();
            var parameter = new EnvironmentParameter { Key = "mode", ValueType = EnvironmentParameterValueType.Int, IntValue = 1 };
            harness.Transport.Send(new InitializeRequest { Parameters = new[] { parameter, parameter } });

            harness.Session.Tick();

            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain("Duplicate initialization parameter key 'mode'"));
        }

        [Test]
        public void InitializationParametersAreReadableDuringInitialization()
        {
            var harness = new SessionHarness();
            var observed = -1;
            harness.Events.PreInitialize += () => observed = harness.Session.Parameters.GetInt("steps");
            harness.Transport.Send(new InitializeRequest
            {
                Parameters = new[] { new EnvironmentParameter { Key = " steps ", ValueType = EnvironmentParameterValueType.Int, IntValue = 42 } }
            });

            harness.Session.Tick();

            Assert.That(observed, Is.EqualTo(42));
        }

        [Test]
        public void ResetWaitsOnePhysicsStepThenResetsAllAgentsAndReports()
        {
            var harness = new SessionHarness(agentCount: 3);
            harness.Initialize();
            harness.ClearLog();

            harness.Transport.Send(new ResetRequest());
            harness.Session.Tick();
            Assert.That(harness.Log, Is.EqualTo(new[] { "PrepareReset" }));

            harness.PhysicsStep();

            Assert.That(harness.Log, Is.EqualTo(new[]
            {
                "PrepareReset", "physics", "event:PreStepReset", "ResetEpisodes(0,1,2)", "event:PostStepReset",
                "event:PreObservation", "CollectObservations", "CollectInfo", "CompleteReset", "event:PostObservation"
            }));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.Ready));
        }

        [Test]
        public void ResetPassesSeedsByAgentIndex()
        {
            var harness = new SessionHarness(agentCount: 3);
            harness.Initialize();

            harness.Reset(new EpisodeReset { AgentIndex = 2, Seed = 9 }, new EpisodeReset { AgentIndex = 0, Seed = null });

            Assert.That(harness.Backend.Resets.Single().Seeds, Is.EqualTo(new int?[] { null, null, 9 }));
        }

        [TestCase(-1, "outside the valid range 0..2")]
        [TestCase(3, "outside the valid range 0..2")]
        public void ResetRejectsSeedsForUnknownAgents(int agentIndex, string expectedReason)
        {
            var harness = new SessionHarness(agentCount: 3);
            harness.Initialize();

            harness.Reset(new EpisodeReset { AgentIndex = agentIndex, Seed = 1 });

            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain(expectedReason));
            Assert.That(harness.Backend.Resets, Is.Empty);
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.AwaitingReset));
        }

        [Test]
        public void ResetRejectsDuplicateAgentIndices()
        {
            var harness = new SessionHarness(agentCount: 3);
            harness.Initialize();

            harness.Reset(new EpisodeReset { AgentIndex = 1, Seed = 1 }, new EpisodeReset { AgentIndex = 1, Seed = 2 });

            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain("duplicate agent index 1"));
        }

        [Test]
        public void ResetBeforeInitializeIsRejected()
        {
            var harness = new SessionHarness();

            harness.Reset();

            Assert.That(harness.Transport.Rejections.Single().Request, Is.EqualTo(RequestKind.Reset));
            Assert.That(harness.Backend.Resets, Is.Empty);
        }

        [Test]
        public void StepBeforeResetIsRejected()
        {
            var harness = new SessionHarness();
            harness.Initialize();

            harness.SendStep(physicsSteps: 1);
            harness.Session.Tick();

            Assert.That(harness.Transport.Rejections.Single().Request, Is.EqualTo(RequestKind.Step));
        }

        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(10, 5)]
        public void EarlyObservationHappensHalfwayThroughThePhysicsSteps(int physicsSteps, int physicsStepsBeforeEarlyObservation)
        {
            var harness = new SessionHarness();
            harness.InitializeAndReset();
            harness.ClearLog();

            harness.Step(physicsSteps);

            var log = harness.EventsAndCompletions().ToList();
            var physicsBeforeEarly = log.Take(log.IndexOf("event:EarlyObservation")).Count(entry => entry == "physics");
            var physicsBeforeCompletion = log.Take(log.IndexOf("CompleteStep")).Count(entry => entry == "physics");
            Assert.That(physicsBeforeEarly, Is.EqualTo(physicsStepsBeforeEarlyObservation));
            Assert.That(physicsBeforeCompletion, Is.EqualTo(physicsSteps));
            Assert.That(harness.Log.IndexOf("BeginObservationCapture"), Is.EqualTo(harness.Log.IndexOf("event:EarlyObservation") + 1));
        }

        [Test]
        public void StepWithoutPhysicsStepsUsesTheConfiguredDefault()
        {
            var harness = new SessionHarness(settings: new SessionSettings { PhysicsStepsPerGymStep = 4 });
            harness.InitializeAndReset();
            harness.SendStep(physicsSteps: 0);
            harness.Session.Tick();

            for (var step = 0; step < 3; step++) harness.PhysicsStep();
            Assert.That(harness.Transport.StepResponses, Is.Empty);

            harness.PhysicsStep();
            Assert.That(harness.Transport.StepResponses, Has.Count.EqualTo(1));
        }

        [Test]
        public void NextStepModeReportsTerminalObservationsThenResetsEndedEpisodes()
        {
            var harness = new SessionHarness(agentCount: 2);
            harness.InitializeAndReset(EnvironmentAutoResetMode.NextStep);
            harness.Backend.EpisodeStateOf = agentIndex => agentIndex == 1 ? EnvironmentState.Done : EnvironmentState.Running;
            harness.ClearLog();

            harness.Step(physicsSteps: 1);

            Assert.That(harness.EventsAndCompletions(), Is.EqualTo(new[]
            {
                "event:PreStep", "event:EarlyObservation", "physics", "event:PreObservation", "event:PostObservation",
                "CompleteStep", "event:PreStepReset", "event:PostStepReset", "event:PostStep"
            }));
            var response = harness.Transport.StepResponses.Single();
            Assert.That(response.Observations, Is.EqualTo(response.FinalObservations));
            Assert.That(response.States, Is.EqualTo(new[] { EnvironmentState.Running, EnvironmentState.Done }));
            Assert.That(response.Rewards, Is.EqualTo(new[] { 0.5f, 1.5f }));
            Assert.That(harness.Backend.Resets.Last().Agents, Is.EqualTo(new[] { 1 }));
            Assert.That(harness.Backend.Resets.Last().Seeds, Is.Null);
        }

        [Test]
        public void SameStepModeResetsEndedEpisodesBeforeReportingAndKeepsTerminalObservationsAsFinal()
        {
            var harness = new SessionHarness(agentCount: 2);
            harness.InitializeAndReset(EnvironmentAutoResetMode.SameStep);
            harness.Backend.EpisodeStateOf = agentIndex => agentIndex == 0 ? EnvironmentState.Truncated : EnvironmentState.Running;
            harness.ClearLog();

            harness.Step(physicsSteps: 1);

            Assert.That(harness.EventsAndCompletions(), Is.EqualTo(new[]
            {
                "event:PreStep", "event:EarlyObservation", "physics", "event:PreObservation", "event:PostObservation",
                "event:PreStepReset", "event:PostStepReset", "event:PreObservation", "event:PostObservation", "CompleteStep",
                "event:PostStep"
            }));
            var response = harness.Transport.StepResponses.Single();
            Assert.That(response.FinalObservations.Take(2), Is.EqualTo(new[] { 200f, 201f }));
            Assert.That(response.Observations.Take(2), Is.EqualTo(new[] { 300f, 301f }));
        }

        [Test]
        public void SameStepModeWithoutEndedEpisodesDoesNotReset()
        {
            var harness = new SessionHarness();
            harness.InitializeAndReset(EnvironmentAutoResetMode.SameStep);
            harness.ClearLog();

            harness.Step(physicsSteps: 1);

            Assert.That(harness.Log, Does.Not.Contain("event:PreStepReset"));
            Assert.That(harness.Log.Count(entry => entry == "CollectObservations"), Is.EqualTo(1));
        }

        [Test]
        public void CustomInfoIsCollectedAfterTheStepAndReported()
        {
            var harness = new SessionHarness(agentCount: 3);
            harness.InitializeAndReset();
            harness.Backend.InfoOf = (agentIndex, info) =>
            {
                if (agentIndex == 2) info.Add(agentIndex, "success", true);
            };

            harness.Step(physicsSteps: 1);

            var response = harness.Transport.StepResponses.Single();
            Assert.That(response.InfoKeys, Is.EqualTo(new[] { "success" }));
            Assert.That(response.AgentsWithInfo, Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void StepWithWrongActionShapeIsRejected()
        {
            var harness = new SessionHarness(agentCount: 2);
            harness.InitializeAndReset();
            harness.Transport.Send(new StepRequest { Actions = new ActionBatch(2, 3, 0), PhysicsSteps = 1 });

            harness.Session.Tick();

            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain("expected 1 and 0"));
            Assert.That(harness.Backend.AppliedSteps, Is.Empty);
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.Ready));
        }

        [Test]
        public void StepWithActionsForTheWrongNumberOfAgentsIsRejected()
        {
            var harness = new SessionHarness(agentCount: 2);
            harness.InitializeAndReset();
            harness.Transport.Send(new StepRequest { Actions = new ActionBatch(5, 1, 0), PhysicsSteps = 1 });

            harness.Session.Tick();

            Assert.That(harness.Transport.Rejections.Single().Reason, Does.Contain("actions for 5 agents, expected 2"));
        }

        [Test]
        public void InitializeDuringAStepAbandonsTheStep()
        {
            var harness = new SessionHarness();
            harness.InitializeAndReset();
            harness.SendStep(physicsSteps: 10);
            harness.Session.Tick();
            harness.PhysicsStep();

            harness.Initialize();
            for (var step = 0; step < 10; step++) harness.PhysicsStep();

            Assert.That(harness.Transport.Rejections.Single().Request, Is.EqualTo(RequestKind.Step));
            Assert.That(harness.Transport.StepResponses, Is.Empty);
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.AwaitingReset));
        }

        [Test]
        public void FailureWhileSteppingRejectsTheStep()
        {
            var harness = new SessionHarness();
            harness.InitializeAndReset();
            harness.Backend.CollectObservationsFailure = new InvalidOperationException("sensor broke");

            harness.Step(physicsSteps: 1);

            var rejection = harness.Transport.Rejections.Single();
            Assert.That(rejection.Request, Is.EqualTo(RequestKind.Step));
            Assert.That(rejection.Reason, Is.EqualTo("InvalidOperationException: sensor broke"));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.AwaitingReset));
        }

        [Test]
        public void MissingStepRequestShutsTheSessionDown()
        {
            var harness = new SessionHarness();
            harness.InitializeAndReset();
            harness.Transport.TimesOut = true;

            harness.Session.Tick();

            Assert.That(harness.Session.State, Is.EqualTo(SessionState.ShutDown));
            Assert.That(harness.ShutdownReasons.Single(), Does.Contain("No step request within 3000 ms"));
            Assert.That(harness.Transport.IsDisposed, Is.True);
            Assert.That(harness.Backend.ShutdownCount, Is.EqualTo(1));
        }

        [Test]
        public void LocalSteppingStartsWhenAllowedAndChainsSteps()
        {
            var harness = new SessionHarness(settings: new SessionSettings { AllowLocalStepping = true, PhysicsStepsPerGymStep = 2 });

            harness.Session.Tick();
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.LocalStepping));
            Assert.That(harness.Backend.AppliedSteps.Single().Actions.Continuous, Is.EqualTo(new[] { 7f, 7f }));

            for (var step = 0; step < 4; step++) harness.PhysicsStep();

            Assert.That(harness.Backend.AppliedSteps, Has.Count.EqualTo(3));
            Assert.That(harness.Transport.StepResponses, Is.Empty);
            Assert.That(harness.Log, Does.Not.Contain("CollectInfo"));
        }

        [Test]
        public void LocalSteppingIsNotStartedUnlessAllowed()
        {
            var harness = new SessionHarness();

            harness.Session.Tick();

            Assert.That(harness.Session.State, Is.EqualTo(SessionState.Idle));
            Assert.That(harness.Log, Does.Not.Contain("TryBeginLocalStepping"));
        }

        [Test]
        public void LocalSteppingResetsEndedEpisodesWithoutSeeds()
        {
            var harness = new SessionHarness(settings: new SessionSettings { AllowLocalStepping = true, PhysicsStepsPerGymStep = 1 });
            harness.Backend.EpisodeStateOf = agentIndex => agentIndex == 0 ? EnvironmentState.Done : EnvironmentState.Running;

            harness.Session.Tick();
            harness.PhysicsStep();

            Assert.That(harness.Backend.Resets.Select(reset => reset.Agents), Is.EqualTo(new[] { new[] { 0, 1 }, new[] { 0 } }));
        }

        [Test]
        public void InitializeEndsLocalStepping()
        {
            var harness = new SessionHarness(settings: new SessionSettings { AllowLocalStepping = true });
            harness.Session.Tick();

            harness.Initialize();

            Assert.That(harness.Log, Does.Contain("EndLocalStepping"));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.AwaitingReset));
        }

        [Test]
        public void FailedLocalSteppingIsNotRestarted()
        {
            var harness = new SessionHarness(settings: new SessionSettings { AllowLocalStepping = true });
            harness.Backend.CollectObservationsFailure = new InvalidOperationException("broken");

            harness.Session.Tick();
            harness.Session.Tick();

            Assert.That(harness.Log.Count(entry => entry == "TryBeginLocalStepping"), Is.EqualTo(1));
            Assert.That(harness.Session.State, Is.EqualTo(SessionState.Idle));
        }

        [Test]
        public void DisposeShutsDownBackendAndTransportOnce()
        {
            var harness = new SessionHarness();

            harness.Session.Dispose();
            harness.Session.Dispose();

            Assert.That(harness.Backend.ShutdownCount, Is.EqualTo(1));
            Assert.That(harness.Transport.IsDisposed, Is.True);
        }
    }
}
