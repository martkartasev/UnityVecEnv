using System;

namespace Scripts.VecEnv.Diagnostics
{
    public interface IVecEnvLogSink
    {
        void Info(string message);
        void Warning(string message);
        void Error(string message);
        void Exception(Exception exception);
    }

    public static class VecEnvLog
    {
        private static IVecEnvLogSink _sink = new ConsoleLogSink();

        public static IVecEnvLogSink Sink
        {
            get => _sink;
            set => _sink = value ?? new ConsoleLogSink();
        }

        public static void Info(string message) => _sink.Info(message);

        public static void Warning(string message) => _sink.Warning(message);

        public static void Error(string message) => _sink.Error(message);

        public static void Exception(Exception exception) => _sink.Exception(exception);

        private sealed class ConsoleLogSink : IVecEnvLogSink
        {
            public void Info(string message) => Console.WriteLine(message);

            public void Warning(string message) => Console.WriteLine($"Warning: {message}");

            public void Error(string message) => Console.Error.WriteLine(message);

            public void Exception(Exception exception) => Console.Error.WriteLine(exception);
        }
    }
}
