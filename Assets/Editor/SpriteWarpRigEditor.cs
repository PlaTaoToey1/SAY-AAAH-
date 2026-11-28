using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SpriteWarpRig))]
public sealed class SpriteWarpRigEditor : Editor
{
    private bool positive = true;
    private bool editCage;
    private bool recordPoints;
    private bool useBrush;
    private float brushRadius = 0.4f;
    private float brushStrength = 0.75f;
    private Vector2 lastBrushPoint;
    private int strokeUndoGroup = -1;
    private int brushControl;

    private void OnDisable() => EndBrushStroke();

    [MenuItem("Tools/2D Warp/Add Warp Rig to Selected Sprite")]
    private static void AddRig()
    {
        var sprite = Selection.activeGameObject;
        if (!sprite.TryGetComponent<SpriteWarpRig>(out var rig))
            rig = Undo.AddComponent<SpriteWarpRig>(sprite);
        Selection.activeObject = rig.gameObject;
        EditorGUIUtility.PingObject(rig);
    }

    [MenuItem("Tools/2D Warp/Add Warp Rig to Selected Sprite", true)]
    private static bool CanAddRig() =>
        Selection.activeGameObject && !EditorUtility.IsPersistent(Selection.activeGameObject) &&
        Selection.activeGameObject.GetComponent<SpriteRenderer>();

    public override void OnInspectorGUI()
    {
        var rig = (SpriteWarpRig)target;
        serializedObject.Update();
        var weight = serializedObject.FindProperty("weight");
        EditorGUILayout.PropertyField(weight);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("linkedMask"),
            new GUIContent("Linked Sprite Mask", "Use an aligned Sprite Mask that shares this Sprite."));
        if (serializedObject.ApplyModifiedProperties())
            rig.Refresh();

        var issue = rig.GetSetupIssue();
        if (issue != null)
        {
            EditorGUILayout.HelpBox(issue, MessageType.Info);
            return;
        }

        using (new EditorGUI.DisabledScope(AnimationMode.InAnimationMode()))
        {
            EditorGUI.BeginChangeCheck();
            int columns = EditorGUILayout.DelayedIntField("Horizontal Points", rig.Columns);
            int rows = EditorGUILayout.DelayedIntField("Vertical Points", rig.Rows);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(rig, "Resize Warp Cage");
                rig.ResizeCage(columns, rows);
                SaveCage(rig);
                serializedObject.Update();
            }
        }

        EditorGUI.BeginChangeCheck();
        useBrush = GUILayout.Toolbar(useBrush ? 1 : 0, new[] { "Point Handles", "Liquify Brush" }) == 1;
        if (useBrush)
        {
            brushRadius = EditorGUILayout.Slider("Radius / Sprite Size", brushRadius, 0.05f, 1.5f);
            brushStrength = EditorGUILayout.Slider("Strength", brushStrength, 0.05f, 1f);
        }
        if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();

        if (AnimationMode.InAnimationMode())
        {
            bool legacyGrid = rig.Columns == SpriteWarpRig.CageSize && rig.Rows == SpriteWarpRig.CageSize;
            using (new EditorGUI.DisabledScope(!legacyGrid))
                recordPoints = EditorGUILayout.ToggleLeft("Record Individual Points (Legacy)", legacyGrid && recordPoints);
            var window = GetRecordingWindow();
            if (recordPoints)
                EditorGUILayout.HelpBox("Drag in Scene View while recording to key individual points.", MessageType.Info);
            else if (SpriteWarpPoseRecording.TryGetBinding(rig, window, out _))
                EditorGUILayout.HelpBox("Drag in Scene View to record the whole cage on this Sprite's Warp Pose track.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("Open an editable clip for this Sprite and turn on Record to key the Warp Pose track.", MessageType.Info);
            return;
        }

        EditorGUILayout.HelpBox("Edit the -1 and +1 cages in Scene View. Keyframe Weight to blend through the original shape at 0.", MessageType.Info);
        EditorGUI.BeginChangeCheck();
        int pose = GUILayout.Toolbar(positive ? 1 : 0, new[] { "Pose -1", "Pose +1" });
        editCage = GUILayout.Toggle(editCage, "Edit Cage in Scene View", "Button");
        if (EditorGUI.EndChangeCheck())
        {
            positive = pose == 1;
            if (editCage) PreviewPose();
            SceneView.RepaintAll();
        }

        if (GUILayout.Button("Preview Neutral"))
        {
            editCage = false;
            SetWeight(0f);
            SceneView.RepaintAll();
        }

        using (new EditorGUI.DisabledScope(!editCage))
        {
            if (GUILayout.Button("Reset Selected Pose"))
            {
                Undo.RecordObject(rig, "Reset Warp Pose");
                for (int i = 0; i < rig.PointCount; i++)
                    rig.SetOffset(i, positive, Vector2.zero);
                SaveCage(rig);
            }
        }
    }

    private void OnSceneGUI()
    {
        var rig = (SpriteWarpRig)target;
        bool previewing = AnimationMode.InAnimationMode();
        var window = GetRecordingWindow();
        bool recordingPoints = window && recordPoints && rig.Columns == SpriteWarpRig.CageSize && rig.Rows == SpriteWarpRig.CageSize;
        EditorCurveBinding binding = default;
        bool recordingPose = !recordingPoints && SpriteWarpPoseRecording.TryGetBinding(rig, window, out binding);
        bool recording = recordingPoints || recordingPose;
        bool editingPose = !previewing && editCage;
        if ((!editingPose && !recording) || rig.GetSetupIssue() != null || !rig.TryGetWorldMatrix(out var matrix))
        {
            EndBrushStroke();
            return;
        }

        if (useBrush)
        {
            DrawBrush(rig, matrix, recording, recordingPoints, window, binding);
            return;
        }

        EndBrushStroke();

        using (new Handles.DrawingScope(new Color(0.35f, 0.9f, 1f)))
        {
            int size = rig.Columns;
            for (int y = 0; y < rig.Rows; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    var point = WorldPoint(rig, matrix, i, recording);
                    if (x > 0) Handles.DrawLine(WorldPoint(rig, matrix, i - 1, recording), point);
                    if (y > 0) Handles.DrawLine(WorldPoint(rig, matrix, i - size, recording), point);

                    EditorGUI.BeginChangeCheck();
                    float handleSize = HandleUtility.GetHandleSize(point) * 0.045f;
                    var moved = Handles.Slider2D(point, matrix.MultiplyVector(Vector3.forward).normalized,
                        matrix.MultiplyVector(Vector3.right).normalized,
                        matrix.MultiplyVector(Vector3.up).normalized, handleSize, Handles.DotHandleCap, Vector2.zero);
                    if (!EditorGUI.EndChangeCheck()) continue;

                    var offset = (Vector2)matrix.inverse.MultiplyPoint3x4(moved) - rig.GetRestPoint(i);
                    if (recordingPoints)
                    {
                        RecordPoint(serializedObject, i, offset);
                    }
                    else if (recordingPose)
                    {
                        SpriteWarpPoseRecording.Record(rig, window, binding, i, offset);
                    }
                    else
                    {
                        Undo.RecordObject(rig, "Move Warp Point");
                        rig.SetOffset(i, positive, offset);
                        SaveCage(rig);
                    }
                }
            }
        }
    }

    private void DrawBrush(SpriteWarpRig rig, Matrix4x4 matrix, bool recording, bool recordingPoints,
        AnimationWindow window, EditorCurveBinding binding)
    {
        var input = Event.current;
        int control = GUIUtility.GetControlID("SpriteWarpLiquify".GetHashCode(), FocusType.Passive);
        var localSize = rig.GetRestPoint(rig.PointCount - 1) - rig.GetRestPoint(0);
        float radius = Mathf.Max(localSize.x, localSize.y) * brushRadius;
        var plane = new Plane(matrix.MultiplyPoint3x4(Vector3.zero),
            matrix.MultiplyPoint3x4(Vector3.right), matrix.MultiplyPoint3x4(Vector3.up));
        var ray = HandleUtility.GUIPointToWorldRay(input.mousePosition);

        if (GUIUtility.hotControl == control && (input.rawType == EventType.MouseUp || input.alt))
        {
            GUIUtility.hotControl = 0;
            EndBrushStroke();
            if (!input.alt) input.Use();
            return;
        }
        if (input.alt || !plane.Raycast(ray, out float distance)) return;

        var center = (Vector2)matrix.inverse.MultiplyPoint3x4(ray.GetPoint(distance));
        var offsets = new Vector2[rig.PointCount];
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < offsets.Length; i++)
        {
            offsets[i] = recording ? rig.GetAnimatedOffset(i) : rig.GetOffset(i, positive);
            var point = rig.GetRestPoint(i) + offsets[i];
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        bool overCage = center.x >= min.x - radius && center.x <= max.x + radius &&
            center.y >= min.y - radius && center.y <= max.y + radius;

        if (input.type == EventType.Layout && overCage)
            HandleUtility.AddDefaultControl(control);

        if (input.type == EventType.Repaint && (overCage || GUIUtility.hotControl == control))
        {
            using (new Handles.DrawingScope(new Color(0.35f, 0.9f, 1f), matrix))
            {
                Handles.DrawWireDisc(center, Vector3.forward, radius);
                int size = rig.Columns;
                for (int i = 0; i < offsets.Length; i++)
                {
                    var point = rig.GetRestPoint(i) + offsets[i];
                    if (i % size != 0) Handles.DrawLine(rig.GetRestPoint(i - 1) + offsets[i - 1], point);
                    if (i >= size) Handles.DrawLine(rig.GetRestPoint(i - size) + offsets[i - size], point);
                }
            }
        }

        if (input.type == EventType.MouseMove)
            SceneView.RepaintAll();

        if (input.type == EventType.MouseDown && input.button == 0 && HandleUtility.nearestControl == control)
        {
            GUIUtility.hotControl = control;
            brushControl = control;
            lastBrushPoint = center;
            Undo.IncrementCurrentGroup();
            strokeUndoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Liquify Warp Cage");
            input.Use();
        }
        else if (input.type == EventType.MouseDrag && GUIUtility.hotControl == control)
        {
            var changes = GetBrushOffsets(rig, offsets, lastBrushPoint, center, radius, brushStrength);
            lastBrushPoint = center;
            if (changes != null)
            {
                if (recordingPoints)
                {
                    serializedObject.Update();
                    for (int i = 0; i < changes.Length; i++)
                    {
                        if (changes[i].HasValue)
                            SetKeyedPoint(serializedObject, rig, i, changes[i].Value);
                    }
                    serializedObject.ApplyModifiedProperties();
                    Undo.FlushUndoRecordObjects();
                    rig.Refresh();
                }
                else if (recording)
                {
                    SpriteWarpPoseRecording.Record(rig, window, binding, changes);
                }
                else
                {
                    Undo.RecordObject(rig, "Liquify Warp Cage");
                    for (int i = 0; i < changes.Length; i++)
                    {
                        if (changes[i].HasValue) rig.SetOffset(i, positive, changes[i].Value);
                    }
                    SaveCage(rig);
                }
            }
            input.Use();
        }
    }

    internal static Vector2?[] GetBrushOffsets(SpriteWarpRig rig, Vector2[] offsets, Vector2 from,
        Vector2 to, float radius, float strength)
    {
        var delta = to - from;
        if (delta.sqrMagnitude < 0.00000001f) return null;

        Vector2?[] changes = null;
        for (int i = 0; i < offsets.Length; i++)
        {
            var point = rig.GetRestPoint(i) + offsets[i];
            float along = Mathf.Clamp01(Vector2.Dot(point - from, delta) / delta.sqrMagnitude);
            float distance = Vector2.Distance(point, from + delta * along);
            if (distance >= radius) continue;

            float influence = Mathf.SmoothStep(0f, 1f, 1f - distance / radius);
            changes ??= new Vector2?[offsets.Length];
            changes[i] = offsets[i] + delta * (influence * strength);
        }
        return changes;
    }

    private void EndBrushStroke()
    {
        if (strokeUndoGroup < 0) return;
        if (Event.current != null && GUIUtility.hotControl == brushControl)
            GUIUtility.hotControl = 0;
        brushControl = 0;
        Undo.CollapseUndoOperations(strokeUndoGroup);
        strokeUndoGroup = -1;
    }

    private Vector3 WorldPoint(SpriteWarpRig rig, Matrix4x4 matrix, int index, bool recording)
    {
        var offset = recording ? rig.GetAnimatedOffset(index) : rig.GetOffset(index, positive);
        return matrix.MultiplyPoint3x4(rig.GetRestPoint(index) + offset);
    }

    internal static void RecordPoint(SerializedObject properties, int index, Vector2 offset)
    {
        var rig = (SpriteWarpRig)properties.targetObject;
        properties.Update();
        SetKeyedPoint(properties, rig, index, offset);
        properties.ApplyModifiedProperties();
        Undo.FlushUndoRecordObjects();
        rig.Refresh();
    }

    private static void SetKeyedPoint(SerializedObject properties, SpriteWarpRig rig, int index, Vector2 offset)
    {
        properties.FindProperty($"keyedCage.point{index:00}").vector2Value = offset - rig.GetPoseContribution(index);
    }

    private static AnimationWindow GetRecordingWindow()
    {
        if (!AnimationMode.InAnimationMode()) return null;
        foreach (var window in Resources.FindObjectsOfTypeAll<AnimationWindow>())
        {
            if (window.recording) return window;
        }
        return null;
    }

    private void PreviewPose() => SetWeight(positive ? 1f : -1f);

    private void SetWeight(float value)
    {
        serializedObject.Update();
        serializedObject.FindProperty("weight").floatValue = value;
        serializedObject.ApplyModifiedProperties();
        Undo.FlushUndoRecordObjects();
        ((SpriteWarpRig)target).Refresh();
    }

    private static void SaveCage(SpriteWarpRig rig)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        rig.Refresh();
        SceneView.RepaintAll();
    }
}
