using TMPro;
using UnityEngine;

[RequireComponent(typeof(RectTransform))]
public sealed class ComboDisplay : MonoBehaviour
{
    [SerializeField] private TMP_Text comboPoint;
    [SerializeField, Min(0f)] private float swayDistance = 22f;
    [SerializeField, Min(0f)] private float tiltDegrees = 5f;
    [SerializeField, Min(0.01f)] private float swaySeconds = 0.28f;

    private RectTransform panel;
    private Quaternion restRotation;
    private Vector2 restPosition;
    private float elapsed;
    private int direction = 1;
    private bool animating;

    private void Awake()
    {
        panel = (RectTransform)transform;
        restRotation = panel.localRotation;
        restPosition = panel.anchoredPosition;
        Clear();
    }

    public void Show(int combo)
    {
        comboPoint.text = combo.ToString();
        direction = -direction;
        elapsed = 0f;
        animating = true;
    }

    public void Clear()
    {
        comboPoint.text = "0";
        direction = 1;
        animating = false;
        if (panel == null)
            return;

        panel.anchoredPosition = restPosition;
        panel.localRotation = restRotation;
    }

    private void Update()
    {
        if (!animating || AudioListener.pause)
            return;

        elapsed += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(elapsed / swaySeconds);
        float swing = progress < 1f ? direction * Mathf.Sin(progress * Mathf.PI) : 0f;
        panel.anchoredPosition = restPosition + Vector2.right * (swayDistance * swing);
        panel.localRotation = restRotation * Quaternion.Euler(0f, 0f, -tiltDegrees * swing);
        animating = progress < 1f;
    }
}
