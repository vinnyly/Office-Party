using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(DanceTrack))]
internal sealed class DanceTrackEditor : Editor
{
    private const string PreviewAsset = "OfficeParty.DancePreviewAsset";
    private const string PreviewBar = "OfficeParty.DancePreviewBar";
    private static readonly string[] Lanes = { "Left", "Down", "Up", "Right" };
    private int bar;
    private string BarKey => "OfficeParty.DanceBar." + AssetDatabase.GetAssetPath(target);

    private void OnEnable() => bar = SessionState.GetInt(BarKey, 0);

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var track = (DanceTrack)target;
        if (!track.TryGetTempo(out double bpm))
        {
            EditorGUILayout.HelpBox("Assign a clip with a tempo in its filename, such as 125bpm.", MessageType.Info);
            return;
        }

        double beat = 60.0 / bpm;
        EditorGUILayout.LabelField("Note Travel Time", $"{beat * track.ApproachBeats:0.00} s");
        double first = track.beatOffsetMs / 1000.0 + track.firstBeat * beat;
        int subdivisions = Mathf.Max(1, track.stepsPerBeat);
        int stepsPerBar = 4 * subdivisions;
        int maxBar = int.MaxValue / stepsPerBar;
        int clipBars = Math.Max(1, (int)Math.Ceiling((track.clip.length - first) / (4 * beat)));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Note placement", EditorStyles.boldLabel);
        int selectedBar = Mathf.Clamp(EditorGUILayout.DelayedIntField("Bar", bar + 1), 1, maxBar) - 1;
        selectedBar = EditorGUILayout.IntSlider("Browse bars", selectedBar + 1, 1, Math.Max(clipBars, selectedBar + 1)) - 1;
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(selectedBar == 0))
                if (GUILayout.Button("Previous bar")) selectedBar--;
            using (new EditorGUI.DisabledScope(selectedBar >= maxBar - 1))
                if (GUILayout.Button("Next bar")) selectedBar++;
        }
        if (bar != selectedBar) SessionState.SetInt(BarKey, selectedBar);
        bar = selectedBar;
        double start = first + bar * 4 * beat;
        EditorGUILayout.LabelField($"{bpm:0.##} BPM    ·    {start:0.000} s");
        EditorGUILayout.HelpBox("Click a lane to place or move a note. Click the filled cell to remove it. Each edit applies only to this bar.", MessageType.None);
        if (start + 4 * beat > track.clip.length)
            EditorGUILayout.HelpBox("You can edit and playtest notes past the end of the audio. Those notes play in silence.", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Beat", GUILayout.Width(40));
            foreach (string lane in Lanes) GUILayout.Label(lane, EditorStyles.centeredGreyMiniLabel, GUILayout.ExpandWidth(true));
        }
        for (int i = 0; i < stepsPerBar; i++)
        {
            int step = bar * stepsPerBar + i;
            double time = start + i * beat / subdivisions;
            int placed = track.GetLaneAtStep(step);
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(time < 0))
            {
                string count = (1.0 + (double)i / subdivisions).ToString("0.##");
                GUILayout.Label(count, GUILayout.Width(40));
                for (int lane = 0; lane < Lanes.Length; lane++)
                {
                    bool filled = placed == lane;
                    if (GUILayout.Toggle(filled, filled ? "●" : "·", "Button", GUILayout.ExpandWidth(true)) == filled)
                        continue;
                    Undo.RecordObject(track, "Edit dance note");
                    track.SetLaneAtStep(step, filled ? -1 : lane);
                    EditorUtility.SetDirty(track);
                }
            }
        }

        bool inDanceScene = SceneManager.GetActiveScene().name == "Minigame 3";
        using (new EditorGUI.DisabledScope(!inDanceScene))
        {
            if (GUILayout.Button("Playtest from this bar"))
            {
                AssetDatabase.SaveAssetIfDirty(track);
                if (EditorApplication.isPlaying) Play(track, bar);
                else
                {
                    SessionState.SetString(PreviewAsset, AssetDatabase.GetAssetPath(track));
                    SessionState.SetInt(PreviewBar, bar);
                    EditorApplication.EnterPlaymode();
                }
            }
        }
        if (!inDanceScene) EditorGUILayout.HelpBox("Open Minigame 3 to playtest a bar.", MessageType.Info);
    }

    [InitializeOnLoadMethod]
    private static void WatchPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.update -= PlayPendingPreview;
                SessionState.EraseString(PreviewAsset);
            }
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetString(PreviewAsset, "").Length > 0)
                EditorApplication.update += PlayPendingPreview;
        };
    }

    private static void PlayPendingPreview()
    {
        var game = UnityEngine.Object.FindFirstObjectByType<DanceGame>();
        if (game != null && !game.didStart) return;
        EditorApplication.update -= PlayPendingPreview;
        string path = SessionState.GetString(PreviewAsset, "");
        SessionState.EraseString(PreviewAsset);
        Play(AssetDatabase.LoadAssetAtPath<DanceTrack>(path), SessionState.GetInt(PreviewBar, 0));
    }

    private static void Play(DanceTrack track, int index)
    {
        var game = UnityEngine.Object.FindFirstObjectByType<DanceGame>();
        if (track == null || game == null || !game.PreviewBar(track, index))
            Debug.LogWarning("The dance preview needs a loaded dance scene and a chart with at least one playable note.");
        else if (!Application.isBatchMode)
            EditorApplication.ExecuteMenuItem("Window/General/Game");
    }
}
