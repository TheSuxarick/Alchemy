using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Lightweight scene-scoped Composition Root for gameplay scenes.
    /// Automatically wires Camera, Player, WorldMapService, SpellDrawingController, WaveManager2D,
    /// and PoolService once on scene load so no script relies on per-frame Find* or Camera.main lookups.
    /// </summary>
    public sealed class GameplayContext : MonoBehaviour
    {
        public static GameplayContext Current { get; private set; }

        private static bool _sceneHookRegistered;

        public Camera MainCamera { get; private set; }
        public PlayerController2D Player { get; private set; }
        public WorldMapService WorldMap { get; private set; }
        public SpellDrawingController SpellController { get; private set; }
        public WaveManager2D WaveManager { get; private set; }
        public PoolService Pool { get; private set; }
        public PlayerInventory Inventory { get; private set; }
        public PlayerBuffs Buffs { get; private set; }
        public SaveGameService Saves { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Current = null;
            _sceneHookRegistered = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterSceneBootstrap()
        {
            if (!_sceneHookRegistered)
            {
                _sceneHookRegistered = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            EnsureForActiveScene();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureForActiveScene();
        }

        public static GameplayContext EnsureForActiveScene()
        {
            if (Current != null) return Current;

            var existing = FindAnyObjectByType<GameplayContext>();
            if (existing != null)
            {
                existing.InitializeIfNeeded();
                return existing;
            }

            // Only bootstrap in gameplay scenes (scenes containing Player, SpellDrawingController, or WaveManager)
            var player = FindAnyObjectByType<PlayerController2D>();
            var spells = FindAnyObjectByType<SpellDrawingController>();
            var waves = FindAnyObjectByType<WaveManager2D>();
            if (player == null && spells == null && waves == null)
            {
                return null;
            }

            var go = new GameObject("[GameplayContext]");
            var ctx = go.AddComponent<GameplayContext>();
            ctx.InitializeIfNeeded();
            return ctx;
        }

        private bool _initialized;

        private void Awake()
        {
            if (Current != null && Current != this)
            {
                Destroy(gameObject);
                return;
            }
            Current = this;
            InitializeIfNeeded();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                GameplayEvents.ClearBossHud();
                Current = null;
            }
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;
            Current = this;

            MainCamera = Camera.main ?? FindAnyObjectByType<Camera>();
            Pool = PoolService.Instance;

            WorldMap = FindAnyObjectByType<WorldMapService>();
            if (WorldMap == null)
            {
                WorldMap = gameObject.AddComponent<WorldMapService>();
            }
            WorldMap.RefreshTilemaps();

            Player = FindAnyObjectByType<PlayerController2D>();
            SpellController = FindAnyObjectByType<SpellDrawingController>();
            WaveManager = FindAnyObjectByType<WaveManager2D>();

            if (Player != null)
            {
                Player.InjectDependencies(MainCamera, WorldMap, SpellController);
            }

            if (WaveManager != null)
            {
                WaveManager.InjectDependencies(Player, WorldMap);
            }

            if (Player != null && WaveManager != null && FindAnyObjectByType<NearestEnemyPointer>() == null)
            {
                var ptrGo = new GameObject("[NearestEnemyPointer]");
                ptrGo.AddComponent<NearestEnemyPointer>().Initialize(Player, WaveManager);
            }

            Inventory = new PlayerInventory();

            Buffs = new PlayerBuffs();
            if (SpellController != null) SpellController.Buffs = Buffs;
            Buffs.BuffApplied += OnBuffApplied;

            Saves = gameObject.AddComponent<SaveGameService>();
            Saves.Initialize(this);

            GameplayEvents.PublishContextReady(this);
        }

        private void OnBuffApplied(BuffEffect effect, float amount, string spellId)
        {
            if (effect == BuffEffect.MaxHealth && Player != null)
            {
                Player.AddMaxHealth(amount);
            }
        }
    }
}
