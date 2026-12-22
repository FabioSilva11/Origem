using UnityEngine;
using UnityEngine.UIElements;

namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// Manages the network connection UI, providing controls for hosting and joining game sessions.
    /// Synchronizes UI state with the GameNetworkManager's connection state.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameNetworkUI : MonoBehaviour
    {
        #region Fields & Properties

        private const string k_SpaceRightClass = "blocks-element--space-right";

        [Tooltip("The visual tree asset template for the network UI.")]
        [SerializeField] private VisualTreeAsset networkUITemplate;

        private UIDocument m_UIDocument;
        private VisualElement m_Root;
        private VisualElement m_ConnectionPanel;
        private Button m_HostButton;
        private Button m_ClientButton;

        private GameNetworkManager m_CachedManager;

        /// <summary>
        /// Gets the GameNetworkManager instance, lazily cached for performance.
        /// </summary>
        private GameNetworkManager Manager
        {
            get
            {
                if (m_CachedManager == null)
                {
                    m_CachedManager = GameNetworkManager.Instance;
                }
                return m_CachedManager;
            }
        }

        #endregion

        #region Unity Methods

        /// <summary>
        /// Initializes the UI system and validates required components.
        /// Runs in Start so the UIDocument has built its root element in OnEnable.
        /// </summary>
        private void Start()
        {
            // Validate UIDocument component
            m_UIDocument = GetComponent<UIDocument>();
            if (m_UIDocument == null)
            {
                Debug.LogError("GameNetworkUI requires a UIDocument component.");
                return;
            }

            // Validate template assignment
            if (networkUITemplate == null)
            {
                Debug.LogError("Network UI Template not assigned in the Inspector.");
                return;
            }

            // Validate root element
            m_Root = m_UIDocument.rootVisualElement;
            if (m_Root == null)
            {
                Debug.LogError("UIDocument is missing a rootVisualElement.");
                return;
            }

            CreateUI();
        }

        /// <summary>
        /// Updates the UI state each frame to reflect the current network connection state.
        /// </summary>
        private void Update()
        {
            // Ensure all required components are valid before updating
            if (m_Root != null && m_ConnectionPanel != null && Manager != null)
            {
                UpdateUI();
            }
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Queries and caches references to UI elements, then sets up callbacks and initial state.
        /// </summary>
        private void CreateUI()
        {
            m_Root = m_UIDocument.rootVisualElement;
            m_ConnectionPanel = m_Root.Q<VisualElement>("connection-panel");
            m_HostButton = m_Root.Q<Button>("host-button");
            m_ClientButton = m_Root.Q<Button>("client-button");

            SetupUICallbacks();
            UpdateUI();
        }

        /// <summary>
        /// Registers click event handlers for the host and client buttons.
        /// </summary>
        private void SetupUICallbacks()
        {
            if (m_HostButton != null)
            {
                m_HostButton.clicked += () =>
                {
                    // This one button is both "Start Host" and "Disconnect". A click leaves it focused,
                    // which draws it highlighted the next time the menu shows and lets Space or Enter press it.
                    m_HostButton.Blur();

                    if (Manager != null)
                    {
                        // Toggle between disconnect and host based on current state
                        if (Manager.NetworkState.ConnectionState == GameNetworkManager.ConnectionStates.Connected)
                        {
                            // The player chose to leave, so no "connection lost" message is needed
                            if (GameManager.Instance != null)
                            {
                                GameManager.Instance.NotifyLeavingOnPurpose();
                            }

                            Manager.Disconnect();
                        }
                        else
                        {
                            Manager.StartHostConnection();
                        }
                    }
                };
            }

            if (m_ClientButton != null)
            {
                m_ClientButton.clicked += () =>
                {
                    m_ClientButton.Blur();

                    if (Manager != null)
                    {
                        Manager.StartClientConnection();
                    }
                };
            }
        }

        /// <summary>
        /// Updates button states and text based on the current network connection state.
        /// </summary>
        private void UpdateUI()
        {
            if (Manager?.NetworkState == null) return;
            var state = Manager.NetworkState;

            // Settings can only be changed when not connected or after connection failure
            bool canChangeSettings = state.ConnectionState == GameNetworkManager.ConnectionStates.None ||
                                     state.ConnectionState == GameNetworkManager.ConnectionStates.Failed;

            // Update host button based on connection state
            if (m_HostButton != null)
            {
                switch (state.ConnectionState)
                {
                    case GameNetworkManager.ConnectionStates.None:
                    case GameNetworkManager.ConnectionStates.Failed:
                        m_HostButton.text = "Start Host";
                        m_HostButton.SetEnabled(true);
                        break;
                    case GameNetworkManager.ConnectionStates.Connecting:
                        m_HostButton.text = "Connecting...";
                        m_HostButton.SetEnabled(false);
                        break;
                    case GameNetworkManager.ConnectionStates.Connected:
                        m_HostButton.text = "Disconnect";
                        m_HostButton.SetEnabled(true);
                        break;
                }
            }

            // Hide client button when connected, show when settings can be changed
            if (m_ClientButton != null)
            {
                bool showClientButton = canChangeSettings;
                m_ClientButton.SetEnabled(showClientButton);
                m_ClientButton.style.display = showClientButton ? DisplayStyle.Flex : DisplayStyle.None;

                // The gap between the two buttons only belongs there while both are shown,
                // otherwise it pushes the lone host button off center.
                m_HostButton?.EnableInClassList(k_SpaceRightClass, showClientButton);
            }
        }

        #endregion
    }
}
