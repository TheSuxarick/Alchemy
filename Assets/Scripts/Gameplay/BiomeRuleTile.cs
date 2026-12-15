using UnityEngine;
using UnityEngine.Tilemaps;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Ground biome RuleTile that seamlessly connects with any other BiomeRuleTile
    /// without leaving water seams between biomes, while drawing rounded shores along water.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBiomeRuleTile", menuName = "Alchemy/Biome Rule Tile")]
    public class BiomeRuleTile : RuleTile
    {
        // Treats every biome tile as "the same tile", so different biomes join without gaps.
        public override bool RuleMatch(int neighbor, TileBase other)
        {
            switch (neighbor)
            {
                case TilingRuleOutput.Neighbor.This:
                    return other is BiomeRuleTile;
                case TilingRuleOutput.Neighbor.NotThis:
                    return !(other is BiomeRuleTile);
            }
            return base.RuleMatch(neighbor, other);
        }
    }
}
