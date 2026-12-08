using System;
using System.Collections.Generic;
using System.IO;
using Alchemy.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace Alchemy.EditorTools
{
    /// <summary>
    /// Slices all Plant update 2 tree sheets (animated 48x48 sheets + static giant/tall/fruit sheets),
    /// creates looping wind Idle AnimationClips & AnimatorControllers, and builds ready-to-place
    /// tree prefabs in Assets/Prefabs/Environment/Trees/.
    /// </summary>
    public static class TreePrefabSetup
    {
        private const string Plant2Base = "Assets/Art/Sprout Sorry pack/Early Access/Plant update 2";
        private const string TreeAnimDir = Plant2Base + "/tree animaions";

        private const string AnimOutDir = "Assets/Resources/Animations/Trees";
        private const string ClipsOutDir = "Assets/Resources/Animations/Trees/Clips";
        private const string TreesPrefabDir = "Assets/Prefabs/Environment/Trees";
        private const string DecorPrefabDir = "Assets/Prefabs/Environment/Decor";

        private struct AnimatedTreeSpec
        {
            public string prefabName;
            public string sheetPath;
            public string fallSheetPath;
            public GameObject stumpPrefab;
            public int cols;
            public int rows;
            public int idleRow;
            public int idleFrameCount;
            public float idleFps;
            public float scale;
            public float colliderRadius;
        }

        private struct StaticTreeRectSpec
        {
            public string prefabName;
            public string spriteName;
            public int x, unityY, w, h;
            public float scale;
            public float colliderRadius;
            public float mass;
            public float durability;
        }

        [MenuItem("Tools/Alchemy/Build Plant Update 2 Tree Prefabs (With Idle)")]
        public static void BuildAllPlantUpdate2Trees()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Alchemy] Please exit Play Mode first!");
                return;
            }

            EnsureFolder(TreesPrefabDir);
            EnsureFolder(DecorPrefabDir);

            // 0. Build destructible Stump prefabs first (one for each biome tree type!)
            // Slice static sheets together with their stumps so nothing overwrites previous slices
            var oakSheetPath = Plant2Base + "/Trees, stumps and bushes v2.png";
            var birchSheetPath = Plant2Base + "/Birch wood Biom.png";
            var cherrySheetPath = Plant2Base + "/Cherry Blossom Biom.png";
            var pineSheetPath = Plant2Base + "/Pine Tree Biome.png";

            var oakStaticSpecs = new[]
            {
                new StaticTreeRectSpec { prefabName = "Tree_Oak_Giant",  spriteName = "p2_oak_giant",  x = 97,  unityY = 80, w = 44, h = 48, scale = 1.25f, colliderRadius = 0.62f, mass = 7.5f, durability = 120f },
                new StaticTreeRectSpec { prefabName = "Tree_Tall",       spriteName = "p2_oak_tall",   x = 49,  unityY = 82, w = 14, h = 29, scale = 1.30f, colliderRadius = 0.34f, mass = 3.5f, durability = 60f },
                new StaticTreeRectSpec { prefabName = "Tree_Apple",      spriteName = "p2_oak_apple",  x = 4,   unityY = 17, w = 24, h = 31, scale = 1.30f, colliderRadius = 0.42f, mass = 4.5f, durability = 75f },
                new StaticTreeRectSpec { prefabName = "Tree_Oak_Orange", spriteName = "p2_oak_orange", x = 36,  unityY = 17, w = 24, h = 31, scale = 1.30f, colliderRadius = 0.42f, mass = 4.5f, durability = 75f },
                new StaticTreeRectSpec { prefabName = "Tree_Oak_Pear",   spriteName = "p2_oak_pear",   x = 68,  unityY = 17, w = 24, h = 31, scale = 1.30f, colliderRadius = 0.42f, mass = 4.5f, durability = 75f },
                new StaticTreeRectSpec { prefabName = "Tree_Oak_Peach",  spriteName = "p2_oak_peach",  x = 100, unityY = 17, w = 24, h = 31, scale = 1.30f, colliderRadius = 0.42f, mass = 4.5f, durability = 75f },
            };
            var birchStaticSpecs = new[]
            {
                new StaticTreeRectSpec { prefabName = "Tree_Birch_Tall",  spriteName = "p2_birch_tall",  x = 65,  unityY = 17, w = 14, h = 29, scale = 1.30f, colliderRadius = 0.34f, mass = 3.5f, durability = 60f },
                new StaticTreeRectSpec { prefabName = "Tree_Birch_Giant", spriteName = "p2_birch_giant", x = 113, unityY = 16, w = 44, h = 48, scale = 1.25f, colliderRadius = 0.62f, mass = 7.5f, durability = 120f },
            };
            var cherryStaticSpecs = new[]
            {
                new StaticTreeRectSpec { prefabName = "Tree_Cherry_Tall",  spriteName = "p2_cherry_tall",  x = 65,  unityY = 33, w = 14, h = 29, scale = 1.30f, colliderRadius = 0.34f, mass = 3.5f, durability = 60f },
                new StaticTreeRectSpec { prefabName = "Tree_Cherry_Giant", spriteName = "p2_cherry_giant", x = 116, unityY = 32, w = 40, h = 48, scale = 1.25f, colliderRadius = 0.60f, mass = 7.5f, durability = 120f },
            };
            var pineStaticSpecs = new[]
            {
                new StaticTreeRectSpec { prefabName = "Tree_Pine_Tall",  spriteName = "p2_pine_tall",  x = 64,  unityY = 17, w = 16, h = 25, scale = 1.30f, colliderRadius = 0.34f, mass = 3.5f, durability = 60f },
                new StaticTreeRectSpec { prefabName = "Tree_Pine_Giant", spriteName = "p2_pine_giant", x = 119, unityY = 18, w = 35, h = 46, scale = 1.25f, colliderRadius = 0.56f, mass = 7.5f, durability = 120f },
            };

            int createdCount = 0;

            createdCount += BuildStaticTreesAndStumpFromSheet(oakSheetPath, oakStaticSpecs, "Stump_Oak", "p2_stump_oak", 19, 2, 10, 10, out GameObject oakStump);
            createdCount += BuildStaticTreesAndStumpFromSheet(birchSheetPath, birchStaticSpecs, "Stump_Birch", "p2_stump_birch", 35, 2, 10, 10, out GameObject birchStump);
            createdCount += BuildStaticTreesAndStumpFromSheet(cherrySheetPath, cherryStaticSpecs, "Stump_Cherry", "p2_stump_cherry", 52, 19, 8, 10, out GameObject cherryStump);
            createdCount += BuildStaticTreesAndStumpFromSheet(pineSheetPath, pineStaticSpecs, "Stump_Pine", "p2_stump_pine", 34, 3, 12, 9, out GameObject pineStump);

            // 1. Main 4 trees with native 13-frame fall animation -> spawns destructible Stump prefab on completion!
            var animatedSpecs = new[]
            {
                new AnimatedTreeSpec
                {
                    prefabName = "Tree_Oak",
                    sheetPath = TreeAnimDir + "/oak tree sprites.png",
                    fallSheetPath = TreeAnimDir + "/OAK tree fall with trunk animation.png",
                    stumpPrefab = oakStump,
                    cols = 12, rows = 4, idleRow = 3, idleFrameCount = 12, idleFps = 6f,
                    scale = 1.25f, colliderRadius = 0.42f
                },
                new AnimatedTreeSpec
                {
                    prefabName = "Tree_Birch",
                    sheetPath = TreeAnimDir + "/Birch tree animations.png",
                    fallSheetPath = TreeAnimDir + "/BIRCH tree fall with trunk animation.png",
                    stumpPrefab = birchStump,
                    cols = 8, rows = 3, idleRow = 2, idleFrameCount = 8, idleFps = 6f,
                    scale = 1.25f, colliderRadius = 0.42f
                },
                new AnimatedTreeSpec
                {
                    prefabName = "Tree_Cherry",
                    sheetPath = TreeAnimDir + "/Cherry tree animations.png",
                    fallSheetPath = TreeAnimDir + "/Cherry tree fall with trunk animation.png",
                    stumpPrefab = cherryStump,
                    cols = 8, rows = 3, idleRow = 2, idleFrameCount = 8, idleFps = 6f,
                    scale = 1.25f, colliderRadius = 0.42f
                },
                new AnimatedTreeSpec
                {
                    prefabName = "Tree_Pine",
                    sheetPath = TreeAnimDir + "/Pine tree animations.png",
                    fallSheetPath = TreeAnimDir + "/PINE tree fall with trunk animation.png",
                    stumpPrefab = pineStump,
                    cols = 8, rows = 3, idleRow = 2, idleFrameCount = 8, idleFps = 6f,
                    scale = 1.25f, colliderRadius = 0.42f
                },
            };

            foreach (var spec in animatedSpecs)
            {
                if (BuildAnimatedTreePrefab(spec)) createdCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Alchemy] Built {createdCount} tree prefabs + 4 destructible Stump prefabs (Stump_Oak/Birch/Cherry/Pine)!");
        }

        private static bool BuildAnimatedTreePrefab(AnimatedTreeSpec spec)
        {
            if (!File.Exists(spec.sheetPath))
            {
                Debug.LogWarning($"[Alchemy] Tree animation sheet not found: {spec.sheetPath}");
                return false;
            }

            const int cell = 48;
            int texH = spec.rows * cell;
            var rects = new List<SpriteRect>(spec.cols * spec.rows);

            // Slice every 48x48 frame with pivot at tree base (0.5, 0.22)
            for (int r = 0; r < spec.rows; r++)
            {
                int unityY = texH - (r + 1) * cell;
                for (int c = 0; c < spec.cols; c++)
                {
                    rects.Add(new SpriteRect
                    {
                        name = $"{spec.prefabName}_r{r}_c{c:D2}",
                        rect = new Rect(c * cell, unityY, cell, cell),
                        pivot = new Vector2(0.5f, 0.22f),
                        alignment = SpriteAlignment.Custom,
                        spriteID = GUID.Generate()
                    });
                }
            }

            SliceTexture(spec.sheetPath, rects, ppu: 16f, makeReadable: true);

            var spritesByName = LoadSpritesByName(spec.sheetPath);
            if (!spritesByName.TryGetValue($"{spec.prefabName}_r0_c00", out Sprite baseSprite) || baseSprite == null)
            {
                Debug.LogWarning($"[Alchemy] Base sprite r0_c00 not found for {spec.prefabName}");
                return false;
            }

            // Create/Update clean static Prefab (no Animator)
            string prefabPath = $"{TreesPrefabDir}/{spec.prefabName}.prefab";
            var go = new GameObject(spec.prefabName);
            go.transform.localScale = Vector3.one * spec.scale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = baseSprite;
            sr.sortingOrder = 0;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = spec.colliderRadius;
            col.isTrigger = false;

            var interactable = go.AddComponent<InteractableEntity2D>();
            interactable.isFlammable = true;
            interactable.isShatterable = true;
            interactable.canBePushed = false;
            interactable.mass = 4.5f;
            interactable.durability = 75f;
            interactable.sortByY = true;
            interactable.fallOnDestroy = true;
            interactable.leaveStumpAfterFall = true;
            interactable.stumpPrefab = spec.stumpPrefab;
            interactable.fallFps = 12f;
            interactable.fallFrames = SliceFallFrames(spec.fallSheetPath, spec.prefabName + "_fall");

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            UnityEngine.Object.DestroyImmediate(go);
            return true;
        }

        private static Sprite[] SliceFallFrames(string fallSheetPath, string prefix)
        {
            if (string.IsNullOrEmpty(fallSheetPath) || !File.Exists(fallSheetPath)) return null;

            const int frameW = 64;
            const int frameH = 48;
            const int frameCount = 13;
            var rects = new List<SpriteRect>(frameCount);
            for (int i = 0; i < frameCount; i++)
            {
                rects.Add(new SpriteRect
                {
                    name = $"{prefix}_{i:D2}",
                    rect = new Rect(i * frameW, 0, frameW, frameH),
                    pivot = new Vector2(0.625f, 0.22f),
                    alignment = SpriteAlignment.Custom,
                    spriteID = GUID.Generate()
                });
            }

            SliceTexture(fallSheetPath, rects, ppu: 16f, makeReadable: true);
            var dict = LoadSpritesByName(fallSheetPath);
            var list = new List<Sprite>(frameCount);
            for (int i = 0; i < frameCount; i++)
            {
                if (dict.TryGetValue($"{prefix}_{i:D2}", out Sprite sp) && sp != null)
                {
                    list.Add(sp);
                }
            }
            return list.ToArray();
        }

        private static int BuildStaticTreesAndStumpFromSheet(
            string sheetPath,
            StaticTreeRectSpec[] specs,
            string stumpPrefabName,
            string stumpSpriteName,
            int sx, int sy, int sw, int sh,
            out GameObject stumpPrefab)
        {
            stumpPrefab = null;
            if (!File.Exists(sheetPath))
            {
                Debug.LogWarning($"[Alchemy] Static tree sheet not found: {sheetPath}");
                return 0;
            }

            var rects = new List<SpriteRect>(specs.Length + 1);
            foreach (var s in specs)
            {
                rects.Add(new SpriteRect
                {
                    name = s.spriteName,
                    rect = new Rect(s.x, s.unityY, s.w, s.h),
                    pivot = new Vector2(0.5f, 0.15f),
                    alignment = SpriteAlignment.Custom,
                    spriteID = GUID.Generate()
                });
            }
            rects.Add(new SpriteRect
            {
                name = stumpSpriteName,
                rect = new Rect(sx, sy, sw, sh),
                // Exact pixel match with the stump in the 64x48 fall sheet (pivotY=0.22*48=10.56px, stump bottom=5px -> 5.56px below origin)
                pivot = new Vector2(0.5f, 5.56f / sh),
                alignment = SpriteAlignment.Custom,
                spriteID = GUID.Generate()
            });

            SliceTexture(sheetPath, rects, ppu: 16f, makeReadable: true);
            var spritesByName = LoadSpritesByName(sheetPath);

            // 1. Create destructible Stump prefab first
            if (spritesByName.TryGetValue(stumpSpriteName, out Sprite stumpSp) && stumpSp != null)
            {
                var stGo = new GameObject(stumpPrefabName);
                stGo.transform.localScale = Vector3.one * 1.25f;

                var stSr = stGo.AddComponent<SpriteRenderer>();
                stSr.sprite = stumpSp;
                stSr.sortingOrder = 0;

                var stCol = stGo.AddComponent<CircleCollider2D>();
                stCol.radius = 0.28f;
                stCol.isTrigger = false;

                var stInt = stGo.AddComponent<InteractableEntity2D>();
                stInt.isFlammable = true;
                stInt.isShatterable = true;
                stInt.canBePushed = false;
                stInt.mass = 2.2f;
                stInt.durability = 35f;
                stInt.sortByY = true;
                stInt.fallOnDestroy = false; // Stump shatters into wood shards when destroyed!

                stumpPrefab = PrefabUtility.SaveAsPrefabAsset(stGo, $"{DecorPrefabDir}/{stumpPrefabName}.prefab");
                UnityEngine.Object.DestroyImmediate(stGo);
            }

            // 2. Create static tree prefabs referencing this stumpPrefab
            int count = 0;
            foreach (var s in specs)
            {
                if (!spritesByName.TryGetValue(s.spriteName, out Sprite sp) || sp == null) continue;

                var go = new GameObject(s.prefabName);
                go.transform.localScale = Vector3.one * s.scale;

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sortingOrder = 0;

                var col = go.AddComponent<CircleCollider2D>();
                col.radius = s.colliderRadius;
                col.isTrigger = false;

                var interactable = go.AddComponent<InteractableEntity2D>();
                interactable.isFlammable = true;
                interactable.isShatterable = true;
                interactable.canBePushed = false;
                interactable.mass = s.mass;
                interactable.durability = s.durability;
                interactable.sortByY = true;
                interactable.fallOnDestroy = true;
                interactable.leaveStumpAfterFall = true;
                interactable.stumpPrefab = stumpPrefab;

                PrefabUtility.SaveAsPrefabAsset(go, $"{TreesPrefabDir}/{s.prefabName}.prefab");
                UnityEngine.Object.DestroyImmediate(go);
                count++;
            }

            return count;
        }

        private static void SliceTexture(string assetPath, List<SpriteRect> rects, float ppu, bool makeReadable)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = ppu;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.isReadable = makeReadable;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            dataProvider.InitSpriteEditorDataProvider();
            dataProvider.SetSpriteRects(rects.ToArray());
            dataProvider.Apply();
            importer.SaveAndReimport();
        }

        private static Dictionary<string, Sprite> LoadSpritesByName(string assetPath)
        {
            var dict = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite s) dict[s.name] = s;
            }
            return dict;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int idx = path.LastIndexOf('/');
            string parent = path.Substring(0, idx);
            string child = path.Substring(idx + 1);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
