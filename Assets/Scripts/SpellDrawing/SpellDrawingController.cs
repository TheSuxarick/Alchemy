using System;
using System.Collections.Generic;
using Alchemy.Audio;
using Alchemy.Core;
using Alchemy.Input;
using UnityEngine;

namespace Alchemy.SpellDrawing
{
    public readonly struct SpellCastPayload
    {
        public readonly SpellData Spell;
        public readonly float BoostMultiplier;

        public SpellCastPayload(SpellData spell, float boostMultiplier)
        {
            Spell = spell;
            BoostMultiplier = boostMultiplier;
        }
    }

    /// <summary>
    /// Core multi-stroke rune drawing & wand charge controller.
    /// Completely decoupled from OnGUI and direct Time.timeScale writes:
    /// coordinates time-slow via <see cref="TimeScaleService"/>, performs zero-GC recognition via
    /// <see cref="GlyphRecognizer.RecognizeInto"/>, and publishes events to Gameplay and uGUI views.
    /// </summary>
    public class SpellDrawingController : MonoBehaviour
    {
        private const float MinPointSpacingPixels = 3.5f;
        private const float LiveRecognitionMinInterval = 0.025f;

        [Header("Available Spells")]
        public List<SpellData> unlockedSpells = new List<SpellData>();

        [Header("Time Slow Settings")]
        [Range(0.05f, 0.5f)]
        public float slowTimeScale = 0.2f;
        [Range(0.3f, 0.85f)]
        public float overlayDarkness = 0.68f;

        [Header("HUD")]
        [Tooltip("Sprout Lands UI pack: Inventory_Light_Herat_Spritesheet")]
        public Texture2D heartSheet;

        [Header("Active Wand State (Read-Only Preview)")]
        public SpellData activeSpell;
        public int remainingCharges;
        public float activeBoostMultiplier = 1f;
        public float lastPrecisionPercent;
        public float lastDrawDuration;

        // Multi-stroke drawing state in bottom-up screen space (matches InputSystem & uGUI)
        private bool _isTimeSlowActive;
        private bool _isDrawingStroke;
        private readonly List<List<Vector2>> _completedStrokes = new List<List<Vector2>>(6);
        private readonly Stack<List<Vector2>> _strokeListPool = new Stack<List<Vector2>>(8);
        private readonly List<Vector2> _currentStrokePoints = new List<Vector2>(128);
        private readonly List<IReadOnlyList<Vector2>> _recognitionInputBuffer = new List<IReadOnlyList<Vector2>>(8);
        private readonly GlyphMatchResult _liveMatchBuffer = new GlyphMatchResult();
        private readonly GlyphMatchResult _finalMatchBuffer = new GlyphMatchResult();

        private bool _hasLiveMatch;
        private float _runeStartTimeUnscaled;
        private float _nextLiveMatchUnscaledTime;
        private InputReader _input;
        private bool _castDownBuffered;
        private bool _castUpBuffered;

        public bool IsTimeSlowActive => _isTimeSlowActive;
        public bool IsDrawingStroke => _isDrawingStroke;
        public IReadOnlyList<List<Vector2>> CompletedStrokes => _completedStrokes;
        public IReadOnlyList<Vector2> CurrentStrokePoints => _currentStrokePoints;
        public GlyphMatchResult LiveMatchResult => _hasLiveMatch ? _liveMatchBuffer : null;

        public event Action<SpellCastPayload> SpellCastRequested;
        public event Action<bool> TimeSlowStateChanged;
        public event Action StrokesUpdated;
        public event Action<GlyphMatchResult> LiveMatchUpdated;
        public event Action WandStateChanged;
        public event Action<string, Color, float> FeedbackRequested;

        private void Awake()
        {
            EnsureDefaultSpellsLoaded();
        }

        private void OnEnable()
        {
            _input = InputReader.Instance;
            _input.CastStarted += OnCastStarted;
            _input.CastCanceled += OnCastCanceled;
            _input.DrawCanceled += OnDrawCanceled;
            TimeScaleService.MenuPauseChanged += OnMenuPauseChanged;
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.CastStarted -= OnCastStarted;
                _input.CastCanceled -= OnCastCanceled;
                _input.DrawCanceled -= OnDrawCanceled;
            }
            TimeScaleService.MenuPauseChanged -= OnMenuPauseChanged;

            _castDownBuffered = false;
            _castUpBuffered = false;

            if (_isTimeSlowActive)
            {
                AbortTimeSlowWithoutEvaluation();
            }
        }

        private void OnCastStarted() => _castDownBuffered = true;
        private void OnCastCanceled() => _castUpBuffered = true;

        private void OnDrawCanceled()
        {
            if (_isTimeSlowActive && (_input == null || _input.IsUIMode || TimeScaleService.IsMenuPaused))
            {
                AbortTimeSlowWithoutEvaluation();
            }
        }

        private void OnMenuPauseChanged(bool menuPaused)
        {
            if (menuPaused && _isTimeSlowActive)
            {
                AbortTimeSlowWithoutEvaluation();
            }
        }

        public void EnsureDefaultSpellsLoaded()
        {
            if (unlockedSpells == null)
            {
                unlockedSpells = new List<SpellData>();
            }
            unlockedSpells.RemoveAll(s => s == null);

            if (unlockedSpells.Count == 0)
            {
                SpellData[] loaded = Resources.LoadAll<SpellData>("Spells");
                if (loaded != null && loaded.Length > 0)
                {
                    unlockedSpells.AddRange(loaded);
                }
            }

            if (unlockedSpells.Count == 0)
            {
                unlockedSpells.Add(CreateRuntimeSpell("fire", "Fire", new Color(1f, 0.35f, 0.15f)));
                unlockedSpells.Add(CreateRuntimeSpell("water", "Water", new Color(0.2f, 0.65f, 1f)));
                unlockedSpells.Add(CreateRuntimeSpell("air", "Air", new Color(0.75f, 0.95f, 1f)));
                unlockedSpells.Add(CreateRuntimeSpell("earth", "Earth", new Color(0.45f, 0.82f, 0.3f)));
            }
        }

        private static SpellData CreateRuntimeSpell(string id, string title, Color color)
        {
            var spell = ScriptableObject.CreateInstance<SpellData>();
            spell.name = title;
            spell.spellId = id;
            spell.displayName = title;
            spell.spellColor = color;
            spell.maxCharges = 10;
            spell.pinnedToOverlay = true;
            spell.SetSingleIdealTemplate(GlyphRecognizer.GenerateDefaultTemplate(id), "Default Ideal");
            return spell;
        }

        private void Update()
        {
            if (TimeScaleService.IsMenuPaused || _input == null || _input.IsUIMode)
            {
                _castDownBuffered = false;
                _castUpBuffered = false;
                return;
            }

            Vector2 pointerScreenPos = _input.PointerScreenPosition;
            bool rmbHeld = _input.IsDrawHeld;
            bool lmbDown = _castDownBuffered;
            _castDownBuffered = false;
            bool lmbHeld = _input.IsCastHeld;
            bool lmbUp = _castUpBuffered;
            _castUpBuffered = false;

            if (rmbHeld)
            {
                if (!_isTimeSlowActive)
                {
                    EnterTimeSlowMode();
                }

                if (lmbDown)
                {
                    BeginStroke(pointerScreenPos);
                }
                else if (lmbHeld && _isDrawingStroke)
                {
                    ContinueStroke(pointerScreenPos);
                }
                else if (lmbUp && _isDrawingStroke)
                {
                    CommitCurrentStroke();
                }
            }
            else
            {
                if (_isTimeSlowActive)
                {
                    if (_isDrawingStroke)
                    {
                        CommitCurrentStroke();
                    }
                    EvaluateCompletedRune();
                    ExitTimeSlowMode();
                }

                if (lmbDown)
                {
                    TryShootChargedSpell();
                }
            }
        }

        private void EnterTimeSlowMode()
        {
            _isTimeSlowActive = true;
            _isDrawingStroke = false;
            ClearCompletedStrokesToPool();
            _currentStrokePoints.Clear();
            _hasLiveMatch = false;
            _runeStartTimeUnscaled = Time.unscaledTime;
            _nextLiveMatchUnscaledTime = 0f;

            TimeScaleService.SetRuneTimeSlow(true, slowTimeScale);
            AudioManager.Instance.PlaySfx("rune_timeslow_enter", 0.7f, 0.04f);

            TimeSlowStateChanged?.Invoke(true);
            LiveMatchUpdated?.Invoke(null);
            StrokesUpdated?.Invoke();
        }

        private void ExitTimeSlowMode()
        {
            _isTimeSlowActive = false;
            _isDrawingStroke = false;
            ClearCompletedStrokesToPool();
            _currentStrokePoints.Clear();
            _hasLiveMatch = false;

            TimeScaleService.SetRuneTimeSlow(false);
            TimeSlowStateChanged?.Invoke(false);
            LiveMatchUpdated?.Invoke(null);
            StrokesUpdated?.Invoke();
        }

        private void AbortTimeSlowWithoutEvaluation()
        {
            ExitTimeSlowMode();
        }

        private void BeginStroke(Vector2 screenPos)
        {
            if (_completedStrokes.Count == 0)
            {
                _runeStartTimeUnscaled = Time.unscaledTime;
            }

            _isDrawingStroke = true;
            _currentStrokePoints.Clear();
            _currentStrokePoints.Add(screenPos);
            AudioManager.Instance.PlaySfx("rune_stroke", 0.55f, 0.08f);

            StrokesUpdated?.Invoke();
        }

        private void ContinueStroke(Vector2 screenPos)
        {
            if (_currentStrokePoints.Count > 0)
            {
                Vector2 last = _currentStrokePoints[_currentStrokePoints.Count - 1];
                if ((screenPos - last).sqrMagnitude < MinPointSpacingPixels * MinPointSpacingPixels)
                {
                    return;
                }
            }

            _currentStrokePoints.Add(screenPos);
            StrokesUpdated?.Invoke();

            if (Time.unscaledTime >= _nextLiveMatchUnscaledTime)
            {
                _nextLiveMatchUnscaledTime = Time.unscaledTime + LiveRecognitionMinInterval;
                UpdateLiveMatch();
            }
        }

        private void CommitCurrentStroke()
        {
            _isDrawingStroke = false;

            if (_currentStrokePoints.Count >= 2 && GlyphRecognizer.PathLength(_currentStrokePoints) >= 12f)
            {
                List<Vector2> pooledList = AcquireStrokeList(_currentStrokePoints.Count);
                pooledList.AddRange(_currentStrokePoints);
                _completedStrokes.Add(pooledList);
            }

            _currentStrokePoints.Clear();
            StrokesUpdated?.Invoke();
            UpdateLiveMatch();
        }

        private void UpdateLiveMatch()
        {
            FillRecognitionStrokeBuffer(includeActiveStroke: true);
            if (_recognitionInputBuffer.Count == 0)
            {
                _hasLiveMatch = false;
                LiveMatchUpdated?.Invoke(null);
                return;
            }

            float elapsed = Mathf.Max(0.05f, Time.unscaledTime - _runeStartTimeUnscaled);
            GlyphRecognizer.RecognizeInto(_recognitionInputBuffer, unlockedSpells, elapsed, _liveMatchBuffer);
            _hasLiveMatch = _liveMatchBuffer.allScores.Count > 0;
            LiveMatchUpdated?.Invoke(LiveMatchResult);
        }

        private void EvaluateCompletedRune()
        {
            FillRecognitionStrokeBuffer(includeActiveStroke: false);
            if (_recognitionInputBuffer.Count == 0)
            {
                return;
            }

            float duration = Mathf.Max(0.05f, Time.unscaledTime - _runeStartTimeUnscaled);
            GlyphRecognizer.RecognizeInto(_recognitionInputBuffer, unlockedSpells, duration, _finalMatchBuffer);

            if (_finalMatchBuffer.isRecognized && _finalMatchBuffer.bestSpell != null)
            {
                activeSpell = _finalMatchBuffer.bestSpell;
                remainingCharges = activeSpell.maxCharges;
                activeBoostMultiplier = _finalMatchBuffer.boostMultiplier;
                lastPrecisionPercent = _finalMatchBuffer.precisionPercent;
                lastDrawDuration = _finalMatchBuffer.drawDurationSeconds;

                WandStateChanged?.Invoke();
                EmitFeedback(
                    $"+{remainingCharges} {activeSpell.displayName} ({_finalMatchBuffer.boostMultiplier:F1}x)",
                    activeSpell.spellColor,
                    1.25f);
                AudioManager.Instance.PlaySfx("rune_success", 0.85f, 0.03f);
            }
            else
            {
                EmitFeedback("Fizzle!", new Color(1f, 0.35f, 0.35f), 1.0f);
                AudioManager.Instance.PlaySfx("rune_fizzle", 0.75f, 0.05f);
            }
        }

        private void FillRecognitionStrokeBuffer(bool includeActiveStroke)
        {
            _recognitionInputBuffer.Clear();
            for (int i = 0; i < _completedStrokes.Count; i++)
            {
                _recognitionInputBuffer.Add(_completedStrokes[i]);
            }

            if (includeActiveStroke &&
                _currentStrokePoints.Count >= 3 &&
                GlyphRecognizer.PathLength(_currentStrokePoints) >= 12f)
            {
                _recognitionInputBuffer.Add(_currentStrokePoints);
            }
        }

        private void TryShootChargedSpell()
        {
            if (activeSpell == null || remainingCharges <= 0)
            {
                EmitFeedback("0 Charges!", new Color(1f, 0.75f, 0.3f), 1.0f);
                AudioManager.Instance.PlaySfx("wand_empty", 0.7f, 0.05f);
                return;
            }

            remainingCharges--;
            WandStateChanged?.Invoke();

            if (activeSpell.castClip != null)
            {
                AudioManager.Instance.PlaySfx(activeSpell.castClip, 0.85f, 0.07f);
            }
            else if (!string.IsNullOrEmpty(activeSpell.NormalizedSpellId))
            {
                AudioManager.Instance.PlaySfx($"spell_{activeSpell.NormalizedSpellId}_cast", 0.85f, 0.07f);
            }

            SpellCastRequested?.Invoke(new SpellCastPayload(activeSpell, activeBoostMultiplier));

            if (remainingCharges == 0)
            {
                EmitFeedback("0 Charges!", new Color(0.85f, 0.85f, 0.9f), 1.0f);
            }
        }

        private void EmitFeedback(string text, Color color, float duration)
        {
            FeedbackRequested?.Invoke(text, color, duration);
        }

        private List<Vector2> AcquireStrokeList(int minCapacity)
        {
            if (_strokeListPool.Count > 0)
            {
                List<Vector2> list = _strokeListPool.Pop();
                list.Clear();
                if (list.Capacity < minCapacity) list.Capacity = minCapacity;
                return list;
            }
            return new List<Vector2>(Mathf.Max(32, minCapacity));
        }

        private void ClearCompletedStrokesToPool()
        {
            for (int i = 0; i < _completedStrokes.Count; i++)
            {
                List<Vector2> list = _completedStrokes[i];
                if (list != null)
                {
                    list.Clear();
                    _strokeListPool.Push(list);
                }
            }
            _completedStrokes.Clear();
        }
    }
}
