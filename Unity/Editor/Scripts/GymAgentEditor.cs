using Scripts.VecEnv.Core;
using Scripts.VecEnv.Observation;
using UnityEditor;
using UnityEngine;

namespace Editor.Scripts
{
    [CustomEditor(typeof(GymAgent), true)]
    public class GymAgentEditor : UnityEditor.Editor
    {
        private bool _showStats = true;
        private const float RowH = 18f;
        private const float MaxPreviewWidth = 180f;
        private double _next;

        private void OnEnable()
        {
            EditorApplication.update += EditorTick;
        }

        private void OnDisable()
        {
            EditorApplication.update -= EditorTick;
        }

        private void EditorTick()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 0.1;
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawDefaultInspector();

            EditorGUILayout.Space(10);
            DrawDebugData();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDebugData()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _showStats = EditorGUILayout.Foldout(_showStats, "Debug Data", true);
                if (!_showStats) return;

                var agent = (GymAgent)target;
                DrawRow("Gym Index", agent.AgentIndex.ToString());

                EditorGUILayout.Space(4);
                DrawRow("Current Step", agent.GetCurrentStep().ToString());

                EditorGUILayout.Space(4);
                DrawHeaderRow("Rewards", "");
                DrawRow("Previous", agent.LastEpisodeReward.ToString("0.####"));
                DrawRow("Episode", agent.GetEpisodeReward().ToString("0.####"));
                DrawRow("Current", agent.LatestStepReward.ToString("0.####"));

                var latestObservation = agent.LatestContinuousObservation;
                DrawValues("Observations", agent.continuousObservations, latestObservation);

                var latestAction = agent.LatestAction.Continuous ?? System.Array.Empty<float>();
                DrawValues("Actions", agent.continuousActions, latestAction);

                DrawVisualObservationPreviews(agent);
            }
        }

        private void DrawValues(string title, int declaredCount, System.ReadOnlySpan<float> values)
        {
            var rowCount = Mathf.Max(declaredCount, values.Length);
            if (rowCount == 0) return;

            EditorGUILayout.Space(8);
            DrawHeaderRow(title, "");
            DrawHeaderRow("Index", "Continuous");
            for (var index = 0; index < rowCount; index++)
            {
                var value = index < values.Length ? values[index] : 0f;
                DrawRow(index.ToString(), value.ToString("0.####"));
            }
        }

        private void DrawVisualObservationPreviews(GymAgent agent)
        {
            var hasAnySource = false;
            foreach (var source in agent.VisualObservationSources)
            {
                if (source == null) continue;

                if (!hasAnySource)
                {
                    EditorGUILayout.Space(8);
                    DrawHeaderRow("Visual Observations", "");
                    hasAnySource = true;
                }

                DrawVisualObservationPreview(source);
            }
        }

        private void DrawVisualObservationPreview(AgentVisualObservationSource source)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(source.DebugDisplayName, EditorStyles.boldLabel);

                if (!string.IsNullOrWhiteSpace(source.DebugPreviewDetails))
                {
                    EditorGUILayout.LabelField(source.DebugPreviewDetails, EditorStyles.miniLabel);
                }

                var previewTexture = source.DebugPreviewTexture;
                if (previewTexture == null)
                {
                    EditorGUILayout.LabelField("No preview available yet.", EditorStyles.miniLabel);
                    return;
                }

                var width = Mathf.Max(1, previewTexture.width);
                var height = Mathf.Max(1, previewTexture.height);
                var previewWidth = Mathf.Min(MaxPreviewWidth, EditorGUIUtility.currentViewWidth - 64f);
                var previewHeight = previewWidth * (height / (float)width);
                var rect = GUILayoutUtility.GetRect(previewWidth, previewHeight, GUILayout.ExpandWidth(false));
                EditorGUI.DrawPreviewTexture(rect, previewTexture, null, ScaleMode.ScaleToFit);
            }
        }

        private void DrawHeaderRow(string a, string b, float indexColWidth = 80f, float valueColWidth = 180f)
        {
            var r = EditorGUILayout.GetControlRect(false, RowH);
            var left = new Rect(r.x, r.y, indexColWidth, r.height);
            var right = new Rect(r.x + indexColWidth, r.y, valueColWidth, r.height);

            EditorGUI.LabelField(left, a, EditorStyles.boldLabel);
            EditorGUI.LabelField(right, b, EditorStyles.boldLabel);

            var line = new Rect(r.x, r.yMax + 2, r.width, 1);
            EditorGUI.DrawRect(line, new Color(0, 0, 0, 0.2f));
            EditorGUILayout.Space(4);
        }

        private void DrawRow(string index, string value, float indexColWidth = 80f, float valueColWidth = 180f)
        {
            var r = EditorGUILayout.GetControlRect(false, RowH);
            var left = new Rect(r.x, r.y, indexColWidth, r.height);
            var right = new Rect(r.x + indexColWidth, r.y, valueColWidth, r.height);

            EditorGUI.LabelField(left, index);
            EditorGUI.SelectableLabel(right, value);
        }
    }
}
