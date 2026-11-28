using System;
using UnityEngine;

public static class GameAudioSettings
{
    private const string MusicKey = "ToothRhythm.MusicVolume";
    private const string EffectsKey = "Audio.EffectsVolume";
    private const float DefaultVolume = 0.65f;

    public static event Action Changed;

    public static float Music => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, DefaultVolume));
    public static float Effects => Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, DefaultVolume));

    public static void SetMusic(float volume) => SetVolume(MusicKey, volume);
    public static void SetEffects(float volume) => SetVolume(EffectsKey, volume);
    public static void Save() => PlayerPrefs.Save();

    private static void SetVolume(string key, float volume)
    {
        PlayerPrefs.SetFloat(key, Mathf.Clamp01(volume));
        Changed?.Invoke();
    }
}
