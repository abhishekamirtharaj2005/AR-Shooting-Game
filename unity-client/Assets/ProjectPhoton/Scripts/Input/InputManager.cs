using System;
using ProjectPhoton.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPhoton.Input
{
    /// <summary>
    /// Handles gameplay actions (Fire, Reload) via Unity Input System and on-screen HUD triggers.
    /// </summary>
    public class InputManager : MonoBehaviour, IInputService
    {
        [Header("Optional Input Action References")]
        [SerializeField] private InputActionReference _fireActionReference;
        [SerializeField] private InputActionReference _reloadActionReference;

        [Header("Behavior")]
        [SerializeField] private bool _enableKeyboardDebugFallback = true;

        private InputAction _fallbackFireAction;
        private InputAction _fallbackReloadAction;
        private bool _isInputEnabled = true;

        public bool IsInputEnabled
        {
            get => _isInputEnabled;
            set => _isInputEnabled = value;
        }

        public event Action FirePressed;
        public event Action ReloadPressed;

        private void Awake()
        {
            if (_enableKeyboardDebugFallback)
            {
                _fallbackFireAction = new InputAction("PhotonFireFallback", InputActionType.Button);
                _fallbackFireAction.AddBinding("<Keyboard>/space");
                _fallbackFireAction.AddBinding("<Gamepad>/rightTrigger");

                _fallbackReloadAction = new InputAction("PhotonReloadFallback", InputActionType.Button);
                _fallbackReloadAction.AddBinding("<Keyboard>/r");
                _fallbackReloadAction.AddBinding("<Gamepad>/buttonWest");
            }
        }

        private void OnEnable()
        {
            BindAction(_fireActionReference != null ? _fireActionReference.action : null, OnFireActionPerformed);
            BindAction(_reloadActionReference != null ? _reloadActionReference.action : null, OnReloadActionPerformed);

            BindAction(_fallbackFireAction, OnFireActionPerformed);
            BindAction(_fallbackReloadAction, OnReloadActionPerformed);
        }

        private void OnDisable()
        {
            UnbindAction(_fireActionReference != null ? _fireActionReference.action : null, OnFireActionPerformed);
            UnbindAction(_reloadActionReference != null ? _reloadActionReference.action : null, OnReloadActionPerformed);

            UnbindAction(_fallbackFireAction, OnFireActionPerformed);
            UnbindAction(_fallbackReloadAction, OnReloadActionPerformed);
        }

        private void OnDestroy()
        {
            _fallbackFireAction?.Dispose();
            _fallbackReloadAction?.Dispose();
        }

        /// <summary>
        /// Triggers a fire input event (called by HUD fire button or tests).
        /// </summary>
        public void TriggerFire()
        {
            if (!_isInputEnabled)
            {
                return;
            }

            FirePressed?.Invoke();
        }

        /// <summary>
        /// Triggers a reload input event (called by HUD reload button or tests).
        /// </summary>
        public void TriggerReload()
        {
            if (!_isInputEnabled)
            {
                return;
            }

            ReloadPressed?.Invoke();
        }

        private void OnFireActionPerformed(InputAction.CallbackContext context)
        {
            TriggerFire();
        }

        private void OnReloadActionPerformed(InputAction.CallbackContext context)
        {
            TriggerReload();
        }

        private static void BindAction(InputAction action, Action<InputAction.CallbackContext> callback)
        {
            if (action == null)
            {
                return;
            }

            action.performed += callback;
            if (!action.enabled)
            {
                action.Enable();
            }
        }

        private static void UnbindAction(InputAction action, Action<InputAction.CallbackContext> callback)
        {
            if (action == null)
            {
                return;
            }

            action.performed -= callback;
            if (action.enabled)
            {
                action.Disable();
            }
        }
    }
}
