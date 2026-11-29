using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ToothTreatment : MonoBehaviour
{
    private const int TutorialGoal = 4;
    private const int SalivaTutorialGoal = 2;
    private const double SustainBeats = 2.0;
    private const double ExtractionStepBeats = 2.0;
    private const int ExtractionTapCount = 3;
    private const int PerfectMultiplier = 2;
    private const int MaxSustainPoints = 3;
    private const int TreatmentPoints = 1;
    private const double ExtractionEntryBeats = 3.0;
    private const double ExtractionResultBeat = 11.0;
    private const double ExtractionPanelCloseBeats = 0.55;
    private const double ExtractionTravelBeats = 13.0;
    private const double ExtractionSkipBeat = 4.0;
    private const double ExtractionWarningLead = 4.0;
    private const double ExtractionEarlyPressBeats = 0.75;
    private const double ExtractionGuideBeat = ExtractionStepBeats;
    private const double ExtractionResponseBeat = 5.0;
    private const double ExtractionTapSpacing = ExtractionStepBeats;
    private const double ExtractionTapTolerance = 0.22;
    private const double ExtractionSlideBeats = 0.30;
    private const double GuideRecordingBeatsPerSecond = 144.0 / 60.0;
    private const double SustainEarlyPressBeats = 0.40;
    private const double SustainReleaseGrace = 0.30;
    private const double WarningBeats = 1.0;
    private const float MissPulseSeconds = 0.055f;
    private const int MissPulses = 3;
    private const double PerfectGrace = 0.06;

    private enum Cue { None, Prepare, SustainPrepare, Start }
    private enum Guide { None, Ready, Press, SustainReady, SustainHold, SustainRelease,
        ExtractionPreview, ExtractionReady, ExtractionListen, ExtractionTap, ExtractionSuccess, ExtractionMiss }

    [Header("Tooth Arrows")]
    [SerializeField] private Transform upperArrow;
    [SerializeField] private Transform lowerArrow;
    [SerializeField, Min(0f)] private float arrowTravel = 0.17f;
    [SerializeField, Min(0f)] private float toothTravel = 0.14f;
    [Header("Timing")]
    [SerializeField] private bool showTimingGuide = true;

    [Header("Rhythm Cues")]
    [SerializeField] private AudioClip warningSound;
    [SerializeField] private AudioClip startCue;
    [SerializeField] private AudioClip releaseCue;
    [SerializeField] private Sprite glintSprite;

    [Header("Sustain Sounds")]
    [SerializeField] private AudioClip sustainWarning;
    [SerializeField] private AudioClip sustainStart;
    [SerializeField] private AudioClip sustainLoop;
    [SerializeField] private AudioClip sustainEnd;

    [Header("Debug Canvas")]
    [SerializeField] private Canvas debugCanvas;
    [SerializeField] private TMP_Text scoreLabel;
    [SerializeField] private ComboDisplay comboDisplay;
    [SerializeField] private Image blood;
    [SerializeField] private Image bloodPressure;
    [SerializeField] private Animator theeAnimator;
    [SerializeField] private TreatmentVisualFeedback visualFeedback;
    [SerializeField] private RoundResults roundResults;
    [SerializeField] private TMP_Text roundLostLabel;
    [SerializeField, Min(0f)] private float bloodRecoveryDelay = 1f;
    [SerializeField, Min(0.01f)] private float bloodRecoveryPerSecond = 0.10f;

    private const float RestingBlood = 0.5f;
    private const int SevereMistakeCount = 3;
    private const float BloodPerMistake = (1f - RestingBlood) / MistakeLimit;
    private static readonly int TheeFace = Animator.StringToHash("FaceSeverity");
    private static readonly int TheeMiss = Animator.StringToHash("Miss");
    private static readonly int TheeSevereMiss = Animator.StringToHash("SevereMiss");
    private int theeFaceSeverity;
    private float theeSevereBloodFloor;
    private const int MistakeLimit = 6;
    [Header("Tutorial")]
    [SerializeField] private Image tutorialProgressBackground;
    [SerializeField] private Image tutorialProgressBar;
    [SerializeField, Min(1f)] private float tutorialGuideScale = 2.5f;
    private int tutorialCorrect;
    private enum TutorialStage
    {
        LowerTreatment, UpperTreatment, LowerPairs, UpperPairs, Alternating, LowerSustain, UpperSustain, Saliva, Extraction, Complete
    }

    private TutorialStage tutorialStage;
    private int consecutiveMistakes;
    private float bloodLevel = RestingBlood;
    private float bloodRecoveryRemaining;
    private float bloodBeatPhase = -1f;
    public bool IsTutorial => tutorialProgressBackground != null;
    public bool TutorialComplete => IsTutorial && tutorialStage == TutorialStage.Complete;
    public bool IsSalivaTutorial => IsTutorial && tutorialStage == TutorialStage.Saliva;
    public bool HasExtractionFocus => HasFocusedTooth && focusedTarget.Tooth.IsExtraction;
    public bool TutorialNeedsJawReset => IsTutorial && (IsSalivaTutorial
        ? tutorialCorrect == SalivaTutorialGoal
        : tutorialStage < TutorialStage.Saliva && tutorialCorrect == TutorialGoal);
    public bool RoundLost => !IsTutorial && consecutiveMistakes >= MistakeLimit;
    [SerializeField] private TMP_Text upperGuideLabel;
    [SerializeField] private TMP_Text lowerGuideLabel;
    [SerializeField] private TMP_Text extractionStateLabel;
    [SerializeField] private Image upperHoldBar;
    [SerializeField] private Image lowerHoldBar;
    [Header("Extraction Canvas")]
    [SerializeField] private GameObject extractionPanel;
    [SerializeField] private RectTransform extractionXRay;
    [SerializeField] private RectTransform extractionXRayUp;
    [SerializeField] private Image extractionToothImage;
    [SerializeField] private ExtractionCueArt extractionCueArt;

    [Header("Extraction Sounds")]
    [SerializeField] private AudioClip extractionWarning;
    [SerializeField] private AudioClip extractionLoosen;
    [SerializeField] private AudioClip extractionGuide;
    [SerializeField] private AudioClip extractionStrike;
    [SerializeField] private AudioClip extractionPop;

    [Header("Controls")]
    [SerializeField, Tooltip("Type a key name, such as W, Space, or UpArrow.")]
    private string upperKey = "W";
    [SerializeField, Tooltip("Type a different key name, such as S or DownArrow.")]
    private string lowerKey = "S";

    private KeyCode upperBinding;
    private KeyCode lowerBinding;

    [Header("Button Sounds")]
    [SerializeField] private AudioClip pressSound;
    [SerializeField] private AudioClip holdSound;
    [SerializeField] private AudioClip releaseSound;
    [SerializeField] private AudioClip wrongBeatSound;

    public double Score { get; private set; }
    private int maximumScore;
    private int roundMisses;
    public int Combo { get; private set; }
    public double UpperBeatOffset { get; private set; }
    public double LowerBeatOffset { get; private set; }

    private sealed class Target
    {
        public ToothDecay Tooth;
        public double FirstStart;
        public double Start;
        public double NextFocusBeat;
        public double LastExtractionWarningBeat;
        public double Duration;
        public int ToothCount;
        public int TutorialOrder;
        public bool Warned;
        public bool Started;
        public bool Treated;
    }

    private sealed class Lane
    {
        public readonly List<Target> Targets = new List<Target>();
        public AudioSource HoldAudio;
        public AudioSource CueAudio;
        public Transform Arrow;
        public Vector3 ArrowRest;
        public float PushDirection;
        public float PressAnimationTime;
        public float ArrowTapRemaining;
        public Guide CurrentGuide;
        public float HoldRemaining;
        public int ExtractionWarningCount;
        public Target HeldTarget;
        public Target EarlyFocusPress;
        public ToothDecay MissTooth;
        public float MissElapsed;
        public KeyCode EarlyFocusKey;
        public double EarlyFocusInputBeat;
        public double PressedAt;
        public double TargetStart;
        public double TargetEnd;
        public bool Holding;
        public KeyCode HeldKey;
        public double? LastScore;
    }

    private readonly Lane upper = new Lane();
    private readonly Lane lower = new Lane();
    private Target focusedTarget;
    private Lane focusedLane;
    private bool sustainEndPlayed;
    private bool sustainAttempted;
    private bool sustainComboPending;
    private bool sustainComboJudged;
    private bool focusComboBroken;
    private bool extractionLoosened;
    private bool extractionFailed;
    private string extractionMissReason;
    private bool extractionShiftCaptured;
    private float extractionShiftTarget;
    private bool extractionGuideScheduled;
    private AudioSource extractionGuideAudio;
    private Vector2 xRayLowerPosition;
    private Vector3 extractionImageRestScale;
    private Vector2 extractionImageCenter;
    private Vector2 extractionImageFit;
    private Image upperExtractionTooth;
    private Vector2 upperExtractionCenter;
    private Vector2 upperExtractionFit;
    private ExtractionCueArt upperExtractionArt;
    private ExtractionCueArt activeExtractionArt;
    private bool useUpperExtraction;
    private double extractionLoosenBeat;
    private int extractionHits;
    private int extractionPerfectHits;
    private bool extractionPerfectEntry;
    private bool extractionScored;
    private Vector3 extractionPanelRestScale;
    private int extractionTapIndex;
    private double lastExtractionHit;
    private double extractionElapsedBeats;
    private bool ready;

    public bool HasFocusedTooth => focusedTarget != null;
    public double FocusDurationBeats => !focusedTarget.Tooth.IsExtraction
        ? SustainBeats : extractionLoosened ? ExtractionTravelBeats : ExtractionSkipBeat;

    public double FocusToothProgress(double elapsedBeats)
    {
        if (!focusedTarget.Tooth.IsExtraction)
            return Math.Min(elapsedBeats / SustainBeats, 1.0);

        if (extractionLoosened || elapsedBeats <= ExtractionEntryBeats)
            return Math.Min(elapsedBeats / ExtractionTravelBeats, 1.0);

        double atEntryEnd = ExtractionEntryBeats / ExtractionTravelBeats;
        double remaining = Math.Min(1.0, (elapsedBeats - ExtractionEntryBeats) /
            (ExtractionSkipBeat - ExtractionEntryBeats));
        return atEntryEnd + (1.0 - atEntryEnd) * remaining;
    }

    public float ExtractionPanelShift(double elapsedBeats, float currentShift)
    {
        if (!HasFocusedTooth || !focusedTarget.Tooth.IsExtraction || !extractionLoosened)
            return 0f;

        if (!extractionShiftCaptured)
        {
            Vector3 toothCenter = focusedTarget.Tooth.RestCenter;
            float centerX = focusedLane.ArrowRest.x;
            if (gameCamera != null)
            {
                float depth = gameCamera.WorldToViewportPoint(toothCenter).z;
                centerX = gameCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, depth)).x;
            }

            extractionShiftTarget = centerX - (toothCenter.x - currentShift);
            extractionShiftCaptured = true;
        }

        float slideIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)((elapsedBeats - extractionLoosenBeat) / ExtractionSlideBeats)));
        float slideOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)((ExtractionTravelBeats - elapsedBeats) / ExtractionSlideBeats)));
        return extractionShiftTarget * slideIn * slideOut;
    }
    private Camera gameCamera;

    public void Prepare(Transform upTooth, Transform downTooth, AudioSource gameplayAudio)
    {
        RefreshBindings();
        if (IsTutorial && tutorialProgressBar == null)
        {
            foreach (Image image in tutorialProgressBackground.GetComponentsInChildren<Image>(true))
            {
                if (string.Equals(image.name.Replace(" ", ""), "ProgressBar(1)", StringComparison.OrdinalIgnoreCase))
                {
                    tutorialProgressBar = image;
                    break;
                }
            }
        }
        gameCamera = Camera.main;
        PrepareArrow(upper, upperArrow, 1f);
        PrepareArrow(lower, lowerArrow, -1f);
        RegisterWheel(upper, upTooth, -1);
        RegisterWheel(lower, downTooth, 1);
        UpperBeatOffset = GetBeatOffset(upper);
        LowerBeatOffset = GetBeatOffset(lower);
        if (IsTutorial)
        {
            SetTutorialOrder(upper, UpperBeatOffset);
            SetTutorialOrder(lower, LowerBeatOffset);
        }
        upper.HoldAudio = CreateLaneAudio(gameplayAudio, true, 0f, 1f);
        lower.HoldAudio = CreateLaneAudio(gameplayAudio, true, 0f, 1f);
        upper.CueAudio = CreateLaneAudio(gameplayAudio, false, -0.15f, 1.13f);
        lower.CueAudio = CreateLaneAudio(gameplayAudio, false, 0.15f, 0.9f);
        extractionGuideAudio = CreateLaneAudio(gameplayAudio, false, 0f, 1f);
        xRayLowerPosition = extractionXRay.anchoredPosition;
        extractionImageRestScale = extractionToothImage.rectTransform.localScale;
        extractionImageCenter = extractionToothImage.rectTransform.anchoredPosition;
        extractionImageFit = extractionToothImage.rectTransform.sizeDelta;
        if (extractionXRayUp == null)
        {
            foreach (RectTransform candidate in extractionPanel.transform.parent.GetComponentsInChildren<RectTransform>(true))
            {
                if (string.Equals(candidate.name.Replace(" ", "").Replace("-", ""), "xrayup", StringComparison.OrdinalIgnoreCase))
                {
                    extractionXRayUp = candidate;
                    break;
                }
            }
        }
        if (extractionXRayUp != null)
        {
            foreach (Image candidate in extractionXRayUp.GetComponentsInChildren<Image>(true))
            {
                if (candidate.name.Replace(" ", "").StartsWith("toothExtraction", StringComparison.OrdinalIgnoreCase))
                {
                    upperExtractionTooth = candidate;
                    upperExtractionCenter = candidate.rectTransform.anchoredPosition;
                    upperExtractionFit = candidate.rectTransform.sizeDelta;
                    break;
                }
            }
            upperExtractionArt = extractionCueArt.FindOrConfigureFor(extractionXRayUp);
            extractionXRayUp.gameObject.SetActive(false);
        }
        extractionPanelRestScale = extractionPanel.transform.localScale;
        extractionPanel.SetActive(false);
    }

    public void SetEffectsVolume(float volume)
    {
        upper.CueAudio.volume = volume;
        lower.CueAudio.volume = volume;
        extractionGuideAudio.volume = volume;
        upper.HoldAudio.volume = volume * (upper.HoldAudio.clip == sustainLoop ? 0.35f : 0.24f);
        lower.HoldAudio.volume = volume * (lower.HoldAudio.clip == sustainLoop ? 0.35f : 0.24f);
    }

    private static void PrepareArrow(Lane lane, Transform arrow, float direction)
    {
        lane.Arrow = arrow;
        lane.ArrowRest = arrow.position;
        lane.PushDirection = direction;
    }

    private static double GetBeatOffset(Lane lane)
    {
        if (lane.Targets.Count == 0)
            return 0.0;

        double start = lane.Targets[0].FirstStart;
        return start - Math.Round(start);
    }

    private void OnValidate() => RefreshBindings();

    private void RefreshBindings()
    {
        upperBinding = ParseKey(upperKey);
        lowerBinding = ParseKey(lowerKey);
        if (lowerBinding == upperBinding)
            lowerBinding = KeyCode.None;
    }

    private static KeyCode ParseKey(string text)
    {
        string keyName = text?.Trim();
        if (string.IsNullOrEmpty(keyName))
            return KeyCode.None;
        if (keyName.Length == 1 && keyName[0] >= '0' && keyName[0] <= '9')
            keyName = "Alpha" + keyName;

        return Enum.TryParse(keyName, true, out KeyCode key) &&
            Enum.IsDefined(typeof(KeyCode), key) && key != KeyCode.Escape
            ? key
            : KeyCode.None;
    }

    private AudioSource CreateLaneAudio(AudioSource gameplayAudio, bool loop, float pan, float pitch)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.panStereo = pan;
        source.pitch = pitch;
        source.outputAudioMixerGroup = gameplayAudio.outputAudioMixerGroup;
        return source;
    }

    private void RegisterWheel(Lane lane, Transform wheel, int direction)
    {
        int toothCount = wheel.childCount;
        Vector2 origin = wheel.position;
        Vector2 lineCenter = lane.ArrowRest;
        Vector2 normal = lane.Arrow.right;
        Vector2 tangent = lane.Arrow.up;
        float distance = Vector2.Dot(lineCenter - origin, normal);
        float side = Vector2.Dot(lineCenter - origin, tangent) < 0 ? -1f : 1f;

        foreach (Transform child in wheel)
        {
            if (!child.TryGetComponent(out ToothDecay tooth))
                continue;

            if (IsTutorial)
                tooth.SetTutorialCondition(ToothSpriteCatalog.Condition.Normal);
            tooth.ApplyConfiguredSprite();

            BoxCollider box = child.GetComponent<BoxCollider>();
            Vector2 baseline = (Vector2)child.TransformPoint(box.center) - origin;
            if (baseline.magnitude <= Mathf.Abs(distance))
                continue;

            float centerAngle = CrossingAngle(baseline, distance, side, normal, tangent);
            float firstOffset = 0f;
            float lastOffset = 0f;
            Vector3 half = box.size * 0.5f;
            for (int x = -1; x <= 1; x += 2)
            {
                for (int y = -1; y <= 1; y += 2)
                {
                    Vector3 corner = box.center + new Vector3(x * half.x, y * half.y, 0f);
                    Vector2 edge = (Vector2)child.TransformPoint(corner) - origin;
                    if (edge.magnitude <= Mathf.Abs(distance))
                        continue;

                    float angle = CrossingAngle(edge, distance, side, normal, tangent);
                    float offset = Mathf.DeltaAngle(centerAngle, angle) * direction * toothCount / 360f;
                    firstOffset = Mathf.Min(firstOffset, offset);
                    lastOffset = Mathf.Max(lastOffset, offset);
                }
            }

            float centerPhase = Mathf.Repeat(centerAngle * direction * toothCount / 360f, toothCount);
            double colliderDuration = lastOffset - firstOffset;
            // A box can overlap the next tooth's box. Keep each timing window in its own beat.
            double duration = Math.Min(colliderDuration, 1.0);
            double firstStart = centerPhase + firstOffset + (colliderDuration - duration) * 0.5;
            if (duration > 0)
                lane.Targets.Add(new Target { Tooth = tooth, FirstStart = firstStart, Duration = duration, ToothCount = toothCount });
        }
    }

    private static float CrossingAngle(Vector2 baseline, float distance, float side, Vector2 normal, Vector2 tangent)
    {
        float alongLine = Mathf.Sqrt(baseline.sqrMagnitude - distance * distance);
        return Vector2.SignedAngle(baseline, distance * normal + side * alongLine * tangent);
    }

    private static double TutorialArrival(Target target, double beatOffset)
    {
        double arrival = target.FirstStart - beatOffset;
        return arrival - Math.Floor(arrival / target.ToothCount) * target.ToothCount;
    }

    private static void SetTutorialOrder(Lane lane, double beatOffset)
    {
        var ordered = new List<Target>(lane.Targets);
        ordered.Sort((a, b) => TutorialArrival(a, beatOffset).CompareTo(TutorialArrival(b, beatOffset)));
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].TutorialOrder = i;
    }

    private void SetTutorialLane(Lane lane)
    {
        bool fromUpper = lane == upper;
        ToothSpriteCatalog.Condition lessonCondition = ToothSpriteCatalog.Condition.Treatment;
        if (tutorialStage == TutorialStage.Extraction)
            lessonCondition = ToothSpriteCatalog.Condition.Extraction;
        else if (tutorialStage == TutorialStage.LowerSustain || tutorialStage == TutorialStage.UpperSustain)
            lessonCondition = ToothSpriteCatalog.Condition.Sustain;

        foreach (Target target in lane.Targets)
        {
            int index = target.TutorialOrder;
            bool single = index % 4 == 3;
            bool pair = index >= 3 && (index - 3) % 4 < 2;
            bool selected;
            switch (tutorialStage)
            {
                case TutorialStage.LowerTreatment:
                case TutorialStage.Extraction:
                case TutorialStage.LowerSustain: selected = !fromUpper && single; break;
                case TutorialStage.UpperTreatment:
                case TutorialStage.UpperSustain: selected = fromUpper && single; break;
                case TutorialStage.LowerPairs: selected = !fromUpper && pair; break;
                case TutorialStage.UpperPairs: selected = fromUpper && pair; break;
                case TutorialStage.Alternating: selected = index % 8 == (fromUpper ? 7 : 3); break;
                default: selected = false; break;
            }
            target.Tooth.SetTutorialCondition(selected ? lessonCondition : ToothSpriteCatalog.Condition.Normal);
        }
    }

    private void UpdateTutorialProgress()
    {
        if (tutorialProgressBar != null)
            tutorialProgressBar.fillAmount = (float)tutorialCorrect / (IsSalivaTutorial ? SalivaTutorialGoal : TutorialGoal);
    }

    private void RecordTutorialSuccess()
    {
        if (!IsTutorial || tutorialCorrect >= TutorialGoal)
            return;

        tutorialCorrect++;
        UpdateTutorialProgress();
    }

    public void PlaySalivaToolFeedback() => visualFeedback?.PlayTool(TreatmentVisualFeedback.Tool.SalivaInjection);

    public void RecordSalivaTutorialSuccess()
    {
        if (!IsSalivaTutorial || tutorialCorrect >= SalivaTutorialGoal)
            return;

        tutorialCorrect++;
        UpdateTutorialProgress();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public bool TrySkipTutorialStage()
    {
        if (!IsTutorial || tutorialStage == TutorialStage.Complete ||
            (tutorialStage == TutorialStage.Extraction && tutorialCorrect == TutorialGoal))
            return false;

        EndFocus();
        CancelHold();
        ClearLaneCues(upper);
        ClearLaneCues(lower);
        return true;
    }
#endif

    public void BeginNextTutorialStage()
    {
        tutorialStage++;
        tutorialCorrect = tutorialStage == TutorialStage.Complete ? TutorialGoal : 0;
        UpdateTutorialProgress();
        SetTutorialLane(lower);
        SetTutorialLane(upper);
        ResetCombo();
        ResetLane(upper, UpperBeatOffset);
        ResetLane(lower, LowerBeatOffset);
    }

    public void ResetRound()
    {
        if (IsTutorial)
        {
            tutorialStage = TutorialStage.LowerTreatment;
            tutorialCorrect = 0;
            UpdateTutorialProgress();
            SetTutorialLane(lower);
            SetTutorialLane(upper);
        }
        Score = 0;
        roundMisses = 0;
        roundResults?.Hide();
        consecutiveMistakes = 0;
        bloodRecoveryRemaining = 0f;
        bloodBeatPhase = -1f;
        bloodLevel = RestingBlood;
        visualFeedback?.ResetFeedback();
        theeFaceSeverity = 0;
        if (theeAnimator != null)
        {
            theeAnimator.ResetTrigger(TheeMiss);
            theeAnimator.ResetTrigger(TheeSevereMiss);
            theeAnimator.SetInteger(TheeFace, 0);
            theeAnimator.Play("Reaction.Normal", 1, 0f);
        }
        UpdateBloodDisplay();
        if (roundLostLabel != null)
            roundLostLabel.gameObject.SetActive(false);
        ResetCombo();
        ready = true;
        EndFocus();
        ResetLane(upper, UpperBeatOffset);
        ResetLane(lower, LowerBeatOffset);
        maximumScore = MaximumLaneScore(upper) + MaximumLaneScore(lower);
    }

    private static int MaximumLaneScore(Lane lane)
    {
        int maximum = 0;
        foreach (var target in lane.Targets)
        {
            var tooth = target.Tooth;
            if (!tooth.NeedsTreatment) continue;
            maximum += tooth.IsExtraction ? (1 + ExtractionTapCount) * PerfectMultiplier :
                tooth.IsSustain ? MaxSustainPoints : TreatmentPoints;
        }
        return maximum;
    }

    private static void ResetLane(Lane lane, double beatOffset)
    {
        CancelLane(lane);
        ResetArrow(lane);
        ClearMissFeedback(lane);
        lane.LastScore = null;
        lane.CurrentGuide = Guide.None;
        foreach (Target target in lane.Targets)
        {
            target.Start = target.FirstStart;
            double arrival = target.FirstStart - beatOffset;
            target.NextFocusBeat = target.Tooth.IsSustain && !target.Tooth.IsExtraction ? arrival : Math.Round(arrival);
            if (target.NextFocusBeat < 0.0 && target.NextFocusBeat >= -SustainEarlyPressBeats)
                target.NextFocusBeat = 0.0;
            target.LastExtractionWarningBeat = double.NegativeInfinity;
            target.Warned = false;
            target.Started = false;
            target.Treated = false;
            target.Tooth.RestoreTooth();
            target.Tooth.ClearWarning();
        }
    }

    public void CancelHold()
    {
        if (HasFocusedTooth && !focusedTarget.Tooth.IsExtraction && focusedLane.Holding)
            sustainAttempted = false;
        CancelLane(upper);
        CancelLane(lower);
        ResetArrow(upper);
        ResetArrow(lower);
        ClearMissFeedback(upper);
        ClearMissFeedback(lower);
    }

    private static void ResetArrow(Lane lane)
    {
        lane.ArrowTapRemaining = 0f;
        if (lane.Arrow != null)
            lane.Arrow.position = lane.ArrowRest;
    }

    private static void CancelLane(Lane lane)
    {
        lane.Holding = false;
        if (lane.HeldTarget != null && lane.HeldTarget.Tooth != null)
            lane.HeldTarget.Tooth.ClearPressFeedback();
        lane.HeldTarget = null;
        lane.EarlyFocusPress = null;
        if (lane.HoldAudio != null)
            lane.HoldAudio.Stop();
    }

    public bool TryBeginFocus(double previousBeat, double nextBeat, AudioSource audioSource, out double startBeat)
    {
        startBeat = nextBeat;
        if (IsTutorial && tutorialStage == TutorialStage.Complete)
            return false;
        Target next = null;
        Lane lane = null;
        FindFocus(upper, previousBeat, ref startBeat, ref next, ref lane);
        FindFocus(lower, previousBeat, ref startBeat, ref next, ref lane);
        if (next == null)
            return false;

        KeyCode key = lane == upper ? upperBinding : lowerBinding;
        double bufferedInputBeat = lane.EarlyFocusInputBeat;
        bool preparedPress = key != KeyCode.None && lane.EarlyFocusPress == next &&
            lane.EarlyFocusKey == key && (Input.GetKey(key) || (!next.Tooth.IsExtraction && Input.GetKeyUp(key)));

        CancelHold();
        ClearLaneCues(upper);
        ClearLaneCues(lower);
        focusedTarget = next;
        focusedLane = lane;
        sustainEndPlayed = false;
        sustainAttempted = false;
        sustainComboPending = false;
        sustainComboJudged = false;
        focusComboBroken = false;
        next.NextFocusBeat = startBeat + next.ToothCount;
        next.Warned = false;
        next.Tooth.Prepare(glintSprite);
        if (next.Tooth.IsExtraction)
        {
            extractionLoosened = false;
            extractionFailed = false;
            extractionMissReason = string.Empty;
            extractionShiftCaptured = false;
            extractionGuideScheduled = false;
            extractionHits = 0;
            extractionPerfectHits = 0;
            extractionPerfectEntry = false;
            extractionScored = false;
            extractionTapIndex = 0;
            extractionElapsedBeats = 0.0;
            if (preparedPress)
                LoosenTooth(0.0, bufferedInputBeat, audioSource.volume);
        }
        else
        {
            PlayLaneSound(lane, sustainStart, audioSource.volume);
            if (preparedPress)
            {
                BeginHold(lane, key, next, bufferedInputBeat, audioSource, true);
                sustainAttempted = true;
            }
        }
        return true;
    }

    private static void FindFocus(Lane lane, double previousBeat, ref double startBeat,
        ref Target next, ref Lane nextLane)
    {
        foreach (Target target in lane.Targets)
        {
            if (!target.Tooth.NeedsTreatment || !target.Tooth.IsFocused || target.Treated)
                continue;

            if (target.NextFocusBeat < previousBeat)
                target.NextFocusBeat += Math.Ceiling((previousBeat - target.NextFocusBeat) /
                    target.ToothCount) * target.ToothCount;

            if (target.NextFocusBeat <= startBeat &&
                (next == null || target.NextFocusBeat < startBeat))
            {
                startBeat = target.NextFocusBeat;
                next = target;
                nextLane = lane;
            }
        }
    }

    private static void ClearLaneCues(Lane lane)
    {
        lane.CurrentGuide = Guide.None;
        foreach (Target target in lane.Targets)
        {
            if (target.Warned)
                target.Tooth.ClearWarning();
            target.Warned = false;
        }
    }

    public void AdvanceFocus(double elapsedBeats, double upperProgress, double lowerProgress,
        double focusStartTime, double beatsPerSecond, AudioSource audioSource)
    {
        Lane lane = focusedLane;
        HandleOtherLane(lane, upperProgress, lowerProgress, audioSource);
        if (RoundLost)
            return;
        if (focusedTarget.Tooth.IsExtraction)
        {
            AdvanceExtraction(lane, elapsedBeats, focusStartTime, beatsPerSecond, audioSource);
            return;
        }

        KeyCode key = lane == upper ? upperBinding : lowerBinding;
        bool pressed = key != KeyCode.None && Input.GetKeyDown(key);
        bool released = key != KeyCode.None && Input.GetKeyUp(key);
        if (elapsedBeats >= SustainBeats && !sustainEndPlayed)
        {
            PlayLaneSound(lane, sustainEnd, audioSource.volume);
            sustainEndPlayed = true;
        }

        if (pressed && !sustainAttempted && elapsedBeats < SustainBeats)
        {
            BeginHold(lane, key, focusedTarget, elapsedBeats, audioSource, true);
            sustainAttempted = true;
        }
        else if (pressed && !lane.Holding)
        {
            StartWrongBeat(lane, lane == upper ? upperProgress : lowerProgress, audioSource);
            BeginHold(lane, key, null, elapsedBeats, audioSource, true);
        }

        if (lane.Holding && (released || lane.HeldKey != key || elapsedBeats >= SustainBeats + SustainReleaseGrace))
            FinishSustainHold(lane, elapsedBeats, released);

        if (elapsedBeats >= SustainBeats && sustainComboPending)
        {
            sustainComboPending = false;
            RecordTutorialSuccess();
            if (!focusComboBroken)
                AddCombo(2);
        }
        if (elapsedBeats >= SustainBeats + SustainReleaseGrace && !sustainComboJudged)
        {
            sustainComboJudged = true;
            RecordMistake();
        }

        if (focusedTarget.Tooth != null && !focusedTarget.Treated)
            focusedTarget.Tooth.ShowSustain((float)Math.Min(elapsedBeats, SustainBeats), lane.Holding);

        lane.CurrentGuide = elapsedBeats < SustainBeats ? Guide.SustainHold : Guide.SustainRelease;
        lane.HoldRemaining = Mathf.Clamp01(1f - (float)(elapsedBeats / SustainBeats));
        UpdatePressFeedback(lane);
    }

    private void HandleOtherLane(Lane lane, double upperProgress, double lowerProgress, AudioSource audioSource)
    {
        Lane other = lane == upper ? lower : upper;
        KeyCode otherKey = other == upper ? upperBinding : lowerBinding;
        if (otherKey != KeyCode.None && (!focusedTarget.Tooth.IsExtraction || otherKey != KeyCode.Space) && Input.GetKeyDown(otherKey))
        {
            double otherProgress = other == upper ? upperProgress : lowerProgress;
            StartWrongBeat(other, otherProgress, audioSource);
            BeginHold(other, otherKey, null, otherProgress, audioSource);
        }
        if (other.Holding && (otherKey != other.HeldKey || !Input.GetKey(otherKey)))
            CancelLane(other);
        UpdatePressFeedback(other);
    }

    private void AdvanceExtraction(Lane lane, double elapsedBeats, double focusStartTime,
        double beatsPerSecond, AudioSource audioSource)
    {
        KeyCode key = lane == upper ? upperBinding : lowerBinding;
        bool entryPressed = key != KeyCode.None && Input.GetKeyDown(key);
        bool spacePressed = Input.GetKeyDown(KeyCode.Space);
        extractionElapsedBeats = elapsedBeats;

        if (!extractionLoosened)
        {
            lane.CurrentGuide = Guide.ExtractionReady;
            if (entryPressed && elapsedBeats < ExtractionEntryBeats)
                LoosenTooth(elapsedBeats, elapsedBeats, audioSource.volume);
            else if (elapsedBeats >= ExtractionEntryBeats)
            {
                if (!extractionFailed)
                    RecordMistake();
                FailExtraction($"Press {key} on beat 1, 2 or 3");
                lane.CurrentGuide = Guide.ExtractionMiss;
                lane.LastScore = 0.0;
            }
        }

        if (extractionLoosened)
        {
            lane.CurrentGuide = elapsedBeats < ExtractionResponseBeat - ExtractionTapTolerance
                ? Guide.ExtractionListen : Guide.ExtractionTap;
            if (!extractionGuideScheduled && extractionGuide != null)
            {
                double guideBeat = Math.Max(ExtractionGuideBeat, Math.Ceiling(extractionLoosenBeat + 0.20));
                double guideTime = focusStartTime + guideBeat / beatsPerSecond;
                extractionGuideAudio.clip = extractionGuide;
                extractionGuideAudio.pitch = (float)(beatsPerSecond / GuideRecordingBeatsPerSecond);
                extractionGuideAudio.volume = audioSource.volume;
                extractionGuideAudio.PlayScheduled(guideTime);
                extractionGuideAudio.SetScheduledEndTime(guideTime + ExtractionStepBeats / beatsPerSecond);
                extractionGuideScheduled = true;
            }

            while (extractionTapIndex < ExtractionTapCount &&
                elapsedBeats > ExtractionResponseBeat + extractionTapIndex * ExtractionTapSpacing + ExtractionTapTolerance)
            {
                FailExtraction($"Space {extractionTapIndex + 1}/3 was late or missing");
                extractionTapIndex++;
            }

            if (spacePressed && extractionTapIndex < ExtractionTapCount)
            {
                lane.ArrowTapRemaining = 0.085f;
                double expectedTap = ExtractionResponseBeat + extractionTapIndex * ExtractionTapSpacing;
                if (Math.Abs(elapsedBeats - expectedTap) <= ExtractionTapTolerance)
                {
                    HitExtractionTap(elapsedBeats, expectedTap, audioSource.volume);
                    extractionTapIndex++;
                }
                else
                    StartWrongBeat(lane, focusedTarget.FirstStart, audioSource);
            }

            if (!extractionScored && elapsedBeats >= ExtractionResultBeat)
                ScoreExtraction(audioSource.volume);
        }

        if (focusedTarget.Treated)
            lane.CurrentGuide = Guide.ExtractionSuccess;
        else if (extractionFailed && (extractionScored || elapsedBeats >= FocusDurationBeats))
            lane.CurrentGuide = Guide.ExtractionMiss;

        if (!focusedTarget.Tooth.IsRemoved)
        {
            double liftAge = Math.Max(0.0, elapsedBeats - extractionLoosenBeat);
            double wobbleAge = Math.Max(0.0, elapsedBeats - lastExtractionHit);
            focusedTarget.Tooth.ShowExtraction((float)liftAge, (float)wobbleAge, extractionLoosened,
                extractionHits, -lane.PushDirection);
        }

        UpdatePressFeedback(lane);
    }

    private void FailExtraction(string reason)
    {
        if (extractionFailed)
            return;

        extractionFailed = true;
        extractionMissReason = reason;
        ResetCombo();
    }

    private void LoosenTooth(double elapsedBeats, double inputBeat, float volume)
    {
        consecutiveMistakes = 0;
        extractionLoosened = true;
        extractionLoosenBeat = elapsedBeats;
        double entryBeat = Math.Min(ExtractionEntryBeats - 1.0, Math.Max(0.0, Math.Round(inputBeat)));
        extractionPerfectEntry = Math.Abs(inputBeat - entryBeat) <= PerfectGrace;
        bool fromUpper = focusedLane == upper;
        useUpperExtraction = fromUpper && upperExtractionTooth != null;
        activeExtractionArt = useUpperExtraction ? upperExtractionArt : extractionCueArt;
        if (activeExtractionArt != null)
            activeExtractionArt.ResetCues();

        extractionXRay.gameObject.SetActive(!useUpperExtraction);
        if (!useUpperExtraction)
        {
            extractionXRay.anchoredPosition = new Vector2(xRayLowerPosition.x,
                fromUpper ? -xRayLowerPosition.y : xRayLowerPosition.y);
            extractionToothImage.rectTransform.localScale = new Vector3(extractionImageRestScale.x,
                extractionImageRestScale.y * (fromUpper ? -1f : 1f), extractionImageRestScale.z);
        }
        FitExtractionImage(focusedTarget.Tooth, useUpperExtraction ? upperExtractionTooth : extractionToothImage,
            useUpperExtraction ? upperExtractionCenter : extractionImageCenter,
            useUpperExtraction ? upperExtractionFit : extractionImageFit, fromUpper && !useUpperExtraction);
        lastExtractionHit = elapsedBeats;
        focusedLane.ArrowTapRemaining = 0.085f;
        PlayLaneSound(focusedLane, extractionLoosen, volume);
    }

    private static void FitExtractionImage(ToothDecay tooth, Image toothImage, Vector2 center,
        Vector2 fitSize, bool flipVertically)
    {
        RectTransform image = toothImage.rectTransform;
        Sprite sprite = tooth.ToothSprite;
        if (sprite == null)
            return;

        Bounds shape = tooth.LocalHitBounds;
        Vector2 visiblePixels = (Vector2)shape.size * sprite.pixelsPerUnit;
        if (visiblePixels.x <= 0f || visiblePixels.y <= 0f)
            return;

        Vector2 toothScale = (Vector2)tooth.transform.localScale;
        Vector2 scaledPixels = Vector2.Scale(visiblePixels, toothScale);
        float fit = Mathf.Min(fitSize.x / scaledPixels.x, fitSize.y / scaledPixels.y);
        Vector2 uiScale = toothScale * fit;
        Vector2 centerPixels = sprite.pivot + (Vector2)shape.center * sprite.pixelsPerUnit;
        toothImage.sprite = sprite;
        image.sizeDelta = Vector2.Scale(sprite.rect.size, uiScale);
        Vector2 centerOffset = Vector2.Scale(centerPixels - sprite.rect.size * 0.5f, uiScale);
        if (flipVertically)
            centerOffset.y = -centerOffset.y;
        image.anchoredPosition = center - centerOffset;
    }

    private void HitExtractionTap(double elapsedBeats, double expectedBeat, float volume)
    {
        consecutiveMistakes = 0;
        extractionHits++;
        if (Math.Abs(elapsedBeats - expectedBeat) <= PerfectGrace)
            extractionPerfectHits++;
        lastExtractionHit = elapsedBeats;
        PlayLaneSound(focusedLane, extractionStrike, volume);
    }

    private void ScoreExtraction(float volume)
    {
        extractionScored = true;
        bool perfect = extractionPerfectEntry && extractionPerfectHits == ExtractionTapCount;
        double earned = (1 + extractionHits) * (perfect ? PerfectMultiplier : 1);
        focusedLane.LastScore = earned;
        Score += earned;

        if (extractionHits == ExtractionTapCount)
        {
            if (!extractionFailed && !focusComboBroken)
                AddCombo(4);
            focusedTarget.Treated = true;
            focusedTarget.Tooth.RemoveTooth();
            visualFeedback?.PlayTool(TreatmentVisualFeedback.Tool.Pilers);
            PlayLaneSound(focusedLane, extractionPop, volume);
            if (IsTutorial && tutorialStage == TutorialStage.Extraction)
                RecordTutorialSuccess();
        }
    }

    private static void PlayLaneSound(Lane lane, AudioClip clip, float volume)
    {
        if (clip == null)
            return;

        lane.CueAudio.volume = volume;
        lane.CueAudio.PlayOneShot(clip);
    }

    public bool FocusFinished(double elapsedBeats)
    {
        return elapsedBeats >= FocusDurationBeats + (focusedTarget.Tooth.IsExtraction ? 0.0 : SustainReleaseGrace);
    }

    public void EndFocus()
    {
        if (!HasFocusedTooth)
            return;

        Lane lane = focusedLane;
        Target target = focusedTarget;
        focusedLane = null;
        focusedTarget = null;

        CancelLane(lane);
        lane.CurrentGuide = Guide.None;
        if (extractionPanel != null)
            extractionPanel.SetActive(false);
        if (extractionXRayUp != null)
            extractionXRayUp.gameObject.SetActive(false);
        if (extractionGuideScheduled && extractionGuideAudio != null)
            extractionGuideAudio.Stop();
        extractionGuideScheduled = false;
        if (target.Tooth != null)
            target.Tooth.ClearWarning();

        if (IsTutorial && tutorialStage == TutorialStage.Extraction && tutorialCorrect == TutorialGoal)
        {
            tutorialStage = TutorialStage.Complete;
            SetTutorialLane(lower);
            foreach (Target remaining in lower.Targets)
                remaining.Tooth.ApplyConfiguredSprite();
        }
    }

    public void SkipNotesDuringFocus(double upperProgress, double lowerProgress)
    {
        SkipUnavailableNotes(upper, upperProgress);
        SkipUnavailableNotes(lower, lowerProgress);
    }

    private void SkipUnavailableNotes(Lane lane, double progress)
    {
        foreach (Target target in lane.Targets)
        {
            if (!target.Tooth.NeedsTreatment || target.Tooth.IsFocused || target.Treated)
                continue;

            double sinceEnd = progress - target.Start - target.Duration;
            if (sinceEnd < 0.0)
                continue;

            target.Start += (Math.Floor(sinceEnd / target.ToothCount) + 1.0) * target.ToothCount;
            target.Warned = false;
            target.Started = false;
            target.Tooth.ClearWarning();
        }
    }

    public void FinishSong()
    {
        ready = false;
        bloodBeatPhase = -1f;
        UpdateBloodDisplay();
        EndFocus();
        CancelHold();
        ClearLaneCues(upper);
        ClearLaneCues(lower);
        if (!IsTutorial) roundResults?.Show(RoundLost, Score, maximumScore, roundMisses);
    }

    public bool IsSalivaWindowQuiet(double wheelProgress, int beats)
    {
        double end = wheelProgress + beats;
        int nearbyTreatments = 0;
        return IsSalivaLaneQuiet(upper, UpperBeatOffset, wheelProgress, end, ref nearbyTreatments) &&
            IsSalivaLaneQuiet(lower, LowerBeatOffset, wheelProgress, end, ref nearbyTreatments);
    }

    private static bool IsSalivaLaneQuiet(Lane lane, double offset, double start, double end, ref int nearbyTreatments)
    {
        foreach (Target target in lane.Targets)
        {
            if (target.Treated || !target.Tooth.NeedsTreatment)
                continue;

            bool focused = target.Tooth.IsFocused;
            double entry = focused ? target.NextFocusBeat : target.Start - offset;
            double earliestRelevant = focused ? start : start - target.Duration;
            if (entry < earliestRelevant)
                entry += Math.Ceiling((earliestRelevant - entry) / target.ToothCount) * target.ToothCount;
            if (entry > end)
                continue;
            if (focused || ++nearbyTreatments > 1)
                return false;
        }
        return true;
    }

    public void Advance(double upperProgress, double lowerProgress, double toothProgress, AudioSource audioSource)
    {
        if (IsSalivaTutorial || (IsTutorial && tutorialStage == TutorialStage.Complete))
            return;

        AdvanceLane(upper, upperBinding, upperProgress, toothProgress, audioSource);
        if (!RoundLost && !TutorialNeedsJawReset)
            AdvanceLane(lower, lowerBinding, lowerProgress, toothProgress, audioSource);
    }

    private void AdvanceLane(Lane lane, KeyCode key, double progress, double toothProgress, AudioSource audioSource)
    {
        if (lane.Holding && lane.HeldKey != key)
            CancelLane(lane);

        bool pressed = key != KeyCode.None && Input.GetKeyDown(key);
        bool released = key != KeyCode.None && Input.GetKeyUp(key);
        if (lane.EarlyFocusKey != key || released)
            lane.EarlyFocusPress = null;

        Target closest = null;
        Target approachingFocus = null;
        double approachingInputBeat = 0.0;
        double closestDistance = double.PositiveInfinity;
        Cue cue = Cue.None;
        lane.CurrentGuide = Guide.None;

        foreach (Target target in lane.Targets)
        {
            if (!target.Tooth.NeedsTreatment || target.Treated)
            {
                if (target.Warned)
                    target.Tooth.ClearWarning();
                continue;
            }

            if (target.Tooth.IsFocused)
            {
                double beatOffset = lane == upper ? UpperBeatOffset : LowerBeatOffset;
                bool extraction = target.Tooth.IsExtraction;
                double untilFocus = extraction ? target.NextFocusBeat + beatOffset - progress :
                    target.NextFocusBeat - toothProgress;
                double grace = extraction ? ExtractionEarlyPressBeats : SustainEarlyPressBeats;
                if (pressed && untilFocus >= 0.0 && untilFocus <= grace &&
                    (approachingFocus == null || untilFocus < -approachingInputBeat))
                {
                    approachingFocus = target;
                    approachingInputBeat = -untilFocus;
                }

                double warningLead = extraction ? ExtractionWarningLead : WarningBeats;
                if (untilFocus >= 0.0 && untilFocus <= warningLead)
                {
                    target.Tooth.Prepare(glintSprite);
                    if (extraction)
                    {
                        target.Tooth.ShowExtraction(0f, 0f, false, 0, 0f);
                        if (target.LastExtractionWarningBeat != target.NextFocusBeat)
                        {
                            target.LastExtractionWarningBeat = target.NextFocusBeat;
                            PlayLaneSound(lane, extractionWarning, audioSource.volume);
                        }
                        if (lane.CurrentGuide == Guide.None || lane.CurrentGuide == Guide.Ready)
                        {
                            lane.CurrentGuide = Guide.ExtractionPreview;
                            lane.ExtractionWarningCount = (int)Math.Ceiling(untilFocus);
                        }
                    }
                    else
                    {
                        target.Tooth.ShowSustain((float)(1.0 - untilFocus), false);
                        if (!target.Warned && cue < Cue.SustainPrepare)
                            cue = Cue.SustainPrepare;
                        if (lane.CurrentGuide == Guide.None || lane.CurrentGuide == Guide.Ready)
                            lane.CurrentGuide = Guide.SustainReady;
                    }

                    target.Warned = true;
                }
                continue;
            }

            double duration = target.Duration;
            double fromStart = progress - target.Start;
            double fromEnd = fromStart - duration;
            if (fromEnd > 0.0)
            {
                RecordMistake();
                if (RoundLost)
                    return;

                target.Start += Math.Ceiling(fromEnd / target.ToothCount) * target.ToothCount;
                target.Warned = false;
                target.Started = false;
                target.Tooth.ClearWarning();
                fromStart = progress - target.Start;
                fromEnd = fromStart - duration;
            }

            if (fromStart >= 0.0 && fromEnd <= 0.0)
            {
                target.Tooth.Prepare(glintSprite);
                target.Tooth.ShowActive();
                if (!target.Started)
                {
                    if (cue < Cue.Start)
                        cue = Cue.Start;
                    target.Started = true;
                    target.Warned = true;
                }
                lane.CurrentGuide = Guide.Press;
            }
            else if (fromStart >= -WarningBeats)
            {
                target.Tooth.Prepare(glintSprite);
                target.Tooth.ShowWarning((float)(1.0 + fromStart / WarningBeats));
                if (!target.Warned)
                {
                    if (cue == Cue.None)
                        cue = Cue.Prepare;
                    target.Warned = true;
                }

                if (lane.CurrentGuide == Guide.None)
                    lane.CurrentGuide = Guide.Ready;
            }

            double distance = Math.Abs(fromStart - duration * 0.5);
            if (pressed && fromStart >= 0.0 && fromEnd <= 0.0 && distance < closestDistance)
            {
                closest = target;
                closestDistance = distance;
            }
        }

        PlayCue(lane, cue, audioSource.volume);
        if (pressed && approachingFocus != null && closest == null)
        {
            lane.EarlyFocusPress = approachingFocus;
            lane.EarlyFocusKey = key;
            lane.EarlyFocusInputBeat = approachingInputBeat;
        }
        else if (pressed)
        {
            if (closest == null)
                StartWrongBeat(lane, progress, audioSource);
            BeginHold(lane, key, closest, progress, audioSource);
            if (closest != null)
            {
                closest.Treated = true;
                closest.Tooth.MarkTreated();
                visualFeedback?.PlayTool(TreatmentVisualFeedback.Tool.Sickle);
                Score += TreatmentPoints;
                lane.LastScore = TreatmentPoints;
                AddCombo(1);
                RecordTutorialSuccess();
            }
        }

        if (released && lane.Holding)
        {
            if (lane.HeldTarget != null)
            {
                AudioClip sound = releaseSound != null ? releaseSound : releaseCue;
                if (sound != null)
                    audioSource.PlayOneShot(sound, 0.45f);
            }
            CancelLane(lane);
        }
        else if (lane.Holding && (key == KeyCode.None || !Input.GetKey(key)))
            CancelLane(lane);

        UpdatePressFeedback(lane);
    }

    public void SetBloodBeat(double songBeat)
    {
        bloodBeatPhase = songBeat < 0.0 ? -1f : (float)(songBeat - Math.Floor(songBeat));
    }

    private void UpdateBloodDisplay()
    {
        float beat = RoundLost ? -1f : bloodBeatPhase;
        float pressurePulse = 0f;
        float heartbeat = 0f;
        if (beat >= 0f)
        {
            pressurePulse = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(beat / 0.35f));
            float secondBeat = Mathf.Clamp01(1f - Mathf.Abs(beat - 0.25f) / 0.09f);
            heartbeat = 0.02f * pressurePulse + 0.01f * Mathf.SmoothStep(0f, 1f, secondBeat);
        }

        if (blood != null)
            blood.fillAmount = Mathf.Clamp01(bloodLevel + heartbeat);
        if (bloodPressure != null)
        {
            Color tint = bloodPressure.color;
            tint.a = consecutiveMistakes == 0 ? 0f : Mathf.Clamp01((15f + (consecutiveMistakes - 1) * 20f + 5f * pressurePulse) / 100f);
            bloodPressure.color = tint;
        }
    }

    private void RecoverBlood(float deltaTime)
    {
        if (!ready || RoundLost || AudioListener.pause || bloodLevel <= RestingBlood)
            return;

        float recoveryTime = Mathf.Max(0f, deltaTime - bloodRecoveryRemaining);
        bloodRecoveryRemaining = Mathf.Max(0f, bloodRecoveryRemaining - deltaTime);
        bloodLevel = Mathf.MoveTowards(bloodLevel, RestingBlood, bloodRecoveryPerSecond * recoveryTime);
    }

    private void UpdateTheeFace()
    {
        if (theeAnimator == null || theeFaceSeverity == 0) return;
        int nextFace = bloodLevel <= RestingBlood + 0.001f ? 0 :
            theeFaceSeverity == 2 && bloodLevel < theeSevereBloodFloor ? 1 : theeFaceSeverity;
        if (nextFace == theeFaceSeverity) return;
        theeFaceSeverity = nextFace;
        theeAnimator.SetInteger(TheeFace, nextFace);
    }

    private void RecordMistake()
    {
        if (RoundLost)
            return;
        ResetCombo();
        if (HasFocusedTooth)
            focusComboBroken = true;
        if (IsTutorial)
            return;

        consecutiveMistakes++;
        roundMisses++;
        visualFeedback?.PlayMiss();
        bloodRecoveryRemaining = bloodRecoveryDelay;
        bloodLevel = RoundLost ? 1f : Mathf.Clamp01(bloodLevel + BloodPerMistake);
        if (theeAnimator != null)
        {
            bool severe = consecutiveMistakes >= SevereMistakeCount;
            theeFaceSeverity = severe ? 2 : 1;
            if (severe)
                theeSevereBloodFloor = Mathf.Max(RestingBlood + 0.001f,
                    Mathf.Min(RestingBlood + 2f * BloodPerMistake, bloodLevel - BloodPerMistake * 0.5f));

            theeAnimator.SetInteger(TheeFace, theeFaceSeverity);
            theeAnimator.ResetTrigger(severe ? TheeMiss : TheeSevereMiss);
            theeAnimator.SetTrigger(severe ? TheeSevereMiss : TheeMiss);
        }
        if (RoundLost && roundResults == null && roundLostLabel != null)
            roundLostLabel.gameObject.SetActive(true);
    }

    private void StartWrongBeat(Lane lane, double progress, AudioSource audioSource)
    {
        RecordMistake();
        ClearMissFeedback(lane);
        double closestDistance = double.PositiveInfinity;
        foreach (Target target in lane.Targets)
        {
            if (target.Tooth == null || target.Tooth.IsRemoved || !target.Tooth.isActiveAndEnabled)
                continue;

            double center = target.FirstStart + target.Duration * 0.5;
            double distance = Math.Abs(Math.IEEERemainder(progress - center, target.ToothCount));
            if (distance < closestDistance)
            {
                closestDistance = distance;
                lane.MissTooth = target.Tooth;
            }
        }

        if (lane.MissTooth != null)
            lane.MissTooth.Prepare(glintSprite);
        lane.MissElapsed = 0f;
        PlayLaneSound(lane, wrongBeatSound, audioSource.volume);
    }

    private static void ClearMissFeedback(Lane lane)
    {
        if (lane.MissTooth != null)
            lane.MissTooth.ShowMissFeedback(0f);
        lane.MissTooth = null;
    }

    private static void UpdateMissFeedback(Lane lane, float delta)
    {
        if (lane.MissTooth == null)
            return;

        float pulse = lane.MissElapsed * lane.CueAudio.pitch / MissPulseSeconds;
        if (pulse >= MissPulses)
        {
            ClearMissFeedback(lane);
            return;
        }

        float vibration = Mathf.Sin(pulse * Mathf.PI * 2f) * (1f - pulse / MissPulses);
        lane.MissTooth.ShowMissFeedback(0.105f * vibration);
        lane.MissElapsed += delta;
    }

    private void UpdatePressFeedback(Lane lane, bool holdsArrow = false)
    {
        float delta = Time.unscaledDeltaTime;
        UpdateMissFeedback(lane, delta);
        Vector3 arrowGoal = lane.ArrowRest;
        if (lane.Holding || holdsArrow || lane.ArrowTapRemaining > 0f)
            arrowGoal.y += lane.PushDirection * arrowTravel;
        lane.ArrowTapRemaining = Mathf.Max(0f, lane.ArrowTapRemaining - delta);
        if (lane.Holding)
        {
            if (lane.HeldTarget != null)
            {
                float elapsed = lane.PressAnimationTime;
                float push = 1f - Mathf.Exp(-34f * (elapsed + delta));
                float shake = 0.055f * Mathf.Sin(elapsed * 72f) * Mathf.Exp(-17f * elapsed);
                lane.HeldTarget.Tooth.ShowPressFeedback(
                    new Vector3(shake, lane.PushDirection * toothTravel * push, 0f));
            }
            lane.PressAnimationTime += delta;
        }

        lane.Arrow.position = Vector3.Lerp(lane.Arrow.position, arrowGoal, 1f - Mathf.Exp(-42f * delta));
    }

    private void PlayCue(Lane lane, Cue cue, float volume)
    {
        AudioClip clip;
        switch (cue)
        {
            case Cue.Prepare: clip = warningSound; break;
            case Cue.SustainPrepare: clip = sustainWarning; break;
            case Cue.Start: clip = startCue; break;
            default: return;
        }

        if (clip != null)
        {
            lane.CueAudio.volume = volume;
            lane.CueAudio.PlayOneShot(clip);
        }
    }

    private void BeginHold(Lane lane, KeyCode key, Target target, double pressedAt, AudioSource audioSource,
        bool isSustain = false)
    {
        lane.Holding = true;
        lane.HeldKey = key;
        lane.PressAnimationTime = 0f;
        lane.PressedAt = pressedAt;
        lane.HeldTarget = target;
        if (target != null)
        {
            lane.TargetStart = isSustain ? 0.0 : target.Start;
            lane.TargetEnd = isSustain ? SustainBeats : target.Start + target.Duration;
        }

        if (target == null)
            return;

        consecutiveMistakes = 0;
        if (!isSustain && pressSound != null)
            audioSource.PlayOneShot(pressSound, 0.45f);
        AudioClip loop = isSustain ? sustainLoop : holdSound;
        if (loop != null)
        {
            lane.HoldAudio.clip = loop;
            lane.HoldAudio.volume = audioSource.volume * (isSustain ? 0.35f : 0.24f);
            lane.HoldAudio.Play();
        }
    }

    private void FinishSustainHold(Lane lane, double releasedAt, bool released)
    {
        double earned = 0.0;
        Target target = lane.HeldTarget;
        if (target != null && target.Tooth.NeedsTreatment)
        {
            double targetEnd = lane.TargetEnd;
            double scoredPress = SnapNear(lane.PressedAt, lane.TargetStart);
            double scoredRelease = SnapNear(releasedAt, targetEnd);
            double overlap = Math.Max(0.0, Math.Min(scoredRelease, targetEnd) - Math.Max(scoredPress, lane.TargetStart));
            double total = Math.Max(scoredRelease, targetEnd) - Math.Min(scoredPress, lane.TargetStart);
            double accuracy = overlap / total;
            bool perfect = scoredPress == lane.TargetStart && scoredRelease == targetEnd;
            earned = perfect ? MaxSustainPoints : Math.Round(accuracy * 2.0, 2, MidpointRounding.AwayFromZero);

            bool completed = released && overlap > 0.0 && releasedAt > lane.PressedAt &&
                lane.PressedAt >= -SustainEarlyPressBeats && lane.PressedAt < targetEnd &&
                Math.Abs(releasedAt - targetEnd) <= SustainReleaseGrace;
            if (completed)
                earned = Math.Max(0.01, earned);
            bool canRetry = released && !completed && releasedAt < targetEnd - SustainReleaseGrace;
            if (canRetry)
                earned = 0.0;
            if (earned > 0 && (!IsTutorial || completed))
            {
                target.Treated = true;
                target.Tooth.MarkTreated();
                Score += earned;
            }

            sustainAttempted = !canRetry;
            sustainComboJudged = !canRetry;
            sustainComboPending = completed;
            if (completed) visualFeedback?.PlayTool(TreatmentVisualFeedback.Tool.Drill);
            if (!completed)
                ResetCombo();
        }

        lane.LastScore = earned;
        CancelLane(lane);
    }

    private void AddCombo(int amount)
    {
        Combo += amount;
        if (comboDisplay != null)
            comboDisplay.Show(Combo);
    }

    private void ResetCombo()
    {
        Combo = 0;
        if (comboDisplay != null)
            comboDisplay.Clear();
    }

    private static double SnapNear(double input, double beat)
    {
        return Math.Abs(input - beat) <= PerfectGrace ? beat : input;
    }

    private void OnDisable()
    {
        EndFocus();
        CancelHold();
    }

    private void LateUpdate()
    {
        RecoverBlood(Time.deltaTime);
        UpdateTheeFace();
        UpdateBloodDisplay();
        UpdateExtractionPanel();
        if (debugCanvas == null)
            return;

        debugCanvas.enabled = ready && !AudioListener.pause;
        if (!debugCanvas.enabled)
            return;

        string upperScore = upper.LastScore.HasValue ? $"\\nUpper  +{upper.LastScore.Value:F2}" : "";
        string lowerScore = lower.LastScore.HasValue ? $"\\nLower  +{lower.LastScore.Value:F2}" : "";
        scoreLabel.text = $"Score  {Score:F2}{upperScore}{lowerScore}";

        bool extractionActive = HasFocusedTooth && focusedTarget.Tooth.IsExtraction;
        extractionStateLabel.enabled = extractionActive && showTimingGuide;
        if (extractionStateLabel.enabled)
        {
            string key = focusedLane == upper ? upperKey : lowerKey;
            string input = extractionLoosened ? "Extraction" : $"Press {key}";
            string detail = extractionFailed ? $"\\n{extractionMissReason}" : "";
            extractionStateLabel.text = $"{input}   Space: {extractionHits}/3\\nBeat {Math.Min(ExtractionResultBeat + 1.0, Math.Floor(extractionElapsedBeats) + 1.0):0}/{ExtractionResultBeat + 1.0:0}{detail}";
        }

        UpdateGuide(upper, upperKey, upperGuideLabel, upperHoldBar);
        UpdateGuide(lower, lowerKey, lowerGuideLabel, lowerHoldBar);
        if (IsTutorial)
        {
            bool fromUpper = tutorialStage == TutorialStage.UpperTreatment || tutorialStage == TutorialStage.UpperPairs ||
                tutorialStage == TutorialStage.UpperSustain || tutorialStage == TutorialStage.Complete;
            if (tutorialStage == TutorialStage.Alternating)
                fromUpper = upper.CurrentGuide > lower.CurrentGuide;
            TMP_Text guide = fromUpper ? upperGuideLabel : lowerGuideLabel;
            TMP_Text otherGuide = fromUpper ? lowerGuideLabel : upperGuideLabel;
            otherGuide.enabled = false;
            (fromUpper ? lowerHoldBar : upperHoldBar).enabled = false;

            if (tutorialStage == TutorialStage.Complete || TutorialNeedsJawReset)
            {
                guide.enabled = true;
                guide.text = tutorialStage == TutorialStage.Complete ? "TRAINING COMPLETE" :
                    IsSalivaTutorial ? "2 / 2" : "4 / 4";
            }
            else if (IsSalivaTutorial)
            {
                guide.enabled = true;
                guide.text = "HOLD SPACE";
            }
            else if (!guide.enabled)
            {
                guide.enabled = true;
                guide.text = tutorialStage == TutorialStage.Alternating ? $"{lowerKey}  /  {upperKey}" :
                    tutorialStage == TutorialStage.Extraction ? $"EXTRACTION   {lowerKey}" :
                    fromUpper ? $"UPPER   {upperKey}" : $"LOWER   {lowerKey}";
            }
        }
    }

    private void UpdateExtractionPanel()
    {
        double sinceResult = extractionElapsedBeats - ExtractionResultBeat;
        bool visible = ready && !AudioListener.pause && HasFocusedTooth && focusedTarget.Tooth.IsExtraction &&
            extractionLoosened && sinceResult < ExtractionPanelCloseBeats;
        if (extractionXRayUp != null && extractionXRayUp.gameObject.activeSelf != (visible && useUpperExtraction))
            extractionXRayUp.gameObject.SetActive(visible && useUpperExtraction);
        if (extractionPanel.activeSelf != visible)
            extractionPanel.SetActive(visible);

        if (visible)
        {
            float contraction = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)(sinceResult / ExtractionPanelCloseBeats)));
            float scale = 1f - contraction;
            extractionPanel.transform.localScale = new Vector3(extractionPanelRestScale.x * scale,
                extractionPanelRestScale.y * scale, extractionPanelRestScale.z);
            if (sinceResult < 0.0)
                activeExtractionArt?.Draw(extractionElapsedBeats, ExtractionResponseBeat, ExtractionTapSpacing,
                    ExtractionTapCount, ExtractionTapTolerance, focusedLane.CueAudio);
            else
                activeExtractionArt?.Hide();
        }
        else
        {
            extractionPanel.transform.localScale = extractionPanelRestScale;
            activeExtractionArt?.Hide();
        }
    }

    private Vector2 ScreenToCanvas(Vector2 screen)
    {
        RectTransform root = (RectTransform)debugCanvas.transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
        return local;
    }

    private void UpdateGuide(Lane lane, string key, TMP_Text label, Image holdBar)
    {
        label.enabled = showTimingGuide && lane.CurrentGuide != Guide.None && gameCamera != null;
        holdBar.enabled = label.enabled && lane.CurrentGuide == Guide.SustainHold;
        if (holdBar.enabled)
        {
            holdBar.rectTransform.localScale = new Vector3(lane.HoldRemaining, 1f, 1f);
            holdBar.color = lane.CurrentGuide == Guide.SustainHold
                ? new Color(0.87f, 0.58f, 1f) : new Color(0.27f, 0.95f, 0.68f);
        }
        if (IsTutorial)
        {
            label.rectTransform.localScale = Vector3.one * tutorialGuideScale;
            label.rectTransform.anchoredPosition = Vector2.zero;
        }
        if (!label.enabled)
            return;

        Vector2 anchor = ScreenToCanvas(gameCamera.WorldToScreenPoint(lane.ArrowRest));
        RectTransform root = (RectTransform)debugCanvas.transform;
        float offset = lane.CurrentGuide >= Guide.ExtractionListen ? 160f : 105f;
        float halfWidth = label.rectTransform.rect.width * 0.5f;
        float halfHeight = label.rectTransform.rect.height * 0.5f;
        if (!IsTutorial)
            label.rectTransform.anchoredPosition = new Vector2(
            Mathf.Clamp(anchor.x + offset, root.rect.xMin + halfWidth, root.rect.xMax - halfWidth),
            Mathf.Clamp(anchor.y, root.rect.yMin + halfHeight, root.rect.yMax - halfHeight));

        switch (lane.CurrentGuide)
        {
            case Guide.Ready: label.text = $"READY {key}"; break;
            case Guide.Press: label.text = $"PRESS {key}"; break;
            case Guide.SustainHold: label.text = $"HOLD {key}"; break;
            case Guide.ExtractionReady: label.text = $"OPEN {key}"; break;
            case Guide.SustainRelease: label.text = $"RELEASE {key}"; break;
            case Guide.SustainReady: label.text = $"2 BEATS {key}"; break;
            case Guide.ExtractionPreview: label.text = $"OPEN {key} IN {lane.ExtractionWarningCount}"; break;
            case Guide.ExtractionListen: label.text = "GET READY"; break;
            case Guide.ExtractionTap:
                label.text = $"SPACE {extractionHits}/3";
                break;
            case Guide.ExtractionSuccess:
                label.text = extractionPerfectEntry && extractionPerfectHits == ExtractionTapCount
                    ? "PERFECT  +8.00" : "TOOTH OUT  +4.00";
                break;
            case Guide.ExtractionMiss:
                label.text = extractionScored ? $"+{lane.LastScore.GetValueOrDefault():F2}" : "MISSED";
                break;
        }
    }
}
