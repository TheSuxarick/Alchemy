using System.Collections.Generic;
using UnityEngine;

namespace Alchemy.Core
{
    public readonly struct ShatterShardSlice
    {
        public readonly Sprite Sprite;
        public readonly Vector2 LocalUnitOffset;

        public ShatterShardSlice(Sprite sprite, Vector2 localUnitOffset)
        {
            Sprite = sprite;
            LocalUnitOffset = localUnitOffset;
        }
    }

    /// <summary>
    /// Centralized cache for procedural runtime textures, sprites, and 3x3 shatter sub-sprites.
    /// Eliminates per-spawn Texture2D / Sprite.Create memory leaks across waves.
    /// </summary>
    public static class ProceduralSpriteCache
    {
        private static Texture2D _whiteTexture;
        private static Sprite _whiteSprite;
        private static Sprite _wandShaftSprite;
        private static Sprite _crystalTipSprite;
        private static Sprite _softGlowSprite;
        private static Sprite _projectileOrbSprite;
        private static Sprite _alchemistFallbackSprite;
        private static Sprite _mageTelegraphRingSprite;
        private static Sprite _bossSlamTelegraphSprite;
        private static Sprite _bossChargeLaneSprite;

        private static readonly Dictionary<int, Sprite> CircleSpritesBySize = new Dictionary<int, Sprite>(4);
        private static readonly Dictionary<EntityId, ShatterShardSlice[]> ShatterSlicesBySpriteId = new Dictionary<EntityId, ShatterShardSlice[]>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticReferences()
        {
            _whiteTexture = null;
            _whiteSprite = null;
            _wandShaftSprite = null;
            _crystalTipSprite = null;
            _softGlowSprite = null;
            _projectileOrbSprite = null;
            _alchemistFallbackSprite = null;
            _mageTelegraphRingSprite = null;
            _bossSlamTelegraphSprite = null;
            _bossChargeLaneSprite = null;
            CircleSpritesBySize.Clear();
            ShatterSlicesBySpriteId.Clear();
        }

        public static Texture2D GetWhiteTexture()
        {
            if (_whiteTexture != null) return _whiteTexture;

            _whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                name = "Proc_White1x1",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            _whiteTexture.SetPixel(0, 0, Color.white);
            _whiteTexture.Apply();
            return _whiteTexture;
        }

        public static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;

            Texture2D tex = GetWhiteTexture();
            _whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            _whiteSprite.name = "Proc_WhiteSprite";
            _whiteSprite.hideFlags = HideFlags.HideAndDontSave;
            return _whiteSprite;
        }

        public static Sprite GetCircleSprite(int diameter = 128)
        {
            diameter = Mathf.Clamp(diameter, 8, 512);
            if (CircleSpritesBySize.TryGetValue(diameter, out Sprite cached) && cached != null)
            {
                return cached;
            }

            var tex = new Texture2D(diameter, diameter, TextureFormat.RGBA32, false)
            {
                name = $"Proc_Circle_{diameter}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float r = diameter * 0.5f;
            Vector2 center = new Vector2(r - 0.5f, r - 0.5f);
            var pixels = new Color32[diameter * diameter];

            for (int y = 0; y < diameter; y++)
            {
                for (int x = 0; x < diameter; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01((r - dist) * 0.85f) * 255f);
                    pixels[y * diameter + x] = new Color32(255, 255, 255, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, diameter, diameter), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = $"Proc_CircleSprite_{diameter}";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            CircleSpritesBySize[diameter] = sprite;
            return sprite;
        }

        public static Sprite GetWandShaftSprite()
        {
            if (_wandShaftSprite != null) return _wandShaftSprite;

            const int w = 8;
            const int h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Proc_WandShaft",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32 outline = new Color32(88, 69, 99, 255);
            Color32 woodLight = new Color32(209, 153, 107, 255);
            Color32 woodMid = new Color32(173, 117, 77, 255);
            Color32 goldBand = new Color32(242, 214, 122, 255);
            var pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 c;
                    if (y == 0 || y == h - 1 || x == 0) c = outline;
                    else if (x >= w - 2) c = goldBand;
                    else c = y == 2 ? woodLight : woodMid;
                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _wandShaftSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
            _wandShaftSprite.hideFlags = HideFlags.HideAndDontSave;
            return _wandShaftSprite;
        }

        public static Sprite GetCrystalTipSprite()
        {
            if (_crystalTipSprite != null) return _crystalTipSprite;

            const int size = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Proc_WandTip",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32 outline = new Color32(88, 69, 99, 217);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 clear = new Color32(0, 0, 0, 0);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isCorner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                    bool isCenter = x >= 1 && x <= 2 && y >= 1 && y <= 2;
                    pixels[y * size + x] = isCenter ? white : (!isCorner ? outline : clear);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _crystalTipSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
            _crystalTipSprite.hideFlags = HideFlags.HideAndDontSave;
            return _crystalTipSprite;
        }

        public static Sprite GetSoftGlowSprite()
        {
            if (_softGlowSprite != null) return _softGlowSprite;

            const int size = 10;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Proc_SoftGlow",
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            float maxR = size * 0.5f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    float a = Mathf.Clamp01(1f - d / maxR);
                    a *= a;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _softGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
            _softGlowSprite.hideFlags = HideFlags.HideAndDontSave;
            return _softGlowSprite;
        }

        public static Sprite GetProjectileOrbSprite()
        {
            if (_projectileOrbSprite != null) return _projectileOrbSprite;

            const int size = 12;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Proc_ProjectileOrb",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector2 center = new Vector2(5.5f, 5.5f);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    if (d <= 3.5f) pixels[y * size + x] = new Color32(255, 255, 255, 255);
                    else if (d <= 5.2f) pixels[y * size + x] = new Color32(255, 255, 255, 140);
                    else pixels[y * size + x] = new Color32(0, 0, 0, 0);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _projectileOrbSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
            _projectileOrbSprite.hideFlags = HideFlags.HideAndDontSave;
            return _projectileOrbSprite;
        }

        public static Sprite GetMageTelegraphRingSprite()
        {
            if (_mageTelegraphRingSprite != null) return _mageTelegraphRingSprite;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Proc_MageTelegraphRing",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector2 c = new Vector2(15.5f, 15.5f);
            var pixels = new Color32[size * size];
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 clear = new Color32(0, 0, 0, 0);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), c);
                    pixels[y * size + x] = (d >= 11.5f && d <= 14.5f) ? white : clear;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _mageTelegraphRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 24f);
            _mageTelegraphRingSprite.hideFlags = HideFlags.HideAndDontSave;
            return _mageTelegraphRingSprite;
        }

        public static Sprite GetBossSlamTelegraphSprite()
        {
            if (_bossSlamTelegraphSprite != null) return _bossSlamTelegraphSprite;

            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Proc_BossSlamTelegraph",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector2 c = new Vector2(23.5f, 23.5f);
            var pixels = new Color32[size * size];
            Color32 ring = new Color32(255, 56, 38, 217);
            Color32 fill = new Color32(255, 64, 38, 56);
            Color32 clear = new Color32(0, 0, 0, 0);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), c);
                    if (d >= 20f && d <= 23f) pixels[y * size + x] = ring;
                    else if (d < 20f) pixels[y * size + x] = fill;
                    else pixels[y * size + x] = clear;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _bossSlamTelegraphSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 24f);
            _bossSlamTelegraphSprite.hideFlags = HideFlags.HideAndDontSave;
            return _bossSlamTelegraphSprite;
        }

        public static Sprite GetBossChargeLaneSprite()
        {
            if (_bossChargeLaneSprite != null) return _bossChargeLaneSprite;

            const int w = 64;
            const int h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Proc_BossChargeLane",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[w * h];
            Color32 edgeCol = new Color32(255, 64, 38, 204);
            Color32 fillCol = new Color32(255, 89, 38, 71);

            for (int y = 0; y < h; y++)
            {
                bool edge = y <= 1 || y >= h - 2;
                Color32 c = edge ? edgeCol : fillCol;
                for (int x = 0; x < w; x++)
                {
                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            _bossChargeLaneSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.05f, 0.5f), 16f);
            _bossChargeLaneSprite.hideFlags = HideFlags.HideAndDontSave;
            return _bossChargeLaneSprite;
        }

        public static Sprite GetAlchemistFallbackSprite()
        {
            if (_alchemistFallbackSprite != null) return _alchemistFallbackSprite;

            const int w = 20;
            const int h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Proc_AlchemistFallback",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color robeDark = new Color(0.18f, 0.20f, 0.34f, 1f);
            Color robeMain = new Color(0.25f, 0.28f, 0.46f, 1f);
            Color trimGold = new Color(0.88f, 0.72f, 0.28f, 1f);
            Color skin = new Color(0.95f, 0.80f, 0.66f, 1f);
            Color hatDark = new Color(0.14f, 0.15f, 0.26f, 1f);
            Color shadow = new Color(0f, 0f, 0f, 0.3f);
            Color eye = new Color(0.12f, 0.12f, 0.16f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = Color.clear;
                    if (y >= 1 && y <= 3 && x >= 5 && x <= 14) c = shadow;
                    else if (y >= 3 && y <= 13 && x >= 5 && x <= 14)
                    {
                        bool edge = x == 5 || x == 14 || y == 3;
                        c = edge ? robeDark : robeMain;
                        if (x == 9 || x == 10) c = trimGold;
                    }
                    else if (y >= 13 && y <= 17 && x >= 6 && x <= 13)
                    {
                        c = (y == 15 && (x == 8 || x == 11)) ? eye : skin;
                    }
                    else if (y == 18 && x >= 4 && x <= 15) c = hatDark;
                    else if (y == 19 && x >= 6 && x <= 13) c = trimGold;
                    else if (y >= 20 && y <= 22 && x >= 7 + (y - 20) && x <= 12 - (y - 20)) c = robeMain;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            _alchemistFallbackSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.35f), 16f);
            _alchemistFallbackSprite.hideFlags = HideFlags.HideAndDontSave;
            return _alchemistFallbackSprite;
        }

        /// <summary>
        /// Slices a source sprite into a 3x3 grid of shard sub-sprites once and caches the result.
        /// Eliminates the 9x Sprite.Create native memory leak per shattered enemy/prop.
        /// </summary>
        public static ShatterShardSlice[] GetShatterShards(Sprite sourceSprite)
        {
            if (sourceSprite == null || sourceSprite.texture == null) return null;

            EntityId spriteId = sourceSprite.GetEntityId();
            if (ShatterSlicesBySpriteId.TryGetValue(spriteId, out ShatterShardSlice[] cached) && cached != null)
            {
                return cached;
            }

            Rect r = sourceSprite.rect;
            const int gridX = 3;
            const int gridY = 3;
            float cellW = r.width / gridX;
            float cellH = r.height / gridY;
            if (cellW < 2f || cellH < 2f) return null;

            Texture2D tex = sourceSprite.texture;
            float ppu = Mathf.Max(1f, sourceSprite.pixelsPerUnit);
            var slices = new ShatterShardSlice[gridX * gridY];
            int idx = 0;

            for (int gy = 0; gy < gridY; gy++)
            {
                for (int gx = 0; gx < gridX; gx++)
                {
                    Rect subRect = new Rect(r.x + gx * cellW, r.y + gy * cellH, cellW, cellH);
                    Sprite shardSprite = Sprite.Create(tex, subRect, new Vector2(0.5f, 0.5f), ppu);
                    shardSprite.name = $"{sourceSprite.name}_shard_{gx}_{gy}";
                    shardSprite.hideFlags = HideFlags.HideAndDontSave;

                    Vector2 localOffset = new Vector2((gx - 1f) * (cellW / ppu), (gy - 0.5f) * (cellH / ppu));
                    slices[idx++] = new ShatterShardSlice(shardSprite, localOffset);
                }
            }

            // Cap cache size if runtime burning textures ever shatter (runtime textures shouldn't grow unbounded)
            if (ShatterSlicesBySpriteId.Count < 512)
            {
                ShatterSlicesBySpriteId[spriteId] = slices;
            }

            return slices;
        }
    }
}
