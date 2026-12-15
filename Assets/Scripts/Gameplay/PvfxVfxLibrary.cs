using UnityEngine;

namespace Alchemy.Gameplay
{
    [CreateAssetMenu(fileName = "PvfxLibrary", menuName = "Alchemy/PVFX Library")]
    public class PvfxVfxLibrary : ScriptableObject
    {
        private static PvfxVfxLibrary _cached;
        private static bool _searched;

        public static PvfxVfxLibrary Instance
        {
            get
            {
                if (!_searched)
                {
                    _searched = true;
                    _cached = Resources.Load<PvfxVfxLibrary>("VFX/PvfxLibrary");
                }
                return _cached;
            }
        }

        // Forgets the cached library when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearCache()
        {
            _searched = false;
            _cached = null;
        }

        [Header("Wave & Boss Announcements")]
        public Sprite[] waveStart;
        public Sprite[] bossAnnounce;
        public Sprite[] bossPortal;
        public Sprite[] playerHeal;

        [Header("Loot")]
        public Sprite[] coinPickup;
        public Sprite[] manaPickup;

        [Header("Minotaur & Combat VFX")]
        public Sprite[] axeCleave;
        public Sprite[] groundSlam;
        public Sprite[] shockwaveRing;
        public Sprite[] armorCrack;
        public Sprite[] bossHealAura;
        public Sprite[] bossEnrage;
        public Sprite[] stunInterrupt;
    }
}
