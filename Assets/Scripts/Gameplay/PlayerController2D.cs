using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class PlayerController2D : LivingEntity2D, IDamageable
    {
        [Header("Combat")]
        public float invincibilityDuration = 0.85f;

        [Header("Movement")]
        public float moveSpeed = 5.5f;
        public float swimSpeedMultiplier = 0.62f;
        public float mapBoundsHalfExtent = 22.5f;

        [Header("Dash (Left Shift)")]
        public float dashSpeed = 16.5f;
        public float dashDuration = 0.16f;
        public float dashCooldown = 0.75f;
        [Tooltip("Multiplier for Dash speed when dashing inside water (swim surge).")]
        public float swimDashSpeedMultiplier = 0.68f;

        private Rigidbody2D _rb;
        private SpriteRenderer _bodyRenderer;
        private Animator _bodyAnimator;
        private bool _usingAnimatedWizard;
        private Transform _visualRoot;
        private Transform _wandPivot;
        private Transform _wandTip;
        private SpriteRenderer _wandTipRenderer;
        private SpriteRenderer _wandGlowRenderer;

        private SpellDrawingController _spellController;
        private WorldMapService _worldMap;
        private Camera _mainCamera;
        private InputReader _input;

        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int IsSwimmingHash = Animator.StringToHash("IsSwimming");

        private bool _isInWater;
        private bool _isSwimming;
        private bool _startedDashOnLand;
        private float _activeDashSpeed;
        private float _shoreHopTimer;
        private float _waterEntryHopTimer;

        private Vector2 _moveInput;
        private Vector2 _dashDirection = Vector2.right;
        private float _dashTimeRemaining;
        private float _dashCooldownRemaining;
        private float _ghostSpawnTimer;
        private float _walkBobTimer;
        private float _footstepTimer;
        private float _invincibilityTimer;
        private Vector2 _damageKnockbackVel;
        private bool _dashRequested;

        public bool IsDashing => _dashTimeRemaining > 0f;
        public bool IsSwimming => _isSwimming;
        public bool IsInvincible => IsDead || IsDashing || _invincibilityTimer > 0f;

        /// <summary>True once health hit zero and a death screen took over; the player stops moving and taking hits.</summary>
        public bool IsDead { get; private set; }
        public float DashCooldownNormalized => dashCooldown > 0f ? Mathf.Clamp01(_dashCooldownRemaining / dashCooldown) : 0f;
        public Vector3 WandTipWorldPosition => _wandTip != null ? _wandTip.position : transform.position;

        private void Awake()
        {
            currentHealth = maxHealth;
            headPopupOffsetY = 0.75f;

            _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var col = GetComponent<CircleCollider2D>();
            col.radius = 0.35f;

            BuildCharacterAndWandVisuals();
        }

        private float _healthRegenTimer;
        private float _healthRegenRate;

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.DashPressed += OnDashPressed;
            _input.UseHealPotionPressed += OnUseHealPotionPressed;
            _input.UseManaPotionPressed += OnUseManaPotionPressed;
            BindSpellController(_spellController);
        }

        private void Start()
        {
            GameplayContext.EnsureForActiveScene();
        }

        private void OnDisable()
        {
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
            _healthRegenTimer = Mathf.Max(_healthRegenTimer, durationSeconds);
            _healthRegenRate = Mathf.Max(_healthRegenRate, regenPerSecond);
            NotifyHealthChanged();
        }

        private void OnUseHealPotionPressed()
        {
            if (IsDead || TimeScaleService.IsMenuPaused) return;
            PlayerInventory inv = GameplayContext.Current != null ? GameplayContext.Current.Inventory : null;
            if (inv == null || !inv.TryConsumeItem("heal_potion")) return;

            RestoreFullHealthAndBoostRegen(30f, 5f);
            SpawnHeadPopup("Full HP + Regen 30s!", new Color(0.45f, 1f, 0.55f), 15);
            AudioManager.Instance.PlaySfx("player_respawn", 0.7f, 0.1f);
            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.playerHeal != null)
            {
                SpellImpactVfx.Spawn(transform.position, lib.playerHeal, 15f, 1.8f);
            }
        }

        private void OnUseManaPotionPressed()
        {
            if (IsDead || TimeScaleService.IsMenuPaused || _spellController == null) return;
            PlayerInventory inv = GameplayContext.Current != null ? GameplayContext.Current.Inventory : null;
            if (inv == null || !inv.TryConsumeItem("mana_potion")) return;

            _spellController.RestoreFullManaAndDoubleRegen(30f);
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

        public void InjectDependencies(Camera mainCamera, WorldMapService worldMap, SpellDrawingController spellController)
        {
            _mainCamera = mainCamera;
            _worldMap = worldMap;
            BindSpellController(spellController);
        }

        private void BindSpellController(SpellDrawingController controller)
        {
            if (controller == null) return;
            if (_spellController == controller)
            {
                _spellController.SpellCastRequested -= OnSpellCastRequested;
                _spellController.FeedbackRequested -= OnSpellFeedbackRequested;
                _spellController.SpellCastRequested += OnSpellCastRequested;
                _spellController.FeedbackRequested += OnSpellFeedbackRequested;
                return;
            }

            UnbindSpellController();
            _spellController = controller;
            _spellController.SpellCastRequested += OnSpellCastRequested;
            _spellController.FeedbackRequested += OnSpellFeedbackRequested;
        }

        private void UnbindSpellController()
        {
            if (_spellController == null) return;
            _spellController.SpellCastRequested -= OnSpellCastRequested;
            _spellController.FeedbackRequested -= OnSpellFeedbackRequested;
        }

        private void OnSpellCastRequested(SpellCastPayload payload)
        {
            Vector3 spawnPos = WandTipWorldPosition;
            Vector3 mouseWorld = GetMouseWorldPosition();
            Vector2 dir = (Vector2)(mouseWorld - spawnPos);
            SpellProjectile2D.SpawnFromSpell(spawnPos, dir, payload.Spell, payload.BoostMultiplier);
        }

        private void OnSpellFeedbackRequested(string text, Color color, float duration)
        {
            SpawnHeadPopup(text, color, 15);
        }

        private void OnDashPressed()
        {
            _dashRequested = true;
        }

        public void BuildCharacterAndWandVisuals()
        {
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

            var visualGo = new GameObject("VisualRoot");
            visualGo.transform.SetParent(transform, false);
            _visualRoot = visualGo.transform;

            _bodyRenderer = visualGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sortingOrder = 5;

            var wizardController = Resources.Load<RuntimeAnimatorController>("Animations/Wizard");
            if (wizardController != null)
            {
                _bodyAnimator = visualGo.AddComponent<Animator>();
                _bodyAnimator.runtimeAnimatorController = wizardController;
                _usingAnimatedWizard = true;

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

            var wandPivotGo = new GameObject("WandPivot");
            wandPivotGo.transform.SetParent(transform, false);
            wandPivotGo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            _wandPivot = wandPivotGo.transform;

            var wandShaftGo = new GameObject("WandShaft");
            wandShaftGo.transform.SetParent(_wandPivot, false);
            wandShaftGo.transform.localPosition = new Vector3(0.32f, 0f, 0f);
            var shaftSr = wandShaftGo.AddComponent<SpriteRenderer>();
            shaftSr.sprite = ProceduralSpriteCache.GetWandShaftSprite();
            shaftSr.sortingOrder = 10;

            var wandTipGo = new GameObject("WandTip");
            wandTipGo.transform.SetParent(_wandPivot, false);
            wandTipGo.transform.localPosition = new Vector3(0.47f, 0f, 0f);
            _wandTip = wandTipGo.transform;

            _wandTipRenderer = wandTipGo.AddComponent<SpriteRenderer>();
            _wandTipRenderer.sprite = ProceduralSpriteCache.GetCrystalTipSprite();
            _wandTipRenderer.sortingOrder = 12;

            var glowGo = new GameObject("WandElementalGlow");
            glowGo.transform.SetParent(_wandTip, false);
            glowGo.transform.localPosition = Vector3.zero;
            _wandGlowRenderer = glowGo.AddComponent<SpriteRenderer>();
            _wandGlowRenderer.sprite = ProceduralSpriteCache.GetSoftGlowSprite();
            _wandGlowRenderer.sortingOrder = 11;
        }

        private void Update()
        {
            if (IsDead)
            {
                _moveInput = Vector2.zero;
                _dashRequested = false;
                return;
            }

            Vector2 move = _input != null ? _input.Move : Vector2.zero;
            bool dashPressed = _dashRequested;
            _dashRequested = false;
            _moveInput = move.sqrMagnitude > 1f ? move.normalized : move;

            float dt = Time.deltaTime;

            if (_dashCooldownRemaining > 0f) _dashCooldownRemaining -= dt;
            if (_invincibilityTimer > 0f) _invincibilityTimer -= dt;

            if (_healthRegenTimer > 0f)
            {
                _healthRegenTimer = Mathf.Max(0f, _healthRegenTimer - dt);
                if (currentHealth < maxHealth && _healthRegenRate > 0f)
                {
                    int before = Mathf.CeilToInt(currentHealth);
                    currentHealth = Mathf.Min(maxHealth, currentHealth + _healthRegenRate * dt);
                    if (Mathf.CeilToInt(currentHealth) != before || Mathf.Approximately(currentHealth, maxHealth))
                    {
                        NotifyHealthChanged();
                    }
                }
            }

            if (_damageKnockbackVel.sqrMagnitude > 0.01f)
            {
                _damageKnockbackVel = Vector2.Lerp(_damageKnockbackVel, Vector2.zero, dt * 10f);
            }
            else
            {
                _damageKnockbackVel = Vector2.zero;
            }

            bool wasInWater = _isInWater;
            bool wasSwimming = _isSwimming;
            _isInWater = _worldMap != null && _worldMap.IsPositionInWater(transform.position);

            if (!wasInWater && _isInWater && _dashTimeRemaining <= 0f)
            {
                _waterEntryHopTimer = 0.20f;
            }
            if (_waterEntryHopTimer > 0f)
            {
                _waterEntryHopTimer = Mathf.Max(0f, _waterEntryHopTimer - dt);
                if (!_isInWater) _waterEntryHopTimer = 0f;
            }

            bool leapingOverWater = (_dashTimeRemaining > 0f && _startedDashOnLand) || _waterEntryHopTimer > 0f;
            _isSwimming = _isInWater && !leapingOverWater;

            if (wasSwimming && !_isInWater)
            {
                _shoreHopTimer = 0.18f;
            }
            if (_shoreHopTimer > 0f)
            {
                _shoreHopTimer = Mathf.Max(0f, _shoreHopTimer - dt);
            }

            if (dashPressed && _dashTimeRemaining <= 0f && _dashCooldownRemaining <= 0f)
            {
                StartDash();
            }

            if (_dashTimeRemaining > 0f)
            {
                _dashTimeRemaining -= dt;
                _ghostSpawnTimer -= dt;
                if (_ghostSpawnTimer <= 0f)
                {
                    _ghostSpawnTimer = 0.035f;
                    SpawnDashGhost();
                }

                if (!_startedDashOnLand && !_isInWater)
                {
                    _startedDashOnLand = true;
                    _shoreHopTimer = 0.18f;
                }
            }
            else if (_moveInput.sqrMagnitude > 0.04f)
            {
                _footstepTimer -= dt;
                if (_footstepTimer <= 0f)
                {
                    _footstepTimer = 0.28f;
                    AudioManager.Instance.PlaySfx("player_step", 0.38f, 0.12f);
                }
            }
            else
            {
                _footstepTimer = 0.05f;
            }

            UpdateVisualsAndWandAim(dt);
        }

        private void FixedUpdate()
        {
            if (IsDead) return;

            float currentMoveSpeed = _isSwimming ? moveSpeed * swimSpeedMultiplier : moveSpeed;
            Vector2 velocity = _dashTimeRemaining > 0f
                ? _dashDirection * _activeDashSpeed
                : _moveInput * currentMoveSpeed + _damageKnockbackVel;

            Vector2 nextPos = _rb.position + velocity * Time.fixedDeltaTime;
            nextPos.x = Mathf.Clamp(nextPos.x, -mapBoundsHalfExtent, mapBoundsHalfExtent);
            nextPos.y = Mathf.Clamp(nextPos.y, -mapBoundsHalfExtent, mapBoundsHalfExtent);

            _rb.MovePosition(nextPos);
        }

        public bool TakeImpactDamage(float damage, Vector2 hitDirection, float knockbackSpeed)
        {
            return TakeDamage(damage, hitDirection);
        }

        public bool TakeDamage(float damage, Vector2 hitDirection)
        {
            if (IsInvincible || damage <= 0f) return false;

            currentHealth = Mathf.Max(0f, currentHealth - damage);
            _invincibilityTimer = invincibilityDuration;

            SpawnDamagePopup(damage, new Color(1f, 0.32f, 0.35f));

            Vector2 kbDir = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : Vector2.down;
            _damageKnockbackVel = kbDir * 7.5f;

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

        private void LateUpdate()
        {
            Camera cam = ResolveMainCamera();
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                Vector3 targetCamPos = new Vector3(transform.position.x, transform.position.y, camPos.z);
                cam.transform.position = Vector3.Lerp(camPos, targetCamPos, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            }
        }

        private Camera ResolveMainCamera()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }
            return _mainCamera;
        }

        private void StartDash()
        {
            if (_moveInput.sqrMagnitude > 0.01f)
            {
                _dashDirection = _moveInput.normalized;
            }
            else
            {
                Vector3 mouseWorld = GetMouseWorldPosition();
                Vector2 toMouse = (Vector2)(mouseWorld - transform.position);
                _dashDirection = toMouse.sqrMagnitude > 0.001f ? toMouse.normalized : Vector2.right;
            }

            _startedDashOnLand = !_isSwimming;
            if (_isSwimming)
            {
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

            _ghostSpawnTimer = 0f;
            SpawnDashGhost();
            AudioManager.Instance.PlaySfx("player_dash", 0.78f, 0.08f);
        }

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
                _bodyRenderer.sortingOrder - 1,
                tint);
        }

        private void UpdateVisualsAndWandAim(float dt)
        {
            int baseSort = Mathf.RoundToInt(-transform.position.y * 10f);
            if (_bodyRenderer != null)
            {
                _bodyRenderer.sortingOrder = baseSort;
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

            Vector3 mouseWorld = GetMouseWorldPosition();
            Vector2 aimDir = (Vector2)(mouseWorld - transform.position);
            if (aimDir.sqrMagnitude > 0.0001f && _wandPivot != null)
            {
                float angle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
                _wandPivot.rotation = Quaternion.Euler(0f, 0f, angle);

                if (!_usingAnimatedWizard && _bodyRenderer != null && Mathf.Abs(aimDir.x) > 0.05f)
                {
                    _bodyRenderer.flipX = aimDir.x < 0f;
                }
            }

            if (_visualRoot != null)
            {
                if (_dashTimeRemaining > 0f && _startedDashOnLand && _isInWater)
                {
                    float t = 1f - Mathf.Clamp01(_dashTimeRemaining / Mathf.Max(0.01f, dashDuration));
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.28f, 0f);
                }
                else if (_waterEntryHopTimer > 0f)
                {
                    float t = 1f - Mathf.Clamp01(_waterEntryHopTimer / 0.20f);
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.26f, 0f);
                }
                else if (_shoreHopTimer > 0f)
                {
                    float t = 1f - Mathf.Clamp01(_shoreHopTimer / 0.18f);
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.22f, 0f);
                }
                else if (_usingAnimatedWizard)
                {
                    _visualRoot.localPosition = Vector3.Lerp(_visualRoot.localPosition, Vector3.zero, dt * 16f);
                }
            }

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

            bool isCharged = _spellController != null && _spellController.CanShootActiveSpell;

            if (_wandTipRenderer != null && _wandGlowRenderer != null)
            {
                if (isCharged)
                {
                    Color raw = _spellController.activeSpell.spellColor;
                    float lum = 0.299f * raw.r + 0.587f * raw.g + 0.114f * raw.b;
                    Color elemColor = lum < 0.25f
                        ? Color.Lerp(raw, new Color(0.68f, 0.38f, 1f, 1f), 0.75f)
                        : raw;

                    _wandTipRenderer.color = elemColor;

                    float pulse = 0.8f + Mathf.Sin(Time.unscaledTime * 7f) * 0.12f;
                    float boostScale = Mathf.Clamp(_spellController.activeBoostMultiplier, 1f, 1.35f);
                    _wandGlowRenderer.transform.localScale = Vector3.one * (pulse * boostScale);
                    _wandGlowRenderer.color = new Color(elemColor.r, elemColor.g, elemColor.b, 0.28f);
                }
                else
                {
                    _wandTipRenderer.color = new Color(0.88f, 0.92f, 0.98f, 1f);
                    _wandGlowRenderer.color = new Color(1f, 1f, 1f, 0f);
                }
            }
        }

        public Vector3 GetMouseWorldPosition()
        {
            Vector2 screenPos = _input != null ? _input.PointerScreenPosition : InputReader.Instance.PointerScreenPosition;

            Camera cam = ResolveMainCamera();
            if (cam == null) return transform.position + Vector3.right;

            Vector3 world = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -cam.transform.position.z));
            world.z = 0f;
            return world;
        }
    }
}
