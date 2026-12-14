using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Definition of a carryable item. Assets live in Resources/Items so the inventory can find them without references.
    /// The icon is a rectangle cut from a sprite sheet (Sprout Lands emoji sheet, 32x32 cells), like the hearts.
    /// </summary>
    [CreateAssetMenu(fileName = "NewItem", menuName = "Alchemy/Item Data", order = 2)]
    public sealed class ItemData : ScriptableObject
    {
        public string itemId = "item";
        public string displayName = "Item";
        [TextArea(1, 3)]
        public string description = "";
        [Tooltip("Sheet the icon is cut from.")]
        public Texture2D iconSheet;
        [Tooltip("Icon rectangle in sheet pixels, measured from the TOP-left corner.")]
        public RectInt iconRect = new RectInt(0, 0, 32, 32);
        [Min(1)]
        public int maxStack = 99;

        public bool HasIcon => iconSheet != null && iconRect.width > 0 && iconRect.height > 0;

        /// <summary>UV rect for a RawImage (bottom-up).</summary>
        public Rect IconUv
        {
            get
            {
                if (iconSheet == null) return new Rect(0f, 0f, 1f, 1f);
                float w = iconSheet.width;
                float h = iconSheet.height;
                return new Rect(
                    iconRect.x / w,
                    1f - (iconRect.y + iconRect.height) / h,
                    iconRect.width / w,
                    iconRect.height / h);
            }
        }
    }
}
