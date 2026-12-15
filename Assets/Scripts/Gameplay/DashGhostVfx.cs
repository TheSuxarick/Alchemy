using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Pooled translucent player dash afterimage. Replaces per-dash GameObject creation and Destroy() calls.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class DashGhostVfx : MonoBehaviour, IPoolable
    {
        private const string PoolKey = "DashGhostVfx";
        private const float DefaultDuration = 0.18f;

        private SpriteRenderer _sr;
        private Color _baseTint;
        private float _elapsed;
        private float _duration;

        // Shows a fading copy of the player sprite at the given spot (taken from the pool).
        public static void Spawn(Vector3 position, Vector3 scale, Sprite sprite, bool flipX, int sortingOrder, Color tint)
        {
            if (sprite == null) return;

            PoolService pool = PoolService.Instance;
            if (pool == null) return;

            DashGhostVfx ghost = pool.SpawnFactory(PoolKey, CreateInstance, position, Quaternion.identity);
            if (ghost == null) return;

            ghost.transform.localScale = scale;
            ghost._sr.sprite = sprite;
            ghost._sr.flipX = flipX;
            ghost._sr.sortingOrder = sortingOrder;
            ghost._baseTint = new Color(tint.r, tint.g, tint.b, 0.55f);
            ghost._sr.color = ghost._baseTint;
            ghost._elapsed = 0f;
            ghost._duration = DefaultDuration;
        }

        // Builds a new ghost object when the pool is empty.
        private static DashGhostVfx CreateInstance()
        {
            var go = new GameObject("DashGhost");
            var sr = go.AddComponent<SpriteRenderer>();
            var vfx = go.AddComponent<DashGhostVfx>();
            vfx._sr = sr;
            return vfx;
        }

        // Caches the sprite renderer.
        private void Awake()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        }

        // Resets the fade timer when reused from the pool.
        public void OnSpawnedFromPool()
        {
            _elapsed = 0f;
        }

        // Clears the sprite when going back to the pool.
        public void OnReturnedToPool()
        {
            if (_sr != null) _sr.sprite = null;
        }

        // Fades the ghost out and returns it to the pool when done.
        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                PoolService.ReturnOrDestroy(gameObject);
                return;
            }

            float alpha = _baseTint.a * (1f - _elapsed / _duration);
            _sr.color = new Color(_baseTint.r, _baseTint.g, _baseTint.b, alpha);
        }
    }
}
