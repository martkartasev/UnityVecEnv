using System;

namespace Scripts.VecEnv.Protocol
{
    public sealed class ProtocolMismatchException : Exception
    {
        public uint ClientVersion { get; }
        public uint SupportedVersion { get; }

        public ProtocolMismatchException(uint clientVersion, uint supportedVersion)
            : base($"Client speaks protocol version {clientVersion}, this Unity package speaks version {supportedVersion}. " +
                   "Install the same unity-vecenv version in Python as the Unity package.")
        {
            ClientVersion = clientVersion;
            SupportedVersion = supportedVersion;
        }
    }
}
