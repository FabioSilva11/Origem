using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Frente 5 — Joystick virtual (canto inferior esquerdo).
    ///
    /// Referência (1672×941): centro ~(215, 745) a partir do topo, diâmetro ~210 px
    /// (12,5% da largura). Convertido para âncora em fração de tela dentro da área
    /// segura: x = 215/1672 ≈ 0,1286; y (de baixo) = (941-745)/941 ≈ 0,2083.
    /// Tamanhos em px de referência — o CanvasScaler (ScaleWithScreenSize) escala
    /// para qualquer resolução/proporção paisagem.
    ///
    /// Hierarquia:
    ///   Joystick (210×210, ancorado por fração de tela)
    ///     TouchArea (210×210, invisível, ÚNICO gráfico com raycast)
    ///     Base (210×210, cinza-escuro semitransparente, contorno fino)
    ///     ArrowUp/Right/Down/Left (setinhas geradas por código)
    ///     Knob (82×82, cinza claro, móvel)
    ///
    /// NÃO ROUBAR TOQUE (tiro/câmera): a captura é exatamente o círculo
    /// VISÍVEL da base (Ø210) — sem halo invisível ao redor. Antes a
    /// TouchArea tinha Ø290 e um anel de 40 px além da base capturava o
    /// dedo que mirava a câmera (ou um botão vizinho, com o joystick
    /// movido/ampliado na personalização). Agora, fora do círculo da base
    /// o raycast nem acerta a TouchArea (JoystickTouchImage filtra o
    /// quadrado para o círculo da base; o filtro do VirtualJoystick,
    /// raio 145, continua valendo em AND e não amplia nada) e o toque
    /// segue para o que estiver embaixo: área de câmera, botão de tiro
    /// ou outro controle. Os visuais (base/setinhas/knob) têm
    /// raycastTarget=false EXPLÍCITO: gráfico visual com raycast e sem
    /// handler engoliria o PointerDown de um segundo dedo e bloquearia
    /// câmera/tiro atrás dele.
    ///
    /// MULTITOQUE: o VirtualJoystick só obedece ao pointerId dono
    /// (primeiro dedo no círculo), mas isso sozinho NÃO bastava: o
    /// EventSystem atribui o PointerDown ao objeto do topo do raycast,
    /// então um segundo dedo caindo sobre a base ficava preso ao
    /// joystick (ignorado por ele) e nunca chegava ao botão de tiro /
    /// área de câmera embaixo (joystick movido/ampliado na
    /// personalização por cima deles). O JoystickTouchGuard fecha isso:
    /// enquanto há dono, o filtro da TouchArea devolve "não acertei" e
    /// o raycast do segundo dedo atravessa a base para o controle de
    /// baixo; o dono segue recebendo Drag/Up pela captura do
    /// EventSystem, que não depende de raycast. Dedos fora do círculo
    /// nunca chegam aqui — cada pointerId fica com o controle onde o
    /// PointerDown caiu (joystick, tiro e câmera ao mesmo tempo).
    ///
    /// MENU/MORTE: menu/pause e sem-jogador já desligam o grupo raiz
    /// (HudBootstrap) e o VirtualJoystick tem guarda própria de menu,
    /// mas MORRER não despawna o jogador: o HUD segue visível/operável
    /// e o joystick escrevia Move morto, com o latch sobrevivendo ao
    /// respawn se o dedo ficasse segurado. O guarda aplica o mesmo
    /// predicado do ActionButtonsStateGuard (menu OU sem jogador OU
    /// eliminado/sem vida) num CanvasGroup próprio da TouchArea:
    /// bloqueado, o raycast atravessa a base, o IsHudOperable do
    /// VirtualJoystick (que lê os grupos do próprio objeto p/ cima)
    /// solta e esquece o dono, e Move é zerado — reviver/fechar o
    /// menu com o dedo abaixado não retoma, exige toque novo. O
    /// ciclo morrer+renascer (ou trocar de jogador/sessão) INTEIRO
    /// entre dois Update escapava desse poll (bloqueado nunca era
    /// amostrado e o dedo segurado retomava o Move no respawn): o
    /// guarda também vigia HudLocalPlayer.Generation, que avança
    /// por evento a cada troca de identidade/LifeState, e com dono
    /// ativo trava a TouchArea até esse dedo levantar.
    /// </summary>
    [HudModule(50)]
    public sealed class JoystickModule : IHudModule
    {
        // Centro na referência, em fração de tela (y medido de baixo).
        private const float CenterAnchorX = 215f / 1672f;          // ≈ 0,1286
        private const float CenterAnchorY = (941f - 745f) / 941f;  // ≈ 0,2083

        private const float BaseDiameter = 210f;   // 12,5% da largura de referência
        private const float KnobDiameter = 82f;    // controle interno, como na referência
        // Toque = base visível, sem halo: capturar além do círculo desenhado
        // roubava dedo da câmera/botões vizinhos (ver resumo da classe).
        private const float TouchDiameter = BaseDiameter;
        private const float ArrowRadius = 80f;     // distância das setinhas ao centro
        private const float ArrowSize = 30f;

        public void Build(RectTransform root)
        {
            var center = new Vector2(0.5f, 0.5f);

            RectTransform container = HudTheme.RectAt(root, "Joystick",
                new Vector2(CenterAnchorX, CenterAnchorY), center,
                new Vector2(BaseDiameter, BaseDiameter), Vector2.zero);

            // Área de toque invisível do tamanho EXATO da base, atrás dos
            // visuais e único gráfico com raycast do joystick. O
            // JoystickTouchImage filtra o quadrado para o círculo da base
            // (cantos e qualquer ponto fora do desenho não capturam: o
            // toque atravessa para câmera/tiro embaixo).
            RectTransform touch = HudTheme.RectAt(container, "TouchArea",
                center, center, new Vector2(TouchDiameter, TouchDiameter), Vector2.zero);
            var touchImage = touch.gameObject.AddComponent<JoystickTouchImage>();
            touchImage.sprite = HudTheme.Circle;
            touchImage.color = Color.clear;
            touchImage.raycastTarget = true;
            touch.SetAsFirstSibling();

            // Grupo próprio SÓ da TouchArea (visuais são irmãos, não
            // filhos: alpha daqui não apaga a base). O guarda liga/
            // desliga interactable/blocksRaycasts dele em menu/morte;
            // ignoreParentGroups=false explícito p/ o grupo raiz do
            // HudBootstrap continuar valendo por cima. A personalização
            // espelha a raiz no grupo do CONTAINER (elemento), não
            // neste, então nada religa este grupo por fora.
            var touchGroup = touch.gameObject.AddComponent<CanvasGroup>();
            touchGroup.ignoreParentGroups = false;

            // Base circular semitransparente com contorno fino cinza-claro.
            // Só visual: raycastTarget=false explícito (não depender do
            // padrão do AddImage) para nunca engolir toque de outro dedo.
            RectTransform baseRect = HudTheme.RectAt(container, "Base",
                center, center, new Vector2(BaseDiameter, BaseDiameter), Vector2.zero);
            Image baseImage = HudTheme.AddImage(baseRect, JoystickSprites.Base, Color.white);
            baseImage.raycastTarget = false;

            // 4 setinhas de direção (chevrons gerados por código, girados).
            var arrowDirs = new[] { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
            var arrowNames = new[] { "ArrowUp", "ArrowRight", "ArrowDown", "ArrowLeft" };
            var arrows = new Image[arrowDirs.Length];
            for (int i = 0; i < arrowDirs.Length; i++)
            {
                Vector2 dir = arrowDirs[i];
                RectTransform arrowRect = HudTheme.RectAt(container, arrowNames[i],
                    center, center, new Vector2(ArrowSize, ArrowSize), dir * ArrowRadius);
                // O sprite do chevron aponta para cima; gira para a direção.
                float angle = -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                arrowRect.localRotation = Quaternion.Euler(0f, 0f, angle);
                arrows[i] = HudTheme.AddImage(arrowRect, JoystickSprites.Chevron,
                    VirtualJoystick.ArrowIdleColor);
                arrows[i].raycastTarget = false; // só visual, idem base
            }

            // Controle interno móvel (cinza claro, como na referência).
            RectTransform knob = HudTheme.RectAt(container, "Knob",
                center, center, new Vector2(KnobDiameter, KnobDiameter), Vector2.zero);
            Image knobImage = HudTheme.AddImage(knob, JoystickSprites.Knob, Color.white);
            knobImage.raycastTarget = false; // só visual, idem base

            // VirtualJoystick guarda o pointerId do primeiro dedo no
            // círculo e ignora os demais; o guarda, no mesmo objeto,
            // só observa esse dono p/ fazer o raycast atravessar a
            // base enquanto ele existe (segundo dedo vai p/ tiro/
            // câmera embaixo) e p/ bloquear a TouchArea em menu/morte.
            // Ele nunca escreve Move em jogo — só zera ao bloquear.
            var joystick = touch.gameObject.AddComponent<VirtualJoystick>();
            joystick.Initialize(knob, baseImage, knobImage, arrows, arrowDirs);
            var guard = touch.gameObject.AddComponent<JoystickTouchGuard>();
            guard.Initialize(joystick, touchImage, touchGroup);
        }
    }

    /// <summary>
    /// Gráfico invisível da TouchArea: só aceita raycast dentro do círculo
    /// da base visível (raio = metade da largura do rect, em px de
    /// referência — acompanha escala/tamanho da personalização porque o
    /// ponto é convertido para o espaço local). Fora do círculo o toque
    /// NÃO é capturado e segue para câmera/botão de tiro embaixo; os
    /// cantos do quadrado idem. Mesmo padrão do CircularHitImage dos
    /// botões de ação. O VirtualJoystick, no mesmo GameObject, também é
    /// ICanvasRaycastFilter (raio 145): os filtros valem em AND, então o
    /// raio efetivo é o menor — o da base (105) — e nada aqui amplia a
    /// captura além do desenho.
    /// </summary>
    public sealed class JoystickTouchImage : Image
    {
        /// <summary>True = raycast atravessa a base como se ela não
        /// estivesse ali (segundo dedo alcança tiro/câmera embaixo;
        /// em menu/morte nenhum toque novo captura o joystick). Quem
        /// manda é o JoystickTouchGuard. O raycast não carrega
        /// pointerId, então com dono ativo TODA consulta nova
        /// atravessa — o dono não precisa de raycast: Drag/Up chegam
        /// pela captura do EventSystem no PointerDown dele.</summary>
        public bool PassThrough { get; set; }

        /// <summary>Guarda dono desta TouchArea (ligado no
        /// Initialize dele; null antes/sem guarda). O filtro deste
        /// gráfico roda ANTES do CanvasGroup e do filtro do
        /// VirtualJoystick no mesmo raycast (ordem dos componentes
        /// no Graphic.Raycast do uGUI), então reamostrar o guarda
        /// aqui fecha a janela em que menu/morte/respawn mudava
        /// depois do LateUpdate e o PointerDown do frame seguinte
        /// era processado antes do Update do guarda: sem isto o
        /// raycast decidia com PassThrough/grupo velhos e o dedo
        /// legítimo caía em câmera/tiro embaixo (ou o dedo em
        /// menu/morte capturava a base) sem o OnPointerDown — que
        /// já reamostra — sequer ser chamado.</summary>
        internal JoystickTouchGuard Guard { get; set; }

        public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            // Reamostra bloqueio/geração/dono antes de responder:
            // reabrir/fechar o grupo e ligar/desligar PassThrough
            // aqui vale já p/ os filtros seguintes deste raycast.
            if (Guard != null) Guard.RefreshForRaycast();
            if (PassThrough) return false;
            RectTransform rt = rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rt, screenPoint, eventCamera, out Vector2 local))
                return false;
            // Elipse do rect (não ao pivô): continua certa mesmo se o
            // pivô deixar de ser o centro um dia e, se a personalização
            // esticar a base fora do quadrado, captura só o desenho —
            // usar só a largura capturaria fora do visual na vertical
            // (roubando câmera/tiro) quando a altura fosse menor.
            Vector2 offset = local - rt.rect.center;
            float halfWidth = rt.rect.width * 0.5f;
            float halfHeight = rt.rect.height * 0.5f;
            if (!(halfWidth > 0f) || !(halfHeight > 0f)) return false;
            float nx = offset.x / halfWidth;
            float ny = offset.y / halfHeight;
            return nx * nx + ny * ny <= 1f;
        }
    }

    /// <summary>
    /// Guarda de toque da base (mesmo GameObject do VirtualJoystick):
    ///
    /// 1. NÃO ROUBAR O SEGUNDO DEDO — observa o PointerDown que o
    ///    VirtualJoystick captura (mesmas condições dele: componente
    ///    ligado, botão esquerdo, fora de menu/morte) e guarda o
    ///    pointerId dono. Enquanto há dono, PassThrough faz o raycast
    ///    atravessar a base: um segundo dedo sobre ela cai no botão de
    ///    tiro / área de câmera embaixo (ou em nada, se não houver
    ///    nada — nunca fica preso ignorado no joystick). O dono segue
    ///    por captura do EventSystem (Drag/Up não usam raycast), e
    ///    tiro/câmera com os próprios pointerIds funcionam ao mesmo
    ///    tempo, inclusive arrastando o tiro p/ girar. Soltar (Up/End-
    ///    Drag, só do botão esquerdo — pointerId do mouse é -1 p/ todo
    ///    botão e o Up direito/meio não pode derrubar o dono esquerdo,
    ///    espelho do VirtualJoystick), perder o PointerUp (watchdog no
    ///    dispositivo real, idem — inclusive touchId reusado: Began
    ///    depois de toque estabelecido solta aqui também, senão o
    ///    VirtualJoystick soltava e este guarda mantinha a base
    ///    atravessável com o dedo novo do tiro sobre ela, sem mover
    ///    enquanto atira até ele levantar), trocar de cena ou perder
    ///    foco limpa o dono e a base volta a capturar o próximo dedo
    ///    (reset externo reamostra menu/morte e zera Move bloqueado/
    ///    com dono, sem esperar o próximo frame; destruir só este
    ///    guarda restaura PassThrough/grupo em vez de prendê-los).
    ///    Mochila/personalização desligam o VirtualJoystick (não este
    ///    guarda): sem dono registrado atrás do painel, nada atravessa
    ///    nem fica preso ao fechar; dono registrado ANTES do painel
    ///    abrir é esquecido no Update ao ver o joystick desativado
    ///    (item 4), idem.
    ///
    /// 2. MENU/MORTE — predicado igual ao do ActionButtonsStateGuard:
    ///    menu/pause (IsGameplayInputAllowed falso), sem jogador local
    ///    ou jogador eliminado/sem vida (max &gt; 0 p/ não tratar spawn
    ///    0/0 como morte; sem estado/vida legível falha aberta). Ao
    ///    bloquear: CanvasGroup da TouchArea desliga interactable/
    ///    blocksRaycasts (raycast atravessa E o IsHudOperable do
    ///    VirtualJoystick solta/esquece o dono no Update dele), o dono
    ///    daqui é esquecido e Move é zerado em todo Update/Down
    ///    bloqueado e em todo LateUpdate bloqueado (fecha a corrida
    ///    de 1 frame em que o poll do joystick reafirmaria o vetor
    ///    morto — inclusive quando o clear de dessincronia esquece o
    ///    dono antes do ramo bloqueado do mesmo Update). Desbloquear
    ///    (fechar menu/reviver) só religa o grupo: dedo segurado
    ///    através do bloqueio não retoma — o PointerDown dele já foi,
    ///    e Drag de quem não é dono é ignorado lá e aqui.
    ///
    /// 3. DONO OBSOLETO (morte/respawn/troca entre frames) — o poll
    ///    de IsBlockedNow não vê morrer+renascer inteiro entre dois
    ///    Update, nem despawn+spawn de outro jogador/sessão: sem
    ///    isto o VirtualJoystick seguia dono do dedo segurado e
    ///    reafirmava Move já renascido. HudLocalPlayer.Generation
    ///    avança por evento nessas trocas (inclusive mesmo objeto);
    ///    mudou com dono ativo, a TouchArea trava como no bloqueio
    ///    (grupo fechado faz o VirtualJoystick soltar/esquecer o
    ///    dedo, raycast atravessa p/ tiro/câmera, Move zerado em
    ///    LateUpdate) e SÓ destrava quando esse dedo levanta
    ///    (Up/EndDrag/watchdog) — toque novo, já na vida nova,
    ///    captura normal. Sem dono, a troca só zera Move uma vez
    ///    (latch não sobrevive ao respawn) e nunca trava a base:
    ///    sem pointerId conhecido não haveria como saber quando
    ///    destravar. Menu abrir+fechar entre frames não tem token
    ///    equivalente e segue só pelo poll (menu persiste frames).
    ///
    /// 4. DONO ESPELHADO, SEM DESSINCRONIZAR — a posse aqui é
    ///    pointerId+DISPOSITIVO, igual à do VirtualJoystick (todo
    ///    mouse é -1, toda caneta -2): Down/Drag/Up/EndDrag de outro
    ///    dispositivo com o mesmo pointerId não recaptura, não marca
    ///    estabelecido nem limpa o dono (senão o guarda soltava e o
    ///    item 3 ficava sem dono p/ travar no respawn, com o dedo
    ///    segurado retomando o Move). Dono COM device conhecido só
    ///    obedece a evento estendido do mesmo device (espelho
    ///    estrito de lá): evento legado/sintético sem device, com o
    ///    mesmo pointerId, não limpa nem recaptura aqui enquanto o
    ///    VirtualJoystick o ignora e segue dono. O watchdog espelha
    ///    o poll de lá nos detalhes que decidem soltar: touchId 0 é
    ///    toque (device Touchscreen, mesmo com pointerType
    ///    MouseOrPen — sem isto o poll caía em "device não
    ///    pollável" e o dono fantasma prendia PassThrough/trava de
    ///    dono obsoleto até um Up que podia nunca vir); o
    ///    Touchscreen exato é resolvido pelo pointerId, nunca
    ///    Touchscreen.current (dedo estranho com o mesmo touchId
    ///    em outra tela segurava/soltava o dono errado); slot
    ///    Ended/Canceled coexistindo com slot ativo do mesmo
    ///    touchId não solta na hora (quem decide é o ativo); Began
    ///    longe do press é dedo novo reusando o touchId após Up
    ///    perdido no mesmo frame e solta aqui também (senão a base
    ///    ficava atravessável enquanto esse dedo — ex.: tiro sobre
    ///    a base — ficasse abaixado, com o VirtualJoystick já sem
    ///    dono); reuso que pula o Began (slot já Moved/Stationary
    ///    num hitch) é barrado pela identidade carimbada na
    ///    primeira adoção (startTime exato + startPosition a
    ///    ≤24 px, espelho de lá) — sem ela este guarda adotava o
    ///    dedo estranho como dono estabelecido e prendia
    ///    PassThrough com o VirtualJoystick já solto; mouse/
    ///    caneta idem pelo wasPressedThisFrame após posse
    ///    estabelecida (Up perdido + clique novo segurado, ex.:
    ///    tiro sobre a base — sem isto o dono fantasma prendia
    ///    PassThrough com o VirtualJoystick já solto, e o
    ///    estabelecido nem armava p/ eles no Drag); device
    ///    conhecido não pollável (não é
    ///    Touchscreen/Mouse/Pen) solta, igual lá. Captura também
    ///    exige o mesmo IsHudOperable de lá: grupo ancestral
    ///    fechado no Down = joystick não capturou, então o guarda
    ///    não registra dono fantasma atravessando a base até esse
    ///    dedo levantar. E se o VirtualJoystick for
    ///    desativado/destruído no meio do gesto (mochila/
    ///    personalização) ou o EventSystem sumir — caminhos em que
    ///    ELE solta e esquece o dedo — o dono daqui é esquecido no
    ///    Update: sem isto PassThrough ficava ligado com o dedo
    ///    abaixado e, ao fechar o painel, dedo novo sobre a base
    ///    caía em câmera/tiro e o joystick seguia morto até o dedo
    ///    velho levantar.
    ///
    /// 5. REAMOSTRAGEM NO RAYCAST — Down/Drag/Up/Update/LateUpdate
    ///    reamostram o bloqueio, mas quem decide se o Down existe
    ///    é o raycast, e ele lia PassThrough/grupo da última
    ///    amostra: fechar o menu/reviver depois do LateUpdate e
    ///    tocar com o EventSystem processando antes do Update
    ///    daqui perdia o dedo p/ câmera/tiro (idem menu/morte
    ///    novo capturando a base, e dono com Up perdido prendendo
    ///    PassThrough). O filtro da TouchArea roda antes do
    ///    CanvasGroup e do filtro do VirtualJoystick no mesmo
    ///    raycast, então RefreshForRaycast reamostra
    ///    bloqueio/geração/watchdog ali e a decisão já sai com o
    ///    estado novo. Grupo próprio fechado sem bloqueio/trava
    ///    (fechamento externo ou bloqueio velho) é dessincronia:
    ///    o VirtualJoystick solta ao ver IsHudOperable falso, e
    ///    Down/Drag/raycast esquecem o dono daqui sem zerar Move
    ///    (sem borda falsa p/ cancelar a corrida) — e
    ///    Update/LateUpdate idem, antes de reabrir o grupo: eram
    ///    os únicos que reabriam mantendo o dono, apagando o
    ///    sinal e prendendo a base com dono só deste guarda.
    ///
    /// 6. POSSE ÚNICA DA TOUCHAREA — re-Initialize trocando a
    ///    TouchArea restaura a ligação velha só se ela ainda é
    ///    deste guarda, e roubar uma base que já tinha guarda
    ///    desliga o guarda anterior da ligação: dois guardas na
    ///    mesma imagem/grupo brigavam todo frame e desligar/
    ///    destruir o roubado reabria a base em menu/morte e
    ///    anulava o vínculo de reamostragem do raycast (item 5)
    ///    p/ sempre.
    /// </summary>
    public sealed class JoystickTouchGuard : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler
    {
        private VirtualJoystick m_Joystick;
        private JoystickTouchImage m_TouchImage;
        private CanvasGroup m_Group;
        private bool m_Initialized;

        private bool m_Blocked;
        // Token do spawn/vida amostrado (HudLocalPlayer.Generation):
        // mudou com dono ativo = dedo de outra vida/sessão (item 3).
        private int m_PlayerGeneration;
        // A amostra acima só prova fantasma se o guarda esteve
        // ligado desde ela: desligado, o VirtualJoystick pode ter
        // recapturado dedo já na vida nova sem este guarda ver o
        // Down, e zerar esse Move legítimo criaria a borda falsa
        // que cancela a corrida ao ele reafirmar o vetor.
        private bool m_GenerationSampleTrusted;
        // Dono obsoleto travando a TouchArea até levantar. Só vale
        // com m_HasOwner (quem destrava é o fim desse dedo); limpo
        // em ClearOwner e ao registrar dono novo.
        private bool m_StaleOwnerBlock;
        private bool m_HasOwner;
        private int m_OwnerPointerId;
        private int m_OwnerTouchId;      // touchId real (pode ser 0)
        private bool m_IsTouchPointer;   // dono é toque (touchId válido)
        // Poll/Drag já viu o dono estabelecido (toque Moved/
        // Stationary, botão/ponta segurado sem novo press, ou
        // OnDrag): um Began de toque — ou wasPressedThisFrame de
        // mouse/caneta — depois disso é dedo/clique NOVO reusando
        // a identidade após Up perdido, não o dono (espelho do
        // m_PollSawEstablishedPointer do VirtualJoystick — sem
        // isto os dois dessincronizavam e a base ficava
        // atravessável à toa).
        private bool m_PollSawEstablishedPointer;
        // Frame do PointerDown dono (espelho do m_PressFrame do
        // VirtualJoystick): Drag NO frame do press não prova toque
        // estabelecido — flick rápido já cruzando o limiar de drag
        // no Down marcava estabelecido aqui, mas não lá, e o poll
        // deste guarda no mesmo frame via o Began do próprio dono
        // como reuso de touchId: soltava o dono e zerava o Move
        // com o VirtualJoystick ainda dono, que reafirmava o vetor
        // no poll dele (parada de 1 frame + borda falsa na ponte).
        private int m_PressFrame = -1;
        private InputDevice m_OwnerDevice;
        // px de tela do PointerDown dono: Began no poll longe daqui
        // é dedo novo reusando o touchId (espelho do
        // m_PressScreenPosition do VirtualJoystick).
        private Vector2 m_PressScreenPosition;
        // Mesmo limiar do VirtualJoystick (24 px tolera jitter de
        // síntese do evento sem aceitar outro dedo em outro
        // controle).
        private const float BeganReuseMaxDistancePx = 24f;
        // Identidade do toque dono além do touchId, espelho dos
        // carimbos do VirtualJoystick (startPosition/startTime da
        // primeira adoção pelo poll): reuso de touchId que pula o
        // Began (hitch processa Began+Moved no mesmo update, ou o
        // dedo novo já chega Moved/Stationary) fazia o
        // VirtualJoystick soltar pela identidade, mas este guarda
        // — que só via touchId+fase — adotava o slot estranho como
        // dono estabelecido e mantinha PassThrough/trava de dono
        // obsoleto presos enquanto esse dedo (ex.: tiro sobre a
        // base) ficasse abaixado: mover, inclusive atirando,
        // morria até ele levantar. Só carimba finito (startTime
        // também > 0); sem carimbo vale o comportamento anterior
        // (Began/press), igual lá.
        private Vector2 m_OwnerTouchStartPosition;
        private bool m_OwnerTouchStartValid;
        private double m_OwnerTouchStartTime;
        private bool m_OwnerTouchStartTimeValid;

        public void Initialize(VirtualJoystick joystick,
            JoystickTouchImage touchImage, CanvasGroup group)
        {
            // Re-Initialize trocando a TouchArea: restaurar a
            // ligação VELHA antes de trocar as referências, senão o
            // PassThrough/grupo dela ficavam presos como estavam
            // (base atravessável p/ sempre = joystick morto p/
            // mover, inclusive atirando; ou grupo fechado em
            // menu/morte já passados) sem guarda nenhum p/ soltar —
            // mesmo reset do OnDisable/OnDestroy. Reabrir é seguro:
            // o filtro do VirtualJoystick atravessa sozinho com
            // dono, em menu e morto/sem jogador. Só restaura o que
            // ainda é DESTE guarda: se outro guarda já assumiu a
            // TouchArea velha (vínculo Guard dele), reabrir
            // PassThrough/grupo aqui derrubava a trava de
            // menu/morte/dono dele — a base voltava capturável
            // atrás do menu e o segundo dedo era roubado dela.
            JoystickTouchGuard oldClaimant = m_TouchImage != null
                ? m_TouchImage.Guard : null;
            bool oldClaimedByOther = oldClaimant != null
                && oldClaimant != this;
            if (m_TouchImage != null && m_TouchImage != touchImage
                && !oldClaimedByOther)
            {
                m_TouchImage.PassThrough = false;
                // Sem o vínculo, o raycast da TouchArea velha
                // reamostraria este guarda (já ligado à nova) e
                // mexeria no grupo/PassThrough errados.
                if (m_TouchImage.Guard == this)
                    m_TouchImage.Guard = null;
            }
            if (m_Group != null && m_Group != group
                && !(oldClaimedByOther
                    && oldClaimant.m_Group == m_Group))
            {
                m_Group.blocksRaycasts = true;
                m_Group.interactable = true;
            }
            bool moveLatchIsGhost = MoveLatchIsGhost();
            // Roubar a TouchArea de OUTRO guarda (re-Initialize
            // p/ uma base que já tinha guarda): só sobrescrever o
            // vínculo Guard deixava os dois ligados à mesma
            // imagem/grupo, brigando todo frame (Update de um
            // reabria o que o outro fechou em menu/morte/dono) —
            // e desligar/destruir o guarda roubado depois reabria
            // a base e anulava o vínculo Guard p/ sempre, sem
            // reamostragem no raycast até um re-Initialize dele:
            // fechar o menu/reviver e tocar antes do Update dele
            // perdia o dedo p/ câmera/tiro. Posse é de um guarda
            // só: o anterior é desligado da ligação (inerte:
            // Update/LateUpdate/reset/raycast já param sem
            // Initialize, Down para sem joystick, dono esquecido)
            // e o grupo dele, se não é o adotado aqui, reabre em
            // vez de ficar órfão fechado. Dono obsoleto travado
            // dele é latch de outra vida: zera abaixo junto do
            // fantasma próprio (o VirtualJoystick solta o
            // obsoleto sem reafirmar, sem borda p/ a corrida);
            // dono vivo dele não zera — o VirtualJoystick segue
            // dono do dedo e o filtro dele atravessa o segundo.
            JoystickTouchGuard previous = touchImage != null
                ? touchImage.Guard : null;
            if (previous != null && previous != this)
            {
                if (previous.m_HasOwner && previous.m_StaleOwnerBlock)
                    moveLatchIsGhost = true;
                if (previous.m_Group != null
                    && previous.m_Group != group)
                {
                    previous.m_Group.blocksRaycasts = true;
                    previous.m_Group.interactable = true;
                }
                previous.ClearOwner();
                previous.m_Joystick = null;
                previous.m_TouchImage = null;
                previous.m_Group = null;
                previous.m_Blocked = false;
                previous.m_GenerationSampleTrusted = false;
                previous.m_Initialized = false;
            }
            m_Joystick = joystick;
            m_TouchImage = touchImage;
            m_Group = group;
            m_Initialized = true;
            // Vínculo p/ a reamostragem no filtro de raycast
            // (JoystickTouchImage.Guard). TouchImage nula: sem
            // raycast p/ reamostrar, Update/LateUpdate seguem.
            if (m_TouchImage != null) m_TouchImage.Guard = this;
            // Dono da ligação velha é fantasma na nova (nascendo
            // bloqueado, o Update nem faria poll dele e PassThrough
            // prendia a base).
            ClearOwner();
            m_PlayerGeneration = HudLocalPlayer.Generation;
            m_GenerationSampleTrusted = isActiveAndEnabled;
            // Amostra própria (não só a do OnEnable, que não roda se
            // o objeto nasce inativo): construir o HUD já em menu/
            // morte nasce bloqueado e sem latch Move de sessão velha,
            // sem esperar o primeiro LateUpdate p/ zerar.
            m_Blocked = IsBlockedNow();
            // Fantasma de outra vida idem bloqueado: reabrir a base
            // sem zerar deixava o latch consumível até o poll do
            // VirtualJoystick soltar o dono obsoleto (ele não
            // reafirma, então zerar não cria borda p/ a corrida).
            if (m_Blocked || moveLatchIsGhost)
                HudInputBridge.Move = Vector2.zero;
            // Guarda desligado/inativo não tem Update p/ destravar:
            // inicializar já em menu/morte com ele desligado prendia
            // a base fechada/atravessável até religar (e o OnDisable
            // nem roda p/ restaurar, pois ele já estava desligado).
            // Mesmo reset do OnDisable: reabre e o OnEnable
            // reamostra/reaplica ao religar. O zero do Move acima
            // fica — latch morto não sobrevive ao reset.
            if (!isActiveAndEnabled) m_Blocked = false;
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneLoaded += OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            // Reamostra já no religar: o OnDisable reabriu o grupo de
            // propósito, e sem isto religar morto/em menu deixava a
            // TouchArea operável até o primeiro Update (o filtro do
            // VirtualJoystick cobria a captura, mas o IsHudOperable
            // dele lia grupo aberto). Antes do Initialize (AddComponent
            // dispara OnEnable) m_Group/m_TouchImage são null e
            // Apply/Refresh são no-op — o m_Blocked amostrado aqui é
            // o que o Initialize aplica. Dono não ressuscita: quem
            // limpou no OnDisable continua limpo, e o token novo não
            // trava dedo que este guarda nem registrou.
            m_Blocked = IsBlockedNow();
            m_PlayerGeneration = HudLocalPlayer.Generation;
            m_GenerationSampleTrusted = true;
            // Religar já bloqueado zera o latch no ato (o LateUpdate
            // também zera, mas religar depois da fase dele deixava
            // Move morto consumível até o frame seguinte). Só já
            // inicializado: antes do Initialize quem zera é ele, e
            // este guarda ainda não tem TouchArea p/ escrever na
            // ponte de outro HUD/sessão.
            if (m_Initialized && m_Blocked)
                HudInputBridge.Move = Vector2.zero;
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            // Nunca deixar base atravessável/bloqueada p/ sempre se
            // este guarda for desligado: restaura e o próximo Update
            // (ao religar) reaplica menu/morte se ainda valer. Mas
            // desligar JÁ em menu/morte zera o Move antes de reabrir
            // o grupo (predicado relido: a morte pode ter caído
            // depois do último Update) — sem guarda não há LateUpdate
            // p/ segurar o latch zerado. Vivo, não escreve: quem
            // manda é o VirtualJoystick, que segue dono do gesto.
            // Exceção: latch de outra vida (dono obsoleto travado
            // ou geração trocada desde a última amostra, ainda sem
            // Update p/ travar) — vivo na vida NOVA não é bloqueado,
            // e reabrir sem zerar deixava o fantasma consumível até
            // o poll do VirtualJoystick; ele solta o obsoleto sem
            // reafirmar, então o zero não vira borda da corrida.
            if (IsBlockedNow() || MoveLatchIsGhost())
                HudInputBridge.Move = Vector2.zero;
            m_GenerationSampleTrusted = false;
            ClearOwner();
            m_Blocked = false;
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void OnSceneChanged(Scene scene, LoadSceneMode mode)
            => OnExternalReset();

        private void OnSceneUnloaded(Scene scene) => OnExternalReset();

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) OnExternalReset();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) OnExternalReset();
        }

        // Cena/foco/pausa: o PointerUp pode se perder, então o dono é
        // esquecido (dedo segurado ao voltar não retoma). Reamostrar
        // bloqueio/token JÁ aqui: entrar em menu/morte pela troca de
        // cena não pode esperar o próximo Update/LateUpdate p/ fechar
        // a base e zerar o Move (o consumidor lia o latch morto por
        // um frame, e sem dono o poll nem limpava). Com dono, zerar
        // também vivo: o gesto foi esquecido e o VirtualJoystick
        // solta idem nesses eventos, sem reafirmar depois. Sem dono
        // e vivo não escreve — quem manda é o joystick.
        private void OnExternalReset()
        {
            // Sem Initialize não há TouchArea/grupo deste guarda:
            // inerte, sem escrever na ponte de outro HUD/sessão
            // (idem Update/LateUpdate).
            if (!m_Initialized) return;
            bool hadOwner = m_HasOwner;
            bool moveLatchIsGhost = MoveLatchIsGhost();
            ClearOwner();
            m_Blocked = IsBlockedNow();
            m_PlayerGeneration = HudLocalPlayer.Generation;
            m_GenerationSampleTrusted = isActiveAndEnabled;
            if (m_Blocked || hadOwner || moveLatchIsGhost)
                HudInputBridge.Move = Vector2.zero;
            // OnApplicationFocus/Pause chegam mesmo com o
            // componente DESATIVADO (GO ativo), e desativado não
            // há Update p/ destravar: fechar o grupo/PassThrough
            // aqui em menu/morte prendia a base fechada/
            // atravessável ao voltar do background, mesmo depois
            // de fechar o menu/reviver — joystick morto (nem
            // mover atirando) até religar o guarda. Mesmo reset
            // do OnDisable/Initialize desativado: reabre (o
            // filtro do VirtualJoystick atravessa sozinho em
            // menu/morte) e o OnEnable reamostra ao religar. O
            // zero do Move acima fica — latch morto não sobrevive.
            if (!isActiveAndEnabled) m_Blocked = false;
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            // Só este guarda destruído (TouchArea/VirtualJoystick
            // vivos): sem restaurar, PassThrough/grupo ficavam presos
            // como estavam — base atravessável p/ sempre (joystick
            // morto) ou fechada em menu/morte já passados. Reabrir é
            // seguro: o filtro de raycast do VirtualJoystick atravessa
            // sozinho com dono, em menu e morto/sem jogador, então o
            // segundo dedo segue livre p/ tiro/câmera. Move só zera
            // bloqueado (idem OnDisable): vivo com dono, o
            // VirtualJoystick segue dono e reafirmaria o vetor — o
            // zero intermediário viraria borda falsa na ponte e
            // cancelaria a corrida sem o dedo mexer. Latch de outra
            // vida (idem OnDisable) zera mesmo vivo na vida nova:
            // sem guarda não há LateUpdate p/ segurar o fantasma, e
            // o VirtualJoystick solta o obsoleto sem reafirmar.
            if (IsBlockedNow() || MoveLatchIsGhost())
                HudInputBridge.Move = Vector2.zero;
            ClearOwner();
            m_Blocked = false;
            ApplyBlocked();
            RefreshPassThrough();
            // TouchArea viva sem guarda: o filtro dela não pode
            // reamostrar um guarda destruído (fake-null já barraria,
            // mas o vínculo limpo não depende disso).
            if (m_TouchImage != null && m_TouchImage.Guard == this)
                m_TouchImage.Guard = null;
        }

        /// <summary>O latch Move é de outra vida/sessão? Dono
        /// obsoleto já travado, ou geração trocada desde a última
        /// amostra confiável (morte+respawn/troca entre frames,
        /// ainda sem Update p/ travar). Só com amostra confiável
        /// (guarda ligado desde ela): desligado no meio, um Down
        /// novo na vida nova captura no VirtualJoystick sem passar
        /// por aqui e o Move dele é legítimo — zerar criaria a
        /// borda falsa que cancela a corrida na reafirmação. Com
        /// amostra confiável, captura nova teria passado por este
        /// guarda e recarimbado a geração, então geração trocada
        /// só pode ser latch velho, que o VirtualJoystick solta
        /// sem reafirmar.</summary>
        private bool MoveLatchIsGhost()
        {
            return m_Initialized && m_GenerationSampleTrusted
                && ((m_HasOwner && m_StaleOwnerBlock)
                    || HudLocalPlayer.Generation != m_PlayerGeneration);
        }

        private static bool IsBlockedNow()
        {
            // Predicado único do HudLocalPlayer (sem jogador OU
            // eliminado OU vida conhecida zerada; max > 0 p/ spawn
            // 0/0 não virar morte), o mesmo do VirtualJoystick/
            // ActionButtonsStateGuard — não duplicar à mão aqui:
            // cópia manual divergia em silêncio se a tabela verdade
            // de lá mudasse, e lia Exists/State/GetHealth em três
            // Resolve separados em vez de um só.
            return !GameManager.IsGameplayInputAllowed
                || HudLocalPlayer.IsDeadOrAbsent;
        }

        private void Update()
        {
            // Sem Initialize (idem LateUpdate): sem joystick/grupo/
            // imagem p/ guardar e com o token de geração em 0, o
            // poll abaixo zeraria o Move de outro HUD/sessão e
            // amostaria bloqueio sem ter onde aplicar. Inerte até
            // o Initialize ligar as referências (o filtro do
            // VirtualJoystick cobre a base sozinho).
            if (!m_Initialized) return;
            // Dessincronia com o VirtualJoystick (item 4): ele solta
            // e esquece o dedo ao ser desativado/destruído (mochila/
            // personalização) e no Update dele se o EventSystem
            // sumir. Esquecer o dono aqui também, senão PassThrough
            // ficava ligado enquanto o dedo velho estivesse abaixado
            // e a base seguia atravessável (joystick morto, dedo novo
            // caindo em câmera/tiro) mesmo depois de fechar o painel.
            // Grupo ANCESTRAL fechado (raiz/painel) idem: o
            // VirtualJoystick solta o dono ao ver IsHudOperable falso
            // mesmo sem menu/morte e com o componente ligado — sem
            // limpar aqui, o dono fantasma mantinha PassThrough e a
            // base morta p/ dedo novo até o dedo velho levantar.
            // O grupo PRÓPRIO fica fora DESTE clear: fechado pela
            // trava de dono obsoleto, ele é justamente quem segura
            // o dedo velho (o fechamento externo sem trava é o
            // clear logo abaixo).
            bool joystickGone = m_Joystick == null
                || !m_Joystick.isActiveAndEnabled;
            if (m_HasOwner
                && (joystickGone
                    || EventSystem.current == null
                    || !IsAncestorHudOperable()))
            {
                bool moveLatchIsGhost = MoveLatchIsGhost();
                ClearOwner();
                // Zerar só onde ninguém reafirma atrás: joystick
                // desativado/destruído já soltou e zerou no
                // OnDisable/OnDestroy dele (o zero aqui cobre dono
                // só deste guarda), e menu/morte/fantasma de outra
                // vida o ramo bloqueado/geração abaixo também zera.
                // EventSystem sumido/ancestral fechado NÃO zera
                // aqui: quem solta e zera é o Update do
                // VirtualJoystick, e se a condição piscar e voltar
                // antes do Update dele (grupo espelho com atraso,
                // EventSystem recriado no mesmo frame) ele segue
                // dono e reafirma o mesmo vetor — o zero
                // intermediário viraria borda de subida na ponte e
                // cancelaria a corrida sem o dedo mexer (o setter
                // de Move cancela na borda acima de 0,20). Vivo e
                // em jogo, o latch de 1 frame atrás do ancestral
                // fechado é do VirtualJoystick p/ zerar ao soltar.
                if ((joystickGone || moveLatchIsGhost || IsBlockedNow())
                    && HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
            }
            // Grupo PRÓPRIO fechado com dono, sem trava de obsoleto,
            // sem bloqueio e sem troca de geração (idem
            // RefreshForRaycast/OnDrag): quem fechou foi fora daqui
            // e o VirtualJoystick solta/esquece o dedo ao ver
            // IsHudOperable falso no Update dele. Update/LateUpdate
            // eram os únicos caminhos que REABRIAM esse grupo (via
            // ApplyBlocked) mantendo o dono — e reabrir apagava o
            // sinal que o raycast/Drag usam p/ esquecer o dono, então
            // o dono só-do-guarda prendia PassThrough com o
            // VirtualJoystick já sem dono: dedo novo sobre a base
            // caía em câmera/tiro e mover (inclusive atirando) morria
            // até o dedo velho levantar. Esquece SEM zerar Move
            // (idem raycast/Drag): ou ele já soltou e zerou, ou roda
            // depois, lê o grupo reaberto, segue dono e reafirma —
            // zerar aqui viraria borda falsa cancelando a corrida.
            // Bloqueio/geração nova ficam fora: os ramos abaixo já
            // limpam, zeram e travam o obsoleto como antes.
            if (m_HasOwner && !m_StaleOwnerBlock && m_Group != null
                && (!m_Group.blocksRaycasts || !m_Group.interactable)
                && !IsBlockedNow()
                && HudLocalPlayer.Generation == m_PlayerGeneration)
                ClearOwner();
            // Troca de identidade/vida desde o último frame (item 3):
            // com dono ativo trava até o dedo levantar — fechar o
            // grupo faz o VirtualJoystick soltar/esquecer esse dedo
            // no Update dele, e o LateUpdate daqui zera o Move que o
            // poll dele reafirmar antes disso. Sem dono só zera o
            // latch uma vez. Bloqueado amostrado já limpa o dono na
            // transição abaixo, então aqui só trava fora de bloqueio.
            int generation = HudLocalPlayer.Generation;
            if (generation != m_PlayerGeneration)
            {
                m_PlayerGeneration = generation;
                if (m_HasOwner && !m_Blocked)
                    m_StaleOwnerBlock = true;
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
            }
            bool blocked = IsBlockedNow();
            if (blocked != m_Blocked)
            {
                m_Blocked = blocked;
                ApplyBlocked();
            }
            if (blocked)
            {
                // Esquece o dedo e zera já: o VirtualJoystick
                // solta o latch dele ao ver o grupo desligado,
                // mas a ordem dos Update não é garantida. Vale
                // também sem transição (dono que nasceu/sobreviveu
                // já bloqueado não tem poll p/ se limpar) e SEM
                // dono: o clear de dessincronia acima (ancestral
                // fechado em menu/morte) ou um poll anterior já
                // podem ter esquecido o dedo com o latch ainda
                // escrito — bloqueado, Move nunca sobrevive ao
                // Update, não só ao LateUpdate.
                if (m_HasOwner) ClearOwner();
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
            }
            else if (!blocked && m_HasOwner)
            {
                // Inclusive dono obsoleto travado: é o watchdog que
                // destrava a base quando o dedo levanta sem Up.
                PollOwner();
                if (!m_HasOwner && HudInputBridge.Move != Vector2.zero)
                {
                    // Watchdog provou que o dedo acabou (soltou sem
                    // Up, touchId reusado, device removido/não
                    // pollável): zera o latch já, sem depender da
                    // ordem dos Update — se o poll do VirtualJoystick
                    // já rodou neste frame com o dedo ainda abaixado
                    // (estado mudou entre os dois Update), o Move
                    // fantasma ficava consumível até o frame
                    // seguinte. Sem borda falsa p/ cancelar a
                    // corrida: em todos esses casos o VirtualJoystick
                    // também solta no poll dele e ninguém reafirma o
                    // vetor de um dedo que não existe mais. Era o
                    // único caminho de esquecer o dono que não
                    // zerava (dessincronia/bloqueio/Drag/reset já
                    // zeram; Up/EndDrag o VirtualJoystick zera no
                    // mesmo dispatch).
                    HudInputBridge.Move = Vector2.zero;
                }
            }
            // Todo frame (só escreve se mudou): destrava no frame em
            // que o dono obsoleto some e refecha o grupo se algo
            // externo o reabrir com menu/morte valendo.
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void LateUpdate()
        {
            if (!m_Initialized) return;
            // Menu/morte ou troca de vida podem cair DEPOIS do
            // Update daqui (outro Update do mesmo frame): reler o
            // predicado/token aqui, senão o latch Move sobrevivia
            // consumível até o frame seguinte com m_Blocked velho.
            // Entrar em bloqueio limpa o dono já. SAIR dele também
            // reamostra aqui: fechar o menu/reviver depois do
            // Update deixava grupo fechado/PassThrough ligado até
            // o Update seguinte, e um PointerDown legítimo nessa
            // janela (processado antes do Update daqui) caía no
            // m_Blocked velho — o VirtualJoystick não capturava
            // (IsHudOperable lia o grupo fechado) ou capturava e
            // este guarda zerava o Move dele: dedo morto até
            // levantar e tocar de novo. Reabrir aqui é seguro:
            // dono do bloqueio já foi esquecido (dedo segurado
            // através do menu/morte não retoma, Drag sem dono é
            // ignorado) e toque novo captura normal.
            bool blockedNow = IsBlockedNow();
            // Grupo próprio fechado por fora com dono, sem trava/
            // bloqueio/troca de geração: esquece o dono sem zerar
            // Move ANTES de qualquer ApplyBlocked daqui reabrir o
            // grupo e apagar o sinal (idem Update/raycast/Drag) —
            // senão o dono só-do-guarda prendia a base atravessável
            // com o VirtualJoystick já solto pelo IsHudOperable.
            if (!blockedNow && m_HasOwner && !m_StaleOwnerBlock
                && m_Group != null
                && (!m_Group.blocksRaycasts || !m_Group.interactable)
                && HudLocalPlayer.Generation == m_PlayerGeneration)
            {
                ClearOwner();
                // Reabre/desatravessa já: sem transição de bloqueio/
                // geração o resto do LateUpdate não reaplica, e a
                // base seguiria fechada/atravessável p/ o toque
                // legítimo antes do próximo Update (com o
                // VirtualJoystick ainda dono, o filtro dele segue
                // atravessando o segundo dedo).
                ApplyBlocked();
                RefreshPassThrough();
            }
            if (blockedNow && m_HasOwner) ClearOwner();
            if (blockedNow != m_Blocked)
            {
                m_Blocked = blockedNow;
                ApplyBlocked();
                RefreshPassThrough();
            }
            int generation = HudLocalPlayer.Generation;
            bool generationChanged = generation != m_PlayerGeneration;
            if (generationChanged)
            {
                m_PlayerGeneration = generation;
                if (m_HasOwner && !m_Blocked)
                    m_StaleOwnerBlock = true;
                ApplyBlocked();
                RefreshPassThrough();
            }
            // Bloqueado (menu/morte ou dono obsoleto), Move nunca
            // sobrevive ao frame: cobre o poll do VirtualJoystick
            // reafirmando antes de ele ver o grupo desligado (morte
            // com dedo segurado). Troca de geração idem mesmo sem
            // dono e já revivido (morte+respawn entre Update e
            // LateUpdate: atualizar o token sem zerar aposentava o
            // latch p/ sempre). Em jogo não escreve nada — quem
            // manda é o joystick.
            if ((m_Blocked || generationChanged
                    || (m_StaleOwnerBlock && m_HasOwner))
                && HudInputBridge.Move != Vector2.zero)
                HudInputBridge.Move = Vector2.zero;
        }

        /// <summary>Reamostragem no ato do raycast (chamada pelo
        /// filtro da TouchArea, que roda antes do CanvasGroup e do
        /// filtro do VirtualJoystick no mesmo raycast): o
        /// PointerDown só reamostra se o raycast acertar a base, e
        /// com bloqueio velho ele nem acertava — fechar o menu/
        /// reviver depois do LateUpdate e tocar no frame seguinte,
        /// com o EventSystem processando antes do Update daqui,
        /// perdia o dedo p/ câmera/tiro embaixo até levantar e
        /// tocar de novo (inclusive p/ mover atirando). Idem o
        /// sentido inverso (menu/morte depois do LateUpdate: base
        /// capturável até o Update) e a troca de geração/dono com
        /// Up perdido (watchdog aqui libera a base p/ este mesmo
        /// toque quando o VirtualJoystick já soltou no Update
        /// dele; se ele ainda é dono, o filtro dele atravessa
        /// este raycast e o próximo já captura). Mesmas regras de
        /// zero do Update/LateUpdate: bloqueado/fantasma/watchdog
        /// zeram (ninguém reafirma atrás), grupo próprio fechado
        /// por fora sem bloqueio/trava é dessincronia e só esquece
        /// o dono sem zerar (o VirtualJoystick ou já soltou e
        /// zerou, ou segue dono e reafirma — zerar aqui viraria
        /// borda falsa cancelando a corrida). Desligado/inativo/
        /// sem Initialize é inerte: o OnDisable já reabriu a base
        /// e fechar aqui prenderia sem Update p/ destravar.
        /// Custo por consulta: os mesmos Resolve O(1) que o filtro
        /// do VirtualJoystick já faz por raycast.</summary>
        internal void RefreshForRaycast()
        {
            if (!m_Initialized || !isActiveAndEnabled) return;
            bool blockedNow = IsBlockedNow();
            int generation = HudLocalPlayer.Generation;
            bool generationChanged = generation != m_PlayerGeneration;
            if (generationChanged) m_PlayerGeneration = generation;
            if (blockedNow)
            {
                m_Blocked = true;
                if (m_HasOwner) ClearOwner();
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            m_Blocked = false;
            if (generationChanged)
            {
                // Dono de outra vida trava até levantar (item 3);
                // sem dono, só o latch fantasma morre aqui.
                if (m_HasOwner) m_StaleOwnerBlock = true;
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
            }
            if (m_HasOwner && !m_StaleOwnerBlock && m_Group != null
                && (!m_Group.blocksRaycasts || !m_Group.interactable))
            {
                // Grupo próprio fechado sem bloqueio nem trava:
                // quem fechou foi fora daqui e o VirtualJoystick
                // solta o dono ao ver IsHudOperable falso — manter
                // o dono daqui prendia PassThrough com ele já sem
                // dono. Esquece sem zerar (ver resumo) e reabre.
                ClearOwner();
            }
            else if (m_HasOwner)
            {
                // Watchdog idem Update (inclusive dono obsoleto
                // travado: dedo que já levantou destrava a base
                // p/ este toque). Zero idem Update: dedo que não
                // existe mais ninguém reafirma.
                PollOwner();
                if (!m_HasOwner && HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
            }
            ApplyBlocked();
            RefreshPassThrough();
        }

        private void ApplyBlocked()
        {
            if (m_Group == null) return;
            bool operable = !m_Blocked
                && !(m_StaleOwnerBlock && m_HasOwner);
            if (m_Group.blocksRaycasts != operable)
                m_Group.blocksRaycasts = operable;
            if (m_Group.interactable != operable)
                m_Group.interactable = operable;
        }

        private void RefreshPassThrough()
        {
            if (m_TouchImage != null)
                m_TouchImage.PassThrough = m_Blocked || m_HasOwner;
        }

        // ------------------------------------------------------------------
        // Dono (pointerId): só observa, quem comanda é o VirtualJoystick
        // ------------------------------------------------------------------
        public void OnPointerDown(PointerEventData eventData)
        {
            // Mesmas condições de captura do VirtualJoystick: atrás de
            // mochila/personalização (desligado) ou em menu/morte o
            // toque não vira dono aqui nem lá. IsBlockedNow relido no
            // ato cobre a transição ainda não vista pelo Update.
            // isActiveAndEnabled (não enabled), idem lá; guarda
            // desativado é inerte (OnDisable já restaurou a base) —
            // sem isto ele registrava dono sem Update p/ o watchdog.
            if (!isActiveAndEnabled) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            // Grupo próprio fechado já na entrada deste dispatch
            // (bloqueio/trava velhos ou fechamento externo): se o
            // VirtualJoystick rodou antes neste mesmo Down, o
            // IsHudOperable dele leu o grupo fechado e ele NÃO
            // capturou — registrar dono aqui ao reabrir abaixo
            // criava dono só do guarda, com PassThrough prendendo
            // a base até esse dedo levantar. Com raycast normal a
            // reamostragem do filtro já reabriu antes do dispatch
            // e isto é falso; só dispatch direto/sem raycast cai
            // aqui. Não registrar é seguro nos dois ordens: se o
            // guarda rodou primeiro e o VirtualJoystick captura
            // depois, o filtro dele atravessa o segundo dedo e
            // menu/morte/geração ele mesmo barra (item 4).
            bool ownGroupClosedAtEntry = m_Group != null
                && (!m_Group.blocksRaycasts || !m_Group.interactable);
            if (m_Joystick == null || !m_Joystick.isActiveAndEnabled)
            {
                // O VirtualJoystick solta o dono em qualquer Down
                // esquerdo estando desativado: espelhar já aqui, sem
                // esperar o Update, senão o dono fantasma mantinha
                // PassThrough com o joystick já sem dono.
                if (m_HasOwner)
                {
                    ClearOwner();
                    // Gesto esquecido com o joystick fora de cena:
                    // o latch não pode sobreviver a ele (desativado/
                    // destruído o VirtualJoystick já zerou, mas dono
                    // só daqui — dessincronia — deixava Move escrito
                    // atrás do painel até algum reset externo).
                    if (HudInputBridge.Move != Vector2.zero)
                        HudInputBridge.Move = Vector2.zero;
                    ApplyBlocked();
                    RefreshPassThrough();
                }
                return;
            }
            if (m_HasOwner)
            {
                // Outro pointerId nem deveria chegar (raycast atravessa
                // com dono) — se chegar (dispatch direto), não rouba.
                // Mesmo id DO MESMO dispositivo = Up perdido/id
                // reusado: recaptura limpo, igual ao VirtualJoystick.
                // Mesmo id de outro dispositivo (segundo mouse -1 /
                // caneta -2) é segundo dedo: não derruba o dono.
                // ANTES do bloqueio, na ordem dele: Down reusado já
                // em menu/morte solta o dono velho lá; barrar aqui
                // primeiro deixava o fantasma até o próximo Update.
                if (eventData.pointerId != m_OwnerPointerId
                    || !IsOwnerDevice(eventData)) return;
                ClearOwner();
            }
            // Predicado relido no ato, nos DOIS sentidos — nunca o
            // m_Blocked velho: fechar o menu/reviver depois do
            // último Update/LateUpdate e tocar já no frame
            // seguinte (Down processado antes do Update daqui)
            // caía no bloqueio amostrado e matava a captura
            // legítima: grupo seguia fechado p/ o IsHudOperable
            // do VirtualJoystick neste mesmo dispatch, ou ele
            // capturava primeiro e este guarda zerava o Move
            // dele — joystick morto até levantar e tocar de novo
            // (inclusive p/ mover atirando). Desbloqueado agora,
            // carimba e reabre o grupo já, antes do teste de
            // operável abaixo; Move não é zerado nesse caminho
            // (pode ser o vetor que o VirtualJoystick acabou de
            // escrever p/ este dedo, e o latch fantasma de outra
            // vida o Update de geração zera se ele não capturou).
            m_Blocked = IsBlockedNow();
            if (m_Blocked)
            {
                // Bloqueio ainda não visto pelo Update: carimba já
                // p/ a base fechar/atravessar neste mesmo Down
                // (RefreshPassThrough lê m_Blocked, não o predicado)
                // e zera o latch no ato, igual ao Update bloqueado:
                // Down em menu/morte não pode deixar Move morto
                // consumível até o LateUpdate (o recapture acima pode
                // ter esquecido um dono só daqui, sem o Release do
                // VirtualJoystick p/ zerar por ele).
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            ApplyBlocked();
            // Mesmo IsHudOperable do VirtualJoystick (depois do
            // recapture, na ordem dele): grupo ancestral fechado no
            // Down, ele não capturou — registrar dono aqui deixava a
            // base atravessável até esse dedo levantar, mesmo com o
            // HUD reabrindo no meio (item 4). O recapture acima pode
            // ter limpado dono/trava de obsoleto: reaplica grupo/
            // PassThrough já, senão a TouchArea seguia fechada/
            // atravessável até o próximo Update mesmo sem dono.
            if (!IsHudOperable() || ownGroupClosedAtEntry)
            {
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            m_HasOwner = true;
            // Dono novo (inclusive recaptura de id reusado após Up
            // perdido, que é dedo novo de verdade): trava de dono
            // obsoleto não se aplica a ele, e o token é o da vida
            // em que ele capturou.
            m_StaleOwnerBlock = false;
            m_PlayerGeneration = HudLocalPlayer.Generation;
            m_OwnerPointerId = eventData.pointerId;
            m_PressFrame = Time.frameCount;
            m_PressScreenPosition = eventData.position;
            m_OwnerTouchId = 0;
            m_IsTouchPointer = false;
            m_PollSawEstablishedPointer = false;
            // Identidade do toque anterior nunca vaza p/ o dono
            // novo (espelho do VirtualJoystick no Down dele): o
            // carimbo nasce na primeira adoção pelo PollOwner.
            m_OwnerTouchStartValid = false;
            m_OwnerTouchStartTimeValid = false;
            m_OwnerDevice = null;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_OwnerDevice = extended.device;
                // Touchscreen é toque mesmo com touchId 0: o módulo
                // de UI só marca UIPointerType.Touch quando
                // touchId != 0 (touchId 0 cai em MouseOrPen com
                // device Touchscreen) e, sem isto, o watchdog não
                // armava p/ esse dono — Up perdido prendia
                // PassThrough e a trava de dono obsoleto p/ sempre
                // (espelho do VirtualJoystick, item 4).
                if (extended.pointerType == UIPointerType.Touch
                    || m_OwnerDevice is Touchscreen)
                {
                    m_IsTouchPointer = true;
                    m_OwnerTouchId = extended.touchId;
                    // Device nulo/não-Touchscreen: resolve o exato
                    // pelo pointerId p/ o watchdog armar (senão Up
                    // perdido virava fantasma só-por-eventos).
                    if (!(m_OwnerDevice is Touchscreen))
                    {
                        Touchscreen resolved = ResolveTouchscreen(
                            m_OwnerPointerId, m_OwnerTouchId);
                        if (resolved != null) m_OwnerDevice = resolved;
                    }
                }
            }
            // Na hora, ainda dentro do Process do EventSystem: o
            // raycast do próximo dedo já atravessa a base.
            RefreshPassThrough();
        }

        public void OnDrag(PointerEventData eventData)
        {
            // Só observa (quem move é o VirtualJoystick, mesmo objeto —
            // o alvo de drag já era esta TouchArea): Drag do dono em
            // frame posterior ao press prova toque estabelecido mesmo
            // antes do primeiro poll, fechando a janela de reuso de
            // touchId igual lá (no frame do press, não — ver fim do
            // método). Botão direito/meio
            // (pointerId -1 igual ao do dono esquerdo) não prova nada.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!m_HasOwner
                || eventData.pointerId != m_OwnerPointerId
                || !IsOwnerDevice(eventData)) return;
            // Espelho das soltas do OnDrag/Apply do VirtualJoystick
            // (menu/morte, joystick desativado, ancestral fechado):
            // ele esquece o dedo no ato do Drag, mas aqui o dono só
            // caía no próximo Update — menu/painel que abre e fecha
            // entre o Drag e o Update escapava do poll e o dono
            // fantasma mantinha PassThrough com o VirtualJoystick já
            // sem dono: dedo novo sobre a base caía em câmera/tiro e
            // o joystick seguia morto até o dedo velho levantar.
            // Ancestral (não o grupo próprio): a trava de dono
            // obsoleto segue segurando o dedo velho até ele levantar.
            // Move zerado idem Update bloqueado/dessincronia: o
            // VirtualJoystick já zerou ao soltar (ou zera no Drag
            // dele, mesmo dispatch) e ninguém reafirma atrás de
            // menu/morte/painel — sem borda falsa p/ cancelar a
            // corrida de um toque parado.
            // Bloqueio reamostrado nos dois sentidos (idem
            // OnPointerDown): m_Blocked velho de menu já fechado/
            // vida já revivida não pode manter o grupo fechado
            // p/ o Apply do VirtualJoystick neste dispatch.
            m_Blocked = IsBlockedNow();
            if (m_Joystick == null || !m_Joystick.isActiveAndEnabled
                || m_Blocked || !IsAncestorHudOperable())
            {
                // Carimba o bloqueio já (idem OnPointerDown): sem
                // isto, limpar o dono reabria a base em menu/morte
                // até o próximo Update e um dedo novo sobre ela
                // ficava preso aqui em vez de atravessar.
                ClearOwner();
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            // Troca de identidade/vida ainda não vista pelo
            // Update/LateUpdate/raycast (item 3): este era o único
            // caminho de evento sem reamostrar a geração — dedo da
            // vida anterior arrastando já renascido, com o Drag
            // processado antes do Update daqui, marcava
            // estabelecido e o Apply do VirtualJoystick neste
            // mesmo dispatch podia reafirmar Move na vida nova.
            // Trava como no Update: dono obsoleto fica até
            // levantar (grupo fechado faz o VirtualJoystick
            // soltar/esquecer o dedo), Move zerado já e sem
            // marcar estabelecido p/ um dedo que não é desta vida.
            if (HudLocalPlayer.Generation != m_PlayerGeneration)
            {
                m_PlayerGeneration = HudLocalPlayer.Generation;
                m_StaleOwnerBlock = true;
                if (HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = Vector2.zero;
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            // Grupo próprio fechado sem trava de dono obsoleto
            // (bloqueio velho já reamostrado p/ aberto acima, ou
            // fechamento externo): se o VirtualJoystick rodou
            // antes neste Drag, o Apply dele leu IsHudOperable
            // falso e soltou/esqueceu o dedo — manter o dono aqui
            // prendia PassThrough com ele já sem dono e a base
            // seguia morta p/ dedo novo até o velho levantar.
            // Esquece sem zerar Move (idem RefreshForRaycast: ele
            // já zerou ao soltar, ou roda depois, lê o grupo
            // reaberto e reafirma — zerar aqui viraria borda
            // falsa cancelando a corrida). Trava de obsoleto é a
            // exceção: grupo fechado é ela segurando o dedo velho.
            if (!m_StaleOwnerBlock && m_Group != null
                && (!m_Group.blocksRaycasts || !m_Group.interactable))
            {
                ClearOwner();
                ApplyBlocked();
                RefreshPassThrough();
                return;
            }
            // Reabre o grupo próprio se o bloqueio velho o tinha
            // fechado (trava de dono obsoleto continua fechando:
            // ApplyBlocked a respeita).
            ApplyBlocked();
            // Só Drag em frame POSTERIOR ao press prova estabelecido
            // (espelho do VirtualJoystick, p/ todo dispositivo): no
            // frame do Down o poll ainda vê Began/wasPressedThisFrame,
            // e marcar aqui fazia o PollOwner ler o press do próprio
            // dono como identidade reusada — soltava o dono e zerava
            // o Move com o VirtualJoystick ainda dono e reafirmando
            // o vetor atrás (ver m_PressFrame). Sem marcar mouse/
            // caneta, o anti-reuso do PollOwner nunca armava p/ eles
            // antes do primeiro poll sem novo press.
            if (Time.frameCount > m_PressFrame)
                m_PollSawEstablishedPointer = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Up do botão direito/meio (pointerId -1 igual ao do dono
            // esquerdo; o Down dele pode ter capturado esta TouchArea
            // antes do dono) não limpa o dono com o esquerdo abaixado
            // — senão PassThrough caía e o segundo dedo voltava a ser
            // roubado pela base. Espelho do VirtualJoystick.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            ReleaseOwnerFromEvent(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            ReleaseOwnerFromEvent(eventData);
        }

        // Fim do gesto dono (Up/EndDrag): reamostra o bloqueio
        // nos dois sentidos antes de reaplicar grupo/PassThrough
        // (idem Down/Drag). Sem isto, morrer/abrir o menu depois
        // do último Update e levantar o dedo antes do próximo
        // reabria a base com o m_Blocked velho (capturável em
        // menu/morte até o Update, só o filtro do VirtualJoystick
        // segurando) e fechar o menu/reviver mantinha a base
        // fechada/atravessável p/ o toque seguinte na mesma
        // janela. Move só zera bloqueado ou fantasma de outra
        // vida: vivo na mesma vida quem zera é o Release do
        // VirtualJoystick no mesmo dispatch, e zerar aqui um
        // vetor que ele ainda reafirmaria viraria borda falsa
        // cancelando a corrida.
        private void ReleaseOwnerFromEvent(PointerEventData eventData)
        {
            if (!m_HasOwner || eventData.pointerId != m_OwnerPointerId
                || !IsOwnerDevice(eventData)) return;
            bool moveLatchIsGhost = MoveLatchIsGhost();
            m_Blocked = IsBlockedNow();
            ClearOwner();
            if ((m_Blocked || moveLatchIsGhost)
                && HudInputBridge.Move != Vector2.zero)
                HudInputBridge.Move = Vector2.zero;
            ApplyBlocked();
            RefreshPassThrough();
        }

        /// <summary>Espelho estrito do IsOwnerDevice do
        /// VirtualJoystick: o evento veio do dispositivo dono?
        /// pointerId sozinho não basta (mouse -1 / caneta -2 p/
        /// qualquer um deles) — sem isto, Down/Up de um segundo
        /// mouse/caneta derrubava o dono daqui com o dedo/botão
        /// dono ainda abaixado e o item 3 ficava sem dono p/ travar
        /// no respawn. Dono COM device conhecido só obedece a
        /// evento estendido do mesmo device: evento sem device
        /// (legado/sintético, id compartilhado) não prova ser o
        /// dono — o VirtualJoystick o ignora e segue dono, então
        /// aceitar aqui soltava/recapturava o guarda sozinho e
        /// dessincronizava os dois (item 4). Só o dono capturado
        /// SEM device (legado puro) vale só pelo pointerId.</summary>
        private bool IsOwnerDevice(PointerEventData eventData)
        {
            if (m_OwnerDevice == null) return true;
            return eventData is ExtendedPointerEventData extended
                && extended.device != null
                && extended.device.deviceId == m_OwnerDevice.deviceId;
        }

        /// <summary>Touchscreen exato de um toque pelo pointerId
        /// (espelho do VirtualJoystick): (deviceId&lt;&lt;24)+touchId,
        /// exceto touchId 0, em que o pointerId é o próprio
        /// deviceId. Null se o device não existe (ainda) ou não é
        /// Touchscreen — aí o watchdog tenta de novo no próximo
        /// frame, sem adotar Touchscreen.current nem dedo
        /// estranho.</summary>
        private static Touchscreen ResolveTouchscreen(
            int pointerId, int touchId)
        {
            // & 0xFF: deviceId 128..255 deixa o pointerId negativo
            // e o >> aritmético sinal-estenderia p/ um id
            // inexistente.
            int deviceId = touchId != 0
                ? (pointerId >> 24) & 0xFF : pointerId;
            return UnityEngine.InputSystem.InputSystem
                .GetDeviceById(deviceId) as Touchscreen;
        }

        /// <summary>Espelho do IsHudOperable do VirtualJoystick,
        /// mas só dos ancestrais acima deste objeto: nenhum
        /// CanvasGroup ancestral (com ignoreParentGroups) com
        /// interactable/blocksRaycasts desligado. O grupo próprio
        /// fechado é a trava de dono obsoleto/bloqueio deste
        /// guarda, não dessincronia.</summary>
        private bool IsAncestorHudOperable()
        {
            // Grupo próprio ignorando os pais: ancestral fechado não
            // solta o VirtualJoystick, então também não limpa aqui.
            if (m_Group != null && m_Group.ignoreParentGroups) return true;
            for (Transform node = transform.parent; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null) continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        private bool IsHudOperable()
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null) continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        private void ClearOwner()
        {
            m_HasOwner = false;
            m_StaleOwnerBlock = false;
            m_OwnerTouchId = 0;
            m_IsTouchPointer = false;
            m_PollSawEstablishedPointer = false;
            m_PressFrame = -1;
            m_OwnerDevice = null;
            m_PressScreenPosition = Vector2.zero;
            m_OwnerTouchStartValid = false;
            m_OwnerTouchStartTimeValid = false;
        }

        private static bool IsFinite(Vector2 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x)
            && !float.IsNaN(v.y) && !float.IsInfinity(v.y);

        /// <summary>Watchdog do dono (espelho do PollActivePointer do
        /// VirtualJoystick, sem aplicar posição): se o dedo/botão já
        /// soltou e o PointerUp se perdeu, limpa o dono p/ a base não
        /// ficar atravessável p/ sempre. Sem dispositivo conhecido
        /// (evento não estendido), só por eventos.</summary>
        private void PollOwner()
        {
            if (m_IsTouchPointer)
            {
                var touchscreen = m_OwnerDevice as Touchscreen;
                if (touchscreen == null)
                {
                    // Device do Down era nulo/não-Touchscreen e a
                    // resolução pelo pointerId ainda não achou o
                    // exato: tenta de novo a cada poll. NÃO cair p/
                    // Touchscreen.current — ele adotaria qualquer
                    // dedo com o mesmo touchId em outra tela/
                    // dispositivo (dono segurado/solto pelo dedo
                    // errado, dessincronizado do VirtualJoystick).
                    // Não resolvendo, fica só por eventos, igual lá.
                    touchscreen = ResolveTouchscreen(
                        m_OwnerPointerId, m_OwnerTouchId);
                    if (touchscreen == null) return;
                    m_OwnerDevice = touchscreen;
                }
                // Dispositivo removido no meio do toque: o dedo não
                // existe mais — solta em vez de ler estado velho.
                if (!touchscreen.added)
                {
                    ClearOwner();
                    return;
                }
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_OwnerTouchId) continue;
                    UnityEngine.InputSystem.TouchPhase phase =
                        touch.phase.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.None)
                        continue; // slot inativo (touchId 0): não é o dono
                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended
                        || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        // Slot encerrado pode coexistir com o slot
                        // ativo do mesmo touchId (reuso no mesmo
                        // frame): segue procurando o ativo — as
                        // guardas de Began abaixo decidem se ele é o
                        // dono ou dedo novo. Soltar aqui, no primeiro
                        // Ended, largava o dono com o VirtualJoystick
                        // ainda dono do slot ativo (item 3 sem dono
                        // p/ travar no respawn). Sem slot ativo, cai
                        // no ClearOwner após o laço.
                        continue;
                    }
                    // Identidade além do touchId (espelho do
                    // VirtualJoystick): slot ativo com startTime
                    // válido diferente do carimbado, ou startPosition
                    // longe do carimbado, é dedo novo reusando o id —
                    // inclusive chegando já Moved/Stationary, quando
                    // a guarda de Began abaixo nunca vê a fase e,
                    // sem isto, este guarda adotava o estranho como
                    // estabelecido com o VirtualJoystick já sem dono
                    // (PassThrough preso = base morta p/ mover,
                    // inclusive atirando, até esse dedo levantar).
                    // Não solta de imediato: segue procurando o slot
                    // do dono (slots do mesmo id podem coexistir);
                    // sem ele, o ClearOwner após o laço esquece o
                    // dono neste mesmo poll. startTime 0/não-finito
                    // e startPosition não-finito não provam nada:
                    // candidato, como antes.
                    double touchStartTime = touch.startTime.ReadValue();
                    bool touchStartTimeUsable = touchStartTime > 0.0
                        && !double.IsNaN(touchStartTime)
                        && !double.IsInfinity(touchStartTime);
                    if (m_OwnerTouchStartTimeValid
                        && touchStartTimeUsable
                        && touchStartTime != m_OwnerTouchStartTime)
                        continue;
                    Vector2 touchStart = touch.startPosition.ReadValue();
                    if (m_OwnerTouchStartValid && IsFinite(touchStart)
                        && (touchStart - m_OwnerTouchStartPosition)
                            .sqrMagnitude
                            > BeganReuseMaxDistancePx
                              * BeganReuseMaxDistancePx)
                        continue;
                    if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                    {
                        // Began no mesmo frame do Down é o próprio dono;
                        // Began DEPOIS de estabelecido é dedo novo
                        // reusando o touchId após Up perdido (o
                        // VirtualJoystick já soltou lá): solta aqui
                        // também, senão PassThrough prendia a base
                        // atravessável enquanto esse dedo (ex.: tiro
                        // sobre a base) ficasse abaixado e mover
                        // enquanto atira morria até ele levantar.
                        if (m_PollSawEstablishedPointer)
                        {
                            ClearOwner();
                            return;
                        }
                        // Began ainda não estabelecido mas longe do
                        // press: Up perdido + dedo novo reusando o
                        // touchId dentro do mesmo frame (o Began do
                        // dono nasce na posição do press; o
                        // VirtualJoystick já soltou lá). Solta sem
                        // adotar. !(<=) também pega distância NaN:
                        // sem prova de ser o dono, solta.
                        if (!((touch.position.ReadValue()
                                - m_PressScreenPosition).sqrMagnitude
                            <= BeganReuseMaxDistancePx
                              * BeganReuseMaxDistancePx))
                        {
                            ClearOwner();
                            return;
                        }
                    }
                    else
                    {
                        m_PollSawEstablishedPointer = true;
                    }
                    // Primeira adoção: carimba a identidade do slot
                    // dono p/ o anti-reuso acima (espelho do
                    // VirtualJoystick; comparar com o carimbo, e não
                    // com o press, preserva flick legítimo cujo
                    // PointerDown só foi processado já deslocado do
                    // startPosition).
                    if (!m_OwnerTouchStartValid && IsFinite(touchStart))
                    {
                        m_OwnerTouchStartPosition = touchStart;
                        m_OwnerTouchStartValid = true;
                    }
                    if (!m_OwnerTouchStartTimeValid
                        && touchStartTimeUsable)
                    {
                        m_OwnerTouchStartTime = touchStartTime;
                        m_OwnerTouchStartTimeValid = true;
                    }
                    return;
                }
                // Nenhum slot ativo com o touchId (sumiu da lista ou
                // só restou Ended/Canceled): soltou e o Up se perdeu.
                ClearOwner();
                return;
            }

            if (m_OwnerDevice is Mouse mouse)
            {
                if (!mouse.added || !mouse.leftButton.isPressed)
                {
                    ClearOwner();
                    return;
                }
                // Anti-reuso (espelho do VirtualJoystick, idem o
                // Began do toque): botão pressionado DE NOVO depois
                // de posse estabelecida só acontece se ele soltou
                // no meio — Up perdido + clique novo (ex.: tiro
                // sobre a base) soltava lá, mas aqui o dono
                // fantasma mantinha PassThrough/trava de obsoleto
                // enquanto esse clique ficasse abaixado: dedo novo
                // sobre a base caía em câmera/tiro e mover
                // (inclusive atirando) morria até ele soltar. No
                // frame do press wasPressedThisFrame é o próprio
                // dono e a posse ainda não está estabelecida: não
                // solta, só arma o estabelecido quando o botão
                // segue segurado sem novo press.
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (m_PollSawEstablishedPointer) ClearOwner();
                }
                else
                {
                    m_PollSawEstablishedPointer = true;
                }
            }
            else if (m_OwnerDevice is Pen pen)
            {
                if (!pen.added || !pen.tip.isPressed)
                {
                    ClearOwner();
                    return;
                }
                // Mesmo anti-reuso do mouse, na ponta da caneta.
                if (pen.tip.wasPressedThisFrame)
                {
                    if (m_PollSawEstablishedPointer) ClearOwner();
                }
                else
                {
                    m_PollSawEstablishedPointer = true;
                }
            }
            else if (m_OwnerDevice != null)
            {
                // Device conhecido mas não pollável aqui (não é
                // Mouse/Pen, e toque já foi tratado acima): posse
                // não verificável — o VirtualJoystick solta no
                // poll dele, e sem soltar aqui PassThrough/trava
                // de dono obsoleto ficavam presos até um Up que
                // podia nunca vir. Um toque novo recaptura limpo.
                ClearOwner();
            }
            // Sem dispositivo conhecido: só por eventos, igual lá.
        }
    }
}
