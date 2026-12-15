using Alchemy.Audio;
using Alchemy.Core;
using UnityEngine;

namespace Alchemy.UI
{
    /// <summary>
    /// Player settings shared by the main menu and the pause menu, saved in PlayerPrefs via <see cref="PrefsSaveScheduler"/>.
    /// Screen settings are only applied once the player has chosen them, so first launch keeps build defaults.
    /// </summary>
    public static class GameSettings
    {
        private const string FullscreenKey = "Fullscreen";
        private const string VSyncKey = "VSync";

        public static bool Fullscreen
        {
            get => PlayerPrefs.HasKey(FullscreenKey) ? PlayerPrefs.GetInt(FullscreenKey) == 1 : Screen.fullScreen;
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                PrefsSaveScheduler.MarkDirty();
                ApplyFullscreen(value);
            }
        }

        /// <summary>
        /// Setting <c>Screen.fullScreen</c> alone keeps the current resolution, so leaving fullscreen gave a
        /// borderless screen-sized window and entering it from a small window stayed small. Set the mode and
        /// resolution together instead: native desktop size when fullscreen, a centered 2/3-size window otherwise.
        /// </summary>
        private static void ApplyFullscreen(bool on)
        {
            int nativeW = Display.main.systemWidth;
            int nativeH = Display.main.systemHeight;
            if (on)
            {
                Screen.SetResolution(nativeW, nativeH, FullScreenMode.FullScreenWindow);
            }
            else
            {
                int w = Mathf.RoundToInt(nativeW * 2f / 3f);
                int h = Mathf.RoundToInt(nativeH * 2f / 3f);
                Screen.SetResolution(w, h, FullScreenMode.Windowed);
            }
        }

        public static bool VSync
        {
            get => PlayerPrefs.HasKey(VSyncKey) ? PlayerPrefs.GetInt(VSyncKey) == 1 : QualitySettings.vSyncCount > 0;
            set
            {
                PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
                PrefsSaveScheduler.MarkDirty();
                QualitySettings.vSyncCount = value ? 1 : 0;
            }
        }

        public static void RestoreDefaults()
        {
            AudioManager.Instance.SetMasterVolume(1f);
            AudioManager.Instance.SetMusicVolume(1f);
            AudioManager.Instance.SetSfxVolume(1f);
            Fullscreen = true;
            VSync = true;
            PrefsSaveScheduler.FlushNow();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplySaved()
        {
            if (PlayerPrefs.HasKey(FullscreenKey)) ApplyFullscreen(PlayerPrefs.GetInt(FullscreenKey) == 1);
            if (PlayerPrefs.HasKey(VSyncKey)) QualitySettings.vSyncCount = PlayerPrefs.GetInt(VSyncKey);
        }
    }
}
