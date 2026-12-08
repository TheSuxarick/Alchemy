using System;
using System.Collections.Generic;
using System.IO;
using Alchemy.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Tilemaps;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Alchemy.EditorTools
{
    /// <summary>
    /// Imports ALL tilesets across all 3 Sprout Lands packs into clean, organized Tile Palettes:
    /// 1. SproutLandsPalette (Water, Ice, Dirt, Hills, Fences, Bridges, Wood Paths, 4 Green, 4 Blue, 4 Fall/Desert, 2 Snow)
    /// 2. DungeonAndHalloweenPalette (Dungeon Dirt Light/Dark, Holes, Stone Tile Path, Dirt Path, Spider Biome, Rails, Dungeon Walls)
    /// 3. GroundDetailsPalette (Full hand-placeable grass/pebble/moss/flower detail tiles for Green, Blue, Fall, and Snow biomes)
    /// </summary>
    public static class TilemapSetup
    {
        private const string SproutBase = "Assets/Art/Sprout Lands - Sprites - Basic pack/Sprout Lands - Sprites - Basic pack";
        private const string GrassFallbackTexPath = SproutBase + "/Tilesets/Grass.png";
        private const string WaterTexPath = SproutBase + "/Tilesets/Water.png";
        private const string DirtTexPath = SproutBase + "/Tilesets/Tilled_Dirt_Wide_v2.png";
        private const string HillsTexPath = SproutBase + "/Tilesets/Hills.png";
        private const string BridgeTexPath = SproutBase + "/Objects/Wood_Bridge.png";
        private const string WoodPathsTexPath = SproutBase + "/Objects/Paths.png";
        private const string FencesTexPath = SproutBase + "/Tilesets/Fences.png";

        private const string SorryBase = "Assets/Art/Sprout Sorry pack/Early Access";
        private const string GroundDir = SorryBase + "/Plant update 2/Ground tilesets";
        private static readonly string[] GreenTexPaths =
        {
            GroundDir + "/Grass_Tile_Layers.png",
            GroundDir + "/Grass_Tile_layers2.png", // 160x400 (10x25)
            GroundDir + "/Grass_Tile_layers3.png",
            GroundDir + "/Grass_Tile_layers4.png"
        };
        private static readonly string[] BlueTexPaths =
        {
            GroundDir + "/blue_tint_Grass_Tile_Layers.png",
            GroundDir + "/blue_tint_Grass_Tile_Layers2.png",
            GroundDir + "/blue_tint_Grass_Tile_Layers3.png",
            GroundDir + "/blue_tint_Grass_Tile_Layers4.png"
        };
        private const string Snow1TexPath = SorryBase + "/Sprout winter/snow tiles 1.png";
        private const string Snow2TexPath = SorryBase + "/Sprout winter/snow tiles 2.png";
        private const string IceTexPath = SorryBase + "/Sprout winter/ice tiles.png";
        private const string FallGrassTexPath = SorryBase + "/halloween/fall_grass.png";
        private const string HalloweenTilePathTex = SorryBase + "/halloween/tile_path.png";
        private const string HalloweenDirtPathTex = SorryBase + "/halloween/dirt_path.png";
        private const string SpiderBiomeTexPath = SorryBase + "/halloween/spider_biom_tiles.png";

        private const string DungeonDir = SorryBase + "/Dungeon Pack/tiles";
        private const string DungeonDirtTexPath = DungeonDir + "/ground_dirt_orange.png";
        private const string DungeonDirtDarkTexPath = DungeonDir + "/ground_dirt_orange_dark.png";
        private const string DungeonHoleTexPath = DungeonDir + "/ground_dirt_orange_hole.png";
        private const string DungeonDarkHoleTexPath = DungeonDir + "/ground_dirt_orange_darker_hole.png";
        private const string DungeonWallsTexPath = DungeonDir + "/Dungeon_walls.png";
        private const string RailsTexPath = DungeonDir + "/Rails.png";

        private const string TilesRoot = "Assets/Tilemaps/Tiles";
        private const string BrushesRoot = "Assets/Tilemaps/Brushes";
        private const string PalettesRoot = "Assets/Tilemaps/Palettes";
        private const string MainPalettePath = PalettesRoot + "/SproutLandsPalette.prefab";
        private const string DungeonPalettePath = PalettesRoot + "/DungeonAndHalloweenPalette.prefab";
        private const string DetailsPalettePath = PalettesRoot + "/GroundDetailsPalette.prefab";

        private struct BiomeBrushes
        {
            public AnimatedTile water;
            public Tile[,] iceTiles;
            public RuleTile[] greenShores;
            public RuleTile[] greenSofts;
            public RuleTile[] blueShores;
            public RuleTile[] blueSofts;
            public RuleTile[] fallShores;
            public RuleTile[] fallSofts;
            public RuleTile[] snowShores;
            public RuleTile[] snowSofts;
            public RuleTile hills;
            public Tile[,] hillStairs;
            public RuleTile dirt;
            public RuleTile dungeonDirt;
            public RuleTile dungeonDirtDark;
            public RuleTile fence;
            public Tile[,] bridgeTiles;
            public Tile[,] woodPathTiles;

            // Dungeon & Halloween tiles
            public Tile[,] dungeonHoles;
            public Tile[,] dungeonDarkHoles;
            public Tile[,] stonePaths;
            public Tile[,] autumnPaths;
            public Tile[,] spiderTiles;
            public Tile[,] railTiles;
            public Tile[,] dungeonWallTiles;

            // Hand-placeable ground detail blocks (10x10 per biome)
            public Tile[,] greenDetails;
            public Tile[,] blueDetails;
            public Tile[,] fallDetails;
            public Tile[,] snowDetails;
        }

        [MenuItem("Tools/Alchemy/Update Auto-Tile Rules & Biomes (Keep My Map)")]
        public static void UpdateAutoTilesKeepMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Alchemy] Please exit Play Mode first!");
                return;
            }

            EnsureFolders();

            BiomeBrushes brushes = BuildAllBiomeBrushes();
            BuildMainPalette(brushes);
            BuildDungeonAndHalloweenPalette(brushes);
            BuildGroundDetailsPalette(brushes);
            EnsureOverlayLayersOnWorldGrid();

            var worldGrid = GameObject.Find("WorldGrid");
            var allTilemaps = UnityEngine.Object.FindObjectsByType<Tilemap>();
            foreach (var tm in allTilemaps)
            {
                if (tm == null) continue;
                if ((tm.name == "Water" || tm.name == "1_Water") && worldGrid != null && tm.transform.parent != worldGrid.transform)
                {
                    UnityEngine.Object.DestroyImmediate(tm.gameObject);
                    continue;
                }
                tm.RefreshAllTiles();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Alchemy] Imported ALL tilesets into 3 Palettes: SproutLandsPalette, DungeonAndHalloweenPalette, GroundDetailsPalette (your map was preserved)!");
        }

        [MenuItem("Tools/Alchemy/Auto-Soften Biome Borders")]
        public static void AutoSoftenBiomeBorders()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Alchemy] Please exit Play Mode first!");
                return;
            }

            var worldGrid = GameObject.Find("WorldGrid");
            if (worldGrid == null) return;

            EnsureOverlayLayersOnWorldGrid();
            Tilemap groundTm = FindChildTilemap(worldGrid.transform, "2_Ground") ?? FindChildTilemap(worldGrid.transform, "Ground");
            Tilemap overlayTm = FindChildTilemap(worldGrid.transform, "3_Overlay") ?? FindChildTilemap(worldGrid.transform, "Overlay1");
            if (groundTm == null || overlayTm == null) return;

            var shoreToSoft = new Dictionary<TileBase, TileBase>();
            void MapPair(string shoreName, string softName)
            {
                var sh = AssetDatabase.LoadAssetAtPath<TileBase>($"{BrushesRoot}/{shoreName}.asset");
                var sf = AssetDatabase.LoadAssetAtPath<TileBase>($"{BrushesRoot}/{softName}.asset");
                if (sh != null && sf != null) shoreToSoft[sh] = sf;
            }

            MapPair("Grass_AutoTile", "GrassSoft_AutoTile");
            MapPair("Grass2_AutoTile", "Grass2Soft_AutoTile");
            MapPair("Grass3_AutoTile", "Grass3Soft_AutoTile");
            MapPair("Grass4_AutoTile", "Grass4Soft_AutoTile");
            MapPair("BlueGrass1_AutoTile", "BlueGrass1Soft_AutoTile");
            MapPair("BlueGrass_AutoTile", "BlueGrassSoft_AutoTile");
            MapPair("BlueGrass3_AutoTile", "BlueGrass3Soft_AutoTile");
            MapPair("BlueGrass4_AutoTile", "BlueGrass4Soft_AutoTile");
            MapPair("Snow_AutoTile", "SnowSoft_AutoTile");
            MapPair("Snow2_AutoTile", "Snow2Soft_AutoTile");
            MapPair("FallCream_AutoTile", "FallCreamSoft_AutoTile");
            MapPair("DesertSand_AutoTile", "DesertSoft_AutoTile");
            MapPair("FallGrass_AutoTile", "FallSoft_AutoTile");
            MapPair("FallDark_AutoTile", "FallDarkSoft_AutoTile");

            BoundsInt bounds = groundTm.cellBounds;
            int softened = 0;

            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                for (int x = bounds.xMin; x < bounds.xMax; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    TileBase here = groundTm.GetTile(cell);
                    if (!(here is BiomeRuleTile)) continue;

                    TileBase[] neighbors =
                    {
                        groundTm.GetTile(new Vector3Int(x + 1, y, 0)),
                        groundTm.GetTile(new Vector3Int(x - 1, y, 0)),
                        groundTm.GetTile(new Vector3Int(x, y + 1, 0)),
                        groundTm.GetTile(new Vector3Int(x, y - 1, 0))
                    };

                    TileBase otherBiome = null;
                    for (int i = 0; i < neighbors.Length; i++)
                    {
                        if (neighbors[i] is BiomeRuleTile && neighbors[i] != here)
                        {
                            otherBiome = neighbors[i];
                            break;
                        }
                    }

                    if (otherBiome == null) continue;

                    if (string.CompareOrdinal(here.name, otherBiome.name) < 0)
                    {
                        if (shoreToSoft.TryGetValue(otherBiome, out TileBase softTile) && overlayTm.GetTile(cell) == null)
                        {
                            overlayTm.SetTile(cell, softTile);
                            softened++;
                        }
                    }
                }
            }

            overlayTm.RefreshAllTiles();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[Alchemy] Auto-softened {softened} biome border cells onto 3_Overlay!");
        }

        [MenuItem("Tools/Alchemy/Setup Editable Tilemap & Palette")]
        public static void SetupTilemapAndPalette()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Alchemy] Please exit Play Mode first!");
                return;
            }

            EnsureFolders();

            BiomeBrushes brushes = BuildAllBiomeBrushes();
            BuildMainPalette(brushes);
            BuildDungeonAndHalloweenPalette(brushes);
            BuildGroundDetailsPalette(brushes);
            BuildSceneTilemaps(brushes);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Alchemy] Smart multi-shade RuleTiles & all 3 Sprout Lands Palettes ready!");
        }

        private static BiomeBrushes BuildAllBiomeBrushes()
        {
            var b = new BiomeBrushes
            {
                greenShores = new RuleTile[4],
                greenSofts = new RuleTile[4],
                blueShores = new RuleTile[4],
                blueSofts = new RuleTile[4],
                fallShores = new RuleTile[4],
                fallSofts = new RuleTile[4],
                snowShores = new RuleTile[2],
                snowSofts = new RuleTile[2]
            };

            var fallbackGrass = SliceAndLoadSprites(GrassFallbackTexPath, "Grass");
            var waterSprites = SliceAndLoadSprites(WaterTexPath, "Water");
            var dirtSprites = SliceAndLoadSprites(DirtTexPath, "Dirt");
            var bridgeSprites = SliceAndLoadSprites(BridgeTexPath, "Bridge");
            var woodPathSprites = SliceAndLoadSprites(WoodPathsTexPath, "WoodPath");
            var fenceSprites = SliceAndLoadSprites(FencesTexPath, "Fence");
            var hillsSprites = SliceAndLoadSprites(HillsTexPath, "Hills");

            b.water = BuildAnimatedWaterTile(waterSprites);
            b.dirt = BuildBlob47RuleTile("Dirt_AutoTile", dirtSprites, Tile.ColliderType.None, false, 0, 0, connectAcrossBiomes: false);
            b.fence = BuildCardinalRuleTile("Fence_AutoTile", fenceSprites, isFenceLayout: true, collider: Tile.ColliderType.Grid);
            b.hills = BuildBlob47RuleTile("Hills_AutoTile", hillsSprites, Tile.ColliderType.None, false, 0, 0, connectAcrossBiomes: false);
            b.hillStairs = BuildSubRegionTiles(hillsSprites, "HillStairs", TilesRoot + "/Hills", 9, 5, 2, 2);
            b.bridgeTiles = BuildSimpleTiles(bridgeSprites, "Bridge", TilesRoot + "/Bridge");
            b.woodPathTiles = BuildSimpleTiles(woodPathSprites, "WoodPath", TilesRoot + "/WoodPaths");

            // 1. Green Grass (4 shades — auto-detects exact width so Grass_Tile_layers2 10x25 slices cleanly!)
            string[] greenShoreNames = { "Grass_AutoTile", "Grass2_AutoTile", "Grass3_AutoTile", "Grass4_AutoTile" };
            string[] greenSoftNames  = { "GrassSoft_AutoTile", "Grass2Soft_AutoTile", "Grass3Soft_AutoTile", "Grass4Soft_AutoTile" };
            Sprite[,] primaryGreen = null;
            for (int i = 0; i < 4; i++)
            {
                if (File.Exists(GreenTexPaths[i]))
                {
                    var sp = SliceAndLoadSprites(GreenTexPaths[i], $"GreenL{i + 1}");
                    if (i == 0) primaryGreen = sp;
                    b.greenShores[i] = BuildBlob47RuleTile(greenShoreNames[i], sp, Tile.ColliderType.None, true, 0, 0, connectAcrossBiomes: true);
                    b.greenSofts[i] = BuildBlob47RuleTile(greenSoftNames[i], sp, Tile.ColliderType.None, true, 0, 5, connectAcrossBiomes: false);
                }
                else if (i == 0)
                {
                    b.greenShores[0] = BuildBlob47RuleTile(greenShoreNames[0], fallbackGrass, Tile.ColliderType.None, true, 0, 0, connectAcrossBiomes: true);
                }
            }
            if (primaryGreen != null)
            {
                b.greenDetails = BuildSubRegionTiles(primaryGreen, "GreenDetail", TilesRoot + "/Details/Green", 0, 13, 10, 10);
            }

            // 2. Blue-tinted Grass (4 shades)
            string[] blueShoreNames = { "BlueGrass1_AutoTile", "BlueGrass_AutoTile", "BlueGrass3_AutoTile", "BlueGrass4_AutoTile" };
            string[] blueSoftNames  = { "BlueGrass1Soft_AutoTile", "BlueGrassSoft_AutoTile", "BlueGrass3Soft_AutoTile", "BlueGrass4Soft_AutoTile" };
            Sprite[,] primaryBlue = null;
            for (int i = 0; i < 4; i++)
            {
                if (File.Exists(BlueTexPaths[i]))
                {
                    var sp = SliceAndLoadSprites(BlueTexPaths[i], $"BlueL{i + 1}");
                    if (i == 1) primaryBlue = sp;
                    b.blueShores[i] = BuildBlob47RuleTile(blueShoreNames[i], sp, Tile.ColliderType.None, true, 0, 0, connectAcrossBiomes: true);
                    b.blueSofts[i] = BuildBlob47RuleTile(blueSoftNames[i], sp, Tile.ColliderType.None, true, 0, 5, connectAcrossBiomes: false);
                }
            }
            if (primaryBlue != null)
            {
                b.blueDetails = BuildSubRegionTiles(primaryBlue, "BlueDetail", TilesRoot + "/Details/Blue", 0, 13, 10, 10);
            }

            // 3. Autumn / Desert (4 shades in fall_grass.png: col 33=cream, 22=sand, 11=orange, 0=dark orange)
            if (File.Exists(FallGrassTexPath))
            {
                var fallSprites = SliceAndLoadSprites(FallGrassTexPath, "FallGrass");
                int[] colOffsets = { 33, 22, 11, 0 };
                string[] fallShoreNames = { "FallCream_AutoTile", "DesertSand_AutoTile", "FallGrass_AutoTile", "FallDark_AutoTile" };
                string[] fallSoftNames  = { "FallCreamSoft_AutoTile", "DesertSoft_AutoTile", "FallSoft_AutoTile", "FallDarkSoft_AutoTile" };
                for (int i = 0; i < 4; i++)
                {
                    b.fallShores[i] = BuildBlob47RuleTile(fallShoreNames[i], fallSprites, Tile.ColliderType.None, true, colOffsets[i], 0, connectAcrossBiomes: true);
                    b.fallSofts[i] = BuildBlob47RuleTile(fallSoftNames[i], fallSprites, Tile.ColliderType.None, true, colOffsets[i], 5, connectAcrossBiomes: false);
                }
                b.fallDetails = BuildSubRegionTiles(fallSprites, "FallDetail", TilesRoot + "/Details/Fall", 11, 13, 10, 10);
            }

            // 4. Snow (2 shades) & All Ice tiles
            if (File.Exists(Snow1TexPath))
            {
                var snow1 = SliceAndLoadSprites(Snow1TexPath, "Snow");
                b.snowShores[0] = BuildBlob47RuleTile("Snow_AutoTile", snow1, Tile.ColliderType.None, true, 0, 0, connectAcrossBiomes: true);
                b.snowSofts[0] = BuildBlob47RuleTile("SnowSoft_AutoTile", snow1, Tile.ColliderType.None, true, 0, 5, connectAcrossBiomes: false);
                b.snowDetails = BuildSubRegionTiles(snow1, "SnowDetail", TilesRoot + "/Details/Snow", 0, 13, 10, 10);
            }
            if (File.Exists(Snow2TexPath))
            {
                var snow2 = SliceAndLoadSprites(Snow2TexPath, "Snow2");
                b.snowShores[1] = BuildBlob47RuleTile("Snow2_AutoTile", snow2, Tile.ColliderType.None, true, 0, 0, connectAcrossBiomes: true);
                b.snowSofts[1] = BuildBlob47RuleTile("Snow2Soft_AutoTile", snow2, Tile.ColliderType.None, true, 0, 5, connectAcrossBiomes: false);
            }
            if (File.Exists(IceTexPath))
            {
                var iceSprites = SliceAndLoadSprites(IceTexPath, "Ice");
                b.iceTiles = BuildSimpleTiles(iceSprites, "Ice", TilesRoot + "/Ice");
                if (iceSprites[0, 0] != null) CreateOrUpdateSimpleTile($"{BrushesRoot}/Ice_Tile.asset", iceSprites[0, 0]);
            }

            // 5. Dungeon & Halloween tilesets
            if (File.Exists(DungeonDirtTexPath))
            {
                var dSprites = SliceAndLoadSprites(DungeonDirtTexPath, "DungeonDirt");
                b.dungeonDirt = BuildBlob47RuleTile("DungeonDirt_AutoTile", dSprites, Tile.ColliderType.None, false, 0, 0, connectAcrossBiomes: true);
            }
            if (File.Exists(DungeonDirtDarkTexPath))
            {
                var ddSprites = SliceAndLoadSprites(DungeonDirtDarkTexPath, "DungeonDirtDark");
                b.dungeonDirtDark = BuildBlob47RuleTile("DungeonDirtDark_AutoTile", ddSprites, Tile.ColliderType.None, false, 0, 0, connectAcrossBiomes: true);
            }
            if (File.Exists(DungeonHoleTexPath))
                b.dungeonHoles = BuildSimpleTiles(SliceAndLoadSprites(DungeonHoleTexPath, "DungeonHole"), "DungeonHole", TilesRoot + "/Dungeon/Holes");
            if (File.Exists(DungeonDarkHoleTexPath))
                b.dungeonDarkHoles = BuildSimpleTiles(SliceAndLoadSprites(DungeonDarkHoleTexPath, "DungeonDarkHole"), "DungeonDarkHole", TilesRoot + "/Dungeon/DarkHoles");
            if (File.Exists(HalloweenTilePathTex))
                b.stonePaths = BuildSimpleTiles(SliceAndLoadSprites(HalloweenTilePathTex, "StonePath"), "StonePath", TilesRoot + "/Halloween/StonePath");
            if (File.Exists(HalloweenDirtPathTex))
                b.autumnPaths = BuildSimpleTiles(SliceAndLoadSprites(HalloweenDirtPathTex, "AutumnPath"), "AutumnPath", TilesRoot + "/Halloween/DirtPath");
            if (File.Exists(SpiderBiomeTexPath))
                b.spiderTiles = BuildSimpleTiles(SliceAndLoadSprites(SpiderBiomeTexPath, "SpiderBiome"), "SpiderBiome", TilesRoot + "/Halloween/Spider");
            if (File.Exists(RailsTexPath))
                b.railTiles = BuildSimpleTiles(SliceAndLoadSprites(RailsTexPath, "Rail"), "Rail", TilesRoot + "/Dungeon/Rails");
            if (File.Exists(DungeonWallsTexPath))
                b.dungeonWallTiles = BuildSimpleTiles(SliceAndLoadSprites(DungeonWallsTexPath, "DungeonWall"), "DungeonWall", TilesRoot + "/Dungeon/Walls");

            return b;
        }

        private static void EnsureOverlayLayersOnWorldGrid()
        {
            var worldGrid = GameObject.Find("WorldGrid");
            if (worldGrid == null) return;

            Tilemap oldOv2 = FindChildTilemap(worldGrid.transform, "Overlay2");
            if (oldOv2 != null)
            {
                oldOv2.CompressBounds();
                if (oldOv2.cellBounds.size.x == 0 || oldOv2.cellBounds.size.y == 0)
                {
                    UnityEngine.Object.DestroyImmediate(oldOv2.gameObject);
                }
            }

            RenameLayerIfFound(worldGrid.transform, "Water", "1_Water");
            RenameLayerIfFound(worldGrid.transform, "Ground", "2_Ground");
            RenameLayerIfFound(worldGrid.transform, "Overlay1", "3_Overlay");
            RenameLayerIfFound(worldGrid.transform, "Paths", "4_Paths");
            RenameLayerIfFound(worldGrid.transform, "Bridges", "5_Bridges");
            RenameLayerIfFound(worldGrid.transform, "Fences", "6_Fences");

            var l1 = EnsureLayer(worldGrid.transform, "1_Water", -10000, false);
            var l2 = EnsureLayer(worldGrid.transform, "2_Ground", -9990, false);
            var l3 = EnsureLayer(worldGrid.transform, "3_Overlay", -9985, false);
            var l4 = EnsureLayer(worldGrid.transform, "4_Paths", -9975, false);
            var l5 = EnsureLayer(worldGrid.transform, "5_Bridges", -9970, false);
            var l6 = EnsureLayer(worldGrid.transform, "6_Fences", -9960, true);

            l1.transform.SetSiblingIndex(0);
            l2.transform.SetSiblingIndex(1);
            l3.transform.SetSiblingIndex(2);
            l4.transform.SetSiblingIndex(3);
            l5.transform.SetSiblingIndex(4);
            l6.transform.SetSiblingIndex(5);
        }

        private static void RenameLayerIfFound(Transform parent, string oldName, string newName)
        {
            if (parent.Find(newName) != null) return;
            Transform oldTf = parent.Find(oldName);
            if (oldTf != null) oldTf.name = newName;
        }

        private static Tilemap EnsureLayer(Transform parent, string name, int sortingOrder, bool addCollider)
        {
            Tilemap existing = FindChildTilemap(parent, name);
            if (existing != null)
            {
                var r = existing.GetComponent<TilemapRenderer>();
                if (r != null) r.sortingOrder = sortingOrder;
                return existing;
            }
            return CreateTilemapLayer(parent, name, sortingOrder, addCollider);
        }

        private static Tilemap FindChildTilemap(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            return child != null ? child.GetComponent<Tilemap>() : null;
        }

        /// <summary>
        /// Auto-reads the PNG dimensions so sheets like 160x400 (10x25) or 176x400 (11x25) always slice cleanly on exact 16x16 grids.
        /// </summary>
        private static Sprite[,] SliceAndLoadSprites(string texPath, string prefix)
        {
            if (!File.Exists(texPath)) return new Sprite[0, 0];

            var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer == null) return new Sprite[0, 0];

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 16f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.isReadable = true;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) return new Sprite[0, 0];

            int cols = tex.width / 16;
            int rows = tex.height / 16;
            int texH = rows * 16;

            var rects = new List<SpriteRect>(cols * rows);
            for (int r = 0; r < rows; r++)
            {
                int unityY = texH - (r + 1) * 16;
                for (int c = 0; c < cols; c++)
                {
                    rects.Add(new SpriteRect
                    {
                        name = $"{prefix}_{c}_{r}",
                        rect = new Rect(c * 16, unityY, 16, 16),
                        pivot = new Vector2(0.5f, 0.5f),
                        alignment = SpriteAlignment.Center,
                        spriteID = GUID.Generate()
                    });
                }
            }

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            dataProvider.InitSpriteEditorDataProvider();
            dataProvider.SetSpriteRects(rects.ToArray());
            dataProvider.Apply();
            importer.SaveAndReimport();

            var spritesByName = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            UnityEngine.Object[] loaded = AssetDatabase.LoadAllAssetsAtPath(texPath);
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] is Sprite s) spritesByName[s.name] = s;
            }

            var grid = new Sprite[cols, rows];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (spritesByName.TryGetValue($"{prefix}_{c}_{r}", out Sprite sp) && sp != null && !IsSpriteFullyTransparent(sp))
                    {
                        grid[c, r] = sp;
                    }
                }
            }
            return grid;
        }

        private static AnimatedTile BuildAnimatedWaterTile(Sprite[,] waterSprites)
        {
            string path = $"{BrushesRoot}/Water_Animated.asset";
            var animTile = AssetDatabase.LoadAssetAtPath<AnimatedTile>(path);
            if (animTile == null)
            {
                animTile = ScriptableObject.CreateInstance<AnimatedTile>();
                AssetDatabase.CreateAsset(animTile, path);
            }

            var frames = new List<Sprite>();
            for (int c = 0; c < waterSprites.GetLength(0); c++)
            {
                if (waterSprites[c, 0] != null) frames.Add(waterSprites[c, 0]);
            }

            animTile.m_AnimatedSprites = frames.ToArray();
            animTile.m_MinSpeed = 1.4f;
            animTile.m_MaxSpeed = 1.4f;
            animTile.m_TileColliderType = Tile.ColliderType.None;
            EditorUtility.SetDirty(animTile);
            return animTile;
        }

        private static RuleTile BuildBlob47RuleTile(
            string assetName,
            Sprite[,] sprites,
            Tile.ColliderType collider,
            bool addCenterGrassVariety,
            int colOffset = 0,
            int rowOffset = 0,
            bool connectAcrossBiomes = false)
        {
            string path = $"{BrushesRoot}/{assetName}.asset";
            RuleTile ruleTile = AssetDatabase.LoadAssetAtPath<RuleTile>(path);

            if (connectAcrossBiomes && ruleTile != null && !(ruleTile is BiomeRuleTile))
            {
                string tempPath = $"{BrushesRoot}/{assetName}_tmp.asset";
                var upgraded = ScriptableObject.CreateInstance<BiomeRuleTile>();
                AssetDatabase.CreateAsset(upgraded, tempPath);

                var sceneTilemaps = UnityEngine.Object.FindObjectsByType<Tilemap>();
                foreach (var tm in sceneTilemaps)
                {
                    if (tm != null) tm.SwapTile(ruleTile, upgraded);
                }

                AssetDatabase.DeleteAsset(path);
                AssetDatabase.MoveAsset(tempPath, path);
                ruleTile = AssetDatabase.LoadAssetAtPath<BiomeRuleTile>(path);
            }
            else if (ruleTile == null)
            {
                ruleTile = connectAcrossBiomes
                    ? ScriptableObject.CreateInstance<BiomeRuleTile>()
                    : ScriptableObject.CreateInstance<RuleTile>();
                AssetDatabase.CreateAsset(ruleTile, path);
            }

            Sprite GetSp(int col, int row)
            {
                int c = col + colOffset;
                int r = row + rowOffset;
                if (c < 0 || r < 0 || c >= sprites.GetLength(0) || r >= sprites.GetLength(1)) return null;
                return sprites[c, r];
            }

            Sprite centerSprite = GetSp(1, 1);
            ruleTile.m_DefaultSprite = centerSprite;
            ruleTile.m_DefaultColliderType = collider;
            ruleTile.m_TilingRules = new List<RuleTile.TilingRule>();

            const int T = RuleTile.TilingRuleOutput.Neighbor.This;
            const int N = RuleTile.TilingRuleOutput.Neighbor.NotThis;
            const int _ = 0;

            void Add8(int nw, int n, int ne, int w, int e, int sw, int s, int se, int col, int row, Sprite[] randomPool = null)
            {
                Sprite sp = GetSp(col, row);
                if (sp == null && (randomPool == null || randomPool.Length == 0)) return;

                var neighbors = new List<int>();
                var positions = new List<Vector3Int>();
                void Push(int val, int dx, int dy)
                {
                    if (val == 0) return;
                    neighbors.Add(val);
                    positions.Add(new Vector3Int(dx, dy, 0));
                }

                Push(nw, -1, 1); Push(n, 0, 1); Push(ne, 1, 1);
                Push(w, -1, 0);                 Push(e, 1, 0);
                Push(sw, -1, -1); Push(s, 0, -1); Push(se, 1, -1);

                ruleTile.m_TilingRules.Add(new RuleTile.TilingRule
                {
                    m_ColliderType = collider,
                    m_Output = (randomPool != null && randomPool.Length > 1)
                        ? RuleTile.TilingRuleOutput.OutputSprite.Random
                        : RuleTile.TilingRuleOutput.OutputSprite.Single,
                    m_Sprites = (randomPool != null && randomPool.Length > 1) ? randomPool : new[] { sp },
                    m_PerlinScale = 0.5f,
                    m_Neighbors = neighbors,
                    m_NeighborPositions = positions
                });
            }

            Sprite[] centerPool = null;
            if (addCenterGrassVariety && centerSprite != null)
            {
                var pool = new List<Sprite>();
                for (int k = 0; k < 18; k++) pool.Add(centerSprite);

                if (sprites.GetLength(1) >= 20)
                {
                    (int c, int r)[] nativeDetails =
                    {
                        (0, 13), (1, 13), (4, 13), (5, 13), (8, 13), (9, 13),
                        (0, 14), (1, 14), (4, 14), (8, 14),
                        (0, 17), (1, 17), (4, 17), (5, 17)
                    };
                    foreach (var d in nativeDetails)
                    {
                        int col = d.c + colOffset;
                        if (col >= 0 && col < sprites.GetLength(0) && sprites[col, d.r] != null)
                        {
                            pool.Add(sprites[col, d.r]);
                        }
                    }
                }
                else
                {
                    if (GetSp(0, 5) != null) pool.Add(GetSp(0, 5));
                    if (GetSp(1, 5) != null) pool.Add(GetSp(1, 5));
                    if (GetSp(5, 5) != null) pool.Add(GetSp(5, 5));
                }

                if (pool.Count > 1) centerPool = pool.ToArray();
            }

            // All 47 Blob rules (8-neighbor)
            Add8(T, T, T,  T, T,  T, T, T,  1, 1, centerPool);
            Add8(T, T, T,  T, T,  T, T, N,  5, 1);
            Add8(T, T, T,  T, T,  N, T, T,  6, 1);
            Add8(T, T, N,  T, T,  T, T, T,  5, 2);
            Add8(N, T, T,  T, T,  T, T, T,  6, 2);
            Add8(T, T, N,  T, T,  T, T, N,  5, 4);
            Add8(N, T, T,  T, T,  N, T, T,  6, 4);
            Add8(T, T, T,  T, T,  N, T, N,  8, 1);
            Add8(N, T, N,  T, T,  T, T, T,  8, 2);
            Add8(T, T, N,  T, T,  N, T, T,  9, 0);
            Add8(N, T, T,  T, T,  T, T, N,  9, 1);
            Add8(N, T, N,  T, T,  T, T, N,  9, 2);
            Add8(N, T, N,  T, T,  N, T, T, 10, 2);
            Add8(N, T, T,  T, T,  N, T, N,  9, 3);
            Add8(T, T, N,  T, T,  N, T, N, 10, 3);
            Add8(N, T, N,  T, T,  N, T, N,  8, 4);

            Add8(_, N, _,  T, T,  T, T, T,  1, 0);
            Add8(_, N, _,  T, T,  T, T, N,  5, 0);
            Add8(_, N, _,  T, T,  N, T, T,  6, 0);
            Add8(_, N, _,  T, T,  N, T, N,  8, 0);

            Add8(T, T, T,  T, T,  _, N, _,  1, 2);
            Add8(T, T, N,  T, T,  _, N, _,  5, 3);
            Add8(N, T, T,  T, T,  _, N, _,  6, 3);
            Add8(N, T, N,  T, T,  _, N, _,  8, 3);

            Add8(_, T, T,  N, T,  _, T, T,  0, 1);
            Add8(_, T, T,  N, T,  _, T, N,  4, 1);
            Add8(_, T, N,  N, T,  _, T, T,  4, 2);
            Add8(_, T, N,  N, T,  _, T, N,  4, 4);

            Add8(T, T, _,  T, N,  T, T, _,  2, 1);
            Add8(T, T, _,  T, N,  N, T, _,  7, 1);
            Add8(N, T, _,  T, N,  T, T, _,  7, 2);
            Add8(N, T, _,  T, N,  N, T, _,  7, 4);

            Add8(_, N, _,  N, T,  _, T, T,  0, 0);
            Add8(_, N, _,  N, T,  _, T, N,  4, 0);
            Add8(_, N, _,  T, N,  T, T, _,  2, 0);
            Add8(_, N, _,  T, N,  N, T, _,  7, 0);
            Add8(_, T, T,  N, T,  _, N, _,  0, 2);
            Add8(_, T, N,  N, T,  _, N, _,  4, 3);
            Add8(T, T, _,  T, N,  _, N, _,  2, 2);
            Add8(N, T, _,  T, N,  _, N, _,  7, 3);

            Add8(_, N, _,  N, N,  _, T, _,  3, 0);
            Add8(_, T, _,  N, N,  _, T, _,  3, 1);
            Add8(_, T, _,  N, N,  _, N, _,  3, 2);
            Add8(_, N, _,  N, T,  _, N, _,  0, 3);
            Add8(_, N, _,  T, T,  _, N, _,  1, 3);
            Add8(_, N, _,  T, N,  _, N, _,  2, 3);
            Add8(_, N, _,  N, N,  _, N, _,  3, 3);

            EditorUtility.SetDirty(ruleTile);
            return ruleTile;
        }

        private static RuleTile BuildCardinalRuleTile(string assetName, Sprite[,] sprites, bool isFenceLayout, Tile.ColliderType collider)
        {
            string path = $"{BrushesRoot}/{assetName}.asset";
            var ruleTile = AssetDatabase.LoadAssetAtPath<RuleTile>(path);
            if (ruleTile == null)
            {
                ruleTile = ScriptableObject.CreateInstance<RuleTile>();
                AssetDatabase.CreateAsset(ruleTile, path);
            }

            ruleTile.m_DefaultSprite = isFenceLayout ? sprites[2, 1] : sprites[1, 1];
            ruleTile.m_DefaultColliderType = collider;
            ruleTile.m_TilingRules = new List<RuleTile.TilingRule>();

            void AddRule(bool up, bool down, bool left, bool right, Sprite sp)
            {
                if (sp == null) return;
                ruleTile.m_TilingRules.Add(new RuleTile.TilingRule
                {
                    m_ColliderType = collider,
                    m_Output = RuleTile.TilingRuleOutput.OutputSprite.Single,
                    m_Sprites = new[] { sp },
                    m_Neighbors = new List<int>
                    {
                        up ? RuleTile.TilingRuleOutput.Neighbor.This : RuleTile.TilingRuleOutput.Neighbor.NotThis,
                        down ? RuleTile.TilingRuleOutput.Neighbor.This : RuleTile.TilingRuleOutput.Neighbor.NotThis,
                        left ? RuleTile.TilingRuleOutput.Neighbor.This : RuleTile.TilingRuleOutput.Neighbor.NotThis,
                        right ? RuleTile.TilingRuleOutput.Neighbor.This : RuleTile.TilingRuleOutput.Neighbor.NotThis
                    },
                    m_NeighborPositions = new List<Vector3Int>
                    {
                        new Vector3Int(0, 1, 0),
                        new Vector3Int(0, -1, 0),
                        new Vector3Int(-1, 0, 0),
                        new Vector3Int(1, 0, 0)
                    }
                });
            }

            AddRule(true, true, true, true, sprites[2, 1]);
            AddRule(false, true, true, true, sprites[2, 0]);
            AddRule(true, false, true, true, sprites[2, 2]);
            AddRule(true, true, false, true, sprites[1, 1]);
            AddRule(true, true, true, false, sprites[3, 1]);
            AddRule(false, true, false, true, sprites[1, 0]);
            AddRule(false, true, true, false, sprites[3, 0]);
            AddRule(true, false, false, true, sprites[1, 2]);
            AddRule(true, false, true, false, sprites[3, 2]);
            AddRule(false, true, false, false, sprites[0, 0]);
            AddRule(true, true, false, false, sprites[0, 1]);
            AddRule(true, false, false, false, sprites[0, 2]);
            AddRule(false, false, false, true, sprites[1, 3]);
            AddRule(false, false, true, true, sprites[2, 3]);
            AddRule(false, false, true, false, sprites[3, 3]);
            AddRule(false, false, false, false, sprites[0, 3]);

            EditorUtility.SetDirty(ruleTile);
            return ruleTile;
        }

        private static Tile[,] BuildSimpleTiles(Sprite[,] sprites, string prefix, string outFolder)
        {
            if (sprites == null || sprites.Length == 0) return new Tile[0, 0];
            EnsureFolder(outFolder);
            int cols = sprites.GetLength(0);
            int rows = sprites.GetLength(1);
            var tiles = new Tile[cols, rows];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (sprites[c, r] == null) continue;
                    tiles[c, r] = CreateOrUpdateSimpleTile($"{outFolder}/{prefix}_{c}_{r}.asset", sprites[c, r]);
                }
            }
            return tiles;
        }

        private static Tile[,] BuildSubRegionTiles(Sprite[,] sprites, string prefix, string outFolder, int startCol, int startRow, int width, int height)
        {
            var tiles = new Tile[width, height];
            if (sprites == null || sprites.Length == 0) return tiles;
            EnsureFolder(outFolder);

            for (int r = 0; r < height; r++)
            {
                int sr = startRow + r;
                if (sr >= sprites.GetLength(1)) break;
                for (int c = 0; c < width; c++)
                {
                    int sc = startCol + c;
                    if (sc >= sprites.GetLength(0)) break;
                    if (sprites[sc, sr] == null) continue;
                    tiles[c, r] = CreateOrUpdateSimpleTile($"{outFolder}/{prefix}_{c}_{r}.asset", sprites[sc, sr]);
                }
            }
            return tiles;
        }

        private static Tile CreateOrUpdateSimpleTile(string assetPath, Sprite sprite)
        {
            Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                tile.sprite = sprite;
                tile.colliderType = Tile.ColliderType.None;
                AssetDatabase.CreateAsset(tile, assetPath);
            }
            else
            {
                tile.sprite = sprite;
                EditorUtility.SetDirty(tile);
            }
            return tile;
        }

        private static void BuildMainPalette(BiomeBrushes b)
        {
            SavePalettePrefab(MainPalettePath, "SproutLandsPalette", tm =>
            {
                // Row 9: Water, Dirt Path, Hills AutoTile, Fence AutoTile
                if (b.water != null) tm.SetTile(new Vector3Int(0, 9, 0), b.water);
                if (b.dirt != null) tm.SetTile(new Vector3Int(2, 9, 0), b.dirt);
                if (b.hills != null) tm.SetTile(new Vector3Int(3, 9, 0), b.hills);
                if (b.fence != null) tm.SetTile(new Vector3Int(5, 9, 0), b.fence);

                // Row 7 (Shores on 2_Ground) & Row 6 (Softs on 3_Overlay) — 4 Green + 4 Blue
                for (int i = 0; i < 4; i++)
                {
                    if (b.greenShores[i] != null) tm.SetTile(new Vector3Int(i, 7, 0), b.greenShores[i]);
                    if (b.greenSofts[i] != null) tm.SetTile(new Vector3Int(i, 6, 0), b.greenSofts[i]);

                    if (b.blueShores[i] != null) tm.SetTile(new Vector3Int(5 + i, 7, 0), b.blueShores[i]);
                    if (b.blueSofts[i] != null) tm.SetTile(new Vector3Int(5 + i, 6, 0), b.blueSofts[i]);
                }

                // Row 4 (Shores) & Row 3 (Softs) — 4 Fall/Desert + 2 Snow
                for (int i = 0; i < 4; i++)
                {
                    if (b.fallShores[i] != null) tm.SetTile(new Vector3Int(i, 4, 0), b.fallShores[i]);
                    if (b.fallSofts[i] != null) tm.SetTile(new Vector3Int(i, 3, 0), b.fallSofts[i]);
                }
                for (int i = 0; i < 2; i++)
                {
                    if (b.snowShores[i] != null) tm.SetTile(new Vector3Int(5 + i, 4, 0), b.snowShores[i]);
                    if (b.snowSofts[i] != null) tm.SetTile(new Vector3Int(5 + i, 3, 0), b.snowSofts[i]);
                }

                // Row 1..-1: Bridges (5x3) + Ice tiles (4x3)
                StampTileGrid(tm, b.bridgeTiles, 0, 1);
                StampTileGrid(tm, b.iceTiles, 6, 1);

                // Row -3..-6: Wooden Plank Paths (4x4) + Hill Stairs (2x2)
                StampTileGrid(tm, b.woodPathTiles, 0, -3);
                StampTileGrid(tm, b.hillStairs, 6, -3);
            });
        }

        private static void BuildDungeonAndHalloweenPalette(BiomeBrushes b)
        {
            SavePalettePrefab(DungeonPalettePath, "DungeonAndHalloweenPalette", tm =>
            {
                // Row 10: Smart Dungeon Auto-Tiles (Light & Dark orange dirt) + Holes
                if (b.dungeonDirt != null) tm.SetTile(new Vector3Int(0, 10, 0), b.dungeonDirt);
                if (b.dungeonDirtDark != null) tm.SetTile(new Vector3Int(1, 10, 0), b.dungeonDirtDark);
                StampTileGrid(tm, b.dungeonHoles, 3, 10);
                StampTileGrid(tm, b.dungeonDarkHoles, 8, 10);

                // Row 8..5: Stone Tile Path (5x4) + Autumn Dirt Path (5x4)
                StampTileGrid(tm, b.stonePaths, 0, 8);
                StampTileGrid(tm, b.autumnPaths, 6, 8);

                // Row 3..1: Spider Biome (5x3) + Rails (4x3)
                StampTileGrid(tm, b.spiderTiles, 0, 3);
                StampTileGrid(tm, b.railTiles, 6, 3);

                // Row -1..-22: Dungeon Walls (12x22)
                StampTileGrid(tm, b.dungeonWallTiles, 0, -1);
            });
        }

        private static void BuildGroundDetailsPalette(BiomeBrushes b)
        {
            SavePalettePrefab(DetailsPalettePath, "GroundDetailsPalette", tm =>
            {
                // Top-Left: Green Details (10x10), Top-Right: Blue Details (10x10)
                StampTileGrid(tm, b.greenDetails, 0, 10);
                StampTileGrid(tm, b.blueDetails, 12, 10);

                // Bottom-Left: Fall/Desert Details (10x10), Bottom-Right: Snow Details (10x10)
                StampTileGrid(tm, b.fallDetails, 0, -2);
                StampTileGrid(tm, b.snowDetails, 12, -2);
            });
        }

        private static void StampTileGrid(Tilemap tm, Tile[,] grid, int startX, int startY)
        {
            if (grid == null || grid.Length == 0) return;
            for (int r = 0; r < grid.GetLength(1); r++)
            {
                for (int c = 0; c < grid.GetLength(0); c++)
                {
                    if (grid[c, r] != null)
                    {
                        tm.SetTile(new Vector3Int(startX + c, startY - r, 0), grid[c, r]);
                    }
                }
            }
        }

        private static void SavePalettePrefab(string path, string paletteName, Action<Tilemap> populate)
        {
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);

            var root = new GameObject(paletteName);
            var grid = root.AddComponent<Grid>();
            grid.cellSize = Vector3.one;

            var layerGo = new GameObject("Layer1");
            layerGo.transform.SetParent(root.transform, false);
            var tm = layerGo.AddComponent<Tilemap>();
            layerGo.AddComponent<TilemapRenderer>();

            populate(tm);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);

            if (prefab != null)
            {
                var paletteAsset = ScriptableObject.CreateInstance<GridPalette>();
                paletteAsset.name = "Palette Settings";
                paletteAsset.cellSizing = GridPalette.CellSizing.Automatic;
                paletteAsset.transparencySortMode = TransparencySortMode.Default;
                AssetDatabase.AddObjectToAsset(paletteAsset, prefab);
                EditorUtility.SetDirty(prefab);
            }
        }

        private static void BuildSceneTilemaps(BiomeBrushes b)
        {
            var oldWorldGen = UnityEngine.Object.FindAnyObjectByType<SimpleWorldGenerator2D>();
            if (oldWorldGen != null)
            {
                oldWorldGen.generateOnAwake = false;
                oldWorldGen.gameObject.SetActive(false);
                EditorUtility.SetDirty(oldWorldGen.gameObject);
            }

            GameObject existingGrid = GameObject.Find("WorldGrid");
            if (existingGrid != null) UnityEngine.Object.DestroyImmediate(existingGrid);

            var gridGo = new GameObject("WorldGrid");
            var grid = gridGo.AddComponent<Grid>();
            grid.cellSize = Vector3.one;

            Tilemap waterTm = CreateTilemapLayer(gridGo.transform, "1_Water", -10000, false);
            Tilemap groundTm = CreateTilemapLayer(gridGo.transform, "2_Ground", -9990, false);
            CreateTilemapLayer(gridGo.transform, "3_Overlay", -9985, false);
            Tilemap pathTm = CreateTilemapLayer(gridGo.transform, "4_Paths", -9975, false);
            Tilemap bridgeTm = CreateTilemapLayer(gridGo.transform, "5_Bridges", -9970, false);
            CreateTilemapLayer(gridGo.transform, "6_Fences", -9960, true);

            int waterExtent = 34;
            int islandW = 24;
            int islandH = 24;

            Tile bridgeLeft = b.bridgeTiles[2, 0] != null ? b.bridgeTiles[2, 0] : b.bridgeTiles[0, 1];
            Tile bridgeMid = b.bridgeTiles[3, 0] != null ? b.bridgeTiles[3, 0] : b.bridgeTiles[0, 1];
            Tile bridgeRight = b.bridgeTiles[4, 0] != null ? b.bridgeTiles[4, 0] : b.bridgeTiles[0, 1];

            for (int y = -waterExtent; y <= waterExtent; y++)
            {
                for (int x = -waterExtent; x <= waterExtent; x++)
                {
                    waterTm.SetTile(new Vector3Int(x, y, 0), b.water);
                }
            }

            RuleTile baseGrass = b.greenShores[1] ?? b.greenShores[0];
            for (int y = -islandH; y < islandH; y++)
            {
                float riverCenterX = 9f + Mathf.Sin(y * 0.18f) * 4.5f;
                int riverMinX = Mathf.RoundToInt(riverCenterX - 1.5f);
                int riverMaxX = Mathf.RoundToInt(riverCenterX + 1.5f);

                for (int x = -islandW; x < islandW; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    bool isRiver = x >= riverMinX && x <= riverMaxX;

                    if (!isRiver)
                    {
                        groundTm.SetTile(cell, baseGrass);
                        if (y >= -1 && y <= 1) pathTm.SetTile(cell, b.dirt);
                    }

                    if (y == 0 && x >= riverMinX - 1 && x <= riverMaxX + 1)
                    {
                        Tile br = (x == riverMinX - 1) ? bridgeLeft :
                                  (x == riverMaxX + 1) ? bridgeRight : bridgeMid;
                        if (br != null) bridgeTm.SetTile(cell, br);
                    }
                }
            }

            groundTm.RefreshAllTiles();
            pathTm.RefreshAllTiles();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        private static Tilemap CreateTilemapLayer(Transform parent, string name, int sortingOrder, bool addCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<Tilemap>();
            var tmr = go.AddComponent<TilemapRenderer>();
            tmr.sortingOrder = sortingOrder;
            if (addCollider) go.AddComponent<TilemapCollider2D>();
            return tm;
        }

        private static bool IsSpriteFullyTransparent(Sprite s)
        {
            Texture2D tex = s.texture;
            if (tex == null || !tex.isReadable) return false;
            Rect r = s.rect;
            Color[] px = tex.GetPixels(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), Mathf.RoundToInt(r.width), Mathf.RoundToInt(r.height));
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a > 0.02f) return false;
            }
            return true;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Tilemaps");
            EnsureFolder(TilesRoot);
            EnsureFolder(TilesRoot + "/Details");
            EnsureFolder(TilesRoot + "/Dungeon");
            EnsureFolder(TilesRoot + "/Halloween");
            EnsureFolder(BrushesRoot);
            EnsureFolder(PalettesRoot);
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
