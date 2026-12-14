using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public enum BuffRarity
    {
        Common,
        Uncommon,
        Rare
    }

    /// <summary>
    /// A wave-reward blessing. Assets live in Resources/Buffs and are offered three at a time after each wave.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBuff", menuName = "Alchemy/Buff Data", order = 3)]
    public sealed class BuffData : ScriptableObject
    {
        [Header("Identity")]
        public string buffId = "buff";
        public string displayName = "Buff";
        [TextArea(1, 3)]
        public string description = "";
        public BuffRarity rarity = BuffRarity.Common;
        public Color accentColor = new Color(0.9f, 0.76f, 0.23f, 1f);

        [Header("Effect")]
        public BuffEffect effect = BuffEffect.MaxMana;
        [Tooltip("MaxMana/MaxHealth: flat amount. CoinDropChance/SpellCost/HeatCooling/SwitchCost: fraction (0.2 = 20%).")]
        public float amount = 25f;
        [Tooltip("SpellCost only: spell id the discount applies to. Empty = all spells.")]
        public string spellId = "";

        [Header("Icon")]
        public Texture2D iconTexture;
        [Tooltip("Icon rectangle in texture pixels, measured from the TOP-left corner.")]
        public RectInt iconRect = new RectInt(0, 0, 32, 32);

        public bool HasIcon => iconTexture != null && iconRect.width > 0 && iconRect.height > 0;

        /// <summary>UV rect for a RawImage (bottom-up).</summary>
        public Rect IconUv
        {
            get
            {
                if (iconTexture == null) return new Rect(0f, 0f, 1f, 1f);
                float w = iconTexture.width;
                float h = iconTexture.height;
                return new Rect(
                    iconRect.x / w,
                    1f - (iconRect.y + iconRect.height) / h,
                    iconRect.width / w,
                    iconRect.height / h);
            }
        }

        /// <summary>Short effect text shown on the card, e.g. "+25 max mana".</summary>
        public string EffectLabel
        {
            get
            {
                int pct = Mathf.RoundToInt(amount * 100f);
                switch (effect)
                {
                    case BuffEffect.MaxMana: return $"+{Mathf.RoundToInt(amount)} max mana";
                    case BuffEffect.MaxHealth: return $"+{Mathf.RoundToInt(amount)} max HP";
                    case BuffEffect.CoinDropChance: return $"+{pct}% coin drops";
                    case BuffEffect.HeatCooling: return $"+{pct}% cooling";
                    case BuffEffect.SwitchCost: return $"-{pct}% switch cost";
                    case BuffEffect.SpellCost:
                        string target = string.IsNullOrWhiteSpace(spellId)
                            ? "spell"
                            : char.ToUpperInvariant(spellId.Trim()[0]) + spellId.Trim().Substring(1).ToLowerInvariant();
                        return $"-{pct}% {target} cost";
                    default: return string.Empty;
                }
            }
        }
    }
}
