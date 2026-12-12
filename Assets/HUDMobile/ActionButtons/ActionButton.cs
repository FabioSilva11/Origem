using System.Collections.Generic;
using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>Comportamento de um botão de ação do HUD mobile.</summary>
    public enum ActionButtonKind
    {
        /// <summary>Toque alterna HudInputBridge.SprintHeld (correr ligado/desligado).</summary>
        SprintToggle,
        /// <summary>Toque = HudInputBridge.RaiseJumpPressed().</summary>
        JumpTap,
        /// <summary>Toque alterna HudInputBridge.CrouchToggled.</summary>
        CrouchToggle,
        /// <summary>Segurar = HudInputBridge.FireHeld.</summary>
        FireHold,
    }

    /// <summary>
    /// Imagem invisível de área de toque circular: só aceita o toque dentro do
    /// círculo (maior que o visual), sem roubar os cantos do quadrado — assim a
    /// área de arrastar a câmera continua livre ao redor dos botões.
    /// </summary>
    public sealed class CircularHitImage : Image
    {
        public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            RectTransform rt = rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPoint, eventCamera, out Vector2 local))
                return false;
            float radius = rt.rect.width * 0.5f;
            return local.sqrMagnitude <= radius * radius;
        }
    }

    /// <summary>
    /// Botão circular de ação (correr/pular/agachar/atirar), multitoque:
    /// cada botão rastreia os pointerIds que o estão tocando, então segurar
    /// atirar funciona ao mesmo tempo que joystick, câmera e os demais
    /// botões. Escreve somente no HudInputBridge; quem injeta as ações no
    /// template é a integração (Frente 9).
    ///
    /// CORRER = ALTERNAR (Frente Correr, relato do Fabio no celular:
    /// "não consegue correr"). Antes era SEGURAR: exigia polegar direito
    /// preso no botão (o mesmo polegar da câmera e do atirar) + joystick
    /// em curso total, porque a velocidade-alvo do template é multiplicada
    /// pela magnitude do joystick (WalkAbility: sprintSpeed × magnitude;
    /// meio curso correndo = velocidade de andar cheio). Toque rápido —
    /// o gesto natural, estilo corrida automática — ligava o sprint só
    /// pela duração do toque e nem acelerava: parecia botão quebrado.
    /// Agora: um toque LIGA o correr (disco claro de estado ativo, igual
    /// ao agachar), outro toque DESLIGA. Ligado, a integração
    /// (CoreInputHandler.RaiseMergedMove) corre em magnitude cheia com o
    /// joystick já segurado em qualquer curso útil e, sem joystick, corre
    /// para a frente sozinho (corrida automática). Desliga também ao
    /// agachar, morrer, trocar de cena, abrir mochila/personalização/
    /// menu/pause e ao pausar o app — nunca fica correndo "fantasma" sem o disco ativo
    /// mostrando. Frente VELOCIDADE (pedido do Fabio): ATIRAR desliga o
    /// correr e PEGAR o joystick durante a corrida (empurrar além do
    /// limiar) também cancela o toggle e passa a andar na direção pedida
    /// — os dois na integração (CoreInputHandler.
    /// CancelSprintOnFireOrJoystick); aqui o disco só sincroniza.
    ///
    /// EXAUSTO (Frente EXAUSTO VISUAL): stamina zerada com o toggle ligado
    /// entra no ciclo serra 0–5 do retry (corre um sopro ao regenerar 5,
    /// para ao zerar) e o disco ativo era idêntico correndo e esperando —
    /// parecia botão quebrado. Agora três estados legíveis: desligado =
    /// disco normal estático; correndo de fato = disco claro sólido;
    /// toggle ligado mas sem correr (HudInputBridge.SprintExhausted =
    /// SprintHeld &amp;&amp; !IsSprinting, publicado pela integração) =
    /// disco apagado PULSANTE (alfa/escala respirando, sempre abaixo do
    /// brilho dos outros dois estados). Só visual: limiar de retry e
    /// gameplay inalterados (decisão do Fabio).
    ///
    /// Auditoria de toque (ciclo pós-polimento 3) — semântica garantida aqui:
    /// - A ação dispara só na transição ocioso→pressionado (primeiro dedo):
    ///   pular não repete segurado, agachar não inverte duas vezes num toque
    ///   nem com dois dedos, e o hold só desliga quando o ÚLTIMO dedo sai.
    /// - Deslizar o dedo para fora (inclusive sobre outro botão) não dispara
    ///   nada no vizinho nem solta o hold: o InputSystemUIInputModule entrega
    ///   o PointerUp ao objeto que recebeu o PointerDown
    ///   (Execute(eventData.pointerPress, pointerUpHandler)), onde quer que o
    ///   dedo levante — inclusive em cancelamento do toque pelo sistema,
    ///   que solta a ação de press e cai no mesmo caminho. Ou seja, up fora
    ///   e pointer cancel não prendem o toque; o hold acompanha o dedo até
    ///   ele levantar (deslizar de volta não precisa re-pressionar).
    /// - Os caminhos em que o PointerUp pode NUNCA chegar (troca de cena
    ///   troca o EventSystem, HUD ocultado, app em segundo plano, reset do
    ///   bridge no despawn) são cobertos por ForceRelease/watchdogs abaixo:
    ///   nenhum hold (atirar) fica ligado sem dedo, e um dedo que continua fisicamente
    ///   pressionado depois disso não reativa nada até levantar e tocar de
    ///   novo (não há novo PointerDown para um dedo já abaixado).
    ///
    /// BOTÃO DE TIRO-JOYSTICK (Frente Botão de Tiro-Joystick, relato do
    /// Fabio no celular: atirando, não conseguia mover a tela p/ acompanhar
    /// inimigos — tiro só em linha reta, obrigado a ficar parado).
    /// DIAGNÓSTICO: nem a ponte nem o template bloqueiam look/move ao
    /// atirar (CoreInputHandler.Update consome o look e mescla o joystick
    /// independente de FireHeld; só a corrida automática p/ frente é
    /// suprimida atirando, de propósito). O travamento era de ROTEAMENTO
    /// de toque: o botão de atirar fica POR CIMA da CameraDragArea e vence
    /// o raycast, então o dedo que atira nunca chega à área de câmera; e
    /// este botão só implementava PointerDown/Up — arrastar o dedo sobre
    /// ele não gerava delta nenhum. Com o polegar direito preso atirando,
    /// sobrava nenhum dedo p/ girar a câmera.
    /// CORREÇÃO (padrão shooter mobile lembrado pelo Fabio): o botão de
    /// atirar também é joystick de câmera — segurar atira contínuo
    /// (FireHeld, como antes) e ARRASTAR o dedo a partir do botão gira a
    /// câmera, alimentando a ponte com px de tela BRUTOS (1x),
    /// exatamente como a CameraDragArea (inclusive recuperar o movimento
    /// anterior ao limiar de drag no primeiro evento). Quem converte é a
    /// mesma escala linear normalizada por largura do CoreInputHandler —
    /// mesma sensibilidade do arrastar livre, sem aceleração (o look cru
    /// da Touchscreen continua filtrado lá).
    /// ARBITRAGEM (Frente Arbitragem Look): dedo do tiro arrastando +
    /// dedo na área livre arrastando SOMAVAM os deltas (giro dobrado) —
    /// cada fonte arbitrava só os próprios dedos. Agora os dois passam
    /// por HudInputBridge.TryAddLookDelta: o primeiro dedo que começar
    /// a arrastar (tiro ou área livre) é dono do giro até levantar e o
    /// outro não soma enquanto isso (mas continua atirando, se for o do
    /// tiro). Segurar o tiro parado não reivindica o giro — olhar com
    /// outro dedo na área livre continua possível. A posse é liberada
    /// em ReleaseFirePointer/ForceRelease (todos os fins de gesto);
    /// quando o segundo dedo do tiro é promovido a dedo do giro, ele
    /// reivindica a posse no próximo drag dele, se estiver livre.
    /// Só o PRIMEIRO dedo sobre o botão gira a câmera (espelho da
    /// CameraDragArea); um segundo dedo só mantém o tiro e assume o giro
    /// sem salto se o primeiro levantar. O disco visual acompanha o dedo
    /// com deslocamento curto limitado (feedback de joystick) e volta ao
    /// centro ao soltar. Toque simples sem arrastar atira normal; o
    /// joystick esquerdo continua movendo o personagem enquanto atira
    /// (pointerIds independentes, como já era). Arrastar p/ fora do botão
    /// continua girando e atirando até o dedo levantar (o EventSystem
    /// entrega drag/up ao objeto do PointerDown) — inclusive sobre
    /// botões vizinhos, sem dispará-los. Se o tiro for cortado por fora
    /// (morte, troca de slot/arma, mochila, personalização, HUD oculto),
    /// os watchdogs existentes (ForceRelease) encerram também o giro
    /// deste dedo: precisa levantar e tocar de novo, como o tiro.
    ///
    /// ROBUSTEZ DO TIRO (Frente Robustez Tiro — espelho da área livre):
    /// - PollFirePointers lê o dedo REAL de cada pointer do tiro no
    ///   dispositivo (Touchscreen/Mouse/Pen via ExtendedPointerEventData)
    ///   a cada frame: PointerUp perdido (cancelamento do SO, gesto de
    ///   sistema, palm rejection) não prende FireHeld nem a posse do
    ///   giro — solta só aquele dedo, como num PointerUp limpo, com
    ///   confirmação em 2 frames p/ não descartar o último delta do
    ///   soltar normal. Dedo válido PARADO nunca solta (sem timeout:
    ///   quem decide é existência/fase, não tempo parado) e o poll não
    ///   sintetiza delta (só atualiza a posição rastreada, p/ a promoção
    ///   do segundo dedo não saltar). Sem dispositivo conhecido (evento
    ///   sintético) mantém só-eventos, nunca solta por não conferir.
    /// - OnEndDrag solta o dedo como o PointerUp (espelho do
    ///   VirtualJoystick): EndDrag sem PointerUp não prende o tiro; o
    ///   PointerUp tardio vira limpeza idempotente de resíduo.
    /// - Todo retorno antecipado que encerra a participação do dedo no
    ///   giro libera a posse (ReleaseLook é idempotente e só solta se o
    ///   dono for exatamente aquele fonte+pointer): tiro cortado por
    ///   fora, dedo não registrado, HUD ocultado no meio do gesto e
    ///   Up/EndDrag de pointer já removido. Exceções deliberadas: delta
    ///   zero (dono parado continua dono, regra da arbitragem) e o
    ///   segundo dedo (o dono legítimo é o primeiro; liberar o id dele
    ///   só atinge resíduo).
    /// - ForceRelease não retorna cedo com a lista vazia: resíduo de
    ///   posições/watch/posse/disco/FireHeld sem dedo ativo também é
    ///   limpo (só no FireHold; sem resíduo continua no-op, p/ não
    ///   apagar injeção de teste fora de um fim de gesto de verdade).
    /// - Menu/morte NO MEIO do gesto são guarda explícita deste botão
    ///   (BeginDrag/Drag/Update, espelho da CameraDragArea), sem
    ///   depender da ordem em que HudBootstrap/ActionButtonsStateGuard
    ///   zeram CanvasGroup/FireHeld: abrir o menu ou morrer segurando
    ///   o tiro encerra tiro+giro no ato e o dedo é esquecido (fechar
    ///   o menu/respawnar com ele abaixado não retoma nada). A
    ///   operabilidade do HUD é lida de TODOS os CanvasGroups
    ///   ancestrais (não só o mais próximo, que pode ser o grupo de
    ///   opacidade do elemento espelhado com atraso): qualquer
    ///   ancestral com interactable/blocksRaycasts desligado encerra
    ///   o gesto, respeitando ignoreParentGroups.
    /// - PointerDown do tiro JÁ bloqueado (menu/morte/HUD inoperável)
    ///   não registra dedo nenhum (espelho da CameraDragArea) e encerra
    ///   gesto anterior ainda rastreado: antes o dedo entrava no
    ///   rastreio/posse local e só o watchdog do Update o esquecia —
    ///   se o bloqueio caísse antes dele com FireHeld ligado por fora
    ///   (trava do soco/dispositivo), o arrastar desse dedo girava sem
    ///   toque válido em jogo. Resíduo sem dedo (trava do soco
    ///   segurando FireHeld, posse/disco) também é encerrado pelo
    ///   Update ao detectar menu/morte, sem depender da ordem do
    ///   ActionButtonsStateGuard.
    /// - O poll que solta dedo perdido avisa o UnarmedPunchGate com o
    ///   mesmo PointerUp que se perdeu: sem isso ele zerava FireHeld,
    ///   a trava do soco encerrava e re-toque dentro do cooldown
    ///   (0,65s) gerava borda nova = 2º soco por toque. Com o aviso, a
    ///   trava re-liga o hold no mesmo quadro, igual ao soltar limpo.
    /// - Posição/delta não-finito de drag é descartado sem envenenar
    ///   posição rastreada/disco, e delta de um evento é limitado à
    ///   diagonal da tela (salto/teleporte de ponteiro não gira
    ///   voltas; dedo real num evento nunca passa disso).
    /// - Up/EndDrag TARDIO depois de um ForceRelease de morte/menu
    ///   (dedo já esquecido aqui) ainda chega ao UnarmedPunchGate, que
    ///   roda depois deste componente no mesmo despacho e re-liga
    ///   FireHeld pela trava do soco — borda de subida fantasma morto/
    ///   no menu, que o watchdog do Update só apagava no quadro
    ///   seguinte (depois da integração amostrar). O LateUpdate
    ///   repete a guarda menu/morte/HUD inoperável no fim do MESMO
    ///   quadro (eventos de ponteiro são despachados no Update do
    ///   EventSystem), encerrando dedo/resíduo/trava antes do próximo
    ///   quadro; em jogo e sem bloqueio é só leitura de flags.
    /// - Só o botão esquerdo (toque = Left) arma o tiro: clique
    ///   direito/meio sobre o botão (arrastar câmera de desktop) não
    ///   atira, não reivindica o giro e o Up dele é inerte. Up/
    ///   EndDrag de pointer NÃO rastreado também não desliga o hold:
    ///   sem dedo ativo, FireHeld pode ser a trava do soco desarmado
    ///   (UnarmedPunchGate, no módulo) segurando a janela de 1 soco
    ///   por toque — um Up avulso zerando o bool abriria borda nova
    ///   p/ um re-toque dentro do cooldown socar de novo. Só o Up do
    ///   último dedo rastreado solta o hold; resíduo de posição/
    ///   watch/posse do pointer avulso continua sendo limpo.
    /// - Botão/dispositivo fazem parte da identidade do dedo do tiro
    ///   também em BeginDrag/Drag/EndDrag/Up (espelho da
    ///   CameraDragArea/VirtualJoystick): pointerId do mouse é -1 p/
    ///   todo botão, então antes o Up/EndDrag direito/meio soltava o
    ///   tiro esquerdo ainda abaixado (e o soco junto), o BeginDrag
    ///   direito rearmava o primeiro-evento (próximo delta medido da
    ///   base do Down = salto de câmera) e o Drag direito somava
    ///   delta duplicado. Idem evento de outro dispositivo/touchId
    ///   com pointerId colidindo. Evento esquerdo sem watch (resíduo/
    ///   sintético) segue o caminho idempotente de antes, e o poll do
    ///   dedo real continua encerrando o gesto se o Up legítimo se
    ///   perder — filtrar o estranho não prende pointer nenhum.
    ///
    /// Interações correr × agachar × pular (Frente 5, fase 2 + Frente
    /// Correr — escolha documentada: a ÚLTIMA ação explícita vence):
    /// - Ligar o correr agachado LEVANTA e corre. Sem isto, correr
    ///   agachado não corria de verdade (a integração iguala
    ///   sprintSpeed à velocidade agachada) e parecia botão quebrado.
    /// - Pular agachado LEVANTA e pula (não bloqueia o pulo nem pula
    ///   agachado). Se houver teto, a integração segura a cápsula baixa
    ///   até sair debaixo dele (IsStandBlocked) e o botão já mostra em pé;
    ///   ao sair, levanta sozinho — comportamento padrão de FPS.
    /// - Agachar com o correr ligado DESLIGA o correr e agacha (o toque
    ///   de agachar foi o último explícito); levantar não religa o
    ///   correr sozinho — tocar correr de novo.
    /// - Alternar agachar no ar é permitido: pousa agachado/em pé conforme
    ///   o estado; ligar o correr no ar também levanta.
    /// - Morto/sem jogador local nenhum dos quatro dispara (o HUD continua
    ///   visível eliminado e o handler de pulo do template não checa vida);
    ///   o dedo é rastreado só para o visual e não ativa nada no respawn —
    ///   precisa levantar e tocar de novo. Ver ActionButtonsStateGuard.
    /// - Com menu/pause aberto (GameManager.IsGameplayInputAllowed falso)
    ///   idem: o HUD segue tocável atrás do menu e toque lá não alterna
    ///   correr/agachar, não pula nem atira. Abrir o menu também cancela
    ///   correr/atirar em curso (ActionButtonsStateGuard), mas preserva
    ///   o agachar — postura, só não alterna durante o menu.
    /// </summary>
    public sealed class ActionButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ActionButtonKind m_Kind;
        private RectTransform m_Visual;
        private Image m_Background;
        private Image m_Icon;

        private readonly List<int> m_ActivePointers = new List<int>();

        // ---- Botão de tiro-joystick (só FireHold; ver cabeçalho) ----
        // Última posição conhecida (px de tela) de cada dedo sobre o botão
        // de atirar. Só m_FireLookPointerId (o primeiro dedo) gira a
        // câmera; os demais só mantêm o tiro e têm a posição rastreada p/
        // assumir o giro sem salto se o primeiro levantar.
        private readonly Dictionary<int, Vector2> m_FirePointerPositions =
            new Dictionary<int, Vector2>();
        // Identidade real de cada dedo do tiro p/ o poll do Update
        // (pointerId de toque é (deviceId<<24)+touchId — não serve para
        // consultar o Touchscreen; o touchId vem no evento estendido,
        // igual à CameraDragArea/VirtualJoystick). touchId 0 nunca arma
        // HasTouchId: 0 não é touch ID válido e é o valor dos slots
        // vazios de touchscreen.touches (fase None) — armar com 0 faria
        // o poll casar com um slot vazio e matar um gesto válido.
        private struct FirePointerWatch
        {
            public bool IsTouch; // natureza do ponteiro (identidade)
            public bool HasTouchId;
            public int TouchId;
            public InputDevice Device; // Touchscreen/Mouse/Pen do dedo
            public PointerEventData.InputButton Button; // botão do mouse
            // Frames seguidos em que o poll viu o dedo morto/ausente.
            // Solta só no 2º (ver PollFirePointers).
            public int DeadPollCount;
        }
        private readonly Dictionary<int, FirePointerWatch> m_FirePointerWatches =
            new Dictionary<int, FirePointerWatch>();
        // Rascunho reutilizado pelo poll (soltar um dedo mexe nos
        // dicionários durante a iteração).
        private readonly List<int> m_PollScratch = new List<int>();
        private bool m_HasFireLookPointer;
        private int m_FireLookPointerId;
        // Primeiro evento de drag do dedo do giro: delta = posição atual −
        // posição-base (down, ou última posição ao ser promovido), p/
        // recuperar o movimento anterior ao limiar de drag do EventSystem
        // — mesmo tratamento da CameraDragArea, sem "pulo" inicial.
        private bool m_FireLookFirstDragEvent;
        private Vector2 m_FireLookBasePosition;
        // Deslocamento máximo do disco visual seguindo o dedo (fração da
        // largura da área de toque): feedback curto de joystick, o botão
        // em si (área de toque/layout salvo) não se move.
        private const float FireVisualDragFraction = 0.16f;
        private bool m_LastCrouchState;
        private bool m_LastSprintState;
        private bool m_LastSprintExhausted;

        // Pulso do exausto (ver cabeçalho): período e faixas sempre abaixo
        // do estado desligado (alfa 1/ícone 0,95) e do correndo (disco
        // claro, ícone 1) — apagado em qualquer fase do pulso, sem neon.
        private const float ExhaustedPulsePeriodSeconds = 1.1f;
        private const float ExhaustedBackgroundAlphaMin = 0.45f;
        private const float ExhaustedBackgroundAlphaMax = 0.85f;
        private const float ExhaustedIconAlphaMin = 0.45f;
        private const float ExhaustedIconAlphaMax = 0.80f;
        private const float ExhaustedScaleMin = 0.97f;

        // Fundos: disco cinza-azulado sólido semitransparente + contorno fino
        // discreto, e variante um passo mais clara para o agachar ativo (sem
        // brilho/neon). Polimento 3, calibrado por medição de pixel
        // (referência × captura 3), não pelo número nominal:
        // - Na referência o disco mede ~(80,106,132) sobre o céu
        //   (125,178,224), ~128 de cinza sobre a faixa branca do corrimão
        //   (agachar) e ~(52,58,74) sobre o trecho escuro dela. Resolvendo o
        //   blending em Linear (projeto m_ActiveColorSpace: 1) para esses
        //   três fundos, o disco da referência é preenchimento
        //   ~(0,23, 0,26, 0,33) com alfa ~0,78: o fundo ainda aparece
        //   através dele, mas atenuado — disco sempre legível.
        // - O valor anterior (0,11/0,14/0,18, alfa 0,64) era escuro e
        //   transparente demais: na captura 3 ele lavava para ~170–195 sobre
        //   o piso claro (pular) e virava marinho quase preto ~(42,61,85)
        //   sobre o piso escuro (agachar/atirar), com o contorno branco
        //   (alfa 0,50, 3px no sprite = ~2,2px no atirar) dominando.
        // - Agora: preenchimento mais claro e fechado (0,23/0,26/0,33,
        //   alfa 0,78) e contorno mais fino e discreto (branco alfa 0,36,
        //   2,2px no sprite de 192 = ~1,0px no agachar, ~1,2px em
        //   correr/pular, ~1,6px no atirar). Previsão pelo mesmo blending:
        //   sobre céu ~(79,105,132), sobre piso claro ~(119,122,129), sobre
        //   fundo escuro ~(57,63,78) — sólido como a referência em qualquer
        //   fundo, sem virar disco opaco.
        private static Sprite s_BackgroundNormal;
        private static Sprite s_BackgroundActive;

        private static Sprite BackgroundNormal
        {
            get
            {
                if (s_BackgroundNormal == null)
                    s_BackgroundNormal = HudTheme.MakeCircleSprite(192,
                        new Color(0.23f, 0.26f, 0.33f, 0.78f),
                        new Color(1f, 1f, 1f, 0.36f), 2.2f);
                return s_BackgroundNormal;
            }
        }

        private static Sprite BackgroundActive
        {
            get
            {
                if (s_BackgroundActive == null)
                    // Agachar ativo: disco claramente mais claro e fechado +
                    // contorno mais presente que o normal, mesma espessura
                    // fina, sem brilho/neon/amarelo. Fase 2 reforçou o passo
                    // (era 0,32/0,38/0,46 alfa 0,86, contorno 0,50): o estado
                    // agachado precisa ser legível de relance e na captura de
                    // prova, inclusive sobre fundo claro. A referência mostra
                    // o botão em pé, então só o estado ativo diverge dela.
                    s_BackgroundActive = HudTheme.MakeCircleSprite(192,
                        new Color(0.40f, 0.46f, 0.54f, 0.92f),
                        new Color(1f, 1f, 1f, 0.70f), 2.2f);
                return s_BackgroundActive;
            }
        }

        /// <summary>
        /// Monta o botão dentro de <paramref name="root"/> (área segura),
        /// ancorado no canto inferior direito dela (âncora 1,0):
        /// <paramref name="cornerOffset"/> é o deslocamento do centro em
        /// relação a esse canto, em px de referência (1672×941) — assim o
        /// conjunto de botões é rígido em qualquer proporção de tela/safe
        /// area (ver ActionButtonsModule). Diâmetros também em px de
        /// referência. A área de toque é circular e maior ou igual ao visual.
        /// </summary>
        public static ActionButton Create(RectTransform root, string name, ActionButtonKind kind,
            Vector2 cornerOffset, float visualDiameter, float touchDiameter, Sprite icon, float iconFraction)
        {
            RectTransform rt = HudTheme.RectAt(root, name, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(touchDiameter, touchDiameter), cornerOffset);

            var hit = rt.gameObject.AddComponent<CircularHitImage>();
            hit.color = Color.clear; // invisível; só recebe o toque
            hit.raycastTarget = true;

            RectTransform visual = HudTheme.RectAt(rt, "Visual", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(visualDiameter, visualDiameter), Vector2.zero);
            Image background = HudTheme.AddImage(visual, BackgroundNormal, Color.white);

            float iconSize = visualDiameter * iconFraction;
            RectTransform iconRt = HudTheme.RectAt(visual, "Icon", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(iconSize, iconSize), Vector2.zero);
            Image iconImage = HudTheme.AddImage(iconRt, icon, new Color(1f, 1f, 1f, 0.95f));
            iconImage.preserveAspect = true;

            var button = rt.gameObject.AddComponent<ActionButton>();
            button.m_Kind = kind;
            button.m_Visual = visual;
            button.m_Background = background;
            button.m_Icon = iconImage;
            button.m_LastCrouchState = HudInputBridge.CrouchToggled;
            button.m_LastSprintState = HudInputBridge.SprintHeld;
            button.m_LastSprintExhausted = HudInputBridge.SprintExhausted;
            button.RefreshVisual();
            return button;
        }

        private bool IsPressed => m_ActivePointers.Count > 0;

        public void OnPointerDown(PointerEventData eventData)
        {
            // Tiro só com o botão esquerdo (toque = Left, espelho da
            // CameraDragArea): direito/meio sobre o botão não atira nem
            // reivindica o giro, e como o dedo não é rastreado o Up
            // dele também é inerte (ver ReleasePointer).
            if (m_Kind == ActionButtonKind.FireHold &&
                eventData.button != PointerEventData.InputButton.Left)
                return;
            // Tiro tocado já com menu/morte/HUD inoperável: não
            // registrar o dedo (espelho da CameraDragArea) — dedo
            // segurado através do fechamento/respawn não gira nem
            // atira, exige toque novo em jogo. ForceRelease também
            // encerra gesto anterior ainda rastreado e resíduo da
            // trava do soco, no próprio evento, sem esperar o Update.
            if (m_Kind == ActionButtonKind.FireHold && IsFireGestureBlocked())
            {
                ForceRelease();
                return;
            }
            if (m_ActivePointers.Contains(eventData.pointerId))
                return;
            bool wasIdle = m_ActivePointers.Count == 0;
            m_ActivePointers.Add(eventData.pointerId);

            // Botão de tiro-joystick: registra o dedo p/ o arrastar girar a
            // câmera (ver cabeçalho). O primeiro dedo reivindica o giro;
            // morto/sem jogador o watchdog do Update solta tudo no quadro
            // seguinte (FireHeld nunca ligou), então nada gira fantasma.
            if (m_Kind == ActionButtonKind.FireHold)
            {
                m_FirePointerPositions[eventData.pointerId] = eventData.position;
                // Identidade real do dedo p/ o poll do Update (ver campo).
                var watch = new FirePointerWatch { Button = eventData.button };
                if (eventData is ExtendedPointerEventData extended)
                {
                    watch.Device = extended.device;
                    watch.IsTouch =
                        extended.pointerType == UIPointerType.Touch;
                    if (watch.IsTouch && extended.touchId != 0)
                    {
                        watch.HasTouchId = true;
                        watch.TouchId = extended.touchId;
                    }
                }
                m_FirePointerWatches[eventData.pointerId] = watch;
                if (!m_HasFireLookPointer)
                {
                    m_HasFireLookPointer = true;
                    m_FireLookPointerId = eventData.pointerId;
                    m_FireLookBasePosition = eventData.position;
                    m_FireLookFirstDragEvent = true;
                }
            }

            // Morto/sem jogador local ou menu/pause aberto: rastreia o
            // dedo (visual pressionado), mas não dispara ação nenhuma — e
            // como a transição ocioso→pressionado é consumida aqui,
            // continuar segurando através do respawn ou do fechamento do
            // menu também não ativa nada; exige toque novo. (Atrás do
            // menu o HUD segue tocável: sem esta guarda, toque lá
            // alternava correr/agachar e disparava pular/atirar.)
            if (wasIdle && !ActionButtonsStateGuard.LocalPlayerDeadOrAbsent
                && GameManager.IsGameplayInputAllowed)
            {
                switch (m_Kind)
                {
                    case ActionButtonKind.SprintToggle:
                        // B3 (MENU-B2B3B4-PLANO §3): ligar o correr com o
                        // tiro segurado não liga — sem esta guarda no
                        // produtor, um toque que chegasse depois do Update
                        // do CoreInputHandler vazava 1 frame de sprint
                        // atirando antes do cancelamento por nível. A
                        // condição espelha a do handler (FireHeld no slot
                        // da arma); o cancelamento por nível continua como
                        // rede p/ tiro de dispositivo. Desligar sempre
                        // pode, e toque barrado não levanta o agachado
                        // (sem efeito parcial).
                        // Slot 4 (punho) idem: socar também cancela o
                        // correr — a condição espelha a do handler
                        // (arma OU punho), não só a arma.
                        if (!HudInputBridge.SprintHeld
                            && HudInputBridge.FireHeld
                            && (HudInputBridge.SelectedSlot == 3
                                || HudInputBridge.SelectedSlot == 4))
                            break;
                        // Alternar: um toque liga, outro desliga. Ligar
                        // agachado levanta e corre de verdade (última ação
                        // explícita vence).
                        HudInputBridge.SprintHeld = !HudInputBridge.SprintHeld;
                        if (HudInputBridge.SprintHeld)
                            HudInputBridge.CrouchToggled = false;
                        break;
                    case ActionButtonKind.FireHold:
                        HudInputBridge.FireHeld = true;
                        break;
                    case ActionButtonKind.JumpTap:
                        // Pular levanta e pula (teto é tratado na integração,
                        // que segura a cápsula até haver espaço).
                        HudInputBridge.CrouchToggled = false;
                        HudInputBridge.RaiseJumpPressed();
                        break;
                    case ActionButtonKind.CrouchToggle:
                        HudInputBridge.CrouchToggled = !HudInputBridge.CrouchToggled;
                        // Agachar desliga o correr (última ação vence);
                        // levantar não religa sozinho.
                        if (HudInputBridge.CrouchToggled)
                            HudInputBridge.SprintHeld = false;
                        break;
                }
            }
            RefreshVisual();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Tiro: Up direito/meio ou de outro dispositivo/touchId
            // com o mesmo pointerId (mouse = -1) não solta o dedo
            // esquerdo ainda abaixado (ver IsFirePointerEvent).
            if (m_Kind == ActionButtonKind.FireHold &&
                !IsFirePointerEvent(eventData))
                return;
            ReleasePointer(eventData.pointerId);
        }

        /// <summary>Solta um dedo como num PointerUp limpo: sai da lista,
        /// libera posição/watch/posse do giro (promovendo o próximo dedo
        /// do tiro, se houver) e, sem dedo restante, desliga o hold.
        /// Idempotente e seguro p/ pointer já removido (Up tardio após
        /// EndDrag/poll/ForceRelease): mesmo sem estar na lista, o
        /// resíduo dele (posição/watch/posse) é limpo — antes, esse
        /// retorno antecipado vazava a posse do giro p/ sempre. Não
        /// rouba posse alheia: ReleaseLook só solta se o dono for
        /// exatamente este fonte+pointer.</summary>
        private void ReleasePointer(int pointerId, bool notifyPunchGate = false)
        {
            bool wasActive = m_ActivePointers.Remove(pointerId);
            ReleaseFirePointer(pointerId);
            // Só o Up do último dedo RASTREADO solta o hold. Up avulso
            // (botão direito nunca rastreado, Up tardio após EndDrag/
            // poll/ForceRelease) com a lista vazia NÃO zera FireHeld:
            // ele pode ser a trava do soco desarmado segurando a
            // janela de 1 soco por toque, e zerá-lo abriria borda de
            // subida nova p/ re-toque dentro do cooldown. Hold órfão
            // de verdade é limpo pelo ForceRelease (resíduo), não aqui.
            if (wasActive && m_ActivePointers.Count == 0)
                ReleaseHold();
            if (notifyPunchGate && m_Kind == ActionButtonKind.FireHold)
            {
                // Soltar detectado pelo poll = PointerUp perdido: o
                // UnarmedPunchGate (mesmo GameObject) nunca recebeu o
                // evento e, sem este aviso, o FireHeld zerado acima
                // encerraria a trava do soco — re-toque dentro do
                // cooldown socaria de novo (2 socos/toque). Avisar com
                // o mesmo PointerUp faz a trava re-ligar o hold no
                // mesmo quadro, idêntico ao soltar limpo (armado ou
                // fora da janela é no-op lá). Alocação só neste caminho
                // raro de Up perdido.
                UnarmedPunchGate gate = GetComponent<UnarmedPunchGate>();
                if (gate != null)
                    gate.OnPointerUp(new PointerEventData(EventSystem.current)
                    {
                        pointerId = pointerId,
                    });
            }
            if (wasActive || m_Kind == ActionButtonKind.FireHold)
                RefreshVisual();
        }

        // ---- Botão de tiro-joystick: arrastar a partir do botão de
        // atirar gira a câmera (só FireHold; nos demais botões os handlers
        // existem mas não fazem nada — o arrastar deles nunca chegava à
        // CameraDragArea de qualquer forma, pois ela é irmã, não pai). ----

        public void OnBeginDrag(PointerEventData eventData)
        {
            // Menu/morte/HUD inoperável entre o Down e o limiar de drag:
            // encerra o gesto inteiro já (tiro+giro+dedo esquecido), sem
            // esperar o watchdog do Update nem depender de quem zera
            // FireHeld/CanvasGroup primeiro — senão o primeiro OnDrag
            // girava atrás do menu/morto por até um quadro.
            if (m_Kind == ActionButtonKind.FireHold && IsFireGestureBlocked())
            {
                ForceRelease();
                return;
            }
            // BeginDrag estranho (direito/meio ou outro dispositivo,
            // mesmo pointerId) é inerte: não rearma o primeiro evento
            // do dedo do giro nem libera posse alheia.
            if (m_Kind == ActionButtonKind.FireHold &&
                !IsFirePointerEvent(eventData))
                return;
            // A reivindicação do giro já aconteceu no OnPointerDown (antes
            // do limiar de drag), p/ um segundo dedo não roubar a câmera
            // enquanto o primeiro ainda não cruzou o limiar — espelho da
            // CameraDragArea.
            if (IsFireLookPointer(eventData))
            {
                // Tiro cortado por fora antes do limiar de drag: este
                // dedo não vai girar — liberar a posse já, sem esperar
                // o watchdog do Update (mesmo espírito do OnDrag).
                if (!HudInputBridge.FireHeld)
                    ReleaseAllFireLookOwnership();
                else
                    m_FireLookFirstDragEvent = true;
            }
            else if (m_Kind == ActionButtonKind.FireHold)
            {
                // Dedo que não é o do giro não pode ser o dono na
                // arbitragem; se for (resíduo), liberar — o dono
                // legítimo reivindica no próximo drag dele.
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FireButton, eventData.pointerId);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            // Menu/morte/HUD ocultado no meio do arrastar: encerra tiro
            // e giro no ato (ForceRelease esquece o dedo; fechar o menu
            // ou respawnar com ele abaixado não retoma nada), em vez de
            // girar atrás do menu até o watchdog do Update rodar.
            if (IsFireGestureBlocked())
            {
                ForceRelease();
                return;
            }
            // Drag estranho (direito/meio ou outro dispositivo, mesmo
            // pointerId) não gira, não atualiza a posição rastreada
            // nem libera a posse do dedo legítimo.
            if (!IsFirePointerEvent(eventData))
                return;
            // Tiro cortado por fora (morte, desarmar, troca de slot) ou
            // toque começado já morto: FireHeld nunca ligou/já desligou, mas
            // o watchdog do Update pode ainda não ter rodado neste quadro —
            // sem isto, um drag nesse intervalo girava a câmera por ≤1
            // frame. No giro legítimo FireHeld está ligado desde o
            // PointerDown até o PointerUp, então nada muda.
            if (!HudInputBridge.FireHeld)
            {
                // Tiro cortado: nenhum dedo deste botão gira mais até
                // tocar de novo — liberar a posse de TODOS os dedos
                // rastreados já (o watchdog ForceRelease do Update
                // também libera; isto só antecipa p/ a área livre não
                // ficar bloqueada nem por um quadro). Antes só liberava
                // se o evento fosse do dedo do giro: um drag do segundo
                // dedo vazava a posse do primeiro.
                ReleaseAllFireLookOwnership();
                return;
            }
            if (!m_FirePointerPositions.ContainsKey(eventData.pointerId))
            {
                // Dedo não registrado (ex.: após ForceRelease): se ele
                // ainda for o dono na arbitragem (resíduo), liberar —
                // dedo fora do rastreio não pode bloquear a área livre.
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FireButton, eventData.pointerId);
                return;
            }

            // Posição não-finita (evento exótico/corrompido): ignorar o
            // evento sem gravar NaN na posição rastreada (envenenaria a
            // base da promoção e o disco); o dedo continua rastreado e
            // o poll/Up decide o fim do gesto.
            if (!IsFinite(eventData.position))
                return;
            m_FirePointerPositions[eventData.pointerId] = eventData.position;
            if (!IsFireLookPointer(eventData))
            {
                // Segundo dedo: só mantém o tiro (posição rastreada). O
                // dono legítimo é o primeiro dedo; liberar o id deste
                // só atinge resíduo em que ele fosse o dono sem ser o
                // dedo do giro (não alimenta delta, bloquearia a área
                // livre à toa).
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FireButton, eventData.pointerId);
                return;
            }

            Vector2 delta;
            if (m_FireLookFirstDragEvent)
            {
                // Recupera o movimento feito antes do limiar de drag do
                // EventSystem (pixelDragThreshold), que o eventData.delta
                // sozinho perderia — o início do arrastar não "pula".
                delta = eventData.position - m_FireLookBasePosition;
                m_FireLookFirstDragEvent = false;
            }
            else
            {
                delta = eventData.delta; // pixels de tela desde o evento anterior
            }

            UpdateFireVisualOffset(eventData);
            if (!IsFinite(delta))
                return;
            // Teto físico de um evento: a diagonal da tela. Delta maior
            // é salto/teleporte do ponteiro (gesto de sistema, troca de
            // resolução), não dedo — limitar preservando a direção p/
            // não girar voltas num evento só. Dedo real, mesmo em hitch
            // longo, fica abaixo disso; sensibilidade normal intacta.
            float maxDelta = Mathf.Max(1f,
                Mathf.Sqrt(Screen.width * (float)Screen.width +
                           Screen.height * (float)Screen.height));
            if (delta.sqrMagnitude > maxDelta * maxDelta)
                delta = delta.normalized * maxDelta;
            // Delta zero NÃO libera a posse: dono segurando o dedo
            // parado continua dono (regra da arbitragem) — liberar aqui
            // entregaria o giro ao outro dedo sem o jogador pedir.
            if (delta.sqrMagnitude <= 0f) return;
            // Px brutos (1x), mesma entrada da CameraDragArea: a escala
            // linear normalizada por largura é só do CoreInputHandler —
            // mesma sensibilidade do arrastar livre, sem aceleração.
            // Arbitrado: se o dedo da área livre já é o dono do giro, o
            // delta é descartado (tiro continua; só não soma giro) e
            // este dedo assume quando o dono levantar e um novo drag
            // chegar aqui. m_FireLookFirstDragEvent já foi limpo acima,
            // então nada acumulado vaza na troca (sem salto).
            HudInputBridge.TryAddLookDelta(
                HudInputBridge.LookSource.FireButton, eventData.pointerId, delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            // Rede de segurança (espelho do VirtualJoystick): se o
            // arrastar terminar SEM PointerUp (EventSystem cancelou o
            // ponteiro), solta o dedo do mesmo jeito — antes, o tiro e
            // a posse do giro ficavam presos até um watchdog externo.
            // Na ordem normal (EndDrag e PointerUp no mesmo soltar),
            // quem chegar segundo encontra o dedo já removido e vira
            // limpeza idempotente de resíduo (ReleasePointer); o tiro
            // para no mesmo quadro de qualquer forma. Segundo dedo
            // restante é promovido a dedo do giro sem salto, como no
            // PointerUp. Nos demais botões idem: o toggle/tap já
            // disparou no PointerDown, soltar aqui só encerra o visual
            // pressionado que o PointerUp encerraria. Tiro: EndDrag
            // estranho (direito/meio ou outro dispositivo, mesmo
            // pointerId) não encerra o gesto esquerdo ainda abaixado.
            if (m_Kind == ActionButtonKind.FireHold &&
                !IsFirePointerEvent(eventData))
                return;
            ReleasePointer(eventData.pointerId);
        }

        private static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x)
                && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
        }

        private bool IsFireLookPointer(PointerEventData eventData)
        {
            return m_Kind == ActionButtonKind.FireHold
                && m_HasFireLookPointer
                && eventData.pointerId == m_FireLookPointerId;
        }

        /// <summary>Identidade completa do dedo do tiro num evento de
        /// continuação/fim (BeginDrag/Drag/EndDrag/Up): botão esquerdo
        /// e, havendo watch p/ o pointerId, mesmo dispositivo e mesma
        /// natureza/touchId do Down (espelho da CameraDragArea).
        /// pointerId sozinho não basta: o do mouse é -1 p/ todo botão
        /// e pode colidir entre dispositivos — sem isto, Up/EndDrag
        /// direito soltava o tiro/soco esquerdo ainda abaixado,
        /// BeginDrag direito rearmava o primeiro evento (salto de
        /// câmera no delta seguinte) e Drag estranho somava giro.
        /// Sem watch (resíduo já esquecido ou evento sintético) só o
        /// botão filtra: o caminho idempotente de limpeza de resíduo
        /// do ReleasePointer continua valendo, e quem encerra um dedo
        /// legítimo com Up perdido é o PollFirePointers — filtrar o
        /// estranho nunca prende o pointer dono.</summary>
        private bool IsFirePointerEvent(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return false;
            if (!m_FirePointerWatches.TryGetValue(eventData.pointerId,
                    out FirePointerWatch watch))
                return true;
            if (eventData is ExtendedPointerEventData extended)
            {
                if (watch.Device != null && extended.device != null &&
                    extended.device != watch.Device)
                    return false;
                if (watch.IsTouch &&
                    extended.pointerType != UIPointerType.Touch)
                    return false;
                if (watch.HasTouchId &&
                    extended.touchId != watch.TouchId)
                    return false;
                if (!watch.IsTouch && watch.Device != null &&
                    extended.pointerType == UIPointerType.Touch)
                    return false;
            }
            return true;
        }

        /// <summary>Gesto do tiro proibido AGORA: menu/pause aberto,
        /// morto/sem jogador local ou HUD inoperável (ver
        /// IsHudOperable). Consultado em BeginDrag/Drag/Update p/ o
        /// corte não depender da ordem dos Updates de quem zera
        /// FireHeld/CanvasGroup (HudBootstrap/ActionButtonsStateGuard
        /// continuam como rede; isto só antecipa p/ o mesmo evento/
        /// quadro). Mochila/personalização não entram: jogo em
        /// Playing e HUD operável — quem corta ali é o FireHeld
        /// zerado por elas, no caminho já existente.</summary>
        private bool IsFireGestureBlocked()
        {
            return !GameManager.IsGameplayInputAllowed
                || ActionButtonsStateGuard.LocalPlayerDeadOrAbsent
                || !IsHudOperable();
        }

        /// <summary>HUD operável = nenhum CanvasGroup ancestral (do
        /// próprio botão até a raiz) com interactable ou
        /// blocksRaycasts desligado, respeitando ignoreParentGroups
        /// (grupo que ignora os pais encerra a subida). Ler TODOS os
        /// ancestrais, e não só o mais próximo: o grupo do elemento
        /// (opacidade da personalização) espelha a raiz com atraso
        /// possível, e cachear um grupo só prendia a leitura num
        /// ancestral que pode nem ser mais o relevante após
        /// reparent/rebuild. Sem alocação: sobe a hierarquia com
        /// GetComponent por nível (profundidade curta; só roda com
        /// dedo pressionado ou em evento de drag do tiro).</summary>
        private bool IsHudOperable()
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null)
                    continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups)
                    break;
            }
            return true;
        }

        /// <summary>Libera a posse do giro de qualquer dedo rastreado
        /// deste botão, incluindo o id do dedo do giro mesmo se ele já
        /// não estiver nas posições (resíduo). Idempotente: ReleaseLook
        /// só solta se o dono for exatamente aquele fonte+pointer, então
        /// chamar sem posse ou com posse da área livre é no-op.</summary>
        private void ReleaseAllFireLookOwnership()
        {
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            foreach (int pointerId in m_FirePointerPositions.Keys)
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FireButton, pointerId);
            // Mesmo com m_HasFireLookPointer falso: id obsoleto de um
            // gesto anterior só libera se a posse ainda for dele
            // (resíduo); posse legítima atual está nas posições acima
            // ou é da área livre (fonte diferente, intocada).
            HudInputBridge.ReleaseLook(
                HudInputBridge.LookSource.FireButton, m_FireLookPointerId);
        }

        /// <summary>Remove um dedo do rastreio do giro; se era o dedo que
        /// girava a câmera e outro continua segurando o tiro, o outro
        /// assume o giro a partir da última posição conhecida (sem salto
        /// de câmera nem de disco).</summary>
        private void ReleaseFirePointer(int pointerId)
        {
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            m_FirePointerPositions.Remove(pointerId);
            m_FirePointerWatches.Remove(pointerId);
            // Libera a posse do giro deste dedo (se ele era o dono na
            // arbitragem com a área livre). O dedo promovido abaixo
            // reivindica de novo no próximo drag dele, se estiver livre
            // — sem transferência automática, p/ um dedo só segurando o
            // tiro não bloquear o olhar pela área livre.
            HudInputBridge.ReleaseLook(
                HudInputBridge.LookSource.FireButton, pointerId);
            if (!m_HasFireLookPointer || pointerId != m_FireLookPointerId)
                return;

            m_HasFireLookPointer = false;
            foreach (int remaining in m_ActivePointers)
            {
                if (!m_FirePointerPositions.TryGetValue(remaining, out Vector2 pos))
                    continue;
                m_HasFireLookPointer = true;
                m_FireLookPointerId = remaining;
                m_FireLookBasePosition = pos;
                m_FireLookFirstDragEvent = true;
                UpdateFireVisualOffset(pos, null);
                return;
            }
            ResetFireVisualOffset();
        }

        /// <summary>Disco visual acompanha o dedo do giro com deslocamento
        /// curto limitado (feedback de joystick); a área de toque e o
        /// layout salvo não se movem.</summary>
        private void UpdateFireVisualOffset(PointerEventData eventData)
        {
            UpdateFireVisualOffset(eventData.position, eventData.pressEventCamera);
        }

        private void UpdateFireVisualOffset(Vector2 screenPosition, Camera eventCamera)
        {
            if (m_Visual == null || !IsFinite(screenPosition))
                return;
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rt, screenPosition, eventCamera, out Vector2 local))
                return;
            float maxOffset = rt.rect.width * FireVisualDragFraction;
            m_Visual.anchoredPosition = Vector2.ClampMagnitude(local, maxOffset);
        }

        private void ResetFireVisualOffset()
        {
            if (m_Visual != null)
                m_Visual.anchoredPosition = Vector2.zero;
        }

        /// <summary>Solta o estado "segurar" deste botão (correr/agachar são
        /// alternados: soltar o dedo não desliga nenhum dos dois).</summary>
        private void ReleaseHold()
        {
            if (m_Kind == ActionButtonKind.FireHold)
                HudInputBridge.FireHeld = false;
        }

        /// <summary>Resíduo do gesto do tiro sem (ou além do) dedo
        /// ativo: posição/watch/posse local, hold ligado (inclui a
        /// trava do soco sem dedo), posse do giro na ponte ou disco
        /// deslocado.</summary>
        private bool HasFireResidue()
        {
            return m_FirePointerPositions.Count > 0 ||
                m_FirePointerWatches.Count > 0 ||
                m_HasFireLookPointer ||
                HudInputBridge.FireHeld ||
                HudInputBridge.LookOwner == HudInputBridge.LookSource.FireButton ||
                (m_Visual != null && m_Visual.anchoredPosition != Vector2.zero);
        }

        /// <summary>
        /// Segurança: se o toque terminar sem PointerUp (HUD ocultado, app em
        /// segundo plano, botão desativado), não deixar atirar travado.
        /// </summary>
        private void ForceRelease()
        {
            bool isFire = m_Kind == ActionButtonKind.FireHold;
            // Sem retorno cedo por lista vazia: resíduo sem dedo ativo
            // (posição/watch/posse do giro/disco deslocado/FireHeld
            // ligado) também precisa limpar — era o caminho em que um
            // fim de gesto fora de ordem vazava posse/hold p/ sempre.
            // Sem dedo E sem resíduo continua no-op: ForceRelease roda
            // em cena/foco/disable de todos os botões e não pode apagar
            // estado alheio (ex.: FireHeld injetado por teste) fora de
            // um resíduo de verdade deste botão.
            bool hadResidue = isFire && HasFireResidue();
            if (m_ActivePointers.Count == 0 && !hadResidue)
                return;
            m_ActivePointers.Clear();
            if (isFire)
            {
                // Encerra também o giro do botão de tiro-joystick: dedo
                // que continua fisicamente abaixado não gira nem atira
                // até levantar e tocar de novo (sem novo PointerDown p/
                // dedo já abaixado). Libera a posse de qualquer dedo
                // rastreado e do id do giro (só o dono na arbitragem é
                // afetado; os demais são no-op) — posse vazada
                // bloquearia o giro pela área livre para sempre.
                ReleaseAllFireLookOwnership();
                m_FirePointerPositions.Clear();
                m_FirePointerWatches.Clear();
                m_HasFireLookPointer = false;
                ResetFireVisualOffset();
            }
            ReleaseHold();
            RefreshVisual();
        }

        private void OnEnable()
        {
            // Troca de cena: o EventSystem da cena antiga é destruído com o
            // estado dos ponteiros — o PointerUp de um dedo ainda abaixado
            // nunca chega, e o HUD (DontDestroyOnLoad) pode continuar
            // interativo na cena nova se já houver jogador local. Sem isto,
            // atirar ficava ligado para sempre. Soltar nos dois
            // eventos (unload da antiga e load da nova) é idempotente.
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ForceRelease();
        private void OnSceneUnloaded(Scene scene) => ForceRelease();

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            ForceRelease();
        }

        // Destruição com dedo abaixado (ex.: HUD reconstruído): o OnDisable
        // normalmente já soltou, mas não depender disso.
        private void OnDestroy() => ForceRelease();

        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) { ForceRelease(); CancelSprintOnPause(); } }
        private void OnApplicationPause(bool paused) { if (paused) { ForceRelease(); CancelSprintOnPause(); } }

        // App em segundo plano com o correr ligado: ao voltar, não retomar
        // corrida automática sem o jogador pedir de novo.
        private void CancelSprintOnPause()
        {
            if (m_Kind == ActionButtonKind.SprintToggle)
                HudInputBridge.SprintHeld = false;
        }

        /// <summary>
        /// Watchdog do dedo real, por pointer do tiro (espelho do
        /// CameraDragArea.PollActivePointer, multitoque): lê o
        /// dispositivo de cada dedo rastreado a cada frame. Solta só
        /// aquele dedo (ReleasePointer, como num PointerUp limpo — o
        /// segundo dedo é promovido sem salto e o tiro continua) se o
        /// touchId sumiu da lista do Touchscreen ou está
        /// Ended/Canceled/None, ou se o botão do mouse/ponta da caneta
        /// já não está pressionado: o dedo levantou/foi cancelado e o
        /// PointerUp se perdeu. Dedo válido PARADO (Stationary, ou
        /// Moved sem delta de drag) nunca solta: sem timeout, só
        /// existência/fase — segurar o tiro parado é gesto legítimo.
        /// NÃO sintetiza delta de look (o giro é por evento de drag;
        /// sintetizar mudaria a sensibilidade e duplicaria delta): só
        /// atualiza a posição rastreada do dedo vivo, p/ a base da
        /// promoção não ficar velha se ele se mexeu abaixo do limiar
        /// de drag. Sem dispositivo conhecido (evento não estendido,
        /// ex.: teste sintético) ou sem Touchscreen p/ conferir, mantém
        /// só-eventos — nunca soltar por não conseguir conferir. A
        /// confirmação em 2 frames seguidos (DeadPollCount) protege o
        /// último delta do soltar normal: nele, o EventSystem entrega
        /// o último drag + PointerUp ainda neste frame (ordem Update x
        /// EventSystem não é garantida); com o PointerUp perdido, o
        /// custo é 1 frame a mais de tiro/posse.
        /// </summary>
        private void PollFirePointers()
        {
            if (m_Kind != ActionButtonKind.FireHold ||
                m_FirePointerWatches.Count == 0)
                return;
            m_PollScratch.Clear();
            foreach (int pointerId in m_FirePointerWatches.Keys)
                m_PollScratch.Add(pointerId);

            foreach (int pointerId in m_PollScratch)
            {
                if (!m_FirePointerWatches.TryGetValue(pointerId,
                        out FirePointerWatch watch))
                    continue; // já solto nesta passada
                if (!m_ActivePointers.Contains(pointerId))
                {
                    // Watch sem dedo ativo é resíduo: limpar como um
                    // Up tardio (posição/posse/promovido inclusos),
                    // avisando o gate do soco pelo mesmo motivo do
                    // soltar por poll abaixo.
                    ReleasePointer(pointerId, notifyPunchGate: true);
                    continue;
                }

                bool alive;
                Vector2 position;
                if (watch.HasTouchId)
                {
                    var touchscreen =
                        watch.Device as Touchscreen ?? Touchscreen.current;
                    if (touchscreen == null)
                        continue; // sem como conferir: só-eventos
                    alive = false;
                    position = Vector2.zero;
                    var touches = touchscreen.touches;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var touch = touches[i];
                        if (touch.touchId.ReadValue() != watch.TouchId)
                            continue;
                        UnityEngine.InputSystem.TouchPhase phase =
                            touch.phase.ReadValue();
                        if (phase != UnityEngine.InputSystem.TouchPhase.Ended &&
                            phase != UnityEngine.InputSystem.TouchPhase.Canceled &&
                            phase != UnityEngine.InputSystem.TouchPhase.None)
                        {
                            alive = true; // Began/Moved/Stationary
                            position = touch.position.ReadValue();
                        }
                        break;
                    }
                    // Não achou o touchId: dedo soltou/foi cancelado e o
                    // slot foi reciclado — PointerUp perdido (alive
                    // continua falso).
                }
                else if (watch.Device is Mouse mouse)
                {
                    alive = watch.Button == PointerEventData.InputButton.Right
                        ? mouse.rightButton.isPressed
                        : watch.Button == PointerEventData.InputButton.Middle
                            ? mouse.middleButton.isPressed
                            : mouse.leftButton.isPressed;
                    position = mouse.position.ReadValue();
                }
                else if (watch.Device is Pen pen)
                {
                    alive = pen.tip.isPressed;
                    position = pen.position.ReadValue();
                }
                else
                {
                    continue; // sem dispositivo conhecido: só-eventos
                }
                if (alive)
                {
                    watch.DeadPollCount = 0;
                    m_FirePointerWatches[pointerId] = watch;
                    if (IsFinite(position) &&
                        m_FirePointerPositions.ContainsKey(pointerId))
                        m_FirePointerPositions[pointerId] = position;
                }
                else
                {
                    watch.DeadPollCount++;
                    m_FirePointerWatches[pointerId] = watch;
                    if (watch.DeadPollCount >= 2)
                        // Up perdido: avisar o gate do soco p/ a trava
                        // de 1 soco/toque sobreviver (ver ReleasePointer).
                        ReleasePointer(pointerId, notifyPunchGate: true);
                }
            }
        }

        private void Update()
        {
            // Menu/morte/HUD inoperável com resíduo mas SEM dedo (trava
            // do soco segurando FireHeld, posse/disco vazados): encerrar
            // já, sem depender da ordem do ActionButtonsStateGuard
            // zerar a ponte. Sem resíduo é só leitura de flags (a
            // subida de ancestrais de IsFireGestureBlocked só roda com
            // resíduo presente). Em jogo e sem resíduo, nada muda.
            if (m_Kind == ActionButtonKind.FireHold && !IsPressed &&
                HasFireResidue() && IsFireGestureBlocked())
            {
                ForceRelease();
                return;
            }

            if (IsPressed)
            {
                // Menu/morte com o dedo do tiro abaixado (mesmo parado,
                // sem OnDrag p/ disparar a guarda): encerra e esquece o
                // gesto já neste quadro, sem depender de quem zera
                // FireHeld/CanvasGroup primeiro. Os demais botões seguem
                // pelo caminho do CanvasGroup abaixo (toggle/postura
                // preservados, como antes).
                if (m_Kind == ActionButtonKind.FireHold &&
                    (!GameManager.IsGameplayInputAllowed ||
                     ActionButtonsStateGuard.LocalPlayerDeadOrAbsent))
                {
                    ForceRelease();
                    return;
                }

                // O HudBootstrap oculta/inopera o HUD via CanvasGroup
                // (sem jogador local ou menu aberto); nesse caso um
                // PointerUp pode nunca chegar. Todos os ancestrais, não
                // só o grupo mais próximo (ver IsHudOperable).
                if (!IsHudOperable())
                {
                    ForceRelease();
                    return;
                }

                // Sem EventSystem não há quem entregue o PointerUp (menu que
                // desativa o EventSystem com o HUD visível, transição de
                // cena): soltar em vez de prender o hold. Pressionado implica
                // que havia um EventSystem no PointerDown, então sumir é
                // sempre perda do toque, nunca estado normal.
                if (EventSystem.current == null)
                {
                    ForceRelease();
                    return;
                }

                // Dedo real de cada pointer do tiro: PointerUp perdido
                // não prende FireHeld/posse (ver PollFirePointers). Pode
                // soltar um ou todos os dedos; o que restar continua.
                PollFirePointers();

                // Reset externo do bridge (CoreInputHandler.OnNetworkDespawn
                // zera FireHeld na morte/despawn): o dedo continua rastreado
                // aqui, mas o hold já foi desligado lá. Sem sincronizar, o
                // botão ficava "pressionado" no visual e um segundo dedo não
                // reativava o hold (wasIdle falso). Soltar tudo: o próximo
                // toque fresco volta a funcionar. (O correr é alternado e
                // não entra aqui: reset externo só apaga o estado ativo,
                // sincronizado no visual abaixo.)
                if (IsPressed && m_Kind == ActionButtonKind.FireHold && !HudInputBridge.FireHeld)
                    ForceRelease();
            }

            // Reflete o estado agachado mesmo se ele mudar fora deste botão.
            if (m_Kind == ActionButtonKind.CrouchToggle &&
                m_LastCrouchState != HudInputBridge.CrouchToggled)
            {
                m_LastCrouchState = HudInputBridge.CrouchToggled;
                RefreshVisual();
            }

            // Idem correr: morte/cena/mochila/personalização/agachar podem
            // desligar SprintHeld fora daqui — o disco ativo tem que apagar
            // junto, senão mostra "correndo" parado.
            if (m_Kind == ActionButtonKind.SprintToggle &&
                m_LastSprintState != HudInputBridge.SprintHeld)
            {
                m_LastSprintState = HudInputBridge.SprintHeld;
                RefreshVisual();
            }

            // Idem exausto: stamina zerou/regenerou fora daqui (integração
            // publica SprintExhausted) — entrar/sair do pulso acompanha, e
            // enquanto exausto o pulso é reaplicado todo frame (único
            // botão, custo desprezível). unscaled: pulso de UI não congela
            // se o timeScale parar.
            if (m_Kind == ActionButtonKind.SprintToggle)
            {
                if (m_LastSprintExhausted != HudInputBridge.SprintExhausted)
                {
                    m_LastSprintExhausted = HudInputBridge.SprintExhausted;
                    RefreshVisual();
                }
                else if (HudInputBridge.SprintHeld && HudInputBridge.SprintExhausted
                    && !IsPressed)
                {
                    ApplyExhaustedPulse();
                }
            }
        }

        /// <summary>Fecha o quadro do tiro: menu/morte/HUD inoperável
        /// surgido depois do Update deste botão — ou Up/EndDrag tardio
        /// de dedo já esquecido pelo ForceRelease, em que o
        /// UnarmedPunchGate (despachado depois deste componente)
        /// re-ligou FireHeld pela trava do soco — encerra dedo,
        /// resíduo e hold ainda neste quadro, antes de a integração
        /// amostrar uma borda de subida fantasma no quadro seguinte.
        /// Sem bloqueio ou sem dedo/resíduo é no-op (ForceRelease sem
        /// resíduo já era); em jogo, segurar/arrastar e a trava de
        /// 1 soco por toque seguem intactos.</summary>
        private void LateUpdate()
        {
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            if ((IsPressed || HasFireResidue()) && IsFireGestureBlocked())
                ForceRelease();
        }

        /// <summary>Respiração do disco exausto: alfa do fundo/ícone e
        /// escala oscilam juntos, sempre apagados vs. desligado/correndo.
        /// Só chamado exausto e sem dedo (pressionado tem feedback próprio
        /// e tocar o botão já desliga o toggle).</summary>
        private void ApplyExhaustedPulse()
        {
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            float phase = 0.5f + 0.5f * Mathf.Sin(
                Time.unscaledTime * (2f * Mathf.PI / ExhaustedPulsePeriodSeconds));
            m_Background.color = new Color(1f, 1f, 1f, Mathf.Lerp(
                ExhaustedBackgroundAlphaMin, ExhaustedBackgroundAlphaMax, phase));
            m_Icon.color = new Color(1f, 1f, 1f, Mathf.Lerp(
                ExhaustedIconAlphaMin, ExhaustedIconAlphaMax, phase));
            float scale = Mathf.Lerp(ExhaustedScaleMin, 1f, phase);
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>Feedback discreto: escurece e encolhe levemente ao pressionar, sem brilho.</summary>
        private void RefreshVisual()
        {
            // Pode ser chamado do OnDestroy/ForceRelease com os filhos já
            // destruídos (ordem de destruição não é garantida).
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            bool pressed = IsPressed;
            bool crouchActive = m_Kind == ActionButtonKind.CrouchToggle && HudInputBridge.CrouchToggled;
            // Correr ligado E correndo de fato = mesmo disco claro do
            // agachar ativo: estado alternado legível de relance. Ligado
            // mas exausto (SprintExhausted) NÃO acende: disco normal
            // apagado pulsante (ApplyExhaustedPulse) — ver cabeçalho.
            // Exigir SprintHeld aqui também torna flag velha inofensiva
            // após resets que só desligam o toggle.
            bool sprintActive = m_Kind == ActionButtonKind.SprintToggle && HudInputBridge.SprintHeld;
            bool sprintExhausted = sprintActive && HudInputBridge.SprintExhausted;
            bool stateActive = crouchActive || (sprintActive && !sprintExhausted);

            m_Background.sprite = stateActive ? BackgroundActive : BackgroundNormal;
            if (sprintExhausted && !pressed)
            {
                // Valor inicial do pulso já neste frame (sem um frame
                // aceso na transição); o Update reaplica todo frame.
                ApplyExhaustedPulse();
                return;
            }
            m_Background.color = pressed
                ? new Color(0.72f, 0.72f, 0.72f, 1f)
                : Color.white;
            m_Icon.color = new Color(1f, 1f, 1f,
                pressed ? 0.85f : (stateActive ? 1f : 0.95f));
            float scale = pressed ? 0.94f : 1f;
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
