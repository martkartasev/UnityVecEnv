using System;
using System.Collections;
using Scripts.VecEnv.Session;
using UnityEngine;

namespace Scripts.VecEnv.Core
{
    [DefaultExecutionOrder(-500)]
    internal sealed class FixedUpdateDriver : MonoBehaviour, IDisposable
    {
        private VecEnvSession _session;
        private bool _disposed;

        public static IDisposable Attach(VecEnvSession session)
        {
            var host = new GameObject("GymVecEnv") { hideFlags = HideFlags.HideInHierarchy };
            if (Application.isPlaying) DontDestroyOnLoad(host);
            var driver = host.AddComponent<FixedUpdateDriver>();
            driver._session = session;
            return driver;
        }

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            _session = null;
            Destroy(gameObject);
        }

        private void Start()
        {
            _session?.Start();
            StartCoroutine(ReportCompletedPhysicsSteps());
        }

        private void FixedUpdate()
        {
            _session?.Tick();
        }

        private IEnumerator ReportCompletedPhysicsSteps()
        {
            var afterPhysics = new WaitForFixedUpdate();
            while (true)
            {
                yield return afterPhysics;
                _session?.OnPhysicsStepCompleted();
            }
        }

        private void OnDestroy()
        {
            if (_disposed) return;

            _disposed = true;
            _session = null;
            GymVecEnv.Stop();
        }
    }
}
