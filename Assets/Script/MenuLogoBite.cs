using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MenuLogoBite : MonoBehaviour
{
    [SerializeField] private RectTransform logoUp;
    [SerializeField] private RectTransform logoDown;
    [SerializeField] private TMP_Text[] titleText;
    [SerializeField] private GameObject startPrompt;
    [SerializeField] private Button settingsButton;
    [SerializeField, Min(0.05f)] private float biteSeconds = 0.32f;
    [SerializeField, Min(0.05f)] private float scatterSeconds = 0.28f;
    [SerializeField, Min(0.05f)] private float zoomSeconds = 0.62f;
    [SerializeField, Min(0f)] private float upperBiteTravel = 207f;
    [SerializeField, Min(0f)] private float lowerBiteTravel = 165f;
    [SerializeField, Min(1f)] private float zoomScale = 6f;
    [SerializeField] private Vector2 zoomFocus = new Vector2(0f, -64f);
    [SerializeField] private AudioClip biteSound;

    public IEnumerator Play()
    {
        if (logoUp == null || logoDown == null)
            yield break;

        if (startPrompt != null)
            startPrompt.SetActive(false);
        if (settingsButton != null)
            settingsButton.gameObject.SetActive(false);

        Vector2 topOpen = logoUp.anchoredPosition;
        Vector2 bottomOpen = logoDown.anchoredPosition;
        Vector2 topClosed = topOpen + Vector2.down * upperBiteTravel;
        Vector2 bottomClosed = bottomOpen + Vector2.up * lowerBiteTravel;
        Vector3 topScale = logoUp.localScale;
        Vector3 bottomScale = logoDown.localScale;

        for (float elapsed = 0f; elapsed < biteSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float phase = elapsed / biteSeconds;
            float snap = phase * phase * phase;
            logoUp.anchoredPosition = Vector2.Lerp(topOpen, topClosed, snap);
            logoDown.anchoredPosition = Vector2.Lerp(bottomOpen, bottomClosed, snap);
            yield return null;
        }

        logoUp.anchoredPosition = topClosed;
        logoDown.anchoredPosition = bottomClosed;
        MenuButtonFeedback.PlaySound(biteSound, 0.85f);
        var fragments = new List<MenuTitleShards>();
        foreach (TMP_Text label in titleText)
        {
            if (label == null)
                continue;
            MenuTitleShards.BreakApart(label, zoomFocus, fragments);
        }

        Image blackout = CreateBlackout();
        float duration = scatterSeconds + zoomSeconds;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float zoom = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - scatterSeconds) / zoomSeconds));
            float scale = Mathf.Lerp(1f, zoomScale, zoom);
            Vector2 focus = Vector2.Lerp(zoomFocus, Vector2.zero, zoom);
            float impact = Mathf.Sin(elapsed * 75f) * Mathf.Exp(-elapsed * 22f) * 12f;
            Vector2 recoil = Vector2.up * impact;
            logoUp.anchoredPosition = (topClosed - zoomFocus) * scale + focus + recoil;
            logoDown.anchoredPosition = (bottomClosed - zoomFocus) * scale + focus - recoil;
            logoUp.localScale = topScale * scale;
            logoDown.localScale = bottomScale * scale;
            foreach (MenuTitleShards fragment in fragments)
                fragment.Animate(elapsed, Mathf.Clamp01(1f - elapsed / (scatterSeconds + zoomSeconds * 0.65f)));

            Color tint = blackout.color;
            tint.a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 1f, zoom));
            blackout.color = tint;
            yield return null;
        }

        blackout.color = Color.black;
    }

    private Image CreateBlackout()
    {
        var overlay = new GameObject("Title Transition Fade", typeof(RectTransform), typeof(Image));
        overlay.layer = gameObject.layer;
        var rect = (RectTransform)overlay.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = overlay.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = Color.clear;
        return image;
    }
}
