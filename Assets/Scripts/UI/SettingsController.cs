using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>The settings spellbook on the main menu. Opened by Options; Esc or Back closes it.</summary>
    public class SettingsController : MonoBehaviour
    {
        private const float VolumeSteps = 20f;

        [Header("Book")]
        [SerializeField] private float turnSeconds = 0.45f;
        [SerializeField] private GameObject root;
        [SerializeField] private GameObject soundPage;
        [SerializeField] private GameObject controlsPage;

        [Header("Left page")]
        [SerializeField] private Button soundTab;
        [SerializeField] private Button controlsTab;
        [SerializeField] private Button backButton;

        [Header("Sound")]
        [SerializeField] private Slider masterSlider;
        [SerializeField] private TMP_Text masterValue;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private TMP_Text musicValue;
        [SerializeField] private Slider effectsSlider;
        [SerializeField] private TMP_Text effectsValue;

        [Header("Screen")]
        [SerializeField] private Toggle fullscreenToggle;
        [SerializeField] private Toggle vsyncToggle;
        [SerializeField] private Button restoreButton;

        private static readonly Color TabActive = new Color(0.72f, 0.26f, 0.31f, 0.14f);
        private static readonly Color TabHover = new Color(0.23f, 0.16f, 0.29f, 0.08f);

        private BookPageTurn _turn;
        private InputReader _input;
        private GameObject _soundTabUnderline;
        private GameObject _controlsTabUnderline;

        private void Awake()
        {
            _turn = new BookPageTurn((RectTransform)transform, root);

            if (soundTab != null)
            {
                _soundTabUnderline = soundTab.transform.Find("Underline")?.gameObject;
                soundTab.onClick.AddListener(() => { Click(); ShowSound(); });
            }
            if (controlsTab != null)
            {
                _controlsTabUnderline = controlsTab.transform.Find("Underline")?.gameObject;
                controlsTab.onClick.AddListener(() => { Click(); ShowControls(); });
            }
            if (backButton != null)
            {
                backButton.onClick.AddListener(() => { Click(); Close(); });
            }
            if (restoreButton != null)
            {
                restoreButton.onClick.AddListener(() =>
                {
                    Click();
                    GameSettings.RestoreDefaults();
                    Refresh();
                });
            }

            if (masterSlider != null)
            {
                masterSlider.onValueChanged.AddListener(v => SetVolume(v, masterValue, AudioManager.Instance.SetMasterVolume));
            }
            if (musicSlider != null)
            {
                musicSlider.onValueChanged.AddListener(v => SetVolume(v, musicValue, AudioManager.Instance.SetMusicVolume));
            }
            if (effectsSlider != null)
            {
                effectsSlider.onValueChanged.AddListener(v =>
                {
                    SetVolume(v, effectsValue, AudioManager.Instance.SetSfxVolume);
                    Click();
                });
            }
            if (fullscreenToggle != null)
            {
                fullscreenToggle.onValueChanged.AddListener(on => { Click(); GameSettings.Fullscreen = on; });
            }
            if (vsyncToggle != null)
            {
                vsyncToggle.onValueChanged.AddListener(on => { Click(); GameSettings.VSync = on; });
            }

            if (root != null) root.SetActive(false);
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.CancelPressed += OnCancelPressed;
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.CancelPressed -= OnCancelPressed;
            }
            _turn?.Hide();
            PrefsSaveScheduler.FlushNow();
        }

        private void OnCancelPressed()
        {
            if (root != null && root.activeSelf && !_turn.IsTurning)
            {
                Click();
                Close();
            }
        }

        public void Open()
        {
            if (_turn == null || _turn.IsTurning || root == null || root.activeSelf) return;
            root.SetActive(true);
            Refresh();
            ShowSound();
            StartCoroutine(_turn.Turn(forward: true, turnSeconds, null));
        }

        public void Close()
        {
            if (_turn == null || _turn.IsTurning || root == null || !root.activeSelf) return;
            PrefsSaveScheduler.FlushNow();
            StartCoroutine(_turn.Turn(forward: false, turnSeconds, () =>
            {
                if (root != null) root.SetActive(false);
            }));
        }

        public void ShowSound() => ShowPage(true);
        public void ShowControls() => ShowPage(false);

        private void ShowPage(bool sound)
        {
            if (soundPage != null) soundPage.SetActive(sound);
            if (controlsPage != null) controlsPage.SetActive(!sound);
            MarkTab(soundTab, _soundTabUnderline, sound);
            MarkTab(controlsTab, _controlsTabUnderline, !sound);
        }

        private static void MarkTab(Button tab, GameObject underline, bool active)
        {
            if (tab == null) return;
            ColorBlock colors = tab.colors;
            colors.normalColor = active ? TabActive : Color.clear;
            colors.selectedColor = active ? TabActive : Color.clear;
            colors.highlightedColor = active ? TabActive : TabHover;
            tab.colors = colors;
            if (underline != null) underline.SetActive(active);
        }

        private void Refresh()
        {
            Show(masterSlider, masterValue, AudioListener.volume);
            Show(musicSlider, musicValue, AudioManager.Instance.MusicVolume);
            Show(effectsSlider, effectsValue, AudioManager.Instance.SfxVolume);
            if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
            if (vsyncToggle != null) vsyncToggle.SetIsOnWithoutNotify(GameSettings.VSync);
        }

        private static void Show(Slider slider, TMP_Text label, float volume)
        {
            if (slider != null) slider.SetValueWithoutNotify(Mathf.Round(volume * VolumeSteps));
            if (label != null) label.text = Mathf.RoundToInt(volume * 100f).ToString();
        }

        private static void SetVolume(float step, TMP_Text label, System.Action<float> apply)
        {
            float volume = step / VolumeSteps;
            apply(volume);
            if (label != null) label.text = Mathf.RoundToInt(volume * 100f).ToString();
        }

        private static void Click() => AudioManager.Instance.PlayUi("ui_click");
    }
}
