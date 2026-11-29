using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class TutorialDialogue : MonoBehaviour
{
    private enum Speaker { Left, Right }

    [Serializable]
    private sealed class Line
    {
        public Speaker speaker;
        [TextArea(2, 5)] public string text;
        [Tooltip("Optional portrait for this line. Otherwise the default portrait for this side is used.")]
        public Sprite portraitOverride;
    }

    [Header("Portraits")]
    [SerializeField] private Sprite leftSprite;
    [SerializeField] private Sprite rightSprite;
    [SerializeField] private Image leftPortrait;
    [SerializeField] private Image rightPortrait;

    [Header("Text Boxes")]
    [SerializeField] private TMP_Text leftText;
    [SerializeField] private TMP_Text rightText;
    [SerializeField] private GameObject leftBubble;
    [SerializeField] private GameObject rightBubble;

    [Header("Dialogue Order")]
    [SerializeField] private Line[] lines = Array.Empty<Line>();

    private Action completed;
    private int lineIndex;
    private int inputFrame;

    public bool IsPlaying { get; private set; }

    public bool TryPlay(Action onComplete)
    {
        if (IsPlaying) return true;
        lineIndex = -1;
        if (!FindNextLine()) return false;

        completed = onComplete;
        IsPlaying = true;
        inputFrame = Time.frameCount;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        ShowLine();
        return true;
    }

    private void Update()
    {
        if (IsPlaying && inputFrame != Time.frameCount &&
            (Input.anyKeyDown || Input.GetMouseButtonDown(0)))
            Advance();
    }

    private void Advance()
    {
        if (!FindNextLine())
        {
            var onComplete = completed;
            gameObject.SetActive(false);
            onComplete?.Invoke();
            return;
        }

        ShowLine();
    }

    private void OnDisable()
    {
        IsPlaying = false;
        completed = null;
    }

    private bool FindNextLine()
    {
        while (++lineIndex < lines.Length)
            if (lines[lineIndex] != null && !string.IsNullOrWhiteSpace(lines[lineIndex].text)) return true;
        return false;
    }

    private void ShowLine()
    {
        var line = lines[lineIndex];
        bool leftSpeaking = line.speaker == Speaker.Left;
        leftBubble.SetActive(leftSpeaking);
        rightBubble.SetActive(!leftSpeaking);
        (leftSpeaking ? leftText : rightText).text = line.text;
        SetPortrait(leftPortrait, leftSpeaking && line.portraitOverride ? line.portraitOverride : leftSprite);
        SetPortrait(rightPortrait, !leftSpeaking && line.portraitOverride ? line.portraitOverride : rightSprite);
    }

    private static void SetPortrait(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.enabled = sprite != null;
    }
}
