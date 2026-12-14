using System;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// The save-pages spellbook: three slots on the left page, the picked slot's details on the right.
    /// On the main menu (load mode) Continue loads a filled page and New game starts a run on a blank one.
    /// From the pause menu (save mode) Overwrite or Save here writes the current run into the page.
    /// A page can be torn out (erased) after a confirmation in both modes.
    /// </summary>
    public class SaveBookController : MonoBehaviour
    {
        [Serializable]
        public struct ElementRune
        {
            public string spellId;
            public string school;
            public Sprite sprite;
            public Color color;
        }

        [Serializable]
        public struct SlotRow
        {
            public Button button;
            public TMP_Text label;
            public TMP_Text sub;
            public Image icon;
            public GameObject underline;
        }

        private static readonly string[] Roman = { "I", "II", "III" };
        private static readonly Color TabActive = new Color(0.72f, 0.26f, 0.31f, 0.14f);
        private static readonly Color TabHover = new Color(0.23f, 0.16f, 0.29f, 0.08f);
        private static readonly Color Ink = new Color32(0x3b, 0x2a, 0x4a, 0xff);
        private static readonly Color Faded = new Color32(0x8a, 0x7a, 0x6a, 0xff);
        private static readonly Color HeartFull = new Color32(0xb8, 0x43, 0x4f, 0xff);
        private static readonly Color HeartEmpty = new Color32(0xd8, 0xc3, 0x9a, 0xff);

        [SerializeField] private string playScene = "SampleScene";
        [SerializeField] private float turnSeconds = 0.45f;
        [SerializeField] private GameObject root;

        [Header("Left page")]
        [SerializeField] private TMP_Text eyebrow;
        [SerializeField] private TMP_Text backLabel;
        [SerializeField] private SlotRow[] rows = new SlotRow[SaveSystem.SlotCount];
        [SerializeField] private Button backButton;
        [SerializeField] private ElementRune[] runes;
        [SerializeField] private Sprite emptyRune;

        [Header("Right page")]
        [SerializeField] private TMP_Text pageLabel;
        [SerializeField] private GameObject filledGroup;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text schoolText;
        [SerializeField] private TMP_Text waveValue;
        [SerializeField] private TMP_Text coinsValue;
        [SerializeField] private TMP_Text timeValue;
        [SerializeField] private TMP_Text savedValue;
        [SerializeField] private Image[] hearts;
        [SerializeField] private GameObject emptyGroup;

        [Header("Save mode")]
        [SerializeField] private GameObject nameGroup;
        [SerializeField] private TMP_InputField nameInput;
        [SerializeField] private TMP_Text nameCaption;

        [Header("Actions")]
        [SerializeField] private GameObject actionsGroup;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private Button tearButton;
        [SerializeField] private GameObject confirmGroup;
        [SerializeField] private TMP_Text confirmText;
        [SerializeField] private Button confirmTearButton;
        [SerializeField] private TMP_Text confirmTearLabel;
        [SerializeField] private Button confirmKeepButton;

        private BookPageTurn _turn;
        private InputReader _input;
        private int _selected;
        private bool _loading;
        private Func<int, string, bool> _saveInto;
        private string _defaultName = "";
        private bool _overwriting;
        private Coroutine _savedFeedback;

        private bool SaveMode => _saveInto != null;

        public bool IsOpen => root != null && root.activeSelf;

        private void Awake()
        {
            _turn = new BookPageTurn((RectTransform)transform, root);

            for (int i = 0; i < rows.Length; i++)
            {
                int slot = i;
                if (rows[i].button != null) rows[i].button.onClick.AddListener(() => { Click(); Select(slot); });
            }
            if (backButton != null) backButton.onClick.AddListener(() => { Click(); Close(); });
            if (primaryButton != null) primaryButton.onClick.AddListener(OnPrimary);
            if (tearButton != null) tearButton.onClick.AddListener(() => { Click(); SetConfirming(true); });
            if (confirmKeepButton != null) confirmKeepButton.onClick.AddListener(() => { Click(); SetConfirming(false); });
            if (confirmTearButton != null) confirmTearButton.onClick.AddListener(OnConfirm);
            if (nameInput != null) nameInput.onSubmit.AddListener(_ => OnPrimary());

            if (root != null) root.SetActive(false);
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.CancelPressed += OnCancelPressed;
        }

        private void OnDisable()
        {
            if (_input != null) _input.CancelPressed -= OnCancelPressed;
            _turn?.Hide();
        }

        private void OnCancelPressed()
        {
            if (!IsOpen || _turn.IsTurning || _loading) return;
            Click();
            if (confirmGroup != null && confirmGroup.activeSelf) SetConfirming(false);
            else Close();
        }

        /// <summary>Load mode: opens the book on the most recently saved page.</summary>
        public void Open()
        {
            _saveInto = null;
            OpenOn(MostRecentSlot());
        }

        /// <summary>
        /// Save mode: opens on the run's own page (else the first blank one) with a name field filled with
        /// <paramref name="runName"/>. <paramref name="saveInto"/> writes the run into (slot, name) and returns whether it saved.
        /// <paramref name="caption"/> labels the field, e.g. which wave the save comes from.
        /// </summary>
        public void OpenForSave(Func<int, string, bool> saveInto, string runName, string caption = "SAVE AS")
        {
            if (nameCaption != null) nameCaption.text = caption;
            _saveInto = saveInto;
            _defaultName = runName ?? "";
            if (nameInput != null) nameInput.SetTextWithoutNotify(_defaultName);
            int slot = SaveSystem.ActiveSlot;
            if (slot < 0) slot = SaveSystem.FirstEmptySlot();
            if (slot < 0) slot = MostRecentSlot();
            OpenOn(slot);
        }

        private void OpenOn(int slot)
        {
            if (_turn == null || _turn.IsTurning || root == null || root.activeSelf) return;
            root.SetActive(true);
            if (eyebrow != null) eyebrow.text = SaveMode ? "- SAVE GAME -" : "- CONTINUE -";
            if (backLabel != null) backLabel.text = SaveMode ? "Back" : "Back to Menu";
            Select(slot);
            StartCoroutine(_turn.Turn(forward: true, turnSeconds, null));
        }

        public void Close()
        {
            if (_turn == null || _turn.IsTurning || root == null || !root.activeSelf) return;
            StartCoroutine(_turn.Turn(forward: false, turnSeconds, () =>
            {
                if (root != null) root.SetActive(false);
            }));
        }

        /// <summary>Starts a new run in the first blank page. Returns false when every page is written.</summary>
        public bool TryStartNewGameInEmptySlot()
        {
            int slot = SaveSystem.FirstEmptySlot();
            if (slot < 0) return false;
            SaveSystem.BeginNewGame(slot);
            LoadGame();
            return true;
        }

        private void Select(int slot)
        {
            _selected = Mathf.Clamp(slot, 0, SaveSystem.SlotCount - 1);
            SetConfirming(false);
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < rows.Length; i++) RefreshRow(i);

            SaveSlotData data = SaveSystem.Get(_selected);
            bool filled = data != null;

            if (pageLabel != null) pageLabel.text = "PAGE " + Roman[_selected];
            if (filledGroup != null) filledGroup.SetActive(filled);
            if (emptyGroup != null) emptyGroup.SetActive(!filled);
            StopSavedFeedback();
            if (primaryLabel != null) primaryLabel.text = PrimaryText(filled);
            if (tearButton != null) tearButton.gameObject.SetActive(filled);
            if (!filled) return;

            ElementRune rune = RuneFor(data.element);
            if (nameText != null) nameText.text = data.name;
            if (schoolText != null) schoolText.text = rune.school;
            if (waveValue != null) waveValue.text = Mathf.Max(1, data.wave + 1).ToString();
            if (coinsValue != null) coinsValue.text = data.coins.ToString();
            if (timeValue != null) timeValue.text = FormatPlayTime(data.playSeconds);
            if (savedValue != null) savedValue.text = FormatSavedAt(data.SavedAt);

            if (hearts != null && hearts.Length > 0)
            {
                float ratio = data.maxHealth > 0f ? Mathf.Clamp01(data.health / data.maxHealth) : 0f;
                int full = Mathf.Clamp(Mathf.CeilToInt(ratio * hearts.Length - 0.01f), data.health > 0f ? 1 : 0, hearts.Length);
                for (int h = 0; h < hearts.Length; h++)
                {
                    if (hearts[h] != null) hearts[h].color = h < full ? HeartFull : HeartEmpty;
                }
            }
        }

        private void RefreshRow(int i)
        {
            SlotRow row = rows[i];
            SaveSlotData data = SaveSystem.Get(i);
            bool active = i == _selected;

            if (row.label != null)
            {
                string name = data != null ? data.name : "Empty page";
                row.label.text = $"<color=#9C2F3C>{Roman[i]}</color>  {name}";
                row.label.color = data != null ? Ink : Faded;
            }
            if (row.sub != null)
            {
                row.sub.text = data != null
                    ? $"Wave {Mathf.Max(1, data.wave + 1)}  ·  {FormatSavedAt(data.SavedAt)}"
                    : "Begin a new grimoire";
            }
            if (row.icon != null)
            {
                if (data != null)
                {
                    ElementRune rune = RuneFor(data.element);
                    row.icon.sprite = rune.sprite;
                    row.icon.color = rune.color;
                }
                else
                {
                    row.icon.sprite = emptyRune;
                    row.icon.color = Faded;
                }
            }
            if (row.button != null)
            {
                ColorBlock colors = row.button.colors;
                colors.normalColor = active ? TabActive : Color.clear;
                colors.selectedColor = active ? TabActive : Color.clear;
                colors.highlightedColor = active ? TabActive : TabHover;
                row.button.colors = colors;
            }
            if (row.underline != null) row.underline.SetActive(active);
        }

        private string PrimaryText(bool filled)
        {
            if (SaveMode) return filled ? "Overwrite" : "Save here";
            return filled ? "Continue" : "New game";
        }

        /// <summary>Shows the confirm row: tear out the page, or (save mode) overwrite it.</summary>
        private void SetConfirming(bool confirming, bool overwrite = false)
        {
            SaveSlotData data = SaveSystem.Get(_selected);
            if (confirming && data == null) confirming = false;
            _overwriting = confirming && overwrite;
            if (actionsGroup != null) actionsGroup.SetActive(!confirming);
            if (nameGroup != null) nameGroup.SetActive(SaveMode && !confirming);
            if (confirmGroup != null) confirmGroup.SetActive(confirming);
            if (!confirming) return;

            if (confirmText != null)
            {
                confirmText.text = _overwriting
                    ? $"Overwrite {data.name}\nwith this run?"
                    : $"Tear out {data.name}?\nThis cannot be undone.";
            }
            if (confirmTearLabel != null) confirmTearLabel.text = _overwriting ? "Overwrite" : "Tear out";
        }

        private void OnPrimary()
        {
            if (_loading || (_turn != null && _turn.IsTurning)) return;
            Click();
            bool filled = SaveSystem.Get(_selected) != null;

            if (SaveMode)
            {
                if (filled) SetConfirming(true, overwrite: true);
                else SaveHere();
                return;
            }

            if (filled) SaveSystem.BeginContinue(_selected);
            else SaveSystem.BeginNewGame(_selected);
            LoadGame();
        }

        private void OnConfirm()
        {
            AudioManager.Instance.PlayUi("ui_click");
            if (_overwriting)
            {
                SetConfirming(false);
                SaveHere();
                return;
            }
            SaveSystem.Delete(_selected);
            SetConfirming(false);
            Refresh();
        }

        private void SaveHere()
        {
            string name = nameInput != null ? nameInput.text.Trim() : "";
            if (name.Length == 0) name = _defaultName;
            if (nameInput != null) nameInput.SetTextWithoutNotify(name);
            bool saved = _saveInto != null && _saveInto(_selected, name);
            Refresh();
            if (primaryLabel != null) _savedFeedback = StartCoroutine(SavedFeedback(saved ? "Saved!" : "Could not save"));
        }

        private System.Collections.IEnumerator SavedFeedback(string text)
        {
            primaryLabel.text = text;
            yield return new WaitForSecondsRealtime(1.6f);
            _savedFeedback = null;
            primaryLabel.text = PrimaryText(SaveSystem.Get(_selected) != null);
        }

        private void StopSavedFeedback()
        {
            if (_savedFeedback == null) return;
            StopCoroutine(_savedFeedback);
            _savedFeedback = null;
        }

        private void LoadGame()
        {
            if (string.IsNullOrEmpty(playScene)) return;
            _loading = true;
            SceneManager.LoadScene(playScene);
        }

        private ElementRune RuneFor(string spellId)
        {
            if (runes != null)
            {
                foreach (ElementRune r in runes)
                {
                    if (string.Equals(r.spellId, spellId, StringComparison.OrdinalIgnoreCase)) return r;
                }
                if (runes.Length > 0) return runes[0];
            }
            return new ElementRune { school = "Grimoire", color = Ink };
        }

        private static int MostRecentSlot()
        {
            int best = 0;
            long bestTicks = long.MinValue;
            for (int i = 0; i < SaveSystem.SlotCount; i++)
            {
                SaveSlotData d = SaveSystem.Get(i);
                if (d != null && d.savedAtTicks > bestTicks)
                {
                    bestTicks = d.savedAtTicks;
                    best = i;
                }
            }
            return best;
        }

        private static string FormatPlayTime(float seconds)
        {
            int minutes = Mathf.FloorToInt(seconds / 60f);
            return minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{Mathf.Max(1, minutes)}m";
        }

        private static string FormatSavedAt(DateTime when)
        {
            DateTime now = DateTime.Now;
            if (when.Date == now.Date) return "Today, " + when.ToString("HH:mm");
            if (when.Date == now.Date.AddDays(-1)) return "Yesterday";
            return when.ToString("MMM d");
        }

        private static void Click() => AudioManager.Instance.PlayUi("ui_click");
    }
}
