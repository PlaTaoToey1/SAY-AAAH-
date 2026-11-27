using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(AudioSource))]
public sealed class ToothRhythm : MonoBehaviour
{
    private const int BeatsPerBar = 4;
    private const double SecondsPerMinute = 60.0;
    private const double ClickDuration = 0.2;
    private const string VolumeKey = "ToothRhythm.MusicVolume";
    private const float DefaultVolume = 0.65f;

    [SerializeField] private Transform upTooth;
    [SerializeField] private Transform downTooth;
    [SerializeField] private GameObject pauseMenu;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Font menuTypeface;
    [SerializeField, Min(0f)]
    [Tooltip("Number of teeth to pass per minute. Each tooth crossing plays one click.")]
    private float teethPerMinute = 60f;

    [SerializeField, HideInInspector] private double clickOffset;

    private AudioSource metronome;
    private TMP_FontAsset menuFont;
    private Quaternion upStart;
    private Quaternion downStart;
    private int upCount;
    private int downCount;
    private AudioClip accentedClick;
    private AudioClip regularClick;
    private double toothProgress;
    private bool menuOpen;
    private bool previousListenerPause;

    public int BeatInBar { get; private set; }

    private void Awake()
    {
        metronome = GetComponent<AudioSource>();
        AudioClip recording = metronome.clip;
        accentedClick = ExtractClick(recording, clickOffset, "Metronome downbeat");
        regularClick = ExtractClick(recording, 1.0 + clickOffset, "Metronome beat");
        upStart = upTooth.localRotation;
        downStart = downTooth.localRotation;
        upCount = upTooth.childCount;
        downCount = downTooth.childCount;

        menuFont = TMP_FontAsset.CreateFontAsset(menuTypeface);
        if (menuFont != null)
        {
            foreach (TMP_Text label in pauseMenu.GetComponentsInChildren<TMP_Text>(true))
                label.font = menuFont;
        }
    }

    private void OnEnable()
    {
        previousListenerPause = AudioListener.pause;
        float volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));
        metronome.volume = volume;
        musicSlider.SetValueWithoutNotify(volume);
        musicSlider.onValueChanged.AddListener(SetMusicVolume);
        pauseMenu.SetActive(false);

        toothProgress = 0.0;
        BeatInBar = 0;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            menuOpen = !menuOpen;
            pauseMenu.SetActive(menuOpen);
            AudioListener.pause = menuOpen || previousListenerPause;
            if (!menuOpen)
                PlayerPrefs.Save();

            return;
        }

        if (menuOpen || AudioListener.pause)
            return;

        long previousTooth = (long)toothProgress;
        toothProgress += Time.unscaledDeltaTime * Math.Max(0f, teethPerMinute) / SecondsPerMinute;

        upTooth.localRotation = upStart * Quaternion.AngleAxis(-RotationAngle(upCount), Vector3.forward);
        downTooth.localRotation = downStart * Quaternion.AngleAxis(RotationAngle(downCount), Vector3.forward);

        long currentTooth = (long)toothProgress;
        if (currentTooth == previousTooth)
            return;

        BeatInBar = (int)((currentTooth - 1) % BeatsPerBar) + 1;
        AudioClip click = BeatInBar == 1 ? accentedClick : regularClick;
        if (click != null)
            metronome.PlayOneShot(click);
    }

    private float RotationAngle(int toothCount)
    {
        return toothCount == 0 ? 0f : (float)((toothProgress % toothCount) * 360.0 / toothCount);
    }

    private static AudioClip ExtractClick(AudioClip recording, double offset, string clipName)
    {
        if (recording == null)
            return null;

        int start = (int)Math.Round(offset * recording.frequency);
        int frames = (int)(ClickDuration * recording.frequency);
        var samples = new float[frames * recording.channels];

        if (!recording.GetData(samples, start))
        {
            Debug.LogWarning("The metronome clip must be preloaded and decompressed on load.");
            return null;
        }

        // Fade the ends of the extracted click to avoid a discontinuity.
        int fadeIn = recording.frequency / 1000;
        int fadeOut = recording.frequency / 100;
        for (int frame = 0; frame < frames; frame++)
        {
            float gain = Mathf.Min(1f, Mathf.Min(
                (float)frame / fadeIn,
                (float)(frames - 1 - frame) / fadeOut));
            for (int channel = 0; channel < recording.channels; channel++)
                samples[frame * recording.channels + channel] *= gain;
        }

        AudioClip clip = AudioClip.Create(clipName, frames, recording.channels, recording.frequency, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void SetMusicVolume(float volume)
    {
        metronome.volume = volume;
        PlayerPrefs.SetFloat(VolumeKey, volume);
    }

    private void OnDisable()
    {
        musicSlider.onValueChanged.RemoveListener(SetMusicVolume);
        metronome.Stop();
        if (menuOpen)
        {
            pauseMenu.SetActive(false);
            AudioListener.pause = previousListenerPause;
            menuOpen = false;
        }
        upTooth.localRotation = upStart;
        downTooth.localRotation = downStart;
        PlayerPrefs.Save();
    }

    private void OnDestroy()
    {
        if (menuFont != null)
            Destroy(menuFont);
        if (accentedClick != null)
            Destroy(accentedClick);
        if (regularClick != null)
            Destroy(regularClick);
    }
}
