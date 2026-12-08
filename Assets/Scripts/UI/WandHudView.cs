using Alchemy.Gameplay;
using Alchemy.SpellDrawing;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Reactive uGUI bottom-left HUD: Sprout Lands 5-heart pixel-snapped health panel + elemental wand charge orb.
    /// Zero per-frame polling: updates strictly on <see cref="LivingEntity2D.HealthChanged"/> and <see cref="SpellDrawingController.WandStateChanged"/>.
    /// </summary>
    public sealed class WandHudView : MonoBehaviour
    {
        private static readonly RectInt HeartPanelPx = new RectInt(8, 217, 95, 23);
        private static readonly RectInt HeartFullPx = new RectInt(0, 2, 15, 14);
        private static readonly RectInt HeartEmptyPx = new RectInt(32, 2, 15, 14);

        private const int HeartCount = 5;
        private const int HeartPitchPx = 17;
        private const int HeartInsetPx = 6;
        private const float HeartScale = 3f;
        private const float OrbSize = 74f;
        private const float ScreenMargin = 20f;
        private const float OrbSpacing = 14f;

        private static readonly string[] CachedChargeLabels = BuildChargeStrings(64);

        private PlayerController2D _player;
        private SpellDrawingController _spells;
        private Texture2D _heartSheet;

        private RectTransform _heartsRoot;
        private RawImage[] _heartFills;
        private Image _fallbackHpFill;

        private RectTransform _orbRoot;
        private Image _orbOuterRing;
        private TextMeshProUGUI _chargeCountLabel;
        private GameObject _pillRoot;
        private RectTransform _pillRect;
        private TextMeshProUGUI _pillLabel;

        private static string[] BuildChargeStrings(int max)
        {
            var arr = new string[max + 1];
            for (int i = 0; i <= max; i++) arr[i] = i.ToString();
            return arr;
        }

        public void Initialize(RectTransform parent, PlayerController2D player, SpellDrawingController spells)
        {
            _player = player;
            _spells = spells;
            _heartSheet = spells != null ? spells.heartSheet : null;

            BuildHierarchy(parent);
            SubscribeEvents();
            RefreshHealth();
            RefreshWandOrb();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void SubscribeEvents()
        {
            if (_player != null)
            {
                _player.HealthChanged += OnPlayerHealthChanged;
            }
            if (_spells != null)
            {
                _spells.WandStateChanged += RefreshWandOrb;
            }
        }

        private void UnsubscribeEvents()
        {
            if (_player != null)
            {
                _player.HealthChanged -= OnPlayerHealthChanged;
            }
            if (_spells != null)
            {
                _spells.WandStateChanged -= RefreshWandOrb;
            }
        }

        private void OnPlayerHealthChanged(float current, float max)
        {
            RefreshHealth();
        }

        private void BuildHierarchy(RectTransform parent)
        {
            float heartsWidth;

            if (_heartSheet != null)
            {
                heartsWidth = HeartPanelPx.width * HeartScale;
                float heartsHeight = HeartPanelPx.height * HeartScale;

                RawImage panelRaw = UiBuilderUtility.CreateRawImage(
                    "HeartsPanel",
                    parent,
                    _heartSheet,
                    ToUvRect(_heartSheet, HeartPanelPx));

                _heartsRoot = panelRaw.rectTransform;
                _heartsRoot.anchorMin = _heartsRoot.anchorMax = Vector2.zero;
                _heartsRoot.pivot = Vector2.zero;
                _heartsRoot.anchoredPosition = new Vector2(ScreenMargin, 0f);
                _heartsRoot.sizeDelta = new Vector2(heartsWidth, heartsHeight);

                _heartFills = new RawImage[HeartCount];
                Rect emptyUv = ToUvRect(_heartSheet, HeartEmptyPx);
                Rect fullUv = ToUvRect(_heartSheet, HeartFullPx);

                for (int i = 0; i < HeartCount; i++)
                {
                    float localX = (HeartInsetPx + i * HeartPitchPx) * HeartScale;
                    float localTopOffset = HeartInsetPx * HeartScale;

                    RawImage emptyHeart = UiBuilderUtility.CreateRawImage($"HeartEmpty_{i}", _heartsRoot, _heartSheet, emptyUv);
                    RectTransform emptyRt = emptyHeart.rectTransform;
                    emptyRt.anchorMin = emptyRt.anchorMax = new Vector2(0f, 1f);
                    emptyRt.pivot = new Vector2(0f, 1f);
                    emptyRt.anchoredPosition = new Vector2(localX, -localTopOffset);
                    emptyRt.sizeDelta = new Vector2(HeartEmptyPx.width * HeartScale, HeartEmptyPx.height * HeartScale);

                    RawImage fullHeart = UiBuilderUtility.CreateRawImage($"HeartFill_{i}", _heartsRoot, _heartSheet, fullUv);
                    RectTransform fullRt = fullHeart.rectTransform;
                    fullRt.anchorMin = fullRt.anchorMax = new Vector2(0f, 1f);
                    fullRt.pivot = new Vector2(0f, 1f);
                    fullRt.anchoredPosition = new Vector2(localX, -localTopOffset);
                    fullRt.sizeDelta = new Vector2(HeartFullPx.width * HeartScale, HeartFullPx.height * HeartScale);

                    _heartFills[i] = fullHeart;
                }
            }
            else
            {
                heartsWidth = 190f;
                Image bg = UiBuilderUtility.CreatePanel("FallbackHpBg", parent, new Color(0.08f, 0.09f, 0.14f, 0.92f));
                _heartsRoot = bg.rectTransform;
                _heartsRoot.anchorMin = _heartsRoot.anchorMax = Vector2.zero;
                _heartsRoot.pivot = Vector2.zero;
                _heartsRoot.anchoredPosition = new Vector2(ScreenMargin, ScreenMargin);
                _heartsRoot.sizeDelta = new Vector2(heartsWidth, 24f);

                _fallbackHpFill = UiBuilderUtility.CreatePanel("FallbackHpFill", _heartsRoot, new Color(0.92f, 0.28f, 0.34f, 1f));
                RectTransform fillRt = _fallbackHpFill.rectTransform;
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = new Vector2(3f, 3f);
                fillRt.offsetMax = new Vector2(-3f, -3f);
            }

            // Elemental Spell Charge Orb
            Sprite circleSprite = Core.ProceduralSpriteCache.GetCircleSprite(128);
            _orbOuterRing = UiBuilderUtility.CreatePanel("SpellOrbOuter", parent, new Color(0.42f, 0.48f, 0.58f, 0.95f), circleSprite);
            _orbRoot = _orbOuterRing.rectTransform;
            _orbRoot.anchorMin = _orbRoot.anchorMax = Vector2.zero;
            _orbRoot.pivot = Vector2.zero;
            _orbRoot.anchoredPosition = new Vector2(ScreenMargin + heartsWidth + OrbSpacing, ScreenMargin);
            _orbRoot.sizeDelta = new Vector2(OrbSize, OrbSize);

            Image orbInner = UiBuilderUtility.CreatePanel("SpellOrbInner", _orbRoot, new Color(0.08f, 0.14f, 0.26f, 0.95f), circleSprite);
            UiBuilderUtility.StretchFull(orbInner.rectTransform, 5f);

            _chargeCountLabel = UiBuilderUtility.CreateLabel("ChargeCount", _orbRoot, "0", 26f, Color.white);
            UiBuilderUtility.StretchFull(_chargeCountLabel.rectTransform, 0f);

            // Top Active Element Pill Tag
            Image pillBorder = UiBuilderUtility.CreatePanel("ActiveSpellPill", _orbRoot, new Color(1f, 1f, 1f, 0.25f));
            _pillRoot = pillBorder.gameObject;
            _pillRect = pillBorder.rectTransform;
            _pillRect.anchorMin = _pillRect.anchorMax = new Vector2(0.5f, 1f);
            _pillRect.pivot = new Vector2(0.5f, 0f);
            _pillRect.anchoredPosition = new Vector2(0f, 4f);
            _pillRect.sizeDelta = new Vector2(86f, 22f);

            Image pillBg = UiBuilderUtility.CreatePanel("PillInner", _pillRect, new Color(0.06f, 0.08f, 0.12f, 0.92f));
            UiBuilderUtility.StretchFull(pillBg.rectTransform, 1f);

            _pillLabel = UiBuilderUtility.CreateLabel("PillLabel", _pillRect, "", 13f, Color.white);
            UiBuilderUtility.StretchFull(_pillLabel.rectTransform, 0f);
            _pillRoot.SetActive(false);
        }

        public void RefreshHealth()
        {
            float hpNormalized = _player != null ? _player.HealthNormalized : 1f;

            if (_heartFills != null && _heartSheet != null)
            {
                for (int i = 0; i < HeartCount; i++)
                {
                    float fill = Mathf.Clamp01(hpNormalized * HeartCount - i);
                    int filledPx = Mathf.CeilToInt(fill * HeartFullPx.width - 0.001f);
                    RawImage heartImg = _heartFills[i];

                    if (filledPx <= 0)
                    {
                        heartImg.enabled = false;
                    }
                    else
                    {
                        heartImg.enabled = true;
                        heartImg.rectTransform.sizeDelta = new Vector2(filledPx * HeartScale, HeartFullPx.height * HeartScale);
                        heartImg.uvRect = ToUvRect(_heartSheet, new RectInt(HeartFullPx.x, HeartFullPx.y, filledPx, HeartFullPx.height));
                    }
                }
            }
            else if (_fallbackHpFill != null)
            {
                _fallbackHpFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(hpNormalized), 1f);
            }
        }

        public void RefreshWandOrb()
        {
            if (_orbOuterRing == null) return;

            SpellData activeSpell = _spells != null ? _spells.activeSpell : null;
            int charges = _spells != null ? Mathf.Max(0, _spells.remainingCharges) : 0;
            bool hasSpell = activeSpell != null && charges > 0;

            Color elemColor = hasSpell ? activeSpell.spellColor : new Color(0.42f, 0.48f, 0.58f, 1f);
            _orbOuterRing.color = new Color(elemColor.r, elemColor.g, elemColor.b, 0.95f);

            _chargeCountLabel.text = charges < CachedChargeLabels.Length
                ? CachedChargeLabels[charges]
                : charges.ToString();

            if (hasSpell)
            {
                string tag = activeSpell.displayName.ToUpperInvariant();
                float pillW = Mathf.Max(OrbSize + 8f, tag.Length * 9.5f + 18f);
                _pillRect.sizeDelta = new Vector2(pillW, 22f);
                _pillLabel.text = tag;
                if (!_pillRoot.activeSelf) _pillRoot.SetActive(true);
            }
            else if (_pillRoot.activeSelf)
            {
                _pillRoot.SetActive(false);
            }
        }

        private static Rect ToUvRect(Texture2D tex, RectInt topDownPx)
        {
            float w = tex.width;
            float h = tex.height;
            return new Rect(
                topDownPx.x / w,
                1f - (topDownPx.y + topDownPx.height) / h,
                topDownPx.width / w,
                topDownPx.height / h);
        }
    }
}
