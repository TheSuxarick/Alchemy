using System.Collections.Generic;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public class ElementalMageEnemy2D : Enemy2D
    {
        [Header("Elemental Identity")]
        public MageElement element = MageElement.Fire;
        public SpellData castSpell;

        [Header("Combat & AI")]
        public float moveSpeed = 2.0f;
        public float aggroRange = 12f;
        public float preferredMinRange = 5.0f;
        public float preferredMaxRange = 8.5f;
        public float castCooldown = 2.4f;
        public float castWindup = 0.55f;
        public float projectileDamage = 12f;

        private static readonly Dictionary<MageElement, SpellData> CachedElementSpells =
            new Dictionary<MageElement, SpellData>(4);
        private static readonly Dictionary<MageElement, RuntimeAnimatorController> CachedElementControllers =
            new Dictionary<MageElement, RuntimeAnimatorController>(4);

        private SpriteRenderer _telegraphRing;
        private float _cooldownTimer;
        private float _windupTimer;
        private bool _isWindingUp;
        private Vector2 _lockedAimDir = Vector2.right;
        private Vector2 _moveVel;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        protected override float BurnDamagePerTick => 7f;
        protected override float BurnTickInterval => 0.55f;
        protected override float KnockbackDamping => 7.0f;

        // Clears cached spells and animators when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCaches()
        {
            CachedElementSpells.Clear();
            CachedElementControllers.Clear();
        }

        // Sets mage health, physics, collider and visuals.
        protected override void Awake()
        {
            if (maxHealth <= 0f || Mathf.Approximately(maxHealth, 100f))
            {
                maxHealth = 110f;
            }
            currentHealth = maxHealth;
            mass = 1.2f;
            headPopupOffsetY = 0.9f;

            base.Awake();

            Rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            if (Collider != null) Collider.radius = 0.36f;
            if (Sr != null) Sr.sortingOrder = 10;

            EnsureTelegraphRing();
            ConfigureElementVisualsAndSpell();
        }

        // Gives a random delay before the first cast.
        protected override void Start()
        {
            base.Start();
            _cooldownTimer = Random.Range(0.6f, 1.4f);
        }

        // Resets movement, casting and visuals when taken from the pool.
        public override void OnSpawnedFromPool()
        {
            base.OnSpawnedFromPool();
            _moveVel = Vector2.zero;
            _isWindingUp = false;
            _cooldownTimer = Random.Range(0.6f, 1.4f);
            if (_telegraphRing != null) _telegraphRing.enabled = false;
            ConfigureElementVisualsAndSpell();
        }

        // Stops movement and casting when going back to the pool.
        public override void OnReturnedToPool()
        {
            base.OnReturnedToPool();
            _moveVel = Vector2.zero;
            CancelWindup();
        }

        // Changes the mage element (fire, lightning, water, darkness).
        public void InitializeElement(MageElement targetElement)
        {
            if (element != targetElement)
            {
                element = targetElement;
                castSpell = null;
            }
            ConfigureElementVisualsAndSpell();
        }

        // Loads the spell and animator for the element and colors the cast ring.
        private void ConfigureElementVisualsAndSpell()
        {
            if (castSpell == null)
            {
                if (!CachedElementSpells.TryGetValue(element, out SpellData cachedSpell))
                {
                    cachedSpell = Resources.Load<SpellData>("Spells/" + element);
                    CachedElementSpells[element] = cachedSpell;
                }
                castSpell = cachedSpell;
            }

            if (!CachedElementControllers.TryGetValue(element, out RuntimeAnimatorController ctrl))
            {
                ctrl = Resources.Load<RuntimeAnimatorController>("Animations/Mage_" + element);
                CachedElementControllers[element] = ctrl;
            }
            if (ctrl != null && Anim != null && Anim.runtimeAnimatorController != ctrl)
            {
                Anim.runtimeAnimatorController = ctrl;
            }

            if (_telegraphRing != null)
            {
                Color c = GetElementColor();
                c.a = 0.65f;
                _telegraphRing.color = c;
            }
        }

        // Returns the color of the mage element.
        private Color GetElementColor()
        {
            if (castSpell != null) return castSpell.spellColor;
            return element switch
            {
                MageElement.Fire => new Color(1f, 0.35f, 0.12f),
                MageElement.Lightning => new Color(0.3f, 0.9f, 1f),
                MageElement.Water => new Color(0.2f, 0.6f, 1f),
                _ => new Color(0.7f, 0.3f, 1f)
            };
        }

        // Returns the spell flag of its own element (it is immune to it).
        private SpellAttributeFlags GetOwnElementFlag()
        {
            return element switch
            {
                MageElement.Fire => SpellAttributeFlags.FireBurn,
                MageElement.Lightning => SpellAttributeFlags.LightningShock,
                MageElement.Water => SpellAttributeFlags.WaterDrench,
                MageElement.Darkness => SpellAttributeFlags.DarkVoid,
                _ => SpellAttributeFlags.None
            };
        }

        // Runs the AI and updates the walk animation.
        protected override void OnEnemyUpdate(float dt)
        {
            UpdateAi(dt);

            if (Anim != null && Anim.runtimeAnimatorController != null)
            {
                Anim.SetBool(IsMovingHash, !_isWindingUp && _moveVel.sqrMagnitude > 0.05f);
            }
        }

        // Keeps a safe distance from the player, then charges and casts a spell.
        private void UpdateAi(float dt)
        {
            _moveVel = Vector2.zero;
            if (PlayerTransform == null || Status.IsStunned)
            {
                CancelWindup();
                return;
            }

            Vector2 toPlayer = (Vector2)(PlayerTransform.position - transform.position);
            float dist = toPlayer.magnitude;

            if (dist > aggroRange)
            {
                CancelWindup();
                return;
            }

            if (Mathf.Abs(toPlayer.x) > 0.01f && Sr != null)
            {
                Sr.flipX = toPlayer.x < 0f;
            }

            if (_isWindingUp)
            {
                _windupTimer -= dt;
                if (_telegraphRing != null)
                {
                    _telegraphRing.enabled = true;
                    float pulse = 0.85f + Mathf.Sin(Time.time * 22f) * 0.2f;
                    _telegraphRing.transform.localScale = Vector3.one * pulse;
                }

                if (_windupTimer <= 0f)
                {
                    FireElementalSpell();
                    _isWindingUp = false;
                    _cooldownTimer = castCooldown;
                    if (_telegraphRing != null) _telegraphRing.enabled = false;
                }
                return;
            }

            Vector2 dir = dist > 0.001f ? toPlayer / dist : Vector2.right;
            float speedMult = Status.GetMovementSpeedMultiplier(0.35f);

            if (dist < preferredMinRange)
            {
                _moveVel = -dir * (moveSpeed * 0.9f * speedMult);
            }
            else if (dist > preferredMaxRange)
            {
                _moveVel = dir * (moveSpeed * speedMult);
            }

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= dt;
            }
            else if (dist <= aggroRange * 0.92f)
            {
                _isWindingUp = true;
                _windupTimer = castWindup;
                _lockedAimDir = dir;
                if (Anim != null && Anim.runtimeAnimatorController != null)
                {
                    Anim.SetTrigger(AttackHash);
                }
            }
        }

        // Stops a cast that is charging.
        private void CancelWindup()
        {
            _isWindingUp = false;
            if (_telegraphRing != null) _telegraphRing.enabled = false;
        }

        // Shoots the element spell at the player.
        private void FireElementalSpell()
        {
            Vector2 aimDir = PlayerTransform != null
                ? ((Vector2)(PlayerTransform.position - transform.position)).normalized
                : _lockedAimDir;
            if (aimDir.sqrMagnitude < 0.001f) aimDir = Vector2.right;

            Vector3 spawnPos = transform.position + (Vector3)(aimDir * 0.55f);

            if (castSpell != null)
            {
                SpellProjectile2D.SpawnEnemyFromSpell(spawnPos, aimDir, castSpell, projectileDamage, 0.72f);
                if (castSpell.castClip != null)
                {
                    AudioManager.Instance.PlaySfx(castSpell.castClip, 0.65f, 0.08f);
                }
                else if (!string.IsNullOrEmpty(castSpell.NormalizedSpellId))
                {
                    AudioManager.Instance.PlaySfx($"spell_{castSpell.NormalizedSpellId}_cast", 0.65f, 0.08f);
                }
            }
            else
            {
                SpellProjectile2D.SpawnEnemySpore(spawnPos, aimDir, GetElementColor(), 7.5f, projectileDamage, 0.65f);
            }
        }

        // Moves the mage body.
        private void FixedUpdate()
        {
            if (IsDeadOrDespawned) return;
            Rb.MovePosition(ClampToMap(Rb.position + (_moveVel + KnockbackVel) * Time.fixedDeltaTime));
        }

        // Takes spell damage, but is immune to its own element.
        public override void ApplySpellHit(SpellData spell, Vector2 hitDirection, float boostMultiplier)
        {
            if (IsDeadOrDespawned) return;

            if (spell == null)
            {
                TakeImpactDamage(25f * boostMultiplier, hitDirection, 4.5f);
                return;
            }

            SpellAttributeFlags attrs = spell.GetEffectiveAttributes();
            SpellAttributeFlags ownFlag = GetOwnElementFlag();

            if (ownFlag != SpellAttributeFlags.None && (attrs & ownFlag) != 0)
            {
                SpawnHeadPopup("IMMUNE!", GetElementColor(), 15);
                AudioManager.Instance.PlaySfx("rune_fizzle", 0.65f, 0.08f);
                return;
            }

            float boost = Mathf.Clamp(boostMultiplier, 0.8f, 2.0f);
            bool isLightning = (attrs & SpellAttributeFlags.LightningShock) != 0;
            bool isEarth = (attrs & SpellAttributeFlags.EarthHeavy) != 0;

            float wetLightningMult = Status.ApplySpellAttributes(attrs, spell, boost, canBeStunned: true, out _);
            float dmg = spell.baseDamage * boost * wetLightningMult;

            float safeMass = Mathf.Max(0.35f, mass);
            float rawKb = (attrs & SpellAttributeFlags.AirKnockback) != 0
                ? Mathf.Max(12f, spell.knockbackForce) * boost
                : spell.knockbackForce * boost;

            ApplyDamageInternal(
                dmg,
                hitDirection,
                rawKb / safeMass,
                shatterOnDeath: isLightning || isEarth,
                isElectric: isLightning,
                popupColor: spell.spellColor,
                isBoostedHit: wetLightningMult > 1.15f || boost >= 1.35f,
                playHitFeedback: true);

            spell.OnCustomHit(gameObject, hitDirection, boost);
        }

        // Finds or creates the ring shown while charging a cast.
        private void EnsureTelegraphRing()
        {
            Transform existing = transform.Find("CastTelegraph");
            if (existing != null)
            {
                _telegraphRing = existing.GetComponent<SpriteRenderer>();
            }

            if (_telegraphRing == null)
            {
                var ringGo = new GameObject("CastTelegraph");
                ringGo.transform.SetParent(transform, false);
                ringGo.transform.localPosition = new Vector3(0f, -0.1f, 0f);
                _telegraphRing = ringGo.AddComponent<SpriteRenderer>();
            }

            _telegraphRing.sprite = ProceduralSpriteCache.GetMageTelegraphRingSprite();
            _telegraphRing.sortingOrder = 5;
            _telegraphRing.enabled = false;
        }
    }
}
