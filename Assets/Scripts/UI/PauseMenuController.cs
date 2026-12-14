using System;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Gameplay;
using Alchemy.Input;
using Alchemy.SpellDrawing;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// In-game pause spellbook. Esc toggles it, freezes gameplay via <see cref="TimeScaleService"/>,
    /// and offers Resume / Options / Main Menu / Quit without direct Time.timeScale writes or cross-menu coupling.
    /// </summary>
    public class PauseMenuController : MonoBehaviour
    {
        [Serializable]
        public struct RuneSprite
        {
            public string spellId;
            public Sprite sprite;
        }

        [Header("Pages")]
        [SerializeField] private GameObject root;
        [SerializeField] private GameObject mainPage;
        [SerializeField] private GameObject optionsPage;
        [SerializeField] private GameObject confirmPage;

        [Header("Loaded spell card")]
        [SerializeField] private Image loadedIcon;
        [SerializeField] private TMP_Text loadedName;
        [SerializeField] private TMP_Text loadedInfo;
        [SerializeField] private Image[] chargePips;
        [SerializeField] private Color pipEmpty = new Color(0.42f, 0.29f, 0.17f, 0.3f);
        [SerializeField] private RuneSprite[] runeSprites;

        [Header("Save")]
        [SerializeField] private SaveBookController saveBook;

        [Header("Confirm page")]
        [SerializeField] private TMP_Text confirmTitle;
        [SerializeField] private TMP_Text confirmLine1;
        [SerializeField] private TMP_Text confirmLine2;
        [SerializeField] private TMP_Text confirmHint;

        [Header("Options page")]
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private TMP_Text volumeValue;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private TMP_Text musicValue;
        [SerializeField] private Toggle fullscreenToggle;

        [Header("Scenes")]
        [SerializeField] private string mainMenuScene = "MainMenu";

        private SpellDrawingController _spells;
        private InputReader _input;
        private bool _paused;
        private bool _confirmingQuit;

        public bool IsPaused => _paused;

        private void Awake()
        {
            _spells = GameplayContext.Current != null && GameplayContext.Current.SpellController != null
                ? GameplayContext.Current.SpellController
                : FindAnyObjectByType<SpellDrawingController>();

            if (volumeSlider != null)
            {
                volumeSlider.SetValueWithoutNotify(AudioListener.volume);
                volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
                UpdateVolumeLabel(AudioListener.volume);
            }
            if (musicSlider != null)
            {
                musicSlider.SetValueWithoutNotify(AudioManager.Instance.MusicVolume);
                musicSlider.onValueChanged.AddListener(OnMusicChanged);
                UpdateMusicLabel(AudioManager.Instance.MusicVolume);
            }
            if (fullscreenToggle != null)
            {
                fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
                fullscreenToggle.onValueChanged.AddListener(OnFullscreenChanged);
            }
            if (root != null) root.SetActive(false);
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.PausePressed += OnPausePressed;
            _input.CancelPressed += OnCancelPressed;
        }

        private void Start()
        {
            if (!TimeScaleService.IsMenuPaused)
            {
                _input?.SetGameplayMode();
            }
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.PausePressed -= OnPausePressed;
                _input.CancelPressed -= OnCancelPressed;
            }
        }

        private void OnDestroy()
        {
            if (_paused)
            {
                _paused = false;
                TimeScaleService.SetMenuPaused(this, false);
                if (!TimeScaleService.IsMenuPaused)
                {
                    _input?.SetGameplayMode();
                }
            }
        }

        private void OnPausePressed()
        {
            if (_paused || TimeScaleService.IsOtherMenuOpen(this)) return;
            Pause();
        }

        private void OnCancelPressed()
        {
            if (!_paused || TimeScaleService.IsOtherMenuOpen(this)) return;
            if (saveBook != null && saveBook.IsOpen) return;
            if (mainPage != null && mainPage.activeSelf) Resume();
            else ShowMain();
        }

        public void Pause()
        {
            _paused = true;
            if (root != null) root.SetActive(true);
            RefreshLoadedCard();
            SetPage(mainPage);
            TimeScaleService.SetMenuPaused(this, true);
            _input?.SetUIMode();
            AudioManager.Instance.PlayUi("ui_pause");
        }

        public void Resume()
        {
            _paused = false;
            if (root != null) root.SetActive(false);
            PrefsSaveScheduler.FlushNow();
            TimeScaleService.SetMenuPaused(this, false);
            if (!TimeScaleService.IsMenuPaused)
            {
                _input?.SetGameplayMode();
            }
            AudioManager.Instance.PlayUi("ui_resume");
        }

        /// <summary>Opens the save book over the pause book so the run can be written into a page.</summary>
        public void SaveGame()
        {
            AudioManager.Instance.PlayUi("ui_click");
            SaveGameService saves = GameplayContext.Current != null ? GameplayContext.Current.Saves : null;
            if (saveBook == null || saves == null) return;
            // Pause saves always hold the run as it was when the last wave ended.
            int wave = saves.CheckpointWave;
            string caption = wave > 0 ? $"SAVE AS  ·  END OF WAVE {wave}" : "SAVE AS  ·  START OF WAVE 1";
            saveBook.OpenForSave(saves.SaveInto, saves.PageName, caption);
        }

        public void ShowMain()
        {
            AudioManager.Instance.PlayUi("ui_click");
            SetPage(mainPage);
        }

        public void ShowOptions()
        {
            AudioManager.Instance.PlayUi("ui_click");
            if (volumeSlider != null)
            {
                volumeSlider.SetValueWithoutNotify(AudioListener.volume);
                UpdateVolumeLabel(AudioListener.volume);
            }
            if (musicSlider != null)
            {
                musicSlider.SetValueWithoutNotify(AudioManager.Instance.MusicVolume);
                UpdateMusicLabel(AudioManager.Instance.MusicVolume);
            }
            if (fullscreenToggle != null)
            {
                fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
            }
            SetPage(optionsPage);
        }

        public void AskMainMenu()
        {
            AudioManager.Instance.PlayUi("ui_click");
            _confirmingQuit = false;
            SetConfirmText("LEAVE?", "Return to the Main Menu?", "Progress since your last save\nwill be lost.", "Same page for Quit");
            SetPage(confirmPage);
        }

        public void AskQuit()
        {
            AudioManager.Instance.PlayUi("ui_click");
            _confirmingQuit = true;
            SetConfirmText("QUIT?", "Close the game?", "Progress since your last save\nwill be lost.", "Same page for Main Menu");
            SetPage(confirmPage);
        }

        public void ConfirmLeave()
        {
            AudioManager.Instance.PlayUi("ui_click");
            PrefsSaveScheduler.FlushNow();
            _paused = false;
            TimeScaleService.SetMenuPaused(this, false);

            if (_confirmingQuit)
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            else
            {
                SceneManager.LoadScene(mainMenuScene);
            }
        }

        private void SetPage(GameObject page)
        {
            if (mainPage != null) mainPage.SetActive(page == mainPage);
            if (optionsPage != null) optionsPage.SetActive(page == optionsPage);
            if (confirmPage != null) confirmPage.SetActive(page == confirmPage);
        }

        private void SetConfirmText(string title, string line1, string line2, string hint)
        {
            if (confirmTitle != null) confirmTitle.text = title;
            if (confirmLine1 != null) confirmLine1.text = line1;
            if (confirmLine2 != null) confirmLine2.text = line2;
            if (confirmHint != null) confirmHint.text = hint;
        }

        private void RefreshLoadedCard()
        {
            if (_spells == null)
            {
                _spells = GameplayContext.Current != null && GameplayContext.Current.SpellController != null
                    ? GameplayContext.Current.SpellController
                    : FindAnyObjectByType<SpellDrawingController>();
            }

            SpellData spell = _spells != null ? _spells.activeSpell : null;
            int shots = _spells != null ? _spells.ShotsAvailable : 0;
            bool loaded = spell != null;

            if (loadedName != null) loadedName.text = loaded ? spell.displayName : "Empty";
            if (loadedInfo != null)
            {
                loadedInfo.text = loaded
                    ? $"{shots} shots · {_spells.CurrentShootCost(spell):0} mana next ·{_spells.activeBoostMultiplier:0.0}x boost"
                    : "Draw a rune to load";
            }

            if (loadedIcon != null)
            {
                loadedIcon.enabled = loaded;
                if (loaded && runeSprites != null)
                {
                    for (int i = 0; i < runeSprites.Length; i++)
                    {
                        if (string.Equals(runeSprites[i].spellId, spell.spellId, StringComparison.OrdinalIgnoreCase))
                        {
                            loadedIcon.sprite = runeSprites[i].sprite;
                            break;
                        }
                    }
                }
            }

            if (chargePips != null)
            {
                Color pipOn = loaded ? spell.spellColor : pipEmpty;
                pipOn.a = 1f;
                for (int i = 0; i < chargePips.Length; i++)
                {
                    if (chargePips[i] != null)
                    {
                        chargePips[i].color = loaded && i < shots ? pipOn : pipEmpty;
                    }
                }
            }
        }

        private void OnVolumeChanged(float v)
        {
            AudioManager.Instance.SetMasterVolume(v);
            UpdateVolumeLabel(v);
        }

        private void UpdateVolumeLabel(float v)
        {
            if (volumeValue != null) volumeValue.text = Mathf.RoundToInt(v * 100f).ToString();
        }

        private void OnMusicChanged(float v)
        {
            AudioManager.Instance.SetMusicVolume(v);
            UpdateMusicLabel(v);
        }

        private void UpdateMusicLabel(float v)
        {
            if (musicValue != null) musicValue.text = Mathf.RoundToInt(v * 100f).ToString();
        }

        private static void OnFullscreenChanged(bool on) => GameSettings.Fullscreen = on;
    }
}
