using Alchemy.Core;
using Alchemy.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Bottom-right HUD hint for the grimoire: a parchment card (same wooden frame as the shop prompt) with a
    /// pixel spellbook and an [E] keycap on its corner. The key follows rebinds and refreshes when a menu closes.
    /// </summary>
    public sealed class BookHintView : MonoBehaviour
    {
        private const float PixelScale = 3f;
        private const float CardWidth = 66f;
        private const float CardHeight = 69f;
        private const float Margin = 12f;
        private const float KeySize = 28f;

        private static readonly Color OutlineColor = new Color32(0x90, 0x62, 0x5D, 255);
        private static readonly Color BevelColor = new Color32(0xC4, 0x9A, 0x6C, 255);
        private static readonly Color FaceColor = new Color32(0xE8, 0xCF, 0xA6, 255);
        private static readonly Color ShadeColor = new Color32(0xD7, 0xB0, 0x7F, 255);
        private static readonly Color LightColor = new Color32(0xF3, 0xE5, 0xC2, 255);
        private static readonly Color InkColor = new Color32(0x4A, 0x2E, 0x22, 255);

        // 16x16 spellbook, top row first. Cover and gold match the grimoire's own tab colours.
        private static readonly string[] BookPixels =
        {
            "................",
            ".oooooooooooooo.",
            ".odhhhhhhhhhhho.",
            ".odccccccccccco.",
            ".odcccccgccccco.",
            ".odccccgggcccco.",
            ".odcccgcccgccco.",
            ".odccgcccccgcco.",
            ".odcccgcccgccco.",
            ".odccccgggcccco.",
            ".odcccccgccccco.",
            ".odccccccccccco.",
            ".odpppppppppppo.",
            ".odssssssssssso.",
            ".oooooooooooooo.",
            "................",
        };

        private TextMeshProUGUI _keyLabel;
        private RectTransform _keyRect;
        private Texture2D _bookTexture;

        public void Initialize(RectTransform parent)
        {
            BuildHierarchy(parent);
            RefreshKeyLabel();
            TimeScaleService.MenuPauseChanged += OnMenuPauseChanged;
        }

        private void OnDestroy()
        {
            TimeScaleService.MenuPauseChanged -= OnMenuPauseChanged;
            if (_bookTexture != null) Destroy(_bookTexture);
        }

        // Rebinding happens in the settings book while paused, so pick up the new key when the menu closes.
        private void OnMenuPauseChanged(bool paused)
        {
            if (!paused) RefreshKeyLabel();
        }

        private void RefreshKeyLabel()
        {
            if (_keyLabel == null) return;
            string key = InputReader.Instance.GetToggleGrimoireKeyLabel();
            _keyLabel.text = key;
            float width = Mathf.Max(KeySize, 14f + key.Length * 11f);
            _keyRect.sizeDelta = new Vector2(width, KeySize);
        }

        private void BuildHierarchy(RectTransform parent)
        {
            RectTransform rt = UiBuilderUtility.CreateRect("BookHintCard", parent);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-Margin, Margin);
            rt.sizeDelta = new Vector2(CardWidth, CardHeight);

            Image outline = UiBuilderUtility.CreatePanel("Outline", rt, OutlineColor);
            UiBuilderUtility.StretchFull(outline.rectTransform, 0f);

            Image bevel = UiBuilderUtility.CreatePanel("Bevel", outline.rectTransform, BevelColor);
            UiBuilderUtility.StretchFull(bevel.rectTransform, 3f);

            Image face = UiBuilderUtility.CreatePanel("Face", bevel.rectTransform, FaceColor);
            UiBuilderUtility.StretchFull(face.rectTransform, 3f);

            Image shade = UiBuilderUtility.CreatePanel("Shade", face.rectTransform, ShadeColor);
            shade.rectTransform.anchorMin = new Vector2(0f, 0f);
            shade.rectTransform.anchorMax = new Vector2(1f, 0.16f);
            shade.rectTransform.offsetMin = Vector2.zero;
            shade.rectTransform.offsetMax = Vector2.zero;

            Image light = UiBuilderUtility.CreatePanel("Light", face.rectTransform, LightColor);
            light.rectTransform.anchorMin = new Vector2(0f, 0.9f);
            light.rectTransform.anchorMax = new Vector2(1f, 1f);
            light.rectTransform.offsetMin = Vector2.zero;
            light.rectTransform.offsetMax = Vector2.zero;

            _bookTexture = BuildBookTexture();
            RawImage book = UiBuilderUtility.CreateRawImage("Book", face.rectTransform, _bookTexture, new Rect(0f, 0f, 1f, 1f));
            RectTransform bookRt = book.rectTransform;
            bookRt.anchorMin = bookRt.anchorMax = new Vector2(0.5f, 0.5f);
            bookRt.pivot = new Vector2(0.5f, 0.5f);
            bookRt.anchoredPosition = new Vector2(0f, 1f);
            bookRt.sizeDelta = new Vector2(16f * PixelScale, 16f * PixelScale);

            // [E] keycap overhanging the top-left corner, styled like the shop prompt's key badge.
            Image keyOutline = UiBuilderUtility.CreatePanel("KeyBadge", rt, OutlineColor);
            _keyRect = keyOutline.rectTransform;
            _keyRect.anchorMin = _keyRect.anchorMax = new Vector2(0f, 1f);
            _keyRect.pivot = new Vector2(0.5f, 0.5f);
            _keyRect.anchoredPosition = new Vector2(4f, -4f);
            _keyRect.sizeDelta = new Vector2(KeySize, KeySize);

            Image keyFill = UiBuilderUtility.CreatePanel("KeyFill", _keyRect, LightColor);
            UiBuilderUtility.StretchFull(keyFill.rectTransform, 3f);

            Image keyLip = UiBuilderUtility.CreatePanel("KeyLip", keyFill.rectTransform, ShadeColor);
            keyLip.rectTransform.anchorMin = new Vector2(0f, 0f);
            keyLip.rectTransform.anchorMax = new Vector2(1f, 0f);
            keyLip.rectTransform.pivot = new Vector2(0.5f, 0f);
            keyLip.rectTransform.offsetMin = Vector2.zero;
            keyLip.rectTransform.offsetMax = new Vector2(0f, 4f);

            _keyLabel = UiBuilderUtility.CreateLabel(
                "KeyText",
                keyFill.rectTransform,
                "E",
                18f,
                InkColor,
                TextAlignmentOptions.Center,
                FontStyles.Bold,
                addDropShadow: false);
            UiBuilderUtility.StretchFull(_keyLabel.rectTransform, 0f);
            _keyLabel.rectTransform.offsetMin = new Vector2(0f, 2f);
        }

        private static Texture2D BuildBookTexture()
        {
            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BookHintIcon",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var px = new Color32[size * size];
            for (int row = 0; row < size; row++)
            {
                string line = BookPixels[row];
                int y = size - 1 - row; // texture rows start at the bottom
                for (int x = 0; x < size; x++)
                {
                    px[y * size + x] = PixelColor(x < line.Length ? line[x] : '.');
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Color32 PixelColor(char c)
        {
            switch (c)
            {
                case 'o': return new Color32(0x3B, 0x2A, 0x4A, 255); // outline (grimoire tab ink)
                case 'd': return new Color32(0x5A, 0x2A, 0x33, 255); // spine
                case 'c': return new Color32(0x7A, 0x3B, 0x44, 255); // cover (grimoire tab)
                case 'h': return new Color32(0x9E, 0x55, 0x5E, 255); // cover highlight
                case 'g': return new Color32(0xE8, 0xB0, 0x4A, 255); // gold rune
                case 'p': return new Color32(0xF1, 0xE3, 0xBF, 255); // page edge
                case 's': return new Color32(0xC4, 0x9A, 0x6C, 255); // page shade
                default: return new Color32(0, 0, 0, 0);
            }
        }
    }
}
