using Alchemy.SpellDrawing;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public enum MageElement
    {
        Fire,
        Lightning,
        Water,
        Darkness
    }

    public enum EnemyArchetypeKind
    {
        Slime,
        ElementalMage,
        MinotaurBoss
    }

    /// <summary>
    /// Data-driven tuning config for an enemy archetype, used by prefabs and wave spawners.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyConfig", menuName = "Alchemy/Enemy Config")]
    public sealed class EnemyConfigSO : ScriptableObject
    {
        public string enemyId = "slime_green";
        public EnemyArchetypeKind kind = EnemyArchetypeKind.Slime;
        public float baseMaxHealth = 60f;
        public float healthPerWave = 14f;
        public float mass = 1.0f;
        public float moveSpeed = 1.8f;
        public float aggroRange = 9.0f;
        public float primaryDamage = 15f;
        public RuntimeAnimatorController animatorController;

        [Header("Elemental Mage Specific")]
        public MageElement mageElement = MageElement.Fire;
        public SpellData castSpell;
    }

    /// <summary>
    /// Catalog of enemy prefabs and configs stored in Resources/Enemies/EnemyCatalog.asset
    /// so <see cref="EnemySpawner"/> can pool prefab-backed enemies with zero per-wave Resources.Load calls.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyCatalog", menuName = "Alchemy/Enemy Catalog")]
    public sealed class EnemyCatalogSO : ScriptableObject
    {
        [Header("Slime Prefabs")]
        public SlimeEnemy2D[] slimePrefabs;

        [Header("Elemental Mage Prefabs (Fire, Lightning, Water, Darkness)")]
        public ElementalMageEnemy2D fireMagePrefab;
        public ElementalMageEnemy2D lightningMagePrefab;
        public ElementalMageEnemy2D waterMagePrefab;
        public ElementalMageEnemy2D darknessMagePrefab;

        [Header("Boss Prefab")]
        public MinotaurBossEnemy2D minotaurBossPrefab;

        [Header("Optional Tuning Configs")]
        public EnemyConfigSO slimeConfig;
        public EnemyConfigSO mageConfig;
        public EnemyConfigSO minotaurConfig;

        // Returns the mage prefab for the given element.
        public ElementalMageEnemy2D GetMagePrefab(MageElement element)
        {
            return element switch
            {
                MageElement.Fire => fireMagePrefab,
                MageElement.Lightning => lightningMagePrefab,
                MageElement.Water => waterMagePrefab,
                MageElement.Darkness => darknessMagePrefab,
                _ => fireMagePrefab
            };
        }
    }
}
