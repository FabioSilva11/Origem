using Blocks.Gameplay.Core;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Customize;
using Origem.HudMobile.WeaponHud;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// Área de toque circular do botão de mira: só aceita o toque dentro do
    /// círculo (maior que o visual), sem roubar os cantos do quadrado — a
    /// área de arrastar a câmera continua livre ao redor do botão. Cópia
    /// local da mesma ideia do CircularHitImage da Frente 5
    /// (ActionButtons): cada frente é dona da sua pasta, sem dependência
    /// cruzada entre frentes.
    /// </summary>
    public sealed class AimCircularHitImage : Image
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
    /// FRENTE 4 — Botão de mira do HUD mobile (novo na fase 2; não existia).
    ///
    /// Visual: mesmo estilo dos botões de ação (Frente 5) — disco
    /// cinza-escuro semitransparente, contorno fino discreto, ícone branco
    /// de mira (anel + 4 traços + ponto, gerado por código), sem texto e sem
    /// neon. Ligado (mirando) usa a variante um passo mais clara do disco,
    /// a mesma leitura do agachar ativo; pressionado escurece e encolhe
    /// levemente, sem brilho.
    ///
    /// Posição/tamanho (px da referência 1672×941, y de cima): centro
    /// (1325, 700), disco visual Ø91 (igual ao pular; ~5,4% da largura,
    /// brief ~5%), área de toque circular Ø113 (visual + 22, como os demais
    /// botões). Fica no flanco esquerdo do conjunto de ações — à esquerda do
    /// atirar, acima do agachar, abaixo-esquerda do correr — alcançável pelo
    /// polegar direito sem tirar o esquerdo do joystick: toca para mirar e o
    /// mesmo polegar desliza para atirar/câmera. Conferido contra a
    /// geometria medida dos vizinhos (centros/toques da Frente 5): vãos
    /// entre círculos de TOQUE de ~27px (correr), ~14,5px (agachar, o
    /// menor), ~69px (atirar) e ~145px (pular) — nenhuma sobreposição,
    /// nenhum botão rouba toque do outro, e a faixa entre eles continua da
    /// câmera. Longe do inventário rápido (borda direita ~1077 na
    /// referência; vão horizontal de ~192px, e o toque do botão termina
    /// 184,5px acima da base contra 104px do topo do inventário — nem em
    /// x ele encosta) e do minimapa (topo-direita; o topo do toque fica a
    /// 297,5px da base).
    /// Ancorado no canto inferior direito da área segura (âncora 1,0,
    /// deslocamento em px de referência), igual aos botões de ação: o
    /// conjunto é rígido em qualquer proporção/notch, sem deformar.
    ///
    /// RESPONSIVIDADE auditada por cálculo (CanvasScaler do Core: ref
    /// 1672×941, match 0,5 ⇒ escala = sqrt((W/1672)·(H/941))): como mira e
    /// vizinhos são todos rígidos no mesmo canto da safe area, vãos e
    /// margens em px de canvas são os da referência em QUALQUER proporção
    /// — margem do toque à direita da safe area 290,5px, à base 184,5px
    /// (visual 301,5/195,5): o botão nunca sai da área segura, e notch/
    /// barra de gesto só deslocam o conjunto inteiro. O que muda é a
    /// escala e a posição relativa: 16:9 (1920×1080, canvas 1672×941)
    /// centro a 79,3%W/74,4%H, toque Ø130px de tela (6,8%W), visual Ø104
    /// (5,4%W); 19,5:9 (2340×1080, canvas 1846×852) 81,2%W/71,7%H, toque
    /// Ø143 (6,1%W), visual Ø115 (4,9%W); 20:9 (2400×1080, canvas
    /// 1870×841) 81,4%W/71,4%H, toque Ø145 (6,0%W), visual Ø117 (4,9%W);
    /// 4:3 (1600×1200, canvas 1448×1086) 76,0%W/77,8%H, toque Ø125
    /// (7,8%W), visual Ø101 (6,3%W) — no 4:3, o caso mais apertado, a
    /// borda esquerda do toque fica a 72,1%W, com ~87px de canvas até a
    /// borda direita do inventário (mais os 80,5px verticais acima dele).
    /// Toque físico nos celulares 19,5:9/20:9: Ø143–145px de tela ≈
    /// 9mm ≈ 57dp a ~405ppi, acima dos 48dp recomendados.
    ///
    /// PERSONALIZAÇÃO (Frente 7): o elemento tem nome/id estável
    /// <see cref="ElementId"/> = "AimButton", filho DIRETO do root do HUD,
    /// pivot central (0,5/0,5), tamanho = área de toque (Ø113) com os filhos
    /// "Visual" (Ø91) e "Icon" centrados — arrastar = mudar o
    /// anchoredPosition dele, redimensionar = mudar o localScale (ou o
    /// sizeDelta) dele, que escala toque+visual+ícone juntos. Este código
    /// NUNCA reaplica posição/tamanho em runtime, então o layout salvo pela
    /// Frente 7 não é sobrescrito. É o único elemento chamado "AimButton" na
    /// hierarquia do HUD.
    ///
    /// Lógica: toque ALTERNADO (toggle) — ver HudAimState para o porquê
    /// (polegar direito livre para atirar/câmera mirando). Só o primeiro
    /// dedo alterna; dedos extras sobre o botão não invertem de novo, e
    /// segurar nunca repete o toggle nem é exigido para continuar
    /// mirando (soltar não desliga). Entrar na mira cancela a corrida
    /// no ato e, enquanto mirando, este botão publica o espelho
    /// HudInputBridge.AimingHeld (PublishAimingMirror) para o correr
    /// não religar já mirando; sair da mira não religa a corrida.
    /// Multitoque: só o PRIMEIRO dedo vira dono do gesto (um único
    /// pointerId rastreado aqui); o EventSystem entrega os demais dedos
    /// a joystick de movimento/câmera/tiro-joystick normalmente —
    /// mirar + joystick + câmera + atirar ao mesmo tempo funciona, e o
    /// estado ligado não depende de dedo nenhum continuar pressionado.
    /// Segundo dedo sobre o botão NÃO alterna, NÃO é rastreado e NÃO
    /// entra em fila: quando o dono levanta, nada acontece por ele
    /// (sem ADS fantasma enfileirado) e ele também não bloqueia o
    /// próximo toque — alternar de novo exige um PointerDown novo já
    /// sem dono. Sem toque preso: soltar/cancelar/deslizar para fora
    /// só limpa o dono, e PointerUp perdido é detectado lendo o
    /// dispositivo real do dono (PollOwnerPointer, mesmo padrão do
    /// VirtualJoystick/tiro-joystick: touchId sumido/Ended/Canceled,
    /// mouse/caneta soltos), com poda síncrona no próximo PointerDown
    /// para um dono morto nunca engolir o toque seguinte. Morte
    /// comprovada é latched (m_OwnerProvenDeadLatch): dedo/botão que
    /// já soltou não "ressuscita" se o touchId for reusado por dedo
    /// estranho (ou o mouse reclicar em outro controle) entre o 1º e
    /// o 2º poll de confirmação — sem o latch o estranho parado era
    /// adotado como dono e bloqueava o próximo toque de mira como
    /// "segundo dedo" enquanto segurasse joystick/câmera. Slot
    /// Ended/Canceled coexistindo com slot ativo do mesmo touchId
    /// não mata o dono sozinho (quem decide é o slot ativo, com as
    /// guardas de Began/reuso) — e slot ATIVO duplicado do mesmo
    /// touchId também não decide pela ordem da lista: o poll varre
    /// todos, descarta os provados estrangeiros e só mata o dono
    /// se nenhum slot puder ser ele (estrangeiro na frente
    /// latchedava a morte do dono vivo e o segundo dedo alternava
    /// a mira por cima dele; estrangeiro plausível na frente era
    /// adotado como dono fantasma). Salto de posição incompatível com
    /// dedo contínuo (Up perdido + reuso do id dentro de um hitch,
    /// sem Ended/Began observáveis) também prova reuso. A identidade
    /// do toque dono (startTime/startPosition do TouchControl,
    /// carimbada já no PointerDown — mesmo padrão do
    /// VirtualJoystick/CameraDragArea) fecha o reuso que as guardas
    /// de fase/salto não viam: tap rápido com Up perdido + dedo
    /// estranho reusando o touchId PERTO do press (ex.: câmera logo
    /// fora do círculo), já Moved/Stationary no primeiro poll
    /// porque o hitch processou o Began dele sem o poll observar —
    /// sem o carimbo ele era adotado como dono estabelecido e
    /// bloqueava todo toque de mira enquanto segurasse a câmera;
    /// com ele, startTime válido diferente (ou startPosition longe
    /// do carimbado) é dedo novo e nunca vira dono sem PointerDown
    /// aqui. Mouse/caneta idem pelo wasPressedThisFrame fora do
    /// frame do Down (não só após posse estabelecida — poll no
    /// frame do Down via o press sem estabelecer e o reclick no
    /// hitch era adotado como dono): soltar (Up perdido) e
    /// reclicar em outro controle não ressuscita o dono. Toque sem
    /// poder mirar não vira dono nem enfileira, e perder o poder de
    /// mirar (menu/morte/punho/slot) encerra o gesto e desliga a mira
    /// no Update — e já no ato, se um PointerDown chegar nesse estado.
    ///
    /// Desligamento automático honesto: trocar para slot sem arma
    /// (HudInputBridge.SelectedSlot != 3 — kit/energético/granada e o
    /// punho desarmado, sentinela 4) ou desarmar para o punho no card
    /// (WeaponCardState.IsArmed falso, checado direto: o espelho
    /// SelectedSlot=4 é escrito por outra frente e pode atrasar um
    /// frame em relação ao SelectFist), ser
    /// eliminado/sem vida, ficar SEM jogador local (despawn/desconexão/
    /// fim de sessão sem descarregar a cena), abrir o menu/pause
    /// (GameManager.IsGameplayInputAllowed falso), abrir a mochila ou a
    /// personalização (checadas direto em CanAimNow — IsGameplayInputAllowed
    /// NÃO as cobre; elas só desativam este componente via enabled=false,
    /// o que NÃO bloqueia o IPointerDownHandler: o EventSystem entrega o
    /// PointerDown a Behaviour desativado, e a área do botão fica exposta
    /// fora do painel da mochila), ir para segundo plano (OnApplicationPause/
    /// perda de foco — mesma semântica de abrir menu/mochila: desliga e
    /// não religa ao voltar) ou descarregar a cena desliga a mira;
    /// desativar este botão também (sem botão, o jogador não teria como
    /// desligar). Toque atrás do menu, morto/sem jogador ou em slot sem
    /// arma não alterna a mira nem por um frame (o HUD segue tocável
    /// atrás do menu; a guarda do PointerDown é o mesmo predicado que o
    /// Update usa para desligar). Menu/punho/slot também cortam na
    /// BORDA (MenuStateChanged/WeaponCardState.Changed/ItemSlotTapped),
    /// e geração velha é purgada já no PointerDown/OnEnable: ciclo
    /// abre-e-fecha, punho-e-arma ou morte+respawn inteiro entre dois
    /// Updates não atravessa ligado nem faz o toque seguinte desligar
    /// em vez de ligar. Voltar para a arma, fechar o menu ou
    /// voltar do segundo plano NÃO religa sozinho: mirar é decisão do
    /// jogador, um toque.
    /// </summary>
    public sealed class AimButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>Nome/id estável do elemento na hierarquia (Frente 7: arrastar/redimensionar).</summary>
        public const string ElementId = "AimButton";

        // Geometria em px de referência (1672×941); o CanvasScaler escala.
        public const float ReferenceCenterX = 1325f;      // centro na referência, x da esquerda
        public const float ReferenceCenterYFromTop = 700f; // centro na referência, y de cima
        public const float VisualDiameter = 91f;           // disco visível (= pular)
        public const float TouchDiameter = 113f;           // toque circular (visual + 22)

        private const float IconFraction = 0.62f; // ícone em fração do disco

        private RectTransform m_Visual;
        private Image m_Background;
        private Image m_Icon;

        // Dono único do gesto (ver cabeçalho): só o primeiro dedo é
        // rastreado; os demais pertencem a joystick/câmera/tiro e nem
        // são registrados aqui, então nunca enfileiram um toggle nem
        // bloqueiam o próximo toque. A identidade real do dono
        // (dispositivo + touchId do evento estendido; pointerId de
        // toque é (deviceId<<24)+touchId e não consulta o Touchscreen)
        // alimenta o poll que detecta PointerUp perdido.
        private bool m_HasOwnerPointer;
        private int m_OwnerPointerId;
        // Contador monotônico de gesto: distingue o dono capturado
        // neste PointerDown de uma recaptura reentrante com o
        // mesmo pointerId/frame durante dispatch síncrono
        // pré-Toggle (SprintHeld) — sem isto o Toggle externo
        // alternava de volta a mira que o gesto interno ligou.
        private int m_OwnerGesture;
        private InputDevice m_OwnerDevice; // Touchscreen/Mouse/Pen do dono
        private bool m_OwnerIsTouch;
        private int m_OwnerTouchId;
        // Poll já viu o dono estabelecido (toque Moved/Stationary,
        // botão do mouse/ponta da caneta segurado sem novo press):
        // um Began posterior no mesmo touchId — ou
        // wasPressedThisFrame de mouse/caneta — é dedo/clique novo
        // reusando a identidade após Up perdido, não o dono (mesma
        // regra do VirtualJoystick).
        private bool m_OwnerTouchEstablished;
        // Frame em que o Began do dono foi aceito (-1 = ainda não
        // visto): Began dura um único update do dispositivo, então
        // Began de novo em frame POSTERIOR é dedo novo reusando o
        // touchId, mesmo perto do press e ainda sem estabelecido —
        // sem isto, toque rápido do dono (Up perdido) + dedo
        // estranho abaixando a ≤24px do press (ex.: câmera logo
        // fora do círculo) era ADOTADO como dono no poll seguinte
        // e bloqueava o próximo toque de mira enquanto segurasse.
        // Re-poll no MESMO frame (poda no PointerDown de segundo
        // dedo, guarda do PointerUp) vê o mesmo Began e segue vivo.
        private int m_OwnerBeganSeenFrame = -1;
        // Frame do PointerDown dono (-1 = sem dono): o Began
        // legítimo só é observável neste frame — no update
        // seguinte do dispositivo ele já virou Stationary/Moved/
        // Ended. Sem isto, quando o Update daqui roda ANTES do
        // módulo de UI no frame do toque, o Began do dono nunca é
        // visto pelo poll (BeganSeenFrame segue -1, não
        // estabelecido) e um tap rápido com PointerUp perdido +
        // dedo estranho reusando o touchId no frame seguinte, a
        // ≤24px do press, era ADOTADO como dono no primeiro poll
        // (a guarda de Began em frame posterior só dispara sobre
        // Began já observado) e bloqueava o próximo toque de mira
        // enquanto segurasse câmera/joystick.
        private int m_OwnerDownFrame = -1;
        // Posição de tela do PointerDown dono: um Began no mesmo
        // touchId longe daqui, ainda antes de estabelecido, é dedo
        // novo reusando o id após Up perdido no mesmo frame — sem
        // isto o poll adotava o estranho como dono vivo e ele
        // bloqueava o próximo toque enquanto estivesse abaixado em
        // outro controle (mesma regra/limiar do VirtualJoystick).
        private Vector2 m_OwnerPressScreenPosition;
        private const float BeganReuseMaxDistancePx = 24f;
        // Identidade do toque dono além do touchId (o pacote fixa
        // startTime/startPosition por toque): carimbada já no
        // PointerDown a partir do slot vivo do dono
        // (CaptureOwnerTouchIdentity) e, se lá não deu (device
        // resolvido só depois, slot ainda ausente), na primeira
        // vista viva aceita pelo poll — mas slot nascido DEPOIS do
        // Down nunca é adotado p/ carimbar (ver
        // m_OwnerDownRealtime). Slot ativo do mesmo touchId com
        // startTime válido diferente do carimbo, ou startPosition
        // a mais de BeganReuseMaxDistancePx do carimbado, é dedo
        // novo reusando o id — inclusive o reuso perto do press já
        // Moved/Stationary num hitch, que fase/salto não pegavam.
        // Só carimba startTime finito > 0 e startPosition finita;
        // sem carimbo (sintético) valem as guardas anteriores.
        private double m_OwnerTouchStartTime;
        private bool m_OwnerTouchStartTimeValid;
        private Vector2 m_OwnerTouchStartPosition;
        private bool m_OwnerTouchStartValid;
        // realtimeSinceStartup do PointerDown dono: sem carimbo de
        // startTime, slot ativo nascido depois disto (+ margem da
        // conversão de relógio externo do startTime, mesmo valor
        // do CameraDragArea) é estrangeiro reusando o touchId — o
        // dono nasceu antes do próprio Down. Sem isto, carimbo
        // perdido no Down + reuso antes do primeiro poll carimbava
        // o estranho como dono na primeira vista viva.
        private double m_OwnerDownRealtime;
        private const double TouchStartAfterDownMarginSeconds = 0.02;
        // Latch de morte comprovada do dono: qualquer prova
        // definitiva (Began reusado, touchId sumido/só Ended,
        // salto de posição de dedo estranho, botão do mouse/ponta
        // da caneta soltos, dispositivo removido) fica latched até
        // o dono ser esquecido. Sem isto a confirmação em 2 polls
        // descartava a evidência: Began dura um único update do
        // dispositivo e no poll seguinte o dedo estranho reusando
        // o touchId já lê Stationary/Moved — idem touchId sumido
        // num poll e estranho parado no mesmo id no seguinte, ou
        // mouse solto num poll e reclicado em outro controle no
        // seguinte — e o estranho era ADOTADO como dono (visual
        // pressionado, próximo toque de mira bloqueado como
        // segundo dedo enquanto ele segurasse outro controle).
        // Dedo/botão que soltou não ressuscita: vivo de novo no
        // mesmo id/dispositivo é gesto novo, que só vira dono por
        // PointerDown aqui. O latch não encurta a confirmação em
        // 2 polls do PollOwnerPointer; só impede a ressurreição
        // entre eles (e a poda no PointerDown segue imediata).
        private bool m_OwnerProvenDeadLatch;
        // Última posição de tela em que o dedo dono foi visto vivo
        // + quando (unscaled): continuidade física do dedo. Up
        // perdido + dedo novo reusando o touchId dentro de um
        // hitch pode não deixar Ended nem Began observável entre
        // dois polls (só Stationary/Moved já do estranho, longe);
        // salto maior que o plausível p/ o intervalo prova reuso.
        // Nasce na posição/tempo do press.
        private Vector2 m_OwnerLastTouchPosition;
        private float m_OwnerLastTouchSeenAt;
        // Folga + velocidade máxima plausível do dedo (px de tela):
        // a 60 fps permite ~229px entre polls (deslizar rápido p/
        // atirar/câmera segue dono); estranho no joystick/câmera
        // cai a ~1000px e é recusado. Em hitch a folga escala com
        // o intervalo, então dedo legítimo que se moveu durante o
        // congelamento não é esquecido por isso.
        private const float TouchJumpBaseAllowancePx = 96f;
        private const float TouchMaxSpeedPxPerSecond = 8000f;
        // Polls seguidos vendo o dono morto; solta só no 2º (ver
        // PollOwnerPointer).
        private int m_OwnerDeadPollCount;

        // Geração do jogador local (HudLocalPlayer.Generation) na
        // captura do gesto/ligada da mira: avança em morte, respawn,
        // despawn e troca de identidade/sessão — inclusive num ciclo
        // morte+respawn inteiro entre dois Updates, que o predicado
        // CanAimNow sozinho não enxergaria (no poll seguinte o jogador
        // já lê vivo de novo e a mira atravessaria a morte ligada, com
        // o dedo dono ainda rastreado). Divergiu com mira ligada ou
        // dedo dono: desliga e esquece o dono, exige toque novo.
        private bool m_HasAimGeneration;
        private int m_AimGeneration;

        // GameManager assinado p/ o corte síncrono de menu
        // (MenuStateChanged): a instância nasce/troca com cena/sessão,
        // então a assinatura é reconciliada por identidade no
        // OnEnable/Update (mesmo padrão do ActionButtonsStateGuard) e
        // desfeita no OnDisable/OnDestroy. ReferenceEquals de
        // propósito: destruído compara == null no Unity, mas o -= no
        // objeto gerenciado continua válido. O watchdog em nível do
        // Update segue sendo a rede que não depende da assinatura.
        private GameManager m_SubscribedGameManager;
        // Baseline da identidade acima já estabelecida com o botão
        // ativo: troca de instância (sessão/cena nova, manager
        // destruído ou nascendo) com mira/dono encerra o gesto —
        // o ciclo menu abre-e-fecha da instância NOVA entre dois
        // Updates nunca chegaria pelo MenuStateChanged dela (a
        // assinatura ainda era da velha) e o nível já leria
        // Playing. Sem baseline (1ª ativação; OnDisable limpa) só
        // adota, sem derrubar mira ligada por fora.
        private bool m_HasGameManagerBaseline;

        // Mochila não tem fachada estática de IsOpen (a personalização
        // tem: HudCustomizeScreen); cacheamos o controlador e só
        // procuramos de novo, com throttle, enquanto ele não existir —
        // mesmo padrão do HudHipCarryPose.IsUiOpen.
        private BackpackController m_Backpack;
        private float m_NextBackpackSearchAt;

        // Mesmos discos dos botões de ação (valores calibrados por medição de
        // pixel pela Frente 5 — ver ActionButton): normal cinza-azulado
        // semitransparente com contorno fino; ativo um passo mais claro e
        // fechado, mesma espessura, sem brilho/neon.
        private static Sprite s_BackgroundNormal;
        private static Sprite s_BackgroundActive;
        private static Sprite s_IconSprite;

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
                    s_BackgroundActive = HudTheme.MakeCircleSprite(192,
                        new Color(0.32f, 0.38f, 0.46f, 0.86f),
                        new Color(1f, 1f, 1f, 0.50f), 2.2f);
                return s_BackgroundActive;
            }
        }

        /// <summary>
        /// Ícone branco de mira gerado por código (sem asset): anel fino +
        /// 4 traços radiais (cima/baixo/esquerda/direita) atravessando o anel
        /// + ponto central (só o ícone do botão; o HUD não desenha mira
        /// no centro da tela — lá fica só a mira do template).
        /// SDF com anti-aliasing de ~1px, coordenadas normalizadas.
        /// </summary>
        private static Sprite IconSprite
        {
            get
            {
                if (s_IconSprite != null) return s_IconSprite;
                const int size = 256;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Coordenadas centradas, -0,5..0,5.
                    float u = (x + 0.5f) / size - 0.5f;
                    float v = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v);

                    // Anel: raio 0,34, espessura 0,045.
                    float d = Mathf.Abs(r - 0.34f) - 0.0225f;
                    // Ponto central: raio 0,055.
                    d = Mathf.Min(d, r - 0.055f);
                    // 4 traços: cápsulas nos eixos, do raio 0,17 ao 0,46,
                    // meia-espessura 0,026 (atravessam o anel dos dois lados).
                    d = Mathf.Min(d, SegmentDistance(u, v, 0.17f, 0f, 0.46f, 0f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, -0.17f, 0f, -0.46f, 0f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, 0f, 0.17f, 0f, 0.46f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, 0f, -0.17f, 0f, -0.46f) - 0.026f);

                    float alpha = Mathf.Clamp01(0.5f - d * size);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
                tex.SetPixels(px);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                s_IconSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f), 100f);
                return s_IconSprite;
            }
        }

        private static float SegmentDistance(float px, float py,
            float ax, float ay, float bx, float by)
        {
            float abx = bx - ax, aby = by - ay;
            float t = Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby)
                / (abx * abx + aby * aby));
            float dx = px - (ax + abx * t), dy = py - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Monta o botão como filho direto do <paramref name="root"/> (área
        /// segura), ancorado no canto inferior direito dela. Só a área de
        /// toque circular é raycastTarget (fundo e ícone não), então o toque
        /// fora do círculo continua indo para a câmera.
        /// </summary>
        public static AimButton Create(RectTransform root)
        {
            var cornerOffset = new Vector2(
                ReferenceCenterX - 1672f, 941f - ReferenceCenterYFromTop);
            RectTransform rt = HudTheme.RectAt(root, ElementId,
                new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(TouchDiameter, TouchDiameter), cornerOffset);

            var hit = rt.gameObject.AddComponent<AimCircularHitImage>();
            hit.color = Color.clear; // invisível; só recebe o toque
            hit.raycastTarget = true;

            RectTransform visual = HudTheme.RectAt(rt, "Visual",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(VisualDiameter, VisualDiameter), Vector2.zero);
            Image background = HudTheme.AddImage(visual, BackgroundNormal, Color.white);

            float iconSize = VisualDiameter * IconFraction;
            RectTransform iconRt = HudTheme.RectAt(visual, "Icon",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(iconSize, iconSize), Vector2.zero);
            Image iconImage = HudTheme.AddImage(iconRt, IconSprite,
                new Color(1f, 1f, 1f, 0.95f));
            iconImage.preserveAspect = true;

            var button = rt.gameObject.AddComponent<AimButton>();
            button.m_Visual = visual;
            button.m_Background = background;
            button.m_Icon = iconImage;
            button.RefreshVisual();
            return button;
        }

        private bool IsPressed => m_HasOwnerPointer;

        public void OnPointerDown(PointerEventData eventData)
        {
            // Só toque/botão esquerdo alterna (toque = Left; mesmo
            // padrão do joystick/tiro/câmera) — e ANTES de qualquer
            // posse: o pointerId do mouse é -1 para todo botão, então
            // um Down direito/meio alternava a mira e, pior, caía no
            // recapture de mesmo id derrubando o dono esquerdo ainda
            // abaixado. Direito/meio aqui é inerte, dono intacto.
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            // Mochila/personalização abertas desativam este componente
            // (enabled=false, lista GameplayInputTypeNames das duas
            // frentes), mas isso NÃO bloqueia o IPointerDownHandler: o
            // EventSystem entrega o PointerDown mesmo a Behaviour
            // desativado, e o botão fica exposto fora do painel da
            // mochila (62% da esquerda) — sem esta guarda o toque ali
            // alternava a mira com a mochila aberta. Não virar dono
            // também: segurar através do fechamento não alterna, exige
            // toque novo com o botão reativado. isActiveAndEnabled
            // cobre hierarquia inativa também; dono velho improvável é
            // esquecido. Defesa em profundidade: CanAimNow também
            // recusa mochila/personalização abertas. Mira ligada por
            // fora enquanto desativado (o OnDisable já desligou a que
            // existia) também cai já neste toque: sem Update rodando,
            // esperar a reativação deixaria o zoom ligado atrás do
            // menu/mochila até fechar.
            if (!isActiveAndEnabled)
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                RefreshVisual();
                return;
            }
            // HUD inoperável (CanvasGroup ancestral interactable/
            // blocksRaycasts falso — oculto pelo HudBootstrap) também
            // não alterna nem vira dono, mesmo se o EventSystem ainda
            // entregar o Down (interactable=false com blocksRaycasts
            // segue acertando o raycast): mesmo encerramento do
            // desativado acima, sem ADS fantasma atrás do HUD oculto
            // e sem dedo enfileirado p/ quando o HUD voltar.
            if (!IsHudOperable())
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                RefreshVisual();
                return;
            }
            // Foto da entrada, antes de qualquer dispatch síncrono
            // deste toque (corte de sessão abaixo, purga de geração,
            // CanAimNow, SprintHeld): é contra ela que o pré-Toggle
            // confere se o mundo trocou DURANTE o tratamento — mira
            // ligada por assinante no meio do caminho não pode ser
            // desligada pelo Toggle deste toque (o jogador pediu
            // LIGAR), e morte+respawn/sessão nova no meio do caminho
            // não herdam o toggle de um toque da vida/sessão velha.
            // Corte legítimo mira-ligada→desligada (sessão/geração
            // velhas purgadas) segue valendo: o Toggle religa na
            // vida/sessão nova, como documentado nos cortes.
            bool aimingAtEntry = HudAimState.Aiming;
            int generationAtEntry = HudLocalPlayer.Generation;
            // Reconcilia a assinatura de menu já neste toque, sem
            // esperar o Update: instância trocada desde o último
            // frame encerra mira/dono da sessão velha aqui (este
            // toque então LIGA na sessão nova em vez de desligar a
            // mira herdada) e o próximo abrir de menu já tem corte
            // síncrono assinado.
            EnsureMenuSubscription();
            if (AbortDownIfNoLongerOperable())
                return;
            // PointerDown repetido com o mesmo pointerId do dono não
            // acontece com o dedo ainda abaixado (o EventSystem só
            // entrega um Down por toque): o PointerUp anterior se
            // perdeu (cancelamento do sistema, EventSystem recriado)
            // ou o id foi reusado por um toque novo (mouse é sempre
            // -1). Descarta o dono velho e trata como o toque novo que
            // ele é — sem isto esse id nunca mais alternava a mira e o
            // visual ficava "pressionado" para sempre. MAS só com a
            // identidade completa do dono (IsOwnerEvent): pointerId
            // sozinho colide entre dispositivos (todo mouse é -1,
            // toda caneta -2) — Down de um segundo mouse/caneta com
            // o dono ainda abaixado caía aqui, derrubava o dono e
            // alternava a mira de novo (segundo dedo alternando).
            // Outro dispositivo é segundo dedo: cai na guarda de
            // dono vivo abaixo, sem alternar nem enfileirar.
            if (m_HasOwnerPointer
                && eventData.pointerId == m_OwnerPointerId
                && IsOwnerEvent(eventData))
                ForgetPointer();

            // Sem poder mirar (menu/pause, mochila ou personalização
            // abertos, morto/sem jogador local, slot sem arma ou punho
            // desarmado) o toque NÃO alterna, NÃO vira dono e NÃO
            // enfileira — o HUD continua tocável atrás do menu e na
            // tela de morte; sem esta guarda o toque LIGAVA a mira e o
            // Update desligava no frame seguinte (zoom/sprint-cancel
            // de 1 frame, botão piscando ativo). E o gesto em curso
            // encerra JÁ neste evento (dono esquecido + mira desligada
            // se ligada), sem esperar o watchdog do Update: menu/
            // morte/punho encerram o gesto no ato. Segurar o dedo
            // através do fechamento do menu/respawn/troca de slot
            // também não alterna: sem PointerDown novo com poder de
            // mirar, nada acontece — exige levantar e tocar de novo.
            if (!CanAimNow())
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                RefreshVisual();
                return;
            }

            // Geração velha com poder de mirar de novo: morte+respawn
            // (ou despawn+respawn/troca de sessão) inteiros entre dois
            // Updates e este PointerDown entregue ANTES do próximo
            // Update — o CanAimNow já lê vivo/armado/menu fechado, mas
            // mira e dedo dono são da vida anterior. Sem purgar aqui,
            // o Toggle abaixo DESLIGARIA a mira herdada em vez de
            // ligar na vida nova (toque "morto", exigia um segundo), e
            // um dono fantasma pré-morte engoliria este toque como
            // "segundo dedo". Purga e segue como o toque novo que ele
            // é: liga na vida nova, dono novo. (O Update faz a mesma
            // purga em nível; aqui é a borda que chega primeiro.)
            if ((HudAimState.Aiming || m_HasOwnerPointer)
                && m_HasAimGeneration
                && HudLocalPlayer.Generation != m_AimGeneration)
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                if (AbortDownIfNoLongerOperable())
                    return;
            }

            if (m_HasOwnerPointer)
            {
                // Segundo dedo sobre o botão com o dono vivo (ex.:
                // apoiando para atirar): não alterna, não é rastreado
                // e não entra em fila — quando o dono levantar, nada
                // dispara por ele, e ele não bloqueia o próximo toque.
                // Dono comprovadamente morto no dispositivo real
                // (PointerUp perdido e o poll do Update ainda não
                // confirmou) é podado já aqui: o toque novo alterna
                // em vez de ser engolido pelo fantasma.
                if (!OwnerProvenDead())
                    return;
                ForgetPointer();
            }

            // Vira o dono do gesto e alterna uma única vez: segurar
            // nunca repete o toggle e soltar não desliga (toggle).
            m_HasOwnerPointer = true;
            m_OwnerPointerId = eventData.pointerId;
            m_OwnerGesture++;
            m_OwnerDevice = null;
            m_OwnerIsTouch = false;
            m_OwnerTouchId = 0;
            m_OwnerTouchEstablished = false;
            m_OwnerBeganSeenFrame = -1;
            m_OwnerDownFrame = Time.frameCount;
            m_OwnerProvenDeadLatch = false;
            m_OwnerTouchStartTime = 0.0;
            m_OwnerTouchStartTimeValid = false;
            m_OwnerTouchStartPosition = Vector2.zero;
            m_OwnerTouchStartValid = false;
            m_OwnerDownRealtime = Time.realtimeSinceStartupAsDouble;
            m_OwnerPressScreenPosition = eventData.position;
            m_OwnerLastTouchPosition = eventData.position;
            m_OwnerLastTouchSeenAt = Time.unscaledTime;
            m_OwnerDeadPollCount = 0;
            // Baseline da geração deste gesto (morte/respawn no meio
            // dele encerra dono+mira no Update, mesmo se o ciclo
            // inteiro cair entre dois frames).
            m_AimGeneration = HudLocalPlayer.Generation;
            m_HasAimGeneration = true;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_OwnerDevice = extended.device;
                // Touchscreen é toque mesmo com touchId 0: o módulo
                // de UI só marca UIPointerType.Touch quando
                // touchId != 0 (touchId 0 cai em MouseOrPen com
                // device Touchscreen — mesmo caso do
                // VirtualJoystick). Sem o `is Touchscreen`, o dono
                // touchId 0 caía no ramo "device não pollável" do
                // OwnerProvenDead e nunca era provado morto:
                // PointerUp perdido virava dono fantasma bloqueando
                // todo toque seguinte como "segundo dedo".
                if (extended.pointerType == UIPointerType.Touch
                    || m_OwnerDevice is Touchscreen)
                {
                    // touchId pode ser 0: quem diz "é toque" é o flag,
                    // não o id (senão o poll nunca armava para ele).
                    m_OwnerIsTouch = true;
                    m_OwnerTouchId = extended.touchId;
                    // Device nulo/não-Touchscreen: resolve o exato
                    // pelo pointerId já na captura, p/ a identidade
                    // do dono (IsOwnerEvent) e o poll nascerem
                    // completos — sem adotar Touchscreen.current.
                    if (!(m_OwnerDevice is Touchscreen))
                    {
                        Touchscreen resolved = ResolveTouchscreen(
                            m_OwnerPointerId, m_OwnerTouchId);
                        if (resolved != null) m_OwnerDevice = resolved;
                    }
                    // Carimba a identidade do toque já aqui, com o
                    // slot do dono vivo no device: é o que permite
                    // ao poll recusar o dedo estranho que reusar o
                    // touchId perto do press sem Began observável.
                    // Não achando slot vivo (sintético/device
                    // tardio), o poll carimba na primeira vista
                    // viva que não tenha nascido depois do Down.
                    if (m_OwnerDevice is Touchscreen ownerScreen)
                        CaptureOwnerTouchIdentity(ownerScreen);
                }
            }
            // Entrar na mira cancela a corrida NO ATO, aqui também
            // (HudAimState.SetAiming já desliga SprintHeld na borda):
            // a regra não pode depender de um único lugar — se um dia
            // o estado de mira mudar de dono, tocar mirar continua
            // sem sair correndo mirando. Sair da mira NÃO religa o
            // correr. O espelho AimingHeld (PublishAimingMirror, via
            // AimingChanged) é o que impede religar o correr JÁ
            // mirando, que o cancelamento de borda sozinho não cobre.
            int capturedGesture = m_OwnerGesture;
            bool aimingBeforeDispatch = HudAimState.Aiming;
            if (!HudAimState.Aiming)
                HudInputBridge.SprintHeld = false;
            // O setter acima pode despachar síncrono (assinante
            // abrindo menu/mochila, desarmando, desativando este
            // botão ou encerrando o gesto): sem rechecar, o
            // Toggle ligava ADS fantasma já sem poder mirar — e
            // desativado, nem o OnAimingChanged (desassinado no
            // OnDisable) cortava, nem havia Update vigiando.
            // Dono trocado/esquecido no dispatch também aborta:
            // este toque não alterna por um gesto que já acabou.
            if (!m_HasOwnerPointer
                || m_OwnerPointerId != eventData.pointerId
                || m_OwnerGesture != capturedGesture)
                return;
            // Mira mudou no dispatch com o dono ainda sendo este
            // gesto (ligada por assinante — SprintHeld só escreve
            // com ela desligada): ela já está no estado que o
            // toque pediu, Toggle nenhum aqui; encerra o gesto
            // p/ não deixar dono/visual pressionado p/ trás.
            if (HudAimState.Aiming != aimingBeforeDispatch)
            {
                ForgetPointer();
                RefreshVisual();
                return;
            }
            // Sessão trocada DURANTE este toque (GameManager novo
            // nascendo num dispatch acima): reconciliar aqui corta
            // mira+dono da sessão velha já neste evento — sem isto o
            // Toggle ligava na sessão nova e só o watchdog do
            // próximo Update cortava, com o toque consumido. Sem
            // troca, é só o ReferenceEquals de sempre, sem dispatch.
            EnsureMenuSubscription();
            if (!m_HasOwnerPointer
                || m_OwnerGesture != capturedGesture)
                return;
            if (HudAimState.Aiming != aimingBeforeDispatch)
            {
                ForgetPointer();
                RefreshVisual();
                return;
            }
            if (AbortDownIfNoLongerOperable())
                return;
            if (!CanAimNow())
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                RefreshVisual();
                return;
            }
            // Mundo trocou durante o tratamento deste toque (ver
            // foto da entrada): geração nova é outra vida — o
            // toggle deste toque não atravessa a morte. Mira que
            // já estava ligada na entrada e segue ligada é a da
            // vida velha sobrevivendo: corta. Mira ligada por
            // fora já na vida nova fica (decisão externa, baseline
            // dela já carimbado no OnAimingChanged/captura); só o
            // dono deste gesto é esquecido, sem enfileirar nada.
            if (HudLocalPlayer.Generation != generationAtEntry)
            {
                if (aimingAtEntry && HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
                RefreshVisual();
                return;
            }
            // Mira desligada na entrada e ligada por dispatch no
            // meio do caminho (assinante do corte de sessão/purga/
            // CanAimNow): o jogador pediu LIGAR e ela já ligou —
            // o Toggle daqui DESLIGARIA de volta no mesmo toque.
            // Encerra só o gesto; desligar exige toque novo.
            if (!aimingAtEntry && HudAimState.Aiming)
            {
                ForgetPointer();
                RefreshVisual();
                return;
            }
            HudAimState.Toggle();
            RefreshVisual();
        }

        /// <summary>
        /// Rechecagem após dispatch síncrono dentro do PointerDown
        /// (corte de sessão trocada no EnsureMenuSubscription, purga
        /// de geração velha): um assinante do hip pode desativar/
        /// destruir este botão ou ocultar o HUD reagindo ao
        /// desligamento — sem rechecar, o toque seguia, capturava o
        /// dono e LIGAVA o ADS já desativado, sem Update p/ vigiar
        /// menu/morte/punho e sem OnDisable posterior p/ resetar
        /// (ele já tinha rodado no meio do dispatch): zoom preso
        /// atrás do menu/mochila até reativar. Abortando, vale o
        /// mesmo encerramento das guardas de entrada: mira
        /// desligada, dono esquecido, nada enfileirado — voltar
        /// exige toque novo já operável.
        /// </summary>
        private bool AbortDownIfNoLongerOperable()
        {
            if (this != null && isActiveAndEnabled && IsHudOperable())
                return false;
            if (HudAimState.Aiming)
                HudAimState.SetAiming(false);
            ForgetPointer();
            RefreshVisual();
            return true;
        }

        /// <summary>
        /// Único predicado de "pode estar mirando agora", usado na guarda
        /// do PointerDown (não ligar) e no watchdog do Update (desligar)
        /// para os dois nunca divergirem: gameplay liberado (sem menu —
        /// GameManager.IsGameplayInputAllowed — e sem mochila/
        /// personalização, que esse predicado NÃO cobre e são checadas
        /// direto aqui, defesa em profundidade além da guarda de
        /// enabled do PointerDown), armado de verdade
        /// (WeaponCardState.IsArmed — o punho do card, checado na
        /// fonte: quem escreve a sentinela SelectedSlot=4 é o
        /// WeaponHudUpdater, e entre o SelectFist e essa escrita há
        /// uma janela em que o slot ainda lê 3 com o personagem já
        /// desarmado; mesmo gate do retículo/HipCarry) e slot de arma
        /// (SelectedSlot == 3; kit/energético/granada encerram o
        /// gesto igual ao punho),
        /// jogador local presente e vivo. "Sem jogador" cobre despawn/
        /// desconexão/fim de sessão sem descarregar a cena (State nulo ⇒
        /// eliminado falso — era o caso que deixava a mira ligada no
        /// vazio e dessincronizada no respawn, pois o HudAimIntegrator só
        /// age na borda do evento). Vida &lt;= 0 só conta com max &gt; 0:
        /// 0/0 é stats ainda não inicializados no spawn, não é morte.
        /// Mesma semântica do ActionButtonsStateGuard da Frente 5.
        /// </summary>
        private bool CanAimNow()
        {
            if (!GameManager.IsGameplayInputAllowed)
                return false;
            if (HudCustomizeScreen.IsOpen)
                return false;
            if (IsBackpackOpen())
                return false;
            // Pin da rodada E estado vivo: dentro de uma rodada de
            // notificação do card, IsArmed é a foto pinada — punho
            // selecionado por um handler anterior ainda lê armado
            // aqui até a rodada final. LatestSnapshot é o vivo;
            // exigir os dois fecha essa janela sem afrouxar a
            // outra (rodada do punho com rearme reentrante segue
            // recusando até a rodada final confirmar armado).
            if (!WeaponCardState.IsArmed
                || !WeaponCardState.LatestSnapshot.IsArmed)
                return false;
            if (HudInputBridge.SelectedSlot != 3)
                return false;
            if (!HudLocalPlayer.Exists)
                return false;
            var localState = HudLocalPlayer.State;
            if (localState != null && !localState.IsActive)
                return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return !(maxHealth > 0f && health <= 0f);
        }

        /// <summary>
        /// Mochila aberta? Sem fachada estática: cacheia o
        /// BackpackController e só procura de novo (throttle de 0,5 s)
        /// enquanto ele não existir — mesmo padrão do
        /// HudHipCarryPose.IsUiOpen. Referência destruída volta a ser
        /// "null" do Unity e a busca recomeça. O controlador nasce na
        /// construção do HUD, muito antes de poder abrir, então o
        /// throttle não deixa janela com mochila aberta indetectada.
        /// </summary>
        private bool IsBackpackOpen()
        {
            if (m_Backpack == null
                && Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                m_NextBackpackSearchAt = Time.unscaledTime + 0.5f;
                m_Backpack = FindFirstObjectByType<BackpackController>(
                    FindObjectsInactive.Include);
            }
            return m_Backpack != null && m_Backpack.IsOpen;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Up direito/meio (pointerId -1 igual ao do dono esquerdo)
            // não encerra o gesto com o esquerdo ainda abaixado; Up de
            // dedo que não é o dono (segundo dedo, joystick, tiro)
            // também é inerte aqui — cada pointerId só mexe no seu
            // controle, é o que faz mirar coexistir com o
            // tiro-joystick e o joystick de movimento.
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            if (!m_HasOwnerPointer
                || eventData.pointerId != m_OwnerPointerId
                || !IsOwnerEvent(eventData))
                return;
            // Up contradito pelo dispositivo real do dono não
            // encerra: é o PointerUp velho do gesto anterior cujo
            // touchId foi reusado por este dono (poda síncrona no
            // Down + Up atrasado entregue depois) — aceitá-lo
            // esquecia o dono com o dedo ainda abaixado e o
            // próximo dedo alternava por cima dele. Up legítimo
            // nasce do estado já solto no dispositivo (Ended/
            // ausente, botão/ponta soltos), então OwnerProvenDead
            // o confirma; sem dispositivo pollável vale só o
            // evento, como antes.
            if ((m_OwnerDevice is Touchscreen
                    || m_OwnerDevice is Mouse
                    || m_OwnerDevice is Pen)
                && !OwnerProvenDead())
                return;
            // Soltar NÃO desliga a mira (toggle): só encerra o gesto.
            // Deslizar para fora e soltar longe, ou cancelamento do
            // toque pelo sistema, cai neste mesmo caminho (o
            // InputSystemUIInputModule entrega o PointerUp a quem
            // recebeu o PointerDown) — sem toque preso.
            ForgetPointer();
        }

        /// <summary>
        /// O evento é do dono do gesto? Identidade completa
        /// pointerId+dispositivo+natureza/touchId (mesmo padrão do
        /// VirtualJoystick.IsOwnerDevice/ActionButton): pointerId
        /// sozinho não basta — todo mouse compartilha -1 e toda
        /// caneta -2, então Down/Up de um segundo mouse/caneta
        /// recapturava/alternava ou encerrava o gesto com o dono
        /// ainda abaixado. Dono COM dispositivo conhecido só obedece
        /// a evento estendido do mesmo deviceId e mesma natureza
        /// (toque exige mesmo touchId; não-toque recusa evento de
        /// toque); evento sem dispositivo não prova ser o dono e é
        /// inerte — sem prender: o poll pelo dispositivo real solta
        /// o dono se o Up dele se perder. Só dono capturado SEM
        /// dispositivo (legado/sintético) vale só pelo pointerId.
        /// </summary>
        private bool IsOwnerEvent(PointerEventData eventData)
        {
            if (m_OwnerDevice == null && !m_OwnerIsTouch) return true;
            if (!(eventData is ExtendedPointerEventData extended))
                return false;
            if (m_OwnerDevice != null
                && (extended.device == null
                    || extended.device.deviceId
                        != m_OwnerDevice.deviceId))
                return false;
            // Dono de toque sem device resolvido ainda: o
            // pointerId codifica o deviceId do dono, então evento
            // de outra touchscreen com o mesmo touchId não é o
            // dono (recaptura/Up estranho). Evento sem device
            // segue valendo pelo pointerId já conferido pelo
            // chamador.
            if (m_OwnerDevice == null && m_OwnerIsTouch
                && extended.device != null)
            {
                int ownerDeviceId = m_OwnerTouchId != 0
                    ? (m_OwnerPointerId >> 24) & 0xFF
                    : m_OwnerPointerId;
                if (extended.device.deviceId != ownerDeviceId)
                    return false;
            }
            if (m_OwnerIsTouch)
                // touchId 0 chega rotulado MouseOrPen (ver captura):
                // device Touchscreen + mesmo touchId (+ deviceId já
                // conferido acima / pointerId do chamador) é o dono,
                // o rótulo não pode recusar o PointerUp dele.
                return extended.touchId == m_OwnerTouchId
                    && (extended.pointerType == UIPointerType.Touch
                        || extended.device is Touchscreen);
            return extended.pointerType != UIPointerType.Touch
                && !(extended.device is Touchscreen);
        }

        /// <summary>Touchscreen exato de um toque pelo pointerId:
        /// (deviceId&lt;&lt;24)+touchId, exceto touchId 0, em que o
        /// pointerId é o próprio deviceId (MakePointerIdForTouch do
        /// pacote InputSystem; mesmo resolvedor do
        /// VirtualJoystick). Null se o device não existe/não é
        /// Touchscreen — aí o poll fica só-eventos, sem adotar
        /// Touchscreen.current nem dedo estranho de outra tela.</summary>
        private static Touchscreen ResolveTouchscreen(
            int pointerId, int touchId)
        {
            // & 0xFF: deviceId 128..255 deixa o pointerId negativo e
            // o >> aritmético sinal-estenderia p/ um id inexistente
            // (poll nunca armava, dono só-eventos/fantasma).
            int deviceId = touchId != 0
                ? (pointerId >> 24) & 0xFF : pointerId;
            return UnityEngine.InputSystem.InputSystem
                .GetDeviceById(deviceId) as Touchscreen;
        }

        /// <summary>Encerra o gesto esquecendo o dono (não mexe no estado de mira).</summary>
        private void ForgetPointer()
        {
            if (!m_HasOwnerPointer) return;
            m_HasOwnerPointer = false;
            m_OwnerDevice = null;
            m_OwnerIsTouch = false;
            m_OwnerTouchId = 0;
            m_OwnerTouchEstablished = false;
            m_OwnerBeganSeenFrame = -1;
            m_OwnerDownFrame = -1;
            m_OwnerProvenDeadLatch = false;
            m_OwnerTouchStartTime = 0.0;
            m_OwnerTouchStartTimeValid = false;
            m_OwnerTouchStartPosition = Vector2.zero;
            m_OwnerTouchStartValid = false;
            m_OwnerDownRealtime = 0.0;
            m_OwnerPressScreenPosition = Vector2.zero;
            m_OwnerLastTouchPosition = Vector2.zero;
            m_OwnerLastTouchSeenAt = 0f;
            m_OwnerDeadPollCount = 0;
            RefreshVisual();
        }

        // startTime utilizável como identidade: 0/NaN/Infinity é
        // sintético sem identidade p/ conferir (não prova nada).
        private static bool IsUsableTouchStartTime(double startTime)
        {
            return startTime > 0.0
                && !double.IsNaN(startTime)
                && !double.IsInfinity(startTime);
        }

        private static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x)
                && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
        }

        // Carimba o que ainda falta da identidade a partir de um
        // slot já aceito como o dono (Down ou primeira vista viva
        // do poll): cada metade só carimba utilizável/finita, e
        // carimbo feito nunca é sobrescrito por slot posterior.
        private void StampOwnerTouchIdentity(
            UnityEngine.InputSystem.Controls.TouchControl touch)
        {
            if (!m_OwnerTouchStartTimeValid)
            {
                double startTime = touch.startTime.ReadValue();
                if (IsUsableTouchStartTime(startTime))
                {
                    m_OwnerTouchStartTime = startTime;
                    m_OwnerTouchStartTimeValid = true;
                }
            }
            if (!m_OwnerTouchStartValid)
            {
                Vector2 startPosition =
                    touch.startPosition.ReadValue();
                if (IsFinite(startPosition))
                {
                    m_OwnerTouchStartPosition = startPosition;
                    m_OwnerTouchStartValid = true;
                }
            }
        }

        // Captura no PointerDown: o slot do dedo dono já existe no
        // device quando o EventSystem despacha. Com mais de um
        // slot vivo casando o touchId (dono + estrangeiro reusando
        // o id coexistindo), o dono é o cuja posição atual está
        // mais perto do press — pegar o primeiro da lista podia
        // carimbar a identidade do estrangeiro e o poll trataria
        // o dono como reuso. Slot único carimba sem exigir
        // proximidade (Down tardio, dedo já deslocado do press).
        // Só slot encerrado/ausente: nada carimba aqui; o poll
        // decide com a guarda de nascimento após o Down.
        private void CaptureOwnerTouchIdentity(Touchscreen touchscreen)
        {
            var touches = touchscreen.touches;
            UnityEngine.InputSystem.Controls.TouchControl best = null;
            float bestDistanceSqr = float.PositiveInfinity;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId.ReadValue() != m_OwnerTouchId)
                    continue;
                UnityEngine.InputSystem.TouchPhase phase =
                    touch.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None
                    || phase
                        == UnityEngine.InputSystem.TouchPhase.Ended
                    || phase
                        == UnityEngine.InputSystem.TouchPhase.Canceled)
                    continue;
                // Vivo mas nascido depois do Down: dedo reusando
                // o id antes mesmo do despacho deste Down (tap
                // rápido em hitch), nunca o dono — não carimbar a
                // identidade dele nem por ser o único vivo.
                double startTime = touch.startTime.ReadValue();
                if (IsUsableTouchStartTime(startTime)
                    && startTime > m_OwnerDownRealtime
                        + TouchStartAfterDownMarginSeconds)
                    continue;
                float distanceSqr = (touch.position.ReadValue()
                    - m_OwnerPressScreenPosition).sqrMagnitude;
                // Distância NaN vale infinita: candidato finito
                // sempre vence, NaN nunca rouba a captura de um
                // dono finito já visto; empate mantém o primeiro.
                if (float.IsNaN(distanceSqr))
                    distanceSqr = float.PositiveInfinity;
                if (best == null || distanceSqr < bestDistanceSqr)
                {
                    best = touch;
                    bestDistanceSqr = distanceSqr;
                }
            }
            if (best != null)
                StampOwnerTouchIdentity(best);
        }

        /// <summary>
        /// O dono comprovadamente já soltou no dispositivo real, mesmo
        /// sem PointerUp entregue? Mesmo padrão do
        /// VirtualJoystick.PollActivePointer/tiro-joystick: touchId
        /// sem slot ativo na lista do Touchscreen (sumido ou só
        /// Ended/Canceled — slot encerrado coexistindo com ativo do
        /// mesmo id não decide sozinho), Began num touchId já
        /// estabelecido, longe do press ou repetido em frame
        /// posterior ao Began aceito (id reusado por dedo
        /// novo), identidade do toque diferente da carimbada no
        /// Down (startTime/startPosition — reuso perto do press já
        /// Moved/Stationary num hitch, sem Began observável), salto
        /// de posição incompatível com dedo contínuo,
        /// botão esquerdo do mouse/ponta da caneta soltos ou
        /// pressionados de novo fora do frame do Down (reclicar
        /// em outro controle após Up perdido) ou
        /// dispositivo removido. Slots ativos duplicados do mesmo
        /// touchId são todos avaliados: estrangeiro na lista não
        /// mata nem substitui o dono em outro slot. Toda prova
        /// definitiva fica
        /// latched (m_OwnerProvenDeadLatch): vivo de novo no mesmo
        /// id/botão é gesto estranho, nunca ressurreição do dono.
        /// Dedo válido parado (Stationary) nunca é morto:
        /// sem timeout, só existência/fase — segurar o botão é gesto
        /// legítimo e nunca repete o toggle. Sem dispositivo conhecido
        /// (evento não estendido, ex.: teste sintético) devolve falso
        /// e vale só-eventos — nunca soltar por não conseguir
        /// conferir; o recapture de mesmo id no PointerDown continua
        /// cobrindo esse caminho. Toque cujo Touchscreen exato não
        /// resolve (device nulo/não-Touchscreen no Down) idem
        /// só-eventos: cair para Touchscreen.current adotava
        /// qualquer dedo com o mesmo touchId em outra tela —
        /// vivo lá, o dono fantasma nunca morria; ausente lá, o
        /// dono era esquecido com o dedo ainda abaixado e o
        /// próximo dedo alternava por cima dele.
        /// </summary>
        private bool OwnerProvenDead()
        {
            if (!m_HasOwnerPointer) return false;
            // Morte já provada (ver m_OwnerProvenDeadLatch): vivo
            // de novo no mesmo touchId/botão é gesto estranho e
            // não ressuscita o dono entre os polls de confirmação.
            if (m_OwnerProvenDeadLatch) return true;
            if (m_OwnerIsTouch)
            {
                var touchscreen = m_OwnerDevice as Touchscreen;
                // Device do Down nulo/não-Touchscreen: resolve o
                // EXATO pelo pointerId. Não resolvendo, só-eventos
                // — nunca Touchscreen.current. Resolvendo com o
                // device do dono ainda nulo, fixa a identidade
                // nele: sem isto IsOwnerEvent aceitava Down/Up de
                // QUALQUER touchscreen com o mesmo touchId (o
                // deviceId do pointerId não era conferido) e um
                // dedo de outra tela recapturava/encerrava o
                // gesto; fixado, remoção do device também passa
                // a provar morte em vez de resolver um device
                // novo reusando o deviceId.
                if (touchscreen == null)
                {
                    touchscreen = ResolveTouchscreen(
                        m_OwnerPointerId, m_OwnerTouchId);
                    if (touchscreen != null && m_OwnerDevice == null)
                        m_OwnerDevice = touchscreen;
                }
                if (touchscreen == null) return false;
                // Dispositivo removido no meio do toque: o dedo não
                // existe mais — morto em vez de ler estado velho.
                if (!touchscreen.added)
                {
                    m_OwnerProvenDeadLatch = true;
                    return true;
                }
                var touches = touchscreen.touches;
                // Slots duplicados do mesmo touchId podem coexistir
                // (dono + estrangeiro reusando o id, como na captura
                // de identidade): NENHUM slot decide sozinho pela
                // ordem da lista. Decidir pelo primeiro era o bug:
                // estrangeiro Began/salto-implausível na frente
                // latchedava a morte do dono VIVO adiante na lista
                // (poda no PointerDown do segundo dedo alternava a
                // mira por cima do dono ainda abaixado; poll
                // esquecia o dono e o Up dele virava inerte), e
                // estrangeiro plausível na frente era adotado
                // (NoteSeen/carimbo dele) e seguia "dono" fantasma
                // bloqueando a mira depois de o dono levantar.
                // Varre TODOS os slots ativos do id, descarta os
                // que as guardas provam estrangeiros e só declara
                // morte se NENHUM slot puder ser o dono; entre os
                // plausíveis vence a identidade mais forte
                // (startTime/startPosition carimbados, Began no
                // frame do Down) e, no empate, o mais perto da
                // última posição viva/press. Efeitos colaterais
                // (estabelecido/carimbo/NoteSeen/BeganSeen) só no
                // slot vencedor, nunca num estrangeiro avaliado.
                UnityEngine.InputSystem.Controls.TouchControl best =
                    null;
                Vector2 bestPosition = Vector2.zero;
                bool bestIsBegan = false;
                int bestScore = -1;
                float bestDistanceSqr = float.PositiveInfinity;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_OwnerTouchId)
                        continue;
                    UnityEngine.InputSystem.TouchPhase phase =
                        touch.phase.ReadValue();
                    // Slot inativo tem touchId 0 + fase None: não é o
                    // dono (cujo id pode ser 0 de verdade) — segue
                    // procurando; se só houver slot inativo, cai no
                    // "sumiu da lista" abaixo.
                    if (phase == UnityEngine.InputSystem.TouchPhase.None)
                        continue;
                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended
                        || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        // Slot encerrado pode coexistir com slot
                        // ativo do mesmo touchId (reuso no mesmo
                        // frame, ou resíduo do dedo anterior ao
                        // dono): segue procurando o ativo — as
                        // guardas de Began/salto abaixo decidem se
                        // ele é o dono ou dedo novo. Retornar morto
                        // já aqui esquecia o dono VIVO na poda do
                        // PointerDown e o segundo dedo alternava a
                        // mira por cima dele. Sem slot ativo, cai
                        // no "sumiu da lista" após o laço.
                        continue;
                    }
                    // Identidade além do touchId: slot ativo com
                    // startTime válido diferente do carimbado no
                    // Down é dedo novo reusando o id — inclusive
                    // perto do press e já Moved/Stationary, quando
                    // o hitch processou o Began dele sem o poll
                    // observar e o salto desde o press é plausível
                    // (câmera logo fora do círculo). Sem carimbo,
                    // slot nascido depois do Down também é
                    // estrangeiro (o dono nasceu antes do próprio
                    // Down) e nunca carimba como dono. Idem
                    // startPosition longe do carimbado. Não decide
                    // ainda: o slot do dono pode estar adiante na
                    // lista (ids duplicados entre slots); sem ele,
                    // cai no "sumiu da lista" e o latch prova a
                    // morte sem adotar o estranho. startTime
                    // 0/não-finito e startPosition não-finita não
                    // provam nada: valem as guardas de fase/salto.
                    double touchStartTime =
                        touch.startTime.ReadValue();
                    bool touchStartTimeUsable =
                        IsUsableTouchStartTime(touchStartTime);
                    if (touchStartTimeUsable
                        && ((m_OwnerTouchStartTimeValid
                                && touchStartTime
                                    != m_OwnerTouchStartTime)
                            || (!m_OwnerTouchStartTimeValid
                                && touchStartTime
                                    > m_OwnerDownRealtime
                                        + TouchStartAfterDownMarginSeconds)))
                        continue;
                    Vector2 touchStartPosition =
                        touch.startPosition.ReadValue();
                    bool startPositionMatches = m_OwnerTouchStartValid
                        && IsFinite(touchStartPosition)
                        && (touchStartPosition
                                - m_OwnerTouchStartPosition)
                            .sqrMagnitude
                            <= BeganReuseMaxDistancePx
                                * BeganReuseMaxDistancePx;
                    if (m_OwnerTouchStartValid
                        && IsFinite(touchStartPosition)
                        && !startPositionMatches)
                        continue;
                    Vector2 touchPosition =
                        touch.position.ReadValue();
                    bool isBegan = phase
                        == UnityEngine.InputSystem.TouchPhase.Began;
                    float distanceSqr;
                    if (isBegan)
                    {
                        // Began no mesmo frame do Down é o próprio
                        // dono (ordem Update×EventSystem) — e nasce
                        // na posição do press. Began depois de
                        // estabelecido, ou longe do press ainda sem
                        // estabelecido (Up perdido + reuso do
                        // touchId dentro do mesmo frame, dedo novo
                        // em outro controle), é estranho reusando o
                        // id: descartado como candidato, sem
                        // latchedar a morte se o dono estiver em
                        // outro slot da lista. !(<=) também pega
                        // distância NaN (press/posição não-finita):
                        // sem prova de ser o dono, não adota.
                        // Began já aceito em frame anterior também
                        // prova reuso (ver m_OwnerBeganSeenFrame):
                        // o Began legítimo não sobrevive ao update
                        // seguinte do dispositivo, então este é
                        // outro dedo no mesmo touchId — perto do
                        // press ou não, e mesmo sem o dono ter
                        // chegado a estabelecido. Idem Began já
                        // aceito neste frame mas em OUTRA posição:
                        // re-poll do mesmo Began lê a posição
                        // idêntica registrada (dedo que se move
                        // vira Moved, não segue Began deslocado),
                        // então Began deslocado — mesmo a ≤24px do
                        // press — é dedo novo reusando o id após
                        // Up perdido dentro do frame; sem isto ele
                        // era adotado e, já Stationary no frame
                        // seguinte, bloqueava o toque de mira
                        // enquanto segurasse câmera/joystick.
                        bool reused = m_OwnerTouchEstablished
                            // Began fora do frame do Down é dedo
                            // novo mesmo se o Began do dono nunca
                            // foi observado (ver m_OwnerDownFrame).
                            || (m_OwnerDownFrame >= 0
                                && m_OwnerDownFrame
                                    != Time.frameCount)
                            || (m_OwnerBeganSeenFrame >= 0
                                && m_OwnerBeganSeenFrame
                                    != Time.frameCount)
                            || (m_OwnerBeganSeenFrame >= 0
                                && touchPosition
                                    != m_OwnerLastTouchPosition)
                            || !((touchPosition
                                - m_OwnerPressScreenPosition)
                            .sqrMagnitude
                            <= BeganReuseMaxDistancePx
                              * BeganReuseMaxDistancePx);
                        if (reused)
                            continue;
                        distanceSqr = (touchPosition
                            - m_OwnerPressScreenPosition)
                            .sqrMagnitude;
                    }
                    else
                    {
                        // Moved/Stationary: continuidade física.
                        // Salto incompatível com o intervalo desde
                        // a última posição viva (ou posição NaN) é
                        // dedo novo reusando o id sem Ended/Began
                        // observável (hitch) — descartado como
                        // candidato, sem latchedar a morte se o
                        // dono estiver em outro slot. Dedo válido
                        // parado/arrastando dentro da folga nunca
                        // é morto: sem timeout, só existência/
                        // fase/continuidade.
                        if (!OwnerTouchJumpPlausible(touchPosition))
                            continue;
                        distanceSqr = (touchPosition
                            - m_OwnerLastTouchPosition)
                            .sqrMagnitude;
                    }
                    if (float.IsNaN(distanceSqr))
                        distanceSqr = float.PositiveInfinity;
                    int score = 0;
                    if (m_OwnerTouchStartTimeValid
                        && touchStartTimeUsable
                        && touchStartTime == m_OwnerTouchStartTime)
                        score += 4;
                    if (startPositionMatches)
                        score += 2;
                    // No frame do Down o dono ainda é Began; um
                    // duplicado Moved/Stationary pré-existente no
                    // mesmo id é o estrangeiro, não o dono.
                    if (isBegan
                        && m_OwnerDownFrame == Time.frameCount)
                        score += 1;
                    if (best == null || score > bestScore
                        || (score == bestScore
                            && distanceSqr < bestDistanceSqr))
                    {
                        best = touch;
                        bestPosition = touchPosition;
                        bestIsBegan = isBegan;
                        bestScore = score;
                        bestDistanceSqr = distanceSqr;
                    }
                }
                if (best == null)
                {
                    // Nenhum slot ativo DO DONO com o touchId
                    // (sumiu da lista, só restou Ended/Canceled/
                    // None, ou só há slot estrangeiro reusando o
                    // id): o dedo soltou/foi cancelado e o
                    // PointerUp se perdeu. Latched: se o id
                    // reaparecer vivo no poll seguinte é dedo novo.
                    m_OwnerProvenDeadLatch = true;
                    return true;
                }
                if (bestIsBegan)
                    m_OwnerBeganSeenFrame = Time.frameCount;
                else
                    m_OwnerTouchEstablished = true;
                // Primeira vista viva aceita sem carimbo do Down:
                // carimba agora, do slot vencedor (slot nascido
                // após o Down já foi recusado acima).
                StampOwnerTouchIdentity(best);
                NoteOwnerTouchSeen(bestPosition);
                return false;
            }
            if (m_OwnerDevice is Mouse mouse)
            {
                // Solto é definitivo: reclicar em outro controle
                // entre os polls não ressuscita este dono (senão
                // o clique estranho bloqueava o toque de mira de
                // outro dedo enquanto estivesse abaixado). Idem
                // soltar e reclicar DENTRO de um hitch, sem poll
                // ver o botão solto: wasPressedThisFrame fora do
                // frame do Down é clique novo — o press do dono
                // só lê wasPressed no frame em que o Down foi
                // despachado. Exigir posse estabelecida deixava
                // buraco: poll no frame do Down via o press sem
                // estabelecer, dono soltava (Up perdido) e
                // reclicava em outro controle no hitch, e o poll
                // seguinte adotava o clique estranho como dono
                // (estabelecendo nele) e bloqueava a mira.
                bool dead = !mouse.added
                    || !mouse.leftButton.isPressed
                    || (mouse.leftButton.wasPressedThisFrame
                        && Time.frameCount != m_OwnerDownFrame);
                if (!dead && !mouse.leftButton.wasPressedThisFrame)
                    m_OwnerTouchEstablished = true;
                if (dead) m_OwnerProvenDeadLatch = true;
                return dead;
            }
            if (m_OwnerDevice is Pen pen)
            {
                // Mesmo anti-reuso do mouse, na ponta da caneta:
                // press novo fora do frame do Down é gesto
                // estranho reusando a ponta, mesmo sem posse
                // estabelecida (ver mouse acima).
                bool dead = !pen.added || !pen.tip.isPressed
                    || (pen.tip.wasPressedThisFrame
                        && Time.frameCount != m_OwnerDownFrame);
                if (!dead && !pen.tip.wasPressedThisFrame)
                    m_OwnerTouchEstablished = true;
                if (dead) m_OwnerProvenDeadLatch = true;
                return dead;
            }
            // Dispositivo conhecido mas não pollável aqui (outro
            // tipo de ponteiro): removido no meio do gesto é morto
            // comprovado — sem isto o dono fantasma bloqueava todo
            // toque futuro. Presente, só-eventos (nunca esquecer
            // por não conseguir conferir o botão dele).
            if (m_OwnerDevice != null)
            {
                bool dead = !m_OwnerDevice.added;
                if (dead) m_OwnerProvenDeadLatch = true;
                return dead;
            }
            return false; // sem dispositivo conhecido: só-eventos
        }

        // Registra posição/tempo do dedo dono visto vivo (base da
        // continuidade no próximo poll; ver m_OwnerLastTouchPosition).
        private void NoteOwnerTouchSeen(Vector2 position)
        {
            m_OwnerLastTouchPosition = position;
            m_OwnerLastTouchSeenAt = Time.unscaledTime;
        }

        // O dedo pode ter ido da última posição viva até aqui no
        // intervalo decorrido? Folga base + velocidade máxima ×
        // dt (ver constantes). !(<=) pega NaN: posição não-finita
        // não prova ser o dono.
        private bool OwnerTouchJumpPlausible(Vector2 position)
        {
            float elapsed = Mathf.Max(0f,
                Time.unscaledTime - m_OwnerLastTouchSeenAt);
            float allowance = TouchJumpBaseAllowancePx
                + TouchMaxSpeedPxPerSecond * elapsed;
            return (position - m_OwnerLastTouchPosition)
                .sqrMagnitude <= allowance * allowance;
        }

        /// <summary>
        /// Watchdog do dono por frame: PointerUp perdido (cancelamento
        /// do sistema, EventSystem recriado, troca de cena sem
        /// descarregar) não deixa o visual "pressionado" eterno nem
        /// bloqueia o próximo toque. Confirma em 2 polls seguidos
        /// (mesma regra do tiro-joystick): no soltar normal o
        /// EventSystem entrega o PointerUp ainda neste frame e a ordem
        /// Update×EventSystem não é garantida; com o Up perdido o
        /// custo é 1 frame a mais de dono. A morte provada no 1º
        /// poll fica latched, então dedo estranho reusando o
        /// touchId (ou mouse reclicado) no 2º poll não zera a
        /// contagem nem é adotado como dono. Só limpa o rastreio — a
        /// mira (toggle) nunca liga/desliga por poll, sem ADS
        /// fantasma. A poda síncrona no PointerDown cobre o toque
        /// novo que chegar antes da confirmação.
        /// </summary>
        private void PollOwnerPointer()
        {
            if (!m_HasOwnerPointer) return;
            if (!OwnerProvenDead())
            {
                m_OwnerDeadPollCount = 0;
                return;
            }
            m_OwnerDeadPollCount++;
            if (m_OwnerDeadPollCount >= 2)
                ForgetPointer();
        }

        /// <summary>
        /// Publica o espelho da mira no HudInputBridge (AimingHeld), a
        /// metade que faltava do "mirar cancela a corrida": entrar na
        /// mira já desligava SprintHeld na borda (HudAimState), mas sem
        /// este espelho publicado, tocar correr JÁ mirando religava a
        /// corrida automática mirando — o setter de SprintHeld só
        /// recusa religar com AimingHeld ligado. HudAimState.SetAiming
        /// publica na borda; este botão republica em NÍVEL como rede:
        /// AimingChanged cobre
        /// qualquer escritor de HudAimState (morte/mochila/arma/
        /// integrador desligando por fora), OnEnable/OnDisable/Update
        /// cobrem os caminhos em que o evento não chega aqui (handler
        /// desassinado no OnDisable, estado ligado por fora com o botão
        /// desativado). Espelho divergente travaria o correr, por isso
        /// ele sempre copia HudAimState.Aiming, nunca um valor próprio;
        /// escrever o mesmo valor é no-op (o setter de AimingHeld=true
        /// cancela o correr, o de false não religa nada).
        /// </summary>
        private static void PublishAimingMirror()
        {
            if (HudInputBridge.AimingHeld != HudAimState.Aiming)
                HudInputBridge.AimingHeld = HudAimState.Aiming;
        }

        private void OnEnable()
        {
            // Dono de antes de um disable improvável não sobrevive à
            // reativação (o OnDisable já esqueceu; isto é a rede).
            ForgetPointer();
            HudAimState.AimingChanged += OnAimingChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            // Cortes síncronos (borda, sem esperar o Update): menu
            // abrindo, punho no card e slot sem arma no inventário
            // rápido encerram mira+dono NO ATO — inclusive num ciclo
            // abre-e-fecha / punho-e-arma inteiro entre dois Updates,
            // que o predicado em nível não enxergaria (no poll
            // seguinte já lê Playing/armado e a mira atravessaria o
            // menu/punho ligada). WeaponCardState deduplica a
            // assinatura; ItemSlotTapped é evento estático comum,
            // desassinado no OnDisable antes de qualquer reassinatura.
            WeaponCardState.Changed += OnWeaponCardChanged;
            HudInputBridge.ItemSlotTapped += OnItemSlotTapped;
            EnsureMenuSubscription();
            // Não esperar o primeiro Update: mira ligada por fora com o
            // botão desativado (ou herdada de outra cena) e agora sem
            // poder mirar (menu/morto/sem jogador/slot sem arma) desliga
            // já na reativação, sem um frame de zoom preso; podendo
            // mirar, o espelho republicado cancela corrida religada
            // nesse meio-tempo. Na construção do HUD a mira está
            // desligada e isto é no-op.
            if (HudAimState.Aiming && !CanAimNow())
                HudAimState.SetAiming(false);
            else if (HudAimState.Aiming && HudInputBridge.SprintHeld)
                // Mirando e podendo mirar: corrida religada enquanto o
                // botão estava desativado cai já na reativação.
                HudInputBridge.SprintHeld = false;
            // Baseline da geração para mira herdada/ligada por fora
            // com o botão desativado (o AimingChanged não chegou
            // aqui): sem isto o watchdog de geração do Update não
            // teria com o que comparar até o próximo toque. MAS
            // baseline existente divergente é morte/respawn enquanto
            // desativado: NÃO adotar a geração nova por cima (isso
            // apagava a evidência e a mira atravessava a morte) —
            // desliga, igual ao watchdog. Só adota sem baseline.
            if (HudAimState.Aiming && m_HasAimGeneration
                && HudLocalPlayer.Generation != m_AimGeneration)
                HudAimState.SetAiming(false);
            else if (HudAimState.Aiming && !m_HasAimGeneration)
            {
                m_AimGeneration = HudLocalPlayer.Generation;
                m_HasAimGeneration = true;
            }
            PublishAimingMirror();
            RefreshVisual();
        }

        private void OnDisable()
        {
            HudAimState.AimingChanged -= OnAimingChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            WeaponCardState.Changed -= OnWeaponCardChanged;
            HudInputBridge.ItemSlotTapped -= OnItemSlotTapped;
            UnsubscribeMenu();
            ForgetPointer();
            // Botão desativado/destruído não pode deixar a mira ligada: sem
            // ele o jogador não tem como desligar, o Update abaixo para de
            // vigiar slot/morte e o handler de sceneUnloaded acabou de ser
            // desassinado — o zoom da Frente 8 ficaria preso. Idempotente
            // com o Reset do OnSceneUnloaded (SetAiming sem mudança é
            // no-op). O HudBootstrap não desativa o botão (só CanvasGroup),
            // então isto não interfere no uso normal.
            HudAimState.Reset();
            // O handler já foi desassinado acima: sem republicar aqui, o
            // espelho AimingHeld ficaria true com a mira desligada e o
            // correr seria recusado para sempre.
            PublishAimingMirror();
            // Idem o visual: sem o handler, o Reset acima não
            // refrescou o disco — sem dono p/ o ForgetPointer
            // refrescar, o botão desativado (visível atrás da
            // mochila) ficava com o disco "mirando" em hip.
            RefreshVisual();
        }

        private void OnDestroy()
        {
            // Rede: destruído sem OnDisable prévio não vaza assinatura
            // estática apontando p/ objeto morto (menu/punho/slot
            // chamariam handler de botão destruído). -= repetido é
            // no-op; UnsubscribeMenu já zera o campo no OnDisable.
            WeaponCardState.Changed -= OnWeaponCardChanged;
            HudInputBridge.ItemSlotTapped -= OnItemSlotTapped;
            UnsubscribeMenu();
            ForgetPointer();
            // Não reseta a mira aqui (destruir um duplicado desativado
            // não pode desligar a mira do botão vivo; o caminho normal
            // já resetou no OnDisable), mas o espelho nunca pode ficar
            // divergente do estado real travando o correr.
            PublishAimingMirror();
        }

        private void OnAimingChanged(bool aiming)
        {
            // Ligou (por qualquer escritor): baseline da geração é a
            // de agora, para morte/respawn/troca de identidade a
            // partir daqui derrubarem a mira no Update mesmo num
            // ciclo inteiro entre frames. Desligar não limpa o
            // baseline: com dedo dono ainda abaixado ele continua
            // valendo para encerrar o gesto na morte.
            if (aiming)
            {
                m_AimGeneration = HudLocalPlayer.Generation;
                m_HasAimGeneration = true;
                // ADS ligado por fora já sem poder mirar (menu/
                // mochila/personalização, punho/slot sem arma, morto/
                // sem jogador): corta NO ATO, sem esperar o watchdog
                // do Update/LateUpdate renderizar um frame de zoom
                // fantasma. Reentrante seguro (HudAimState entrega
                // o hip a todos dentro desta chamada); o gesto em
                // curso encerra junto, dedo segurado não religa.
                // No Toggle do próprio PointerDown o CanAimNow já
                // passou neste evento, então isto só dispara se o
                // estado mudou durante o dispatch.
                if (!CanAimNow())
                {
                    EndAimGestureNow();
                    return;
                }
            }
            // Qualquer escritor de HudAimState (toque daqui, morte,
            // mochila, troca de arma, integrador) mantém o espelho — e
            // com ele a trava do correr — em sincronia no mesmo ato.
            PublishAimingMirror();
            RefreshVisual();
        }

        // ---- Cortes síncronos menu/punho/slot (ver OnEnable) ----
        // Todos convergem p/ o mesmo encerramento do watchdog:
        // mira desligada + dono esquecido, sem religar ao voltar
        // (fechar menu, rearmar, voltar p/ arma exige toque novo).
        // Idempotentes e seguros reentrantes: SetAiming(false) com
        // mira já desligada é no-op e ForgetPointer sem dono também.
        private void EndAimGestureNow()
        {
            if (HudAimState.Aiming)
                HudAimState.SetAiming(false);
            ForgetPointer();
            RefreshVisual();
        }

        private void OnMenuStateChanged(GameManager.MenuStates state)
        {
            // Qualquer estado fora de Playing (Paused/Menu) corta no
            // ato; voltar p/ Playing não religa nada.
            if (state != GameManager.MenuStates.Playing)
                EndAimGestureNow();
        }

        private void OnWeaponCardChanged()
        {
            // Punho/desarmado no card corta já na borda, sem esperar
            // a sentinela SelectedSlot=4 nem o próximo Update; troca
            // arma→arma (armado segue true) não mexe na mira. Pin da
            // rodada ou estado vivo desarmado basta: punho escolhido
            // por handler anterior nesta mesma rodada (pin ainda
            // armado) corta já aqui, sem esperar a rodada final.
            if (!WeaponCardState.IsArmed
                || !WeaponCardState.LatestSnapshot.IsArmed)
                EndAimGestureNow();
        }

        private void OnItemSlotTapped(int slot)
        {
            // Kit/energético/granada (0..2) e punho (4) cortam no
            // ato do toque; slot arma (3) não religa mira desligada.
            if (slot != 3)
                EndAimGestureNow();
        }

        private void EnsureMenuSubscription()
        {
            GameManager manager = GameManager.Instance;
            if (m_HasGameManagerBaseline
                && ReferenceEquals(m_SubscribedGameManager, manager))
                return;
            bool identityChanged = m_HasGameManagerBaseline;
            UnsubscribeMenu();
            m_SubscribedGameManager = manager;
            m_HasGameManagerBaseline = true;
            if (!ReferenceEquals(manager, null))
                manager.MenuStateChanged += OnMenuStateChanged;
            // Sessão/cena trocou sob mira/dedo dono: encerra como
            // menu (ver baseline). Assinar antes de encerrar: um
            // handler reentrante que abra o menu da instância nova
            // já cai no corte síncrono, sem janela.
            if (identityChanged
                && (HudAimState.Aiming || m_HasOwnerPointer))
                EndAimGestureNow();
        }

        private void UnsubscribeMenu()
        {
            if (!ReferenceEquals(m_SubscribedGameManager, null))
                m_SubscribedGameManager.MenuStateChanged
                    -= OnMenuStateChanged;
            m_SubscribedGameManager = null;
            m_HasGameManagerBaseline = false;
        }

        private void OnSceneUnloaded(Scene scene)
        {
            // Troca de cena (menu/lobby/outra partida): não carregar a mira
            // ligada para a cena seguinte — o zoom da Frente 8 ficaria preso
            // sem jogador. O toque que ligou já era da cena anterior.
            ForgetPointer();
            HudAimState.Reset();
            RefreshVisual();
        }

        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) ResetAimOnBackground(); }
        private void OnApplicationPause(bool paused) { if (paused) ResetAimOnBackground(); }

        /// <summary>
        /// App em segundo plano (pause/perda de foco): esquece o dono E
        /// desliga a mira, igual abrir menu/mochila (SetAiming(false) sem
        /// religar ao fechar). Só esquecer o dono deixava a mira
        /// sobreviver ao background: voltar ao jogo já mirando, com o
        /// zoom preso, sem o jogador pedir de novo. Reset é idempotente
        /// (sem evento se já desligada) e voltar exige toque novo, como
        /// no menu — nada enfileirado religa ao voltar. Não interfere
        /// no tiro mirando em uso normal: só roda
        /// na transição para segundo plano, quando o gameplay já parou.
        /// </summary>
        private void ResetAimOnBackground()
        {
            ForgetPointer();
            HudAimState.Reset();
            // Sem dono e mira já desligada, nenhum dos dois acima
            // refresca: disco nunca volta do background "mirando".
            RefreshVisual();
        }

        private void Update()
        {
            WatchdogAimState();
            // Watchdogs do dono (o toggle já foi aplicado no
            // PointerDown; isto só evita o visual "pressionado" eterno
            // e o próximo toque bloqueado se o PointerUp nunca
            // chegar): poll do dispositivo real do dono, HUD ocultado
            // pelo HudBootstrap via CanvasGroup, ou EventSystem sumido
            // no meio do toque. O poll é só do Update: a confirmação
            // em 2 polls conta frames, não fases do mesmo frame.
            PollOwnerPointer();
            ForgetOwnerIfHudInoperable();
        }

        private void LateUpdate()
        {
            // Mesmo watchdog em nível DEPOIS de todos os Updates:
            // morte/punho/slot/menu/mochila que mudaram depois do
            // Update daqui neste frame caem antes do desenho, sem
            // um frame renderizado de ADS fantasma em hip/morto/
            // menu. Sem o poll do dono (ver Update).
            WatchdogAimState();
            ForgetOwnerIfHudInoperable();
        }

        private void ForgetOwnerIfHudInoperable()
        {
            if (!IsPressed) return;
            if (EventSystem.current == null || !IsHudOperable())
                ForgetPointer();
        }

        private void WatchdogAimState()
        {
            // GameManager pode nascer/trocar depois do OnEnable
            // (cena/sessão): reconcilia a assinatura do corte de menu
            // por identidade — ReferenceEquals, custo ~zero/frame.
            EnsureMenuSubscription();
            // Desligamento automático: sem arma equipada (punho
            // incluso), eliminado/sem vida, SEM jogador local ou com
            // menu/pause/mochila/personalização abertos, não há o que
            // mirar — desliga em
            // vez de deixar o zoom preso (abrir o
            // menu mirando e voltar ainda mirando era o bug: o template
            // suprime o input, mas o estado de mira sobrevivia). Mesmo
            // predicado da guarda do PointerDown (CanAimNow, onde o caso
            // "sem jogador local"/despawn está documentado). Não religa
            // ao voltar para a arma, ao renascer nem ao fechar o menu;
            // ver cabeçalho. Sem poder mirar, o dono é esquecido junto:
            // morte NÃO desliga o CanvasGroup (o HUD segue interativo
            // com o jogador presente) nem desativa este componente,
            // então sem isto um PointerUp perdido na morte/menu/troca
            // para punho/slot deixava pointerId fantasma prendendo o
            // visual em "pressionado" e bloqueando todo toque futuro
            // com id diferente. Dedo que continua abaixado através da
            // morte/menu não retoma nada ao voltar: exige toque novo,
            // mesma semântica do guarda de botões de ação. Só avalia o
            // predicado com mira ligada ou dedo rastreado (custo zero
            // no caminho ocioso, como antes).
            // Geração primeiro: morte+respawn (ou despawn+respawn,
            // troca de sessão) inteiros entre dois Updates já leem
            // "vivo e podendo mirar" no CanAimNow, mas a mira e o
            // dedo dono são da vida anterior — atravessar a morte
            // mirando, ou com pointer fantasma do gesto pré-morte
            // bloqueando o próximo toque, é o preso que o predicado
            // em nível não vê. Divergiu: desliga e esquece o dono;
            // voltar a mirar exige toque novo já na vida nova.
            if ((HudAimState.Aiming || IsPressed) && m_HasAimGeneration
                && HudLocalPlayer.Generation != m_AimGeneration)
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
            }
            else if ((HudAimState.Aiming || IsPressed) && !CanAimNow())
            {
                if (HudAimState.Aiming)
                    HudAimState.SetAiming(false);
                ForgetPointer();
            }
            else if (HudAimState.Aiming && HudInputBridge.SprintHeld)
                // Nível, não só borda: mirando, corrida ligada por
                // qualquer caminho (toque correr já mirando, escritor
                // externo) cai no frame seguinte em vez de correr
                // mirando. Sair da mira não religa; religar é tocar
                // correr de novo, sem mirar.
                HudInputBridge.SprintHeld = false;
            // Espelho em nível também: divergência (escrita externa com
            // o botão desativado) se corrige sozinha, sem travar nem
            // liberar o correr por engano.
            PublishAimingMirror();
        }

        /// <summary>
        /// HUD operável p/ este botão? Sobe TODOS os CanvasGroups
        /// ancestrais (interactable E blocksRaycasts, respeitando
        /// ignoreParentGroups; mesmo padrão do ActionButton) em vez
        /// de cachear só o mais próximo: o grupo do elemento
        /// (opacidade da personalização) pode seguir interactable
        /// com a raiz do HUD oculta/inoperável, e o cache ficava
        /// preso num ancestral velho após reparent/rebuild — dono
        /// sem dispositivo pollável (legado) nunca era esquecido
        /// com o HUD escondido e bloqueava o toque seguinte.
        /// Roda na guarda do PointerDown e com dedo dono nos
        /// watchdogs (profundidade curta, sem alocação).
        /// </summary>
        private bool IsHudOperable()
        {
            for (Transform node = transform; node != null;
                 node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null) continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        /// <summary>
        /// Feedback discreto, sem brilho: mirando = disco um passo mais
        /// claro (leitura do agachar ativo) e ícone em branco cheio;
        /// pressionado = escurece e encolhe levemente, como os demais botões.
        /// </summary>
        private void RefreshVisual()
        {
            // Pode ser chamado do OnEnable antes do Create preencher os
            // campos (AddComponent dispara OnEnable na hora), ou do
            // OnDestroy com os filhos já destruídos.
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            bool pressed = IsPressed;
            bool aiming = HudAimState.Aiming;

            m_Background.sprite = aiming ? BackgroundActive : BackgroundNormal;
            m_Background.color = pressed
                ? new Color(0.72f, 0.72f, 0.72f, 1f)
                : Color.white;
            m_Icon.color = new Color(1f, 1f, 1f, aiming ? 1f : 0.95f);
            float scale = pressed ? 0.94f : 1f;
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
