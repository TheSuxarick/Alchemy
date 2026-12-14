using Alchemy.Audio;
using Alchemy.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Alchemy.UI
{
    /// <summary>Button handlers for the Main Menu spellbook.</summary>
    public class MainMenuController : MonoBehaviour
    {
        [SerializeField] private string playScene = "SampleScene";
        [Tooltip("Fallback only: Options opens the SettingsController in this scene when there is one.")]
        [SerializeField] private string optionsScene = "";

        private SettingsController _settings;
        private SaveBookController _saves;

        private void Awake()
        {
            _settings = FindAnyObjectByType<SettingsController>();
            _saves = FindAnyObjectByType<SaveBookController>();
        }

        private void Start()
        {
            InputReader.Instance.SetUIMode();
        }

        /// <summary>New run in the first blank save page; with every page written, opens the save book to pick one.</summary>
        public void Play()
        {
            AudioManager.Instance.PlayUi("ui_click");
            if (_saves == null) _saves = FindAnyObjectByType<SaveBookController>();
            if (_saves == null)
            {
                Load(playScene);
                return;
            }
            if (!_saves.TryStartNewGameInEmptySlot()) _saves.Open();
        }

        /// <summary>Opens the save book on the most recent page.</summary>
        public void Continue()
        {
            AudioManager.Instance.PlayUi("ui_click");
            if (_saves == null) _saves = FindAnyObjectByType<SaveBookController>();
            if (_saves != null) _saves.Open();
        }

        public void Options()
        {
            AudioManager.Instance.PlayUi("ui_click");
            if (_settings == null) _settings = FindAnyObjectByType<SettingsController>();
            if (_settings != null) _settings.Open();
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
}
