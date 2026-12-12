using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.Customize;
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
    /// ARBITRAGEM COM O BOTÃO DE TIRO-JOYSTICK (Frente Arbitragem Look):
    /// o botão de atirar também gira a câmera ao arrastar, e os dois
    /// dedos somavam os deltas (giro dobrado). Agora vale a arbitragem
    /// da ponte: o primeiro dedo que começar a arrastar — aqui ou no
    /// tiro — é dono do giro até levantar; enquanto o dedo do tiro
    /// gira, esta área não soma (e vice-versa). O delta suprimido é
    /// descartado e o flag de primeiro evento é limpo mesmo assim,
    /// então se o dono levantar com este dedo ainda abaixado, o próximo
    /// drag assume sem despejar movimento acumulado (sem salto). A
    /// posse é liberada em Release() (up/end/disable/watchdog), sempre
    /// — posse vazada bloquearia o giro pelo tiro para sempre.
    ///
    /// ROBUSTEZ (Frente Robustez Look): se o PointerUp se perder
    /// (cancelamento pelo SO, gesto de sistema, palm rejection), o
    /// watchdog PollActivePointer lê o dedo real no Touchscreen a cada
    /// frame — espelho do VirtualJoystick — e solta como num PointerUp
    /// limpo; dispositivo removido no meio do gesto também conta
    /// como morto, e um PointerDown novo com o dono comprovadamente
    /// morto toma a posse na hora (inclusive pointerId reciclado,
    /// sem salto da posição antiga). Identidade do dono é
    /// pointerId+botão esquerdo+dispositivo+touchId (touchId 0 é
    /// válido: quem diz "é toque" é o flag, e slot inativo de fase
    /// None nunca casa; fase Began depois de o poll já ter visto o
    /// dono estabelecido é dedo novo reusando o touchId após Up
    /// perdido — solta na hora em vez de adotar o dedo novo).
    /// PointerDown repetido com a MESMA identidade completa também
    /// é gesto novo (um dedo só recebe um Down): descarta o
    /// rastreio velho e recaptura limpo, sem salto. touchId 0
    /// chega MouseOrPen com device Touchscreen (o módulo só marca
    /// Touch com touchId != 0): "é toque" é pointerType OU device,
    /// na captura e nos eventos seguintes, senão o watchdog nunca
    /// armava p/ esse dedo. O poll lê só o Touchscreen exato do
    /// dono (resolvido pelo pointerId se o evento veio sem
    /// device), nunca Touchscreen.current, e Began longe do press
    /// é reuso mesmo antes de o dono ser visto estabelecido.
    /// Botão
    /// direito/meio (mesmo pointerId -1 do mouse) nunca captura,
    /// arrasta nem solta o dono esquerdo. Handler desativado
    /// (morte/menu/painel) não captura nem arrasta mesmo se o
    /// EventSystem entregar o evento a Behaviour desativado.
    /// Troca de cena
    /// (sceneLoaded/sceneUnloaded, padrão do ActionButton) também
    /// solta. Sem timeout por ausência de delta:
    /// dono segurando o dedo PARADO continua dono (regra da arbitragem);
    /// quem decide é a existência/fase do dedo no dispositivo, nunca o
    /// tempo parado. Ver PollActivePointer.
    ///
    /// GUARDA DE MENU/PAUSE (revisão B1, espelho do VirtualJoystick) —
    /// diferente de morte/sem jogador, abrir o menu NÃO desliga
    /// blocksRaycasts do HUD (ele continua tocável atrás do menu) e o
    /// template só suprime o input mesclado enquanto o menu está
    /// aberto: sem guarda aqui, arrastar atrás do menu somava delta de
    /// look e a posse (deste dedo + arbitragem na ponte) sobrevivia ao
    /// fechamento — a câmera voltava girando com o dedo ainda segurado
    /// e, pior, a posse vazada bloqueava o giro pelo botão de tiro.
    /// Mesma semântica do VirtualJoystick/AimButton/ActionButton
    /// (GameManager.IsGameplayInputAllowed falso = menu/pause/sessão):
    /// PointerDown atrás do menu é ignorado sem capturar o dedo, e
    /// OnBeginDrag/OnDrag/Update/poll com menu aberto soltam e
    /// ESQUECEM o toque dono (Release libera a posse do giro na
    /// ponte) — dedo segurado através do fechamento não retoma nada,
    /// exige levantar e tocar de novo. Não há latch de saída p/
    /// limpar sem dedo ativo (delta é instantâneo, posse só existe
    /// com dono), então o Update só age com toque ativo, diferente do
    /// joystick (que também zera Move). Mochila/personalização (jogo
    /// em Playing, input permitido) cortam pelo handler desativado
    /// (isActiveAndEnabled em Down/BeginDrag/Drag) + IsHudOperable E,
    /// defesa em profundidade neste arquivo, pela leitura direta do
    /// painel aberto em IsGestureBlocked (HudCustomizeScreen.IsOpen /
    /// BackpackController.IsOpen, mesmo predicado do AimButton e do
    /// CameraTouchAreaGuard): abrir o painel com o segundo dedo no
    /// meio do arrastar despacha o clique antes do LateUpdate do
    /// guarda desligar este handler, e um OnDrag do dedo dono na
    /// mesma dispatch giraria atrás do painel e manteria a posse do
    /// giro (bloqueando o tiro-joystick ao fechar). Com a leitura
    /// direta, Down atrás do painel não captura e BeginDrag/Drag/
    /// Update/poll soltam e esquecem o dono na hora; segurar através
    /// do fechamento não retoma. Background
    /// (OnApplicationPause/Focus) solta o gesto.
    ///
    /// GUARDA DE MORTE (defesa em profundidade, neste arquivo): o
    /// CameraTouchAreaGuard também desliga este handler ao morrer
    /// (OnDisable solta), mas a ordem Update x EventSystem não é
    /// garantida — um OnDrag/PointerDown despachado no frame da
    /// morte, antes do guarda rodar, giraria morto ou capturaria o
    /// dedo p/ retomar no respawn. Por isso o próprio handler
    /// consulta IsLocalPlayerDeadOrAbsent (mesmo predicado do
    /// guarda/ActionButtonsStateGuard: sem jogador, State inativo
    /// ou vida &lt;= 0 com max &gt; 0; 0/0 do spawn não é morte) em
    /// Down/BeginDrag/Drag/Update/poll, junto da guarda de menu
    /// (IsGestureBlocked): morto, não captura dedo novo e solta o
    /// dono na hora, liberando a posse do giro p/ o botão de tiro
    /// no respawn. Dedo segurado através da morte exige levantar e
    /// tocar de novo vivo.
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
    ///
    /// SENSIBILIDADE CANÔNICA hip/ADS (Frente 5/24): o template é
    /// inconsistente — o prefab FreeLook nasce com 0,5°/unid., mas o
    /// ShooterAddon sobrescreve p/ 1,0 ao sair da mira (hip dobrava
    /// depois do primeiro ciclo de mira) e p/ 0,5 mirando (o modo Aim
    /// sozinho seria 0,2). Como esta área existe sempre no HUD, ela
    /// impõe o valor canônico no CoreCameraController do jogador
    /// local todo frame (Update + LateUpdate, ver
    /// EnforceCanonicalLookSensitivity): hip = 1,0 desde o spawn e
    /// após qualquer ciclo, ADS = 0,5 (metade, precisão — razão
    /// intencional do ShooterAddon preservada). Impor na câmera, e
    /// não escalar o delta aqui, é o que unifica TODAS as fontes:
    /// área livre, arrastar do botão de tiro (ActionButton, delta
    /// bruto igual ao daqui) e mouse passam pelo mesmo
    /// SetLookInput — escalar só esta fonte faria o tiro girar em
    /// outra velocidade. O delta continua bruto e linear (1x, sem
    /// curva/aceleração); a única conversão segue sendo a do
    /// CoreInputHandler (0,2 × 1672/Screen.width): hip rende
    /// 0,20°/px de referência e ADS 0,10°/px, em qualquer resolução
    /// e em qualquer momento da partida. Limites de pitch não são
    /// tocados (SetLookSensitivity só muda a sensibilidade).
    ///
    /// CORRIDA DE 1 FRAME NA BORDA DO ADS (auditoria): impor só em
    /// Update/LateUpdate pelo modo ATIVO não bastava — a ordem entre
    /// EventSystem (toggle de mira + drag), HudAimIntegrator (troca
    /// o modo), esta área e CoreInputHandler (consome o delta
    /// acumulado e gira) não é garantida, então o delta do frame em
    /// que o jogador entrava/saía da mira podia ser consumido com a
    /// sensibilidade do estado anterior. Correção em duas partes,
    /// sem escalar delta nenhum (segue bruto/linear e igual nas duas
    /// fontes): (1) OnHudAimingChanged impõe a sensibilidade do
    /// estado NOVO de forma síncrona, na mesma dispatch do toggle,
    /// antes de qualquer drag/consumo posterior daquele frame — e
    /// como a imposição é na câmera, vale também p/ o delta do
    /// botão de tiro-joystick; (2) a borda fica "pendente" por até
    /// 1 frame seguinte (ver s_HasPendingAimSensitivity), p/ o
    /// Update/LateUpdate não reverterem p/ o modo ainda antigo
    /// enquanto o integrador não trocou a câmera, e o OnDrag relê o
    /// estado efetivo no próprio evento do delta. Delta consumido
    /// ANTES do toggle no mesmo frame era pré-toggle e usa a
    /// sensibilidade antiga corretamente; delta produzido depois do
    /// toggle já encontra a nova imposta. (3) o delta pré-toggle
    /// ainda ACUMULADO na ponte (produzido antes, consumido depois
    /// do toggle) é reescalado pela razão antiga/nova no instante
    /// em que a sensibilidade imposta muda (ver
    /// EnforceCanonicalLookSensitivity) — sem isso ele giraria com
    /// a sensibilidade do estado novo, o dobro/metade do devido.
    /// Vale p/ as duas fontes (o acumulado é um só), mas SÓ nas
    /// fronteiras que nós mesmos impomos de forma síncrona (borda
    /// do HUD e expiração da pendência): nelas todo o acumulado
    /// nasceu sob a sensibilidade anterior. Troca de modo externa
    /// (dispositivo/retry do integrador) detectada tarde na
    /// imposição NÃO reescala — o ShooterAddon já trocou a
    /// sensibilidade da câmera de forma síncrona na troca, então o
    /// acumulado mistura delta pré-troca com delta do botão de
    /// tiro produzido DEPOIS dela (esse dedo não passa pelo
    /// OnDrag daqui); reescalar o todo giraria a parte pós-troca
    /// o dobro/metade. Na detecção tardia só se impõe o valor
    /// canônico (que o addon já pôs) e atualiza a referência.
    ///
    /// INSTÂNCIA DUPLICADA (auditoria): o módulo neutraliza cópias
    /// em outros objetos, mas duas vivas ainda coexistem por janela
    /// real (clone filho direto da raiz é poupado até o próximo
    /// Build; duplicata no MESMO objeto nem é varrida, pois a
    /// varredura pula o objeto canônico). Sem trava aqui, as duas
    /// assinavam a borda de mira e CADA uma reescalava o acumulado
    /// (×4 ao entrar no ADS, ×0,25 ao sair — salto), e duplicata no
    /// mesmo objeto recebia os mesmos Down/Drag e somava o delta
    /// de novo na ponte (mesma fonte+pointerId, arbitragem aceita:
    /// giro dobrado, inclusive atirando). Correção neste arquivo:
    /// um único dono estático impõe sensibilidade/reescala
    /// (s_SensitivityOwner, posse tomada sob demanda e liberada no
    /// disable/destroy; a referência da última imposição também é
    /// estática e validada por câmera/Generation/frame, p/ quem
    /// assume na borda de mira reescalar o acumulado pré-toggle
    /// em vez de girá-lo o dobro/metade) e, no mesmo objeto, só o
    /// primeiro handler
    /// ligado captura gesto (IsDuplicateOnObject, relido a cada
    /// PointerDown p/ a duplicata assumir se o primeiro desligar;
    /// gesto já capturado pela duplicata quando era a única ligada
    /// sobrevive ao religamento do primeiro — dono até levantar,
    /// ponte arbitrando — e só cede se um Down novo reusar o
    /// pointerId dela). E a posse na ponte é por fonte+pointerId,
    /// sem instância: instância velha (clone/duplicata) com o
    /// pointerId reciclado por um dedo novo capturado por OUTRA
    /// instância soltava a posse do dedo vivo no watchdog/Up dela,
    /// e o tiro-joystick reivindicava no meio do arrastar (giro
    /// dobrado atirando). Por isso cada captura registra a
    /// instância reclamante mais recente do pointerId
    /// (s_GestureClaimants) e só ela libera a ponte; liberação de
    /// instância superada limpa só o rastreio dela.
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
        // igual ao VirtualJoystick). touchId 0 PODE ser dedo de verdade:
        // quem diz "é toque" é m_IsTouchPointer, não o id; o poll casa o
        // touchId (0 incluso) ignorando slots inativos (fase None), então
        // slot vazio nunca mata nem adota gesto. Mesmo padrão do
        // VirtualJoystick.
        private bool m_IsTouchPointer;
        private int m_ActiveTouchId;
        // Poll (ou OnDrag do dono) já viu o toque estabelecido
        // (Moved/Stationary): Began depois disso no mesmo touchId é
        // dedo novo reusando o id após PointerUp perdido.
        private bool m_PollSawEstablishedTouch;
        // Identidade do GESTO dono no Touchscreen: startTime+
        // startPosition do TouchControl, que o InputSystem fixa no
        // Began e preserva verbatim até o fim (Touchscreen.
        // OnStateEvent). touchId sozinho é reciclado: se o Up se
        // perder e um dedo novo reusar o id, o poll pode perder o
        // frame Began dele (ordem Update×InputSystem) e ver só
        // Moved/Stationary — sem isto, adotava o dedo novo como
        // dono e os drags dele (mesmo pointerId/device/touchId)
        // giravam com a identidade velha, inclusive nascido sobre
        // o botão de tiro. Com a identidade, slot com startTime/
        // startPosition diferentes é dedo estrangeiro: solta na
        // hora (recycled) e o OnDrag confere a presença do slot
        // dono antes de somar. Só arma com startTime finito > 0
        // (sintético sem identidade segue só por eventos/fase).
        private bool m_HasTouchStartIdentity;
        private double m_ActiveTouchStartTime;
        private Vector2 m_ActiveTouchStartPosition;
        // No Down, o slot do dono já estava Ended/Canceled (tap
        // mais rápido que a dispatch) e nenhum slot vivo casava o
        // touchId: a identidade nunca pôde ser capturada, mas o
        // dono comprovadamente acabou. Sem isto, o poll adotava
        // o próximo dedo vivo reusando o touchId (startPosition
        // longe/perto tanto faz) como dono e prendia a posse do
        // giro enquanto ele estivesse abaixado — inclusive dedo
        // nascido no botão de tiro, cujo giro ficava bloqueado.
        // Com a flag, slot vivo com esse touchId é estrangeiro
        // por construção (recycled no poll; drag dele não soma).
        private bool m_TouchEndedBeforeIdentityCapture;
        private InputDevice m_ActiveDevice; // Touchscreen/Mouse/Pen do dono
        // O device veio no evento estendido do Down (identidade
        // estrita em IsActivePointer) ou foi resolvido pelo
        // pointerId porque o evento veio sem device (aí evento
        // posterior sem device continua valendo pelo
        // pointerId+touchId — o delta só existe em evento, e
        // rejeitá-lo mataria o giro desse dedo; device presente e
        // diferente continua rejeitado nos dois casos).
        private bool m_ActiveDeviceFromEvent;
        // Began longe do press não é o dono (espelho do
        // VirtualJoystick): dono em Began está onde nasceu; Began
        // longe é dedo novo reusando o touchId após Up perdido no
        // mesmo frame, antes de qualquer poll/drag estabelecer o
        // dono — adotá-lo prenderia a área (e a posse) a um dedo
        // que nasceu em outro controle.
        private const float k_BeganReuseMaxDistancePx = 24f;
        // Frames seguidos em que o watchdog viu o dedo morto/ausente.
        // Solta só no 2º: no soltar NORMAL, o EventSystem entrega o
        // último drag + PointerUp ainda neste frame (ordem Update x
        // EventSystem não é garantida) — liberar no 1º frame em que a
        // fase já é Ended poderia descartar esse último pedaço de delta.
        // Com o PointerUp perdido, o custo é 1 frame a mais de posse.
        private int m_DeadPollCount;
        private Vector2 m_DownPosition;
        // Relógio (realtimeSinceStartup) do PointerDown dono: o
        // startTime do TouchControl é tempo externo já convertido
        // p/ essa mesma base, então o dono nasceu ANTES do Down
        // (startTime <= isto) e um dedo estrangeiro reusando o
        // touchId após Up perdido nasceu DEPOIS. É o discriminador
        // do slot sem identidade capturada e startPosition longe
        // do press (ver IsActivePointerAlive): sem ele, dono
        // tardio legítimo (Down despachado com o dedo já longe do
        // nascimento, drag antes do primeiro poll) era tratado
        // como reciclado e o gesto morria no meio do arrastar.
        private double m_DownRealtime;
        private bool m_FirstDragEvent;
        // OnDrag do dono já aconteceu neste gesto: BeginDrag
        // repetido/tardio não pode rearmar o primeiro evento,
        // senão o delta desde o Down seria despejado de novo
        // (giro dobrado/salto). BeginDrag legítimo vem sempre
        // antes do primeiro Drag.
        private bool m_DragStarted;
        // Cache do controlador da mochila p/ a guarda direta de
        // painel aberto (IsBackpackOpen): sem fachada estática como
        // a da personalização. Busca sob a raiz deste handler (mesmo
        // root do HUD que o CameraTouchAreaGuard usa — busca global
        // poderia casar com a mochila de um HUD antigo ainda vivo e
        // ler o aberto/fechado errado), com fallback global só se a
        // raiz não tiver mochila (canvas separado) e throttle de
        // 0,5 s enquanto não existir/revalidar.
        private BackpackController m_Backpack;
        private float m_NextBackpackSearchAt;
        private readonly List<RaycastResult> m_RaycastResults = new List<RaycastResult>();

        // Sensibilidade canônica (ver cabeçalho): valores do estado
        // estável do ShooterAddon (freeLookSensitivity/aimSensitivity
        // do prefab), impostos desde o spawn p/ o hip não dobrar após
        // o primeiro ciclo de mira. Fonte única destes números na
        // nossa camada — mudar o feel é mudar só aqui.
        private const float k_HipLookSensitivity = 1.0f;
        private const float k_AdsLookSensitivity = 0.5f;
        private const string k_AimCameraModeName = "Aim";
        // Borda de mira do HUD ainda não refletida no modo de câmera
        // (corrida de 1 frame, ver cabeçalho): entre o toggle
        // (HudAimState.AimingChanged, síncrono no evento de UI) e o
        // HudAimIntegrator trocar o modo no Update dele — que pode
        // ser neste frame ou no seguinte, conforme a ordem dos
        // Updates — a sensibilidade efetiva é a do estado NOVO, não
        // a do modo ainda antigo. A pendência vale no frame da borda
        // e no seguinte (janela em que a primeira tentativa do
        // integrador necessariamente acontece) e morre quando o modo
        // alcança o estado pedido. Se expirar sem o modo alcançar
        // (template recusou: recarga/sem arma/obstruído — o
        // integrador reverte o HudAimState no obstruído e re-tenta
        // nos demais), o modo volta a mandar: câmera que não entrou
        // no ADS não fica com sensibilidade de ADS, e quando o retry
        // finalmente troca o modo, o ShooterAddon impõe a
        // sensibilidade certa de forma síncrona na troca.
        // ESTÁTICA, como a referência de reescala abaixo: se o dono
        // desligar na janela da borda e outra instância viva assumir
        // antes de o modo trocar, ela herda a borda mesmo que estivesse
        // desligada no toggle (sem assinatura, não ouviu a borda) —
        // pendência por instância fazia a nova dona impor a
        // sensibilidade do modo ainda antigo, reverter a do estado
        // novo e, quando o modo finalmente trocava, impor a nova sem
        // reescalar: o acumulado atirando girava o dobro/metade.
        // Só o dono consome/expira (Enforce retorna p/ não-dono);
        // troca de cena e borda superada (OnEnable/Generation) limpam
        // p/ todas, e pendência velha de dono morto expira no uso
        // (janela de 1 frame + validade da referência de reescala).
        private static bool s_HasPendingAimSensitivity;
        private static bool s_PendingAiming;
        private static int s_PendingAimFrame;
        // Cache da câmera do jogador local (re-resolve quando o
        // objeto do jogador OU a Generation do spawn troca — respawn
        // reusando o mesmo GameObject não é detectável só pela
        // referência — ou quando o controlador some/troca no
        // CorePlayerManager; espelho do cache do HudAimIntegrator +
        // Generation do HudLocalPlayer).
        private GameObject m_CachedPlayer;
        private int m_CachedPlayerGeneration = int.MinValue;
        private CorePlayerManager m_CachedManager;
        private CoreCameraController m_CachedCamera;
        // Última sensibilidade imposta pelo DONO (0 = nenhuma), com
        // a câmera, a Generation do spawn e o frame da imposição.
        // É a referência p/ reescalar o delta ainda acumulado na
        // ponte quando o valor muda: esse delta foi produzido sob a
        // sensibilidade antiga e seria consumido sob a nova
        // (corrida de frame, parte 3 do cabeçalho). ESTÁTICA, não
        // por instância: se o dono desligar e outra instância viva
        // assumir exatamente na borda de mira (antes do próximo
        // Update dela), a referência por instância dela era 0 e o
        // acumulado pré-toggle não era reescalado — girava o
        // dobro/metade atirando. A validade é conferida no uso
        // (mesma câmera + mesma Generation + imposição há no
        // máximo 1 frame: o dono impõe todo Update/LateUpdate,
        // então referência mais velha que isso é de dono
        // desligado/sem jogador, e delta que existir depois
        // nasceu sob o estado novo — não reescalar). Troca de
        // cena/sem jogador zera; acumulado de outra vida é zerado
        // pelos resets da ponte, não reescalado.
        private static float s_LastImposedSensitivity;
        private static CoreCameraController s_LastImposedCamera;
        private static int s_LastImposedGeneration = int.MinValue;
        private static int s_LastImposedFrame = int.MinValue;
        // Dono único da imposição de sensibilidade + reescala do
        // acumulado (ver cabeçalho, instância duplicada): sem ele,
        // duas instâncias vivas reescalavam o mesmo acumulado na
        // borda do ADS. Tomado sob demanda em
        // EnforceCanonicalLookSensitivity quando livre/morto/
        // desligado, liberado no OnDisable/OnDestroy do dono.
        // Instância não-dona continua podendo capturar gesto (clone
        // atrás da canônica nem recebe o toque; a canônica captura
        // e o dono impõe) — só não impõe nem reescala.
        private static CameraDragArea s_SensitivityOwner;
        // Buffer p/ IsDuplicateOnObject sem alocação por gesto.
        private static readonly List<CameraDragArea> s_SiblingBuffer =
            new List<CameraDragArea>();
        // Reclamante mais recente de cada pointerId entre TODAS as
        // instâncias (ver cabeçalho, instância duplicada): a posse
        // na ponte é fonte+pointerId, então só a instância que
        // capturou por último aquele pointerId pode liberá-la.
        // Entrada sai no Release do próprio reclamante; entrada de
        // instância superada é sobrescrita na próxima captura do
        // mesmo pointerId (nunca acumula além dos pointerIds já
        // vistos, conjunto pequeno e limitado pelos dispositivos).
        private static readonly Dictionary<int, CameraDragArea>
            s_GestureClaimants = new Dictionary<int, CameraDragArea>();

        private void OnEnable()
        {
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
            // Borda de mira síncrona (corrida de 1 frame, ver
            // cabeçalho). -= antes do += p/ nunca assinar duas vezes.
            HudAimState.AimingChanged -= OnHudAimingChanged;
            HudAimState.AimingChanged += OnHudAimingChanged;
            // Religado (fechou menu/painel, renasceu): bordas de mira
            // ocorridas com o handler desligado não foram ouvidas.
            // Pendência que já não casa com o HudAimState atual foi
            // superada (reset de morte/menu/painel) e morre aqui;
            // pendência que ainda casa é a borda vigente. Impor já,
            // sem esperar o próximo Update/LateUpdate: um drag do
            // botão de tiro despachado antes deles não pode girar
            // com a sensibilidade de antes do desligamento.
            if (s_HasPendingAimSensitivity &&
                s_PendingAiming != HudAimState.Aiming)
                s_HasPendingAimSensitivity = false;
            // Religado pode ser outro HUD/raiz (reconstrução com o
            // handler desligado): revalidar o cache da mochila já no
            // próximo gesto, sem esperar o throttle.
            m_NextBackpackSearchAt = 0f;
            EnforceCanonicalLookSensitivity();
        }

        // Troca de cena: além de soltar o gesto, a borda de mira e a
        // referência de reescala da cena anterior não valem na nova
        // (reset de mira/ponte da troca pode ter passado sem este
        // handler ouvir); o modo de câmera volta a mandar sozinho.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Release();
            s_HasPendingAimSensitivity = false;
            ClearLastImposedSensitivity();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            Release();
            s_HasPendingAimSensitivity = false;
            ClearLastImposedSensitivity();
        }

        private static void ClearLastImposedSensitivity()
        {
            s_LastImposedSensitivity = 0f;
            s_LastImposedCamera = null;
            s_LastImposedGeneration = int.MinValue;
            s_LastImposedFrame = int.MinValue;
        }

        /// <summary>
        /// Toggle de mira do HUD (entrar ou sair do ADS, inclusive
        /// resets de morte/mochila/troca de arma, que passam pelo
        /// mesmo SetAiming): registra a borda como pendente e impõe
        /// JÁ a sensibilidade do estado novo, ainda dentro da
        /// dispatch do evento — antes de qualquer OnDrag do botão de
        /// tiro/área livre e de qualquer consumo do delta acumulado
        /// que venham depois neste frame, qualquer que seja a ordem
        /// dos Updates. Sem jogador/câmera ainda, a imposição é
        /// no-op e a pendência expira sozinha (ver o campo).
        /// </summary>
        private void OnHudAimingChanged(bool aiming)
        {
            // Um dono só também na escrita da borda: duplicata viva
            // não-dona que registrasse a pendência depois de a dona
            // já a ter consumido nesta mesma dispatch (modo já
            // trocado pelo integrador) ressuscitava a borda — e uma
            // saída externa do ADS ainda neste frame fazia a dona
            // reimpor a sensibilidade do estado velho e reescalar o
            // acumulado pela razão errada. A dona está assinada
            // (assinatura vive no OnEnable, posse só com handler
            // ligado) e registra/impõe nesta mesma dispatch, antes
            // de qualquer drag posterior; sem dona ativa, quem
            // recebe a borda registra e assume no Enforce abaixo.
            if (s_SensitivityOwner != null &&
                s_SensitivityOwner != this &&
                s_SensitivityOwner.isActiveAndEnabled)
                return;
            s_HasPendingAimSensitivity = true;
            s_PendingAiming = aiming;
            s_PendingAimFrame = Time.frameCount;
            // Fronteira síncrona nossa: reescalar o acumulado
            // pré-toggle é exato (ver cabeçalho, parte 3).
            EnforceCanonicalLookSensitivity(fromAimEdge: true);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            HudAimState.AimingChanged -= OnHudAimingChanged;
            Release();
            // A referência estática de reescala NÃO é zerada aqui:
            // outra instância viva pode assumir já na borda de
            // mira deste mesmo frame e precisa dela p/ reescalar
            // o acumulado pré-toggle. Se ninguém assumir, ela
            // expira sozinha no uso (frame/câmera/Generation —
            // ver o campo): desligado (morte/menu/painel) a câmera
            // pode trocar de modo sem este handler ouvir a borda,
            // e delta que existir ao religar nasceu sob o estado
            // novo (os resets zeram o acumulado velho) — a
            // expiração impede reescalá-lo pela razão velha.
            // A pendência de borda é mantida e validada no OnEnable.
            // Outra instância viva assume a imposição já no
            // próximo Enforce dela (Update/LateUpdate/borda).
            if (s_SensitivityOwner == this)
                s_SensitivityOwner = null;
        }

        // Destruição com dedo abaixado (ex.: HUD reconstruído): o
        // OnDisable normalmente já soltou, mas não depender disso.
        // Idem a assinatura estática: sem desassinar, o evento
        // seguraria esta instância destruída p/ sempre.
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            HudAimState.AimingChanged -= OnHudAimingChanged;
            Release();
            if (s_SensitivityOwner == this)
                s_SensitivityOwner = null;
        }

        // Watchdogs da posse do giro (arbitragem): se o PointerUp nunca
        // chegar (HUD ocultado sem jogador local, EventSystem destruído
        // numa troca de cena, app em segundo plano, cancelamento pelo
        // SO/gesto de sistema/palm rejection), soltar o dedo aqui —
        // senão a posse vazada na ponte bloquearia o giro pelo botão de
        // tiro para sempre. Espelho dos watchdogs do ActionButton e do
        // PollActivePointer do VirtualJoystick.
        private void Update()
        {
            // Antes do retorno sem dedo: a sensibilidade canônica vale
            // também p/ quem só arrasta pelo botão de tiro (ou mouse),
            // sem nunca tocar nesta área — e já no spawn, antes do
            // primeiro ciclo de mira.
            EnforceCanonicalLookSensitivity();
            if (!m_HasActivePointer) return;
            // Menu/pause/painel abriu ou o jogador morreu (mesmo com
            // o dedo parado, sem OnDrag para disparar a guarda):
            // solta e esquece o toque dono na hora — Release libera
            // a posse do giro na ponte, p/ não girar atrás do
            // menu/painel/morto,
            // não retomar com o dedo segurado ao fechar/renascer nem
            // bloquear o giro pelo botão de tiro.
            if (IsGestureBlocked())
            {
                Release();
                return;
            }
            // Operável lido de TODOS os CanvasGroups ancestrais
            // (IsHudOperable, mesmo padrão do joystick): grupo de
            // opacidade do elemento pode ser o mais próximo e
            // espelhar a raiz com atraso. HUD ocultado no meio do
            // gesto com o dedo PARADO também solta — inclusive
            // ocultado desligando o Canvas dono, que não fecha
            // grupo nenhum mas continua recebendo OnDrag do uGUI
            // (ver IsHudOperable) — sem isto a posse sobrevivia ao
            // retorno do HUD e o dedo segurado retomava o giro sem
            // toque novo.
            if (!IsHudOperable() || EventSystem.current == null)
            {
                Release();
                return;
            }
            PollActivePointer();
        }

        // Segunda imposição no mesmo frame: troca de modo de câmera
        // (entrar/sair da mira, spawn) pode acontecer DEPOIS do nosso
        // Update na ordem de execução (HudAimIntegrator/ShooterAddon/
        // OnNetworkSpawn) e sobrescrever a sensibilidade com o valor
        // inconsistente do template. Reimpor no LateUpdate garante o
        // valor canônico já p/ o consumo de look do frame seguinte,
        // qualquer que seja a ordem dos Updates. Custo: uma leitura
        // de modo ativo + uma atribuição de float por frame.
        private void LateUpdate()
        {
            EnforceCanonicalLookSensitivity();
        }

        /// <summary>
        /// Impõe hip = 1,0 / ADS = 0,5 no CoreCameraController do
        /// jogador local, conforme o modo de câmera ATIVO (fonte de
        /// verdade do template: cobre mira pelo botão do HUD, pelo
        /// dispositivo e o ResetAimState de morte/respawn, sem
        /// depender do HudAimState, que pode divergir se o template
        /// recusar o toggle, ex.: recarregando) — EXCETO na janela
        /// curta após uma borda do HudAimState ainda não refletida
        /// no modo (s_HasPendingAimSensitivity), em que manda o
        /// estado novo pedido: é o que elimina a corrida de 1 frame
        /// sem transformar o HudAimState na fonte permanente (borda
        /// recusada expira e o modo volta a mandar; mira por
        /// dispositivo, que não gera borda no HudAimState, segue
        /// pelo modo, e o ShooterAddon já impõe a sensibilidade
        /// certa de forma síncrona nessa troca). Chamado em OnEnable,
        /// Update, LateUpdate, na borda de mira e no OnDrag — sempre o
        /// estado efetivo do frame/evento corrente, nunca um valor
        /// cacheado do frame anterior. Sem jogador local ou sem
        /// controlador ainda montado, não faz nada e tenta de novo
        /// no próximo frame (nulo nunca é cacheado como definitivo).
        /// Só o jogador local: remotos não têm look local e nunca
        /// são tocados.
        /// </summary>
        private void EnforceCanonicalLookSensitivity(
            bool fromAimEdge = false)
        {
            // Dono único (ver cabeçalho): outra instância viva e
            // ligada já impõe/reescala — impor aqui também
            // reescalaria o acumulado uma segunda vez na borda.
            // Dono livre/destruído/desligado: assume na hora, p/
            // a imposição nunca ficar sem dono com handler vivo.
            if (s_SensitivityOwner != this)
            {
                if (s_SensitivityOwner != null &&
                    s_SensitivityOwner.isActiveAndEnabled)
                    return;
                s_SensitivityOwner = this;
            }
            // Reescala do acumulado só em fronteira imposta por
            // nós (borda do HUD ou pendência vigente/expirando):
            // detecção tardia de troca externa não reescala (ver
            // cabeçalho, parte 3). Capturado antes de a pendência
            // ser consumida/expirada abaixo.
            bool rescalePending =
                fromAimEdge || s_HasPendingAimSensitivity;
            // Snapshot atômico (objeto + Generation de um único
            // Resolve): ler Generation e Object em sequência resolve
            // duas vezes e pode parear o objeto de um spawn com o
            // token de outro se a troca (morte/respawn/reconexão)
            // cair entre as leituras — o cache guardaria o par
            // cruzado, imporia a sensibilidade no jogador novo com
            // a referência de reescala da vida anterior e só se
            // corrigiria no frame seguinte.
            HudLocalPlayer.TryGetSnapshot(out GameObject player,
                out int generation);
            if (player == null)
            {
                m_CachedPlayer = null;
                m_CachedPlayerGeneration = generation;
                m_CachedManager = null;
                m_CachedCamera = null;
                ClearLastImposedSensitivity();
                return;
            }
            if (player != m_CachedPlayer ||
                generation != m_CachedPlayerGeneration ||
                m_CachedCamera == null)
            {
                if (generation != m_CachedPlayerGeneration &&
                    s_HasPendingAimSensitivity &&
                    s_PendingAiming != HudAimState.Aiming)
                {
                    // Borda de mira do spawn anterior, já superada
                    // pelo reset: não impõe sensibilidade de outra
                    // vida no jogador novo.
                    s_HasPendingAimSensitivity = false;
                }
                m_CachedPlayer = player;
                m_CachedPlayerGeneration = generation;
                // A referência estática de reescala NÃO é zerada
                // neste cache-miss: instância que acabou de assumir
                // a posse (cache vazio) herda a do dono anterior, e
                // câmera nova/Generation nova são barradas na
                // validade conferida no uso (abaixo) — acumulado de
                // outra vida/câmera não é reescalado.
                m_CachedManager = player.GetComponent<CorePlayerManager>();
                m_CachedCamera = m_CachedManager != null &&
                                 m_CachedManager.CoreCamera != null
                    ? m_CachedManager.CoreCamera
                    : player.GetComponent<CoreCameraController>();
                if (m_CachedCamera == null) return; // tenta no próximo frame
            }
            else
            {
                // Mesmo jogador/spawn, controlador trocado no manager
                // (componente substituído sem o antigo ser destruído):
                // impor no antigo deixaria a câmera viva com o valor
                // do template. Leitura de campo, sem busca.
                // Manager cacheado de outro objeto (componente
                // movido/substituído sem destruição) não manda na
                // câmera deste jogador: re-resolve no jogador.
                if (m_CachedManager == null ||
                    m_CachedManager.gameObject != player)
                    m_CachedManager =
                        player.GetComponent<CorePlayerManager>();
                // Mesmo fallback do cache-miss acima: manager sem
                // CoreCamera ainda (spawn) usa o controlador no
                // próprio jogador. Sem nenhum dos dois, NÃO impor
                // na câmera cacheada: ela pode já ser de outro
                // objeto/vida (componente movido sem destruição) e
                // impor nela deixava a câmera viva com o valor do
                // template e lia o modo (hip/ADS) do objeto errado.
                // Limpa e tenta de novo no próximo frame — a
                // referência de reescala da câmera antiga é barrada
                // pela validade (câmera) quando a nova aparecer.
                var currentCamera = m_CachedManager != null &&
                                    m_CachedManager.CoreCamera != null
                    ? m_CachedManager.CoreCamera
                    : player.GetComponent<CoreCameraController>();
                if (currentCamera == null)
                {
                    m_CachedCamera = null;
                    return;
                }
                if (currentCamera != m_CachedCamera)
                    m_CachedCamera = currentCamera;
            }
            var mode = m_CachedCamera.ActiveCameraMode;
            bool modeAiming = mode != null && mode.ModeName == k_AimCameraModeName;
            bool aiming = modeAiming;
            if (s_HasPendingAimSensitivity)
            {
                if (modeAiming == s_PendingAiming)
                {
                    // O integrador já trocou o modo: borda consumida,
                    // o modo volta a ser a única fonte.
                    s_HasPendingAimSensitivity = false;
                }
                else if (Time.frameCount - s_PendingAimFrame >= 0 &&
                         Time.frameCount - s_PendingAimFrame <= 1)
                {
                    // Borda deste frame ou do anterior e o modo ainda
                    // é o antigo: manda o estado novo, p/ o delta
                    // produzido/consumido agora não girar com a
                    // sensibilidade do estado anterior.
                    aiming = s_PendingAiming;
                }
                else
                {
                    // Janela vencida sem o modo alcançar o pedido:
                    // o template recusou/adiou o toggle (retry do
                    // integrador) — não segurar sensibilidade de um
                    // estado em que a câmera não está.
                    s_HasPendingAimSensitivity = false;
                }
            }
            float sensitivity =
                aiming ? k_AdsLookSensitivity : k_HipLookSensitivity;
            // Validade da referência herdada/estática (ver o
            // campo): mesma câmera, mesma Generation e imposição
            // neste frame ou no anterior. Fora disso é referência
            // de dono desligado/outra vida/outra câmera — impor o
            // valor canônico sem reescalar acumulado nenhum.
            bool lastImposedValid =
                s_LastImposedSensitivity > 0f &&
                s_LastImposedCamera == m_CachedCamera &&
                s_LastImposedGeneration == generation &&
                Time.frameCount - s_LastImposedFrame >= 0 &&
                Time.frameCount - s_LastImposedFrame <= 1;
            if (rescalePending && lastImposedValid &&
                s_LastImposedSensitivity != sensitivity)
            {
                // Fronteira nossa (borda do HUD/expiração): o delta
                // ainda acumulado na ponte foi produzido sob a
                // sensibilidade antiga (pré-toggle) e o consumidor
                // o multiplicaria pela nova: reescalar pela razão
                // antiga/nova preserva exatamente o giro devido
                // (razão 2 ou 0,5, exata em float). Delta produzido
                // depois desta imposição já nasce sob a nova e não
                // passa por aqui. Consume+Add é síncrono na main
                // thread e não toca a posse do giro (quem reivindica
                // é TryAddLookDelta; isto só corrige o acumulado já
                // arbitrado, das duas fontes). Sem mudança de valor
                // (o caso de todo frame) nada é consumido. Troca
                // externa detectada tarde (rescalePending falso)
                // não entra: o acumulado já mistura delta pós-troca
                // do botão de tiro, produzido sob a sensibilidade
                // nova que o ShooterAddon impôs na troca.
                Vector2 pending = HudInputBridge.ConsumeLookDelta();
                // Componente não-finita do acumulado (delta
                // corrompido de qualquer fonte, inclusive o dedo
                // do tiro atirando) não pode envenenar a
                // reescala: sqrMagnitude de NaN é NaN e o teste
                // > 0 descartava também o eixo finito; Infinity
                // passava no teste e era reintroduzido na ponte.
                // Zera só o eixo corrompido, preserva o finito
                // reescalado; clamp pré-escala evita overflow
                // p/ Infinity na razão 2 (entrada no ADS).
                float ratio =
                    s_LastImposedSensitivity / sensitivity;
                Vector2 scaled = new Vector2(
                    RescalePendingComponent(pending.x, ratio),
                    RescalePendingComponent(pending.y, ratio));
                if (scaled.sqrMagnitude > 0f)
                    HudInputBridge.AddLookDelta(scaled);
            }
            m_CachedCamera.SetLookSensitivity(sensitivity);
            s_LastImposedSensitivity = sensitivity;
            s_LastImposedCamera = m_CachedCamera;
            s_LastImposedGeneration = generation;
            s_LastImposedFrame = Time.frameCount;
        }

        // Eixo do acumulado reescalado na borda de mira: não-finito
        // vira 0 (só esse eixo morre); finito é grampeado antes da
        // multiplicação p/ a razão 2 não estourar p/ Infinity.
        private static float RescalePendingComponent(
            float value, float ratio)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0f;
            float cap = float.MaxValue / Mathf.Max(1f, ratio);
            return Mathf.Clamp(value, -cap, cap) * ratio;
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
            // Guarda do poll (defesa em profundidade: o Update já
            // soltou antes de chamar aqui com menu aberto, espelho do
            // VirtualJoystick): nunca manter a posse do giro atrás do
            // menu.
            if (IsGestureBlocked()) { Release(); return; }
            bool? alive = IsActivePointerAlive(out bool recycled);
            if (recycled)
                // touchId reusado por dedo novo (Began após toque
                // estabelecido): o dono comprovadamente acabou e o
                // dedo atual nunca fez PointerDown nesta área —
                // soltar já, sem confirmação de 2 frames, p/ os
                // drags dele não girarem com a identidade velha.
                Release();
            else if (alive == false)
                NoteDeadPoll();
            else if (alive == true)
                m_DeadPollCount = 0; // vivo, mesmo parado
            else
                // null = sem como conferir: mantém o comportamento
                // só por eventos (PointerUp/EndDrag e os demais
                // watchdogs), mas zera a confirmação — ela exige 2
                // frames mortos SEGUIDOS (ver m_DeadPollCount);
                // morto, inconferível, morto não são seguidos e
                // soltar aí descartaria o último delta do soltar
                // normal que a confirmação protege.
                m_DeadPollCount = 0;
        }

        /// <summary>
        /// O dedo/botão dono ainda existe no dispositivo real?
        /// true = vivo (inclusive parado); false = comprovadamente
        /// morto (levantou/cancelou/slot reciclado/dispositivo
        /// removido — o PointerUp se perdeu); null = sem como
        /// conferir (evento não estendido/sem dispositivo conhecido),
        /// caso em que ninguém solta por chute. recycled = o
        /// touchId já é de um dedo NOVO (Began depois de o dono ter
        /// sido visto estabelecido): morto também, mas o poll solta
        /// na hora em vez de confirmar em 2 frames. Usado pelo
        /// watchdog do Update e pela tomada de posse no
        /// OnPointerDown (imediata: dedo novo já tocou). Ver o dono
        /// em Moved/Stationary marca m_PollSawEstablishedTouch.
        /// </summary>
        private bool? IsActivePointerAlive(out bool recycled)
        {
            recycled = false;
            if (m_IsTouchPointer)
            {
                var touchscreen = m_ActiveDevice as Touchscreen;
                // Dispositivo removido no meio do toque: o dedo não
                // existe mais — morto, em vez de ler estado velho ou
                // esperar um PointerUp que nunca vem (espelho do
                // VirtualJoystick).
                if (touchscreen != null && !touchscreen.added)
                    return false;
                if (touchscreen == null)
                {
                    // Só o Touchscreen EXATO do dono (resolvido pelo
                    // pointerId, tentado de novo a cada poll):
                    // Touchscreen.current adotaria dedo estranho com
                    // o mesmo touchId de outro device. Não resolvendo,
                    // sem como conferir — só eventos.
                    touchscreen = ResolveTouchscreen(
                        m_ActivePointerId, m_ActiveTouchId);
                    if (touchscreen == null) return null;
                    m_ActiveDevice = touchscreen;
                    m_ActiveDeviceFromEvent = false;
                }
                var touches = touchscreen.touches;
                bool sawForeignAlive = false;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_ActiveTouchId) continue;
                    UnityEngine.InputSystem.TouchPhase phase = touch.phase.ReadValue();
                    // Slot inativo tem touchId 0 + fase None: não é o
                    // dedo dono (cujo id pode ser 0 de verdade) —
                    // segue procurando; se só houver slot inativo,
                    // cai no "sumiu da lista" abaixo e conta morto.
                    if (phase == UnityEngine.InputSystem.TouchPhase.None)
                        continue;
                    bool ended =
                        phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                        phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                    // Dono já encerrado no Down sem identidade
                    // capturada (ver o campo): slot vivo com este
                    // touchId é dedo novo reusando o id, nunca o
                    // dono — recycled, solta já em vez de adotá-lo.
                    if (m_TouchEndedBeforeIdentityCapture && !ended)
                    {
                        recycled = true;
                        return false;
                    }
                    // Identidade do gesto (ver o campo): slot com
                    // startTime/startPosition diferentes do dono é
                    // dedo NOVO reusando o touchId — mesmo que o
                    // poll tenha perdido o frame Began dele e a
                    // fase já seja Moved/Stationary. Não decide
                    // ainda: o slot do dono pode estar adiante na
                    // lista (ids duplicados entre slots).
                    if (m_HasTouchStartIdentity &&
                        (touch.startTime.ReadValue() !=
                             m_ActiveTouchStartTime ||
                         touch.startPosition.ReadValue() !=
                             m_ActiveTouchStartPosition))
                    {
                        if (!ended) sawForeignAlive = true;
                        continue;
                    }
                    if (!m_HasTouchStartIdentity && !ended &&
                        IsForeignTouchStart(touch))
                    {
                        // Sem identidade capturada e slot nascido
                        // DEPOIS do Down: dedo novo reusando o id
                        // (o dono nasceu antes do próprio Down;
                        // estrangeiro só nasce após o dono acabar).
                        // Não exige dono estabelecido nem start
                        // longe do press: reciclado nascido perto
                        // (ex.: borda do botão de tiro) antes do
                        // primeiro poll era adotado aqui/no Began
                        // abaixo e os drags dele giravam com a
                        // identidade velha. Start anterior ao Down
                        // é o dono tardio legítimo (dedo rápido,
                        // Down despachado já longe do nascimento)
                        // — cai na adoção de identidade abaixo em
                        // vez de morrer como reciclado no meio do
                        // arrastar. Ver IsForeignTouchStart.
                        sawForeignAlive = true;
                        continue;
                    }
                    if (ended)
                    {
                        // Segue varrendo nos dois casos (com e sem
                        // identidade): slot encerrado de gesto
                        // anterior com o mesmo touchId pode vir
                        // antes do slot vivo do dono na lista, e
                        // retornar morto aqui matava o dono legítimo
                        // em 2 polls. Se houver dedo estrangeiro
                        // vivo com o mesmo id, os drags dele casam
                        // pointerId/device/touchId e girariam
                        // durante a confirmação — aí é recycled e
                        // solta já. Sem dono vivo nem estrangeiro,
                        // o fim do loop devolve morto comum e o
                        // 2-frame protege o último delta normal.
                        continue;
                    }
                    if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                    {
                        // Began no mesmo frame do Down é o próprio
                        // dono (ordem Update×EventSystem); Began
                        // DEPOIS de o poll já ter visto o dono
                        // estabelecido é dedo novo reusando o
                        // touchId após Up perdido. Idem Began longe
                        // do press mesmo sem dono estabelecido: o
                        // dono em Began está onde nasceu, então
                        // longe é reuso no mesmo frame (Up perdido
                        // antes do primeiro poll). !(<=) também
                        // pega distância NaN: sem prova de ser o
                        // dono, não adota. Com identidade casando,
                        // Began é o dono mesmo estabelecido (a fase
                        // pode ficar Began por mais de um poll).
                        if (!m_HasTouchStartIdentity &&
                            (m_PollSawEstablishedTouch ||
                             !IsNearDown(touch.position.ReadValue())))
                        {
                            recycled = true;
                            return false;
                        }
                        AdoptTouchStartIdentity(touch);
                        return true;
                    }
                    m_PollSawEstablishedTouch = true; // Moved/Stationary
                    AdoptTouchStartIdentity(touch);
                    return true;
                }
                // Dono encerrado/sumido: com dedo estrangeiro vivo
                // reusando o id, solta já (recycled); sem ele, morto
                // comum com confirmação em 2 frames (último delta).
                recycled = sawForeignAlive;
                return false;
            }

            // Device conhecido removido no meio do gesto é morto
            // p/ qualquer tipo, não só Touchscreen/Mouse/Pen:
            // sem isto, device de outro tipo (Pointer genérico,
            // sintético) caía no "sem como conferir" p/ sempre e
            // um PointerUp perdido prendia a posse do giro,
            // bloqueando o tiro-joystick até menu/morte/cena.
            if (m_ActiveDevice == null)
                return null; // sem dispositivo conhecido: só eventos
            if (!m_ActiveDevice.added) return false;
            if (m_ActiveDevice is Mouse mouse)
                return mouse.leftButton.isPressed;
            if (m_ActiveDevice is Pen pen)
                return pen.tip.isPressed;
            // Pointer genérico (nem mouse, nem caneta, nem toque):
            // o press da base é o botão primário dele.
            if (m_ActiveDevice is Pointer pointer &&
                pointer.press != null)
                return pointer.press.isPressed;
            return null; // tipo sem como conferir: só eventos
        }

        /// <summary>Touchscreen exato de um toque pelo pointerId:
        /// (deviceId&lt;&lt;24)+touchId, exceto touchId 0, em que o
        /// pointerId é o próprio deviceId (MakePointerIdForTouch do
        /// pacote InputSystem). Null se o device não existe (ainda)
        /// ou não é Touchscreen — aí o poll tenta de novo no
        /// próximo frame, sem adotar Touchscreen.current nem dedo
        /// estranho. Espelho do VirtualJoystick.</summary>
        private static Touchscreen ResolveTouchscreen(
            int pointerId, int touchId)
        {
            // & 0xFF: deviceId 128..255 deixa o pointerId negativo e
            // o >> aritmético sinal-estenderia p/ id inexistente.
            int deviceId = touchId != 0
                ? (pointerId >> 24) & 0xFF : pointerId;
            return UnityEngine.InputSystem.InputSystem
                .GetDeviceById(deviceId) as Touchscreen;
        }

        // Perto do press (mesma tolerância do Began reciclado);
        // !(<=) também rejeita NaN: sem prova, não é o dono.
        private bool IsNearDown(Vector2 position)
        {
            return (position - m_DownPosition).sqrMagnitude <=
                   k_BeganReuseMaxDistancePx *
                   k_BeganReuseMaxDistancePx;
        }

        // startTime real do InputSystem (timeline do evento Began);
        // 0/NaN/Infinity é sintético sem identidade p/ conferir.
        private static bool IsUsableTouchStart(
            UnityEngine.InputSystem.Controls.TouchControl touch)
        {
            double startTime = touch.startTime.ReadValue();
            return startTime > 0.0 &&
                   !double.IsNaN(startTime) &&
                   !double.IsInfinity(startTime);
        }

        // Slot comprovadamente estrangeiro p/ este gesto: nasceu
        // depois do PointerDown dono (o dono nasceu antes do
        // próprio Down — ver m_DownRealtime). Margem de 20 ms p/
        // a conversão de relógio externo do startTime. Sem
        // startTime utilizável (sintético) não prova nada.
        private bool IsForeignTouchStart(
            UnityEngine.InputSystem.Controls.TouchControl touch)
        {
            return IsUsableTouchStart(touch) &&
                   touch.startTime.ReadValue() >
                       m_DownRealtime + 0.02;
        }

        // Na captura do Down e na primeira vista viva o slot
        // casando o touchId é o dono por construção (um Down
        // tardio pode estar longe do startPosition, sem que isso
        // seja dedo estrangeiro — esse caso é o do poll acima).
        private void AdoptTouchStartIdentity(
            UnityEngine.InputSystem.Controls.TouchControl touch)
        {
            if (m_HasTouchStartIdentity ||
                !IsUsableTouchStart(touch))
                return;
            Vector2 startPosition =
                touch.startPosition.ReadValue();
            // startPosition NaN não é identidade utilizável:
            // NaN != NaN, então o próprio slot dono nunca casaria
            // consigo mesmo — o poll o lia como dedo estrangeiro
            // reusando o touchId (recycled, Release imediato) e o
            // IsActiveTouchIdentityPresent barrava o primeiro
            // OnDrag, matando um gesto legítimo no nascimento.
            // Sem identidade, valem as regras sem ela (fase +
            // IsForeignTouchStart pelo startTime), como no
            // startTime sintético. Infinity casa por igualdade
            // exata e segue adotável.
            if (float.IsNaN(startPosition.x) ||
                float.IsNaN(startPosition.y))
                return;
            m_HasTouchStartIdentity = true;
            m_ActiveTouchStartTime = touch.startTime.ReadValue();
            m_ActiveTouchStartPosition = startPosition;
        }

        // Captura no PointerDown: o slot do dedo já existe no
        // device quando o EventSystem despacha. Se não existir
        // ainda, o poll adota na primeira vista viva perto do
        // press (AdoptTouchStartIdentity). Com mais de um slot
        // vivo casando o touchId (dono + estrangeiro reciclado
        // coexistindo), o dono é o cuja posição atual está mais
        // perto do Down — pegar o primeiro da lista podia
        // capturar a identidade do estrangeiro, e aí o poll
        // tratava o dono como reciclado e os drags do
        // estrangeiro como legítimos. Slot único: idem antes,
        // sem exigir proximidade (Down tardio). Só slot
        // encerrado casando: dono já acabou antes da captura
        // (m_TouchEndedBeforeIdentityCapture).
        private void CaptureTouchStartIdentity()
        {
            if (!m_IsTouchPointer ||
                !(m_ActiveDevice is Touchscreen touchscreen))
                return;
            var touches = touchscreen.touches;
            UnityEngine.InputSystem.Controls.TouchControl best = null;
            float bestDistance = float.PositiveInfinity;
            bool sawEnded = false;
            bool sawForeignAlive = false;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId.ReadValue() != m_ActiveTouchId)
                    continue;
                UnityEngine.InputSystem.TouchPhase phase =
                    touch.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None)
                    continue;
                if (phase ==
                        UnityEngine.InputSystem.TouchPhase.Ended ||
                    phase ==
                        UnityEngine.InputSystem.TouchPhase.Canceled)
                {
                    sawEnded = true;
                    continue;
                }
                // Vivo mas nascido depois do Down: é o dedo
                // reciclado, nunca o dono — não capturar a
                // identidade dele nem por ser o único vivo
                // (tap rápido + reuso antes da dispatch do Down
                // adotava o estrangeiro e prendia a posse).
                if (IsForeignTouchStart(touch))
                {
                    sawForeignAlive = true;
                    continue;
                }
                float distance =
                    (touch.position.ReadValue() - m_DownPosition)
                    .sqrMagnitude;
                // Distância NaN (posição corrompida) vale como
                // infinita: sem isto, !(NaN >= best) é verdadeiro
                // e um slot estrangeiro com posição NaN DEPOIS do
                // dono na lista roubava a captura — a identidade
                // dele era adotada, o poll lia o dono legítimo
                // como reciclado (Release imediato) e os drags do
                // estrangeiro giravam com a identidade velha.
                // Com NaN -> +Infinity, candidato finito sempre
                // vence NaN/Infinity, NaN nunca vence finito, e
                // empate mantém o primeiro da lista.
                if (float.IsNaN(distance))
                    distance = float.PositiveInfinity;
                if (best == null || distance < bestDistance)
                {
                    best = touch;
                    bestDistance = distance;
                }
            }
            if (best != null)
                AdoptTouchStartIdentity(best);
            else if (sawEnded || sawForeignAlive)
                // Sem candidato dono e com encerrado/estrangeiro
                // vivo: o dono acabou antes da captura e slot
                // vivo com este touchId é estrangeiro.
                m_TouchEndedBeforeIdentityCapture = true;
        }

        // O slot do gesto dono ainda existe no device? Conferido
        // no BeginDrag/Drag: dedo estrangeiro reusando o touchId
        // pode despachar drag ANTES do próximo poll do Update
        // (ordem EventSystem×Update), e pointerId/device/touchId
        // casam — sem isto esse delta girava com a identidade
        // velha. Slot dono em Ended/Canceled conta como presente
        // (último drag do soltar normal, antes do PointerUp) —
        // EXCETO se já existe slot estrangeiro VIVO reusando o
        // touchId: aí o drag despachado pode ser dele (o device
        // já avançou além do fim do dono) e somá-lo giraria com
        // a identidade velha; perder no máximo o último delta
        // do dono nesse overlap é o lado seguro (um dono por
        // dedo). Idem dono encerrado já no Down sem identidade
        // capturada: slot vivo com o touchId é estrangeiro.
        // Sem identidade, slot nascido depois do Down é
        // estrangeiro comprovado e bloqueia igual; sem slot
        // nenhum/device conferível, não bloqueia (só eventos,
        // como no poll). Dono VIVO + estrangeiro vivo reusando
        // o touchId (slots duplicados coexistindo): os ids do
        // evento casam com os dois e o segundo dedo — cujo
        // Down foi ignorado, mas cujo alvo de drag continua
        // sendo esta área — somava o delta dele junto do dono
        // (giro dobrado, inclusive atirando, pois a ponte vê a
        // mesma fonte+pointerId). Aí quem desempata é a
        // posição do evento: só aceita se estiver mais perto
        // do slot dono que do estrangeiro vivo mais próximo
        // (empate/NaN dos dois lados aceita — o guarda de
        // delta não-finito do OnDrag decide o resto, e o
        // BeginDrag não pode matar o gesto por posição
        // corrompida). Perder um evento do dono em flick
        // rápido passando perto do outro dedo é o lado seguro.
        // foreignEvent distingue esse caso (dono vivo, evento
        // do estrangeiro: ignorar SEM Release, senão o drag
        // do segundo dedo matava o gesto do dono e liberava
        // a posse p/ o tiro no meio do arrastar) de dono
        // sumido/encerrado com estrangeiro (Release).
        private bool IsActiveTouchIdentityPresent(
            Vector2 eventPosition, out bool foreignEvent)
        {
            foreignEvent = false;
            if (!m_IsTouchPointer ||
                !(m_ActiveDevice is Touchscreen touchscreen))
                return true;
            if (!touchscreen.added) return false;
            var touches = touchscreen.touches;
            bool ownerAlive = false;
            bool ownerEnded = false;
            bool ownerCandidateAlive = false;
            bool foreignAlive = false;
            bool foreignEnded = false;
            float ownerDistance = float.PositiveInfinity;
            float foreignDistance = float.PositiveInfinity;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId.ReadValue() != m_ActiveTouchId)
                    continue;
                UnityEngine.InputSystem.TouchPhase phase =
                    touch.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None)
                    continue;
                bool ended =
                    phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                    phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                bool isOwner = m_HasTouchStartIdentity &&
                    touch.startTime.ReadValue() ==
                        m_ActiveTouchStartTime &&
                    touch.startPosition.ReadValue() ==
                        m_ActiveTouchStartPosition;
                // Distância do evento ao slot p/ o desempate
                // dono×estrangeiro vivos; NaN vale infinito
                // (mesmo cuidado da captura de identidade).
                float distance =
                    (touch.position.ReadValue() - eventPosition)
                    .sqrMagnitude;
                if (float.IsNaN(distance))
                    distance = float.PositiveInfinity;
                if (isOwner)
                {
                    if (ended) ownerEnded = true;
                    else
                    {
                        ownerAlive = true;
                        if (distance < ownerDistance)
                            ownerDistance = distance;
                    }
                }
                else if (!m_HasTouchStartIdentity &&
                         !m_TouchEndedBeforeIdentityCapture &&
                         !IsForeignTouchStart(touch))
                {
                    // Sem identidade, slot não-estrangeiro é
                    // candidato a dono (vivo ou encerrado).
                    if (!ended)
                    {
                        ownerCandidateAlive = true;
                        if (distance < ownerDistance)
                            ownerDistance = distance;
                    }
                    else ownerEnded = true;
                }
                else if (!ended)
                {
                    foreignAlive = true;
                    if (distance < foreignDistance)
                        foreignDistance = distance;
                }
                else if (IsForeignTouchStart(touch))
                    // Estrangeiro já encerrado também prova que
                    // o device avançou além do fim do dono: o
                    // drag despachado pode ser o último dele.
                    foreignEnded = true;
            }
            if (ownerAlive || ownerCandidateAlive)
            {
                // Sem estrangeiro vivo, presente; com ele, só
                // o evento mais perto do dono é do dono.
                if (!foreignAlive ||
                    ownerDistance <= foreignDistance)
                    return true;
                foreignEvent = true;
                return false;
            }
            if (!m_HasTouchStartIdentity &&
                !m_TouchEndedBeforeIdentityCapture &&
                !ownerEnded && !foreignAlive && !foreignEnded)
                // Nenhum slot casando: sem como conferir, só
                // eventos (como no poll).
                return true;
            return ownerEnded && !foreignAlive && !foreignEnded;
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
            // Só o botão esquerdo/toque captura (pointerId do mouse é
            // -1 p/ todo botão): Down direito/meio não derruba o dono
            // esquerdo ainda abaixado.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            // Desativado (morte/menu/painel pelo guarda): o
            // EventSystem pode entregar PointerDown mesmo a
            // Behaviour desativado — sem esta guarda o toque atrás
            // do painel capturava o dedo e girava sem watchdog
            // (Update não roda desativado). Não capturar: segurar
            // através do fechamento não retoma.
            if (!isActiveAndEnabled) { Release(); return; }
            // Duplicata no mesmo objeto (ver cabeçalho): o
            // EventSystem entrega Down/Drag a TODOS os handlers do
            // objeto, e as duas somariam o mesmo delta na ponte
            // (mesma fonte+pointerId). Só o primeiro ligado
            // captura o dedo NOVO; esta fica inerte neste Down.
            // Relido a cada Down: se o primeiro desligar, o
            // próximo toque já é desta. Gesto que esta já capturou
            // quando era a única ligada NÃO é derrubado pelo Down
            // de outro dedo (dono até levantar; a ponte arbitra
            // entre os dois pointerIds) — solta só se o Down novo
            // reusar o pointerId do dono dela (id reciclado após
            // Up perdido, ou colisão entre dispositivos): aí o
            // primeiro captura esse dedo e manter o rastreio
            // velho somaria o mesmo delta duas vezes na ponte.
            if (IsDuplicateOnObject())
            {
                if (m_HasActivePointer &&
                    eventData.pointerId == m_ActivePointerId)
                    Release();
                return;
            }
            // Menu/pause/morte: não captura o dedo novo e ainda
            // encerra gesto anterior segurado (sem esperar o Update
            // nem o guarda externo desligar o handler). Como o dedo
            // nunca vira dono, segurar através do fechamento do
            // menu/respawn também não retoma (OnDrag/poll ignoram
            // quem não é dono) — exige levantar e tocar de novo em
            // jogo e vivo.
            // HUD inoperável (grupo ancestral fechado ou Canvas dono
            // desligado) idem: não captura no escuro e encerra gesto
            // anterior segurado já neste Down, sem esperar o Update.
            if (IsGestureBlocked() || !IsHudOperable())
            {
                Release();
                return;
            }
            if (m_HasActivePointer)
            {
                // Mesmo pointerId+dispositivo+touchId do dono num
                // Down NOVO: um dedo de verdade só recebe um Down,
                // então o gesto anterior acabou sem PointerUp e o id
                // foi reciclado (mouse é sempre -1) — descarta o
                // rastreio velho e recaptura limpo abaixo, sem
                // despejar delta desde a posição antiga (salto).
                // Dono comprovadamente morto (PointerUp perdido,
                // inclusive touchId reusado) também não bloqueia o
                // dedo novo nem por 1 frame. Dono vivo de OUTRA
                // identidade (ou sem como conferir) segue intocável:
                // segundo dedo não rouba a câmera.
                if (IsActivePointer(eventData) ||
                    IsActivePointerAlive(out _) == false)
                    Release();
                else
                    return; // já há um dedo girando a câmera
            }
            // Defesa extra (além de estar atrás no Canvas): se o toque começou
            // sobre outro elemento (botão de ação, inventário, minimapa, painel),
            // ele é daquele elemento — não capturar. Só reivindica se esta área
            // for o primeiro acerto do raycast.
            var eventSystem = EventSystem.current;
            // Sem EventSystem não há como provar que o toque
            // começou nesta área (dispatch legítima sempre tem um;
            // o watchdog do Update solta o dono nesse estado):
            // não capturar no escuro nem manter gesto anterior.
            if (eventSystem == null) { Release(); return; }
            m_RaycastResults.Clear();
            eventSystem.RaycastAll(eventData, m_RaycastResults);
            // Primeiro acerto tem de ser esta área: outro
            // elemento por cima (tiro/joystick/botão/painel) é
            // dono do toque, e raycast VAZIO também não captura
            // (área desligada/inoperável entre a dispatch e este
            // handler, ou posição fora dela — capturar no escuro
            // roubaria o dedo de quem estiver por cima).
            if (m_RaycastResults.Count == 0 ||
                m_RaycastResults[0].gameObject != gameObject)
                return;

            m_HasActivePointer = true;
            m_ActivePointerId = eventData.pointerId;
            m_DownPosition = eventData.position;
            m_DownRealtime = Time.realtimeSinceStartupAsDouble;
            m_FirstDragEvent = true;
            m_DragStarted = false;
            // Identidade real do dedo/botão para o watchdog do Update.
            m_IsTouchPointer = false;
            m_ActiveTouchId = 0;
            m_PollSawEstablishedTouch = false;
            m_HasTouchStartIdentity = false;
            m_ActiveTouchStartTime = 0.0;
            m_ActiveTouchStartPosition = Vector2.zero;
            m_TouchEndedBeforeIdentityCapture = false;
            m_ActiveDevice = null;
            m_ActiveDeviceFromEvent = false;
            m_DeadPollCount = 0;
            // Reclamante mais recente deste pointerId (ver o
            // campo): instância velha ainda rastreando o mesmo id
            // reciclado não libera mais a posse deste dedo.
            s_GestureClaimants[m_ActivePointerId] = this;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_ActiveDevice = extended.device;
                m_ActiveDeviceFromEvent = extended.device != null;
                // touchId pode ser 0: quem diz "é toque" é o flag,
                // não o id (senão o watchdog nunca armava p/ ele e
                // um PointerUp perdido prendia a posse p/ sempre).
                // E o módulo de UI só marca UIPointerType.Touch
                // quando touchId != 0: touchId 0 chega como
                // MouseOrPen com device Touchscreen (espelho do
                // VirtualJoystick) — sem o device na condição, esse
                // dedo nunca era toque aqui, o poll caía em "sem
                // como conferir" p/ sempre e um Up perdido prendia
                // a posse do giro, bloqueando o tiro-joystick.
                if (extended.pointerType == UIPointerType.Touch ||
                    m_ActiveDevice is Touchscreen)
                {
                    m_IsTouchPointer = true;
                    m_ActiveTouchId = extended.touchId;
                    if (!(m_ActiveDevice is Touchscreen))
                    {
                        // Device nulo/não-Touchscreen: resolve o
                        // exato pelo pointerId p/ o poll armar; sem
                        // resolução, device nenhum (o poll tenta de
                        // novo) em vez de um device errado.
                        m_ActiveDevice = ResolveTouchscreen(
                            m_ActivePointerId, m_ActiveTouchId);
                        m_ActiveDeviceFromEvent = false;
                    }
                }
            }
            CaptureTouchStartIdentity();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            // Nada a fazer: a reivindicação já aconteceu no OnPointerDown (antes
            // do limiar de drag do EventSystem), para um segundo dedo não roubar
            // a câmera enquanto o primeiro ainda não cruzou o limiar.
            if (!IsActivePointer(eventData)) return;
            // Menu/morte/painel entre o Down e o limiar de drag:
            // solta e esquece o dedo em vez de rearmar o primeiro
            // evento — senão, fechar o menu com o dedo ainda
            // abaixado despejaria no OnDrag todo o movimento desde
            // o Down (salto de câmera).
            if (!isActiveAndEnabled || IsGestureBlocked() ||
                !IsHudOperable() || EventSystem.current == null)
            {
                Release();
                return;
            }
            // Evento do estrangeiro reusando o touchId com o
            // dono vivo: ignora sem soltar nem rearmar.
            if (!IsActiveTouchIdentityPresent(
                    eventData.position, out bool foreignEvent))
            {
                if (!foreignEvent) Release();
                return;
            }
            // Só antes do primeiro Drag: BeginDrag repetido/
            // tardio não rearma o delta desde o Down (replay).
            if (!m_DragStarted) m_FirstDragEvent = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsActivePointer(eventData)) return; // outro dedo: ignorar
            // Menu abriu, o jogador morreu ou o handler foi
            // desligado (painel) no meio do gesto: solta e esquece
            // o dedo (e a posse do giro) em vez de somar delta
            // atrás do menu/morto/painel. Fechar o menu/renascer
            // com o dedo ainda abaixado não retoma (já não há dono;
            // os próximos OnDrag deste pointerId caem no
            // IsActivePointer acima). HUD escondido idem.
            if (!isActiveAndEnabled || IsGestureBlocked() ||
                !IsHudOperable() || EventSystem.current == null)
            {
                Release();
                return;
            }
            // Evento do estrangeiro reusando o touchId com o
            // dono vivo: ignora o delta sem soltar o dono
            // (nem marcar drag iniciado/estabelecido).
            if (!IsActiveTouchIdentityPresent(
                    eventData.position, out bool foreignEvent))
            {
                if (!foreignEvent) Release();
                return;
            }
            m_DragStarted = true;
            // Drag do dono prova toque estabelecido mesmo antes do
            // primeiro poll (fecha a janela de reuso de touchId).
            if (m_IsTouchPointer) m_PollSawEstablishedTouch = true;

            // Sensibilidade do estado efetivo NESTE evento/frame,
            // relida agora — não a que o Update/LateUpdate anterior
            // impôs: se a mira trocou depois do nosso Update (borda
            // do HudAimState ou troca de modo pelo integrador), o
            // delta produzido aqui já nasce sob a sensibilidade do
            // estado corrente, e qualquer troca posterior antes do
            // consumo também reimpõe na hora (borda síncrona /
            // ShooterAddon). O delta em si segue bruto (1x, linear);
            // quem escala é só a câmera, igual p/ o botão de tiro.
            EnforceCanonicalLookSensitivity();

            Vector2 delta;
            if (m_FirstDragEvent)
            {
                // Recupera o movimento feito antes do limiar de drag do
                // EventSystem (pixelDragThreshold), que o eventData.delta
                // sozinho perderia — o início do arrastar não "pula".
                delta = eventData.position - m_DownPosition;
            }
            else
            {
                delta = eventData.delta; // pixels de tela desde o evento anterior
            }

            // Não-finito não gira nem reivindica (a ponte também
            // rejeita; aqui evita o teto abaixo virar NaN via
            // normalized de Infinity). E não consome o primeiro
            // evento: limpar o flag antes desta guarda fazia um
            // primeiro drag NaN (posição corrompida) perder a
            // recuperação do movimento pré-limiar — o drag
            // seguinte, já finito, caía no eventData.delta e o
            // trecho desde o Down sumia. Com o flag preservado,
            // ele recupera position-Down inteiro; NaN repetido
            // nunca reivindica e o watchdog segue dono do fim.
            if (float.IsNaN(delta.x) || float.IsInfinity(delta.x) ||
                float.IsNaN(delta.y) || float.IsInfinity(delta.y))
                return;
            m_FirstDragEvent = false;
            // Teto físico de um evento: a diagonal da tela (espelho
            // do botão de tiro — mesma sensibilidade nas duas
            // fontes, inclusive no extremo). Delta maior é salto/
            // teleporte do ponteiro (gesto de sistema, troca de
            // resolução), não dedo: limitar preservando a direção
            // em vez de a ponte rejeitar o evento inteiro acima do
            // teto dela. Dedo real, mesmo em hitch longo, fica
            // abaixo disso; sensibilidade normal intacta.
            // Pré-escala pela maior componente antes do
            // sqrMagnitude/normalized: delta finito gigante
            // (ex.: 1e30 de posição corrompida) estourava o
            // sqrMagnitude p/ Infinity e o normalized devolvia
            // vetor ZERO — o evento sumia sem girar nem
            // reivindicar, em vez de girar grampeado na direção
            // certa (mesmo cuidado do ClampLookDelta da ponte).
            float maxDelta = Mathf.Max(1f,
                Mathf.Sqrt(Screen.width * (float)Screen.width +
                           Screen.height * (float)Screen.height));
            float maxComponent = Mathf.Max(
                Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            if (maxComponent > maxDelta)
                delta *= maxDelta / maxComponent;
            if (delta.sqrMagnitude > maxDelta * maxDelta)
                delta = delta.normalized * maxDelta;
            if (delta.sqrMagnitude <= 0f) return;
            // Px brutos (1x), velocidade padrão — arbitrado: se o dedo do
            // tiro já é o dono do giro, o delta é descartado (não soma,
            // sem giro dobrado) e este dedo só assume quando o dono
            // levantar e um novo drag chegar aqui. O m_FirstDragEvent já
            // foi limpo acima, então nada acumulado vaza na troca.
            HudInputBridge.TryAddLookDelta(
                HudInputBridge.LookSource.FreeArea, eventData.pointerId, delta);
        }

        // Fim de gesto (Up/EndDrag) com os ids do dono mas o
        // slot identificado do dono ainda VIVO no device: o
        // evento é do dedo estrangeiro reusando o touchId
        // (slots duplicados coexistindo — o Down dele foi
        // ignorado, mas Up/EndDrag dele despacham p/ esta
        // área igual). Soltar aqui matava o gesto do dono
        // ainda abaixado e liberava a posse do giro p/ o
        // botão de tiro no meio do arrastar. Up legítimo
        // encontra o slot Ended/Canceled (o device avança
        // antes da dispatch) e solta normal; se o device
        // atrasar, o poll solta em até 2 frames. Sem
        // identidade capturada não há prova e solta como
        // antes (o poll adotaria o estrangeiro de qualquer
        // forma).
        private bool IsForeignEndEvent()
        {
            return m_HasTouchStartIdentity &&
                   IsActivePointerAlive(out _) == true;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (IsActivePointer(eventData) &&
                !IsForeignEndEvent())
                Release();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Cobre o toque sem arrastar (tap na área livre) e o soltar fora da
            // área; OnEndDrag cobre o fim do arrastar. Ambos são idempotentes.
            if (IsActivePointer(eventData) &&
                !IsForeignEndEvent())
                Release();
        }

        /// <summary>Há outro CameraDragArea LIGADO antes deste no
        /// mesmo objeto? A ordem de GetComponents é a ordem dos
        /// componentes no objeto, estável entre chamadas, então o
        /// vencedor é determinístico sem depender de quem recebe o
        /// Down primeiro. Handler anterior desligado não bloqueia:
        /// este assume. Só chamado no PointerDown (gesto), nunca
        /// por frame/drag.</summary>
        private bool IsDuplicateOnObject()
        {
            GetComponents(s_SiblingBuffer);
            try
            {
                for (int i = 0; i < s_SiblingBuffer.Count; i++)
                {
                    var sibling = s_SiblingBuffer[i];
                    if (sibling == this) return false;
                    if (sibling != null && sibling.enabled)
                        return true;
                }
                return false;
            }
            finally
            {
                s_SiblingBuffer.Clear();
            }
        }

        private bool IsActivePointer(PointerEventData eventData)
        {
            // Botão faz parte da identidade: pointerId do mouse é -1
            // p/ todo botão, então Drag/Up/EndDrag direito/meio não
            // arrasta nem solta o dono esquerdo ainda abaixado.
            if (!m_HasActivePointer ||
                eventData.button != PointerEventData.InputButton.Left ||
                eventData.pointerId != m_ActivePointerId)
                return false;
            // pointerId sozinho não é identidade completa: ele é
            // reciclado entre dedos e pode colidir entre dispositivos
            // (toque/caneta/mouse). Dono com device vindo do evento
            // só obedece a evento estendido do MESMO device: evento
            // sem device/não estendido (legado/sintético, id -1/-2
            // compartilhado) não prova ser o dono — não arrasta, não
            // encerra nem recaptura (e não vira fantasma: o poll lê
            // o device real e solta). Dono com device resolvido
            // pelo pointerId (evento do Down veio sem device)
            // aceita evento sem device pelo pointerId+touchId, mas
            // device presente e diferente rejeita igual. Natureza:
            // "é toque" é pointerType Touch OU device Touchscreen
            // (touchId 0 chega MouseOrPen, ver OnPointerDown) —
            // dono toque exige evento de toque com o mesmo touchId
            // (0 incluso) e dono mouse/caneta nunca casa com evento
            // de toque. Um segundo dedo/dispositivo com o mesmo
            // pointerId não arrasta, não encerra (Up/EndDrag) nem
            // rouba o giro do dono. Dono capturado sem evento
            // estendido (sintético, sem device) vale só pelo
            // pointerId+botão, como antes.
            if (m_ActiveDeviceFromEvent &&
                !(eventData is ExtendedPointerEventData strict &&
                  strict.device != null &&
                  strict.device.deviceId == m_ActiveDevice.deviceId))
                return false;
            if (eventData is ExtendedPointerEventData extended)
            {
                if (m_ActiveDevice != null && extended.device != null &&
                    extended.device.deviceId != m_ActiveDevice.deviceId)
                    return false;
                bool eventIsTouch =
                    extended.pointerType == UIPointerType.Touch ||
                    extended.device is Touchscreen;
                if (m_IsTouchPointer &&
                    (!eventIsTouch ||
                     extended.touchId != m_ActiveTouchId))
                    return false;
                if (!m_IsTouchPointer && m_ActiveDevice != null &&
                    eventIsTouch)
                    return false;
            }
            return true;
        }

        /// <summary>Operável lido de TODOS os CanvasGroups
        /// ancestrais (interactable E blocksRaycasts, respeitando
        /// ignoreParentGroups), sem cache do grupo mais próximo: o
        /// grupo de opacidade do elemento pode espelhar a raiz com
        /// atraso e esconder menu/morte/painel. Mesmo padrão do
        /// VirtualJoystick/ActionButton. E TODOS os Canvas
        /// ancestrais precisam estar ligados: esconder o HUD
        /// desligando o Canvas não fecha grupo nenhum e o uGUI
        /// continua entregando OnDrag ao objeto dono do ponteiro —
        /// sem esta leitura a câmera girava com o HUD oculto e a
        /// posse do giro ficava presa até o dedo levantar
        /// (bloqueando o tiro-joystick ao voltar). Ler só o Canvas
        /// mais próximo não bastava: esta área pode ter Canvas
        /// próprio aninhado (ligado) sob o Canvas raiz do HUD, e
        /// desligar a raiz p/ ocultar o HUD passava despercebido —
        /// o watchdog do Update não soltava, o OnDrag do dedo
        /// segurado seguia girando atrás do HUD oculto e segurar
        /// através do retorno do HUD retomava o giro sem toque
        /// novo. Canvas desligado em qualquer ancestral é HUD
        /// oculto p/ esta área, igual a grupo fechado. Sem Canvas
        /// ancestral (área fora de Canvas, sintético), quem decide
        /// é o raycast do Down, como antes.</summary>
        private bool IsHudOperable()
        {
            bool groupsDone = false;
            for (Transform node = transform; node != null; node = node.parent)
            {
                Canvas canvas = node.GetComponent<Canvas>();
                if (canvas != null && !canvas.enabled)
                    return false;
                // ignoreParentGroups encerra só a leitura de grupos:
                // o Canvas dono pode estar acima dele e continua
                // mandando (break aqui pularia a guarda do Canvas).
                if (groupsDone) continue;
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null) continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups) groupsDone = true;
            }
            return true;
        }

        /// <summary>Gesto proibido AGORA: menu/pause/sessão
        /// (GameManager.IsGameplayInputAllowed falso), jogador
        /// local morto/ausente ou painel aberto (mochila/
        /// personalização, jogo em Playing — o predicado de menu
        /// não os cobre). Consultado em Down/BeginDrag/Drag/
        /// Update/poll p/ o corte acontecer no próprio evento/frame,
        /// sem depender da ordem de quem desliga o handler
        /// (CameraTouchAreaGuard/HudBootstrap/painéis continuam como
        /// rede): painel aberto pelo segundo dedo no meio do
        /// arrastar corta o próximo OnDrag na mesma dispatch, antes
        /// de qualquer guarda rodar.</summary>
        private bool IsGestureBlocked()
        {
            return !GameManager.IsGameplayInputAllowed ||
                   HudCustomizeScreen.IsOpen ||
                   IsBackpackOpen() ||
                   IsLocalPlayerDeadOrAbsent();
        }

        /// <summary>Mochila aberta? Cache + busca sob a raiz deste
        /// handler (mesmo root do HUD), fallback global só sem
        /// mochila na raiz, throttle de 0,5 s enquanto não existir
        /// ou p/ revalidar cache de outra raiz (HUD reconstruído:
        /// cache velho leria o aberto/fechado do HUD errado — câmera
        /// morta com a mochila certa fechada, ou girando atrás da
        /// certa aberta). O controlador nasce na construção do HUD,
        /// muito antes de poder abrir, então o throttle não deixa
        /// janela com mochila aberta indetectada; referência
        /// destruída volta a ser "null" do Unity e a busca recomeça.
        /// Mesmo padrão do AimButton/CameraTouchAreaGuard.</summary>
        private bool IsBackpackOpen()
        {
            bool staleRoot = m_Backpack != null &&
                m_Backpack.transform.root != transform.root;
            if ((m_Backpack == null || staleRoot) &&
                Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                m_NextBackpackSearchAt = Time.unscaledTime + 0.5f;
                var found = transform.root
                    .GetComponentInChildren<BackpackController>(true);
                if (found == null && m_Backpack == null)
                    found = FindFirstObjectByType<BackpackController>(
                        FindObjectsInactive.Include);
                if (found != null)
                    m_Backpack = found;
                // Sem achado na raiz e com cache de outra raiz: mantém
                // o cache (mochila em canvas separado é legítima) e só
                // revalida no próximo throttle.
            }
            return m_Backpack != null && m_Backpack.IsOpen;
        }

        // Predicado único do HudLocalPlayer, de um único Resolve
        // (snapshot atômico): sem jogador local, State inativo ou
        // vida <= 0 com max > 0 (0/0 do spawn não é morte). Ler
        // Exists/State/GetHealth em sequência resolvia três vezes
        // e podia parear existência de um spawn com State/vida de
        // outro se morte/respawn/reconexão caísse entre as
        // leituras — girar morto ou travar vivo por um frame.
        private static bool IsLocalPlayerDeadOrAbsent()
        {
            return HudLocalPlayer.IsDeadOrAbsent;
        }

        private void Release()
        {
            // Libera a posse do giro (se for deste dedo) em todos os
            // caminhos de fim de gesto: up, end drag, disable, watchdog
            // e guarda de menu/pause (Down ignorado nunca captura;
            // BeginDrag/Drag/Update/poll com menu aberto caem aqui).
            // Sem dedo ativo não há o que liberar (e não tocar na posse
            // do botão de tiro). Com dedo ativo, só libera a ponte se
            // esta instância for a reclamante mais recente do
            // pointerId: se outra instância já capturou o id
            // reciclado, a posse na ponte é do dedo vivo dela e
            // liberá-la aqui entregaria o giro ao tiro-joystick no
            // meio do arrastar (ver s_GestureClaimants). Sem entrada
            // (reclamante novo já soltou) idem: nada a liberar.
            if (m_HasActivePointer &&
                s_GestureClaimants.TryGetValue(m_ActivePointerId,
                    out CameraDragArea claimant) &&
                claimant == this)
            {
                s_GestureClaimants.Remove(m_ActivePointerId);
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FreeArea, m_ActivePointerId);
            }
            m_HasActivePointer = false;
            m_ActivePointerId = 0;
            m_DownRealtime = 0.0;
            m_FirstDragEvent = false;
            m_DragStarted = false;
            m_IsTouchPointer = false;
            m_ActiveTouchId = 0;
            m_PollSawEstablishedTouch = false;
            m_HasTouchStartIdentity = false;
            m_ActiveTouchStartTime = 0.0;
            m_ActiveTouchStartPosition = Vector2.zero;
            m_TouchEndedBeforeIdentityCapture = false;
            m_ActiveDevice = null;
            m_ActiveDeviceFromEvent = false;
            m_DeadPollCount = 0;
        }
    }
}
