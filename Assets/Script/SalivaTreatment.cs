using System;
using UnityEngine;

public sealed class SalivaTreatment : MonoBehaviour
{
    private const int WarningBeats = 4;
    private const int RiseBeats = 8;

    [SerializeField] private RectTransform saliva;
    [SerializeField] private GameObject exclamation;
    [SerializeField, Min(1f)] private float risePerBeat = 60f;
    [SerializeField, Min(1f)] private float suctionPerBeat = 70f;

    [Header("Sounds")]
    [SerializeField] private AudioClip warningSound;
    [SerializeField] private AudioClip salivaRiseSound;
    [SerializeField] private AudioClip suctionSpaceSound;

    private Vector2 restPosition;
    private double warningStart;
    private double nextAttempt;
    private double lastBeat;
    private float height;
    private bool active;
    private bool suctionStarted;
    private bool restPositionCaptured;
    private bool wasSuctionActive;
    private int lastWarningSoundBeat;
    private int visibleRiseSteps;

    public void ResetTreatment()
    {
        if (!restPositionCaptured && saliva != null)
        {
            restPosition = saliva.anchoredPosition;
            restPositionCaptured = true;
        }
        active = false;
        suctionStarted = false;
        wasSuctionActive = false;
        height = 0f;
        nextAttempt = UnityEngine.Random.Range(12, 25);
        SetArtwork(false, false);
    }

    public void BeginTutorial()
    {
        ResetTreatment();
        nextAttempt = double.NegativeInfinity;
    }

    public bool Step(double songBeat, double wheelProgress, ToothTreatment teeth, bool canSchedule, AudioSource effectsAudio)
    {
        if (saliva == null || exclamation == null || teeth == null)
            return false;

        bool tutorial = teeth.IsSalivaTutorial;
        if (!active)
        {
            if (!canSchedule || (teeth.IsTutorial && !tutorial) || songBeat < nextAttempt)
                return false;

            double startBeat = Math.Ceiling(songBeat);
            double projectedWheel = wheelProgress + startBeat - songBeat;
            if (!tutorial && !teeth.IsSalivaWindowQuiet(projectedWheel, WarningBeats + RiseBeats))
            {
                nextAttempt = startBeat;
                return false;
            }

            active = true;
            warningStart = startBeat;
            lastBeat = songBeat;
            lastWarningSoundBeat = -1;
            visibleRiseSteps = 0;
            suctionStarted = false;
            wasSuctionActive = false;
        }

        double riseElapsed = songBeat - warningStart - WarningBeats;
        float deltaBeats = (float)Math.Max(0.0, songBeat - lastBeat);
        lastBeat = songBeat;
        if (!suctionStarted && visibleRiseSteps < RiseBeats && riseElapsed >= 0.0)
        {
            int step = Mathf.Min(RiseBeats, 1 + (int)Math.Floor(riseElapsed));
            if (step != visibleRiseSteps)
            {
                visibleRiseSteps = step;
                height = step * risePerBeat;
                PlaySound(effectsAudio, salivaRiseSound);
            }
        }

        bool suctionActive = height > 0f && !teeth.HasExtractionFocus && Input.GetKey(KeyCode.Space);
        if (suctionActive && !wasSuctionActive)
            PlaySound(effectsAudio, suctionSpaceSound);
        wasSuctionActive = suctionActive;
        if (suctionActive)
        {
            suctionStarted = true;
            height = Mathf.MoveTowards(height, 0f, suctionPerBeat * deltaBeats);
            if (height <= 0f)
            {
                active = false;
                nextAttempt = Math.Ceiling(songBeat) + (tutorial ? 2 : UnityEngine.Random.Range(16, 33));
                SetArtwork(false, false);
                return true;
            }
        }

        double warningElapsed = songBeat - warningStart;
        int warningBeat = (int)Math.Floor(warningElapsed);
        bool flash = warningBeat >= 0 && warningElapsed - warningBeat < 0.55;
        if (flash && warningBeat != lastWarningSoundBeat)
        {
            lastWarningSoundBeat = warningBeat;
            PlaySound(effectsAudio, warningSound);
        }
        SetArtwork(height > 0f, flash);
        return false;
    }

    private static void PlaySound(AudioSource effectsAudio, AudioClip clip)
    {
        if (effectsAudio != null && clip != null)
            effectsAudio.PlayOneShot(clip);
    }

    private void SetArtwork(bool showSaliva, bool showWarning)
    {
        if (saliva != null)
        {
            saliva.anchoredPosition = restPosition + Vector2.up * height;
            if (saliva.gameObject.activeSelf != showSaliva)
                saliva.gameObject.SetActive(showSaliva);
        }
        if (exclamation != null && exclamation.activeSelf != showWarning)
            exclamation.SetActive(showWarning);
    }
}
