using System;
using System.Collections.Generic;
using Alchemy.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Alchemy.EditorTools
{
    /// <summary>
    /// Builds placeable Environment & Enemy prefabs in Assets/Prefabs/ and converts the scene
    /// from procedural Awake() spawning to manually editable prefab instances.
    /// </summary>
    public static class WorldPrefabSetup
    {
        private const string PrefabsRoot = "Assets/Prefabs";
        private const string TreesFolder = "Assets/Prefabs/Environment/Trees";
        private const string RocksFolder = "Assets/Prefabs/Environment/Rocks";
        private const string DecorFolder = "Assets/Prefabs/Environment/Decor";
        private const string EnemiesFolder = "Assets/Prefabs/Enemies";

        private struct PropPrefabSpec
        {
            public string spriteName;
            public string prefabName;
            public string folder;
            public float scale;
            public float colliderRadius;
            public bool isTrigger;
            public bool isFlammable;
            public bool canBePushed;
            public float mass;
            public float durability;
            public bool sortByY;
            public int defaultSortingOrder;
        }

        [MenuItem("Tools/Alchemy/Build Placeable Prefabs Only")]
        public static void BuildPrefabsOnly()
        {
            EnsurePrefabFolders();
            var catalog = CreateAllPrefabs();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Alchemy] Built {catalog.Count} placeable prefabs under {PrefabsRoot}!");
        }

        [MenuItem("Tools/Alchemy/Build Placeable Prefabs & Convert Scene")]
        public static void BuildPrefabsAndConvertScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Alchemy] Please exit Play Mode first!");
                return;
            }

            EnsurePrefabFolders();
            var catalog = CreateAllPrefabs();
            ConvertActiveSceneToManualPrefabs(catalog);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Alchemy] Scene converted to manual placeable prefabs! You can now move, delete, duplicate, or drag new prefabs from Assets/Prefabs/.");
        }

        private static Dictionary<string, GameObject> CreateAllPrefabs()
        {
            var spritesByName = LoadEnvironmentSpritesByName();
            var catalog = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

            var propSpecs = new[]
            {
                // Trees
                new PropPrefabSpec { spriteName = "sprout_tree_tall",  prefabName = "Tree_Tall",  folder = TreesFolder, scale = 1.35f, colliderRadius = 0.42f, isTrigger = false, isFlammable = true,  canBePushed = false, mass = 4.5f,  durability = 75f, sortByY = true,  defaultSortingOrder = 0 },
                new PropPrefabSpec { spriteName = "sprout_tree_oak",   prefabName = "Tree_Oak",   folder = TreesFolder, scale = 1.35f, colliderRadius = 0.42f, isTrigger = false, isFlammable = true,  canBePushed = false, mass = 4.5f,  durability = 75f, sortByY = true,  defaultSortingOrder = 0 },
                new PropPrefabSpec { spriteName = "sprout_tree_apple", prefabName = "Tree_Apple", folder = TreesFolder, scale = 1.35f, colliderRadius = 0.42f, isTrigger = false, isFlammable = true,  canBePushed = false, mass = 4.5f,  durability = 75f, sortByY = true,  defaultSortingOrder = 0 },

                // Rocks
                new PropPrefabSpec { spriteName = "sprout_rock_small", prefabName = "Rock_Small", folder = RocksFolder, scale = 1.0f,  colliderRadius = 0.30f, isTrigger = false, isFlammable = false, canBePushed = true,  mass = 1.2f,  durability = 35f, sortByY = true,  defaultSortingOrder = 0 },
                new PropPrefabSpec { spriteName = "sprout_rock_large", prefabName = "Rock_Large", folder = RocksFolder, scale = 1.0f,  colliderRadius = 0.34f, isTrigger = false, isFlammable = false, canBePushed = true,  mass = 1.8f,  durability = 50f, sortByY = true,  defaultSortingOrder = 0 },
                new PropPrefabSpec { spriteName = "sprout_rock_big2",  prefabName = "Rock_Boulder", folder = RocksFolder, scale = 1.0f, colliderRadius = 0.34f, isTrigger = false, isFlammable = false, canBePushed = true,  mass = 2.0f,  durability = 55f, sortByY = true,  defaultSortingOrder = 0 },

                // Decor (walk-through triggers)
                new PropPrefabSpec { spriteName = "sprout_bush_1",     prefabName = "Bush_1",        folder = DecorFolder, scale = 1.0f, colliderRadius = 0.24f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.75f, durability = 25f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_bush_2",     prefabName = "Bush_2",        folder = DecorFolder, scale = 1.0f, colliderRadius = 0.24f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.75f, durability = 25f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_mushroom_1", prefabName = "Mushroom_Red",  folder = DecorFolder, scale = 1.0f, colliderRadius = 0.20f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.5f,  durability = 20f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_mushroom_2", prefabName = "Mushroom_Mini", folder = DecorFolder, scale = 1.0f, colliderRadius = 0.18f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.5f,  durability = 20f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_flower_y",   prefabName = "Flower_Yellow", folder = DecorFolder, scale = 1.0f, colliderRadius = 0.18f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.4f,  durability = 15f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_flower_p",   prefabName = "Flower_Pink",   folder = DecorFolder, scale = 1.0f, colliderRadius = 0.18f, isTrigger = true, isFlammable = true, canBePushed = true, mass = 0.4f,  durability = 15f, sortByY = false, defaultSortingOrder = -9000 },
                new PropPrefabSpec { spriteName = "sprout_stump",      prefabName = "Stump",         folder = DecorFolder, scale = 1.0f, colliderRadius = 0.22f, isTrigger = true, isFlammable = true, canBePushed = false, mass = 2.0f, durability = 40f, sortByY = false, defaultSortingOrder = -9000 },
            };

            foreach (var spec in propSpecs)
            {
                if (!spritesByName.TryGetValue(spec.spriteName, out Sprite sprite) || sprite == null) continue;
                GameObject prefab = CreateOrUpdatePropPrefab(spec, sprite);
                if (prefab != null) catalog[spec.prefabName] = prefab;
            }

            // Enemies
            string[] slimeKeys = { "Slime_Green", "Slime_Blue", "Slime_Red" };
            foreach (string key in slimeKeys)
            {
                var ctrl = Resources.Load<RuntimeAnimatorController>($"Animations/{key}");
                if (ctrl == null) continue;
                GameObject prefab = CreateOrUpdateSlimePrefab(key, ctrl);
                if (prefab != null) catalog[key] = prefab;
            }

            return catalog;
        }

        private static GameObject CreateOrUpdatePropPrefab(PropPrefabSpec spec, Sprite sprite)
        {
            var go = new GameObject(spec.prefabName);
            go.transform.localScale = Vector3.one * spec.scale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = spec.defaultSortingOrder;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = spec.colliderRadius;
            col.isTrigger = spec.isTrigger;

            var interactable = go.AddComponent<InteractableEntity2D>();
            interactable.isFlammable = spec.isFlammable;
            interactable.isShatterable = true;
            interactable.canBePushed = spec.canBePushed;
            interactable.mass = spec.mass;
            interactable.durability = spec.durability;
            interactable.sortByY = spec.sortByY;

            string path = $"{spec.folder}/{spec.prefabName}.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return saved;
        }

        private static GameObject CreateOrUpdateSlimePrefab(string slimeName, RuntimeAnimatorController ctrl)
        {
            var go = new GameObject(slimeName);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 4;
            if (ctrl.animationClips != null && ctrl.animationClips.Length > 0)
            {
                var bindings = AnimationUtility.GetObjectReferenceCurveBindings(ctrl.animationClips[0]);
                if (bindings.Length > 0)
                {
                    var keys = AnimationUtility.GetObjectReferenceCurve(ctrl.animationClips[0], bindings[0]);
                    if (keys != null && keys.Length > 0)
                    {
                        sr.sprite = keys[0].value as Sprite;
                    }
                }
            }

            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.35f;

            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;

            var slime = go.AddComponent<SlimeEnemy2D>();
            slime.animatorController = ctrl;

            string path = $"{EnemiesFolder}/{slimeName}.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return saved;
        }

        private static void ConvertActiveSceneToManualPrefabs(Dictionary<string, GameObject> catalog)
        {
            var worldGen = UnityEngine.Object.FindFirstObjectByType<SimpleWorldGenerator2D>();
            int mapW = worldGen != null ? worldGen.mapWidthTiles : 48;
            int mapH = worldGen != null ? worldGen.mapHeightTiles : 48;
            int seed = worldGen != null ? worldGen.randomSeed : 42;
            int treeCount = worldGen != null ? worldGen.treeCount : 34;
            int rockCount = worldGen != null ? worldGen.rockCount : 18;
            int decorCount = worldGen != null ? worldGen.decorCount : 45;
            int slimeCount = worldGen != null ? worldGen.slimeCount : 8;

            if (worldGen != null)
            {
                worldGen.generateOnAwake = false;
                // Remove old procedural children from WorldMap, keeping only PixelGround
                for (int i = worldGen.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = worldGen.transform.GetChild(i);
                    if (child.name != "PixelGround")
                    {
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                    }
                }
                worldGen.EnsureGroundExists();
                EditorUtility.SetDirty(worldGen);
            }

            // Replace/create MapObjects root with clean subfolders
            GameObject oldRoot = GameObject.Find("MapObjects");
            if (oldRoot != null)
            {
                UnityEngine.Object.DestroyImmediate(oldRoot);
            }

            var root = new GameObject("MapObjects");
            var treesGroup = CreateGroup(root.transform, "Trees");
            var rocksGroup = CreateGroup(root.transform, "Rocks");
            var decorGroup = CreateGroup(root.transform, "Decor");
            var enemiesGroup = CreateGroup(root.transform, "Enemies");

            var treePrefabs = FilterCatalog(catalog, "Tree_");
            var rockPrefabs = FilterCatalog(catalog, "Rock_");
            var decorPrefabs = FilterCatalog(catalog, "Bush_", "Mushroom_", "Flower_", "Stump");
            var slimePrefabs = FilterCatalog(catalog, "Slime_");

            var prevState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);

            PlaceStarterGroup(treePrefabs, treesGroup, treeCount, mapW, mapH, minDistFromOrigin: 4.0f, avoidPath: true, sortByY: true);
            PlaceStarterGroup(rockPrefabs, rocksGroup, rockCount, mapW, mapH, minDistFromOrigin: 4.0f, avoidPath: true, sortByY: true);
            PlaceStarterGroup(decorPrefabs, decorGroup, decorCount, mapW, mapH, minDistFromOrigin: 4.0f, avoidPath: true, sortByY: false);
            PlaceStarterGroup(slimePrefabs, enemiesGroup, slimeCount, mapW, mapH, minDistFromOrigin: 5.5f, avoidPath: false, sortByY: true);

            UnityEngine.Random.state = prevState;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        private static void PlaceStarterGroup(
            List<GameObject> prefabs,
            Transform parent,
            int count,
            int mapW,
            int mapH,
            float minDistFromOrigin,
            bool avoidPath,
            bool sortByY)
        {
            if (prefabs.Count == 0) return;

            int spawned = 0;
            int attempts = 0;
            float halfW = mapW * 0.5f - 3.5f;
            float halfH = mapH * 0.5f - 3.5f;

            while (spawned < count && attempts < count * 12)
            {
                attempts++;
                Vector2 pos = new Vector2(UnityEngine.Random.Range(-halfW, halfW), UnityEngine.Random.Range(-halfH, halfH));
                if (pos.magnitude < minDistFromOrigin) continue;
                if (avoidPath && Mathf.Abs(pos.y) < 2.2f) continue;

                float riverCenterX = 9f + Mathf.Sin(pos.y * 0.18f) * 4.5f;
                if (Mathf.Abs(pos.x - riverCenterX) < 3.0f) continue;

                GameObject prefab = prefabs[UnityEngine.Random.Range(0, prefabs.Count)];
                var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
                if (instance == null) continue;

                instance.transform.position = new Vector3(pos.x, pos.y, 0f);
                if (sortByY)
                {
                    var sr = instance.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.sortingOrder = Mathf.RoundToInt(-pos.y * 10f);
                }

                spawned++;
            }
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static List<GameObject> FilterCatalog(Dictionary<string, GameObject> catalog, params string[] prefixes)
        {
            var list = new List<GameObject>();
            foreach (var kvp in catalog)
            {
                for (int i = 0; i < prefixes.Length; i++)
                {
                    if (kvp.Key.StartsWith(prefixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(kvp.Value);
                        break;
                    }
                }
            }
            return list;
        }

        private static Dictionary<string, Sprite> LoadEnvironmentSpritesByName()
        {
            var dict = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            Sprite[] loaded = Resources.LoadAll<Sprite>("Environment");
            if (loaded == null) return dict;

            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && !dict.ContainsKey(loaded[i].name))
                {
                    dict[loaded[i].name] = loaded[i];
                }
            }
            return dict;
        }

        private static void EnsurePrefabFolders()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/Environment");
            EnsureFolder(TreesFolder);
            EnsureFolder(RocksFolder);
            EnsureFolder(DecorFolder);
            EnsureFolder(EnemiesFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int idx = path.LastIndexOf('/');
            string parent = path.Substring(0, idx);
            string child = path.Substring(idx + 1);
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
