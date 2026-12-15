using Alchemy.Audio;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public enum LootKind
    {
        Coin,
        ManaOrb
    }

    /// <summary>
    /// Pooled loot dropped by enemies. Pops out in a small arc, lands, bobs, gets magnetised toward the player
    /// and is collected on contact. Coins (Sprout Lands pixel coin) spin and add to <see cref="PlayerInventory.Coins"/>;
    /// mana orbs (Raven Fantasy blue orb) pulse and restore mana.
    /// </summary>
    public sealed class LootPickup2D : MonoBehaviour, IPoolable
    {
        /// <summary>Mana restored by one orb.</summary>
        public const float ManaOrbValue = 10f;

        private const string PoolKey = "LootPickup2D";
        private const string CoinItemResource = "Items/Coin";
        private const string ManaOrbItemResource = "Items/ManaOrb";
        private const float PixelsPerUnit = 64f;

        private const float Gravity = 22f;
        private const float PopSpeedMin = 4.5f;
        private const float PopSpeedMax = 6.5f;
        private const float ScatterSpeed = 2.2f;
        private const float MagnetDelay = 0.35f;
        private const float MagnetRadius = 2.6f;
        private const float MagnetAcceleration = 28f;
        private const float PickupRadius = 0.55f;
        private const float Lifetime = 14f;
        private const float BlinkTime = 3f;
        private const float SpinRate = 6.5f;

        private static ItemData _coinItem;
        private static bool _coinItemSearched;
        private static Sprite _coinSprite;
        private static ItemData _manaOrbItem;
        private static Sprite _manaOrbSprite;

        private LootKind _kind;
        private Transform _visual;
        private SpriteRenderer _visualSr;
        private Transform _shadow;

        private Vector2 _ground;
        private Vector2 _scatter;
        private float _height;
        private float _verticalSpeed;
        private float _age;
        private float _landedAt;
        private float _magnetSpeed;
        private bool _landed;
        private float _spinPhase;
        private Transform _player;

        /// <summary>The coin item definition (icon source for the HUD counter too).</summary>
        public static ItemData CoinItem
        {
            get
            {
                if (!_coinItemSearched)
                {
                    _coinItemSearched = true;
                    _coinItem = Resources.Load<ItemData>(CoinItemResource);
                }
                return _coinItem;
            }
        }

        // Clears cached items and sprites when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _coinItem = null;
            _coinItemSearched = false;
            _coinSprite = null;
            _manaOrbItem = null;
            _manaOrbSprite = null;
        }

        /// <summary>Spawns <paramref name="count"/> pickups of a kind that pop out of <paramref name="origin"/>.</summary>
        public static void SpawnBurst(Vector3 origin, int count, LootKind kind = LootKind.Coin)
        {
            PoolService pool = PoolService.Instance;
            Sprite sprite = GetSprite(kind);
            if (pool == null || sprite == null) return;

            for (int i = 0; i < count; i++)
            {
                LootPickup2D loot = pool.SpawnFactory(PoolKey, CreateInstance, origin, Quaternion.identity);
                if (loot == null) continue;
                loot.Launch(origin, sprite, kind);
            }
        }

        // Returns (and caches) the sprite for a coin or mana orb.
        private static Sprite GetSprite(LootKind kind)
        {
            if (kind == LootKind.ManaOrb)
            {
                if (_manaOrbSprite != null) return _manaOrbSprite;
                if (_manaOrbItem == null) _manaOrbItem = Resources.Load<ItemData>(ManaOrbItemResource);
                _manaOrbSprite = BuildSprite(_manaOrbItem, "ManaOrbSprite");
                return _manaOrbSprite;
            }

            if (_coinSprite != null) return _coinSprite;
            _coinSprite = BuildSprite(CoinItem, "CoinSprite");
            return _coinSprite;
        }

        // Cuts the item icon out of its sprite sheet.
        private static Sprite BuildSprite(ItemData item, string spriteName)
        {
            if (item == null || !item.HasIcon) return null;

            Texture2D tex = item.iconSheet;
            RectInt r = item.iconRect;
            var rect = new Rect(r.x, tex.height - r.y - r.height, r.width, r.height);
            Sprite sprite = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), PixelsPerUnit);
            sprite.name = spriteName;
            return sprite;
        }

        // Builds a new pickup object with a shadow and a visual.
        private static LootPickup2D CreateInstance()
        {
            var go = new GameObject("CoinPickup");
            var coin = go.AddComponent<LootPickup2D>();

            var shadowGo = new GameObject("Shadow");
            shadowGo.transform.SetParent(go.transform, false);
            var shadowSr = shadowGo.AddComponent<SpriteRenderer>();
            shadowSr.sprite = ProceduralSpriteCache.GetCircleSprite(32);
            shadowSr.color = new Color(0f, 0f, 0f, 0.28f);
            shadowSr.sortingOrder = 10;
            shadowGo.transform.localPosition = new Vector3(0f, -0.12f, 0f);
            shadowGo.transform.localScale = new Vector3(0.34f, 0.12f, 1f);
            coin._shadow = shadowGo.transform;

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(go.transform, false);
            coin._visualSr = visualGo.AddComponent<SpriteRenderer>();
            coin._visualSr.sortingOrder = 11;
            coin._visual = visualGo.transform;
            return coin;
        }

        // Starts the pop-out jump in a random direction.
        private void Launch(Vector3 origin, Sprite sprite, LootKind kind)
        {
            _kind = kind;
            _visualSr.sprite = sprite;
            _visualSr.enabled = true;

            _ground = origin;
            float angle = Random.value * Mathf.PI * 2f;
            _scatter = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(ScatterSpeed * 0.4f, ScatterSpeed);
            _height = 0.25f;
            _verticalSpeed = Random.Range(PopSpeedMin, PopSpeedMax);
            _age = 0f;
            _landedAt = 0f;
            _magnetSpeed = 0f;
            _landed = false;
            _spinPhase = Random.value * Mathf.PI * 2f;

            _player = GameplayContext.Current != null && GameplayContext.Current.Player != null
                ? GameplayContext.Current.Player.transform
                : null;

            ApplyVisual();
        }

        // Resets the age when reused from the pool.
        public void OnSpawnedFromPool()
        {
            _age = 0f;
        }

        // Clears references when going back to the pool.
        public void OnReturnedToPool()
        {
            if (_visualSr != null) _visualSr.sprite = null;
            _player = null;
        }

        // Moves the jump/bounce, handles despawn time and pickup.
        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (_age >= Lifetime)
            {
                PoolService.ReturnOrDestroy(gameObject);
                return;
            }

            if (!_landed)
            {
                _verticalSpeed -= Gravity * dt;
                _height += _verticalSpeed * dt;
                _ground += _scatter * dt;
                _scatter = Vector2.MoveTowards(_scatter, Vector2.zero, 4f * dt);

                if (_height <= 0f && _verticalSpeed < 0f)
                {
                    _height = 0f;
                    if (_verticalSpeed < -2.5f)
                    {
                        _verticalSpeed = -_verticalSpeed * 0.4f;
                    }
                    else
                    {
                        _landed = true;
                        _landedAt = _age;
                    }
                }
            }
            else
            {
                _height = 0.07f * (1f + Mathf.Sin(_age * 4f + _spinPhase));
            }

            TickPlayerInteraction(dt);
            ApplyVisual();
        }

        // Picks up when touching the player, or pulls toward the player when close.
        private void TickPlayerInteraction(float dt)
        {
            if (_player == null || !_landed) return;

            Vector2 playerPos = _player.position;
            float dist = Vector2.Distance(_ground, playerPos);

            if (dist <= PickupRadius)
            {
                Collect();
                return;
            }

            if (_age - _landedAt >= MagnetDelay && dist <= MagnetRadius)
            {
                _magnetSpeed += MagnetAcceleration * dt;
                _ground = Vector2.MoveTowards(_ground, playerPos, _magnetSpeed * dt);
            }
        }

        // Gives coins or mana, plays effect and sound, then removes the pickup.
        private void Collect()
        {
            GameplayContext ctx = GameplayContext.Current;
            PvfxVfxLibrary lib = PvfxVfxLibrary.Instance;
            Sprite[] sparkle = null;

            if (_kind == LootKind.ManaOrb)
            {
                if (ctx != null && ctx.SpellController != null)
                {
                    ctx.SpellController.RestoreMana(ManaOrbValue);
                }
                sparkle = lib != null ? lib.manaPickup : null;
            }
            else
            {
                if (ctx != null && ctx.Inventory != null)
                {
                    ctx.Inventory.AddCoins(1);
                }
                sparkle = lib != null ? lib.coinPickup : null;
            }

            if (sparkle != null && sparkle.Length > 0)
            {
                SpellImpactVfx.Spawn(transform.position + new Vector3(0f, _height, 0f), sparkle, 22f, 1.4f);
            }

            AudioManager.Instance.PlaySfx("ui_click", 0.55f, _kind == LootKind.ManaOrb ? -0.15f : 0.12f);
            PoolService.ReturnOrDestroy(gameObject);
        }

        // Updates position, spin/pulse, shadow size and blinking.
        private void ApplyVisual()
        {
            transform.position = new Vector3(_ground.x, _ground.y, 0f);

            _visual.localPosition = new Vector3(0f, _height + 0.1f, 0f);
            if (_kind == LootKind.ManaOrb)
            {
                // Orbs breathe instead of spinning.
                float pulse = 1f + 0.1f * Mathf.Sin(_age * 7f + _spinPhase);
                _visual.localScale = new Vector3(pulse, pulse, 1f);
            }
            else
            {
                // Spin: squash the sprite horizontally like a coin turning on its edge.
                float spin = Mathf.Max(0.18f, Mathf.Abs(Mathf.Cos(_age * SpinRate + _spinPhase)));
                _visual.localScale = new Vector3(spin, 1f, 1f);
            }

            float shadowScale = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(_height / 1.2f));
            _shadow.localScale = new Vector3(0.34f * shadowScale, 0.12f * shadowScale, 1f);

            // Blink before despawning.
            bool blinkPhase = _age > Lifetime - BlinkTime && Mathf.FloorToInt(_age * 8f) % 2 == 0;
            _visualSr.enabled = !blinkPhase;
        }
    }
}
