using Alchemy.Audio;
using Alchemy.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Button handlers for the Main Menu spellbook.</summary>
public class MainMenuController : MonoBehaviour
{
    [SerializeField] private string playScene = "SampleScene";
    [Tooltip("Leave empty until a practice scene exists.")]
    [SerializeField] private string spellPracticeScene = "";
    [Tooltip("Fallback only: Options opens the SettingsController in this scene when there is one.")]
    [SerializeField] private string optionsScene = "";

    private void Start()
    {
        InputReader.Instance.SetUIMode();
    }

    public void Play()
    {
        AudioManager.Instance.PlayUi("ui_click");
        Load(playScene);
    }

    public void SpellPractice()
    {
        AudioManager.Instance.PlayUi("ui_click");
        Load(spellPracticeScene);
    }

    public void Options()
    {
        AudioManager.Instance.PlayUi("ui_click");
        var settings = FindAnyObjectByType<SettingsController>();
        if (settings != null) settings.Open();
        else Load(optionsScene);
    }

    public void Quit()
    {
        AudioManager.Instance.PlayUi("ui_click");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void Load(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("MainMenuController: no scene assigned for this button yet.");
            return;
        }
        SceneManager.LoadScene(sceneName);
    }
}
