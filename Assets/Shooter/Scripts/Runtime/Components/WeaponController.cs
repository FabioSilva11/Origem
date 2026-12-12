using UnityEngine;
using Unity.Netcode;
using System.Collections;
using Blocks.Gameplay.Core;
using Unity.Netcode.Components;
using System.Collections.Generic;

namespace Blocks.Gameplay.Shooter
{
    /// <summary>
    /// Manages weapon switching, attachment, and firing for networked characters.
    /// Handles weapon loadout spawning, state synchronization, and animation integration.
    /// This component works with <see cref="AimController"/> and synchronizes weapon state across the network.
    /// </summary>
    public class WeaponController : NetworkBehaviour
    {
        #region Fields & Properties

        [Header("Component Dependencies")]
        [Tooltip("Reference to the AimController that manages aiming behavior and aim target positions.")]
        [SerializeField] private AimController aimController;
        [Tooltip("Reference to the CoreStatsHandler for checking player alive state.")]
        [SerializeField] private CoreStatsHandler coreStats;

        [Header("Loadout Configuration")]
        [Tooltip("The weapon loadout configuration containing weapon prefabs and default weapon index.")]
        [SerializeField] private WeaponLoadout weaponLoadout;
        [Tooltip("Share of the weapon switch animation that plays before the player can fire again (0 to 1).")]
        [SerializeField, Range(0f, 1f)] private float weaponSwitchFireUnlock = 0.8f;

        [Header("Listening to Events")]
        [Tooltip("Event raised when the primary action (fire) button is pressed.")]
        [SerializeField] private GameEvent onPrimaryActionPressedEvent;
        [Tooltip("Event raised when the primary action (fire) button is released.")]
        [SerializeField] private GameEvent onPrimaryActionReleasedEvent;
        [Tooltip("Event raised when the reload button is pressed.")]
        [SerializeField] private GameEvent onReloadPressedEvent;
        [Tooltip("Event raised when the next weapon button is pressed.")]
        [SerializeField] private GameEvent onNextWeaponPressedEvent;
        [Tooltip("Event raised when the previous weapon button is pressed.")]
        [SerializeField] private GameEvent onPreviousWeaponPressedEvent;
        [Tooltip("Event raised when the aiming state changes.")]
        [SerializeField] private BoolEvent onAimingStateChanged;

        [Header("Broadcasting on")]
        [Tooltip("Event raised when the active weapon changes, containing old and new weapon references.")]
        [SerializeField] private WeaponSwapEvent onWeaponChanged;

        private readonly List<AttachableBehaviour> m_SpawnedWeaponAttachables = new List<AttachableBehaviour>();
        private readonly List<IWeapon> m_WeaponImplementations = new List<IWeapon>();
        private readonly List<string> m_WeaponPrefabNames = new List<string>();
        private readonly Dictionary<string, AttachableNode> m_AttachmentNodes = new Dictionary<string, AttachableNode>();
        private readonly float m_WeaponSwitchAnimationSyncTime = 0.45f;
        private readonly NetworkVariable<PlayerWeaponState> m_PlayerWeaponState = new NetworkVariable<PlayerWeaponState>(
            new PlayerWeaponState(),
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner
        );

        private IWeapon m_CurrentWeapon;
        private AttachableBehaviour m_CurrentAttachableWeapon;
        private int m_CurrentWeaponIndex;
        // HUD MOBILE (punho em rede): true = desarmado de verdade. Vira
        // hasWeapon=false no PlayerWeaponState (pose UpperBody zerada em
        // todos os clientes) e a arma equipada fica DETACHADA/escondida,
        // para o attach não religar os renderers em late-join/mira/tecla.
        private bool m_IsUnequipped;
        // HUD MOBILE (B2/B3 morte/spawn): eliminado segundo o ciclo de
        // vida (SetEliminated, semeado do LifeState no spawn de rede).
        // Complementa o coreStats.IsAlive: cobre o cadáver já curado
        // mas ainda Eliminated e a morte antes do loadout terminar de
        // spawnar (SetEliminated sem arma atual era no-op e o attach do
        // fim do loadout punha a arma no corpo).
        private bool m_IsEliminated;
        // Attach recusado por morte (loadout/troca/mira) com intenção de
        // estar armado: o respawn (SetEliminated(false)/Update) re-attacha
        // e religa uma vez vivo, sem depender de toggle de mira.
        private bool m_AttachPendingAfterRespawn;
        private int m_AnimIDWeaponType;
        private bool m_IsAiming;
        private Animator m_Animator;
        private Coroutine m_WeaponSwitchCoroutine;
        // Weapon the in-progress switch will land on; -1 when no switch is in progress.
        private int m_PendingWeaponIndex = -1;
        private IWeapon m_SwitchFromWeapon;
        // Reload pressed while the switch animation plays; it starts when the switch ends.
        private bool m_ReloadQueued;
        private float m_WeaponSwitchClipLength = -1f;

        const string k_WeaponSwitchStateName = "WeaponSwitch";
        const string k_UpperBodyLayerName = "UpperBody";
        static readonly int k_IsSwitchingWeapon = Animator.StringToHash("IsSwitchingWeapon");
        static readonly int k_AnimIDIsReloading = Animator.StringToHash("IsReloading");
        // Frente SOCO (decisão Fabio 2026-12-11): desarmado/punho, a ação
        // primária (botão de tiro/ação) vira soco com o clipe Mixamo
        // Punching Bag; armado, tiro hip/ADS intacto. O trigger "Punch"
        // já existe no ShooterAnimator.controller (tipo Trigger, mesmo
        // padrão do "Shoot"); o ESTADO que o consome (Base Layer, clipe
        // Punching Bag aparado p/ um golpe, sem loop — MIXAMO-CLIP-
        // SETTINGS §4) é da frente de integração do Animator: enquanto
        // ele não existe, o trigger arma sem consumir e nada quebra
        // (TryPunch confere o parâmetro antes de disparar, então nem
        // warning de parâmetro inexistente sai). Rede: quem sincroniza
        // é o NetworkAnimator existente (ShooterAnimator), que replica
        // parâmetros/triggers do dono — nenhum RPC/servidor novo; vale
        // a mesma ressalva de autoridade do IsSwitchingWeapon (DA:
        // dono; client-server não-host: confirmar em runtime).
        // DANO/ALCANCE: pendentes de decisão do Fabio — o template não
        // tem melee (só o contrato IHittable); esta frente entrega
        // input + animação, sem inventar dano.
        static readonly int k_AnimIDPunch = Animator.StringToHash("Punch");
        // Anti-spam entre socos (s): a borda pressed já garante um soco
        // por toque (segurar/arrastar não redispara); isto só limita
        // toques repetidos. Provisório até o preview medir onde um
        // golpe do clipe começa/termina (trim) — ajustar aqui.
        private const float k_PunchCooldownSeconds = 0.5f;
        private float m_NextPunchTime;

        /// <summary>
        /// Gets the currently equipped weapon implementation.
        /// </summary>
        public IWeapon CurrentWeapon => m_CurrentWeapon;

        /// <summary>
        /// Gets the index of the currently equipped weapon in the weapon list.
        /// </summary>
        public int CurrentWeaponIndex => m_CurrentWeaponIndex;

        /// <summary>
        /// Gets the total number of weapons in the loadout.
        /// </summary>
        public int WeaponCount => m_WeaponImplementations?.Count ?? 0;

        /// <summary>
        /// HUD MOBILE (punho em rede): true quando desarmado via
        /// <see cref="SetUnequipped"/> (hasWeapon falso em rede).
        /// </summary>
        public bool IsUnequipped => m_IsUnequipped;

        #endregion

        #region Unity Methods

        private void Awake()
        {
            m_Animator = GetComponentInChildren<Animator>();
            m_AnimIDWeaponType = Animator.StringToHash("WeaponTypeID");

            var allNodes = GetComponentsInChildren<AttachableNode>(true);
            foreach (var node in allNodes)
            {
                if (!m_AttachmentNodes.TryAdd(node.gameObject.name, node))
                {
                    Debug.LogWarning($"Duplicate AttachableNode name found: {node.gameObject.name}. Only the first one will be used.", this);
                }
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            // HUD MOBILE (B2): semeia o eliminado do LifeState replicado
            // — a ordem dos OnNetworkSpawn (este vs. CorePlayerManager,
            // que replaya o estado p/ os addons) não importa, e um spawn
            // já Eliminated não attacha o loadout no cadáver.
            var lifeState = GetComponent<CorePlayerState>();
            m_IsEliminated = lifeState != null &&
                lifeState.LifeState == PlayerLifeState.Eliminated;

            if (IsOwner)
            {
                onPrimaryActionPressedEvent.RegisterListener(HandleFirePressed);
                onPrimaryActionReleasedEvent.RegisterListener(HandleFireReleased);
                onReloadPressedEvent.RegisterListener(HandleReloadPressed);
                onNextWeaponPressedEvent.RegisterListener(HandleNextWeaponPressed);
                onPreviousWeaponPressedEvent.RegisterListener(HandlePreviousWeaponPressed);
                onAimingStateChanged.RegisterListener(HandleAimingStateChanged);

                m_PlayerWeaponState.Value = new PlayerWeaponState { hasWeapon = false, isAiming = false, weaponIndex = 0 };

                if (weaponLoadout != null && weaponLoadout.weaponPrefabs.Count > 0)
                {
                    StartCoroutine(SpawnLoadoutWeaponsCoroutine());
                }
            }

            // HUD MOBILE (M3): spawn incondicional (sincronização
            // inicial vs. default 1,0; não é borda de hasWeapon).
            ApplyPlayerWeaponState();
            m_PlayerWeaponState.OnValueChanged += OnPlayerWeaponStateChanged;
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner)
            {
                onPrimaryActionPressedEvent.UnregisterListener(HandleFirePressed);
                onPrimaryActionReleasedEvent.UnregisterListener(HandleFireReleased);
                onReloadPressedEvent.UnregisterListener(HandleReloadPressed);
                onNextWeaponPressedEvent.UnregisterListener(HandleNextWeaponPressed);
                onPreviousWeaponPressedEvent.UnregisterListener(HandlePreviousWeaponPressed);
                onAimingStateChanged.UnregisterListener(HandleAimingStateChanged);

                foreach (var attachableWeapon in m_SpawnedWeaponAttachables)
                {
                    if (attachableWeapon != null && attachableWeapon.NetworkObject != null && attachableWeapon.NetworkObject.IsSpawned)
                    {
                        attachableWeapon.NetworkObject.Despawn();
                    }
                }
            }

            m_AttachPendingAfterRespawn = false;
            m_SpawnedWeaponAttachables.Clear();
            m_WeaponImplementations.Clear();
            m_WeaponPrefabNames.Clear();
            m_PlayerWeaponState.OnValueChanged -= OnPlayerWeaponStateChanged;

            base.OnNetworkDespawn();
        }

        private void OnDisable()
        {
            // HUD MOBILE (Revisão Hip Fire): desabilitar corta o tiro.
            // É o caminho da morte: ShooterAddon.OnEliminated faz
            // weaponController.enabled = false, mas o ResetAimState só
            // levanta onAimingStateChanged(false) se ESTAVA mirando —
            // morrendo em hip fire ninguém chamava StopFiring (o
            // CoreInputHandler também é desabilitado na eliminação, então
            // nem o released do FireHeld zerado pelo
            // ActionButtonsStateGuard chega), e o ModularWeapon (só os
            // MeshRenderers são desligados pelo ComponentController)
            // seguia atirando morto até esvaziar o pente. StopFiring é
            // idempotente; despawn/unload também passam por aqui sem dano.
            m_CurrentWeapon?.StopFiring();
            // Disabling stops coroutines, so a switch in progress would never complete
            ResetWeaponSwitch();
        }

        private void Update()
        {
            if (!IsOwner) return;

            // HUD MOBILE (B2 respawn limpo): attach que a morte recusou
            // (loadout terminou morto, ou a vida ainda não tinha voltado
            // no SetEliminated(false)) pousa aqui, já vivo e armado —
            // uma tentativa só: sem autoridade/nó o retry não resolve e
            // só spammaria RPC/warning. Morto este Update nem roda
            // (ShooterAddon desabilita o controller na eliminação).
            if (m_AttachPendingAfterRespawn && !m_IsUnequipped &&
                CanShowWeapon() && m_PendingWeaponIndex < 0 &&
                m_CurrentAttachableWeapon != null &&
                m_CurrentAttachableWeapon.HasAuthority)
            {
                m_AttachPendingAfterRespawn = false;
                if (!IsCurrentWeaponAttached())
                {
                    UpdateWeaponAttachment();
                }
                if (IsCurrentWeaponAttached())
                {
                    SetCurrentWeaponActive(true);
                }
            }

            UpdatePlayerWeaponState();
        }

        // HUD MOBILE (B2/B3): arma só aparece/attacha vivo e não
        // eliminado. coreStats nulo falha aberto (como o WeaponHudUpdater)
        // porque aí quem manda é a flag do ciclo de vida.
        private bool CanShowWeapon()
        {
            return !m_IsEliminated && (coreStats == null || coreStats.IsAlive);
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Checks if the specified weapon prefab is already in the spawned weapon list.
        /// </summary>
        /// <param name="weaponPrefab">The weapon prefab GameObject to check.</param>
        /// <returns>True if the weapon prefab is already spawned, false otherwise.</returns>
        public bool HasWeaponPrefab(GameObject weaponPrefab)
        {
            if (weaponPrefab == null || m_WeaponPrefabNames == null)
                return false;

            string weaponPrefabName = weaponPrefab.name.Replace("(Clone)", "").Trim();

            foreach (var existingWeaponName in m_WeaponPrefabNames)
            {
                if (string.Equals(weaponPrefabName, existingWeaponName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Gets the weapon index from the current player weapon state.
        /// </summary>
        /// <returns>The current weapon index.</returns>
        public int GetWeaponIndex()
        {
            return m_PlayerWeaponState.Value.weaponIndex;
        }

        /// <summary>
        /// Sets the active state of the current weapon's visual components.
        /// </summary>
        /// <param name="isActive">Whether the weapon should be active or inactive.</param>
        public void SetCurrentWeaponActive(bool isActive)
        {
            if (m_CurrentAttachableWeapon != null)
            {
                var weaponObjectController = m_CurrentAttachableWeapon.GetComponent<ComponentController>();
                if (weaponObjectController != null)
                {
                    weaponObjectController.SetEnabled(isActive);
                }
            }
        }

        /// <summary>
        /// HUD MOBILE (punho em rede — patch antes só documentado no
        /// WeaponHudUpdater): desarmar/rearmar como estado de rede.
        /// Desarmado: hasWeapon=false no PlayerWeaponState (escrita Owner,
        /// mesma permissão de sempre; ApplyPlayerWeaponState zera a
        /// UpperBody em todos os clientes e late-join nasce sem pose de
        /// arma), tiro/mira/recarga/troca bloqueados nos handlers, e a
        /// arma equipada é escondida E detachada — só esconder não basta:
        /// o AttachableBehaviour força os renderers ligados a cada attach
        /// (AutoTrigger OnAttach/EnableOnAttach no prefab), inclusive no
        /// OnNetworkSessionSynchronized do late-join, sobrescrevendo o
        /// estado sincronizado do ComponentController. Detachada, o
        /// late-join recebe referência nula + StartEnabled=false e nasce
        /// escondida. Rearmar re-attacha na mão antes de religar os
        /// renderers (sem arma flutuando no container). Esqueleto,
        /// animações e modelo da arma intocados. Attach/detach/SetEnabled
        /// exigem autoridade do objeto, igual ao attach de mira/troca que
        /// já existia: em Distributed Authority o dono é a autoridade; em
        /// client-server com dono não-host isso já não funcionava antes
        /// deste patch (confirmar topologia real em runtime).
        /// </summary>
        public void SetUnequipped(bool unequipped)
        {
            if (!IsOwner) return;

            // HUD MOBILE (troca no hip): desarmar com troca em animação
            // (agora possível sem ADS, onde o SetAiming(false) do
            // DisarmNow não finaliza nada) pousa a troca ANTES de
            // esconder/detachar, para o punho esconder a arma final — sem
            // isso a coroutine trocava o CurrentWeapon já desarmado e o
            // registro de escondidas do HUD passava a mirar outra arma.
            // Recarga enfileirada na troca é descartada (não recarrega
            // desarmando); Reset cobre a fase pós-swap (bool/coroutine).
            if (unequipped && !m_IsUnequipped)
            {
                m_ReloadQueued = false;
                FinishPendingWeaponSwitch();
                ResetWeaponSwitch();
            }

            bool wasUnequipped = m_IsUnequipped;
            m_IsUnequipped = unequipped;

            if (unequipped)
            {
                m_AttachPendingAfterRespawn = false;
                m_CurrentWeapon?.StopFiring();
                SetCurrentWeaponActive(false);
                DetachCurrentWeapon();
            }
            else if (wasUnequipped && CanShowWeapon())
            {
                // HUD MOBILE (B2): rearmar morto só registra a intenção
                // (m_IsUnequipped=false); quem attacha/religa é o respawn
                // (SetEliminated(false)), não o cadáver.
                if (!IsCurrentWeaponAttached())
                {
                    UpdateWeaponAttachment();
                }
                SetCurrentWeaponActive(true);
            }

            // HUD MOBILE (M3): snap UpperBody só em borda de hasWeapon.
            bool hadWeapon = m_PlayerWeaponState.Value.hasWeapon;
            UpdatePlayerWeaponState();
            if (hadWeapon != m_PlayerWeaponState.Value.hasWeapon)
                ApplyPlayerWeaponState();

            // HUD MOBILE (B5): rig de mira recebe a arma EFETIVA.
            if (aimController != null) aimController.SetHasWeapon(!m_IsUnequipped && !m_IsEliminated && m_CurrentWeapon != null);
        }

        /// <summary>
        /// HUD MOBILE (morte em rede): eliminação/respawn da arma pelo
        /// dono. Morto, esconde E detacha (mesmo motivo do
        /// <see cref="SetUnequipped"/>: late-join durante a morte não pode
        /// ver a arma na mão do corpo pelo attach forçado). Respawn
        /// re-attacha e religa — exceto desarmado, que continua punho.
        /// Chamado pelo ShooterAddon em todos os clientes; só o dono age
        /// (antes o SetCurrentWeaponActive remoto só logava falta de
        /// autoridade no ComponentController).
        /// </summary>
        public void SetEliminated(bool isEliminated)
        {
            if (!IsOwner) return;

            // HUD MOBILE (B2): a flag vem primeiro — mesmo sem arma atual
            // (morte antes/durante o spawn do loadout) ela barra o attach
            // do fim do loadout, da troca e da mira até o respawn.
            m_IsEliminated = isEliminated;

            if (isEliminated)
            {
                m_IsAiming = false;
                m_CurrentWeapon?.StopFiring();
                SetCurrentWeaponActive(false);
                DetachCurrentWeapon();
            }
            else if (!m_IsUnequipped && CanShowWeapon())
            {
                // Respawn limpo: re-attacha (inclusive a arma que o
                // loadout terminou de spawnar já morto) e religa. Se a
                // vida ainda não voltou neste frame, CanShowWeapon barra
                // e o attach pendente pousa no Update ao reviver.
                m_AttachPendingAfterRespawn = false;
                if (!IsCurrentWeaponAttached())
                {
                    UpdateWeaponAttachment();
                }
                SetCurrentWeaponActive(true);
            }
            else if (!m_IsUnequipped && m_CurrentAttachableWeapon != null)
            {
                m_AttachPendingAfterRespawn = true;
            }

            // hasWeapon/isAiming em rede acompanham a morte/respawn na
            // hora (o Update está desligado enquanto eliminado).
            // HUD MOBILE (M3): snap só em borda (morte/respawn armado).
            bool hadWeapon = m_PlayerWeaponState.Value.hasWeapon;
            UpdatePlayerWeaponState();
            if (hadWeapon != m_PlayerWeaponState.Value.hasWeapon)
                ApplyPlayerWeaponState();

            // HUD MOBILE (B5): rig de mira recebe a arma EFETIVA.
            if (aimController != null) aimController.SetHasWeapon(!m_IsUnequipped && !m_IsEliminated && m_CurrentWeapon != null);
        }

        // Detach só se attachada de verdade e com autoridade: Detach()
        // loga erro se já estiver detachada.
        private void DetachCurrentWeapon()
        {
            if (m_CurrentAttachableWeapon != null &&
                m_CurrentAttachableWeapon.HasAuthority &&
                IsCurrentWeaponAttached())
            {
                m_CurrentAttachableWeapon.Detach();
            }
        }

        // AttachableBehaviour não expõe o estado; attachada = pai é um
        // dos AttachableNodes do personagem (detachada volta ao pai
        // original, no container da arma).
        private bool IsCurrentWeaponAttached()
        {
            if (m_CurrentAttachableWeapon == null) return false;
            var parent = m_CurrentAttachableWeapon.transform.parent;
            if (parent == null) return false;
            foreach (var node in m_AttachmentNodes.Values)
            {
                if (node != null && node.transform == parent) return true;
            }
            return false;
        }

        #endregion

        #region Private Methods

        private void HandleAimingStateChanged(bool isAiming)
        {
            // HUD MOBILE (B3): morto não entra em mira por nenhum
            // levantador do evento (o toggle do ShooterAddon também tem
            // gate); sair da mira morto continua valendo p/ limpar tiro
            // e troca pendente abaixo.
            m_IsAiming = isAiming && CanShowWeapon();

            if (!isAiming)
            {
                // HUD MOBILE (Frente Hip Fire): sair da mira NÃO corta mais
                // o tiro — hip fire continua com o botão segurado (soltar
                // o botão, trocar de arma ou desarmar é que para). Só para
                // se o jogador morreu (ResetAimState na eliminação — e,
                // morrendo sem mirar, o OnDisable via OnEliminated), para
                // não seguir atirando morto com o botão segurado.
                if (coreStats == null || !coreStats.IsAlive)
                {
                    m_CurrentWeapon?.StopFiring();
                }

                // The switch animation only plays while aiming; finish the swap now so re-aiming can't replay it
                FinishPendingWeaponSwitch();
                ResetWeaponSwitch();
            }

            // HUD MOBILE (punho em rede + B3): desarmado ou morto não
            // detach/re-attacha a arma (o attach religaria os renderers
            // no cadáver); rearmar/respawn é que attacha.
            if (!m_IsUnequipped && CanShowWeapon() &&
                m_CurrentAttachableWeapon != null && m_CurrentAttachableWeapon.HasAuthority)
            {
                m_CurrentAttachableWeapon.Detach();
                UpdateWeaponAttachment();
            }
        }

        private void HandleNextWeaponPressed()
        {
            // HUD MOBILE (punho em rede + NRE loadout): desarmado, morto/
            // eliminado ou pré-loadout (CurrentWeapon null) não troca por
            // tecla; a pressão é descartada, não enfileirada.
            if (m_IsUnequipped) return;
            if (!CanShowWeapon() || CurrentWeapon == null || CurrentWeapon.GetCurrentState() == WeaponState.Reloading || WeaponCount <= 1) return;
            // HUD MOBILE (troca no hip obstruído): obstrução só recusa
            // mirando (ADS). No hip ela EXISTE: a pose WallCollision
            // (IsColliding, ModularWeapon) toca também sem mirar; só o
            // offset de spine é ADS (AimController). A troca no hip
            // segue coerente porque SetActiveWeapon limpa a obstrução
            // da arma antiga (ResetObstructionState) e a nova reavalia
            // no Update — religando WallCollision/IsWeaponObstructed se
            // continuar obstruída — e o CanFire barra o tiro obstruído
            // nos dois modos, então trocar não libera tiro através da
            // parede. Punho segue escape.
            if (m_IsAiming && aimController != null && aimController.IsWeaponObstructed) return;
            SwitchToWeapon((GetTargetWeaponIndex() + 1) % WeaponCount);
        }

        private void HandlePreviousWeaponPressed()
        {
            if (m_IsUnequipped) return; // HUD MOBILE (punho em rede)
            if (!CanShowWeapon() || CurrentWeapon == null || CurrentWeapon.GetCurrentState() == WeaponState.Reloading || WeaponCount <= 1) return;
            // HUD MOBILE (troca no hip obstruído): idem next — só ADS recusa.
            if (m_IsAiming && aimController != null && aimController.IsWeaponObstructed) return;
            SwitchToWeapon((GetTargetWeaponIndex() - 1 + WeaponCount) % WeaponCount);
        }

        // Count weapon presses from the weapon being switched to, so quick presses are not lost.
        private int GetTargetWeaponIndex()
        {
            return m_PendingWeaponIndex >= 0 ? m_PendingWeaponIndex : m_CurrentWeaponIndex;
        }

        /// <summary>
        /// Frente SOCO: um soco por acionamento, só desarmado/punho e
        /// vivo. Chamado da borda pressed da ação primária (touch e
        /// dispositivo chegam pelo mesmo evento; menu já barra no
        /// CoreInputHandler/ActionButton e morto o handler nem roda —
        /// as guardas aqui são a última linha). Retorna true se o soco
        /// disparou. Sem dano/alcance por decisão pendente (ver campo).
        /// </summary>
        public bool TryPunch()
        {
            if (!IsOwner || !m_IsUnequipped || m_IsEliminated ||
                (coreStats != null && !coreStats.IsAlive) ||
                m_Animator == null ||
                Time.time < m_NextPunchTime)
                return false;
            // Parâmetro ausente (controller sem o trigger) = caminho
            // pronto sem referência quebrada: não dispara nem avisa.
            if (!HasAnimatorParameter(k_AnimIDPunch,
                    AnimatorControllerParameterType.Trigger))
                return false;
            m_NextPunchTime = Time.time + k_PunchCooldownSeconds;
            m_Animator.SetTrigger(k_AnimIDPunch);
            return true;
        }

        private bool HasAnimatorParameter(int id,
            AnimatorControllerParameterType type)
        {
            foreach (var parameter in m_Animator.parameters)
            {
                if (parameter.nameHash == id && parameter.type == type)
                    return true;
            }
            return false;
        }

        private void HandleFirePressed()
        {
            // Frente SOCO: desarmado, a ação primária é soco (um por
            // toque; cooldown no TryPunch). Armado segue o tiro abaixo,
            // sem nenhuma mudança de gate/origem/direção.
            if (m_IsUnequipped)
            {
                TryPunch();
                return;
            }
            // HUD MOBILE (Frente Hip Fire): removido o gate "!m_IsAiming"
            // do template — atira mirando (câmera Aim/zoom + ponto preciso
            // do AimController) E sem mirar (hip fire: o AimController já
            // mantém PreciseAimTargetPosition no centro da câmera via
            // UpdateDefaultAimPositions, então a direção sai do cano para
            // o centro da tela). Demais gates intactos (vivo, CanFire,
            // troca de arma, recarga).
            if (m_IsUnequipped || // HUD MOBILE (punho em rede): sem tiro desarmado
                !CanShowWeapon() || // morto/eliminado (incl. cadáver curado) não atira
                CurrentWeapon == null ||
                !CurrentWeapon.CanFire() ||
                m_Animator.GetBool(k_IsSwitchingWeapon) ||
                m_Animator.GetBool(k_AnimIDIsReloading)) return;

            Vector3 fireOrigin = Camera.main != null ? Camera.main.transform.position : transform.position;
            Vector3 aimTargetPosition = aimController.PreciseAimTargetPosition;

            Transform muzzleTransform = (CurrentWeapon as ModularWeapon)?.Muzzle ?? aimController.AimTransform;
            Vector3 fireDirection = (aimTargetPosition - muzzleTransform.position).normalized;

            CurrentWeapon.Fire(gameObject, fireOrigin, fireDirection);
        }

        private void HandleFireReleased()
        {
            m_CurrentWeapon?.StopFiring();
        }

        private void HandleReloadPressed()
        {
            if (m_IsUnequipped) return; // HUD MOBILE (punho em rede)
            if (!CanShowWeapon() || CurrentWeapon == null || CurrentWeapon.GetCurrentState() == WeaponState.Reloading) return;

            // The reload animation cannot start until the switch ends, so the ammo timer would run out first
            if (m_Animator != null && m_Animator.GetBool(k_IsSwitchingWeapon))
            {
                m_ReloadQueued = true;
                return;
            }

            if (CurrentWeapon is ModularWeapon simpleWeapon && simpleWeapon.NeedsReload())
            {
                CurrentWeapon.TryReload();
            }
        }

        private void OnPlayerWeaponStateChanged(PlayerWeaponState previous, PlayerWeaponState current)
        {
            // Non-owners synchronize weapon changes from the network state
            if (!IsOwner && previous.weaponIndex != current.weaponIndex)
            {
                SetActiveWeapon(current.weaponIndex);
            }
            // HUD MOBILE (M3): isAiming/weaponIndex sozinhos não
            // snapam contra o hip 0,65 — quem move é o damp.
            if (previous.hasWeapon != current.hasWeapon)
                ApplyPlayerWeaponState();
        }

        private void ApplyPlayerWeaponState()
        {
            if (m_Animator == null) return;

            // Set animator layer weight based on whether the player has a weapon equipped
            m_Animator.SetLayerWeight(1, m_PlayerWeaponState.Value.hasWeapon ? 1.0f : 0.0f);
        }

        private void UpdatePlayerWeaponState()
        {
            if (!IsSpawned) return;

            var currentState = m_PlayerWeaponState.Value;
            // HUD MOBILE (punho em rede + B2): desarmado ou morto =
            // hasWeapon falso em rede (pose UpperBody zerada em todos os
            // clientes/late-join, inclusive loadout que terminou morto).
            if (currentState.UpdateState(CurrentWeapon != null && !m_IsUnequipped && CanShowWeapon(), m_IsAiming, m_CurrentWeaponIndex))
            {
                m_PlayerWeaponState.Value = currentState;
            }
        }

        private IEnumerator SpawnLoadoutWeaponsCoroutine()
        {
            yield return null;

            foreach (var weaponPrefab in weaponLoadout.weaponPrefabs)
            {
                if (weaponPrefab == null) continue;

                GameObject weaponContainer = Instantiate(weaponPrefab);
                NetworkObject weaponNetworkObject = weaponContainer.GetComponent<NetworkObject>();
                if (weaponNetworkObject == null) { Destroy(weaponContainer); continue; }

                AttachableBehaviour attachableWeapon = weaponContainer.GetComponentInChildren<AttachableBehaviour>();
                if (attachableWeapon == null) { Destroy(weaponContainer); continue; }

                ModularWeapon weaponComponent = attachableWeapon.GetComponent<ModularWeapon>();
                if (weaponComponent == null) { Destroy(weaponContainer); continue; }

                weaponNetworkObject.SpawnWithOwnership(OwnerClientId);
                yield return new WaitUntil(() => weaponNetworkObject.IsSpawned);

                weaponContainer.SetActive(false);
                m_SpawnedWeaponAttachables.Add(attachableWeapon);
                m_WeaponImplementations.Add(weaponComponent);
                m_WeaponPrefabNames.Add(weaponPrefab.name.Replace("(Clone)", "").Trim());
            }

            if (m_WeaponImplementations.Count > 0)
            {
                int startIndex = Mathf.Clamp(weaponLoadout.defaultWeaponIndex, 0, m_WeaponImplementations.Count - 1);
                SetActiveWeapon(startIndex);
            }
        }

        private void SwitchToWeapon(int index)
        {
            if (!IsOwner) return;
            SetActiveWeapon(index);
            UpdatePlayerWeaponState();
        }

        private IEnumerator AnimationSyncedWeaponSwitch(int index, IWeapon oldWeapon)
        {
            // TODO: Fix animation timing to match in a better way by using animation events
            // Wait for the weapon switching animation to reach the swap point
            // HUD MOBILE (troca no hip): o gate era m_IsAiming (ADS real),
            // então sem mirar a troca era instantânea — sem animação e sem
            // bloqueio de tiro (IsSwitchingWeapon nunca ligava). A animação
            // em si não precisa de ADS: a transição AnyState->WeaponSwitch
            // exige o PARÂMETRO IsAiming do Animator, que o HudHipCarryPose
            // já força armado no hip (peso UpperBody 1,0 durante a troca).
            // Gate novo = IsOwner: dono anima/bloqueia mirando E no hip;
            // cópia remota continua instantânea como sempre (o weaponIndex
            // em rede só muda depois do swap do dono, então animar no
            // remoto atrasaria o modelo mais 0,45 s atrás do dono). Host
            // dono: o NetworkAnimator transmite IsSwitchingWeapon como no
            // ADS; cliente não-host: limite pré-existente do template.
            // Spawn inicial (oldWeapon null) e mesma arma seguem
            // instantâneos; punho nem chega aqui (handlers guardam
            // m_IsUnequipped) e desarmar no meio finaliza a troca antes
            // (SetUnequipped). Sair do ADS no meio continua finalizando na
            // hora (HandleAimingStateChanged), como antes.
            if (oldWeapon != null && oldWeapon != m_WeaponImplementations[index] && IsOwner)
            {
                float startTime = Time.time;
                m_Animator.SetBool(k_IsSwitchingWeapon, true);
                yield return new WaitForSeconds(m_WeaponSwitchAnimationSyncTime);

                // Presses during the wait retarget this switch instead of restarting it
                if (m_PendingWeaponIndex >= 0) index = m_PendingWeaponIndex;

                // Swap now, but keep the switch animation (and the block on firing) until most of it has played
                CompleteWeaponSwitch(index, oldWeapon, holdSwitchPose: true);
                float unlockTime = GetWeaponSwitchClipLength() * weaponSwitchFireUnlock;
                float remaining = unlockTime - (Time.time - startTime);
                if (remaining > 0f) yield return new WaitForSeconds(remaining);

                EndWeaponSwitch();
                yield break;
            }

            CompleteWeaponSwitch(index, oldWeapon);
        }

        private float GetWeaponSwitchClipLength()
        {
            if (m_WeaponSwitchClipLength < 0f)
            {
                m_WeaponSwitchClipLength = m_WeaponSwitchAnimationSyncTime;
                var controller = m_Animator != null ? m_Animator.runtimeAnimatorController : null;
                if (controller != null)
                {
                    foreach (var clip in controller.animationClips)
                    {
                        if (clip != null && clip.name == k_WeaponSwitchStateName)
                        {
                            m_WeaponSwitchClipLength = clip.length;
                            break;
                        }
                    }
                }
            }

            return m_WeaponSwitchClipLength;
        }

        // Ends a switch that is still waiting on its animation, swapping the weapon right away.
        private void FinishPendingWeaponSwitch()
        {
            if (m_PendingWeaponIndex < 0) return;

            int index = m_PendingWeaponIndex;
            if (m_WeaponSwitchCoroutine != null)
            {
                StopCoroutine(m_WeaponSwitchCoroutine);
            }

            CompleteWeaponSwitch(index, m_SwitchFromWeapon);
        }

        private void CompleteWeaponSwitch(int index, IWeapon oldWeapon, bool holdSwitchPose = false)
        {
            // Detach the old weapon from the attachment node
            // HUD MOBILE (punho em rede): desarmado a antiga já foi
            // detachada pelo SetUnequipped; Detach de novo só logaria erro.
            if (!m_IsUnequipped && m_CurrentAttachableWeapon != null)
            {
                if (m_CurrentAttachableWeapon.HasAuthority) m_CurrentAttachableWeapon.Detach();
            }

            // Update to the new weapon
            m_CurrentWeaponIndex = index;
            m_CurrentAttachableWeapon = m_SpawnedWeaponAttachables[m_CurrentWeaponIndex];
            m_CurrentWeapon = m_WeaponImplementations[m_CurrentWeaponIndex];

            if (m_CurrentAttachableWeapon != null)
            {
                UpdateWeaponAttachment();
            }

            // Raise weapon swap event for owner
            if (IsOwner && onWeaponChanged != null && oldWeapon != m_CurrentWeapon)
            {
                onWeaponChanged.Raise(new WeaponSwapPayload { OldWeapon = oldWeapon, NewWeapon = m_CurrentWeapon });
            }

            // Update animator with new weapon type
            if (m_CurrentWeapon != null)
            {
                var weaponData = m_CurrentWeapon.GetWeaponData();
                if (weaponData != null)
                {
                    m_Animator.SetInteger(m_AnimIDWeaponType, weaponData.weaponTypeID);
                }
            }

            // Update animation rigging overrides for the new weapon
            if (m_CurrentAttachableWeapon != null)
            {
                if (aimController != null && m_CurrentWeapon != null)
                {
                    var weaponData = m_CurrentWeapon.GetWeaponData();
                    if (weaponData != null)
                    {
                        aimController.UpdateAnimationRiggingOverrides(weaponData.spineAimWeight);
                    }
                }
            }

            // Reset weapon switching animator state and coroutine reference, unless the animation still plays out
            if (!holdSwitchPose)
            {
                EndWeaponSwitch();
            }
            m_PendingWeaponIndex = -1;
            m_SwitchFromWeapon = null;
        }

        private void SetActiveWeapon(int index)
        {
            if (m_WeaponImplementations == null || m_WeaponImplementations.Count == 0)
            {
                m_CurrentWeapon = null;
                m_CurrentAttachableWeapon = null;
                return;
            }

            // A switch is already playing: retarget it rather than restart its animation
            if (m_PendingWeaponIndex >= 0)
            {
                m_PendingWeaponIndex = index;
                return;
            }

            // The last switch is still playing out after its swap: start the animation over for this one
            if (m_WeaponSwitchCoroutine != null)
            {
                StopCoroutine(m_WeaponSwitchCoroutine);
                m_WeaponSwitchCoroutine = null;
                int layer = m_Animator.GetLayerIndex(k_UpperBodyLayerName);
                // HUD MOBILE (troca no hip): reiniciar a animação também
                // sem ADS (mesmo gate IsOwner da coroutine; no hip o
                // parâmetro IsAiming forçado pelo HudHipCarryPose mantém
                // o estado WeaponSwitch alcançável).
                if (IsOwner && layer >= 0) m_Animator.CrossFadeInFixedTime(k_WeaponSwitchStateName, 0.15f, layer, 0f);
            }

            IWeapon oldWeapon = m_CurrentWeapon;
            oldWeapon?.StopFiring();

            // Reset obstruction state on the old weapon to prevent stuck animator states
            if (oldWeapon is ModularWeapon modularWeapon)
            {
                modularWeapon.ResetObstructionState();
            }

            m_PendingWeaponIndex = index;
            m_SwitchFromWeapon = oldWeapon;
            Coroutine switchCoroutine = StartCoroutine(AnimationSyncedWeaponSwitch(index, oldWeapon));

            // A switch with no animation completes inside StartCoroutine; keep no stale reference to it
            m_WeaponSwitchCoroutine = m_PendingWeaponIndex >= 0 ? switchCoroutine : null;
        }

        // Clears a switch that was stopped before it completed, so later presses can switch again.
        private void ResetWeaponSwitch()
        {
            if (m_WeaponSwitchCoroutine != null)
            {
                StopCoroutine(m_WeaponSwitchCoroutine);
                m_WeaponSwitchCoroutine = null;
            }

            m_PendingWeaponIndex = -1;
            m_SwitchFromWeapon = null;
            m_ReloadQueued = false;
            if (m_Animator != null) m_Animator.SetBool(k_IsSwitchingWeapon, false);
        }

        // The switch animation is done: release the fire block and start a reload pressed during it.
        private void EndWeaponSwitch()
        {
            m_Animator.SetBool(k_IsSwitchingWeapon, false);
            m_WeaponSwitchCoroutine = null;

            if (m_ReloadQueued)
            {
                m_ReloadQueued = false;
                HandleReloadPressed();
            }
        }

        private void UpdateWeaponAttachment()
        {
            // HUD MOBILE (punho em rede): desarmado nunca attacha (loadout
            // spawnando, troca em animação ou mira não religam a arma);
            // quem attacha de novo é o SetUnequipped(false)/respawn.
            if (m_IsUnequipped) return;

            // HUD MOBILE (B2/B3): morto/eliminado nunca attacha — gate
            // central p/ todos os chamadores (fim do spawn do loadout,
            // CompleteWeaponSwitch, mira, rearmar). A intenção armada
            // fica pendente p/ o respawn pousar o attach (Update/
            // SetEliminated(false)); a arma segue detachada/escondida
            // no container, sem renderers religados no cadáver.
            if (!CanShowWeapon())
            {
                if (m_CurrentAttachableWeapon != null)
                {
                    m_AttachPendingAfterRespawn = true;
                }
                return;
            }
            if (m_CurrentAttachableWeapon == null || !m_CurrentAttachableWeapon.HasAuthority || m_CurrentWeapon == null)
            {
                return;
            }

            WeaponData weaponData = m_CurrentWeapon.GetWeaponData();
            if (weaponData == null)
            {
                Debug.LogWarning($"Current weapon '{m_CurrentAttachableWeapon.name}' is missing WeaponData.", this);
                return;
            }

            // HUD MOBILE (Frente Hip Fire): arma equipada fica SEMPRE na
            // mão (handAttachmentNodeName), mirando ou não. Antes, sem
            // mirar ela ia para o nó idle (Spine_Attach nas costas /
            // Hip_Attach no quadril) e só aparecia na mão ao mirar.
            // O AttachableBehaviour sincroniza o nó em rede, então os
            // outros jogadores também veem a arma na mão. Esqueleto,
            // animações e modelo da arma intocados: sem mirar, a camada
            // UpperBody fica em "No UpperBody Override" e a arma segue a
            // mão direita na locomoção; mirando, pose/rig de mira do
            // template assumem como antes.
            string targetNodeName = weaponData.handAttachmentNodeName;

            if (!string.IsNullOrEmpty(targetNodeName) && m_AttachmentNodes.TryGetValue(targetNodeName, out AttachableNode targetNode))
            {
                if (targetNode != null)
                {
                    m_CurrentAttachableWeapon.Attach(targetNode);
                    m_AttachPendingAfterRespawn = false;
                }
            }
            else if (!string.IsNullOrEmpty(targetNodeName))
            {
                Debug.LogWarning($"AttachableNode named '{targetNodeName}' not found for weapon '{weaponData.weaponName}'.", this);
            }
        }

        #endregion
    }
}
