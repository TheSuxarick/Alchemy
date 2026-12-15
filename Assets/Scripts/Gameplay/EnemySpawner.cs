using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Prefab-backed pooled enemy factory. Uses <see cref="EnemyCatalogSO"/> from Resources/Enemies/EnemyCatalog
    /// (populated by Editor tools) and falls back cleanly to cached runtime prefab templates so enemies are
    /// 100% pooled with zero per-wave Resources.Load calls or ad-hoc GameObject construction.
    /// </summary>
    public static class EnemySpawner
    {
        private static readonly string[] SlimeAnimatorPaths =
        {
            "Animations/Slime_Green",
            "Animations/Slime_Blue",
            "Animations/Slime_Red"
        };

        private static EnemyCatalogSO _catalog;
        private static bool _catalogSearched;
        private static RuntimeAnimatorController[] _cachedSlimeControllers;

        private static Transform _templateRoot;
        private static SlimeEnemy2D[] _fallbackSlimeTemplates;
        private static ElementalMageEnemy2D[] _fallbackMageTemplates;
        private static MinotaurBossEnemy2D _fallbackBossTemplate;

        // Clears all caches when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearCaches()
        {
            _catalog = null;
            _catalogSearched = false;
            _cachedSlimeControllers = null;
            _templateRoot = null;
            _fallbackSlimeTemplates = null;
            _fallbackMageTemplates = null;
            _fallbackBossTemplate = null;
        }

        // Loads the enemy catalog once.
        private static EnemyCatalogSO GetCatalog()
        {
            if (!_catalogSearched)
            {
                _catalogSearched = true;
                _catalog = Resources.Load<EnemyCatalogSO>("Enemies/EnemyCatalog");
            }
            return _catalog;
        }

        // Spawns a slime from the pool with health based on the wave.
        public static SlimeEnemy2D SpawnSlime(Vector3 position, int variantIndex, int waveNumber)
        {
            PoolService pool = PoolService.Instance;
            if (pool == null) return null;

            SlimeEnemy2D prefab = ResolveSlimePrefab(variantIndex);
            if (prefab == null) return null;

            SlimeEnemy2D slime = pool.SpawnPrefab(prefab, position, Quaternion.identity);
            if (slime == null) return null;

            EnemyCatalogSO catalog = GetCatalog();
            float baseHp = catalog != null && catalog.slimeConfig != null ? catalog.slimeConfig.baseMaxHealth : 60f;
            float perWaveHp = catalog != null && catalog.slimeConfig != null ? catalog.slimeConfig.healthPerWave : 14f;

            slime.maxHealth = baseHp + Mathf.Max(0, waveNumber - 1) * perWaveHp;
            slime.SetHealth(slime.maxHealth);

            RuntimeAnimatorController[] controllers = GetSlimeControllers();
            if (controllers.Length > 0)
            {
                slime.SetAnimatorController(controllers[Mathf.Abs(variantIndex) % controllers.Length]);
            }

            if (GameplayContext.Current != null && GameplayContext.Current.Player != null)
            {
                slime.InjectPlayer(GameplayContext.Current.Player);
            }

            return slime;
        }

        // Spawns a mage of an element with health based on the wave.
        public static ElementalMageEnemy2D SpawnMage(Vector3 position, MageElement element, int waveNumber)
        {
            PoolService pool = PoolService.Instance;
            if (pool == null) return null;

            ElementalMageEnemy2D prefab = ResolveMagePrefab(element);
            if (prefab == null) return null;

            ElementalMageEnemy2D mage = pool.SpawnPrefab(prefab, position, Quaternion.identity);
            if (mage == null) return null;

            EnemyCatalogSO catalog = GetCatalog();
            float baseHp = catalog != null && catalog.mageConfig != null ? catalog.mageConfig.baseMaxHealth : 110f;
            float perWaveHp = catalog != null && catalog.mageConfig != null ? catalog.mageConfig.healthPerWave : 25f;

            mage.InitializeElement(element);
            mage.maxHealth = baseHp + Mathf.Max(0, waveNumber - 1) * perWaveHp;
            mage.SetHealth(mage.maxHealth);

            if (GameplayContext.Current != null && GameplayContext.Current.Player != null)
            {
                mage.InjectPlayer(GameplayContext.Current.Player);
            }

            return mage;
        }

        // Spawns the Minotaur boss (or a weaker "echo" copy).
        public static MinotaurBossEnemy2D SpawnMinotaur(Vector3 position, int waveNumber, WaveManager2D waveManager, bool asEcho)
        {
            PoolService pool = PoolService.Instance;
            if (pool == null) return null;

            MinotaurBossEnemy2D prefab = ResolveMinotaurPrefab();
            if (prefab == null) return null;

            MinotaurBossEnemy2D boss = pool.SpawnPrefab(prefab, position, Quaternion.identity);
            if (boss == null) return null;

            boss.ConfigureForWave(waveNumber, waveManager, asEcho);
            if (GameplayContext.Current != null && GameplayContext.Current.Player != null)
            {
                boss.InjectPlayer(GameplayContext.Current.Player);
            }

            return boss;
        }

        // Loads the slime color animators once.
        private static RuntimeAnimatorController[] GetSlimeControllers()
        {
            if (_cachedSlimeControllers != null) return _cachedSlimeControllers;

            var valid = new System.Collections.Generic.List<RuntimeAnimatorController>(SlimeAnimatorPaths.Length);
            for (int i = 0; i < SlimeAnimatorPaths.Length; i++)
            {
                var ctrl = Resources.Load<RuntimeAnimatorController>(SlimeAnimatorPaths[i]);
                if (ctrl != null) valid.Add(ctrl);
            }
            _cachedSlimeControllers = valid.ToArray();
            return _cachedSlimeControllers;
        }

        // Makes a hidden parent object for backup enemy templates.
        private static Transform EnsureTemplateRoot()
        {
            if (_templateRoot != null) return _templateRoot;
            var go = new GameObject("[EnemyRuntimeTemplates]");
            go.SetActive(false);
            _templateRoot = go.transform;
            return _templateRoot;
        }

        // Gets the slime prefab from the catalog, or makes a backup template.
        private static SlimeEnemy2D ResolveSlimePrefab(int variantIndex)
        {
            EnemyCatalogSO catalog = GetCatalog();
            if (catalog != null && catalog.slimePrefabs != null && catalog.slimePrefabs.Length > 0)
            {
                SlimeEnemy2D candidate = catalog.slimePrefabs[Mathf.Abs(variantIndex) % catalog.slimePrefabs.Length];
                if (candidate != null) return candidate;
            }

            RuntimeAnimatorController[] controllers = GetSlimeControllers();
            int count = Mathf.Max(1, controllers.Length);
            if (_fallbackSlimeTemplates == null || _fallbackSlimeTemplates.Length != count)
            {
                _fallbackSlimeTemplates = new SlimeEnemy2D[count];
            }

            int idx = Mathf.Abs(variantIndex) % count;
            if (_fallbackSlimeTemplates[idx] == null)
            {
                Transform root = EnsureTemplateRoot();
                var go = new GameObject($"Template_Slime_{idx}");
                go.transform.SetParent(root, false);
                var slime = go.AddComponent<SlimeEnemy2D>();
                if (controllers.Length > 0) slime.animatorController = controllers[idx];
                _fallbackSlimeTemplates[idx] = slime;
            }

            return _fallbackSlimeTemplates[idx];
        }

        // Gets the mage prefab from the catalog, or makes a backup template.
        private static ElementalMageEnemy2D ResolveMagePrefab(MageElement element)
        {
            EnemyCatalogSO catalog = GetCatalog();
            if (catalog != null)
            {
                ElementalMageEnemy2D fromCatalog = catalog.GetMagePrefab(element);
                if (fromCatalog != null) return fromCatalog;
            }

            if (_fallbackMageTemplates == null || _fallbackMageTemplates.Length < 4)
            {
                _fallbackMageTemplates = new ElementalMageEnemy2D[4];
            }

            int idx = (int)element;
            if (_fallbackMageTemplates[idx] == null)
            {
                Transform root = EnsureTemplateRoot();
                var go = new GameObject($"Template_Mage_{element}");
                go.transform.SetParent(root, false);
                var mage = go.AddComponent<ElementalMageEnemy2D>();
                mage.element = element;
                _fallbackMageTemplates[idx] = mage;
            }

            return _fallbackMageTemplates[idx];
        }

        // Gets the boss prefab from the catalog, or makes a backup template.
        private static MinotaurBossEnemy2D ResolveMinotaurPrefab()
        {
            EnemyCatalogSO catalog = GetCatalog();
            if (catalog != null && catalog.minotaurBossPrefab != null)
            {
                return catalog.minotaurBossPrefab;
            }

            if (_fallbackBossTemplate == null)
            {
                Transform root = EnsureTemplateRoot();
                var go = new GameObject("Template_MinotaurBoss");
                go.transform.SetParent(root, false);
                _fallbackBossTemplate = go.AddComponent<MinotaurBossEnemy2D>();
            }

            return _fallbackBossTemplate;
        }
    }
}
