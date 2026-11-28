using UnityEngine;
using UnityEngine.Tilemaps;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Ground biome RuleTile that seamlessly connects with ANY other BiomeRuleTile
    /// (e.g. Grass <-> Desert/Fall <-> Snow <-> BlueGrass) without leaving water seams between them,
    /// while still drawing rounded shores where it borders empty space (Water).
    /// </summary>
    [CreateAssetMenu(fileName = "NewBiomeRuleTile", menuName = "Alchemy/Biome Rule Tile")]
    public class BiomeRuleTile : RuleTile
    {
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
