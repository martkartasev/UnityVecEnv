using System.IO;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Protocol
{
    public interface IMessageSerializer
    {
        string ContentType { get; }
        InitializeRequest DeserializeInitializeRequest(Stream body);
        ResetRequest DeserializeResetRequest(Stream body);
        StepRequest DeserializeStepRequest(Stream body);
        ISerializedMessage SerializeInitializeResponse(EnvironmentDescription description);
        ISerializedMessage SerializeResetResponse(ResetResult result);
        ISerializedMessage SerializeStepResponse(StepResult result);
    }
}
