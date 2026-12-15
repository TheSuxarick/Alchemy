using System;
using System.Collections.Generic;
using Alchemy.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Alchemy.Editor
{
    /// <summary>
    /// Copies SampleScene into Assets/Scenes/MapPreview.unity and repaints only the map there:
    /// a central clearing with winding paths out to four biome zones (forest NW, snow NE,
    /// autumn SW, rocky badlands SE), water all around, and a bridge east to a separate boss island.
    /// SampleScene itself is never modified, so the layout can be tried out in Play Mode first.
    /// </summary>
    public static class MapPreviewBuilder
    {
        private const string SourceScenePath = "Assets/Scenes/SampleScene.unity";
        private const string PreviewScenePath = "Assets/Scenes/MapPreview.unity";
        private const string BrushesRoot = "Assets/Tilemaps/Brushes";
        private const string EnvRoot = "Assets/Prefabs/Environment";

        private const int Half = 24;          // ground spans -24..23 (48x48, matches WaveManager2D)
        private const int WaterHalf = 34;     // water spans -34..34 like the original map
        private static readonly Vector2 ClearingCenter = new Vector2(-3f, 0f);
        private const float ClearingRadius = 6.5f;
        private static readonly Vector2 BossCenter = new Vector2(20.5f, 0.5f);
        private static readonly Vector2 PondCenter = new Vector2(10f, 10f);

        private enum Biome { None, Clearing, Forest, Snow, Autumn, Badlands, Boss, Ice }

        [MenuItem("Tools/Alchemy/Build Map Preview Scene")]
        public static void BuildFromMenu()
        {
            Build();
        }

        public static string Build()
        {
            Scene previousActive = SceneManager.GetActiveScene();
            Scene existing = SceneManager.GetSceneByPath(PreviewScenePath);
            if (existing.IsValid() && existing.isLoaded)
            {
                if (SceneManager.sceneCount == 1) return "Aborted: switch away from MapPreview before rebuilding it.";
                EditorSceneManager.CloseScene(existing, true);
            }

            AssetDatabase.DeleteAsset(PreviewScenePath);
            if (!AssetDatabase.CopyAsset(SourceScenePath, PreviewScenePath))
            {
                return "Aborted: could not copy " + SourceScenePath;
            }

            // Opened additively so any unsaved work in the currently open scene is left untouched.
            Scene scene = EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                return BuildInto(scene);
            }
            finally
            {
                EditorSceneManager.SaveScene(scene);
                if (previousActive.IsValid() && previousActive != scene)
                {
                    SceneManager.SetActiveScene(previousActive);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        private static string BuildInto(Scene scene)
        {
            Transform grid = FindRoot(scene, "WorldGrid").transform;
            Tilemap water = grid.Find("1_Water").GetComponent<Tilemap>();
            Tilemap ground = grid.Find("2_Ground").GetComponent<Tilemap>();
            Tilemap overlay = grid.Find("3_Overlay").GetComponent<Tilemap>();
            Tilemap paths = grid.Find("4_Paths").GetComponent<Tilemap>();
            Tilemap bridges = grid.Find("5_Bridges").GetComponent<Tilemap>();
            Tilemap fences = grid.Find("6_Fences").GetComponent<Tilemap>();

            // Remember the bridge tiles (left end, middle, right end) before clearing.
            TileBase bridgeLeft = null, bridgeMid = null, bridgeRight = null;
            bridges.CompressBounds();
            BoundsInt bb = bridges.cellBounds;
            var row = new List<TileBase>();
            for (int x = bb.xMin; x < bb.xMax; x++)
            {
                TileBase t = bridges.GetTile(new Vector3Int(x, bb.yMin, 0));
                if (t != null) row.Add(t);
            }
            if (row.Count >= 3)
            {
                bridgeLeft = row[0];
                bridgeMid = row[1];
                bridgeRight = row[row.Count - 1];
            }

            foreach (Tilemap tm in new[] { water, ground, overlay, paths, bridges, fences })
            {
                tm.ClearAllTiles();
            }

            TileBase waterTile = Load<TileBase>("Water_Animated");
            TileBase iceTile = Load<TileBase>("Ice_Tile");
            TileBase grass = Load<TileBase>("Grass_AutoTile");
            TileBase forestGrass = Load<TileBase>("BlueGrass_AutoTile");
            TileBase snow = Load<TileBase>("Snow_AutoTile");
            TileBase fall = Load<TileBase>("FallGrass_AutoTile");
            TileBase badlands = Load<TileBase>("DesertSand_AutoTile");
            TileBase dirt = Load<TileBase>("Dirt_AutoTile");

            // ---------- 1. Land shape & biomes ----------
            var biome = new Dictionary<Vector2Int, Biome>();
            for (int y = -Half; y < Half; y++)
            {
                for (int x = -Half; x < Half; x++)
                {
                    biome[new Vector2Int(x, y)] = ClassifyCell(x, y);
                }
            }

            var groundCells = new List<Vector3Int>();
            var groundTiles = new List<TileBase>();
            var waterCells = new List<Vector3Int>();
            var waterTiles = new List<TileBase>();

            for (int y = -WaterHalf; y <= WaterHalf; y++)
            {
                for (int x = -WaterHalf; x <= WaterHalf; x++)
                {
                    var c = new Vector2Int(x, y);
                    Biome b = biome.TryGetValue(c, out Biome found) ? found : Biome.None;
                    waterCells.Add(new Vector3Int(x, y, 0));
                    waterTiles.Add(b == Biome.Ice ? iceTile : waterTile);

                    TileBase g = b switch
                    {
                        Biome.Clearing => grass,
                        Biome.Boss => grass,
                        Biome.Forest => forestGrass,
                        Biome.Snow => snow,
                        Biome.Autumn => fall,
                        Biome.Badlands => badlands,
                        _ => null
                    };
                    if (g != null)
                    {
                        groundCells.Add(new Vector3Int(x, y, 0));
                        groundTiles.Add(g);
                    }
                }
            }
            water.SetTiles(waterCells.ToArray(), waterTiles.ToArray());
            ground.SetTiles(groundCells.ToArray(), groundTiles.ToArray());

            // ---------- 2. Winding 2-tile paths ----------
            var pathCells = new HashSet<Vector2Int>();
            Vector2 c0 = ClearingCenter;
            StampPath(pathCells, biome, c0 + new Vector2(0f, -0.5f), new Vector2(5f, -3.5f), new Vector2(13f, -0.5f));   // east → bridge
            StampPath(pathCells, biome, c0 + new Vector2(-2f, 4f), new Vector2(-9f, 10f), new Vector2(-14f, 13f));        // NW forest
            StampPath(pathCells, biome, c0 + new Vector2(3f, 4f), new Vector2(3f, 11f), new Vector2(7f, 15f));            // NE snow
            StampPath(pathCells, biome, c0 + new Vector2(-3f, -4f), new Vector2(-8f, -10f), new Vector2(-14f, -12f));     // SW autumn
            StampPath(pathCells, biome, c0 + new Vector2(3f, -4f), new Vector2(3f, -11f), new Vector2(8f, -14f));         // SE badlands
            StampPath(pathCells, biome, new Vector2(18f, -0.5f), new Vector2(19f, -0.5f), new Vector2(20f, -0.5f));       // bridge → glade

            foreach (Vector2Int p in pathCells)
            {
                paths.SetTile(new Vector3Int(p.x, p.y, 0), dirt);
            }

            // ---------- 3. Bridge east to the boss island (row y = 0 and y = -1 path meets it) ----------
            int bridgeStartX = 13, bridgeEndX = 18;
            for (int x = bridgeStartX; x <= bridgeEndX; x++)
            {
                TileBase t = x == bridgeStartX ? bridgeLeft : x == bridgeEndX ? bridgeRight : bridgeMid;
                if (t != null) bridges.SetTile(new Vector3Int(x, 0, 0), t);
            }

            // ---------- 4. Props ----------
            RebuildProps(scene, biome, pathCells);

            // ---------- 5. Gameplay wiring ----------
            WaveManager2D wave = null;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                wave = go.GetComponentInChildren<WaveManager2D>(true);
                if (wave != null) break;
            }
            if (wave != null)
            {
                wave.mapWidthTiles = Half * 2;
                wave.mapHeightTiles = Half * 2;
                wave.bossGladeCenter = BossCenter;
                EditorUtility.SetDirty(wave);
            }

            GameObject player = FindRoot(scene, "Player");
            if (player != null)
            {
                player.transform.position = new Vector3(c0.x, c0.y + 2.5f, player.transform.position.z);
            }
            GameObject camGo = FindRoot(scene, "Main Camera");
            if (camGo != null)
            {
                camGo.transform.position = new Vector3(c0.x, c0.y + 2.5f, camGo.transform.position.z);
            }

            foreach (string strayName in new[] { "Rock_Small", "Rock_Large", "Rock_Boulder", "Slime_Blue" })
            {
                GameObject stray = FindRoot(scene, strayName);
                if (stray != null) UnityEngine.Object.DestroyImmediate(stray);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            return $"Built {PreviewScenePath}: {groundCells.Count} ground tiles, {pathCells.Count} path tiles.";
        }

        // ------------------------------------------------------------------

        private static Biome ClassifyCell(int x, int y)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);

            // Boss island (separate, east)
            Vector2 db = p - BossCenter;
            if ((db.x * db.x) / (3.4f * 3.4f) + (db.y * db.y) / (7.5f * 7.5f) <= 1f) return Biome.Boss;

            // Main island: wobbly squircle around (-4, 0) so it fills most of the 48x48 arena
            Vector2 d = p - new Vector2(-4f, 0f);
            float rx = 18.8f, ry = 21.6f;
            float ang = Mathf.Atan2(d.y, d.x);
            float wobble = (Mathf.PerlinNoise(Mathf.Cos(ang) * 2.2f + 11.3f, Mathf.Sin(ang) * 2.2f + 4.7f) - 0.5f) * 0.14f;
            const float shape = 2.8f;
            float norm = Mathf.Pow(Mathf.Pow(Mathf.Abs(d.x / rx), shape) + Mathf.Pow(Mathf.Abs(d.y / ry), shape), 1f / shape);
            if (norm > 1f + wobble) return Biome.None;
            if (p.x > 14.5f) return Biome.None; // keep a water channel before the boss island

            // Frozen pond inside the snow zone
            Vector2 dp = p - PondCenter;
            if ((dp.x * dp.x) / 9f + (dp.y * dp.y) / 4.4f <= 1f) return Biome.Ice;

            Vector2 dc = p - ClearingCenter;
            float clearWobble = (Mathf.PerlinNoise(p.x * 0.35f + 3f, p.y * 0.35f + 9f) - 0.5f) * 2f;
            if (dc.magnitude <= ClearingRadius + clearWobble) return Biome.Clearing;

            // Quadrants with noisy borders
            float nx = dc.x + (Mathf.PerlinNoise(p.x * 0.18f, p.y * 0.18f + 50f) - 0.5f) * 6f;
            float ny = dc.y + (Mathf.PerlinNoise(p.x * 0.18f + 80f, p.y * 0.18f) - 0.5f) * 6f;
            if (ny >= 0f) return nx < 0f ? Biome.Forest : Biome.Snow;
            return nx < 0f ? Biome.Autumn : Biome.Badlands;
        }

        private static void StampPath(HashSet<Vector2Int> cells, Dictionary<Vector2Int, Biome> biome, Vector2 a, Vector2 ctrl, Vector2 b)
        {
            const int steps = 80;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector2 p = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * ctrl + t * t * b;
                int bx = Mathf.FloorToInt(p.x);
                int by = Mathf.FloorToInt(p.y);
                for (int ox = 0; ox <= 1; ox++)
                {
                    for (int oy = 0; oy <= 1; oy++)
                    {
                        var c = new Vector2Int(bx + ox, by + oy);
                        if (biome.TryGetValue(c, out Biome bio) && bio != Biome.None && bio != Biome.Ice)
                        {
                            cells.Add(c);
                        }
                    }
                }
            }
        }

        private static void RebuildProps(Scene scene, Dictionary<Vector2Int, Biome> biome, HashSet<Vector2Int> pathCells)
        {
            GameObject oldRoot = FindRoot(scene, "MapObjects");
            if (oldRoot != null) UnityEngine.Object.DestroyImmediate(oldRoot);

            var root = new GameObject("MapObjects");
            Transform trees = Group(root.transform, "Trees");
            Transform rocks = Group(root.transform, "Rocks");
            Transform decor = Group(root.transform, "Decor");
            Group(root.transform, "Enemies");

            var rng = new System.Random(7);
            var placed = new List<Vector2>();

            string[] forestTrees = { "Trees/Tree_Oak", "Trees/Tree_Oak_Giant", "Trees/Tree_Apple", "Trees/Tree_Birch", "Trees/Tree_Birch_Tall", "Trees/Tree_Tall" };
            string[] snowTrees = { "Trees/Tree_Pine", "Trees/Tree_Pine_Tall", "Trees/Tree_Pine_Giant" };
            string[] autumnTrees = { "Trees/Tree_Oak_Orange", "Trees/Tree_Oak_Peach", "Trees/Tree_Cherry", "Trees/Tree_Cherry_Tall" };
            string[] badlandsRocks = { "Rocks/Rock_Boulder", "Rocks/Rock_Large", "Rocks/Rock_Small" };
            string[] flowers = { "Decor/Flower_Pink", "Decor/Flower_Yellow", "Decor/Bush_1", "Decor/Bush_2" };
            string[] shrooms = { "Decor/Mushroom_Red", "Decor/Mushroom_Mini", "Decor/Stump_Oak" };
            string[] stumps = { "Decor/Stump", "Decor/Stump_Pine", "Decor/Stump_Birch" };

            var cells = new List<Vector2Int>(biome.Keys);
            cells.Sort((a, b) => a.y != b.y ? b.y.CompareTo(a.y) : a.x.CompareTo(b.x));

            foreach (Vector2Int c in cells)
            {
                Biome b = biome[c];
                if (b == Biome.None || b == Biome.Ice || b == Biome.Clearing || b == Biome.Boss) continue;
                if (NearPath(c, pathCells, 1) || !InlandBy(c, biome, 1)) continue;

                Vector2 pos = new Vector2(c.x + 0.5f, c.y + 0.5f);
                float fromCenter = (pos - ClearingCenter).magnitude;
                // Groves get denser towards the edges, leaving open fighting ground near the middle.
                float edge = Mathf.InverseLerp(9f, 19f, fromCenter);

                string[] pool;
                float chance;
                float spacing;
                Transform parent;
                switch (b)
                {
                    case Biome.Forest: pool = forestTrees; chance = 0.08f + 0.5f * edge; spacing = 2.3f; parent = trees; break;
                    case Biome.Snow: pool = snowTrees; chance = 0.06f + 0.4f * edge; spacing = 2.4f; parent = trees; break;
                    case Biome.Autumn: pool = autumnTrees; chance = 0.06f + 0.42f * edge; spacing = 2.4f; parent = trees; break;
                    case Biome.Badlands: pool = badlandsRocks; chance = 0.05f + 0.25f * edge; spacing = 2.2f; parent = rocks; break;
                    default: continue;
                }

                if (rng.NextDouble() < chance && FarFrom(pos, placed, spacing))
                {
                    Place(pool[rng.Next(pool.Length)], pos, parent);
                    placed.Add(pos);
                    continue;
                }

                // Sparse small decor everywhere else in the zone
                if (rng.NextDouble() < 0.025 && FarFrom(pos, placed, 1.3f))
                {
                    string[] small = b == Biome.Badlands ? stumps : b == Biome.Forest ? shrooms : flowers;
                    Place(small[rng.Next(small.Length)], pos, decor);
                    placed.Add(pos);
                }
            }

            // A few bushes framing the clearing
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.5f;
                Vector2 pos = ClearingCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (ClearingRadius - 0.5f);
                Vector2Int c = new Vector2Int(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
                if (NearPath(c, pathCells, 1)) continue;
                Place(i % 2 == 0 ? "Decor/Bush_1" : "Decor/Bush_2", pos, decor);
            }

            // Ring of stones around the boss glade
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 180f)) < 30f) continue; // gap toward the bridge
                Vector2 pos = BossCenter + new Vector2(Mathf.Cos(a) * 2.6f, Mathf.Sin(a) * 4.2f);
                Place("Rocks/Rock_Small", pos, rocks);
            }
        }

        private static bool NearPath(Vector2Int c, HashSet<Vector2Int> pathCells, int r)
        {
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                    if (pathCells.Contains(new Vector2Int(c.x + dx, c.y + dy))) return true;
            return false;
        }

        private static bool InlandBy(Vector2Int c, Dictionary<Vector2Int, Biome> biome, int r)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (!biome.TryGetValue(new Vector2Int(c.x + dx, c.y + dy), out Biome b) || b == Biome.None || b == Biome.Ice)
                        return false;
                }
            }
            return true;
        }

        private static bool FarFrom(Vector2 p, List<Vector2> placed, float minDist)
        {
            float sq = minDist * minDist;
            foreach (Vector2 q in placed)
                if ((q - p).sqrMagnitude < sq) return false;
            return true;
        }

        private static void Place(string prefabRelPath, Vector2 pos, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvRoot}/{prefabRelPath}.prefab");
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
        }

        private static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static T Load<T>(string brushName) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>($"{BrushesRoot}/{brushName}.asset");
            if (asset == null) throw new InvalidOperationException("Missing tile asset: " + brushName);
            return asset;
        }
    }
}
