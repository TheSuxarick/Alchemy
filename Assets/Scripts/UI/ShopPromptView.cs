using Alchemy.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Bottom-center pixel-art shop prompt styled with the menu's wooden/parchment frame and PixelifySans font.
    /// Subscribed to <see cref="GameplayEvents.ShopPromptChanged"/>.
    /// </summary>
    public sealed class ShopPromptView : MonoBehaviour
    {
        private static readonly Color OutlineColor = new Color32(0x90, 0x62, 0x5D, 255);
        private static readonly Color BevelColor = new Color32(0xC4, 0x9A, 0x6C, 255);
        private static readonly Color FaceColor = new Color32(0xE8, 0xCF, 0xA6, 255);
        private static readonly Color ShadeColor = new Color32(0xD7, 0xB0, 0x7F, 255);
        private static readonly Color LightColor = new Color32(0xF3, 0xE5, 0xC2, 255);
        private static readonly Color InkColor = new Color32(0x4A, 0x2E, 0x22, 255);
        private static readonly Color SubInkColor = new Color32(0x78, 0x52, 0x3D, 255);
        private static readonly Color AffordableColor = new Color32(0xA6, 0x5E, 0x00, 255);
        private static readonly Color TooExpensiveColor = new Color32(0xB8, 0x2E, 0x2E, 255);

        private GameObject _panelRoot;
        private RawImage _icon;
        private TextMeshProUGUI _titleLabel;
        private TextMeshProUGUI _priceLabel;
        private TextMeshProUGUI _keyLabel;

        public void Initialize(RectTransform parent)
        {
            BuildHierarchy(parent);
            GameplayEvents.ShopPromptChanged += ApplySnapshot;
            ApplySnapshot(GameplayEvents.CurrentShopPrompt);
        }

        private void OnDestroy()
        {
            GameplayEvents.ShopPromptChanged -= ApplySnapshot;
        }

        private void BuildHierarchy(RectTransform parent)
        {
            RectTransform rt = UiBuilderUtility.CreateRect("ShopPromptCard", parent);
            _panelRoot = rt.gameObject;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 92f);
            rt.sizeDelta = new Vector2(430f, 88f);

            // Menu-style layered wooden/parchment frame (matches WaveRewardView & DeathScreenView)
            Image outline = UiBuilderUtility.CreatePanel("Outline", rt, OutlineColor);
            UiBuilderUtility.StretchFull(outline.rectTransform, 0f);

            Image bevel = UiBuilderUtility.CreatePanel("Bevel", outline.rectTransform, BevelColor);
            UiBuilderUtility.StretchFull(bevel.rectTransform, 3f);

            Image face = UiBuilderUtility.CreatePanel("Face", bevel.rectTransform, FaceColor);
            UiBuilderUtility.StretchFull(face.rectTransform, 3f);

            Image shade = UiBuilderUtility.CreatePanel("Shade", face.rectTransform, ShadeColor);
            shade.rectTransform.anchorMin = new Vector2(0f, 0f);
            shade.rectTransform.anchorMax = new Vector2(1f, 0.22f);
            shade.rectTransform.offsetMin = Vector2.zero;
            shade.rectTransform.offsetMax = Vector2.zero;

            Image light = UiBuilderUtility.CreatePanel("Light", face.rectTransform, LightColor);
            light.rectTransform.anchorMin = new Vector2(0f, 0.88f);
            light.rectTransform.anchorMax = new Vector2(1f, 1f);
            light.rectTransform.offsetMin = Vector2.zero;
            light.rectTransform.offsetMax = Vector2.zero;

            // Left: framed potion icon
            Image iconFrame = UiBuilderUtility.CreatePanel("IconFrame", face.rectTransform, OutlineColor);
            RectTransform iconFrameRt = iconFrame.rectTransform;
            iconFrameRt.anchorMin = iconFrameRt.anchorMax = new Vector2(0f, 0.5f);
            iconFrameRt.pivot = new Vector2(0f, 0.5f);
            iconFrameRt.anchoredPosition = new Vector2(12f, 0f);
            iconFrameRt.sizeDelta = new Vector2(54f, 54f);

            Image iconBg = UiBuilderUtility.CreatePanel("IconBg", iconFrameRt, InkColor);
            UiBuilderUtility.StretchFull(iconBg.rectTransform, 3f);

            _icon = UiBuilderUtility.CreateRawImage("Icon", iconBg.rectTransform, null, new Rect(0f, 0f, 1f, 1f));
            UiBuilderUtility.StretchFull(_icon.rectTransform, 4f);

            // Middle: Item name & price
            _titleLabel = UiBuilderUtility.CreateLabel(
                "Title",
                face.rectTransform,
                "Potion",
                32f,
                InkColor,
                TextAlignmentOptions.Left,
                FontStyles.Bold,
                addDropShadow: false);
            RectTransform titleRt = _titleLabel.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0.5f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.offsetMin = new Vector2(76f, 0f);
            titleRt.offsetMax = new Vector2(-118f, -6f);

            _priceLabel = UiBuilderUtility.CreateLabel(
                "Price",
                face.rectTransform,
                "5 Coins",
                26f,
                AffordableColor,
                TextAlignmentOptions.Left,
                FontStyles.Bold,
                addDropShadow: false);
            RectTransform priceRt = _priceLabel.rectTransform;
            priceRt.anchorMin = new Vector2(0f, 0f);
            priceRt.anchorMax = new Vector2(1f, 0.5f);
            priceRt.offsetMin = new Vector2(76f, 6f);
            priceRt.offsetMax = new Vector2(-118f, 0f);

            // Right: Menu-style [F] Buy badge
            Image keyOutline = UiBuilderUtility.CreatePanel("KeyBadge", face.rectTransform, OutlineColor);
            RectTransform keyRt = keyOutline.rectTransform;
            keyRt.anchorMin = keyRt.anchorMax = new Vector2(1f, 0.5f);
            keyRt.pivot = new Vector2(1f, 0.5f);
            keyRt.anchoredPosition = new Vector2(-12f, 0f);
            keyRt.sizeDelta = new Vector2(100f, 44f);

            Image keyFill = UiBuilderUtility.CreatePanel("KeyFill", keyRt, LightColor);
            UiBuilderUtility.StretchFull(keyFill.rectTransform, 3f);

            _keyLabel = UiBuilderUtility.CreateLabel(
                "KeyText",
                keyFill.rectTransform,
                "[F] Buy",
                18f,
                InkColor,
                TextAlignmentOptions.Center,
                FontStyles.Bold,
                addDropShadow: false);
            UiBuilderUtility.StretchFull(_keyLabel.rectTransform, 0f);

            _panelRoot.SetActive(false);
        }

        private void ApplySnapshot(ShopPromptSnapshot snapshot)
        {
            if (_panelRoot == null) return;
            _panelRoot.SetActive(snapshot.IsVisible);
            if (!snapshot.IsVisible) return;

            _titleLabel.text = snapshot.ItemName;

            bool canAfford = snapshot.PlayerCoins >= snapshot.Price;
            _priceLabel.color = canAfford ? AffordableColor : TooExpensiveColor;
            _priceLabel.text = canAfford
                ? $"{snapshot.Price} Coins"
                : $"{snapshot.Price} Coins (need {snapshot.Price - snapshot.PlayerCoins})";

            if (_icon != null)
            {
                _icon.enabled = snapshot.IconTexture != null;
                _icon.texture = snapshot.IconTexture;
                _icon.uvRect = snapshot.IconUv;
            }
        }
    }
}
