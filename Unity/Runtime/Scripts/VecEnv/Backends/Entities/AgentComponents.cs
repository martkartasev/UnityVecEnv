using Unity.Entities;

namespace Scripts.VecEnv.Backends.Entities
{
    public struct VecEnvSpec : IComponentData
    {
        public int ContinuousObservations;
        public int ContinuousActions;
        public int DefaultAgentCount;
        public int MaxEpisodeSteps;
    }

    public struct VecEnvAgentPrefab : IComponentData
    {
        public Entity Prefab;
    }

    public struct VecEnvAgent : IComponentData
    {
        public int Index;
    }

    public struct ResetEpisodeRequest : IComponentData, IEnableableComponent
    {
        public uint Seed;
        public bool HasSeed;
    }
}
