using System.IO;
using Google.Protobuf;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Protocol.Protobuf
{
    public sealed class ProtobufSerializer : IMessageSerializer
    {
        public string ContentType => "application/x-protobuf";

        public InitializeEnvironment DeserializeInitializeRequest(Stream body)
        {
            return ProtobufMessageMapper.ToInitializeEnvironment(Wire.InitializeRequest.Parser.ParseFrom(body));
        }

        public Reset DeserializeResetRequest(Stream body)
        {
            return ProtobufMessageMapper.ToReset(Wire.ResetRequest.Parser.ParseFrom(body));
        }

        public Step DeserializeStepRequest(Stream body)
        {
            return ProtobufMessageMapper.ToStep(Wire.StepRequest.Parser.ParseFrom(body));
        }

        public ISerializedMessage SerializeInitializeResponse(EnvironmentDescription description)
        {
            return new SerializedProtobufMessage(ProtobufMessageMapper.ToInitializeResponse(description));
        }

        public ISerializedMessage SerializeResetResponse(ResetResult result)
        {
            return new SerializedProtobufMessage(ProtobufMessageMapper.ToResetResponse(result));
        }

        public ISerializedMessage SerializeStepResponse(StepResult result)
        {
            return new SerializedProtobufMessage(ProtobufMessageMapper.ToStepResponse(result));
        }

        private sealed class SerializedProtobufMessage : ISerializedMessage
        {
            private readonly IMessage _message;

            public SerializedProtobufMessage(IMessage message)
            {
                _message = message;
                Length = message.CalculateSize();
            }

            public long Length { get; }

            public void WriteTo(Stream output)
            {
                _message.WriteTo(output);
            }
        }
    }
}
