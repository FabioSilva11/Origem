using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.CameraTouch
{
    /// <summary>
    /// Graphic sem desenho: não gera malha, então nada aparece na tela (sem fundo,
    /// sem escurecer, sem tampar a mira) e não há custo de preenchimento — mas o
    /// raycast do uGUI continua acertando o retângulo, que é o que permite
    /// arrastar a câmera na área livre. (Um Image com alfa 0 também funcionaria,
    /// mas desenharia um quad transparente de meia tela a cada frame.)
    /// </summary>
    internal sealed class InvisibleGraphic : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
        }
    }

    /// <summary>
    /// Arrastar para girar a câmera + multitoque (Frente 8).
    ///
    /// Multitoque de verdade: o EventSystem entrega eventos separados por
    /// pointerId (um por dedo; mouse = -1). Esta área reivindica somente o
    /// primeiro dedo que COMEÇAR sobre ela (área livre da metade direita) e
    /// ignora qualquer outro pointerId até esse dedo soltar. Toques que começam
    /// sobre joystick/botões/inventário são entregues a eles pelo raycast (esta
    /// área fica atrás de todos no Canvas — ver CameraTouchModule) e nunca
    /// chegam aqui; portanto joystick, correr, pular, agachar, atirar e itens
    /// funcionam ao mesmo tempo que o arrastar da câmera, e um segundo dedo na
    /// área livre não rouba nem duplica o delta.
    ///
    /// O delta de cada evento de drag (pixels de tela desde o evento anterior)
    /// é acumulado BRUTO (1x, sem multiplicador — não há sensibilidade
    /// ajustável no HUD; ver CameraTouchModule) via
    /// HudInputBridge.TryAddLookDelta (arbitragem, abaixo). Quem gira a
    /// câmera do template é a Frente 9.
    ///
    /// Posse do giro: o primeiro dedo que arrastar é dono até
    /// levantar; a posse é liberada em Release() sempre.
    ///
    /// ROBUSTEZ (Frente Robustez Look): se o PointerUp se perder
    /// (cancelamento pelo SO, gesto de sistema, palm rejection), o
    /// watchdog PollActivePointer lê o dedo real no Touchscreen a cada
    /// frame — espelho do VirtualJoystick — e solta como num PointerUp
    /// limpo; troca de cena (sceneLoaded/sceneUnloaded, padrão do
    /// ActionButton) também solta. Sem timeout por ausência de delta:
    /// dono segurando o dedo PARADO continua dono (regra da arbitragem);
    /// quem decide é a existência/fase do dedo no dispositivo, nunca o
    /// tempo parado. Ver PollActivePointer.
    ///
    /// SINAL (auditoria fase 2 — detalhe completo em CameraTouchModule):
    /// o delta vai CRU, sem inverter eixo nenhum. PointerEventData usa origem
    /// no canto inferior esquerdo (+x direita, +y cima), mesma convenção do
    /// &lt;Pointer&gt;/delta que alimenta o onLookInput do template; e o
    /// consumidor (CoreCameraController.SetLookInput) faz yaw += x*sens e
    /// pitch -= y*sens. Logo arrastar p/ direita gira p/ direita e arrastar
    /// p/ cima olha p/ cima, igual ao mouse. A conversão px -> unidade do
    /// template recomendada p/ a Frente 9 (fator 0,2 normalizado por
    /// 1672/Screen.width) está documentada em CameraTouchModule.
    /// </summary>
    internal sealed class CameraDragArea : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IPointerUpHandler
    {
        private bool m_HasActivePointer;
        private int m_ActivePointerId;
        // Identidade real do dedo/botão dono, p/ o watchdog PollActivePointer
        // (pointerId de toque é (deviceId<<24)+touchId — não serve para
        // consultar o Touchscreen; o touchId vem no evento estendido,
        // igual ao VirtualJoystick). touchId 0 nunca arma m_HasTouchId:
        // pelo contrato do InputSystem 0 não é touch ID válido e é o
        // valor dos slots vazios de touchscreen.touches (fase None) —
        // armar com 0 faria o PollActivePointer casar com um slot vazio
        // e matar um gesto válido na confirmação de 2 frames. Mesmo
        // sentinela do VirtualJoystick (m_ActiveTouchId != 0).
        private bool m_HasTouchId;
        private int m_ActiveTouchId;
        private InputDevice m_ActiveDevice; // Touchscreen/Mouse/Pen do dono
        // Frames seguidos em que o watchdog viu o dedo morto/ausente.
        // Solta só no 2º: no soltar NORMAL, o EventSystem entrega o
        // último drag + PointerUp ainda neste frame (ordem Update x
        // EventSystem não é garantida) — liberar no 1º frame em que a
        // fase já é Ended poderia descartar esse último pedaço de delta.
        // Com o PointerUp perdido, o custo é 1 frame a mais de posse.
        private int m_DeadPollCount;
        private Vector2 m_DownPosition;
        private bool m_FirstDragEvent;
        private CanvasGroup m_CanvasGroup;
        private readonly List<RaycastResult> m_RaycastResults = new List<RaycastResult>();

        private void Awake()
        {
            // Grupo do Canvas do HUD (HudBootstrap): quando não há jogador local,
            // ele desliga blocksRaycasts — usado para soltar um arrastar em curso
            // se o HUD sumir no meio do gesto (menu/morte/troca de cena).
            m_CanvasGroup = GetComponentInParent<CanvasGroup>();
        }

        private void OnEnable()
        {
            if (m_CanvasGroup == null)
                m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            // Troca de cena no meio do gesto: o EventSystem da cena
            // antiga é destruído com o estado dos ponteiros — o
            // PointerUp de um dedo ainda abaixado nunca chega, e o HUD
            // (DontDestroyOnLoad) pode continuar interativo na cena nova
            // (corrida gameplay->gameplay: nem o watchdog de CanvasGroup
            // nem o de EventSystem nulo disparam). Soltar nos dois
            // eventos (unload da antiga e load da nova) é idempotente —
            // padrão do ActionButton. Dedo que continua fisicamente
            // abaixado não gira até levantar e tocar de novo.
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Release();
        private void OnSceneUnloaded(Scene scene) => Release();

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            Release();
        }

        // Destruição com dedo abaixado (ex.: HUD reconstruído): o
        // OnDisable normalmente já soltou, mas não depender disso.
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            Release();
        }

        // Watchdogs da posse do giro (arbitragem): se o PointerUp nunca
        // chegar (HUD ocultado sem jogador local, EventSystem destruído
        // numa troca de cena, app em segundo plano, cancelamento pelo
        // SO/gesto de sistema/palm rejection), soltar o dedo aqui —
        // senão a posse vazada na ponte bloquearia o giro.
        // Espelho do PollActivePointer do VirtualJoystick.
        private void Update()
        {
            if (!m_HasActivePointer) return;
            if (m_CanvasGroup == null)
                m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            if ((m_CanvasGroup != null && !m_CanvasGroup.interactable) ||
                EventSystem.current == null)
            {
                Release();
                return;
            }
            PollActivePointer();
        }

        /// <summary>
        /// Watchdog do dedo dono: lê o dispositivo real a cada frame.
        /// Solta (Release, como num PointerUp limpo) se o touchId sumiu
        /// da lista do Touchscreen ou está Ended/Canceled/None, ou se o
        /// botão do mouse/ponta da caneta já não está pressionado — ou
        /// seja, o dedo levantou/foi cancelado e o PointerUp se perdeu.
        /// Dedo válido PARADO (Stationary, ou Moved sem delta de drag)
        /// nunca solta: não há timeout nem relógio aqui, só existência/
        /// fase — o dono pode segurar parado enquanto o outro dedo
        /// arrasta, como manda a arbitragem. Diferente do joystick,
        /// NÃO aplica a posição do dedo: o delta de look é por evento
        /// (OnDrag); sintetizar delta aqui mudaria a sensibilidade e
        /// poderia duplicar o delta do evento.
        /// Sem dispositivo conhecido (evento não estendido, ex.: teste
        /// sintético) ou sem Touchscreen p/ conferir, mantém o
        /// comportamento só por eventos — nunca soltar por não conseguir
        /// conferir. A confirmação em 2 frames seguidos (m_DeadPollCount)
        /// protege o último delta do soltar normal; ver o campo.
        /// </summary>
        private void PollActivePointer()
        {
            if (m_HasTouchId)
            {
                var touchscreen = m_ActiveDevice as Touchscreen ?? Touchscreen.current;
                if (touchscreen == null) return; // sem como conferir
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_ActiveTouchId) continue;
                    UnityEngine.InputSystem.TouchPhase phase = touch.phase.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                        phase == UnityEngine.InputSystem.TouchPhase.Canceled ||
                        phase == UnityEngine.InputSystem.TouchPhase.None)
                        NoteDeadPoll();
                    else
                        m_DeadPollCount = 0; // Began/Moved/Stationary: vivo, mesmo parado
                    return;
                }
                // O touchId sumiu da lista: o dedo já soltou/foi cancelado
                // e o slot foi reciclado — o PointerUp se perdeu.
                NoteDeadPoll();
                return;
            }

            if (m_ActiveDevice is Mouse mouse)
            {
                if (!mouse.leftButton.isPressed) NoteDeadPoll();
                else m_DeadPollCount = 0;
            }
            else if (m_ActiveDevice is Pen pen)
            {
                if (!pen.tip.isPressed) NoteDeadPoll();
                else m_DeadPollCount = 0;
            }
            // Sem dispositivo conhecido: só eventos (PointerUp/EndDrag e
            // os demais watchdogs continuam valendo).
        }

        private void NoteDeadPoll()
        {
            if (++m_DeadPollCount >= 2)
                Release();
        }

        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) Release(); }
        private void OnApplicationPause(bool paused) { if (paused) Release(); }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (m_HasActivePointer) return; // já há um dedo girando a câmera
            if (eventData.button != PointerEventData.InputButton.Left) return; // toque = Left

            // Defesa extra (além de estar atrás no Canvas): se o toque começou
            // sobre outro elemento (botão de ação, inventário, minimapa, painel),
            // ele é daquele elemento — não capturar. Só reivindica se esta área
            // for o primeiro acerto do raycast.
            var eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                m_RaycastResults.Clear();
                eventSystem.RaycastAll(eventData, m_RaycastResults);
                if (m_RaycastResults.Count > 0 && m_RaycastResults[0].gameObject != gameObject)
                    return;
            }

            m_HasActivePointer = true;
            m_ActivePointerId = eventData.pointerId;
            m_DownPosition = eventData.position;
            m_FirstDragEvent = true;
            // Identidade real do dedo/botão para o watchdog do Update.
            m_HasTouchId = false;
            m_ActiveTouchId = 0;
            m_ActiveDevice = null;
            m_DeadPollCount = 0;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_ActiveDevice = extended.device;
                // touchId 0 não arma o watchdog de toque (contrato do
                // InputSystem: 0 não é ID válido; slots vazios de
                // touchscreen.touches têm touchId 0 + fase None e o
                // PollActivePointer casaria com um deles). Sem armar,
                // um evento sintético/exótico com 0 cai no comportamento
                // só por eventos, em vez de matar o gesto em 2 frames.
                if (extended.pointerType == UIPointerType.Touch &&
                    extended.touchId != 0)
                {
                    m_HasTouchId = true;
                    m_ActiveTouchId = extended.touchId;
                }
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            // Nada a fazer: a reivindicação já aconteceu no OnPointerDown (antes
            // do limiar de drag do EventSystem), para um segundo dedo não roubar
            // a câmera enquanto o primeiro ainda não cruzou o limiar.
            if (!IsActivePointer(eventData)) return;
            m_FirstDragEvent = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsActivePointer(eventData)) return; // outro dedo: ignorar

            if (m_CanvasGroup != null && !m_CanvasGroup.blocksRaycasts)
            {
                Release(); // HUD escondido no meio do gesto: parar de girar
                return;
            }

            Vector2 delta;
            if (m_FirstDragEvent)
            {
                // Recupera o movimento feito antes do limiar de drag do
                // EventSystem (pixelDragThreshold), que o eventData.delta
                // sozinho perderia — o início do arrastar não "pula".
                delta = eventData.position - m_DownPosition;
                m_FirstDragEvent = false;
            }
            else
            {
                delta = eventData.delta; // pixels de tela desde o evento anterior
            }

            if (delta.sqrMagnitude <= 0f) return;
            // Px brutos (1x), velocidade padrão.
            HudInputBridge.TryAddLookDelta(
                HudInputBridge.LookSource.FreeArea, eventData.pointerId, delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (IsActivePointer(eventData)) Release();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Cobre o toque sem arrastar (tap na área livre) e o soltar fora da
            // área; OnEndDrag cobre o fim do arrastar. Ambos são idempotentes.
            if (IsActivePointer(eventData)) Release();
        }

        private bool IsActivePointer(PointerEventData eventData)
        {
            return m_HasActivePointer && eventData.pointerId == m_ActivePointerId;
        }

        private void Release()
        {
            // Libera a posse do giro (se for deste dedo) em todos os
            // caminhos de fim de gesto: up, end drag, disable, watchdog.
            // Sem dedo ativo não há o que liberar.
            if (m_HasActivePointer)
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FreeArea, m_ActivePointerId);
            m_HasActivePointer = false;
            m_FirstDragEvent = false;
            m_HasTouchId = false;
            m_ActiveTouchId = 0;
            m_ActiveDevice = null;
            m_DeadPollCount = 0;
        }
    }
}
