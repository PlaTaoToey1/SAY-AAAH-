using System;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public sealed class ToothRhythm : MonoBehaviour
{
    private const double SecondsPerMinute = 60.0;
    private const double PlaybackLeadTime = 0.12;
    private const double FullTurn = 2.0 * Math.PI;

    [SerializeField] private Transform upTooth;
    [SerializeField] private Transform downTooth;
    [SerializeField, Min(1f)]
    [Tooltip("Tempo of the assigned song. Normal rotation advances by one tooth per beat.")]
    private float songBpm = 144f;

    [SerializeField, Range(0f, 0.5f)]
    [Tooltip("Brief slowdown at each tooth boundary. Zero keeps the rotation speed constant.")]
    private float beatSlowdown = 0.08f;

    [SerializeField, Min(0f)]
    [Tooltip("How far each jaw moves toward the other on every song beat.")]
    private float jawBeatTravel = 0.07f;

    [SerializeField, Min(0f)]
    [Tooltip("Seconds from the start of the song to the first gameplay beat.")]
    private float firstBeatOffset = 0.504f;

    private AudioSource songSource;
    private AudioSource effectsSource;
    private ToothTreatment treatment;
    private Quaternion upStart;
    private Quaternion downStart;
    private Vector3 upRestPosition;
    private Vector3 downRestPosition;
    private float panelShift;
    private float jawBeatOffset;
    private int upCount;
    private int downCount;
    private double toothProgress;
    private double focusStartTime;
    private double songEndTime;
    private bool songFinished;
    private double lastDspTime;
    private double firstBeatTime;
    private double upperBeatOffset;
    private double lowerBeatOffset;

    private void Awake()
    {
        songSource = GetComponent<AudioSource>();
        effectsSource = gameObject.AddComponent<AudioSource>();
        effectsSource.playOnAwake = false;
        effectsSource.spatialBlend = 0f;
        effectsSource.outputAudioMixerGroup = songSource.outputAudioMixerGroup;
        upStart = upTooth.localRotation;
        downStart = downTooth.localRotation;
        upRestPosition = upTooth.position;
        downRestPosition = downTooth.position;
        upCount = upTooth.childCount;
        downCount = downTooth.childCount;
        treatment = GetComponent<ToothTreatment>();
        if (treatment != null)
        {
            treatment.Prepare(upTooth, downTooth, effectsSource);
            upperBeatOffset = treatment.UpperBeatOffset;
            lowerBeatOffset = treatment.LowerBeatOffset;
        }
    }

    private void OnEnable()
    {
        GameAudioSettings.Changed += ApplyAudioSettings;
        ApplyAudioSettings();

        toothProgress = 0.0;
        double startTime = AudioSettings.dspTime;
        songSource.loop = false;
        songSource.pitch = 1f;
        songEndTime = double.PositiveInfinity;
        songFinished = false;
        if (songSource.clip != null)
        {
            startTime += PlaybackLeadTime;
            songSource.PlayScheduled(startTime);
            songEndTime = startTime + (double)songSource.clip.samples / songSource.clip.frequency;
            startTime += firstBeatOffset;
        }

        lastDspTime = startTime;
        firstBeatTime = startTime;
        jawBeatOffset = 0f;
        ApplyPanelShift(0f);
        ApplyRotation(upperBeatOffset, lowerBeatOffset);
        if (treatment != null)
            treatment.ResetRound();
    }

    private void Update()
    {
        if (AudioListener.pause)
            return;

        double now = AudioSettings.dspTime;
        if (songFinished || now < lastDspTime)
            return;
        if (now >= songEndTime || (treatment != null && treatment.RoundLost))
        {
            songFinished = true;
            if (treatment != null)
            {
                if (treatment.RoundLost)
                    songSource.Stop();
                treatment.FinishSong();
            }
            jawBeatOffset = 0f;
            ApplyPanelShift(0f);
            return;
        }

        double rate = Math.Max(1f, songBpm) / SecondsPerMinute;
        double songBeat = (now - firstBeatTime) * rate;
        float beatDistance = (float)Math.Abs(songBeat - Math.Round(songBeat));
        jawBeatOffset = jawBeatTravel * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - beatDistance / 0.20f));
        ApplyPanelShift(panelShift);

        if (treatment != null && treatment.HasFocusedTooth)
        {
            double elapsedBeats = (now - focusStartTime) * rate;
            ApplyFocusFrame(elapsedBeats, rate);
            if (treatment.RoundLost || !treatment.FocusFinished(elapsedBeats))
            {
                lastDspTime = now;
                return;
            }

            double focusDuration = treatment.FocusDurationBeats;
            toothProgress += 1.0;
            double resumedProgress = ShapeBeatProgress(toothProgress);
            treatment.SkipNotesDuringFocus(resumedProgress + upperBeatOffset, resumedProgress + lowerBeatOffset);
            treatment.EndFocus();
            ApplyPanelShift(0f);
            lastDspTime = focusStartTime + focusDuration / rate;
            return;
        }

        double nextProgress = toothProgress + (now - lastDspTime) * rate;
        if (treatment != null &&
            treatment.TryBeginFocus(toothProgress, nextProgress, effectsSource, out double startBeat))
        {
            focusStartTime = lastDspTime + (startBeat - toothProgress) / rate;
            toothProgress = startBeat;
            double elapsedBeats = Math.Max(0.0, now - focusStartTime) * rate;
            ApplyFocusFrame(elapsedBeats, rate);
            lastDspTime = now;
            return;
        }

        toothProgress = nextProgress;
        lastDspTime = now;
        double progress = ShapeBeatProgress(toothProgress);
        double upperProgress = progress + upperBeatOffset;
        double lowerProgress = progress + lowerBeatOffset;
        ApplyRotation(upperProgress, lowerProgress);

        if (treatment != null)
            treatment.Advance(upperProgress, lowerProgress, effectsSource);
    }

    private void ApplyFocusFrame(double elapsedBeats, double beatsPerSecond)
    {
        double focusDuration = treatment.FocusDurationBeats;
        double heldTooth = treatment.FocusToothProgress(elapsedBeats);
        double resumed = Math.Max(0.0, elapsedBeats - focusDuration);
        double progress = ShapeBeatProgress(toothProgress + heldTooth + resumed);
        double upperProgress = progress + upperBeatOffset;
        double lowerProgress = progress + lowerBeatOffset;
        ApplyRotation(upperProgress, lowerProgress);
        treatment.AdvanceFocus(elapsedBeats, upperProgress, lowerProgress, focusStartTime, beatsPerSecond, effectsSource);
        ApplyPanelShift(treatment.ExtractionPanelShift(elapsedBeats, panelShift));
    }

    private void ApplyPanelShift(float shift)
    {
        panelShift = shift;
        Vector3 offset = Vector3.right * shift;
        Vector3 towardUpper = Vector3.up * jawBeatOffset;
        if (upTooth != null)
            upTooth.position = upRestPosition + offset - towardUpper;
        if (downTooth != null)
            downTooth.position = downRestPosition + offset + towardUpper;
    }

    private double ShapeBeatProgress(double beats)
    {
        double angle = (beats - Math.Floor(beats)) * FullTurn;
        // Concentrate the slowdown around the click while keeping whole beats fixed.
        double nearBeat = Math.Pow(0.5 + 0.5 * Math.Cos(angle), 8);
        return beats - beatSlowdown * Math.Sin(angle) * nearBeat / FullTurn;
    }

    private void ApplyRotation(double upperProgress, double lowerProgress)
    {
        upTooth.localRotation = upStart * Quaternion.AngleAxis(-RotationAngle(upperProgress, upCount), Vector3.forward);
        downTooth.localRotation = downStart * Quaternion.AngleAxis(RotationAngle(lowerProgress, downCount), Vector3.forward);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && treatment != null)
            treatment.CancelHold();
    }

    private static float RotationAngle(double progress, int toothCount)
    {
        return toothCount == 0 ? 0f : (float)((progress % toothCount) * 360.0 / toothCount);
    }

    public void CancelActiveInput()
    {
        if (treatment != null)
            treatment.CancelHold();
    }

    private void ApplyAudioSettings()
    {
        songSource.volume = GameAudioSettings.Music;
        effectsSource.volume = GameAudioSettings.Effects;
        if (treatment != null)
            treatment.SetEffectsVolume(effectsSource.volume);
    }

    private void OnDisable()
    {
        GameAudioSettings.Changed -= ApplyAudioSettings;
        if (treatment != null)
            treatment.EndFocus();
        CancelActiveInput();
        if (songSource != null)
            songSource.Stop();
        if (effectsSource != null)
            effectsSource.Stop();
        jawBeatOffset = 0f;
        ApplyPanelShift(0f);
        if (upTooth != null)
            upTooth.localRotation = upStart;
        if (downTooth != null)
            downTooth.localRotation = downStart;
    }
}
