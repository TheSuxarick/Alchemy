using System;
using Alchemy.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Alchemy.Input
{
    /// <summary>
    /// Centralized input service wrapping <see cref="InputSystem_Actions"/>.
    /// Owns Gameplay vs UI action map switching, drawing-mode guards, and binding override persistence.
    /// </summary>
    public sealed class InputReader : MonoBehaviour, InputSystem_Actions.IPlayerActions, InputSystem_Actions.IUIActions, InputSystem_Actions.IDebugActions
    {
        public const string BindingOverridesPrefsKey = "InputBindingOverrides";

        private static InputReader _instance;

        public static InputReader Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<InputReader>();
                    if (_instance == null)
                    {
                        var go = new GameObject("[InputReader]");
                        _instance = go.AddComponent<InputReader>();
                    }
                }
                return _instance;
            }
        }

        private InputSystem_Actions _actions;
        private int _modeSwitchFrame = -1;

        public bool IsUIMode { get; private set; }
        public bool IsDrawHeld { get; private set; }
        public bool IsCastHeld { get; private set; }

        public Vector2 Move => _actions != null && _actions.Player.enabled
            ? _actions.Player.Move.ReadValue<Vector2>()
            : Vector2.zero;

        public Vector2 PointerScreenPosition
        {
            get
            {
                if (_actions == null) return Vector2.zero;
                return _actions.Player.enabled
                    ? _actions.Player.PointerPosition.ReadValue<Vector2>()
                    : _actions.UI.Point.ReadValue<Vector2>();
            }
        }

        public event Action DashPressed;
        public event Action DrawStarted;
        public event Action DrawCanceled;
        public event Action CastStarted;
        public event Action CastCanceled;
        public event Action PausePressed;
        public event Action ToggleGrimoirePressed;
        public event Action InteractPressed;
        public event Action UseHealPotionPressed;
        public event Action UseManaPotionPressed;
        public event Action CancelPressed;
        public event Action CloseGrimoirePressed;
        public event Action ToggleConsolePressed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDomainState()
        {
            _instance = null;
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

            _actions = new InputSystem_Actions();
            _actions.Player.SetCallbacks(this);
            _actions.UI.SetCallbacks(this);
            _actions.Debug.SetCallbacks(this);
            LoadBindingOverrides();

            // The Debug map stays enabled in both Gameplay and UI modes.
            _actions.Debug.Enable();

            SetGameplayMode();
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            _instance = null;

            if (_actions != null)
            {
                _actions.Player.RemoveCallbacks(this);
                _actions.UI.RemoveCallbacks(this);
                _actions.Debug.RemoveCallbacks(this);
                _actions.Disable();
                _actions.Dispose();
                _actions = null;
            }
        }

        /// <summary>Enables Gameplay actions and disables UI overlay actions.</summary>
        public void SetGameplayMode()
        {
            if (_actions == null) return;
            _modeSwitchFrame = Time.frameCount;
            IsUIMode = false;
            _actions.UI.Disable();
            _actions.Player.Enable();
        }

        /// <summary>Enables UI overlay actions and disables Gameplay actions.</summary>
        public void SetUIMode()
        {
            if (_actions == null) return;
            _modeSwitchFrame = Time.frameCount;
            IsUIMode = true;

            if (IsCastHeld)
            {
                IsCastHeld = false;
                CastCanceled?.Invoke();
            }

            if (IsDrawHeld)
            {
                IsDrawHeld = false;
                DrawCanceled?.Invoke();
            }

            _actions.Player.Disable();
            _actions.UI.Enable();
        }

        public InputActionAsset GetActionAsset() => _actions?.asset;

        /// <summary>Keyboard key that opens the grimoire, as shown on screen (honours rebinds). Falls back to "E".</summary>
        public string GetToggleGrimoireKeyLabel()
        {
            if (_actions == null) return "E";
            InputAction action = _actions.Player.ToggleGrimoire;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (binding.isComposite || binding.isPartOfComposite) continue;
                if (!binding.effectivePath.StartsWith("<Keyboard>", StringComparison.Ordinal)) continue;
                string label = action.GetBindingDisplayString(i);
                if (!string.IsNullOrEmpty(label)) return label.ToUpperInvariant();
            }
            return "E";
        }

        public void SaveBindingOverrides()
        {
            if (_actions == null) return;
            PlayerPrefs.SetString(BindingOverridesPrefsKey, _actions.asset.SaveBindingOverridesAsJson());
            PrefsSaveScheduler.MarkDirty();
        }

        public void LoadBindingOverrides()
        {
            if (_actions == null) return;
            string json = PlayerPrefs.GetString(BindingOverridesPrefsKey, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                _actions.asset.LoadBindingOverridesFromJson(json);
            }
        }

        public void ResetBindingOverrides()
        {
            if (_actions == null) return;
            _actions.asset.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(BindingOverridesPrefsKey);
            PrefsSaveScheduler.MarkDirty();
        }

        // --- IPlayerActions ---

        public void OnMove(InputAction.CallbackContext context) { }

        public void OnDash(InputAction.CallbackContext context)
        {
            if (context.performed) DashPressed?.Invoke();
        }

        public void OnPointerPosition(InputAction.CallbackContext context) { }

        public void OnDrawMode(InputAction.CallbackContext context)
        {
            if (context.started)
            {
                IsDrawHeld = true;
                DrawStarted?.Invoke();
            }
            else if (context.canceled && IsDrawHeld)
            {
                IsDrawHeld = false;
                DrawCanceled?.Invoke();
            }
        }

        public void OnCast(InputAction.CallbackContext context)
        {
            if (context.started)
            {
                IsCastHeld = true;
                CastStarted?.Invoke();
            }
            else if (context.canceled && IsCastHeld)
            {
                IsCastHeld = false;
                CastCanceled?.Invoke();
            }
        }

        public void OnPause(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld && Time.frameCount != _modeSwitchFrame)
            {
                PausePressed?.Invoke();
            }
        }

        public void OnToggleGrimoire(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld && Time.frameCount != _modeSwitchFrame)
            {
                ToggleGrimoirePressed?.Invoke();
            }
        }

        public void OnInteract(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld && Time.frameCount != _modeSwitchFrame)
            {
                InteractPressed?.Invoke();
            }
        }

        public void OnUseHealPotion(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld && Time.frameCount != _modeSwitchFrame)
            {
                UseHealPotionPressed?.Invoke();
            }
        }

        public void OnUseManaPotion(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld && Time.frameCount != _modeSwitchFrame)
            {
                UseManaPotionPressed?.Invoke();
            }
        }

        // --- IUIActions ---

        public void OnNavigate(InputAction.CallbackContext context) { }
        public void OnSubmit(InputAction.CallbackContext context) { }

        public void OnCancel(InputAction.CallbackContext context)
        {
            if (context.performed && Time.frameCount != _modeSwitchFrame)
            {
                CancelPressed?.Invoke();
            }
        }

        public void OnPoint(InputAction.CallbackContext context) { }
        public void OnClick(InputAction.CallbackContext context) { }
        public void OnRightClick(InputAction.CallbackContext context) { }
        public void OnMiddleClick(InputAction.CallbackContext context) { }
        public void OnScrollWheel(InputAction.CallbackContext context) { }
        public void OnTrackedDevicePosition(InputAction.CallbackContext context) { }
        public void OnTrackedDeviceOrientation(InputAction.CallbackContext context) { }

        public void OnCloseGrimoire(InputAction.CallbackContext context)
        {
            if (context.performed && Time.frameCount != _modeSwitchFrame)
            {
                CloseGrimoirePressed?.Invoke();
            }
        }

        // --- IDebugActions ---

        public void OnToggleConsole(InputAction.CallbackContext context)
        {
            if (context.performed && !IsDrawHeld)
            {
                ToggleConsolePressed?.Invoke();
            }
        }
    }
}
