using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Alchemy.Core
{
    /// <summary>
    /// Centralized deterministic time-scale and modal-pause coordinator.
    /// Priority order: Modal Menu Pause (0x) > Rune Drawing Time-Slow (slowScale) > Normal Gameplay (1x).
    /// Eliminates scattered Time.timeScale writes and static cross-menu flags.
    /// </summary>
    public static class TimeScaleService
    {
        public const float DefaultFixedDeltaTime = 0.02f;

        private static readonly HashSet<object> ActiveMenuOwners = new HashSet<object>();
        private static bool _runeTimeSlowActive;
        private static float _runeSlowScale = 0.2f;
        private static bool _initialized;

        public static bool IsMenuPaused => ActiveMenuOwners.Count > 0;
        public static bool IsRuneTimeSlowActive => _runeTimeSlowActive && !IsMenuPaused;
        public static float EffectiveTimeScale { get; private set; } = 1f;

        public static event Action<bool> MenuPauseChanged;
        public static event Action<bool> RuneTimeSlowChanged;
        public static event Action<float> TimeScaleChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDomainState()
        {
            ActiveMenuOwners.Clear();
            _runeTimeSlowActive = false;
            _runeSlowScale = 0.2f;
            EffectiveTimeScale = 1f;
            _initialized = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyEffectiveTimeScale();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                ResetAll();
            }
        }

        public static bool IsMenuOpenBy(object owner)
        {
            return owner != null && ActiveMenuOwners.Contains(owner);
        }

        public static bool IsOtherMenuOpen(object caller)
        {
            if (ActiveMenuOwners.Count == 0) return false;
            if (caller != null && ActiveMenuOwners.Count == 1 && ActiveMenuOwners.Contains(caller))
            {
                return false;
            }
            return true;
        }

        public static void SetMenuPaused(object owner, bool paused)
        {
            if (owner == null) return;
            Initialize();

            bool wasPaused = IsMenuPaused;
            bool wasRuneSlow = IsRuneTimeSlowActive;

            if (paused)
            {
                ActiveMenuOwners.Add(owner);
                _runeTimeSlowActive = false;
            }
            else
            {
                ActiveMenuOwners.Remove(owner);
            }

            bool nowPaused = IsMenuPaused;
            bool nowRuneSlow = IsRuneTimeSlowActive;

            ApplyEffectiveTimeScale();

            if (wasRuneSlow != nowRuneSlow)
            {
                RuneTimeSlowChanged?.Invoke(nowRuneSlow);
            }

            if (wasPaused != nowPaused)
            {
                MenuPauseChanged?.Invoke(nowPaused);
            }
        }

        public static void SetRuneTimeSlow(bool active, float slowScale = 0.2f)
        {
            Initialize();

            if (active && IsMenuPaused)
            {
                return;
            }

            bool wasRuneSlow = IsRuneTimeSlowActive;
            _runeTimeSlowActive = active;
            if (active)
            {
                _runeSlowScale = Mathf.Clamp(slowScale, 0.02f, 1f);
            }

            bool nowRuneSlow = IsRuneTimeSlowActive;
            ApplyEffectiveTimeScale();

            if (wasRuneSlow != nowRuneSlow)
            {
                RuneTimeSlowChanged?.Invoke(nowRuneSlow);
            }
        }

        public static void ResetAll()
        {
            bool wasPaused = IsMenuPaused;
            bool wasRuneSlow = IsRuneTimeSlowActive;

            ActiveMenuOwners.Clear();
            _runeTimeSlowActive = false;
            ApplyEffectiveTimeScale();

            if (wasRuneSlow)
            {
                RuneTimeSlowChanged?.Invoke(false);
            }

            if (wasPaused)
            {
                MenuPauseChanged?.Invoke(false);
            }
        }

        private static void ApplyEffectiveTimeScale()
        {
            float targetScale;
            float targetFixedDelta;

            if (IsMenuPaused)
            {
                targetScale = 0f;
                targetFixedDelta = DefaultFixedDeltaTime;
            }
            else if (_runeTimeSlowActive)
            {
                targetScale = _runeSlowScale;
                targetFixedDelta = DefaultFixedDeltaTime * _runeSlowScale;
            }
            else
            {
                targetScale = 1f;
                targetFixedDelta = DefaultFixedDeltaTime;
            }

            bool changed = !Mathf.Approximately(EffectiveTimeScale, targetScale);
            EffectiveTimeScale = targetScale;
            Time.timeScale = targetScale;
            Time.fixedDeltaTime = targetFixedDelta;

            if (changed)
            {
                TimeScaleChanged?.Invoke(targetScale);
            }
        }
    }
}
