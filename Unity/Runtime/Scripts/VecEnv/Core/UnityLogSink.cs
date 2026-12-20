using System;
using Scripts.VecEnv.Diagnostics;
using UnityEngine;

namespace Scripts.VecEnv.Core
{
    internal sealed class UnityLogSink : IVecEnvLogSink
    {
        public static readonly UnityLogSink Instance = new();

        public void Info(string message) => Debug.Log(message);

        public void Warning(string message) => Debug.LogWarning(message);

        public void Error(string message) => Debug.LogError(message);

        public void Exception(Exception exception) => Debug.LogException(exception);
    }
}
