namespace Scripts.VecEnv.Message
{
    public struct EnvironmentDescription
    {
        public int ContinuousActions;
        public int ContinuousObservations;

        public int[] DiscreteActions;
        public int[] DiscreteObservations;
        public VisualObservationDescription[] VisualObservations;
        public EnvironmentParameter[] Parameters;

        public int AgentCount;
    }

    public enum VisualObservationDataType
    {
        UInt8,
        Float32
    }

    public struct VisualObservationDescription
    {
        public string Name;
        public int[] Shape;
        public VisualObservationDataType DataType;
        public float Low;
        public float High;

        public int ElementCount
        {
            get
            {
                if (Shape == null || Shape.Length == 0) return 0;

                var count = 1;
                foreach (var dimension in Shape) count *= dimension;
                return count;
            }
        }

        public int BytesPerElement => DataType == VisualObservationDataType.Float32 ? sizeof(float) : sizeof(byte);

        public int FrameByteCount => ElementCount * BytesPerElement;
    }
}
