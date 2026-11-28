using UnityEngine;
using UnityEngine.UI;

public sealed class ExtractionCueArt : MonoBehaviour
{
    private const float LeadBeats = 2f;

    [SerializeField] private Image effectFrame;
    [SerializeField] private Image clickPoint;
    [SerializeField] private Image check;

    [SerializeField, Min(0f)] private float spinTurns = 1.25f;
    [SerializeField, Min(1f)] private float checkStartScale = 1.80f;
    [SerializeField, Range(0.1f, LeadBeats)] private float checkShrinkBeats = 0.65f;
    [SerializeField] private AudioClip chargeSound;
    [SerializeField, Range(0f, 1f)] private float chargeVolume = 0.75f;

    private sealed class Artwork
    {
        public Image Image;
        public Vector3 Position;
        public Vector3 Scale;
        public Quaternion Rotation;
        public Color Color;
    }

    private sealed class Marker
    {
        public Artwork Point;
        public Artwork Check;
        public Vector3 Spawn;
        public bool Spawned;
        public bool ChargePlayed;
    }

    private RectTransform viewport;
    private Marker[] markers;

    public ExtractionCueArt FindOrConfigureFor(RectTransform window)
    {
        if (!window.TryGetComponent(out ExtractionCueArt art))
            art = window.gameObject.AddComponent<ExtractionCueArt>();

        if (art.effectFrame != null && art.clickPoint != null && art.check != null)
            return art;

        foreach (Image image in window.GetComponentsInChildren<Image>(true))
        {
            string name = image.name.Replace(" ", "");
            if (name == "Effect")
                art.effectFrame = image;
            else if (name == "ClickPoint")
                art.clickPoint = image;
            else if (name == "Check")
                art.check = image;
        }
        art.spinTurns = spinTurns;
        art.checkStartScale = checkStartScale;
        art.checkShrinkBeats = checkShrinkBeats;
        art.chargeSound = chargeSound;
        art.chargeVolume = chargeVolume;
        return art.effectFrame != null && art.clickPoint != null && art.check != null ? art : null;
    }

    public void Draw(double beat, double firstHit, double spacing, int count, double hitTolerance,
        AudioSource effectsAudio)
    {
        if (markers == null)
            Build(count);

        for (int i = 0; i < markers.Length; i++)
        {
            Marker marker = markers[i];
            double hit = firstHit + i * spacing;
            double age = beat - (hit - LeadBeats);
            bool visible = age >= 0.0 && beat <= hit + hitTolerance;

            if (!visible)
            {
                SetVisible(marker, false);
                continue;
            }

            if (!marker.Spawned)
            {
                Vector2 random = Random.insideUnitCircle * (0.26f * Mathf.Min(viewport.rect.width, viewport.rect.height));
                marker.Spawn = new Vector3(viewport.rect.center.x + random.x, viewport.rect.center.y + random.y, 0f);
                marker.Spawned = true;
            }

            float phase = Mathf.Clamp01((float)(age / LeadBeats));
            float slide = Mathf.SmoothStep(0f, 1f, phase);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phase * 7f));
            Vector3 pointPosition = Vector3.LerpUnclamped(marker.Spawn, marker.Point.Position, slide);
            Quaternion spin = Quaternion.Euler(0f, 0f, -360f * spinTurns * (1f - slide));

            Pose(marker.Point, pointPosition, marker.Point.Rotation * spin, marker.Point.Scale, fade);
            Vector3 checkOffset = marker.Check.Position - marker.Point.Position;
            float remaining = (float)(hit - beat);
            if (!marker.ChargePlayed && remaining <= checkShrinkBeats && remaining >= 0f)
            {
                marker.ChargePlayed = true;
                if (effectsAudio != null && chargeSound != null)
                    effectsAudio.PlayOneShot(chargeSound, chargeVolume);
            }
            float checkPhase = Mathf.Clamp01(1f - remaining / checkShrinkBeats);
            float checkSize = Mathf.Lerp(checkStartScale, 1f, checkPhase * checkPhase);
            Vector3 checkScale = marker.Check.Scale * checkSize;
            Pose(marker.Check, pointPosition + checkOffset * slide, marker.Check.Rotation, checkScale, fade);
            SetVisible(marker, true);
        }
    }

    public void ResetCues()
    {
        if (markers == null)
            return;

        foreach (Marker marker in markers)
        {
            SetVisible(marker, false);
            marker.Spawned = false;
            marker.ChargePlayed = false;
        }
    }

    public void Hide()
    {
        if (markers == null)
            return;

        foreach (Marker marker in markers)
            SetVisible(marker, false);
    }

    private void Build(int count)
    {
        Image maskImage = Instantiate(effectFrame, effectFrame.rectTransform.parent, false);
        maskImage.name = "Extraction Effect Mask";
        maskImage.raycastTarget = false;
        maskImage.enabled = true;
        viewport = maskImage.rectTransform;
        viewport.SetAsLastSibling();
        Mask mask = maskImage.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = false;

        markers = new Marker[count];
        for (int i = 0; i < count; i++)
        {
            markers[i] = new Marker
            {
                Check = CopyArt(check, $"Check {i + 1}"),
                Point = CopyArt(clickPoint, $"Click Point {i + 1}")
            };
        }

        clickPoint.enabled = false;
        check.enabled = false;
    }

    private Artwork CopyArt(Image template, string objectName)
    {
        Image copy = Instantiate(template, viewport, false);
        copy.name = objectName;
        copy.raycastTarget = false;
        copy.maskable = true;
        copy.enabled = false;
        RectTransform source = template.rectTransform;
        RectTransform rect = copy.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = source.rect.size;

        Vector3 frameScale = viewport.localScale;
        Vector3 sourceScale = source.localScale;
        return new Artwork
        {
            Image = copy,
            Position = viewport.InverseTransformPoint(source.position),
            Rotation = Quaternion.Inverse(viewport.localRotation) * source.localRotation,
            Scale = new Vector3(sourceScale.x / frameScale.x, sourceScale.y / frameScale.y,
                sourceScale.z / frameScale.z),
            Color = template.color
        };
    }

    private static void Pose(Artwork art, Vector3 position, Quaternion rotation, Vector3 scale, float opacity)
    {
        RectTransform rect = art.Image.rectTransform;
        rect.localPosition = position;
        rect.localRotation = rotation;
        rect.localScale = scale;
        Color color = art.Color;
        color.a *= opacity;
        art.Image.color = color;
    }

    private static void SetVisible(Marker marker, bool visible)
    {
        marker.Point.Image.enabled = visible;
        marker.Check.Image.enabled = visible;
    }
}
