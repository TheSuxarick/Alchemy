using Alchemy.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Top-center uGUI Minotaur Boss health bar subscribed to <see cref="GameplayEvents.BossHudChanged"/>.
    /// Renders cleanly beneath PauseCanvas & Grimoire instead of overlapping books via OnGUI.
    /// </summary>
    public sealed class BossHealthBarView : MonoBehaviour
    {
        private static Sprite _underSprite;
        private static Sprite _progressSprite;
        private static Sprite _overSprite;
        private static bool _spritesLoaded;

        private GameObject _barRoot;
        private Image _progressFill;
        private TextMeshProUGUI _statusLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            _underSprite = null;
            _progressSprite = null;
            _overSprite = null;
            _spritesLoaded = false;
        }

        public void Initialize(RectTransform parent)
        {
            EnsureSpritesLoaded();
            BuildHierarchy(parent);

            GameplayEvents.BossHudChanged += ApplySnapshot;
            ApplySnapshot(GameplayEvents.CurrentBossSnapshot);
        }

        private void OnDestroy()
        {
            GameplayEvents.BossHudChanged -= ApplySnapshot;
        }

        private static void EnsureSpritesLoaded()
        {
            if (_spritesLoaded) return;
            _spritesLoaded = true;

            _underSprite = LoadBarSprite("UI/MinotaurHealthBar/mino_health_under");
            _progressSprite = LoadBarSprite("UI/MinotaurHealthBar/mino_health_progress");
            _overSprite = LoadBarSprite("UI/MinotaurHealthBar/mino_health_over");
        }

        private static Sprite LoadBarSprite(string resourcePath)
        {
            Sprite directSprite = Resources.Load<Sprite>(resourcePath);
            if (directSprite != null) return directSprite;

            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;

            Sprite created = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            created.hideFlags = HideFlags.HideAndDontSave;
            return created;
        }

        private void BuildHierarchy(RectTransform parent)
        {
            bool hasCustomArt = _underSprite != null && _progressSprite != null && _overSprite != null;
            float barW = 360f;
            float barH = hasCustomArt
                ? barW * (_underSprite.rect.height / Mathf.Max(1f, _underSprite.rect.width))
                : 34f;

            RectTransform rootRt = UiBuilderUtility.CreateRect("MinotaurHealthBar", parent);
            _barRoot = rootRt.gameObject;
            rootRt.anchorMin = rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -8f);
            rootRt.sizeDelta = new Vector2(barW, barH);

            if (hasCustomArt)
            {
                Image under = UiBuilderUtility.CreatePanel("Under", rootRt, Color.white, _underSprite);
                UiBuilderUtility.StretchFull(under.rectTransform, 0f);

                _progressFill = UiBuilderUtility.CreatePanel("Progress", rootRt, Color.white, _progressSprite);
                UiBuilderUtility.StretchFull(_progressFill.rectTransform, 0f);
                _progressFill.type = Image.Type.Filled;
                _progressFill.fillMethod = Image.FillMethod.Horizontal;
                _progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                _progressFill.fillAmount = 1f;

                Image over = UiBuilderUtility.CreatePanel("Over", rootRt, Color.white, _overSprite);
                UiBuilderUtility.StretchFull(over.rectTransform, 0f);

                _statusLabel = UiBuilderUtility.CreateLabel("StatusLabel", rootRt, "", 12.5f, new Color(1f, 0.86f, 0.52f));
                RectTransform lblRt = _statusLabel.rectTransform;
                lblRt.anchorMin = new Vector2(0f, 0f);
                lblRt.anchorMax = new Vector2(1f, 0f);
                lblRt.pivot = new Vector2(0.5f, 0f);
                lblRt.offsetMin = new Vector2(0f, 2f);
                lblRt.offsetMax = new Vector2(0f, 22f);
            }
            else
            {
                Image bg = UiBuilderUtility.CreatePanel("FallbackBg", rootRt, new Color(0.08f, 0.06f, 0.08f, 0.9f));
                UiBuilderUtility.StretchFull(bg.rectTransform, 0f);

                _progressFill = UiBuilderUtility.CreatePanel("FallbackFill", rootRt, new Color(0.86f, 0.22f, 0.2f, 1f));
                UiBuilderUtility.StretchFull(_progressFill.rectTransform, 3f);
                _progressFill.type = Image.Type.Filled;
                _progressFill.fillMethod = Image.FillMethod.Horizontal;
                _progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                _progressFill.fillAmount = 1f;

                _statusLabel = UiBuilderUtility.CreateLabel("StatusLabel", rootRt, "", 13f, new Color(1f, 0.86f, 0.52f));
                UiBuilderUtility.StretchFull(_statusLabel.rectTransform, 0f);
            }

            _barRoot.SetActive(false);
        }

        private void ApplySnapshot(BossHudSnapshot snapshot)
        {
            if (_barRoot == null) return;

            if (!snapshot.IsVisible)
            {
                if (_barRoot.activeSelf) _barRoot.SetActive(false);
                return;
            }

            if (!_barRoot.activeSelf) _barRoot.SetActive(true);

            if (_progressFill != null)
            {
                _progressFill.fillAmount = snapshot.HealthNormalized;
            }

            if (_statusLabel != null)
            {
                string statusTag = snapshot.ArmorState switch
                {
                    BossArmorState.ArmorCracked => "ARMOR CRACKED",
                    BossArmorState.Phase2Berserk => "PHASE 2 · BERSERK",
                    _ => "ARMORED"
                };

                _statusLabel.text =
                    $"{statusTag} · {Mathf.CeilToInt(snapshot.CurrentHealth)}/{Mathf.CeilToInt(snapshot.MaxHealth)}";
            }
        }
    }
}
