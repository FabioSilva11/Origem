using UnityEngine;
using Unity.Netcode;
using Blocks.Gameplay.Core;
using UnityEngine.InputSystem;

namespace Blocks.Gameplay.Shooter
{
    /// <summary>
    /// Handles shooter-specific player input using Unity's Input System and broadcasts actions via GameEvents.
    /// This component handles inputs for firing, aiming, reloading, and weapon switching.
    /// </summary>
    public class ShooterInputHandler : NetworkBehaviour
    {
        #region Fields

        [Header("Shooter Events")]
        [Tooltip("Raised when the aim button is pressed.")]
        [SerializeField] private Core.GameEvent onSecondaryActionPressed;
        [Tooltip("Raised when the aim button is released.")]
        [SerializeField] private Core.GameEvent onSecondaryActionReleased;
        [Tooltip("Raised when the reload button is pressed.")]
        [SerializeField] private Core.GameEvent onReloadPressed;
        [Tooltip("Raised when the next weapon button is pressed.")]
        [SerializeField] private Core.GameEvent onNextWeaponPressed;
        [Tooltip("Raised when the previous weapon button is pressed.")]
        [SerializeField] private Core.GameEvent onPreviousWeaponPressed;

        private GameplayInputSystem_Actions m_InputActions;
        private Core.GameManager m_GameManager;

        #endregion

        #region Unity Lifecycle & Network Callbacks

        private void Awake()
        {
            m_InputActions = new GameplayInputSystem_Actions();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner && m_InputActions != null)
            {
                RegisterInputActions();
                SubscribeToMenuState();
                RefreshInputEnabled();
            }
        }

        public override void OnDestroy()
        {
            UnsubscribeFromMenuState();

            // Dispose the generated input wrapper so its InputActionAsset is destroyed with this player
            if (m_InputActions != null)
            {
                m_InputActions.Dispose();
                m_InputActions = null;
            }

            base.OnDestroy();
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeFromMenuState();

            if (IsOwner && m_InputActions != null)
            {
                m_InputActions.Player.Disable();
                UnregisterInputActions();
            }
        }

        private void OnEnable()
        {
            RefreshInputEnabled();
        }

        private void OnDisable()
        {
            if (IsOwner && m_InputActions != null)
            {
                m_InputActions.Player.Disable();
            }
        }

        #endregion

        #region Input Registration

        private void RegisterInputActions()
        {
            m_InputActions.Player.SecondaryAction.started += HandleAimPressed;
            m_InputActions.Player.SecondaryAction.canceled += HandleAimReleased;

            m_InputActions.Player.Reload.performed += HandleReload;

            m_InputActions.Player.Next.performed += HandleNextWeapon;
            m_InputActions.Player.Previous.performed += HandlePreviousWeapon;
        }

        private void UnregisterInputActions()
        {
            m_InputActions.Player.SecondaryAction.started -= HandleAimPressed;
            m_InputActions.Player.SecondaryAction.canceled -= HandleAimReleased;

            m_InputActions.Player.Reload.performed -= HandleReload;

            m_InputActions.Player.Next.performed -= HandleNextWeapon;
            m_InputActions.Player.Previous.performed -= HandlePreviousWeapon;
        }

        private void SubscribeToMenuState()
        {
            UnsubscribeFromMenuState();

            m_GameManager = Core.GameManager.Instance;
            if (m_GameManager != null)
            {
                m_GameManager.MenuStateChanged += HandleMenuStateChanged;
            }
        }

        private void UnsubscribeFromMenuState()
        {
            if (m_GameManager != null)
            {
                m_GameManager.MenuStateChanged -= HandleMenuStateChanged;
                m_GameManager = null;
            }
        }

        #endregion

        #region Input Handlers

        private void HandleMenuStateChanged(Core.GameManager.MenuStates state) => RefreshInputEnabled();

        /// <summary>
        /// Gameplay input is on only while the game has the player's attention (see <see cref="Core.GameManager.MenuState"/>).
        /// Turning the action map off also releases a held aim button.
        /// </summary>
        private void RefreshInputEnabled()
        {
            if (!IsOwner || m_InputActions == null) return;

            if (isActiveAndEnabled && Core.GameManager.IsGameplayInputAllowed)
            {
                m_InputActions.Player.Enable();
            }
            else
            {
                m_InputActions.Player.Disable();
            }
        }

        private void HandleAimPressed(InputAction.CallbackContext context) => onSecondaryActionPressed?.Raise();
        private void HandleAimReleased(InputAction.CallbackContext context) => onSecondaryActionReleased?.Raise();
        private void HandleReload(InputAction.CallbackContext context) => onReloadPressed?.Raise();
        private void HandleNextWeapon(InputAction.CallbackContext context) => onNextWeaponPressed?.Raise();
        private void HandlePreviousWeapon(InputAction.CallbackContext context) => onPreviousWeaponPressed?.Raise();

        #endregion
    }
}

