using System;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The grimoire: a spell reference book. E opens it and pauses the game, E or Esc closes it.
/// Spreads: 0 = casting basics, 1..N = one per spell, N+1 = reactions.
/// </summary>
public class GrimoireController : MonoBehaviour
{
    [Serializable]
    public class SpellPage
    {
        public string name;
        public Color color;
        public Sprite glyph;
        [Tooltip("Where the first stroke starts, in the glyph's 0..32 space (y down).")]
        public Vector2 start;
        public string shape;
        public string how;
        [TextArea] public string effects;
        [Tooltip("1..5")] public int knockback;
        public string extra;
        public string tip;
    }

    /// <summary>True while the book is open, so other menus can ignore input.</summary>
    public static bool IsOpen { get; private set; }

    [Header("Book")]
    [SerializeField] private GameObject root;
    [SerializeField] private GameObject basicsSpread;
    [SerializeField] private GameObject spellSpread;
    [SerializeField] private GameObject reactionsSpread;
    [SerializeField] private TMP_Text eyebrow;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text pageLeft;
    [SerializeField] private TMP_Text pageRight;

    [Header("Navigation")]
    [SerializeField] private Button[] tabs;
    [SerializeField] private Button[] runeButtons;

    [Header("Spell spread")]
    [SerializeField] private SpellPage[] spells;
    [SerializeField] private Image glyphImage;
    [SerializeField] private RectTransform startDot;
    [SerializeField] private TMP_Text shapeText;
    [SerializeField] private TMP_Text howText;
    [SerializeField] private TMP_Text effectsText;
    [SerializeField] private Image[] knockbackPips;
    [SerializeField] private TMP_Text extraText;
    [SerializeField] private TMP_Text tipText;

    private static readonly string[] Roman = { "i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x", "xi", "xii", "xiii", "xiv", "xv", "xvi" };
    private static readonly Color TabIdle = new Color32(0x7a, 0x3b, 0x44, 0xff);
    private static readonly Color TabActive = new Color32(0xf1, 0xe3, 0xbf, 0xff);
    private static readonly Color TextIdle = new Color32(0xfb, 0xf3, 0xd6, 0xff);
    private static readonly Color TextActive = new Color32(0x3b, 0x2a, 0x4a, 0xff);
    private static readonly Color PipEmpty = new Color32(0x6b, 0x4a, 0x2b, 0x40);

    private PauseMenuController _pauseMenu;
    private InputReader _input;
    private int _spread;

    private void Awake()
    {
        IsOpen = false;
        _pauseMenu = FindAnyObjectByType<PauseMenuController>();

        for (int i = 0; i < tabs.Length; i++)
        {
            int spread = i;
            tabs[i].onClick.AddListener(() => Show(spread));
        }
        for (int i = 0; i < runeButtons.Length; i++)
        {
            int spread = i + 1;
            runeButtons[i].onClick.AddListener(() => Show(spread));
        }
        root.SetActive(false);
    }

    private void OnEnable()
    {
        _input = InputReader.Instance;
        _input.ToggleGrimoirePressed += OnToggleGrimoirePressed;
        _input.CloseGrimoirePressed += OnCloseGrimoirePressed;
        _input.CancelPressed += OnCancelPressed;
    }

    private void OnDisable()
    {
        if (_input != null)
        {
            _input.ToggleGrimoirePressed -= OnToggleGrimoirePressed;
            _input.CloseGrimoirePressed -= OnCloseGrimoirePressed;
            _input.CancelPressed -= OnCancelPressed;
        }
    }

    private void OnDestroy()
    {
        if (IsOpen) Close();
    }

    private void OnToggleGrimoirePressed()
    {
        if (IsOpen || (_pauseMenu != null && _pauseMenu.IsPaused)) return;
        Open();
    }

    private void OnCloseGrimoirePressed()
    {
        if (IsOpen) Close();
    }

    private void OnCancelPressed()
    {
        if (IsOpen) Close();
    }

    public void Open()
    {
        IsOpen = true;
        root.SetActive(true);
        Show(_spread);
        Time.timeScale = 0f;
        _input?.SetUIMode();
    }

    public void Close()
    {
        IsOpen = false;
        if (root != null) root.SetActive(false);
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
        if (_pauseMenu == null || !_pauseMenu.IsPaused)
        {
            _input?.SetGameplayMode();
        }
    }

    public void Show(int spread)
    {
        _spread = Mathf.Clamp(spread, 0, spells.Length + 1);
        bool isBasics = _spread == 0;
        bool isReactions = _spread == spells.Length + 1;
        bool isSpell = !isBasics && !isReactions;

        basicsSpread.SetActive(isBasics);
        spellSpread.SetActive(isSpell);
        reactionsSpread.SetActive(isReactions);

        eyebrow.text = isSpell ? "- RUNE -" : isBasics ? "- GRIMOIRE -" : "- ADVANCED -";
        title.text = isSpell ? spells[_spread - 1].name.ToUpperInvariant() : isBasics ? "CASTING" : "REACTIONS";
        pageLeft.text = Roman[_spread * 2];
        pageRight.text = "E or Esc closes the book · " + Roman[_spread * 2 + 1];

        for (int i = 0; i < tabs.Length; i++)
        {
            bool on = i == _spread;
            var rt = (RectTransform)tabs[i].transform;
            rt.sizeDelta = new Vector2(on ? 128f : 116f, rt.sizeDelta.y);
            tabs[i].transform.Find("Fill").GetComponent<Image>().color = on ? TabActive : TabIdle;
            tabs[i].GetComponentInChildren<TMP_Text>().color = on ? TextActive : TextIdle;
        }

        if (isSpell) Fill(spells[_spread - 1]);
    }

    private void Fill(SpellPage spell)
    {
        glyphImage.sprite = spell.glyph;
        glyphImage.color = spell.color;

        // Glyph space is 32x32 (y down); the dot is anchored to the glyph image's top-left corner.
        float unit = glyphImage.rectTransform.rect.width / 32f;
        startDot.anchoredPosition = new Vector2(spell.start.x * unit, -spell.start.y * unit);

        shapeText.text = spell.shape;
        howText.text = spell.how;
        effectsText.text = spell.effects;
        extraText.text = spell.extra;
        tipText.text = spell.tip;
        for (int i = 0; i < knockbackPips.Length; i++)
            knockbackPips[i].color = i < spell.knockback ? spell.color : PipEmpty;
    }
}
