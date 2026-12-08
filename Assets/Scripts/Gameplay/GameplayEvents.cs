using System;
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
    /// Decoupled event hub bridging Gameplay systems (Context, Boss, Waves) to uGUI views in Alchemy.UI
    /// without introducing a circular assembly dependency from Gameplay -> UI.
    /// </summary>
    public static class GameplayEvents
    {
        public static BossHudSnapshot CurrentBossSnapshot { get; private set; }

        public static event Action<GameplayContext> ContextReady;
        public static event Action<BossHudSnapshot> BossHudChanged;
        public static event Action<WaveBannerPayload> WaveBannerRequested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            CurrentBossSnapshot = default;
            ContextReady = null;
            BossHudChanged = null;
            WaveBannerRequested = null;
        }

        internal static void PublishContextReady(GameplayContext context)
        {
            ContextReady?.Invoke(context);
        }

        public static void PublishBossHud(BossHudSnapshot snapshot)
        {
            CurrentBossSnapshot = snapshot;
            BossHudChanged?.Invoke(snapshot);
        }

        public static void ClearBossHud()
        {
            CurrentBossSnapshot = default;
            BossHudChanged?.Invoke(default);
        }

        public static void PublishWaveBanner(WaveBannerPayload banner)
        {
            WaveBannerRequested?.Invoke(banner);
        }
    }
}
