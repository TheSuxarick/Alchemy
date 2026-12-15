using System;
using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Unified target contract for anything that reacts to player spells (enemies, trees, rocks, bushes).
    /// Replaces chained GetComponent checks in <see cref="SpellProjectile2D"/>.
    /// </summary>
    public interface ISpellTarget
    {
        // Called when a player spell hits this object.
        void ApplySpellHit(SpellData spell, Vector2 hitDirection, float boostMultiplier);
    }

    /// <summary>
    /// Unified damageable entity contract (Player, Slimes, Elemental Mages, Minotaur Boss).
    /// Allows physical hazards (such as rocks thrown by Air spells) to hit any enemy type uniformly.
    /// </summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        // Deals damage with a push. Returns true if the hit was applied.
        bool TakeImpactDamage(float damage, Vector2 hitDirection, float knockbackSpeed);
    }

    /// <summary>
    /// Shared elemental status engine (stacking Wetness, Fire drying & DoT Burn, Lightning Stun & Wet synergy).
    /// Eliminates duplicated and inconsistent status logic across Slime, Mage, and Boss scripts.
    /// </summary>
    [Serializable]
    public struct ElementalStatusState
    {
        public const float MaxWetLevel = 1.5f;

        public float WetLevel;
        public float BurnTimeRemaining;
        public float BurnTickTimer;
        public float StunTimeRemaining;

        public bool IsWet => WetLevel > 0.05f;
        public bool IsBurning => BurnTimeRemaining > 0f;
        public bool IsStunned => StunTimeRemaining > 0f;

        // Clears all status effects.
        public void Reset()
        {
            WetLevel = 0f;
            BurnTimeRemaining = 0f;
            BurnTickTimer = 0f;
            StunTimeRemaining = 0f;
        }

        /// <summary>
        /// Advances timers and outputs pending burn damage if a burn tick elapsed this frame.
        /// </summary>
        public bool Tick(float dt, float burnDamagePerTick, float burnTickInterval, float wetDryRate, out float burnDamageToApply)
        {
            burnDamageToApply = 0f;

            if (StunTimeRemaining > 0f)
            {
                StunTimeRemaining = Mathf.Max(0f, StunTimeRemaining - dt);
            }

            if (WetLevel > 0f)
            {
                WetLevel = Mathf.Max(0f, WetLevel - dt * wetDryRate);
            }

            if (BurnTimeRemaining > 0f)
            {
                BurnTimeRemaining = Mathf.Max(0f, BurnTimeRemaining - dt);
                BurnTickTimer -= dt;
                if (BurnTickTimer <= 0f)
                {
                    BurnTickTimer = Mathf.Max(0.2f, burnTickInterval);
                    burnDamageToApply = burnDamagePerTick;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Applies Water / Fire / Lightning status interactions and returns the Lightning damage/stun multiplier from Wetness.
        /// </summary>
        public float ApplySpellAttributes(
            SpellAttributeFlags attrs,
            SpellData spell,
            float boost,
            bool canBeStunned,
            out bool newlyIgnited)
        {
            newlyIgnited = false;
            bool hasWater = (attrs & SpellAttributeFlags.WaterDrench) != 0;
            bool hasFire = (attrs & SpellAttributeFlags.FireBurn) != 0;
            bool hasLightning = (attrs & SpellAttributeFlags.LightningShock) != 0;

            // 1. Water extinguishes burn and stacks Wetness (0..1.5)
            if (hasWater)
            {
                BurnTimeRemaining = 0f;
                WetLevel = Mathf.Clamp(WetLevel + 0.48f * boost, 0f, MaxWetLevel);
            }

            // 2. Fire dries Wetness first; once dry, ignites target
            if (hasFire && !hasWater)
            {
                if (WetLevel > 0.25f)
                {
                    WetLevel = Mathf.Max(0f, WetLevel - 0.60f);
                }
                else
                {
                    bool wasBurning = BurnTimeRemaining > 0f;
                    WetLevel = 0f;
                    float dur = spell != null ? Mathf.Max(3.0f, spell.burnDuration) : 3.5f;
                    BurnTimeRemaining = Mathf.Max(BurnTimeRemaining, dur * boost);
                    if (!wasBurning)
                    {
                        BurnTickTimer = 0.45f;
                        newlyIgnited = true;
                    }
                }
            }

            // 3. Wetness amplifies Lightning damage & stun duration
            float wetLightningMult = hasLightning ? (1f + WetLevel * 1.25f) : 1f;
            if (hasLightning && canBeStunned)
            {
                float baseStun = spell != null ? Mathf.Max(0.8f, spell.stunDuration) : 0.8f;
                StunTimeRemaining = Mathf.Max(StunTimeRemaining, baseStun * boost * Mathf.Min(1.8f, wetLightningMult));
            }

            return wetLightningMult;
        }

        // Returns how much to slow movement when wet (1 = normal speed).
        public float GetMovementSpeedMultiplier(float maxSlowFactor = 0.45f)
        {
            if (WetLevel <= 0.05f) return 1f;
            return Mathf.Lerp(1f, 1f - maxSlowFactor, Mathf.Clamp01(WetLevel));
        }

        // Returns the sprite color for the current status (stun flash, burn flicker, wet blue).
        public Color EvaluateStatusTint(Color baseColor, float time)
        {
            if (StunTimeRemaining > 0f)
            {
                float flash = Mathf.PingPong(time * 14f, 1f);
                return Color.Lerp(baseColor, new Color(0.95f, 0.95f, 0.42f, baseColor.a), flash * 0.85f);
            }

            if (BurnTimeRemaining > 0f)
            {
                float flicker = 0.55f + Mathf.Sin(time * 18f) * 0.22f;
                return Color.Lerp(baseColor, new Color(1f, 0.45f, 0.15f, baseColor.a), flicker);
            }

            if (WetLevel > 0.02f)
            {
                float wetBlend = Mathf.Clamp01(WetLevel) * 0.68f;
                return Color.Lerp(baseColor, new Color(0.32f, 0.66f, 1f, baseColor.a), wetBlend);
            }

            return baseColor;
        }
    }
}
