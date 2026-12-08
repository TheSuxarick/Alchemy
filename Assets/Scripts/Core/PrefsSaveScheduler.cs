using UnityEngine;

namespace Alchemy.Core
{
    /// <summary>
    /// Debounces PlayerPrefs.Save() calls so dragging audio/settings sliders does not trigger
    /// synchronous disk flushes every single UI frame.
    /// </summary>
    public sealed class PrefsSaveScheduler : MonoBehaviour
    {
        private const float FlushDelaySeconds = 0.4f;

        private static PrefsSaveScheduler _instance;
        private static bool _dirty;
        private static float _flushTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _dirty = false;
            _flushTimer = 0f;
        }

        public static void MarkDirty()
        {
            _dirty = true;
            _flushTimer = FlushDelaySeconds;
            EnsureRunner();
        }

        public static void FlushNow()
        {
            if (!_dirty) return;
            _dirty = false;
            _flushTimer = 0f;
            PlayerPrefs.Save();
        }

        private static void EnsureRunner()
        {
            if (_instance != null) return;

            var go = new GameObject("[PrefsSaveScheduler]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PrefsSaveScheduler>();
        }

        private void Update()
        {
            if (!_dirty) return;

            _flushTimer -= Time.unscaledDeltaTime;
            if (_flushTimer <= 0f)
            {
                FlushNow();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) FlushNow();
        }

        private void OnApplicationQuit()
        {
            FlushNow();
        }
    }
}
