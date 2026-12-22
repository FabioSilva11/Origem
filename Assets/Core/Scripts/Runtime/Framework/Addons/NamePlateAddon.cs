using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// An <see cref="IPlayerAddon"/> that displays a player's name above their head using a world-space canvas.
    /// The nameplate is only visible to other players (hidden for the local owner) and automatically
    /// rotates to face the camera. It is hidden when the player is eliminated.
    /// </summary>
    /// <remarks>
    /// Template patch (origem, minimal fixes only; no health bar / no behaviour redesign):
    /// 1. Late join: <see cref="OnPlayerSpawn"/> no longer reactivates the nameplate of a player
    ///    who is already <see cref="PlayerLifeState.Eliminated"/> when this client spawns them.
    ///    (CorePlayerManager reports the current life state before OnPlayerSpawn, so the old
    ///    unconditional SetActive(!IsOwner) undid the hide for already-dead remote players.)
    /// 2. Empty-name guard: null/empty/whitespace names never overwrite the displayed name
    ///    (the networked name is empty until replication arrives).
    /// 3. Symmetric subscription: OnNameChanged is subscribed in OnPlayerSpawn and unsubscribed
    ///    in OnPlayerDespawn (previously subscribed once in Initialize but unsubscribed on
    ///    despawn, so a re-spawned/pooled player never received name updates again).
    /// 4. Null guards: every entry point tolerates a missing CorePlayerManager / CorePlayerState
    ///    / canvas / text reference (e.g. the Platformer player prefab variant) instead of
    ///    throwing NullReferenceException.
    /// 5. Non-interactive nameplate (mobile touch): the shared StatusCanvas prefab ships with an
    ///    enabled GraphicRaycaster and raycastTarget=1 on Background (Image) and NameText (TMP),
    ///    so every remote player's world-space plate could intercept HUD touches / camera-drag
    ///    on mobile. Instead of hand-editing the prefab YAML (fragile stripped references, no
    ///    git), <see cref="DisableNameplateRaycasts"/> runs in runtime (Awake / Initialize /
    ///    OnPlayerSpawn, idempotent): it disables the GraphicRaycaster(s) and clears
    ///    raycastTarget on every Graphic (Image/TMP) strictly inside the nameDisplayCanvas
    ///    subtree. It never touches any other canvas (e.g. the Shooter reload overlay), and
    ///    visibility / name text / life-state behaviour are unchanged. The plate is display-only;
    ///    nothing in the template handles clicks on it.
    /// Serialized field names are unchanged, so existing prefabs (Platformer/Shooter) keep working.
    /// </remarks>
    public class NamePlateAddon : MonoBehaviour, IPlayerAddon
    {
        #region Fields & Properties

        [Header("Name Display")]
        [Tooltip("World space canvas that displays the player's name above their head.")]
        [SerializeField] private Canvas nameDisplayCanvas;
        [Tooltip("TextMeshPro component for displaying the player name.")]
        [SerializeField] private TextMeshProUGUI nameDisplayText;

        private CorePlayerManager m_PlayerManager;
        private Camera m_MainCamera;

        // The exact CorePlayerState instance currently subscribed to (null when not subscribed),
        // so unsubscription always targets the same instance that was subscribed.
        private CorePlayerState m_SubscribedPlayerState;
        private bool m_IsSpawned;

        #endregion

        #region Public Methods

        /// <summary>
        /// Initializes the nameplate addon. Only stores the reference; the name-change
        /// subscription is made in <see cref="OnPlayerSpawn"/> so it can be symmetric
        /// with <see cref="OnPlayerDespawn"/> across re-spawns.
        /// </summary>
        /// <param name="playerManager">The <see cref="CorePlayerManager"/> that owns this addon.</param>
        public void Initialize(CorePlayerManager playerManager)
        {
            // Idempotent; also covers a canvas reference assigned after Awake.
            DisableNameplateRaycasts();

            if (m_PlayerManager == playerManager)
            {
                return;
            }

            UnsubscribeFromNameChanged();
            m_PlayerManager = playerManager;

            if (m_IsSpawned)
            {
                SubscribeToNameChanged();
            }
        }

        /// <summary>
        /// Called when the player spawns. Subscribes to name change events and sets up the
        /// nameplate visibility and initial display. The nameplate is hidden for the local
        /// player and for a remote player who is already eliminated (late join).
        /// </summary>
        public void OnPlayerSpawn()
        {
            // Idempotent; re-applied on (re)spawn in case the plate subtree was rebuilt/pooled.
            DisableNameplateRaycasts();

            m_IsSpawned = true;
            m_MainCamera = Camera.main;

            if (m_PlayerManager == null)
            {
                SetNameplateActive(false);
                return;
            }

            SubscribeToNameChanged();

            // Late join: a player replicated already Eliminated must stay hidden.
            bool isEliminated = m_PlayerManager.PlayerState != null &&
                                m_PlayerManager.PlayerState.LifeState == PlayerLifeState.Eliminated;
            SetNameplateActive(!m_PlayerManager.IsOwner && !isEliminated);

            // Initial name is read directly, so no name event is missed by subscribing here
            // instead of in Initialize. Skipped when there is no PlayerState (PlayerName would
            // be the "Uninitialized" placeholder, which must not be displayed).
            if (m_PlayerManager.PlayerState != null)
            {
                UpdateNameDisplay(m_PlayerManager.PlayerName);
            }
        }

        /// <summary>
        /// Called when the player despawns. Unsubscribes from name change events
        /// (symmetric with <see cref="OnPlayerSpawn"/>) and hides the nameplate so a
        /// pooled/reused object does not show a stale name.
        /// </summary>
        public void OnPlayerDespawn()
        {
            m_IsSpawned = false;
            UnsubscribeFromNameChanged();
            SetNameplateActive(false);
        }

        /// <summary>
        /// Called when the player's life state changes. Hides the nameplate when the player is eliminated.
        /// Ignored while not spawned: the current state is re-read in <see cref="OnPlayerSpawn"/>,
        /// which also covers CorePlayerManager reporting the state before OnPlayerSpawn (late join).
        /// </summary>
        /// <param name="previousState">The previous life state.</param>
        /// <param name="newState">The new life state.</param>
        public void OnLifeStateChanged(PlayerLifeState previousState, PlayerLifeState newState)
        {
            if (!m_IsSpawned || m_PlayerManager == null)
            {
                return;
            }

            SetNameplateActive(!m_PlayerManager.IsOwner && newState != PlayerLifeState.Eliminated);
        }

        #endregion

        #region Unity Methods

        private void Awake()
        {
            // Earliest safe point: plate must never intercept touches, even before spawn.
            DisableNameplateRaycasts();
        }

        private void LateUpdate()
        {
            UpdateNameDisplayRotation();
        }

        private void OnDestroy()
        {
            // Safety net for destruction without a preceding despawn.
            UnsubscribeFromNameChanged();
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Template patch (see class remarks, item 5): makes the display-only nameplate
        /// non-interactive so it cannot intercept HUD touches / camera drag on mobile.
        /// Scoped strictly to the <see cref="nameDisplayCanvas"/> subtree (inactive children
        /// included) — no other canvas is touched. Idempotent and null-safe; does not change
        /// visibility, name text, or life-state behaviour.
        /// </summary>
        private void DisableNameplateRaycasts()
        {
            if (nameDisplayCanvas == null)
            {
                return;
            }

            GameObject plateRoot = nameDisplayCanvas.gameObject;

            foreach (GraphicRaycaster raycaster in plateRoot.GetComponentsInChildren<GraphicRaycaster>(true))
            {
                raycaster.enabled = false;
            }

            // Graphic is the common base of Image and TextMeshProUGUI (Background / NameText).
            foreach (Graphic graphic in plateRoot.GetComponentsInChildren<Graphic>(true))
            {
                graphic.raycastTarget = false;
            }
        }

        private void SubscribeToNameChanged()
        {
            CorePlayerState playerState = m_PlayerManager != null ? m_PlayerManager.PlayerState : null;
            if (playerState == null || m_SubscribedPlayerState == playerState)
            {
                return;
            }

            UnsubscribeFromNameChanged();
            m_SubscribedPlayerState = playerState;
            m_SubscribedPlayerState.OnNameChanged += UpdateNameDisplay;
        }

        private void UnsubscribeFromNameChanged()
        {
            if (m_SubscribedPlayerState != null)
            {
                m_SubscribedPlayerState.OnNameChanged -= UpdateNameDisplay;
                m_SubscribedPlayerState = null;
            }
        }

        private void SetNameplateActive(bool isActive)
        {
            if (nameDisplayCanvas != null)
            {
                nameDisplayCanvas.gameObject.SetActive(isActive);
            }
        }

        /// <summary>
        /// Updates the displayed name text. Empty names are ignored so the not-yet-replicated
        /// initial value does not blank out the nameplate.
        /// </summary>
        /// <param name="newName">The new name to display.</param>
        private void UpdateNameDisplay(string newName)
        {
            if (string.IsNullOrWhiteSpace(newName) || nameDisplayText == null)
            {
                return;
            }

            nameDisplayText.text = newName;
        }

        /// <summary>
        /// Rotates the nameplate canvas to always face the camera (billboard effect).
        /// The 180-degree rotation corrects the canvas facing direction.
        /// </summary>
        private void UpdateNameDisplayRotation()
        {
            if (nameDisplayCanvas == null || !nameDisplayCanvas.gameObject.activeSelf)
            {
                return;
            }

            if (m_MainCamera == null)
            {
                m_MainCamera = Camera.main;
            }

            if (m_MainCamera == null)
            {
                return;
            }

            // Billboard effect: make canvas face the camera
            nameDisplayCanvas.transform.LookAt(m_MainCamera.transform);

            // Correct the facing direction so text reads properly
            nameDisplayCanvas.transform.Rotate(0, 180, 0);
        }

        #endregion
    }
}
