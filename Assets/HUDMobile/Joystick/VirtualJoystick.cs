using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Lógica do joystick virtual: 360°, sensibilidade proporcional à distância
    /// do centro, zona morta pequena e retorno automático ao centro ao soltar.
    ///
    /// Entrada via interfaces de ponteiro do uGUI. Multitoque: o primeiro toque
    /// que cai na área do joystick é "dono" dele (rastreado pelo pointerId);
    /// toques simultâneos de outros dedos (câmera, correr, pular, atirar...)
    /// são ignorados aqui e continuam livres para os outros controles, porque
    /// o EventSystem entrega cada pointerId ao objeto que o capturou no
    /// PointerDown. Um segundo dedo sobre o próprio joystick não rouba nem
    /// reseta o controle.
    ///
    /// Saída: escreve o vetor normalizado (magnitude ≤ 1, x = direita,
    /// y = frente) em <see cref="HudInputBridge.Move"/> a cada mudança e zera
    /// ao soltar. Quem injeta isso no movimento do template é a Frente 9.
    ///
    /// AUDITORIA DE CONVENÇÕES (Frente 5, 2026-12-11) — a saída acima casa
    /// 1:1 com a semântica do Move do template, sem inversão nem reescala:
    /// 1. Origem: CoreInputHandler.HandleMove (CoreInputHandler.cs:225) lê o
    ///    Vector2 cru do InputSystem e RaiseMergedMove (:288-291) soma
    ///    HudInputBridge.Move ao do dispositivo com ClampMagnitude(...,1) —
    ///    nenhum sinal trocado. Os bindings (GameplayInputSystem_Actions.
    ///    inputactions, ação Move, sem processors): composite WASD
    ///    up=w / down=s / left=a / right=d e &lt;Gamepad&gt;/leftStick, ou
    ///    seja, W/analógico para cima = +Y (frente), D/direita = +X. É
    ///    exatamente o que este joystick escreve (local do uGUI tem Y para
    ///    cima: dedo para cima = +Y, para a direita = +X).
    /// 2. Consumo: onMoveInput -> CorePlayerManager.HandleMoveInput
    ///    (CorePlayerManager.cs:246) -> CoreMovement.SetMoveInput
    ///    (CoreMovement.cs:296), sem transformar o vetor.
    /// 3. Direção: WalkAbility.Process (WalkAbility.cs:116) monta
    ///    Vector3(MoveInput.x, 0, MoveInput.y).normalized — +Y vira +Z
    ///    (frente), +X vira +X (direita), diagonal normalizada (não anda
    ///    mais rápido na diagonal). O modo é CameraRelative
    ///    (CoreMovement.cs:64; directionMode: 2 no [BB] ShooterPlayer.
    ///    prefab:495): WalkAbility.cs:128 gira esse vetor só pelo yaw da
    ///    câmera (TargetRotationY, alimentado por CorePlayerManager.cs:404
    ///    a partir de CoreCameraController.CurrentHorizontalLookAngle).
    ///    Logo: joystick para cima = para onde a câmera olha, direita =
    ///    direita da câmera — relativo à câmera, não ao personagem/mundo.
    /// 4. Magnitude/velocidade: andar vs correr é o Sprint (WalkAbility.
    ///    cs:72: sprintSpeed vs moveSpeed; no ShooterPlayer 6 vs 3), MAS a
    ///    magnitude também conta: a velocidade-alvo já nasce multiplicada
    ///    pela magnitude analógica (WalkAbility.cs:88-94, patch da Frente 9
    ///    na fase 1: targetSpeed *= Clamp01(InputMagnitude)) — meio curso
    ///    ≈ metade da velocidade, e reduzir o curso sem soltar desacelera
    ///    de verdade (o "snap" antigo que travava na velocidade cheia foi
    ///    corrigido lá). A zona morta de 10% com reescala 0..1 daqui é
    ///    compatível (o template não aplica zona morta própria ao vetor
    ///    já mesclado).
    /// 5. Animação: ShooterAnimator.cs:290 usa InputMagnitude (MotionSpeed)
    ///    e :313-314 copia MoveInput.x/y direto para StrafeX/StrafeY ao
    ///    mirar — mesmos sinais, sem inversão.
    /// Conclusão: nenhuma correção necessária nesta pasta; não inverter
    /// eixos nem aplicar escala extra aqui, senão anda invertido/torto.
    ///
    /// FASE 2 (Frente 1, 2026-12-11) — robustez do toque, sem mudar a saída:
    /// 1. O HUD some via CanvasGroup (blocksRaycasts=false) ao morrer /
    ///    trocar de cena / abrir menu, SEM OnDisable — e o PointerUp pode
    ///    nunca chegar (EventSystem recriado na troca de cena). Sem rede de
    ///    segurança, m_HasActivePointer ficava preso para sempre: Move
    ///    congelado e o joystick morto até reiniciar (segundo dedo é
    ///    ignorado por desenho). Agora: Update solta se o grupo do HUD
    ///    parar de receber raycast, sceneLoaded solta, e um watchdog lê o
    ///    dispositivo real (Touchscreen/Mouse/Pen via ExtendedPointer-
    ///    EventData — pointerId de toque NÃO é o touchId, é
    ///    (deviceId&lt;&lt;24)+touchId) e solta se o dedo/botão já não está
    ///    pressionado.
    /// 2. O watchdog também aplica a posição atual do dedo a cada frame,
    ///    então o ajuste fino perto do centro não espera o limiar de drag
    ///    do EventSystem (pixelDragThreshold ~10 px de tela ≈ 17% do curso
    ///    na resolução de referência): andar devagar responde na hora.
    /// 3. CoreInputHandler.OnNetworkDespawn zera HudInputBridge.Move por
    ///    fora; com a deduplicação antiga (m_Output == value), segurar o
    ///    dedo parado após o respawn nunca reescrevia o vetor. SetOutput
    ///    agora compara também com a ponte e o Update reafirma a saída
    ///    enquanto o toque dono estiver vivo.
    /// </summary>
    public sealed class VirtualJoystick : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler,
        ICanvasRaycastFilter
    {
        /// <summary>Distância máxima do centro do knob (px de referência).
        /// Base Ø210, knob Ø82: com 58 o knob fica dentro do contorno da base.</summary>
        public const float TravelRadius = 58f;

        /// <summary>Raio da área de toque (px de referência) — maior que a base
        /// (105) para o polegar não precisar acertar o círculo exato, sem
        /// invadir a barra de vida à direita nem a metade da câmera.</summary>
        public const float TouchRadius = 145f;

        /// <summary>Zona morta como fração do raio de curso (pequena).</summary>
        public const float DeadZone = 0.10f;

        // Feedback discreto, sem neon/brilho (estilo HudTheme).
        public static readonly Color ArrowIdleColor = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color ArrowActiveColor = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color BaseIdleTint = new Color(1f, 1f, 1f, 0.92f);
        private static readonly Color KnobIdleTint = new Color(0.94f, 0.94f, 0.94f, 1f);

        private RectTransform m_Rect;      // TouchArea (pivot no centro do joystick)
        private RectTransform m_Knob;
        private Image m_BaseImage;
        private Image m_KnobImage;
        private Image[] m_Arrows;
        private Vector2[] m_ArrowDirs;

        private bool m_HasActivePointer;
        private int m_ActivePointerId;
        private int m_ActiveTouchId;       // touchId real (0 = não é toque)
        private InputDevice m_ActiveDevice; // Touchscreen/Mouse/Pen do dono
        private Camera m_PressCamera;      // câmera do PointerDown (overlay = null)
        private CanvasGroup m_CanvasGroup; // grupo do HUD (some sem OnDisable)
        private Vector2 m_KnobOffset;      // px de referência a partir do centro
        private Vector2 m_Output;          // último vetor escrito no bridge

        public void Initialize(RectTransform knob, Image baseImage, Image knobImage,
            Image[] arrows, Vector2[] arrowDirs)
        {
            m_Knob = knob;
            m_BaseImage = baseImage;
            m_KnobImage = knobImage;
            m_Arrows = arrows;
            m_ArrowDirs = arrowDirs;
            SetPressedVisual(false);
            UpdateArrows();
        }

        private void Awake()
        {
            m_Rect = (RectTransform)transform;
            m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            // Começa neutro mesmo se uma sessão anterior deixou resíduo.
            HudInputBridge.Move = Vector2.zero;
        }

        private void OnEnable()
        {
            if (m_CanvasGroup == null) m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            // Troca de cena no meio do toque: o PointerUp pode se perder
            // (EventSystem da cena antiga destruído) — solta aqui para o
            // toque nunca ficar preso nem o joystick morto na cena nova.
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (m_HasActivePointer) Release();
            SetKnobOffset(Vector2.zero);
        }

        // ------------------------------------------------------------------
        // Área de toque circular: os cantos do quadrado da TouchArea não
        // recebem raycast, então não bloqueiam controles vizinhos.
        // ------------------------------------------------------------------
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (m_Rect == null) m_Rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Rect, screenPoint, eventCamera, out Vector2 local))
                return false;
            // 'local' está em px de referência (pivot no centro), em qualquer
            // resolução — o CanvasScaler cuida da escala.
            return local.sqrMagnitude <= TouchRadius * TouchRadius;
        }

        // ------------------------------------------------------------------
        // Ponteiro (multitoque: só o pointerId dono comanda o joystick)
        // ------------------------------------------------------------------
        public void OnPointerDown(PointerEventData eventData)
        {
            if (m_HasActivePointer) return; // segundo dedo não rouba o joystick
            if (eventData.button != PointerEventData.InputButton.Left) return;

            m_HasActivePointer = true;
            m_ActivePointerId = eventData.pointerId;
            m_PressCamera = eventData.pressEventCamera;
            // Identidade real do dedo/botão para o watchdog do Update.
            // (pointerId de toque é (deviceId<<24)+touchId — não serve para
            // consultar o Touchscreen; o touchId vem no evento estendido.)
            m_ActiveTouchId = 0;
            m_ActiveDevice = null;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_ActiveDevice = extended.device;
                if (extended.pointerType == UIPointerType.Touch)
                    m_ActiveTouchId = extended.touchId;
            }
            SetPressedVisual(true);
            ApplyPointer(eventData); // resposta imediata, sem esperar arrastar
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsActivePointer(eventData)) return;
            ApplyPointer(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!IsActivePointer(eventData)) return;
            Release();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            // Rede de segurança: se o arrasto terminar sem PointerUp (ex.: o
            // EventSystem cancelar o ponteiro), solta do mesmo jeito. Se o
            // PointerUp vier depois, ele é ignorado (já não há dono).
            if (!IsActivePointer(eventData)) return;
            Release();
        }

        private bool IsActivePointer(PointerEventData eventData)
        {
            return m_HasActivePointer && eventData.pointerId == m_ActivePointerId;
        }

        private void ApplyPointer(PointerEventData eventData)
        {
            ApplyScreenPosition(eventData.position, eventData.pressEventCamera);
        }

        private void ApplyScreenPosition(Vector2 screenPosition, Camera eventCamera)
        {
            if (m_Rect == null) m_Rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Rect, screenPosition, eventCamera, out Vector2 local))
                return;

            // Knob acompanha o dedo, limitado ao raio de curso (360°).
            SetKnobOffset(Vector2.ClampMagnitude(local, TravelRadius));

            // Sensibilidade proporcional: magnitude = distância/raio, com a
            // zona morta descontada e reescalonada para a saída ir de 0 a 1
            // de forma suave (sem salto ao sair da zona morta).
            Vector2 normalized = m_KnobOffset / TravelRadius;
            float magnitude = normalized.magnitude;
            Vector2 output = Vector2.zero;
            if (magnitude > DeadZone)
            {
                float scaled = Mathf.Clamp01((magnitude - DeadZone) / (1f - DeadZone));
                output = normalized / magnitude * scaled; // direção × intensidade ≤ 1
            }
            SetOutput(output);
        }

        private void Release()
        {
            m_HasActivePointer = false;
            m_ActiveTouchId = 0;
            m_ActiveDevice = null;
            m_PressCamera = null;
            SetOutput(Vector2.zero);   // zera na hora ao soltar
            SetPressedVisual(false);
            // O knob volta ao centro animado no Update (só o visual).
        }

        // ------------------------------------------------------------------
        // Saída / visual
        // ------------------------------------------------------------------
        private void SetOutput(Vector2 value)
        {
            // A ponte pode ter sido zerada por fora (OnNetworkDespawn do
            // CoreInputHandler): só deduplica se ela já tem este valor,
            // senão segurar o dedo parado nunca reescreveria o vetor.
            if (m_Output == value && HudInputBridge.Move == value) return;
            m_Output = value;
            HudInputBridge.Move = value;
            UpdateArrows();
        }

        private void SetKnobOffset(Vector2 offset)
        {
            m_KnobOffset = offset;
            if (m_Knob != null) m_Knob.anchoredPosition = offset;
        }

        private void SetPressedVisual(bool pressed)
        {
            if (m_BaseImage != null)
                m_BaseImage.color = pressed ? Color.white : BaseIdleTint;
            if (m_KnobImage != null)
                m_KnobImage.color = pressed ? Color.white : KnobIdleTint;
        }

        private void UpdateArrows()
        {
            if (m_Arrows == null || m_ArrowDirs == null) return;
            float magnitude = m_Output.magnitude;
            for (int i = 0; i < m_Arrows.Length && i < m_ArrowDirs.Length; i++)
            {
                if (m_Arrows[i] == null) continue;
                // Acende (discretamente) a(s) setinha(s) da direção atual;
                // na diagonal, as duas vizinhas acendem parcialmente.
                float intensity = 0f;
                if (magnitude > 0.001f)
                    intensity = Mathf.Clamp01(Vector2.Dot(m_ArrowDirs[i], m_Output / magnitude))
                                * magnitude;
                m_Arrows[i].color = Color.Lerp(ArrowIdleColor, ArrowActiveColor, intensity);
            }
        }

        private void Update()
        {
            if (m_HasActivePointer)
            {
                // HUD escondido no meio do gesto (morte/menu/sem jogador
                // local): o HudBootstrap desliga blocksRaycasts sem
                // OnDisable — solta em vez de continuar andando no escuro
                // ou ficar com o toque preso.
                if (m_CanvasGroup != null && !m_CanvasGroup.blocksRaycasts)
                {
                    Release();
                }
                else if (PollActivePointer())
                {
                    // Reafirma a saída se a ponte foi zerada por fora
                    // (despawn) com o dedo ainda pressionado.
                    if (HudInputBridge.Move != m_Output)
                        HudInputBridge.Move = m_Output;
                    return;
                }
                // PollActivePointer soltou o toque: cai para o retorno
                // animado do knob abaixo.
            }
            if (m_KnobOffset.sqrMagnitude < 0.25f)
            {
                if (m_KnobOffset != Vector2.zero) SetKnobOffset(Vector2.zero);
                return;
            }
            // Retorno automático ao centro (~0,15 s), em tempo não escalado
            // para funcionar mesmo com o jogo pausado em timeScale 0.
            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            SetKnobOffset(Vector2.Lerp(m_KnobOffset, Vector2.zero, t));
        }

        /// <summary>
        /// Watchdog do toque dono: lê o dispositivo real a cada frame.
        /// - Aplica a posição atual do dedo/botão (ajuste fino sem esperar
        ///   o limiar de drag do EventSystem; o OnDrag continua valendo e
        ///   aplicar a mesma posição é idempotente).
        /// - Se o dedo/botão já soltou e o PointerUp se perdeu (troca de
        ///   cena, EventSystem recriado, morte), solta aqui — nunca fica
        ///   toque preso nem joystick morto.
        /// Retorna false se soltou o toque. Sem dispositivo conhecido
        /// (evento não estendido), mantém o comportamento só por eventos.
        /// </summary>
        private bool PollActivePointer()
        {
            if (m_ActiveTouchId != 0)
            {
                var touchscreen = m_ActiveDevice as Touchscreen ?? Touchscreen.current;
                if (touchscreen == null) return true; // sem como conferir
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_ActiveTouchId) continue;
                    UnityEngine.InputSystem.TouchPhase phase = touch.phase.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled
                        || phase == UnityEngine.InputSystem.TouchPhase.None)
                    {
                        Release();
                        return false;
                    }
                    ApplyScreenPosition(touch.position.ReadValue(), m_PressCamera);
                    return true;
                }
                // O touchId sumiu da lista: o dedo já soltou e o slot foi
                // reciclado — o PointerUp se perdeu, solta aqui.
                Release();
                return false;
            }

            if (m_ActiveDevice is Mouse mouse)
            {
                if (!mouse.leftButton.isPressed) { Release(); return false; }
                ApplyScreenPosition(mouse.position.ReadValue(), m_PressCamera);
            }
            else if (m_ActiveDevice is Pen pen)
            {
                if (!pen.tip.isPressed) { Release(); return false; }
                ApplyScreenPosition(pen.position.ReadValue(), m_PressCamera);
            }
            return true;
        }

        // ------------------------------------------------------------------
        // Segurança: nunca deixar Move preso se o HUD sumir / app pausar
        // no meio do toque.
        // ------------------------------------------------------------------
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (m_HasActivePointer) Release();
            SetKnobOffset(Vector2.zero);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (m_HasActivePointer || m_Output != Vector2.zero)
            {
                m_HasActivePointer = false;
                m_Output = Vector2.zero;
                HudInputBridge.Move = Vector2.zero;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && m_HasActivePointer) Release();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && m_HasActivePointer) Release();
        }
    }
}
