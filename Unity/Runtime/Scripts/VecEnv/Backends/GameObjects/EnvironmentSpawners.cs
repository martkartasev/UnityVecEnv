using System;
using Scripts.VecEnv.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Scripts.VecEnv.Backends.GameObjects
{
    public interface IEnvironmentSpawner
    {
        GymAgent DescriptionAgent { get; }

        int Spawn(int requestedCount);
    }

    public static class EnvironmentSpawners
    {
        public static IEnvironmentSpawner FindInLoadedScenes()
        {
            var templates = SceneHierarchy.FindOrdered<GymEnvironmentTemplate>();
            if (templates.Length > 0) return new EnvironmentTemplateSpawner(templates[0]);

            var agents = SceneHierarchy.FindOrdered<GymAgent>();
            return agents.Length > 0 ? new AgentCloneSpawner(agents[0]) : null;
        }

        internal static void Despawn(GameObject root)
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
    }

    public sealed class EnvironmentTemplateSpawner : IEnvironmentSpawner
    {
        private readonly GymEnvironmentTemplate _template;

        public EnvironmentTemplateSpawner(GymEnvironmentTemplate template)
        {
            _template = template;
        }

        public GymAgent DescriptionAgent => _template != null ? _template.DescriptionAgent : null;

        public int Spawn(int requestedCount)
        {
            var environments = SceneHierarchy.FindOrdered<GymEnvironmentTemplate>();
            var targetCount = requestedCount > 0 ? requestedCount
                : _template.defaultEnvCount > 0 ? _template.defaultEnvCount
                : environments.Length;
            if (targetCount <= 0) return environments.Length;

            for (var index = environments.Length - 1; index >= targetCount; index--)
            {
                EnvironmentSpawners.Despawn(environments[index].ClonePrefab);
            }

            for (var cloneIndex = environments.Length; cloneIndex < targetCount; cloneIndex++)
            {
                Clone(cloneIndex);
            }

            return targetCount;
        }

        private void Clone(int cloneIndex)
        {
            var source = _template.ClonePrefab;
            var sourceTransform = source.transform;
            var parent = sourceTransform.parent;
            var rowLength = Math.Max(1, _template.rowlength);
            var localPosition = sourceTransform.localPosition
                                + _template.cloneOffset * (cloneIndex % rowLength)
                                + _template.rowOffset * (cloneIndex / rowLength);
            var position = parent != null ? parent.TransformPoint(localPosition) : localPosition;
            Object.Instantiate(source, position, sourceTransform.rotation, parent);
        }
    }

    public sealed class AgentCloneSpawner : IEnvironmentSpawner
    {
        private readonly GymAgent _template;

        public AgentCloneSpawner(GymAgent template)
        {
            _template = template;
        }

        public GymAgent DescriptionAgent => _template;

        public int Spawn(int requestedCount)
        {
            var agents = SceneHierarchy.FindOrdered<GymAgent>();
            if (requestedCount <= 0) return agents.Length;

            for (var index = agents.Length - 1; index >= requestedCount; index--)
            {
                EnvironmentSpawners.Despawn(agents[index].gameObject);
            }

            for (var index = agents.Length; index < requestedCount; index++)
            {
                Object.Instantiate(_template.gameObject, _template.transform.parent);
            }

            return requestedCount;
        }
    }
}
