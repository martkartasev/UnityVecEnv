using System;
using System.Collections;
using System.Collections.Generic;
using Scripts.VecEnv.Core;
using Scripts.VecEnv.Session;
using UnityEngine;

namespace Scripts.VecEnv.Backends.GameObjects
{
    internal sealed class GameObjectBackendHost : MonoBehaviour
    {
        private GymUserStringOverlay _userStringOverlay;

        public static GameObjectBackendHost Create()
        {
            var host = new GameObject("GymVecEnv GameObject Backend") { hideFlags = HideFlags.HideInHierarchy };
            if (Application.isPlaying) DontDestroyOnLoad(host);
            return host.AddComponent<GameObjectBackendHost>();
        }

        public IBackendOperation Run(IEnumerator routine)
        {
            return new CoroutineOperation(this, routine);
        }

        public void ShowUserStrings(IReadOnlyList<string> lines)
        {
            if (lines == null || lines.Count == 0)
            {
                ClearUserStrings();
                return;
            }

            if (_userStringOverlay == null) _userStringOverlay = gameObject.AddComponent<GymUserStringOverlay>();
            _userStringOverlay.SetLines(lines);
        }

        public void ClearUserStrings()
        {
            if (_userStringOverlay == null) return;

            _userStringOverlay.enabled = false;
            Destroy(_userStringOverlay);
            _userStringOverlay = null;
        }

        public void Close()
        {
            if (this == null) return;

            ClearUserStrings();
            StopAllCoroutines();
            Destroy(gameObject);
        }

        private sealed class CoroutineOperation : IBackendOperation
        {
            private readonly MonoBehaviour _host;
            private readonly Coroutine _coroutine;

            public CoroutineOperation(MonoBehaviour host, IEnumerator routine)
            {
                _host = host;
                _coroutine = host.StartCoroutine(Run(routine));
            }

            public bool IsCompleted { get; private set; }
            public Exception Failure { get; private set; }

            public void Cancel()
            {
                if (IsCompleted) return;

                IsCompleted = true;
                if (_host != null && _coroutine != null) _host.StopCoroutine(_coroutine);
            }

            private IEnumerator Run(IEnumerator routine)
            {
                while (!IsCompleted)
                {
                    object current;
                    try
                    {
                        if (!routine.MoveNext()) break;
                        current = routine.Current;
                    }
                    catch (Exception e)
                    {
                        Failure = e;
                        break;
                    }

                    yield return current;
                }

                IsCompleted = true;
            }
        }
    }
}
