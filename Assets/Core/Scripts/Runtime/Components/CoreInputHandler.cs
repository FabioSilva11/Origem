using System.Collections;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
// HUD MOBILE (Frente 9): ponte dos controles touch. Assembly própria sem
// dependências (Assets/HUDMobile/Core/Bridge) para não criar referência circular.
using Origem.HudMobile;

namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// Handles core player input using Unity's Input System and broadcasts actions via GameEvents.
    /// This component handles core movement inputs (Move, Look, Jump, Sprint).
    ///
    /// HUD MOBILE (Frente 9, integração): além dos dispositivos (teclado/mouse/gamepad),
    /// este handler mescla a entrada touch do HUD mobile (HudInputBridge: joystick,
    /// arrastar câmera, botões correr/pular/agachar/atirar) nos MESMOS GameEvents.
    /// Move = dispositivo + joystick (magnitude limitada a 1); Look touch é delta em
    /// pixels de tela convertido pela escala abaixo; Sprint/Fire são OU lógico com
    /// disparo só nas bordas; Jump touch vira pressed + released após um toque curto.
    /// Agachar (não existe no template) é aplicado aqui via altura do
    /// CharacterController + altura do PlayerCameraRoot + teto de velocidade,
    /// sem tocar esqueleto, animações ou arma. Para reverter: remover os blocos
    /// marcados "HUD MOBILE" e a referência Origem.HudMobile.Bridge do asmdef.
    /// </summary>
    public class CoreInputHandler : NetworkBehaviour
    {
        #region Fields

        [Header("Core Game Events")]
        [Tooltip("Raised when the player provides movement input.")]
        [SerializeField] private Vector2Event onMoveInput;
        [Tooltip("Raised when the player provides look/camera input.")]
        [SerializeField] private Vector2Event onLookInput;
        [Tooltip("Raised when the jump button is pressed.")]
        [SerializeField] private GameEvent onJumpPressed;
        [Tooltip("Raised when the jump button is released.")]
        [SerializeField] private GameEvent onJumpReleased;
        [Tooltip("Raised when the sprint state changes (pressed or released).")]
        [SerializeField] private BoolEvent onSprintStateChanged;
        [Tooltip("Raised when the primary action button is pressed.")]
        [SerializeField] private GameEvent onPrimaryActionPressed;
        [Tooltip("Raised when the primary action button is released.")]
        [SerializeField] private GameEvent onPrimaryActionReleased;

        private GameplayInputSystem_Actions m_InputActions;
        private GameManager m_GameManager;

        // ---- HUD MOBILE (Frente 9): estado da mescla touch + dispositivo ----
        // O template espera Look como delta de ponteiro em pixels (binding
        // <Pointer>/delta sem processador; CoreCameraController faz
        // yaw += x*sensibilidade). Sensibilidade efetiva: FreeLook nasce 0,5°/unid.
        // mas o ShooterAddon sobrescreve para 1,0 ao voltar da mira (estado
        // estável); Aim 0,5. Conversão auditada pela Frente 8: 0,2 normalizado
        // pela largura de referência (1672) = 0,20°/px de referência no FreeLook
        // estável, 180° em ~54% da largura, igual em qualquer resolução/DPI
        // (mesma fração de tela arrastada = mesmos graus; sem curva de
        // aceleração, 1:1 linear). Não há slider de sensibilidade (proibido
        // pelo Fabio) — este fator fixo é a única conversão. O look cru da
        // Touchscreen via <Pointer>/delta é filtrado em HandleLook (Frente
        // CÂMERA), senão o mesmo dedo gira a câmera duas vezes. Sinais:
        // arrastar para a direita gira para a direita, para cima olha p/ cima.
        private const float k_TouchLookScale = 0.2f;
        private const float k_ReferenceWidth = 1672f;
        private const float k_TouchJumpHoldSeconds = 0.12f;
        // Frente PULO: altura do pulo em metros (ápice dos pés). O prefab
        // [BB] ShooterPlayer serializa jumpHeight: 2.7 no CoreMovement —
        // 1,5× a altura do personagem (1,80 m), sensação de plataforma de
        // salto relatada no celular (v0 = sqrt(2·15·2,7) = 9,0 m/s, 1,2 s no
        // ar). O padrão do código do template é 1.2 (CoreMovement.jumpHeight,
        // gravidade -15), que é o valor restaurado aqui pela nossa camada,
        // sem editar prefab/template: v0 = 6,0 m/s, ~0,8 s no ar. Para
        // ajustar o feel, mexer só nesta constante (ex.: 1.0 = pulo mais
        // baixo estilo battle royale; 1.5 se algum degrau ficar inalcançável).
        private const float k_JumpHeightMeters = 1.2f;
        // Frente VELOCIDADE (relato do Fabio no celular: andar ruim/lento).
        // Valores do prefab [BB] ShooterPlayer: andar 3,0 m/s, correr
        // 6,0 m/s — e a velocidade-alvo ainda é multiplicada pela magnitude
        // analógica (WalkAbility), então meio curso de joystick andava a
        // 1,5 m/s e 75% do curso a 2,25 m/s: sensação de arrastar. O padrão
        // de código do template (CoreMovement) é andar 4,0 / correr 6,0.
        // Ajuste da nossa camada (sem editar prefab/template, aplicado no
        // spawn do owner como k_JumpHeightMeters): andar 4,2 m/s (+40%,
        // faixa de battle royale mobile) e correr 6,8 m/s (+13%; razão
        // correr/andar cai de 2,0x para ~1,6x, sem virar rápido demais).
        // Junto vai a curva de resposta do joystick abaixo, que levanta o
        // meio curso sem mexer no teto. Agachado: 3,0x0,45=1,35 -> 4,2x0,40
        // = 1,68 m/s (razão reduzida p/ não acelerar demais agachado).
        private const float k_WalkSpeedMetersPerSecond = 4.2f;
        private const float k_SprintSpeedMetersPerSecond = 6.8f;
        // Curva de resposta do joystick touch: magnitude^0,75 (só a nossa
        // entrada; teclado/gamepad intactos). Meio curso: 0,50 -> 0,59
        // (andar 1,5 -> 2,5 m/s); 75% do curso: 0,75 -> 0,81 (2,25 -> 3,4
        // m/s); curso cheio continua 1,0 (4,2 m/s). Perto do centro segue
        // proporcional e controlável (zona morta de 10% do joystick).
        private const float k_TouchMoveResponseExponent = 0.75f;
        // Magnitude do joystick (saída bruta do bridge, 0..1) a partir da
        // qual "mexer no joystick" conta como pedir direção manual e
        // cancela o correr alternado (ver CancelSprintOnFireOrJoystick).
        private const float k_JoystickCancelSprintThreshold = 0.2f;
        private const float k_CrouchHeightRatio = 0.62f;   // 1,80m -> ~1,12m
        private const float k_CrouchCameraDrop = 0.38f;    // PlayerCameraRoot 1,375 -> ~1,0
        private const float k_CrouchSpeedRatio = 0.40f;
        // Frente SOCO (decisão Fabio 2026-12-11): Punching Bag é o ataque
        // de quando não dá p/ atirar — desarmado/punho, o botão de
        // tiro/ação vira soco. Slots do HudInputBridge.SelectedSlot:
        // 3 = arma (tiro hip/ADS), 4 = sentinela desarmado
        // (WeaponHudUpdater.SlotUnarmed, fora dos slots 0..3 do
        // inventário rápido). Só esses dois liberam a ação primária;
        // kit/energético/granada (0..2) continuam bloqueando.
        private const int k_SlotWeapon = 3;
        private const int k_SlotUnarmed = 4;

        private Vector2 m_DeviceMove;
        private Vector2 m_LastRaisedMove;
        private bool m_DeviceSprint;
        private bool m_DeviceFire;
        private bool m_CombinedSprint;
        private bool m_CombinedFire;
        // Frente VELOCIDADE: joystick já estava em curso útil no frame
        // anterior (detecção de borda p/ cancelar o correr ao PEGAR o
        // joystick, sem cancelar quando o correr é ligado com ele já
        // segurado desde o frame anterior — ver
        // CancelSprintOnFireOrJoystick).
        private bool m_PrevTouchMoveActive;
        private float m_TouchJumpReleaseAt = -1f;

        private CharacterController m_Controller;
        private CoreMovement m_Movement;
        private Transform m_CameraRoot;
        private bool m_CrouchCaptured;
        private float m_StandHeight;
        private float m_StandBottomY;
        private float m_StandCameraY;
        private float m_StandMoveSpeed;
        private float m_StandSprintSpeed;
        private float m_CrouchBlend; // 0 = em pé, 1 = agachado
        // Frente SYNC AGACHAR: dono publica o alvo EFETIVO (pós-
        // IsStandBlocked) p/ todos; remoto só aplica o blend na cápsula,
        // sem câmera/velocidade (locais do dono). Escrita só na borda.
        // CORREÇÃO (sync nunca rodava no remoto): a leitura NÃO pode ser
        // polling no Update — CorePlayerManager.OnNetworkSpawn chama
        // DisableOwnerOnlyComponents() p/ não-dono, que faz
        // coreInput.enabled = false, e Update não roda em componente
        // desabilitado (só o snap de spawn/late-join aplicava). O remoto
        // assina OnValueChanged e roda o blend numa coroutine: pela
        // documentação do Unity 6000, enabled = false NÃO para coroutines
        // (só SetActive(false)/Destroy param, e o objeto do jogador nunca
        // é desativado — morte/remoto só desabilitam componentes e o
        // CharacterController). Assim não é preciso manter este handler
        // habilitado no remoto (input continua morto lá) nem tocar
        // CorePlayerManager/prefab/cena.
        private readonly NetworkVariable<bool> m_NetworkedCrouch =
            new NetworkVariable<bool>(false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Owner);
        private Coroutine m_RemoteCrouchBlendRoutine;
        // Frente SYNC AGACHAR (morte): dono eliminado também tem este
        // handler desabilitado (CorePlayerManager.HandleLifeStateChanged),
        // então o UpdateCrouch não publica o "levantou" da morte
        // (ActionButtonsStateGuard zera o CrouchToggled, mas ninguém
        // republicava até o respawn). O dono assina o OnLifeStateChanged
        // e publica em pé direto no evento, sem depender do Update.
        private CorePlayerState m_PlayerState;
        // ---- fim HUD MOBILE ----

        #endregion

        #region Unity Lifecycle & Network Callbacks

        private void Awake()
        {
            m_InputActions = new GameplayInputSystem_Actions();
        }

        public override void OnNetworkSpawn()
        {
            // Frente SYNC AGACHAR: baseline comum dono+remoto (ajuste de
            // pulo/velocidade dentro dela segue só do dono). Late-join:
            // remoto nasce com o valor publicado, snap direto no blend.
            // Dono (re)spawnando zera blend/valor (objeto reaproveitado).
            // Guard: spawn repetido sem despawn não recaptura baseline
            // agachada como se fosse a altura em pé.
            if (!m_CrouchCaptured) CaptureCrouchBaseline();
            if (IsOwner)
            {
                ApplyCrouchBlend(0f);
                PublishCrouch(false);
                // Frente SYNC AGACHAR (morte): publica "levantou" no
                // evento de eliminação (ver m_PlayerState). O -= antes do
                // += impede inscrição duplicada em spawn repetido sem
                // despawn. Sem CorePlayerState no objeto (prefab
                // variante), falha aberta: volta o comportamento antigo
                // (republica no respawn via UpdateCrouch).
                if (m_PlayerState == null) m_PlayerState = GetComponent<CorePlayerState>();
                if (m_PlayerState != null)
                {
                    m_PlayerState.OnLifeStateChanged -= HandleLifeStateChangedForCrouch;
                    m_PlayerState.OnLifeStateChanged += HandleLifeStateChangedForCrouch;
                }
            }
            else
            {
                ApplyCrouchBlend(m_NetworkedCrouch.Value ? 1f : 0f, capsuleOnly: true);
                // Frente SYNC AGACHAR (correção): daqui em diante quem
                // move o blend remoto é o evento + coroutine, não o
                // Update (este componente nasce desabilitado no remoto).
                // O -= antes do += impede inscrição duplicada em spawn
                // repetido sem despawn; o snap acima cobre o late-join.
                m_NetworkedCrouch.OnValueChanged -= HandleNetworkedCrouchChanged;
                m_NetworkedCrouch.OnValueChanged += HandleNetworkedCrouchChanged;
            }

            if (IsOwner && m_InputActions != null)
            {
                RegisterInputActions();
                SubscribeToMenuState();
                RefreshInputEnabled();
                // HUD MOBILE (Frente 9). O -= antes do += (Frente PULO)
                // impede inscrição duplicada se OnNetworkSpawn rodar de novo
                // sem despawn: evento duplicado não empilha altura (a
                // velocidade é atribuída, não somada), mas cobraria stamina
                // duas vezes pelo mesmo toque.
                HudInputBridge.JumpPressed -= HandleTouchJumpPressed;
                HudInputBridge.JumpPressed += HandleTouchJumpPressed;
            }
        }

        public override void OnDestroy()
        {
            // HUD MOBILE (Frente 9)
            HudInputBridge.JumpPressed -= HandleTouchJumpPressed;
            UnsubscribeFromMenuState();
            // Frente SYNC AGACHAR: despawn nem sempre precede o destroy
            // (disconnect); não deixar inscrição pendurada.
            UnsubscribeCrouchSync();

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
                // HUD MOBILE (Frente 9): não deixar touch "preso" entre sessões.
                HudInputBridge.JumpPressed -= HandleTouchJumpPressed;
                HudInputBridge.Move = Vector2.zero;
                HudInputBridge.SprintHeld = false;
                HudInputBridge.SprintExhausted = false;
                HudInputBridge.FireHeld = false;
                HudInputBridge.CrouchToggled = false;
                m_PrevTouchMoveActive = false;
                HudInputBridge.ConsumeLookDelta();
            }

            // Frente SYNC AGACHAR: restaura em pé no despawn, dono e
            // remoto (reaproveitado não nasce agachado nem captura
            // baseline agachada). Só local: despawn não escreve na
            // NetworkVariable; o dono republica no próximo spawn/Update.
            // Para a coroutine do blend antes do snap p/ ela não
            // reaplicar o alvo velho depois da restauração.
            UnsubscribeCrouchSync();
            ApplyCrouchBlend(0f, capsuleOnly: !IsOwner);
            m_CrouchCaptured = false;
        }

        #endregion

        #region Input Registration

        private void RegisterInputActions()
        {
            m_InputActions.Player.Move.performed += HandleMove;
            m_InputActions.Player.Move.canceled += HandleMove;

            m_InputActions.Player.Look.performed += HandleLook;
            m_InputActions.Player.Look.canceled += HandleLook;

            m_InputActions.Player.Jump.performed += HandleJumpPressed;
            m_InputActions.Player.Jump.canceled += HandleJumpReleased;

            m_InputActions.Player.Sprint.started += HandleSprintState;
            m_InputActions.Player.Sprint.canceled += HandleSprintState;

            m_InputActions.Player.PrimaryAction.started += HandlePrimaryActionPressed;
            m_InputActions.Player.PrimaryAction.canceled += HandlePrimaryActionReleased;
        }

        private void UnregisterInputActions()
        {
            m_InputActions.Player.Move.performed -= HandleMove;
            m_InputActions.Player.Move.canceled -= HandleMove;

            m_InputActions.Player.Look.performed -= HandleLook;
            m_InputActions.Player.Look.canceled -= HandleLook;

            m_InputActions.Player.Jump.performed -= HandleJumpPressed;
            m_InputActions.Player.Jump.canceled -= HandleJumpReleased;

            m_InputActions.Player.Sprint.started -= HandleSprintState;
            m_InputActions.Player.Sprint.canceled -= HandleSprintState;

            m_InputActions.Player.PrimaryAction.started -= HandlePrimaryActionPressed;
            m_InputActions.Player.PrimaryAction.canceled -= HandlePrimaryActionReleased;
        }

        private void SubscribeToMenuState()
        {
            UnsubscribeFromMenuState();

            m_GameManager = GameManager.Instance;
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

        private void HandleMenuStateChanged(GameManager.MenuStates state) => RefreshInputEnabled();

        /// <summary>
        /// Gameplay input is on only while the game has the player's attention (see <see cref="GameManager.MenuState"/>).
        /// Turning the action map off also releases every held key, so a key held while the menu opens
        /// does not keep the player moving. When it comes back on, movement and sprint that are still held resume.
        /// </summary>
        private void RefreshInputEnabled()
        {
            if (!IsOwner || m_InputActions == null) return;

            if (GameManager.IsGameplayInputAllowed)
            {
                m_InputActions.Player.Enable();
            }
            else
            {
                m_InputActions.Player.Disable();
            }
        }

        // HUD MOBILE (Frente 9): os handlers de dispositivo só guardam o estado;
        // quem dispara os GameEvents é a mescla (dispositivo OU touch) abaixo,
        // para um não cancelar o outro (ex.: soltar o Shift com o botão de
        // correr touch ainda pressionado não pode parar a corrida).
        private void HandleMove(InputAction.CallbackContext context)
        {
            m_DeviceMove = context.ReadValue<Vector2>();
            RaiseMergedMove();
        }
        private void HandleLook(InputAction.CallbackContext context)
        {
            // HUD MOBILE (Frente 8): captura/teste pode suprimir o look de
            // mouse (ponteiro de teste clicando nos controles touch).
            if (HudInputBridge.SuppressDeviceLook) return;
            // HUD MOBILE (Frente CÂMERA, correção da sensibilidade no celular):
            // o binding de Look é <Pointer>/delta e Touchscreen HERDA de
            // Pointer (delta = primaryTouch/delta, em px crus) — sem este
            // filtro, o dedo primário alimentava a câmera DUAS vezes: cru e
            // sem escala por aqui (1 unid./px; ~1,0°/px no FreeLook estável,
            // ~8x o pretendido) E escalado pela ponte do HUD no Update.
            // Pior: se o primeiro dedo fosse o do joystick, arrastar o
            // joystick girava a câmera cru. No Editor isso não aparecia
            // (mouse é o caminho pretendido e o driver de teste usa
            // SuppressDeviceLook). O look de toque é EXCLUSIVO da ponte
            // (CameraDragArea -> HudInputBridge, metade direita, um dedo,
            // escala normalizada por largura); aqui só mouse/gamepad/joystick.
            if (context.control != null && context.control.device is Touchscreen) return;
            onLookInput?.Raise(context.ReadValue<Vector2>());
        }
        private void HandleJumpPressed(InputAction.CallbackContext context) => onJumpPressed?.Raise();
        private void HandleJumpReleased(InputAction.CallbackContext context) => onJumpReleased?.Raise();
        private void HandleSprintState(InputAction.CallbackContext context)
        {
            m_DeviceSprint = context.ReadValueAsButton();
            RaiseMergedSprint();
        }
        private void HandlePrimaryActionPressed(InputAction.CallbackContext context)
        {
            m_DeviceFire = true;
            RaiseMergedFire();
        }
        private void HandlePrimaryActionReleased(InputAction.CallbackContext context)
        {
            m_DeviceFire = false;
            RaiseMergedFire();
        }

        // ---- HUD MOBILE (Frente 9): mescla touch -> mesmos GameEvents ----

        private void Update()
        {
            if (!IsSpawned) return;
            // Frente SYNC AGACHAR: remoto não lê input. Na prática este
            // Update nem roda no remoto (componente desabilitado pelo
            // CorePlayerManager — quem move o blend é o OnValueChanged +
            // coroutine, ver m_NetworkedCrouch); a guarda fica como
            // defesa: se um dia o handler for habilitado no remoto,
            // nenhum caminho de input abaixo vaza p/ ele.
            if (!IsOwner)
            {
                UpdateRemoteCrouch();
                return;
            }

            if (!GameManager.IsGameplayInputAllowed)
            {
                // Menu aberto: descarta o arrasto acumulado (sem salto de câmera
                // ao voltar) e solta movimento/corrida/tiro touch.
                HudInputBridge.ConsumeLookDelta();
                if (m_LastRaisedMove != Vector2.zero)
                {
                    m_LastRaisedMove = Vector2.zero;
                    onMoveInput?.Raise(Vector2.zero);
                }
                RaiseMergedSprint();
                // Menu não é exaustão: sem isto o disco pulsaria "exausto"
                // atrás do menu só porque o sprint mesclado desligou.
                HudInputBridge.SprintExhausted = false;
                RaiseMergedFire();
                // Joystick segurado através do menu não é "pegar o
                // joystick" ao voltar: sincroniza a borda.
                m_PrevTouchMoveActive = IsTouchMoveActive();
                // Frente SYNC AGACHAR: publica/aplica o alvo efetivo
                // também com o menu aberto (postura preservada atrás do
                // menu, mas sair de baixo de um teto com menu aberto
                // precisa republicar). Morrer NÃO passa por aqui: o
                // handler é desabilitado na eliminação e quem publica o
                // "levantou" é HandleLifeStateChangedForCrouch.
                UpdateCrouch();
                return;
            }

            // Antes de mesclar movimento/sprint: atirar ou pegar o
            // joystick desliga o correr já neste frame (sem injetar
            // corrida automática nem disparar sprint um frame a mais).
            CancelSprintOnFireOrJoystick();
            RaiseMergedMove();

            Vector2 lookDelta = HudInputBridge.ConsumeLookDelta();
            if (lookDelta.sqrMagnitude > 0f && Screen.width > 0)
                onLookInput?.Raise(lookDelta * k_TouchLookScale * (k_ReferenceWidth / Screen.width));

            RaiseMergedSprint();
            RetrySprintAfterStamina();
            PublishSprintExhausted();
            RaiseMergedFire();

            if (m_TouchJumpReleaseAt >= 0f && Time.time >= m_TouchJumpReleaseAt)
            {
                m_TouchJumpReleaseAt = -1f;
                onJumpReleased?.Raise();
            }

            UpdateCrouch();
        }

        private bool IsTouchMoveActive() =>
            HudInputBridge.Move.sqrMagnitude
                > k_JoystickCancelSprintThreshold * k_JoystickCancelSprintThreshold;

        // Frente VELOCIDADE (pedidos do Fabio no celular):
        // - ATIRAR desliga o correr (nível, não borda): enquanto o tiro
        //   está pressionado com a arma selecionada, o toggle de corrida
        //   fica desligado — atirar correndo vira andar atirando, e tocar
        //   correr no meio do tiro não religa até soltar o tiro e tocar
        //   de novo. Vale p/ touch e dispositivo (mesma condição do
        //   RaiseMergedFire, slot 3). O disco do botão apaga sozinho
        //   (ActionButton.Update sincroniza com SprintHeld).
        // - MEXER NO JOYSTICK correndo desliga o correr (BORDA): o correr
        //   é toggle com corrida automática p/ frente; pegar o joystick e
        //   empurrar além do limiar é pedir direção manual, então cancela
        //   o toggle e o personagem passa a ANDAR na direção do joystick.
        //   Borda (e não nível) de propósito: ligar o correr com o
        //   joystick já segurado DESDE O FRAME ANTERIOR continua correndo
        //   na direção segurada (senão o botão de correr pareceria
        //   quebrado p/ quem já está andando), e só um novo
        //   pegar-e-empurrar cancela. B3 (MENU-B2B3B4-PLANO §3): a borda
        //   cancela mesmo se cair no MESMO frame em que o correr ligou —
        //   sem a antiga isenção pelo sprint do frame anterior, que
        //   consumia a borda e fazia o resultado depender da ordem
        //   intra-frame dos dedos
        //   (empurrar um frame depois cancelava; no mesmo, nunca).
        //   Toque dentro da zona morta/limiar não cancela. Andar normal
        //   não muda: sem correr ligado, nada aqui escreve em SprintHeld.
        // - Agachar já desliga o correr no ActionButton (mantido).
        private void CancelSprintOnFireOrJoystick()
        {
            // Frente SOCO: socar (slot 4) cancela o correr igual atirar
            // (slot 3) — mesma ação primária, sem sprint-soco.
            if ((HudInputBridge.FireHeld || m_DeviceFire)
                && (HudInputBridge.SelectedSlot == k_SlotWeapon
                    || HudInputBridge.SelectedSlot == k_SlotUnarmed))
                HudInputBridge.SprintHeld = false;

            bool touchMoveActive = IsTouchMoveActive();
            // B3: borda do joystick cancela sempre que o correr estiver
            // ligado, inclusive se ligou neste mesmo frame (ver acima);
            // joystick já segurado desde o frame anterior não tem borda
            // e não cancela.
            if (HudInputBridge.SprintHeld
                && touchMoveActive && !m_PrevTouchMoveActive)
                HudInputBridge.SprintHeld = false;
            m_PrevTouchMoveActive = touchMoveActive;
        }

        private void RaiseMergedMove()
        {
            if (!GameManager.IsGameplayInputAllowed) return;
            // Frente VELOCIDADE: curva de resposta só do joystick touch
            // (magnitude^0,75, ver k_TouchMoveResponseExponent) antes da
            // mescla; direção intacta, teto continua 1.
            Vector2 touchMove = HudInputBridge.Move;
            float touchMagnitude = touchMove.magnitude;
            if (touchMagnitude > 0.0001f)
                touchMove *= Mathf.Pow(Mathf.Clamp01(touchMagnitude),
                    k_TouchMoveResponseExponent) / touchMagnitude;
            Vector2 merged = Vector2.ClampMagnitude(m_DeviceMove + touchMove, 1f);

            // HUD MOBILE (Frente Correr): correr é ALTERNADO por toque.
            // Sem isto, ligar o correr ainda não corria de verdade:
            // WalkAbility multiplica sprintSpeed pela magnitude do
            // joystick, então meio curso correndo (6 x 0,5) = andar em
            // curso cheio (3) — no celular parecia botão quebrado.
            // Regras com o correr ligado (e não agachado):
            // - Joystick/dispositivo em curso útil (> 0,25): magnitude
            //   cheia na direção pedida — correr é correr, sem precisar
            //   esmagar o joystick até o fim do curso. (Frente
            //   VELOCIDADE: isto vale p/ joystick já segurado quando o
            //   correr foi ligado; PEGAR o joystick durante a corrida
            //   automática cancela o toggle antes daqui — ver
            //   CancelSprintOnFireOrJoystick — e passa a andar.)
            // - Sem direção pedida: corrida automática para a frente
            //   (relativo à câmera, como o joystick para cima), para o
            //   toque no botão correr sozinho já sair correndo e o
            //   polegar direito ficar livre p/ câmera/atirar. Atirando
            //   não injeta frente (parado atirando não anda sozinho) e
            //   atirar também desliga o toggle (idem acima).
            if (HudInputBridge.SprintHeld && !HudInputBridge.CrouchToggled)
            {
                if (merged.magnitude > 0.25f)
                    merged = merged.normalized;
                else if (!HudInputBridge.FireHeld && !m_DeviceFire)
                    merged = Vector2.up;
            }

            if ((merged - m_LastRaisedMove).sqrMagnitude < 0.000001f) return;
            m_LastRaisedMove = merged;
            onMoveInput?.Raise(merged);
        }

        private void RaiseMergedSprint()
        {
            bool combined = GameManager.IsGameplayInputAllowed
                && (m_DeviceSprint || HudInputBridge.SprintHeld);
            if (combined == m_CombinedSprint) return;
            m_CombinedSprint = combined;
            onSprintStateChanged?.Raise(combined);
        }

        // HUD MOBILE (Frente 8, fase 2): correndo drena stamina; ao zerar o
        // template desliga o sprint (SetSprintState(false)) mas o botão
        // continua segurado e RaiseMergedSprint só dispara nas bordas —
        // sem isto a corrida nunca volta com a stamina regenerada.
        // Regra adotada: correr ligado = correr; re-dispara o evento
        // quando há stamina de novo (limiar 5 evita liga/desliga no 1).
        private CoreStatsHandler m_Stats;
        private float m_NextSprintRetry;

        private void RetrySprintAfterStamina()
        {
            if (!m_CombinedSprint || Time.time < m_NextSprintRetry) return;
            if (m_Movement == null) m_Movement = GetComponent<CoreMovement>();
            if (m_Movement == null || m_Movement.IsSprinting) return;
            if (m_Stats == null) m_Stats = GetComponent<CoreStatsHandler>();
            if (m_Stats == null || m_Stats.GetCurrentValue(StatKeys.Stamina) < 5f) return;
            m_NextSprintRetry = Time.time + 0.5f;
            onSprintStateChanged?.Raise(true);
        }

        // Frente EXAUSTO VISUAL (só visual; limiar/cooldown do retry acima
        // inalterados): publica SprintHeld && !IsSprinting p/ o disco do
        // botão distinguir "correndo" (sólido) de "toggle ligado esperando
        // stamina" (apagado pulsante) durante o ciclo serra 0–5. Depois do
        // RaiseMergedSprint/Retry de propósito: o BoolEvent é síncrono
        // (HandleSprint já aplicou SetSprintState), então ligar o correr
        // com stamina não pisca "exausto" nem por um frame, e o sopro de
        // corrida do retry acende o disco no mesmo frame. Sprint de
        // dispositivo (Shift) sem toggle não entra: o disco é do botão.
        private void PublishSprintExhausted()
        {
            if (m_Movement == null) m_Movement = GetComponent<CoreMovement>();
            HudInputBridge.SprintExhausted = HudInputBridge.SprintHeld
                && (m_Movement == null || !m_Movement.IsSprinting);
        }

        private void RaiseMergedFire()
        {
            // HUD MOBILE (Frente 8, fase 2, pedido da Frente 3): só atira com
            // o slot da arma selecionado (3) — vale p/ touch e dispositivo.
            // Frente SOCO: o sentinela desarmado (4) também passa — quem
            // decide tiro × soco é o WeaponController (m_IsUnequipped);
            // aqui só a BORDA pressed/released é gerada, então segurar ou
            // arrastar (câmera) não redispara: um soco por toque, igual o
            // pressed do tiro. Trocar punho<->arma com o botão segurado
            // não gera borda nova (combined segue true): nem soco nem tiro
            // acidental na troca — soltar e tocar de novo.
            bool combined = GameManager.IsGameplayInputAllowed
                && (HudInputBridge.SelectedSlot == k_SlotWeapon
                    || HudInputBridge.SelectedSlot == k_SlotUnarmed)
                && (m_DeviceFire || HudInputBridge.FireHeld);
            if (combined == m_CombinedFire) return;
            m_CombinedFire = combined;
            if (combined) onPrimaryActionPressed?.Raise();
            else onPrimaryActionReleased?.Raise();
        }

        private void HandleTouchJumpPressed()
        {
            if (!IsSpawned || !IsOwner || !GameManager.IsGameplayInputAllowed) return;
            onJumpPressed?.Raise();
            // Toque curto: released logo depois, como um toque rápido no espaço
            // (o released alimenta o pulo variável do CoreMovement).
            m_TouchJumpReleaseAt = Time.time + k_TouchJumpHoldSeconds;
        }

        // ---- HUD MOBILE (Frente 9): agachar ----
        // O template não tem crouch e esqueleto/animações/arma são intocáveis,
        // então agachar = cápsula mais baixa (passa sob obstáculos, colide mais
        // baixo), câmera mais baixa e velocidade reduzida (sem corrida agachado).
        // Limitação honesta: o modelo visual continua em pé.

        private void CaptureCrouchBaseline()
        {
            m_Controller = GetComponent<CharacterController>();
            m_Movement = GetComponent<CoreMovement>();
            // Frente PULO: aplica a altura de pulo da nossa camada (ver
            // k_JumpHeightMeters). Só o dono processa o próprio pulo
            // (CoreMovement.Update/JumpAbility), então basta aqui no spawn
            // do owner; prefab e template ficam intactos. Frente SYNC
            // AGACHAR: baseline comum, mas este ajuste é só do dono — no
            // remoto as velocidades capturadas nunca são aplicadas.
            if (IsOwner && m_Movement != null)
            {
                m_Movement.jumpHeight = k_JumpHeightMeters;
                // Frente VELOCIDADE: andar/correr da nossa camada (ver
                // k_WalkSpeedMetersPerSecond), ANTES de capturar a base
                // em pé abaixo — o agachar deriva daqui (ApplyCrouchBlend
                // interpola entre m_StandMoveSpeed/m_StandSprintSpeed e a
                // velocidade agachada), então captura depois disto é o que
                // faz levantar voltar p/ 4,2/6,8 e não p/ 3,0/6,0 do prefab.
                m_Movement.moveSpeed = k_WalkSpeedMetersPerSecond;
                m_Movement.sprintSpeed = k_SprintSpeedMetersPerSecond;
            }
            Transform cameraRoot = transform.Find("PlayerCameraRoot");
            m_CameraRoot = cameraRoot;
            if (m_Controller == null) return;
            m_StandHeight = m_Controller.height;
            m_StandBottomY = m_Controller.center.y - m_Controller.height * 0.5f;
            m_StandCameraY = m_CameraRoot != null ? m_CameraRoot.localPosition.y : 0f;
            if (m_Movement != null)
            {
                m_StandMoveSpeed = m_Movement.moveSpeed;
                m_StandSprintSpeed = m_Movement.sprintSpeed;
            }
            m_CrouchCaptured = true;
        }

        private void UpdateCrouch()
        {
            if (!m_CrouchCaptured) return;
            float target = HudInputBridge.CrouchToggled ? 1f : 0f;
            if (target < m_CrouchBlend && IsStandBlocked()) target = m_CrouchBlend;
            // Frente SYNC AGACHAR: publica o alvo EFETIVO pós-
            // IsStandBlocked (desligar sob teto segue true até sair de
            // baixo dele). Antes do retorno por blend já no alvo, senão
            // valor velho na rede nunca seria corrigido parado no alvo.
            PublishCrouch(target > 0f);
            if (Mathf.Approximately(target, m_CrouchBlend)) return;
            float blend = Mathf.MoveTowards(m_CrouchBlend, target, Time.deltaTime * 6f);
            ApplyCrouchBlend(blend);
        }

        // Frente SYNC AGACHAR: escrita só na borda (valor igual não
        // reescreve nem suja a variável p/ replicar).
        private void PublishCrouch(bool crouched)
        {
            if (!IsOwner || !IsSpawned) return;
            if (m_NetworkedCrouch.Value != crouched)
                m_NetworkedCrouch.Value = crouched;
        }

        // Frente SYNC AGACHAR (correção): o dono mudou o alvo publicado;
        // o remoto (handler desabilitado, sem Update) acorda a coroutine
        // do blend. Só remoto assina; a guarda cobre troca de dono.
        private void HandleNetworkedCrouchChanged(bool previous, bool current)
        {
            if (IsOwner || !IsSpawned) return;
            UpdateRemoteCrouch();
        }

        // Frente SYNC AGACHAR (morte): dono eliminado publica "levantou"
        // direto no evento — o Update está desabilitado na morte e o
        // remoto ficaria agachado na rede até o respawn. Só publica, sem
        // mexer no blend local: câmera/cápsula locais seguem como estão
        // durante a morte (comportamento atual) e o UpdateCrouch do
        // respawn levanta o dono (CrouchToggled já zerado pelo
        // ActionButtonsStateGuard). Teto sobre a cabeça não segura o
        // "levantou" da morte: o respawn é em outro lugar e, se nascer
        // sob teto agachado, o UpdateCrouch republica true.
        private void HandleLifeStateChangedForCrouch(PlayerLifeState newState)
        {
            if (!IsOwner) return;
            if (newState == PlayerLifeState.Eliminated)
                PublishCrouch(false);
        }

        private void UnsubscribeCrouchSync()
        {
            m_NetworkedCrouch.OnValueChanged -= HandleNetworkedCrouchChanged;
            if (m_PlayerState != null)
                m_PlayerState.OnLifeStateChanged -= HandleLifeStateChangedForCrouch;
            if (m_RemoteCrouchBlendRoutine != null)
            {
                StopCoroutine(m_RemoteCrouchBlendRoutine);
                m_RemoteCrouchBlendRoutine = null;
            }
        }

        // Frente SYNC AGACHAR: garante a coroutine do blend remoto
        // rodando (chamada pelo evento; pelo Update só se o handler um
        // dia estiver habilitado no remoto). Reinicia em vez de reusar
        // p/ nunca ficar presa num handle de coroutine já morta.
        private void UpdateRemoteCrouch()
        {
            if (!m_CrouchCaptured) return;
            if (m_RemoteCrouchBlendRoutine != null)
                StopCoroutine(m_RemoteCrouchBlendRoutine);
            m_RemoteCrouchBlendRoutine = StartCoroutine(RemoteCrouchBlendRoutine());
        }

        // Remoto segue o publicado na mesma taxa do dono (6/s, blend
        // suave preservado), só na cápsula — câmera e velocidade são do
        // dono. Relê o alvo a cada frame: alternar agachar no meio do
        // blend só inverte a direção, sem salto. Termina sozinha ao
        // chegar no alvo (nada roda parado no remoto).
        private IEnumerator RemoteCrouchBlendRoutine()
        {
            while (m_CrouchCaptured)
            {
                float target = m_NetworkedCrouch.Value ? 1f : 0f;
                if (Mathf.Approximately(target, m_CrouchBlend)) break;
                ApplyCrouchBlend(
                    Mathf.MoveTowards(m_CrouchBlend, target, Time.deltaTime * 6f),
                    capsuleOnly: true);
                yield return null;
            }
            m_RemoteCrouchBlendRoutine = null;
        }

        private bool IsStandBlocked()
        {
            // Não levanta com teto/obstáculo sobre a cabeça (ignora o próprio corpo).
            float radius = m_Controller.radius * 0.9f;
            Vector3 origin = transform.position + Vector3.up * (m_Controller.center.y + m_Controller.height * 0.5f - radius);
            float distance = m_StandHeight - m_Controller.height;
            if (distance <= 0.01f) return false;
            var hits = Physics.SphereCastAll(origin, radius, Vector3.up, distance, ~0, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                return true;
            }
            return false;
        }

        // capsuleOnly (Frente SYNC AGACHAR): remoto/despawn de remoto só
        // mexem na cápsula; câmera e velocidade só no dono.
        private void ApplyCrouchBlend(float blend, bool capsuleOnly = false)
        {
            if (!m_CrouchCaptured) return;
            m_CrouchBlend = blend;
            float height = Mathf.Lerp(m_StandHeight, m_StandHeight * k_CrouchHeightRatio, blend);
            m_Controller.height = height;
            Vector3 center = m_Controller.center;
            center.y = m_StandBottomY + height * 0.5f; // pés no mesmo lugar
            m_Controller.center = center;
            if (!capsuleOnly && m_CameraRoot != null)
            {
                Vector3 p = m_CameraRoot.localPosition;
                p.y = m_StandCameraY - k_CrouchCameraDrop * blend;
                m_CameraRoot.localPosition = p;
            }
            if (!capsuleOnly && m_Movement != null)
            {
                float crouchSpeed = m_StandMoveSpeed * k_CrouchSpeedRatio;
                m_Movement.moveSpeed = Mathf.Lerp(m_StandMoveSpeed, crouchSpeed, blend);
                m_Movement.sprintSpeed = Mathf.Lerp(m_StandSprintSpeed, crouchSpeed, blend);
            }
        }
        // ---- fim HUD MOBILE ----

        #endregion
    }
}
