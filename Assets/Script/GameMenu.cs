using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class GameMenu : MonoBehaviour
{
    private const string TitleScene = "MainMenu";
    private const string TutorialScene = "Tutorials";
    internal const string GameplayScene = "Level 1";
    private const float WarningHoldSeconds = 7f;
    private const float WarningFadeSeconds = 0.65f;
    private static bool startupWarningSeen;

    [SerializeField] private bool titleScreen;
    [SerializeField] private Button settingsButton;
    [SerializeField] private CanvasGroup startupWarning;
    [SerializeField] private GameSettingsPanel settingsPrefab;
    [SerializeField] private AudioClip startSound;
    [SerializeField, Range(0f, 1f)] private float startVolume = 0.7f;

    private GameSettingsPanel settings;
    private ToothRhythm rhythm;
    private bool sceneChanging;
    private bool startingGame;
    private bool previousListenerPause;
    private bool pausedBySettings;
    private int ignoreStartFrame;
    private bool showingStartupWarning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStartupWarning() => startupWarningSeen = false;

    private void Awake()
    {
        rhythm = GetComponent<ToothRhythm>();
        settings = Instantiate(settingsPrefab);
        settings.name = settingsPrefab.name;
        settings.Bind(this);
        settings.Close();
        settingsButton.onClick.AddListener(OpenSettings);
        ignoreStartFrame = Time.frameCount;
        if (titleScreen && startupWarning != null)
        {
            startupWarning.gameObject.SetActive(!startupWarningSeen);
            if (!startupWarningSeen) StartCoroutine(ShowStartupWarning());
        }
    }

    private IEnumerator ShowStartupWarning()
    {
        showingStartupWarning = true;
        startupWarning.transform.SetAsLastSibling();
        startupWarning.alpha = 1f;
        yield return new WaitForSecondsRealtime(WarningHoldSeconds);

        float end = Time.realtimeSinceStartup + WarningFadeSeconds;
        while (Time.realtimeSinceStartup < end)
        {
            startupWarning.alpha = Mathf.Clamp01((end - Time.realtimeSinceStartup) / WarningFadeSeconds);
            yield return null;
        }

        startupWarning.gameObject.SetActive(false);
        startupWarningSeen = true;
        showingStartupWarning = false;
        ignoreStartFrame = Time.frameCount;
    }

    private void Update()
    {
        if (sceneChanging || startingGame || showingStartupWarning || (rhythm != null && rhythm.IsShowingTutorialDialogue))
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (settings.gameObject.activeSelf)
                CloseCurrentPanel();
            else
                OpenSettings();
            return;
        }

        if (!titleScreen || settings.gameObject.activeSelf || Time.frameCount == ignoreStartFrame || !Input.anyKeyDown)
            return;

        bool clicked = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
        if (clicked && RectTransformUtility.RectangleContainsScreenPoint(
            (RectTransform)settingsButton.transform, Input.mousePosition))
            return;

        startingGame = true;
        ClearSelection();
        StartCoroutine(StartGame());
    }

    private IEnumerator StartGame()
    {
        MenuButtonFeedback.PlaySound(startSound, startVolume);
        if (TryGetComponent(out MenuLogoBite logoBite))
            yield return logoBite.Play();
        LoadScene(TutorialScene);
    }

    public void OpenSettings()
    {
        if (sceneChanging || startingGame || showingStartupWarning || settings.gameObject.activeSelf ||
            (rhythm != null && rhythm.IsShowingTutorialDialogue))
            return;

        if (!titleScreen)
        {
            if (rhythm != null)
            {
                rhythm.CancelCountdown();
                rhythm.CancelActiveInput();
            }
            previousListenerPause = AudioListener.pause;
            pausedBySettings = true;
            AudioListener.pause = true;
        }

        ClearSelection();
        settings.Open();
    }

    public void CloseCurrentPanel()
    {
        if (settings.CreditsOpen)
        {
            settings.CloseCredits();
            ClearSelection();
            return;
        }

        settings.Close();
        if (pausedBySettings && rhythm != null && rhythm.isActiveAndEnabled)
        {
            pausedBySettings = false;
            rhythm.BeginCountdown(previousListenerPause);
        }
        else
            RestoreAudio();
        GameAudioSettings.Save();
        ignoreStartFrame = Time.frameCount;
        ClearSelection();
    }

    public void ReturnToMainMenu() => LoadScene(TitleScene);

    public void RestartLevel() => LoadScene(SceneManager.GetActiveScene().name);

    public void Quit()
    {
        GameAudioSettings.Save();
        RestoreAudio();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void LoadScene(string scene)
    {
        if (sceneChanging)
            return;
        sceneChanging = true;
        GameAudioSettings.Save();
        RestoreAudio();
        SceneManager.LoadScene(scene);
    }

    private void RestoreAudio()
    {
        if (!pausedBySettings)
            return;

        AudioListener.pause = previousListenerPause;
        pausedBySettings = false;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void OnDisable() => RestoreAudio();

    private void OnDestroy()
    {
        if (settingsButton != null)
            settingsButton.onClick.RemoveListener(OpenSettings);
        if (settings != null)
            Destroy(settings.gameObject);
    }
}
