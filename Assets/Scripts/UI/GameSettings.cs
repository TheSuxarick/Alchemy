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
                Screen.fullScreen = value;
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
            if (PlayerPrefs.HasKey(FullscreenKey)) Screen.fullScreen = PlayerPrefs.GetInt(FullscreenKey) == 1;
            if (PlayerPrefs.HasKey(VSyncKey)) QualitySettings.vSyncCount = PlayerPrefs.GetInt(VSyncKey);
        }
    }
}
