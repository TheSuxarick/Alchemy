using System.Collections.Generic;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Restores the picked save page when a gameplay scene starts, keeps a checkpoint of the run at the end of
    /// each cleared wave (after its blessing is chosen) and autosaves it into the active slot. Saving from the
    /// pause menu writes that checkpoint, never the middle of a wave. Added by <see cref="GameplayContext"/>.
    /// </summary>
    public sealed class SaveGameService : MonoBehaviour
    {
        private GameplayContext _ctx;
        private float _playSeconds;
        private string _pageName;
        private string _element = "fire";
        private SaveSlotData _checkpoint;

        /// <summary>The run's page name; a new run gets one picked the first time it is asked for.</summary>
        public string PageName
        {
            get
            {
                if (string.IsNullOrEmpty(_pageName)) _pageName = SaveSystem.NewPageName();
                return _pageName;
            }
        }

        /// <summary>Wave the run should start at: 1 for a new run, last cleared wave + 1 when continuing.</summary>
        public int ResumeWave { get; private set; } = 1;

        // Loads the chosen save (buffs, coins, items, health) into the new run.
        public void Initialize(GameplayContext ctx)
        {
            _ctx = ctx;
            _pageName = SaveSystem.PendingName;

            SaveSlotData data = SaveSystem.PendingLoad;
            if (data == null) return;

            ResumeWave = Mathf.Max(1, data.wave + 1);
            _playSeconds = data.playSeconds;
            if (!string.IsNullOrEmpty(data.element)) _element = data.element;
            if (!string.IsNullOrEmpty(data.name)) _pageName = data.name;

            if (ctx.Buffs != null && data.buffs != null)
            {
                foreach (SavedBuff b in data.buffs) ctx.Buffs.Apply(b.effect, b.amount, b.spellId);
            }

            if (ctx.Inventory != null)
            {
                ctx.Inventory.AddCoins(data.coins);
                if (data.items != null && data.items.Count > 0)
                {
                    var byId = new Dictionary<string, ItemData>();
                    foreach (ItemData item in Resources.LoadAll<ItemData>("Items"))
                    {
                        if (item != null && !byId.ContainsKey(item.itemId)) byId.Add(item.itemId, item);
                    }
                    foreach (SavedItem s in data.items)
                    {
                        if (byId.TryGetValue(s.itemId, out ItemData item)) ctx.Inventory.Add(item, s.count);
                    }
                }
            }

            if (ctx.Player != null)
            {
                ctx.Player.maxHealth = Mathf.Max(1f, data.maxHealth);
                ctx.Player.SetHealth(Mathf.Clamp(data.health, 1f, ctx.Player.maxHealth));
            }

            SaveSystem.ConsumePendingLoad();
        }

        // Makes the first checkpoint of the run.
        private void Start()
        {
            // The run's first checkpoint: a new run at wave 1, or the page it was loaded from.
            if (_checkpoint == null) _checkpoint = Capture(ResumeWave - 1);
        }

        // Counts play time.
        private void Update()
        {
            _playSeconds += Time.deltaTime;
        }

        /// <summary>Total play time of this page, including earlier sessions.</summary>
        public float PlaySeconds => _playSeconds;

        /// <summary>
        /// Queues the last checkpoint (end of the last cleared wave) to be restored when the scene reloads.
        /// Returns the wave the retried run will start at.
        /// </summary>
        public int PrepareRetry()
        {
            if (_checkpoint == null) _checkpoint = Capture(ResumeWave - 1);
            SaveSlotData data = JsonUtility.FromJson<SaveSlotData>(JsonUtility.ToJson(_checkpoint));
            data.playSeconds = _playSeconds;
            data.health = data.maxHealth; // a retry starts on full health
            data.name = PageName;
            SaveSystem.BeginRetry(data, data.name);
            return data.wave + 1;
        }

        /// <summary>Waves cleared in the state the pause menu saves (the end of the last cleared wave).</summary>
        public int CheckpointWave => _checkpoint != null ? _checkpoint.wave : Mathf.Max(0, ResumeWave - 1);

        /// <summary>
        /// Saves from the pause menu into <paramref name="slot"/> under <paramref name="pageName"/>. It always writes
        /// the run as it was when the last wave ended, so coins, items and damage from the wave in progress are not kept.
        /// The slot becomes the run's page for later autosaves. Returns false when nothing was written.
        /// </summary>
        public bool SaveInto(int slot, string pageName)
        {
            if (_ctx == null || slot < 0 || slot >= SaveSystem.SlotCount) return false;
            SaveSystem.SetActiveSlot(slot);
            _pageName = string.IsNullOrWhiteSpace(pageName) ? PageName : pageName.Trim();

            if (_checkpoint == null) _checkpoint = Capture(ResumeWave - 1);
            SaveSlotData data = JsonUtility.FromJson<SaveSlotData>(JsonUtility.ToJson(_checkpoint));
            data.name = _pageName;
            SaveSystem.Write(slot, data);
            return SaveSystem.Get(slot) != null;
        }

        /// <summary>
        /// Called once a wave is cleared and its blessing chosen: records the checkpoint and autosaves it
        /// into the run's page, if it has one.
        /// </summary>
        public void SaveAfterWave(int wavesCleared)
        {
            if (_ctx == null) return;
            _checkpoint = Capture(wavesCleared);

            int slot = SaveSystem.ActiveSlot;
            if (slot < 0) return;
            SaveSlotData data = JsonUtility.FromJson<SaveSlotData>(JsonUtility.ToJson(_checkpoint));
            data.name = string.IsNullOrEmpty(_pageName) ? $"Page {slot + 1}" : _pageName;
            SaveSystem.Write(slot, data);

            if (_ctx.Player != null)
            {
                _ctx.Player.SpawnHeadPopup("Page saved", new Color(0.95f, 0.89f, 0.75f), 13);
            }
        }

        /// <summary>The run's state right now, recorded as <paramref name="wavesCleared"/> waves cleared.</summary>
        private SaveSlotData Capture(int wavesCleared)
        {
            var data = new SaveSlotData
            {
                name = _pageName ?? "",
                wave = Mathf.Max(0, wavesCleared),
                playSeconds = _playSeconds,
                element = _element
            };

            if (_ctx.SpellController != null && _ctx.SpellController.activeSpell != null)
            {
                data.element = _element = _ctx.SpellController.activeSpell.spellId;
            }
            if (_ctx.Player != null)
            {
                data.health = _ctx.Player.currentHealth;
                data.maxHealth = _ctx.Player.maxHealth;
            }
            if (_ctx.Inventory != null)
            {
                data.coins = _ctx.Inventory.Coins;
                for (int i = 0; i < _ctx.Inventory.SlotCount; i++)
                {
                    PlayerInventory.Slot s = _ctx.Inventory.GetSlot(i);
                    if (!s.IsEmpty) data.items.Add(new SavedItem { itemId = s.item.itemId, count = s.count });
                }
            }
            if (_ctx.Buffs != null)
            {
                data.buffs.AddRange(_ctx.Buffs.History);
            }
            return data;
        }
    }
}
