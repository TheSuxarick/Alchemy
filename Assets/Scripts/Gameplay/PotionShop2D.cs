using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// World-space potion stall. When the player stands in front of it, publishes a
    /// <see cref="ShopPromptSnapshot"/> to the player's HUD and sells potions into <see cref="PlayerInventory"/>.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class PotionShop2D : MonoBehaviour
    {
        private static PotionShop2D _activePromptShop;

        [Header("Shop Offer")]
        [SerializeField] private string itemResourcePath = "Items/HealPotion";
        [SerializeField] private ItemData itemOverride;
        [SerializeField, Min(1)] private int price = 5;
        [SerializeField, Min(0.5f)] private float interactRadius = 2.6f;

        private ItemData _item;
        private SpriteRenderer _sr;
        private InputReader _input;
        private bool _playerInRange;
        private int _lastShownCoins = -1;

        // Clears static data when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _activePromptShop = null;
        }

        // Sets which item the shop sells and its price.
        public void Configure(string resourcePath, int coinPrice)
        {
            itemResourcePath = resourcePath;
            price = Mathf.Max(1, coinPrice);
            _item = null;
            ResolveItem();
            if (_playerInRange) PublishPrompt();
        }

        // Sets draw order and loads the item.
        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr != null)
            {
                _sr.sortingOrder = Mathf.RoundToInt(-transform.position.y * 10f);
            }
            ResolveItem();
        }

        // Starts listening for the interact key.
        private void OnEnable()
        {
            _input = InputReader.Instance;
            if (_input != null)
            {
                _input.InteractPressed += OnInteractPressed;
            }
        }

        // Stops listening and hides the prompt.
        private void OnDisable()
        {
            if (_input != null)
            {
                _input.InteractPressed -= OnInteractPressed;
            }
            if (_activePromptShop == this)
            {
                _activePromptShop = null;
                GameplayEvents.ClearShopPrompt();
            }
            _playerInRange = false;
        }

        // Checks if the player is close and shows or hides the shop prompt.
        private void Update()
        {
            GameplayContext ctx = GameplayContext.Current;
            PlayerController2D player = ctx != null ? ctx.Player : null;

            bool inRange = false;
            if (player != null && !player.IsDead && !TimeScaleService.IsMenuPaused)
            {
                float distSq = ((Vector2)player.transform.position - (Vector2)transform.position).sqrMagnitude;
                inRange = distSq <= interactRadius * interactRadius;
            }

            if (inRange != _playerInRange)
            {
                _playerInRange = inRange;
                if (_playerInRange)
                {
                    _activePromptShop = this;
                    PublishPrompt();
                }
                else if (_activePromptShop == this)
                {
                    _activePromptShop = null;
                    GameplayEvents.ClearShopPrompt();
                }
            }
            else if (_playerInRange && ctx != null && ctx.Inventory != null && ctx.Inventory.Coins != _lastShownCoins)
            {
                PublishPrompt();
            }
        }

        // Loads the item to sell if it is not loaded yet.
        private void ResolveItem()
        {
            if (itemOverride != null)
            {
                _item = itemOverride;
                return;
            }
            if (_item == null && !string.IsNullOrEmpty(itemResourcePath))
            {
                _item = Resources.Load<ItemData>(itemResourcePath);
            }
        }

        // Sends item name, price and coins to the shop prompt UI.
        private void PublishPrompt()
        {
            ResolveItem();
            GameplayContext ctx = GameplayContext.Current;
            int coins = ctx != null && ctx.Inventory != null ? ctx.Inventory.Coins : 0;
            _lastShownCoins = coins;

            string itemName = _item != null ? _item.displayName : "Potion";
            string desc = _item != null ? _item.description : string.Empty;
            Texture tex = _item != null ? _item.iconSheet : null;
            Rect uv = _item != null ? _item.IconUv : new Rect(0f, 0f, 1f, 1f);

            GameplayEvents.PublishShopPrompt(new ShopPromptSnapshot(
                true,
                itemName,
                desc,
                price,
                coins,
                tex,
                uv));
        }

        // Buys one item if the player is close and has enough coins.
        private void OnInteractPressed()
        {
            if (!_playerInRange || TimeScaleService.IsMenuPaused) return;

            GameplayContext ctx = GameplayContext.Current;
            if (ctx == null || ctx.Player == null || ctx.Player.IsDead || ctx.Inventory == null) return;

            ResolveItem();
            if (_item == null) return;

            if (!ctx.Inventory.TrySpendCoins(price))
            {
                ctx.Player.SpawnHeadPopup($"Need {price} coins!", new Color(1f, 0.45f, 0.45f), 14);
                AudioManager.Instance.PlaySfx("ui_click", 0.55f, -0.2f);
                return;
            }

            int leftover = ctx.Inventory.Add(_item, 1);
            if (leftover > 0)
            {
                ctx.Inventory.AddCoins(price);
                ctx.Player.SpawnHeadPopup("Inventory full!", new Color(1f, 0.65f, 0.35f), 14);
                return;
            }

            ctx.Player.SpawnHeadPopup($"+1 {_item.displayName}", new Color(0.55f, 1f, 0.65f), 14);
            AudioManager.Instance.PlaySfx("coin_pickup", 0.85f, 0.1f);
            PublishPrompt();
        }
    }
}
