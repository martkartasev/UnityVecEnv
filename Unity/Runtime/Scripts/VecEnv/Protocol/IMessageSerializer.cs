using System.IO;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Protocol
{
    public interface IMessageSerializer
    {
        string ContentType { get; }

        InitializeEnvironment DeserializeInitializeRequest(Stream body);
        Reset DeserializeResetRequest(Stream body);
        Step DeserializeStepRequest(Stream body);

        ISerializedMessage SerializeInitializeResponse(EnvironmentDescription description);
        ISerializedMessage SerializeResetResponse(ResetResult result);
        ISerializedMessage SerializeStepResponse(StepResult result);
    }
}
