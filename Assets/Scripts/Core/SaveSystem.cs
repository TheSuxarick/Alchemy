using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Alchemy.Core
{
    [Serializable]
    public struct SavedBuff
    {
        public BuffEffect effect;
        public float amount;
        public string spellId;
    }

    [Serializable]
    public struct SavedItem
    {
        public string itemId;
        public int count;
    }

    /// <summary>One save page: the state of a run at the end of its last cleared wave.</summary>
    [Serializable]
    public sealed class SaveSlotData
    {
        public string name = "";
        /// <summary>Spell id of the active wand element when saved (fire, water, ...).</summary>
        public string element = "fire";
        /// <summary>Waves cleared. The run resumes at wave + 1.</summary>
        public int wave;
        public int coins;
        public float playSeconds;
        public float health = 100f;
        public float maxHealth = 100f;
        public long savedAtTicks;
        public List<SavedBuff> buffs = new List<SavedBuff>();
        public List<SavedItem> items = new List<SavedItem>();

        public DateTime SavedAt => new DateTime(savedAtTicks, DateTimeKind.Local);
    }

    /// <summary>
    /// Three JSON save slots in persistentDataPath/saves. Static, so the main menu can pick a slot and
    /// the gameplay scene can read it after the scene load.
    /// </summary>
    public static class SaveSystem
    {
        public const int SlotCount = 3;

        private static readonly string[] PageNames =
        {
            "Ember Grove", "Tidewell", "Mossreach", "Stormhollow", "Duskmere",
            "Brightfen", "Cinder Hollow", "Willowmere", "Thornbury", "Mistvale"
        };

        private static readonly SaveSlotData[] Cache = new SaveSlotData[SlotCount];
        private static readonly bool[] Cached = new bool[SlotCount];

        /// <summary>Slot the current run saves to; -1 when none was picked (e.g. the game scene was played directly).</summary>
        public static int ActiveSlot { get; private set; } = -1;

        /// <summary>Data to restore when the gameplay scene starts; null for a new run.</summary>
        public static SaveSlotData PendingLoad { get; private set; }

        /// <summary>Name for a new run's page, kept until its first save.</summary>
        public static string PendingName { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveSlot = -1;
            PendingLoad = null;
            PendingName = null;
            Array.Clear(Cached, 0, Cached.Length);
        }

        private static string Dir => Path.Combine(Application.persistentDataPath, "saves");
        private static string PathFor(int slot) => Path.Combine(Dir, $"slot{slot + 1}.json");

        public static SaveSlotData Get(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return null;
            if (Cached[slot]) return Cache[slot];

            SaveSlotData data = null;
            string path = PathFor(slot);
            if (File.Exists(path))
            {
                try { data = JsonUtility.FromJson<SaveSlotData>(File.ReadAllText(path)); }
                catch (Exception e) { Debug.LogWarning($"SaveSystem: slot {slot + 1} is unreadable: {e.Message}"); }
            }
            Cache[slot] = data;
            Cached[slot] = true;
            return data;
        }

        public static bool HasAnySave()
        {
            for (int i = 0; i < SlotCount; i++) if (Get(i) != null) return true;
            return false;
        }

        public static int FirstEmptySlot()
        {
            for (int i = 0; i < SlotCount; i++) if (Get(i) == null) return i;
            return -1;
        }

        public static void Write(int slot, SaveSlotData data)
        {
            if (slot < 0 || slot >= SlotCount || data == null) return;
            data.savedAtTicks = DateTime.Now.Ticks;
            try
            {
                Directory.CreateDirectory(Dir);
                string path = PathFor(slot);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                Cache[slot] = data;
                Cached[slot] = true;
            }
            catch (Exception e)
            {
                Debug.LogError($"SaveSystem: could not write slot {slot + 1}: {e.Message}");
            }
        }

        public static void Delete(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return;
            try
            {
                string path = PathFor(slot);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogError($"SaveSystem: could not erase slot {slot + 1}: {e.Message}");
            }
            Cache[slot] = null;
            Cached[slot] = true;
            if (ActiveSlot == slot) ActiveSlot = -1;
        }

        /// <summary>Picks a slot to continue; the gameplay scene restores it on load.</summary>
        public static void BeginContinue(int slot)
        {
            ActiveSlot = slot;
            PendingLoad = Get(slot);
            PendingName = PendingLoad?.name;
        }

        /// <summary>
        /// Restarts the running page from <paramref name="checkpoint"/> (death screen "Try again"). Keeps the
        /// active slot and page name so later autosaves still land on the same page.
        /// </summary>
        public static void BeginRetry(SaveSlotData checkpoint, string pageName)
        {
            PendingLoad = checkpoint;
            PendingName = pageName;
        }

        /// <summary>Starts a fresh run that will save into <paramref name="slot"/>.</summary>
        public static void BeginNewGame(int slot)
        {
            ActiveSlot = slot;
            PendingLoad = null;
            PendingName = PickName();
        }

        /// <summary>Points the running game at <paramref name="slot"/> (saving from the pause menu).</summary>
        public static void SetActiveSlot(int slot)
        {
            if (slot >= 0 && slot < SlotCount) ActiveSlot = slot;
        }

        /// <summary>A page name not used by any written page.</summary>
        public static string NewPageName() => PickName();

        /// <summary>Called by the gameplay scene once it has applied <see cref="PendingLoad"/>.</summary>
        public static void ConsumePendingLoad() => PendingLoad = null;

        private static string PickName()
        {
            var used = new HashSet<string>();
            for (int i = 0; i < SlotCount; i++)
            {
                var d = Get(i);
                if (d != null && !string.IsNullOrEmpty(d.name)) used.Add(d.name);
            }
            var free = new List<string>();
            foreach (var n in PageNames) if (!used.Contains(n)) free.Add(n);
            var pool = free.Count > 0 ? free : new List<string>(PageNames);
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }
    }
}
