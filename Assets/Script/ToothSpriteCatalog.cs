using System;
using UnityEngine;

[CreateAssetMenu(menuName = "SAY AAAH/Tooth Sprite Catalog")]
public sealed class ToothSpriteCatalog : ScriptableObject
{
    public enum Condition { Normal, Treatment, Sustain, Extraction }

    [Serializable]
    public struct Artwork
    {
        [SerializeField] private Sprite sprite;
        [SerializeField] private Vector2 center;
        [SerializeField] private Vector2 size;

        public Sprite Sprite => sprite;
        public Vector2 Center => center;
        public Vector2 Size => size;
    }

    [Serializable]
    private struct Tooth
    {
        public Artwork Normal;
        public Artwork Treatment;
        public Artwork Sustain;
        public Artwork Extraction;
    }

    [SerializeField] private Tooth[] teeth;

    public bool TryGet(int number, Condition condition, out Artwork artwork)
    {
        artwork = default;
        if (teeth == null || number < 1 || number > teeth.Length)
            return false;

        Tooth tooth = teeth[number - 1];
        switch (condition)
        {
            case Condition.Extraction: artwork = tooth.Extraction; break;
            case Condition.Sustain: artwork = tooth.Sustain; break;
            case Condition.Treatment: artwork = tooth.Treatment; break;
            default: artwork = tooth.Normal; break;
        }

        return artwork.Sprite != null && artwork.Size.x > 0f && artwork.Size.y > 0f;
    }
}
