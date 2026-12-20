using System;
using Google.Protobuf;
using Scripts.VecEnv.Message;

namespace Scripts.VecEnv.Protocol.Protobuf
{
    public static class ByteStringUtils
    {
        public static ByteString FloatArrayToByteString(float[] values)
        {
            return CopyPrimitiveArray(values, sizeof(float));
        }

        public static ByteString IntArrayToByteString(int[] values)
        {
            return CopyPrimitiveArray(values, sizeof(int));
        }

        public static ByteString StateArrayToByteString(EnvironmentState[] states, EnvironmentState activeState)
        {
            if (states == null || states.Length == 0)
            {
                return ByteString.Empty;
            }

            var bytes = new byte[states.Length];
            for (int i = 0; i < states.Length; i++)
            {
                bytes[i] = states[i] == activeState ? (byte)1 : (byte)0;
            }

            return ByteArrayToByteString(bytes);
        }

        public static ByteString GatherRows(Array source, int rowByteCount, int[] rows)
        {
            if (rowByteCount == 0 || rows.Length == 0)
            {
                return ByteString.Empty;
            }

            var bytes = new byte[rows.Length * rowByteCount];
            for (var row = 0; row < rows.Length; row++)
            {
                Buffer.BlockCopy(source, rows[row] * rowByteCount, bytes, row * rowByteCount, rowByteCount);
            }

            return ByteArrayToByteString(bytes);
        }

        public static ByteString ByteArrayToByteString(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return ByteString.Empty;
            }

            return UnsafeByteOperations.UnsafeWrap(new ReadOnlyMemory<byte>(bytes));
        }

        private static ByteString CopyPrimitiveArray(Array values, int elementSize)
        {
            if (values == null || values.Length == 0)
            {
                return ByteString.Empty;
            }

            var bytes = new byte[values.Length * elementSize];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            return ByteArrayToByteString(bytes);
        }
    }
}
