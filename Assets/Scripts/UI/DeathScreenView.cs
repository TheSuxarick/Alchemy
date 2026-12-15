using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Gameplay;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// "The ink runs dry" death screen. When the player falls the world freezes on that frame, the wizard
    /// topples and fades to ash grey, cinematic bars close in, and a crimson title, the run's stats and two
    /// plank buttons rise over a darkened scene. Try again reloads the scene from the last cleared wave's
    /// checkpoint; Main Menu leaves the run (the page keeps its last autosave).
    /// </summary>
    public sealed class DeathScreenView : MonoBehaviour
    {
        private const int SortingOrder = 95; // HUD 10, wave reward 90, PauseCanvas 100
        private const string MainMenuScene = "MainMenu";

        // Timeline (unscaled seconds after death).
        private const float ToppleEnd = 0.55f;
        private const float BackdropEnd = 1.3f;
        private const float BarsStart = 0.15f, BarsEnd = 0.9f;
        private const float TitleStart = 0.7f, TitleEnd = 1.7f;
        private const float DividerStart = 1.4f, DividerEnd = 2.0f;
        private const float SubtitleStart = 1.6f, SubtitleEnd = 2.1f;
        private const float StatsStart = 1.9f, StatStagger = 0.12f, StatPop = 0.45f, CountDuration = 0.8f;
        private const float ButtonsStart = 2.6f, ButtonStagger = 0.1f, ButtonPop = 0.4f;

        private const float BarHeight = 64f;
        private const float DividerWidth = 460f;

        private static readonly Color Night = new Color32(0x0B, 0x08, 0x0E, 255);
        private static readonly Color BloodTint = new Color32(0x3A, 0x08, 0x10, 255);
        private static readonly Color Crimson = new Color32(0xE0, 0x4A, 0x4F, 255);
        private static readonly Color Ember = new Color32(0xFF, 0x9A, 0x7A, 255);
        private static readonly Color Cream = new Color32(0xF3, 0xE5, 0xC2, 255);
        private static readonly Color Muted = new Color32(0xA9, 0xA0, 0xAE, 255);
        private static readonly Color Ink = new Color32(0x4A, 0x2E, 0x22, 255);
        private static readonly Color Ash = new Color(0.62f, 0.58f, 0.66f, 1f);

        private static bool _hookRegistered;

        private sealed class Stat
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public TextMeshProUGUI Value;
            public float Target;
            public bool IsTime;
        }

        private sealed class PlankButton
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image Outline;
            public Image Face;
            public TextMeshProUGUI Label;
            public float HoverT;
            public bool Hovered;
        }

        private GameObject _root;
        private Image _backdrop;
        private Image _vignetteTop;
        private Image _vignetteBottom;
        private RectTransform _barTop;
        private RectTransform _barBottom;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _subtitle;
        private RectTransform _divider;
        private RectTransform _dividerGem;
        private CanvasGroup _dividerGroup;
        private TextMeshProUGUI _hint;
        private readonly Stat[] _stats = new Stat[4];
        private PlankButton _retry;
        private PlankButton _menu;

        private PlayerController2D _player;
        private Transform _playerVisual;
        private SpriteRenderer[] _playerSprites;
        private Color[] _playerColors;
        private float _toppleSign = 1f;

        private InputReader _input;
        private bool _open;
        private bool _leaving;
        private float _openTime;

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
            if (FindAnyObjectByType<DeathScreenView>() != null) return;

            var go = new GameObject("[DeathScreenCanvas]");
            go.AddComponent<DeathScreenView>().Build();
        }

        private void OnDestroy()
        {
            GameplayEvents.PlayerDied -= OnPlayerDied;
            if (!_open) return;
            _open = false;
            TimeScaleService.SetMenuPaused(this, false);
        }

        // ---------------------------------------------------------------- build

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            gameObject.AddComponent<GraphicRaycaster>();

            RectTransform root = UiBuilderUtility.CreateRect("Root", transform);
            UiBuilderUtility.StretchFull(root);
            _root = root.gameObject;

            // Darkened freeze-frame: a near-black wash plus a blood-red fall-off at the top and bottom edges.
            _backdrop = UiBuilderUtility.CreatePanel("Backdrop", root, Night);
            _backdrop.raycastTarget = true;
            UiBuilderUtility.StretchFull(_backdrop.rectTransform);

            _vignetteTop = UiBuilderUtility.CreatePanel("BloodTop", root, BloodTint);
            Place(_vignetteTop.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 260f), stretchX: true);
            _vignetteBottom = UiBuilderUtility.CreatePanel("BloodBottom", root, BloodTint);
            Place(_vignetteBottom.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 260f), stretchX: true);

            _barTop = UiBuilderUtility.CreatePanel("BarTop", root, Color.black).rectTransform;
            Place(_barTop, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, BarHeight), stretchX: true);
            _barBottom = UiBuilderUtility.CreatePanel("BarBottom", root, Color.black).rectTransform;
            Place(_barBottom, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, BarHeight), stretchX: true);

            _title = UiBuilderUtility.CreateLabel("Title", root, "YOU HAVE FALLEN", 76f, Crimson);
            Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 205f), new Vector2(1100f, 96f));
            var glow = _title.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(0.25f, 0.02f, 0.05f, 0.85f);
            glow.effectDistance = new Vector2(3f, -3f);

            BuildDivider(root);

            _subtitle = UiBuilderUtility.CreateLabel("Subtitle", root, "", 22f, Muted, TextAlignmentOptions.Center, FontStyles.Normal);
            Place(_subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 118f), new Vector2(1000f, 34f));

            string[] labels = { "WAVE", "TIME", "COINS", "BLESSINGS" };
            for (int i = 0; i < _stats.Length; i++)
            {
                _stats[i] = BuildStat(root, labels[i], i);
            }

            _retry = BuildButton(root, "Try again", new Vector2(-170f, -214f), primary: true, Retry);
            _menu = BuildButton(root, "Main Menu", new Vector2(170f, -214f), primary: false, GoToMainMenu);

            _hint = UiBuilderUtility.CreateLabel("Hint", root, "", 16f, new Color(Muted.r, Muted.g, Muted.b, 0.7f),
                TextAlignmentOptions.Center, FontStyles.Normal, addDropShadow: false);
            Place(_hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -266f), new Vector2(900f, 24f));

            GameplayEvents.PlayerDied += OnPlayerDied;
            _root.SetActive(false);
        }

        private void BuildDivider(RectTransform parent)
        {
            _divider = UiBuilderUtility.CreateRect("Divider", parent);
            Place(_divider, new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(DividerWidth, 14f));
            _dividerGroup = _divider.gameObject.AddComponent<CanvasGroup>();

            Image line = UiBuilderUtility.CreatePanel("Line", _divider, new Color(Crimson.r, Crimson.g, Crimson.b, 0.55f));
            Place(line.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 2f), stretchX: true);

            // Small ink-drop diamond in the middle.
            Image gem = UiBuilderUtility.CreatePanel("Gem", _divider, Crimson);
            _dividerGem = gem.rectTransform;
            Place(_dividerGem, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            _dividerGem.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image gemCore = UiBuilderUtility.CreatePanel("Core", _dividerGem, Ember);
            UiBuilderUtility.StretchFull(gemCore.rectTransform, 3f);
        }

        private Stat BuildStat(RectTransform parent, string label, int index)
        {
            var stat = new Stat();
            RectTransform rt = UiBuilderUtility.CreateRect($"Stat_{label}", parent);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(170f, 88f);
            stat.Rect = rt;
            stat.Group = rt.gameObject.AddComponent<CanvasGroup>();

            // Dark plate with a thin crimson top edge.
            Image plate = UiBuilderUtility.CreatePanel("Plate", rt, new Color(0.09f, 0.06f, 0.09f, 0.85f));
            UiBuilderUtility.StretchFull(plate.rectTransform);
            Image edge = UiBuilderUtility.CreatePanel("Edge", rt, new Color(Crimson.r, Crimson.g, Crimson.b, 0.8f));
            Place(edge.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), stretchX: true);

            stat.Value = UiBuilderUtility.CreateLabel("Value", rt, "0", 38f, Cream);
            Place(stat.Value.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(170f, 48f));

            TextMeshProUGUI caption = UiBuilderUtility.CreateLabel("Label", rt, label, 15f, Muted,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: false);
            caption.characterSpacing = 6f;
            Place(caption.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(170f, 22f));

            stat.IsTime = index == 1;
            return stat;
        }

        private PlankButton BuildButton(RectTransform parent, string text, Vector2 position, bool primary, System.Action onClick)
        {
            var b = new PlankButton();
            RectTransform rt = UiBuilderUtility.CreateRect($"Button_{text}", parent);
            Place(rt, new Vector2(0.5f, 0.5f), position, new Vector2(310f, 56f));
            rt.pivot = new Vector2(0.5f, 0.5f);
            b.Rect = rt;
            b.Group = rt.gameObject.AddComponent<CanvasGroup>();

            // Same plank frame as the blessing cards, darker for the secondary action.
            b.Outline = UiBuilderUtility.CreatePanel("Outline", rt, primary ? (Color)new Color32(0x90, 0x62, 0x5D, 255) : new Color(0.24f, 0.18f, 0.2f, 1f));
            b.Outline.raycastTarget = true;
            UiBuilderUtility.StretchFull(b.Outline.rectTransform);
            Image bevel = UiBuilderUtility.CreatePanel("Bevel", rt, primary ? (Color)new Color32(0xC4, 0x9A, 0x6C, 255) : new Color(0.33f, 0.26f, 0.28f, 1f));
            UiBuilderUtility.StretchFull(bevel.rectTransform, 3f);
            b.Face = UiBuilderUtility.CreatePanel("Face", rt, primary ? (Color)new Color32(0xE8, 0xCF, 0xA6, 255) : new Color(0.16f, 0.12f, 0.15f, 1f));
            UiBuilderUtility.StretchFull(b.Face.rectTransform, 6f);

            b.Label = UiBuilderUtility.CreateLabel("Label", b.Face.rectTransform, text, 22f, primary ? Ink : Cream,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: !primary);
            UiBuilderUtility.StretchFull(b.Label.rectTransform);

            var pointer = rt.gameObject.AddComponent<RewardCardPointer>();
            pointer.HoverChanged = hovered =>
            {
                if (hovered && !b.Hovered && _open && !_leaving) AudioManager.Instance.PlayUi("rune_stroke", 0.35f);
                b.Hovered = hovered;
            };
            pointer.Clicked = () => onClick();
            return b;
        }

        private static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size, bool stretchX = false)
        {
            if (stretchX)
            {
                rt.anchorMin = new Vector2(0f, anchor.y);
                rt.anchorMax = new Vector2(1f, anchor.y);
                rt.pivot = new Vector2(0.5f, anchor.y);
                rt.anchoredPosition = position;
                rt.sizeDelta = new Vector2(0f, size.y);
                return;
            }

            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        // ----------------------------------------------------------------- flow

        private void OnPlayerDied(PlayerController2D player)
        {
            if (_open) return;

            GameplayContext ctx = GameplayContext.Current;
            _player = player;
            CachePlayerVisual(player);

            int wave = ctx != null && ctx.WaveManager != null ? ctx.WaveManager.CurrentWave : 1;
            SaveGameService saves = ctx != null ? ctx.Saves : null;
            int coins = ctx != null && ctx.Inventory != null ? ctx.Inventory.Coins : 0;
            int blessings = ctx != null && ctx.Buffs != null ? ctx.Buffs.History.Count : 0;
            float seconds = saves != null ? saves.PlaySeconds : Time.timeSinceLevelLoad;
            int retryWave = saves != null ? saves.CheckpointWave + 1 : 1;
            string page = saves != null ? saves.PageName : null;

            _stats[0].Target = wave;
            _stats[1].Target = seconds;
            _stats[2].Target = coins;
            _stats[3].Target = blessings;

            _subtitle.text = string.IsNullOrEmpty(page)
                ? "The ink runs dry. Your spell is unwritten."
                : $"The ink runs dry on <color=#F3E5C2>{page}</color>.";
            _retry.Label.text = $"Try again  ·  Wave {retryWave}";
            _hint.text = retryWave > 1
                ? $"Try again rewinds to the end of wave {retryWave - 1}, with its coins and blessings"
                : "Try again starts the run over from wave 1";

            _open = true;
            _leaving = false;
            _openTime = Time.unscaledTime;
            _root.SetActive(true);
            ApplyPose(0f);

            TimeScaleService.SetMenuPaused(this, true);
            _input = InputReader.Instance;
            _input.SetUIMode();
            AudioManager.Instance.PlayUi("rune_fizzle", 0.9f);
        }

        private void CachePlayerVisual(PlayerController2D player)
        {
            _playerVisual = null;
            _playerSprites = null;
            if (player == null) return;

            _playerVisual = player.transform.Find("VisualRoot");
            _playerSprites = player.GetComponentsInChildren<SpriteRenderer>();
            _playerColors = new Color[_playerSprites.Length];
            for (int i = 0; i < _playerSprites.Length; i++) _playerColors[i] = _playerSprites[i].color;

            // Fall away from the cursor-facing side: the wizard sprite flips with facing.
            SpriteRenderer body = _playerVisual != null ? _playerVisual.GetComponent<SpriteRenderer>() : null;
            _toppleSign = body != null && body.flipX ? -1f : 1f;
        }

        private void Retry()
        {
            if (!CanAct(_retry)) return;
            _leaving = true;
            AudioManager.Instance.PlayUi("ui_click");

            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.Saves != null) ctx.Saves.PrepareRetry();
            PrefsSaveScheduler.FlushNow();
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void GoToMainMenu()
        {
            if (!CanAct(_menu)) return;
            _leaving = true;
            AudioManager.Instance.PlayUi("ui_click");
            PrefsSaveScheduler.FlushNow();
            SceneManager.LoadScene(MainMenuScene);
        }

        private bool CanAct(PlankButton b)
        {
            return _open && !_leaving && b.Group.blocksRaycasts;
        }

        // ------------------------------------------------------------ animation

        private void Update()
        {
            if (!_open) return;
            ApplyPose(Time.unscaledTime - _openTime);
        }

        private void ApplyPose(float t)
        {
            // Wizard topples over and drains to ash grey.
            float topple = EaseOutBack(Phase(t, 0f, ToppleEnd), 1.2f);
            if (_playerVisual != null)
            {
                _playerVisual.localRotation = Quaternion.Euler(0f, 0f, 90f * _toppleSign * topple);
            }
            if (_playerSprites != null)
            {
                float drain = EaseOutCubic(Phase(t, 0.1f, 1.2f));
                for (int i = 0; i < _playerSprites.Length; i++)
                {
                    if (_playerSprites[i] == null) continue;
                    Color c = Color.Lerp(_playerColors[i], Ash, drain);
                    c.a = _playerColors[i].a;
                    _playerSprites[i].color = c;
                }
            }

            // Backdrop: a quick red flash that settles into a dark wash.
            float bd = EaseOutCubic(Phase(t, 0f, BackdropEnd));
            float flash = Mathf.Clamp01(1f - t / 0.35f);
            Color wash = Color.Lerp(Night, BloodTint, flash * 0.8f);
            wash.a = Mathf.Lerp(0.6f * flash, 0.965f, bd); // Linear colour space: UI alpha reads much lighter than it looks here
            _backdrop.color = wash;
            Color blood = BloodTint;
            blood.a = 0.35f * bd;
            _vignetteTop.color = blood;
            _vignetteBottom.color = blood;

            float bars = EaseOutCubic(Phase(t, BarsStart, BarsEnd));
            _barTop.anchoredPosition = new Vector2(0f, Mathf.Lerp(BarHeight, 0f, bars));
            _barBottom.anchoredPosition = new Vector2(0f, Mathf.Lerp(-BarHeight, 0f, bars));

            // Title: letters gather in from wide tracking while it sinks into place, with a slow breathing glow.
            float ti = EaseOutCubic(Phase(t, TitleStart, TitleEnd));
            _title.characterSpacing = Mathf.Lerp(48f, 8f, ti);
            _title.rectTransform.anchoredPosition = new Vector2(0f, 205f + Mathf.Lerp(24f, 0f, ti));
            float pulse = t > TitleEnd ? 0.5f + 0.5f * Mathf.Sin((t - TitleEnd) * 2.2f) : 0f;
            Color tc = Color.Lerp(Crimson, Ember, pulse * 0.25f);
            tc.a = ti;
            _title.color = tc;

            float dv = EaseOutCubic(Phase(t, DividerStart, DividerEnd));
            _divider.sizeDelta = new Vector2(DividerWidth * dv, 14f);
            _dividerGroup.alpha = dv;
            _dividerGem.localScale = Vector3.one * EaseOutBack(dv, 2f);

            float st = EaseOutCubic(Phase(t, SubtitleStart, SubtitleEnd));
            Color sc = Muted;
            sc.a = st;
            _subtitle.color = sc;

            const float statSpacing = 190f;
            for (int i = 0; i < _stats.Length; i++)
            {
                Stat s = _stats[i];
                float start = StatsStart + i * StatStagger;
                float p = Phase(t, start, start + StatPop);
                float e = EaseOutBack(p, 1.6f);
                float x = (i - (_stats.Length - 1) * 0.5f) * statSpacing;
                s.Rect.anchoredPosition = new Vector2(x, -112f + Mathf.Lerp(-28f, 0f, e));
                s.Rect.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, e);
                s.Group.alpha = Mathf.Clamp01(p * 2f);

                float count = EaseOutCubic(Phase(t, start + 0.1f, start + 0.1f + CountDuration));
                float v = s.Target * count;
                s.Value.text = s.IsTime ? FormatTime(v) : Mathf.RoundToInt(v).ToString();
            }

            PoseButton(_retry, t, ButtonsStart);
            PoseButton(_menu, t, ButtonsStart + ButtonStagger);

            float hint = Phase(t, ButtonsStart + 0.4f, ButtonsStart + 0.9f);
            _hint.alpha = hint * 0.7f;
        }

        private void PoseButton(PlankButton b, float t, float start)
        {
            float p = Phase(t, start, start + ButtonPop);
            float e = EaseOutBack(p, 1.4f);
            b.HoverT = Mathf.MoveTowards(b.HoverT, b.Hovered && !_leaving ? 1f : 0f, Time.unscaledDeltaTime * 9f);

            float targetY = -214f + Mathf.Lerp(-24f, 0f, e) + b.HoverT * 5f;
            b.Rect.anchoredPosition = new Vector2(b.Rect.anchoredPosition.x, targetY);
            float scale = Mathf.Lerp(0.8f, 1f, e) * (1f + 0.05f * b.HoverT);
            b.Rect.localScale = new Vector3(scale, scale, 1f);
            b.Group.alpha = Mathf.Clamp01(p * 1.8f) * (_leaving ? 0.6f : 1f);
            b.Group.blocksRaycasts = p >= 0.6f && !_leaving;
            b.Outline.color = Color.Lerp(b.Outline.color, b.Hovered ? Crimson : (b == _retry ? (Color)new Color32(0x90, 0x62, 0x5D, 255) : new Color(0.24f, 0.18f, 0.2f, 1f)), Time.unscaledDeltaTime * 14f);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int h = total / 3600;
            int m = total / 60 % 60;
            int s = total % 60;
            return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
        }

        private static float Phase(float t, float start, float end)
        {
            return Mathf.Clamp01((t - start) / Mathf.Max(0.0001f, end - start));
        }

        private static float EaseOutCubic(float x)
        {
            float k = 1f - x;
            return 1f - k * k * k;
        }

        private static float EaseOutBack(float x, float overshoot)
        {
            float k = x - 1f;
            return 1f + (overshoot + 1f) * k * k * k + overshoot * k * k;
        }
    }
}
