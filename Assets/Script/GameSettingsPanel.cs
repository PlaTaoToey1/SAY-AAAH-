using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class GameSettingsPanel : MonoBehaviour
{
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider effectsSlider;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private Button creditsButton;
    [SerializeField] private GameObject settingsContent;
    [SerializeField] private GameObject creditsPanel;
    [SerializeField] private Button creditsCloseButton;

    public bool CreditsOpen => creditsPanel.activeSelf;

    public void Bind(GameMenu menu)
    {
        musicSlider.onValueChanged.AddListener(GameAudioSettings.SetMusic);
        effectsSlider.onValueChanged.AddListener(GameAudioSettings.SetEffects);
        closeButton.onClick.AddListener(menu.CloseCurrentPanel);
        mainMenuButton.onClick.AddListener(menu.ReturnToMainMenu);
        quitButton.onClick.AddListener(menu.Quit);
        creditsButton.onClick.AddListener(OpenCredits);
        creditsCloseButton.onClick.AddListener(menu.CloseCurrentPanel);
    }

    public void Open()
    {
        CloseCredits();
        musicSlider.SetValueWithoutNotify(GameAudioSettings.Music);
        effectsSlider.SetValueWithoutNotify(GameAudioSettings.Effects);
        gameObject.SetActive(true);
        Select(musicSlider.gameObject);
    }

    public void Close()
    {
        CloseCredits();
        gameObject.SetActive(false);
    }

    public void CloseCredits()
    {
        creditsPanel.SetActive(false);
        settingsContent.SetActive(true);
    }

    private void OpenCredits()
    {
        settingsContent.SetActive(false);
        creditsPanel.SetActive(true);
        Select(creditsCloseButton.gameObject);
    }

    private static void Select(GameObject control)
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(control);
    }
}
