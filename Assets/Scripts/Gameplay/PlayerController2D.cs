using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Top-down 2D player: reads movement/dash/potion input from <see cref="InputReader"/>, moves the
    /// Rigidbody, handles swimming and dashing, takes damage, builds its own body + wand visuals at runtime,
    /// aims the wand at the pointer, fires spells requested by <see cref="SpellDrawingController"/>,
    /// and makes the main camera follow it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class PlayerController2D : LivingEntity2D, IDamageable
    {
        [Header("Combat")]
        // Seconds of i-frames after taking a hit (the body flashes red during this time).
        public float invincibilityDuration = 0.85f;

        [Header("Movement")]
        // Walking speed on land, in world units per second.
        public float moveSpeed = 5.5f;
        // Walking speed is multiplied by this while swimming.
        public float swimSpeedMultiplier = 0.62f;
        // Player position is clamped to [-value, +value] on both axes so they can't leave the map.
        public float mapBoundsHalfExtent = 22.5f;

        [Header("Dash (Left Shift)")]
        // Dash speed in world units per second.
        public float dashSpeed = 16.5f;
        // How long one dash lasts, in seconds.
        public float dashDuration = 0.16f;
        // Seconds before another dash is allowed.
        public float dashCooldown = 0.75f;
        [Tooltip("Multiplier for Dash speed when dashing inside water (swim surge).")]
        public float swimDashSpeedMultiplier = 0.68f;

        // --- Cached components and runtime-built visuals ---
        private Rigidbody2D _rb;
        // Sprite of the character body (child "VisualRoot").
        private SpriteRenderer _bodyRenderer;
        // Animator driving the wizard sprite; null when the fallback static sprite is used.
        private Animator _bodyAnimator;
        // True when the "Animations/Wizard" controller loaded; false means the procedural fallback sprite is used.
        private bool _usingAnimatedWizard;
        // Parent of the body sprite; offset vertically for walk bob and hop arcs.
        private Transform _visualRoot;
        // Rotates around the player to point the wand at the pointer.
        private Transform _wandPivot;
        // End of the wand; spells spawn here.
        private Transform _wandTip;
        // Crystal at the wand tip; tinted with the active spell's colour when it is ready.
        private SpriteRenderer _wandTipRenderer;
        // Soft glow around the wand tip; pulses when a spell is ready.
        private SpriteRenderer _wandGlowRenderer;

        // --- External services ---
        // Spell drawing system; raises cast and feedback events this player listens to.
        private SpellDrawingController _spellController;
        // Map lookup used to check whether the player is standing in water.
        private WorldMapService _worldMap;
        // Camera that follows the player and converts pointer position to world space.
        private Camera _mainCamera;
        // Shared input service (new Input System, Player action map).
        private InputReader _input;

        // Animator parameter IDs, hashed once instead of using strings every frame.
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int IsSwimmingHash = Animator.StringToHash("IsSwimming");

        // --- Water / swimming state ---
        // True when the player's position is over a water tile.
        private bool _isInWater;
        // True when in water and not mid-leap (dash from land, or the short hop when entering water).
        private bool _isSwimming;
        // True when the current dash began on land; a land dash leaps over water instead of swimming.
        private bool _startedDashOnLand;
        // Speed of the dash in progress (reduced when dashing from water).
        private float _activeDashSpeed;
        // Time left in the small hop played when climbing out of water onto land.
        private float _shoreHopTimer;
        // Time left in the small hop played when walking into water.
        private float _waterEntryHopTimer;

        // --- Movement / dash / feedback timers ---
        // Movement input this frame, clamped to length 1 (consumed in FixedUpdate).
        private Vector2 _moveInput;
        // Direction of the current or last dash.
        private Vector2 _dashDirection = Vector2.right;
        // Time left in the current dash; > 0 means dashing.
        private float _dashTimeRemaining;
        // Time left until another dash is allowed.
        private float _dashCooldownRemaining;
        // Countdown to the next afterimage ("ghost") spawned during a dash.
        private float _ghostSpawnTimer;
        // Phase of the walk bob for the non-animated fallback sprite.
        private float _walkBobTimer;
        // Countdown to the next footstep sound while walking.
        private float _footstepTimer;
        // Time left in post-hit invincibility.
        private float _invincibilityTimer;
        // Push-back velocity from the last hit; decays to zero over time.
        private Vector2 _damageKnockbackVel;
        // Set by the Dash input event, consumed once in the next Update.
        private bool _dashRequested;

        /// <summary>True while a dash is in progress.</summary>
        public bool IsDashing => _dashTimeRemaining > 0f;
        /// <summary>True while swimming (in water and not leaping).</summary>
        public bool IsSwimming => _isSwimming;
        /// <summary>The player ignores damage while dead, dashing, or in post-hit i-frames.</summary>
        public bool IsInvincible => IsDead || IsDashing || _invincibilityTimer > 0f;

        /// <summary>Dev cheat: while true the player takes no damage. Turning it on also refills health.</summary>
        public bool IsGodMode { get; private set; }

        /// <summary>Turns the god-mode cheat on or off; enabling it restores full health.</summary>
        public void SetGodMode(bool enabled)
        {
            IsGodMode = enabled;
            if (enabled && !IsDead)
            {
                currentHealth = maxHealth;
                NotifyHealthChanged();
            }
        }

        /// <summary>True once health hit zero and a death screen took over; the player stops moving and taking hits.</summary>
        public bool IsDead { get; private set; }
        /// <summary>Dash cooldown left, from 1 (just dashed) to 0 (ready). Used by the HUD.</summary>
        public float DashCooldownNormalized => dashCooldown > 0f ? Mathf.Clamp01(_dashCooldownRemaining / dashCooldown) : 0f;
        /// <summary>World position where spells spawn: the wand tip, or the player's position if the wand isn't built.</summary>
        public Vector3 WandTipWorldPosition => _wandTip != null ? _wandTip.position : transform.position;

        // Sets up health, physics and builds the player visuals.
        private void Awake()
        {
            // Start at full health; damage/heal popups appear this far above the player.
            currentHealth = maxHealth;
            headPopupOffsetY = 0.75f;

            // Top-down physics: no gravity, no spinning, smooth and tunnel-proof movement.
            _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var col = GetComponent<CircleCollider2D>();
            col.radius = 0.35f;

            BuildCharacterAndWandVisuals();
        }

        // Time left on the heal potion's health regeneration.
        private float _healthRegenTimer;
        // Health restored per second while the regeneration lasts.
        private float _healthRegenRate;

        // Starts listening to dash, potion and spell events.
        private void OnEnable()
        {
            // Listen to the input actions this class handles.
            _input = InputReader.Instance;
            _input.DashPressed += OnDashPressed;
            _input.UseHealPotionPressed += OnUseHealPotionPressed;
            _input.UseManaPotionPressed += OnUseManaPotionPressed;
            // Re-subscribe to spell events if a spell controller was already injected.
            BindSpellController(_spellController);
        }

        // Makes sure the gameplay context exists.
        private void Start()
        {
            // Make sure the scene's GameplayContext (inventory etc.) exists.
            GameplayContext.EnsureForActiveScene();
        }

        // Stops listening to all input and spell events.
        private void OnDisable()
        {
            // Unsubscribe everything subscribed in OnEnable so no events fire into a disabled player.
            if (_input != null)
            {
                _input.DashPressed -= OnDashPressed;
                _input.UseHealPotionPressed -= OnUseHealPotionPressed;
                _input.UseManaPotionPressed -= OnUseManaPotionPressed;
            }
            UnbindSpellController();
        }

        /// <summary>Restores full health immediately and grants passive health regeneration for <paramref name="durationSeconds"/>.</summary>
        public void RestoreFullHealthAndBoostRegen(float durationSeconds = 30f, float regenPerSecond = 5f)
        {
            currentHealth = maxHealth;
            // Max() so a new potion never shortens or weakens a regeneration already running.
            _healthRegenTimer = Mathf.Max(_healthRegenTimer, durationSeconds);
            _healthRegenRate = Mathf.Max(_healthRegenRate, regenPerSecond);
            NotifyHealthChanged();
        }

        /// <summary>Heal potion key (1): uses one heal potion from the inventory, if there is one.</summary>
        private void OnUseHealPotionPressed()
        {
            if (IsDead || TimeScaleService.IsMenuPaused) return;
            PlayerInventory inv = GameplayContext.Current != null ? GameplayContext.Current.Inventory : null;
            // Do nothing if there is no inventory or no heal potion in it.
            if (inv == null || !inv.TryConsumeItem("heal_potion")) return;

            RestoreFullHealthAndBoostRegen(30f, 5f);
            // Feedback: popup text, sound and heal VFX.
            SpawnHeadPopup("Full HP + Regen 30s!", new Color(0.45f, 1f, 0.55f), 15);
            AudioManager.Instance.PlaySfx("player_respawn", 0.7f, 0.1f);
            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.playerHeal != null)
            {
                SpellImpactVfx.Spawn(transform.position, lib.playerHeal, 15f, 1.8f);
            }
        }

        /// <summary>Mana potion key (2): uses one mana potion to refill mana and double mana regeneration.</summary>
        private void OnUseManaPotionPressed()
        {
            if (IsDead || TimeScaleService.IsMenuPaused || _spellController == null) return;
            PlayerInventory inv = GameplayContext.Current != null ? GameplayContext.Current.Inventory : null;
            // Do nothing if there is no inventory or no mana potion in it.
            if (inv == null || !inv.TryConsumeItem("mana_potion")) return;

            _spellController.RestoreFullManaAndDoubleRegen(30f);
            // Feedback: popup text, sound and the same heal VFX.
            SpawnHeadPopup("Full Mana + 2x Regen 30s!", new Color(0.45f, 0.82f, 1f), 15);
            AudioManager.Instance.PlaySfx("player_respawn", 0.8f, 0.2f);
            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.playerHeal != null)
            {
                SpellImpactVfx.Spawn(transform.position, lib.playerHeal, 15f, 1.6f);
            }
        }

        /// <summary>Raises max health (wave-reward buff) and grants the same amount as current health.</summary>
        public void AddMaxHealth(float amount)
        {
            if (amount <= 0f) return;
            maxHealth += amount;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            NotifyHealthChanged();
        }

        /// <summary>Called by the scene bootstrap to hand the player its camera, map and spell controller.</summary>
        public void InjectDependencies(Camera mainCamera, WorldMapService worldMap, SpellDrawingController spellController)
        {
            _mainCamera = mainCamera;
            _worldMap = worldMap;
            BindSpellController(spellController);
        }

        /// <summary>Subscribes to a spell controller's cast and feedback events, switching away from any previous one.</summary>
        private void BindSpellController(SpellDrawingController controller)
        {
            if (controller == null) return;
            if (_spellController == controller)
            {
                // Same controller: remove then add, so the handlers are never subscribed twice.
                _spellController.SpellCastRequested -= OnSpellCastRequested;
                _spellController.FeedbackRequested -= OnSpellFeedbackRequested;
                _spellController.SpellCastRequested += OnSpellCastRequested;
                _spellController.FeedbackRequested += OnSpellFeedbackRequested;
                return;
            }

            // Different controller: drop the old one, then subscribe to the new one.
            UnbindSpellController();
            _spellController = controller;
            _spellController.SpellCastRequested += OnSpellCastRequested;
            _spellController.FeedbackRequested += OnSpellFeedbackRequested;
        }

        /// <summary>Unsubscribes from the current spell controller's events (keeps the reference).</summary>
        private void UnbindSpellController()
        {
            if (_spellController == null) return;
            _spellController.SpellCastRequested -= OnSpellCastRequested;
            _spellController.FeedbackRequested -= OnSpellFeedbackRequested;
        }

        /// <summary>Fires the cast spell as a projectile from the wand tip toward the pointer.</summary>
        private void OnSpellCastRequested(SpellCastPayload payload)
        {
            Vector3 spawnPos = WandTipWorldPosition;
            Vector3 mouseWorld = GetMouseWorldPosition();
            Vector2 dir = (Vector2)(mouseWorld - spawnPos);
            SpellProjectile2D.SpawnFromSpell(spawnPos, dir, payload.Spell, payload.BoostMultiplier);
        }

        /// <summary>Shows spell-system messages (e.g. "Not enough mana") as a popup above the player.</summary>
        private void OnSpellFeedbackRequested(string text, Color color, float duration)
        {
            SpawnHeadPopup(text, color, 15);
        }

        /// <summary>Dash input event: only records the request; Update decides whether a dash can start.</summary>
        private void OnDashPressed()
        {
            _dashRequested = true;
        }

        /// <summary>
        /// Deletes all child objects and rebuilds the player visuals:
        /// VisualRoot (body sprite, animated if possible) and WandPivot → WandShaft, WandTip → WandElementalGlow.
        /// Can run in Edit Mode too.
        /// </summary>
        public void BuildCharacterAndWandVisuals()
        {
            // Remove old children (Destroy in Play Mode, DestroyImmediate in Edit Mode).
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying)
                {
                    Destroy(transform.GetChild(i).gameObject);
                }
                else
                {
                    DestroyImmediate(transform.GetChild(i).gameObject);
                }
            }

            // Body: a child object so it can bob/hop without moving the collider.
            var visualGo = new GameObject("VisualRoot");
            visualGo.transform.SetParent(transform, false);
            _visualRoot = visualGo.transform;

            _bodyRenderer = visualGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sortingOrder = 5;

            // Use the animated wizard if its controller exists in Resources; otherwise a procedural static sprite.
            var wizardController = Resources.Load<RuntimeAnimatorController>("Animations/Wizard");
            if (wizardController != null)
            {
                _bodyAnimator = visualGo.AddComponent<Animator>();
                _bodyAnimator.runtimeAnimatorController = wizardController;
                _usingAnimatedWizard = true;

                // Show the first frame right away so the sprite isn't empty before the Animator ticks.
                if (wizardController.animationClips != null && wizardController.animationClips.Length > 0)
                {
                    wizardController.animationClips[0].SampleAnimation(visualGo, 0f);
                }
            }
            else
            {
                _bodyRenderer.sprite = ProceduralSpriteCache.GetAlchemistFallbackSprite();
                _usingAnimatedWizard = false;
            }

            // Wand pivot at chest height; rotating it aims the whole wand.
            var wandPivotGo = new GameObject("WandPivot");
            wandPivotGo.transform.SetParent(transform, false);
            wandPivotGo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            _wandPivot = wandPivotGo.transform;

            // Wand shaft, drawn above the body.
            var wandShaftGo = new GameObject("WandShaft");
            wandShaftGo.transform.SetParent(_wandPivot, false);
            wandShaftGo.transform.localPosition = new Vector3(0.32f, 0f, 0f);
            var shaftSr = wandShaftGo.AddComponent<SpriteRenderer>();
            shaftSr.sprite = ProceduralSpriteCache.GetWandShaftSprite();
            shaftSr.sortingOrder = 10;

            // Crystal tip at the end of the shaft; spells spawn from here.
            var wandTipGo = new GameObject("WandTip");
            wandTipGo.transform.SetParent(_wandPivot, false);
            wandTipGo.transform.localPosition = new Vector3(0.47f, 0f, 0f);
            _wandTip = wandTipGo.transform;

            _wandTipRenderer = wandTipGo.AddComponent<SpriteRenderer>();
            _wandTipRenderer.sprite = ProceduralSpriteCache.GetCrystalTipSprite();
            _wandTipRenderer.sortingOrder = 12;

            // Soft glow behind the crystal, shown when a spell is ready.
            var glowGo = new GameObject("WandElementalGlow");
            glowGo.transform.SetParent(_wandTip, false);
            glowGo.transform.localPosition = Vector3.zero;
            _wandGlowRenderer = glowGo.AddComponent<SpriteRenderer>();
            _wandGlowRenderer.sprite = ProceduralSpriteCache.GetSoftGlowSprite();
            _wandGlowRenderer.sortingOrder = 11;
        }

        /// <summary>
        /// Per-frame logic: reads input, ticks timers and regeneration, updates water/swim state,
        /// starts and runs dashes, plays footsteps, and updates visuals. Physics movement is in FixedUpdate.
        /// </summary>
        private void Update()
        {
            // Dead: drop any input so nothing carries over after a retry.
            if (IsDead)
            {
                _moveInput = Vector2.zero;
                _dashRequested = false;
                return;
            }

            // Read Move from the Player action map and take (consume) any dash request.
            Vector2 move = _input != null ? _input.Move : Vector2.zero;
            bool dashPressed = _dashRequested;
            _dashRequested = false;
            // Normalize only if longer than 1, so diagonals aren't faster but gentle stick tilts stay slow.
            _moveInput = move.sqrMagnitude > 1f ? move.normalized : move;

            float dt = Time.deltaTime;

            if (_dashCooldownRemaining > 0f) _dashCooldownRemaining -= dt;
            if (_invincibilityTimer > 0f) _invincibilityTimer -= dt;

            // Heal potion regeneration.
            if (_healthRegenTimer > 0f)
            {
                _healthRegenTimer = Mathf.Max(0f, _healthRegenTimer - dt);
                if (currentHealth < maxHealth && _healthRegenRate > 0f)
                {
                    int before = Mathf.CeilToInt(currentHealth);
                    currentHealth = Mathf.Min(maxHealth, currentHealth + _healthRegenRate * dt);
                    // Only notify the UI when the shown (rounded-up) value changes or health becomes full.
                    if (Mathf.CeilToInt(currentHealth) != before || Mathf.Approximately(currentHealth, maxHealth))
                    {
                        NotifyHealthChanged();
                    }
                }
            }

            // Ease hit knockback back to zero.
            if (_damageKnockbackVel.sqrMagnitude > 0.01f)
            {
                _damageKnockbackVel = Vector2.Lerp(_damageKnockbackVel, Vector2.zero, dt * 10f);
            }
            else
            {
                _damageKnockbackVel = Vector2.zero;
            }

            // --- Water / swimming state ---
            bool wasInWater = _isInWater;
            bool wasSwimming = _isSwimming;
            _isInWater = _worldMap != null && _worldMap.IsPositionInWater(transform.position);

            // Walked (not dashed) into water: play a short entry hop.
            if (!wasInWater && _isInWater && _dashTimeRemaining <= 0f)
            {
                _waterEntryHopTimer = 0.20f;
            }
            if (_waterEntryHopTimer > 0f)
            {
                _waterEntryHopTimer = Mathf.Max(0f, _waterEntryHopTimer - dt);
                // Left the water before the hop finished: cancel it.
                if (!_isInWater) _waterEntryHopTimer = 0f;
            }

            // While leaping (land dash over water, or the entry hop) the player is above the water, not swimming.
            bool leapingOverWater = (_dashTimeRemaining > 0f && _startedDashOnLand) || _waterEntryHopTimer > 0f;
            _isSwimming = _isInWater && !leapingOverWater;

            // Climbed out of water: play a short shore hop.
            if (wasSwimming && !_isInWater)
            {
                _shoreHopTimer = 0.18f;
            }
            if (_shoreHopTimer > 0f)
            {
                _shoreHopTimer = Mathf.Max(0f, _shoreHopTimer - dt);
            }

            // --- Dash ---
            // Start a dash only if none is running and the cooldown is over.
            if (dashPressed && _dashTimeRemaining <= 0f && _dashCooldownRemaining <= 0f)
            {
                StartDash();
            }

            if (_dashTimeRemaining > 0f)
            {
                // Dashing: count down and leave afterimages every 0.035 s.
                _dashTimeRemaining -= dt;
                _ghostSpawnTimer -= dt;
                if (_ghostSpawnTimer <= 0f)
                {
                    _ghostSpawnTimer = 0.035f;
                    SpawnDashGhost();
                }

                // A water dash that reaches land counts as a land dash and gets a shore hop.
                if (!_startedDashOnLand && !_isInWater)
                {
                    _startedDashOnLand = true;
                    _shoreHopTimer = 0.18f;
                }
            }
            else if (_moveInput.sqrMagnitude > 0.04f)
            {
                // Walking: footstep sound every 0.28 s.
                _footstepTimer -= dt;
                if (_footstepTimer <= 0f)
                {
                    _footstepTimer = 0.28f;
                    AudioManager.Instance.PlaySfx("player_step", 0.38f, 0.12f);
                }
            }
            else
            {
                // Standing still: the first step after moving again plays almost immediately.
                _footstepTimer = 0.05f;
            }

            UpdateVisualsAndWandAim(dt);
        }

        /// <summary>Moves the Rigidbody: dash velocity while dashing, otherwise walk/swim speed plus knockback, clamped to the map.</summary>
        private void FixedUpdate()
        {
            if (IsDead) return;

            float currentMoveSpeed = _isSwimming ? moveSpeed * swimSpeedMultiplier : moveSpeed;
            // A dash overrides normal movement and knockback.
            Vector2 velocity = _dashTimeRemaining > 0f
                ? _dashDirection * _activeDashSpeed
                : _moveInput * currentMoveSpeed + _damageKnockbackVel;

            // Keep the next position inside the map bounds.
            Vector2 nextPos = _rb.position + velocity * Time.fixedDeltaTime;
            nextPos.x = Mathf.Clamp(nextPos.x, -mapBoundsHalfExtent, mapBoundsHalfExtent);
            nextPos.y = Mathf.Clamp(nextPos.y, -mapBoundsHalfExtent, mapBoundsHalfExtent);

            _rb.MovePosition(nextPos);
        }

        /// <summary>IDamageable hit from a projectile/impact. The player uses its own fixed knockback, so <paramref name="knockbackSpeed"/> is ignored.</summary>
        public bool TakeImpactDamage(float damage, Vector2 hitDirection, float knockbackSpeed)
        {
            return TakeDamage(damage, hitDirection);
        }

        /// <summary>
        /// Applies damage unless invincible. Starts i-frames and knockback, then either dies (if a death screen listens),
        /// respawns at the map centre (if not), or just plays the hurt sound. Returns true if damage was applied.
        /// </summary>
        public bool TakeDamage(float damage, Vector2 hitDirection)
        {
            if (IsInvincible || IsGodMode || damage <= 0f) return false;

            currentHealth = Mathf.Max(0f, currentHealth - damage);
            _invincibilityTimer = invincibilityDuration;

            SpawnDamagePopup(damage, new Color(1f, 0.32f, 0.35f));

            // Push away from the hit; push down if there's no direction.
            Vector2 kbDir = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : Vector2.down;
            _damageKnockbackVel = kbDir * 7.5f;

            // Died and a death screen is listening: freeze the player and let the death screen take over.
            if (currentHealth <= 0f && GameplayEvents.HasPlayerDiedListener)
            {
                IsDead = true;
                _dashTimeRemaining = 0f;
                _damageKnockbackVel = Vector2.zero;
                _moveInput = Vector2.zero;
                _rb.linearVelocity = Vector2.zero;
                AudioManager.Instance.PlaySfx("player_hurt", 1f, 0f);
                NotifyHealthChanged();
                GameplayEvents.PublishPlayerDied(this);
                return true;
            }

            if (currentHealth <= 0f)
            {
                // No death screen in this scene: fall back to respawning at the centre.
                currentHealth = maxHealth;
                _rb.position = Vector2.zero;
                transform.position = Vector3.zero;
                _invincibilityTimer = 1.5f;
                SpawnHeadPopup("Respawned!", new Color(0.55f, 1f, 0.65f), 15);
                AudioManager.Instance.PlaySfx("player_respawn", 0.85f, 0.02f);
            }
            else
            {
                AudioManager.Instance.PlaySfx("player_hurt", 0.85f, 0.06f);
            }

            NotifyHealthChanged();
            return true;
        }

        /// <summary>Smoothly moves the camera toward the player after movement for this frame is done.</summary>
        private void LateUpdate()
        {
            Camera cam = ResolveMainCamera();
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                // Follow on X/Y and keep the camera's own Z.
                Vector3 targetCamPos = new Vector3(transform.position.x, transform.position.y, camPos.z);
                // Frame-rate independent smoothing; unscaled time so the camera still settles when the game is paused.
                cam.transform.position = Vector3.Lerp(camPos, targetCamPos, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            }
        }

        /// <summary>Returns the injected camera, falling back to Camera.main.</summary>
        private Camera ResolveMainCamera()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }
            return _mainCamera;
        }

        /// <summary>Starts a dash in the move direction, or toward the pointer when standing still. Water dashes are weaker.</summary>
        private void StartDash()
        {
            if (_moveInput.sqrMagnitude > 0.01f)
            {
                _dashDirection = _moveInput.normalized;
            }
            else
            {
                // Not moving: dash toward the pointer (or right if it's on top of the player).
                Vector3 mouseWorld = GetMouseWorldPosition();
                Vector2 toMouse = (Vector2)(mouseWorld - transform.position);
                _dashDirection = toMouse.sqrMagnitude > 0.001f ? toMouse.normalized : Vector2.right;
            }

            _startedDashOnLand = !_isSwimming;
            if (_isSwimming)
            {
                // Swim surge: slower, shorter, and with a longer cooldown.
                _activeDashSpeed = dashSpeed * swimDashSpeedMultiplier;
                _dashTimeRemaining = dashDuration * 0.85f;
                _dashCooldownRemaining = dashCooldown * 1.25f;
            }
            else
            {
                _activeDashSpeed = dashSpeed;
                _dashTimeRemaining = dashDuration;
                _dashCooldownRemaining = dashCooldown;
            }

            // Spawn the first afterimage right away, then play the dash sound.
            _ghostSpawnTimer = 0f;
            SpawnDashGhost();
            AudioManager.Instance.PlaySfx("player_dash", 0.78f, 0.08f);
        }

        /// <summary>Leaves a fading copy of the current body sprite, tinted with the ready spell's colour (or light blue).</summary>
        private void SpawnDashGhost()
        {
            if (_bodyRenderer == null || _bodyRenderer.sprite == null || _visualRoot == null) return;

            Color tint = (_spellController != null && _spellController.CanShootActiveSpell)
                ? _spellController.activeSpell.spellColor
                : new Color(0.55f, 0.85f, 1f, 1f);

            DashGhostVfx.Spawn(
                _visualRoot.position,
                _visualRoot.lossyScale,
                _bodyRenderer.sprite,
                _bodyRenderer.flipX,
                _bodyRenderer.sortingOrder - 1, // just behind the body
                tint);
        }

        /// <summary>
        /// Updates everything visual: sorting by Y, hit flash, walk bob / hop arcs, wand aim,
        /// animator parameters and the wand tip colour/glow.
        /// </summary>
        private void UpdateVisualsAndWandAim(float dt)
        {
            // Lower on screen = drawn in front (simple top-down depth sorting).
            int baseSort = Mathf.RoundToInt(-transform.position.y * 10f);
            if (_bodyRenderer != null)
            {
                _bodyRenderer.sortingOrder = baseSort;
                // Flash red while invincible after a hit.
                if (_invincibilityTimer > 0f)
                {
                    float flash = Mathf.PingPong(Time.unscaledTime * 16f, 1f);
                    _bodyRenderer.color = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.35f, 0.75f), flash);
                }
                else
                {
                    _bodyRenderer.color = Color.white;
                }
            }

            // Fallback static sprite has no walk animation, so fake it with a bob.
            if (!_usingAnimatedWizard && _visualRoot != null)
            {
                if (_moveInput.sqrMagnitude > 0.01f && _dashTimeRemaining <= 0f)
                {
                    _walkBobTimer += dt * 12f;
                    float bobY = Mathf.Abs(Mathf.Sin(_walkBobTimer)) * 0.07f;
                    _visualRoot.localPosition = new Vector3(0f, bobY, 0f);
                }
                else
                {
                    _visualRoot.localPosition = Vector3.Lerp(_visualRoot.localPosition, Vector3.zero, dt * 12f);
                }
            }

            // Point the wand at the pointer.
            Vector3 mouseWorld = GetMouseWorldPosition();
            Vector2 aimDir = (Vector2)(mouseWorld - transform.position);
            if (aimDir.sqrMagnitude > 0.0001f && _wandPivot != null)
            {
                float angle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
                _wandPivot.rotation = Quaternion.Euler(0f, 0f, angle);

                // Fallback sprite faces the pointer by flipping (the animated wizard uses MoveX/MoveY instead).
                if (!_usingAnimatedWizard && _bodyRenderer != null && Mathf.Abs(aimDir.x) > 0.05f)
                {
                    _bodyRenderer.flipX = aimDir.x < 0f;
                }
            }

            // Hop arcs: lift the body along a half-sine (0 → peak → 0) over the hop's duration.
            if (_visualRoot != null)
            {
                if (_dashTimeRemaining > 0f && _startedDashOnLand && _isInWater)
                {
                    // Land dash over water: biggest leap.
                    float t = 1f - Mathf.Clamp01(_dashTimeRemaining / Mathf.Max(0.01f, dashDuration));
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.28f, 0f);
                }
                else if (_waterEntryHopTimer > 0f)
                {
                    // Walking into water.
                    float t = 1f - Mathf.Clamp01(_waterEntryHopTimer / 0.20f);
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.26f, 0f);
                }
                else if (_shoreHopTimer > 0f)
                {
                    // Climbing out onto land.
                    float t = 1f - Mathf.Clamp01(_shoreHopTimer / 0.18f);
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.22f, 0f);
                }
                else if (_usingAnimatedWizard)
                {
                    // No hop: settle back to the ground.
                    _visualRoot.localPosition = Vector3.Lerp(_visualRoot.localPosition, Vector3.zero, dt * 16f);
                }
            }

            // Animated wizard: face the movement/dash direction when moving, otherwise the pointer (or down).
            if (_usingAnimatedWizard && _bodyAnimator != null)
            {
                bool isMoving = _moveInput.sqrMagnitude > 0.01f || _dashTimeRemaining > 0f;
                Vector2 facing = isMoving
                    ? (_dashTimeRemaining > 0f ? _dashDirection : _moveInput.normalized)
                    : (aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : Vector2.down);
                _bodyAnimator.SetBool(IsMovingHash, isMoving);
                _bodyAnimator.SetBool(IsSwimmingHash, _isSwimming);
                _bodyAnimator.SetFloat(MoveXHash, facing.x);
                _bodyAnimator.SetFloat(MoveYHash, facing.y);
            }

            // Wand tip shows whether a spell is ready to fire.
            bool isCharged = _spellController != null && _spellController.CanShootActiveSpell;

            if (_wandTipRenderer != null && _wandGlowRenderer != null)
            {
                if (isCharged)
                {
                    // Very dark spell colours (perceived brightness < 0.25) are pushed toward purple so they stay visible.
                    Color raw = _spellController.activeSpell.spellColor;
                    float lum = 0.299f * raw.r + 0.587f * raw.g + 0.114f * raw.b;
                    Color elemColor = lum < 0.25f
                        ? Color.Lerp(raw, new Color(0.68f, 0.38f, 1f, 1f), 0.75f)
                        : raw;

                    _wandTipRenderer.color = elemColor;

                    // Pulsing glow, slightly larger when the spell is boosted (capped at 1.35x).
                    float pulse = 0.8f + Mathf.Sin(Time.unscaledTime * 7f) * 0.12f;
                    float boostScale = Mathf.Clamp(_spellController.activeBoostMultiplier, 1f, 1.35f);
                    _wandGlowRenderer.transform.localScale = Vector3.one * (pulse * boostScale);
                    _wandGlowRenderer.color = new Color(elemColor.r, elemColor.g, elemColor.b, 0.28f);
                }
                else
                {
                    // No spell ready: pale crystal, glow hidden.
                    _wandTipRenderer.color = new Color(0.88f, 0.92f, 0.98f, 1f);
                    _wandGlowRenderer.color = new Color(1f, 1f, 1f, 0f);
                }
            }
        }

        /// <summary>
        /// Converts the pointer's screen position (PointerPosition action, or UI Point while a menu is open)
        /// to a world position on the z = 0 plane. Without a camera it returns a point just right of the player.
        /// </summary>
        public Vector3 GetMouseWorldPosition()
        {
            Vector2 screenPos = _input != null ? _input.PointerScreenPosition : InputReader.Instance.PointerScreenPosition;

            Camera cam = ResolveMainCamera();
            if (cam == null) return transform.position + Vector3.right;

            // Depth = distance from the camera to the z = 0 gameplay plane.
            Vector3 world = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -cam.transform.position.z));
            world.z = 0f;
            return world;
        }
    }
}
