using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(AudioSource))]
public sealed class ToothRhythm : MonoBehaviour
{
    private const double SecondsPerMinute = 60.0;
    private const double PlaybackLeadTime = 0.12;
    private const int CountdownNumbers = 3;
    private const int CountdownBeatsPerNumber = 2;
    private const double IntroJawOpenPoseBeats = 1.0;
    private const double IntroJawCloseBeats = 1.0;
    private const double IntroJawSpinBeats = 4.0;
    private const double IntroJawOpenBeats = 1.0;
    private const double IntroLeadBeats = IntroJawOpenPoseBeats + IntroJawCloseBeats + IntroJawSpinBeats;
    private const double TutorialCompleteDisplayBeats = 2.0;
    private const double TutorialJawCloseBeats = 1.0;
    private const double TutorialJawRewindBeats = 2.0;
    private const double TutorialJawOpenBeats = 1.0;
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

    [SerializeField] private TutorialDialogue tutorialDialogue;

    [Header("Countdown")]
    [SerializeField] private GameObject countdownPanel;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField, Min(0f)] private float countdownBounceHeight = 24f;
    [SerializeField] private bool spinJawsOnFirstCountdown;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [Header("Tutorial Debug")]
    [SerializeField] private KeyCode skipTutorialStageKey = KeyCode.F9;
#endif

    private AudioSource songSource;
    private AudioSource effectsSource;
    private ToothTreatment treatment;
    private SalivaTreatment salivaTreatment;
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
    private bool songStartPending;
    private double tutorialJawResetAt = double.PositiveInfinity;
    private float tutorialJawContact;
    private float tutorialJawStartOffset;
    private Quaternion tutorialUpperStartRotation;
    private Quaternion tutorialLowerStartRotation;
    private bool countdownActive;
    private float introJawContact;
    private double tutorialCompletedAt = double.PositiveInfinity;
    private bool listenerPauseBeforeCountdown;
    private double countdownStartedAt;
    private Vector2 countdownRestPosition;
    private int displayedCountdownNumber;

    internal bool IsShowingTutorialDialogue => tutorialDialogue != null && tutorialDialogue.IsPlaying;

    private bool HasOpeningJawIntro => spinJawsOnFirstCountdown && songStartPending;

    private double BeatsPerSecond => Math.Max(1f, songBpm) / SecondsPerMinute;

    private void Awake()
    {
        songSource = GetComponent<AudioSource>();
        if (countdownText != null)
            countdownRestPosition = countdownText.rectTransform.anchoredPosition;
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
        salivaTreatment = GetComponent<SalivaTreatment>();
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
        songSource.loop = treatment != null && treatment.IsTutorial;
        tutorialJawResetAt = double.PositiveInfinity;
        songSource.pitch = 1f;
        songFinished = false;
        songStartPending = true;
        tutorialCompletedAt = double.PositiveInfinity;
        jawBeatOffset = 0f;
        ApplyPanelShift(0f);
        ApplyRotation(upperBeatOffset, lowerBeatOffset);
        if (treatment != null)
            treatment.ResetRound();
        if (salivaTreatment != null)
            salivaTreatment.ResetTreatment();
        BeginCountdown(AudioListener.pause);
    }

    private void StartSong()
    {
        songStartPending = false;
        double startTime = AudioSettings.dspTime;
        songEndTime = double.PositiveInfinity;
        if (songSource.clip != null)
        {
            startTime += PlaybackLeadTime;
            songSource.PlayScheduled(startTime);
            if (!songSource.loop)
                songEndTime = startTime + (double)songSource.clip.samples / songSource.clip.frequency;
            startTime += firstBeatOffset;
        }
        lastDspTime = startTime;
        firstBeatTime = startTime;
    }

    public void BeginCountdown(bool restoreListenerPause)
    {
        if (songFinished || countdownPanel == null || countdownText == null)
        {
            AudioListener.pause = restoreListenerPause;
            if (songStartPending)
                StartSong();
            return;
        }

        listenerPauseBeforeCountdown = restoreListenerPause;
        AudioListener.pause = true;
        countdownActive = true;
        countdownStartedAt = Time.realtimeSinceStartupAsDouble;
        displayedCountdownNumber = 0;
        if (HasOpeningJawIntro)
            introJawContact = JawContactOffset();
        DrawCountdownSequence(0.0);
    }

    public void CancelCountdown()
    {
        if (!countdownActive)
            return;

        countdownActive = false;
        if (countdownPanel != null)
            countdownPanel.SetActive(false);
        if (countdownText != null)
            countdownText.rectTransform.anchoredPosition = countdownRestPosition;
        if (HasOpeningJawIntro && upTooth != null && downTooth != null)
        {
            jawBeatOffset = 0f;
            ApplyPanelShift(0f);
            ApplyRotation(upperBeatOffset, lowerBeatOffset);
        }
        AudioListener.pause = listenerPauseBeforeCountdown;
    }

    private void DrawCountdownSequence(double elapsedBeats)
    {
        double numberBeats = elapsedBeats;
        if (HasOpeningJawIntro)
        {
            DrawIntroJaws(elapsedBeats);
            numberBeats -= IntroLeadBeats;
        }

        bool showNumbers = numberBeats >= 0.0;
        if (countdownPanel.activeSelf != showNumbers)
            countdownPanel.SetActive(showNumbers);
        if (showNumbers)
            DrawCountdown(numberBeats);
    }

    private void DrawCountdown(double elapsedBeats)
    {
        int beat = (int)elapsedBeats;
        int number = CountdownNumbers - beat / CountdownBeatsPerNumber;
        if (displayedCountdownNumber != number)
        {
            displayedCountdownNumber = number;
            countdownText.SetText("{0:0}", number);
        }

        float phase = (float)(elapsedBeats - beat);
        float riseAndFall = Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase / 0.60f));
        countdownText.rectTransform.anchoredPosition = countdownRestPosition +
            Vector2.up * (countdownBounceHeight * riseAndFall);

    }

    private void DrawIntroJaws(double elapsedBeats)
    {
        float close = Mathf.Clamp01((float)((elapsedBeats - IntroJawOpenPoseBeats) / IntroJawCloseBeats));
        float spin = Mathf.Clamp01((float)((elapsedBeats - IntroJawOpenPoseBeats - IntroJawCloseBeats) / IntroJawSpinBeats));
        float open = Mathf.Clamp01((float)((elapsedBeats - IntroLeadBeats) / IntroJawOpenBeats));
        float fullRotation = 360f * Mathf.SmoothStep(0f, 1f, spin);
        jawBeatOffset = introJawContact * Mathf.SmoothStep(0f, 1f, close) * (1f - Mathf.SmoothStep(0f, 1f, open));
        ApplyPanelShift(0f);
        upTooth.localRotation = UpperRotation(upperBeatOffset) * Quaternion.AngleAxis(-fullRotation, Vector3.forward);
        downTooth.localRotation = LowerRotation(lowerBeatOffset) * Quaternion.AngleAxis(fullRotation, Vector3.forward);
    }

    private static void LoadGameplay() => SceneManager.LoadScene(GameMenu.GameplayScene);

    private void Update()
    {
        if (countdownActive)
        {
            double elapsedBeats = (Time.realtimeSinceStartupAsDouble - countdownStartedAt) * BeatsPerSecond;
            double duration = CountdownNumbers * CountdownBeatsPerNumber + (HasOpeningJawIntro ? IntroLeadBeats : 0.0);
            if (elapsedBeats < duration)
                DrawCountdownSequence(elapsedBeats);
            else
            {
                CancelCountdown();
                if (songStartPending)
                    StartSong();
            }
            return;
        }
        if (AudioListener.pause || songStartPending)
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
            if (salivaTreatment != null)
                salivaTreatment.ResetTreatment();
            jawBeatOffset = 0f;
            ApplyPanelShift(0f);
            return;
        }

        double rate = BeatsPerSecond;
        double songBeat = (now - firstBeatTime) * rate;
        if (treatment != null && treatment.TutorialComplete)
        {
            if (double.IsPositiveInfinity(tutorialCompletedAt))
                tutorialCompletedAt = songBeat;
            if (songBeat - tutorialCompletedAt >= TutorialCompleteDisplayBeats)
            {
                songFinished = true;
                songSource.Stop();
                treatment.FinishSong();
                if (salivaTreatment != null) salivaTreatment.ResetTreatment();
                if (tutorialDialogue == null || !tutorialDialogue.TryPlay(LoadGameplay))
                    LoadGameplay();
                return;
            }
        }
        if (treatment != null)
            treatment.SetBloodBeat(songBeat);
        if (salivaTreatment != null && treatment != null && songBeat >= 0.0)
        {
            bool canSchedule = !treatment.HasFocusedTooth && double.IsPositiveInfinity(tutorialJawResetAt);
            double wheelProgress = toothProgress + (now - lastDspTime) * rate;
            if (salivaTreatment.Step(songBeat, wheelProgress, treatment, canSchedule, effectsSource))
            {
                treatment.PlaySalivaToolFeedback();
                treatment.RecordSalivaTutorialSuccess();
                if (treatment.TutorialNeedsJawReset)
                    BeginTutorialJawReset(firstBeatTime + Math.Ceiling(songBeat) / rate);
            }
        }
        if (!double.IsPositiveInfinity(tutorialJawResetAt))
        {
            AdvanceTutorialJawReset(now, rate);
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (skipTutorialStageKey != KeyCode.None && Input.GetKeyDown(skipTutorialStageKey) &&
            treatment != null && treatment.TrySkipTutorialStage())
        {
            BeginTutorialJawReset(firstBeatTime + Math.Ceiling(songBeat) / rate);
            return;
        }
#endif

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
            if (treatment.TutorialNeedsJawReset)
                BeginTutorialJawReset(lastDspTime);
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
        {
            treatment.Advance(upperProgress, lowerProgress, toothProgress, effectsSource);
            if (treatment.TutorialNeedsJawReset)
            {
                treatment.CancelHold();
                BeginTutorialJawReset(firstBeatTime + Math.Ceiling(songBeat) / rate);
            }
        }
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

    private static float FindJawTip(Transform jaw, bool fromUpper)
    {
        float tip = jaw.position.y;
        foreach (Transform tooth in jaw)
        {
            if (!tooth.TryGetComponent(out BoxCollider box) || !box.enabled)
                continue;
            tip = fromUpper ? Mathf.Min(tip, box.bounds.min.y) : Mathf.Max(tip, box.bounds.max.y);
        }
        return tip;
    }

    private void BeginTutorialJawReset(double at)
    {
        if (salivaTreatment != null && treatment.IsSalivaTutorial)
            salivaTreatment.ResetTreatment();
        tutorialJawResetAt = at;
        tutorialJawStartOffset = jawBeatOffset;
        tutorialUpperStartRotation = upTooth.localRotation;
        tutorialLowerStartRotation = downTooth.localRotation;
        tutorialJawContact = JawContactOffset();
    }

    private float JawContactOffset()
    {
        float gap = FindJawTip(upTooth, true) - FindJawTip(downTooth, false);
        return Mathf.Max(0f, jawBeatOffset + gap * 0.5f);
    }

    private void AdvanceTutorialJawReset(double now, double rate)
    {
        double elapsed = (now - tutorialJawResetAt) * rate;
        double rewindEnd = TutorialJawCloseBeats + TutorialJawRewindBeats;
        double resetEnd = rewindEnd + TutorialJawOpenBeats;
        if (elapsed < resetEnd)
        {
            if (elapsed < TutorialJawCloseBeats)
            {
                float close = Mathf.Clamp01((float)(elapsed / TutorialJawCloseBeats));
                jawBeatOffset = Mathf.SmoothStep(tutorialJawStartOffset, tutorialJawContact, close);
            }
            else
            {
                float rewind = Mathf.Clamp01((float)((elapsed - TutorialJawCloseBeats) / TutorialJawRewindBeats));
                rewind = Mathf.SmoothStep(0f, 1f, rewind);
                upTooth.localRotation = Quaternion.Slerp(tutorialUpperStartRotation, UpperRotation(upperBeatOffset), rewind);
                downTooth.localRotation = Quaternion.Slerp(tutorialLowerStartRotation, LowerRotation(lowerBeatOffset), rewind);

                float open = Mathf.Clamp01((float)((elapsed - rewindEnd) / TutorialJawOpenBeats));
                jawBeatOffset = Mathf.SmoothStep(tutorialJawContact, 0f, open);
            }

            ApplyPanelShift(0f);
            return;
        }

        jawBeatOffset = 0f;
        ApplyPanelShift(0f);
        toothProgress = 0.0;
        ApplyRotation(upperBeatOffset, lowerBeatOffset);
        treatment.BeginNextTutorialStage();
        if (salivaTreatment != null && treatment.IsSalivaTutorial)
            salivaTreatment.BeginTutorial();
        lastDspTime = tutorialJawResetAt + resetEnd / rate;
        tutorialJawResetAt = double.PositiveInfinity;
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
        upTooth.localRotation = UpperRotation(upperProgress);
        downTooth.localRotation = LowerRotation(lowerProgress);
    }

    private Quaternion UpperRotation(double progress) =>
        upStart * Quaternion.AngleAxis(-RotationAngle(progress, upCount), Vector3.forward);

    private Quaternion LowerRotation(double progress) =>
        downStart * Quaternion.AngleAxis(RotationAngle(progress, downCount), Vector3.forward);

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
        CancelCountdown();
        if (salivaTreatment != null)
            salivaTreatment.ResetTreatment();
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
