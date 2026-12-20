using System.IO;
using NUnit.Framework;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Protocol;
using Scripts.VecEnv.Protocol.Protobuf;

namespace Scripts.VecEnv.Tests.Golden
{
    public class ProtobufGoldenTests
    {
        private readonly ProtobufSerializer _serializer = new();

        [Test]
        public void InitializeResponseMatchesGoldenBytes()
        {
            GoldenFiles.AssertMatches("initialize_response.bin", BytesOf(_serializer.SerializeInitializeResponse(GoldenFixtures.Description())));
        }

        [Test]
        public void ResetResponseMatchesGoldenBytes()
        {
            GoldenFiles.AssertMatches("reset_response.bin", BytesOf(_serializer.SerializeResetResponse(GoldenFixtures.ResetResult())));
        }

        [Test]
        public void StepResponseMatchesGoldenBytes()
        {
            GoldenFiles.AssertMatches("step_response.bin", BytesOf(_serializer.SerializeStepResponse(GoldenFixtures.StepResult())));
        }

        [Test]
        public void InitializeRequestFromPythonIsUnderstood()
        {
            using var body = GoldenFiles.Open("initialize_request.bin");

            var request = _serializer.DeserializeInitializeRequest(body);

            Assert.That(request.AgentCount, Is.EqualTo(3));
            Assert.That(request.AutoResetMode, Is.EqualTo(EnvironmentAutoResetMode.SameStep));
            Assert.That(request.SceneName, Is.EqualTo("Arena"));
            Assert.That(request.ReloadScene, Is.True);
            var parameters = new EnvironmentParameters(request.Parameters);
            Assert.That(parameters.GetString("mode"), Is.EqualTo("race"));
            Assert.That(parameters.GetFloat("gravity"), Is.EqualTo(9.81f));
            Assert.That(parameters.GetInt("laps"), Is.EqualTo(3));
        }

        [Test]
        public void ResetRequestFromPythonIsUnderstood()
        {
            using var body = GoldenFiles.Open("reset_request.bin");

            var request = _serializer.DeserializeResetRequest(body);

            Assert.That(request.Episodes, Has.Length.EqualTo(2));
            Assert.That(request.Episodes[0].AgentIndex, Is.EqualTo(0));
            Assert.That(request.Episodes[0].Seed, Is.EqualTo(11));
            Assert.That(request.Episodes[1].AgentIndex, Is.EqualTo(2));
            Assert.That(request.Episodes[1].Seed, Is.EqualTo(13));
        }

        [Test]
        public void StepRequestFromPythonIsUnderstood()
        {
            using var body = GoldenFiles.Open("step_request.bin");

            var request = _serializer.DeserializeStepRequest(body);

            Assert.That(request.PhysicsSteps, Is.EqualTo(5));
            Assert.That(request.TimeScale, Is.EqualTo(2f));
            Assert.That(request.UiStrings, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(request.Actions.AgentCount, Is.EqualTo(3));
            Assert.That(request.Actions.Continuous, Is.EqualTo(new[] { 0f, 0.5f, 1f, 1.5f, 2f, 2.5f }));
            Assert.That(request.Actions.Discrete, Is.EqualTo(new[] { 0, 1, 1, 0, 2, 1 }));
        }

        [Test]
        public void StepRequestWithRaggedActionsIsRejected()
        {
            var ragged = new Protocol.Protobuf.Wire.StepRequest();
            ragged.Actions.Add(new Protocol.Protobuf.Wire.Action { Continuous = { 1f, 2f } });
            ragged.Actions.Add(new Protocol.Protobuf.Wire.Action { Continuous = { 1f } });

            var error = Assert.Throws<RequestRejectedException>(() => ProtobufMessageMapper.ToStepRequest(ragged));

            Assert.That(error.Message, Does.Contain("Action 1 has 1 continuous and 0 discrete values"));
        }

        private static byte[] BytesOf(ISerializedMessage message)
        {
            using var output = new MemoryStream();
            message.WriteTo(output);
            Assert.That(output.Length, Is.EqualTo(message.Length));
            return output.ToArray();
        }
    }
}
