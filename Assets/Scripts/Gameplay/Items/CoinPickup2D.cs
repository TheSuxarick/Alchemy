using Alchemy.Audio;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Pooled golden coin dropped by enemies. Pops out in a small arc, lands, bobs and spins (Sprout Lands emoji-sheet coin),
    /// gets magnetised toward the player and adds to <see cref="PlayerInventory.Coins"/> on pickup.
    /// </summary>
    public sealed class CoinPickup2D : MonoBehaviour, IPoolable
    {
        private const string PoolKey = "CoinPickup2D";
        private const string CoinItemResource = "Items/Coin";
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _coinItem = null;
            _coinItemSearched = false;
            _coinSprite = null;
        }

        /// <summary>Spawns <paramref name="count"/> coins that pop out of <paramref name="origin"/>.</summary>
        public static void SpawnBurst(Vector3 origin, int count)
        {
            PoolService pool = PoolService.Instance;
            Sprite sprite = GetCoinSprite();
            if (pool == null || sprite == null) return;

            for (int i = 0; i < count; i++)
            {
                CoinPickup2D coin = pool.SpawnFactory(PoolKey, CreateInstance, origin, Quaternion.identity);
                if (coin == null) continue;
                coin.Launch(origin, sprite);
            }
        }

        private static Sprite GetCoinSprite()
        {
            if (_coinSprite != null) return _coinSprite;

            ItemData item = CoinItem;
            if (item == null || !item.HasIcon) return null;

            Texture2D tex = item.iconSheet;
            RectInt r = item.iconRect;
            var rect = new Rect(r.x, tex.height - r.y - r.height, r.width, r.height);
            _coinSprite = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), PixelsPerUnit);
            _coinSprite.name = "CoinSprite";
            return _coinSprite;
        }

        private static CoinPickup2D CreateInstance()
        {
            var go = new GameObject("CoinPickup");
            var coin = go.AddComponent<CoinPickup2D>();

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

        private void Launch(Vector3 origin, Sprite sprite)
        {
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

        public void OnSpawnedFromPool()
        {
            _age = 0f;
        }

        public void OnReturnedToPool()
        {
            if (_visualSr != null) _visualSr.sprite = null;
            _player = null;
        }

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

        private void Collect()
        {
            GameplayContext ctx = GameplayContext.Current;
            if (ctx != null && ctx.Inventory != null)
            {
                ctx.Inventory.AddCoins(1);
            }

            PvfxVfxLibrary lib = PvfxVfxLibrary.Instance;
            if (lib != null && lib.coinPickup != null && lib.coinPickup.Length > 0)
            {
                SpellImpactVfx.Spawn(transform.position + new Vector3(0f, _height, 0f), lib.coinPickup, 22f, 1.4f);
            }

            AudioManager.Instance.PlaySfx("ui_click", 0.55f, 0.12f);
            PoolService.ReturnOrDestroy(gameObject);
        }

        private void ApplyVisual()
        {
            transform.position = new Vector3(_ground.x, _ground.y, 0f);

            // Spin: squash the sprite horizontally like a coin turning on its edge.
            float spin = Mathf.Max(0.18f, Mathf.Abs(Mathf.Cos(_age * SpinRate + _spinPhase)));
            _visual.localPosition = new Vector3(0f, _height + 0.1f, 0f);
            _visual.localScale = new Vector3(spin, 1f, 1f);

            float shadowScale = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(_height / 1.2f));
            _shadow.localScale = new Vector3(0.34f * shadowScale, 0.12f * shadowScale, 1f);

            // Blink before despawning.
            bool blinkPhase = _age > Lifetime - BlinkTime && Mathf.FloorToInt(_age * 8f) % 2 == 0;
            _visualSr.enabled = !blinkPhase;
        }
    }
}
