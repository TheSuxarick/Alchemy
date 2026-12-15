using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public class InteractableEntity2D : MonoBehaviour, ISpellTarget
    {
        private static readonly Collider2D[] HitColliderBuffer = new Collider2D[8];
        private static readonly ContactFilter2D ThrownPropContactFilter = new ContactFilter2D
        {
            useTriggers = true,
            useLayerMask = false,
            useDepth = false
        };

        [Header("Physics & Mass")]
        public float mass = 1.5f;
        public bool canBePushed = true;

        [Header("Material & Durability")]
        public bool isFlammable = true;
        public bool isShatterable = true;
        public float durability = 45f;
        public bool sortByY = true;

        [Header("Tree Fall Animation")]
        public bool fallOnDestroy = false;
        public Sprite[] fallFrames;
        public float fallFps = 12f;
        public bool leaveStumpAfterFall = true;
        public GameObject stumpPrefab;

        private SpriteRenderer _sr;
        private Animator _animator;
        private Texture2D _runtimeTex;
        private Sprite _runtimeSprite;
        private Color32[] _originalPixels;
        private Color32[] _workingPixels;
        private float[] _pixelBurnStage;
        private int _texW;
        private int _texH;
        private int _burnMinX;
        private int _burnMaxX;
        private int _burnMinY;
        private int _burnMaxY;

        private bool _isBurning;
        private float _burnTimeRemaining;
        private float _pixelStepTimer;

        private bool _isFalling;
        private bool _hasFallen;
        private float _fallTimer;
        private int _fallFrameIndex;
        private float _procFallDir = 1f;
        private float _procFallAngle;
        private float _procFallSpeed;
        private float _procFadeTimer;

        private float _wetLevel;
        private Vector2 _knockbackVel;
        private float _swayAngle;
        private float _swayVelocity;

        public float WetLevel => _wetLevel;

        // Caches components and sets the draw order.
        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _animator = GetComponent<Animator>();
            UpdateYSortingOrder();
        }

        // Starts the idle animation at a random frame so objects do not move in sync.
        private void Start()
        {
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.Play(0, 0, Random.value);
            }
        }

        // Frees the burn texture when destroyed.
        private void OnDestroy()
        {
            ReleaseRuntimeBurnAssets();
        }

        // Deletes the runtime texture and sprite made for burning.
        private void ReleaseRuntimeBurnAssets()
        {
            if (_runtimeSprite != null)
            {
                Destroy(_runtimeSprite);
                _runtimeSprite = null;
            }
            if (_runtimeTex != null)
            {
                Destroy(_runtimeTex);
                _runtimeTex = null;
            }
        }

        // Draws lower objects in front.
        private void UpdateYSortingOrder()
        {
            if (sortByY && _sr != null)
            {
                _sr.sortingOrder = Mathf.RoundToInt(-transform.position.y * 10f);
            }
        }

#if UNITY_EDITOR
        // Updates draw order in the editor when values change.
        private void OnValidate()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            UpdateYSortingOrder();
        }
#endif

        // Reacts to a spell: air pushes, water wets, fire burns, lightning/earth break it.
        public void ApplySpellHit(SpellData spell, Vector2 hitDir, float boostMultiplier)
        {
            if (spell == null || _isFalling || _hasFallen) return;
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();

            SpellAttributeFlags attrs = spell.GetEffectiveAttributes();
            float boost = Mathf.Clamp(boostMultiplier, 0.8f, 2.0f);
            Vector2 normDir = hitDir.sqrMagnitude > 0.0001f ? hitDir.normalized : Vector2.right;

            float safeMass = Mathf.Max(0.25f, mass);
            if ((attrs & SpellAttributeFlags.AirKnockback) != 0)
            {
                float pushSpeed = (Mathf.Max(12f, spell.knockbackForce) * boost) / safeMass;
                if (canBePushed)
                {
                    _knockbackVel += normDir * pushSpeed;
                }

                float dirSign = Mathf.Abs(normDir.x) > 0.05f ? -Mathf.Sign(normDir.x) : 1f;
                _swayVelocity += (dirSign * Mathf.Max(10f, spell.knockbackForce) * 32f * boost) / safeMass;
            }
            else
            {
                if (canBePushed)
                {
                    _knockbackVel += normDir * ((spell.knockbackForce * 0.45f * boost) / safeMass);
                }
                float dirSign = Mathf.Abs(normDir.x) > 0.05f ? -Mathf.Sign(normDir.x) : 1f;
                _swayVelocity += (dirSign * 45f) / safeMass;
            }

            if ((attrs & SpellAttributeFlags.WaterDrench) != 0)
            {
                _isBurning = false;
                _burnTimeRemaining = 0f;
                _wetLevel = Mathf.Clamp(_wetLevel + 0.42f * boost, 0f, 1.5f);
            }

            if ((attrs & SpellAttributeFlags.FireBurn) != 0 && (attrs & SpellAttributeFlags.WaterDrench) == 0)
            {
                if (_wetLevel > 0.25f)
                {
                    _wetLevel = Mathf.Max(0f, _wetLevel - 0.55f);
                }
                else if (isFlammable)
                {
                    _wetLevel = 0f;
                    EnsureRuntimeBurnTexture();
                    if (_runtimeTex != null)
                    {
                        _isBurning = true;
                        _burnTimeRemaining = Mathf.Max(_burnTimeRemaining, Mathf.Max(3.5f, spell.burnDuration) * boost);
                        SeedInitialFirePixels();
                        AudioManager.Instance.PlaySfx("env_ignite", 0.7f, 0.08f);
                    }
                }
            }

            bool isLightning = (attrs & SpellAttributeFlags.LightningShock) != 0;
            bool isEarth = (attrs & SpellAttributeFlags.EarthHeavy) != 0;
            bool isAir = (attrs & SpellAttributeFlags.AirKnockback) != 0;
            if (isShatterable && (isLightning || isEarth || (fallOnDestroy && isAir)))
            {
                float wetLightningBonus = isLightning ? (1f + _wetLevel * 1.75f) : 1f;
                float mult = isEarth ? 1.4f : (isLightning ? 1.4f * wetLightningBonus : 0.65f);
                float shatterDamage = spell.baseDamage * boost * mult;
                durability -= shatterDamage;

                if (durability <= 0f)
                {
                    AudioManager.Instance.PlaySfx("env_rock_crack", 0.85f, 0.08f);
                    if (fallOnDestroy && !isLightning)
                    {
                        BeginTreeFall(normDir);
                        return;
                    }

                    PixelShatterVfx.Spawn(_sr, normDir, isLightning);
                    Destroy(gameObject);
                    return;
                }
                AudioManager.Instance.PlaySfx("env_rock_crack", 0.55f, 0.1f);
            }
            else if (isAir)
            {
                AudioManager.Instance.PlaySfx("env_bush_rustle", 0.65f, 0.1f);
            }

            spell.OnCustomHit(gameObject, normDir, boost);
        }

        // Starts the tree falling (frame animation, or a simple tip-over).
        private void BeginTreeFall(Vector2 hitDir)
        {
            _isFalling = true;
            _isBurning = false;
            _fallTimer = 0f;
            _fallFrameIndex = 0;

            if (_animator != null) _animator.enabled = false;
            var col = GetComponent<Collider2D>();
            if (col != null) col.enabled = false;

            if (fallFrames != null && fallFrames.Length > 0 && _sr != null)
            {
                _sr.flipX = hitDir.x > 0.05f;
                transform.localRotation = Quaternion.identity;
                _sr.color = Color.white;
                _sr.sprite = fallFrames[0];
            }
            else
            {
                _procFallDir = hitDir.x >= 0f ? -1f : 1f;
                _procFallAngle = _swayAngle;
                _procFallSpeed = 40f;
                _procFadeTimer = 0f;
            }
        }

        // Every frame: sliding (can hit enemies), sway back, drying, and burning.
        private void Update()
        {
            if (_hasFallen) return;

            float dt = Time.deltaTime;
            if (_isFalling)
            {
                UpdateTreeFall(dt);
                return;
            }

            // 1. Sliding knockback physics for thrown rocks / movable props (non-alloc collision against ANY enemy!)
            if (canBePushed && _knockbackVel.sqrMagnitude > 0.01f)
            {
                transform.position += (Vector3)(_knockbackVel * dt);
                UpdateYSortingOrder();

                if (_knockbackVel.sqrMagnitude > 6.0f)
                {
                    int hitCount = Physics2D.OverlapCircle(transform.position, 0.45f, ThrownPropContactFilter, HitColliderBuffer);
                    for (int i = 0; i < hitCount; i++)
                    {
                        Collider2D col = HitColliderBuffer[i];
                        if (col == null || col.gameObject == gameObject) continue;

                        if (col.TryGetComponent(out Enemy2D enemy) && enemy.IsAlive)
                        {
                            float speed = _knockbackVel.magnitude;
                            Vector2 impactDir = _knockbackVel / Mathf.Max(0.001f, speed);
                            if (enemy.TakeImpactDamage(18f * mass, impactDir, speed * 0.85f * mass))
                            {
                                AudioManager.Instance.PlaySfx("env_rock_crack", 0.7f, 0.08f);
                                _knockbackVel *= 0.38f;
                                break;
                            }
                        }
                    }
                }

                _knockbackVel = Vector2.Lerp(_knockbackVel, Vector2.zero, dt * 6.5f);
            }

            // 2. Spring sway recovery
            if (Mathf.Abs(_swayAngle) > 0.01f || Mathf.Abs(_swayVelocity) > 0.01f)
            {
                _swayVelocity += (-_swayAngle * 180f - _swayVelocity * 10f) * dt;
                _swayAngle = Mathf.Clamp(_swayAngle + _swayVelocity * dt, -28f, 28f);
                transform.localRotation = Quaternion.Euler(0f, 0f, _swayAngle);
            }
            else if (_swayAngle != 0f)
            {
                _swayAngle = 0f;
                transform.localRotation = Quaternion.identity;
            }

            // 3. Gradual drying of Wetness & bluish tint
            if (_wetLevel > 0f)
            {
                _wetLevel = Mathf.Max(0f, _wetLevel - dt * 0.07f);
                if (_sr != null)
                {
                    float blueBlend = Mathf.Clamp01(_wetLevel) * 0.65f;
                    _sr.color = Color.Lerp(Color.white, new Color(0.35f, 0.68f, 1f, 1f), blueBlend);
                }
            }
            else if (_sr != null && _sr.color != Color.white)
            {
                _sr.color = Color.white;
            }

            // 4. Optimized Color32 pixel-by-pixel burning simulation
            if (_isBurning)
            {
                _burnTimeRemaining -= dt;
                if (_burnTimeRemaining <= 0f)
                {
                    _isBurning = false;
                }

                _pixelStepTimer -= dt;
                if (_pixelStepTimer <= 0f)
                {
                    _pixelStepTimer = 0.08f;
                    StepPixelBurn();
                }
            }
        }

        // Plays the fall, then leaves a stump or removes the tree.
        private void UpdateTreeFall(float dt)
        {
            if (fallFrames != null && fallFrames.Length > 0 && _sr != null)
            {
                _fallTimer += dt;
                float frameDur = 1f / Mathf.Max(4f, fallFps);
                int idx = Mathf.FloorToInt(_fallTimer / frameDur);
                if (idx >= fallFrames.Length)
                {
                    _isFalling = false;
                    _hasFallen = true;
                    if (leaveStumpAfterFall && stumpPrefab != null)
                    {
                        Instantiate(stumpPrefab, transform.position, Quaternion.identity, transform.parent);
                        Destroy(gameObject);
                    }
                    else if (leaveStumpAfterFall)
                    {
                        _sr.sprite = fallFrames[fallFrames.Length - 1];
                        _sr.sortingOrder = -9000;
                    }
                    else
                    {
                        Destroy(gameObject);
                    }
                    return;
                }

                if (idx != _fallFrameIndex)
                {
                    _fallFrameIndex = idx;
                    _sr.sprite = fallFrames[idx];
                }
                return;
            }

            if (Mathf.Abs(_procFallAngle) < 88f)
            {
                _procFallSpeed += 420f * dt;
                _procFallAngle += _procFallDir * _procFallSpeed * dt;
                if (Mathf.Abs(_procFallAngle) >= 88f)
                {
                    _procFallAngle = _procFallDir * 88f;
                }
                transform.localRotation = Quaternion.Euler(0f, 0f, _procFallAngle);
            }
            else
            {
                _procFadeTimer += dt;
                float alpha = 1f - Mathf.Clamp01(_procFadeTimer / 0.45f);
                if (_sr != null)
                {
                    Color c = _sr.color;
                    _sr.color = new Color(c.r, c.g, c.b, alpha);
                }
                if (_procFadeTimer >= 0.45f)
                {
                    if (leaveStumpAfterFall && stumpPrefab != null)
                    {
                        Instantiate(stumpPrefab, transform.position, Quaternion.identity, transform.parent);
                    }
                    Destroy(gameObject);
                }
            }
        }

        // Copies the sprite into an editable texture so pixels can burn.
        private void EnsureRuntimeBurnTexture()
        {
            if (_runtimeTex != null || _sr == null || _sr.sprite == null) return;

            if (_animator != null && _animator.enabled)
            {
                _animator.enabled = false;
            }

            Sprite s = _sr.sprite;
            Texture2D srcTex = s.texture;
            if (srcTex == null || !srcTex.isReadable) return;

            Rect r = s.rect;
            _texW = Mathf.RoundToInt(r.width);
            _texH = Mathf.RoundToInt(r.height);
            int rx = Mathf.RoundToInt(r.x);
            int ry = Mathf.RoundToInt(r.y);

            Color[] subPixels = srcTex.GetPixels(rx, ry, _texW, _texH);
            int total = subPixels.Length;
            _originalPixels = new Color32[total];
            _workingPixels = new Color32[total];
            _pixelBurnStage = new float[total];

            for (int i = 0; i < total; i++)
            {
                Color32 c32 = subPixels[i];
                _originalPixels[i] = c32;
                _workingPixels[i] = c32;
            }

            _burnMinX = _texW;
            _burnMaxX = -1;
            _burnMinY = _texH;
            _burnMaxY = -1;

            _runtimeTex = new Texture2D(_texW, _texH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _runtimeTex.SetPixels32(_workingPixels);
            _runtimeTex.Apply(updateMipmaps: false);

            Vector2 normalizedPivot = new Vector2(s.pivot.x / r.width, s.pivot.y / r.height);
            _runtimeSprite = Sprite.Create(_runtimeTex, new Rect(0, 0, _texW, _texH), normalizedPivot, s.pixelsPerUnit);
            _sr.sprite = _runtimeSprite;
        }

        // Sets a few random pixels on fire to start the burn.
        private void SeedInitialFirePixels()
        {
            if (_pixelBurnStage == null) return;

            int ignited = 0;
            for (int attempt = 0; attempt < 60 && ignited < 6; attempt++)
            {
                int idx = Random.Range(0, _pixelBurnStage.Length);
                if (_originalPixels[idx].a > 25 && _pixelBurnStage[idx] <= 0.01f)
                {
                    _pixelBurnStage[idx] = 0.08f;
                    ExpandActiveBurnBounds(idx % _texW, idx / _texW);
                    ignited++;
                }
            }
        }

        // Grows the area that has burning pixels (so we only check that area).
        private void ExpandActiveBurnBounds(int x, int y)
        {
            if (x < _burnMinX) _burnMinX = x;
            if (x > _burnMaxX) _burnMaxX = x;
            if (y < _burnMinY) _burnMinY = y;
            if (y > _burnMaxY) _burnMaxY = y;
        }

        // Burns pixels step by step (orange, red, black, gone) and spreads fire. Destroys the object when all burned.
        private void StepPixelBurn()
        {
            if (_runtimeTex == null || _pixelBurnStage == null || _burnMaxX < _burnMinX) return;

            int minX = Mathf.Max(0, _burnMinX);
            int maxX = Mathf.Min(_texW - 1, _burnMaxX);
            int minY = Mathf.Max(0, _burnMinY);
            int maxY = Mathf.Min(_texH - 1, _burnMaxY);
            bool anyDirty = false;

            for (int y = minY; y <= maxY; y++)
            {
                int rowOffset = y * _texW;
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = rowOffset + x;
                    Color32 orig = _originalPixels[idx];
                    if (orig.a <= 12) continue;

                    float stage = _pixelBurnStage[idx];
                    if (stage <= 0f) continue;

                    if (stage < 1f)
                    {
                        stage += Random.Range(0.045f, 0.11f);
                        _pixelBurnStage[idx] = stage;
                        anyDirty = true;

                        TrySpreadToNeighbor(x + 1, y, 0.30f);
                        TrySpreadToNeighbor(x - 1, y, 0.30f);
                        TrySpreadToNeighbor(x, y + 1, 0.48f);
                        TrySpreadToNeighbor(x, y - 1, 0.18f);
                    }

                    if (stage < 0.35f)
                    {
                        float t = (stage / 0.35f) * 0.85f;
                        _workingPixels[idx] = Color32.Lerp(orig, new Color32(255, 166, 38, orig.a), t);
                    }
                    else if (stage < 0.68f)
                    {
                        float t = (stage - 0.35f) / 0.33f;
                        _workingPixels[idx] = Color32.Lerp(
                            new Color32(255, 166, 38, orig.a),
                            new Color32(209, 41, 20, orig.a),
                            t);
                    }
                    else if (stage < 0.94f)
                    {
                        float t = (stage - 0.68f) / 0.26f;
                        _workingPixels[idx] = Color32.Lerp(
                            new Color32(209, 41, 20, orig.a),
                            new Color32(36, 28, 26, orig.a),
                            t);
                    }
                    else
                    {
                        _workingPixels[idx] = new Color32(0, 0, 0, 0);
                    }
                }
            }

            if (!anyDirty) return;

            _runtimeTex.SetPixels32(_workingPixels);
            _runtimeTex.Apply(updateMipmaps: false);

            int remainingOpaquePixels = 0;
            for (int i = 0; i < _workingPixels.Length; i++)
            {
                if (_workingPixels[i].a > 12)
                {
                    remainingOpaquePixels++;
                    if (remainingOpaquePixels > 3) break;
                }
            }

            if (remainingOpaquePixels <= 3)
            {
                Destroy(gameObject);
            }
        }

        // Maybe sets a nearby pixel on fire.
        private void TrySpreadToNeighbor(int nx, int ny, float chance)
        {
            if (nx < 0 || nx >= _texW || ny < 0 || ny >= _texH) return;
            int nIdx = ny * _texW + nx;
            if (_originalPixels[nIdx].a > 25 && _pixelBurnStage[nIdx] <= 0f && Random.value < chance)
            {
                _pixelBurnStage[nIdx] = 0.05f;
                ExpandActiveBurnBounds(nx, ny);
            }
        }
    }

    /// <summary>
    /// Pooled flying pixel-art shards using cached sub-sprites from <see cref="ProceduralSpriteCache.GetShatterShards"/>.
    /// Zero Sprite.Create leaks and zero per-shatter GameObject allocations.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class PixelShatterVfx : MonoBehaviour, IPoolable
    {
        private const string ShardPoolKey = "PixelShatterShard";

        private SpriteRenderer _sr;
        private Vector2 _vel;
        private float _zHeight;
        private float _zVel;
        private float _spinSpeed;
        private float _elapsed;
        private float _lifetime;
        private Color _initialTint;

        // Breaks a sprite into small pieces that fly away.
        public static void Spawn(SpriteRenderer sourceRenderer, Vector2 hitDir, bool isElectric)
        {
            if (sourceRenderer == null || sourceRenderer.sprite == null) return;

            ShatterShardSlice[] slices = ProceduralSpriteCache.GetShatterShards(sourceRenderer.sprite);
            if (slices == null || slices.Length == 0) return;

            PoolService pool = PoolService.Instance;
            if (pool == null) return;

            Vector3 basePos = sourceRenderer.transform.position;
            Vector3 scale = sourceRenderer.transform.lossyScale;
            int sortOrder = sourceRenderer.sortingOrder + 2;
            Color tint = isElectric ? new Color(0.75f, 0.96f, 1f, 1f) : Color.white;

            for (int i = 0; i < slices.Length; i++)
            {
                ShatterShardSlice slice = slices[i];
                Vector2 localOffset = slice.LocalUnitOffset;
                Vector3 spawnPos = basePos + new Vector3(localOffset.x * scale.x, localOffset.y * scale.y, 0f);

                PixelShatterVfx shard = pool.SpawnFactory(ShardPoolKey, CreateTemplate, spawnPos, Quaternion.identity);
                if (shard == null) continue;

                shard.transform.localScale = scale;
                shard._sr.sprite = slice.Sprite;
                shard._sr.sortingOrder = sortOrder;
                shard._sr.color = tint;

                Vector2 scatter = (localOffset.normalized + Random.insideUnitCircle * 0.75f + hitDir * 0.65f).normalized;
                shard._vel = scatter * Random.Range(2.2f, 5.2f);
                shard._zHeight = Mathf.Max(0.05f, localOffset.y);
                shard._zVel = Random.Range(2.5f, 5.0f);
                shard._spinSpeed = Random.Range(-540f, 540f);
                shard._lifetime = Random.Range(0.55f, 0.9f);
                shard._elapsed = 0f;
                shard._initialTint = tint;
            }
        }

        // Builds a new shard object when the pool is empty.
        private static PixelShatterVfx CreateTemplate()
        {
            var go = new GameObject("PixelShard");
            var sr = go.AddComponent<SpriteRenderer>();
            var vfx = go.AddComponent<PixelShatterVfx>();
            vfx._sr = sr;
            return vfx;
        }

        // Caches the sprite renderer.
        private void Awake()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        }

        // Resets the timer when taken from the pool.
        public void OnSpawnedFromPool()
        {
            _elapsed = 0f;
        }

        // Clears the sprite when going back to the pool.
        public void OnReturnedToPool()
        {
            if (_sr != null) _sr.sprite = null;
        }

        // Moves, bounces, spins and fades the shard, then returns it to the pool.
        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= _lifetime)
            {
                PoolService.ReturnOrDestroy(gameObject);
                return;
            }

            _zVel -= 14f * dt;
            _zHeight += _zVel * dt;
            if (_zHeight < 0f)
            {
                _zHeight = 0f;
                _zVel = -_zVel * 0.45f;
                _vel *= 0.65f;
            }

            transform.position += new Vector3(_vel.x * dt, (_vel.y + _zVel * 0.35f) * dt, 0f);
            transform.Rotate(0f, 0f, _spinSpeed * dt);

            if (_sr != null)
            {
                float alpha = 1f - Mathf.Clamp01((_elapsed - _lifetime * 0.5f) / (_lifetime * 0.5f));
                _sr.color = new Color(_initialTint.r, _initialTint.g, _initialTint.b, alpha);
            }
        }
    }
}
