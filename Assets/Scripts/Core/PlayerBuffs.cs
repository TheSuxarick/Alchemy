using System;
using System.Collections.Generic;
using UnityEngine;

namespace Alchemy.Core
{
    public enum BuffEffect
    {
        /// <summary>Flat bonus to maximum mana.</summary>
        MaxMana,
        /// <summary>Flat bonus to maximum health.</summary>
        MaxHealth,
        /// <summary>Additive bonus to the coin drop chance (0.15 = +15 percentage points).</summary>
        CoinDropChance,
        /// <summary>Fractional reduction of a spell's shot cost (0.2 = 20% cheaper). Empty spell id = all spells.</summary>
        SpellCost,
        /// <summary>Fractional boost to how fast spell heat cools (0.3 = 30% faster).</summary>
        HeatCooling,
        /// <summary>Fractional reduction of the first-shot-after-switch cost multiplier (0.8 = 80% cheaper).</summary>
        SwitchCost
    }

    /// <summary>
    /// Run-scoped stat modifiers gained from wave rewards. Lives in Core so both Gameplay and SpellDrawing
    /// can read it without a circular assembly reference. Consumers read the computed values on demand.
    /// </summary>
    public sealed class PlayerBuffs
    {
        private readonly Dictionary<string, float> _spellCostMultipliers = new Dictionary<string, float>();
        private float _allSpellsCostMultiplier = 1f;
        private float _heatCoolingBonus;
        private float _switchCostMultiplier = 1f;
        private readonly List<SavedBuff> _history = new List<SavedBuff>();

        public float MaxManaBonus { get; private set; }
        public float MaxHealthBonus { get; private set; }
        public float CoinDropChanceBonus { get; private set; }
        public float HeatCoolingMultiplier => 1f + _heatCoolingBonus;
        public float SwitchCostMultiplier => _switchCostMultiplier;
        public int AppliedCount { get; private set; }

        /// <summary>Every buff applied this run, in order, so a save can replay them.</summary>
        public IReadOnlyList<SavedBuff> History => _history;

        /// <summary>Raised after a buff is applied: (effect, amount, spellId).</summary>
        public event Action<BuffEffect, float, string> BuffApplied;

        public void Apply(BuffEffect effect, float amount, string spellId = null)
        {
            switch (effect)
            {
                case BuffEffect.MaxMana:
                    MaxManaBonus += amount;
                    break;
                case BuffEffect.MaxHealth:
                    MaxHealthBonus += amount;
                    break;
                case BuffEffect.CoinDropChance:
                    CoinDropChanceBonus += amount;
                    break;
                case BuffEffect.HeatCooling:
                    _heatCoolingBonus += amount;
                    break;
                case BuffEffect.SwitchCost:
                    _switchCostMultiplier = Mathf.Max(0f, _switchCostMultiplier * (1f - amount));
                    break;
                case BuffEffect.SpellCost:
                    ApplySpellCost(amount, spellId);
                    break;
            }

            AppliedCount++;
            _history.Add(new SavedBuff { effect = effect, amount = amount, spellId = spellId ?? "" });
            BuffApplied?.Invoke(effect, amount, spellId);
        }

        /// <summary>Total shot-cost multiplier for a spell (1 = no discount).</summary>
        public float SpellCostMultiplier(string spellId)
        {
            float result = _allSpellsCostMultiplier;
            if (!string.IsNullOrEmpty(spellId) && _spellCostMultipliers.TryGetValue(Normalize(spellId), out float perSpell))
            {
                result *= perSpell;
            }
            return result;
        }

        private void ApplySpellCost(float amount, string spellId)
        {
            float factor = Mathf.Max(0f, 1f - amount);
            if (string.IsNullOrWhiteSpace(spellId))
            {
                _allSpellsCostMultiplier *= factor;
                return;
            }

            string key = Normalize(spellId);
            _spellCostMultipliers.TryGetValue(key, out float current);
            if (current <= 0f) current = 1f;
            _spellCostMultipliers[key] = current * factor;
        }

        private static string Normalize(string id) => id.Trim().ToLowerInvariant();
    }
}
