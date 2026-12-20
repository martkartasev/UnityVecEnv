using System.Collections.Generic;
using System.Globalization;
using Scripts.VecEnv.Backends.GameObjects;
using Scripts.VecEnv.Networking;
using Scripts.VecEnv.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using Environment = System.Environment;

namespace Scripts.VecEnv.Core
{
    public static class Bootstrap
    {
        public static bool LoadingDone = false;
        public static string SceneToLoad = null;
        public static TransportSettings TransportSettings { get; private set; } = TransportSettings.Default;
        private static Dictionary<string, string> _args;
        private static bool _sceneCallbacksRegistered;
        private static int _configuredAgentCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;

            LoadingDone = false;
            SceneToLoad = null;
            TransportSettings = TransportSettings.Default;
            _args = null;
            _sceneCallbacksRegistered = false;
            _configuredAgentCount = 0;
        }


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void BeforeSceneLoad()
        {
            EnsureSceneCallbacksRegistered();

            if (Application.isEditor)
            {
                LoadingDone = true;
                return;
            }

            ParseCommandLine();

            if (SceneToLoad != null && SceneManager.GetSceneByBuildIndex(0).name != SceneToLoad && !LoadingDone)
            {
                Debug.Log($"Loading scene {SceneToLoad}");
                SceneManager.LoadScene(SceneToLoad);
            }
            else
            {
                LoadingDone = true;
            }
        }

        private static void ParseCommandLine()
        {
            _args = GetCommandlineArgs();

            if (_args.TryGetValue("-channel", out var channel) && int.TryParse(channel, out var port))
            {
                TransportSettings = TransportSettings.WithPort(port);
                Debug.Log($"Channel value: {port}");
            }

            if (_args.TryGetValue("-transport", out var transport) && !string.IsNullOrWhiteSpace(transport))
            {
                TransportSettings = TransportSettings.WithName(transport.Trim());
                Debug.Log($"Transport value: {TransportSettings.Name}");
            }

            if (_args.TryGetValue("-timeout", out var timeout))
            {
                if (int.TryParse(timeout, out var timeoutValue))
                {
                    GymVecEnv.Settings.TimeoutMilliseconds = timeoutValue;
                    Debug.Log($"Timeout value: {timeoutValue}");
                }
            }

            if (_args.TryGetValue("-timescale", out var timeScale))
            {
                if (float.TryParse(timeScale, NumberStyles.Float, CultureInfo.InvariantCulture, out var timeScaleValue))
                {
                    Time.timeScale = timeScaleValue;
                    Debug.Log($"Time scale value: {timeScaleValue}");
                }
            }

            if (_args.TryGetValue("-agentcount", out var agents))
            {
                if (int.TryParse(agents, out var agentsValue))
                {
                    _configuredAgentCount = agentsValue;
                    Debug.Log($"Agents value: {agentsValue}");
                }
            }

            if (_args.TryGetValue("-decisionperiod", out var requestPeriod))
            {
                if (int.TryParse(requestPeriod, out var requestPeriodValue))
                {
                    GymVecEnv.Settings.PhysicsStepsPerGymStep = requestPeriodValue;
                    Debug.Log($"Request period value: {requestPeriodValue}");
                }
            }

            if (_args.TryGetValue("-scene", out var scene))
            {
                SceneToLoad = scene;
                Debug.Log($"Scene value: {scene}");
            }
        }

        private static void EnsureSceneCallbacksRegistered()
        {
            if (_sceneCallbacksRegistered) return;

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            _sceneCallbacksRegistered = true;
        }

        private static bool SceneContainsGymContent(Scene scene)
        {
            return scene.IsValid() &&
                   (UnityEngine.Object.FindObjectsByType<GymEnvironmentTemplate>(FindObjectsSortMode.None).Length > 0 ||
                    UnityEngine.Object.FindObjectsByType<GymAgent>(FindObjectsSortMode.None).Length > 0);
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            (GymVecEnv.Session?.Backend as GameObjectBackend)?.HandleSceneUnloaded();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            LoadingDone = SceneToLoad == null || SceneManager.GetActiveScene().name == SceneToLoad;
            if (!SceneContainsGymContent(scene))
            {
                return;
            }

            (EnsureSessionStarted().Backend as GameObjectBackend)?.HandleSceneLoaded();
        }

        internal static void RegisterAgent(GymAgent agent)
        {
            (EnsureSessionStarted().Backend as GameObjectBackend)?.RegisterAgent(agent);
        }

        private static VecEnvSession EnsureSessionStarted()
        {
            return GymVecEnv.Session ?? GymVecEnv.Start(new GameObjectBackend(_configuredAgentCount));
        }

        public static Dictionary<string, string> GetCommandlineArgs()
        {
            var argDictionary = new Dictionary<string, string>();

            var args = Environment.GetCommandLineArgs();

            for (var i = 0; i < args.Length; ++i)
            {
                var arg = args[i].ToLower();
                if (arg.StartsWith("-"))
                {
                    var value = i < args.Length - 1 ? args[i + 1] : null;
                    value = value?.StartsWith("-") ?? false ? null : value;

                    argDictionary[arg] = value;
                }
            }

            foreach (var kvp in argDictionary)
                Debug.Log($"Key = {kvp.Key}, Value = {kvp.Value}");

            return argDictionary;
        }
    }
}
