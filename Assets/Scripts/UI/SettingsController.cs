using Alchemy.Audio;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The settings spellbook on the main menu. Opened by the Options button; Esc or Back closes it.</summary>
public class SettingsController : MonoBehaviour
{
    private const float VolumeSteps = 20f; // sliders move in 5% steps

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

    private void Awake()
    {
        _turn = new BookPageTurn((RectTransform)transform, root);
        soundTab.onClick.AddListener(() => { Click(); ShowSound(); });
        controlsTab.onClick.AddListener(() => { Click(); ShowControls(); });
        backButton.onClick.AddListener(() => { Click(); Close(); });
        restoreButton.onClick.AddListener(() =>
        {
            Click();
            GameSettings.RestoreDefaults();
            Refresh();
        });

        masterSlider.onValueChanged.AddListener(v => SetVolume(v, masterValue, AudioManager.Instance.SetMasterVolume));
        musicSlider.onValueChanged.AddListener(v => SetVolume(v, musicValue, AudioManager.Instance.SetMusicVolume));
        effectsSlider.onValueChanged.AddListener(v =>
        {
            SetVolume(v, effectsValue, AudioManager.Instance.SetSfxVolume);
            Click(); // lets the player hear the new effects level
        });
        fullscreenToggle.onValueChanged.AddListener(on => { Click(); GameSettings.Fullscreen = on; });
        vsyncToggle.onValueChanged.AddListener(on => { Click(); GameSettings.VSync = on; });

        root.SetActive(false);
    }

    private void OnEnable()
    {
        _input = InputReader.Instance;
        _input.CancelPressed += OnCancelPressed;
    }

    private void OnCancelPressed()
    {
        if (root.activeSelf && !_turn.IsTurning)
        {
            Click();
            Close();
        }
    }

    public void Open()
    {
        if (_turn.IsTurning || root.activeSelf) return;
        root.SetActive(true);
        Refresh();
        ShowSound();
        StartCoroutine(_turn.Turn(forward: true, turnSeconds, null));
    }

    public void Close()
    {
        if (_turn.IsTurning || !root.activeSelf) return;
        StartCoroutine(_turn.Turn(forward: false, turnSeconds, () => root.SetActive(false)));
    }

    private void OnDisable() => _turn?.Hide();

    public void ShowSound() => ShowPage(true);

    public void ShowControls() => ShowPage(false);

    private void ShowPage(bool sound)
    {
        soundPage.SetActive(sound);
        controlsPage.SetActive(!sound);
        Mark(soundTab, sound);
        Mark(controlsTab, !sound);
    }

    private static void Mark(Button tab, bool active)
    {
        var colors = tab.colors;
        colors.normalColor = active ? TabActive : Color.clear;
        colors.selectedColor = active ? TabActive : Color.clear;
        colors.highlightedColor = active ? TabActive : TabHover;
        tab.colors = colors;
        tab.transform.Find("Underline").gameObject.SetActive(active);
    }

    private void Refresh()
    {
        Show(masterSlider, masterValue, AudioListener.volume);
        Show(musicSlider, musicValue, AudioManager.Instance.MusicVolume);
        Show(effectsSlider, effectsValue, AudioManager.Instance.SfxVolume);
        fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
        vsyncToggle.SetIsOnWithoutNotify(GameSettings.VSync);
    }

    private static void Show(Slider slider, TMP_Text label, float volume)
    {
        slider.SetValueWithoutNotify(Mathf.Round(volume * VolumeSteps));
        label.text = Mathf.RoundToInt(volume * 100f).ToString();
    }

    private static void SetVolume(float step, TMP_Text label, System.Action<float> apply)
    {
        float volume = step / VolumeSteps;
        apply(volume);
        label.text = Mathf.RoundToInt(volume * 100f).ToString();
    }

    private static void Click() => AudioManager.Instance.PlayUi("ui_click");
}
