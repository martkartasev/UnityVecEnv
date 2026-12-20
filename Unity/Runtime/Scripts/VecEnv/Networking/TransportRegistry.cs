using System;
using System.Collections.Generic;
using Scripts.VecEnv.Networking.Http;
using Scripts.VecEnv.Protocol.Protobuf;

namespace Scripts.VecEnv.Networking
{
    public delegate IExternalCommunication TransportFactory(TransportSettings settings);

    public static class TransportRegistry
    {
        private static readonly Dictionary<string, TransportFactory> Factories = new(StringComparer.OrdinalIgnoreCase)
        {
            [HttpTransport.Name] = settings => new HttpTransport(new ProtobufSerializer(), settings.Port)
        };

        public static IReadOnlyCollection<string> Names => Factories.Keys;

        public static void Register(string name, TransportFactory factory)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Transport name cannot be null or whitespace.", nameof(name));
            }

            Factories[name.Trim()] = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public static IExternalCommunication Open(TransportSettings settings)
        {
            if (settings.Name == null || !Factories.TryGetValue(settings.Name, out var factory))
            {
                throw new InvalidOperationException(
                    $"Unknown transport '{settings.Name}'. Registered transports: {string.Join(", ", Factories.Keys)}.");
            }

            return factory(settings);
        }
    }
}
