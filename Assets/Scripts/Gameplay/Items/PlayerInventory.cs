using System;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Fixed-size stack inventory shown as the item hotbar. Pure data: the HUD listens to
    /// <see cref="Changed"/> and <see cref="SelectionChanged"/> and never polls.
    /// </summary>
    public sealed class PlayerInventory
    {
        public const int DefaultSlotCount = 5;

        public struct Slot
        {
            public ItemData item;
            public int count;
            public bool IsEmpty => item == null || count <= 0;
        }

        private readonly Slot[] _slots;

        public int SlotCount => _slots.Length;
        public int SelectedIndex { get; private set; }
        public int Coins { get; private set; }

        public event Action<int> CoinsChanged;
        public event Action Changed;
        public event Action<int> SelectionChanged;

        // Creates an empty inventory with the given number of slots.
        public PlayerInventory(int slotCount = DefaultSlotCount)
        {
            _slots = new Slot[Mathf.Max(1, slotCount)];
        }

        // Returns the slot at this index (empty if out of range).
        public Slot GetSlot(int index)
        {
            return index >= 0 && index < _slots.Length ? _slots[index] : default;
        }

        /// <summary>Adds items, topping up existing stacks first. Returns how many did not fit.</summary>
        public int Add(ItemData item, int amount)
        {
            if (item == null || amount <= 0) return amount;

            int remaining = amount;
            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                if (_slots[i].item != item) continue;
                int room = Mathf.Max(0, item.maxStack - _slots[i].count);
                int moved = Mathf.Min(room, remaining);
                _slots[i].count += moved;
                remaining -= moved;
            }

            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                if (!_slots[i].IsEmpty) continue;
                int moved = Mathf.Min(item.maxStack, remaining);
                _slots[i] = new Slot { item = item, count = moved };
                remaining -= moved;
            }

            if (remaining != amount) Changed?.Invoke();
            return remaining;
        }

        // Adds coins.
        public void AddCoins(int amount)
        {
            if (amount <= 0) return;
            Coins += amount;
            CoinsChanged?.Invoke(Coins);
        }

        /// <summary>Spends coins if the player has enough. Returns false (and spends nothing) otherwise.</summary>
        public bool TrySpendCoins(int amount)
        {
            if (amount <= 0) return true;
            if (Coins < amount) return false;
            Coins -= amount;
            CoinsChanged?.Invoke(Coins);
            return true;
        }

        /// <summary>Removes up to <paramref name="amount"/> from a slot. Returns false if the slot is empty.</summary>
        public bool TryRemove(int index, int amount = 1)
        {
            if (index < 0 || index >= _slots.Length || _slots[index].IsEmpty || amount <= 0) return false;

            _slots[index].count -= amount;
            if (_slots[index].count <= 0) _slots[index] = default;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Finds and consumes one unit of an item by its <see cref="ItemData.itemId"/>.</summary>
        public bool TryConsumeItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].IsEmpty || _slots[i].item.itemId != itemId) continue;
                return TryRemove(i, 1);
            }
            return false;
        }

        // Selects a hotbar slot.
        public void Select(int index)
        {
            int clamped = Mathf.Clamp(index, 0, _slots.Length - 1);
            if (clamped == SelectedIndex) return;
            SelectedIndex = clamped;
            SelectionChanged?.Invoke(clamped);
        }
    }
}
