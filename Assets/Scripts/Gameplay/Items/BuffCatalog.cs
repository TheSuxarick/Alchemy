using System.Collections.Generic;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>Loads every <see cref="BuffData"/> in Resources/Buffs and rolls weighted reward offers.</summary>
    public static class BuffCatalog
    {
        private const string ResourceFolder = "Buffs";

        private static BuffData[] _all;

        // Clears the loaded list when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _all = null;
        }

        public static IReadOnlyList<BuffData> All
        {
            get
            {
                if (_all == null) _all = Resources.LoadAll<BuffData>(ResourceFolder);
                return _all;
            }
        }

        // How likely each rarity is to be rolled (bigger = more common).
        private static int Weight(BuffRarity rarity)
        {
            switch (rarity)
            {
                case BuffRarity.Rare: return 10;
                case BuffRarity.Uncommon: return 30;
                default: return 60;
            }
        }

        /// <summary>Rolls up to <paramref name="count"/> different buffs, weighted by rarity. Skips <paramref name="exclude"/> where possible.</summary>
        public static List<BuffData> Roll(int count, ICollection<BuffData> exclude = null)
        {
            var pool = new List<BuffData>();
            IReadOnlyList<BuffData> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && (exclude == null || !exclude.Contains(all[i]))) pool.Add(all[i]);
            }

            // Not enough fresh options: fall back to the whole catalog so there are always cards to show.
            if (pool.Count < count)
            {
                pool.Clear();
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null) pool.Add(all[i]);
                }
            }

            var result = new List<BuffData>(count);
            while (result.Count < count && pool.Count > 0)
            {
                int total = 0;
                for (int i = 0; i < pool.Count; i++) total += Weight(pool[i].rarity);

                int roll = Random.Range(0, total);
                for (int i = 0; i < pool.Count; i++)
                {
                    roll -= Weight(pool[i].rarity);
                    if (roll < 0)
                    {
                        result.Add(pool[i]);
                        pool.RemoveAt(i);
                        break;
                    }
                }
            }
            return result;
        }
    }
}
