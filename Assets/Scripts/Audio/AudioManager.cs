using System;
using System.Collections.Generic;
using Alchemy.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Alchemy.Audio
{
    /// <summary>
    /// Centralized audio manager handling pooled SFX playback, scene-aware looping music with
    /// crossfades, automatic rune time-slow ducking via <see cref="TimeScaleService"/>, and debounced volume persistence.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour
    {
        public const string MasterVolumePrefsKey = "MasterVolume";
        public const string MusicVolumePrefsKey = "MusicVolume";
        public const string SfxVolumePrefsKey = "SfxVolume";

        private const int SfxPoolSize = 16;
        private const float BaseMusicVolume = 0.42f;
        private const float TimeSlowDuckMultiplier = 0.35f;

        private static AudioManager _instance;

        private readonly Dictionary<string, AudioClip> _sfxKeyCache = new Dictionary<string, AudioClip>(32, StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> _musicKeyCache = new Dictionary<string, AudioClip>(8, StringComparer.OrdinalIgnoreCase);
        private readonly List<AudioSource> _sfxPool = new List<AudioSource>(SfxPoolSize);
        private int _nextPoolIndex;

        private AudioSource _musicPrimary;
        private AudioSource _musicSecondary;
        private string _currentMusicKey;
        private float _musicFadeT = 1f;
        private float _duckMultiplier = 1f;
        private float _targetDuckMultiplier = 1f;

        /// <summary>Player's music level (0..1), applied on top of the master volume.</summary>
        public float MusicVolume { get; private set; } = 1f;

        /// <summary>Player's sound-effects level (0..1), applied on top of the master volume.</summary>
        public float SfxVolume { get; private set; } = 1f;

        public static AudioManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    EnsureCreated();
                }
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDomainState()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            EnsureCreated();
        }

        private static void EnsureCreated()
        {
            if (_instance != null) return;

            var existing = FindAnyObjectByType<AudioManager>();
            if (existing != null)
            {
                _instance = existing;
                return;
            }

            var go = new GameObject("[AudioManager]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AudioManager>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumePrefsKey, 1f));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumePrefsKey, 1f));

            _musicPrimary = CreateSource("MusicPrimary", loop: true);
            _musicSecondary = CreateSource("MusicSecondary", loop: true);

            for (int i = 0; i < SfxPoolSize; i++)
            {
                _sfxPool.Add(CreateSource($"Sfx_{i}", loop: false));
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
            TimeScaleService.RuneTimeSlowChanged += SetTimeSlowDuck;
            UpdateMusicForScene(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                TimeScaleService.RuneTimeSlowChanged -= SetTimeSlowDuck;
                _instance = null;
            }
        }

        private AudioSource CreateSource(string childName, bool loop)
        {
            var child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.ignoreListenerPause = true;
            return src;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _targetDuckMultiplier = 1f;
            UpdateMusicForScene(scene.name);
        }

        private void UpdateMusicForScene(string sceneName)
        {
            bool isMenu = !string.IsNullOrEmpty(sceneName) &&
                          sceneName.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0;
            PlayMusic(isMenu ? "music_menu" : "music_gameplay");
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (!Mathf.Approximately(_duckMultiplier, _targetDuckMultiplier))
            {
                _duckMultiplier = Mathf.MoveTowards(_duckMultiplier, _targetDuckMultiplier, dt * 4.5f);
            }

            if (_musicFadeT < 1f)
            {
                _musicFadeT = Mathf.Min(1f, _musicFadeT + dt * 1.4f);
                if (_musicFadeT >= 1f && _musicSecondary.isPlaying)
                {
                    _musicSecondary.Stop();
                }
            }

            float targetVol = BaseMusicVolume * _duckMultiplier * MusicVolume;
            float primaryVol = targetVol * _musicFadeT;
            if (!Mathf.Approximately(_musicPrimary.volume, primaryVol))
            {
                _musicPrimary.volume = primaryVol;
            }

            if (_musicSecondary.isPlaying)
            {
                float secondaryVol = targetVol * (1f - _musicFadeT);
                if (!Mathf.Approximately(_musicSecondary.volume, secondaryVol))
                {
                    _musicSecondary.volume = secondaryVol;
                }
            }
        }

        public void SetMasterVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            AudioListener.volume = clamped;
            PlayerPrefs.SetFloat(MasterVolumePrefsKey, clamped);
            PrefsSaveScheduler.MarkDirty();
        }

        public void SetMusicVolume(float volume)
        {
            MusicVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MusicVolumePrefsKey, MusicVolume);
            PrefsSaveScheduler.MarkDirty();
        }

        public void SetSfxVolume(float volume)
        {
            SfxVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(SfxVolumePrefsKey, SfxVolume);
            PrefsSaveScheduler.MarkDirty();
        }

        public void SetTimeSlowDuck(bool active)
        {
            _targetDuckMultiplier = active ? TimeSlowDuckMultiplier : 1f;
        }

        public void PlayMusic(string musicName)
        {
            if (string.IsNullOrEmpty(musicName) ||
                string.Equals(_currentMusicKey, musicName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            AudioClip clip = LoadMusicClip(musicName);
            if (clip == null) return;

            _currentMusicKey = musicName;
            (_musicPrimary, _musicSecondary) = (_musicSecondary, _musicPrimary);

            _musicPrimary.clip = clip;
            _musicPrimary.volume = 0f;
            _musicPrimary.Play();
            _musicFadeT = _musicSecondary.isPlaying ? 0f : 1f;
        }

        public void PlayUi(string sfxName, float volume = 0.85f)
        {
            PlaySfx(sfxName, volume, pitchJitter: 0f);
        }

        public void PlaySfx(string sfxName, float volume = 1f, float pitchJitter = 0.06f)
        {
            if (string.IsNullOrEmpty(sfxName)) return;
            AudioClip clip = LoadSfxClip(sfxName);
            PlaySfx(clip, volume, pitchJitter);
        }

        public void PlaySfx(AudioClip clip, float volume = 1f, float pitchJitter = 0.06f)
        {
            if (clip == null || _sfxPool.Count == 0 || SfxVolume <= 0.0001f) return;

            AudioSource src = AcquireSfxSource();
            src.pitch = pitchJitter > 0f ? 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter) : 1f;
            src.PlayOneShot(clip, Mathf.Clamp01(volume) * SfxVolume);
        }

        private AudioSource AcquireSfxSource()
        {
            int count = _sfxPool.Count;
            for (int i = 0; i < count; i++)
            {
                int idx = (_nextPoolIndex + i) % count;
                if (!_sfxPool[idx].isPlaying)
                {
                    _nextPoolIndex = (idx + 1) % count;
                    return _sfxPool[idx];
                }
            }

            AudioSource fallback = _sfxPool[_nextPoolIndex];
            _nextPoolIndex = (_nextPoolIndex + 1) % count;
            return fallback;
        }

        private AudioClip LoadSfxClip(string sfxName)
        {
            if (_sfxKeyCache.TryGetValue(sfxName, out AudioClip cached))
            {
                return cached;
            }

            AudioClip loaded = Resources.Load<AudioClip>("Audio/SFX/" + sfxName);
            _sfxKeyCache[sfxName] = loaded;
            return loaded;
        }

        private AudioClip LoadMusicClip(string musicName)
        {
            if (_musicKeyCache.TryGetValue(musicName, out AudioClip cached))
            {
                return cached;
            }

            AudioClip loaded = Resources.Load<AudioClip>("Audio/Music/" + musicName);
            _musicKeyCache[musicName] = loaded;
            return loaded;
        }
    }
}
