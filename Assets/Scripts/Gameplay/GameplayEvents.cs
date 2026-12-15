using System;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.Gameplay
{
    public enum BossArmorState
    {
        Armored,
        ArmorCracked,
        Phase2Berserk
    }

    public readonly struct BossHudSnapshot
    {
        public readonly bool IsVisible;
        public readonly float CurrentHealth;
        public readonly float MaxHealth;
        public readonly BossArmorState ArmorState;

        public float HealthNormalized => MaxHealth > 0f ? Mathf.Clamp01(CurrentHealth / MaxHealth) : 0f;

        public BossHudSnapshot(bool isVisible, float currentHealth, float maxHealth, BossArmorState armorState)
        {
            IsVisible = isVisible;
            CurrentHealth = currentHealth;
            MaxHealth = maxHealth;
            ArmorState = armorState;
        }
    }

    public readonly struct WaveBannerPayload
    {
        public readonly string Title;
        public readonly string Subtitle;
        public readonly Color AccentColor;
        public readonly float Duration;
        public readonly Sprite[] VfxFrames;

        public WaveBannerPayload(string title, string subtitle, Color accentColor, float duration, Sprite[] vfxFrames)
        {
            Title = title;
            Subtitle = subtitle;
            AccentColor = accentColor;
            Duration = duration;
            VfxFrames = vfxFrames;
        }
    }

    /// <summary>
    /// Asks the UI to show the post-wave blessing screen. The wave manager waits until <see cref="Close"/> is called.
    /// </summary>
    public sealed class WaveRewardRequest
    {
        public readonly int Wave;
        public readonly PlayerBuffs Buffs;
        public readonly PlayerInventory Inventory;
        public readonly Action Close;

        public WaveRewardRequest(int wave, PlayerBuffs buffs, PlayerInventory inventory, Action close)
        {
            Wave = wave;
            Buffs = buffs;
            Inventory = inventory;
            Close = close;
        }
    }

    public readonly struct ShopPromptSnapshot
    {
        public readonly bool IsVisible;
        public readonly string ItemName;
        public readonly string Description;
        public readonly int Price;
        public readonly int PlayerCoins;
        public readonly Texture IconTexture;
        public readonly Rect IconUv;

        public ShopPromptSnapshot(
            bool isVisible,
            string itemName,
            string description,
            int price,
            int playerCoins,
            Texture iconTexture,
            Rect iconUv)
        {
            IsVisible = isVisible;
            ItemName = itemName;
            Description = description;
            Price = price;
            PlayerCoins = playerCoins;
            IconTexture = iconTexture;
            IconUv = iconUv;
        }
    }

    /// <summary>
    /// Decoupled event hub bridging Gameplay systems (Context, Boss, Waves) to uGUI views in Alchemy.UI
    /// without introducing a circular assembly dependency from Gameplay -> UI.
    /// </summary>
    public static class GameplayEvents
    {
        public static BossHudSnapshot CurrentBossSnapshot { get; private set; }
        public static ShopPromptSnapshot CurrentShopPrompt { get; private set; }

        public static event Action<GameplayContext> ContextReady;
        public static event Action<BossHudSnapshot> BossHudChanged;
        public static event Action<WaveBannerPayload> WaveBannerRequested;
        public static event Action<WaveRewardRequest> WaveRewardRequested;
        public static event Action<PlayerController2D> PlayerDied;
        public static event Action<ShopPromptSnapshot> ShopPromptChanged;
        public static event Action<int> RunWon;

        /// <summary>True once the final wave has been cleared in this scene; the death screen stays closed after it.</summary>
        public static bool IsRunWon { get; private set; }

        /// <summary>True when a death screen is listening; without one the player respawns instead.</summary>
        public static bool HasPlayerDiedListener => PlayerDied != null;

        // Clears all events and state when play mode restarts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            CurrentBossSnapshot = default;
            CurrentShopPrompt = default;
            ContextReady = null;
            BossHudChanged = null;
            WaveBannerRequested = null;
            WaveRewardRequested = null;
            PlayerDied = null;
            ShopPromptChanged = null;
            RunWon = null;
            IsRunWon = false;
        }

        /// <summary>Called by the wave manager when the last wave is cleared.</summary>
        public static void PublishRunWon(int wavesCleared)
        {
            IsRunWon = true;
            RunWon?.Invoke(wavesCleared);
        }

        // Marks the run as not won again.
        internal static void ResetRunWon()
        {
            IsRunWon = false;
        }

        // Tells the UI the player died.
        public static void PublishPlayerDied(PlayerController2D player)
        {
            PlayerDied?.Invoke(player);
        }

        /// <summary>Returns false when no UI is listening, so the caller should not wait.</summary>
        public static bool PublishWaveReward(WaveRewardRequest request)
        {
            if (WaveRewardRequested == null) return false;
            WaveRewardRequested.Invoke(request);
            return true;
        }

        // Tells listeners the gameplay context is ready.
        internal static void PublishContextReady(GameplayContext context)
        {
            ContextReady?.Invoke(context);
        }

        // Sends new boss health/armor info to the boss HUD.
        public static void PublishBossHud(BossHudSnapshot snapshot)
        {
            CurrentBossSnapshot = snapshot;
            BossHudChanged?.Invoke(snapshot);
        }

        // Hides the boss HUD.
        public static void ClearBossHud()
        {
            CurrentBossSnapshot = default;
            BossHudChanged?.Invoke(default);
        }

        // Asks the UI to show a wave banner.
        public static void PublishWaveBanner(WaveBannerPayload banner)
        {
            WaveBannerRequested?.Invoke(banner);
        }

        // Sends shop info to the shop prompt UI.
        public static void PublishShopPrompt(ShopPromptSnapshot snapshot)
        {
            CurrentShopPrompt = snapshot;
            ShopPromptChanged?.Invoke(snapshot);
        }

        // Hides the shop prompt.
        public static void ClearShopPrompt()
        {
            CurrentShopPrompt = default;
            ShopPromptChanged?.Invoke(default);
        }
    }
}
