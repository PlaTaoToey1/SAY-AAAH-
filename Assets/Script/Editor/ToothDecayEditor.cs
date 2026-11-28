using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ToothDecay)), CanEditMultipleObjects]
public sealed class ToothDecayEditor : Editor
{
    public override void OnInspectorGUI()
    {
        if (!DrawDefaultInspector())
            return;

        foreach (Object selection in targets)
        {
            var tooth = (ToothDecay)selection;
            SpriteRenderer renderer = tooth.GetComponent<SpriteRenderer>();
            BoxCollider box = tooth.GetComponent<BoxCollider>();
            var artworkObjects = new Object[] { tooth.transform, renderer, box };
            if (!Application.isPlaying)
                Undo.RecordObjects(artworkObjects, "Change tooth artwork");

            tooth.ApplyConfiguredSprite();

            if (!Application.isPlaying)
            {
                foreach (Object changed in artworkObjects)
                    PrefabUtility.RecordPrefabInstancePropertyModifications(changed);
            }
        }
    }
}
