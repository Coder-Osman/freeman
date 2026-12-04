using UnityEditor;

namespace Freeman.Editor
{
    [CustomEditor(typeof(RhythmGame))]
    public sealed class RhythmHitFeedbackInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var feedback = ((RhythmGame)target).HitFeedback;
            if (!EditorApplication.isPlaying || feedback == null) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Hit feedback diagnostics",EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Haptic events / merged requests",$"{feedback.HapticEvents} / {feedback.HapticRequests}");
            EditorGUILayout.LabelField("Requests: left / right",$"{feedback.LeftRequests} / {feedback.RightRequests}");
            EditorGUILayout.LabelField("Runtime accepted / rejected",$"{feedback.HapticAccepted} / {feedback.HapticRejected}");
            EditorGUILayout.LabelField("Active bursts / particles",$"{feedback.ActiveBursts} / {feedback.ActiveParticles}");
            EditorGUILayout.LabelField("Peak bursts / particles",$"{feedback.PeakBursts} / {feedback.PeakParticles}");
            EditorGUILayout.HelpBox("Runtime acceptance is not a physical vibration test. PC simulation does not validate headset/controller feel.",MessageType.Info);
            Repaint();
        }
    }
}
