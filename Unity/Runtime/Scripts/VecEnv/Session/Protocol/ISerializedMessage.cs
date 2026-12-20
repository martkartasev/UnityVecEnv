using System.IO;

namespace Scripts.VecEnv.Protocol
{
    public interface ISerializedMessage
    {
        long Length { get; }
        void WriteTo(Stream output);
    }
}
