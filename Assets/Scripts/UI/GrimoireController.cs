using System;
using Alchemy.Core;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// The grimoire: an in-game spell reference book. E opens it and pauses gameplay via <see cref="TimeScaleService"/>;
    /// E or Esc closes it. Caches all tab UI references upfront to avoid per-click hierarchy lookups.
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

        private struct CachedTabRefs
        {
            public RectTransform Rect;
            public Image FillImage;
            public TMP_Text Label;
        }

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

        private static readonly string[] Roman =
        {
            "i", "ii", "iii", "iv", "v", "vi", "vii", "viii",
            "ix", "x", "xi", "xii", "xiii", "xiv", "xv", "xvi"
        };

        private static readonly Color TabIdle = new Color32(0x7a, 0x3b, 0x44, 0xff);
        private static readonly Color TabActive = new Color32(0xf1, 0xe3, 0xbf, 0xff);
        private static readonly Color TextIdle = new Color32(0xfb, 0xf3, 0xd6, 0xff);
        private static readonly Color TextActive = new Color32(0x3b, 0x2a, 0x4a, 0xff);
        private static readonly Color PipEmpty = new Color32(0x6b, 0x4a, 0x2b, 0x40);

        private CachedTabRefs[] _cachedTabs;
        private InputReader _input;
        private bool _isOpen;
        private int _spread;

        public bool IsOpen => _isOpen;

        private void Awake()
        {
            _isOpen = false;
            int tabCount = tabs != null ? tabs.Length : 0;
            _cachedTabs = new CachedTabRefs[tabCount];

            for (int i = 0; i < tabCount; i++)
            {
                Button btn = tabs[i];
                if (btn == null) continue;

                int spread = i;
                btn.onClick.AddListener(() => Show(spread));

                Transform fillTransform = btn.transform.Find("Fill");
                _cachedTabs[i] = new CachedTabRefs
                {
                    Rect = (RectTransform)btn.transform,
                    FillImage = fillTransform != null ? fillTransform.GetComponent<Image>() : null,
                    Label = btn.GetComponentInChildren<TMP_Text>()
                };
            }

            if (runeButtons != null)
            {
                for (int i = 0; i < runeButtons.Length; i++)
                {
                    if (runeButtons[i] == null) continue;
                    int spread = i + 1;
                    runeButtons[i].onClick.AddListener(() => Show(spread));
                }
            }

            if (root != null) root.SetActive(false);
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
            if (_isOpen) Close();
        }

        private void OnToggleGrimoirePressed()
        {
            if (_isOpen || TimeScaleService.IsOtherMenuOpen(this)) return;
            Open();
        }

        private void OnCloseGrimoirePressed()
        {
            if (_isOpen) Close();
        }

        private void OnCancelPressed()
        {
            if (_isOpen) Close();
        }

        public void Open()
        {
            _isOpen = true;
            if (root != null) root.SetActive(true);
            Show(_spread);
            TimeScaleService.SetMenuPaused(this, true);
            _input?.SetUIMode();
        }

        public void Close()
        {
            _isOpen = false;
            if (root != null) root.SetActive(false);
            TimeScaleService.SetMenuPaused(this, false);
            if (!TimeScaleService.IsMenuPaused)
            {
                _input?.SetGameplayMode();
            }
        }

        public void Show(int spread)
        {
            int spellCount = spells != null ? spells.Length : 0;
            _spread = Mathf.Clamp(spread, 0, spellCount + 1);
            bool isBasics = _spread == 0;
            bool isReactions = _spread == spellCount + 1;
            bool isSpell = !isBasics && !isReactions;

            if (basicsSpread != null) basicsSpread.SetActive(isBasics);
            if (spellSpread != null) spellSpread.SetActive(isSpell);
            if (reactionsSpread != null) reactionsSpread.SetActive(isReactions);

            if (eyebrow != null) eyebrow.text = isSpell ? "- RUNE -" : isBasics ? "- GRIMOIRE -" : "- ADVANCED -";
            if (title != null) title.text = isSpell ? spells[_spread - 1].name.ToUpperInvariant() : isBasics ? "CASTING" : "REACTIONS";
            if (pageLeft != null && _spread * 2 < Roman.Length) pageLeft.text = Roman[_spread * 2];
            if (pageRight != null && _spread * 2 + 1 < Roman.Length)
            {
                pageRight.text = "E or Esc closes the book · " + Roman[_spread * 2 + 1];
            }

            for (int i = 0; i < _cachedTabs.Length; i++)
            {
                bool on = i == _spread;
                CachedTabRefs tab = _cachedTabs[i];
                if (tab.Rect != null) tab.Rect.sizeDelta = new Vector2(on ? 128f : 116f, tab.Rect.sizeDelta.y);
                if (tab.FillImage != null) tab.FillImage.color = on ? TabActive : TabIdle;
                if (tab.Label != null) tab.Label.color = on ? TextActive : TextIdle;
            }

            if (isSpell) Fill(spells[_spread - 1]);
        }

        private void Fill(SpellPage spell)
        {
            if (glyphImage != null)
            {
                glyphImage.sprite = spell.glyph;
                glyphImage.color = spell.color;

                if (startDot != null)
                {
                    float unit = glyphImage.rectTransform.rect.width / 32f;
                    startDot.anchoredPosition = new Vector2(spell.start.x * unit, -spell.start.y * unit);
                }
            }

            if (shapeText != null) shapeText.text = spell.shape;
            if (howText != null) howText.text = spell.how;
            if (effectsText != null) effectsText.text = spell.effects;
            if (extraText != null) extraText.text = spell.extra;
            if (tipText != null) tipText.text = spell.tip;

            if (knockbackPips != null)
            {
                for (int i = 0; i < knockbackPips.Length; i++)
                {
                    if (knockbackPips[i] != null)
                    {
                        knockbackPips[i].color = i < spell.knockback ? spell.color : PipEmpty;
                    }
                }
            }
        }
    }
}
