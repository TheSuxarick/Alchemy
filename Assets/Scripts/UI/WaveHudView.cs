using Alchemy.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Top-left wave status box and animated center wave announcement banner on uGUI.
    /// Replaces WaveManager2D.OnGUI() and PvfxVfxLibrary.DrawSpriteInGui().
    /// </summary>
    public sealed class WaveHudView : MonoBehaviour
    {
        private WaveManager2D _waveManager;

        private GameObject _hudBoxRoot;
        private TextMeshProUGUI _hudWaveTitle;
        private TextMeshProUGUI _hudPhaseSub;

        private GameObject _bannerRoot;
        private CanvasGroup _bannerGroup;
        private TextMeshProUGUI _bannerTitle;
        private TextMeshProUGUI _bannerSub;
        private Image _bannerLeftVfx;
        private Image _bannerRightVfx;

        private Sprite[] _activeBannerFrames;
        private float _bannerDuration;
        private float _bannerTimer;
        private int _lastDisplayedTenths = -1;

        public void Initialize(RectTransform parent, WaveManager2D waveManager)
        {
            _waveManager = waveManager;
            BuildHierarchy(parent);

            GameplayEvents.WaveBannerRequested += OnWaveBannerRequested;
            if (_waveManager != null)
            {
                _waveManager.StateChanged += RefreshWaveBox;
                RefreshWaveBox();
            }
            else if (_hudBoxRoot != null)
            {
                _hudBoxRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            GameplayEvents.WaveBannerRequested -= OnWaveBannerRequested;
            if (_waveManager != null)
            {
                _waveManager.StateChanged -= RefreshWaveBox;
            }
        }

        private void BuildHierarchy(RectTransform parent)
        {
            // 1. Top-Left Wave Status Box
            Image boxBg = UiBuilderUtility.CreatePanel("WaveStatusBox", parent, new Color(0.06f, 0.07f, 0.1f, 0.80f));
            _hudBoxRoot = boxBg.gameObject;
            RectTransform boxRt = boxBg.rectTransform;
            boxRt.anchorMin = boxRt.anchorMax = new Vector2(0f, 1f);
            boxRt.pivot = new Vector2(0f, 1f);
            boxRt.anchoredPosition = new Vector2(16f, -14f);
            boxRt.sizeDelta = new Vector2(236f, 54f);

            _hudWaveTitle = UiBuilderUtility.CreateLabel(
                "WaveTitle",
                boxRt,
                "WAVE 1",
                16f,
                new Color(1f, 0.86f, 0.45f),
                TextAlignmentOptions.MidlineLeft);
            RectTransform wtRt = _hudWaveTitle.rectTransform;
            wtRt.anchorMin = new Vector2(0f, 1f);
            wtRt.anchorMax = new Vector2(1f, 1f);
            wtRt.pivot = new Vector2(0.5f, 1f);
            wtRt.offsetMin = new Vector2(10f, -26f);
            wtRt.offsetMax = new Vector2(-10f, -4f);

            _hudPhaseSub = UiBuilderUtility.CreateLabel(
                "WavePhase",
                boxRt,
                "",
                12.5f,
                new Color(0.88f, 0.92f, 0.98f),
                TextAlignmentOptions.MidlineLeft);
            RectTransform wsRt = _hudPhaseSub.rectTransform;
            wsRt.anchorMin = new Vector2(0f, 0f);
            wsRt.anchorMax = new Vector2(1f, 0f);
            wsRt.pivot = new Vector2(0.5f, 0f);
            wsRt.offsetMin = new Vector2(10f, 5f);
            wsRt.offsetMax = new Vector2(-10f, 25f);

            // 2. Center Wave Announcement Banner
            Image bannerBg = UiBuilderUtility.CreatePanel("WaveAnnouncementBanner", parent, new Color(0.05f, 0.05f, 0.08f, 0.84f));
            _bannerRoot = bannerBg.gameObject;
            _bannerGroup = _bannerRoot.AddComponent<CanvasGroup>();
            _bannerGroup.blocksRaycasts = false;
            _bannerGroup.interactable = false;

            RectTransform bannerRt = bannerBg.rectTransform;
            bannerRt.anchorMin = bannerRt.anchorMax = new Vector2(0.5f, 1f);
            bannerRt.pivot = new Vector2(0.5f, 1f);
            bannerRt.anchoredPosition = new Vector2(0f, -120f);
            bannerRt.sizeDelta = new Vector2(520f, 78f);

            _bannerLeftVfx = UiBuilderUtility.CreatePanel("LeftVfx", bannerRt, Color.white);
            _bannerLeftVfx.preserveAspect = true;
            RectTransform leftRt = _bannerLeftVfx.rectTransform;
            leftRt.anchorMin = leftRt.anchorMax = new Vector2(0f, 0.5f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.anchoredPosition = new Vector2(12f, 0f);
            leftRt.sizeDelta = new Vector2(64f, 64f);

            _bannerRightVfx = UiBuilderUtility.CreatePanel("RightVfx", bannerRt, Color.white);
            _bannerRightVfx.preserveAspect = true;
            RectTransform rightRt = _bannerRightVfx.rectTransform;
            rightRt.anchorMin = rightRt.anchorMax = new Vector2(1f, 0.5f);
            rightRt.pivot = new Vector2(1f, 0.5f);
            rightRt.anchoredPosition = new Vector2(-12f, 0f);
            rightRt.sizeDelta = new Vector2(64f, 64f);

            _bannerTitle = UiBuilderUtility.CreateLabel("BannerTitle", bannerRt, "", 22f, Color.white);
            RectTransform btRt = _bannerTitle.rectTransform;
            btRt.anchorMin = new Vector2(0f, 1f);
            btRt.anchorMax = new Vector2(1f, 1f);
            btRt.pivot = new Vector2(0.5f, 1f);
            btRt.offsetMin = new Vector2(80f, -42f);
            btRt.offsetMax = new Vector2(-80f, -8f);

            _bannerSub = UiBuilderUtility.CreateLabel("BannerSub", bannerRt, "", 13.5f, new Color(0.92f, 0.94f, 0.98f));
            RectTransform bsRt = _bannerSub.rectTransform;
            bsRt.anchorMin = new Vector2(0f, 0f);
            bsRt.anchorMax = new Vector2(1f, 0f);
            bsRt.pivot = new Vector2(0.5f, 0f);
            bsRt.offsetMin = new Vector2(80f, 10f);
            bsRt.offsetMax = new Vector2(-80f, 36f);

            _bannerRoot.SetActive(false);
        }

        private void RefreshWaveBox()
        {
            if (_waveManager == null || _hudWaveTitle == null) return;

            _hudWaveTitle.text = _waveManager.IsEndless
                ? $"WAVE {_waveManager.CurrentWave}"
                : $"WAVE {_waveManager.CurrentWave} / {_waveManager.totalWaves}";

            switch (_waveManager.CurrentPhase)
            {
                case WaveManager2D.WavePhase.WaveCombat:
                    _lastDisplayedTenths = -1;
                    _hudPhaseSub.text = $"ENEMIES LEFT: {_waveManager.ActiveEnemyCount}";
                    break;

                case WaveManager2D.WavePhase.BossPhase:
                    _lastDisplayedTenths = -1;
                    _hudPhaseSub.text = $"BOSS FIGHT · LEFT: {_waveManager.ActiveEnemyCount}";
                    break;

                case WaveManager2D.WavePhase.Intermission:
                    UpdateIntermissionCountdownText(force: true);
                    break;

                case WaveManager2D.WavePhase.Victory:
                    _lastDisplayedTenths = -1;
                    _hudPhaseSub.text = "ALL WAVES CLEARED";
                    break;
            }
        }

        private void UpdateIntermissionCountdownText(bool force)
        {
            if (_waveManager == null || _hudPhaseSub == null) return;

            int tenths = Mathf.CeilToInt(_waveManager.IntermissionRemaining * 10f);
            if (!force && tenths == _lastDisplayedTenths) return;

            _lastDisplayedTenths = tenths;
            _hudPhaseSub.text = $"NEXT WAVE IN: {(tenths * 0.1f):0.0}s";
        }

        private void OnWaveBannerRequested(WaveBannerPayload payload)
        {
            if (_bannerRoot == null || string.IsNullOrEmpty(payload.Title)) return;

            _bannerTitle.text = payload.Title;
            _bannerTitle.color = payload.AccentColor;
            _bannerSub.text = payload.Subtitle ?? string.Empty;

            _bannerDuration = Mathf.Max(0.5f, payload.Duration);
            _bannerTimer = _bannerDuration;
            _activeBannerFrames = payload.VfxFrames;

            bool hasFrames = _activeBannerFrames != null && _activeBannerFrames.Length > 0;
            _bannerLeftVfx.enabled = hasFrames;
            _bannerRightVfx.enabled = hasFrames;
            if (hasFrames)
            {
                _bannerLeftVfx.sprite = _activeBannerFrames[0];
                _bannerRightVfx.sprite = _activeBannerFrames[0];
            }

            _bannerGroup.alpha = 1f;
            if (!_bannerRoot.activeSelf) _bannerRoot.SetActive(true);
        }

        private void Update()
        {
            if (_waveManager != null && _waveManager.CurrentPhase == WaveManager2D.WavePhase.Intermission)
            {
                UpdateIntermissionCountdownText(force: false);
            }

            if (_bannerRoot != null && _bannerRoot.activeSelf)
            {
                _bannerTimer -= Time.deltaTime;
                if (_bannerTimer <= 0f)
                {
                    _bannerRoot.SetActive(false);
                    return;
                }

                float alpha = _bannerTimer < 0.4f ? Mathf.Clamp01(_bannerTimer / 0.4f) : 1f;
                _bannerGroup.alpha = alpha;

                if (_activeBannerFrames != null && _activeBannerFrames.Length > 0)
                {
                    float elapsed = _bannerDuration - _bannerTimer;
                    int frameIdx = Mathf.FloorToInt(elapsed * 14f) % _activeBannerFrames.Length;
                    Sprite frame = _activeBannerFrames[frameIdx];
                    _bannerLeftVfx.sprite = frame;
                    _bannerRightVfx.sprite = frame;
                }
            }
        }
    }
}
