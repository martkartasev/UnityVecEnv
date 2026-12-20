using UnityEngine;

namespace Scripts.VecEnv.Message
{
    public sealed class CustomInfoBuilder
    {
        private CustomInfoBatch _batch;
        private int _row;

        public void Add(string key, float value) => _batch.Add(_row, key, value);

        public void Add(string key, int value) => _batch.Add(_row, key, value);

        public void Add(string key, bool value) => _batch.Add(_row, key, value);

        public void Add(string key, Vector3 value) => _batch.AddVector3(_row, key, value.x, value.y, value.z);

        public void Add(string key, Quaternion value) => _batch.AddQuaternion(_row, key, value.x, value.y, value.z, value.w);

        internal void Bind(CustomInfoBatch batch, int row)
        {
            _batch = batch;
            _row = row;
        }
    }
}
