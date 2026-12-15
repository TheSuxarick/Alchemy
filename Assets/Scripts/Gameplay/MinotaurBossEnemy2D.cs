using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public class MinotaurBossEnemy2D : Enemy2D
    {
        private enum BossState
        {
            Idle,
            Chase,
            CleaveWindup,
            CleaveSwing,
            SlamWindup,
            SlamSwing,
            ChargeWindup,
            Charging,
            HealChannel,
            SummonRoar
        }

        [Header("Minotaur Boss Tuning")]
        public bool isSummonedEcho;
        public float aggroRange = 15f;
        public float moveSpeed = 2.25f;
        public float cleaveRadius = 2.85f;
        public float cleaveDamage = 20f;
        public float slamRadius = 3.4f;
        public float slamDamage = 24f;
        public float chargeSpeed = 12.5f;
        public float chargeDamage = 22f;
        public float shockwaveDamage = 13f;

        private static RuntimeAnimatorController _cachedBossController;

        private float _baseCleaveDamage;
        private float _baseSlamDamage;
        private float _baseChargeDamage;
        private float _baseShockwaveDamage;

        private SpriteRenderer _slamTelegraphSr;
        private SpriteRenderer _chargeLaneSr;

        private BossState _state = BossState.Idle;
        private float _stateTimer;
        private float _attackCooldown = 1.4f;
        private int _attackCycle;
        private Vector2 _lockedDir = Vector2.left;
        private Vector2 _moveVel;
        private bool _swingHitApplied;

        private bool _isPhase2;
        private bool _hasEngaged;
        private float _armorBrokenTimer;
        private float _contactCooldown;

        private WaveManager2D _waveManager;
        private int _healsRemaining = 2;
        private float _healCooldown;
        private float _summonCooldown;
        private float _healVfxPulseTimer;
        private MinotaurBossEnemy2D _activeEcho;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int MoveSpeedMultHash = Animator.StringToHash("MoveSpeedMult");

        protected override float BurnDamagePerTick => 11f;
        protected override float BurnTickInterval => 0.60f;
        protected override float KnockbackDamping => 8.0f;
        protected override bool CanBeStunned => false;

        // Clears the cached animator when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            _cachedBossController = null;
        }

        // Sets boss health, size, loot, animator and warning visuals.
        protected override void Awake()
        {
            maxHealth = 720f;
            currentHealth = maxHealth;
            mass = 9.0f;
            headPopupOffsetY = 1.75f;
            coinDropChance = 1f;
            coinDropMin = 8;
            coinDropMax = 12;
            manaOnKill = 10f;
            manaOrbDropChance = 1f;
            manaOrbMin = 4;
            manaOrbMax = 5;

            _baseCleaveDamage = cleaveDamage;
            _baseSlamDamage = slamDamage;
            _baseChargeDamage = chargeDamage;
            _baseShockwaveDamage = shockwaveDamage;

            transform.localScale = new Vector3(1.35f, 1.35f, 1f);

            base.Awake();

            Rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            if (Collider != null) Collider.radius = 0.68f;
            if (Sr != null) Sr.sortingOrder = 12;

            if (_cachedBossController == null)
            {
                _cachedBossController = Resources.Load<RuntimeAnimatorController>("Animations/MinotaurBoss");
            }
            if (_cachedBossController != null && Anim != null)
            {
                Anim.runtimeAnimatorController = _cachedBossController;
            }

            EnsureTelegraphVisuals();
        }

        // Resets the fight state when taken from the pool.
        public override void OnSpawnedFromPool()
        {
            base.OnSpawnedFromPool();
            ResetBossCombatState();
        }

        // Hides the boss HUD and warnings when going back to the pool.
        public override void OnReturnedToPool()
        {
            if (!isSummonedEcho)
            {
                GameplayEvents.ClearBossHud();
            }
            HideTelegraphs();
            _activeEcho = null;
            _waveManager = null;
            base.OnReturnedToPool();
        }

        // Puts every fight value back to the start (phase 1, full heals, base damage).
        private void ResetBossCombatState()
        {
            _state = BossState.Idle;
            _stateTimer = 0f;
            _attackCooldown = 1.4f;
            _attackCycle = 0;
            _lockedDir = Vector2.left;
            _moveVel = Vector2.zero;
            _swingHitApplied = false;
            _isPhase2 = false;
            _hasEngaged = false;
            _armorBrokenTimer = 0f;
            _contactCooldown = 0f;
            _healsRemaining = 2;
            _healCooldown = 0f;
            _summonCooldown = 0f;
            _healVfxPulseTimer = 0f;
            _activeEcho = null;

            cleaveDamage = _baseCleaveDamage;
            slamDamage = _baseSlamDamage;
            chargeDamage = _baseChargeDamage;
            shockwaveDamage = _baseShockwaveDamage;

            HideTelegraphs();
        }

        // Sets health and damage for this wave. An "echo" is a smaller, weaker copy.
        public void ConfigureForWave(int waveNumber, WaveManager2D manager, bool asEcho = false)
        {
            ResetBossCombatState();
            _waveManager = manager;
            isSummonedEcho = asEcho;

            float dmgScale = 1f + Mathf.Max(0, waveNumber - 1) * 0.12f;
            if (asEcho)
            {
                maxHealth = Mathf.Round((600f + Mathf.Max(0, waveNumber - 1) * 180f) * 0.35f);
                currentHealth = maxHealth;
                transform.localScale = new Vector3(1.12f, 1.12f, 1f);
                cleaveDamage = _baseCleaveDamage * 0.72f * dmgScale;
                slamDamage = _baseSlamDamage * 0.72f * dmgScale;
                chargeDamage = _baseChargeDamage * 0.72f * dmgScale;
                shockwaveDamage = _baseShockwaveDamage * 0.72f * dmgScale;
                _hasEngaged = true;
                _healsRemaining = 0;
            }
            else
            {
                maxHealth = 600f + Mathf.Max(0, waveNumber - 1) * 180f;
                currentHealth = maxHealth;
                transform.localScale = new Vector3(1.35f, 1.35f, 1f);
                cleaveDamage = _baseCleaveDamage * dmgScale;
                slamDamage = _baseSlamDamage * dmgScale;
                chargeDamage = _baseChargeDamage * dmgScale;
                shockwaveDamage = _baseShockwaveDamage * dmgScale;
            }

            NotifyHealthChanged();
            PublishHudState();
        }

        // Counts down timers, runs the boss AI and updates animation.
        protected override void OnEnemyUpdate(float dt)
        {
            if (_armorBrokenTimer > 0f)
            {
                _armorBrokenTimer = Mathf.Max(0f, _armorBrokenTimer - dt);
                if (_armorBrokenTimer <= 0f) PublishHudState();
            }
            if (_contactCooldown > 0f) _contactCooldown -= dt;
            if (_healCooldown > 0f) _healCooldown -= dt;
            if (_summonCooldown > 0f) _summonCooldown -= dt;

            UpdateBossStateMachine(dt);

            if (Anim != null && Anim.runtimeAnimatorController != null)
            {
                bool moving = (_state == BossState.Chase || _state == BossState.Charging) && _moveVel.sqrMagnitude > 0.05f;
                Anim.SetBool(IsMovingHash, moving);
                Anim.SetFloat(MoveSpeedMultHash, _state == BossState.Charging ? 2.3f : (_isPhase2 ? 1.25f : 1f));
            }
        }

        // Burn damage ignores the boss armor.
        protected override void ApplyBurnTickDamage(float burnDamage)
        {
            TakeBossDamage(burnDamage, Vector2.zero, 0f, bypassArmor: true, new Color(1f, 0.45f, 0.15f), playHitAudio: false);
        }

        // Picks the sprite color for hit, cracked armor, phase 2, wet or echo.
        protected override Color EvaluateSpriteColor()
        {
            if (HitFlashTimer > 0f) return new Color(1f, 0.45f, 0.45f, 1f);
            if (_armorBrokenTimer > 0f) return new Color(1f, 0.88f, 0.55f, 1f);
            if (_isPhase2) return new Color(1f, 0.72f, 0.72f, 1f);
            if (Status.IsWet) return new Color(0.65f, 0.82f, 1f, 1f);
            if (isSummonedEcho) return new Color(0.75f, 0.55f, 0.95f, 0.92f);
            return Color.white;
        }

        // Boss AI: wakes up when the player is close, chases, then does each attack step by step.
        private void UpdateBossStateMachine(float dt)
        {
            _moveVel = Vector2.zero;
            if (PlayerTransform == null) return;

            Vector2 toPlayer = (Vector2)(PlayerTransform.position - transform.position);
            float dist = toPlayer.magnitude;

            if (!_hasEngaged)
            {
                if (dist <= aggroRange)
                {
                    _hasEngaged = true;
                    SpawnHeadPopup("MINOTAUR AWAKENS!", new Color(1f, 0.4f, 0.25f), 17);
                    PublishHudState();
                }
                else
                {
                    return;
                }
            }

            bool canFlip = _state == BossState.Idle || _state == BossState.Chase ||
                           _state == BossState.CleaveWindup || _state == BossState.SlamWindup;
            if (canFlip && Mathf.Abs(toPlayer.x) > 0.05f && Sr != null)
            {
                Sr.flipX = toPlayer.x > 0f;
            }

            switch (_state)
            {
                case BossState.Idle:
                case BossState.Chase:
                {
                    float speedMult = (_isPhase2 ? 1.32f : 1f) * Status.GetMovementSpeedMultiplier(0.32f);
                    if (dist > 1.75f)
                    {
                        _moveVel = (toPlayer / Mathf.Max(0.001f, dist)) * (moveSpeed * speedMult);
                    }

                    _attackCooldown -= dt;
                    if (_attackCooldown <= 0f)
                    {
                        PickNextAttack(dist, toPlayer);
                    }
                    break;
                }

                case BossState.CleaveWindup:
                {
                    _stateTimer -= dt;
                    if (_slamTelegraphSr != null)
                    {
                        _slamTelegraphSr.enabled = true;
                        _slamTelegraphSr.transform.localScale = Vector3.one * (cleaveRadius * 0.95f);
                    }
                    if (_stateTimer <= 0f)
                    {
                        HideTelegraphs();
                        _state = BossState.CleaveSwing;
                        _stateTimer = 0.95f;
                        _swingHitApplied = false;
                        if (Anim != null) Anim.SetTrigger(AttackHash);
                    }
                    break;
                }

                case BossState.CleaveSwing:
                {
                    _stateTimer -= dt;
                    if (!_swingHitApplied && _stateTimer <= 0.62f)
                    {
                        _swingHitApplied = true;
                        ExecuteAxeCleave();
                    }
                    if (_stateTimer <= 0f)
                    {
                        EnterChaseCooldown();
                    }
                    break;
                }

                case BossState.SlamWindup:
                {
                    _stateTimer -= dt;
                    if (_slamTelegraphSr != null)
                    {
                        _slamTelegraphSr.enabled = true;
                        float total = _isPhase2 ? 0.62f : 0.8f;
                        float t = 1f - Mathf.Clamp01(_stateTimer / total);
                        float scale = Mathf.Lerp(0.4f, slamRadius * 1.15f, t);
                        _slamTelegraphSr.transform.localScale = new Vector3(scale, scale, 1f);
                    }
                    if (_stateTimer <= 0f)
                    {
                        HideTelegraphs();
                        _state = BossState.SlamSwing;
                        _stateTimer = 0.95f;
                        _swingHitApplied = false;
                        if (Anim != null) Anim.SetTrigger(AttackHash);
                    }
                    break;
                }

                case BossState.SlamSwing:
                {
                    _stateTimer -= dt;
                    if (!_swingHitApplied && _stateTimer <= 0.58f)
                    {
                        _swingHitApplied = true;
                        ExecuteEarthshakerSlam();
                    }
                    if (_stateTimer <= 0f)
                    {
                        EnterChaseCooldown();
                    }
                    break;
                }

                case BossState.ChargeWindup:
                {
                    _stateTimer -= dt;
                    if (_chargeLaneSr != null)
                    {
                        _chargeLaneSr.enabled = true;
                        float angle = Mathf.Atan2(_lockedDir.y, _lockedDir.x) * Mathf.Rad2Deg;
                        _chargeLaneSr.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                    }
                    if (_stateTimer <= 0f)
                    {
                        HideTelegraphs();
                        _state = BossState.Charging;
                        _stateTimer = 0.62f;
                        AudioManager.Instance.PlaySfx("player_dash", 0.9f, -0.18f);
                    }
                    break;
                }

                case BossState.Charging:
                {
                    _stateTimer -= dt;
                    _moveVel = _lockedDir * (chargeSpeed * (_isPhase2 ? 1.18f : 1f));
                    if (_stateTimer <= 0f)
                    {
                        if (_isPhase2)
                        {
                            _lockedDir = PlayerTransform != null
                                ? ((Vector2)(PlayerTransform.position - transform.position)).normalized
                                : _lockedDir;
                            _state = BossState.CleaveSwing;
                            _stateTimer = 0.9f;
                            _swingHitApplied = false;
                            if (Anim != null) Anim.SetTrigger(AttackHash);
                        }
                        else
                        {
                            EnterChaseCooldown();
                        }
                    }
                    break;
                }

                case BossState.HealChannel:
                {
                    _stateTimer -= dt;
                    _healVfxPulseTimer -= dt;
                    if (_healVfxPulseTimer <= 0f)
                    {
                        _healVfxPulseTimer = 0.55f;
                        var lib = PvfxVfxLibrary.Instance;
                        if (lib != null && lib.bossHealAura != null)
                        {
                            SpellImpactVfx.Spawn(transform.position, lib.bossHealAura, 14f, 1.9f);
                        }
                    }
                    if (_stateTimer <= 0f)
                    {
                        float healAmt = maxHealth * 0.15f;
                        Heal(healAmt);
                        _healsRemaining--;
                        _healCooldown = 16f;
                        SpawnHeadPopup($"+{Mathf.RoundToInt(healAmt)} HP!", new Color(0.4f, 1f, 0.5f), 17);
                        AudioManager.Instance.PlaySfx("player_respawn", 0.85f, 0.05f);
                        PublishHudState();
                        EnterChaseCooldown();
                    }
                    break;
                }

                case BossState.SummonRoar:
                {
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f)
                    {
                        SpawnSummonedEcho();
                        _summonCooldown = 22f;
                        EnterChaseCooldown();
                    }
                    break;
                }
            }
        }

        // Chooses the next move: heal or summon (phase 2), else cleave, charge or slam.
        private void PickNextAttack(float dist, Vector2 toPlayer)
        {
            _lockedDir = toPlayer.sqrMagnitude > 0.001f ? toPlayer.normalized : Vector2.left;

            if (!isSummonedEcho && _isPhase2)
            {
                if (_healsRemaining > 0 && _healCooldown <= 0f && HealthNormalized < 0.68f)
                {
                    _state = BossState.HealChannel;
                    _stateTimer = 1.8f;
                    _healVfxPulseTimer = 0f;
                    SpawnHeadPopup("HEALING RITUAL! (ZAP TO STOP)", new Color(0.45f, 1f, 0.55f), 15);
                    return;
                }

                if ((_activeEcho == null || !_activeEcho.IsAlive || !_activeEcho.gameObject.activeInHierarchy) && _summonCooldown <= 0f)
                {
                    _state = BossState.SummonRoar;
                    _stateTimer = 0.65f;
                    SpawnHeadPopup("SUMMONING ECHO!", new Color(0.85f, 0.4f, 1f), 16);
                    return;
                }
            }

            _attackCycle = (_attackCycle + 1) % 3;

            if (_attackCycle == 0 && dist <= cleaveRadius + 1.5f)
            {
                _state = BossState.CleaveWindup;
                _stateTimer = _isPhase2 ? 0.38f : 0.5f;
                SpawnHeadPopup("AXE CLEAVE!", new Color(1f, 0.45f, 0.25f), 15);
            }
            else if (_attackCycle == 1 || dist > 5.0f)
            {
                _state = BossState.ChargeWindup;
                _stateTimer = _isPhase2 ? 0.55f : 0.72f;
                SpawnHeadPopup("BULL CHARGE!", new Color(1f, 0.3f, 0.2f), 15);
            }
            else
            {
                _state = BossState.SlamWindup;
                _stateTimer = _isPhase2 ? 0.62f : 0.8f;
                SpawnHeadPopup("EARTHSHAKER!", new Color(1f, 0.65f, 0.2f), 15);
            }
        }

        // Goes back to chasing and waits before the next attack.
        private void EnterChaseCooldown()
        {
            _state = BossState.Chase;
            _attackCooldown = _isPhase2 ? 1.1f : 1.75f;
        }

        // Hits the player if close and shoots a fan of shockwaves forward.
        private void ExecuteAxeCleave()
        {
            AudioManager.Instance.PlaySfx("spell_air_cast", 0.9f, -0.22f);

            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.axeCleave != null)
            {
                SpellImpactVfx.Spawn(transform.position + (Vector3)(_lockedDir * 1.15f), lib.axeCleave, 18f, 2.2f);
            }

            if (PlayerCtrl != null)
            {
                Vector2 diff = (Vector2)(PlayerCtrl.transform.position - transform.position);
                if (diff.magnitude <= cleaveRadius)
                {
                    Vector2 kb = diff.sqrMagnitude > 0.001f ? diff.normalized : _lockedDir;
                    PlayerCtrl.TakeDamage(cleaveDamage, kb);
                }
            }

            int count = _isPhase2 ? 5 : 3;
            float spread = _isPhase2 ? 64f : 42f;
            float baseAng = Mathf.Atan2(_lockedDir.y, _lockedDir.x) * Mathf.Rad2Deg;
            Color waveColor = _isPhase2 ? new Color(1f, 0.25f, 0.18f) : new Color(1f, 0.55f, 0.22f);

            for (int i = 0; i < count; i++)
            {
                float t = count > 1 ? i / (float)(count - 1) - 0.5f : 0f;
                float rad = (baseAng + t * spread) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                SpellProjectile2D.SpawnEnemySpore(
                    transform.position + (Vector3)(dir * 1.1f),
                    dir,
                    waveColor,
                    _isPhase2 ? 8.5f : 7.0f,
                    shockwaveDamage,
                    0.82f);
            }
        }

        // Hits the player if close and shoots shockwaves in a circle.
        private void ExecuteEarthshakerSlam()
        {
            AudioManager.Instance.PlaySfx("env_rock_crack", 1.0f, -0.15f);

            var lib = PvfxVfxLibrary.Instance;
            if (lib != null)
            {
                if (lib.groundSlam != null) SpellImpactVfx.Spawn(transform.position, lib.groundSlam, 16f, 2.4f);
                if (lib.shockwaveRing != null) SpellImpactVfx.Spawn(transform.position, lib.shockwaveRing, 18f, 2.6f);
            }

            if (PlayerCtrl != null)
            {
                Vector2 diff = (Vector2)(PlayerCtrl.transform.position - transform.position);
                if (diff.magnitude <= slamRadius)
                {
                    Vector2 kb = diff.sqrMagnitude > 0.001f ? diff.normalized : Vector2.down;
                    PlayerCtrl.TakeDamage(slamDamage, kb);
                }
            }

            int radialCount = _isPhase2 ? 8 : 4;
            Color waveColor = new Color(1f, 0.42f, 0.18f);
            for (int i = 0; i < radialCount; i++)
            {
                float rad = i * (360f / radialCount) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                SpellProjectile2D.SpawnEnemySpore(
                    transform.position + (Vector3)(dir * 0.9f),
                    dir,
                    waveColor,
                    6.2f,
                    shockwaveDamage,
                    0.75f);
            }
        }

        // Moves the boss and hurts the player on touch (more while charging).
        private void FixedUpdate()
        {
            if (IsDeadOrDespawned) return;

            Rb.MovePosition(ClampToMap(Rb.position + (_moveVel + KnockbackVel) * Time.fixedDeltaTime));

            if (PlayerCtrl != null && _contactCooldown <= 0f)
            {
                float dist = Vector2.Distance(Rb.position, PlayerCtrl.transform.position);
                float hitRadius = _state == BossState.Charging ? 1.35f : 0.95f;
                if (dist <= hitRadius)
                {
                    Vector2 kb = ((Vector2)PlayerCtrl.transform.position - Rb.position).normalized;
                    float dmg = _state == BossState.Charging ? chargeDamage : 14f;
                    if (PlayerCtrl.TakeDamage(dmg, kb))
                    {
                        _contactCooldown = 0.65f;
                    }
                }
            }
        }

        // Takes physical damage (armor still blocks part of it).
        public override bool TakeImpactDamage(float damage, Vector2 hitDirection, float knockbackSpeed)
        {
            if (IsDeadOrDespawned || damage <= 0f) return false;
            _hasEngaged = true;
            TakeBossDamage(
                damage,
                hitDirection,
                knockbackSpeed / Mathf.Max(1f, mass),
                bypassArmor: false,
                new Color(1f, 0.88f, 0.32f),
                playHitAudio: true);
            return true;
        }

        // Takes spell damage. Lightning stops healing; earth or wet+lightning cracks armor.
        public override void ApplySpellHit(SpellData spell, Vector2 hitDirection, float boostMultiplier)
        {
            if (IsDeadOrDespawned) return;
            if (spell == null)
            {
                TakeImpactDamage(25f * boostMultiplier, hitDirection, 2.0f);
                return;
            }

            _hasEngaged = true;

            SpellAttributeFlags attrs = spell.GetEffectiveAttributes();
            float boost = Mathf.Clamp(boostMultiplier, 0.8f, 2.0f);
            float dmg = spell.baseDamage * boost;

            Status.ApplySpellAttributes(attrs, spell, boost, canBeStunned: false, out bool newlyIgnited);
            if (newlyIgnited)
            {
                SpawnHeadPopup("IGNITED!", new Color(1f, 0.5f, 0.15f), 14);
            }

            bool isEarth = (attrs & SpellAttributeFlags.EarthHeavy) != 0;
            bool isLightning = (attrs & SpellAttributeFlags.LightningShock) != 0;

            if (isLightning && _state == BossState.HealChannel)
            {
                _healCooldown = 16f;
                EnterChaseCooldown();
                SpawnHeadPopup("HEAL INTERRUPTED!", new Color(0.35f, 0.92f, 1f), 17);
                AudioManager.Instance.PlaySfx("spell_lightning_impact", 0.9f, 0.05f);
                var libInt = PvfxVfxLibrary.Instance;
                if (libInt != null && libInt.stunInterrupt != null)
                {
                    SpellImpactVfx.Spawn(transform.position + Vector3.up * 0.9f, libInt.stunInterrupt, 14f, 1.5f);
                }
            }

            bool cracksArmor = isEarth || (isLightning && Status.IsWet);
            if (cracksArmor)
            {
                dmg *= 1.6f;
                _armorBrokenTimer = 5.0f;
                SpawnHeadPopup("ARMOR CRACK!", new Color(1f, 0.85f, 0.25f), 16);
                AudioManager.Instance.PlaySfx("env_rock_crack", 0.85f, 0.05f);
                var libCrack = PvfxVfxLibrary.Instance;
                if (libCrack != null && libCrack.armorCrack != null)
                {
                    SpellImpactVfx.Spawn(transform.position, libCrack.armorCrack, 18f, 1.8f);
                }
            }

            TakeBossDamage(
                dmg,
                hitDirection,
                (spell.knockbackForce * boost) / Mathf.Max(1f, mass),
                bypassArmor: cracksArmor,
                spell.spellColor,
                playHitAudio: true);

            spell.OnCustomHit(gameObject, hitDirection, boost);
        }

        // Boss damage code: armor cuts damage by 40%, enters phase 2 at half health, dies at 0.
        private void TakeBossDamage(
            float amount,
            Vector2 hitDirection,
            float knockbackSpeed,
            bool bypassArmor,
            Color popupColor,
            bool playHitAudio)
        {
            if (IsDeadOrDespawned || amount <= 0f) return;

            bool armored = !bypassArmor && _armorBrokenTimer <= 0f;
            float finalDmg = armored ? amount * 0.6f : amount;

            currentHealth = Mathf.Max(0f, currentHealth - finalDmg);
            NotifyHealthChanged();

            if (playHitAudio)
            {
                HitFlashTimer = HitFlashDuration;
            }

            if (knockbackSpeed > 0.01f && hitDirection.sqrMagnitude > 0.001f)
            {
                KnockbackVel = hitDirection.normalized * knockbackSpeed;
            }

            SpawnDamagePopup(finalDmg, popupColor, !armored);

            if (!_isPhase2 && currentHealth > 0f && HealthNormalized <= 0.5f)
            {
                EnterPhase2();
            }

            if (currentHealth <= 0f)
            {
                SpawnHeadPopup("MINOTAUR DEFEATED!", new Color(1f, 0.85f, 0.2f), 18);
                HandleDeath(hitDirection, shatterOnDeath: true, isElectric: false);
            }
            else
            {
                PublishHudState();
                if (playHitAudio)
                {
                    AudioManager.Instance.PlaySfx(armored ? "env_rock_crack" : "slime_hit", 0.65f, 0.06f);
                }
            }
        }

        // Hides warnings and the boss HUD on death.
        protected override void OnBeforeDespawnOnDeath()
        {
            HideTelegraphs();
            if (!isSummonedEcho)
            {
                GameplayEvents.ClearBossHud();
            }
        }

        // Sends health and armor state to the boss health bar.
        private void PublishHudState()
        {
            if (isSummonedEcho) return;
            if (!_hasEngaged || currentHealth <= 0f)
            {
                GameplayEvents.ClearBossHud();
                return;
            }

            BossArmorState armorState = _armorBrokenTimer > 0f
                ? BossArmorState.ArmorCracked
                : (_isPhase2 ? BossArmorState.Phase2Berserk : BossArmorState.Armored);

            GameplayEvents.PublishBossHud(new BossHudSnapshot(true, currentHealth, maxHealth, armorState));
        }

        // Starts the angry second phase and summons slimes.
        private void EnterPhase2()
        {
            _isPhase2 = true;
            SpawnHeadPopup("PHASE 2: BERSERK!", new Color(1f, 0.22f, 0.18f), 18);
            AudioManager.Instance.PlaySfx("player_respawn", 0.9f, -0.25f);
            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.bossEnrage != null)
            {
                SpellImpactVfx.Spawn(transform.position, lib.bossEnrage, 15f, 2.2f);
            }
            if (!isSummonedEcho)
            {
                SummonMinionSlimes(2);
            }
            PublishHudState();
        }

        // Spawns a weaker boss copy next to the boss.
        private void SpawnSummonedEcho()
        {
            Vector3 spawnPos = transform.position + new Vector3(Random.value > 0.5f ? 2.6f : -2.6f, -1.2f, 0f);
            if (GameplayContext.Current != null && GameplayContext.Current.WorldMap != null)
            {
                spawnPos = GameplayContext.Current.WorldMap.ClampToWalkableNear(spawnPos, 3.5f);
            }

            var lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.bossPortal != null)
            {
                SpellImpactVfx.Spawn(spawnPos, lib.bossPortal, 16f, 2.0f);
            }
            AudioManager.Instance.PlaySfx("spell_darkness_cast", 0.9f, -0.1f);

            int wave = _waveManager != null ? _waveManager.CurrentWave : 1;
            MinotaurBossEnemy2D echo = EnemySpawner.SpawnMinotaur(spawnPos, wave, _waveManager, asEcho: true);
            if (echo != null)
            {
                _activeEcho = echo;
                _waveManager?.RegisterSpawnedEnemy(echo);
            }
        }

        // Spawns a few slimes next to the boss.
        private void SummonMinionSlimes(int count)
        {
            int wave = _waveManager != null ? _waveManager.CurrentWave : 1;
            for (int i = 0; i < count; i++)
            {
                Vector3 candidate = transform.position + new Vector3(i == 0 ? -2.4f : 2.4f, -1.4f, 0f);
                if (GameplayContext.Current != null && GameplayContext.Current.WorldMap != null)
                {
                    candidate = GameplayContext.Current.WorldMap.ClampToWalkableNear(candidate, 3.5f);
                }

                SlimeEnemy2D slime = EnemySpawner.SpawnSlime(candidate, variantIndex: 2, waveNumber: wave);
                if (slime != null)
                {
                    _waveManager?.RegisterSpawnedEnemy(slime);
                }
            }
        }

        // Hides the attack warning shapes.
        private void HideTelegraphs()
        {
            if (_slamTelegraphSr != null) _slamTelegraphSr.enabled = false;
            if (_chargeLaneSr != null) _chargeLaneSr.enabled = false;
        }

        // Finds or creates the slam circle and charge lane warning shapes.
        private void EnsureTelegraphVisuals()
        {
            Transform existingSlam = transform.Find("SlamTelegraph");
            if (existingSlam != null) _slamTelegraphSr = existingSlam.GetComponent<SpriteRenderer>();
            if (_slamTelegraphSr == null)
            {
                var slamGo = new GameObject("SlamTelegraph");
                slamGo.transform.SetParent(transform, false);
                slamGo.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                _slamTelegraphSr = slamGo.AddComponent<SpriteRenderer>();
            }
            _slamTelegraphSr.sprite = ProceduralSpriteCache.GetBossSlamTelegraphSprite();
            _slamTelegraphSr.sortingOrder = 2;
            _slamTelegraphSr.enabled = false;

            Transform existingLane = transform.Find("ChargeTelegraph");
            if (existingLane != null) _chargeLaneSr = existingLane.GetComponent<SpriteRenderer>();
            if (_chargeLaneSr == null)
            {
                var laneGo = new GameObject("ChargeTelegraph");
                laneGo.transform.SetParent(transform, false);
                laneGo.transform.localPosition = Vector3.zero;
                _chargeLaneSr = laneGo.AddComponent<SpriteRenderer>();
            }
            _chargeLaneSr.sprite = ProceduralSpriteCache.GetBossChargeLaneSprite();
            _chargeLaneSr.sortingOrder = 2;
            _chargeLaneSr.enabled = false;
        }
    }
}
