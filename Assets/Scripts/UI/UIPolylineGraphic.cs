using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Single-draw-call uGUI polyline mesh renderer for multi-stroke alchemical runes
    /// (both live screen-space user strokes and normalized [0..1] template previews on pinned spell cards).
    /// Replaces hundreds of per-segment OnGUI DrawTexture + RotateAroundPivot calls.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class UIPolylineGraphic : MaskableGraphic
    {
        public struct StrokeSegmentList
        {
            public IReadOnlyList<Vector2> Points;
            public Color Color;
            public bool DrawStartMarker;
        }

        private readonly List<StrokeSegmentList> _strokes = new List<StrokeSegmentList>(8);
        private float _thickness = 4.5f;
        private bool _normalizedUnitSpace;
        private float _startMarkerHalfSize = 3f;

        public float Thickness
        {
            get => _thickness;
            set
            {
                if (!Mathf.Approximately(_thickness, value))
                {
                    _thickness = Mathf.Max(1f, value);
                    SetVerticesDirty();
                }
            }
        }

        public bool NormalizedUnitSpace
        {
            get => _normalizedUnitSpace;
            set
            {
                if (_normalizedUnitSpace != value)
                {
                    _normalizedUnitSpace = value;
                    SetVerticesDirty();
                }
            }
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void ClearStrokes()
        {
            if (_strokes.Count == 0) return;
            _strokes.Clear();
            SetVerticesDirty();
        }

        public void SetNormalizedTemplateStrokes(IReadOnlyList<List<Vector2>> normalizedStrokes, Color baseColor, float lineThickness = 2.6f)
        {
            _strokes.Clear();
            _normalizedUnitSpace = true;
            _thickness = Mathf.Max(1f, lineThickness);
            _startMarkerHalfSize = 2.6f;

            if (normalizedStrokes != null)
            {
                for (int s = 0; s < normalizedStrokes.Count; s++)
                {
                    List<Vector2> pts = normalizedStrokes[s];
                    if (pts == null || pts.Count < 2) continue;

                    Color col = s == 0
                        ? baseColor
                        : Color.Lerp(baseColor, Color.white, Mathf.Min(0.45f, s * 0.18f));

                    _strokes.Add(new StrokeSegmentList
                    {
                        Points = pts,
                        Color = col,
                        DrawStartMarker = true
                    });
                }
            }

            SetVerticesDirty();
        }

        public void BeginStrokeBatch(float lineThickness)
        {
            _strokes.Clear();
            _normalizedUnitSpace = false;
            _thickness = Mathf.Max(1f, lineThickness);
        }

        public void AddLocalStroke(IReadOnlyList<Vector2> localPoints, Color strokeColor, bool drawStartMarker = false)
        {
            if (localPoints == null || localPoints.Count < 2) return;
            _strokes.Add(new StrokeSegmentList
            {
                Points = localPoints,
                Color = strokeColor,
                DrawStartMarker = drawStartMarker
            });
        }

        public void EndStrokeBatch()
        {
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_strokes.Count == 0) return;

            Rect rect = rectTransform.rect;
            float halfW = _thickness * 0.5f;

            for (int s = 0; s < _strokes.Count; s++)
            {
                StrokeSegmentList stroke = _strokes[s];
                IReadOnlyList<Vector2> pts = stroke.Points;
                if (pts == null || pts.Count < 2) continue;

                Color32 col32 = stroke.Color;
                Vector2 prev = MapPoint(pts[0], rect);

                for (int i = 1; i < pts.Count; i++)
                {
                    Vector2 curr = MapPoint(pts[i], rect);
                    Vector2 dir = curr - prev;
                    float len = dir.magnitude;
                    if (len < 0.01f) continue;

                    dir /= len;
                    Vector2 normal = new Vector2(-dir.y, dir.x) * halfW;
                    // Slight end-cap extension so consecutive segments join without cracks
                    Vector2 cap = dir * (halfW * 0.35f);

                    Vector2 v0 = prev - cap - normal;
                    Vector2 v1 = prev - cap + normal;
                    Vector2 v2 = curr + cap + normal;
                    Vector2 v3 = curr + cap - normal;

                    AddQuad(vh, v0, v1, v2, v3, col32);
                    prev = curr;
                }

                if (stroke.DrawStartMarker)
                {
                    Vector2 start = MapPoint(pts[0], rect);
                    float m = _startMarkerHalfSize;
                    AddQuad(
                        vh,
                        new Vector2(start.x - m, start.y - m),
                        new Vector2(start.x - m, start.y + m),
                        new Vector2(start.x + m, start.y + m),
                        new Vector2(start.x + m, start.y - m),
                        new Color32(255, 255, 255, 255));
                }
            }
        }

        private Vector2 MapPoint(Vector2 pt, Rect rect)
        {
            if (!_normalizedUnitSpace) return pt;
            return new Vector2(
                rect.xMin + pt.x * rect.width,
                rect.yMin + pt.y * rect.height);
        }

        private static void AddQuad(VertexHelper vh, Vector2 v0, Vector2 v1, Vector2 v2, Vector2 v3, Color32 color)
        {
            int startIdx = vh.currentVertCount;
            vh.AddVert(new Vector3(v0.x, v0.y, 0f), color, Vector4.zero);
            vh.AddVert(new Vector3(v1.x, v1.y, 0f), color, Vector4.zero);
            vh.AddVert(new Vector3(v2.x, v2.y, 0f), color, Vector4.zero);
            vh.AddVert(new Vector3(v3.x, v3.y, 0f), color, Vector4.zero);

            vh.AddTriangle(startIdx, startIdx + 1, startIdx + 2);
            vh.AddTriangle(startIdx, startIdx + 2, startIdx + 3);
        }
    }
}
