using System;
using System.Collections.Generic;

namespace Scripts.VecEnv.Message
{
    public sealed class EnvironmentParameters
    {
        public static readonly EnvironmentParameters Empty = new(Array.Empty<EnvironmentParameter>());

        private readonly Dictionary<string, EnvironmentParameter> _parametersByKey = new(StringComparer.Ordinal);

        public EnvironmentParameters(IEnumerable<EnvironmentParameter> parameters)
        {
            foreach (var parameter in parameters ?? Array.Empty<EnvironmentParameter>())
            {
                var key = NormalizeKey(parameter.Key);
                if (_parametersByKey.ContainsKey(key))
                {
                    throw new InvalidOperationException($"Duplicate initialization parameter key '{key}'.");
                }

                var normalizedParameter = parameter;
                normalizedParameter.Key = key;
                _parametersByKey.Add(key, normalizedParameter);
            }
        }

        public IEnumerable<EnvironmentParameter> All => _parametersByKey.Values;

        public bool TryGet(string key, out EnvironmentParameter parameter)
        {
            return _parametersByKey.TryGetValue(NormalizeKey(key), out parameter);
        }

        public string GetString(string key, string defaultValue = "")
        {
            if (!TryGet(key, out var parameter)) return defaultValue;

            EnsureType(key, parameter, EnvironmentParameterValueType.String);
            return parameter.StringValue ?? string.Empty;
        }

        public float GetFloat(string key, float defaultValue = 0f)
        {
            if (!TryGet(key, out var parameter)) return defaultValue;
            if (parameter.ValueType == EnvironmentParameterValueType.Int) return parameter.IntValue;

            EnsureType(key, parameter, EnvironmentParameterValueType.Float);
            return parameter.FloatValue;
        }

        public int GetInt(string key, int defaultValue = 0)
        {
            if (!TryGet(key, out var parameter)) return defaultValue;

            EnsureType(key, parameter, EnvironmentParameterValueType.Int);
            return parameter.IntValue;
        }

        private static string NormalizeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Initialization parameter key cannot be null or whitespace.", nameof(key));
            }

            return key.Trim();
        }

        private static void EnsureType(string key, EnvironmentParameter parameter, EnvironmentParameterValueType expectedType)
        {
            if (parameter.ValueType == expectedType) return;

            throw new InvalidOperationException(
                $"Initialization parameter '{key}' is {parameter.ValueType}, expected {expectedType}.");
        }
    }
}
