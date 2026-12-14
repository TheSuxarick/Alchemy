using UnityEngine;

namespace Alchemy.UI
{
    /// <summary>
    /// Art references for the item hotbar, taken from the Sprout Lands UI pack already in the project.
    /// Lives at Resources/UI/ItemHotbarSkin so the HUD can load it without scene wiring.
    /// </summary>
    public sealed class ItemHotbarSkin : ScriptableObject
    {
        [Tooltip("Inventory_Spritesheet big slot, light tone (44x46).")]
        public Sprite slotNormal;
        [Tooltip("Inventory_Spritesheet big slot, dark tone (44x46), used for the selected slot.")]
        public Sprite slotSelected;
    }
}
