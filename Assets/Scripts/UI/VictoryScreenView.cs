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
    /// "The spell is complete" victory screen, shown once the final wave is cleared. The world freezes, a warm
    /// golden wash and cinematic bars close in, sparks of ink drift upward, and a gold title, the run's stats and
    /// two plank buttons rise into place. Play again restarts the run from wave 1 on the same page; Main Menu
    /// leaves the run. Mirrors <see cref="DeathScreenView"/> in layout and timing.
    /// </summary>
    public sealed class VictoryScreenView : MonoBehaviour
    {
        private const int SortingOrder = 96; // HUD 10, wave reward 90, death 95, PauseCanvas 100
        private const string MainMenuScene = "MainMenu";

        // Timeline (unscaled seconds after the screen opens).
        private const float BackdropEnd = 1.3f;
        private const float BarsStart = 0.15f, BarsEnd = 0.9f;
        private const float TitleStart = 0.5f, TitleEnd = 1.5f;
        private const float DividerStart = 1.2f, DividerEnd = 1.8f;
        private const float SubtitleStart = 1.4f, SubtitleEnd = 1.9f;
        private const float StatsStart = 1.7f, StatStagger = 0.12f, StatPop = 0.45f, CountDuration = 0.8f;
        private const float ButtonsStart = 2.4f, ButtonStagger = 0.1f, ButtonPop = 0.4f;

        private const float BarHeight = 64f;
        private const float DividerWidth = 460f;
        private const int SparkCount = 28;

        private static readonly Color Night = new Color32(0x0D, 0x0A, 0x08, 255);
        private static readonly Color GoldTint = new Color32(0x3A, 0x28, 0x08, 255);
        private static readonly Color Gold = new Color32(0xF2, 0xC2, 0x4E, 255);
        private static readonly Color Sunlit = new Color32(0xFF, 0xEB, 0xA8, 255);
        private static readonly Color Cream = new Color32(0xF3, 0xE5, 0xC2, 255);
        private static readonly Color Muted = new Color32(0xB4, 0xA8, 0x96, 255);
        private static readonly Color Ink = new Color32(0x4A, 0x2E, 0x22, 255);
        private static readonly Color PrimaryOutline = new Color32(0x90, 0x62, 0x5D, 255);
        private static readonly Color SecondaryOutline = new Color(0.26f, 0.21f, 0.16f, 1f);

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
            public Color OutlineIdle;
            public TextMeshProUGUI Label;
            public float HoverT;
            public bool Hovered;
        }

        private sealed class Spark
        {
            public RectTransform Rect;
            public Image Image;
            public float X;
            public float Speed;
            public float Phase;
            public float Sway;
            public float Size;
        }

        private GameObject _root;
        private Image _backdrop;
        private Image _glowTop;
        private Image _glowBottom;
        private RectTransform _barTop;
        private RectTransform _barBottom;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _subtitle;
        private RectTransform _divider;
        private RectTransform _dividerGem;
        private CanvasGroup _dividerGroup;
        private TextMeshProUGUI _hint;
        private readonly Stat[] _stats = new Stat[4];
        private readonly Spark[] _sparks = new Spark[SparkCount];
        private PlankButton _again;
        private PlankButton _menu;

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
            if (FindAnyObjectByType<VictoryScreenView>() != null) return;

            var go = new GameObject("[VictoryScreenCanvas]");
            go.AddComponent<VictoryScreenView>().Build();
        }

        private void OnDestroy()
        {
            GameplayEvents.RunWon -= OnRunWon;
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

            // Frozen frame under a dark wash with a warm golden glow along the top and bottom edges.
            _backdrop = UiBuilderUtility.CreatePanel("Backdrop", root, Night);
            _backdrop.raycastTarget = true;
            UiBuilderUtility.StretchFull(_backdrop.rectTransform);

            _glowTop = UiBuilderUtility.CreatePanel("GlowTop", root, GoldTint);
            Place(_glowTop.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 260f), stretchX: true);
            _glowBottom = UiBuilderUtility.CreatePanel("GlowBottom", root, GoldTint);
            Place(_glowBottom.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 260f), stretchX: true);

            BuildSparks(root);

            _barTop = UiBuilderUtility.CreatePanel("BarTop", root, Color.black).rectTransform;
            Place(_barTop, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, BarHeight), stretchX: true);
            _barBottom = UiBuilderUtility.CreatePanel("BarBottom", root, Color.black).rectTransform;
            Place(_barBottom, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, BarHeight), stretchX: true);

            _title = UiBuilderUtility.CreateLabel("Title", root, "VICTORY", 84f, Gold);
            Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 205f), new Vector2(1100f, 100f));
            var glow = _title.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(0.3f, 0.17f, 0.02f, 0.85f);
            glow.effectDistance = new Vector2(3f, -3f);

            BuildDivider(root);

            _subtitle = UiBuilderUtility.CreateLabel("Subtitle", root, "", 22f, Muted, TextAlignmentOptions.Center, FontStyles.Normal);
            Place(_subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 118f), new Vector2(1000f, 34f));

            string[] labels = { "WAVES", "TIME", "COINS", "BLESSINGS" };
            for (int i = 0; i < _stats.Length; i++)
            {
                _stats[i] = BuildStat(root, labels[i], i);
            }

            _again = BuildButton(root, "Play again", new Vector2(-170f, -214f), primary: true, PlayAgain);
            _menu = BuildButton(root, "Main Menu", new Vector2(170f, -214f), primary: false, GoToMainMenu);

            _hint = UiBuilderUtility.CreateLabel("Hint", root, "Play again starts a new run from wave 1", 16f,
                new Color(Muted.r, Muted.g, Muted.b, 0.7f), TextAlignmentOptions.Center, FontStyles.Normal, addDropShadow: false);
            Place(_hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -266f), new Vector2(900f, 24f));

            GameplayEvents.RunWon += OnRunWon;
            _root.SetActive(false);
        }

        private void BuildSparks(RectTransform parent)
        {
            RectTransform layer = UiBuilderUtility.CreateRect("Sparks", parent);
            UiBuilderUtility.StretchFull(layer);

            for (int i = 0; i < _sparks.Length; i++)
            {
                var s = new Spark();
                s.Image = UiBuilderUtility.CreatePanel($"Spark_{i}", layer, Gold);
                s.Rect = s.Image.rectTransform;
                s.Rect.anchorMin = s.Rect.anchorMax = new Vector2(0.5f, 0f);
                s.Rect.pivot = new Vector2(0.5f, 0.5f);
                s.Rect.localRotation = Quaternion.Euler(0f, 0f, 45f);

                // Deterministic spread so every win looks the same, not jittery.
                float r = Mathf.Repeat(i * 0.61803f, 1f);
                s.X = Mathf.Lerp(-620f, 620f, r);
                s.Speed = 40f + Mathf.Repeat(i * 0.377f, 1f) * 70f;
                s.Phase = Mathf.Repeat(i * 0.2113f, 1f);
                s.Sway = 6f + Mathf.Repeat(i * 0.913f, 1f) * 14f;
                s.Size = 4f + Mathf.Repeat(i * 0.537f, 1f) * 6f;
                s.Rect.sizeDelta = new Vector2(s.Size, s.Size);
                _sparks[i] = s;
            }
        }

        private void BuildDivider(RectTransform parent)
        {
            _divider = UiBuilderUtility.CreateRect("Divider", parent);
            Place(_divider, new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(DividerWidth, 14f));
            _dividerGroup = _divider.gameObject.AddComponent<CanvasGroup>();

            Image line = UiBuilderUtility.CreatePanel("Line", _divider, new Color(Gold.r, Gold.g, Gold.b, 0.55f));
            Place(line.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 2f), stretchX: true);

            Image gem = UiBuilderUtility.CreatePanel("Gem", _divider, Gold);
            _dividerGem = gem.rectTransform;
            Place(_dividerGem, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f));
            _dividerGem.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image gemCore = UiBuilderUtility.CreatePanel("Core", _dividerGem, Sunlit);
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

            Image plate = UiBuilderUtility.CreatePanel("Plate", rt, new Color(0.1f, 0.08f, 0.06f, 0.85f));
            UiBuilderUtility.StretchFull(plate.rectTransform);
            Image edge = UiBuilderUtility.CreatePanel("Edge", rt, new Color(Gold.r, Gold.g, Gold.b, 0.8f));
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

            b.OutlineIdle = primary ? PrimaryOutline : SecondaryOutline;
            b.Outline = UiBuilderUtility.CreatePanel("Outline", rt, b.OutlineIdle);
            b.Outline.raycastTarget = true;
            UiBuilderUtility.StretchFull(b.Outline.rectTransform);
            Image bevel = UiBuilderUtility.CreatePanel("Bevel", rt, primary ? (Color)new Color32(0xC4, 0x9A, 0x6C, 255) : new Color(0.36f, 0.29f, 0.22f, 1f));
            UiBuilderUtility.StretchFull(bevel.rectTransform, 3f);
            Image face = UiBuilderUtility.CreatePanel("Face", rt, primary ? (Color)new Color32(0xE8, 0xCF, 0xA6, 255) : new Color(0.17f, 0.13f, 0.1f, 1f));
            UiBuilderUtility.StretchFull(face.rectTransform, 6f);

            b.Label = UiBuilderUtility.CreateLabel("Label", face.rectTransform, text, 22f, primary ? Ink : Cream,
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

        private void OnRunWon(int wavesCleared)
        {
            if (_open) return;

            GameplayContext ctx = GameplayContext.Current;
            SaveGameService saves = ctx != null ? ctx.Saves : null;
            int coins = ctx != null && ctx.Inventory != null ? ctx.Inventory.Coins : 0;
            int blessings = ctx != null && ctx.Buffs != null ? ctx.Buffs.History.Count : 0;
            float seconds = saves != null ? saves.PlaySeconds : Time.timeSinceLevelLoad;
            string page = saves != null ? saves.PageName : null;

            _stats[0].Target = wavesCleared;
            _stats[1].Target = seconds;
            _stats[2].Target = coins;
            _stats[3].Target = blessings;

            _subtitle.text = string.IsNullOrEmpty(page)
                ? $"All {wavesCleared} waves cleared. The spell is complete."
                : $"All {wavesCleared} waves cleared. <color=#F3E5C2>{page}</color> is written in gold.";

            _open = true;
            _leaving = false;
            _openTime = Time.unscaledTime;
            _root.SetActive(true);
            ApplyPose(0f);

            TimeScaleService.SetMenuPaused(this, true);
            _input = InputReader.Instance;
            _input.SetUIMode();
            AudioManager.Instance.PlayUi("rune_success", 1f);
        }

        private void PlayAgain()
        {
            if (!CanAct(_again)) return;
            _leaving = true;
            AudioManager.Instance.PlayUi("ui_click");

            GameplayContext ctx = GameplayContext.Current;
            string pageName = ctx != null && ctx.Saves != null ? ctx.Saves.PageName : SaveSystem.PendingName;
            SaveSystem.BeginRetry(null, pageName);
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
            // Backdrop: a bright golden flash that settles into a warm dark wash.
            float bd = EaseOutCubic(Phase(t, 0f, BackdropEnd));
            float flash = Mathf.Clamp01(1f - t / 0.4f);
            Color wash = Color.Lerp(Night, Gold, flash * 0.6f);
            wash.a = Mathf.Lerp(0.55f * flash, 0.95f, bd); // Linear colour space: UI alpha reads lighter than it looks
            _backdrop.color = wash;
            Color edge = GoldTint;
            edge.a = (0.4f + 0.08f * Mathf.Sin(t * 1.4f)) * bd;
            _glowTop.color = edge;
            _glowBottom.color = edge;

            float bars = EaseOutCubic(Phase(t, BarsStart, BarsEnd));
            _barTop.anchoredPosition = new Vector2(0f, Mathf.Lerp(BarHeight, 0f, bars));
            _barBottom.anchoredPosition = new Vector2(0f, Mathf.Lerp(-BarHeight, 0f, bars));

            // Sparks of golden ink drift up the screen and twinkle.
            float sparkIn = Phase(t, 0.3f, 1.4f);
            for (int i = 0; i < _sparks.Length; i++)
            {
                Spark s = _sparks[i];
                float travel = Mathf.Repeat(s.Phase + t * s.Speed / 820f, 1f);
                float y = Mathf.Lerp(-20f, 800f, travel);
                float x = s.X + Mathf.Sin((t + s.Phase * 6f) * 1.7f) * s.Sway;
                s.Rect.anchoredPosition = new Vector2(x, y);
                float twinkle = 0.55f + 0.45f * Mathf.Sin((t + s.Phase * 10f) * 5f);
                float fade = Mathf.Sin(travel * Mathf.PI);
                Color c = Color.Lerp(Gold, Sunlit, twinkle);
                c.a = sparkIn * fade * twinkle * 0.85f;
                s.Image.color = c;
            }

            // Title: rises and swells from wide tracking, then shimmers between gold and sunlight.
            float ti = EaseOutCubic(Phase(t, TitleStart, TitleEnd));
            _title.characterSpacing = Mathf.Lerp(52f, 12f, ti);
            _title.rectTransform.anchoredPosition = new Vector2(0f, 205f + Mathf.Lerp(-24f, 0f, ti));
            float pop = EaseOutBack(Phase(t, TitleStart, TitleEnd), 1.6f);
            _title.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, pop);
            float pulse = t > TitleEnd ? 0.5f + 0.5f * Mathf.Sin((t - TitleEnd) * 2.2f) : 0f;
            Color tc = Color.Lerp(Gold, Sunlit, pulse * 0.45f);
            tc.a = ti;
            _title.color = tc;

            float dv = EaseOutCubic(Phase(t, DividerStart, DividerEnd));
            _divider.sizeDelta = new Vector2(DividerWidth * dv, 14f);
            _dividerGroup.alpha = dv;
            _dividerGem.localScale = Vector3.one * EaseOutBack(dv, 2f);
            _dividerGem.localRotation = Quaternion.Euler(0f, 0f, 45f + Mathf.Max(0f, t - DividerEnd) * 40f);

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

            PoseButton(_again, t, ButtonsStart);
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
            b.Outline.color = Color.Lerp(b.Outline.color, b.Hovered ? Gold : b.OutlineIdle, Time.unscaledDeltaTime * 14f);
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
