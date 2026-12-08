using Alchemy.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Shared uGUI construction and pixel-font resolution helpers for runtime HUD views.
    /// Automatically adopts the project's PixelifySans TMP_FontAsset used by PauseCanvas / Grimoire.
    /// </summary>
    internal static class UiBuilderUtility
    {
        private static TMP_FontAsset _cachedPixelFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            _cachedPixelFont = null;
        }

        public static TMP_FontAsset ResolveHudFont()
        {
            if (_cachedPixelFont != null) return _cachedPixelFont;

            // 1. Check Resources override if present
            _cachedPixelFont = Resources.Load<TMP_FontAsset>("UI/PixelifySans Raster");
            if (_cachedPixelFont != null) return _cachedPixelFont;

            // 2. Adopt PixelifySans directly from PauseCanvas / Grimoire TMP_Text already in the scene (incl. inactive)
            TMP_Text[] sceneTexts = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include);
            for (int i = 0; i < sceneTexts.Length; i++)
            {
                TMP_FontAsset f = sceneTexts[i] != null ? sceneTexts[i].font : null;
                if (f != null && f.name.IndexOf("Pixelify", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _cachedPixelFont = f;
                    return _cachedPixelFont;
                }
            }

            for (int i = 0; i < sceneTexts.Length; i++)
            {
                if (sceneTexts[i] != null && sceneTexts[i].font != null)
                {
                    _cachedPixelFont = sceneTexts[i].font;
                    return _cachedPixelFont;
                }
            }

            _cachedPixelFont = TMP_Settings.defaultFontAsset;
            return _cachedPixelFont;
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            return rt;
        }

        public static void StretchFull(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        public static Image CreatePanel(string name, Transform parent, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite != null ? sprite : ProceduralSpriteCache.GetWhiteSprite();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static RawImage CreateRawImage(string name, Transform parent, Texture texture, Rect uvRect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var raw = go.GetComponent<RawImage>();
            raw.texture = texture;
            raw.uvRect = uvRect;
            raw.raycastTarget = false;
            return raw;
        }

        public static TextMeshProUGUI CreateLabel(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center,
            FontStyles fontStyle = FontStyles.Bold,
            bool addDropShadow = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = ResolveHudFont();
            if (font != null) tmp.font = font;

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = fontStyle;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;

            if (addDropShadow)
            {
                var shadow = go.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.03f, 0.04f, 0.07f, 0.92f);
                shadow.effectDistance = new Vector2(1.4f, -1.4f);
            }

            return tmp;
        }
    }
}
