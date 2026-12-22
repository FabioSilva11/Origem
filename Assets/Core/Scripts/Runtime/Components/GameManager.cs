using UnityEngine;
using Unity.Netcode;
using System.Collections;
using UnityEngine.UIElements;
using Blocks.Sessions.Common;
using Unity.Services.Multiplayer;
using System.Collections.Generic;
using Cursor = UnityEngine.Cursor;

namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// Manages the game session, UI, and local player lifecycle rules.
    /// Provides a centralized system for handling player spawning, respawning, and session management.
    /// Supports both standard NetworkManager and Unity Multiplayer Services integration.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        #region Enums

        /// <summary>
        /// Defines what the local player is looking at: the session menu or the game.
        /// </summary>
        public enum MenuStates
        {
            /// <summary>
            /// Not in a game. The session UI is shown and the cursor is free.
            /// </summary>
            Menu,

            /// <summary>
            /// In a game. The session UI is hidden and the cursor is locked.
            /// </summary>
            Playing,

            /// <summary>
            /// In a game with the in-game menu open. The session UI is shown and the cursor is free.
            /// </summary>
            Paused
        }

        #endregion

        #region Fields & Properties

        /// <summary>
        /// Gets the singleton instance of the GameManager.
        /// </summary>
        public static GameManager Instance { get; private set; }

        [Tooltip("If true, uses Unity Multiplayer Services for session management. If false, uses NetworkManager callbacks.")]
        [SerializeField] private bool isUsingMultiplayerServices = false;

        [Header("Session Setup")]
        [Tooltip("Configuration settings for the multiplayer session.")]
        [SerializeField] private SessionSettings sessionSettings;

        [Tooltip("UI Document that displays session/lobby interface.")]
        [SerializeField] private UIDocument sessionUI;

        [Tooltip("Duration in seconds for the session UI fade-out animation.")]
        [SerializeField] private float fadeDuration = 0.5f;

        [Header("Game Rules")]
        [Tooltip("Time in seconds before the local player respawns.")]
        [SerializeField] private float respawnDelay = 5.0f;

        [Tooltip("If true, the local player respawns automatically.")]
        [SerializeField] private bool autoRespawn = true;

        [Header("Spawning")]
        [Tooltip("List of Transforms to use as spawn points.")]
        [SerializeField] private List<Transform> spawnPoints;

        [Header("Events")]
        [Tooltip("Event raised when a player's stat is depleted (e.g., health reaches zero).")]
        [SerializeField] private StatDepletedEvent onStatDepleted;

        [Tooltip("Event raised to update respawn status UI (countdown timer, messages).")]
        [SerializeField] private RespawnStatusEvent onRespawnStatus;

        [Header("Sound Effects")]
        [Tooltip("Sound effect played during respawn countdown timer ticks.")]
        [SerializeField] private SoundDef respawnTimerSFX;

        private SessionObserver m_SessionObserver;
        private ISession m_Session;
        private GameplayInputSystem_Actions m_MenuInput;
        private Coroutine m_FadeRoutine;
        private Coroutine m_RespawnRoutine;
        // Idempotency guard for the respawn coroutine. A bool (not just the
        // Coroutine reference) because a routine with respawnDelay <= 0 can
        // finish synchronously inside StartCoroutine, before the returned
        // handle is assigned; the flag is set before starting and cleared
        // on every exit path, so duplicates are ignored and a stale handle
        // can never block a later legitimate respawn.
        private bool m_RespawnInProgress;
        private Label m_StatusLabel;
        private bool m_IsQuitting;
        private bool m_LeftOnPurpose;
        private const string k_PlayerNameKey = "_player_name";
        private const string k_PausedMessage = "Press Esc to return to the game.";
        private const string k_NotLinkedMessage = "Sessions are off: this project is not linked to a Unity Cloud project. Link one in Edit > Project Settings > Services.";
        private const string k_HostLeftMessage = "Disconnected: the host left or the connection was lost. Connect again to keep playing.";
        private const string k_ConnectionLostMessage = "Disconnected: the connection was lost. Start again to keep playing.";

        /// <summary>
        /// The one place that says whether the session menu or the game has the player's attention.
        /// The session UI, the cursor and gameplay input all follow this state.
        /// </summary>
        public MenuStates MenuState { get; private set; } = MenuStates.Menu;

        /// <summary>
        /// True while the in-game menu is open: the session UI is shown and the cursor is free.
        /// </summary>
        public bool IsMenuOpen => MenuState == MenuStates.Paused;

        /// <summary>
        /// True when gameplay input (look, move, attack) should reach the player.
        /// Also true when the scene has no GameManager, so input handlers work on their own.
        /// </summary>
        public static bool IsGameplayInputAllowed => Instance == null || Instance.MenuState == MenuStates.Playing;

        #endregion

        #region Events

        /// <summary>
        /// Raised after <see cref="MenuState"/> changes. Input handlers use it to turn gameplay input on and off.
        /// </summary>
        public event System.Action<MenuStates> MenuStateChanged;

        #endregion

        #region Unity Methods

        /// <summary>
        /// Called when the app quits or Play Mode stops, before objects are destroyed.
        /// </summary>
        private void OnApplicationQuit()
        {
            m_IsQuitting = true;
        }

        /// <summary>
        /// Called when the game window gains or loses focus.
        /// A player build can lose the cursor lock while another window has focus, so apply it again.
        /// </summary>
        /// <param name="hasFocus">True when the window gained focus.</param>
        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && sessionUI != null)
            {
                ApplyCursor();
            }
        }

        /// <summary>
        /// Called when the GameManager is destroyed.
        /// Cleans up all event subscriptions and observers to prevent memory leaks.
        /// </summary>
        private void OnDestroy()
        {
            // Cleanup NetworkManager callbacks
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= ClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= ClientDisconnected;
                NetworkManager.Singleton.OnClientStopped -= OnClientStopped;
            }

            // Cleanup the menu input
            if (m_MenuInput != null)
            {
                m_MenuInput.Player.Menu.performed -= OnMenuPressed;
                m_MenuInput.Dispose();
                m_MenuInput = null;
            }

            UnsubscribeFromSession();

            // Cleanup SessionObserver
            if (m_SessionObserver != null)
            {
                m_SessionObserver.SessionAdded -= OnSessionAdded;
                m_SessionObserver.Dispose();
                m_SessionObserver = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Initializes the singleton instance and sets up session observer if using Multiplayer Services.
        /// Prevents duplicate GameManager instances using the singleton pattern with DontDestroyOnLoad.
        /// </summary>
        private void Awake()
        {
            // Enforce singleton pattern
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GameManager] Duplicate GameManager instance detected. Destroying self.");
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Validate required references
            if (sessionUI == null)
            {
                Debug.LogError("[GameManager] SessionUI is not assigned.", this);
            }
            if (sessionSettings == null)
            {
                Debug.LogError("[GameManager] SessionSettings is not assigned.", this);
            }
            if (sessionUI == null || sessionSettings == null)
            {
                return;
            }

            // Escape (the Player/Menu action) opens and closes the in-game menu
            m_MenuInput = new GameplayInputSystem_Actions();
            m_MenuInput.Player.Menu.performed += OnMenuPressed;
            m_MenuInput.Player.Menu.Enable();

            // Initialize Multiplayer Services session observer if enabled
            if (isUsingMultiplayerServices)
            {
                m_SessionObserver = new SessionObserver(sessionSettings.sessionType);
                m_SessionObserver.SessionAdded += OnSessionAdded;
            }
        }

        /// <summary>
        /// Subscribes to NetworkManager callbacks when using standard NetworkManager mode.
        /// Skipped if using Multiplayer Services.
        /// </summary>
        private void Start()
        {
            if (NetworkManager.Singleton == null)
            {
                Debug.LogError("[GameManager] NetworkManager.Singleton is null. Cannot subscribe to network callbacks.", this);
                return;
            }

            // Both modes: bring the session UI back when this client stops (host left, kicked, connection lost)
            NetworkManager.Singleton.OnClientStopped += OnClientStopped;

            if (isUsingMultiplayerServices)
            {
                // Say in the menu itself why the session buttons do nothing, not only in the Console
                if (string.IsNullOrEmpty(Application.cloudProjectId))
                {
                    SetStatusMessage(k_NotLinkedMessage);
                }

                return;
            }

            NetworkManager.Singleton.OnClientConnectedCallback += ClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += ClientDisconnected;
        }

        #endregion

        #region NetworkManager Callbacks

        /// <summary>
        /// Handles client disconnection events.
        /// Unregisters from stat depletion events when the local client disconnects.
        /// </summary>
        /// <param name="clientId">The ID of the client that disconnected.</param>
        private void ClientDisconnected(ulong clientId)
        {
            // Only process local client disconnection
            if (clientId != NetworkManager.Singleton.LocalClientId) return;

            if (onStatDepleted != null)
            {
                onStatDepleted.UnregisterListener(HandleStatDepleted);
            }
        }

        /// <summary>
        /// Handles client connection events.
        /// Sets up the local player when they connect, including registering event listeners,
        /// hiding the session UI, setting player name, spawning at initial position, and restoring health.
        /// </summary>
        /// <param name="clientId">The ID of the client that connected.</param>
        private void ClientConnected(ulong clientId)
        {
            // Only process when the local client connects
            if (clientId != NetworkManager.Singleton.LocalClientId) return;

            // Register for stat depletion events (e.g., player death)
            if (onStatDepleted != null)
            {
                onStatDepleted.RegisterListener(HandleStatDepleted);
            }

            // Hide session UI and lock cursor for gameplay
            EnterGame();

            // Generate and assign player name based on client ID
            string playerPrefix = "Player";
            string playerNumber = NetworkManager.Singleton.LocalClient.ClientId.ToString();
            string playerName = playerPrefix + playerNumber;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null &&
                NetworkManager.Singleton.LocalClient.PlayerObject != null)
            {
                var playerState = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<CorePlayerState>();
                if (playerState != null)
                {
                    playerState.SetPlayerName(playerName);
                }
                else
                {
                    Debug.LogWarning("[GameManager] CorePlayerState component not found on local player. Cannot set player name.", this);
                }
            }

            // Setup player spawn position and health
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null)
            {
                var localPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
                if (localPlayer == null)
                {
                    Debug.LogWarning("[GameManager] LocalClient.PlayerObject is null. Cannot setup player.", this);
                    return;
                }

                // Set spawn position and rotation based on client ID
                if (localPlayer.TryGetComponent<CoreMovement>(out var movement))
                {
                    Vector3 spawnPos = GetSpawnPosition(NetworkManager.Singleton.LocalClientId);
                    int index = GetSpawnIndex(NetworkManager.Singleton.LocalClientId);
                    if (index >= 0 && spawnPoints != null && spawnPoints.Count > index && spawnPoints[index] != null)
                    {
                        movement.transform.rotation = spawnPoints[index].rotation;
                    }

                    movement.SetPosition(spawnPos);
                    movement.ResetMovementForces();
                }
                else
                {
                    Debug.LogWarning("[GameManager] CoreMovement component not found on local player. Cannot set spawn position.", this);
                }

                // Restore full health on spawn
                if (localPlayer.TryGetComponent<CoreStatsHandler>(out var coreStats))
                {
                    coreStats.ModifyStat(StatKeys.Health, 100, NetworkManager.Singleton.LocalClientId, ModificationSource.Regeneration);
                }
                else
                {
                    Debug.LogWarning("[GameManager] CoreStatsHandler component not found on local player. Cannot restore health.", this);
                }
            }
        }

        #endregion

        #region Multiplayer Services Callbacks

        /// <summary>
        /// Handles session added events from Unity Multiplayer Services.
        /// Performs the same player setup as <see cref="ClientConnected"/> but for Multiplayer Services workflow.
        /// </summary>
        /// <param name="session">The session that was added.</param>
        private void OnSessionAdded(ISession session)
        {
            if (session == null)
            {
                Debug.LogError("[GameManager] OnSessionAdded called with null session.", this);
                return;
            }

            // Subscribe to session removal events
            UnsubscribeFromSession();
            m_Session = session;
            m_Session.RemovedFromSession += OnRemovedFromSession;
            m_Session.Deleted += OnRemovedFromSession;

            // Register for stat depletion events
            if (onStatDepleted != null)
            {
                onStatDepleted.RegisterListener(HandleStatDepleted);
            }

            // Hide session UI and lock cursor for gameplay
            EnterGame();

            // Set player name from session properties
            SetupLocalPlayerName(session);

            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null)
            {
                Debug.LogWarning("[GameManager] NetworkManager.Singleton or LocalClient is null during session setup.", this);
                return;
            }

            var localPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
            if (localPlayer == null)
            {
                Debug.LogWarning("[GameManager] LocalClient.PlayerObject is null. Cannot setup player.", this);
                return;
            }

            // Set spawn position and rotation based on client ID
            if (localPlayer.TryGetComponent<CoreMovement>(out var movement))
            {
                Vector3 spawnPos = GetSpawnPosition(NetworkManager.Singleton.LocalClientId);
                int index = GetSpawnIndex(NetworkManager.Singleton.LocalClientId);
                if (index >= 0 && spawnPoints != null && spawnPoints.Count > index && spawnPoints[index] != null)
                {
                    movement.transform.rotation = spawnPoints[index].rotation;
                }

                movement.SetPosition(spawnPos);
                movement.ResetMovementForces();
            }
            else
            {
                Debug.LogWarning("[GameManager] CoreMovement component not found on local player. Cannot set spawn position.", this);
            }

            // Restore full health on spawn
            if (localPlayer.TryGetComponent<CoreStatsHandler>(out var coreStats))
            {
                coreStats.ModifyStat(StatKeys.Health, 100, NetworkManager.Singleton.LocalClientId, ModificationSource.Regeneration);
            }
            else
            {
                Debug.LogWarning("[GameManager] CoreStatsHandler component not found on local player. Cannot restore health.", this);
            }
        }

        /// <summary>
        /// Handles removal from a Multiplayer Services session.
        /// Unregisters from stat depletion events when removed from the session.
        /// </summary>
        private void OnRemovedFromSession()
        {
            // Netcode normally stops right after and reports the same thing; ExitGame only acts once
            bool wasHost = m_Session != null && m_Session.IsHost;
            UnsubscribeFromSession();
            ExitGame(wasHost);
        }

        private void UnsubscribeFromSession()
        {
            if (m_Session == null) return;

            m_Session.RemovedFromSession -= OnRemovedFromSession;
            m_Session.Deleted -= OnRemovedFromSession;
            m_Session = null;
        }

        /// <summary>
        /// Leaves a session that is still listed after the network connection ended,
        /// so the session buttons can create or join a new one.
        /// </summary>
        private async void LeaveStaleSession()
        {
            // When Play stops or the app quits, Multiplayer Services closes the session itself
            if (!isUsingMultiplayerServices || sessionSettings == null || m_IsQuitting) return;

            try
            {
                var service = MultiplayerService.Instance;
                if (service != null && service.Sessions.TryGetValue(sessionSettings.sessionType, out var session) && session != null)
                {
                    await session.LeaveAsync();
                }
            }
            catch (System.ObjectDisposedException)
            {
                // The session was already closed, so there is nothing left to leave
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[GameManager] Could not leave the session after the connection ended: {e.Message}", this);
            }
        }

        #endregion

        #region In-Game Menu & Disconnect

        /// <summary>
        /// Call right before the local player disconnects or leaves the session by choice,
        /// so no "connection lost" message is shown when the connection then ends.
        /// </summary>
        public void NotifyLeavingOnPurpose()
        {
            m_LeftOnPurpose = true;
        }

        /// <summary>
        /// Called when the local client stops, including when the host leaves or the connection is lost.
        /// </summary>
        /// <param name="wasHost">True if this instance was the host.</param>
        private void OnClientStopped(bool wasHost)
        {
            ExitGame(wasHost);
        }

        /// <summary>
        /// Ends the local game: stops the respawn countdown and shows the session UI again so the player
        /// can reconnect. Explains why, unless the player chose to leave. Does nothing when not in a game.
        /// </summary>
        /// <param name="wasHost">True if this instance was the host.</param>
        private void ExitGame(bool wasHost)
        {
            if (MenuState == MenuStates.Menu || m_IsQuitting) return;

            bool leftOnPurpose = m_LeftOnPurpose;
            m_LeftOnPurpose = false;

            if (onStatDepleted != null)
            {
                onStatDepleted.UnregisterListener(HandleStatDepleted);
            }

            if (m_RespawnInProgress || m_RespawnRoutine != null)
            {
                if (m_RespawnRoutine != null)
                {
                    StopCoroutine(m_RespawnRoutine);
                }
                m_RespawnInProgress = false;
                m_RespawnRoutine = null;
                onRespawnStatus?.Raise(new RespawnStatusPayload { playerId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0, message = "", subtext = "", showSubtext = false });
            }

            if (leftOnPurpose)
            {
                SetMenuState(MenuStates.Menu, null);
                return;
            }

            SetMenuState(MenuStates.Menu, wasHost ? k_ConnectionLostMessage : k_HostLeftMessage);

            // The connection dropped on its own, so the session may still list this player
            LeaveStaleSession();
        }

        private void OnMenuPressed(UnityEngine.InputSystem.InputAction.CallbackContext context)
        {
            switch (MenuState)
            {
                case MenuStates.Playing:
                    SetMenuState(MenuStates.Paused, k_PausedMessage);
                    break;
                case MenuStates.Paused:
                    // Back in the game: a Leave that was pressed but did not go through no longer counts
                    m_LeftOnPurpose = false;
                    SetMenuState(MenuStates.Playing, null);
                    break;
            }
        }

        /// <summary>
        /// Hides the session UI and locks the cursor when the local player joins a game.
        /// </summary>
        private void EnterGame()
        {
            m_LeftOnPurpose = false;
            SetMenuState(MenuStates.Playing, null);
        }

        /// <summary>
        /// The only method that changes <see cref="MenuState"/>. Shows or hides the session UI,
        /// sets the status message and the cursor, then tells listeners.
        /// </summary>
        /// <param name="state">The new state.</param>
        /// <param name="message">Text shown at the top of the session UI, or null for none.</param>
        private void SetMenuState(MenuStates state, string message)
        {
            bool changed = MenuState != state;
            MenuState = state;

            if (state == MenuStates.Playing)
            {
                HideSessionUI();
            }
            else
            {
                ShowSessionUI(message);
            }

            ApplyCursor();

            if (changed)
            {
                MenuStateChanged?.Invoke(state);
            }
        }

        private void ApplyCursor()
        {
            bool playing = MenuState == MenuStates.Playing;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        private void HideSessionUI()
        {
            SetStatusMessage(null);
            if (m_FadeRoutine != null)
            {
                StopCoroutine(m_FadeRoutine);
            }
            m_FadeRoutine = StartCoroutine(FadeOutAndDisable());
        }

        private void ShowSessionUI(string message)
        {
            if (m_FadeRoutine != null)
            {
                StopCoroutine(m_FadeRoutine);
                m_FadeRoutine = null;
            }

            if (sessionUI != null && sessionUI.rootVisualElement != null)
            {
                VisualElement root = sessionUI.rootVisualElement;
                root.style.display = DisplayStyle.Flex;
                root.style.opacity = 1f;

                // The Leave Session button cannot reach this class, so listen for its click here
                root.Query<LeaveSessionButton>().ForEach(button =>
                {
                    button.clicked -= NotifyLeavingOnPurpose;
                    button.clicked += NotifyLeavingOnPurpose;
                });
            }

            SetStatusMessage(message);
        }

        private void SetStatusMessage(string message)
        {
            if (sessionUI == null || sessionUI.rootVisualElement == null) return;

            if (m_StatusLabel == null || m_StatusLabel.panel == null)
            {
                m_StatusLabel = new Label { name = "game-status-message" };
                m_StatusLabel.AddToClassList("blocks-label");
                m_StatusLabel.style.whiteSpace = WhiteSpace.Normal;
                m_StatusLabel.style.marginBottom = 8;

                VisualElement container = sessionUI.rootVisualElement.Q(className: "blocks-modal") ?? sessionUI.rootVisualElement;
                container.Insert(0, m_StatusLabel);
            }

            m_StatusLabel.text = message ?? string.Empty;
            m_StatusLabel.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        #endregion

        #region Player Lifecycle

        /// <summary>
        /// Handles death logic for the local player when health is depleted.
        /// Sets player state to Eliminated and initiates respawn routine if auto-respawn is enabled.
        /// Respects <see cref="CorePlayerManager.AutoHandleLifecycle"/> to avoid duplicate lifecycle management.
        /// </summary>
        /// <param name="payload">The stat depletion event payload containing player ID and stat information.</param>
        private void HandleStatDepleted(StatDepletedPayload payload)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null)
            {
                Debug.LogWarning("[GameManager] Cannot handle stat depletion: NetworkManager.Singleton or LocalClient is null.", this);
                return;
            }

            // Only handle local player's stat depletion
            if (payload.playerId != NetworkManager.Singleton.LocalClientId) return;

            // Only process health depletion (death)
            if (payload.statID == StatKeys.Health)
            {
                // Duplicate depletion while a respawn is already counting
                // down must not overwrite m_RespawnRoutine (losing the
                // running routine's handle) or start a second respawn.
                if (m_RespawnInProgress) return;

                var localPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
                if (localPlayer == null)
                {
                    Debug.LogWarning("[GameManager] Cannot handle player death: LocalClient.PlayerObject is null.", this);
                    return;
                }

                if (localPlayer.TryGetComponent<CorePlayerState>(out var playerState))
                {
                    // Only set state if CorePlayerManager isn't handling lifecycle automatically
                    // This prevents duplicate lifecycle management
                    if (localPlayer.TryGetComponent<CorePlayerManager>(out var playerManager))
                    {
                        if (!playerManager.AutoHandleLifecycle)
                        {
                            playerState.SetLifeState(PlayerLifeState.Eliminated);
                        }
                    }
                    else
                    {
                        // No CorePlayerManager, handle it ourselves
                        playerState.SetLifeState(PlayerLifeState.Eliminated);
                    }

                    // Start respawn countdown if auto-respawn is enabled
                    if (autoRespawn)
                    {
                        m_RespawnInProgress = true;
                        m_RespawnRoutine = StartCoroutine(RespawnRoutine(playerState));

                        // Completed synchronously (respawnDelay <= 0): do not
                        // keep the finished handle as a stale reference.
                        if (!m_RespawnInProgress)
                        {
                            m_RespawnRoutine = null;
                        }
                    }
                }
                else
                {
                    Debug.LogWarning("[GameManager] CorePlayerState component not found on local player. Cannot handle death.", this);
                }
            }
        }

        /// <summary>
        /// Coroutine that handles the respawn countdown and player revival.
        /// Displays countdown UI, then respawns the player at a random spawn point with full health.
        /// </summary>
        /// <param name="playerState">The player state component to respawn.</param>
        /// <returns>Enumerator for coroutine execution.</returns>
        private IEnumerator RespawnRoutine(CorePlayerState playerState)
        {
            if (playerState == null)
            {
                Debug.LogError("[GameManager] RespawnRoutine called with null playerState.", this);
                // Clear the guard/reference so a later depletion can retry.
                m_RespawnInProgress = false;
                m_RespawnRoutine = null;
                yield break;
            }

            if (NetworkManager.Singleton == null)
            {
                Debug.LogError("[GameManager] Cannot respawn: NetworkManager.Singleton is null.", this);
                m_RespawnInProgress = false;
                m_RespawnRoutine = null;
                yield break;
            }

            float timer = respawnDelay;
            ulong localId = NetworkManager.Singleton.LocalClientId;

            // Countdown loop: update UI every second
            while (timer > 0)
            {
                if (onRespawnStatus != null)
                {
                    onRespawnStatus.Raise(new RespawnStatusPayload { playerId = localId, message = "RESPAWNING IN", subtext = Mathf.CeilToInt(timer).ToString(), showSubtext = true });
                    PlayRespawnTimerSFX();
                }

                yield return new WaitForSeconds(1.0f);
                timer -= 1.0f;
            }

            // Clear respawn UI
            if (onRespawnStatus != null)
            {
                onRespawnStatus.Raise(new RespawnStatusPayload { playerId = localId, message = "", subtext = "", showSubtext = false });
            }

            // Respawn at random spawn point (different from initial spawn which uses client ID modulo)
            var coreMovement = playerState.GetComponent<CoreMovement>();
            if (coreMovement != null)
            {
                int spawnIndex = GetRandomSpawnIndex();
                if (spawnIndex >= 0 && spawnPoints != null && spawnPoints.Count > spawnIndex && spawnPoints[spawnIndex] != null)
                {
                    coreMovement.transform.rotation = spawnPoints[spawnIndex].rotation;
                    coreMovement.SetPosition(spawnPoints[spawnIndex].position);
                }
                else
                {
                    coreMovement.SetPosition(Vector3.zero);
                }

                coreMovement.ResetMovementForces();
                PlayRespawnTimerSFX();
            }
            else
            {
                Debug.LogWarning("[GameManager] CoreMovement component not found during respawn. Cannot reposition player.", this);
            }

            // Restore full health
            var coreStats = playerState.GetComponent<CoreStatsHandler>();
            if (coreStats != null)
            {
                coreStats.ModifyStat(StatKeys.Health, 100, localId, ModificationSource.Regeneration);
            }
            else
            {
                Debug.LogWarning("[GameManager] CoreStatsHandler component not found during respawn. Cannot restore health.", this);
            }

            // Update player state to respawned
            playerState.SetLifeState(PlayerLifeState.Respawned);
            m_RespawnInProgress = false;
            m_RespawnRoutine = null;
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Plays the respawn timer sound effect locally (not networked).
        /// Uses spatial blend of 0 in the SoundDef, so position has no effect on panning or attenuation.
        /// </summary>
        private void PlayRespawnTimerSFX()
        {
            if (respawnTimerSFX != null)
            {
                CoreDirector.RequestAudio(respawnTimerSFX)
                     .WithPosition(Vector3.zero)
                     .Play();
            }
        }

        /// <summary>
        /// Calculates the spawn index based on ClientID modulo spawn point count.
        /// Used for initial spawning to distribute players evenly across spawn points.
        /// </summary>
        /// <param name="clientId">The client ID to calculate the spawn index for.</param>
        /// <returns>The spawn point index, or -1 if no spawn points are configured.</returns>
        private int GetSpawnIndex(ulong clientId)
        {
            if (spawnPoints == null || spawnPoints.Count == 0) return -1;
            return (int)(clientId % (ulong)spawnPoints.Count);
        }

        /// <summary>
        /// Returns a random spawn index for respawning.
        /// Used for respawning to add variety and prevent spawn camping.
        /// </summary>
        /// <returns>A random spawn point index, or -1 if no spawn points are configured.</returns>
        private int GetRandomSpawnIndex()
        {
            if (spawnPoints == null || spawnPoints.Count == 0) return -1;
            return Random.Range(0, spawnPoints.Count);
        }

        /// <summary>
        /// Returns the world position for the given ClientID's assigned spawn point.
        /// Defaults to Vector3.zero if no spawn points are set.
        /// </summary>
        /// <param name="clientId">The client ID to get the spawn position for.</param>
        /// <returns>The world position of the assigned spawn point.</returns>
        private Vector3 GetSpawnPosition(ulong clientId)
        {
            int index = GetSpawnIndex(clientId);
            if (index == -1)
            {
                Debug.LogWarning("[GameManager] No spawn points configured. Using Vector3.zero as spawn position.", this);
                return Vector3.zero;
            }

            if (spawnPoints[index] == null)
            {
                Debug.LogError($"[GameManager] Spawn point at index {index} is null. Using Vector3.zero as spawn position.", this);
                return Vector3.zero;
            }

            return spawnPoints[index].position;
        }

        /// <summary>
        /// Sets up the local player's name from the Multiplayer Services session properties.
        /// Retrieves the player name from session data and assigns it to <see cref="CorePlayerState"/>.
        /// </summary>
        /// <param name="session">The active multiplayer session.</param>
        private void SetupLocalPlayerName(ISession session)
        {
            if (session == null || session.CurrentPlayer == null)
            {
                Debug.LogWarning("[GameManager] Cannot setup player name: session or CurrentPlayer is null.", this);
                return;
            }

            var player = session.CurrentPlayer;
            string playerName = "Player";
            if (player.Properties.TryGetValue(k_PlayerNameKey, out var nameProp))
            {
                playerName = nameProp.Value;
            }

            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null)
            {
                Debug.LogWarning("[GameManager] Cannot setup player name: NetworkManager.Singleton or LocalClient is null.", this);
                return;
            }

            if (NetworkManager.Singleton.LocalClient.PlayerObject == null)
            {
                Debug.LogWarning("[GameManager] Cannot setup player name: LocalClient.PlayerObject is null.", this);
                return;
            }

            var playerState = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<CorePlayerState>();
            if (playerState != null)
            {
                playerState.SetPlayerName(playerName);
            }
            else
            {
                Debug.LogWarning("[GameManager] CorePlayerState component not found on local player. Cannot set player name.", this);
            }
        }

        /// <summary>
        /// Coroutine that smoothly fades out and hides the session UI.
        /// Interpolates opacity from current value to 0 over the fade duration, then hides the UI completely.
        /// </summary>
        /// <returns>Enumerator for coroutine execution.</returns>
        private IEnumerator FadeOutAndDisable()
        {
            if (sessionUI == null) yield break;

            VisualElement root = sessionUI.rootVisualElement;
            float startOpacity = root.resolvedStyle.opacity;

            // Handle edge case where opacity is already near zero
            if (startOpacity < 0.01f) startOpacity = 1f;

            float elapsedTime = 0f;
            while (elapsedTime < fadeDuration)
            {
                elapsedTime += Time.deltaTime;
                float t = Mathf.Clamp01(elapsedTime / fadeDuration);
                root.style.opacity = Mathf.Lerp(startOpacity, 0f, t);
                yield return null;
            }

            // Ensure fully faded and hidden
            root.style.opacity = 0f;
            root.style.display = DisplayStyle.None;
            m_FadeRoutine = null;
        }

        #endregion
    }
}
