using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using UnityEngine;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// World-space potion stall. When the player stands in front of it, displays a prompt with
    /// the item name, coin price, and interact key (<c>F</c>) and sells potions into <see cref="PlayerInventory"/>.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class PotionShop2D : MonoBehaviour
    {
        [Header("Shop Offer")]
        [SerializeField] private string itemResourcePath = "Items/HealPotion";
        [SerializeField] private ItemData itemOverride;
        [SerializeField, Min(1)] private int price = 5;
        [SerializeField, Min(0.5f)] private float interactRadius = 2.6f;

        [Header("Prompt Offset")]
        [SerializeField] private Vector3 promptOffset = new Vector3(0f, 1.95f, 0f);

        private ItemData _item;
        private SpriteRenderer _sr;
        private InputReader _input;
        private GameObject _promptRoot;
        private TextMesh _promptText;
        private SpriteRenderer _promptBg;
        private bool _playerInRange;
        private int _lastShownCoins = -1;

        public void Configure(string resourcePath, int coinPrice)
        {
            itemResourcePath = resourcePath;
            price = Mathf.Max(1, coinPrice);
            _item = null;
            ResolveItem();
            RefreshPromptText();
        }

        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr != null)
            {
                _sr.sortingOrder = Mathf.RoundToInt(-transform.position.y * 10f);
            }
            ResolveItem();
            EnsurePromptVisuals();
            SetPromptVisible(false);
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            if (_input != null)
            {
                _input.InteractPressed += OnInteractPressed;
            }
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.InteractPressed -= OnInteractPressed;
            }
        }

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
                SetPromptVisible(_playerInRange);
                if (_playerInRange)
                {
                    RefreshPromptText();
                }
            }
            else if (_playerInRange && ctx != null && ctx.Inventory != null && ctx.Inventory.Coins != _lastShownCoins)
            {
                RefreshPromptText();
            }
        }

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

        private void EnsurePromptVisuals()
        {
            Transform existing = transform.Find("ShopPrompt");
            if (existing != null)
            {
                _promptRoot = existing.gameObject;
                _promptText = existing.GetComponentInChildren<TextMesh>();
                _promptBg = existing.GetComponentInChildren<SpriteRenderer>();
                return;
            }

            _promptRoot = new GameObject("ShopPrompt");
            _promptRoot.transform.SetParent(transform, false);
            _promptRoot.transform.localPosition = promptOffset;

            var bgGo = new GameObject("PromptBg");
            bgGo.transform.SetParent(_promptRoot.transform, false);
            _promptBg = bgGo.AddComponent<SpriteRenderer>();
            _promptBg.sprite = CreateSolidSprite();
            _promptBg.color = new Color(0.10f, 0.07f, 0.06f, 0.86f);
            _promptBg.sortingOrder = 50;
            bgGo.transform.localScale = new Vector3(3.4f, 1.05f, 1f);

            var textGo = new GameObject("PromptText");
            textGo.transform.SetParent(_promptRoot.transform, false);
            _promptText = textGo.AddComponent<TextMesh>();
            _promptText.alignment = TextAlignment.Center;
            _promptText.anchor = TextAnchor.MiddleCenter;
            _promptText.richText = true;
            _promptText.fontSize = 42;
            _promptText.characterSize = 0.06f;
            _promptText.color = new Color(1f, 0.95f, 0.82f, 1f);
            var mr = textGo.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 51;
        }

        private static Sprite CreateSolidSprite()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private void SetPromptVisible(bool visible)
        {
            if (_promptRoot != null && _promptRoot.activeSelf != visible)
            {
                _promptRoot.SetActive(visible);
            }
        }

        private void RefreshPromptText()
        {
            ResolveItem();
            if (_promptText == null) return;

            string itemName = _item != null ? _item.displayName : "Potion";
            GameplayContext ctx = GameplayContext.Current;
            int coins = ctx != null && ctx.Inventory != null ? ctx.Inventory.Coins : 0;
            _lastShownCoins = coins;

            bool canAfford = coins >= price;
            string priceColor = canAfford ? "#FFD84D" : "#FF6B6B";
            _promptText.text = $"{itemName}\n<color={priceColor}>{price} Coins</color>  <color=#B8F2FF>[F] Buy</color>";
        }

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
            RefreshPromptText();
        }
    }
}
