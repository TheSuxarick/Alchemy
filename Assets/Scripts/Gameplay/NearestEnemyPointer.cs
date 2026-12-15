using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Orbiting pixel-art pointer around the player that points toward the nearest remaining enemy
    /// whenever 5 or fewer enemies are left in the current wave.
    /// </summary>
    public sealed class NearestEnemyPointer : MonoBehaviour
    {
        private const string PointerResourcePath = "UI/enemy_pointer";
        private const int MaxRemainingEnemiesToShow = 5;

        [SerializeField] private float orbitRadius = 1.35f;
        [SerializeField] private float pulseAmplitude = 0.12f;
        [SerializeField] private float pulseSpeed = 5.5f;

        private PlayerController2D _player;
        private WaveManager2D _waves;
        private SpriteRenderer _sr;

        // Gives the pointer the player and wave manager to follow.
        public void Initialize(PlayerController2D player, WaveManager2D waves)
        {
            _player = player;
            _waves = waves;
            EnsureSpriteRenderer();
        }

        // Creates the sprite renderer and loads the arrow sprite.
        private void EnsureSpriteRenderer()
        {
            if (_sr != null) return;
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();

            Sprite sp = Resources.Load<Sprite>(PointerResourcePath);
            if (sp == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(PointerResourcePath);
                if (tex != null)
                {
                    sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f);
                    sp.hideFlags = HideFlags.HideAndDontSave;
                }
            }

            _sr.sprite = sp;
            _sr.sortingOrder = 25;
            _sr.enabled = false;
        }

        // Places the arrow around the player, pointing at the nearest enemy (only when few enemies are left).
        private void LateUpdate()
        {
            if (_sr == null) EnsureSpriteRenderer();
            if (_sr == null || _sr.sprite == null) return;

            if (_player == null || _waves == null || _player.IsDead || TimeScaleService.IsMenuPaused)
            {
                _sr.enabled = false;
                return;
            }

            int remaining = _waves.ActiveEnemyCount;
            if (remaining <= 0 || remaining > MaxRemainingEnemiesToShow)
            {
                _sr.enabled = false;
                return;
            }

            Vector2 playerPos = _player.transform.position;
            Enemy2D nearest = _waves.GetNearestActiveEnemy(playerPos);
            if (nearest == null)
            {
                _sr.enabled = false;
                return;
            }

            Vector2 toEnemy = (Vector2)nearest.transform.position - playerPos;
            if (toEnemy.sqrMagnitude < 0.0001f)
            {
                _sr.enabled = false;
                return;
            }

            Vector2 dir = toEnemy.normalized;
            float bob = Mathf.Sin(Time.time * pulseSpeed) * pulseAmplitude;
            transform.position = (Vector3)(playerPos + dir * (orbitRadius + bob));
            float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            _sr.enabled = true;
        }
    }
}
