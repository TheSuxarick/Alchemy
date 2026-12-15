using System;
using System.Collections.Generic;
using Alchemy.Audio;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Wave & boss encounter coordinator. The run is won once <see cref="totalWaves"/> waves are cleared
    /// (0 keeps it endless).
    /// Completely decoupled from OnGUI, uses <see cref="WorldMapService"/> for real Tilemap land/water/obstacle
    /// spawn validation, pools enemies via <see cref="EnemySpawner"/>, tracks defeats via <see cref="Enemy2D.Defeated"/>
    /// events, and registers any pre-placed scene enemies into Wave 1.
    /// </summary>
    public class WaveManager2D : MonoBehaviour
    {
        public enum WavePhase
        {
            WaveCombat,
            BossPhase,
            Intermission,
            Victory
        }

        private static readonly MageElement[] AllMageElements =
        {
            MageElement.Fire,
            MageElement.Lightning,
            MageElement.Water,
            MageElement.Darkness
        };

        [Header("Arena Bounds")]
        public int mapWidthTiles = 48;
        public int mapHeightTiles = 48;
        public Vector2 bossGladeCenter = new Vector2(16.5f, 0f);
        public float intermissionSeconds = 4.0f;

        [Header("Run Length")]
        [Tooltip("Clearing this wave wins the run and opens the victory screen. 0 = endless.")]
        [Min(0)] public int totalWaves = 10;
        [Tooltip("Seconds between the final boss falling and the victory screen.")]
        public float victoryDelaySeconds = 1.6f;

        public int CurrentWave { get; private set; } = 1;
        public WavePhase CurrentPhase { get; private set; } = WavePhase.Intermission;
        public int ActiveEnemyCount => _activeEnemies.Count;
        public float IntermissionRemaining => Mathf.Max(0f, _intermissionTimer);
        public bool IsEndless => totalWaves <= 0;
        public bool IsFinalWave => !IsEndless && CurrentWave >= totalWaves;

        public event Action StateChanged;

        private readonly HashSet<Enemy2D> _activeEnemies = new HashSet<Enemy2D>();
        private PlayerController2D _player;
        private WorldMapService _worldMap;
        private float _intermissionTimer;
        private bool _started;
        private bool _awaitingReward;
        private float _victoryTimer;
        private bool _victoryPublished;

        // Gives the wave manager the player and the map.
        public void InjectDependencies(PlayerController2D player, WorldMapService worldMap)
        {
            _player = player;
            _worldMap = worldMap;
        }

        /// <summary>Returns the closest living enemy in the current wave, or null if none remain.</summary>
        public Enemy2D GetNearestActiveEnemy(Vector2 fromPosition)
        {
            Enemy2D best = null;
            float bestDistSq = float.MaxValue;
            foreach (Enemy2D enemy in _activeEnemies)
            {
                if (enemy == null || !enemy.IsAlive) continue;
                float distSq = ((Vector2)enemy.transform.position - fromPosition).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = enemy;
                }
            }
            return best;
        }

        // Starts the first wave if not started yet.
        private void Start()
        {
            GameplayContext.EnsureForActiveScene();
            if (!_started)
            {
                Initialize(mapWidthTiles, mapHeightTiles, bossGladeCenter);
            }
        }

        // Sets map size and boss spot, then starts the first wave (or the saved wave).
        public void Initialize(int widthTiles, int heightTiles, Vector2 gladeCenter)
        {
            if (_started) return;
            _started = true;
            mapWidthTiles = widthTiles;
            mapHeightTiles = heightTiles;
            bossGladeCenter = gladeCenter;

            ResolveDependencies();
            GameplayContext ctx = GameplayContext.Current;
            int firstWave = ctx != null && ctx.Saves != null ? ctx.Saves.ResumeWave : 1;
            if (!IsEndless) firstWave = Mathf.Min(firstWave, totalWaves);
            GameplayEvents.ResetRunWon();
            StartWave(firstWave, absorbPrePlacedSceneEnemies: true);
        }

        // Adds an enemy to this wave and listens for its death.
        public void RegisterSpawnedEnemy(Enemy2D enemy)
        {
            if (enemy == null || !enemy.IsAlive) return;
            if (_activeEnemies.Add(enemy))
            {
                enemy.Defeated -= OnEnemyDefeated;
                enemy.Defeated += OnEnemyDefeated;
                StateChanged?.Invoke();
            }
        }

        // Same as above, but from a GameObject.
        public void RegisterSpawnedEnemy(GameObject enemyGo)
        {
            if (enemyGo != null && enemyGo.TryGetComponent(out Enemy2D enemy))
            {
                RegisterSpawnedEnemy(enemy);
            }
        }

        // Removes a dead enemy from the wave list.
        private void OnEnemyDefeated(Enemy2D enemy)
        {
            if (enemy != null)
            {
                enemy.Defeated -= OnEnemyDefeated;
                _activeEnemies.Remove(enemy);
            }
            StateChanged?.Invoke();
        }

        // Moves the wave forward: enemies -> boss -> break (or victory) -> next wave.
        private void Update()
        {
            if (!_started) return;

            switch (CurrentPhase)
            {
                case WavePhase.WaveCombat:
                    if (_activeEnemies.Count == 0)
                    {
                        StartBossPhase();
                    }
                    break;

                case WavePhase.BossPhase:
                    if (_activeEnemies.Count == 0)
                    {
                        if (IsFinalWave) CompleteRun();
                        else CompleteWaveAndStartIntermission();
                    }
                    break;

                case WavePhase.Victory:
                    if (_victoryPublished) break;
                    _victoryTimer -= Time.deltaTime;
                    if (_victoryTimer <= 0f && (_player == null || !_player.IsDead))
                    {
                        _victoryPublished = true;
                        GameplayEvents.PublishRunWon(CurrentWave);
                    }
                    break;

                case WavePhase.Intermission:
                    if (_awaitingReward) break;
                    _intermissionTimer -= Time.deltaTime;
                    if (_intermissionTimer <= 0f)
                    {
                        StartWave(CurrentWave + 1, absorbPrePlacedSceneEnemies: false);
                    }
                    break;
            }
        }

        /// <summary>
        /// Debug jump: kills every living enemy without letting their deaths advance the wave,
        /// then starts <paramref name="waveNumber"/> from its combat phase. Returns the wave actually started.
        /// </summary>
        public int JumpToWave(int waveNumber)
        {
            if (!_started) return CurrentWave;

            int target = Mathf.Max(1, waveNumber);
            if (!IsEndless) target = Mathf.Min(target, totalWaves);

            KillAllWithoutProgress();
            _awaitingReward = false;
            _victoryPublished = false;
            _intermissionTimer = 0f;

            // Count the skipped waves as cleared so pause saves and autosaves match the jump.
            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.Saves != null) ctx.Saves.SaveAfterWave(target - 1);

            StartWave(target, absorbPrePlacedSceneEnemies: false);
            return CurrentWave;
        }

        /// <summary>Debug: kills every enemy, ends the run as won and shows the victory screen right away.</summary>
        public void ForceWin()
        {
            if (!_started || _victoryPublished) return;

            KillAllWithoutProgress();
            _awaitingReward = false;
            CurrentPhase = WavePhase.Victory;
            _victoryPublished = true;
            StateChanged?.Invoke();
            GameplayEvents.PublishRunWon(IsEndless ? CurrentWave : totalWaves);
        }

        // Unsubscribes first so the kills don't trigger boss/intermission transitions, then kills every living enemy.
        private void KillAllWithoutProgress()
        {
            ClearEnemySubscriptions();
            Enemy2D[] enemies = FindObjectsByType<Enemy2D>(FindObjectsInactive.Exclude);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].IsAlive) enemies[i].Kill();
            }
        }

        // Spawns slimes and mages for this wave and shows the wave banner.
        private void StartWave(int waveNumber, bool absorbPrePlacedSceneEnemies)
        {
            ResolveDependencies();

            CurrentWave = Mathf.Max(1, waveNumber);
            CurrentPhase = WavePhase.WaveCombat;
            ClearEnemySubscriptions();

            int targetSlimeCount = 4 + CurrentWave * 2;
            int targetMageCount = 1 + CurrentWave;

            int absorbedSlimes = 0;
            int absorbedMages = 0;

            if (absorbPrePlacedSceneEnemies)
            {
                Enemy2D[] prePlaced = FindObjectsByType<Enemy2D>();
                for (int i = 0; i < prePlaced.Length; i++)
                {
                    Enemy2D enemy = prePlaced[i];
                    if (enemy == null || !enemy.gameObject.activeInHierarchy || !enemy.IsAlive) continue;

                    if (_player != null) enemy.InjectPlayer(_player);
                    RegisterSpawnedEnemy(enemy);

                    if (enemy is SlimeEnemy2D) absorbedSlimes++;
                    else if (enemy is ElementalMageEnemy2D) absorbedMages++;
                }
            }

            int slimesToSpawn = Mathf.Max(0, targetSlimeCount - absorbedSlimes);
            int magesToSpawn = Mathf.Max(0, targetMageCount - absorbedMages);

            if (slimesToSpawn > 0) SpawnSlimes(slimesToSpawn, nearPoint: null, minPlayerDist: 6.0f);
            if (magesToSpawn > 0) SpawnMages(magesToSpawn, nearPoint: null, minPlayerDist: 7.0f);

            int totalSlimes = absorbedSlimes + slimesToSpawn;
            int totalMages = absorbedMages + magesToSpawn;

            var lib = PvfxVfxLibrary.Instance;
            GameplayEvents.PublishWaveBanner(new WaveBannerPayload(
                IsEndless ? $"WAVE {CurrentWave}" : IsFinalWave ? $"FINAL WAVE {CurrentWave}" : $"WAVE {CurrentWave} / {totalWaves}",
                $"{totalSlimes} Slimes · {totalMages} Elemental Mages",
                new Color(0.45f, 0.9f, 1f),
                2.4f,
                lib != null ? lib.waveStart : null));

            AudioManager.Instance.PlaySfx("rune_success", 0.8f, 0.02f);
            StateChanged?.Invoke();
        }

        // Spawns the Minotaur boss with some helper enemies.
        private void StartBossPhase()
        {
            ResolveDependencies();
            CurrentPhase = WavePhase.BossPhase;

            Vector3 playerPos = _player != null ? _player.transform.position : Vector3.zero;
            Vector3 spawnPos = PickBossSpawnPosition(playerPos);

            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.bossPortal != null)
            {
                SpellImpactVfx.Spawn(spawnPos, lib.bossPortal, 15f, 2.4f);
            }

            MinotaurBossEnemy2D boss = EnemySpawner.SpawnMinotaur(spawnPos, CurrentWave, this, asEcho: false);
            RegisterSpawnedEnemy(boss);

            int escortSlimes = 1 + CurrentWave;
            int escortMages = CurrentWave >= 2 ? Mathf.Min(4, CurrentWave - 1) : 0;

            SpawnSlimes(escortSlimes, nearPoint: (Vector2)spawnPos, minPlayerDist: 3.0f);
            if (escortMages > 0)
            {
                SpawnMages(escortMages, nearPoint: (Vector2)spawnPos, minPlayerDist: 3.5f);
            }

            string escortDesc = escortMages > 0
                ? $"Escort: {escortSlimes} Slimes · {escortMages} Mages"
                : $"Escort: {escortSlimes} Slimes";

            GameplayEvents.PublishWaveBanner(new WaveBannerPayload(
                $"WAVE {CurrentWave} BOSS: MINOTAUR!",
                escortDesc,
                new Color(1f, 0.35f, 0.25f),
                2.8f,
                lib != null ? lib.bossAnnounce : null));

            AudioManager.Instance.PlaySfx("player_respawn", 0.9f, -0.3f);
            StateChanged?.Invoke();
        }

        // Heals the player, shows the reward screen and starts the break before the next wave.
        private void CompleteWaveAndStartIntermission()
        {
            ResolveDependencies();
            CurrentPhase = WavePhase.Intermission;
            _intermissionTimer = intermissionSeconds;

            if (_player != null)
            {
                float heal = _player.maxHealth * 0.30f;
                _player.Heal(heal);
                _player.SpawnHeadPopup($"+{Mathf.RoundToInt(heal)} HP!", new Color(0.45f, 1f, 0.55f), 16);

                var libHeal = PvfxVfxLibrary.Instance;
                if (libHeal != null && libHeal.playerHeal != null)
                {
                    SpellImpactVfx.Spawn(_player.transform.position, libHeal.playerHeal, 15f, 1.8f);
                }
            }

            var lib = PvfxVfxLibrary.Instance;
            GameplayEvents.PublishWaveBanner(new WaveBannerPayload(
                $"WAVE {CurrentWave} CLEARED!",
                "Player healed +30% HP · Next wave incoming...",
                new Color(0.45f, 1f, 0.55f),
                Mathf.Max(0.8f, intermissionSeconds - 0.3f),
                lib != null ? lib.playerHeal : null));

            AudioManager.Instance.PlaySfx("player_respawn", 0.85f, 0.05f);

            // Offer a blessing; the next wave waits until the reward screen is closed.
            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.SpellController != null)
            {
                ctx.SpellController.RefillManaForWaveClear();
            }
            _awaitingReward = GameplayEvents.PublishWaveReward(new WaveRewardRequest(
                CurrentWave,
                ctx != null ? ctx.Buffs : null,
                ctx != null ? ctx.Inventory : null,
                OnWaveRewardClosed));
            if (!_awaitingReward) Autosave();

            StateChanged?.Invoke();
        }

        /// <summary>The final boss is down: no reward or intermission, the victory screen follows a short beat.</summary>
        private void CompleteRun()
        {
            ResolveDependencies();
            CurrentPhase = WavePhase.Victory;
            _victoryTimer = victoryDelaySeconds;
            _victoryPublished = false;

            if (_player != null)
            {
                _player.SpawnHeadPopup("VICTORY!", new Color(1f, 0.85f, 0.4f), 18);
                var libHeal = PvfxVfxLibrary.Instance;
                if (libHeal != null && libHeal.playerHeal != null)
                {
                    SpellImpactVfx.Spawn(_player.transform.position, libHeal.playerHeal, 15f, 1.8f);
                }
            }

            var lib = PvfxVfxLibrary.Instance;
            GameplayEvents.PublishWaveBanner(new WaveBannerPayload(
                "ALL WAVES CLEARED!",
                "The Minotaur's line is broken",
                new Color(1f, 0.85f, 0.4f),
                Mathf.Max(0.8f, victoryDelaySeconds),
                lib != null ? lib.waveStart : null));

            AudioManager.Instance.PlaySfx("rune_success", 1f, 0.1f);
            StateChanged?.Invoke();
        }

        // Called when the reward screen closes: saves and shortens the break.
        private void OnWaveRewardClosed()
        {
            _awaitingReward = false;
            _intermissionTimer = Mathf.Min(_intermissionTimer, 1.2f);
            Autosave();
            StateChanged?.Invoke();
        }

        // Saves the game after a cleared wave.
        private void Autosave()
        {
            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.Saves != null) ctx.Saves.SaveAfterWave(CurrentWave);
        }

        // Picks a walkable spot for the boss, away from the player.
        private Vector3 PickBossSpawnPosition(Vector3 playerPos)
        {
            Vector2 preferred = Vector2.Distance(playerPos, bossGladeCenter) >= 6.5f
                ? bossGladeCenter
                : new Vector2(-12f, 0f);

            if (_worldMap != null)
            {
                if (_worldMap.IsWalkableLand(preferred, 0.72f))
                {
                    return new Vector3(preferred.x, preferred.y, 0f);
                }
                Vector2 safe = _worldMap.FindValidSpawnPoint(playerPos, 6.0f, preferred, mapWidthTiles, mapHeightTiles, 0.72f);
                return new Vector3(safe.x, safe.y, 0f);
            }

            return new Vector3(preferred.x, preferred.y, 0f);
        }

        // Spawns some slimes at valid spots.
        private void SpawnSlimes(int count, Vector2? nearPoint, float minPlayerDist)
        {
            Vector2 playerPos = _player != null ? (Vector2)_player.transform.position : Vector2.zero;

            for (int i = 0; i < count; i++)
            {
                Vector2 pos = FindSpawnPos(playerPos, minPlayerDist, nearPoint, 0.38f);
                SlimeEnemy2D slime = EnemySpawner.SpawnSlime(new Vector3(pos.x, pos.y, 0f), i, CurrentWave);
                RegisterSpawnedEnemy(slime);
            }
        }

        // Spawns some mages at valid spots with mixed elements.
        private void SpawnMages(int count, Vector2? nearPoint, float minPlayerDist)
        {
            Vector2 playerPos = _player != null ? (Vector2)_player.transform.position : Vector2.zero;

            for (int i = 0; i < count; i++)
            {
                Vector2 pos = FindSpawnPos(playerPos, minPlayerDist, nearPoint, 0.40f);
                MageElement elem = AllMageElements[(i + CurrentWave) % AllMageElements.Length];
                ElementalMageEnemy2D mage = EnemySpawner.SpawnMage(new Vector3(pos.x, pos.y, 0f), elem, CurrentWave);
                RegisterSpawnedEnemy(mage);
            }
        }

        // Finds a spawn spot (uses the map if we have it, else random).
        private Vector2 FindSpawnPos(Vector2 playerPos, float minPlayerDist, Vector2? nearPoint, float clearanceRadius)
        {
            if (_worldMap != null)
            {
                return _worldMap.FindValidSpawnPoint(playerPos, minPlayerDist, nearPoint, mapWidthTiles, mapHeightTiles, clearanceRadius);
            }

            float halfW = mapWidthTiles * 0.5f - 4f;
            float halfH = mapHeightTiles * 0.5f - 4f;
            return new Vector2(UnityEngine.Random.Range(-halfW, halfW), UnityEngine.Random.Range(-halfH, halfH));
        }

        // Finds the player and map if they are missing.
        private void ResolveDependencies()
        {
            if (GameplayContext.Current != null)
            {
                if (_player == null) _player = GameplayContext.Current.Player;
                if (_worldMap == null) _worldMap = GameplayContext.Current.WorldMap;
            }

            if (_player == null) _player = FindAnyObjectByType<PlayerController2D>();
            if (_worldMap == null) _worldMap = FindAnyObjectByType<WorldMapService>();
        }

        // Stops listening to all enemies and clears the list.
        private void ClearEnemySubscriptions()
        {
            foreach (Enemy2D enemy in _activeEnemies)
            {
                if (enemy != null)
                {
                    enemy.Defeated -= OnEnemyDefeated;
                }
            }
            _activeEnemies.Clear();
        }

        // Cleans up enemy listeners.
        private void OnDestroy()
        {
            ClearEnemySubscriptions();
        }
    }
}
