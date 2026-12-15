using System;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Unified base class for all combat enemies (Slimes, Elemental Mages, Minotaur Boss).
    /// Encapsulates physics setup, Y-depth sorting, hit-flash, knockback decay, shared elemental statuses
    /// (Wet, Burn DoT with proper death handling, Stun), pooling lifecycle, and wave defeat notifications.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public abstract class Enemy2D : LivingEntity2D, ISpellTarget, IDamageable, IPoolable
    {
        protected const float HitFlashDuration = 0.14f;

        protected Rigidbody2D Rb;
        protected CircleCollider2D Collider;
        protected SpriteRenderer Sr;
        protected Animator Anim;

        protected PlayerController2D PlayerCtrl;
        protected Transform PlayerTransform;

        protected ElementalStatusState Status;
        protected Vector2 KnockbackVel;
        protected float HitFlashTimer;
        protected Color BaseSpriteColor = Color.white;
        protected bool IsDeadOrDespawned;

        [Header("Loot")]
        [Tooltip("Chance (0-1) that this enemy drops coins when it dies.")]
        [Range(0f, 1f)] public float coinDropChance = 0.35f;
        [Min(0)] public int coinDropMin = 1;
        [Min(0)] public int coinDropMax = 1;
        [Tooltip("Mana the player regains instantly when this enemy dies (small baseline; orbs give the rest).")]
        [Min(0f)] public float manaOnKill = 2f;
        [Tooltip("Chance (0-1) that this enemy drops mana orbs when it dies.")]
        [Range(0f, 1f)] public float manaOrbDropChance = 0.6f;
        [Min(0)] public int manaOrbMin = 1;
        [Min(0)] public int manaOrbMax = 1;

        [Header("Loot Scaling By Health")]
        [Tooltip("Tougher enemies (higher max HP) drop more coins and mana orbs.")]
        public bool scaleLootWithHealth = true;
        [Tooltip("Max HP that counts as a 'normal' enemy. Drop chances scale by maxHealth / this.")]
        [Min(1f)] public float lootReferenceHealth = 60f;
        [Tooltip("One extra coin for every this much max HP.")]
        [Min(1f)] public float healthPerExtraCoin = 60f;
        [Min(0)] public int maxExtraCoins = 10;
        [Tooltip("One extra mana orb for every this much max HP.")]
        [Min(1f)] public float healthPerExtraManaOrb = 50f;
        [Min(0)] public int maxExtraManaOrbs = 8;

        public event Action<Enemy2D> Defeated;

        protected virtual float BurnDamagePerTick => 6f;
        protected virtual float BurnTickInterval => 0.5f;
        protected virtual float WetDryRate => 0.08f;
        protected virtual float KnockbackDamping => 7.5f;
        protected virtual bool CanBeStunned => true;
        protected virtual string HitSfxName => "slime_hit";
        protected virtual string DeathSfxName => "slime_death";
        protected virtual string ShatterSfxName => "slime_shatter";

        // Gets physics, sprite and animator components and sets up the body.
        protected virtual void Awake()
        {
            Rb = GetComponent<Rigidbody2D>();
            Rb.gravityScale = 0f;
            Rb.freezeRotation = true;
            Rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            Collider = GetComponent<CircleCollider2D>();

            Sr = GetComponent<SpriteRenderer>();
            if (Sr == null) Sr = gameObject.AddComponent<SpriteRenderer>();
            BaseSpriteColor = Sr.color;

            Anim = GetComponent<Animator>();
            if (Anim == null) Anim = gameObject.AddComponent<Animator>();
        }

        // Finds the player.
        protected virtual void Start()
        {
            ResolvePlayerReference();
        }

        // Sets which player this enemy chases.
        public void InjectPlayer(PlayerController2D player)
        {
            PlayerCtrl = player;
            PlayerTransform = player != null ? player.transform : null;
        }

        // Finds the player if we do not have it yet.
        protected void ResolvePlayerReference()
        {
            if (PlayerCtrl != null) return;

            if (GameplayContext.Current != null && GameplayContext.Current.Player != null)
            {
                InjectPlayer(GameplayContext.Current.Player);
                return;
            }

            var found = FindAnyObjectByType<PlayerController2D>();
            if (found != null) InjectPlayer(found);
        }

        // Resets health, status and visuals when taken from the pool.
        public virtual void OnSpawnedFromPool()
        {
            IsDeadOrDespawned = false;
            currentHealth = maxHealth;
            Status.Reset();
            KnockbackVel = Vector2.zero;
            HitFlashTimer = 0f;
            Defeated = null;

            if (Collider != null) Collider.enabled = true;
            if (Sr != null) Sr.color = BaseSpriteColor;
            ResolvePlayerReference();
            NotifyHealthChanged();
        }

        // Stops the enemy when it goes back to the pool.
        public virtual void OnReturnedToPool()
        {
            IsDeadOrDespawned = true;
            Status.Reset();
            KnockbackVel = Vector2.zero;
            HitFlashTimer = 0f;
            Defeated = null;
            if (Rb != null) Rb.linearVelocity = Vector2.zero;
        }

        // Every frame: hit flash, burn damage, knockback slow-down, then enemy logic and color.
        protected virtual void Update()
        {
            if (IsDeadOrDespawned) return;

            float dt = Time.deltaTime;
            if (HitFlashTimer > 0f)
            {
                HitFlashTimer = Mathf.Max(0f, HitFlashTimer - dt);
            }

            if (Status.Tick(dt, BurnDamagePerTick, BurnTickInterval, WetDryRate, out float burnDmg))
            {
                ApplyBurnTickDamage(burnDmg);
                if (IsDeadOrDespawned) return;
            }

            if (KnockbackVel.sqrMagnitude > 0.005f)
            {
                KnockbackVel = Vector2.Lerp(KnockbackVel, Vector2.zero, dt * KnockbackDamping);
            }
            else
            {
                KnockbackVel = Vector2.zero;
            }

            OnEnemyUpdate(dt);
            UpdateSortingAndTint();
        }

        // Per-frame logic for each enemy type (override in child classes).
        protected virtual void OnEnemyUpdate(float dt)
        {
        }

        // Deals one tick of burn damage (no hit sound or push).
        protected virtual void ApplyBurnTickDamage(float burnDamage)
        {
            // Burn DoT deals silent fire damage without re-triggering impact hit SFX or knockback,
            // while still properly executing death SFX and pool release if lethal.
            ApplyDamageInternal(
                burnDamage,
                Vector2.zero,
                knockbackSpeed: 0f,
                shatterOnDeath: false,
                isElectric: false,
                popupColor: new Color(1f, 0.48f, 0.15f),
                isBoostedHit: false,
                playHitFeedback: false);
        }

        // Draws lower enemies in front and updates sprite color.
        protected virtual void UpdateSortingAndTint()
        {
            if (Sr == null) return;
            Sr.sortingOrder = Mathf.RoundToInt(-transform.position.y * 10f);
            Sr.color = EvaluateSpriteColor();
        }

        // Red during hit flash, otherwise the status color.
        protected virtual Color EvaluateSpriteColor()
        {
            if (HitFlashTimer > 0f)
            {
                return Color.Lerp(BaseSpriteColor, new Color(1f, 0.38f, 0.38f, 1f), HitFlashTimer / HitFlashDuration);
            }
            return Status.EvaluateStatusTint(BaseSpriteColor, Time.time);
        }

        // Each enemy type decides how a player spell hurts it.
        public abstract void ApplySpellHit(SpellData spell, Vector2 hitDirection, float boostMultiplier);

        // Takes plain physical damage (for example a thrown rock).
        public virtual bool TakeImpactDamage(float damage, Vector2 hitDirection, float knockbackSpeed)
        {
            if (IsDeadOrDespawned || damage <= 0f) return false;

            float safeMass = Mathf.Max(0.25f, mass);
            ApplyDamageInternal(
                damage,
                hitDirection,
                knockbackSpeed / safeMass,
                shatterOnDeath: false,
                isElectric: false,
                popupColor: new Color(1f, 0.88f, 0.35f),
                isBoostedHit: damage >= 30f,
                playHitFeedback: true);
            return true;
        }

        // Main damage code: lowers health, pushes back, shows the number, and kills if health is 0.
        protected void ApplyDamageInternal(
            float finalDamage,
            Vector2 hitDirection,
            float knockbackSpeed,
            bool shatterOnDeath,
            bool isElectric,
            Color popupColor,
            bool isBoostedHit,
            bool playHitFeedback)
        {
            if (IsDeadOrDespawned || finalDamage <= 0f) return;

            currentHealth = Mathf.Max(0f, currentHealth - finalDamage);
            NotifyHealthChanged();

            if (playHitFeedback)
            {
                HitFlashTimer = HitFlashDuration;
            }

            if (knockbackSpeed > 0.01f && hitDirection.sqrMagnitude > 0.0001f)
            {
                KnockbackVel = hitDirection.normalized * knockbackSpeed;
            }

            SpawnDamagePopup(finalDamage, popupColor, isBoostedHit);

            if (currentHealth <= 0f)
            {
                HandleDeath(hitDirection, shatterOnDeath, isElectric);
            }
            else if (playHitFeedback && !string.IsNullOrEmpty(HitSfxName))
            {
                AudioManager.Instance.PlaySfx(HitSfxName, 0.7f, 0.09f);
            }
        }

        // Plays death effect and sound, drops loot, tells the wave, and returns to the pool.
        protected virtual void HandleDeath(Vector2 hitDirection, bool shatterOnDeath, bool isElectric)
        {
            if (IsDeadOrDespawned) return;
            IsDeadOrDespawned = true;

            if (shatterOnDeath && Sr != null)
            {
                Vector2 dir = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : Vector2.up;
                PixelShatterVfx.Spawn(Sr, dir, isElectric);
                if (!string.IsNullOrEmpty(ShatterSfxName))
                {
                    AudioManager.Instance.PlaySfx(ShatterSfxName, 0.85f, 0.08f);
                }
            }
            else if (!string.IsNullOrEmpty(DeathSfxName))
            {
                AudioManager.Instance.PlaySfx(DeathSfxName, 0.8f, 0.08f);
            }

            DropLoot();
            RefundMana();
            OnBeforeDespawnOnDeath();

            Action<Enemy2D> callback = Defeated;
            Defeated = null;
            callback?.Invoke(this);

            PoolService.ReturnOrDestroy(gameObject);
        }

        /// <summary>Kills the enemy outright through the normal death path (loot, mana refund, wave tracking).</summary>
        public bool Kill()
        {
            if (IsDeadOrDespawned) return false;
            currentHealth = 0f;
            NotifyHealthChanged();
            HandleDeath(Vector2.up, shatterOnDeath: false, isElectric: false);
            return true;
        }

        // Extra cleanup right before a dead enemy is removed (override if needed).
        protected virtual void OnBeforeDespawnOnDeath()
        {
        }

        private const float FallbackMapHalfExtent = 22.5f;

        /// <summary>Keeps a movement target inside the playable map, using the same limit as the player.</summary>
        protected Vector2 ClampToMap(Vector2 position)
        {
            float half = PlayerCtrl != null ? PlayerCtrl.mapBoundsHalfExtent : FallbackMapHalfExtent;
            position.x = Mathf.Clamp(position.x, -half, half);
            position.y = Mathf.Clamp(position.y, -half, half);
            return position;
        }

        // Gives the player some mana back on kill.
        private void RefundMana()
        {
            if (manaOnKill <= 0f) return;
            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.SpellController != null)
            {
                float hpScale = scaleLootWithHealth ? Mathf.Max(1f, maxHealth / lootReferenceHealth) : 1f;
                ctx.SpellController.RestoreMana(manaOnKill * hpScale);
            }
        }

        /// <summary>
        /// Rolls coin and mana orb drops. Called once when the enemy dies.
        /// With <see cref="scaleLootWithHealth"/>, beefier enemies are more likely to drop and drop more.
        /// </summary>
        protected virtual void DropLoot()
        {
            GameplayContext ctx = GameplayContext.Current;
            float hpScale = scaleLootWithHealth ? Mathf.Max(1f, maxHealth / lootReferenceHealth) : 1f;
            int extraCoins = scaleLootWithHealth ? Mathf.Min(maxExtraCoins, Mathf.FloorToInt(maxHealth / healthPerExtraCoin)) : 0;
            int extraOrbs = scaleLootWithHealth ? Mathf.Min(maxExtraManaOrbs, Mathf.FloorToInt(maxHealth / healthPerExtraManaOrb)) : 0;

            float chance = coinDropChance * hpScale + (ctx != null && ctx.Buffs != null ? ctx.Buffs.CoinDropChanceBonus : 0f);
            if (chance > 0f && coinDropMax > 0 && UnityEngine.Random.value <= chance)
            {
                int coins = UnityEngine.Random.Range(Mathf.Min(coinDropMin, coinDropMax), coinDropMax + 1) + extraCoins;
                if (coins > 0)
                {
                    LootPickup2D.SpawnBurst(transform.position, coins, LootKind.Coin);
                }
            }

            float orbChance = manaOrbDropChance * hpScale;
            if (orbChance > 0f && manaOrbMax > 0 && UnityEngine.Random.value <= orbChance)
            {
                int orbs = UnityEngine.Random.Range(Mathf.Min(manaOrbMin, manaOrbMax), manaOrbMax + 1) + extraOrbs;
                if (orbs > 0)
                {
                    LootPickup2D.SpawnBurst(transform.position, orbs, LootKind.ManaOrb);
                }
            }
        }
    }
}
