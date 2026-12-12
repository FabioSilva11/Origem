using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Customize;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Atualiza o painel do jogador (Frente 3, fase 3) com dados reais.
    /// Escritor ÚNICO da linha de status, sem perder o mesmo frame: o
    /// PlayerPanelModule só CONSTRÓI a linha (nascendo em "--", fio
    /// vazio) e não cria nenhum segundo componente escritor para este
    /// View precisar desligar — quem escreve texto/cor/fio é só ele.
    ///
    /// - Nome: leitura ao ligar + evento OnNameChanged; a identidade do
    ///   objeto (recriado no respawn) é conferida no LateUpdate. Mesmo
    ///   State reusado (morte/respawn/reconexão no mesmo objeto) relê o
    ///   nome quando a Generation avança: o replay do OnNetworkSpawn
    ///   não dispara OnNameChanged com nome vazio, e sem a releitura o
    ///   nome da sessão anterior sobreviveria como fantasma. O nome
    ///   bruto nunca é logado nem guardado — só o exibido (sanitizado, ≤15).
    /// - Conexão: latência via transporte do Netcode
    ///   (<c>NetworkTransport.GetCurrentRtt</c>), ~2×/s, com o texto de
    ///   cada ms exibido em cache (revisitar valores não aloca). Host
    ///   local = 0 ms; sem conexão estabelecida = "-- ms" e barras
    ///   apagadas, nunca um "0 ms" verde falso.
    /// - HP/stamina (linha de status sob o nome): POR EVENTO, assinando a
    ///   NetworkList de stats do jogador local (mesma fonte que
    ///   Hitmarker/KillFeed assinam; campo privado lido por reflexão com
    ///   FieldInfo cacheado). Dano/cura/dreno/regen repintam no mesmo frame
    ///   da mudança, e só escrevem texto/cor/fio quando o valor EXIBIDO
    ///   muda — e o texto de cada combinação exibida fica em cache
    ///   (teto de entradas), então revisitar valores no dreno/regen não
    ///   aloca string. Sem lista assinável, cai para poll público sem
    ///   alocação conferido no LateUpdate de TODO frame (ver
    ///   FallbackPoll): o caminho degradado também pinta no mesmo
    ///   frame, sem atraso de tick nenhum — só o retry de assinar a
    ///   lista (reflexão) espera ~0,5 s entre tentativas.
    /// - Mesmo frame sem evento: o LateUpdate leve confere só
    ///   identidade+Generation do HudLocalPlayer (snapshot atômico
    ///   State+Stats+Generation de um único Resolve, cadeia O(1)
    ///   cacheada, sem alocação estacionária) e a borda do flag EXAUSTO
    ///   (SprintHeld &amp;&amp; SprintExhausted, publicado sem evento) —
    ///   spawn/despawn/morte/respawn (mesmo GameObject: a Generation
    ///   avança) e entrar/sair do EXAUSTO repintam ainda neste frame,
    ///   nunca num tick de 10 Hz. O RenderStatus lê o flag VIVO a cada
    ///   pintura (evento de stat que chegue depois do LateUpdate já
    ///   pinta com o flag atual, não com o cacheado do frame anterior)
    ///   e este View roda por último no LateUpdate
    ///   (DefaultExecutionOrder alto), depois de quem publica o flag
    ///   ou mexe na hierarquia. Latência/engrenagem/fit do nome rodam
    ///   numa corrotina reutilizada a ~2×/s.
    ///
    /// A linha é localizada pelos nomes estáveis da hierarquia
    /// (PlayerPanel/PlayerStatus e StaminaTrack/StaminaFill, contrato
    /// com o módulo) e a conferência roda no LateUpdate de TODO frame,
    /// não só no refresh de ~0,5 s: painel/linha/fio destruídos,
    /// trocados ou reparentados por fora são detectados e a linha nova
    /// é repintada ainda neste frame, antes da pintura final — nunca
    /// escrevendo numa linha órfã/invisível enquanto a visível congela
    /// no "--" de nascença. Takeover também do CONTEÚDO visível
    /// inteiro: texto, cor base/enabled/estilo/fonte (identidade, não
    /// só ausência; sem a fonte do tema, a do nome/latência do próprio
    /// painel) do texto, geometria INTRÍNSECA do retângulo do texto e
    /// do track (âncoras/offsets/pivô/z, espelho do BuildStatusLine do
    /// módulo — capturá-la da peça na 1ª localização adotaria como
    /// "certa" uma peça trocada já deslocada por fora antes de ser
    /// vista; mover/encolher a peça some com a linha sem tocar no
    /// conteúdo), âncoras+offsets+pivô+escala do fio, cor/enabled/
    /// tipo/sprite da imagem dele, alfa/cor/cull/material/malha do
    /// CanvasRenderer das peças gráficas (CrossFadeAlpha/SetColor/
    /// Clear apagam sem tocar em cor/texto; material custom é o que
    /// difere do padrão do uGUI — o getter de Graphic.material nunca
    /// devolve null sem custom, devolve o padrão, e comparar com
    /// null marcaria divergência perpétua), Graphic/efeito de malha
    /// duplicado na peça (partilha o renderer e substitui a malha),
    /// casca da peça sem
    /// o componente (active/CanvasGroup/fitter/escala/rotação sem
    /// Text, sem RectTransform do fio ou sem fill no track — peça
    /// faltando não deixa a casca fora do takeover),
    /// CanvasGroup com alfa &lt; 1, Shadow/Outline extra ligado,
    /// ordem de irmãos no painel (status/track sempre por último:
    /// filho extra do painel desenhado depois da linha, ou a linha
    /// mandada p/ trás dos irmãos, cobriria HP/fôlego/EXAUSTO com
    /// todo o conteúdo "certo" — intruso DENTRO da peça já é
    /// desativado, o do painel só perde a ordem p/ a linha) e no
    /// contêiner (painel penúltimo, engrenagem por último, como o
    /// módulo constrói: filho extra do contêiner depois do painel
    /// cobriria o painel inteiro do mesmo jeito, com a linha
    /// "certa" dentro dele),
    /// fitter de layout ligado (redimensionaria no rebuild do canvas,
    /// depois do guarda final) e activeSelf delas são conferidos
    /// contra o último valor escrito/imposto por este View, e
    /// qualquer escrita por
    /// fora (outro componente, resíduo de uma cópia antiga) é desfeita
    /// no mesmo frame — ser o escritor único não depende de ninguém
    /// mais respeitar o contrato. E nem a ordem de execução é
    /// premissa: além do LateUpdate (ordem 30000), a mesma
    /// sincronização roda uma última vez no Canvas.willRenderCanvases
    /// (antes do rebuild/pintura dos canvases), então escritor ou
    /// publicador do flag EXAUSTO que rode DEPOIS deste LateUpdate
    /// (ordem maior, corrotina) também é corrigido/pintado ainda
    /// neste frame, nunca no seguinte. Peça faltando não congela a
    /// outra: sem o Text o fio continua pintando, e vice-versa. No regime
    /// estacionário a conferência é só Find por nome + comparações de
    /// referência/valor, sem alocação e sem sujar o canvas. O
    /// pulso por frame do fio exausto não é reproduzido (o texto
    /// "EXAUSTO" em vermelho já diz o estado sem sujar o canvas a cada
    /// frame). Se este View for desativado, nada escreve na linha até
    /// religar — e o OnEnable religa, faz snapshot e repinta no mesmo
    /// frame, sem valor velho nem escrita por fora sobrevivente. Para
    /// a linha de 14 px continuar legível pequena sobre o painel
    /// translúcido, ela ganha negrito + contorno escuro de 1 px ao ser
    /// localizada (e de volta se o estilo for mexido por fora), sem
    /// botão nem opção nova — é só leitura.
    ///
    /// A engrenagem abre a tela "Personalizar HUD" (Frente 7); aqui só o
    /// fundo dela escurece enquanto a tela está aberta.
    /// </summary>
    // Último no LateUpdate: depois de quem publica o flag EXAUSTO
    // (Update do handler / LateUpdates do HUD que cancelam o correr) e
    // de quem mexe na hierarquia (personalização) — a conferência de
    // identidade/conteúdo e a borda do EXAUSTO enxergam o estado final
    // do frame e repintam antes da pintura, nunca no frame seguinte.
    [DefaultExecutionOrder(30000)]
    internal sealed class PlayerPanelView : MonoBehaviour
    {
        private const string FallbackName = "JogadorBR";
        // Latência/engrenagem/fit do nome, ~2×/s. Identidade, Generation
        // e EXAUSTO NÃO esperam isto: são do LateUpdate (mesmo frame).
        private const float RefreshInterval = 0.5f;
        // Só o retry de ASSINAR a lista (reflexão) no caminho degradado
        // espera ~0,5 s; os valores desse caminho são lidos pelo poll
        // público no LateUpdate de todo frame (mesmo frame, sem tick).
        private const float FallbackInterval = 0.5f;

        // Referências ligadas pelo PlayerPanelModule.Build
        internal Text NameText;
        internal Text LatencyText;
        internal Image[] SignalBars;          // 4 barras, da menor para a maior
        internal Image GearBackground;

        // Fonte do nome: 23 px em peso normal (tipografia leve da referência —
        // caixa-alta de 16 px em "JogadorBR"; ver PlayerPanelModule); encolhe
        // até 12 para nomes longos caberem sem invadir a zona de conexão.
        private const int NameFontSize = 23;
        private const int NameMinFontSize = 12;

        private CorePlayerState m_State;
        private Action<string> m_NameHandler;
        // Generation do vínculo do nome: mesmo State reusado com
        // Generation nova (morte/respawn/reconexão) relê PlayerName —
        // o replay do spawn não dispara evento com nome vazio e o nome
        // anterior viraria fantasma (ver resumo da classe).
        private int m_BoundNameGeneration = int.MinValue;
        // Instância reutilizada: o refresh não aloca por ciclo.
        private readonly WaitForSecondsRealtime m_RefreshWait =
            new WaitForSecondsRealtime(RefreshInterval);
        private Coroutine m_Poll;
        private bool m_PollErrorLogged; // exceção do refresh já logada (1×)
        private bool m_LateUpdateErrorLogged; // idem, sincronização do frame
        private bool m_BindErrorLogged; // idem, vínculo nome/stats
        private bool m_NameErrorLogged; // idem, evento de nome
        private bool m_StatEventErrorLogged; // idem, evento/snapshot de stat
        private bool m_MaxErrorLogged; // idem, leitura de máximo
        private bool m_FallbackErrorLogged; // idem, poll degradado
        private string m_LastShownName;
        private string m_LastFitName;
        private float m_LastFitWidth = -1f;
        private int m_LastShownMs = int.MinValue; // -1 = sem conexão ("-- ms")
        // Texto de cada ms exibido (0–999), montado 1× por valor: o RTT
        // oscila a cada refresh e montar "123 ms" alocaria ~2×/s para
        // sempre. Array preguiçoso (8 KB de refs, 1×) e teto fixo.
        private string[] m_LatencyTextCache;
        private int m_LastTier = -1;              // faixa de sinal já pintada
        private int m_LastGearOpen = -1;          // -1 = ainda não pintado

        // Linha de status HP/stamina (localizada pelos nomes estáveis;
        // identidade conferida todo frame, ver EnsureStatusLine).
        private Text m_StatusText;
        private RectTransform m_StaminaFill;
        private Image m_StaminaFillImage;
        // Fundo do track: sem takeover dele, cor opaca/sprite posto
        // por fora faz o track parecer cheio com a fração certa.
        private Image m_TrackImage;
        // Identidade já conferida da linha: painel + transforms do
        // texto e do fio. Distinguem "peça ausente já procurada neste
        // painel" (ausência aceita, sem GetComponent todo frame) de
        // "peça destruída/trocada/reparentada" (busca refeita no mesmo
        // frame). Componente destruído no transform vivo aparece como
        // fake-null nas refs acima e também força a busca; componente
        // ausente em transform presente re-tenta (pode ser adicionado
        // depois), só transform ausente é ausência estacionária.
        private Transform m_LinePanel;
        // Engrenagem cacheada p/ a ordem do contêiner (ver
        // ContainerOrderDiverged): identidade, não Find a cada
        // conferência — com homônimo duplicado o Find devolveria
        // ora uma ora outra conforme a ordem muda e a divergência
        // nunca fecharia (reparo + repintura 2×/frame). Destruída
        // ou reparentada p/ fora do contêiner, o cache cai e o
        // Find seguinte religa na que estiver lá.
        private Transform m_GearTransform;
        private Transform m_StatusTransform;
        private Transform m_FillTransform;
        private Text m_StyledStatusText; // instância já estilizada (texto pode ser trocado)
        // Outline do texto cacheado: a conferência de conteúdo roda
        // 2×/frame (LateUpdate + guarda final) e GetComponent nela
        // seria custo estacionário à toa; destruído/trocado aparece
        // como fake-null ou em outro transform e força o reparo.
        private Outline m_StatusOutline;
        // Buffer reutilizado p/ contar Shadows da peça sem alocar:
        // um Shadow/Outline extra ligado por fora empilha deslocamento
        // no texto sem tocar no cacheado (Outline deriva de Shadow, e
        // GetComponents<Outline> não enxergaria um Shadow puro), e
        // GetComponents(array) alocaria a cada conferência (2×/frame).
        private readonly List<Shadow> m_ShadowBuffer =
            new List<Shadow>();
        // Idem p/ duplicados: GetComponent só enxerga o primeiro —
        // um segundo CanvasGroup alfa 0, fitter ou grupo de layout
        // ligado esconderia/redimensionaria a peça com o primeiro
        // "certo". Buffers reutilizados, sem alocação estacionária.
        private readonly List<CanvasGroup> m_GroupBuffer =
            new List<CanvasGroup>();
        private readonly List<ContentSizeFitter> m_SizeFitterBuffer =
            new List<ContentSizeFitter>();
        private readonly List<AspectRatioFitter> m_AspectFitterBuffer =
            new List<AspectRatioFitter>();
        private readonly List<LayoutGroup> m_LayoutGroupBuffer =
            new List<LayoutGroup>();
        private readonly List<Mask> m_MaskBuffer =
            new List<Mask>();
        private readonly List<RectMask2D> m_RectMaskBuffer =
            new List<RectMask2D>();
        // Idem p/ Graphic/efeito de malha duplicados na peça: um
        // segundo Text/Image no mesmo objeto partilha o
        // CanvasRenderer e pode apagar/substituir a malha do nosso
        // com texto/cor/fração "certos", e efeito de malha extra
        // (fora o Outline do texto) deforma a peça do mesmo jeito.
        private readonly List<Graphic> m_GraphicBuffer =
            new List<Graphic>();
        private readonly List<BaseMeshEffect> m_MeshEffectBuffer =
            new List<BaseMeshEffect>();
        // Geometria INTRÍNSECA do retângulo do texto e do track:
        // espelho exato do BuildStatusLine do PlayerPanelModule
        // (âncoras 0–1, offsets abaixo, pivô central do HudTheme.Rect)
        // — mudar a geometria lá exige mudar aqui. Capturar da peça na
        // 1ª localização adotaria como "certa" uma peça trocada já
        // deslocada/encolhida por fora antes de este View vê-la (a
        // troca entre o LateUpdate e o guarda final nasceria
        // envenenada e nunca seria reparada). Sem impor geometria,
        // mover/encolher texto ou track por fora some com a linha/fio
        // com texto, cor e fração "certos" — takeover do conteúdo não
        // cobre a peça deslocada p/ fora do painel. A personalização
        // move/escala/opacifica o PAINEL, nunca estas peças, então
        // impor o intrínseco não luta com ela. Ausência limpa as refs:
        // geometria de peça órfã/ausente não é escrita nem conferida,
        // e a peça que voltar é reimposta ao ser localizada.
        // Texto y 10–26 e fio y 4–8 na coluna x 64–238 do painel de
        // 310×60 (offsets relativos às âncoras 0–1).
        private static readonly Vector2 StatusOffsetMin =
            new Vector2(64f, 10f);
        private static readonly Vector2 StatusOffsetMax =
            new Vector2(-72f, -34f);
        private static readonly Vector2 TrackOffsetMin =
            new Vector2(64f, 4f);
        private static readonly Vector2 TrackOffsetMax =
            new Vector2(-72f, -52f);
        private static readonly Vector2 CenterPivot =
            new Vector2(0.5f, 0.5f);
        private static readonly Color TrackBackgroundColor =
            new Color(1f, 1f, 1f, 0.18f);
        private Transform m_GeometryStatusTransform;
        private RectTransform m_StatusRect;
        private Transform m_GeometryTrackTransform;
        private RectTransform m_TrackRect;
        // Guarda final pré-pintura (Canvas.willRenderCanvases): mesma
        // sincronização do LateUpdate, para escritor/publicador do
        // EXAUSTO posterior à ordem 30000 não vazar um frame. Delegate
        // cacheado (assinar/desassinar sem alocar por ciclo) e trava
        // de reentrância (ForceUpdateCanvases dentro da sincronização
        // não recursa). Exceção ali não pode quebrar a pintura dos
        // canvases: loga 1× e o LateUpdate seguinte assume.
        private Canvas.WillRenderCanvases m_FinalGuardHandler;
        private bool m_FinalGuardSubscribed;
        private bool m_InFinalGuard;
        private bool m_FinalGuardErrorLogged;
        // Textos de status já montados, por combinação exibida
        // (HP/máx/fôlego/estado/faixa): dreno/regen revisitam as mesmas
        // combinações o tempo todo, então depois do aquecimento trocar o
        // número exibido não aloca string nenhuma. Teto de entradas para
        // a memória não crescer sem limite numa sessão longa, com
        // despejo FIFO do mais antigo: sem despejo, ao encher o teto
        // TODA combinação nova alocaria a cada revisita para sempre
        // (alocação estacionária no dreno/regen de uma sessão longa);
        // com despejo, qualquer ciclo de trabalho que caiba no teto
        // volta a ser sem alocação depois do aquecimento.
        private const int StatusTextCacheCap = 1024;
        private readonly Dictionary<long, string> m_StatusTextCache =
            new Dictionary<long, string>();
        private readonly Queue<long> m_StatusTextCacheOrder =
            new Queue<long>();
        // Sem lista assinável, só o retry de assinar (reflexão) espera
        // ~0,5 s entre tentativas (prazo em tempo real, conferido no
        // LateUpdate); o poll público dos valores roda todo frame —
        // ele é só dicionário + varredura linear curta, sem alocação,
        // e é o que mantém o caminho degradado no mesmo frame.
        private float m_NextFallbackRetry;
        // Presença real na lista no caminho degradado, conferida na
        // mesma cadência do retry de assinatura (enumerar o
        // GetAllStats aloca o iterador — nunca por frame): máximo
        // > 0 só prova definição no StatsConfig, não entrada na
        // lista; sem isto stat removido/nunca inserido faria o
        // GetCurrentValue logar warning 2×/frame e mostrar 0
        // fantasma (morto) em vez de "--".
        private CoreStatsHandler m_FallbackPresenceStats;
        private bool m_FallbackHpListed;
        private bool m_FallbackStaminaListed;
        private float m_NextFallbackPresenceCheck;
        // Snapshot de stat que lançou no meio (evento): cache pode
        // estar parcial, então a próxima sincronização ressincroniza
        // da lista antes do takeover, em vez de pintar o parcial até
        // o próximo evento.
        private bool m_StatsSnapshotDirty;

        private CoreStatsHandler m_Stats;
        // Generation do HudLocalPlayer no vínculo: morte/respawn reusando
        // o MESMO GameObject/componente mantém a referência, mas avança a
        // geração — sem isto o snapshot velho (HP de antes da morte, ou
        // 0 de depois dela) sobreviveria como fantasma se algum evento
        // da transição não chegasse (ex.: sync inicial da lista).
        private int m_BoundGeneration = int.MinValue;
        private NetworkList<RuntimeStat> m_StatList;
        private NetworkList<RuntimeStat>.OnListChangedDelegate m_StatHandler;
        // Últimos valores crus vindos do evento/snapshot. Presença separada
        // do valor: stat fora da lista é "--", não 0.
        private float m_Hp;
        private float m_HpMax;
        private bool m_HpPresent;
        private float m_Stamina;
        private float m_StaminaMax;
        private bool m_StaminaPresent;
        // Último exibido: texto/cor/fio só são escritos quando muda.
        private int m_LastHp = int.MinValue;
        private int m_LastHpMax = int.MinValue;
        private int m_LastStamina = int.MinValue;
        private int m_LastStatusState = int.MinValue; // 0 normal, 1 baixo, 2 exausto, 3 sem stat
        private int m_LastHpBand = int.MinValue;      // faixa de cor do HP (0/1/2, -1 sem stat)
        private float m_LastFraction = -1f;
        // Último texto de status escrito (instância do cache): a
        // conferência de takeover compara o conteúdo visível com ele
        // e desfaz escrita por fora no mesmo frame.
        private string m_LastStatusText;
        // Flag EXAUSTO da última pintura: o RenderStatus lê o flag
        // vivo e sincroniza isto; o LateUpdate compara para detectar
        // a borda quando nada mais pintou no frame.
        private bool m_LastExhaustedFlag;
        // Época enable/disable: avança em TODO OnEnable/OnDisable.
        // As guardas de reentrância não podem ser só
        // isActiveAndEnabled: callback no meio de uma sincronização
        // (peça reativada, gráfico extra desligado, ordem de irmãos)
        // pode desativar E religar este View — o OnDisable desvincula
        // tudo e o OnEnable aninhado religa, faz snapshot novo,
        // repinta e reinicia o poll, mas ao voltar p/ a sincronização
        // externa isActiveAndEnabled está true de novo e ela
        // continuaria com snapshot/geração/locais da época anterior:
        // re-vincularia o jogador velho por cima do novo (no guarda
        // final, pintando o frame errado), sobrescreveria a
        // Generation commitada pelo vínculo aninhado e mataria o
        // poll recém-nascido. Quem sincroniza captura a época na
        // entrada e aborta a cauda se ela avançou — a época nova já
        // fez o trabalho dela, e o SyncStatusLine ainda repete a
        // sincronização com snapshot fresco (ver lá).
        private int m_EnableEpoch;

        private bool EpochAlive(int epoch)
        {
            return this != null && isActiveAndEnabled &&
                   epoch == m_EnableEpoch;
        }

        private static FieldInfo s_RuntimeStatsField;
        private static bool s_RuntimeStatsFieldSearched;

        private void OnEnable()
        {
            int epoch = unchecked(++m_EnableEpoch);
            // O módulo ativa o contêiner só com painel/linha/engrenagem
            // construídos e referências ligadas, então esta já é a
            // primeira pintura completa (sem Start repetindo o refresh).
            // Repinta já (sem mostrar nome/latência/HP da sessão anterior
            // por um frame) e agenda o refresh lento. Reinicia a
            // corrotina sempre: ao desativar o GameObject a Unity para a
            // corrotina mas o handle continua não-nulo, e reusá-lo
            // deixaria o painel sem refresh para sempre; ao só desabilitar
            // o componente ela continuaria rodando e cada OnEnable
            // empilharia outra. Esquece o exibido da linha antes: com o
            // View desativado nada vigiava o conteúdo, e sem isto um
            // valor igual ao de antes da desativação não seria
            // reescrito — escrita por fora nesse período (ou o "--" de
            // uma linha reconstruída) sobreviveria ao religar. O
            // RefreshAll abaixo repinta texto/cor/fio já neste frame.
            ResetShownStatus();
            // Guarda final assinado antes da 1ª pintura: mesmo um
            // ForceUpdateCanvases disparado nesta cadeia já passa pela
            // sincronização pré-pintura.
            if (!m_FinalGuardSubscribed)
            {
                if (m_FinalGuardHandler == null)
                    m_FinalGuardHandler = OnWillRenderCanvases;
                Canvas.willRenderCanvases += m_FinalGuardHandler;
                m_FinalGuardSubscribed = true;
            }
            // Exceção na 1ª pintura não pode impedir a corrotina de
            // nascer (latência/engrenagem/fit congelados até religar)
            // nem propagar p/ quem ativou o contêiner (Build do
            // módulo): loga 1× e o LateUpdate/guarda final deste
            // mesmo frame ainda sincronizam a linha.
            try
            {
                RefreshAll();
                m_PollErrorLogged = false;
            }
            catch (Exception e)
            {
                if (!m_PollErrorLogged)
                {
                    m_PollErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
            // Callback da 1ª pintura (peça reativada, gráfico extra
            // desligado) pode ter desativado/destruído este View no
            // meio do RefreshAll: o OnDisable já parou o poll e
            // desvinculou tudo, e religar a corrotina aqui a deixaria
            // rodando (e re-vinculando) com o painel desativado. E se
            // o callback desativou E religou, o OnEnable aninhado já
            // repintou e iniciou o poll da época nova — a guarda de
            // época impede este OnEnable externo de matar esse poll
            // e iniciar outro por cima (isActiveAndEnabled sozinho
            // estaria true de novo e não distinguiria as épocas).
            if (!EpochAlive(epoch)) return;
            if (m_Poll != null) StopCoroutine(m_Poll);
            m_Poll = StartCoroutine(PollLoop());
        }

        private void OnDisable()
        {
            // Invalida qualquer sincronização em voo desta época,
            // mesmo se um religar logo em seguida voltar a
            // isActiveAndEnabled (ver m_EnableEpoch).
            unchecked { m_EnableEpoch++; }
            // Nada roda nem recebe evento com o painel oculto — e sem
            // segundo escritor, a linha fica no último valor enquanto
            // este View estiver desativado (quem escondeu decide; o
            // módulo não reconstrói por cima). O OnEnable religa, relê
            // o nome, faz novo snapshot dos stats e repinta no mesmo
            // frame, sem fantasma do período desativado.
            if (m_Poll != null)
            {
                StopCoroutine(m_Poll);
                m_Poll = null;
            }
            // Evento estático não pode reter o View desativado (nem
            // sincronizar linha de painel oculto): desassina aqui e,
            // por segurança, também no OnDestroy.
            UnsubscribeFinalGuard();
            UnbindState();
            UnbindStats();
        }

        // Desassinar nunca pode impedir o resto do desligamento:
        // exceção aqui deixaria nome/stats assinados com o painel
        // oculto. A flag cai antes, p/ um religar re-assinar limpo.
        private void UnsubscribeFinalGuard()
        {
            if (!m_FinalGuardSubscribed) return;
            m_FinalGuardSubscribed = false;
            try { Canvas.willRenderCanvases -= m_FinalGuardHandler; }
            catch { /* guarda já marcada fora; OnEnable re-assina */ }
        }

        // Mesmo frame, sem alocação estacionária: só leituras de campo e
        // a cadeia O(1) do HudLocalPlayer. É o que permite ser o único
        // escritor da linha sem atrasar HP/stamina/EXAUSTO para um
        // tick — stats chegam por evento (ou pelo poll de todo frame
        // no caminho degradado), e o que não tem evento
        // (identidade/Generation, flag de exausto, escrita por fora na
        // linha) é detectado aqui, por último no LateUpdate, depois de
        // quem publica o flag e de quem mexe na hierarquia.
        private void LateUpdate()
        {
            // Mesma proteção do guarda final: exceção transitória
            // (peça destruída no meio da conferência) loga 1× em vez
            // de repetir a cada frame e abortar o resto da
            // sincronização; o guarda pré-pintura tenta de novo ainda
            // neste frame e o próximo LateUpdate assume.
            try
            {
                SyncStatusLine(false);
                m_LateUpdateErrorLogged = false;
            }
            catch (Exception e)
            {
                if (!m_LateUpdateErrorLogged)
                {
                    m_LateUpdateErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
        }

        // Última sincronização antes da pintura: o willRenderCanvases
        // dispara antes do rebuild/pintura dos canvases, então texto/
        // âncora/cor reescritos aqui ainda entram NESTE frame. Fecha o
        // buraco de quem roda depois da ordem 30000 do LateUpdate
        // (outro LateUpdate de ordem maior, corrotina): sem isto, uma
        // escrita por fora ou uma borda do EXAUSTO publicada depois
        // daqui só seria corrigida no LateUpdate do frame seguinte,
        // com um frame visível errado. Estacionário é a mesma
        // conferência barata do LateUpdate (Finds + comparações, sem
        // alocação e sem escrita); só não ADICIONA componente novo
        // (Outline) nesta fase — isso fica para o LateUpdate, e o
        // resto do conteúdo é reparado aqui mesmo.
        private void OnWillRenderCanvases()
        {
            if (m_InFinalGuard || !isActiveAndEnabled) return;
            m_InFinalGuard = true;
            try
            {
                SyncStatusLine(true);
                m_FinalGuardErrorLogged = false;
            }
            catch (Exception e)
            {
                // Exceção aqui dentro quebraria a pintura de TODOS os
                // canvases: loga 1×, engole, e o LateUpdate do próximo
                // frame volta a sincronizar (e a tentar o guarda).
                if (!m_FinalGuardErrorLogged)
                {
                    m_FinalGuardErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
            finally
            {
                m_InFinalGuard = false;
            }
        }

        private void SyncStatusLine(bool finalGuard)
        {
            // Disable/enable no meio da sincronização: a cauda da
            // época velha aborta nas guardas de época (snapshot dela
            // não re-vincula por cima do vínculo aninhado), mas o
            // RefreshAll do OnEnable aninhado não faz o takeover de
            // conteúdo — sem repetir, escrita por fora sobreviveria
            // a este frame justamente no guarda final. Repete com
            // snapshot fresco, no máximo 3×: callback que alterna o
            // View a cada reparo não pode travar o frame num loop, e
            // a pintura do OnEnable aninhado + a sincronização do
            // frame seguinte fecham o resto.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int epoch = m_EnableEpoch;
                SyncStatusLineCore(finalGuard, epoch);
                if (epoch == m_EnableEpoch || this == null ||
                    !isActiveAndEnabled) return;
            }
        }

        private void SyncStatusLineCore(bool finalGuard, int epoch)
        {
            // Linha conferida todo frame, não só no refresh de ~0,5 s:
            // painel/linha/fio destruídos, trocados ou reparentados por
            // fora são corrigidos aqui, ainda neste frame e antes da
            // pintura final. Estacionário: só Find por nome +
            // comparações de referência, sem alocação. A repintura da
            // linha nova já nasce com o flag EXAUSTO atual: o
            // RenderStatus lê o flag vivo, não um cache do frame
            // anterior.
            EnsureStatusLine(finalGuard);
            // Callback de peça reativada/gráfico desligado pode ter
            // desativado este View no meio da conferência: o
            // OnDisable já desvinculou tudo — continuar aqui
            // re-vincularia nome/stats com o painel desativado; e se
            // religou no meio, o snapshot abaixo seria o da época
            // velha por cima do vínculo novo (guarda de época).
            if (!EpochAlive(epoch)) return;
            // Snapshot atômico: State+Stats+Generation de um único
            // Resolve — ler as três propriedades em sequência resolveria
            // três vezes e poderia parear componente de um spawn com o
            // token de outro se a troca caísse entre as leituras.
            HudLocalPlayer.TryGetSnapshot(out _, out int generation,
                out CoreStatsHandler stats, out CorePlayerState state);
            // Vínculo que lança não pode abortar o resto da
            // sincronização (máximo/EXAUSTO/takeover) todo frame:
            // loga 1×, a Generation não commitada faz a próxima
            // sincronização tentar o vínculo de novo, e o takeover
            // abaixo roda mesmo assim.
            TryBindState(state, generation);
            if (!EpochAlive(epoch)) return;
            if (m_State == null && m_LastShownName != FallbackName)
                ApplyName(null);
            // ApplyName escreve no Text do nome: callback disso que
            // alterna o View não pode deixar o TryBindStats abaixo
            // vincular os stats do snapshot velho.
            if (!EpochAlive(epoch)) return;
            TryBindStats(stats, generation);
            if (!EpochAlive(epoch)) return;
            // Snapshot que lançou no evento deixou o cache parcial:
            // ressincroniza da lista já, antes do takeover pintar o
            // parcial como se fosse o valor. Falha de novo mantém a
            // flag (retry na próxima sincronização) sem bloquear o
            // takeover — exceção aqui dentro é contida.
            if (m_StatsSnapshotDirty)
            {
                if (m_StatList == null) m_StatsSnapshotDirty = false;
                else
                {
                    try
                    {
                        SnapshotStats();
                        m_StatsSnapshotDirty = false;
                        m_StatEventErrorLogged = false;
                        RenderStatus();
                    }
                    catch (Exception e)
                    {
                        if (!m_StatEventErrorLogged)
                        {
                            m_StatEventErrorLogged = true;
                            Debug.LogException(e, this);
                        }
                    }
                }
                // Idem após o vínculo: pintura do snapshot pode ter
                // desativado o View por callback — máximo/EXAUSTO/
                // takeover abaixo escreveriam com o painel desativado
                // (o OnDisable já desvinculou tudo; religar no meio
                // idem — época nova, snapshot novo no retry).
                if (!EpochAlive(epoch)) return;
            }
            // Máximo também no mesmo frame: ele é definição do
            // StatsConfig e não muda no template, mas se mudar sem
            // evento de stat (buff/config recarregada) ou só ficar
            // visível depois do vínculo (0/NaN na leitura dele), o
            // caminho assinado não tem outro gatilho além do refresh
            // de ~0,5 s — "HP 80/100" com máximo já 120, ou "--"
            // sobrevivendo meio segundo. São 2 TryGetValue sem
            // alocação por sincronização (o degradado já paga isso no
            // poll); NaN normaliza p/ 0 p/ não repintar todo frame
            // (NaN != NaN) e o RenderStatus trata 0 como "--".
            if (m_Stats != null)
            {
                float hpMax = SafeGetMax(StatKeys.Health);
                float staminaMax = SafeGetMax(StatKeys.Stamina);
                if (hpMax != m_HpMax || staminaMax != m_StaminaMax)
                {
                    m_HpMax = hpMax;
                    m_StaminaMax = staminaMax;
                    RenderStatus();
                }
            }
            if (!EpochAlive(epoch)) return;
            // Borda do EXAUSTO sem outro motivo de pintura neste frame:
            // se a linha nova/re-vínculo/poll já pintou, o RenderStatus
            // sincronizou o flag cacheado com o vivo e isto não dispara;
            // se nada pintou e o flag virou, repinta ainda neste frame.
            if (CurrentExhaustedFlag() != m_LastExhaustedFlag)
                RenderStatus();
            // Sem esta guarda, callback que desativou o View na
            // pintura do EXAUSTO veria o takeover abaixo reativar
            // peças e repintar a linha com o painel desativado (ou,
            // religando no meio, por cima da época nova).
            if (!EpochAlive(epoch)) return;
            // Takeover do conteúdo: escrita por fora na linha (texto,
            // âncora/cor do fio, estilo) é desfeita ainda neste frame,
            // mesmo sem mudança de valor/identidade — sem isto ela
            // sobreviveria até o próximo dano/dreno mudar o exibido.
            EnsureStatusContent(finalGuard);
        }

        private IEnumerator PollLoop()
        {
            // Poll da época em que nasceu: disable/enable no meio de
            // um RefreshAll faz o OnEnable aninhado parar este poll
            // (m_Poll apontava p/ ele) e iniciar o da época nova —
            // se este sobreviver ao StopCoroutine, a guarda de época
            // o encerra em vez de dois polls disputarem o refresh.
            int epoch = m_EnableEpoch;
            while (true)
            {
                yield return m_RefreshWait;
                if (!EpochAlive(epoch)) yield break;
                // Exceção aqui encerraria a corrotina para sempre
                // (latência/engrenagem/fit congelados até religar o
                // painel): loga 1× e o próximo tick tenta de novo.
                try
                {
                    RefreshAll();
                    m_PollErrorLogged = false;
                }
                catch (Exception e)
                {
                    if (!m_PollErrorLogged)
                    {
                        m_PollErrorLogged = true;
                        Debug.LogException(e, this);
                    }
                }
                if (!EpochAlive(epoch)) yield break;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            // Android: mexer no volume e sair/matar o app não pode perder
            // a preferência (SetFloat sem Save só grava depois).
            if (paused) PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            unchecked { m_EnableEpoch++; }
            UnsubscribeFinalGuard();
            UnbindState();
            UnbindStats();
            PlayerPrefs.Save();
        }

        private void RefreshAll()
        {
            int epoch = m_EnableEpoch;
            // O RenderStatus lê o flag EXAUSTO vivo: pintura da linha
            // nova/re-vínculo já nasce com o estado atual mesmo se o
            // OnEnable cair antes do LateUpdate do frame em que a flag
            // virou (e a borda, se vier depois, é do LateUpdate).
            EnsureStatusLine(false);
            if (!EpochAlive(epoch)) return;
            HudLocalPlayer.TryGetSnapshot(out _, out int generation,
                out CoreStatsHandler stats, out CorePlayerState state);
            // Idem SyncStatusLine: vínculo que lança não congela
            // engrenagem/nome/latência do refresh nem re-vincula com
            // o View desativado por callback no meio do caminho —
            // nem com o snapshot velho se o callback religou o View
            // (o RefreshAll aninhado já pintou a época nova; abortar
            // a cauda aqui é o que impede o fantasma por cima dela).
            TryBindState(state, generation);
            if (!EpochAlive(epoch)) return;
            TryBindStats(stats, generation);
            if (!EpochAlive(epoch)) return;
            // Sem mudança de vínculo o Bind acima pode não pintar (ex.:
            // OnEnable com o exibido esquecido): o RenderStatus é
            // no-op de escrita quando o exibido não muda, então chamá-lo
            // aqui garante a 1ª pintura completa sem sujar o canvas no
            // refresh estacionário de ~0,5 s.
            RenderStatus();
            // Callback da pintura pode ter desativado o View:
            // engrenagem/nome/latência abaixo não escrevem com o
            // painel desativado (o OnEnable repinta tudo ao religar;
            // religar no meio idem, pela guarda de época).
            if (!EpochAlive(epoch)) return;
            // Engrenagem mais escura enquanto a personalização está aberta;
            // só atribui a cor quando o estado muda (não suja o canvas à toa).
            if (GearBackground != null)
            {
                int gearOpen = HudCustomizeScreen.IsOpen ? 1 : 0;
                if (gearOpen != m_LastGearOpen)
                {
                    m_LastGearOpen = gearOpen;
                    GearBackground.color = gearOpen == 1
                        ? PlayerPanelModule.GearButtonOpenColor
                        : PlayerPanelModule.GearButtonColor;
                }
            }
            // Com jogador ligado, o nome vem da leitura no bind + evento —
            // reler PlayerName aqui alocaria uma string a cada refresh. Sem
            // jogador (menu/despawn/desconexão), volta ao fallback em vez
            // de manter o nome de quem saiu na tela.
            if (m_State == null) ApplyName(null);
            if (!EpochAlive(epoch)) return;
            // Reajusta a fonte se a largura mudou (rotação/resolução/safe area).
            FitNameText();
            if (!EpochAlive(epoch)) return;
            ApplyLatency();
        }

        // ---------- Nome ----------

        // Vínculo contido: exceção dele (assinatura, leitura de nome,
        // snapshot) loga 1× e não aborta quem chamou — a Generation
        // só commita no fim do vínculo, então a próxima
        // sincronização/refresh tenta de novo em vez de o vínculo
        // parcial virar definitivo.
        private void TryBindState(CorePlayerState state, int generation)
        {
            try
            {
                BindStateIfChanged(state, generation);
                m_BindErrorLogged = false;
            }
            catch (Exception e)
            {
                if (!m_BindErrorLogged)
                {
                    m_BindErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
        }

        private void TryBindStats(CoreStatsHandler stats, int generation)
        {
            try
            {
                BindStatsIfChanged(stats, generation);
                m_BindErrorLogged = false;
            }
            catch (Exception e)
            {
                if (!m_BindErrorLogged)
                {
                    m_BindErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
        }

        // Máximo normalizado e contido: NaN vira 0 (guardado cru,
        // NaN != NaN repintaria todo frame) e exceção da leitura
        // (definição nula no config) vira 0/"--" logado 1×, sem
        // abortar sincronização/takeover — a conferência de máximo
        // do SyncStatusLine relê todo frame e sai do "--" quando a
        // leitura voltar.
        private float SafeGetMax(int statHash)
        {
            try
            {
                float max = m_Stats.GetMaxValue(statHash);
                m_MaxErrorLogged = false;
                return float.IsNaN(max) ? 0f : max;
            }
            catch (Exception e)
            {
                if (!m_MaxErrorLogged)
                {
                    m_MaxErrorLogged = true;
                    Debug.LogException(e, this);
                }
                return 0f;
            }
        }

        private void BindStateIfChanged(CorePlayerState state,
            int generation)
        {
            int epoch = m_EnableEpoch;
            // ReferenceEquals, não o == da Unity: estado destruído e novo
            // null são "iguais" para o fake-null, e o bind velho (com a
            // assinatura) ficaria pendurado em vez de cair no fallback.
            if (ReferenceEquals(state, m_State))
            {
                // Mesmo State, época nova (morte/respawn/reconexão
                // reusando o objeto): a assinatura continua válida, mas
                // o nome pode ter mudado sem evento — o replay do
                // OnNetworkSpawn só dispara OnNameChanged com nome
                // não-vazio, então nome apagado/trocado na nova sessão
                // deixaria o anterior na tela. Relê 1× por Generation
                // (PlayerName aloca a string; nunca por frame). Handler
                // null no mesmo State = assinatura anterior lançou:
                // assina agora, em vez de só reler o nome e nunca
                // receber evento. A Generation só commita depois da
                // releitura — se ela lançar, a próxima sincronização
                // relê de novo.
                if (state != null &&
                    (generation != m_BoundNameGeneration ||
                     m_NameHandler == null))
                {
                    if (m_NameHandler == null) SubscribeName(state);
                    ApplyName(state.PlayerName);
                    // Época avançou na pintura do nome: o vínculo
                    // aninhado já commitou a Generation dele — este
                    // commit velho não sobrescreve.
                    if (epoch == m_EnableEpoch &&
                        ReferenceEquals(m_State, state))
                        m_BoundNameGeneration = generation;
                }
                return;
            }
            UnbindState();
            m_State = state;
            if (m_State != null)
            {
                SubscribeName(m_State);
                ApplyName(m_State.PlayerName);
            }
            // Commit só no fim (e só se o vínculo continua este e a
            // época é a mesma — callback da pintura pode ter
            // desvinculado, ou desvinculado e religado com vínculo
            // novo já commitado): exceção acima deixa a Generation
            // velha e a próxima sincronização completa o vínculo.
            if (epoch == m_EnableEpoch &&
                ReferenceEquals(m_State, state))
                m_BoundNameGeneration = generation;
        }

        private void SubscribeName(CorePlayerState state)
        {
            // Handler capturando a identidade: evento atrasado de um
            // jogador anterior (snapshot de invocação) não sobrescreve
            // o nome do atual. Aloca 1× por vínculo, nunca por frame.
            // O campo só recebe o handler depois de assinar: se o +=
            // lançar, handler null continua significando "não
            // assinado" e o retry acima assina de verdade. Exceção
            // no evento é contida aqui: propagar quebraria quem
            // disparou a troca de nome (rede/gameplay) por causa do
            // painel; loga 1× e o fit é tentado de novo no refresh
            // (o cache do fit só commita depois de medir).
            CorePlayerState bound = state;
            Action<string> handler = newName =>
            {
                if (!ReferenceEquals(m_State, bound)) return;
                try
                {
                    ApplyName(newName);
                    m_NameErrorLogged = false;
                }
                catch (Exception e)
                {
                    if (!m_NameErrorLogged)
                    {
                        m_NameErrorLogged = true;
                        Debug.LogException(e, this);
                    }
                }
            };
            state.OnNameChanged += handler;
            m_NameHandler = handler;
        }

        private void UnbindState()
        {
            // Campos limpos antes de desassinar e exceção contida:
            // desassinar que lança não pode deixar o vínculo meio
            // desfeito nem abortar o OnDisable antes do UnbindStats.
            // Handler que sobreviver à remoção é neutralizado pela
            // guarda de identidade dele (m_State já não é o bound).
            CorePlayerState state = m_State;
            Action<string> handler = m_NameHandler;
            m_NameHandler = null;
            m_State = null;
            m_BoundNameGeneration = int.MinValue;
            if (!ReferenceEquals(state, null) && handler != null)
            {
                try { state.OnNameChanged -= handler; }
                catch { /* guarda de identidade neutraliza o resto */ }
            }
        }

        private void ApplyName(string rawName)
        {
            // Só é chamado no bind, no evento e na perda do jogador — nunca
            // por frame. O nome bruto não é logado nem fica guardado: só o
            // exibido (≤15).
            string shown = SanitizeName(rawName);
            if (shown.Length > 15)
            {
                int cut = 14;
                // Não partir um par surrogate (emoji) no corte.
                if (char.IsHighSurrogate(shown[cut - 1])) cut--;
                shown = shown.Substring(0, cut) + "…";
            }
            if (shown == m_LastShownName)
            {
                FitNameText(); // refs podem ter sido ligadas depois do bind
                return;
            }
            m_LastShownName = shown;
            FitNameText();
        }

        /// <summary>
        /// Nome exibível: sem controles/quebras (quebrariam o layout de uma
        /// linha) nem marcas bidi/zero-width (spoofing visual do nome).
        /// Nome limpo não aloca além do Trim; o caminho sujo é raro.
        /// Tags tipo &lt;color&gt; não são removidas: o rich text do Text é
        /// desligado em <see cref="FitNameText"/>, então aparecem literais.
        /// </summary>
        private static string SanitizeName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return FallbackName;
            string trimmed = rawName.Trim();
            bool dirty = false;
            for (int i = 0; i < trimmed.Length; i++)
                if (IsUnsafeNameChar(trimmed[i])) { dirty = true; break; }
            if (!dirty) return trimmed;

            var builder = new System.Text.StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (!IsUnsafeNameChar(c)) builder.Append(c);
                else if (char.IsWhiteSpace(c)) builder.Append(' ');
            }
            string cleaned = builder.ToString().Trim();
            return cleaned.Length == 0 ? FallbackName : cleaned;
        }

        private static bool IsUnsafeNameChar(char c)
        {
            return char.IsControl(c)
                || c == '\u00AD'                    // hífen suave (invisível)
                || c == '\u061C'                    // marca de letra árabe
                || c == '\u180E'                    // separador vocálico mongol
                || c == '\u200B' || c == '\u200C'   // zero-width space / não-juntador
                || c == '\u200E' || c == '\u200F'   // marcas direcionais
                || c == '\u2028' || c == '\u2029'   // quebra de linha/parágrafo
                || (c >= '\u202A' && c <= '\u202E') // embeddings/overrides bidi
                || c == '\u2060'                    // word joiner
                || (c >= '\u2066' && c <= '\u2069') // isolados bidi
                || c == '\uFEFF';
        }

        /// <summary>
        /// Garante que o nome caiba no retângulo dele (174 px fixos entre o
        /// avatar e a zona de conexão — painel de largura fixa na fase 3, o
        /// retângulo não aperta mais em 4:3) sem sobrepor as barras/ms — o
        /// Text do HudTheme usa Overflow, então sem isto um nome de 15
        /// caracteres (~190 px a 23 pt normal) invadiria a zona de conexão.
        /// Encolhe a fonte proporcionalmente (mín. 12) e, só
        /// no caso extremo (ex.: 15×"W"), trunca com "…" até caber.
        /// </summary>
        private void FitNameText()
        {
            int epoch = m_EnableEpoch;
            if (NameText == null || m_LastShownName == null) return;
            // Nome é dado de outro jogador: nunca interpretar como markup
            // (<size>/<color> estouraria o painel / falsificaria a UI).
            if (NameText.supportRichText) NameText.supportRichText = false;
            float available = ((RectTransform)NameText.transform).rect.width;
            if (available <= 10f) return; // layout ainda não pronto; próximo refresh ajusta
            if (m_LastShownName == m_LastFitName &&
                Mathf.Abs(available - m_LastFitWidth) < 0.5f) return;
            // Cache do fit só commita no fim: exceção ao medir
            // (preferredWidth) com o cache já commitado faria todo
            // refresh seguinte sair pelo early-return acima com
            // fonte/texto pela metade para sempre.

            string text = m_LastShownName;
            NameText.fontSize = NameFontSize;
            NameText.text = text;
            // Escrita que alternou o View: o fit aninhado já mediu o
            // nome novo — continuar truncando/commitando o velho
            // deixaria nome fantasma com cache de fit "certo".
            if (!EpochAlive(epoch)) return;
            float preferred = NameText.preferredWidth;
            if (preferred <= available)
            {
                m_LastFitName = m_LastShownName;
                m_LastFitWidth = available;
                return;
            }

            int size = Mathf.Clamp(
                Mathf.FloorToInt(NameFontSize * available / preferred),
                NameMinFontSize, NameFontSize);
            NameText.fontSize = size;
            preferred = NameText.preferredWidth;

            while (preferred > available && text.Length > 4)
            {
                string core = text.EndsWith("…")
                    ? text.Substring(0, text.Length - 1)
                    : text;
                int cut = core.Length - 1;
                // Remover o par surrogate inteiro, não só a metade baixa.
                if (cut > 0 && char.IsLowSurrogate(core[cut])) cut--;
                text = core.Substring(0, cut) + "…";
                NameText.text = text;
                if (!EpochAlive(epoch)) return;
                preferred = NameText.preferredWidth;
            }
            if (!EpochAlive(epoch)) return;
            m_LastFitName = m_LastShownName;
            m_LastFitWidth = available;
        }

        // ------ HP / stamina / EXAUSTO (escritor único, mesmo frame) ------

        // Localiza a linha de status pelos nomes estáveis (contrato com
        // o módulo, que só constrói a linha — não há segundo escritor
        // para desligar). Conferida no LateUpdate de todo frame: no
        // regime estacionário são só Finds por nome + comparações de
        // referência, sem alocação — e é isso que impede a conferência
        // de anular o mesmo-frame: painel/linha/fio destruídos,
        // trocados ou reparentados por fora não esperam o refresh de
        // ~0,5 s com este View escrevendo na linha velha, invisível,
        // enquanto a nova congela no "--" de nascença. Transform
        // ausente já procurado neste painel é ausência aceita
        // (identidade guardada, sem busca repetida); componente
        // ausente em transform presente re-tenta a cada conferência,
        // para um Text/Image adicionado depois ser achado.
        private void EnsureStatusLine(bool finalGuard)
        {
            int epoch = m_EnableEpoch;
            Transform panel = transform.Find("PlayerPanel");
            if (panel == null)
            {
                // Painel ainda não construído ou removido/reparentado
                // para fora do contêiner: sem linha não há o que
                // pintar. Solta as refs para nunca escrever numa linha
                // órfã; o próximo LateUpdate tenta de novo, no frame
                // em que o painel (re)aparecer sob o contêiner.
                m_LinePanel = null;
                m_StatusTransform = null;
                m_FillTransform = null;
                m_StatusText = null;
                m_StyledStatusText = null;
                m_StatusOutline = null;
                m_StaminaFill = null;
                m_StaminaFillImage = null;
                m_TrackImage = null;
                // Geometria também solta: sem isto a conferência de
                // conteúdo continuaria escrevendo nos retângulos órfãos
                // da linha que saiu do contêiner.
                m_GeometryStatusTransform = null;
                m_StatusRect = null;
                m_GeometryTrackTransform = null;
                m_TrackRect = null;
                return;
            }
            Transform status = panel.Find("PlayerStatus");
            // Track localizado independente do fill: fill removido
            // não deixa o fundo/geometria do track sem dono (track
            // opaco sozinho já finge fôlego), e fill reparentado p/
            // fora do track não é achado pelo caminho — órfão não é
            // escrito enquanto o track visível é reparado.
            Transform track = panel.Find("StaminaTrack");
            Transform fill = track != null
                ? track.Find("StaminaFill") : null;
            // Estacionário: mesma identidade já conferida, nenhum
            // componente destruído no transform vivo (fake-null: ref
            // gerenciada não-null comparando == null) e nenhum
            // componente faltando em transform presente.
            if (ReferenceEquals(panel, m_LinePanel) &&
                ReferenceEquals(status, m_StatusTransform) &&
                ReferenceEquals(fill, m_FillTransform) &&
                // Track trocado (mesmo fio reparentado p/ ele): o
                // retângulo/imagem conferidos são os do track velho.
                ReferenceEquals(track, m_GeometryTrackTransform) &&
                !IsDestroyed(m_StatusText) &&
                !IsDestroyed(m_StaminaFill) &&
                !IsDestroyed(m_StaminaFillImage) &&
                !IsDestroyed(m_TrackImage) &&
                (status == null || m_StatusText != null) &&
                (track == null || m_TrackImage != null) &&
                (fill == null ||
                 (m_StaminaFill != null && m_StaminaFillImage != null)))
                return;

            Text previousStatusText = m_StatusText;
            RectTransform previousFill = m_StaminaFill;
            Image previousFillImage = m_StaminaFillImage;
            Image previousTrackImage = m_TrackImage;
            m_LinePanel = panel;
            m_StatusTransform = status;
            m_FillTransform = fill;
            // Sem a peça neste painel, a ref velha é fantasma: limpa em
            // vez de continuar pintando nela.
            m_StatusText = status != null ? status.GetComponent<Text>() : null;
            // as, não cast: fio sem RectTransform (hierarquia quebrada
            // por fora) vira fio ausente em vez de exceção todo frame.
            m_StaminaFill = fill as RectTransform;
            m_StaminaFillImage = fill != null ? fill.GetComponent<Image>() : null;
            m_TrackImage = track != null ? track.GetComponent<Image>() : null;
            CaptureStatusGeometry(status, track);
            // Geometria intrínseca reposta JÁ na localização, não só na
            // conferência de conteúdo do fim da sincronização: quem
            // chama daqui (OnEnable/refresh) pode pintar antes dela, e
            // peça trocada já deslocada não pode nascer deslocada.
            RepairStatusGeometry();
            // Geometria/estilo/reparo reativam peças e desligam
            // gráficos: callback disso pode desativar o View no meio
            // da localização, e as fases seguintes (estilo, fio,
            // repintura) não escrevem com o painel desativado — o
            // OnEnable + takeover completam ao religar — e religar
            // no meio idem: os locais previous* são da época velha e
            // a localização aninhada já repintou a linha nova.
            if (!EpochAlive(epoch)) return;
            // Sem Text a linha não está morta: o fio continua pintando
            // (e vice-versa) — peça faltando não congela a outra, e o
            // Text que (re)aparecer é achado na próxima conferência e
            // repintado no mesmo frame em que aparecer.
            bool newStatusText =
                !ReferenceEquals(previousStatusText, m_StatusText);
            bool newFill = m_StaminaFill != null &&
                           !ReferenceEquals(previousFill, m_StaminaFill);
            // Image do fio trocada no mesmo fill: sem repintura a cor
            // dela (padrão da nova) ficaria até a próxima troca de estado.
            bool newFillImage = m_StaminaFillImage != null &&
                !ReferenceEquals(previousFillImage, m_StaminaFillImage);
            bool newTrackImage = m_TrackImage != null &&
                !ReferenceEquals(previousTrackImage, m_TrackImage);
            if (newStatusText) m_StatusOutline = null;
            if (m_StatusText != null &&
                !ReferenceEquals(m_StyledStatusText, m_StatusText))
                StyleStatusText(!finalGuard);
            if (!EpochAlive(epoch)) return;
            // Fio/imagem (re)achados podem vir mexidos por fora
            // (anchorMin/offsets/tipo/sprite/enabled/active): o reparo
            // entra antes da repintura, senão o RenderStatus só
            // acertaria anchorMax+cor e o resto vazaria.
            if (newFill || newFillImage || newTrackImage)
                RepairStatusFill(finalGuard);
            if (!EpochAlive(epoch)) return;
            // Linha (re)achada já nasce por cima dos irmãos do painel
            // (ver StatusOrderDiverged): pintar antes disto deixaria
            // a 1ª pintura sob um filho extra que a cobre.
            RepairStatusOrder();
            if (!EpochAlive(epoch)) return;
            // Refs (re)achadas: força repintura com o cache atual, ainda
            // neste frame. Se só o fio faltava e continua faltando, não
            // reseta nada (senão o texto seria reescrito a cada
            // conferência).
            if (!newStatusText && !newFill && !newFillImage &&
                !newTrackImage) return;
            ResetShownStatus();
            RenderStatus();
        }

        // Estilo de leitura da linha (takeover ao (re)achar o Text e ao
        // desfazer escrita por fora no EnsureStatusContent): cores por
        // rich text (sem nome de jogador nele) e legível pequeno —
        // 14 px em peso normal sobre o painel translúcido some contra
        // céu/chão claros; negrito + contorno escuro de 1 px dão
        // contraste sem aumentar a fonte (a coluna tem 174 px e o texto
        // mais largo, "HP 100/100 · Fôlego 100", já ocupa quase tudo) e
        // sem custo estacionário: o contorno só redesenha quando o
        // texto muda, junto com ele. Só leitura — nenhum botão nem
        // opção nova aqui.
        // allowAddOutline=false no guarda final pré-pintura: adicionar
        // componente ali é o único reparo adiado (para o LateUpdate);
        // todo o resto é escrita escalar e entra no mesmo frame.
        private void StyleStatusText(bool allowAddOutline)
        {
            int epoch = m_EnableEpoch;
            m_StyledStatusText = m_StatusText;
            // Estado visível inteiro, não só peso/contorno: enabled/
            // active desligados, cor base escura/transparente (ela
            // MULTIPLICA as cores do rich text), fonte removida,
            // best-fit/alinhamento/overflow trocados, material custom,
            // raycast ligado ou escala/rotação da peça mexidas por
            // fora apagariam/deslocariam a linha sem tocar no texto —
            // e o takeover tem que desfazer isso também. A geometria
            // do retângulo (âncoras/offsets/pivô intrínsecos) é
            // reposta pelo RepairStatusGeometry;
            // painel/posição/escala/alfa da personalização não são
            // tocados (quem escondeu/moveu o painel decidiu).
            if (!m_StatusText.gameObject.activeSelf)
                m_StatusText.gameObject.SetActive(true);
            // SetActive dispara callback síncrono: se ele alternou
            // este View, a época nova já estilizou a peça dela e a
            // cauda daqui escreveria nos campos já trocados.
            if (!EpochAlive(epoch)) return;
            if (!m_StatusText.enabled) m_StatusText.enabled = true;
            if (m_StatusText.color != Color.white)
                m_StatusText.color = Color.white;
            // Identidade, não só ausência: fonte trocada por fora
            // (outra família/peso) quebra a leitura de 14 px com
            // texto/cor/tamanho "certos". Sem fonte do tema (strip),
            // cai para a do nome/latência do próprio painel em vez de
            // deixar fonte nula/trocada invisível; sem nenhuma, a que
            // estiver fica (não há o que impor).
            Font desiredFont = DesiredStatusFont();
            if (desiredFont != null &&
                m_StatusText.font != desiredFont)
                m_StatusText.font = desiredFont;
            RepairPieceGroup(m_StatusText.gameObject);
            RepairPieceFitters(m_StatusText.gameObject);
            // Duplicado antes do renderer: desligá-lo pode limpar a
            // malha partilhada, e o reparo do renderer + a repintura
            // que segue este estilo repõem alfa/cor e vértices.
            RepairExtraGraphics(m_StatusText.gameObject, m_StatusText);
            RepairPieceMeshEffects(m_StatusText.gameObject, true,
                m_StatusText);
            RepairGraphicRenderer(m_StatusText);
            if (!m_StatusText.supportRichText)
                m_StatusText.supportRichText = true;
            if (m_StatusText.fontSize != 14) m_StatusText.fontSize = 14;
            if (m_StatusText.fontStyle != FontStyle.Bold)
                m_StatusText.fontStyle = FontStyle.Bold;
            if (m_StatusText.alignment != TextAnchor.MiddleLeft)
                m_StatusText.alignment = TextAnchor.MiddleLeft;
            if (m_StatusText.horizontalOverflow !=
                HorizontalWrapMode.Overflow)
                m_StatusText.horizontalOverflow =
                    HorizontalWrapMode.Overflow;
            if (m_StatusText.verticalOverflow !=
                VerticalWrapMode.Overflow)
                m_StatusText.verticalOverflow = VerticalWrapMode.Overflow;
            if (m_StatusText.resizeTextForBestFit)
                m_StatusText.resizeTextForBestFit = false;
            if (HasCustomMaterial(m_StatusText))
                m_StatusText.material = null;
            if (m_StatusText.raycastTarget)
                m_StatusText.raycastTarget = false;
            if (!m_StatusText.maskable) m_StatusText.maskable = true;
            if (m_StatusText.alignByGeometry)
                m_StatusText.alignByGeometry = false;
            if (m_StatusText.lineSpacing != 1f)
                m_StatusText.lineSpacing = 1f;
            RepairPieceIntruders(m_StatusText.gameObject, null,
                !allowAddOutline);
            Transform textTransform = m_StatusText.transform;
            if (textTransform.localScale != Vector3.one)
                textTransform.localScale = Vector3.one;
            if (!IsIdentityRotation(textTransform.localRotation))
                textTransform.localRotation = Quaternion.identity;
            Outline outline = m_StatusOutline;
            if (outline == null ||
                outline.transform != textTransform)
                outline = m_StatusText.GetComponent<Outline>();
            if (outline == null && allowAddOutline)
                outline = m_StatusText.gameObject.AddComponent<Outline>();
            if (!EpochAlive(epoch)) return;
            m_StatusOutline = outline;
            // Shadow/Outline extra ligado por fora empilha o
            // deslocamento sobre o nosso (texto borrado/deslocado com
            // o cacheado "certo"; Shadow puro nem apareceria num
            // GetComponents<Outline>): desliga os demais — desligar é
            // escrita escalar, vale também no guarda final; destruir
            // fica p/ quem criou. Buffer reutilizado, sem alocação.
            m_StatusText.GetComponents(m_ShadowBuffer);
            for (int i = 0; i < m_ShadowBuffer.Count; i++)
            {
                Shadow extra = m_ShadowBuffer[i];
                if (extra != null && extra != outline &&
                    extra.enabled)
                {
                    extra.enabled = false;
                    // Buffer partilhado: reparo aninhado o repovoa, e
                    // seguir o loop leria a lista da época nova com o
                    // outline velho (podia desligar o outline dela).
                    if (!EpochAlive(epoch)) return;
                }
            }
            if (outline != null)
            {
                if (!outline.enabled) outline.enabled = true;
                if (outline.effectColor != StatusOutlineColor)
                    outline.effectColor = StatusOutlineColor;
                if (outline.effectDistance != StatusOutlineDistance)
                    outline.effectDistance = StatusOutlineDistance;
            }
        }

        // Reparo do fio além de anchorMax+cor (que são do
        // RenderStatus): anchorMin/offsets mexidos deslocam/esticam o
        // preenchimento com o anchorMax "certo", e enabled/active/
        // tipo/sprite/material/raycast/escala trocados escondem ou
        // deformam o fio sem tocar na fração. Geometria intrínseca do
        // fio (preenche o track a partir da esquerda), independente
        // do tamanho/personalização do painel.
        private void RepairStatusFill(bool finalGuard)
        {
            int epoch = m_EnableEpoch;
            // Track reparado mesmo sem fill: fundo opaco/geometria
            // mexida sozinhos já fingem fôlego ou somem com o trilho.
            Transform track = m_GeometryTrackTransform;
            if (track != null)
            {
                if (!track.gameObject.activeSelf)
                    track.gameObject.SetActive(true);
                if (!EpochAlive(epoch)) return;
                // Escala/rotação do track multiplicam o fio: track
                // em escala 0 some com ele com fração/cor certas (a
                // geometria do retângulo dele é do
                // RepairStatusGeometry).
                if (track.localScale != Vector3.one)
                    track.localScale = Vector3.one;
                if (!IsIdentityRotation(track.localRotation))
                    track.localRotation = Quaternion.identity;
                RepairPieceGroup(track.gameObject);
                RepairPieceFitters(track.gameObject);
                RepairExtraGraphics(track.gameObject, m_TrackImage);
                RepairPieceMeshEffects(track.gameObject, false,
                    m_TrackImage);
                // Único filho legítimo do track é o fio; filho extra
                // ativo desenhado depois dele cobriria o preenchimento.
                RepairPieceIntruders(track.gameObject,
                    m_FillTransform, finalGuard);
            }
            if (m_TrackImage != null)
            {
                // Fundo intrínseco (espelho do BuildStatusLine):
                // branco translúcido sem sprite. Cor opaca/sprite/
                // tipo trocados fariam o trilho parecer cheio (ou
                // sumir) com fração e cor do fio "certas".
                if (!m_TrackImage.enabled) m_TrackImage.enabled = true;
                if (m_TrackImage.color != TrackBackgroundColor)
                    m_TrackImage.color = TrackBackgroundColor;
                if (m_TrackImage.type != Image.Type.Simple)
                    m_TrackImage.type = Image.Type.Simple;
                if (m_TrackImage.sprite != null)
                    m_TrackImage.sprite = null;
                if (HasCustomMaterial(m_TrackImage))
                    m_TrackImage.material = null;
                if (m_TrackImage.raycastTarget)
                    m_TrackImage.raycastTarget = false;
                if (m_TrackImage.fillAmount != 1f)
                    m_TrackImage.fillAmount = 1f;
                if (m_TrackImage.preserveAspect)
                    m_TrackImage.preserveAspect = false;
                if (m_TrackImage.useSpriteMesh)
                    m_TrackImage.useSpriteMesh = false;
                if (!m_TrackImage.maskable)
                    m_TrackImage.maskable = true;
                RepairGraphicRenderer(m_TrackImage);
            }
            if (m_StaminaFill != null)
            {
                if (!m_StaminaFill.gameObject.activeSelf)
                    m_StaminaFill.gameObject.SetActive(true);
                if (!EpochAlive(epoch)) return;
                RepairPieceGroup(m_StaminaFill.gameObject);
                RepairPieceFitters(m_StaminaFill.gameObject);
                RepairExtraGraphics(m_StaminaFill.gameObject,
                    m_StaminaFillImage);
                RepairPieceMeshEffects(m_StaminaFill.gameObject,
                    false, m_StaminaFillImage);
                RepairPieceIntruders(m_StaminaFill.gameObject, null,
                    finalGuard);
                if (m_StaminaFill.anchorMin != Vector2.zero)
                    m_StaminaFill.anchorMin = Vector2.zero;
                if (m_StaminaFill.offsetMin != Vector2.zero)
                    m_StaminaFill.offsetMin = Vector2.zero;
                if (m_StaminaFill.offsetMax != Vector2.zero)
                    m_StaminaFill.offsetMax = Vector2.zero;
                // Pivô central (o do HudTheme.Rect) e z zero: pivô
                // trocado desloca a peça ao mexer em âncora/escala e z
                // fora do plano some com ela em canvas de câmera, com
                // fração/cor "certas".
                if (m_StaminaFill.pivot != CenterPivot)
                    m_StaminaFill.pivot = CenterPivot;
                RepairLocalZ(m_StaminaFill);
                if (m_StaminaFill.localScale != Vector3.one)
                    m_StaminaFill.localScale = Vector3.one;
                if (!IsIdentityRotation(m_StaminaFill.localRotation))
                    m_StaminaFill.localRotation = Quaternion.identity;
            }
            else if (m_FillTransform != null)
            {
                // Fio sem RectTransform (hierarquia quebrada): sem
                // âncora p/ impor, mas a casca continua nossa —
                // desativada/com grupo alfa 0/em escala 0 ela
                // esconderia a imagem com cor/enabled "certos", e o
                // RectTransform que voltar nasce sobre casca limpa.
                RepairPieceShell(m_FillTransform,
                    m_StaminaFillImage, null, finalGuard);
            }
            if (m_StaminaFillImage != null)
            {
                if (!m_StaminaFillImage.enabled)
                    m_StaminaFillImage.enabled = true;
                if (m_StaminaFillImage.type != Image.Type.Simple)
                    m_StaminaFillImage.type = Image.Type.Simple;
                if (m_StaminaFillImage.sprite != null)
                    m_StaminaFillImage.sprite = null;
                if (HasCustomMaterial(m_StaminaFillImage))
                    m_StaminaFillImage.material = null;
                if (m_StaminaFillImage.raycastTarget)
                    m_StaminaFillImage.raycastTarget = false;
                if (m_StaminaFillImage.fillAmount != 1f)
                    m_StaminaFillImage.fillAmount = 1f;
                if (m_StaminaFillImage.preserveAspect)
                    m_StaminaFillImage.preserveAspect = false;
                if (m_StaminaFillImage.useSpriteMesh)
                    m_StaminaFillImage.useSpriteMesh = false;
                if (!m_StaminaFillImage.maskable)
                    m_StaminaFillImage.maskable = true;
                RepairGraphicRenderer(m_StaminaFillImage);
            }
        }

        // Liga os retângulos atuais à geometria intrínseca (ver os
        // campos): os VALORES impostos são constantes do contrato com
        // o módulo, nunca lidos da peça — peça trocada já deslocada
        // por fora antes da 1ª localização é reparada, não adotada.
        // Ausência limpa a ref (órfão não é escrito/conferido) e a
        // peça que voltar é religada e reimposta. Peça sem
        // RectTransform (hierarquia quebrada) fica sem geometria p/
        // impor, como o fio sem RectTransform já ficava sem âncora.
        private void CaptureStatusGeometry(Transform status,
            Transform track)
        {
            m_GeometryStatusTransform = status;
            m_StatusRect = status as RectTransform;
            m_GeometryTrackTransform = track;
            m_TrackRect = track as RectTransform;
        }

        private bool StatusGeometryDiverged()
        {
            // Escala/rotação/z do texto também aqui, não só no estilo:
            // sem o Text (componente faltando) a peça deslocada tem
            // que divergir do mesmo jeito p/ o reparo rodar.
            return (m_StatusRect != null &&
                    (m_StatusRect.anchorMin != Vector2.zero ||
                     m_StatusRect.anchorMax != Vector2.one ||
                     m_StatusRect.offsetMin != StatusOffsetMin ||
                     m_StatusRect.offsetMax != StatusOffsetMax ||
                     m_StatusRect.pivot != CenterPivot ||
                     m_StatusRect.localScale != Vector3.one ||
                     !IsIdentityRotation(m_StatusRect.localRotation) ||
                     m_StatusRect.localPosition.z != 0f)) ||
                   (m_TrackRect != null &&
                    (m_TrackRect.anchorMin != Vector2.zero ||
                     m_TrackRect.anchorMax != Vector2.one ||
                     m_TrackRect.offsetMin != TrackOffsetMin ||
                     m_TrackRect.offsetMax != TrackOffsetMax ||
                     m_TrackRect.pivot != CenterPivot ||
                     m_TrackRect.localScale != Vector3.one ||
                     !IsIdentityRotation(m_TrackRect.localRotation) ||
                     m_TrackRect.localPosition.z != 0f));
        }

        // Repõe a geometria intrínseca. Âncoras antes dos offsets:
        // trocar âncora recalcula offset p/ manter o retângulo, então
        // offsets só voltam ao intrínseco se escritos depois dela.
        private void RepairStatusGeometry()
        {
            if (m_StatusRect != null)
            {
                if (m_StatusRect.anchorMin != Vector2.zero)
                    m_StatusRect.anchorMin = Vector2.zero;
                if (m_StatusRect.anchorMax != Vector2.one)
                    m_StatusRect.anchorMax = Vector2.one;
                if (m_StatusRect.pivot != CenterPivot)
                    m_StatusRect.pivot = CenterPivot;
                if (m_StatusRect.offsetMin != StatusOffsetMin)
                    m_StatusRect.offsetMin = StatusOffsetMin;
                if (m_StatusRect.offsetMax != StatusOffsetMax)
                    m_StatusRect.offsetMax = StatusOffsetMax;
                if (m_StatusRect.localScale != Vector3.one)
                    m_StatusRect.localScale = Vector3.one;
                if (!IsIdentityRotation(m_StatusRect.localRotation))
                    m_StatusRect.localRotation = Quaternion.identity;
                RepairLocalZ(m_StatusRect);
            }
            if (m_TrackRect != null)
            {
                if (m_TrackRect.anchorMin != Vector2.zero)
                    m_TrackRect.anchorMin = Vector2.zero;
                if (m_TrackRect.anchorMax != Vector2.one)
                    m_TrackRect.anchorMax = Vector2.one;
                if (m_TrackRect.pivot != CenterPivot)
                    m_TrackRect.pivot = CenterPivot;
                if (m_TrackRect.offsetMin != TrackOffsetMin)
                    m_TrackRect.offsetMin = TrackOffsetMin;
                if (m_TrackRect.offsetMax != TrackOffsetMax)
                    m_TrackRect.offsetMax = TrackOffsetMax;
                if (m_TrackRect.localScale != Vector3.one)
                    m_TrackRect.localScale = Vector3.one;
                if (!IsIdentityRotation(m_TrackRect.localRotation))
                    m_TrackRect.localRotation = Quaternion.identity;
                RepairLocalZ(m_TrackRect);
            }
        }

        // z fora do plano do painel: em canvas de câmera a peça some
        // atrás dele com âncoras/offsets "certos". Só o z é tocado —
        // x/y são derivados das âncoras/offsets já impostos.
        private static void RepairLocalZ(Transform piece)
        {
            Vector3 position = piece.localPosition;
            if (position.z == 0f) return;
            position.z = 0f;
            piece.localPosition = position;
        }

        // Ordem de desenho entre os filhos do painel: quem desenha
        // por último cobre os anteriores. O takeover conferia o
        // conteúdo e os intrusos DENTRO das peças, mas não a ordem
        // delas no painel — um filho extra do painel (imagem opaca
        // sobre a coluna) desenhado depois da linha, um homônimo
        // duplicado depois dela com o "--" de nascença, ou a linha
        // mandada p/ trás dos irmãos cobria HP/fôlego/EXAUSTO para
        // sempre com texto/cor/fração/geometria todos "certos".
        // Status e track são sempre os dois últimos irmãos (track
        // por cima; não se sobrepõem: texto y 10–26, fio y 4–8, e a
        // coluna x 64–238 não encosta em avatar/nome/conexão, então
        // passar por cima dos irmãos legítimos não muda o visual —
        // e com raycast desligado nas peças, não bloqueia o toque
        // do painel/personalização). Sem desativar filho nenhum do
        // painel (território do módulo): o extra só perde a ordem
        // p/ a linha. Estacionário: dois GetSiblingIndex, sem
        // alocação e sem escrita.
        private bool StatusOrderDiverged()
        {
            Transform panel = m_LinePanel;
            if (panel == null) return false;
            // Contêiner também, mesmo sem linha: painel coberto
            // esconde nome/avatar/conexão junto, não só o status.
            if (ContainerOrderDiverged(panel)) return true;
            Transform status = m_StatusTransform;
            Transform track = m_GeometryTrackTransform;
            // Peça destruída (fake-null) ou já reparentada p/ fora
            // do painel não tem ordem p/ impor aqui: a localização
            // da próxima sincronização trata a ausência.
            bool hasStatus = status != null && status.parent == panel;
            bool hasTrack = track != null && track.parent == panel;
            if (!hasStatus && !hasTrack) return false;
            int last = panel.childCount - 1;
            if (hasTrack && track.GetSiblingIndex() != last)
                return true;
            if (hasStatus &&
                status.GetSiblingIndex() != (hasTrack ? last - 1 : last))
                return true;
            return false;
        }

        // Ordem de desenho no contêiner, um nível acima: a linha
        // por último DENTRO do painel não adianta se o painel
        // inteiro desenha atrás de um irmão — filho extra do
        // contêiner depois do painel (imagem opaca sobre ele), ou
        // o painel mandado p/ trás dos irmãos, cobria
        // HP/fôlego/EXAUSTO para sempre com a ordem interna e todo
        // o conteúdo "certos", e nenhuma conferência olhava p/
        // esse nível. Canônico é o que o módulo constrói: painel
        // penúltimo e engrenagem por último (ela fica ao lado do
        // painel, sem sobrepor; por cima dele só importa se a
        // personalização arrastar um sobre o outro, e aí quem
        // manda é o botão). Sem engrenagem no contêiner, painel
        // por último. Painel já por último também é canônico
        // (engrenagem atrás dele não cobre o painel; forçar a
        // troca só dispararia callback à toa). Quem está depois
        // do painel importa, não só o índice: painel penúltimo
        // com intruso por último e engrenagem antes dele continua
        // coberto. A ordem do contêiner na raiz do HUD é da
        // personalização/bootstrap e não é tocada aqui.
        // Estacionário: GetSiblingIndex + comparações de
        // referência, sem alocação e sem escrita.
        private bool ContainerOrderDiverged(Transform panel)
        {
            if (panel.parent != transform) return false;
            int last = transform.childCount - 1;
            int panelIndex = panel.GetSiblingIndex();
            if (panelIndex == last) return false;
            return panelIndex != last - 1 ||
                   !ReferenceEquals(transform.GetChild(last),
                       GearTransform());
        }

        // Engrenagem do contêiner por identidade cacheada (ver o
        // campo): Find só quando o cache morreu ou saiu do
        // contêiner — homônimo duplicado não faz a conferência
        // alternar entre as cópias a cada reparo.
        private Transform GearTransform()
        {
            Transform gear = m_GearTransform;
            if (gear != null && gear.parent == transform)
                return gear;
            gear = transform.Find("SettingsGearButton");
            m_GearTransform = gear;
            return gear;
        }

        private void RepairStatusOrder()
        {
            int epoch = m_EnableEpoch;
            if (!StatusOrderDiverged()) return;
            Transform panel = m_LinePanel;
            // Contêiner primeiro: painel por último e engrenagem
            // depois dele fecha a ordem canônica numa passada só
            // (intruso depois da engrenagem ou entre os dois cai
            // p/ trás dos dois), sem depender da sincronização
            // seguinte p/ convergir — no guarda final ela só viria
            // no frame seguinte, com este já pintado coberto. Sem
            // desativar irmão nenhum: o extra só perde a ordem.
            if (panel != null && ContainerOrderDiverged(panel))
            {
                panel.SetAsLastSibling();
                // SetAsLastSibling dispara
                // OnTransformChildrenChanged no contêiner: callback
                // disso pode desativar este View (ou destruir/
                // reparentar a engrenagem) no meio do reparo — as
                // escritas seguintes não rodam com o painel
                // desativado nem sobre peça morta/fora do
                // contêiner (fake-null e parent conferidos de novo).
                if (!EpochAlive(epoch)) return;
                Transform gear = GearTransform();
                if (gear != null && gear.parent == transform)
                    gear.SetAsLastSibling();
                if (!EpochAlive(epoch)) return;
                // Callback da engrenagem pode ter trocado o painel
                // de pai: a ordem interna abaixo só vale com ele
                // ainda sob o contêiner (a localização da próxima
                // sincronização trata a ausência).
                if (panel == null || panel.parent != transform)
                    return;
            }
            Transform status = m_StatusTransform;
            Transform track = m_GeometryTrackTransform;
            if (status != null && status.parent == panel)
                status.SetAsLastSibling();
            // Idem no painel: callback pode desativar este View (ou
            // destruir o track) no meio do reparo — a segunda
            // escrita não roda com o painel desativado nem sobre
            // peça morta (fake-null no != acima; religar no meio
            // idem, pela época — a ordem aninhada já é a nova).
            if (!EpochAlive(epoch)) return;
            if (track != null && track.parent == panel)
                track.SetAsLastSibling();
        }

        // Fonte imposta à linha: a do tema; sem ela (strip do
        // builtin), a do nome/latência do próprio painel — fonte
        // nula/trocada por fora não pode apagar a linha no caminho
        // degradado. Null só se o painel inteiro estiver sem fonte.
        private Font DesiredStatusFont()
        {
            Font font = HudTheme.Font;
            if (font != null) return font;
            if (NameText != null && NameText.font != null)
                return NameText.font;
            if (LatencyText != null && LatencyText.font != null)
                return LatencyText.font;
            return null;
        }

        // Material custom de verdade: o getter de Graphic.material
        // NÃO devolve null quando nenhum foi atribuído — cai para o
        // material padrão do uGUI. Comparar com null marcaria toda
        // peça como divergente para sempre (reparo + ResetShown +
        // repintura 2×/frame, âncora do fio reescrita todo frame).
        // Custom é só o que difere do padrão; atribuir o próprio
        // padrão é indistinguível e visualmente idêntico.
        private static bool HasCustomMaterial(Graphic graphic)
        {
            Material material = graphic.material;
            return material != null &&
                   material != Graphic.defaultGraphicMaterial;
        }

        // Alfa/cor/cull/material/malha do CanvasRenderer:
        // CrossFadeAlpha/SetAlpha, SetColor (a cor do Graphic vai
        // nos vértices; a do renderer multiplica por fora dela),
        // cull e Clear/SetMaterial/materialCount=0 apagam/tingem a
        // peça sem tocar em cor/texto/fração — takeover de conteúdo
        // que não olha o renderer deixa a linha invisível com tudo
        // "certo". Clear também é o que um Graphic duplicado faz ao
        // ser desligado por fora entre duas conferências: ele já
        // aparece desligado (sem divergência de duplicado), mas a
        // malha partilhada foi limpa e o nosso Graphic não está
        // sujo p/ o rebuild repô-la. O fade legítimo do painel é
        // CanvasGroup no elemento, nunca o renderer destas peças.
        // Material/malha só contam com canvas ativo: sem canvas (ou
        // com ele desligado) o rebuild nunca roda, materialCount
        // fica 0 legitimamente e contar divergência viraria reparo
        // perpétuo; quando o canvas voltar, o rebuild repõe e a
        // conferência volta a valer.
        private static bool GraphicRendererDiverged(Graphic graphic)
        {
            CanvasRenderer renderer = graphic.canvasRenderer;
            if (renderer == null) return false;
            if (renderer.GetAlpha() != 1f ||
                renderer.GetColor() != Color.white ||
                renderer.cull)
                return true;
            Canvas canvas = graphic.canvas;
            if (canvas == null || !canvas.isActiveAndEnabled ||
                !graphic.isActiveAndEnabled)
                return false;
            // Malha vazia também: SetMesh vazio mantém materialCount
            // e material "certos". As peças nunca geram malha vazia
            // legítima (texto sempre tem conteúdo, imagens são
            // quads mesmo com fração 0).
            Mesh mesh = renderer.GetMesh();
            return renderer.materialCount != 1 ||
                   renderer.GetMaterial(0) !=
                       graphic.materialForRendering ||
                   mesh == null || mesh.vertexCount == 0;
        }

        private static void RepairGraphicRenderer(Graphic graphic)
        {
            CanvasRenderer renderer = graphic.canvasRenderer;
            if (renderer == null) return;
            if (renderer.GetAlpha() != 1f) renderer.SetAlpha(1f);
            if (renderer.GetColor() != Color.white)
                renderer.SetColor(Color.white);
            if (renderer.cull) renderer.cull = false;
            // Malha/material apagados ou trocados por fora só voltam
            // no rebuild: marca material e vértices sujos p/ o
            // rebuild deste frame repô-los (sem isto o Graphic
            // "certo" continuaria sem malha até o valor mudar).
            Canvas canvas = graphic.canvas;
            if (canvas != null && canvas.isActiveAndEnabled &&
                graphic.isActiveAndEnabled &&
                GraphicRendererDiverged(graphic))
            {
                graphic.SetMaterialDirty();
                graphic.SetVerticesDirty();
            }
        }

        // Graphic duplicado na peça: o módulo põe exatamente um
        // (Text no status, Image no track/fio) e um segundo no mesmo
        // objeto partilha o CanvasRenderer — no rebuild do canvas
        // quem escreve a malha por último manda, então texto/cor/
        // fração do nosso podem estar "certos" e a tela mostrar o
        // duplicado (ou nada, se ele limpar a malha). keep null =
        // nosso componente ausente: qualquer Graphic ligado é
        // intruso desenhando no lugar da peça faltando. Desligar
        // (não destruir) é escrita escalar, vale no guarda final; e
        // como desligar pode limpar a malha partilhada, o nosso é
        // marcado sujo p/ o rebuild deste frame repô-la.
        private bool ExtraGraphicsDiverged(GameObject piece,
            Graphic keep)
        {
            piece.GetComponents(m_GraphicBuffer);
            for (int i = 0; i < m_GraphicBuffer.Count; i++)
            {
                Graphic extra = m_GraphicBuffer[i];
                if (extra != null && extra != keep && extra.enabled)
                    return true;
            }
            return false;
        }

        private void RepairExtraGraphics(GameObject piece,
            Graphic keep)
        {
            int epoch = m_EnableEpoch;
            piece.GetComponents(m_GraphicBuffer);
            bool disabled = false;
            for (int i = 0; i < m_GraphicBuffer.Count; i++)
            {
                Graphic extra = m_GraphicBuffer[i];
                if (extra != null && extra != keep && extra.enabled)
                {
                    extra.enabled = false;
                    disabled = true;
                    // OnDisable do extra pode alternar este View e o
                    // reparo aninhado repovoa o buffer partilhado:
                    // seguir leria a lista nova com o keep velho e
                    // podia desligar o Graphic legítimo da época nova.
                    if (!EpochAlive(epoch)) return;
                }
            }
            if (disabled && keep != null) keep.SetVerticesDirty();
        }

        // Efeito de malha extra ligado deforma/desloca a peça no
        // rebuild sem tocar em texto/cor/fração. No texto o único
        // legítimo é a família Shadow (o Outline cacheado + extras
        // dela já têm conferência própria); no track/fio/casca sem
        // Text nenhum efeito é legítimo, Shadow incluído.
        private bool PieceMeshEffectsDiverged(GameObject piece,
            bool shadowAllowed)
        {
            piece.GetComponents(m_MeshEffectBuffer);
            for (int i = 0; i < m_MeshEffectBuffer.Count; i++)
            {
                BaseMeshEffect effect = m_MeshEffectBuffer[i];
                if (effect != null && effect.enabled &&
                    !(shadowAllowed && effect is Shadow))
                    return true;
            }
            return false;
        }

        private void RepairPieceMeshEffects(GameObject piece,
            bool shadowAllowed, Graphic keep)
        {
            int epoch = m_EnableEpoch;
            piece.GetComponents(m_MeshEffectBuffer);
            bool disabled = false;
            for (int i = 0; i < m_MeshEffectBuffer.Count; i++)
            {
                BaseMeshEffect effect = m_MeshEffectBuffer[i];
                if (effect != null && effect.enabled &&
                    !(shadowAllowed && effect is Shadow))
                {
                    effect.enabled = false;
                    disabled = true;
                    if (!EpochAlive(epoch)) return; // idem buffer acima
                }
            }
            // Malha já deformada pelo efeito só volta no rebuild.
            if (disabled && keep != null) keep.SetVerticesDirty();
        }

        // Casca da peça: tudo que esconde/deforma sem ser o
        // componente principal — active, CanvasGroup, fitter,
        // intrusos, Graphic/efeito duplicados, escala/rotação/z.
        // É a conferência que continua valendo quando o componente
        // falta (status sem Text, fio sem RectTransform) ou quando
        // a peça vizinha falta (track sem fill: active/grupo/fitter
        // dele não podem depender do fill p/ serem conferidos).
        private bool PieceShellDiverged(Transform piece,
            Graphic keep, Transform allowedChild)
        {
            GameObject pieceObject = piece.gameObject;
            return !pieceObject.activeSelf ||
                   PieceGroupDiverged(pieceObject) ||
                   PieceFittersDiverged(pieceObject) ||
                   PieceIntrudersDiverged(pieceObject, allowedChild) ||
                   ExtraGraphicsDiverged(pieceObject, keep) ||
                   PieceMeshEffectsDiverged(pieceObject, false) ||
                   piece.localScale != Vector3.one ||
                   !IsIdentityRotation(piece.localRotation) ||
                   piece.localPosition.z != 0f;
        }

        private void RepairPieceShell(Transform piece, Graphic keep,
            Transform allowedChild, bool finalGuard)
        {
            int epoch = m_EnableEpoch;
            GameObject pieceObject = piece.gameObject;
            if (!pieceObject.activeSelf) pieceObject.SetActive(true);
            if (!EpochAlive(epoch)) return;
            RepairPieceGroup(pieceObject);
            RepairPieceFitters(pieceObject);
            RepairExtraGraphics(pieceObject, keep);
            RepairPieceMeshEffects(pieceObject, false, keep);
            RepairPieceIntruders(pieceObject, allowedChild,
                finalGuard);
            if (piece.localScale != Vector3.one)
                piece.localScale = Vector3.one;
            if (!IsIdentityRotation(piece.localRotation))
                piece.localRotation = Quaternion.identity;
            RepairLocalZ(piece);
        }

        // Fitter de layout ligado numa peça redimensiona/reposiciona
        // no rebuild do canvas — que roda DEPOIS do guarda final
        // pré-pintura, então geometria reparada aqui seria desfeita
        // ainda neste frame, na pintura. Desligar (não destruir) é
        // escrita escalar e vale também no guarda final.
        private bool PieceFittersDiverged(GameObject piece)
        {
            piece.GetComponents(m_SizeFitterBuffer);
            for (int i = 0; i < m_SizeFitterBuffer.Count; i++)
                if (m_SizeFitterBuffer[i] != null &&
                    m_SizeFitterBuffer[i].enabled) return true;
            piece.GetComponents(m_AspectFitterBuffer);
            for (int i = 0; i < m_AspectFitterBuffer.Count; i++)
                if (m_AspectFitterBuffer[i] != null &&
                    m_AspectFitterBuffer[i].enabled) return true;
            return false;
        }

        private void RepairPieceFitters(GameObject piece)
        {
            int epoch = m_EnableEpoch;
            piece.GetComponents(m_SizeFitterBuffer);
            for (int i = 0; i < m_SizeFitterBuffer.Count; i++)
                if (m_SizeFitterBuffer[i] != null &&
                    m_SizeFitterBuffer[i].enabled)
                {
                    m_SizeFitterBuffer[i].enabled = false;
                    if (!EpochAlive(epoch)) return; // buffer partilhado
                }
            piece.GetComponents(m_AspectFitterBuffer);
            for (int i = 0; i < m_AspectFitterBuffer.Count; i++)
                if (m_AspectFitterBuffer[i] != null &&
                    m_AspectFitterBuffer[i].enabled)
                {
                    m_AspectFitterBuffer[i].enabled = false;
                    if (!EpochAlive(epoch)) return;
                }
        }

        // CanvasGroup posto por fora numa peça da linha: alfa < 1
        // apaga texto/fio sem tocar em texto/cor/fração, e
        // ignoreParentGroups furaria a opacidade personalizada do
        // painel só p/ esta peça. O grupo legítimo da personalização
        // mora no PAINEL (elemento), nunca nestas peças — grupo aqui
        // com alfa 1 e sem ignorar pai é inofensivo e fica. TODOS os
        // grupos da peça: o produto nativo multiplica duplicados, e
        // um segundo grupo alfa 0 esconderia a peça com o primeiro
        // "certo" (GetComponent só enxergaria ele).
        private bool PieceGroupDiverged(GameObject piece)
        {
            piece.GetComponents(m_GroupBuffer);
            for (int i = 0; i < m_GroupBuffer.Count; i++)
            {
                CanvasGroup group = m_GroupBuffer[i];
                if (group != null &&
                    (group.alpha != 1f || group.ignoreParentGroups))
                    return true;
            }
            return false;
        }

        private void RepairPieceGroup(GameObject piece)
        {
            piece.GetComponents(m_GroupBuffer);
            for (int i = 0; i < m_GroupBuffer.Count; i++)
            {
                CanvasGroup group = m_GroupBuffer[i];
                if (group == null) continue;
                if (group.alpha != 1f) group.alpha = 1f;
                if (group.ignoreParentGroups)
                    group.ignoreParentGroups = false;
            }
        }

        // Intrusos na peça: componente/filho que o módulo nunca pôs
        // e que esconde, recorta, reposiciona ou cobre a linha com
        // todo o conteúdo "certo" — Canvas aninhado (sorting próprio
        // atrás do painel, desligado some com a peça, e o alfa de
        // CanvasGroup ancestral não atravessa Canvas aninhado: a
        // linha vazaria sobre menu/personalização), Mask/RectMask2D
        // (recorte, padding grande apaga), grupo de layout (mexe nos
        // filhos no rebuild do canvas, depois do guarda final) e
        // filho extra ativo (gráfico desenhado depois da peça a
        // cobre; texto/fio não têm filho legítimo, o track só o fio).
        private bool PieceIntrudersDiverged(GameObject piece,
            Transform allowedChild)
        {
            if (piece.GetComponent<Canvas>() != null) return true;
            piece.GetComponents(m_MaskBuffer);
            for (int i = 0; i < m_MaskBuffer.Count; i++)
                if (m_MaskBuffer[i] != null && m_MaskBuffer[i].enabled)
                    return true;
            piece.GetComponents(m_RectMaskBuffer);
            for (int i = 0; i < m_RectMaskBuffer.Count; i++)
                if (m_RectMaskBuffer[i] != null &&
                    m_RectMaskBuffer[i].enabled) return true;
            piece.GetComponents(m_LayoutGroupBuffer);
            for (int i = 0; i < m_LayoutGroupBuffer.Count; i++)
                if (m_LayoutGroupBuffer[i] != null &&
                    m_LayoutGroupBuffer[i].enabled) return true;
            Transform pieceTransform = piece.transform;
            for (int i = 0; i < pieceTransform.childCount; i++)
            {
                Transform child = pieceTransform.GetChild(i);
                if (!ReferenceEquals(child, allowedChild) &&
                    child.gameObject.activeSelf) return true;
            }
            return false;
        }

        private void RepairPieceIntruders(GameObject piece,
            Transform allowedChild, bool finalGuard)
        {
            int epoch = m_EnableEpoch;
            Canvas intruderCanvas = piece.GetComponent<Canvas>();
            if (intruderCanvas != null)
            {
                if (!finalGuard)
                {
                    // Destroy fora da pintura é processado antes de
                    // renderizar: a peça volta ao canvas do painel
                    // ainda neste frame (desligar o Canvas aninhado
                    // esconderia a peça em vez de devolvê-la).
                    Destroy(intruderCanvas);
                }
                else
                {
                    // No guarda pré-pintura destruir mexeria no
                    // rebuild em curso: normaliza p/ não esconder nem
                    // reordenar neste frame e agenda a destruição —
                    // o LateUpdate seguinte também a pede, e o alfa
                    // ancestral volta a valer com ela.
                    if (!intruderCanvas.enabled)
                        intruderCanvas.enabled = true;
                    if (intruderCanvas.overrideSorting)
                        intruderCanvas.overrideSorting = false;
                    if (intruderCanvas.overridePixelPerfect)
                        intruderCanvas.overridePixelPerfect = false;
                    Destroy(intruderCanvas);
                }
            }
            piece.GetComponents(m_MaskBuffer);
            for (int i = 0; i < m_MaskBuffer.Count; i++)
                if (m_MaskBuffer[i] != null && m_MaskBuffer[i].enabled)
                    m_MaskBuffer[i].enabled = false;
            piece.GetComponents(m_RectMaskBuffer);
            for (int i = 0; i < m_RectMaskBuffer.Count; i++)
                if (m_RectMaskBuffer[i] != null &&
                    m_RectMaskBuffer[i].enabled)
                    m_RectMaskBuffer[i].enabled = false;
            piece.GetComponents(m_LayoutGroupBuffer);
            for (int i = 0; i < m_LayoutGroupBuffer.Count; i++)
                if (m_LayoutGroupBuffer[i] != null &&
                    m_LayoutGroupBuffer[i].enabled)
                    m_LayoutGroupBuffer[i].enabled = false;
            Transform pieceTransform = piece.transform;
            for (int i = 0; i < pieceTransform.childCount; i++)
            {
                Transform child = pieceTransform.GetChild(i);
                if (!ReferenceEquals(child, allowedChild) &&
                    child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                    // Callback do SetActive pode alternar este View e
                    // trocar a peça/filho legítimo: seguir o loop com
                    // o allowedChild velho desativaria o filho novo
                    // (ex.: o fio recém-trocado) já pintado pela
                    // época nova.
                    if (!EpochAlive(epoch)) return;
                }
            }
        }

        private static bool IsIdentityRotation(Quaternion rotation)
        {
            return Mathf.Abs(rotation.x) <= 0.0001f &&
                   Mathf.Abs(rotation.y) <= 0.0001f &&
                   Mathf.Abs(rotation.z) <= 0.0001f &&
                   Mathf.Abs(Mathf.Abs(rotation.w) - 1f) <= 0.0001f;
        }

        private static readonly Color StatusOutlineColor =
            new Color(0f, 0f, 0f, 0.85f);
        private static readonly Vector2 StatusOutlineDistance =
            new Vector2(1f, -1f);

        // Takeover do conteúdo, todo frame depois das pinturas: o
        // visível tem que ser exatamente o último valor que ESTE View
        // escreveu. Escrita por fora (segundo componente, resíduo de
        // cópia antiga, "--" de nascença numa linha que trocou sem a
        // identidade mudar) é desfeita ainda neste frame, mesmo sem
        // mudança de HP/stamina/EXAUSTO — sem isto ela sobreviveria
        // até o próximo valor exibido mudar. Estacionário: só leituras
        // de campo/propriedade + comparações, sem alocação e sem
        // escrita (não suja o canvas).
        private void EnsureStatusContent(bool finalGuard)
        {
            int epoch = m_EnableEpoch;
            bool diverged = false;
            if (m_StatusText != null)
            {
                // Sem último texto escrito (nunca pintou / pintura
                // anterior lançou) o visível não é nosso: divergência
                // força a 1ª pintura em vez de adotar o que estiver lá.
                if (m_LastStatusText == null ||
                    m_StatusText.text != m_LastStatusText)
                    diverged = true;
                // Estilo também é conteúdo da linha: rich text desligado
                // mostraria as tags <color> literais, e peso/contorno
                // trocados por fora quebram a leitura pequena. Idem o
                // resto do estado visível (ver StyleStatusText):
                // enabled/active/cor base/fonte/best-fit/alinhamento/
                // overflow/material/raycast/escala/rotação/grupo.
                // Fonte só conta divergência se houver fonte imposta
                // para repor (tema, ou nome/latência no degradado) —
                // divergência irreparável aqui repintaria todo frame.
                Transform textTransform = m_StatusText.transform;
                Font desiredFont = DesiredStatusFont();
                if (!m_StatusText.gameObject.activeSelf ||
                    !m_StatusText.enabled ||
                    m_StatusText.color != Color.white ||
                    (desiredFont != null &&
                     m_StatusText.font != desiredFont) ||
                    PieceGroupDiverged(m_StatusText.gameObject) ||
                    PieceFittersDiverged(m_StatusText.gameObject) ||
                    GraphicRendererDiverged(m_StatusText) ||
                    !m_StatusText.supportRichText ||
                    m_StatusText.fontSize != 14 ||
                    m_StatusText.fontStyle != FontStyle.Bold ||
                    m_StatusText.alignment != TextAnchor.MiddleLeft ||
                    m_StatusText.horizontalOverflow !=
                        HorizontalWrapMode.Overflow ||
                    m_StatusText.verticalOverflow !=
                        VerticalWrapMode.Overflow ||
                    m_StatusText.resizeTextForBestFit ||
                    HasCustomMaterial(m_StatusText) ||
                    m_StatusText.raycastTarget ||
                    !m_StatusText.maskable ||
                    m_StatusText.alignByGeometry ||
                    m_StatusText.lineSpacing != 1f ||
                    PieceIntrudersDiverged(
                        m_StatusText.gameObject, null) ||
                    ExtraGraphicsDiverged(m_StatusText.gameObject,
                        m_StatusText) ||
                    PieceMeshEffectsDiverged(m_StatusText.gameObject,
                        true) ||
                    textTransform.localScale != Vector3.one ||
                    !IsIdentityRotation(textTransform.localRotation))
                    diverged = true;
                // Outline cacheado: destruído (fake-null), em outro
                // transform ou desligado/mexido é divergência. Ausente
                // de verdade só conta fora do guarda final — lá não se
                // adiciona componente, e contar repintaria à toa até o
                // LateUpdate seguinte adicioná-lo.
                Outline outline = m_StatusOutline;
                if (outline == null)
                {
                    if (!finalGuard) diverged = true;
                }
                else if (outline.transform != textTransform ||
                         !outline.enabled ||
                         outline.effectColor != StatusOutlineColor ||
                         outline.effectDistance != StatusOutlineDistance)
                    diverged = true;
                // Shadow/Outline extra LIGADO empilha deslocamento
                // sobre o nosso; extra desligado não tem efeito visível
                // e não conta (senão divergiria p/ sempre, pois o
                // reparo só desliga). Buffer reutilizado, sem alocação.
                m_StatusText.GetComponents(m_ShadowBuffer);
                for (int i = 0; i < m_ShadowBuffer.Count; i++)
                {
                    Shadow extra = m_ShadowBuffer[i];
                    if (extra != null && extra != outline &&
                        extra.enabled)
                    {
                        diverged = true;
                        break;
                    }
                }
            }
            // Geometria do texto/track deslocada/encolhida por fora:
            // some com a linha com todo o conteúdo "certo".
            if (StatusGeometryDiverged()) diverged = true;
            // Ordem no painel: filho extra desenhado depois da linha
            // (ou linha mandada p/ trás) cobre tudo com o conteúdo
            // "certo" (ver StatusOrderDiverged).
            if (StatusOrderDiverged()) diverged = true;
            // Sem Text a casca continua conferida inteira: desativada/
            // grupo alfa 0/fitter/escala 0/Graphic intruso nela
            // esconderia ou fingiria a linha, e o Text que voltar
            // nasceria sobre a casca mexida.
            if (m_StatusText == null && m_StatusTransform != null &&
                PieceShellDiverged(m_StatusTransform, null, null))
                diverged = true;
            // Casca + fundo do track também são o fôlego visível (ver
            // RepairStatusFill): track desativado/grupo alfa 0/fitter
            // ou fundo opaco/sprite/tipo por fora some com o trilho
            // ou finge trilho cheio com a fração certa. Vale sem fill
            // também — a conferência do track não depende do fill.
            if (m_GeometryTrackTransform != null &&
                PieceShellDiverged(m_GeometryTrackTransform,
                    m_TrackImage, m_FillTransform))
                diverged = true;
            if (m_TrackImage != null &&
                (!m_TrackImage.enabled ||
                 m_TrackImage.color != TrackBackgroundColor ||
                 m_TrackImage.type != Image.Type.Simple ||
                 m_TrackImage.sprite != null ||
                 HasCustomMaterial(m_TrackImage) ||
                 m_TrackImage.raycastTarget ||
                 m_TrackImage.fillAmount != 1f ||
                 m_TrackImage.preserveAspect ||
                 m_TrackImage.useSpriteMesh ||
                 !m_TrackImage.maskable ||
                 GraphicRendererDiverged(m_TrackImage)))
                diverged = true;
            if (m_StaminaFill != null)
            {
                // Âncora do fio: m_LastFraction é a última fração
                // ESCRITA (a quantização do RenderStatus pode segurar
                // diferença menor que o limiar, mas o que está na tela
                // é ela). anchorMin/offsets/active/escala/rotação
                // também são o fio visível (ver RepairStatusFill). A
                // casca do track já foi conferida acima, sem depender
                // do fill existir.
                if (!m_StaminaFill.gameObject.activeSelf ||
                    PieceGroupDiverged(m_StaminaFill.gameObject) ||
                    PieceFittersDiverged(m_StaminaFill.gameObject) ||
                    PieceIntrudersDiverged(
                        m_StaminaFill.gameObject, null) ||
                    ExtraGraphicsDiverged(m_StaminaFill.gameObject,
                        m_StaminaFillImage) ||
                    PieceMeshEffectsDiverged(
                        m_StaminaFill.gameObject, false) ||
                    m_StaminaFill.anchorMin != Vector2.zero ||
                    m_StaminaFill.offsetMin != Vector2.zero ||
                    m_StaminaFill.offsetMax != Vector2.zero ||
                    m_StaminaFill.pivot != CenterPivot ||
                    m_StaminaFill.localPosition.z != 0f ||
                    m_StaminaFill.localScale != Vector3.one ||
                    !IsIdentityRotation(m_StaminaFill.localRotation))
                    diverged = true;
                // Sem fração escrita o anchorMax visível não é nosso.
                // Comparação invertida (não "Abs > tol"): âncora NaN
                // posta por fora some com o fio e Abs(NaN) > tol é
                // falso — NaN tem que contar divergência.
                if (m_LastFraction < 0f) diverged = true;
                else
                {
                    Vector2 anchorMax = m_StaminaFill.anchorMax;
                    if (!(Mathf.Abs(anchorMax.x - m_LastFraction) <=
                            0.0001f) ||
                        !(Mathf.Abs(anchorMax.y - 1f) <= 0.0001f))
                        diverged = true;
                }
            }
            else if (m_FillTransform != null &&
                     PieceShellDiverged(m_FillTransform,
                         m_StaminaFillImage, null))
            {
                // Fio sem RectTransform: sem âncora p/ conferir, mas
                // casca desativada/grupo alfa 0/escala 0 esconderia
                // a imagem com cor/enabled "certos" (ver
                // RepairStatusFill).
                diverged = true;
            }
            if (m_StaminaFillImage != null)
            {
                if (!m_StaminaFillImage.enabled ||
                    m_StaminaFillImage.type != Image.Type.Simple ||
                    m_StaminaFillImage.sprite != null ||
                    HasCustomMaterial(m_StaminaFillImage) ||
                    m_StaminaFillImage.raycastTarget ||
                    m_StaminaFillImage.fillAmount != 1f ||
                    m_StaminaFillImage.preserveAspect ||
                    m_StaminaFillImage.useSpriteMesh ||
                    !m_StaminaFillImage.maskable ||
                    GraphicRendererDiverged(m_StaminaFillImage))
                    diverged = true;
                // Sem estado pintado a cor visível não é nossa.
                if (m_LastStatusState == int.MinValue) diverged = true;
                else
                {
                    Color expected = m_LastStatusState == 0
                        ? HudTheme.Yellow : HudTheme.Red;
                    if (m_StaminaFillImage.color != expected)
                        diverged = true;
                }
            }
            if (!diverged) return;
            if (m_StatusText != null) StyleStatusText(!finalGuard);
            else if (m_StatusTransform != null)
                RepairPieceShell(m_StatusTransform, null, null,
                    finalGuard);
            // Reativar peça/desligar gráfico intruso pode disparar
            // callback que desativa o View no meio do takeover: as
            // fases seguintes não reativam nem repintam com o painel
            // desativado — o OnEnable esquece o exibido e o próximo
            // takeover completa o reparo ao religar — e religar no
            // meio idem: a época nova repintou, e o retry do
            // SyncStatusLine refaz o takeover com snapshot fresco
            // em vez de esta cauda resetar/repintar por cima dela.
            if (!EpochAlive(epoch)) return;
            RepairStatusFill(finalGuard);
            if (!EpochAlive(epoch)) return;
            RepairStatusGeometry();
            if (!EpochAlive(epoch)) return;
            // Por cima dos irmãos antes de repintar: repintar sob um
            // filho extra que cobre a linha não adiantaria nada.
            RepairStatusOrder();
            if (!EpochAlive(epoch)) return;
            ResetShownStatus();
            RenderStatus();
        }

        // Componente destruído: referência gerenciada viva, mas o
        // objeto Unity morreu (fake-null). Ausência de verdade é
        // ReferenceEquals null e não conta como destruído.
        private static bool IsDestroyed(UnityEngine.Object obj)
        {
            return obj == null && !ReferenceEquals(obj, null);
        }

        // Esquece o que foi exibido: o próximo RenderStatus reescreve
        // texto/cor/fio mesmo se os valores não mudaram (linha nova,
        // religar, escrita por fora desfeita).
        private void ResetShownStatus()
        {
            m_LastHp = int.MinValue;
            m_LastHpMax = int.MinValue;
            m_LastStamina = int.MinValue;
            m_LastStatusState = int.MinValue;
            m_LastHpBand = int.MinValue;
            m_LastFraction = -1f;
            m_LastStatusText = null;
        }

        private void BindStatsIfChanged(CoreStatsHandler stats,
            int generation)
        {
            int epoch = m_EnableEpoch;
            if (ReferenceEquals(stats, m_Stats) &&
                generation == m_BoundGeneration)
            {
                // Sem lista assinável (reflexão falhou / lista ainda não
                // existe): os VALORES vêm do poll público conferido
                // aqui, ou seja, no LateUpdate de todo frame — dano/
                // dreno/regen do caminho degradado também pintam no
                // mesmo frame, sem atraso de tick (o poll é dicionário
                // + varredura linear curta, sem alocação, e o
                // RenderStatus só escreve quando o exibido muda). Só o
                // retry de assinar a lista (reflexão) espera ~0,5 s
                // entre tentativas; quando ele finalmente assina, o
                // snapshot dele substitui o poll sem salto. A borda do
                // EXAUSTO não depende disto (flag vivo no RenderStatus
                // + conferência no LateUpdate, mesmo frame).
                if (m_Stats != null && m_StatList == null)
                {
                    if (Time.unscaledTime >= m_NextFallbackRetry)
                    {
                        m_NextFallbackRetry =
                            Time.unscaledTime + FallbackInterval;
                        if (TrySubscribeStats())
                        {
                            RenderStatus();
                            return;
                        }
                        // Assinatura continua falhando: presença na
                        // lista é reconferida junto (mesma cadência),
                        // p/ stat inserido/removido no degradado não
                        // esperar um segundo timer.
                        m_NextFallbackPresenceCheck = 0f;
                    }
                    FallbackPoll();
                    RenderStatus();
                }
                return;
            }
            // Mesmo handler, geração nova = morte/respawn/sessão reusando
            // o objeto: a assinatura continua válida, mas o cache pode
            // estar velho se a transição não gerou evento para cá (sync
            // inicial da lista, restore antes do LateUpdate). Re-lê
            // máximos + snapshot e repinta já — HP de antes da morte não
            // sobrevive à morte, nem o 0 sobrevive ao respawn.
            bool sameHandler = ReferenceEquals(stats, m_Stats) &&
                               stats != null;
            if (!sameHandler)
            {
                UnbindStats();
                m_Stats = stats;
            }
            // Generation só commita no fim do vínculo: exceção no
            // meio (snapshot, pintura) com ela já commitada faria a
            // próxima sincronização sair pelo caminho estacionário
            // com o cache parcial/velho para sempre.
            m_NextFallbackRetry = Time.unscaledTime + FallbackInterval;
            m_NextFallbackPresenceCheck = 0f;
            m_HpPresent = false;
            m_StaminaPresent = false;
            m_HpMax = 0f;
            m_StaminaMax = 0f;
            if (m_Stats != null)
            {
                // Máximo é definição do StatsConfig (não muda em runtime):
                // lido 1× por vínculo/geração, nunca por evento/frame
                // (o RenderStatus só re-lê enquanto estiver inválido).
                // Se vier 0/NaN (stat não definido), mostra "--".
                m_HpMax = SafeGetMax(StatKeys.Health);
                m_StaminaMax = SafeGetMax(StatKeys.Stamina);
                // Mesmo handler, geração nova: a assinatura só continua
                // válida se a LISTA for a mesma instância. Se o handler
                // recriou a NetworkList no respawn/reconexão (campo
                // trocado), assinar a velha congelaria a linha no
                // snapshot dela e o retry (só com lista null) nunca
                // assumiria. Relê a instância 1× por geração (reflexão
                // cacheada, nunca por frame) e troca a assinatura se
                // ela mudou; leitura null cai no poll + retry.
                if (sameHandler && m_StatList != null &&
                    !ReferenceEquals(ReadRuntimeStats(m_Stats),
                        m_StatList))
                    UnsubscribeStatList();
                if (m_StatList != null)
                {
                    // Snapshot da lista já assinada que lança (lista
                    // descartada no respawn): solta a assinatura e
                    // cai no poll degradado + retry, em vez de abortar
                    // o vínculo todo frame com o cache limpo e a tela
                    // no valor velho.
                    try
                    {
                        SnapshotStats();
                        m_StatsSnapshotDirty = false;
                    }
                    catch
                    {
                        UnsubscribeStatList();
                        FallbackPoll();
                    }
                }
                else if (!TrySubscribeStats()) FallbackPoll();
            }
            RenderStatus();
            // Mesmo handler com Generation nova commitada pelo
            // vínculo aninhado (disable/enable na pintura): sem a
            // guarda de época este commit velho regrediria a
            // Generation e o cache novo seria tratado como velho.
            if (epoch == m_EnableEpoch &&
                ReferenceEquals(m_Stats, stats))
                m_BoundGeneration = generation;
        }

        private void UnsubscribeStatList()
        {
            // Idem UnbindState: campos limpos antes e exceção
            // contida — handler que sobreviver é neutralizado pela
            // guarda de identidade dele (m_StatList já não é o bound).
            NetworkList<RuntimeStat> list = m_StatList;
            NetworkList<RuntimeStat>.OnListChangedDelegate handler =
                m_StatHandler;
            m_StatHandler = null;
            m_StatList = null;
            if (list != null && handler != null)
            {
                try { list.OnListChanged -= handler; }
                catch { /* guarda de identidade neutraliza o resto */ }
            }
        }

        private void UnbindStats()
        {
            UnsubscribeStatList();
            m_Stats = null;
            m_BoundGeneration = int.MinValue;
            m_StatsSnapshotDirty = false;
            m_FallbackPresenceStats = null;
            m_FallbackHpListed = false;
            m_FallbackStaminaListed = false;
        }

        private bool TrySubscribeStats()
        {
            NetworkList<RuntimeStat> list = ReadRuntimeStats(m_Stats);
            if (list == null) return false;
            try
            {
                m_StatList = list;
                SnapshotStats();
                // Captura a identidade da lista: evento atrasado de um
                // vínculo anterior não repinta por cima do jogador atual.
                NetworkList<RuntimeStat> bound = list;
                m_StatHandler = change =>
                {
                    if (ReferenceEquals(m_StatList, bound))
                        OnStatListChanged(change);
                };
                m_StatList.OnListChanged += m_StatHandler;
                return true;
            }
            catch
            {
                // Lista morta/descartada no meio do vínculo: sem isto o
                // m_StatList ficaria não-null sem assinatura e o retry
                // (que só roda com lista null) nunca assumiria — linha
                // congelada no último valor.
                UnsubscribeStatList();
                return false;
            }
        }

        private void SnapshotStats()
        {
            m_HpPresent = false;
            m_StaminaPresent = false;
            // Índice, não foreach: o GetEnumerator da NetworkList devolve
            // IEnumerator<T> (enumerador encaixotado = alocação).
            // Duplicata de hash: a PRIMEIRA entrada vence, igual ao
            // FindStatIndex do handler (GetCurrentValue/poll
            // degradado e a lógica do jogo leem ela) — aplicar todas
            // deixaria a última mandar aqui e a linha discordaria do
            // HP/fôlego reais com o evento "certo".
            for (int i = 0; i < m_StatList.Count; i++)
            {
                RuntimeStat stat = m_StatList[i];
                if (stat.StatHash == StatKeys.Health && m_HpPresent)
                    continue;
                if (stat.StatHash == StatKeys.Stamina &&
                    m_StaminaPresent)
                    continue;
                ApplyStat(stat);
            }
        }

        // Poll público sem alocação estacionária (só sem lista
        // assinável, todo frame pelo BindStatsIfChanged):
        // GetMaxValue é TryGetValue em dicionário e GetCurrentValue
        // é varredura linear por índice — nenhum aloca, e o custo só
        // existe no caminho degradado (com lista assinada quem
        // manda é o evento). Presença NÃO é inferida só do máximo:
        // máximo > 0 prova definição no StatsConfig, não entrada na
        // lista — stat removido/nunca inserido faria o
        // GetCurrentValue logar warning (string formatada) 2×/frame
        // e devolver 0 fantasma (morto) em vez de "--". A entrada na
        // lista é conferida pelo GetAllStats na cadência do retry
        // de assinatura (~0,5 s; enumerar aloca o iterador, nunca
        // por frame) e cacheada por identidade do handler; entre
        // conferências os valores continuam lidos todo frame, então
        // dano/dreno/regen do degradado pintam no mesmo frame — só
        // inserção/remoção de stat espera a próxima conferência.
        // Exceção contida: presença cai p/ "--" e o takeover da
        // sincronização roda mesmo assim.
        private void FallbackPoll()
        {
            m_HpPresent = false;
            m_StaminaPresent = false;
            if (m_Stats == null || !m_Stats.IsSpawned) return;
            try
            {
                if (!ReferenceEquals(m_FallbackPresenceStats, m_Stats) ||
                    Time.unscaledTime >= m_NextFallbackPresenceCheck)
                {
                    m_FallbackPresenceStats = m_Stats;
                    m_NextFallbackPresenceCheck =
                        Time.unscaledTime + FallbackInterval;
                    m_FallbackHpListed = false;
                    m_FallbackStaminaListed = false;
                    foreach (var stat in m_Stats.GetAllStats())
                    {
                        if (stat.name == "Health")
                            m_FallbackHpListed = true;
                        else if (stat.name == "Stamina")
                            m_FallbackStaminaListed = true;
                    }
                }
                m_HpMax = SafeGetMax(StatKeys.Health);
                if (m_HpMax > 0f && m_FallbackHpListed)
                {
                    m_Hp = m_Stats.GetCurrentValue(StatKeys.Health);
                    m_HpPresent = true;
                }
                m_StaminaMax = SafeGetMax(StatKeys.Stamina);
                if (m_StaminaMax > 0f && m_FallbackStaminaListed)
                {
                    m_Stamina =
                        m_Stats.GetCurrentValue(StatKeys.Stamina);
                    m_StaminaPresent = true;
                }
                m_FallbackErrorLogged = false;
            }
            catch (Exception e)
            {
                m_HpPresent = false;
                m_StaminaPresent = false;
                if (!m_FallbackErrorLogged)
                {
                    m_FallbackErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
        }

        private void OnStatListChanged(NetworkListEvent<RuntimeStat> change)
        {
            // Exceção contida: propagar quebraria quem escreveu na
            // lista (dano/dreno/regen do gameplay) e os demais
            // assinantes dela por causa do painel. Snapshot que
            // lançou no meio deixa o cache parcial: marca sujo p/ a
            // próxima sincronização ressincronizar da lista e
            // esquece o exibido p/ o takeover repintar já neste
            // frame em vez de segurar o valor anterior.
            try
            {
                OnStatListChangedCore(change);
                m_StatEventErrorLogged = false;
            }
            catch (Exception e)
            {
                m_StatsSnapshotDirty = true;
                ResetShownStatus();
                if (!m_StatEventErrorLogged)
                {
                    m_StatEventErrorLogged = true;
                    Debug.LogException(e, this);
                }
            }
        }

        private void OnStatListChangedCore(
            NetworkListEvent<RuntimeStat> change)
        {
            switch (change.Type)
            {
                case NetworkListEvent<RuntimeStat>.EventType.Value:
                    // Troca de hash no mesmo índice (entrada de HP
                    // substituída por outra): aplicar só o novo deixaria
                    // a presença/valor do stat antigo como fantasma.
                    if (change.PreviousValue.StatHash !=
                        change.Value.StatHash)
                    {
                        SnapshotStats();
                        break;
                    }
                    // Dreno/regen disparam por frame enquanto correm; se o
                    // valor cru não mudou (escrita clampada no mesmo
                    // número), nem o RenderStatus roda. E ele só escreve
                    // UI quando o exibido muda (ver abaixo).
                    if (!ApplyStat(change.Value)) return;
                    break;
                case NetworkListEvent<RuntimeStat>.EventType.Add:
                    // Add é raro (spawn/reconexão) e pode ser duplicata
                    // de hash já presente: snapshot decide pela lista
                    // inteira em vez de o evento avulso sobrescrever o
                    // cache com uma entrada que não é a vigente.
                    SnapshotStats();
                    break;
                default:
                    // Remove/Clear/Full e qualquer tipo futuro:
                    // ressincroniza do snapshot em vez de adivinhar a
                    // semântica do evento (no template só há Add/Value).
                    SnapshotStats();
                    break;
            }
            RenderStatus();
        }

        // Aplica um stat ao cache; devolve se algo exibível pode ter
        // mudado (stat nosso e valor/presença diferentes).
        private bool ApplyStat(RuntimeStat stat)
        {
            if (stat.StatHash == StatKeys.Health)
            {
                // Máximo ainda inválido (0 na leitura do vínculo) não
                // engole o evento: o RenderStatus re-lê o máximo e sai
                // do "--" em vez de esperar o próximo respawn. NaN
                // repetido conta como mesmo valor (NaN != NaN faria
                // escritor de NaN por frame repintar por frame).
                if (m_HpPresent && SameStatValue(m_Hp, stat.CurrentValue) &&
                    m_HpMax > 0f) return false;
                m_Hp = stat.CurrentValue;
                m_HpPresent = true;
                return true;
            }
            if (stat.StatHash == StatKeys.Stamina)
            {
                if (m_StaminaPresent &&
                    SameStatValue(m_Stamina, stat.CurrentValue) &&
                    m_StaminaMax > 0f) return false;
                m_Stamina = stat.CurrentValue;
                m_StaminaPresent = true;
                return true;
            }
            return false;
        }

        private static NetworkList<RuntimeStat> ReadRuntimeStats(
            CoreStatsHandler stats)
        {
            if (stats == null) return null;
            if (!s_RuntimeStatsFieldSearched)
            {
                s_RuntimeStatsFieldSearched = true;
                try
                {
                    s_RuntimeStatsField = typeof(CoreStatsHandler).GetField(
                        "m_RuntimeStats",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                }
                catch
                {
                    s_RuntimeStatsField = null;
                }
            }
            if (s_RuntimeStatsField == null) return null;
            try
            {
                return s_RuntimeStatsField.GetValue(stats)
                    as NetworkList<RuntimeStat>;
            }
            catch
            {
                return null;
            }
        }

        private static bool CurrentExhaustedFlag()
        {
            return HudInputBridge.SprintHeld && HudInputBridge.SprintExhausted;
        }

        // Regras de exibição idênticas às da barra inferior de HP (para os
        // dois nunca discordarem): atual limitado a [0, máx], teto no
        // atual (0,4 de vida = vivo, mostra 1; 0 = 0), máximo
        // arredondado. Stamina usa piso (0,9 mostra 0, pois o sprint é
        // recusado abaixo de 1). EXAUSTO = correr pedido e recusado
        // (flag lido VIVO aqui, a cada pintura: evento de stat que
        // chegue depois do LateUpdate, ou pintura do OnEnable antes
        // dele, já nasce com o flag atual — nunca com o cacheado do
        // frame anterior; a borda sem outro motivo de pintura é
        // detectada no LateUpdate comparando com o cache sincronizado
        // aqui) ou stamina < 1 (entra pelo evento/poll, no mesmo frame
        // em que ela cruza 1) — mas nunca morto: com HP 0 quem fala é
        // o HP, e o fôlego volta a ser número (o respawn não restaura
        // stamina; se ela seguir < 1, o EXAUSTO reaparece ao renascer,
        // que é o estado real). Stat ausente/não replicado/NaN = "--"
        // e fio vazio, sem inventar valor nem manter número velho.
        // Sem Text o fio pinta do mesmo jeito (e vice-versa): peça
        // faltando não congela a outra, e o exibido guardado é o que
        // o EnsureStatusContent confere quando ela (re)aparecer.
        private void RenderStatus()
        {
            int epoch = m_EnableEpoch;
            m_LastExhaustedFlag = CurrentExhaustedFlag();

            // Máximo lido 0 no vínculo (definição ainda não visível) não
            // condena a linha ao "--" até o próximo respawn: re-lê só
            // enquanto inválido (dicionário, sem alocação).
            if (m_Stats != null)
            {
                // SafeGetMax normaliza NaN p/ 0 (guardado cru, a
                // conferência de máximo do SyncStatusLine repintaria
                // todo frame) e contém exceção da leitura.
                if (m_HpPresent && !(m_HpMax > 0f))
                    m_HpMax = SafeGetMax(StatKeys.Health);
                if (m_StaminaPresent && !(m_StaminaMax > 0f))
                    m_StaminaMax = SafeGetMax(StatKeys.Stamina);
            }

            // Teto do exibido: stat finito gigante (config futuro ou
            // valor corrompido, ex. 1e20 — IsUsable só barra
            // NaN/∞) estouraria Ceil/Floor/RoundToInt p/ int
            // negativo na tela. Fração/faixa/EXAUSTO usam o valor
            // cru; só o número impresso satura.
            const float MaxShownStat = 2000000000f;
            bool hpKnown = m_HpPresent && IsUsable(m_Hp) &&
                           IsUsable(m_HpMax) && m_HpMax > 0f;
            int shownHp = hpKnown
                ? Mathf.CeilToInt(Mathf.Clamp(m_Hp, 0f,
                    Mathf.Min(m_HpMax, MaxShownStat))) : -1;
            // Máx. fracionário < 0,5 arredondaria para 0 ("HP 1/0"):
            // conhecido, o máximo exibido é pelo menos 1.
            int shownHpMax = hpKnown
                ? Mathf.Max(1, Mathf.RoundToInt(
                    Mathf.Min(m_HpMax, MaxShownStat))) : -1;
            float hpFraction = hpKnown ? Mathf.Clamp01(m_Hp / m_HpMax) : 0f;
            int hpBand = !hpKnown ? -1
                : hpFraction > 0.5f ? 0 : hpFraction > 0.25f ? 1 : 2;

            bool staminaKnown = m_StaminaPresent && IsUsable(m_Stamina) &&
                                IsUsable(m_StaminaMax) && m_StaminaMax > 0f;
            float clampedStamina = staminaKnown
                ? Mathf.Clamp(m_Stamina, 0f, m_StaminaMax) : 0f;
            int shownStamina = staminaKnown
                ? Mathf.FloorToInt(
                    Mathf.Min(clampedStamina, MaxShownStat)) : -1;
            float fraction = staminaKnown
                ? clampedStamina / m_StaminaMax : 0f;

            bool dead = hpKnown && m_Hp <= 0f;
            bool exhausted = staminaKnown && !dead &&
                (m_LastExhaustedFlag || clampedStamina < 1f);
            int state = !staminaKnown ? 3 : exhausted ? 2
                : fraction <= 0.25f ? 1 : 0;

            if (shownHp != m_LastHp || shownHpMax != m_LastHpMax ||
                shownStamina != m_LastStamina || state != m_LastStatusState ||
                hpBand != m_LastHpBand)
            {
                m_LastHp = shownHp;
                m_LastHpMax = shownHpMax;
                m_LastStamina = shownStamina;
                m_LastStatusState = state;
                m_LastHpBand = hpBand;
                m_LastStatusText = BuildStatusText(shownHp, shownHpMax,
                    hpBand, shownStamina, state);
                if (m_StatusText != null)
                    m_StatusText.text = m_LastStatusText;
            }
            else if (m_StatusText != null && m_LastStatusText != null &&
                     m_StatusText.text != m_LastStatusText)
            {
                // Autocura na própria pintura: escrita por fora entre
                // a última conferência e este evento (ex.: depois do
                // LateUpdate, antes da pintura) não sobrevive só
                // porque o valor exibido não mudou.
                m_StatusText.text = m_LastStatusText;
            }
            // Escrita do texto que alternou o View: a época nova já
            // resetou o exibido e repintou texto/fio/cor — a cauda
            // daqui (fio/cor dos valores velhos) não pinta por cima.
            if (!EpochAlive(epoch)) return;

            // Fio quantizado (~0,2% ≈ sub-pixel nos 174 px da coluna):
            // dreno/regen contínuos não sujam o canvas a cada evento.
            // Os extremos sempre escrevem: sem isto o fio podia parar a
            // 0,1% do vazio com EXAUSTO na tela, ou a 99,9% com o fôlego
            // já cheio — número e fio discordando no ponto que importa.
            // Idem a autocura: anchorMax mexido por fora é reposto
            // mesmo quando a quantização seguraria a escrita.
            // Comparação invertida p/ âncora NaN contar (Abs(NaN)
            // > tol é falso e o fio sumido nunca seria reposto).
            if (m_StaminaFill != null &&
                ((fraction != m_LastFraction &&
                  (Mathf.Abs(fraction - m_LastFraction) > 0.002f ||
                   fraction <= 0f || fraction >= 1f)) ||
                 (m_LastFraction >= 0f &&
                  (!(Mathf.Abs(m_StaminaFill.anchorMax.x -
                       m_LastFraction) <= 0.0001f) ||
                   !(Mathf.Abs(m_StaminaFill.anchorMax.y - 1f) <=
                       0.0001f)))))
            {
                // Na autocura pura a fração vigente pode diferir da
                // escrita por menos que o limiar: repõe a ESCRITA
                // (m_LastFraction), não a vigente, para a quantização
                // continuar valendo e o EnsureStatusContent não
                // divergir do que está na tela.
                float written = fraction != m_LastFraction &&
                    (Mathf.Abs(fraction - m_LastFraction) > 0.002f ||
                     fraction <= 0f || fraction >= 1f)
                    ? fraction : m_LastFraction;
                m_LastFraction = written;
                m_StaminaFill.anchorMax = new Vector2(written, 1f);
            }
            if (!EpochAlive(epoch)) return;

            if (m_StaminaFillImage != null)
            {
                // Amarelo normal, vermelho baixo/exausto/sem stat (fio
                // vazio). Sem pulso: nada aqui roda por frame.
                Color target = state == 0 ? HudTheme.Yellow : HudTheme.Red;
                if (m_StaminaFillImage.color != target)
                    m_StaminaFillImage.color = target;
            }
        }

        private static bool IsUsable(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool SameStatValue(float a, float b)
        {
            return a == b || (float.IsNaN(a) && float.IsNaN(b));
        }

        // Texto da combinação exibida, do cache quando já montado: no
        // regime estacionário (mesmos valores revisitados pelo
        // dreno/regen) trocar o número não aloca. A chave empacota os
        // valores em 12 bits cada; fora dessa faixa (stat gigante de um
        // config futuro) monta sem guardar, para a chave nunca colidir
        // e mostrar número de outra combinação.
        private string BuildStatusText(int hp, int hpMax, int hpBand,
            int stamina, int state)
        {
            bool cacheable = hp >= -1 && hp < 4095 &&
                             hpMax >= -1 && hpMax < 4095 &&
                             stamina >= -1 && stamina < 4095;
            long key = 0;
            if (cacheable)
            {
                key = ((long)(hp + 1) << 28) | ((long)(hpMax + 1) << 16) |
                      ((long)(stamina + 1) << 4) |
                      ((long)(hpBand + 1) << 2) | (uint)state;
                string cached;
                if (m_StatusTextCache.TryGetValue(key, out cached))
                    return cached;
            }
            string built = BuildStatusTextUncached(hp, hpMax, hpBand,
                stamina, state);
            if (cacheable)
            {
                // Despejo FIFO antes de guardar: o cache nunca "fecha"
                // nas primeiras combinações da sessão deixando todas as
                // seguintes alocando a cada revisita. Remove/Add na
                // Dictionary e Enqueue/Dequeue na Queue reusam a
                // estrutura já crescida — sem alocação no regime
                // estacionário; só a string de uma combinação despejada
                // e revisitada volta a ser montada (1×, e reentra).
                while (m_StatusTextCache.Count >= StatusTextCacheCap &&
                       m_StatusTextCacheOrder.Count > 0)
                    m_StatusTextCache.Remove(
                        m_StatusTextCacheOrder.Dequeue());
                m_StatusTextCache.Add(key, built);
                m_StatusTextCacheOrder.Enqueue(key);
            }
            return built;
        }

        private static string BuildStatusTextUncached(int hp, int hpMax,
            int hpBand, int stamina, int state)
        {
            // Cores por faixa, nas mesmas famílias da barra inferior (HP)
            // e do fio (fôlego), um tom mais claras que as de lá: a 14 px
            // sobre o painel translúcido o vermelho/amarelo originais
            // perdem contraste contra fundo claro. Rich text do Text
            // legado, sem nome de jogador aqui.
            string hpPart = hp < 0
                ? "<color=#D9D9D9>HP --/--</color>"
                : "<color=" + (hpBand == 0 ? "#4CE065" :
                               hpBand == 1 ? "#FFD740" : "#FF5252") +
                  ">HP " + hp + "/" + hpMax + "</color>";
            string staminaPart;
            if (state == 3) staminaPart = "<color=#D9D9D9>Fôlego --</color>";
            else if (state == 2) staminaPart = "<color=#FF5252><b>EXAUSTO</b></color>";
            else if (state == 1) staminaPart = "<color=#FF5252>Fôlego " + stamina + "</color>";
            else staminaPart = "<color=#FFD740>Fôlego " + stamina + "</color>";
            return hpPart + " · " + staminaPart;
        }

        // ---------- Latência / sinal ----------

        private void ApplyLatency()
        {
            int epoch = m_EnableEpoch;
            bool known = TryGetLatencyMs(out int ms);
            // Teto de exibição: "999 ms" (~45 px a 14 pt) cabe na zona de
            // 60 px; "1000 ms" (~53 px) apertaria contra o nome. Comparar o
            // valor já limitado evita repintar 1000→1200 ms (ambos "999 ms").
            int shownMs = known ? Mathf.Min(ms, 999) : -1;
            if (shownMs != m_LastShownMs && LatencyText != null)
            {
                m_LastShownMs = shownMs;
                if (LatencyText.supportRichText) LatencyText.supportRichText = false;
                LatencyText.text = known ? LatencyTextFor(shownMs) : "-- ms";
            }
            if (!EpochAlive(epoch)) return;

            // Faixa = barras ativas: 0 sem conexão, 4 verde < 80 ms,
            // 3/2 amarelo 80–180 ms, 1 vermelho > 180 ms. As barras só são
            // repintadas quando a faixa muda, não a cada variação de ms.
            int tier = !known ? 0
                : ms < 80 ? 4
                : ms <= 130 ? 3
                : ms <= 180 ? 2
                : 1;
            if (tier == m_LastTier || SignalBars == null) return;

            Color color = tier == 0 ? HudTheme.TextDim
                : tier == 4 ? HudTheme.Green
                : tier == 1 ? HudTheme.Red
                : HudTheme.Yellow;
            var inactive = new Color(1f, 1f, 1f, 0.22f);
            bool complete = true;
            for (int i = 0; i < SignalBars.Length; i++)
            {
                if (SignalBars[i] != null)
                    SignalBars[i].color = i < tier ? color : inactive;
                else
                    complete = false;
            }
            // Barra ausente/destruída não marca a faixa como pintada:
            // o próximo refresh tenta de novo em vez de a barra que
            // (re)aparecer ficar na cor de nascença até a faixa mudar.
            m_LastTier = complete ? tier : -1;
        }

        // "123 ms" do cache: montado 1× por valor exibido (0–999);
        // revisitar valores no vai-e-vem do RTT não aloca.
        private string LatencyTextFor(int shownMs)
        {
            if (m_LatencyTextCache == null)
                m_LatencyTextCache = new string[1000];
            string text = m_LatencyTextCache[shownMs];
            if (text == null)
            {
                text = shownMs + " ms";
                m_LatencyTextCache[shownMs] = text;
            }
            return text;
        }

        /// <summary>
        /// Latência real até o servidor pelo transporte do Netcode.
        /// Host (servidor + cliente local) = 0 ms. Retorna false sem conexão ativa.
        /// </summary>
        private static bool TryGetLatencyMs(out int ms)
        {
            ms = 0;
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return false;
            // Host (servidor + cliente local): RTT 0. Servidor dedicado
            // (sem cliente local) não tem conexão de jogador: "-- ms".
            if (nm.IsServer) return nm.IsClient && nm.LocalClient != null;
            // Cliente ainda conectando (ou conexão perdida com o transporte
            // ainda "listening"): GetCurrentRtt retorna 0 para conexão
            // inválida, o que mostraria "0 ms" verde falso. Sem conexão
            // estabelecida, o correto é "-- ms".
            if (!nm.IsConnectedClient) return false;

            NetworkTransport transport =
                nm.NetworkConfig != null ? nm.NetworkConfig.NetworkTransport : null;
            if (transport == null) return false;

            // No cliente, o RTT é medido contra o servidor (ServerClientId).
            // Limitar antes do cast: um ulong gigante viraria int negativo
            // e apareceria como latência verde falsa. Transporte em
            // shutdown pode lançar: vira "-- ms" em vez de matar o refresh
            // (exceção em corrotina encerra a corrotina para sempre).
            try
            {
                ulong rtt = transport.GetCurrentRtt(NetworkManager.ServerClientId);
                ms = rtt > 9999UL ? 9999 : (int)rtt;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
