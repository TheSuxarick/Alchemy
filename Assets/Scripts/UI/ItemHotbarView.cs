using Alchemy.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Bottom item hotbar, to the right of the hearts and mana globe. Slots are the Sprout Lands pack's
    /// big inventory frames at 1.5x with the pack's 32x32 emoji icons. Updates only on inventory events.
    /// </summary>
    public sealed class ItemHotbarView : MonoBehaviour
    {
        private const string SkinResourcePath = "UI/ItemHotbarSkin";
        private const float PixelScale = 1.5f;
        private const float SlotWidth = 44f * PixelScale;   // pack big slot sprite is 44x46 px
        private const float SlotHeight = 46f * PixelScale;
        private const float IconSize = 32f * PixelScale;
        private const float SlotSpacing = 6f;
        private const float BottomMargin = 12f;
        private const float GapFromGlobe = 12f;
        private const float CoinIconSize = 32f;

        private static readonly Color CountColor = new Color32(0x4A, 0x2E, 0x22, 255);
        private static readonly Color FallbackSlot = new Color(0.91f, 0.81f, 0.65f, 1f);
        private static readonly Color FallbackSlotSelected = new Color(0.67f, 0.47f, 0.35f, 1f);

        private PlayerInventory _inventory;
        private ItemHotbarSkin _skin;
        private Image[] _slotFrames;
        private RawImage[] _icons;
        private TextMeshProUGUI[] _counts;
        private TextMeshProUGUI _coinLabel;

        public void Initialize(RectTransform parent, PlayerInventory inventory)
        {
            _inventory = inventory;
            _skin = Resources.Load<ItemHotbarSkin>(SkinResourcePath);

            BuildHierarchy(parent);
            _inventory.Changed += Refresh;
            _inventory.SelectionChanged += OnSelectionChanged;
            _inventory.CoinsChanged += OnCoinsChanged;
            Refresh();
            OnCoinsChanged(_inventory.Coins);
        }

        private void OnDestroy()
        {
            if (_inventory == null) return;
            _inventory.Changed -= Refresh;
            _inventory.SelectionChanged -= OnSelectionChanged;
            _inventory.CoinsChanged -= OnCoinsChanged;
        }

        private void OnCoinsChanged(int coins)
        {
            if (_coinLabel != null) _coinLabel.text = coins.ToString();
        }

        private void OnSelectionChanged(int index)
        {
            Refresh();
        }

        private void BuildHierarchy(RectTransform parent)
        {
            int count = _inventory.SlotCount;
            RectTransform root = UiBuilderUtility.CreateRect("ItemHotbar", parent);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(WandHudView.ClusterRightEdgeX + GapFromGlobe, BottomMargin);
            root.sizeDelta = new Vector2(count * SlotWidth + (count - 1) * SlotSpacing, SlotHeight);

            _slotFrames = new Image[count];
            _icons = new RawImage[count];
            _counts = new TextMeshProUGUI[count];

            for (int i = 0; i < count; i++)
            {
                Image frame = UiBuilderUtility.CreatePanel($"Slot_{i}", root, FallbackSlot, _skin != null ? _skin.slotNormal : null);
                RectTransform frameRt = frame.rectTransform;
                frameRt.anchorMin = frameRt.anchorMax = new Vector2(0f, 0.5f);
                frameRt.pivot = new Vector2(0f, 0.5f);
                frameRt.anchoredPosition = new Vector2(i * (SlotWidth + SlotSpacing), 0f);
                frameRt.sizeDelta = new Vector2(SlotWidth, SlotHeight);
                _slotFrames[i] = frame;

                RawImage icon = UiBuilderUtility.CreateRawImage("Icon", frameRt, null, new Rect(0f, 0f, 1f, 1f));
                RectTransform iconRt = icon.rectTransform;
                iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
                iconRt.pivot = new Vector2(0.5f, 0.5f);
                iconRt.anchoredPosition = Vector2.zero;
                iconRt.sizeDelta = new Vector2(IconSize, IconSize);
                _icons[i] = icon;

                TextMeshProUGUI label = UiBuilderUtility.CreateLabel("Count", frameRt, "", 20f, CountColor, TextAlignmentOptions.BottomRight, FontStyles.Bold, addDropShadow: false);
                RectTransform labelRt = label.rectTransform;
                UiBuilderUtility.StretchFull(labelRt, 4f);
                _counts[i] = label;
            }

            BuildCoinCounter(root);
        }

        // Coin icon + total above the first slot.
        private void BuildCoinCounter(RectTransform root)
        {
            ItemData coin = CoinPickup2D.CoinItem;
            float x = 0f;

            if (coin != null && coin.HasIcon)
            {
                RawImage icon = UiBuilderUtility.CreateRawImage("CoinIcon", root, coin.iconSheet, coin.IconUv);
                RectTransform iconRt = icon.rectTransform;
                iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 1f);
                iconRt.pivot = new Vector2(0f, 0f);
                iconRt.anchoredPosition = new Vector2(0f, 4f);
                iconRt.sizeDelta = new Vector2(CoinIconSize, CoinIconSize);
                x = CoinIconSize + 4f;
            }

            _coinLabel = UiBuilderUtility.CreateLabel("CoinCount", root, "0", 24f, Color.white, TextAlignmentOptions.MidlineLeft);
            RectTransform labelRt = _coinLabel.rectTransform;
            labelRt.anchorMin = labelRt.anchorMax = new Vector2(0f, 1f);
            labelRt.pivot = new Vector2(0f, 0f);
            labelRt.anchoredPosition = new Vector2(x, 4f);
            labelRt.sizeDelta = new Vector2(120f, CoinIconSize);
        }

        private void Refresh()
        {
            if (_inventory == null) return;

            for (int i = 0; i < _slotFrames.Length; i++)
            {
                PlayerInventory.Slot slot = _inventory.GetSlot(i);
                bool selected = i == _inventory.SelectedIndex;

                Image frame = _slotFrames[i];
                if (_skin != null && _skin.slotNormal != null)
                {
                    frame.sprite = selected && _skin.slotSelected != null ? _skin.slotSelected : _skin.slotNormal;
                    frame.color = Color.white;
                }
                else
                {
                    frame.color = selected ? FallbackSlotSelected : FallbackSlot;
                }

                bool hasItem = !slot.IsEmpty && slot.item.HasIcon;
                _icons[i].enabled = hasItem;
                if (hasItem)
                {
                    _icons[i].texture = slot.item.iconSheet;
                    _icons[i].uvRect = slot.item.IconUv;
                }

                _counts[i].text = !slot.IsEmpty && slot.count > 1 ? slot.count.ToString() : string.Empty;
            }
        }
    }
}
