using UnityEngine;

[RequireComponent(typeof(BoxCollider), typeof(SpriteRenderer))]
public sealed class ToothDecay : MonoBehaviour
{
    [SerializeField, Range(1, 10), InspectorName("เลขรูปฟัน")]
    private int spriteNumber = 1;

    [SerializeField] private ToothSpriteCatalog spriteCatalog;

    [SerializeField, InspectorName("ต้องรักษา (ฟันผุ)")]
    private bool needsTreatment;

    [SerializeField, InspectorName("ฟันกดค้าง 2 จังหวะ")]
    private bool sustain;

    [SerializeField, InspectorName("ฟันถอน (กด 1 + 3 ครั้ง)")]
    private bool extraction;

    public bool NeedsTreatment => !IsRemoved && !treated && (needsTreatment || IsFocused) && isActiveAndEnabled;
    public bool IsSustain => sustain;
    public bool IsExtraction => extraction;
    public bool IsFocused => sustain || extraction;
    public bool IsRemoved { get; private set; }
    public Vector3 Center => transform.TransformPoint(GetComponent<BoxCollider>().center);
    public Sprite ToothSprite => GetComponent<SpriteRenderer>().sprite;

    public Bounds LocalHitBounds
    {
        get
        {
            BoxCollider box = GetComponent<BoxCollider>();
            return new Bounds(box.center, box.size);
        }
    }
    public Bounds HitBounds => GetComponent<BoxCollider>().bounds;
    public Vector3 RestCenter => transform.parent.TransformPoint(restPosition + restRotation * toothPivot);

    private bool treated;
    private SpriteRenderer toothRenderer;
    private SpriteRenderer glint;
    private Vector3 restPosition;
    private Quaternion restRotation;
    private bool restoreRenderer;
    private bool restoreCollider;
    private Vector3 outward;
    private Vector3 warningOffset;
    private Vector3 pressOffset;
    private Vector3 missOffset;
    private Vector3 rockOffset;
    private Vector3 toothPivot;
    private Color restColor;
    private int restSortingOrder;

    public void ApplyConfiguredSprite()
    {
        if (IsRemoved)
            return;

        ToothSpriteCatalog.Condition condition = ToothSpriteCatalog.Condition.Normal;
        if (!treated)
        {
            if (extraction)
                condition = ToothSpriteCatalog.Condition.Extraction;
            else if (sustain)
                condition = ToothSpriteCatalog.Condition.Sustain;
            else if (needsTreatment)
                condition = ToothSpriteCatalog.Condition.Treatment;
        }

        if (spriteCatalog != null && spriteCatalog.TryGet(spriteNumber, condition, out ToothSpriteCatalog.Artwork artwork))
            ApplyArtwork(artwork);
    }

    public void SetTutorialCondition(ToothSpriteCatalog.Condition condition)
    {
        needsTreatment = condition == ToothSpriteCatalog.Condition.Treatment;
        sustain = condition == ToothSpriteCatalog.Condition.Sustain;
        extraction = condition == ToothSpriteCatalog.Condition.Extraction;
    }

    public void MarkTreated()
    {
        ClearWarning();
        treated = true;
        ApplyConfiguredSprite();
    }

    private void ApplyArtwork(ToothSpriteCatalog.Artwork artwork)
    {
        SpriteRenderer renderer = GetComponent<SpriteRenderer>();
        BoxCollider box = GetComponent<BoxCollider>();
        Vector3 center = new Vector3(
            renderer.flipX ? -artwork.Center.x : artwork.Center.x,
            renderer.flipY ? -artwork.Center.y : artwork.Center.y, box.center.z);
        Vector3 size = new Vector3(artwork.Size.x, artwork.Size.y, box.size.z);
        if (renderer.sprite == artwork.Sprite && box.center == center && box.size == size)
            return;

        // Keep the visible outline centered at the same place on the wheel.
        Vector3 oldScale = transform.localScale;
        Vector3 oldPivot = Vector3.Scale(box.center, oldScale);
        Vector3 newScale = new Vector3(oldScale.x * box.size.x / size.x,
            oldScale.y * box.size.y / size.y, oldScale.z);
        Vector3 newPivot = Vector3.Scale(center, newScale);
        renderer.sprite = artwork.Sprite;
        box.center = center;
        box.size = size;
        transform.localScale = newScale;

        if (toothRenderer == null)
        {
            transform.localPosition += transform.localRotation * (oldPivot - newPivot);
            return;
        }

        restPosition += restRotation * (oldPivot - newPivot);
        toothPivot = newPivot;
        rockOffset = restRotation * newPivot - transform.localRotation * newPivot;
        if (glint != null)
            glint.transform.localPosition = center + new Vector3(0.15f, 0.12f, 0f);
        ApplyOffsets();
    }

    public void Prepare(Sprite glintSprite)
    {
        if (toothRenderer != null)
            return;

        toothRenderer = GetComponent<SpriteRenderer>();
        restPosition = transform.localPosition;
        restRotation = transform.localRotation;
        restColor = toothRenderer.color;
        restSortingOrder = toothRenderer.sortingOrder;
        Vector3 center = GetComponent<BoxCollider>().center;
        toothPivot = Vector3.Scale(center, transform.localScale);
        outward = transform.parent.InverseTransformPoint(Center).normalized;

        var shine = new GameObject("Tooth Glint");
        shine.transform.SetParent(transform, false);
        shine.transform.localPosition = center + new Vector3(0.15f, 0.12f, 0f);
        glint = shine.AddComponent<SpriteRenderer>();
        glint.sprite = glintSprite;
        glint.sortingLayerID = toothRenderer.sortingLayerID;
        glint.sortingOrder = toothRenderer.sortingOrder + 1;
        glint.enabled = false;
    }

    public void ShowWarning(float progress)
    {
        float bounce = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
        warningOffset = outward * (0.22f * bounce);
        ApplyOffsets();
        toothRenderer.color = Color.Lerp(restColor, new Color(1f, 0.87f, 0.52f), Mathf.Lerp(0.35f, 0.8f, bounce));
        glint.color = new Color(1f, 0.95f, 0.72f, Mathf.Lerp(0.25f, 1f, bounce));
        glint.transform.localScale = Vector3.one;
        glint.transform.localRotation = Quaternion.identity;
        glint.enabled = true;
    }

    public void ShowActive()
    {
        warningOffset = Vector3.zero;
        ApplyOffsets();
        toothRenderer.color = Color.Lerp(restColor, new Color(0.65f, 1f, 0.82f), 0.75f);
        glint.color = new Color(0.87f, 1f, 0.93f, 1f);
        glint.transform.localScale = Vector3.one;
        glint.transform.localRotation = Quaternion.identity;
        glint.enabled = true;
    }

    public void ShowSustain(float beats, bool holding)
    {
        float pulse = 0.5f + 0.5f * Mathf.Cos(beats * Mathf.PI * 2f);
        warningOffset = outward * (0.06f + 0.07f * pulse);
        ApplyOffsets();
        Color violet = holding ? new Color(0.73f, 0.91f, 1f) : new Color(0.84f, 0.64f, 1f);
        toothRenderer.color = Color.Lerp(restColor, violet, 0.75f);
        glint.color = new Color(violet.r, violet.g, violet.b, 0.55f + 0.45f * pulse);
        glint.transform.localScale = Vector3.one * (1.35f + 0.4f * pulse);
        glint.transform.localRotation = Quaternion.Euler(0f, 0f, beats * 120f);
        glint.enabled = true;
    }

    public void ShowExtraction(float liftAge, float hitAge, bool loosened, int taps, float liftDirection)
    {
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(liftAge / 0.26f));
        float tapEase = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(hitAge / 0.12f));
        float previousHeight = Mathf.Max(0, taps - 1) * 0.23f;
        float height = 0.21f * lift + Mathf.Lerp(previousHeight, taps * 0.23f, tapEase);
        float angle = Mathf.Lerp(ExtractionTilt(taps - 1), ExtractionTilt(taps), tapEase);
        Vector3 worldOffset = Vector3.up * (liftDirection * height);
        warningOffset = loosened ? transform.parent.InverseTransformVector(worldOffset) : Vector3.zero;
        toothRenderer.sortingOrder = loosened ? Mathf.Max(5, restSortingOrder) : restSortingOrder;
        glint.sortingOrder = toothRenderer.sortingOrder + 1;
        transform.localRotation = restRotation * Quaternion.Euler(0f, 0f, angle);
        rockOffset = restRotation * toothPivot - transform.localRotation * toothPivot;
        ApplyOffsets();
        Color amber = new Color(1f, 0.51f + 0.08f * taps, 0.33f);
        toothRenderer.color = Color.Lerp(restColor, amber, loosened ? 0.8f : 0.55f);
        glint.color = new Color(1f, 0.69f, 0.35f, loosened ? 1f : 0.55f);
        glint.transform.localScale = Vector3.one * (1.12f + 0.14f * taps);
        glint.transform.localRotation = Quaternion.identity;
        glint.enabled = true;
    }

    private static float ExtractionTilt(int tap)
    {
        if (tap <= 0)
            return 0f;

        return tap % 2 == 1 ? 16f : -16f;
    }

    public void RemoveTooth()
    {
        BoxCollider collider = GetComponent<BoxCollider>();
        restoreRenderer = toothRenderer.enabled;
        restoreCollider = collider.enabled;
        IsRemoved = true;
        toothRenderer.enabled = false;
        collider.enabled = false;
        ClearWarning();
    }

    public void RestoreTooth()
    {
        if (IsRemoved)
        {
            IsRemoved = false;
            toothRenderer.enabled = restoreRenderer;
            GetComponent<BoxCollider>().enabled = restoreCollider;
        }

        treated = false;
        ApplyConfiguredSprite();
    }

    public void ClearWarning()
    {
        if (toothRenderer == null)
            return;

        warningOffset = Vector3.zero;
        transform.localRotation = restRotation;
        rockOffset = Vector3.zero;
        ApplyOffsets();
        toothRenderer.color = restColor;
        toothRenderer.sortingOrder = restSortingOrder;
        if (glint != null)
        {
            glint.sortingOrder = restSortingOrder + 1;
            glint.enabled = false;
        }
    }

    public void ShowPressFeedback(Vector3 worldOffset)
    {
        if (toothRenderer == null)
            return;

        pressOffset = transform.parent.InverseTransformVector(worldOffset);
        ApplyOffsets();
    }

    public void ClearPressFeedback()
    {
        if (toothRenderer == null)
            return;

        pressOffset = Vector3.zero;
        ApplyOffsets();
    }

    public void ShowMissFeedback(float worldShake)
    {
        if (toothRenderer == null)
            return;

        missOffset = transform.parent.InverseTransformVector(Vector3.right * worldShake);
        ApplyOffsets();
    }

    private void ApplyOffsets()
    {
        transform.localPosition = restPosition + warningOffset + pressOffset + missOffset + rockOffset;
    }

    private void OnDisable()
    {
        ShowMissFeedback(0f);
        ClearPressFeedback();
        ClearWarning();
    }
}
