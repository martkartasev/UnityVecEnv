using System;
using System.Collections.Generic;
using Google.Protobuf;
using Google.Protobuf.Collections;
using Scripts.VecEnv.Message;
using Scripts.VecEnv.Protocol.Protobuf.Wire;

namespace Scripts.VecEnv.Protocol.Protobuf
{
    public static class BatchedCustomInfoEncoder
    {
        public static int[] BuildIndices(CustomInfoBatch info)
        {
            if (info == null || info.AgentCount == 0)
            {
                return Array.Empty<int>();
            }

            var indices = new List<int>(info.AgentCount);
            for (int i = 0; i < info.AgentCount; i++)
            {
                if (info.HasValues(i))
                {
                    indices.Add(i);
                }
            }

            return indices.ToArray();
        }

        public static BatchedCustomInfo Encode(CustomInfoBatch info, int[] indices)
        {
            var batchedCustomInfo = new BatchedCustomInfo();
            if (indices == null || indices.Length == 0)
            {
                return batchedCustomInfo;
            }

            var floats = new Section(info, CustomInfoValueType.Float, indices.Length);
            var ints = new Section(info, CustomInfoValueType.Int, indices.Length);
            var bools = new Section(info, CustomInfoValueType.Bool, indices.Length);
            var vector3s = new Section(info, CustomInfoValueType.Vector3, indices.Length);
            var quaternions = new Section(info, CustomInfoValueType.Quaternion, indices.Length);

            var floatValues = new float[floats.CellCount];
            var intValues = new int[ints.CellCount];
            var boolValues = new byte[bools.CellCount];
            var vector3Values = new float[vector3s.CellCount * 3];
            var quaternionValues = new float[quaternions.CellCount * 4];

            for (int row = 0; row < indices.Length; row++)
            {
                var agentIndex = indices[row];
                floats.ForEachPresent(row, agentIndex, (cell, column) => floatValues[cell] = column.Floats[agentIndex]);
                ints.ForEachPresent(row, agentIndex, (cell, column) => intValues[cell] = column.Ints[agentIndex]);
                bools.ForEachPresent(row, agentIndex, (cell, column) => boolValues[cell] = column.Bools[agentIndex] ? (byte)1 : (byte)0);
                vector3s.ForEachPresent(row, agentIndex, (cell, column) => Array.Copy(column.Floats, agentIndex * 3, vector3Values, cell * 3, 3));
                quaternions.ForEachPresent(row, agentIndex, (cell, column) => Array.Copy(column.Floats, agentIndex * 4, quaternionValues, cell * 4, 4));
            }

            floats.AddKeysTo(batchedCustomInfo.Keys);
            batchedCustomInfo.ValuesF32 = ByteStringUtils.FloatArrayToByteString(floatValues);
            batchedCustomInfo.Present = ByteStringUtils.ByteArrayToByteString(floats.Present);
            ints.AddKeysTo(batchedCustomInfo.KeysI32);
            batchedCustomInfo.ValuesI32 = ByteStringUtils.IntArrayToByteString(intValues);
            batchedCustomInfo.PresentI32 = ByteStringUtils.ByteArrayToByteString(ints.Present);
            bools.AddKeysTo(batchedCustomInfo.KeysBool);
            batchedCustomInfo.ValuesBool = ByteStringUtils.ByteArrayToByteString(boolValues);
            batchedCustomInfo.PresentBool = ByteStringUtils.ByteArrayToByteString(bools.Present);
            vector3s.AddKeysTo(batchedCustomInfo.KeysVector3);
            batchedCustomInfo.ValuesVector3F32 = ByteStringUtils.FloatArrayToByteString(vector3Values);
            batchedCustomInfo.PresentVector3 = ByteStringUtils.ByteArrayToByteString(vector3s.Present);
            quaternions.AddKeysTo(batchedCustomInfo.KeysQuaternion);
            batchedCustomInfo.ValuesQuaternionF32 = ByteStringUtils.FloatArrayToByteString(quaternionValues);
            batchedCustomInfo.PresentQuaternion = ByteStringUtils.ByteArrayToByteString(quaternions.Present);
            return batchedCustomInfo;
        }

        private sealed class Section
        {
            private readonly List<CustomInfoColumn> _columns = new();

            public Section(CustomInfoBatch info, CustomInfoValueType valueType, int rowCount)
            {
                foreach (var column in info.Columns)
                {
                    if (column.ValueType == valueType)
                    {
                        _columns.Add(column);
                    }
                }

                CellCount = rowCount * _columns.Count;
                Present = new byte[CellCount];
            }

            public int CellCount { get; }
            public byte[] Present { get; }

            public void ForEachPresent(int row, int agentIndex, Action<int, CustomInfoColumn> write)
            {
                for (var key = 0; key < _columns.Count; key++)
                {
                    var column = _columns[key];
                    if (!column.Present[agentIndex])
                    {
                        continue;
                    }

                    var cell = row * _columns.Count + key;
                    write(cell, column);
                    Present[cell] = 1;
                }
            }

            public void AddKeysTo(RepeatedField<string> keys)
            {
                foreach (var column in _columns)
                {
                    keys.Add(column.Key);
                }
            }
        }
    }
}
