using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class MenuButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private RectTransform scaleTarget;
    [SerializeField, Min(1f)] private float hoverScale = 1.10f;
    [SerializeField, Range(0.1f, 1f)] private float pressedScale = 0.94f;
    [SerializeField, Min(0f)] private float animationSeconds = 0.10f;
    [SerializeField] private AudioClip hoverSound;
    [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.26f;
    [SerializeField] private AudioClip clickSound;
    [SerializeField, Range(0f, 1f)] private float clickVolume = 0.7f;

    private static AudioSource menuAudio;
    private Button button;
    private Vector3 restScale;
    private bool hovered;
    private bool selected;
    private bool pressed;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (scaleTarget == null)
            scaleTarget = (RectTransform)transform;

        restScale = scaleTarget.localScale;
        button.onClick.AddListener(PlayClick);
    }

    private void Update()
    {
        float scale = !button.IsInteractable() ? 1f :
            pressed ? pressedScale : hovered || selected ? hoverScale : 1f;
        float blend = animationSeconds > 0f ? 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime / animationSeconds) : 1f;
        scaleTarget.localScale = Vector3.Lerp(scaleTarget.localScale, restScale * scale, blend);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        if (button.IsInteractable())
            PlaySound(hoverSound, hoverVolume);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        pressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            pressed = true;
    }

    public void OnPointerUp(PointerEventData eventData) => pressed = false;
    public void OnSelect(BaseEventData eventData) => selected = true;
    public void OnDeselect(BaseEventData eventData) => selected = false;

    private void PlayClick() => PlaySound(clickSound, clickVolume);

    public static void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null || volume <= 0f || GameAudioSettings.Effects <= 0f)
            return;

        if (menuAudio == null)
        {
            var player = new GameObject("Menu Audio");
            DontDestroyOnLoad(player);
            menuAudio = player.AddComponent<AudioSource>();
            menuAudio.playOnAwake = false;
            menuAudio.ignoreListenerPause = true;
            menuAudio.spatialBlend = 0f;
        }

        menuAudio.PlayOneShot(clip, volume * GameAudioSettings.Effects);
    }

    private void OnDisable()
    {
        hovered = false;
        selected = false;
        pressed = false;
        if (scaleTarget != null)
            scaleTarget.localScale = restScale;
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(PlayClick);
    }
}
