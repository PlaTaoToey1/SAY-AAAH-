using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ToothTreatment : MonoBehaviour
{
    private const double SustainBeats = 2.0;
    private const double ExtractionBeats = 3.0;
    private const double ExtractionTolerance = 0.14;
    private const double ExtractionGuideBeat = 1.0;
    private const double ExtractionResponseBeat = 2.0;
    private const int ExtractionTapCount = 3;
    private const double ExtractionTapSpacing = 0.25;
    private const double ExtractionTapTolerance = 0.105;
    private const double GuideRecordingBeatsPerSecond = 144.0 / 60.0;
    private const double SustainReleaseGrace = 0.18;
    private const double WarningBeats = 1.0;
    private const float MissPulseSeconds = 0.055f;
    private const int MissPulses = 3;
    private const double PerfectGrace = 0.06;
    private const double ReleaseGuideBeats = 0.24;

    private enum Cue { None, Prepare, SustainPrepare, ExtractionPrepare, Start, Release }
    private enum Guide { None, Ready, Hold, Release, SustainReady, SustainHold, SustainRelease,
        ExtractionReady, ExtractionListen, ExtractionTap, ExtractionSuccess, ExtractionMiss }

    [Header("Tooth Arrows")]
    [SerializeField] private Transform upperArrow;
    [SerializeField] private Transform lowerArrow;
    [SerializeField, Min(0f)] private float arrowTravel = 0.17f;
    [SerializeField, Min(0f)] private float toothTravel = 0.14f;
    [Header("Timing")]
    [SerializeField] private bool showTimingGuide = true;
    [SerializeField, Range(0.25f, 1f)] private float holdBeats = 0.5f;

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
    public double UpperBeatOffset { get; private set; }
    public double LowerBeatOffset { get; private set; }

    private sealed class Target
    {
        public ToothDecay Tooth;
        public double FirstStart;
        public double Start;
        public double NextFocusBeat;
        public double Duration;
        public int ToothCount;
        public bool Warned;
        public bool Started;
        public bool Ended;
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
        public Target HeldTarget;
        public Target EarlyFocusPress;
        public ToothDecay MissTooth;
        public float MissElapsed;
        public KeyCode EarlyFocusKey;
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
    private bool extractionLoosened;
    private bool extractionFailed;
    private bool extractionGuideScheduled;
    private AudioSource extractionGuideAudio;
    private double extractionLoosenBeat;
    private int extractionHits;
    private double lastExtractionHit;
    private bool ready;

    public bool HasFocusedTooth => focusedTarget != null;
    public double FocusDurationBeats => focusedTarget.Tooth.IsExtraction ? ExtractionBeats : SustainBeats;
    public double FocusToothTravel => focusedTarget.Tooth.IsExtraction ? 0.0 : 1.0;
    private GUIStyle scoreStyle;
    private GUIStyle guideStyle;
    private Camera gameCamera;

    public void Prepare(Transform upTooth, Transform downTooth, AudioSource gameplayAudio)
    {
        RefreshBindings();
        gameCamera = Camera.main;
        PrepareArrow(upper, upperArrow, 1f);
        PrepareArrow(lower, lowerArrow, -1f);
        RegisterWheel(upper, upTooth, -1);
        RegisterWheel(lower, downTooth, 1);
        UpperBeatOffset = GetBeatOffset(upper);
        LowerBeatOffset = GetBeatOffset(lower);
        upper.HoldAudio = CreateLaneAudio(gameplayAudio, true, 0f, 1f);
        lower.HoldAudio = CreateLaneAudio(gameplayAudio, true, 0f, 1f);
        upper.CueAudio = CreateLaneAudio(gameplayAudio, false, -0.15f, 1.13f);
        lower.CueAudio = CreateLaneAudio(gameplayAudio, false, 0.15f, 0.9f);
        extractionGuideAudio = CreateLaneAudio(gameplayAudio, false, 0f, 1f);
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

    public void ResetRound()
    {
        Score = 0;
        ready = true;
        EndFocus();
        ResetLane(upper, UpperBeatOffset);
        ResetLane(lower, LowerBeatOffset);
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
            target.NextFocusBeat = Math.Round(target.FirstStart - beatOffset);
            target.Warned = false;
            target.Started = false;
            target.Ended = false;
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
        Target next = null;
        Lane lane = null;
        FindFocus(upper, previousBeat, ref startBeat, ref next, ref lane);
        FindFocus(lower, previousBeat, ref startBeat, ref next, ref lane);
        if (next == null)
            return false;

        KeyCode key = lane == upper ? upperBinding : lowerBinding;
        bool preparedPress = key != KeyCode.None && lane.EarlyFocusPress == next &&
            lane.EarlyFocusKey == key && (next.Tooth.IsExtraction || Input.GetKey(key) || Input.GetKeyUp(key));

        CancelHold();
        ClearLaneCues(upper);
        ClearLaneCues(lower);
        focusedTarget = next;
        focusedLane = lane;
        sustainEndPlayed = false;
        sustainAttempted = false;
        next.NextFocusBeat = startBeat + next.ToothCount;
        next.Warned = false;
        next.Tooth.Prepare(glintSprite);
        if (next.Tooth.IsExtraction)
        {
            extractionLoosened = false;
            extractionFailed = false;
            extractionGuideScheduled = false;
            extractionHits = 0;
            if (preparedPress)
                LoosenTooth(0.0, audioSource.volume);
        }
        else
        {
            PlayLaneSound(lane, sustainStart, audioSource.volume);
            if (preparedPress)
            {
                BeginHold(lane, key, next, 0.0, audioSource, true);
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

        if (lane.Holding && (lane.HeldKey != key || (elapsedBeats >= SustainBeats + SustainReleaseGrace)))
            FinishHold(lane, elapsedBeats, audioSource, true);
        else if (lane.Holding && released)
            FinishHold(lane, elapsedBeats, audioSource, true);

        if (focusedTarget.Tooth != null)
            focusedTarget.Tooth.ShowSustain((float)Math.Min(elapsedBeats, SustainBeats), lane.Holding);

        lane.CurrentGuide = elapsedBeats < SustainBeats ? Guide.SustainHold : Guide.SustainRelease;
        lane.HoldRemaining = Mathf.Clamp01(1f - (float)(elapsedBeats / SustainBeats));
        UpdatePressFeedback(lane);
    }

    private void HandleOtherLane(Lane lane, double upperProgress, double lowerProgress, AudioSource audioSource)
    {
        Lane other = lane == upper ? lower : upper;
        KeyCode otherKey = other == upper ? upperBinding : lowerBinding;
        if (otherKey != KeyCode.None && Input.GetKeyDown(otherKey))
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
        bool pressed = key != KeyCode.None && Input.GetKeyDown(key);
        double progress = focusedTarget.FirstStart;
        if (pressed)
            lane.ArrowTapRemaining = 0.085f;

        if (!extractionLoosened)
        {
            lane.CurrentGuide = Guide.ExtractionReady;
            if (pressed && elapsedBeats <= ExtractionTolerance)
                LoosenTooth(elapsedBeats, audioSource.volume);
            else if (elapsedBeats > ExtractionTolerance)
                extractionFailed = true;
        }

        if (extractionLoosened && !extractionFailed && !focusedTarget.Treated)
        {
            lane.CurrentGuide = elapsedBeats < ExtractionResponseBeat - ExtractionTapTolerance
                ? Guide.ExtractionListen : Guide.ExtractionTap;
            if (!extractionGuideScheduled && extractionGuide != null)
            {
                double guideTime = focusStartTime + ExtractionGuideBeat / beatsPerSecond;
                extractionGuideAudio.clip = extractionGuide;
                extractionGuideAudio.pitch = (float)(beatsPerSecond / GuideRecordingBeatsPerSecond);
                extractionGuideAudio.volume = audioSource.volume;
                extractionGuideAudio.PlayScheduled(guideTime);
                extractionGuideScheduled = true;
            }

            double expectedTap = ExtractionResponseBeat + extractionHits * ExtractionTapSpacing;
            if (elapsedBeats > expectedTap + ExtractionTapTolerance)
                extractionFailed = true;
            else if (pressed && elapsedBeats > ExtractionTolerance)
            {
                if (Math.Abs(elapsedBeats - expectedTap) <= ExtractionTapTolerance)
                    HitExtractionTap(elapsedBeats, audioSource.volume);
                else
                    StartWrongBeat(lane, progress, audioSource);
            }
        }

        if (extractionFailed)
        {
            lane.CurrentGuide = Guide.ExtractionMiss;
            lane.LastScore = 0.0;
            if (pressed)
                StartWrongBeat(lane, progress, audioSource);
        }
        else if (focusedTarget.Treated)
        {
            lane.CurrentGuide = Guide.ExtractionSuccess;
        }

        if (!focusedTarget.Tooth.IsRemoved)
        {
            double liftAge = Math.Max(0.0, elapsedBeats - extractionLoosenBeat);
            double wobbleAge = Math.Max(0.0, elapsedBeats - lastExtractionHit);
            focusedTarget.Tooth.ShowExtraction((float)liftAge, (float)wobbleAge, extractionLoosened, extractionHits);
        }

        UpdatePressFeedback(lane);
    }

    private void LoosenTooth(double elapsedBeats, float volume)
    {
        extractionLoosened = true;
        extractionLoosenBeat = elapsedBeats;
        lastExtractionHit = elapsedBeats;
        focusedLane.ArrowTapRemaining = 0.085f;
        PlayLaneSound(focusedLane, extractionLoosen, volume);
    }

    private void HitExtractionTap(double elapsedBeats, float volume)
    {
        extractionHits++;
        lastExtractionHit = elapsedBeats;
        if (extractionHits < ExtractionTapCount)
        {
            PlayLaneSound(focusedLane, extractionStrike, volume);
            return;
        }

        focusedTarget.Treated = true;
        focusedTarget.Tooth.RemoveTooth();
        focusedLane.LastScore = 1.0;
        Score += 1.0;
        PlayLaneSound(focusedLane, extractionPop, volume);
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

        CancelLane(focusedLane);
        if (extractionGuideScheduled && extractionGuideAudio != null)
        {
            extractionGuideAudio.Stop();
            extractionGuideScheduled = false;
        }
        if (focusedTarget.Tooth != null)
            focusedTarget.Tooth.ClearWarning();
        focusedLane.CurrentGuide = Guide.None;
        focusedTarget = null;
        focusedLane = null;
    }

    public void FinishSong()
    {
        EndFocus();
        CancelHold();
        ClearLaneCues(upper);
        ClearLaneCues(lower);
    }

    public void Advance(double upperProgress, double lowerProgress, AudioSource audioSource)
    {
        AdvanceLane(upper, upperBinding, upperProgress, audioSource);
        AdvanceLane(lower, lowerBinding, lowerProgress, audioSource);
    }

    private void AdvanceLane(Lane lane, KeyCode key, double progress, AudioSource audioSource)
    {
        if (lane.Holding && lane.HeldKey != key)
            CancelLane(lane);

        bool pressed = key != KeyCode.None && Input.GetKeyDown(key);
        bool released = key != KeyCode.None && Input.GetKeyUp(key);
        if (lane.EarlyFocusKey != key ||
            (released && lane.EarlyFocusPress != null && !lane.EarlyFocusPress.Tooth.IsExtraction))
            lane.EarlyFocusPress = null;

        Target closest = null;
        Target approachingFocus = null;
        double closestDistance = 0.25;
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
                double untilFocus = target.NextFocusBeat + beatOffset - progress;
                bool extraction = target.Tooth.IsExtraction;
                double grace = extraction ? ExtractionTolerance : PerfectGrace;
                if (pressed && untilFocus >= 0.0 && untilFocus <= grace)
                    approachingFocus = target;

                if (untilFocus >= 0.0 && untilFocus <= WarningBeats)
                {
                    target.Tooth.Prepare(glintSprite);
                    if (extraction)
                        target.Tooth.ShowExtraction(0f, 0f, false, 0);
                    else
                        target.Tooth.ShowSustain((float)(1.0 - untilFocus), false);
                    Cue focusCue = extraction ? Cue.ExtractionPrepare : Cue.SustainPrepare;
                    if (!target.Warned && cue < focusCue)
                        cue = focusCue;
                    target.Warned = true;
                    if (lane.CurrentGuide == Guide.None || lane.CurrentGuide == Guide.Ready)
                        lane.CurrentGuide = extraction ? Guide.ExtractionReady : Guide.SustainReady;
                }
                continue;
            }

            double duration = Math.Min(target.Duration, holdBeats);
            double fromStart = progress - target.Start;
            double fromEnd = fromStart - duration;
            if (fromEnd > ReleaseGuideBeats)
            {
                target.Start += Math.Ceiling((fromEnd - ReleaseGuideBeats) / target.ToothCount) * target.ToothCount;
                target.Warned = false;
                target.Started = false;
                target.Ended = false;
                target.Tooth.ClearWarning();
                fromStart = progress - target.Start;
                fromEnd = fromStart - duration;
            }

            if (fromEnd >= 0)
            {
                if (!target.Ended)
                {
                    cue = Cue.Release;
                    target.Ended = true;
                    target.Tooth.ClearWarning();
                }

                if (lane.CurrentGuide != Guide.Release)
                    lane.CurrentGuide = Guide.Release;
            }
            else if (fromStart >= 0)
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

                if (lane.CurrentGuide != Guide.Release)
                {
                    lane.CurrentGuide = Guide.Hold;
                    lane.HoldRemaining = (float)(-fromEnd / duration);
                }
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

            double distance = Math.Abs(fromStart);
            if (pressed && distance < closestDistance)
            {
                closest = target;
                closestDistance = distance;
            }
        }

        PlayCue(lane, cue, audioSource.volume);
        if (pressed && approachingFocus != null)
        {
            lane.EarlyFocusPress = approachingFocus;
            lane.EarlyFocusKey = key;
        }
        else if (pressed)
        {
            if (closest == null)
                StartWrongBeat(lane, progress, audioSource);
            BeginHold(lane, key, closest, progress, audioSource);
        }

        if (released && lane.Holding)
            FinishHold(lane, progress, audioSource);
        else if (lane.Holding && (key == KeyCode.None || !Input.GetKey(key)))
            CancelLane(lane);

        UpdatePressFeedback(lane);
    }

    private void StartWrongBeat(Lane lane, double progress, AudioSource audioSource)
    {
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

    private void UpdatePressFeedback(Lane lane)
    {
        float delta = Time.unscaledDeltaTime;
        UpdateMissFeedback(lane, delta);
        Vector3 arrowGoal = lane.ArrowRest;
        if (lane.Holding || lane.ArrowTapRemaining > 0f)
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
            case Cue.ExtractionPrepare: clip = extractionWarning; break;
            case Cue.Start: clip = startCue; break;
            case Cue.Release: clip = releaseCue; break;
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
            lane.TargetEnd = isSustain ? SustainBeats : target.Start + Math.Min(target.Duration, holdBeats);
        }

        if (target == null)
            return;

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

    private void FinishHold(Lane lane, double releasedAt, AudioSource audioSource, bool isSustain = false)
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
            earned = Math.Round(overlap / total, 2, MidpointRounding.AwayFromZero);

            if (earned > 0)
            {
                target.Treated = true;
                target.Tooth.ClearWarning();
                Score += earned;
            }
        }

        lane.LastScore = earned;
        CancelLane(lane);
        if (target != null && !isSustain && releaseSound != null)
            audioSource.PlayOneShot(releaseSound, 0.45f);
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

    private void OnGUI()
    {
        if (!ready)
            return;

        if (scoreStyle == null)
        {
            scoreStyle = new GUIStyle(GUI.skin.label);
            scoreStyle.fontSize = 24;
            scoreStyle.fontStyle = FontStyle.Bold;
            scoreStyle.normal.textColor = Color.white;
        }

        GUI.Label(new Rect(18, 12, 220, 38), $"Score  {Score:F2}", scoreStyle);
        if (upper.LastScore.HasValue)
            GUI.Label(new Rect(18, 42, 220, 38), $"Upper  +{upper.LastScore.Value:F2}", scoreStyle);
        if (lower.LastScore.HasValue)
            GUI.Label(new Rect(18, 72, 220, 38), $"Lower  +{lower.LastScore.Value:F2}", scoreStyle);

        if (showTimingGuide && gameCamera != null)
        {
            if (guideStyle == null)
            {
                guideStyle = new GUIStyle(GUI.skin.label);
                guideStyle.fontSize = 17;
                guideStyle.fontStyle = FontStyle.Bold;
                guideStyle.alignment = TextAnchor.MiddleCenter;
            }

            DrawGuide(upper, upperKey);
            DrawGuide(lower, lowerKey);
        }
    }

    private void DrawGuide(Lane lane, string key)
    {
        if (lane.CurrentGuide == Guide.None)
            return;

        Vector3 screen = gameCamera.WorldToScreenPoint(lane.ArrowRest);
        float x = Mathf.Clamp(screen.x + 19f, 4f, Mathf.Max(4f, Screen.width - 153f));
        float y = Mathf.Clamp(Screen.height - screen.y - 14f, 4f, Mathf.Max(4f, Screen.height - 34f));
        Rect area = new Rect(x, y, 146f, 28f);
        Color previous = GUI.color;
        GUI.color = new Color(0.08f, 0.07f, 0.12f, 0.9f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        if (lane.CurrentGuide == Guide.Hold || lane.CurrentGuide == Guide.SustainHold)
        {
            GUI.color = lane.CurrentGuide == Guide.SustainHold
                ? new Color(0.87f, 0.58f, 1f) : new Color(0.27f, 0.95f, 0.68f);
            GUI.DrawTexture(new Rect(x, y + 26f, area.width * lane.HoldRemaining, 2f), Texture2D.whiteTexture);
        }

        switch (lane.CurrentGuide)
        {
            case Guide.Ready: GUI.color = new Color(1f, 0.82f, 0.44f); GUI.Label(area, $"READY  {key}", guideStyle); break;
            case Guide.Hold: GUI.color = Color.white; GUI.Label(area, $"HOLD  {key}", guideStyle); break;
            case Guide.Release: GUI.color = new Color(0.61f, 1f, 0.86f); GUI.Label(area, $"RELEASE  {key}", guideStyle); break;
            case Guide.SustainReady: GUI.color = new Color(0.88f, 0.69f, 1f); GUI.Label(area, $"2 BEATS  {key}", guideStyle); break;
            case Guide.SustainHold: GUI.color = new Color(0.94f, 0.81f, 1f); GUI.Label(area, $"HOLD  {key}", guideStyle); break;
            case Guide.SustainRelease: GUI.color = new Color(0.94f, 0.81f, 1f); GUI.Label(area, $"RELEASE  {key}", guideStyle); break;
            case Guide.ExtractionReady: GUI.color = new Color(1f, 0.72f, 0.48f); GUI.Label(area, $"LOOSEN  {key}", guideStyle); break;
            case Guide.ExtractionListen: GUI.color = new Color(1f, 0.77f, 0.5f); GUI.Label(area, "LISTEN", guideStyle); break;
            case Guide.ExtractionTap: GUI.color = new Color(1f, 0.83f, 0.55f); GUI.Label(area, $"TAP  {key}  {extractionHits}/3", guideStyle); break;
            case Guide.ExtractionSuccess: GUI.color = new Color(0.6f, 1f, 0.78f); GUI.Label(area, "TOOTH OUT!", guideStyle); break;
            case Guide.ExtractionMiss: GUI.color = new Color(1f, 0.62f, 0.59f); GUI.Label(area, "MISSED", guideStyle); break;
        }

        GUI.color = previous;
    }
}
