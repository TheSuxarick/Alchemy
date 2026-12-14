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
        private const int GlobePx = 32;            // source pixels per side
        private const int GlobeBottomRows = 3;     // glass starts 3 source px above the bottom edge
        private const int GlobeInnerRows = 26;     // glass height in source px
        private const float OrbSize = GlobePx * HeartScale; // 96: same 3x pixel scale as the hearts
        private const float ScreenMargin = 20f;
        private const float OrbSpacing = 14f;
        private const float GlobeBottomMargin = 12f;

        private static readonly Color GlobeOutlineColor = new Color32(0x1B, 0x20, 0x30, 255);
        private static readonly Color GlobeGlassColor = new Color32(0x14, 0x23, 0x3F, 255);
        private static readonly Color NeutralRingColor = new Color32(0x6B, 0x7A, 0x94, 255);
        private static readonly Color LiquidBodyColor = new Color32(0x4C, 0x7C, 0xE8, 255);
        private static readonly Color LiquidMidColor = new Color32(0x6A, 0x95, 0xF2, 255);
        private static readonly Color LiquidSurfaceColor = new Color32(0xA9, 0xC6, 0xFF, 255);

        private static readonly Color HeatPillColor = new Color32(0xE8, 0x4A, 0x3A, 255);

        private static Sprite _globeOuterSprite;
        private static Sprite _globeRingSprite;
        private static Sprite _globeInnerSprite;

        /// <summary>Right edge (reference px from the screen's left) of the hearts + mana globe + charge badge cluster.</summary>
        public static float ClusterRightEdgeX => ScreenMargin + HeartPanelPx.width * HeartScale + OrbSpacing + OrbSize + 10f;

        private static readonly string[] CachedChargeLabels = BuildChargeStrings(64);

        private PlayerController2D _player;
        private SpellDrawingController _spells;
        private Texture2D _heartSheet;

        private RectTransform _heartsRoot;
        private RawImage[] _heartFills;
        private Image _fallbackHpFill;

        private RectTransform _orbRoot;
        private Image _orbOuterRing;
        private RectTransform _liquidRect;
        private RectTransform _costLine;
        private Image _pillBorder;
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
                _spells.ManaChanged += OnManaChanged;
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
                _spells.ManaChanged -= OnManaChanged;
            }
        }

        private void OnManaChanged(float current, float max)
        {
            RefreshWandOrb();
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

            // Mana globe: pixel-art glass orb. Liquid level = remaining wand charges / max charges.
            EnsureGlobeSprites();
            _orbRoot = UiBuilderUtility.CreateRect("ManaGlobe", parent);
            _orbRoot.anchorMin = _orbRoot.anchorMax = Vector2.zero;
            _orbRoot.pivot = Vector2.zero;
            _orbRoot.anchoredPosition = new Vector2(ScreenMargin + heartsWidth + OrbSpacing, GlobeBottomMargin);
            _orbRoot.sizeDelta = new Vector2(OrbSize, OrbSize);

            Image outline = UiBuilderUtility.CreatePanel("GlobeOutline", _orbRoot, GlobeOutlineColor, _globeOuterSprite);
            UiBuilderUtility.StretchFull(outline.rectTransform);

            _orbOuterRing = UiBuilderUtility.CreatePanel("GlobeRing", _orbRoot, NeutralRingColor, _globeRingSprite);
            UiBuilderUtility.StretchFull(_orbOuterRing.rectTransform);

            Image glass = UiBuilderUtility.CreatePanel("GlobeGlass", _orbRoot, GlobeGlassColor, _globeInnerSprite);
            UiBuilderUtility.StretchFull(glass.rectTransform);
            var mask = glass.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            _liquidRect = UiBuilderUtility.CreatePanel("Liquid", glass.rectTransform, LiquidBodyColor).rectTransform;
            _liquidRect.anchorMin = Vector2.zero;
            _liquidRect.anchorMax = new Vector2(1f, 0f);
            _liquidRect.offsetMin = _liquidRect.offsetMax = Vector2.zero;

            CreateLiquidRow("LiquidSurface", 0, LiquidSurfaceColor);
            CreateLiquidRow("LiquidSurface2", 1, LiquidMidColor);

            _costLine = UiBuilderUtility.CreatePanel("ShootCostLine", glass.rectTransform, new Color(1f, 1f, 1f, 0.6f)).rectTransform;
            _costLine.pivot = new Vector2(0.5f, 0.5f);
            _costLine.gameObject.SetActive(false);

            // Glass specular pixels (source-pixel coordinates, top-down).
            var shine = new Color(1f, 1f, 1f, 0.7f);
            CreateGlobePixel("Shine1", glass.rectTransform, 7, 9, 2, 1, shine);
            CreateGlobePixel("Shine2", glass.rectTransform, 6, 10, 1, 2, shine);
            CreateGlobePixel("Shine3", glass.rectTransform, 11, 6, 3, 1, shine);

            // Charge badge, bottom-right of the globe.
            Image badgeBorder = UiBuilderUtility.CreatePanel("ChargeBadge", _orbRoot, Color.white);
            RectTransform badgeRt = badgeBorder.rectTransform;
            badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 0f);
            badgeRt.pivot = new Vector2(1f, 0f);
            badgeRt.anchoredPosition = new Vector2(10f, -4f);
            badgeRt.sizeDelta = new Vector2(40f, 28f);
            Image badgeBg = UiBuilderUtility.CreatePanel("BadgeInner", badgeRt, GlobeOutlineColor);
            UiBuilderUtility.StretchFull(badgeBg.rectTransform, 3f);

            _chargeCountLabel = UiBuilderUtility.CreateLabel("ChargeCount", badgeRt, "0", 18f, Color.white);
            UiBuilderUtility.StretchFull(_chargeCountLabel.rectTransform, 0f);

            // Top Active Element Pill Tag
            Image pillBorder = UiBuilderUtility.CreatePanel("ActiveSpellPill", _orbRoot, new Color(1f, 1f, 1f, 0.25f));
            _pillBorder = pillBorder;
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

            if (_spells == null) return;

            SpellData activeSpell = _spells.activeSpell;
            bool hasSpell = activeSpell != null;
            bool canShoot = _spells.CanShootActiveSpell;
            float maxMana = Mathf.Max(1f, _spells.EffectiveMaxMana);

            // Ring: element colour when the next shot is affordable, washed out when it is not.
            Color elemColor = !hasSpell ? NeutralRingColor
                : canShoot ? activeSpell.spellColor
                : Color.Lerp(activeSpell.spellColor, NeutralRingColor, 0.65f);
            _orbOuterRing.color = new Color(elemColor.r, elemColor.g, elemColor.b, 1f);

            // Liquid level = current mana, snapped to whole source-pixel rows.
            float fill = Mathf.Clamp01(_spells.currentMana / maxMana);
            int rows = fill <= 0.0001f ? 0 : Mathf.Max(1, Mathf.RoundToInt(fill * GlobeInnerRows));
            _liquidRect.anchorMax = new Vector2(1f, (GlobeBottomRows + rows) / (float)GlobePx);
            _liquidRect.gameObject.SetActive(rows > 0);

            // Tick marking the shoot cost: liquid above the line = the next shot is affordable.
            if (_costLine != null)
            {
                float nextCost = hasSpell ? _spells.CurrentShootCost(activeSpell) : 0f;
                bool showLine = hasSpell && nextCost > 0f;
                _costLine.gameObject.SetActive(showLine);
                if (showLine)
                {
                    int costRow = Mathf.Clamp(Mathf.RoundToInt(nextCost / maxMana * GlobeInnerRows), 1, GlobeInnerRows);
                    float y = (GlobeBottomRows + costRow) / (float)GlobePx;
                    _costLine.anchorMin = new Vector2(0f, y);
                    _costLine.anchorMax = new Vector2(1f, y);
                    _costLine.anchoredPosition = Vector2.zero;
                    _costLine.sizeDelta = new Vector2(0f, OrbSize / GlobePx);
                }
            }

            // Badge: how many shots of the loaded spell the current mana pays for.
            int shots = Mathf.Max(0, _spells.ShotsAvailable);
            _chargeCountLabel.text = shots < CachedChargeLabels.Length
                ? CachedChargeLabels[shots]
                : shots.ToString();

            if (hasSpell)
            {
                // Variety feedback on the pill: "-50%" right after switching, "xN.N" while the spell is heated.
                float repeatMult = _spells.RepeatCostMultiplier(activeSpell);
                float heatFactor = Mathf.InverseLerp(1f, Mathf.Max(1.01f, _spells.maxCostMultiplier), repeatMult);
                string tag = activeSpell.displayName.ToUpperInvariant();
                if (_spells.IsFreshSwitch(activeSpell))
                {
                    tag += $" -{Mathf.RoundToInt((1f - _spells.EffectiveFreshSwitchMultiplier) * 100f)}%";
                }
                else if (repeatMult > 1.05f)
                {
                    tag += $" x{repeatMult:0.0}";
                }
                _pillBorder.color = Color.Lerp(new Color(1f, 1f, 1f, 0.25f), HeatPillColor, heatFactor);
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

        // One 3-screen-px row at the top of the liquid; row 0 = surface highlight, row 1 = mid tone.
        private void CreateLiquidRow(string name, int rowIndex, Color color)
        {
            Image row = UiBuilderUtility.CreatePanel(name, _liquidRect, color);
            RectTransform rt = row.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, OrbSize / GlobePx);
            rt.anchoredPosition = new Vector2(0f, -rowIndex * OrbSize / GlobePx);
        }

        private static void CreateGlobePixel(string name, RectTransform parent, int x, int yTopDown, int w, int h, Color color)
        {
            Image img = UiBuilderUtility.CreatePanel(name, parent, color);
            RectTransform rt = img.rectTransform;
            rt.anchorMin = new Vector2(x / (float)GlobePx, 1f - (yTopDown + h) / (float)GlobePx);
            rt.anchorMax = new Vector2((x + w) / (float)GlobePx, 1f - yTopDown / (float)GlobePx);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static void EnsureGlobeSprites()
        {
            if (_globeOuterSprite != null) return;
            _globeOuterSprite = BuildPixelCircle(GlobePx / 2f);
            _globeRingSprite = BuildPixelCircle(GlobePx / 2f - 1f);
            _globeInnerSprite = BuildPixelCircle(GlobePx / 2f - 3f);
        }

        private static Sprite BuildPixelCircle(float radius)
        {
            var tex = new Texture2D(GlobePx, GlobePx, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "ManaGlobeCircle"
            };
            float c = GlobePx / 2f;
            var px = new Color32[GlobePx * GlobePx];
            for (int y = 0; y < GlobePx; y++)
            {
                for (int x = 0; x < GlobePx; x++)
                {
                    float dx = x + 0.5f - c;
                    float dy = y + 0.5f - c;
                    px[y * GlobePx + x] = dx * dx + dy * dy < radius * radius
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, GlobePx, GlobePx), new Vector2(0.5f, 0.5f), GlobePx);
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
