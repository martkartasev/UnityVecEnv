using Scripts.VecEnv.Networking.Http;

namespace Scripts.VecEnv.Networking
{
    public readonly struct TransportSettings
    {
        public const int DefaultPort = 50010;

        public static TransportSettings Default => new(HttpTransport.Name, DefaultPort);

        public string Name { get; }
        public int Port { get; }

        public TransportSettings(string name, int port)
        {
            Name = name;
            Port = port;
        }

        public TransportSettings WithName(string name) => new(name, Port);

        public TransportSettings WithPort(int port) => new(Name, port);
    }
}
