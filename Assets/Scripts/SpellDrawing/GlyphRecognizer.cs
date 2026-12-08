using System;
using System.Collections.Generic;
using UnityEngine;

namespace Alchemy.SpellDrawing
{
    [Serializable]
    public struct SpellScoreEntry
    {
        public SpellData spell;
        public float precisionPercent;
        public int expectedStrokeCount;
    }

    public sealed class GlyphMatchResult
    {
        public SpellData bestSpell;
        public float precisionPercent;
        public bool isRecognized;
        public int drawnStrokeCount;
        public float drawDurationSeconds;
        public float pathLengthPixels;
        public float speedNormalized;
        public float boostMultiplier;
        public readonly List<SpellScoreEntry> allScores = new List<SpellScoreEntry>(8);

        public void Reset()
        {
            bestSpell = null;
            precisionPercent = 0f;
            isRecognized = false;
            drawnStrokeCount = 0;
            drawDurationSeconds = 0.05f;
            pathLengthPixels = 0f;
            speedNormalized = 0f;
            boostMultiplier = 0f;
            allScores.Clear();
        }
    }

    /// <summary>
    /// Zero-allocation multi-stroke alchemical rune recognizer based on joint stroke-cloud normalization
    /// and $1/$P-style point-cloud resampling with bounded rotation and stroke-order invariance.
    /// Static spell templates are pre-normalized once on <see cref="SpellData"/>; live recognition reuses
    /// fixed scratch buffers without per-frame heap allocations.
    /// </summary>
    public static class GlyphRecognizer
    {
        public const int ResamplePointCount = 48;
        public const float RecognitionThresholdPercent = 60f;
        public const float SuperchargeThresholdPercent = 85f;

        private const int MaxBufferedStrokes = 8;
        private const float MaxRotationDegrees = 18f;
        private const float RotationStepDegrees = 4.5f;

        internal sealed class PreparedRune
        {
            public Vector2[][] Strokes;
            public float[] Windings;
            public float OverallAspect;
            public int StrokeCount;
        }

        private sealed class CandidateWorkspace
        {
            public readonly List<IReadOnlyList<Vector2>> ValidStrokes = new List<IReadOnlyList<Vector2>>(MaxBufferedStrokes);
            public readonly List<Vector2> CleanPointScratch = new List<Vector2>(256);
            public readonly List<Vector2> MergedPointsScratch = new List<Vector2>(512);
            public readonly Vector2[][] StrokeBuffers;
            public readonly float[] WindingBuffers = new float[MaxBufferedStrokes];
            public readonly Vector2[] MergedStrokeBuffer = new Vector2[ResamplePointCount];
            public readonly float[] MergedWindingBuffer = new float[1];
            public readonly Vector2[][] SingleStrokeWrapper;

            public float OverallAspect;
            public int ActiveStrokeCount;
            public float MergedAspect;
            public bool HasMergedSingleStroke;

            public CandidateWorkspace()
            {
                StrokeBuffers = new Vector2[MaxBufferedStrokes][];
                for (int i = 0; i < MaxBufferedStrokes; i++)
                {
                    StrokeBuffers[i] = new Vector2[ResamplePointCount];
                }
                SingleStrokeWrapper = new[] { MergedStrokeBuffer };
            }
        }

        private static readonly CandidateWorkspace Workspace = new CandidateWorkspace();

        private static readonly int[][] Permutations1 = { new[] { 0 } };
        private static readonly int[][] Permutations2Identity = { new[] { 0, 1 } };
        private static readonly int[][] Permutations2Any = { new[] { 0, 1 }, new[] { 1, 0 } };
        private static readonly int[][] Permutations3Identity = { new[] { 0, 1, 2 } };
        private static readonly int[][] Permutations3Any =
        {
            new[] { 0, 1, 2 },
            new[] { 0, 2, 1 },
            new[] { 1, 0, 2 },
            new[] { 1, 2, 0 },
            new[] { 2, 0, 1 },
            new[] { 2, 1, 0 }
        };

        private static readonly Dictionary<int, int[][]> IdentityOrderingsCache = new Dictionary<int, int[][]>(4);
        private static readonly Comparison<SpellScoreEntry> ScoreDescendingComparison =
            (a, b) => b.precisionPercent.CompareTo(a.precisionPercent);

        // Precomputed cos/sin table for [-18..+18] step 4.5 (9 angles)
        private static readonly float[] RotationCos;
        private static readonly float[] RotationSin;

        static GlyphRecognizer()
        {
            int steps = Mathf.RoundToInt((MaxRotationDegrees * 2f) / RotationStepDegrees) + 1;
            RotationCos = new float[steps];
            RotationSin = new float[steps];
            for (int i = 0; i < steps; i++)
            {
                float rad = (-MaxRotationDegrees + i * RotationStepDegrees) * Mathf.Deg2Rad;
                RotationCos[i] = Mathf.Cos(rad);
                RotationSin[i] = Mathf.Sin(rad);
            }
        }

        public static GlyphMatchResult Recognize(
            IReadOnlyList<Vector2> rawScreenPoints,
            IReadOnlyList<SpellData> candidateSpells,
            float drawDurationSeconds)
        {
            var single = new List<IReadOnlyList<Vector2>>(1) { rawScreenPoints };
            return Recognize(single, candidateSpells, drawDurationSeconds);
        }

        public static GlyphMatchResult Recognize(
            IReadOnlyList<IReadOnlyList<Vector2>> rawScreenStrokes,
            IReadOnlyList<SpellData> candidateSpells,
            float drawDurationSeconds)
        {
            var result = new GlyphMatchResult();
            RecognizeInto(rawScreenStrokes, candidateSpells, drawDurationSeconds, result);
            return result;
        }

        /// <summary>
        /// Zero-allocation recognition overload that writes scores into an existing <see cref="GlyphMatchResult"/>.
        /// </summary>
        public static void RecognizeInto(
            IReadOnlyList<IReadOnlyList<Vector2>> rawScreenStrokes,
            IReadOnlyList<SpellData> candidateSpells,
            float drawDurationSeconds,
            GlyphMatchResult result)
        {
            if (result == null) return;
            result.Reset();
            result.drawDurationSeconds = Mathf.Max(0.05f, drawDurationSeconds);

            if (rawScreenStrokes == null || rawScreenStrokes.Count == 0 ||
                candidateSpells == null || candidateSpells.Count == 0)
            {
                return;
            }

            List<IReadOnlyList<Vector2>> validStrokes = Workspace.ValidStrokes;
            validStrokes.Clear();
            float totalLength = 0f;

            for (int i = 0; i < rawScreenStrokes.Count && validStrokes.Count < MaxBufferedStrokes; i++)
            {
                IReadOnlyList<Vector2> stroke = rawScreenStrokes[i];
                if (stroke == null || stroke.Count < 2) continue;
                float len = PathLength(stroke);
                if (len >= 12f)
                {
                    validStrokes.Add(stroke);
                    totalLength += len;
                }
            }

            result.drawnStrokeCount = validStrokes.Count;
            result.pathLengthPixels = totalLength;
            if (validStrokes.Count == 0 || totalLength < 25f)
            {
                return;
            }

            NormalizeStrokesIntoBuffers(
                validStrokes,
                validStrokes.Count,
                Workspace.StrokeBuffers,
                Workspace.WindingBuffers,
                out Workspace.OverallAspect);
            Workspace.ActiveStrokeCount = validStrokes.Count;
            Workspace.HasMergedSingleStroke = false;

            SpellData bestSpell = null;
            float bestPrecision = 0f;

            for (int i = 0; i < candidateSpells.Count; i++)
            {
                SpellData spell = candidateSpells[i];
                if (spell == null) continue;

                IReadOnlyList<PreparedRune> preparedTemplates = spell.GetPreparedTemplates();
                if (preparedTemplates.Count == 0) continue;

                float spellBestScore = 0f;
                int expectedCount = preparedTemplates[0].StrokeCount;

                for (int t = 0; t < preparedTemplates.Count; t++)
                {
                    PreparedRune templateNorm = preparedTemplates[t];
                    if (templateNorm == null || templateNorm.StrokeCount == 0) continue;

                    float score;
                    if (validStrokes.Count == templateNorm.StrokeCount)
                    {
                        score = ComparePreparedRunes(
                            Workspace.StrokeBuffers,
                            Workspace.WindingBuffers,
                            Workspace.OverallAspect,
                            validStrokes.Count,
                            templateNorm,
                            spell.allowReverseStroke,
                            spell.allowAnyStrokeOrder);
                    }
                    else if (templateNorm.StrokeCount == 1 && validStrokes.Count > 1 && validStrokes.Count <= 4)
                    {
                        EnsureMergedSingleStrokeCandidate(validStrokes);
                        score = ComparePreparedRunes(
                            Workspace.SingleStrokeWrapper,
                            Workspace.MergedWindingBuffer,
                            Workspace.MergedAspect,
                            1,
                            templateNorm,
                            spell.allowReverseStroke,
                            spell.allowAnyStrokeOrder);
                    }
                    else
                    {
                        continue;
                    }

                    if (score > spellBestScore)
                    {
                        spellBestScore = score;
                    }
                }

                result.allScores.Add(new SpellScoreEntry
                {
                    spell = spell,
                    precisionPercent = spellBestScore,
                    expectedStrokeCount = expectedCount
                });

                if (spellBestScore > bestPrecision)
                {
                    bestPrecision = spellBestScore;
                    bestSpell = spell;
                }
            }

            result.allScores.Sort(ScoreDescendingComparison);
            result.bestSpell = bestSpell;
            result.precisionPercent = bestPrecision;
            result.isRecognized = bestSpell != null && bestPrecision >= RecognitionThresholdPercent;

            float slowCap = 1.4f + (validStrokes.Count - 1) * 0.65f;
            float fastCap = 0.28f + (validStrokes.Count - 1) * 0.22f;
            float speedNorm = Mathf.Clamp01(Mathf.InverseLerp(slowCap, fastCap, result.drawDurationSeconds));
            result.speedNormalized = speedNorm;

            if (!result.isRecognized)
            {
                result.boostMultiplier = 0f;
            }
            else
            {
                float precisionFactor = Mathf.InverseLerp(RecognitionThresholdPercent, 100f, bestPrecision);
                float precisionBonus = precisionFactor * 0.45f;
                float speedBonus = bestPrecision >= SuperchargeThresholdPercent
                    ? speedNorm * 0.30f
                    : speedNorm * 0.12f;

                result.boostMultiplier = Mathf.Clamp(1.0f + precisionBonus + speedBonus, 1.0f, 1.75f);
            }
        }

        internal static PreparedRune BuildPreparedRune(IReadOnlyList<List<Vector2>> rawStrokes)
        {
            if (rawStrokes == null || rawStrokes.Count == 0) return null;

            int count = Mathf.Min(rawStrokes.Count, MaxBufferedStrokes);
            var strokes = new Vector2[count][];
            var windings = new float[count];
            for (int i = 0; i < count; i++)
            {
                strokes[i] = new Vector2[ResamplePointCount];
            }

            NormalizeStrokesIntoBuffers(rawStrokes, count, strokes, windings, out float aspect);

            return new PreparedRune
            {
                Strokes = strokes,
                Windings = windings,
                OverallAspect = aspect,
                StrokeCount = count
            };
        }

        private static void EnsureMergedSingleStrokeCandidate(List<IReadOnlyList<Vector2>> validStrokes)
        {
            if (Workspace.HasMergedSingleStroke) return;

            List<Vector2> merged = Workspace.MergedPointsScratch;
            merged.Clear();
            for (int s = 0; s < validStrokes.Count; s++)
            {
                IReadOnlyList<Vector2> st = validStrokes[s];
                for (int p = 0; p < st.Count; p++)
                {
                    merged.Add(st[p]);
                }
            }

            ResampleInto(merged, Workspace.MergedStrokeBuffer, Workspace.CleanPointScratch);
            Workspace.MergedWindingBuffer[0] = CalculateTotalWinding(Workspace.MergedStrokeBuffer);
            NormalizeStrokeArrayCloud(Workspace.SingleStrokeWrapper, 1, out Workspace.MergedAspect);
            Workspace.HasMergedSingleStroke = true;
        }

        private static void NormalizeStrokesIntoBuffers<TList>(
            IReadOnlyList<TList> rawStrokes,
            int strokeCount,
            Vector2[][] destStrokes,
            float[] destWindings,
            out float overallAspect)
            where TList : IReadOnlyList<Vector2>
        {
            for (int i = 0; i < strokeCount; i++)
            {
                ResampleInto(rawStrokes[i], destStrokes[i], Workspace.CleanPointScratch);
                destWindings[i] = CalculateTotalWinding(destStrokes[i]);
            }

            NormalizeStrokeArrayCloud(destStrokes, strokeCount, out overallAspect);
        }

        private static void NormalizeStrokeArrayCloud(Vector2[][] strokes, int strokeCount, out float overallAspect)
        {
            int totalPoints = strokeCount * ResamplePointCount;
            if (totalPoints == 0)
            {
                overallAspect = 1f;
                return;
            }

            Vector2 sum = Vector2.zero;
            for (int s = 0; s < strokeCount; s++)
            {
                Vector2[] stroke = strokes[s];
                for (int i = 0; i < ResamplePointCount; i++)
                {
                    sum += stroke[i];
                }
            }

            Vector2 centroid = sum / totalPoints;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            for (int s = 0; s < strokeCount; s++)
            {
                Vector2[] stroke = strokes[s];
                for (int i = 0; i < ResamplePointCount; i++)
                {
                    Vector2 centered = stroke[i] - centroid;
                    stroke[i] = centered;
                    if (centered.x < minX) minX = centered.x;
                    if (centered.x > maxX) maxX = centered.x;
                    if (centered.y < minY) minY = centered.y;
                    if (centered.y > maxY) maxY = centered.y;
                }
            }

            float width = Mathf.Max(0.0001f, maxX - minX);
            float height = Mathf.Max(0.0001f, maxY - minY);
            float maxDim = Mathf.Max(width, height);
            float minDim = Mathf.Min(width, height);

            overallAspect = Mathf.Clamp01(minDim / maxDim);
            float blendNonUniform = Mathf.InverseLerp(0.18f, 0.45f, overallAspect);
            float invScaleX = 1f / Mathf.Lerp(maxDim, width, blendNonUniform);
            float invScaleY = 1f / Mathf.Lerp(maxDim, height, blendNonUniform);

            for (int s = 0; s < strokeCount; s++)
            {
                Vector2[] stroke = strokes[s];
                for (int i = 0; i < ResamplePointCount; i++)
                {
                    stroke[i].x *= invScaleX;
                    stroke[i].y *= invScaleY;
                }
            }
        }

        private static float ComparePreparedRunes(
            Vector2[][] candidateStrokes,
            float[] candidateWindings,
            float candidateAspect,
            int strokeCount,
            PreparedRune template,
            bool allowReverse,
            bool allowAnyOrder)
        {
            if (strokeCount == 0 || strokeCount != template.StrokeCount) return 0f;

            int[][] orderings = GetStrokeOrderings(strokeCount, allowAnyOrder);
            float bestScore = 0f;
            int rotCount = RotationCos.Length;

            float aspectDiff = Mathf.Abs(candidateAspect - template.OverallAspect);
            float aspectPenalty = Mathf.Clamp01(aspectDiff - 0.35f) * 0.15f;

            for (int o = 0; o < orderings.Length; o++)
            {
                int[] order = orderings[o];

                float totalWindingDiff = 0f;
                for (int s = 0; s < strokeCount; s++)
                {
                    totalWindingDiff += Mathf.Abs(candidateWindings[s] - template.Windings[order[s]]);
                }
                float avgWindingDiff = totalWindingDiff / strokeCount;
                float windingPenalty = Mathf.Clamp01(avgWindingDiff / (Mathf.PI * 3.0f)) * 0.18f;

                for (int r = 0; r < rotCount; r++)
                {
                    float cos = RotationCos[r];
                    float sin = RotationSin[r];
                    float totalDist = 0f;

                    for (int s = 0; s < strokeCount; s++)
                    {
                        Vector2[] cStroke = candidateStrokes[s];
                        Vector2[] tStroke = template.Strokes[order[s]];
                        totalDist += BestPathDistanceRotated(cStroke, tStroke, cos, sin, allowReverse);
                    }

                    float avgDist = totalDist / strokeCount;
                    float spatialSimilarity = Mathf.Clamp01(1f - avgDist / 0.36f);
                    float combined = Mathf.Clamp01(spatialSimilarity - windingPenalty - aspectPenalty);
                    float curved = Mathf.Pow(combined, 0.85f) * 100f;

                    if (curved > bestScore)
                    {
                        bestScore = curved;
                    }
                }
            }

            return Mathf.Clamp(bestScore, 0f, 99.9f);
        }

        private static int[][] GetStrokeOrderings(int count, bool allowAnyOrder)
        {
            if (count <= 1) return Permutations1;
            if (count == 2) return allowAnyOrder ? Permutations2Any : Permutations2Identity;
            if (count == 3) return allowAnyOrder ? Permutations3Any : Permutations3Identity;

            if (!IdentityOrderingsCache.TryGetValue(count, out int[][] cached))
            {
                var identity = new int[count];
                for (int i = 0; i < count; i++) identity[i] = i;
                cached = new[] { identity };
                IdentityOrderingsCache[count] = cached;
            }
            return cached;
        }

        /// <summary>
        /// Normalizes all strokes jointly into [0..1] canvas coordinates, preserving relative
        /// positions and sizes between strokes (used by Spell Glyph Studio & Editor tools).
        /// </summary>
        public static List<List<Vector2>> NormalizeMultiStrokesToUnitBox(
            IReadOnlyList<IReadOnlyList<Vector2>> rawStrokes,
            float padding = 0.12f)
        {
            var result = new List<List<Vector2>>();
            if (rawStrokes == null || rawStrokes.Count == 0) return result;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            int totalPts = 0;

            for (int s = 0; s < rawStrokes.Count; s++)
            {
                IReadOnlyList<Vector2> st = rawStrokes[s];
                if (st == null) continue;
                for (int i = 0; i < st.Count; i++)
                {
                    Vector2 p = st[i];
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                    totalPts++;
                }
            }

            if (totalPts == 0) return result;

            Rect bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
            float maxDim = Mathf.Max(bounds.width, bounds.height, 0.0001f);
            Vector2 center = bounds.center;
            float usableSpan = 1f - padding * 2f;

            for (int s = 0; s < rawStrokes.Count; s++)
            {
                IReadOnlyList<Vector2> stroke = rawStrokes[s];
                if (stroke == null || stroke.Count < 2) continue;

                var normStroke = new List<Vector2>(stroke.Count);
                for (int i = 0; i < stroke.Count; i++)
                {
                    Vector2 offset = (stroke[i] - center) / maxDim;
                    normStroke.Add(new Vector2(0.5f + offset.x * usableSpan, 0.5f + offset.y * usableSpan));
                }
                result.Add(Resample(normStroke, ResamplePointCount));
            }

            return result;
        }

        public static List<Vector2> NormalizePointsToUnitBox(IReadOnlyList<Vector2> rawPoints, float padding = 0.1f)
        {
            var multi = NormalizeMultiStrokesToUnitBox(new List<IReadOnlyList<Vector2>>(1) { rawPoints }, padding);
            return multi.Count > 0 ? multi[0] : new List<Vector2>();
        }

        public static List<Vector2> Resample(IReadOnlyList<Vector2> points, int targetCount)
        {
            if (points == null || points.Count == 0 || targetCount <= 0)
            {
                return new List<Vector2>();
            }

            var buffer = new Vector2[targetCount];
            var scratch = new List<Vector2>(points.Count);
            ResampleInto(points, buffer, scratch);
            return new List<Vector2>(buffer);
        }

        /// <summary>
        /// Single-pass O(N) polyline resampler with zero List.Insert shifts and zero heap allocations.
        /// </summary>
        private static void ResampleInto(IReadOnlyList<Vector2> points, Vector2[] destination, List<Vector2> cleanScratch)
        {
            int targetCount = destination.Length;
            cleanScratch.Clear();

            if (points != null)
            {
                for (int i = 0; i < points.Count; i++)
                {
                    Vector2 pt = points[i];
                    if (cleanScratch.Count == 0 || (cleanScratch[cleanScratch.Count - 1] - pt).sqrMagnitude > 1e-8f)
                    {
                        cleanScratch.Add(pt);
                    }
                }
            }

            if (cleanScratch.Count == 0)
            {
                Array.Clear(destination, 0, targetCount);
                return;
            }

            if (cleanScratch.Count == 1 || targetCount == 1)
            {
                Vector2 only = cleanScratch[0];
                for (int i = 0; i < targetCount; i++) destination[i] = only;
                return;
            }

            float totalLength = PathLength(cleanScratch);
            if (totalLength <= 1e-5f)
            {
                Vector2 first = cleanScratch[0];
                for (int i = 0; i < targetCount; i++) destination[i] = first;
                return;
            }

            float interval = totalLength / (targetCount - 1);
            float accumulated = 0f;
            int outIndex = 0;
            destination[outIndex++] = cleanScratch[0];

            for (int i = 1; i < cleanScratch.Count && outIndex < targetCount; i++)
            {
                Vector2 segStart = cleanScratch[i - 1];
                Vector2 segEnd = cleanScratch[i];
                float remainingSeg = Vector2.Distance(segStart, segEnd);
                if (remainingSeg <= 1e-6f) continue;

                while (accumulated + remainingSeg >= interval && outIndex < targetCount)
                {
                    float needed = interval - accumulated;
                    float t = needed / remainingSeg;
                    Vector2 newPoint = Vector2.LerpUnclamped(segStart, segEnd, t);
                    destination[outIndex++] = newPoint;

                    segStart = newPoint;
                    remainingSeg -= needed;
                    accumulated = 0f;
                }

                accumulated += remainingSeg;
            }

            Vector2 tail = cleanScratch[cleanScratch.Count - 1];
            while (outIndex < targetCount)
            {
                destination[outIndex++] = tail;
            }
        }

        private static float CalculateTotalWinding(Vector2[] points)
        {
            if (points == null || points.Length < 3) return 0f;
            float totalAbsAngle = 0f;
            for (int i = 1; i < points.Length - 1; i++)
            {
                Vector2 v1 = points[i] - points[i - 1];
                Vector2 v2 = points[i + 1] - points[i];
                if (v1.sqrMagnitude > 1e-6f && v2.sqrMagnitude > 1e-6f)
                {
                    float angle = Vector2.SignedAngle(v1, v2) * Mathf.Deg2Rad;
                    totalAbsAngle += Mathf.Abs(angle);
                }
            }
            return totalAbsAngle;
        }

        private static float BestPathDistanceRotated(
            Vector2[] a,
            Vector2[] b,
            float cos,
            float sin,
            bool allowReverse)
        {
            int count = Mathf.Min(a.Length, b.Length);
            if (count == 0) return float.MaxValue;

            float best = PathDistanceRotated(a, b, count, cos, sin, reverseTemplate: false, shift: 0);
            if (allowReverse)
            {
                float rev = PathDistanceRotated(a, b, count, cos, sin, reverseTemplate: true, shift: 0);
                if (rev < best) best = rev;
            }

            bool isClosedLoop = (b[0] - b[count - 1]).sqrMagnitude < 0.1225f ||
                                (a[0] - a[count - 1]).sqrMagnitude < 0.1225f;
            if (isClosedLoop)
            {
                const int shiftStep = 3;
                for (int shift = shiftStep; shift < count; shift += shiftStep)
                {
                    float dFwd = PathDistanceRotated(a, b, count, cos, sin, reverseTemplate: false, shift: shift);
                    if (dFwd < best) best = dFwd;

                    if (allowReverse)
                    {
                        float dRev = PathDistanceRotated(a, b, count, cos, sin, reverseTemplate: true, shift: shift);
                        if (dRev < best) best = dRev;
                    }
                }
            }

            return best;
        }

        private static float PathDistanceRotated(
            Vector2[] a,
            Vector2[] b,
            int count,
            float cos,
            float sin,
            bool reverseTemplate,
            int shift)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = a[i];
                float rx = p.x * cos - p.y * sin;
                float ry = p.x * sin + p.y * cos;

                int bIdx = (i + shift) % count;
                if (reverseTemplate)
                {
                    bIdx = count - 1 - bIdx;
                }

                Vector2 target = b[bIdx];
                float dx = rx - target.x;
                float dy = ry - target.y;
                sum += Mathf.Sqrt(dx * dx + dy * dy);
            }

            return sum / count;
        }

        public static float PathLength(IReadOnlyList<Vector2> points)
        {
            if (points == null || points.Count < 2) return 0f;
            float length = 0f;
            Vector2 prev = points[0];
            for (int i = 1; i < points.Count; i++)
            {
                Vector2 curr = points[i];
                length += Vector2.Distance(prev, curr);
                prev = curr;
            }
            return length;
        }

        public static List<Vector2> GenerateDefaultTemplate(string elementId)
        {
            var pts = new List<Vector2>(48);
            if (string.IsNullOrEmpty(elementId)) return pts;

            switch (elementId.ToLowerInvariant())
            {
                case "fire":
                    AddLineSegment(pts, new Vector2(0.18f, 0.20f), new Vector2(0.50f, 0.85f), 16);
                    AddLineSegment(pts, new Vector2(0.50f, 0.85f), new Vector2(0.82f, 0.20f), 16);
                    AddLineSegment(pts, new Vector2(0.82f, 0.20f), new Vector2(0.18f, 0.20f), 16);
                    break;

                case "water":
                    for (int i = 0; i < 48; i++)
                    {
                        float t = i / 47f;
                        float x = Mathf.Lerp(0.12f, 0.88f, t);
                        float y = 0.50f + Mathf.Sin(t * Mathf.PI * 2f) * 0.24f;
                        pts.Add(new Vector2(x, y));
                    }
                    break;

                case "air":
                    for (int i = 0; i < 48; i++)
                    {
                        float t = i / 47f;
                        float angle = t * Mathf.PI * 3.8f;
                        float radius = Mathf.Lerp(0.05f, 0.40f, t);
                        pts.Add(new Vector2(0.50f + Mathf.Cos(angle) * radius, 0.50f + Mathf.Sin(angle) * radius));
                    }
                    break;

                case "earth":
                    AddLineSegment(pts, new Vector2(0.22f, 0.78f), new Vector2(0.78f, 0.78f), 12);
                    AddLineSegment(pts, new Vector2(0.78f, 0.78f), new Vector2(0.78f, 0.22f), 12);
                    AddLineSegment(pts, new Vector2(0.78f, 0.22f), new Vector2(0.22f, 0.22f), 12);
                    AddLineSegment(pts, new Vector2(0.22f, 0.22f), new Vector2(0.22f, 0.78f), 12);
                    break;
            }
            return pts;
        }

        private static void AddLineSegment(List<Vector2> list, Vector2 from, Vector2 to, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                list.Add(Vector2.Lerp(from, to, t));
            }
        }
    }
}
