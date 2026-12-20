using Unity.Entities;

namespace Scripts.VecEnv.Backends.Entities
{
    public abstract partial class OnDemandSystemGroup : ComponentSystemGroup
    {
        private readonly OnDemandRate _rate = new();

        public void UpdateNow()
        {
            _rate.Requested = true;
            Update();
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            RateManager = _rate;
        }

        private sealed class OnDemandRate : IRateManager
        {
            public bool Requested;

            public float Timestep { get; set; }

            public bool ShouldGroupUpdate(ComponentSystemGroup group)
            {
                var shouldUpdate = Requested;
                Requested = false;
                return shouldUpdate;
            }
        }
    }

    public partial class VecEnvEpisodeSystemGroup : OnDemandSystemGroup
    {
    }

    public partial class VecEnvObservationSystemGroup : OnDemandSystemGroup
    {
    }

    public partial class VecEnvResetSystemGroup : OnDemandSystemGroup
    {
    }
}
