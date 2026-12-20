namespace Scripts.VecEnv.Session
{
    public enum SessionState
    {
        Idle,
        LocalStepping,
        Initializing,
        AwaitingReset,
        Resetting,
        Ready,
        Stepping,
        ShutDown
    }

    public sealed class SessionSettings
    {
        public const int DefaultPhysicsStepsPerGymStep = 10;
        public const int DefaultTimeoutMilliseconds = 3000;

        public int PhysicsStepsPerGymStep { get; set; } = DefaultPhysicsStepsPerGymStep;
        public int TimeoutMilliseconds { get; set; } = DefaultTimeoutMilliseconds;
        public bool AllowLocalStepping { get; set; }
    }
}
