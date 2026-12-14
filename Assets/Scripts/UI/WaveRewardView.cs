using System.Collections;
using System.Collections.Generic;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Gameplay;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Post-wave blessing screen: dark backdrop with three cards that pop in. Pauses the game while open,
    /// applies the chosen <see cref="BuffData"/> to <see cref="PlayerBuffs"/>, lets the player reroll for coins,
    /// then releases the wave manager through <see cref="WaveRewardRequest.Close"/>.
    /// </summary>
    public sealed class WaveRewardView : MonoBehaviour
    {
        private const int SortingOrder = 90; // HUD is 10, PauseCanvas is 100
        private const int CardCount = 3;
        private const float CardWidth = 300f;
        private const float CardHeight = 390f;
        private const float CardSpacing = 340f;
        private const float OpenDelaySeconds = 1.4f;
        private const float PopDuration = 0.5f;
        private const float PopStagger = 0.12f;
        private const float CloseDelaySeconds = 0.9f;
        private const int RerollCost = 10;

        private static readonly Color BackdropColor = new Color32(0x11, 0x13, 0x1B, 242);
        private static readonly Color Cream = new Color32(0xF3, 0xE5, 0xC2, 255);
        private static readonly Color Muted = new Color32(0xA9, 0xB1, 0xC8, 255);
        private static readonly Color Ink = new Color32(0x4A, 0x2E, 0x22, 255);

        private static bool _hookRegistered;

        private sealed class Card
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public TextMeshProUGUI Key;
            public Image TagBg;
            public TextMeshProUGUI TagLabel;
            public Image IconAccent;
            public RawImage Icon;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Desc;
            public Image EffectMark;
            public TextMeshProUGUI Effect;
            public float HoverT;
            public bool Hovered;
            public BuffData Buff;
        }

        private readonly Card[] _cards = new Card[CardCount];
        private readonly List<BuffData> _offers = new List<BuffData>(CardCount);

        private CanvasGroup _rootGroup;
        private GameObject _root;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _status;
        private TextMeshProUGUI _coinLabel;
        private Image _rerollBg;
        private TextMeshProUGUI _rerollLabel;

        private WaveRewardRequest _request;
        private InputReader _input;
        private bool _open;
        private float _openTime;
        private int _chosen = -1;
        private float _closeAt;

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
            if (FindAnyObjectByType<WaveRewardView>() != null) return;

            var go = new GameObject("[WaveRewardCanvas]");
            go.AddComponent<WaveRewardView>().Build();
        }

        private void OnDestroy()
        {
            GameplayEvents.WaveRewardRequested -= OnRewardRequested;
            if (!_open) return;

            // Torn down while showing (scene change): release the pause and the wave manager.
            _open = false;
            TimeScaleService.SetMenuPaused(this, false);
            if (!TimeScaleService.IsMenuPaused)
            {
                _input?.SetGameplayMode();
            }
            CompleteRequest();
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

            Image backdrop = UiBuilderUtility.CreatePanel("Backdrop", transform, BackdropColor);
            backdrop.raycastTarget = true;
            _root = backdrop.gameObject;
            UiBuilderUtility.StretchFull(backdrop.rectTransform);
            _rootGroup = _root.AddComponent<CanvasGroup>();
            var rootRt = backdrop.rectTransform;

            _title = UiBuilderUtility.CreateLabel("Title", rootRt, "Wave 1 cleared", 44f, Cream);
            Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(900f, 60f));

            _status = UiBuilderUtility.CreateLabel("Status", rootRt, "", 20f, Muted, TextAlignmentOptions.Center, FontStyles.Normal);
            Place(_status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 205f), new Vector2(900f, 30f));

            for (int i = 0; i < CardCount; i++)
            {
                _cards[i] = BuildCard(rootRt, i);
            }

            BuildFooter(rootRt);

            GameplayEvents.WaveRewardRequested += OnRewardRequested;
            _root.SetActive(false);
        }

        private Card BuildCard(RectTransform parent, int index)
        {
            var card = new Card();

            RectTransform rt = UiBuilderUtility.CreateRect($"Card_{index}", parent);
            rt.sizeDelta = new Vector2(CardWidth, CardHeight);
            card.Rect = rt;
            card.Group = rt.gameObject.AddComponent<CanvasGroup>();

            // Pixel frame in the Sprout Lands plank palette.
            Image outline = UiBuilderUtility.CreatePanel("Outline", rt, new Color32(0x90, 0x62, 0x5D, 255));
            outline.raycastTarget = true;
            UiBuilderUtility.StretchFull(outline.rectTransform);
            Image bevel = UiBuilderUtility.CreatePanel("Bevel", rt, new Color32(0xC4, 0x9A, 0x6C, 255));
            UiBuilderUtility.StretchFull(bevel.rectTransform, 4f);
            Image face = UiBuilderUtility.CreatePanel("Face", rt, new Color32(0xE8, 0xCF, 0xA6, 255));
            UiBuilderUtility.StretchFull(face.rectTransform, 8f);
            Image shade = UiBuilderUtility.CreatePanel("Shade", face.rectTransform, new Color32(0xD7, 0xB0, 0x7F, 255));
            Place(shade.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 6f), stretchX: true);
            Image light = UiBuilderUtility.CreatePanel("Light", face.rectTransform, Cream);
            Place(light.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 4f), stretchX: true);

            RectTransform content = UiBuilderUtility.CreateRect("Content", rt);
            UiBuilderUtility.StretchFull(content, 22f);

            card.Key = UiBuilderUtility.CreateLabel("Key", content, "1", 22f, new Color32(0x7A, 0x56, 0x42, 255),
                TextAlignmentOptions.TopLeft, FontStyles.Bold, addDropShadow: false);
            Place(card.Key.rectTransform, new Vector2(0f, 1f), Vector2.zero, new Vector2(60f, 30f));

            card.TagBg = UiBuilderUtility.CreatePanel("TagBg", content, Color.white);
            Place(card.TagBg.rectTransform, new Vector2(1f, 1f), Vector2.zero, new Vector2(104f, 26f));
            card.TagLabel = UiBuilderUtility.CreateLabel("Tag", card.TagBg.rectTransform, "Common", 16f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: false);
            UiBuilderUtility.StretchFull(card.TagLabel.rectTransform);

            card.IconAccent = UiBuilderUtility.CreatePanel("IconAccent", content, Color.white);
            Place(card.IconAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -42f), new Vector2(104f, 104f));
            Image iconBg = UiBuilderUtility.CreatePanel("IconBg", card.IconAccent.rectTransform, Ink);
            UiBuilderUtility.StretchFull(iconBg.rectTransform, 5f);
            card.Icon = UiBuilderUtility.CreateRawImage("Icon", iconBg.rectTransform, null, new Rect(0f, 0f, 1f, 1f));
            RectTransform iconRt = card.Icon.rectTransform;
            iconRt.anchorMin = iconRt.anchorMax = iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = Vector2.zero;
            iconRt.sizeDelta = new Vector2(64f, 64f);

            card.Name = UiBuilderUtility.CreateLabel("Name", content, "Name", 29f, Ink,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: false);
            Place(card.Name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -158f), new Vector2(256f, 40f));

            card.Desc = UiBuilderUtility.CreateLabel("Desc", content, "", 18f, new Color32(0x5E, 0x40, 0x30, 255),
                TextAlignmentOptions.Top, FontStyles.Normal, addDropShadow: false);
            card.Desc.textWrappingMode = TextWrappingModes.Normal;
            card.Desc.overflowMode = TextOverflowModes.Ellipsis;
            Place(card.Desc.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -204f), new Vector2(250f, 84f));

            card.EffectMark = UiBuilderUtility.CreatePanel("EffectMark", content, new Color32(0xF4, 0xD3, 0x5E, 100));
            Place(card.EffectMark.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 34f), stretchX: true);
            card.Effect = UiBuilderUtility.CreateLabel("Effect", card.EffectMark.rectTransform, "", 22f, Ink,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: false);
            UiBuilderUtility.StretchFull(card.Effect.rectTransform);

            int captured = index;
            var pointer = rt.gameObject.AddComponent<RewardCardPointer>();
            pointer.HoverChanged = hovered => _cards[captured].Hovered = hovered;
            pointer.Clicked = () => Choose(captured);

            return card;
        }

        private void BuildFooter(RectTransform parent)
        {
            _rerollBg = UiBuilderUtility.CreatePanel("Reroll", parent, Cream);
            _rerollBg.raycastTarget = true;
            Place(_rerollBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -300f), new Vector2(240f, 54f));
            Image rerollInner = UiBuilderUtility.CreatePanel("Inner", _rerollBg.rectTransform, new Color32(0xE8, 0xCF, 0xA6, 255));
            UiBuilderUtility.StretchFull(rerollInner.rectTransform, 4f);

            var button = _rerollBg.gameObject.AddComponent<Button>();
            button.targetGraphic = _rerollBg;
            button.onClick.AddListener(Reroll);

            _rerollLabel = UiBuilderUtility.CreateLabel("Label", rerollInner.rectTransform, $"Reroll  -  {RerollCost}", 22f, Ink,
                TextAlignmentOptions.Center, FontStyles.Bold, addDropShadow: false);
            UiBuilderUtility.StretchFull(_rerollLabel.rectTransform);

            _coinLabel = UiBuilderUtility.CreateLabel("Coins", parent, "0", 28f, Cream, TextAlignmentOptions.MidlineRight);
            Place(_coinLabel.rectTransform, new Vector2(1f, 1f), new Vector2(-60f, -60f), new Vector2(240f, 40f));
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

        private void OnRewardRequested(WaveRewardRequest request)
        {
            if (_open || _request != null)
            {
                // A reward is already showing; do not block the wave manager.
                request.Close?.Invoke();
                return;
            }

            _request = request;
            StartCoroutine(OpenAfterDelay());
        }

        private IEnumerator OpenAfterDelay()
        {
            // Let the "WAVE CLEARED" banner and heal effect play before the screen takes over.
            yield return new WaitForSecondsRealtime(OpenDelaySeconds);
            while (TimeScaleService.IsMenuPaused) yield return null;

            Open();
        }

        private void Open()
        {
            if (_request == null) return;

            _offers.Clear();
            _offers.AddRange(BuffCatalog.Roll(CardCount));
            if (_offers.Count == 0)
            {
                CompleteRequest();
                return;
            }

            _open = true;
            _chosen = -1;
            _openTime = Time.unscaledTime;
            _root.SetActive(true);
            _rootGroup.alpha = 1f;

            _title.text = $"Wave {_request.Wave} cleared";
            _status.text = "Choose one blessing to carry into the next wave";
            Populate();
            RefreshCoins();
            ApplyCardPose(0f);

            TimeScaleService.SetMenuPaused(this, true);
            _input = InputReader.Instance;
            _input.SetUIMode();
            AudioManager.Instance.PlayUi("ui_pause");
        }

        private void Populate()
        {
            for (int i = 0; i < CardCount; i++)
            {
                Card card = _cards[i];
                bool has = i < _offers.Count;
                card.Rect.gameObject.SetActive(has);
                if (!has) continue;

                BuffData buff = _offers[i];
                card.Buff = buff;
                card.Hovered = false;
                card.HoverT = 0f;
                card.Key.text = (i + 1).ToString();
                card.Name.text = buff.displayName;
                card.Desc.text = buff.description;
                card.Effect.text = buff.EffectLabel;

                card.IconAccent.color = buff.accentColor;
                bool hasIcon = buff.HasIcon;
                card.Icon.enabled = hasIcon;
                if (hasIcon)
                {
                    card.Icon.texture = buff.iconTexture;
                    card.Icon.uvRect = buff.IconUv;
                }

                GetRarityColors(buff.rarity, out Color tagBg, out Color tagFg, out string tagText);
                card.TagBg.color = tagBg;
                card.TagLabel.color = tagFg;
                card.TagLabel.text = tagText;
            }
        }

        private static void GetRarityColors(BuffRarity rarity, out Color bg, out Color fg, out string text)
        {
            switch (rarity)
            {
                case BuffRarity.Rare:
                    bg = new Color32(0x6B, 0x4F, 0xA8, 255);
                    fg = Color.white;
                    text = "Rare";
                    break;
                case BuffRarity.Uncommon:
                    bg = new Color32(0x7B, 0xA2, 0x3F, 255);
                    fg = new Color32(0x1B, 0x2E, 0x0C, 255);
                    text = "Uncommon";
                    break;
                default:
                    bg = new Color32(0xC9, 0xA5, 0x7C, 255);
                    fg = new Color32(0x3A, 0x24, 0x18, 255);
                    text = "Common";
                    break;
            }
        }

        private void RefreshCoins()
        {
            int coins = _request != null && _request.Inventory != null ? _request.Inventory.Coins : 0;
            _coinLabel.text = $"Coins  {coins}";
        }

        private void Choose(int index)
        {
            if (!_open || _chosen >= 0 || index < 0 || index >= _offers.Count) return;

            _chosen = index;
            _closeAt = Time.unscaledTime + CloseDelaySeconds;
            BuffData buff = _offers[index];

            if (_request.Buffs != null)
            {
                _request.Buffs.Apply(buff.effect, buff.amount, buff.spellId);
            }

            _status.text = $"{buff.displayName} chosen. Starting the next wave...";
            AudioManager.Instance.PlayUi("ui_click");
        }

        private void Reroll()
        {
            if (!_open || _chosen >= 0) return;

            if (_request.Inventory == null || !_request.Inventory.TrySpendCoins(RerollCost))
            {
                _status.text = $"You need {RerollCost} coins to reroll";
                return;
            }

            _offers.Clear();
            _offers.AddRange(BuffCatalog.Roll(CardCount));
            Populate();
            RefreshCoins();
            _status.text = "Choose one blessing to carry into the next wave";
            _openTime = Time.unscaledTime;
            AudioManager.Instance.PlayUi("ui_click");
        }

        private void Finish()
        {
            _open = false;
            _root.SetActive(false);

            TimeScaleService.SetMenuPaused(this, false);
            if (!TimeScaleService.IsMenuPaused)
            {
                _input?.SetGameplayMode();
            }

            if (_chosen >= 0 && _chosen < _offers.Count)
            {
                GameplayContext ctx = GameplayContext.Current;
                if (ctx != null && ctx.Player != null)
                {
                    BuffData buff = _offers[_chosen];
                    ctx.Player.SpawnHeadPopup(buff.EffectLabel, buff.accentColor, 16);
                }
            }

            CompleteRequest();
        }

        private void CompleteRequest()
        {
            WaveRewardRequest request = _request;
            _request = null;
            request?.Close?.Invoke();
        }

        // ------------------------------------------------------------ animation

        private void Update()
        {
            if (!_open) return;

            float elapsed = Time.unscaledTime - _openTime;
            ApplyCardPose(elapsed);

            if (_chosen >= 0 && Time.unscaledTime >= _closeAt)
            {
                Finish();
            }
        }

        private void ApplyCardPose(float elapsed)
        {
            float dt = Time.unscaledDeltaTime;
            int shown = Mathf.Min(CardCount, _offers.Count);

            for (int i = 0; i < shown; i++)
            {
                Card card = _cards[i];

                float p = Mathf.Clamp01((elapsed - i * PopStagger) / PopDuration);
                float scale;
                float lift;
                float alpha;
                if (p < 0.55f)
                {
                    float k = p / 0.55f;
                    k = 1f - (1f - k) * (1f - k);
                    scale = Mathf.Lerp(0.55f, 1.07f, k);
                    lift = Mathf.Lerp(-60f, 14f, k);
                    alpha = k;
                }
                else
                {
                    float k = (p - 0.55f) / 0.45f;
                    scale = Mathf.Lerp(1.07f, 1f, k);
                    lift = Mathf.Lerp(14f, 0f, k);
                    alpha = 1f;
                }

                card.HoverT = Mathf.MoveTowards(card.HoverT, card.Hovered && _chosen < 0 ? 1f : 0f, dt * 8f);
                lift += card.HoverT * 12f;

                if (_chosen >= 0)
                {
                    if (i == _chosen)
                    {
                        scale *= 1.06f;
                        lift += 16f;
                    }
                    else
                    {
                        alpha *= 0.3f;
                    }
                }

                float baseX = (i - (shown - 1) * 0.5f) * CardSpacing;
                card.Rect.anchoredPosition = new Vector2(baseX, -10f + lift);
                card.Rect.localScale = new Vector3(scale, scale, 1f);
                card.Group.alpha = alpha;
                card.Group.blocksRaycasts = p >= 0.5f && _chosen < 0;
            }

            if (_rerollBg != null)
            {
                bool canAfford = _request != null && _request.Inventory != null && _request.Inventory.Coins >= RerollCost;
                _rerollBg.color = _chosen >= 0 ? new Color(Cream.r, Cream.g, Cream.b, 0.3f)
                    : canAfford ? Cream : new Color(Cream.r * 0.7f, Cream.g * 0.7f, Cream.b * 0.7f, 1f);
            }
        }
    }
}
