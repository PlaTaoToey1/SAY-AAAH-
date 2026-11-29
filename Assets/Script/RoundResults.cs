using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class RoundResults : MonoBehaviour
{
    [System.Serializable]
    private sealed class ResultPanel
    {
        public GameObject root;
        public TMP_Text totalPoint;
        public TMP_Text missPoint;
        public Button restart;
        public Button mainMenu;

        public void Bind(GameMenu menu)
        {
            restart.onClick.AddListener(menu.RestartLevel);
            mainMenu.onClick.AddListener(menu.ReturnToMainMenu);
        }

        public void Show(double points, int maximum, int misses)
        {
            totalPoint.text = $"Point : {points:0.##} / {maximum}";
            missPoint.text = $"Miss : {misses}";
            root.transform.SetAsLastSibling();
            root.SetActive(true);
        }
    }

    [SerializeField] private GameMenu menu;
    [SerializeField] private ResultPanel passed;
    [SerializeField] private ResultPanel failed;

    private void Awake()
    {
        passed.Bind(menu);
        failed.Bind(menu);
        Hide();
    }

    public void Show(bool lost, double points, int maximum, int misses)
    {
        Hide();
        (lost ? failed : passed).Show(points, maximum, misses);
    }

    public void Hide()
    {
        passed.root.SetActive(false);
        failed.root.SetActive(false);
    }
}
