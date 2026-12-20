using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Scripts.VecEnv.Backends.GameObjects
{
    public static class SceneHierarchy
    {
        public static T[] FindOrdered<T>() where T : Component
        {
            var components = Object.FindObjectsByType<T>(FindObjectsSortMode.None);
            var positions = new HierarchyPosition[components.Length];
            var rootOrder = new RootOrder();
            for (var index = 0; index < components.Length; index++)
            {
                positions[index] = new HierarchyPosition(components[index], rootOrder);
            }

            Array.Sort(positions, components);
            return components;
        }

        private readonly struct HierarchyPosition : IComparable<HierarchyPosition>
        {
            private readonly string _scene;
            private readonly int[] _siblingPath;
            private readonly string _typeName;
            private readonly int _componentIndex;

            public HierarchyPosition(Component component, RootOrder rootOrder)
            {
                var scene = component.gameObject.scene;
                _scene = string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;
                _siblingPath = SiblingPathOf(component.transform, rootOrder);
                _typeName = component.GetType().FullName;
                _componentIndex = Array.IndexOf(component.GetComponents<Component>(), component);
            }

            public int CompareTo(HierarchyPosition other)
            {
                var sceneComparison = string.CompareOrdinal(_scene, other._scene);
                if (sceneComparison != 0) return sceneComparison;

                var commonDepth = Math.Min(_siblingPath.Length, other._siblingPath.Length);
                for (var depth = 0; depth < commonDepth; depth++)
                {
                    var siblingComparison = _siblingPath[depth].CompareTo(other._siblingPath[depth]);
                    if (siblingComparison != 0) return siblingComparison;
                }

                var depthComparison = _siblingPath.Length.CompareTo(other._siblingPath.Length);
                if (depthComparison != 0) return depthComparison;

                var typeComparison = string.CompareOrdinal(_typeName, other._typeName);
                if (typeComparison != 0) return typeComparison;

                return _componentIndex.CompareTo(other._componentIndex);
            }

            private static int[] SiblingPathOf(Transform transform, RootOrder rootOrder)
            {
                var path = new List<int>();
                for (var current = transform; current != null; current = current.parent)
                {
                    path.Add(current.parent != null ? current.GetSiblingIndex() : rootOrder.IndexOf(current.gameObject));
                }

                path.Reverse();
                return path.ToArray();
            }
        }

        private sealed class RootOrder
        {
            private readonly Dictionary<GameObject, int> _indexByRoot = new();

            public int IndexOf(GameObject root)
            {
                if (!_indexByRoot.ContainsKey(root)) AddRootsOf(root.scene);
                return _indexByRoot[root];
            }

            private void AddRootsOf(Scene scene)
            {
                var roots = scene.GetRootGameObjects();
                for (var index = 0; index < roots.Length; index++) _indexByRoot[roots[index]] = index;
            }
        }
    }
}
