using System;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Base class for all living entities on the map (Player, Enemies, etc.).
    /// Provides shared health, mass, change notifications, and zero-GC floating overhead popups via <see cref="FloatingPopupBus"/>.
    /// </summary>
    public abstract class LivingEntity2D : MonoBehaviour
    {
        [Header("Living Entity Base")]
        public float maxHealth = 100f;
        public float currentHealth = 100f;
        public float mass = 1.0f;
        public float headPopupOffsetY = 0.68f;

        public bool IsAlive => currentHealth > 0f;
        public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;

        /// <summary>Invoked whenever health changes: (currentHealth, maxHealth).</summary>
        public event Action<float, float> HealthChanged;

        // Sets health (kept between 0 and max) and fires HealthChanged if it changed.
        public void SetHealth(float value)
        {
            float clamped = Mathf.Clamp(value, 0f, Mathf.Max(1f, maxHealth));
            if (!Mathf.Approximately(currentHealth, clamped))
            {
                currentHealth = clamped;
                NotifyHealthChanged();
            }
        }

        // Adds health.
        public void Heal(float amount)
        {
            if (amount <= 0f) return;
            SetHealth(currentHealth + amount);
        }

        // Tells listeners (like health bars) that health changed.
        protected void NotifyHealthChanged()
        {
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }

        // Shows a floating damage number above the head.
        public void SpawnDamagePopup(float damage, Color color, bool isCritOrBoosted = false)
        {
            Vector3 worldPos = transform.position + new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f), headPopupOffsetY, 0f);
            FloatingPopupBus.SpawnDamage(worldPos, damage, color, isCritOrBoosted);
        }

        // Shows floating text above the head.
        public void SpawnHeadPopup(string text, Color color, int fontSize = 14)
        {
            Vector3 worldPos = transform.position + new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f), headPopupOffsetY, 0f);
            FloatingPopupBus.Spawn(worldPos, text, color, fontSize);
        }
    }
}
