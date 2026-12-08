using System;
using UnityEngine;

namespace Alchemy.Core
{
    public readonly struct FloatingPopupRequest
    {
        public readonly Vector3 WorldPosition;
        public readonly string Text;
        public readonly Color Color;
        public readonly int FontSize;
        public readonly float Duration;

        public FloatingPopupRequest(Vector3 worldPosition, string text, Color color, int fontSize, float duration)
        {
            WorldPosition = worldPosition;
            Text = text;
            Color = color;
            FontSize = fontSize;
            Duration = duration;
        }
    }

    /// <summary>
    /// Decoupled zero-GC event bus for world-space floating damage and status popups.
    /// Pre-caches common damage strings (-1 .. -300) so combat hits allocate zero strings.
    /// </summary>
    public static class FloatingPopupBus
    {
        private const int CachedDamageMax = 300;
        private static string[] _normalDamageStrings;
        private static string[] _boostedDamageStrings;

        public static event Action<FloatingPopupRequest> Requested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Requested = null;
        }

        public static void Spawn(Vector3 worldPos, string text, Color color, int fontSize = 14, float duration = 0.75f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Requested?.Invoke(new FloatingPopupRequest(worldPos, text, color, fontSize, Mathf.Max(0.25f, duration)));
        }

        public static void SpawnDamage(Vector3 worldPos, float damage, Color color, bool isBoosted = false)
        {
            EnsureDamageCache();
            int rounded = Mathf.Max(1, Mathf.RoundToInt(damage));
            string label;
            if (rounded <= CachedDamageMax)
            {
                label = isBoosted ? _boostedDamageStrings[rounded] : _normalDamageStrings[rounded];
            }
            else
            {
                label = isBoosted ? $"-{rounded}!" : $"-{rounded}";
            }

            Spawn(worldPos, label, color, isBoosted ? 17 : 14, 0.75f);
        }

        private static void EnsureDamageCache()
        {
            if (_normalDamageStrings != null) return;

            _normalDamageStrings = new string[CachedDamageMax + 1];
            _boostedDamageStrings = new string[CachedDamageMax + 1];
            for (int i = 1; i <= CachedDamageMax; i++)
            {
                string s = i.ToString();
                _normalDamageStrings[i] = "-" + s;
                _boostedDamageStrings[i] = "-" + s + "!";
            }
        }
    }
}
