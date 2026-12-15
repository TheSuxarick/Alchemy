using Alchemy.Core;
using Alchemy.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Root uGUI Canvas coordinator for all gameplay HUD & rune-drawing views.
    /// Automatically attaches when <see cref="GameplayContext"/> initializes, scales cleanly across
    /// 720p/1080p/4K/Retina displays via <see cref="CanvasScaler"/>, and hides beneath PauseCanvas & Grimoire.
    /// </summary>
    public sealed class GameplayHudController : MonoBehaviour
    {
        private const int GameplayHudSortingOrder = 10; // PauseCanvas is sortingOrder 100

        private static bool _hookRegistered;

        private Canvas _canvas;
        private CanvasGroup _rootCanvasGroup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _hookRegistered = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterContextBootstrap()
        {
            if (_hookRegistered) return;
            _hookRegistered = true;
            GameplayEvents.ContextReady += OnGameplayContextReady;
        }

        private static void OnGameplayContextReady(GameplayContext context)
        {
            if (context == null) return;
            if (FindAnyObjectByType<GameplayHudController>() != null) return;

            var hudGo = new GameObject("[GameplayHudCanvas]");
            var controller = hudGo.AddComponent<GameplayHudController>();
            controller.BuildAndBind(context);
        }

        private void OnEnable()
        {
            TimeScaleService.MenuPauseChanged += OnMenuPauseChanged;
            UpdateVisibilityForPause(TimeScaleService.IsMenuPaused);
        }

        private void OnDisable()
        {
            TimeScaleService.MenuPauseChanged -= OnMenuPauseChanged;
        }

        private void OnMenuPauseChanged(bool paused)
        {
            UpdateVisibilityForPause(paused);
        }

        private void UpdateVisibilityForPause(bool paused)
        {
            if (_rootCanvasGroup == null) return;
            _rootCanvasGroup.alpha = paused ? 0f : 1f;
        }

        private void BuildAndBind(GameplayContext context)
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = GameplayHudSortingOrder;
            _canvas.pixelPerfect = false;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _rootCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            _rootCanvasGroup.interactable = false;
            _rootCanvasGroup.blocksRaycasts = false;

            var rootRect = (RectTransform)transform;

            // Layer 1: World-space floating damage & status popups
            var popupsGo = new GameObject("FloatingPopupsLayer", typeof(RectTransform), typeof(FloatingPopupHudView));
            var popupsView = popupsGo.GetComponent<FloatingPopupHudView>();
            popupsView.Initialize(rootRect, context.MainCamera);

            // Layer 2: Time-slow rune drawing overlay (dark backdrop + cards + polyline mesh)
            var runeGo = new GameObject("RuneDrawingOverlay", typeof(RectTransform), typeof(RuneDrawingOverlayView));
            var runeView = runeGo.GetComponent<RuneDrawingOverlayView>();
            runeView.Initialize(rootRect, context.SpellController);

            // Layer 3: Top-left Wave HUD + Center Wave Announcement Banner
            var waveGo = new GameObject("WaveHudLayer", typeof(RectTransform), typeof(WaveHudView));
            var waveRect = waveGo.GetComponent<RectTransform>();
            waveRect.SetParent(rootRect, false);
            UiBuilderUtility.StretchFull(waveRect, 0f);
            var waveView = waveGo.GetComponent<WaveHudView>();
            waveView.Initialize(waveRect, context.WaveManager);

            // Layer 4: Top-center Minotaur Boss Health Bar
            var bossGo = new GameObject("BossHealthBarLayer", typeof(RectTransform), typeof(BossHealthBarView));
            var bossRect = bossGo.GetComponent<RectTransform>();
            bossRect.SetParent(rootRect, false);
            UiBuilderUtility.StretchFull(bossRect, 0f);
            var bossView = bossGo.GetComponent<BossHealthBarView>();
            bossView.Initialize(bossRect);

            // Layer 5: Bottom-left Hearts & Wand Charge Orb (stays visible during Rune Time-Slow too)
            var wandGo = new GameObject("WandHudLayer", typeof(RectTransform), typeof(WandHudView));
            var wandRect = wandGo.GetComponent<RectTransform>();
            wandRect.SetParent(rootRect, false);
            UiBuilderUtility.StretchFull(wandRect, 0f);
            var wandView = wandGo.GetComponent<WandHudView>();
            wandView.Initialize(wandRect, context.Player, context.SpellController);

            // Layer 6: Bottom item hotbar, right of the hearts and mana globe
            if (context.Inventory != null)
            {
                var hotbarGo = new GameObject("ItemHotbarLayer", typeof(RectTransform), typeof(ItemHotbarView));
                var hotbarRect = hotbarGo.GetComponent<RectTransform>();
                hotbarRect.SetParent(rootRect, false);
                UiBuilderUtility.StretchFull(hotbarRect, 0f);
                hotbarGo.GetComponent<ItemHotbarView>().Initialize(hotbarRect, context.Inventory);
            }

            // Layer 7: Bottom-center shop interaction prompt (menu-styled frame + PixelifySans font)
            var shopGo = new GameObject("ShopPromptLayer", typeof(RectTransform), typeof(ShopPromptView));
            var shopRect = shopGo.GetComponent<RectTransform>();
            shopRect.SetParent(rootRect, false);
            UiBuilderUtility.StretchFull(shopRect, 0f);
            shopGo.GetComponent<ShopPromptView>().Initialize(shopRect);

            // Layer 8: Bottom-right [E] grimoire hint (same wooden/parchment frame as the shop prompt)
            var bookGo = new GameObject("BookHintLayer", typeof(RectTransform), typeof(BookHintView));
            var bookRect = bookGo.GetComponent<RectTransform>();
            bookRect.SetParent(rootRect, false);
            UiBuilderUtility.StretchFull(bookRect, 0f);
            bookGo.GetComponent<BookHintView>().Initialize(bookRect);

            UpdateVisibilityForPause(TimeScaleService.IsMenuPaused);
        }
    }
}
