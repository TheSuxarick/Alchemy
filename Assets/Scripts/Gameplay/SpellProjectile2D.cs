using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    [RequireComponent(typeof(CircleCollider2D))]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SpellProjectile2D : MonoBehaviour, IPoolable
    {
        private const string ProjectilePoolKey = "SpellProjectile2D";

        private Vector2 _direction;
        private float _speed;
        private float _maxLifetime = 1.5f;
        private float _elapsed;
        private float _damage = 25f;
        private float _boostMultiplier = 1f;
        private float _finalScale = 1f;
        private SpellData _sourceSpell;
        private bool _isEnemyProjectile;
        private bool _canBeDeflectedByAir;

        private SpriteRenderer _sr;
        private CircleCollider2D _col;
        private Rigidbody2D _rb;
        private Sprite[] _flightFrames;
        private Sprite[] _impactFrames;
        private float _fps = 14f;
        private float _animTimer;
        private int _frameIndex;
        private bool _hasImpacted;

        // Shoots a player spell projectile.
        public static void SpawnFromSpell(
            Vector3 spawnPos,
            Vector2 direction,
            SpellData spell,
            float boostMultiplier)
        {
            if (spell == null) return;

            SpellProjectile2D proj = Spawn(
                spawnPos,
                direction,
                spell.spellColor,
                boostMultiplier,
                spell.projectileFrames,
                spell.impactFrames,
                spell.projectileFps,
                spell.projectileScale,
                spell.projectileSpeed,
                spell.projectileLifetime,
                spell.baseDamage,
                spell.tintProjectileBySpellColor);

            if (proj != null)
            {
                proj._sourceSpell = spell;
                proj._boostMultiplier = boostMultiplier;
            }
        }

        // Shoots an enemy projectile that looks like a spell (slower, hurts the player).
        public static void SpawnEnemyFromSpell(
            Vector3 spawnPos,
            Vector2 direction,
            SpellData spell,
            float damageOverride = 12f,
            float speedScale = 0.7f)
        {
            if (spell == null) return;

            SpellProjectile2D proj = Spawn(
                spawnPos,
                direction,
                spell.spellColor,
                1f,
                spell.projectileFrames,
                spell.impactFrames,
                spell.projectileFps,
                spell.projectileScale * 0.9f,
                spell.projectileSpeed * speedScale,
                spell.projectileLifetime * 1.15f,
                damageOverride,
                spell.tintProjectileBySpellColor);

            if (proj != null)
            {
                proj._sourceSpell = spell;
                proj._isEnemyProjectile = true;
                proj._damage = damageOverride;
            }
        }

        // Shoots a simple enemy orb. Player air spells can knock it away.
        public static void SpawnEnemySpore(
            Vector3 spawnPos,
            Vector2 direction,
            Color color,
            float speed = 6.5f,
            float damage = 14f,
            float scale = 0.72f)
        {
            SpellProjectile2D proj = Spawn(
                spawnPos,
                direction,
                color,
                1f,
                flightFrames: null,
                impactFrames: null,
                fps: 12f,
                baseScale: scale,
                baseSpeed: speed,
                lifetime: 2.4f,
                baseDamage: damage,
                tintBySpellColor: true);

            if (proj != null)
            {
                proj._isEnemyProjectile = true;
                proj._canBeDeflectedByAir = true;
                proj._damage = damage;
            }
        }

        // Takes a projectile from the pool and sets its look, size, speed, damage and life time.
        public static SpellProjectile2D Spawn(
            Vector3 spawnPos,
            Vector2 direction,
            Color color,
            float boostMultiplier,
            Sprite[] flightFrames = null,
            Sprite[] impactFrames = null,
            float fps = 14f,
            float baseScale = 1f,
            float baseSpeed = 13.5f,
            float lifetime = 1.5f,
            float baseDamage = 25f,
            bool tintBySpellColor = false)
        {
            PoolService pool = PoolService.Instance;
            if (pool == null) return null;

            Vector2 normDir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            float angle = Mathf.Atan2(normDir.y, normDir.x) * Mathf.Rad2Deg;
            Quaternion rot = Quaternion.Euler(0f, 0f, angle);

            SpellProjectile2D proj = pool.SpawnFactory(ProjectilePoolKey, CreateProjectileTemplate, spawnPos, rot);
            if (proj == null) return null;

            float boost = Mathf.Clamp(boostMultiplier, 0.8f, 2.0f);
            bool hasAnimatedFrames = flightFrames != null && flightFrames.Length > 0;

            float finalScale = hasAnimatedFrames
                ? baseScale * Mathf.Lerp(0.95f, 1.3f, Mathf.InverseLerp(1f, 1.75f, boost))
                : 0.45f * baseScale * boost;
            proj.transform.localScale = new Vector3(finalScale, finalScale, 1f);

            if (hasAnimatedFrames)
            {
                proj._sr.sprite = flightFrames[0];
                proj._sr.color = tintBySpellColor ? Color.Lerp(Color.white, color, 0.65f) : Color.white;
            }
            else
            {
                proj._sr.sprite = ProceduralSpriteCache.GetProjectileOrbSprite();
                proj._sr.color = color;
            }

            proj._sr.sortingOrder = 15;
            proj._sr.flipY = Mathf.Abs(angle) > 90f;

            proj._flightFrames = flightFrames;
            proj._impactFrames = impactFrames;
            proj._fps = Mathf.Max(4f, fps);
            proj._finalScale = finalScale;
            proj._direction = normDir;
            proj._speed = Mathf.Max(1f, baseSpeed) * Mathf.Lerp(1f, 1.25f, Mathf.InverseLerp(1f, 1.75f, boostMultiplier));
            proj._maxLifetime = Mathf.Max(0.15f, lifetime);
            proj._damage = Mathf.Max(1f, baseDamage) * boost;
            proj._boostMultiplier = boostMultiplier;

            return proj;
        }

        // Builds a new projectile object when the pool is empty.
        private static SpellProjectile2D CreateProjectileTemplate()
        {
            var go = new GameObject("SpellProjectile");
            var sr = go.AddComponent<SpriteRenderer>();
            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.28f;

            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.bodyType = RigidbodyType2D.Kinematic;

            var proj = go.AddComponent<SpellProjectile2D>();
            proj._sr = sr;
            proj._col = col;
            proj._rb = rb;
            return proj;
        }

        // Caches the components.
        private void Awake()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_col == null) _col = GetComponent<CircleCollider2D>();
            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
        }

        // Resets all state when taken from the pool.
        public void OnSpawnedFromPool()
        {
            _elapsed = 0f;
            _animTimer = 0f;
            _frameIndex = 0;
            _hasImpacted = false;
            _isEnemyProjectile = false;
            _canBeDeflectedByAir = false;
            _sourceSpell = null;
            _flightFrames = null;
            _impactFrames = null;
        }

        // Clears references when going back to the pool.
        public void OnReturnedToPool()
        {
            _hasImpacted = true;
            _sourceSpell = null;
            _flightFrames = null;
            _impactFrames = null;
            if (_sr != null) _sr.sprite = null;
        }

        // Moves forward, plays the flight animation, and ends when its time is up.
        private void Update()
        {
            if (_hasImpacted) return;

            float dt = Time.deltaTime;
            transform.position += (Vector3)(_direction * (_speed * dt));

            if (_flightFrames != null && _flightFrames.Length > 1 && _sr != null)
            {
                _animTimer += dt;
                float frameDuration = 1f / _fps;
                while (_animTimer >= frameDuration)
                {
                    _animTimer -= frameDuration;
                    _frameIndex = (_frameIndex + 1) % _flightFrames.Length;
                    _sr.sprite = _flightFrames[_frameIndex];
                }
            }

            _elapsed += dt;
            if (_elapsed >= _maxLifetime)
            {
                TriggerImpactAndDespawn();
            }
        }

        // On hit: enemy shots hurt the player, player shots hurt targets.
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_hasImpacted || other == null) return;

            if (_isEnemyProjectile)
            {
                if (_canBeDeflectedByAir &&
                    other.TryGetComponent(out SpellProjectile2D otherProj) &&
                    !otherProj._isEnemyProjectile &&
                    otherProj._sourceSpell != null &&
                    (otherProj._sourceSpell.GetEffectiveAttributes() & SpellAttributeFlags.AirKnockback) != 0)
                {
                    AudioManager.Instance.PlaySfx("env_bush_rustle", 0.7f, 0.1f);
                    TriggerImpactAndDespawn();
                    return;
                }

                if (other.TryGetComponent(out PlayerController2D player))
                {
                    player.TakeDamage(_damage, _direction);
                    TriggerImpactAndDespawn();
                }
                return;
            }

            if (other.TryGetComponent(out ISpellTarget target))
            {
                target.ApplySpellHit(_sourceSpell, _direction, _boostMultiplier);
                TriggerImpactAndDespawn();
            }
        }

        // Plays the hit sound and effect, then returns to the pool.
        private void TriggerImpactAndDespawn()
        {
            if (_hasImpacted) return;
            _hasImpacted = true;

            if (_sourceSpell != null)
            {
                if (_sourceSpell.impactClip != null)
                {
                    AudioManager.Instance.PlaySfx(_sourceSpell.impactClip, 0.85f, 0.08f);
                }
                else if (!string.IsNullOrEmpty(_sourceSpell.NormalizedSpellId))
                {
                    AudioManager.Instance.PlaySfx($"spell_{_sourceSpell.NormalizedSpellId}_impact", 0.85f, 0.08f);
                }
            }

            if (_impactFrames != null && _impactFrames.Length > 0)
            {
                SpellImpactVfx.Spawn(transform.position, _impactFrames, _fps * 1.15f, _finalScale);
            }

            PoolService.ReturnOrDestroy(gameObject);
        }
    }

    /// <summary>
    /// Pooled one-shot sprite animation VFX for spell impacts, boss telegraphs, portals, and heals.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SpellImpactVfx : MonoBehaviour, IPoolable
    {
        private const string VfxPoolKey = "SpellImpactVfx";

        private SpriteRenderer _sr;
        private Sprite[] _frames;
        private float _fps;
        private float _timer;
        private int _index;

        // Plays a one-time sprite animation at a position (taken from the pool).
        public static void Spawn(Vector3 position, Sprite[] frames, float fps, float scale)
        {
            if (frames == null || frames.Length == 0) return;

            PoolService pool = PoolService.Instance;
            if (pool == null) return;

            SpellImpactVfx vfx = pool.SpawnFactory(VfxPoolKey, CreateTemplate, position, Quaternion.identity);
            if (vfx == null) return;

            vfx.transform.localScale = new Vector3(scale, scale, 1f);
            vfx._frames = frames;
            vfx._fps = Mathf.Max(6f, fps);
            vfx._timer = 0f;
            vfx._index = 0;
            vfx._sr.sprite = frames[0];
            vfx._sr.sortingOrder = 16;
        }

        // Builds a new effect object when the pool is empty.
        private static SpellImpactVfx CreateTemplate()
        {
            var go = new GameObject("SpellImpactVFX");
            var sr = go.AddComponent<SpriteRenderer>();
            var vfx = go.AddComponent<SpellImpactVfx>();
            vfx._sr = sr;
            return vfx;
        }

        // Caches the sprite renderer.
        private void Awake()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        }

        // Restarts the animation when taken from the pool.
        public void OnSpawnedFromPool()
        {
            _timer = 0f;
            _index = 0;
        }

        // Clears frames when going back to the pool.
        public void OnReturnedToPool()
        {
            _frames = null;
            if (_sr != null) _sr.sprite = null;
        }

        // Plays the frames once, then returns to the pool.
        private void Update()
        {
            if (_frames == null || _frames.Length == 0)
            {
                PoolService.ReturnOrDestroy(gameObject);
                return;
            }

            _timer += Time.deltaTime;
            float frameDuration = 1f / _fps;
            while (_timer >= frameDuration)
            {
                _timer -= frameDuration;
                _index++;
                if (_index >= _frames.Length)
                {
                    PoolService.ReturnOrDestroy(gameObject);
                    return;
                }
                if (_sr != null) _sr.sprite = _frames[_index];
            }
        }
    }
}
