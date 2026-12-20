using System;
using System.Collections.Generic;

namespace Scripts.VecEnv.Message
{
    public enum CustomInfoValueType
    {
        Float,
        Int,
        Bool,
        Vector3,
        Quaternion
    }

    public sealed class CustomInfoBatch
    {
        private readonly Dictionary<string, CustomInfoColumn> _columnsByKey = new(StringComparer.Ordinal);
        private readonly List<CustomInfoColumn> _columns = new();
        private readonly bool[] _agentHasValues;

        public CustomInfoBatch(int agentCount)
        {
            AgentCount = agentCount;
            _agentHasValues = new bool[agentCount];
        }

        public int AgentCount { get; }

        public IReadOnlyList<CustomInfoColumn> Columns => _columns;

        public bool HasValues(int agentIndex) => _agentHasValues[agentIndex];

        public void Clear()
        {
            foreach (var column in _columns)
            {
                column.Deactivate();
            }

            _columns.Clear();
            Array.Clear(_agentHasValues, 0, _agentHasValues.Length);
        }

        public void Add(int agentIndex, string key, float value)
        {
            ColumnFor(agentIndex, key, CustomInfoValueType.Float).Floats[agentIndex] = value;
        }

        public void Add(int agentIndex, string key, int value)
        {
            ColumnFor(agentIndex, key, CustomInfoValueType.Int).Ints[agentIndex] = value;
        }

        public void Add(int agentIndex, string key, bool value)
        {
            ColumnFor(agentIndex, key, CustomInfoValueType.Bool).Bools[agentIndex] = value;
        }

        public void AddVector3(int agentIndex, string key, float x, float y, float z)
        {
            var values = ColumnFor(agentIndex, key, CustomInfoValueType.Vector3).Floats;
            var offset = agentIndex * 3;
            values[offset] = x;
            values[offset + 1] = y;
            values[offset + 2] = z;
        }

        public void AddQuaternion(int agentIndex, string key, float x, float y, float z, float w)
        {
            var values = ColumnFor(agentIndex, key, CustomInfoValueType.Quaternion).Floats;
            var offset = agentIndex * 4;
            values[offset] = x;
            values[offset + 1] = y;
            values[offset + 2] = z;
            values[offset + 3] = w;
        }

        private CustomInfoColumn ColumnFor(int agentIndex, string key, CustomInfoValueType valueType)
        {
            var normalizedKey = NormalizeKey(key);
            if (!_columnsByKey.TryGetValue(normalizedKey, out var column) || (!column.IsActive && column.ValueType != valueType))
            {
                column = new CustomInfoColumn(normalizedKey, valueType, AgentCount);
                _columnsByKey[normalizedKey] = column;
            }

            if (column.ValueType != valueType)
            {
                throw new InvalidOperationException(
                    $"Custom info key '{normalizedKey}' was emitted as both {column.ValueType} and {valueType}.");
            }

            if (!column.IsActive)
            {
                column.Activate();
                _columns.Add(column);
            }

            column.Present[agentIndex] = true;
            _agentHasValues[agentIndex] = true;
            return column;
        }

        private static string NormalizeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Custom info key cannot be null or whitespace.", nameof(key));
            }

            return key.Trim();
        }
    }

    public sealed class CustomInfoColumn
    {
        internal CustomInfoColumn(string key, CustomInfoValueType valueType, int agentCount)
        {
            Key = key;
            ValueType = valueType;
            Width = WidthOf(valueType);
            Present = new bool[agentCount];
            Floats = valueType is CustomInfoValueType.Float or CustomInfoValueType.Vector3 or CustomInfoValueType.Quaternion
                ? new float[agentCount * Width]
                : Array.Empty<float>();
            Ints = valueType == CustomInfoValueType.Int ? new int[agentCount] : Array.Empty<int>();
            Bools = valueType == CustomInfoValueType.Bool ? new bool[agentCount] : Array.Empty<bool>();
        }

        public string Key { get; }
        public CustomInfoValueType ValueType { get; }
        public int Width { get; }
        public bool[] Present { get; }
        public float[] Floats { get; }
        public int[] Ints { get; }
        public bool[] Bools { get; }

        internal bool IsActive { get; private set; }

        internal void Activate() => IsActive = true;

        internal void Deactivate()
        {
            IsActive = false;
            Array.Clear(Present, 0, Present.Length);
        }

        private static int WidthOf(CustomInfoValueType valueType)
        {
            return valueType switch
            {
                CustomInfoValueType.Vector3 => 3,
                CustomInfoValueType.Quaternion => 4,
                _ => 1
            };
        }
    }
}
