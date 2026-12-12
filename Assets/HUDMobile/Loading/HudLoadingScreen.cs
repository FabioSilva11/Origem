using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Loading
{
    /// <summary>
    /// Tela de loading simples (pedido do Fabio, 2026-12-11): cobre a tela
    /// preta demorada da abertura e a espera entre tocar em Host/Client e
    /// entrar na partida, com o texto da etapa real embaixo.
    ///
    /// HONESTIDADE DAS ETAPAS — cada texto só aparece enquanto o sinal real
    /// correspondente é verdade (ver LOADING-TELA.md):
    ///   "Carregando o cenário..."  boot: overlay criado em BeforeSceneLoad,
    ///                              antes da primeira cena; sai depois que a
    ///                              cena carregou (sceneLoaded, ou polling da
    ///                              cena ativa se o evento se perder) e alguns
    ///                              frames já foram apresentados (menu
    ///                              pronto para toque). O teto de boot só
    ///                              libera com a cena carregada: sem cena
    ///                              não há menu atrás, liberar só revelaria
    ///                              a tela preta que este overlay cobre.
    ///                              Sem cena além do teto, o texto vira
    ///                              "O cenário está demorando para
    ///                              carregar..." (fato medido, sem causa
    ///                              inventada): o feedback não fica
    ///                              congelado igual ao do primeiro segundo,
    ///                              a barra continua e o overlay continua
    ///                              cobrindo — não há menu para onde sair
    ///                              nem toque que resolva, então não vira
    ///                              painel de falha. Cena carregada volta
    ///                              ao texto normal até apresentar. Em
    ///                              todo fade-out (boot, pós-falha e
    ///                              "Entrando na partida...") o raycast
    ///                              continua bloqueado até sumir: toque
    ///                              não atravessa overlay ainda opaco
    ///                              para acertar botão do menu ou do HUD
    ///                              às cegas — overlay visível, toque
    ///                              bloqueado, sem exceção por etapa.
    ///                              Idem teclado/gamepad: o botão de
    ///                              fundo não navega para trás do overlay
    ///                              e seleção prévia do menu/HUD é limpa
    ///                              enquanto ele está na tela, fade-out
    ///                              incluído até o alpha zerar (submit
    ///                              atrás do modal não dispara botão
    ///                              invisível; a saída da falha continua
    ///                              pelo toque/polling; ao sumir, a
    ///                              seleção do botão de fundo também é
    ///                              limpa para não prender o foco do
    ///                              menu num botão invisível). O menu e
    ///                              o HUD do template são UI Toolkit,
    ///                              cujo foco de teclado (Tab + Enter/
    ///                              Espaço) não passa pelo EventSystem:
    ///                              sem tirar o foco dos painéis abaixo
    ///                              do overlay, dava para focar o
    ///                              "Disconnect" durante "Preparando/
    ///                              Equipando..." e ativá-lo atrás da
    ///                              tela de loading — o foco é removido
    ///                              (Blur) enquanto o modal está na
    ///                              tela, fade-out incluído. Sem
    ///                              EventSystem na cena, o ponteiro do
    ///                              UI Toolkit também não é barrado
    ///                              pelo raycast do overlay, então as
    ///                              raízes dos painéis abaixo dele E
    ///                              todos os descendentes vão para
    ///                              pickingMode Ignore só enquanto o
    ///                              modal está na tela (Ignore só na
    ///                              raiz não barra os filhos: botão
    ///                              filho continuaria clicável atrás do
    ///                              overlay; valor original de cada
    ///                              elemento restaurado ao sair).
    ///   "Conectando..."            GameNetworkManager em Connecting.
    ///   "Preparando personagem..." Connected, mas o jogador local ainda
    ///                              não existe (spawn pendente).
    ///   "Equipando itens..."       jogador local existe com a conexão
    ///                              viva (Connecting/Connected), mas o
    ///                              loadout ainda não confirmou: o
    ///                              WeaponController ainda não apareceu
    ///                              ou está sem CurrentWeapon.
    ///   "Entrando na partida..."   jogador + arma prontos; exibição curta
    ///                              de transição e fade-out. Objeto local
    ///                              residual com a conexão morta
    ///                              (None/Failed) não é entrada: sem esse
    ///                              gate, dispensar a falha com o objeto
    ///                              ainda presente mostraria "Entrando..."
    ///                              sobre o menu de uma sessão encerrada.
    ///                              Troca do objeto do jogador já em
    ///                              partida (queda + reconexão + spawn
    ///                              entre dois Update, sem transição de
    ///                              conexão observada) rearma o loading:
    ///                              o "já entrou" da sessão velha não
    ///                              pula o Equipando/Entrando da nova
    ///                              nem suprime a falha dela; respawn
    ///                              no mesmo objeto não recobre. Entrada
    ///                              concluída ainda em Connecting (spawn
    ///                              do host antes do callback) não é
    ///                              desfeita pelo reset de tentativa
    ///                              nova enquanto o jogador estiver
    ///                              presente: sem isso o overlay voltava
    ///                              a "Entrando..." em loop, sem timeout
    ///                              nem toque que o dispensasse. Mas se
    ///                              essa entrada em Connecting for
    ///                              seguida de queda + reconexão + spawn
    ///                              reusando o MESMO objeto entre dois
    ///                              Update, objeto e estado observados
    ///                              não mudam (Connecting -> Connecting):
    ///                              só a Generation nova com o loadout
    ///                              de volta a não confirmado denuncia
    ///                              a época nova, e ela rearma o
    ///                              Equipando uma única vez — sem isso
    ///                              a sessão nova pulava o Equipando e
    ///                              o "já entrou" velho ainda suprimia
    ///                              o painel se ela caísse em seguida.
    ///                              Uma vez só porque Generation também
    ///                              avança em respawn/flicker de
    ///                              componente: confiar nela sem teto
    ///                              recobriria a cada flicker e a graça
    ///                              de equipar renovaria sem fim.
    ///   "Não foi possível conectar." falha detectada: Connecting -> Failed,
    ///                              None -> Failed observado (falha síncrona
    ///                              dentro do frame: no template, Failed só é
    ///                              atribuído depois de Connecting, então
    ///                              observar Failed implica tentativa que
    ///                              falhou; dispensar a falha normaliza
    ///                              Failed -> None — menu e guarda de
    ///                              início tratam os dois igual — senão o
    ///                              retry síncrono faria Failed -> Failed
    ///                              entre dois Update e sumiria em
    ///                              silêncio) ou Connecting -> None (assíncrona:
    ///                              o disconnect local volta o estado para None
    ///                              sem nunca passar por Failed — sem tratar
    ///                              isso o overlay sumia em silêncio). Depois de
    ///                              Connected, a queda antes de entrar é
    ///                              "Conexão perdida.". A mensagem fica até o
    ///                              toque, que devolve o menu (onde tentar de
    ///                              novo já existe). O toque é lido pelo botão
    ///                              de fundo E por polling do InputSystem
    ///                              (projeto InputSystem-only; ponteiro e
    ///                              teclas de submit): se a cena não
    ///                              tiver EventSystem/módulo de toque, o
    ///                              polling é a única saída do painel — sem
    ///                              ele o jogador ficaria preso na falha. O
    ///                              polling roda depois do ResolveStage do
    ///                              frame: sucesso tardio ou a queda que
    ///                              converte o timeout na falha real, no
    ///                              mesmo frame do release, vencem o toque
    ///                              em vez de serem dispensados por ele.
    ///                              Os dois caminhos disparam no release
    ///                              e passam pelo mesmo handler com
    ///                              debounce, então um toque físico nunca
    ///                              age duas vezes — nem segurado além do
    ///                              debounce (o segundo disparo
    ///                              dispensaria o "Voltando ao menu..."
    ///                              recém-aberto). Toque nos
    ///                              primeiros 0,5s do painel também é
    ///                              ignorado: quem tocava impaciente
    ///                              durante a espera não dispensa a falha
    ///                              no release sem ter lido a mensagem.
    ///                              A guarda vale pelo início do toque,
    ///                              não pelo release: os dois caminhos só
    ///                              disparam ao soltar, então um dedo
    ///                              apertado durante a espera (ou dentro
    ///                              dos 0,5s) e solto depois da guarda
    ///                              dispensaria a falha do mesmo jeito —
    ///                              o início de todo toque é observado
    ///                              (ObservePressBegin) e release de
    ///                              toque começado antes do fim da
    ///                              guarda é ignorado; o próximo toque,
    ///                              já com a mensagem lida, passa.
    ///                              Depois de dispensar uma falha, o
    ///                              fade-out continua
    ///                              bloqueando raycast até sumir: um toque
    ///                              rápido de repetição não atravessa para
    ///                              o botão do menu atrás. Sem causa
    ///                              inventada e sem
    ///                              "Reconectando..." — não há reconexão
    ///                              automática. Hoje não há botão Cancelar
    ///                              durante Connecting e o overlay bloqueia o
    ///                              menu, então Connecting -> None com o
    ///                              overlay na tela não é escolha do jogador;
    ///                              se um Cancelar for criado, ele precisa
    ///                              limpar este latch antes do Disconnect().
    ///   Painel de timeout         etapa de espera (Conectando/Preparando)
    ///                              estourou o teto de segurança: NÃO sai
    ///                              direto para o menu — em Connecting o menu
    ///                              atrás está morto (botões desabilitados e
    ///                              StartHost/StartClient rejeitados pela
    ///                              guarda de estado do GameNetworkManager),
    ///                              então sair sem desconectar prenderia o
    ///                              jogador num menu que não responde. Em vez
    ///                              disso mostra "demorou demais. Toque para
    ///                              voltar ao menu."; o toque desconecta pela
    ///                              API existente (NotifyLeavingOnPurpose +
    ///                              GameNetworkManager.Disconnect, como o
    ///                              botão Disconnect do menu; sem manager do
    ///                              template, NetworkManager.Shutdown) e o
    ///                              painel só sai quando o estado volta a
    ///                              None/Failed ("Voltando ao menu..." até
    ///                              lá; tocar de novo repete a tentativa e,
    ///                              se o shutdown passar de 15s, o texto
    ///                              passa a convidar esse novo toque).
    ///                              Sucesso tardio vence o painel: jogador
    ///                              spawnado (mesmo se o estado ainda não
    ///                              virou Connected — spawn do host pode
    ///                              preceder o callback), ou Connecting ->
    ///                              Connected
    ///                              (aí "Preparando personagem..." ganha o
    ///                              próprio teto). Se a conexão cair com o
    ///                              painel na tela, a mensagem vira a falha
    ///                              real acima e o toque só dispensa. Queda
    ///                              + nova tentativa entre dois Update
    ///                              (Connected -> Connecting observado, só
    ///                              possível passando por None/Failed)
    ///                              também limpa o painel: ele é da sessão
    ///                              velha e não pode ficar sobre a nova.
    ///                              Idem no "Voltando ao menu...": como o
    ///                              Disconnect do template atribui None
    ///                              síncrono, Connecting/Connected
    ///                              observado depois dele é tentativa nova
    ///                              (mesmo sem o None intermediário ser
    ///                              visto, ex.: Connecting -> Connecting
    ///                              já com sucesso do host) e limpa o
    ///                              painel em vez de prender a sessão nova
    ///                              atrás dele.
    /// Toda transição de conexão e de etapa é logada com o prefixo
    /// "[Loading]" (diagnóstico no aparelho; sem log por frame).
    /// Não há porcentagem: nenhum desses sinais mede progresso fracionário,
    /// então o indicador é uma barra indeterminada (segmento deslizante),
    /// sem número nenhum.
    ///
    /// LIMITES: antes do primeiro frame do Unity quem cobre é o splash do
    /// Unity (a carga síncrona da primeira cena bloqueia a thread principal;
    /// nenhum Canvas nosso renderiza durante ela). Este overlay entra no
    /// primeiro frame renderizável e cobre daí em diante.
    ///
    /// O menu de sessão (Start Host/Client) precisa continuar tocável, por
    /// isso o overlay SAI ao fim do boot e só VOLTA quando a conexão começa
    /// — cobrir o menu até o jogador existir prenderia o Fabio sem como
    /// iniciar a partida. Timeout de conexão/spawn mostra o painel de
    /// falha acima (nunca prender o usuário atrás do overlay nem num
    /// menu morto); só o teto de boot libera direto, pois ali ainda não
    /// há sessão para desconectar.
    ///
    /// SAFE AREA: o fundo opaco cobre a tela crua inteira (inclusive
    /// atrás de notch/gestos — é ele que esconde a tela preta), mas
    /// título, barra e texto da etapa vivem num filho ancorado em
    /// Screen.safeArea, como a raiz do HUD (HudBootstrap.ApplySafeArea):
    /// as posições de sempre (centro, 150/96 px de referência) passam a
    /// contar de dentro da área segura, então nada fica sob o notch nem
    /// sob a barra de gestos. O fundo do painel de falha acompanha o
    /// texto (mesma âncora de sempre, só dentro da área segura) para
    /// continuar atrás dele; textos, timeouts e o toque não mudam.
    /// Rotação/resize reaplica no Update, escrevendo só quando muda.
    /// A escala de referência é calculada das constantes do scaler
    /// (não lida de Canvas.scaleFactor, que pode não ter assentado
    /// no primeiro frame), então o clamp já vale no frame inicial.
    /// Safe area vazia/inválida cai para a tela inteira, âncoras são
    /// clampadas em 0..1 e as larguras de painel/texto/barra são
    /// limitadas à largura segura (split-screen estreito); o texto da
    /// etapa usa wrap + best-fit com teto no tamanho de sempre, para a
    /// mensagem longa de falha nunca vazar do painel. Altura segura
    /// curta (split-screen) também é clampada: etapa/painel/barra
    /// sobem/encolhem dentro dela (centro e altura, mesmo em altura
    /// segura mínima) e o título some — a etapa real é a
    /// informação, o título é enfeite.
    ///
    /// Arquivo próprio, registro próprio (BeforeSceneLoad): não edita
    /// HudBootstrap, cenas, esqueleto, animações nem arma.
    /// </summary>
    public sealed class HudLoadingScreen : MonoBehaviour
    {
        // Textos das etapas (constantes: sem alocação por frame).
        private const string k_CarregandoCenario = "Carregando o cenário...";
        // Boot sem cena além do teto: só o fato medido (demorou), sem
        // causa inventada e sem painel de falha — não há menu atrás
        // para onde o toque pudesse voltar.
        private const string k_CarregandoCenarioLento =
            "O cenário está demorando para carregar...";
        private const string k_Conectando = "Conectando...";
        private const string k_PreparandoPersonagem = "Preparando personagem...";
        private const string k_EquipandoItens = "Equipando itens...";
        private const string k_EntrandoNaPartida = "Entrando na partida...";
        // Falha honesta (textos de LOADING-TEXTOS.md) + saída real: o toque
        // devolve o menu que já está atrás do overlay.
        private const string k_FalhaConectar =
            "Não foi possível conectar. Toque para voltar ao menu.";
        private const string k_FalhaPerdida =
            "Conexão perdida. Toque para voltar ao menu.";
        // Timeout: sem causa inventada, só o fato medido (a etapa estourou
        // o teto) + a saída real (toque desconecta e devolve o menu).
        private const string k_FalhaTimeoutConectar =
            "A conexão demorou demais. Toque para voltar ao menu.";
        private const string k_FalhaTimeoutPreparar =
            "O personagem demorou para entrar. Toque para voltar ao menu.";
        private const string k_VoltandoAoMenu = "Voltando ao menu...";
        // Shutdown que não termina: o toque já repetia a tentativa, mas o
        // texto não dizia isso — depois do teto, diz (sem causa inventada).
        private const string k_VoltandoAoMenuRetry =
            "Voltando ao menu... Toque para tentar de novo.";

        // Tempos de apresentação/segurança (não são progresso medido).
        private const float k_BootMinSeconds = 1.0f;      // leitura do texto + hitches iniciais
        private const int k_BootFramesAfterScene = 15;    // frames apresentados após sceneLoaded
        private const float k_BootTimeoutSeconds = 10f;   // cena carregada sem apresentar -> libera o menu
        private const float k_StageTimeoutSeconds = 30f;  // conexão/spawn travado -> painel de falha
        private const float k_EquipGraceSeconds = 8f;     // arma nunca veio -> entra mesmo assim
        private const float k_EnteringMinSeconds = 0.5f;  // transição legível antes do fade
        private const float k_FadeSeconds = 0.35f;
        private const float k_ReturnTimeoutSeconds = 15f; // shutdown travado -> convida novo toque
        private const float k_FailureTapGuardSeconds = 0.5f; // painel recém-aberto não é dispensado

        // CanvasScaler próprio (Build) e a escala que ele produz:
        // ApplySafeArea calcula a escala destas constantes em vez de
        // ler Canvas.scaleFactor, que no Build/primeiro frame pode
        // ainda não refletir a resolução — larguras clampadas com a
        // escala errada vazariam da safe area justamente no primeiro
        // frame apresentado.
        private const float k_RefWidth = 1672f;
        private const float k_RefHeight = 941f;
        private const float k_MatchWidthOrHeight = 0.5f;

        // Larguras de referência (px do CanvasScaler); ApplySafeArea as
        // limita à largura segura real (split-screen/janela estreita).
        private const float k_BarWidth = 520f;
        private const float k_PanelWidth = 1120f;
        private const float k_StageTextWidth = 1000f;

        private static HudLoadingScreen s_Instance;

        /// <summary>Overlay visível (ou em fade) agora. Para capturas/testes aguardarem sair.</summary>
        public static bool IsShowing =>
            s_Instance != null && s_Instance.m_Root != null && s_Instance.m_Root.activeSelf;

        private GameObject m_Root;
        private GameObject m_BackgroundButton; // único selecionável do modal
        private RectTransform m_SafeRoot; // título/barra/texto dentro da safe area
        private RectTransform m_TitleRect;
        private CanvasGroup m_Group;
        private Text m_StageText;
        private RectTransform m_StageRect;
        private RectTransform m_BarSegment;
        private RectTransform m_BarTrackRect;
        private GameObject m_BarTrack;     // some no painel de falha
        private RectTransform m_FailurePanelRect;
        private GameObject m_FailurePanel; // fundo do painel de falha

        private float m_ShownAt;          // unscaledTime em que o overlay (re)apareceu
        private string m_Stage;           // texto atual (null = escondido)
        private float m_StageSince;       // unscaledTime da entrada na etapa atual
        private bool m_SceneLoaded;       // primeira cena carregou
        private int m_FramesAfterScene;   // frames apresentados desde então
        private bool m_BootStuckLogged;   // log do boot sem cena já emitido
        private bool m_BootDone;          // boot liberou o menu
        private bool m_EnteredThisSession; // já entrou na partida nesta sessão
        // A entrada acima concluiu ainda em Connecting (spawn do host
        // antes do callback Connected): distingue o latch DESTA
        // tentativa do latch de uma sessão anterior já Connected, que
        // um Connecting novo tem de resetar (ver ResolveStage). Cai
        // assim que um estado != Connecting é observado.
        private bool m_EnteredWhileConnecting;
        // Rearme ambíguo já gasto nesta época de entrada em
        // Connecting: mesmo objeto com Generation nova e loadout não
        // confirmado rearma uma vez (queda+reconexão+spawn reusando
        // o objeto entre dois Update); Generation também avança em
        // respawn/flicker de componente, então sem este teto cada
        // flicker recobriria e renovaria a graça de equipar — a
        // prisão que o latch acima acabou de fechar, de volta pela
        // outra porta. Só sessão nova comprovada zera (fim
        // observado, tentativa nova sem jogador, troca de objeto).
        private bool m_SameObjectRearmUsed;
        private string m_TimedOutStage;   // etapa que já estourou o teto (não reaparece)
        private GameNetworkManager.ConnectionStates m_PrevConnection;
        private bool m_HasPrevConnection; // primeira leitura não é transição
        private string m_FailureStage;    // mensagem de falha aguardando toque
        private bool m_FailureNeedsDisconnect; // timeout: sessão viva atrás do painel
        private GameObject m_PlayerSeen;  // jogador local em acompanhamento
        private int m_PlayerGeneration = int.MinValue; // época do spawn acompanhado
        private WeaponController m_Weapons; // cache do jogador acompanhado
        private float m_PlayerSince;      // quando a época atual do jogador apareceu
        // Primeira aparição do jogador nesta sessão (teto duro da
        // graça de equipar); -∞ = ainda não apareceu / sessão acabou.
        private float m_PlayerFirstSeenAt = float.NegativeInfinity;
        private bool m_EquipGraceLogged;  // log da graça de equipar já emitido
        private float m_LastTapAt = -10f; // debounce botão+polling do toque
        // Início do último toque observado (ObservePressBegin). +∞ até o
        // primeiro: ativação por dispositivo não observado cai só na
        // guarda de tempo, nunca fica presa por um valor velho.
        private float m_LastPressBeganAt = float.PositiveInfinity;
        private bool m_FadeBlocksRaycasts; // fade-out (qualquer etapa) não deixa toque atravessar
        // Painéis UI Toolkit abaixo do overlay (menu/HUD do template):
        // cache para tirar o foco de teclado enquanto o modal está na
        // tela. Varredura na entrada do modal e a cada 0,25s enquanto
        // ele dura (documento novo, ex.: HUD do jogador que spawnou,
        // entra no cache sem varrer a cena todo frame).
        private UnityEngine.UIElements.UIDocument[] m_UiDocuments;
        private float m_NextUiDocumentScan;
        private bool m_WasModal;
        // pickingMode original dos elementos (raízes e descendentes)
        // postos em Ignore sem EventSystem (ver
        // EnforceModalInputBlock), para restaurar exatamente o que
        // cada elemento tinha ao sair do modal.
        private readonly System.Collections.Generic.Dictionary<
            UnityEngine.UIElements.VisualElement,
            UnityEngine.UIElements.PickingMode> m_PickingRestore =
            new System.Collections.Generic.Dictionary<
                UnityEngine.UIElements.VisualElement,
                UnityEngine.UIElements.PickingMode>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            if (s_Instance != null) return;
            var go = new GameObject("HudLoadingScreen");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<HudLoadingScreen>();
            try
            {
                s_Instance.Build();
            }
            catch (System.Exception exception)
            {
                // Overlay meio-construído é pior que overlay nenhum:
                // no player Linux o Build morreu no AddImage da barra
                // (alphaHitTestMinimumThreshold em textura não
                // legível, já corrigido no HudTheme) depois do fundo
                // opaco e antes do texto da etapa — sobrou tela
                // escura sem texto bloqueando o menu e um
                // NullReferenceException em ApplyStage a cada troca
                // de etapa (m_StageText nunca existiu), sem o
                // sceneLoaded assinado. Qualquer falha futura de
                // construção desmonta tudo: sem overlay o menu
                // continua alcançável, que é a saída real.
                Debug.LogError("[Loading] falha ao construir o overlay, " +
                               "desmontando (menu sem tela de loading): " +
                               exception);
                // enabled=false antes do Destroy (adiado): o Update
                // não roda nem um frame com os campos pela metade.
                s_Instance.enabled = false;
                s_Instance = null;
                Destroy(go);
                return;
            }
            SceneManager.sceneLoaded += s_Instance.OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            // Não deixar painel do menu/HUD com pickingMode Ignore se o
            // overlay morrer ainda modal (troca de cena forçada).
            RestorePickingModes();
            if (s_Instance == this) s_Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!m_SceneLoaded)
            {
                m_SceneLoaded = true;
                m_FramesAfterScene = 0;
                Debug.Log("[Loading] primeira cena carregada: " + scene.name);
            }
        }

        private void Build()
        {
            // Canvas próprio, acima do HUD (500) e do menu UI Toolkit.
            var canvasGo = new GameObject("HudLoadingCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution =
                new Vector2(k_RefWidth, k_RefHeight);
            scaler.matchWidthOrHeight = k_MatchWidthOrHeight;

            m_Root = new GameObject("LoadingRoot", typeof(RectTransform));
            m_Root.transform.SetParent(canvasGo.transform, false);
            var root = (RectTransform)m_Root.transform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            m_Group = m_Root.AddComponent<CanvasGroup>();

            // Fundo opaco no tom escuro do tema (Panel é translúcido; aqui
            // precisa cobrir a tela preta/cena pela metade).
            var bg = HudTheme.Rect(root, "Background",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Sprite nulo = quad branco tingido pela cor (fundo sólido).
            HudTheme.AddImage(bg, null,
                new Color(0.04f, 0.06f, 0.09f, 1f), raycast: true);
            // Toque no fundo só age na falha (volta ao menu); nas etapas de
            // espera é no-op — o overlay já bloqueava o menu de qualquer forma.
            var bgButton = bg.gameObject.AddComponent<Button>();
            bgButton.transition = Selectable.Transition.None;
            // Modal de verdade também p/ teclado/gamepad: navegação
            // automática a partir daqui alcançaria botão do menu/HUD
            // atrás do overlay e o submit o dispararia às cegas —
            // blocksRaycasts só barra ponteiro. Sem navegação, a
            // seleção (se houver) fica neste botão, cujo clique fora
            // da falha é no-op.
            bgButton.navigation = new Navigation
                { mode = Navigation.Mode.None };
            m_BackgroundButton = bg.gameObject;
            bgButton.onClick.AddListener(OnBackgroundTapped);

            // Filho ancorado na safe area (ApplySafeArea): título, barra
            // e texto contam as posições de sempre a partir dela, não da
            // tela crua — nada sob notch/barra de gestos. O fundo acima
            // continua na tela inteira. Começa cheio e o ApplySafeArea
            // no fim do Build já acerta antes do primeiro frame.
            m_SafeRoot = HudTheme.Rect(root, "SafeAreaRoot",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Título discreto no centro (da área segura).
            var title = HudTheme.RectAt(m_SafeRoot, "Title",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(800f, 110f), new Vector2(0f, 30f));
            m_TitleRect = title;
            var titleText = HudTheme.AddText(title, "origem", 72,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            // Largura segura estreita: encolhe dentro do retângulo em
            // vez de vazar para fora da safe area (teto = tamanho de
            // sempre, então em tela normal nada muda).
            titleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            titleText.verticalOverflow = VerticalWrapMode.Truncate;
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 12;
            titleText.resizeTextMaxSize = 72;

            // Barra indeterminada (sem %): trilho + segmento deslizante.
            var track = HudTheme.RectAt(m_SafeRoot, "BarTrack",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(k_BarWidth, 10f), new Vector2(0f, 150f));
            HudTheme.AddImage(track, HudTheme.RoundedPanel,
                new Color(1f, 1f, 1f, 0.15f));
            m_BarTrack = track.gameObject;
            m_BarTrackRect = track;
            m_BarSegment = HudTheme.RectAt(track, "BarSegment",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(k_BarWidth * 0.3f, 10f), Vector2.zero);
            HudTheme.AddImage(m_BarSegment, HudTheme.RoundedPanel,
                HudTheme.SelectedBorder);

            // Painel de falha: fundo atrás do texto da etapa, só visível
            // nas mensagens de falha/timeout (ApplyStage alterna). Sem
            // raycast: o toque atravessa e cai no botão de fundo.
            var panel = HudTheme.RectAt(m_SafeRoot, "FailurePanel",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(k_PanelWidth, 120f), new Vector2(0f, 96f));
            HudTheme.AddImage(panel, HudTheme.RoundedPanel,
                new Color(0.10f, 0.13f, 0.18f, 0.95f));
            m_FailurePanel = panel.gameObject;
            m_FailurePanelRect = panel;
            m_FailurePanel.SetActive(false);

            // Texto da etapa embaixo, como pedido. Wrap + best-fit (teto
            // = tamanho de sempre): a mensagem longa de falha quebra/
            // encolhe dentro do painel em janela estreita em vez de vazar
            // para fora da área segura; etapas curtas não mudam.
            var stage = HudTheme.RectAt(m_SafeRoot, "StageText",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(k_StageTextWidth, 112f), new Vector2(0f, 96f));
            m_StageRect = stage;
            m_StageText = HudTheme.AddText(stage, k_CarregandoCenario, 34,
                TextAnchor.MiddleCenter, HudTheme.TextDim);
            m_StageText.horizontalOverflow = HorizontalWrapMode.Wrap;
            // Truncate como última linha: o best-fit encolhe primeiro,
            // mas o texto nunca vaza do painel/safe area na vertical.
            m_StageText.verticalOverflow = VerticalWrapMode.Truncate;
            m_StageText.resizeTextForBestFit = true;
            // Piso baixo de propósito: em janela estreita E baixa o
            // piso de 16 truncava o fim da mensagem de falha (justo o
            // "Toque para voltar ao menu."); encolher mais mantém a
            // mensagem inteira, e em tela normal o best-fit nem chega
            // perto do piso.
            m_StageText.resizeTextMinSize = 10;
            m_StageText.resizeTextMaxSize = 34;

            m_Stage = k_CarregandoCenario;
            m_StageSince = Time.unscaledTime;
            m_ShownAt = Time.unscaledTime;
            // Safe area já no Build: o primeiro frame apresentado não
            // mostra título/barra/texto na tela crua nem por um frame.
            ApplySafeArea();
            Debug.Log("[Loading] overlay criado, etapa: " + m_Stage);
        }

        // PERFORMANCE (mesmo padrão do HudBootstrap): escrever as
        // âncoras da raiz segura todo frame suja o RectTransform pai de
        // título/barra/texto e força rebuild do canvas; só escreve
        // quando safe area/resolução realmente muda (rotação, dobra,
        // split-screen). A leitura por frame é barata e o Update roda
        // mesmo com o overlay oculto, então girar no menu já deixa a
        // próxima exibição ancorada certo.
        private Rect m_LastSafeArea;
        private int m_LastScreenWidth;
        private int m_LastScreenHeight;
        private float m_LastScaleFactor;
        private bool m_SafeAreaApplied;

        private void ApplySafeArea()
        {
            if (m_SafeRoot == null || Screen.width == 0 || Screen.height == 0) return;
            Rect sa = Screen.safeArea;
            // Safe area reportada fora da tela ou com NaN (aparelho/
            // driver defeituoso): clamp por borda antes de qualquer
            // conta — sem isso, xMin além da tela ancora a raiz segura
            // num retângulo de largura zero na borda (painel metade
            // fora da vista) e NaN envenena as âncoras (Clamp01(NaN)
            // devolve NaN). Borda NaN cai para a borda da tela.
            sa = Rect.MinMaxRect(
                ClampFinite(sa.xMin, 0f, Screen.width, 0f),
                ClampFinite(sa.yMin, 0f, Screen.height, 0f),
                ClampFinite(sa.xMax, 0f, Screen.width, Screen.width),
                ClampFinite(sa.yMax, 0f, Screen.height, Screen.height));
            // Safe area vazia/inválida (alguns aparelhos no primeiro
            // frame): tela inteira é o único palpite seguro — ancorar
            // num retângulo de área zero jogaria título/barra/texto
            // para um canto fora da vista.
            if (sa.width <= 0f || sa.height <= 0f)
                sa = new Rect(0f, 0f, Screen.width, Screen.height);
            // Escala determinística do CanvasScaler do Build
            // (ScaleWithScreenSize: média geométrica ponderada pelo
            // match), calculada da tela atual em vez de lida de
            // Canvas.scaleFactor: no Build/primeiro frame o scaler
            // pode ainda não ter assentado (scaleFactor inicial), e
            // clamp de largura/altura com a escala errada vazaria da
            // safe area no primeiro frame apresentado. Com as mesmas
            // constantes do Build, o valor é o que o scaler vai usar.
            float scale =
                Mathf.Pow(Screen.width / k_RefWidth,
                    1f - k_MatchWidthOrHeight) *
                Mathf.Pow(Screen.height / k_RefHeight,
                    k_MatchWidthOrHeight);
            if (m_SafeAreaApplied && sa == m_LastSafeArea
                && Screen.width == m_LastScreenWidth
                && Screen.height == m_LastScreenHeight
                && Mathf.Approximately(scale, m_LastScaleFactor))
                return;
            m_SafeAreaApplied = true;
            m_LastSafeArea = sa;
            m_LastScreenWidth = Screen.width;
            m_LastScreenHeight = Screen.height;
            m_LastScaleFactor = scale;
            // Frações da tela crua: valem para qualquer CanvasScaler,
            // pois âncora é fração do pai (que cobre a tela inteira).
            // Clamp: safe area reportada fora da tela não inverte âncora.
            m_SafeRoot.anchorMin = new Vector2(
                Mathf.Clamp01(sa.xMin / Screen.width),
                Mathf.Clamp01(sa.yMin / Screen.height));
            m_SafeRoot.anchorMax = new Vector2(
                Mathf.Clamp01(sa.xMax / Screen.width),
                Mathf.Clamp01(sa.yMax / Screen.height));
            m_SafeRoot.offsetMin = Vector2.zero;
            m_SafeRoot.offsetMax = Vector2.zero;

            // Larguras limitadas à área segura (em px de referência):
            // em landscape normal nada muda (1120/1000/520 cabem); em
            // split-screen/janela estreita o painel e a barra encolhem
            // para dentro da área segura em vez de vazar sob o notch.
            // Escala não-finita/zero (tela degenerada reportada pelo
            // aparelho): NaN <= 0 é falso e as larguras abaixo
            // virariam NaN, envenenando os RectTransforms. As
            // âncoras acima já valem; invalida o cache já gravado
            // para o próximo Update reaplicar as larguras quando a
            // tela voltar a ser válida (sem isso, uma escala válida
            // Approximately igual à inválida pularia a reaplicação
            // para sempre).
            if (!(scale > 0f) || float.IsInfinity(scale))
            {
                m_SafeAreaApplied = false;
                return;
            }
            float safeRefWidth = sa.width / scale;
            // Sem piso de largura: um piso (ex.: painel >= 320) vazaria
            // para fora de uma safe area mais estreita que ele — o clamp
            // é à largura segura real, mesmo que o texto encolha no
            // best-fit. Margem menor em janela estreita para sobrar
            // largura útil de leitura.
            float margin = safeRefWidth >= 640f ? 64f : 24f;
            float usable = Mathf.Max(0f, safeRefWidth - margin);
            float panelWidth = Mathf.Min(k_PanelWidth, usable);
            SetWidth(m_FailurePanelRect, panelWidth);
            // Margem interna proporcional em painel estreito: os 80 px
            // fixos zeravam o texto num painel de <= 80 px (a mensagem
            // de falha sumia, restando só o toque cego); em painel
            // normal (>= 400 px) a margem continua 80, como sempre.
            SetWidth(m_StageRect, Mathf.Min(k_StageTextWidth,
                Mathf.Max(0f, panelWidth -
                    Mathf.Min(80f, panelWidth * 0.2f))));
            float barWidth = Mathf.Min(k_BarWidth, usable);
            SetWidth(m_BarTrackRect, barWidth);
            SetWidth(m_BarSegment, barWidth * 0.3f);
            SetWidth(m_TitleRect, Mathf.Min(800f, usable));

            // Altura segura curta (split-screen/janela baixa): em altura
            // normal os valores abaixo reproduzem o layout de sempre
            // (etapa/painel a 96, barra a 150, título visível); curta,
            // etapa/painel/barra encolhem e sobem dentro da safe area
            // sem se sobrepor, e o título (enfeite) some para a etapa
            // real continuar legível.
            float safeRefHeight = sa.height / scale;
            // O piso de 48 px vazava da safe area quando ela tinha
            // menos de ~64 px de referência: a altura da etapa também
            // é limitada à altura segura (margem de 8 em cima/embaixo)
            // e o Y nunca passa do topo dela. Em altura normal os
            // tetos novos não mordem e o layout é o de sempre.
            float stageHeight = Mathf.Min(112f, Mathf.Min(
                Mathf.Max(48f, safeRefHeight * 0.36f),
                Mathf.Max(0f, safeRefHeight - 16f)));
            float stageY = Mathf.Min(96f, Mathf.Min(
                Mathf.Max(stageHeight * 0.5f + 8f, safeRefHeight * 0.22f),
                Mathf.Max(0f, safeRefHeight - stageHeight * 0.5f)));
            SetHeightAndY(m_StageRect, stageHeight, stageY);
            // Painel centrado no texto, mas com o centro clampado
            // dentro da safe area: em altura segura mínima (< ~16 px
            // de referência) stageY encosta no topo e o painel, mesmo
            // já encolhido à altura segura, vazava metade para fora
            // dela. Em altura normal o clamp não morde (centro =
            // stageY, como sempre).
            float panelHeight = Mathf.Min(120f,
                Mathf.Min(stageHeight + 8f, safeRefHeight));
            SetHeightAndY(m_FailurePanelRect, panelHeight,
                Mathf.Clamp(stageY, panelHeight * 0.5f,
                    Mathf.Max(panelHeight * 0.5f,
                        safeRefHeight - panelHeight * 0.5f)));
            // Barra também dentro da safe area curta: sem o teto ela
            // ficava acima do topo (sob o notch) justamente na janela
            // em que a etapa já tinha encolhido para caber. O Y da
            // barra é o CENTRO dela (pivot y=0,5 no Build, igual a
            // etapa/painel), então o clamp é
            // [altura/2, alturaSegura - altura/2]: o clamp de base
            // [0, alturaSegura - altura] deixava metade da barra
            // abaixo da safe area quando ela tinha menos de ~16 px
            // de referência (centro em 0). A altura também encolhe
            // ao vão acima do topo da etapa: em altura segura curta
            // esse vão é menor que os 10 px da barra e ela sobrepunha
            // o texto da etapa (a informação) em vez de encolher —
            // sem vão nenhum ela some, como o título. Altura
            // encolhida idem no segmento (o segmento tinha altura
            // fixa de 10 e vazava do trilho já encolhido). Em altura
            // normal o vão é grande e nada muda.
            float barGap = Mathf.Max(0f,
                safeRefHeight - (stageY + stageHeight * 0.5f));
            float barHeight = Mathf.Min(10f,
                Mathf.Min(safeRefHeight, barGap));
            SetHeightAndY(m_BarTrackRect, barHeight,
                Mathf.Clamp(
                    Mathf.Min(150f, stageY + stageHeight * 0.5f + 16f),
                    barHeight * 0.5f,
                    Mathf.Max(barHeight * 0.5f,
                        safeRefHeight - barHeight * 0.5f)));
            SetHeightAndY(m_BarSegment, barHeight, 0f);
            if (m_TitleRect != null)
            {
                bool showTitle = safeRefHeight >= 380f;
                if (m_TitleRect.gameObject.activeSelf != showTitle)
                    m_TitleRect.gameObject.SetActive(showTitle);
            }
        }

        // Mathf.Clamp com NaN devolve NaN; aqui NaN cai para o fallback
        // (a borda da tela) e infinito satura no clamp normalmente.
        private static float ClampFinite(float value, float min, float max,
            float fallback)
        {
            return float.IsNaN(value) ? fallback
                : Mathf.Clamp(value, min, max);
        }

        private static void SetHeightAndY(RectTransform rt, float height, float y)
        {
            if (rt == null) return;
            Vector2 size = rt.sizeDelta;
            if (Mathf.Abs(size.y - height) >= 0.5f)
                rt.sizeDelta = new Vector2(size.x, height);
            Vector2 pos = rt.anchoredPosition;
            if (Mathf.Abs(pos.y - y) >= 0.5f)
                rt.anchoredPosition = new Vector2(pos.x, y);
        }

        private static void SetWidth(RectTransform rt, float width)
        {
            if (rt == null) return;
            Vector2 size = rt.sizeDelta;
            if (Mathf.Abs(size.x - width) < 0.5f) return;
            rt.sizeDelta = new Vector2(width, size.y);
        }

        private void OnBackgroundTapped()
        {
            if (m_FailureStage == null) return;
            // Sinal real deste frame vence o toque, também neste
            // caminho: o polling já roda depois do ResolveStage do
            // Update, mas o clique do botão (EventSystem) pode
            // processar antes dele — tocar no painel de timeout no
            // frame em que a conexão caiu dispensava o painel sem a
            // falha real aparecer, e no frame do sucesso tardio
            // desconectava a sessão que acabou de entrar. Re-resolver
            // aqui converte timeout em falha real (guarda de 0,5s
            // abaixo barra este release) ou limpa o painel pelo
            // sucesso (aí não há mais o que dispensar). Chamado pelo
            // polling, é a segunda resolução do mesmo frame, sem
            // transição nova para logar nem latch para mexer.
            ApplyStage(ResolveStage());
            if (m_FailureStage == null) return;
            // Painel recém-aberto não aceita toque: o release de um toque
            // iniciado durante a espera (impaciência no "Conectando...")
            // cairia aqui e dispensaria a falha antes de ela ser lida —
            // exatamente o sumiço silencioso que o painel evita. A guarda
            // conta da entrada da mensagem atual na tela (m_StageSince,
            // renovado também quando o timeout vira a falha real); o
            // toque legítimo seguinte, já com a mensagem lida, passa.
            // "Voltando ao menu..." é exceção: a mensagem já foi lida
            // (foi o toque anterior que a abriu) e o texto de retry
            // convida tocar de novo — a guarda só engoliria esse toque
            // se ele caísse bem na troca para o texto de retry. O
            // debounce abaixo continua barrando o disparo duplo.
            // A guarda também olha o INÍCIO do toque: os dois caminhos
            // (botão de fundo e polling) chamam este handler no
            // release — sem o m_LastPressBeganAt, apertar durante a
            // espera e soltar depois dos 0,5s dispensava a falha sem
            // leitura, furando a guarda pelo release tardio.
            if (!IsReturningStage(m_FailureStage) &&
                m_Stage == m_FailureStage &&
                (Time.unscaledTime - m_StageSince < k_FailureTapGuardSeconds ||
                 m_LastPressBeganAt <
                     m_StageSince + k_FailureTapGuardSeconds))
                return;
            // Um toque físico pode chegar pelos dois caminhos (botão via
            // EventSystem e polling em PollFailureTap, ambos no release)
            // no mesmo frame ou em frames vizinhos: sem debounce, o
            // segundo disparo agiria
            // sobre o estado que o primeiro acabou de criar (ex.:
            // dispensar o "Voltando ao menu..." e revelar o menu com a
            // sessão ainda viva). 0,35s não atrapalha o novo toque
            // legítimo de retry, que o texto só convida após 15s.
            float now = Time.unscaledTime;
            if (now - m_LastTapAt < 0.35f) return;
            m_LastTapAt = now;

            var connection = ConnectionState();
            bool sessionActive =
                connection == GameNetworkManager.ConnectionStates.Connecting ||
                connection == GameNetworkManager.ConnectionStates.Connected;

            // Falha já sem sessão (queda detectada) ou sessão que caiu com
            // o painel na tela: nada a desconectar, o toque só dispensa e
            // o menu atrás já responde.
            if (!m_FailureNeedsDisconnect || !sessionActive)
            {
                Debug.Log("[Loading] falha dispensada pelo toque, voltando ao menu");
                m_FailureStage = null; // próximo Update resolve null -> fade-out
                m_FailureNeedsDisconnect = false;
                // Dispensar encerra o episódio: sem limpar o latch de
                // timeout, uma nova tentativa iniciada antes de um
                // Update observar a sessão encerrada (ex.: teclado/
                // gamepad durante o fade, que só bloqueia raycast)
                // cairia no WithinStageTimeout com a mesma etapa e o
                // overlay nunca voltaria — menu morto sem painel.
                m_TimedOutStage = null;
                NormalizeFailedState();
                return;
            }

            // Timeout com sessão viva: dispensar sem desconectar deixaria
            // o menu morto (Connecting desabilita os botões e a guarda de
            // estado rejeita nova tentativa). Desconecta pela API
            // existente e mantém o painel até o estado voltar a
            // None/Failed — se o shutdown travar, o painel continua e um
            // novo toque repete a tentativa, em vez de revelar menu morto.
            if (TryDisconnect())
            {
                Debug.Log("[Loading] toque no painel de timeout: desconectando " +
                          "para voltar ao menu (conexão=" + connection + ")");
                m_FailureStage = k_VoltandoAoMenu;
            }
        }

        /// <summary>
        /// Encerrado o painel de falha (dispensa pelo toque ou sinal
        /// real que o limpa já em Failed), o estado Failed do
        /// template volta a None: menu (botões habilitados) e guarda
        /// de início
        /// (StartHost/StartClientConnection aceita os dois) tratam
        /// Failed e None igual, mas o polling de transições não —
        /// retry que falha síncrono a partir de Failed faz
        /// Failed -> Connecting -> Failed dentro do frame e o
        /// ResolveStage observa Failed -> Failed, ou seja, nada: a
        /// segunda falha sumia em silêncio, sem painel. Normalizar
        /// faz o retry ser o None -> Failed já detectado.
        /// m_PrevConnection acompanha na hora: sem isso, retry
        /// iniciado antes do próximo Update (teclado/gamepad no
        /// fade) ainda compararia contra o Failed velho e cairia no
        /// mesmo buraco. Sem o manager do template não há estado
        /// Failed para normalizar (fallback é None/Connecting/
        /// Connected).
        /// </summary>
        private void NormalizeFailedState()
        {
            if (!HasTemplateState()) return;
            var state = GameNetworkManager.Instance.NetworkState;
            if (state.ConnectionState !=
                GameNetworkManager.ConnectionStates.Failed) return;
            state.ConnectionState =
                GameNetworkManager.ConnectionStates.None;
            m_PrevConnection =
                GameNetworkManager.ConnectionStates.None;
            m_HasPrevConnection = true;
            Debug.Log("[Loading] painel encerrado: estado Failed " +
                      "normalizado para None (retry síncrono volta a " +
                      "ser detectável)");
        }

        /// <summary>
        /// Desconecta a sessão travada pela API existente, do mesmo jeito
        /// que o botão Disconnect do menu (GameNetworkUI): avisa o
        /// GameManager que a saída é de propósito (senão ele mostra a
        /// mensagem de conexão perdida por cima do menu) e chama
        /// GameNetworkManager.Disconnect. Sem o manager do template,
        /// NetworkManager.Shutdown. False só se a API lançar — aí o
        /// painel fica para um novo toque.
        /// </summary>
        private static bool TryDisconnect()
        {
            try
            {
                var manager = GameNetworkManager.Instance;
                if (manager != null && manager.NetworkState != null)
                {
                    if (GameManager.Instance != null)
                        GameManager.Instance.NotifyLeavingOnPurpose();
                    manager.Disconnect();
                    return true;
                }

                var nm = NetworkManager.Singleton;
                if (nm != null && (nm.IsHost || nm.IsClient || nm.IsServer))
                {
                    if (GameManager.Instance != null)
                        GameManager.Instance.NotifyLeavingOnPurpose();
                    nm.Shutdown();
                }
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Loading] desconectar falhou (" + e.Message +
                                 "), painel mantido para novo toque");
                return false;
            }
        }

        /// <summary>
        /// Saída do painel de falha sem depender de EventSystem: o botão
        /// de fundo só recebe toque se a cena tiver EventSystem com
        /// módulo de toque (o HudBootstrap garante, mas se ele não rodar
        /// nesta cena o painel viraria uma prisão). Polling de borda do
        /// InputSystem (projeto InputSystem-only; o Input legado não
        /// recebe toque aqui). Só age com falha na tela; nas etapas de
        /// espera toque continua no-op. Age no RELEASE, como o botão:
        /// no press, segurar o dedo além do debounce e soltar agia
        /// duas vezes (polling no press, botão no release) sobre o
        /// estado que o primeiro disparo criou; no release os dois
        /// caminhos disparam juntos e o debounce cobre o par.
        /// Teclado/gamepad (teclas de submit da UI) também entram no
        /// polling, no release: sem EventSystem eles não tinham saída
        /// nenhuma do painel. Com EventSystem o submit do botão dispara
        /// no press e o debounce cobre o release logo em seguida; se a
        /// tecla ficar segurada além do debounce, o release só repete
        /// o retry de desconexão do "Voltando ao menu..." (inofensivo)
        /// ou não encontra mais falha para dispensar.
        /// </summary>
        private void PollFailureTap()
        {
            if (m_FailureStage == null || m_Root == null ||
                !m_Root.activeSelf) return;
            if (PointerReleaseEndedThisFrame() ||
                SubmitReleaseEndedThisFrame()) OnBackgroundTapped();
        }

        // Release das teclas de submit da UI (as mesmas que
        // ObservePressBegin registra no press, para a guarda de 0,5s
        // valer também neste caminho).
        private static bool SubmitReleaseEndedThisFrame()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null &&
                (keyboard.enterKey.wasReleasedThisFrame ||
                 keyboard.numpadEnterKey.wasReleasedThisFrame ||
                 keyboard.spaceKey.wasReleasedThisFrame))
                return true;
            var gamepad = UnityEngine.InputSystem.Gamepad.current;
            return gamepad != null &&
                   gamepad.buttonSouth.wasReleasedThisFrame;
        }

        // Borda de ponteiro neste frame (toque/mouse/caneta). Qualquer
        // dedo, não só o primário: quem segura um dedo na tela
        // (joystick) e toca com outro para sair da falha não gera
        // primaryTouch novo e ficaria preso no painel sem EventSystem.
        // touches é ReadOnlyArray, sem alocação.
        private static bool PointerPressBeganThisFrame() =>
            PointerEdgeThisFrame(released: false);

        private static bool PointerReleaseEndedThisFrame() =>
            PointerEdgeThisFrame(released: true);

        private static bool PointerEdgeThisFrame(bool released)
        {
            var touch = UnityEngine.InputSystem.Touchscreen.current;
            if (touch != null)
            {
                var touches = touch.touches;
                for (int i = 0; i < touches.Count; i++)
                    if (Edge(touches[i].press, released)) return true;
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && Edge(mouse.leftButton, released))
                return true;
            var pen = UnityEngine.InputSystem.Pen.current;
            return pen != null && Edge(pen.tip, released);
        }

        private static bool Edge(
            UnityEngine.InputSystem.Controls.ButtonControl button,
            bool released) =>
            released ? button.wasReleasedThisFrame
                     : button.wasPressedThisFrame;

        /// <summary>
        /// Registra quando o toque atual começou, mesmo sem falha na
        /// tela: é o que permite à guarda de 0,5s barrar o release
        /// (botão de fundo ou polling) de um dedo apertado durante a
        /// espera e solto depois dela. Teclado/gamepad entram porque o
        /// submit do botão focado também cai em OnBackgroundTapped sem
        /// press de ponteiro — sem registrar, um valor velho de toque
        /// barraria esse caminho para sempre. Um único "último início"
        /// basta: um segundo dedo apertado depois da guarda já é um
        /// toque legítimo em curso, então o release de qualquer dedo
        /// depois disso dispensa com a mensagem já lida.
        /// </summary>
        private void ObservePressBegin()
        {
            bool began = PointerPressBeganThisFrame();
            if (!began)
            {
                // Só as teclas de submit do módulo de UI: anyKey
                // registraria um WASD qualquer como "início de toque
                // novo" e o release de um dedo apertado antes da
                // guarda passaria por ele, furando a guarda sem o
                // painel ter sido lido.
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                began = keyboard != null &&
                    (keyboard.enterKey.wasPressedThisFrame ||
                     keyboard.numpadEnterKey.wasPressedThisFrame ||
                     keyboard.spaceKey.wasPressedThisFrame);
            }
            if (!began)
            {
                var gamepad = UnityEngine.InputSystem.Gamepad.current;
                began = gamepad != null &&
                    gamepad.buttonSouth.wasPressedThisFrame;
            }
            if (began) m_LastPressBeganAt = Time.unscaledTime;
        }

        private void Update()
        {
            ApplySafeArea();
            // Antes do PollFailureTap: press+release no mesmo frame
            // (toque rápido num hitch) já conta o início desse toque
            // para a guarda do release que o polling vai tratar.
            ObservePressBegin();
            if (m_SceneLoaded && m_FramesAfterScene < k_BootFramesAfterScene)
                m_FramesAfterScene++;

            string stage = ResolveStage();
            ApplyStage(stage);
            // Polling DEPOIS do Resolve/Apply: o sinal real deste frame
            // vence o release em curso. Antes, tocar no painel de
            // timeout no mesmo frame em que a conexão caía dispensava
            // o painel sem a falha real ("Não foi possível conectar"/
            // "Conexão perdida") nunca aparecer, e tocar no frame em
            // que o sucesso tardio chegava desconectava a sessão que
            // acabou de entrar. Falha que aparece/converte neste frame
            // tem m_StageSince renovado pelo ApplyStage, então a guarda
            // de 0,5s barra esse release e exige um toque novo, com a
            // mensagem lida. A dispensa pelo polling vale no frame
            // seguinte; o botão de fundo, que pode clicar antes deste
            // Update, re-resolve dentro do handler com a mesma
            // garantia (OnBackgroundTapped).
            PollFailureTap();
            AnimateBar();
        }

        /// <summary>Etapa real atual, ou null quando o overlay deve sair.</summary>
        private string ResolveStage()
        {
            float now = Time.unscaledTime;
            // Snapshot atômico objeto+Generation: a época distingue um
            // novo spawn reusando o mesmo GameObject (pool/reconexão)
            // do jogador já acompanhado — só o objeto não distingue, e
            // a graça de equipar/cache de arma herdariam a época velha.
            HudLocalPlayer.TryGetSnapshot(out var player,
                out int playerGeneration);
            var connection = ConnectionState();

            // Sessão/jogador existindo prova que o menu foi alcançado:
            // boot encerrado, senão uma desconexão rápida após conexão
            // automática mostraria "Carregando o cenário..." de novo
            // sobre um menu já pronto.
            if (player != null ||
                connection == GameNetworkManager.ConnectionStates.Connecting ||
                connection == GameNetworkManager.ConnectionStates.Connected)
                m_BootDone = true;

            // Connecting só nasce de uma tentativa nova (a guarda do
            // GameNetworkManager exige None/Failed para iniciar): se a
            // desconexão da sessão anterior e a reconexão caíram entre
            // dois Update (toques enfileirados num hitch), o intervalo
            // None nunca foi observado e os latches da sessão velha
            // suprimiriam o "Conectando..." — e a falha dele — da nova
            // tentativa. Com painel de falha na tela o latch de timeout
            // é do episódio atual e fica (o sucesso tardio/toque o
            // limpa); sem painel, timeout marcado só pode ser velho.
            // Exceção do latch de entrada: quem concluiu a entrada
            // ainda em Connecting (spawn do host antes do callback) e
            // continua com o jogador presente já entrou NESTA
            // tentativa — resetar todo frame desfazia a entrada no
            // frame seguinte e o overlay voltava a "Entrando na
            // partida..." em loop, opaco e bloqueando o toque, sem
            // timeout nesta etapa nem painel que o toque dispensasse:
            // prisão enquanto o Connected não viesse. Jogador ausente
            // ou entrada concluída já em Connected (sessão anterior)
            // continua resetando como antes, inclusive a queda +
            // reconexão entre dois Update sem jogador spawnado.
            // A queda+reconexão+spawn no mesmo objeto pode também já
            // chegar em Connected neste frame (callback junto): o
            // latch cai abaixo, mas o rearme por Generation nova
            // (bloco do jogador) precisa saber que a entrada foi em
            // Connecting até este frame — depois dele, respawn no
            // mesmo objeto volta a não recobrir, como sempre.
            bool wasEnteredWhileConnecting = m_EnteredWhileConnecting;
            if (connection != GameNetworkManager.ConnectionStates.Connecting)
                m_EnteredWhileConnecting = false;
            if (connection == GameNetworkManager.ConnectionStates.Connecting)
            {
                if (player == null || !m_EnteredWhileConnecting)
                {
                    // Tentativa nova comprovada (sem jogador, ou
                    // entrada concluída fora de Connecting, ou seja,
                    // de uma sessão anterior): o rearme ambíguo de
                    // mesmo objeto volta a estar disponível. Sem
                    // entrada concluída é a mesma tentativa em curso
                    // — inclusive logo depois de um rearme gasto,
                    // quando zerar aqui devolveria o teto e o
                    // flicker voltaria a recobrir em loop.
                    bool provenNewAttempt =
                        player == null || m_EnteredThisSession;
                    m_EnteredThisSession = false;
                    m_EnteredWhileConnecting = false;
                    if (provenNewAttempt)
                        m_SameObjectRearmUsed = false;
                }
                if (m_FailureStage == null) m_TimedOutStage = null;
                // Entrada em Connecting é tentativa nova: o teto duro
                // da graça de equipar também é da sessão velha. Sem
                // zerar aqui, queda + reconexão sem o fim da sessão
                // ser observado (Connected -> Connecting) herdava a
                // primeira aparição do jogador anterior — minutos
                // atrás — e o "Equipando itens..." da sessão nova era
                // pulado direto para "Entrando na partida...", com a
                // arma ainda spawnando. Só na borda de entrada
                // (Connecting -> Connecting é a mesma tentativa, ou
                // uma nova indistinguível dela): zerar todo frame
                // renovaria o teto anti-flicker enquanto o host já
                // spawnou mas o estado ainda é Connecting.
                if (!m_HasPrevConnection ||
                    m_PrevConnection !=
                        GameNetworkManager.ConnectionStates.Connecting)
                    m_PlayerFirstSeenAt = float.NegativeInfinity;
            }

            // O teto da etapa conta da entrada no ESTADO, não do texto:
            // desconexão+reconexão entre dois Update mantém o mesmo
            // texto na tela ("Conectando..."/"Preparando...") e, sem
            // renovar m_StageSince, a tentativa nova herdaria o relógio
            // da velha e estouraria o timeout quase na hora. Com painel
            // de falha o texto exibido é outro e nada aqui mexe nele.
            if (m_HasPrevConnection && connection != m_PrevConnection &&
                ((connection ==
                      GameNetworkManager.ConnectionStates.Connecting &&
                  m_Stage == k_Conectando) ||
                 (connection ==
                      GameNetworkManager.ConnectionStates.Connected &&
                  m_Stage == k_PreparandoPersonagem)))
                m_StageSince = now;

            // Primeira observação já em Failed: a tentativa começou e
            // falhou síncrona antes do primeiro polling (ex.: início
            // automático na abertura da cena, antes do primeiro
            // Update). No template Failed só é atribuído depois de
            // Connecting, então isto é uma falha real — sem painel
            // aqui ela sumia em silêncio e o boot liberava o menu
            // como se nada tivesse sido tentado. O toque dispensa e
            // normaliza Failed -> None, como nas outras falhas.
            if (!m_HasPrevConnection &&
                connection ==
                    GameNetworkManager.ConnectionStates.Failed &&
                m_FailureStage == null)
            {
                m_FailureStage = k_FalhaConectar;
                Debug.LogWarning("[Loading] falha detectada na " +
                                 "primeira observação (Failed), " +
                                 "mostrando \"" + m_FailureStage + "\"");
            }

            // Transições de conexão: log sempre; queda antes de entrar na
            // partida é falha detectada, não sumiço silencioso. Connecting
            // -> None é a falha assíncrona (disconnect local sem Failed);
            // Connected -> None/Failed antes de entrar é conexão perdida.
            // Não dispara se a etapa já estourou o teto e o menu foi
            // devolvido (m_TimedOutStage): aí o Disconnect é do jogador.
            if (m_HasPrevConnection && connection != m_PrevConnection)
            {
                Debug.Log("[Loading] conexão: " + m_PrevConnection + " -> " +
                          connection + " (etapa: " + (m_Stage ?? "(oculto)") +
                          ", t=" + now.ToString("0.0") + "s)");
                // Connected -> Connecting não existe dentro da mesma
                // sessão no manager do template (Connecting só nasce de
                // StartHost/StartClientConnection, com guarda
                // None/Failed): houve queda + nova tentativa entre dois
                // Update, sem o None intermediário ser observado. Sem
                // limpar, o painel de timeout/"Voltando ao menu..." da
                // sessão velha ficava sobre a nova — o sucesso dela não
                // limpava o "Voltando..." (que só sai em None/Failed) e
                // o toque desconectaria a sessão nova. Só com o estado
                // do template: no fallback de NetworkManager puro,
                // Connected -> Connecting é a queda em curso
                // (IsConnectedClient cai antes de IsClient), não uma
                // tentativa nova, e o painel tem de ficar.
                if (m_PrevConnection ==
                        GameNetworkManager.ConnectionStates.Connected &&
                    connection ==
                        GameNetworkManager.ConnectionStates.Connecting &&
                    m_FailureStage != null && HasTemplateState())
                {
                    Debug.Log("[Loading] nova tentativa após queda não " +
                              "observada: painel \"" + m_FailureStage +
                              "\" da sessão anterior limpo");
                    m_FailureStage = null;
                    m_FailureNeedsDisconnect = false;
                    m_TimedOutStage = null;
                    // Idem teto da graça de equipar: é sessão nova,
                    // não herda a primeira aparição da anterior.
                    m_PlayerFirstSeenAt = float.NegativeInfinity;
                    m_SameObjectRearmUsed = false;
                }
                bool wasWaiting =
                    m_PrevConnection == GameNetworkManager.ConnectionStates.Connecting ||
                    m_PrevConnection == GameNetworkManager.ConnectionStates.Connected;
                bool fell =
                    connection == GameNetworkManager.ConnectionStates.None ||
                    connection == GameNetworkManager.ConnectionStates.Failed;
                // Falha síncrona dentro do frame: StartHost/StartClient
                // retornou falso e o estado fez Connecting -> Failed entre
                // dois Update, então o polling observa None -> Failed. No
                // template, Failed só é atribuído depois de Connecting
                // (GameNetworkManager.cs:140/:162), logo observar Failed a
                // partir de None implica tentativa que falhou — mesmo com o
                // overlay oculto no menu (m_Stage == null), porque o
                // Connecting intermediário nunca foi visto para mostrá-lo.
                bool syncFailed =
                    m_PrevConnection == GameNetworkManager.ConnectionStates.None &&
                    connection == GameNetworkManager.ConnectionStates.Failed;
                // Sem exigir player == null: o objeto local pode demorar um
                // frame para sumir depois da queda, e a transição já passou.
                if ((wasWaiting && fell || syncFailed) &&
                    !m_EnteredThisSession && m_TimedOutStage == null &&
                    (m_Stage != null || syncFailed))
                {
                    m_FailureStage =
                        m_PrevConnection == GameNetworkManager.ConnectionStates.Connected
                            ? k_FalhaPerdida
                            : k_FalhaConectar;
                    Debug.LogWarning("[Loading] falha detectada: " +
                                     m_PrevConnection + " -> " + connection +
                                     ", mostrando \"" + m_FailureStage + "\"");
                }
                else if (wasWaiting && fell && m_FailureNeedsDisconnect &&
                         !IsReturningStage(m_FailureStage))
                {
                    // Painel de timeout na tela e a conexão caiu de verdade:
                    // a falha real substitui o "demorou demais" e não há
                    // mais o que desconectar — o toque só dispensa. (Em
                    // "Voltando ao menu..." a queda é o próprio shutdown
                    // terminando; o latch abaixo limpa e libera o menu.)
                    m_FailureStage =
                        m_PrevConnection == GameNetworkManager.ConnectionStates.Connected
                            ? k_FalhaPerdida
                            : k_FalhaConectar;
                    m_FailureNeedsDisconnect = false;
                    Debug.LogWarning("[Loading] conexão caiu com o painel de " +
                                     "timeout na tela, mostrando \"" +
                                     m_FailureStage + "\"");
                }
            }
            m_PrevConnection = connection;
            m_HasPrevConnection = true;

            // Falha aguardando toque: fica na tela (mensagem tem de ser
            // lida), salvo se o sucesso chegou atrasado ou uma nova
            // tentativa começou — aí o sinal real vence o latch. No painel
            // de timeout a sessão continua Connecting/Connected atrás dele,
            // então esse estado sozinho NÃO limpa: só sucesso tardio de
            // verdade (jogador spawnado, ou Connecting -> Connected, que
            // encerra a espera que estourou) ou, depois do toque, o fim da
            // sessão que o Disconnect pediu.
            if (m_FailureStage != null)
            {
                // Shutdown travado além do teto: o painel continua (menu
                // atrás segue morto), mas o texto passa a convidar o novo
                // toque que OnBackgroundTapped já aceitava em silêncio.
                if (m_FailureStage == k_VoltandoAoMenu &&
                    m_Stage == k_VoltandoAoMenu &&
                    now - m_StageSince >= k_ReturnTimeoutSeconds)
                {
                    m_FailureStage = k_VoltandoAoMenuRetry;
                    Debug.LogWarning("[Loading] retorno ao menu estourou o " +
                                     "teto (" + k_ReturnTimeoutSeconds +
                                     "s), convidando novo toque");
                }

                bool realSignalWins;
                if (IsReturningStage(m_FailureStage))
                {
                    // Com o estado do template, Connecting/Connected
                    // aqui só pode ser tentativa NOVA: o Disconnect que
                    // abriu este painel atribui None de forma síncrona
                    // (e a guarda de StartHost/StartClientConnection
                    // exige None/Failed), então sessão viva observada
                    // depois dele passou pelo menu. Sem isto, queda +
                    // reconexão entre dois Update sem o None
                    // intermediário ser visto (Connecting -> Connecting,
                    // ou já Connected com o jogador do host spawnado)
                    // ficava presa atrás do "Voltando ao menu..." — o
                    // sucesso não limpava o painel e o toque de retry
                    // desconectaria a sessão nova. No fallback de
                    // NetworkManager puro o Shutdown pode ainda estar
                    // em curso e Connecting ser a própria queda, então
                    // lá só None/Failed libera, como antes.
                    realSignalWins =
                        connection == GameNetworkManager.ConnectionStates.None ||
                        connection == GameNetworkManager.ConnectionStates.Failed ||
                        (HasTemplateState() &&
                         (connection ==
                              GameNetworkManager.ConnectionStates.Connecting ||
                          connection ==
                              GameNetworkManager.ConnectionStates.Connected));
                }
                else if (m_FailureNeedsDisconnect)
                {
                    // Jogador spawnado é sucesso mesmo se o estado ainda
                    // não virou Connected (spawn pode preceder o callback
                    // no host): exigir Connected prenderia o painel sobre
                    // um jogador já em partida.
                    realSignalWins =
                        player != null ||
                        (connection == GameNetworkManager.ConnectionStates.Connected &&
                         m_FailureStage == k_FalhaTimeoutConectar);
                }
                else
                {
                    // Só a conexão limpa: na queda Connected -> None/Failed
                    // o objeto local pode demorar um frame para sumir, e
                    // esse resto NÃO é sucesso — aceitar player != null
                    // aqui apagava o latch recém-criado pela transição
                    // acima, no mesmo ResolveStage, e a falha sumia em
                    // silêncio. Nova tentativa/sucesso de verdade sempre
                    // passa por Connecting/Connected.
                    realSignalWins =
                        connection == GameNetworkManager.ConnectionStates.Connecting ||
                        connection == GameNetworkManager.ConnectionStates.Connected;
                }

                if (realSignalWins)
                {
                    Debug.Log("[Loading] falha limpa por sinal real (jogador=" +
                              (player != null) + ", conexão=" + connection + ")");
                    m_FailureStage = null;
                    m_FailureNeedsDisconnect = false;
                    // Sucesso tardio reabre o caminho normal: sem isto, uma
                    // queda na etapa seguinte seria engolida pela supressão
                    // de m_TimedOutStage e sumiria em silêncio.
                    m_TimedOutStage = null;
                    // Nova tentativa que limpou o painel sem o fim da
                    // sessão anterior ser observado (queda+reconexão
                    // entre dois Update) não herda o teto da graça de
                    // equipar da sessão velha; no sucesso tardio do
                    // timeout o jogador ainda não tinha aparecido
                    // (teto já zerado), então nada muda ali.
                    m_PlayerFirstSeenAt = float.NegativeInfinity;
                    m_SameObjectRearmUsed = false;
                    // Painel limpo com o estado ainda em Failed (ex.:
                    // "Voltando ao menu..." que terminou em Failed, ou
                    // tentativa nova que falhou síncrona entre dois
                    // Update durante o retorno): sem normalizar, o
                    // m_PrevConnection fica Failed e o próximo retry
                    // síncrono faz Failed -> Failed entre dois Update
                    // — a falha dele sumia em silêncio, o mesmo buraco
                    // que NormalizeFailedState fecha na dispensa pelo
                    // toque. Normalizar aqui também acerta o
                    // m_PrevConnection para None na hora.
                    if (connection ==
                            GameNetworkManager.ConnectionStates.Failed)
                        NormalizeFailedState();
                }
                else return m_FailureStage;
            }

            // Sessão encerrada observada: libera os latches para a
            // próxima conexão mostrar o loading de novo — mesmo com o
            // objeto local ainda presente (despawn pode atrasar um
            // frame; exigir player == null mantinha o "já entrou" da
            // sessão morta e uma reconexão rápida sem Connecting
            // observado pulava o "Preparando personagem..." e o teto
            // dele). Com painel de falha na tela este bloco nem roda
            // (o retorno acima segura o painel), então a supressão do
            // timeout não é perdida.
            bool sessionAlive =
                connection == GameNetworkManager.ConnectionStates.Connecting ||
                connection == GameNetworkManager.ConnectionStates.Connected;
            if (!sessionAlive)
            {
                m_EnteredThisSession = false;
                // Fim de sessão observado: o rearme ambíguo de mesmo
                // objeto volta a estar disponível na próxima.
                m_SameObjectRearmUsed = false;
                m_TimedOutStage = null;
                // Sessão encerrada observada: a próxima aparição do
                // jogador é sessão nova e ganha o teto duro da graça
                // de equipar do zero (abaixo).
                m_PlayerFirstSeenAt = float.NegativeInfinity;
            }

            // Jogador só é entrada com a conexão viva: objeto residual
            // de sessão encerrada (None/Failed) cai no caminho de menu
            // abaixo em vez de mostrar "Equipando/Entrando..." sobre
            // ele — ex.: dispensar "Conexão perdida." com o objeto
            // ainda presente. Spawn que precede o callback Connected
            // continua coberto: nesse caminho o estado é Connecting.
            if (player != null && sessionAlive)
            {
                // Generation junto do objeto: despawn+respawn reusando o
                // mesmo GameObject entre dois Update é época nova (graça
                // de equipar e cache de arma recomeçam), não o jogador
                // de antes. Morte/respawn em partida também avança a
                // época, mas aí m_EnteredThisSession já trava o overlay
                // fora e o reset é só o cache. A época também avança em
                // perda/troca de componente, então a graça resetável
                // tem teto duro contado da primeira aparição do
                // jogador nesta sessão (m_PlayerFirstSeenAt): flicker
                // de época nunca prende o overlay em "Equipando
                // itens..." para sempre. O teto não reinicia quando o
                // objeto some por um frame e volta (spawn/despawn
                // piscando dentro da mesma sessão): reiniciar na
                // reaparição, como a presença contínua fazia, deixava
                // esse flicker renovar a graça sem fim, sem painel de
                // timeout nesta etapa e com o toque no-op — overlay
                // preso. Só sessão nova zera: fim observado (acima),
                // borda de entrada em Connecting ou a troca de objeto
                // abaixo.
                if (float.IsNegativeInfinity(m_PlayerFirstSeenAt))
                    m_PlayerFirstSeenAt = now;
                if (player != m_PlayerSeen ||
                    playerGeneration != m_PlayerGeneration)
                {
                    // Troca de OBJETO já em partida é sessão nova sem
                    // transição observada (queda + reconexão + spawn
                    // entre dois Update: Connected -> Connected, sem
                    // Connecting/None no meio para os resets acima
                    // pegarem): sem rearmar, o "já entrou" velho
                    // pulava o loading inteiro da sessão nova e ainda
                    // suprimia o painel se ela caísse em seguida.
                    // Respawn de morte reusa o mesmo objeto (só a
                    // época avança) e não recobre; ausência observada
                    // limpa m_PlayerSeen para null de verdade e
                    // também não rearma (despawn/respawn em partida).
                    // ReferenceEquals distingue esse null real do
                    // objeto velho destruído na queda (fake-null, que
                    // é justamente a troca a detectar).
                    // Exceção de mesmo objeto, só após entrada em
                    // Connecting: queda + reconexão + spawn reusando
                    // o objeto entre dois Update também não muda
                    // objeto nem estado observado (Connecting ->
                    // Connecting, ou já Connected com o callback
                    // junto), então o latch que protege a entrada
                    // em Connecting protegia também a sessão nova —
                    // Equipando pulado e falha dela suprimida pelo
                    // "já entrou" velho. O que denuncia a época nova
                    // é Generation avançada com o loadout de volta a
                    // não confirmado (controller novo ainda sem
                    // arma, ou ausente): com a arma já confirmada
                    // não há Equipando honesto a mostrar e nada
                    // rearma. E uma vez só (m_SameObjectRearmUsed):
                    // Generation também avança em respawn/flicker
                    // de componente, e confiar nela sem teto
                    // recobriria a cada flicker renovando a graça
                    // de equipar — prisão nova no lugar do pulo.
                    // Respawn de morte ainda em Connecting cai
                    // neste rearme único: o Equipando ali é a etapa
                    // real (loadout pendente) e a graça o limita.
                    var weapons =
                        player.GetComponentInChildren<WeaponController>(true);
                    bool objectSwap = m_EnteredThisSession &&
                        !ReferenceEquals(m_PlayerSeen, null) &&
                        player != m_PlayerSeen;
                    bool sameObjectNewEpoch = m_EnteredThisSession &&
                        wasEnteredWhileConnecting &&
                        !m_SameObjectRearmUsed &&
                        player == m_PlayerSeen &&
                        playerGeneration != m_PlayerGeneration &&
                        (weapons == null ||
                         weapons.CurrentWeapon == null);
                    if (objectSwap || sameObjectNewEpoch)
                    {
                        m_EnteredThisSession = false;
                        m_EnteredWhileConnecting = false;
                        m_PlayerFirstSeenAt = now;
                        // Troca de objeto é sessão nova comprovada:
                        // o rearme ambíguo volta a estar disponível
                        // nela. O de mesmo objeto gasta o seu.
                        m_SameObjectRearmUsed = sameObjectNewEpoch;
                        Debug.Log(objectSwap
                            ? "[Loading] objeto do jogador trocou " +
                              "já em partida (sessão nova sem " +
                              "transição observada), loading rearmado"
                            : "[Loading] mesmo objeto com época nova " +
                              "e loadout não confirmado após entrada " +
                              "em Connecting (queda+reconexão+spawn " +
                              "sem transição observada), loading " +
                              "rearmado uma vez");
                    }
                    m_PlayerSeen = player;
                    m_PlayerGeneration = playerGeneration;
                    m_PlayerSince = now;
                    m_EquipGraceLogged = false;
                    m_Weapons = weapons;
                }
                // Controller pode ainda não existir no frame em que o
                // jogador aparece: re-resolve enquanto for null (sem
                // resetar m_PlayerSince, a graça continua contando da
                // aparição do jogador), senão "Equipando itens..." seria
                // pulado mesmo com o controller surgindo logo depois.
                if (m_Weapons == null && !m_EnteredThisSession)
                    m_Weapons = player.GetComponentInChildren<WeaponController>(true);

                m_TimedOutStage = null;

                // Graça de equipar expirada sem loadout confirmado:
                // entra mesmo assim (abaixo), mas deixa o motivo no
                // log uma única vez. Controller ausente conta igual:
                // sem ele não há como confirmar arma nenhuma.
                if (!m_EnteredThisSession && !m_EquipGraceLogged &&
                    (m_Weapons == null || m_Weapons.CurrentWeapon == null) &&
                    (now - m_PlayerSince >= k_EquipGraceSeconds ||
                     now - m_PlayerFirstSeenAt >= k_EquipGraceSeconds * 2f))
                {
                    m_EquipGraceLogged = true;
                    Debug.LogWarning("[Loading] graça de equipar expirou (" +
                                     k_EquipGraceSeconds +
                                     "s sem loadout confirmado), entrando mesmo assim");
                }

                // Loadout pendente: "equipando" enquanto a arma não
                // confirmou — controller ainda ausente (pode surgir
                // frames depois do jogador; tratá-lo como pronto
                // pulava a etapa e travava o latch de entrada antes
                // de ele existir) ou presente sem arma na mão. Só
                // antes de entrar (troca de arma em jogo não recobre)
                // e só dentro da graça: expirada, entra mesmo assim.
                bool equipping = !m_EnteredThisSession &&
                                 (m_Weapons == null ||
                                  m_Weapons.CurrentWeapon == null) &&
                                 now - m_PlayerSince < k_EquipGraceSeconds &&
                                 now - m_PlayerFirstSeenAt <
                                     k_EquipGraceSeconds * 2f;
                if (equipping) return k_EquipandoItens;

                if (!m_EnteredThisSession)
                {
                    // Transição curta e legível; depois o overlay sai e
                    // não volta nesta sessão (morte/respawn não recobre).
                    if (m_Stage != k_EntrandoNaPartida)
                        return k_EntrandoNaPartida;
                    if (now - m_StageSince < k_EnteringMinSeconds)
                        return k_EntrandoNaPartida;
                    m_EnteredThisSession = true;
                    // Entrada concluída antes do callback Connected:
                    // o reset de tentativa nova em Connecting não pode
                    // desfazê-la enquanto o jogador estiver presente.
                    m_EnteredWhileConnecting =
                        connection ==
                            GameNetworkManager.ConnectionStates.Connecting;
                }
                return null;
            }

            m_PlayerSeen = null;
            m_PlayerGeneration = int.MinValue;
            m_Weapons = null;
            m_EquipGraceLogged = false;

            if (!m_EnteredThisSession)
            {
                if (connection == GameNetworkManager.ConnectionStates.Connecting)
                    return WithinStageTimeout(k_Conectando);
                if (connection == GameNetworkManager.ConnectionStates.Connected)
                    return WithinStageTimeout(k_PreparandoPersonagem);
            }

            // Boot: cobre até a cena carregar e ser apresentada (menu
            // tocável). Depois disso, sem conexão em andamento, o menu
            // fica livre — o overlay só volta ao conectar.
            if (!m_BootDone)
            {
                // Rede de segurança do evento: se o sceneLoaded se perder
                // (assinatura tardia, ordem de inicialização), a cena
                // ativa carregada é o mesmo sinal real — sem isto o boot
                // dependeria só do teto abaixo para liberar o menu.
                if (!m_SceneLoaded)
                {
                    var active = SceneManager.GetActiveScene();
                    if (active.IsValid() && active.isLoaded)
                    {
                        m_SceneLoaded = true;
                        m_FramesAfterScene = 0;
                        Debug.Log("[Loading] primeira cena carregada " +
                                  "(polling, sem sceneLoaded): " + active.name);
                    }
                }

                bool presented = m_SceneLoaded &&
                                 m_FramesAfterScene >= k_BootFramesAfterScene &&
                                 now - m_ShownAt >= k_BootMinSeconds;
                // O teto só libera com a cena carregada: sem cena não há
                // menu atrás do overlay, então liberar só revelaria a
                // tela preta. Sem cena, o overlay fica (é a única coisa
                // honesta a mostrar) e o log registra uma única vez.
                bool timedOut = m_SceneLoaded &&
                                now - m_ShownAt >= k_BootTimeoutSeconds;
                if (!m_SceneLoaded && !m_BootStuckLogged &&
                    now - m_ShownAt >= k_BootTimeoutSeconds)
                {
                    m_BootStuckLogged = true;
                    Debug.LogWarning("[Loading] boot passou do teto (" +
                                     k_BootTimeoutSeconds +
                                     "s) sem cena carregada; overlay mantido " +
                                     "para não revelar tela preta");
                }
                if (presented || timedOut)
                {
                    m_BootDone = true;
                    // Motivo da saída uma única vez (m_BootDone trava aqui):
                    // apresentado de verdade × teto de segurança.
                    Debug.Log("[Loading] boot liberou o menu: " +
                              (presented
                                  ? "cena carregada e apresentada"
                                  : "teto de boot (" + k_BootTimeoutSeconds +
                                    "s) sem apresentação") +
                              " (t=" + now.ToString("0.0") + "s)");
                }
                else
                {
                    // Sem cena além do teto o texto muda para o fato
                    // medido (demorou) em vez de repetir o do primeiro
                    // segundo para sempre; a barra indeterminada e a
                    // cobertura da tela preta continuam, sem painel de
                    // falha (não há menu atrás para o toque devolver).
                    // Cena carregada volta ao texto normal até os
                    // frames apresentarem — "demorando" já não é a
                    // etapa real nessa hora. m_ShownAt não renova na
                    // troca de texto, então teto/apresentação contam
                    // do início do boot, como antes.
                    return !m_SceneLoaded &&
                           now - m_ShownAt >= k_BootTimeoutSeconds
                        ? k_CarregandoCenarioLento
                        : k_CarregandoCenario;
                }
            }

            return null;
        }

        /// <summary>
        /// Etapa de espera com teto de segurança: se a conexão/spawn
        /// travar, mostra o painel de falha de timeout em vez de sair
        /// direto — sair sem desconectar revelaria um menu morto (em
        /// Connecting os botões ficam desabilitados e nova tentativa é
        /// rejeitada pela guarda de estado). O toque no painel desconecta
        /// e só então o menu volta (OnBackgroundTapped). m_TimedOutStage
        /// continua marcado até a sessão acabar ou o sucesso tardio
        /// chegar, para a queda causada pelo próprio Disconnect não
        /// relançar uma falha por cima da saída.
        /// </summary>
        private string WithinStageTimeout(string stage)
        {
            if (m_TimedOutStage == stage) return null;
            if (m_Stage == stage &&
                Time.unscaledTime - m_StageSince >= k_StageTimeoutSeconds)
            {
                m_TimedOutStage = stage;
                m_FailureStage = stage == k_Conectando
                    ? k_FalhaTimeoutConectar
                    : k_FalhaTimeoutPreparar;
                m_FailureNeedsDisconnect = true;
                Debug.LogWarning("[Loading] teto de segurança na etapa \"" +
                                 stage + "\" (" + k_StageTimeoutSeconds +
                                 "s), mostrando painel de timeout \"" +
                                 m_FailureStage + "\"");
                return m_FailureStage;
            }
            return stage;
        }

        // Estado autoritativo do template presente (manager + view
        // model). Sem ele, ConnectionState cai no fallback de
        // NetworkManager puro, cujas transições não têm a mesma
        // semântica (ver Connected -> Connecting em ResolveStage).
        private static bool HasTemplateState()
        {
            var manager = GameNetworkManager.Instance;
            return manager != null && manager.NetworkState != null;
        }

        private static GameNetworkManager.ConnectionStates ConnectionState()
        {
            if (HasTemplateState())
                return GameNetworkManager.Instance.NetworkState.ConnectionState;

            // Reserva para cena com NetworkManager puro (sem o manager do
            // template): conectado sem jogador ainda é "preparando".
            var nm = NetworkManager.Singleton;
            if (nm != null && (nm.IsHost || nm.IsClient))
                return nm.IsConnectedClient
                    ? GameNetworkManager.ConnectionStates.Connected
                    : GameNetworkManager.ConnectionStates.Connecting;
            return GameNetworkManager.ConnectionStates.None;
        }

        private void ApplyStage(string stage)
        {
            // Raiz/grupo destruídos por fora (ou construção que não
            // terminou): sem visual não há etapa para aplicar nem
            // fade para rodar — lançar aqui só repetia o NRE a cada
            // transição e abortava o resto do Update (polling da
            // falha incluído). O estado de etapa continua resolvido
            // em ResolveStage; o menu atrás já está visível.
            if (m_Root == null || m_Group == null) return;
            float now = Time.unscaledTime;

            if (stage != m_Stage)
            {
                // Saindo de qualquer etapa para o fade-out: o fade
                // continua bloqueando (abaixo) até o overlay sumir de
                // vez — toque não atravessa overlay ainda opaco para
                // acertar botão do menu às cegas (repetição rápida
                // pós-falha, toque impaciente no fade do boot) nem
                // botão/joystick do HUD na saída de "Entrando na
                // partida..." (disparo/movimento cego atrás da tela
                // de loading). Overlay visível bloqueia toque em
                // qualquer etapa; o custo é só o fade de 0,35s, que o
                // jogador já está vendo terminar. Neste bloco a etapa
                // anterior é não-nula sempre que stage é null (mudança
                // de etapa), então stage == null basta.
                m_FadeBlocksRaycasts = stage == null;
                Debug.Log("[Loading] etapa: " + (m_Stage ?? "(oculto)") +
                          " -> " + (stage ?? "(oculto)") +
                          " (t=" + now.ToString("0.0") + "s)");
                m_Stage = stage;
                m_StageSince = now;
                // Painel de falha entra e a barra indeterminada sai (não é
                // mais espera); nas etapas reais, o contrário. Na saída
                // (stage null) o visual da etapa que saiu fica durante o
                // fade-out: alternar aqui reativava a barra deslizante
                // sobre a mensagem de falha/"Voltando ao menu..." que
                // ainda estava sumindo — barra é espera, e ali já não há
                // espera nenhuma. A próxima etapa real realterna.
                bool failure = IsFailureStage(stage);
                if (stage != null)
                {
                    if (m_FailurePanel != null &&
                        m_FailurePanel.activeSelf != failure)
                        m_FailurePanel.SetActive(failure);
                    if (m_BarTrack != null &&
                        m_BarTrack.activeSelf == failure)
                        m_BarTrack.SetActive(!failure);
                }
                if (stage != null)
                {
                    // Null-check como painel/barra acima: era este
                    // deref sem guarda que lançava o NRE quando o
                    // Build morria antes de criar o texto (m_Stage já
                    // tinha sido trocado, então só lançava uma vez
                    // por transição, escondendo a causa).
                    if (m_StageText != null)
                    {
                        m_StageText.text = stage;
                        m_StageText.color = failure
                            ? HudTheme.TextWhite
                            : HudTheme.TextDim;
                    }
                    if (!m_Root.activeSelf)
                    {
                        m_Root.SetActive(true);
                        m_ShownAt = now;
                    }
                }
            }

            // Fade-in rápido ao (re)aparecer, fade-out ao sair; escreve
            // alpha só enquanto muda (não suja o canvas parado).
            float target = stage != null ? 1f : 0f;
            if (!Mathf.Approximately(m_Group.alpha, target))
            {
                float step = Time.unscaledDeltaTime / k_FadeSeconds;
                m_Group.alpha = Mathf.MoveTowards(m_Group.alpha, target, step);
            }
            bool visible = stage != null || m_Group.alpha > 0f;
            m_Group.blocksRaycasts = stage != null ||
                (m_FadeBlocksRaycasts && m_Group.alpha > 0f);

            // Modal também p/ teclado/gamepad: seleção que já estava
            // num botão do menu/HUD quando o overlay apareceu (ou que
            // outro sistema pôs durante a espera) dispararia esse
            // botão no submit, atrás da tela de loading —
            // blocksRaycasts não barra submit. Vale também no
            // fade-out, até o alpha zerar, igual ao raycast: sem
            // isto, setas durante o fade (overlay ainda opaco)
            // selecionavam botão do menu/HUD e o submit o disparava
            // às cegas, furando pelo teclado o bloqueio que o fade
            // já fazia para o toque. Enquanto o modal está na tela,
            // seleção só pode ser o botão de fundo (clique fora da
            // falha é no-op; na falha, o polling de submit é a saída
            // e não depende de seleção) e nenhum painel UI Toolkit
            // abaixo do overlay pode ter foco (EnforceModalInputBlock).
            // Quando o fade termina, a seleção do próprio botão de
            // fundo (o toque no painel a põe nele) também é limpa:
            // foco preso num botão invisível com navegação None
            // travaria a navegação por teclado/gamepad no menu que
            // voltou. A seleção/foco anterior não é restaurado:
            // menu/HUD gerenciam o próprio foco ao voltar (o botão
            // Host do template já dá Blur no clique).
            if (m_Group.blocksRaycasts)
            {
                EnforceModalInputBlock(now);
            }
            else
            {
                m_WasModal = false;
                RestorePickingModes();
                if (!visible && m_Root.activeSelf)
                {
                    var eventSystem = EventSystem.current;
                    if (eventSystem != null &&
                        eventSystem.currentSelectedGameObject ==
                            m_BackgroundButton)
                        eventSystem.SetSelectedGameObject(null);
                }
            }

            if (!visible) m_FadeBlocksRaycasts = false;
            if (m_Root.activeSelf != visible) m_Root.SetActive(visible);
        }

        /// <summary>
        /// Modal de verdade enquanto o overlay está na tela (fade-out
        /// incluído, igual ao raycast):
        /// - uGUI: a seleção do EventSystem é forçada para o botão de
        ///   fundo, não só limpa. Limpar deixava a seleção nula, e a
        ///   navegação a partir do nulo (setas/gamepad) pode pousar
        ///   num botão do menu/HUD atrás do overlay para o submit
        ///   seguinte disparar; no botão de fundo a navegação é None
        ///   e o submit é no-op fora da falha. Seleção de canvas
        ///   acima do overlay (sortingOrder &gt; 900, um diálogo por
        ///   cima do loading) não é roubada.
        /// - UI Toolkit: o menu/HUD do template não usa EventSystem,
        ///   então limpar a seleção uGUI não barrava Tab + Enter/
        ///   Espaço focando e ativando botão atrás do overlay (ex.:
        ///   o "Disconnect" em Connected durante "Preparando/
        ///   Equipando...", ou Start Host atrás do painel de falha).
        ///   O foco de todo painel abaixo do overlay é removido a
        ///   cada frame modal; painel acima dele mantém o foco.
        /// - Sem EventSystem na cena, o ponteiro do UI Toolkit não
        ///   passa pelo raycast que o overlay bloqueia: tocar no
        ///   painel de falha na altura do Start Host clicava nele
        ///   atrás do overlay (o polling dispensava a falha e a
        ///   sessão começava sem o jogador ter escolhido). Nesse
        ///   caso as raízes abaixo do overlay E todos os
        ///   descendentes vão para pickingMode Ignore enquanto o
        ///   modal dura: Ignore só na raiz não barra os filhos (o
        ///   Start Host é filho da raiz do menu e continuaria
        ///   clicável atrás do overlay — mesmo motivo do
        ///   IgnorePickingRecursive do TemplateReticleReviver). A
        ///   varredura é a cada frame modal, então descendente
        ///   criado durante o modal também é barrado; o valor
        ///   original de cada elemento é restaurado ao sair
        ///   (RestorePickingModes) ou quando um EventSystem
        ///   aparecer e o raycast voltar a barrar. Custo só neste
        ///   caminho de reserva: com EventSystem nada é varrido.
        /// </summary>
        private void EnforceModalInputBlock(float now)
        {
            var eventSystem = EventSystem.current;
            if (eventSystem != null && m_Root.activeSelf)
            {
                var selected = eventSystem.currentSelectedGameObject;
                if (selected != m_BackgroundButton)
                {
                    bool aboveOverlay = false;
                    if (selected != null)
                    {
                        var canvas =
                            selected.GetComponentInParent<Canvas>();
                        if (canvas != null)
                        {
                            int order = canvas.overrideSorting
                                ? canvas.sortingOrder
                                : canvas.rootCanvas.sortingOrder;
                            aboveOverlay = order > 900;
                        }
                    }
                    if (!aboveOverlay)
                        eventSystem.SetSelectedGameObject(
                            m_BackgroundButton);
                }
            }

            if (!m_WasModal || now >= m_NextUiDocumentScan)
            {
                m_NextUiDocumentScan = now + 0.25f;
                // Incluindo inativos: documento que ativar durante o
                // modal já está no cache e perde o foco no frame em
                // que a raiz aparecer, sem esperar a próxima varredura.
                m_UiDocuments = FindObjectsByType<
                    UnityEngine.UIElements.UIDocument>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            m_WasModal = true;

            bool noEventSystem = eventSystem == null;
            if (!noEventSystem) RestorePickingModes();
            if (m_UiDocuments == null) return;
            for (int i = 0; i < m_UiDocuments.Length; i++)
            {
                var document = m_UiDocuments[i];
                if (document == null) continue;
                var settings = document.panelSettings;
                if (settings != null && settings.sortingOrder >= 900f)
                    continue;
                var root = document.rootVisualElement;
                if (root == null) continue;
                var panel = root.panel;
                if (panel != null)
                {
                    var focused = panel.focusController?.focusedElement;
                    if (focused != null) focused.Blur();
                }
                if (noEventSystem) IgnorePickingRecursive(root);
            }
        }

        // Ignore na raiz não barra os filhos no UI Toolkit (botão
        // filho continua alvo de ponteiro), então a árvore inteira
        // abaixo do overlay é posta em Ignore, guardando o valor
        // original de cada elemento para RestorePickingModes.
        private void IgnorePickingRecursive(
            UnityEngine.UIElements.VisualElement element)
        {
            if (!m_PickingRestore.ContainsKey(element))
                m_PickingRestore[element] = element.pickingMode;
            if (element.pickingMode !=
                UnityEngine.UIElements.PickingMode.Ignore)
                element.pickingMode =
                    UnityEngine.UIElements.PickingMode.Ignore;
            int count = element.childCount;
            for (int i = 0; i < count; i++)
                IgnorePickingRecursive(element[i]);
        }

        private void RestorePickingModes()
        {
            if (m_PickingRestore.Count == 0) return;
            foreach (var entry in m_PickingRestore)
            {
                if (entry.Key != null)
                    entry.Key.pickingMode = entry.Value;
            }
            m_PickingRestore.Clear();
        }

        private static bool IsFailureStage(string stage)
        {
            return stage == k_FalhaConectar ||
                   stage == k_FalhaPerdida ||
                   stage == k_FalhaTimeoutConectar ||
                   stage == k_FalhaTimeoutPreparar ||
                   IsReturningStage(stage);
        }

        private static bool IsReturningStage(string stage)
        {
            return stage == k_VoltandoAoMenu ||
                   stage == k_VoltandoAoMenuRetry;
        }

        private void AnimateBar()
        {
            // Na falha a barra congela: não é mais espera, é mensagem.
            // Trilho oculto (painel de falha, inclusive no fade-out
            // pós-dispensa) também não desliza invisível.
            if (m_Root == null || !m_Root.activeSelf ||
                m_BarSegment == null ||
                m_FailureStage != null ||
                (m_BarTrack != null && !m_BarTrack.activeSelf)) return;
            // Segmento de 30% do trilho deslizando ida-e-volta: movimento
            // indeterminado, sem fingir fração de progresso. Larguras
            // reais (ApplySafeArea pode ter encolhido o trilho).
            float trackWidth = m_BarTrackRect != null
                ? m_BarTrackRect.sizeDelta.x : k_BarWidth;
            float segmentWidth = m_BarSegment.sizeDelta.x;
            // Fase em double: unscaledTime float perde resolução com
            // o app aberto por muitas horas e o segmento passaria a
            // andar aos saltos justamente numa espera longa.
            double phase = Time.unscaledTimeAsDouble * 0.55 % 2.0;
            float t = (float)(phase < 1.0 ? phase : 2.0 - phase);
            // Max(0): larguras dessincronizadas (segmento maior que o
            // trilho) deslizariam o segmento para fora, à esquerda.
            float x = t * Mathf.Max(0f, trackWidth - segmentWidth);
            var pos = m_BarSegment.anchoredPosition;
            if (!Mathf.Approximately(pos.x, x))
                m_BarSegment.anchoredPosition = new Vector2(x, pos.y);
        }
    }
}
