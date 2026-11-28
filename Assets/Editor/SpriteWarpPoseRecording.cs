using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal static class SpriteWarpPoseRecording
{
    internal const string Property = "warpPose";

    internal static bool TryGetBinding(SpriteWarpRig rig, AnimationWindow window, out EditorCurveBinding binding)
    {
        binding = default;
        if (!window || !window.animationClip) return false;

        var clip = window.animationClip;
        var clipPath = AssetDatabase.GetAssetPath(clip);
        if (!AssetDatabase.IsOpenForEdit(clip) || AssetImporter.GetAtPath(clipPath) is ModelImporter)
            return false;

        for (var root = rig.transform; root; root = root.parent)
        {
            if (!(root.GetComponent<Animator>() || root.GetComponent<Animation>()) ||
                !AnimationUtility.GetAnimationClips(root.gameObject).Contains(clip))
                continue;

            binding = EditorCurveBinding.FloatCurve(
                AnimationUtility.CalculateTransformPath(rig.transform, root), typeof(SpriteWarpRig), Property);
            return true;
        }
        return false;
    }

    internal static void Record(SpriteWarpRig rig, AnimationWindow window, EditorCurveBinding binding,
        int pointIndex, Vector2 newOffset)
    {
        var offsets = new Vector2?[rig.PointCount];
        offsets[pointIndex] = newOffset;
        Record(rig, window, binding, offsets);
    }

    internal static void Record(SpriteWarpRig rig, AnimationWindow window, EditorCurveBinding binding,
        Vector2?[] offsets)
    {
        var clip = window.animationClip;
        float frameDuration = 1f / clip.frameRate;
        float time = Mathf.Max(0, window.frame) * frameDuration;
        var curve = AnimationUtility.GetEditorCurve(clip, binding);
        var keys = curve?.keys ?? System.Array.Empty<Keyframe>();
        int bankIndex = keys.Length == 0 ? -1 : Mathf.FloorToInt(keys[0].value / SpriteWarpRig.PoseBankSize) - 1;
        bool newBank = bankIndex < 0 || bankIndex >= rig.PoseBanks.Count;
        int existing = System.Array.FindIndex(keys, key => Mathf.Abs(key.time - time) < frameDuration * 0.25f);
        if (existing < 0 && keys.Length + 2 > SpriteWarpRig.PoseBankSize) return;

        float value = curve?.Evaluate(time) ?? 0f;
        var pose = CapturePose(rig, value);
        for (int i = 0; i < offsets.Length; i++)
        {
            if (offsets[i].HasValue)
                pose.points[i] = offsets[i].Value - rig.GetBaseAnimatedOffset(i);
        }

        var frames = new SortedList<float, SpriteWarpRig.CagePose>();
        foreach (var key in keys)
            frames.Add(key.time, CapturePose(rig, key.value));

        if (frames.Count == 0 && time > 0f)
            frames.Add(0f, new SpriteWarpRig.CagePose(rig.Columns, rig.Rows));
        frames[existing < 0 ? time : keys[existing].time] = pose;

        Undo.RecordObjects(new Object[] { rig, clip }, "Record Warp Pose");
        if (newBank)
        {
            bankIndex = rig.PoseBanks.Count;
            rig.PoseBanks.Add(new SpriteWarpRig.PoseBank());
        }
        var bank = rig.PoseBanks[bankIndex];
        bank.poses = new List<SpriteWarpRig.CagePose>(frames.Values);
        float start = (bankIndex + 1) * SpriteWarpRig.PoseBankSize;
        var updated = new AnimationCurve();
        for (int i = 0; i < frames.Count; i++)
            updated.AddKey(frames.Keys[i], start + i);
        for (int i = 0; i < updated.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(updated, i, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(updated, i, AnimationUtility.TangentMode.Linear);
        }
        AnimationUtility.SetEditorCurve(clip, binding, updated);
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        EditorUtility.SetDirty(rig);

        // Register the pre-preview value so ending Animation Preview restores it.
        var properties = new SerializedObject(rig);
        var property = properties.FindProperty(Property);
        AnimationMode.AddPropertyModification(binding, new PropertyModification
        {
            target = rig,
            propertyPath = Property,
            value = property.floatValue.ToString(CultureInfo.InvariantCulture)
        }, true);
        property.floatValue = updated.Evaluate(time);
        properties.ApplyModifiedPropertiesWithoutUndo();
        rig.Refresh();
        SceneView.RepaintAll();
    }

    private static SpriteWarpRig.CagePose CapturePose(SpriteWarpRig rig, float value)
    {
        var pose = new SpriteWarpRig.CagePose(rig.Columns, rig.Rows);
        for (int i = 0; i < pose.points.Length; i++)
            pose.points[i] = rig.EvaluatePose(value, i);
        return pose;
    }
}
