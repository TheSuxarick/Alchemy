using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public class SlimeEnemy2D : Enemy2D
    {
        [Header("Slime Movement & Combat")]
        public float moveSpeed = 1.8f;
        public float aggroRange = 9f;
        public float contactDamage = 15f;

        [Header("Hopping Rhythm")]
        public float hopPauseDuration = 0.42f;
        public float hopLeapDuration = 0.34f;

        [Header("Optional Animator")]
        public RuntimeAnimatorController animatorController;

        private static RuntimeAnimatorController _defaultGreenAnimator;

        private float _hopCycleTimer;
        private Vector2 _lockedHopDir;

        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");

        protected override float BurnDamagePerTick => 5f;
        protected override float BurnTickInterval => 0.45f;

        // Clears the cached animator when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            _defaultGreenAnimator = null;
        }

        // Sets slime health, popup height and collider size.
        protected override void Awake()
        {
            if (maxHealth <= 0f || Mathf.Approximately(maxHealth, 100f))
            {
                maxHealth = 60f;
            }
            currentHealth = maxHealth;
            headPopupOffsetY = 0.55f;

            base.Awake();

            if (Collider != null) Collider.radius = 0.35f;
            ApplyAnimatorController();
        }

        // Starts the hop timer at a random point so slimes do not hop together.
        protected override void Start()
        {
            base.Start();
            _hopCycleTimer = Random.Range(0f, hopPauseDuration + hopLeapDuration);
        }

        // Resets size, hop and animator when taken from the pool.
        public override void OnSpawnedFromPool()
        {
            base.OnSpawnedFromPool();
            transform.localScale = Vector3.one;
            _lockedHopDir = Vector2.zero;
            _hopCycleTimer = Random.Range(0f, hopPauseDuration + hopLeapDuration);
            ApplyAnimatorController();
        }

        // Changes the slime color/animation.
        public void SetAnimatorController(RuntimeAnimatorController controller)
        {
            if (controller != null)
            {
                animatorController = controller;
            }
            ApplyAnimatorController();
        }

        // Puts the animator on the slime (green by default).
        private void ApplyAnimatorController()
        {
            if (animatorController == null)
            {
                if (_defaultGreenAnimator == null)
                {
                    _defaultGreenAnimator = Resources.Load<RuntimeAnimatorController>("Animations/Slime_Green");
                }
                animatorController = _defaultGreenAnimator;
            }

            if (Anim != null && animatorController != null && Anim.runtimeAnimatorController != animatorController)
            {
                Anim.runtimeAnimatorController = animatorController;
            }
        }

        // Hops toward the player with a squash and stretch, and hurts the player on touch.
        private void FixedUpdate()
        {
            if (IsDeadOrDespawned) return;

            float fdt = Time.fixedDeltaTime;
            Vector2 moveVel = Vector2.zero;

            if (!Status.IsStunned && PlayerTransform != null)
            {
                Vector2 toPlayer = (Vector2)(PlayerTransform.position - transform.position);
                float dist = toPlayer.magnitude;

                if (dist <= 0.72f && PlayerCtrl != null)
                {
                    Vector2 hitDir = dist > 0.001f ? toPlayer / dist : Vector2.down;
                    if (PlayerCtrl.TakeDamage(contactDamage, hitDir))
                    {
                        KnockbackVel = -hitDir * 4.5f;
                    }
                }

                if (dist > 0.55f && dist <= aggroRange)
                {
                    float totalCycle = Mathf.Max(0.2f, hopPauseDuration + hopLeapDuration);
                    float speedMult = Status.GetMovementSpeedMultiplier(0.55f);
                    _hopCycleTimer += fdt * speedMult;

                    if (_hopCycleTimer >= totalCycle)
                    {
                        _hopCycleTimer -= totalCycle;
                        _lockedHopDir = toPlayer / dist;
                    }

                    if (_hopCycleTimer < hopPauseDuration)
                    {
                        float squishT = _hopCycleTimer / Mathf.Max(0.05f, hopPauseDuration);
                        float s = Mathf.Sin(squishT * Mathf.PI) * 0.14f;
                        transform.localScale = new Vector3(1f + s, 1f - s, 1f);
                        _lockedHopDir = toPlayer / dist;
                    }
                    else
                    {
                        float leapT = (_hopCycleTimer - hopPauseDuration) / Mathf.Max(0.05f, hopLeapDuration);
                        float arc = Mathf.Sin(leapT * Mathf.PI);
                        transform.localScale = new Vector3(1f - arc * 0.10f, 1f + arc * 0.18f, 1f);

                        if (_lockedHopDir.sqrMagnitude < 0.001f) _lockedHopDir = toPlayer / dist;
                        float burstSpeed = moveSpeed * 2.25f * speedMult * arc;
                        moveVel = _lockedHopDir * burstSpeed;
                    }

                    if (Anim != null && Anim.runtimeAnimatorController != null)
                    {
                        Anim.SetFloat(MoveXHash, _lockedHopDir.x);
                        Anim.SetFloat(MoveYHash, _lockedHopDir.y);
                    }
                }
                else
                {
                    transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one, fdt * 10f);
                }
            }
            else
            {
                transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one, fdt * 10f);
            }

            Rb.MovePosition(ClampToMap(Rb.position + (moveVel + KnockbackVel) * fdt));
        }

        // Takes spell damage with element effects (wet, burn, stun, push).
        public override void ApplySpellHit(SpellData spell, Vector2 hitDirection, float boostMultiplier)
        {
            if (IsDeadOrDespawned) return;

            float boost = Mathf.Clamp(boostMultiplier, 0.8f, 2.0f);
            float safeMass = Mathf.Max(0.25f, mass);

            if (spell == null)
            {
                TakeImpactDamage(25f * boost, hitDirection, 5.5f);
                return;
            }

            SpellAttributeFlags attrs = spell.GetEffectiveAttributes();
            bool isLightning = (attrs & SpellAttributeFlags.LightningShock) != 0;
            bool isEarth = (attrs & SpellAttributeFlags.EarthHeavy) != 0;

            float wetLightningMult = Status.ApplySpellAttributes(attrs, spell, boost, canBeStunned: true, out _);

            float rawKb = (attrs & SpellAttributeFlags.AirKnockback) != 0
                ? Mathf.Max(14f, spell.knockbackForce) * boost
                : spell.knockbackForce * 0.6f * boost;

            float dmg = spell.baseDamage * boost * wetLightningMult;
            Color popupCol = isLightning && Status.IsWet
                ? new Color(0.45f, 0.95f, 1f)
                : new Color(1f, 0.88f, 0.32f);

            ApplyDamageInternal(
                dmg,
                hitDirection,
                rawKb / safeMass,
                shatterOnDeath: isLightning || isEarth,
                isElectric: isLightning,
                popupColor: popupCol,
                isBoostedHit: wetLightningMult > 1.15f || boost >= 1.35f,
                playHitFeedback: true);

            spell.OnCustomHit(gameObject, hitDirection, boost);
        }
    }
}
