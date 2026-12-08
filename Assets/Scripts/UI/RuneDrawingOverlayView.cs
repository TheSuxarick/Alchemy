using System.Collections.Generic;
using Alchemy.SpellDrawing;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.UI
{
    /// <summary>
    /// Full-screen uGUI rune drawing overlay active during Right-Click time-slow:
    /// darkened backdrop, pinned rune template cards, live recognition breakdown bars,
    /// and single-mesh <see cref="UIPolylineGraphic"/> user strokes.
    /// </summary>
    public sealed class RuneDrawingOverlayView : MonoBehaviour
    {
        private struct PinnedCardView
        {
            public SpellData Spell;
            public Image BorderImage;
        }

        private struct ScoreRowView
        {
            public GameObject Root;
            public Image FillBar;
            public TextMeshProUGUI Label;
        }

        private SpellDrawingController _spells;
        private RectTransform _overlayRect;
        private Image _backdrop;
        private TextMeshProUGUI _instructionLabel;
        private TextMeshProUGUI _livePredictionLabel;

        private GameObject _scoresPanelRoot;
        private RectTransform _scoresPanelRect;
        private readonly List<PinnedCardView> _pinnedCards = new List<PinnedCardView>(8);
        private readonly List<ScoreRowView> _scoreRows = new List<ScoreRowView>(8);

        private UIPolylineGraphic _userStrokesGraphic;
        private RectTransform _cursorTagRect;
        private TextMeshProUGUI _cursorTagLabel;

        private readonly List<List<Vector2>> _localStrokeBuffers = new List<List<Vector2>>(8);

        public void Initialize(RectTransform parent, SpellDrawingController spells)
        {
            _spells = spells;
            BuildHierarchy(parent);

            if (_spells != null)
            {
                _spells.TimeSlowStateChanged += OnTimeSlowStateChanged;
                _spells.StrokesUpdated += RefreshUserStrokes;
                _spells.LiveMatchUpdated += RefreshLiveBreakdown;
            }

            gameObject.SetActive(_spells != null && _spells.IsTimeSlowActive);
        }

        private void OnDestroy()
        {
            if (_spells != null)
            {
                _spells.TimeSlowStateChanged -= OnTimeSlowStateChanged;
                _spells.StrokesUpdated -= RefreshUserStrokes;
                _spells.LiveMatchUpdated -= RefreshLiveBreakdown;
            }
        }

        private void OnTimeSlowStateChanged(bool active)
        {
            if (_backdrop != null && _spells != null)
            {
                _backdrop.color = new Color(0.03f, 0.03f, 0.06f, _spells.overlayDarkness);
            }

            gameObject.SetActive(active);

            if (active)
            {
                RefreshLiveBreakdown(_spells != null ? _spells.LiveMatchResult : null);
                RefreshUserStrokes();
            }
            else
            {
                _userStrokesGraphic?.ClearStrokes();
                if (_cursorTagRect != null) _cursorTagRect.gameObject.SetActive(false);
            }
        }

        private void BuildHierarchy(RectTransform parent)
        {
            _overlayRect = (RectTransform)transform;
            _overlayRect.SetParent(parent, false);
            UiBuilderUtility.StretchFull(_overlayRect, 0f);

            float darkness = _spells != null ? _spells.overlayDarkness : 0.68f;
            _backdrop = UiBuilderUtility.CreatePanel("DarkBackdrop", _overlayRect, new Color(0.03f, 0.03f, 0.06f, darkness));
            UiBuilderUtility.StretchFull(_backdrop.rectTransform, 0f);

            BuildPinnedSpellCards();
            BuildCenterHeaders();
            BuildScoresBreakdownPanel();
            BuildUserStrokeCanvas();
        }

        private void BuildPinnedSpellCards()
        {
            _pinnedCards.Clear();
            if (_spells == null || _spells.unlockedSpells == null) return;

            const float cardW = 114f;
            const float cardH = 126f;
            const float spacing = 12f;

            var pinned = new List<SpellData>(8);
            for (int i = 0; i < _spells.unlockedSpells.Count; i++)
            {
                SpellData sp = _spells.unlockedSpells[i];
                if (sp != null && sp.pinnedToOverlay) pinned.Add(sp);
            }
            if (pinned.Count == 0) return;

            float totalW = pinned.Count * cardW + (pinned.Count - 1) * spacing;
            float startX = -totalW * 0.5f + cardW * 0.5f;

            for (int i = 0; i < pinned.Count; i++)
            {
                SpellData spell = pinned[i];
                Image border = UiBuilderUtility.CreatePanel($"PinnedCard_{spell.displayName}", _overlayRect, new Color(1f, 1f, 1f, 0.22f));
                RectTransform cardRt = border.rectTransform;
                cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 1f);
                cardRt.pivot = new Vector2(0.5f, 1f);
                cardRt.anchoredPosition = new Vector2(startX + i * (cardW + spacing), -14f);
                cardRt.sizeDelta = new Vector2(cardW, cardH);

                Image cardBg = UiBuilderUtility.CreatePanel("CardInner", cardRt, new Color(0.08f, 0.09f, 0.13f, 0.94f));
                UiBuilderUtility.StretchFull(cardBg.rectTransform, 2f);

                int strokeCount = spell.GetPrimaryStrokeCount();
                string titleText = strokeCount > 1 ? $"{spell.displayName} ({strokeCount}x)" : spell.displayName;
                TextMeshProUGUI title = UiBuilderUtility.CreateLabel("Title", cardRt, titleText, 13f, spell.spellColor);
                title.rectTransform.anchorMin = new Vector2(0f, 1f);
                title.rectTransform.anchorMax = new Vector2(1f, 1f);
                title.rectTransform.pivot = new Vector2(0.5f, 1f);
                title.rectTransform.anchoredPosition = new Vector2(0f, -4f);
                title.rectTransform.sizeDelta = new Vector2(0f, 22f);

                Image previewBox = UiBuilderUtility.CreatePanel("PreviewBox", cardRt, new Color(0.03f, 0.03f, 0.05f, 0.9f));
                RectTransform prevRt = previewBox.rectTransform;
                prevRt.anchorMin = prevRt.anchorMax = new Vector2(0.5f, 1f);
                prevRt.pivot = new Vector2(0.5f, 1f);
                prevRt.anchoredPosition = new Vector2(0f, -28f);
                float boxSize = cardW - 28f;
                prevRt.sizeDelta = new Vector2(boxSize, boxSize);

                if (spell.idealTemplates != null && spell.idealTemplates.Count > 0 && spell.idealTemplates[0] != null)
                {
                    var polyGo = new GameObject("GlyphMesh", typeof(RectTransform), typeof(CanvasRenderer), typeof(UIPolylineGraphic));
                    polyGo.transform.SetParent(prevRt, false);
                    var poly = polyGo.GetComponent<UIPolylineGraphic>();
                    UiBuilderUtility.StretchFull(poly.rectTransform, 4f);
                    poly.SetNormalizedTemplateStrokes(spell.idealTemplates[0].GetStrokes(), spell.spellColor, 2.5f);
                }

                _pinnedCards.Add(new PinnedCardView
                {
                    Spell = spell,
                    BorderImage = border
                });
            }
        }

        private void BuildCenterHeaders()
        {
            _instructionLabel = UiBuilderUtility.CreateLabel(
                "TimeSlowInstruction",
                _overlayRect,
                "TIME SLOWED (0.2x) — Draw with LEFT CLICK (Strokes: 0) | Release RIGHT CLICK to Activate",
                14f,
                new Color(0.8f, 0.9f, 1f));
            RectTransform instRt = _instructionLabel.rectTransform;
            instRt.anchorMin = new Vector2(0f, 1f);
            instRt.anchorMax = new Vector2(1f, 1f);
            instRt.pivot = new Vector2(0.5f, 1f);
            instRt.anchoredPosition = new Vector2(0f, -148f);
            instRt.sizeDelta = new Vector2(0f, 26f);

            _livePredictionLabel = UiBuilderUtility.CreateLabel(
                "LivePrediction",
                _overlayRect,
                "",
                20f,
                Color.white);
            RectTransform predRt = _livePredictionLabel.rectTransform;
            predRt.anchorMin = new Vector2(0f, 1f);
            predRt.anchorMax = new Vector2(1f, 1f);
            predRt.pivot = new Vector2(0.5f, 1f);
            predRt.anchoredPosition = new Vector2(0f, -174f);
            predRt.sizeDelta = new Vector2(0f, 30f);
        }

        private void BuildScoresBreakdownPanel()
        {
            int maxRows = _spells != null && _spells.unlockedSpells != null
                ? Mathf.Max(4, _spells.unlockedSpells.Count)
                : 6;

            Image panelBg = UiBuilderUtility.CreatePanel("LiveScoresPanel", _overlayRect, new Color(0.06f, 0.07f, 0.11f, 0.9f));
            _scoresPanelRoot = panelBg.gameObject;
            _scoresPanelRect = panelBg.rectTransform;
            _scoresPanelRect.anchorMin = _scoresPanelRect.anchorMax = new Vector2(1f, 1f);
            _scoresPanelRect.pivot = new Vector2(1f, 1f);
            _scoresPanelRect.anchoredPosition = new Vector2(-20f, -156f);
            _scoresPanelRect.sizeDelta = new Vector2(232f, 36f + maxRows * 26f);

            TextMeshProUGUI header = UiBuilderUtility.CreateLabel("Header", _scoresPanelRect, "Live Match Scores", 13f, Color.white);
            header.rectTransform.anchorMin = new Vector2(0f, 1f);
            header.rectTransform.anchorMax = new Vector2(1f, 1f);
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            header.rectTransform.sizeDelta = new Vector2(0f, 22f);

            _scoreRows.Clear();
            for (int i = 0; i < maxRows; i++)
            {
                Image rowBg = UiBuilderUtility.CreatePanel($"ScoreRow_{i}", _scoresPanelRect, new Color(0.15f, 0.16f, 0.22f, 1f));
                RectTransform rowRt = rowBg.rectTransform;
                rowRt.anchorMin = new Vector2(0f, 1f);
                rowRt.anchorMax = new Vector2(1f, 1f);
                rowRt.pivot = new Vector2(0.5f, 1f);
                rowRt.anchoredPosition = new Vector2(0f, -34f - i * 26f);
                rowRt.offsetMin = new Vector2(12f, rowRt.anchoredPosition.y - 20f);
                rowRt.offsetMax = new Vector2(-12f, rowRt.anchoredPosition.y);

                Image fillBar = UiBuilderUtility.CreatePanel("Fill", rowRt, new Color(0.45f, 0.45f, 0.5f, 0.85f));
                RectTransform fillRt = fillBar.rectTransform;
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = new Vector2(0f, 1f);
                fillRt.offsetMin = Vector2.zero;
                fillRt.offsetMax = Vector2.zero;

                TextMeshProUGUI label = UiBuilderUtility.CreateLabel("Label", rowRt, "", 12.5f, Color.white);
                UiBuilderUtility.StretchFull(label.rectTransform, 0f);

                rowBg.gameObject.SetActive(false);
                _scoreRows.Add(new ScoreRowView
                {
                    Root = rowBg.gameObject,
                    FillBar = fillBar,
                    Label = label
                });
            }

            _scoresPanelRoot.SetActive(false);
        }

        private void BuildUserStrokeCanvas()
        {
            var strokesGo = new GameObject("UserStrokesMesh", typeof(RectTransform), typeof(CanvasRenderer), typeof(UIPolylineGraphic));
            strokesGo.transform.SetParent(_overlayRect, false);
            _userStrokesGraphic = strokesGo.GetComponent<UIPolylineGraphic>();
            UiBuilderUtility.StretchFull(_userStrokesGraphic.rectTransform, 0f);

            _cursorTagLabel = UiBuilderUtility.CreateLabel(
                "LiveCursorTag",
                _overlayRect,
                "",
                16f,
                Color.white,
                TextAlignmentOptions.MidlineLeft);
            _cursorTagRect = _cursorTagLabel.rectTransform;
            _cursorTagRect.anchorMin = _cursorTagRect.anchorMax = new Vector2(0.5f, 0.5f);
            _cursorTagRect.pivot = new Vector2(0f, 0.5f);
            _cursorTagRect.sizeDelta = new Vector2(240f, 28f);
            _cursorTagRect.gameObject.SetActive(false);
        }

        private void RefreshLiveBreakdown(GlyphMatchResult match)
        {
            int strokeCount = _spells != null
                ? _spells.CompletedStrokes.Count + (_spells.IsDrawingStroke ? 1 : 0)
                : 0;

            if (_instructionLabel != null)
            {
                _instructionLabel.text =
                    $"TIME SLOWED ({(_spells != null ? _spells.slowTimeScale : 0.2f):0.0}x) — Draw with LEFT CLICK (Strokes: {strokeCount}) | Release RIGHT CLICK to Activate";
            }

            SpellData highlightSpell = (match != null && match.precisionPercent >= GlyphRecognizer.RecognitionThresholdPercent)
                ? match.bestSpell
                : null;

            for (int i = 0; i < _pinnedCards.Count; i++)
            {
                PinnedCardView card = _pinnedCards[i];
                if (card.BorderImage == null) continue;
                card.BorderImage.color = (highlightSpell != null && card.Spell == highlightSpell)
                    ? card.Spell.spellColor
                    : new Color(1f, 1f, 1f, 0.22f);
            }

            if (match == null || match.allScores.Count == 0)
            {
                if (_livePredictionLabel != null) _livePredictionLabel.text = string.Empty;
                if (_scoresPanelRoot != null && _scoresPanelRoot.activeSelf) _scoresPanelRoot.SetActive(false);
                return;
            }

            SpellData best = match.bestSpell;
            float pct = match.precisionPercent;
            bool passes = pct >= GlyphRecognizer.RecognitionThresholdPercent;

            if (_livePredictionLabel != null)
            {
                _livePredictionLabel.color = (best != null && passes) ? best.spellColor : new Color(1f, 0.5f, 0.5f);
                _livePredictionLabel.text = best != null
                    ? $"Seeing: {best.displayName.ToUpperInvariant()} ({pct:F0}%)  |  Est. Boost: {(match.boostMultiplier > 0f ? $"{match.boostMultiplier:F2}x" : "Fizzle <60%")}"
                    : $"Drawing ({match.drawnStrokeCount}-stroke rune)...";
            }

            int shown = Mathf.Min(match.allScores.Count, _scoreRows.Count);
            _scoresPanelRect.sizeDelta = new Vector2(232f, 38f + shown * 26f);
            if (!_scoresPanelRoot.activeSelf) _scoresPanelRoot.SetActive(true);

            for (int i = 0; i < _scoreRows.Count; i++)
            {
                ScoreRowView row = _scoreRows[i];
                if (i >= shown)
                {
                    if (row.Root.activeSelf) row.Root.SetActive(false);
                    continue;
                }

                SpellScoreEntry entry = match.allScores[i];
                if (!row.Root.activeSelf) row.Root.SetActive(true);

                float fill01 = Mathf.Clamp01(entry.precisionPercent / 100f);
                row.FillBar.rectTransform.anchorMax = new Vector2(fill01, 1f);
                row.FillBar.color = entry.precisionPercent >= GlyphRecognizer.RecognitionThresholdPercent
                    ? entry.spell.spellColor
                    : new Color(0.45f, 0.45f, 0.5f, 0.8f);

                string strokeTag = entry.expectedStrokeCount > 1 ? $" ({entry.expectedStrokeCount}s)" : "";
                row.Label.text = $"{entry.spell.displayName}{strokeTag}: {entry.precisionPercent:F0}%";
            }
        }

        private void RefreshUserStrokes()
        {
            if (_userStrokesGraphic == null || _spells == null) return;

            GlyphMatchResult match = _spells.LiveMatchResult;
            Color strokeColor = (match != null && match.bestSpell != null &&
                                 match.precisionPercent >= GlyphRecognizer.RecognitionThresholdPercent)
                ? match.bestSpell.spellColor
                : Color.white;

            _userStrokesGraphic.BeginStrokeBatch(5f);

            int bufferIdx = 0;
            IReadOnlyList<List<Vector2>> completed = _spells.CompletedStrokes;
            for (int s = 0; s < completed.Count; s++)
            {
                List<Vector2> localBuf = GetOrCreateLocalBuffer(bufferIdx++);
                ConvertScreenToLocalPoints(completed[s], localBuf);
                _userStrokesGraphic.AddLocalStroke(localBuf, strokeColor);
            }

            IReadOnlyList<Vector2> current = _spells.CurrentStrokePoints;
            if (current != null && current.Count >= 2)
            {
                List<Vector2> activeLocalBuf = GetOrCreateLocalBuffer(bufferIdx++);
                ConvertScreenToLocalPoints(current, activeLocalBuf);
                _userStrokesGraphic.AddLocalStroke(activeLocalBuf, strokeColor);

                if (_spells.IsDrawingStroke && match != null && match.bestSpell != null && activeLocalBuf.Count > 0)
                {
                    Vector2 tipLocal = activeLocalBuf[activeLocalBuf.Count - 1];
                    _cursorTagRect.anchoredPosition = tipLocal + new Vector2(18f, 0f);
                    _cursorTagLabel.color = strokeColor;
                    _cursorTagLabel.text = $"{match.bestSpell.displayName} {match.precisionPercent:F0}%";
                    if (!_cursorTagRect.gameObject.activeSelf) _cursorTagRect.gameObject.SetActive(true);
                }
                else if (_cursorTagRect.gameObject.activeSelf)
                {
                    _cursorTagRect.gameObject.SetActive(false);
                }
            }
            else if (_cursorTagRect != null && _cursorTagRect.gameObject.activeSelf)
            {
                _cursorTagRect.gameObject.SetActive(false);
            }

            _userStrokesGraphic.EndStrokeBatch();
        }

        private List<Vector2> GetOrCreateLocalBuffer(int index)
        {
            while (_localStrokeBuffers.Count <= index)
            {
                _localStrokeBuffers.Add(new List<Vector2>(128));
            }
            List<Vector2> buf = _localStrokeBuffers[index];
            buf.Clear();
            return buf;
        }

        private void ConvertScreenToLocalPoints(IReadOnlyList<Vector2> screenPoints, List<Vector2> localOutput)
        {
            localOutput.Clear();
            if (screenPoints == null || screenPoints.Count == 0) return;

            for (int i = 0; i < screenPoints.Count; i++)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRect, screenPoints[i], null, out Vector2 localPt))
                {
                    localOutput.Add(localPt);
                }
            }
        }
    }
}
