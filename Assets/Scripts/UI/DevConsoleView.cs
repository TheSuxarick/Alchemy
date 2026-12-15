using System;
using System.Collections.Generic;
using System.Text;
using Alchemy.Core;
using Alchemy.Gameplay;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Developer console toggled with the ~ key in gameplay scenes.
    /// Pauses the game while open and runs typed commands such as <c>killEveryone</c>.
    /// </summary>
    public sealed class DevConsoleView : MonoBehaviour
    {
        private const int ConsoleSortingOrder = 200; // above PauseCanvas (100)
        private const int MaxLogLines = 14;

        private static bool _hookRegistered;

        private readonly Dictionary<string, Func<string[], string>> _commands =
            new Dictionary<string, Func<string[], string>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _log = new List<string>();
        private readonly StringBuilder _sb = new StringBuilder();

        private InputReader _input;
        private GameObject _panel;
        private TMP_InputField _field;
        private TextMeshProUGUI _logLabel;
        private bool _open;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _hookRegistered = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterContextBootstrap()
        {
            if (_hookRegistered) return;
            _hookRegistered = true;
            GameplayEvents.ContextReady += OnGameplayContextReady;
        }

        private static void OnGameplayContextReady(GameplayContext context)
        {
            if (context == null) return;
            if (FindAnyObjectByType<DevConsoleView>() != null) return;
            new GameObject("[DevConsoleCanvas]").AddComponent<DevConsoleView>().Build();
        }

        private void Build()
        {
            _commands["help"] = CmdHelp;
            _commands["clear"] = CmdClear;
            _commands["killEveryone"] = CmdKillEveryone;
            _commands["setWave"] = CmdSetWave;
            _commands["showWinScreen"] = CmdShowWinScreen;
            _commands["hesoyami"] = CmdHesoyami;

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ConsoleSortingOrder;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            Image panel = UiBuilderUtility.CreatePanel("ConsolePanel", transform, new Color(0.04f, 0.05f, 0.08f, 0.88f));
            panel.raycastTarget = true;
            _panel = panel.gameObject;
            var panelRect = (RectTransform)_panel.transform;
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.sizeDelta = new Vector2(0f, 300f);
            panelRect.anchoredPosition = Vector2.zero;

            _logLabel = UiBuilderUtility.CreateLabel("Log", _panel.transform, string.Empty, 16f,
                new Color(0.85f, 0.9f, 0.85f), TextAlignmentOptions.BottomLeft, FontStyles.Normal, addDropShadow: false);
            _logLabel.textWrappingMode = TextWrappingModes.Normal;
            _logLabel.overflowMode = TextOverflowModes.Truncate;
            var logRect = _logLabel.rectTransform;
            logRect.anchorMin = Vector2.zero;
            logRect.anchorMax = Vector2.one;
            logRect.offsetMin = new Vector2(14f, 46f);
            logRect.offsetMax = new Vector2(-14f, -10f);

            BuildInputField(_panel.transform);

            AppendLog("Developer console. Type 'help' for commands.");
            _panel.SetActive(false);
        }

        private void BuildInputField(Transform parent)
        {
            Image fieldBg = UiBuilderUtility.CreatePanel("InputField", parent, new Color(0.12f, 0.13f, 0.18f, 1f));
            fieldBg.raycastTarget = true;
            var fieldRect = fieldBg.rectTransform;
            fieldRect.anchorMin = new Vector2(0f, 0f);
            fieldRect.anchorMax = new Vector2(1f, 0f);
            fieldRect.pivot = new Vector2(0.5f, 0f);
            fieldRect.offsetMin = new Vector2(10f, 8f);
            fieldRect.offsetMax = new Vector2(-10f, 40f);

            RectTransform viewport = UiBuilderUtility.CreateRect("Viewport", fieldRect);
            UiBuilderUtility.StretchFull(viewport, 0f);
            viewport.offsetMin = new Vector2(10f, 2f);
            viewport.offsetMax = new Vector2(-10f, -2f);
            viewport.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI text = UiBuilderUtility.CreateLabel("Text", viewport, string.Empty, 18f,
                Color.white, TextAlignmentOptions.Left, FontStyles.Normal, addDropShadow: false);
            UiBuilderUtility.StretchFull(text.rectTransform, 0f);

            TextMeshProUGUI placeholder = UiBuilderUtility.CreateLabel("Placeholder", viewport, "> enter command", 18f,
                new Color(1f, 1f, 1f, 0.35f), TextAlignmentOptions.Left, FontStyles.Italic, addDropShadow: false);
            UiBuilderUtility.StretchFull(placeholder.rectTransform, 0f);

            _field = fieldBg.gameObject.AddComponent<TMP_InputField>();
            _field.textViewport = viewport;
            _field.textComponent = text;
            _field.placeholder = placeholder;
            _field.fontAsset = text.font;
            _field.lineType = TMP_InputField.LineType.SingleLine;
            _field.restoreOriginalTextOnEscape = false;
            _field.onFocusSelectAll = false;
            // The toggle key must never end up in the command text.
            _field.onValidateInput = (s, i, c) => c == '`' || c == '~' ? '\0' : c;
            _field.onSubmit.AddListener(OnSubmit);
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.ToggleConsolePressed += OnTogglePressed;
            _input.CancelPressed += OnCancelPressed;
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.ToggleConsolePressed -= OnTogglePressed;
                _input.CancelPressed -= OnCancelPressed;
            }
            if (_open) SetOpen(false);
        }

        private void OnTogglePressed()
        {
            // Don't open over the pause menu, grimoire, reward or death screens.
            if (!_open && TimeScaleService.IsMenuPaused) return;
            SetOpen(!_open);
        }

        private void OnCancelPressed()
        {
            if (_open) SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            if (_panel == null || _open == open) return;
            _open = open;
            _panel.SetActive(open);

            if (open)
            {
                TimeScaleService.SetMenuPaused(this, true);
                _input?.SetUIMode();
                _field.text = string.Empty;
                _field.Select();
                _field.ActivateInputField();
            }
            else
            {
                _field.DeactivateInputField();
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _field.gameObject)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
                TimeScaleService.SetMenuPaused(this, false);
                if (!TimeScaleService.IsMenuPaused) _input?.SetGameplayMode();
            }
        }

        private void OnSubmit(string raw)
        {
            if (!_open) return;
            string line = raw != null ? raw.Trim() : string.Empty;
            _field.text = string.Empty;
            _field.ActivateInputField();
            if (line.Length == 0) return;

            AppendLog("> " + line);
            string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string name = parts[0];
            if (_commands.TryGetValue(name, out Func<string[], string> command))
            {
                string[] args = new string[parts.Length - 1];
                Array.Copy(parts, 1, args, 0, args.Length);
                string result = command(args);
                if (!string.IsNullOrEmpty(result)) AppendLog(result);
            }
            else
            {
                AppendLog($"Unknown command '{name}'. Type 'help' for commands.");
            }
        }

        /// <summary>Tab completes the command name: a single match is filled in, several fill their common prefix and are listed.</summary>
        private void Update()
        {
            if (!_open || _field == null || !_field.isFocused) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) Autocomplete();
        }

        private void Autocomplete()
        {
            string text = _field.text ?? string.Empty;
            string prefix = text.TrimStart();
            // Only the command name is completed, not its arguments.
            if (prefix.IndexOf(' ') >= 0) return;

            var matches = new List<string>();
            foreach (string name in _commands.Keys)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) matches.Add(name);
            }
            if (matches.Count == 0) return;
            matches.Sort(StringComparer.OrdinalIgnoreCase);

            string completed;
            if (matches.Count == 1)
            {
                completed = matches[0] + " ";
            }
            else
            {
                completed = CommonPrefix(matches);
                // Nothing more to fill in: show the candidates instead.
                if (completed.Length <= prefix.Length) AppendLog(string.Join("  ", matches));
                if (completed.Length < prefix.Length) completed = prefix;
            }

            _field.text = completed;
            _field.caretPosition = completed.Length;
            _field.selectionAnchorPosition = completed.Length;
            _field.selectionFocusPosition = completed.Length;
        }

        private static string CommonPrefix(List<string> words)
        {
            string first = words[0];
            int length = first.Length;
            for (int i = 1; i < words.Count; i++)
            {
                int j = 0;
                while (j < length && j < words[i].Length && char.ToLowerInvariant(words[i][j]) == char.ToLowerInvariant(first[j])) j++;
                length = j;
            }
            return first.Substring(0, length);
        }

        private string CmdHelp(string[] args) => "Commands: killEveryone, setWave <n>, showWinScreen, hesoyami, clear, help  (Tab completes)";

        private string CmdHesoyami(string[] args)
        {
            PlayerController2D player = GameplayContext.Current != null ? GameplayContext.Current.Player : null;
            if (player == null) player = FindAnyObjectByType<PlayerController2D>();
            if (player == null) return "No player in this scene.";
            if (player.IsDead) return "The player is dead.";

            player.SetGodMode(!player.IsGodMode);
            return player.IsGodMode ? "Infinite health ON." : "Infinite health OFF.";
        }

        private string CmdClear(string[] args)
        {
            _log.Clear();
            RefreshLog();
            return null;
        }

        private string CmdSetWave(string[] args)
        {
            if (args.Length != 1 || !int.TryParse(args[0], out int wave) || wave < 1)
            {
                return "Usage: setWave <n>  (n >= 1)";
            }

            WaveManager2D waves = GameplayContext.Current != null ? GameplayContext.Current.WaveManager : null;
            if (waves == null) waves = FindAnyObjectByType<WaveManager2D>();
            if (waves == null) return "No wave manager in this scene.";

            int started = waves.JumpToWave(wave);
            return started == wave
                ? $"Killed everyone, started wave {started}."
                : $"Killed everyone, started wave {started} (clamped from {wave}).";
        }

        private string CmdShowWinScreen(string[] args)
        {
            WaveManager2D waves = GameplayContext.Current != null ? GameplayContext.Current.WaveManager : null;
            if (waves == null) waves = FindAnyObjectByType<WaveManager2D>();
            if (waves == null) return "No wave manager in this scene.";

            // Close first so the console's pause release doesn't override the victory screen's UI mode.
            SetOpen(false);
            waves.ForceWin();
            return "Run won.";
        }

        private string CmdKillEveryone(string[] args)
        {
            Enemy2D[] enemies = FindObjectsByType<Enemy2D>(FindObjectsInactive.Exclude);
            int killed = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].IsAlive && enemies[i].Kill()) killed++;
            }
            return killed == 1 ? "Killed 1 enemy." : $"Killed {killed} enemies.";
        }

        private void AppendLog(string line)
        {
            _log.Add(line);
            while (_log.Count > MaxLogLines) _log.RemoveAt(0);
            RefreshLog();
        }

        private void RefreshLog()
        {
            _sb.Clear();
            for (int i = 0; i < _log.Count; i++)
            {
                if (i > 0) _sb.Append('\n');
                _sb.Append(_log[i]);
            }
            _logLabel.SetText(_sb);
        }
    }
}
