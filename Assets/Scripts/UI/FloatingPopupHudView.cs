using System.Collections.Generic;
using Alchemy.Core;
using TMPro;
using UnityEngine;

namespace Alchemy.UI
{
    /// <summary>
    /// Pooled world-to-canvas floating damage & status popups rendered with TextMeshProUGUI.
    /// Replaces FloatingPopupManager2D's 5x-label OnGUI loop and pauses cleanly when menus open.
    /// </summary>
    public sealed class FloatingPopupHudView : MonoBehaviour
    {
        private const string PopupPoolKey = "HudFloatingPopup";

        private sealed class FloatingPopupItem : MonoBehaviour, IPoolable
        {
            public RectTransform Rect;
            public TextMeshProUGUI Label;
            public Vector3 WorldPosition;
            public Vector2 Velocity;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;

            public void OnSpawnedFromPool()
            {
                Elapsed = 0f;
            }

            public void OnReturnedToPool()
            {
                if (Label != null) Label.text = string.Empty;
            }
        }

        private RectTransform _containerRect;
        private Camera _worldCamera;
        private readonly List<FloatingPopupItem> _activePopups = new List<FloatingPopupItem>(32);

        public void Initialize(RectTransform parent, Camera worldCamera)
        {
            _containerRect = (RectTransform)transform;
            _containerRect.SetParent(parent, false);
            UiBuilderUtility.StretchFull(_containerRect, 0f);
            _worldCamera = worldCamera;

            FloatingPopupBus.Requested += OnPopupRequested;
        }

        private void OnDestroy()
        {
            FloatingPopupBus.Requested -= OnPopupRequested;
            _activePopups.Clear();
        }

        private void OnPopupRequested(FloatingPopupRequest req)
        {
            PoolService pool = PoolService.Instance;
            if (pool == null || _containerRect == null) return;

            FloatingPopupItem item = pool.SpawnFactory(
                PopupPoolKey,
                CreatePopupTemplate,
                Vector3.zero,
                Quaternion.identity,
                _containerRect);
            if (item == null) return;

            item.WorldPosition = req.WorldPosition;
            item.Velocity = new Vector2(Random.Range(-0.25f, 0.25f), 1.15f);
            item.BaseColor = req.Color;
            item.Duration = req.Duration;
            item.Elapsed = 0f;

            item.Label.text = req.Text;
            item.Label.fontSize = req.FontSize;
            item.Label.color = req.Color;

            PositionPopupOnCanvas(item);
            _activePopups.Add(item);
        }

        private FloatingPopupItem CreatePopupTemplate()
        {
            TextMeshProUGUI tmp = UiBuilderUtility.CreateLabel(
                "FloatingPopup",
                _containerRect,
                "",
                14f,
                Color.white,
                TextAlignmentOptions.Center,
                FontStyles.Bold,
                addDropShadow: true);

            RectTransform rt = tmp.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(200f, 34f);

            var item = tmp.gameObject.AddComponent<FloatingPopupItem>();
            item.Rect = rt;
            item.Label = tmp;
            return item;
        }

        private void LateUpdate()
        {
            if (_activePopups.Count == 0 || TimeScaleService.IsMenuPaused) return;

            if (_worldCamera == null)
            {
                _worldCamera = Camera.main;
                if (_worldCamera == null) return;
            }

            float dt = Time.unscaledDeltaTime;

            for (int i = _activePopups.Count - 1; i >= 0; i--)
            {
                FloatingPopupItem p = _activePopups[i];
                if (p == null)
                {
                    _activePopups.RemoveAt(i);
                    continue;
                }

                p.Elapsed += dt;
                if (p.Elapsed >= p.Duration)
                {
                    _activePopups.RemoveAt(i);
                    PoolService.ReturnOrDestroy(p.gameObject);
                    continue;
                }

                p.WorldPosition += (Vector3)(p.Velocity * dt);
                p.Velocity = Vector2.Lerp(p.Velocity, new Vector2(0f, 0.35f), dt * 4f);

                float t = p.Elapsed / p.Duration;
                float alpha = t < 0.6f ? 1f : Mathf.Clamp01(1f - (t - 0.6f) / 0.4f);
                p.Label.color = new Color(p.BaseColor.r, p.BaseColor.g, p.BaseColor.b, alpha);

                PositionPopupOnCanvas(p);
            }
        }

        private void PositionPopupOnCanvas(FloatingPopupItem item)
        {
            if (_worldCamera == null) _worldCamera = Camera.main;
            if (_worldCamera == null || item.Rect == null) return;

            Vector3 screenPos = _worldCamera.WorldToScreenPoint(item.WorldPosition);
            if (screenPos.z <= 0f)
            {
                if (item.Label.enabled) item.Label.enabled = false;
                return;
            }

            if (!item.Label.enabled) item.Label.enabled = true;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_containerRect, screenPos, null, out Vector2 localPt))
            {
                item.Rect.anchoredPosition = localPt;
            }
        }
    }
}
