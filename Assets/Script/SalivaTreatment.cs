using System;
using UnityEngine;

public sealed class SalivaTreatment : MonoBehaviour
{
    private const int WarningBeats = 4;
    private const int RiseBeats = 8;

    [SerializeField] private RectTransform saliva;
    [SerializeField] private GameObject exclamation;
    [SerializeField, Min(1f)] private float risePerBeat = 70f;
    [SerializeField, Min(1f)] private float suctionPerBeat = 70f;

    private Vector2 restPosition;
    private double warningStart;
    private double nextAttempt;
    private double lastBeat;
    private float height;
    private bool active;
    private bool atPeak;
    private bool restPositionCaptured;

    public void ResetTreatment()
    {
        if (!restPositionCaptured && saliva != null)
        {
            restPosition = saliva.anchoredPosition;
            restPositionCaptured = true;
        }
        active = false;
        atPeak = false;
        height = 0f;
        nextAttempt = UnityEngine.Random.Range(12, 25);
        SetArtwork(false, false);
    }

    public void BeginTutorial()
    {
        ResetTreatment();
        nextAttempt = double.NegativeInfinity;
    }

    public bool Step(double songBeat, double wheelProgress, ToothTreatment teeth, bool canSchedule)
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
        }

        double riseElapsed = songBeat - warningStart - WarningBeats;
        float deltaBeats = (float)Math.Max(0.0, songBeat - lastBeat);
        lastBeat = songBeat;
        if (!atPeak && riseElapsed >= 0.0)
        {
            height = Mathf.Min(RiseBeats, 1 + (int)Math.Floor(riseElapsed)) * risePerBeat;
            atPeak = riseElapsed >= RiseBeats;
        }

        if (atPeak && !teeth.HasExtractionFocus && Input.GetKey(KeyCode.Space))
        {
            height = Mathf.MoveTowards(height, 0f, suctionPerBeat * deltaBeats);
            if (height <= 0f)
            {
                active = false;
                atPeak = false;
                nextAttempt = Math.Ceiling(songBeat) + (tutorial ? 2 : UnityEngine.Random.Range(16, 33));
                SetArtwork(false, false);
                return true;
            }
        }

        double warningElapsed = songBeat - warningStart;
        bool flash = warningElapsed >= 0.0 && warningElapsed - Math.Floor(warningElapsed) < 0.55;
        SetArtwork(height > 0f, flash);
        return false;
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
