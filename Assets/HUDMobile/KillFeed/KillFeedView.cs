using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.KillFeed
{
    /// <summary>
    /// Kill feed ligado às eliminações REAIS do template (sem configurar servidor,
    /// só lendo o estado que o template já sincroniza):
    ///
    /// - Descobre todos os <see cref="CorePlayerState"/> da cena (poll leve) e assina
    ///   <see cref="CorePlayerState.OnLifeStateChanged"/> de cada um. Só reage à
    ///   TRANSIÇÃO para <see cref="PlayerLifeState.Eliminated"/> (ignora o broadcast
    ///   inicial do OnNetworkSpawn e jogadores que já entram eliminados).
    /// - Quem eliminou: o template já sincroniza a fonte do último dano no stat de
    ///   vida. O ShooterHitProcessor chama
    ///   CoreStatsHandler.ModifyStat(Health, -dano, attackerId, ModificationSource.Damage)
    ///   com attackerId = OwnerClientId do atirador, e isso é gravado em
    ///   RuntimeStat.SourcePlayerId/SourceType dentro da NetworkList de stats
    ///   (leitura para todos). Como o stat zerado é o que dispara a eliminação
    ///   (StatDepletedEvent -> SetLifeState(Eliminated)), no momento em que o estado
    ///   Eliminated chega aqui o stat letal já está sincronizado neste cliente.
    ///   Não há acessor público para SourcePlayerId, então lemos a NetworkList
    ///   privada (m_RuntimeStats) por reflexão, com fallback seguro.
    /// - Honestidade: só mostramos "X eliminou Y" quando a fonte é dano de OUTRO
    ///   jogador e a vida está de fato zerada. Autoeliminação vira "X se eliminou";
    ///   fonte desconhecida/ambiente (queda, script, reflexão indisponível) vira
    ///   "Y foi eliminado" — nunca inventamos um eliminador. Se a fonte é dano de
    ///   outro jogador mas ele já saiu da partida (nome indisponível), mostramos
    ///   "Jogador {clientId} eliminou Y": o id é real, só o nome é que falta.
    /// - Nomes vêm de CorePlayerState.PlayerName (sincronizado); vazio cai para
    ///   "JogadorBR" (local) ou "Jogador {clientId}", como o CoreHUD do template.
    /// - Fase 2 (auditoria do abate):
    ///   * Descoberta quando a lista de objetos spawnados muda (não só no poll
    ///     de 0,5 s), com throttle de 0,25 s: projéteis spawnam/despawnam até
    ///     1×/frame e cada mudança disparava uma varredura completa da cena.
    ///     Hoje a descoberta percorre só a SpawnedObjectsList (sem alocação;
    ///     ver DiscoverPlayers) e, com o gate, roda no máximo 4×/s;
    ///     pedido dentro da janela não é descartado — fica pendente e roda
    ///     quando o gate abre (trailing edge), então quem entrou durante o
    ///     spam de projéteis é assinado no máximo 0,25 s depois. Entrar na
    ///     partida (jogador local aparece) ignora o throttle: a linha de base
    ///     é refeita na hora.
    ///   * Atribuição com espera curta (até 0,6 s): se o estado Eliminated chega
    ///     antes do stat letal/nome replicarem neste cliente, a entrada aguarda a
    ///     fonte resolver em vez de sair como "foi eliminado" por lag. Resolvida
    ///     a fonte (caso normal), a entrada sai na hora, sem atraso. A primeira
    ///     fonte com vida zerada é congelada na pendência: o stat guarda a
    ///     última modificação, e dano póstumo no cadáver durante a espera pelo
    ///     nome não pode trocar/apagar o eliminador. A fonte congelada também
    ///     sobrevive ao fim da época da vítima (despawn/respawn/nova morte) e
    ///     ao despejo da cabeça da fila em rajada: nesses flushes a entrada
    ///     sai com a atribuição congelada, não como "foi eliminado". A
    ///     captura roda p/ TODAS as pendências a cada frame (e antes do
    ///     despejo em rajada), não só p/ a cabeça: quem aguardava atrás da
    ///     fila sem congelar lia, ao virar cabeça, o stat já sobrescrito
    ///     por dano póstumo/heal de respawn — eliminador errado ou
    ///     "foi eliminado" apesar de a fonte ter replicado na espera.
    ///   * Ao sair da partida (jogador local some) o feed real é limpo e as
    ///     assinaturas são soltas; ao entrar de novo, a linha de base é refeita
    ///     (quem já estava eliminado não gera notificação fantasma). No menu
    ///     (sem jogador local) NADA re-assina nem processa eliminação: o
    ///     Update retorna após animar as entradas (só as fixas do demo), o
    ///     Init em menu não descobre ninguém e o handler ignora transições
    ///     sem jogador local (evento entre o despawn local e o próximo
    ///     Update não posta nem loga eliminação de menu).
    ///   * Poll de segurança de 0,5 s p/ o cancelamento spawn+despawn: um
    ///     jogador que entra no mesmo frame em que um projétil despawna não
    ///     muda SpawnedObjectsList.Count e ficaria sem assinatura até a
    ///     próxima mudança de contagem. O poll percorre a SpawnedObjectsList
    ///     já em memória (TryGetComponent por objeto spawnado, sem alocação;
    ///     jogadores são poucos e projéteis/pickups não têm CorePlayerState)
    ///     e assina quem falta, com a mesma linha de base do late join — é o
    ///     mesmo corpo da descoberta por mudança de contagem/entrada/Init,
    ///     sem FindObjectsByType em nenhum caminho (zero alocação
    ///     estacionária de descoberta). Limite aceito: CorePlayerState fora
    ///     da raiz de um objeto spawnado (filho ou não spawnado) não é
    ///     descoberto, exceto o jogador local (explícito) — no template o
    ///     estado fica na raiz do prefab do jogador.
    ///   * Cada eliminação real é logada via HkLog (evt=feed_post, só
    ///     clientIds — nome bruto nunca entra no log) para a prova da
    ///     Frente 8 não depender só da captura dentro da janela de ~4 s.
    ///   * Pool pré-aquecido no Init com teto duro de 4 linhas vivas e 4
    ///     pendências: eliminação nenhuma cria/destrói GameObject nem
    ///     pendência, nem a primeira nem em rajada (5ª pendência simultânea
    ///     posta na forma final honesta em vez de alocar). Release de
    ///     linha/pendência é terminal e idempotente em todos os caminhos
    ///     (morta, parcial, pool cheio): conta de vivas nunca fica
    ///     negativa nem slot vaza fora das listas em falha/reentrância,
    ///     e exceção de eliminação não vaza p/ o dispatch nem p/ log
    ///     (nome cru nunca é logado, nem via mensagem de exceção).
    ///     Assinaturas idempotentes (Init e
    ///     SubscribePlayer repetidos são no-op; o delegate guardado é o
    ///     mesmo removido no UnsubscribeAll/OnDestroy). Retry de
    ///     atribuição com throttle de 50 ms, nome da vítima/eliminador
    ///     lido uma única vez (o getter PlayerName aloca por leitura) e
    ///     NetworkList de stats cacheada na pendência: no caminho
    ///     resolvido sobra só a string da mensagem visual. Fila
    ///     cronológica estrita: só a pendência da cabeça posta — a
    ///     seguinte resolvida antes espera atrás dela (pré-montada) e
    ///     eliminação nova resolvida na hora também enfileira se houver
    ///     pendência, em vez de ultrapassá-la e inverter o feed em
    ///     rajada; com o pool cheio, quem sai p/ liberar slot é a
    ///     cabeça (na melhor forma honesta), nunca a recém-chegada
    ///     furando a fila. Replay de spawn de objeto reusado
    ///     (despawn vivo + respawn já eliminado dentro da janela do
    ///     throttle/poll, antes do prune) não posta eliminação
    ///     fantasma: guarda de época por NetworkObjectId no handler
    ///     refaz a base sem postar, e a morte real do mesmo spawn
    ///     posta normal. Objeto da vítima reusado p/
    ///     outro cliente na espera e eliminador despawnado/reusado não
    ///     emprestam fonte/nome de outra época; exceção de getter não
    ///     descarta a eliminação (posta a forma honesta por id, sem
    ///     logar a exceção); controles bidi/invisíveis em nome remoto
    ///     (inclusive tag chars suplementares, fillers em branco tipo
    ///     U+3164 e variation selectors) não reordenam nem duplicam
    ///     visualmente eliminador/vítima, e nome sem nenhum caractere
    ///     visível (só invisíveis/formato/combinantes sem base) cai no
    ///     fallback honesto por id (não posta em branco).
    ///     A sanitização fecha pela categoria (Cf fora da lista,
    ///     PUA/não-atribuído misturados não duplicam outro nome) e
    ///     colapsa/apara os espaços resultantes: prefixo de
    ///     invisíveis não empurra o nome visível p/ fora da linha
    ///     truncada ("... eliminou Y", eliminador invisível).
    ///
    /// MODO DEMO (SÓ para captura/verificação visual): com o argumento de linha
    /// de comando <c>-hudDemo</c> — e somente com ele, sem tecla/botão visível —
    /// o feed mostra fixas as 3 notificações da imagem de referência, sem
    /// fade-out, para a captura de integração (Host sozinho, sem eliminações
    /// reais) poder ser comparada com a referência. Sem o argumento, nada muda:
    /// o comportamento é exatamente o real descrito acima. Nunca usar em jogo
    /// normal — as notificações demo não correspondem a eliminações reais.
    /// </summary>
    public sealed class KillFeedView : MonoBehaviour
    {
        private const int MaxEntries = 3;
        // Tipografia medida na referência × captura de integração 2 (ambas
        // 1672×941, linhas do feed): altura de caixa-alta 13px × 15px, altura
        // total da 1ª linha (com o descendente do "y") 15px × 19px e altura de
        // "eliminou" ~11px × ~15px — razão média ~0,84. Com a fonte em 19 o
        // texto saía maior/pesado que a referência; 19 × 0,84 ≈ 16, que prevê
        // caixa-alta de ~12,6px e traço proporcionalmente mais fino. O peso já
        // é o mínimo da fonte legada (FontStyle.Normal, sem negrito).
        private const int FontSize = 16;
        // Linhas de 30 px com vão de 8 (3 linhas + 2 vãos = 106 px, como
        // na referência). Internos porque o KillFeedModule dimensiona o
        // container a partir daqui, sem duplicar os números.
        internal const float RowHeight = 30f;
        internal const float RowGap = 8f;
        private const float HoldSeconds = 4f;    // tempo visível antes do fade-out
        private const float FadeInSeconds = 0.18f;
        private const float FadeOutSeconds = 0.6f;
        private const float PollSeconds = 0.5f;
        // Gate da descoberta por spawn/despawn: projéteis mudam a contagem de
        // objetos spawnados até 1×/frame. A descoberta já não varre a cena
        // nem aloca (lista spawnada), mas o gate fica: 0,25 s limita a
        // varredura da lista a 4×/s sem atrasar de forma perceptível a
        // assinatura de quem acabou de entrar.
        private const float DiscoverThrottleSeconds = 0.25f;
        // Espera máxima pela replicação do stat letal/nome antes de postar a
        // forma honesta sem eliminador (ver resumo da classe). No caso normal
        // a fonte já está aqui e nada espera.
        private const float AttributionWaitSeconds = 0.6f;
        // Throttle do retry de atribuição: re-tentar a cada frame (60–120×/s)
        // relia PlayerName (o getter do template aloca uma string por leitura,
        // FixedString.ToString) e a fonte do dano sem a replicação ter tido
        // tempo de chegar. 50 ms = no máximo 20 tentativas/s por pendência e
        // no máximo 50 ms de atraso extra quando a fonte resolve no meio da
        // janela; o prazo final (AttributionWaitSeconds) ignora o throttle.
        private const float AttributionRetrySeconds = 0.05f;

        // Linhas reaproveitadas: cada entrada nova criava 3 GameObjects e
        // ~7 componentes (linha/fundo/ícone/texto) e destruía tudo ao
        // expirar. O pool é pré-aquecido no Init (PrewarmPools) e AddEntry
        // limita as ativas a este teto soltando a mais antiga em rajada,
        // então nenhuma eliminação — nem a primeira, nem em rajada — cria
        // ou destrói objeto; o pool também não cresce sem teto.
        private const int MaxPooledEntries = MaxEntries + 1;
        private const int MaxPooledPending = 4;

        private RectTransform m_Container;
        // Total de linhas existentes (ativas + pool): teto duro do pool.
        // CreateEntry só roda no pré-aquecimento ou p/ repor linha morta
        // descartada — nunca além de MaxPooledEntries (4) vivas.
        private int m_LiveEntries;
        private readonly List<Entry> m_Entries = new List<Entry>(MaxPooledEntries);
        private readonly List<Entry> m_EntryPool = new List<Entry>(MaxPooledEntries);
        // Capacidade inicial p/ os dicionários não realocarem (resize) no
        // meio da partida conforme jogadores entram; 64 cobre sala grande
        // (com 16, o 17º jogador já forçava resize dos dois dicionários e
        // do scratch de mortos em gameplay).
        private readonly Dictionary<CorePlayerState, PlayerLifeState> m_LastState =
            new Dictionary<CorePlayerState, PlayerLifeState>(64);
        private readonly Dictionary<CorePlayerState, Action<PlayerLifeState>> m_Handlers =
            new Dictionary<CorePlayerState, Action<PlayerLifeState>>(64);
        // Época de spawn de cada assinatura (NetworkObjectId na hora de
        // assinar; id é monotônico na sessão, nunca reusado). O prune de
        // despawnados roda sob throttle/poll, mas o replay do
        // OnNetworkSpawn é síncrono: objeto poolado que despawna vivo e
        // respawna p/ outro jogador já Eliminated dentro da janela do
        // throttle republicava Eliminated contra a base "vivo" do dono
        // anterior e postava eliminação fantasma (com fonte do stat da
        // época velha). Id diferente no handler = época nova: só refaz
        // base/época, nunca posta. Morte real é delta do MESMO spawn,
        // id igual, e passa. Transferência de dono sem respawn mantém
        // o id e também passa.
        private readonly Dictionary<CorePlayerState, ulong> m_LastSpawnId =
            new Dictionary<CorePlayerState, ulong>(64);
        private readonly List<PendingElimination> m_Pending =
            new List<PendingElimination>(MaxPooledPending);
        private readonly List<PendingElimination> m_PendingPool =
            new List<PendingElimination>(MaxPooledPending);
        private readonly List<CorePlayerState> m_DeadScratch =
            new List<CorePlayerState>(64);
        private float m_NextPoll;
        private float m_LastDiscoverTime = float.NegativeInfinity;
        // Pedido de descoberta dentro da janela do throttle: roda assim que o
        // gate abre, mesmo se a contagem parar de mudar (trailing edge).
        private bool m_DiscoverPending;
        private int m_LastSpawnedCount = -1;
        private bool m_HadLocalPlayer;
        // Identidade da partida atual: trocar de objeto local/manager sem
        // um frame sem jogador (reconexão rápida, troca de sessão) também
        // é sair+entrar — sem isto entradas/pendências/assinaturas da
        // partida anterior vazavam para a nova. Só referências (sem
        // alocação estacionária); morte/respawn no MESMO objeto não
        // troca a referência e não limpa o feed.
        private GameObject m_LocalPlayerObject;
        private NetworkManager m_LocalManager;
        private bool m_Initialized;

        /// <summary>Eliminação aguardando a fonte do dano/nome replicarem.</summary>
        private sealed class PendingElimination
        {
            public CorePlayerState Victim;
            public ulong VictimId;
            // Nome BRUTO capturado na transição, ou null se ainda não tinha
            // replicado (aí cada retry relê uma vez e guarda quando chegar).
            // Guardar o nome conhecido evita reler PlayerName a cada retry:
            // o getter do template aloca uma string por leitura. Se a vítima
            // despawnar durante a espera, a entrada sai com este nome — ou
            // com o fallback montado de VictimWasLocal/VictimId, sem nome
            // inventado. Nunca vai para log, só para a mensagem visual.
            public string VictimName;
            public bool VictimWasLocal;
            // NetworkList de stats da vítima, resolvida uma vez (GetComponent
            // + reflexão) e reusada nos retries: a lista é criada no Awake do
            // CoreStatsHandler e nunca trocada, só o conteúdo replica.
            public NetworkList<RuntimeStat> HealthStats;
            // Próximo retry permitido (throttle AttributionRetrySeconds).
            public float NextRetryAt;
            public float Deadline;
            // Só p/ o wait_ms do HkLog (feed_post/pending): quando a
            // transição chegou e a espera pela atribuição começou.
            public float StartedAt;
            // Release idempotente: liberar 2x não duplica a pendência no
            // pool (a mesma instância serviria a duas vítimas em rajada).
            public bool InPool;
            // Mensagem já resolvida aguardando a vez na fila cronológica
            // (eliminação nova resolvida na hora atrás de pendência mais
            // antiga): posta como está ao chegar à cabeça, sem reler
            // fonte/nome de outra época. HasPrebuilt com mensagem null =
            // pronta na forma honesta sem eliminador (vítima morreu de
            // novo na espera): a mensagem é montada ao postar, a partir
            // do nome/id capturados — marcar nunca lança nem posta fora
            // de ordem.
            public string PrebuiltMessage;
            public FeedLog PrebuiltLog;
            public bool HasPrebuilt;
            // Primeira fonte LETAL observada (vida <= 0), congelada:
            // SourcePlayerId/SourceType do stat são a ÚLTIMA modificação,
            // não o golpe letal — ModifyStat sobrescreve os dois a cada
            // chamada, mesmo com a vida já clampada em 0. Sem congelar,
            // dano no cadáver durante a espera pelo nome (armadilha
            // ambiental não passa pelo gate IsActive do
            // ShooterHitProcessor) trocava o eliminador pelo autor do
            // dano póstumo ou apagava a atribuição (fonte vira
            // Environmental e a entrada saía "foi eliminado"). Congelada
            // a fonte, os retries só esperam nome/eliminador aparecer.
            public LethalSource Lethal;
        }

        /// <summary>Fonte do stat de vida já zerado, congelada na
        /// primeira observação (ver PendingElimination.Lethal).</summary>
        private struct LethalSource
        {
            public bool Has;
            public ulong SourceId;
            public ModificationSource SourceType;
            public float Health;
        }

        /// <summary>Dados estruturados do log de uma eliminação (HkLog
        /// feed_post): só ids/valores, nunca nome de jogador.</summary>
        private struct FeedLog
        {
            public HkFeedKind Kind;
            public ulong KillerId;
            public bool HasKiller;
            public ulong VictimId;
            public float Health;
            public bool HasHealth;
            public ModificationSource SourceType;
            public bool HasSourceType;
        }

        private sealed class Entry
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            // Guardado p/ a linha do pool só trocar o texto ao ser reusada.
            public Text Label;
            public float Age;
            public float TargetY;
            // Só as notificações do modo demo (-hudDemo, captura): nunca expiram
            // nem são empurradas para fora. Entradas reais têm sempre false.
            public bool Pinned;
            // Release idempotente e terminal: liberar 2x não duplica a
            // linha no pool nem decrementa m_LiveEntries 2x (conta
            // negativa furaria o teto de 4 e criaria linha além do
            // pool). True também na linha morta/descartada por excesso,
            // que não volta à lista do pool: é a marca de "já soltada",
            // limpa só quando ObtainEntry entrega a linha de novo.
            public bool InPool;
        }

        // ------------------------------------------------------------------
        // Modo demo — SOMENTE captura/verificação visual (ver resumo da classe)
        // ------------------------------------------------------------------

        private const string DemoArgument = "-hudDemo";
        private static bool? s_DemoMode;

        /// <summary>
        /// True apenas se o processo foi lançado com <c>-hudDemo</c> na linha de
        /// comando. Sem esse argumento (jogo normal) é sempre false e o feed se
        /// comporta exatamente como o real. Não há tecla nem botão para ligá-lo.
        /// </summary>
        private static bool IsDemoMode
        {
            get
            {
                if (!s_DemoMode.HasValue)
                {
                    s_DemoMode = false;
                    foreach (string arg in Environment.GetCommandLineArgs())
                    {
                        if (arg == DemoArgument)
                        {
                            s_DemoMode = true;
                            break;
                        }
                    }
                }
                return s_DemoMode.Value;
            }
        }

        /// <summary>
        /// As 3 notificações da imagem de referência, fixas (sem fade-out),
        /// na mesma ordem visual: PlayerLucas / AnaFPS / ViniX, de cima para baixo.
        /// AddEntry insere no topo, por isso entram em ordem inversa.
        /// </summary>
        private void AddDemoEntries()
        {
            AddEntry(EliminationMessage("ViniX", "RuanGG"), pinned: true);
            AddEntry(EliminationMessage("AnaFPS", "Darkzin"), pinned: true);
            AddEntry(EliminationMessage("PlayerLucas", "MateusR7"), pinned: true);
            HkLog.Demo(m_Entries.Count, m_Entries.Count);

            // Já nasce assentado nas posições finais (sem depender da animação
            // de entrada), para a captura sair igual a qualquer momento.
            foreach (Entry entry in m_Entries)
            {
                entry.Rect.offsetMin = new Vector2(0f, entry.TargetY - RowHeight);
                entry.Rect.offsetMax = new Vector2(0f, entry.TargetY);
            }
        }

        public void Init(RectTransform container)
        {
            // Idempotente: um segundo Init não duplica assinaturas nem as
            // notificações fixas do modo demo.
            // Container nulo não marca inicializado: um Init válido
            // posterior ainda pode preparar a view (antes ela ficava
            // meio-pronta para sempre e o pré-aquecimento criava linhas
            // órfãs sem pai).
            if (m_Initialized || container == null) return;
            m_Initialized = true;
            m_Container = container;
            PrewarmPools();
            m_LocalPlayerObject = HudLocalPlayer.Object;
            m_HadLocalPlayer = m_LocalPlayerObject != null;
            m_LocalManager = m_HadLocalPlayer
                ? NetworkManager.Singleton
                : null;
            // Init no menu (HUD nasce antes da partida): não assina ninguém
            // — eliminação de menu não entra no feed e a linha de base é a
            // da ENTRADA na partida (Update), não a do menu. Já em partida,
            // descoberta imediata (bypass do throttle), como antes.
            if (m_HadLocalPlayer)
            {
                DiscoverPlayers();
                m_LastSpawnedCount = CurrentSpawnedCount();
                m_NextPoll = Time.unscaledTime + PollSeconds;
            }
            if (IsDemoMode) AddDemoEntries();
        }

        /// <summary>
        /// Pré-aquece os pools no Init (construção do HUD, fora de gameplay):
        /// as linhas (GameObjects/componentes/sprites procedurais) e as
        /// pendências nascem aqui, inativas, para NENHUMA eliminação — nem a
        /// primeira — criar objeto. Como AddEntry limita as ativas não-fixas
        /// a MaxPooledEntries soltando a mais antiga em rajada, ativas + pool
        /// nunca passam do pré-aquecido e ObtainEntry sempre acha linha.
        /// Idempotente pelo guard de Init (segundo Init é no-op).
        /// </summary>
        private void PrewarmPools()
        {
            while (m_EntryPool.Count < MaxPooledEntries)
                ReleaseEntry(CreateEntry());
            while (m_PendingPool.Count < MaxPooledPending)
                m_PendingPool.Add(new PendingElimination { InPool = true });
        }

        private void OnDestroy()
        {
            // Inerte já no início: callback de SetActive abaixo não posta
            // eliminação nem log numa view morrendo (o handler checa
            // m_Initialized antes de qualquer entrada).
            m_Initialized = false;
            UnsubscribeAll();
            // Normalmente as linhas morrem com a hierarquia do HUD. Mas
            // se só o COMPONENTE for destruído (duplicada em hierarquia
            // compartilhada, ver KillFeedModule), as linhas filhas do
            // container sobreviveriam congeladas na tela, sem Update p/
            // expirar: desativa ativas e do pool antes de soltar.
            for (int i = 0; i < m_Entries.Count; i++)
            {
                if (m_Entries[i].Rect != null)
                    m_Entries[i].Rect.gameObject.SetActive(false);
            }
            m_Entries.Clear();
            for (int i = 0; i < m_EntryPool.Count; i++)
            {
                if (m_EntryPool[i].Rect != null)
                    m_EntryPool[i].Rect.gameObject.SetActive(false);
            }
            m_EntryPool.Clear();
            ReleaseAllPending();
            m_PendingPool.Clear();
        }

        private void UnsubscribeAll()
        {
            foreach (var pair in m_Handlers)
            {
                // Inclusive fake-null (destruído): o -= é no campo de
                // evento gerenciado e evita disparo tardio se a
                // referência for reusada.
                if (!ReferenceEquals(pair.Key, null))
                    pair.Key.OnLifeStateChanged -= pair.Value;
            }
            m_Handlers.Clear();
            m_LastState.Clear();
            m_LastSpawnId.Clear();
        }

        private void Update()
        {
            // View sem Init (duplicada criada por fora, ainda não
            // reparada/destruída pelo módulo) é inerte: sem isto ela
            // assinava jogadores e logava feed_post sem linha visual
            // (container nulo) competindo com a view canônica.
            if (!m_Initialized) return;
            // Entrou/saiu da partida: sair limpa o feed real e solta as
            // assinaturas; entrar refaz a linha de base na hora (quem já
            // estava eliminado não gera notificação fantasma). Trocar de
            // objeto local/manager sem frame vazio conta como sair+entrar.
            GameObject localObject = HudLocalPlayer.Object;
            bool hasLocalPlayer = localObject != null;
            NetworkManager manager = hasLocalPlayer
                ? NetworkManager.Singleton
                : null;
            bool identityChanged = m_HadLocalPlayer && hasLocalPlayer &&
                (!ReferenceEquals(localObject, m_LocalPlayerObject) ||
                 !ReferenceEquals(manager, m_LocalManager));
            if (m_HadLocalPlayer && (!hasLocalPlayer || identityChanged))
            {
                OnLeftMatch();
                m_HadLocalPlayer = false;
            }
            // Entrar na partida ignora o throttle: a linha de base precisa ser
            // refeita na hora, senão quem já estava eliminado geraria
            // notificação fantasma (ou uma eliminação nova cairia na base).
            // A contagem é sincronizada aqui p/ a descoberta de entrada não
            // disparar um segundo pedido (trailing) no mesmo frame.
            if (!m_HadLocalPlayer && hasLocalPlayer)
            {
                DiscoverPlayers();
                m_LastSpawnedCount = CurrentSpawnedCount();
                m_NextPoll = Time.unscaledTime + PollSeconds;
            }
            m_HadLocalPlayer = hasLocalPlayer;
            m_LocalPlayerObject = localObject;
            m_LocalManager = manager;

            // Menu (sem jogador local), inclusive o frame da saída: nada de
            // descoberta/re-assinatura nem de processar pendências — sem
            // este retorno, o OnLeftMatch acima soltava as assinaturas e o
            // bloco abaixo re-assinava no MESMO frame (contagem resetada
            // p/ -1 ≠ contagem atual, ou poll sem NetworkManager), e
            // eliminações do menu voltavam a postar. Só anima o que restou
            // (entradas reais já foram limpas na saída; as fixas do demo
            // -hudDemo permanecem na lista, com o alfa próprio cheio, mas
            // NÃO aparecem no menu: o CanvasGroup raiz do HudBootstrap fica
            // em alfa 0 sem jogador local — a captura do demo é em partida).
            if (!hasLocalPlayer)
            {
                AnimateEntries();
                return;
            }

            // Descoberta quando algo spawna/despawna: fecha a janela do poll
            // de 0,5 s em que um jogador recém-entrado eliminado cairia na
            // linha de base sem gerar entrada. A contagem é barata; a
            // descoberta passa pelo throttle de 0,25 s, porque projéteis
            // mudam a contagem até 1×/frame.
            int spawnedCount = CurrentSpawnedCount();
            if (spawnedCount != m_LastSpawnedCount)
            {
                m_LastSpawnedCount = spawnedCount;
                RequestDiscoverPlayers();
            }
            else if (m_DiscoverPending)
            {
                // Trailing edge: a contagem parou de mudar dentro da janela,
                // mas o pedido continua valendo — roda quando o gate abre,
                // sem esperar o poll de segurança abaixo.
                RequestDiscoverPlayers();
            }
            else if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollSeconds;
                // Poll de segurança (cancelamento spawn+despawn, ver resumo
                // da classe): percorre só a SpawnedObjectsList em memória,
                // sem alocação — não mexe no gate do throttle de 0,25 s.
                SafetyDiscoverSpawnedPlayers();
            }

            ProcessPending();
            AnimateEntries();
        }

        /// <summary>
        /// Jogador local sumiu (saiu da partida/desconectou): entradas reais e
        /// pendências da partida anterior não vazam para a próxima. As fixas do
        /// modo demo (-hudDemo, só captura) ficam.
        /// </summary>
        private void OnLeftMatch()
        {
            ReleaseAllPending();
            for (int i = m_Entries.Count - 1; i >= 0; i--)
            {
                if (m_Entries[i].Pinned) continue;
                ReleaseEntry(m_Entries[i]);
                m_Entries.RemoveAt(i);
            }
            LayoutTargets();
            UnsubscribeAll();
            m_DiscoverPending = false;
            m_LastSpawnedCount = -1;
            m_LocalPlayerObject = null;
            m_LocalManager = null;
        }

        // ------------------------------------------------------------------
        // Detecção de eliminações reais
        // ------------------------------------------------------------------

        /// <summary>
        /// Descoberta com throttle (caminho spawn/despawn): roda na hora se o
        /// gate de <see cref="DiscoverThrottleSeconds"/> já abriu; senão marca
        /// pendente e o Update roda quando abrir (trailing edge — o pedido
        /// nunca é simplesmente descartado). Init e entrada na partida chamam
        /// <see cref="DiscoverPlayers"/> direto, sem passar por aqui.
        /// </summary>
        private void RequestDiscoverPlayers()
        {
            if (Time.unscaledTime - m_LastDiscoverTime >= DiscoverThrottleSeconds)
                DiscoverPlayers();
            else
                m_DiscoverPending = true;
        }

        private static int CurrentSpawnedCount()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.SpawnManager != null
                ? nm.SpawnManager.SpawnedObjectsList.Count
                : -1;
        }

        /// <summary>Descoberta (entrada/Init e mudança de contagem sob o
        /// throttle de 0,25 s): mesma varredura sem alocação do poll de
        /// segurança. Antes era FindObjectsByType — array novo até 4×/s
        /// enquanto projéteis mudavam a contagem, a alocação estacionária
        /// dominante desta view. Jogador real é spawnado pelo Netcode com
        /// o CorePlayerState na raiz do NetworkObject (prefab do template),
        /// então a lista spawnada o encontra; o local entra explicitamente
        /// abaixo. Limite aceito: CorePlayerState fora da raiz spawnada
        /// (filho ou não spawnado) só é assinado se for o local.</summary>
        private void DiscoverPlayers()
        {
            m_LastDiscoverTime = Time.unscaledTime;
            m_DiscoverPending = false;
            SafetyDiscoverSpawnedPlayers();
        }

        /// <summary>
        /// Poll de segurança de 0,5 s p/ spawn+despawn que se cancelam entre
        /// frames (contagem igual, jogador novo sem assinatura) e corpo da
        /// descoberta acima. Custo baixo de propósito: percorre a
        /// SpawnedObjectsList já em memória com TryGetComponent (sem
        /// alocação, sem varrer a cena) e não mexe no gate de 0,25 s.
        /// Quem falta é assinado com a mesma linha de base do late join
        /// (já eliminado = sem fantasma). O jogador local entra
        /// explicitamente: no join ele pode ainda não estar na lista
        /// spawnada, e a eliminação dele é do feed também.
        /// </summary>
        private void SafetyDiscoverSpawnedPlayers()
        {
            PruneDeadPlayers();
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null)
            {
                // foreach direto no HashSet: SpawnedObjectsList é
                // HashSet<NetworkObject> no Netcode 2.13.3 — NÃO tem
                // indexador (spawned[i] é CS0021, erro da linha 595;
                // uma DLL stale em compile isolado escondia isso).
                // O enumerador do HashSet concreto é struct: zero
                // alocação (cast p/ IEnumerable alocaria a cada
                // descoberta/poll). Spawn/despawn reentrante durante
                // a varredura invalida o enumerador
                // (InvalidOperationException no MoveNext, fora do try
                // por objeto): a descoberta parcial fica pendente
                // (trailing) e o Update a refaz quando o gate de
                // 0,25 s abre, sem esperar o poll de segurança.
                var spawned = nm.SpawnManager.SpawnedObjectsList;
                try
                {
                    foreach (NetworkObject netObj in spawned)
                    {
                        // Objeto morrendo no meio da varredura não
                        // derruba a descoberta dos demais nem vaza
                        // exceção p/ o log do Update.
                        try
                        {
                            if (netObj == null) continue;
                            if (netObj.TryGetComponent<CorePlayerState>(out var state))
                                SubscribePlayer(state);
                        }
                        catch { /* próximo objeto; poll seguinte redescobre */ }
                    }
                }
                catch (InvalidOperationException)
                {
                    m_DiscoverPending = true;
                }
            }
            SubscribePlayer(HudLocalPlayer.State);
        }

        private void PruneDeadPlayers()
        {
            // Limpa jogadores destruídos E despawnados vivos (pool do
            // Netcode; lista reutilizada). Despawnado que continua
            // assinado republica o estado no respawn (OnNetworkSpawn do
            // template): com a base antiga "vivo", um rejoin já eliminado
            // viraria eliminação fantasma. Desassinado aqui, ele só volta
            // pela descoberta, com linha de base nova — mas este prune
            // roda sob throttle/poll e o replay de spawn é síncrono, então
            // a janela entre despawn e prune é fechada pela guarda de
            // época (m_LastSpawnId) no handler. O -= no objeto
            // destruído é seguro (campo de evento gerenciado) e evita
            // disparo tardio sobre a próxima encarnação.
            var dead = m_DeadScratch;
            dead.Clear();
            foreach (var pair in m_Handlers)
            {
                if (pair.Key == null || !SafeIsSpawned(pair.Key))
                {
                    dead.Add(pair.Key);
                    if (!ReferenceEquals(pair.Key, null))
                        pair.Key.OnLifeStateChanged -= pair.Value;
                }
            }
            foreach (var state in dead)
            {
                m_Handlers.Remove(state);
                m_LastState.Remove(state);
                m_LastSpawnId.Remove(state);
            }
        }

        // Getters do template/Netcode em objeto morrendo podem lançar:
        // tratam como "não spawnado"/"não local" em vez de derrubar a
        // descoberta, descartar a eliminação ou vazar exceção (que pode
        // carregar nome cru) p/ o log do Unity. Sem alocação no caminho
        // normal.
        private static bool SafeIsSpawned(CorePlayerState state)
        {
            try { return state.IsSpawned; }
            catch { return false; }
        }

        private static bool SafeIsLocalPlayer(CorePlayerState state)
        {
            try { return state.IsLocalPlayer; }
            catch { return false; }
        }

        private void SubscribePlayer(CorePlayerState state)
        {
            if (state == null || m_Handlers.ContainsKey(state)) return;
            // Estado atual como base: quem já está eliminado ao ser descoberto
            // NÃO gera notificação (só transições novas geram). Getter
            // lançando = ainda não assinável: não registra nada e a
            // próxima descoberta tenta de novo (antes a exceção vazava
            // p/ o Update e os demais jogadores ficavam sem assinatura).
            PlayerLifeState baseline;
            ulong spawnId;
            try
            {
                baseline = state.LifeState;
                // Época desta assinatura (ver m_LastSpawnId). Assinado
                // ainda sem spawn (id 0, nunca é id válido), o replay do
                // primeiro spawn cai na guarda de época e só refaz a
                // base — quem entra já eliminado não posta fantasma e a
                // morte seguinte, do mesmo spawn, posta normal.
                spawnId = state.NetworkObjectId;
            }
            catch { return; }
            CorePlayerState captured = state;
            Action<PlayerLifeState> handler = newState => OnLifeStateChanged(captured, newState);
            try { state.OnLifeStateChanged += handler; }
            catch { return; }
            m_LastState[state] = baseline;
            m_LastSpawnId[state] = spawnId;
            m_Handlers[state] = handler;
        }

        private void OnLifeStateChanged(CorePlayerState victim, PlayerLifeState newState)
        {
            // Exceção aqui dentro não vaza p/ o dispatch do template:
            // quebraria os demais assinantes do evento e o Unity
            // logaria a exceção — que pode carregar nome cru vindo de
            // getter/mensagem. Falha numa eliminação descarta só ela
            // (a base já foi atualizada no corpo); nunca logamos a
            // exceção. Sem alocação no caminho normal.
            try { OnLifeStateChangedCore(victim, newState); }
            catch { /* sem log: a mensagem pode conter nome cru */ }
        }

        private void OnLifeStateChangedCore(CorePlayerState victim, PlayerLifeState newState)
        {
            if (!m_Initialized || victim == null) return;
            // Guarda de época ANTES de qualquer retorno (menu/spawn):
            // replay do OnNetworkSpawn de objeto reusado (despawn vivo +
            // respawn já Eliminated dentro da janela do throttle/poll,
            // antes do prune desassinar) chega com NetworkObjectId novo
            // contra a base do dono anterior — sem isto postava
            // eliminação fantasma com a fonte do stat da época velha.
            // Época nova só refaz base/época e retorna, inclusive no
            // menu: não atualizar aqui faria a primeira morte REAL da
            // época nova cair na guarda e ser engolida. Getter lançando
            // (objeto morrendo) mantém a época conhecida e o fluxo
            // normal decide (IsSpawned abaixo barra o morto); sem época
            // conhecida (dispatch reentrante pós-UnsubscribeAll) o
            // previous = newState abaixo já não posta.
            ulong epochId;
            bool hasEpoch = m_LastSpawnId.TryGetValue(victim, out epochId);
            ulong spawnId;
            try { spawnId = victim.NetworkObjectId; }
            catch { spawnId = epochId; }
            if (hasEpoch && spawnId != epochId)
            {
                m_LastSpawnId[victim] = spawnId;
                m_LastState[victim] = newState;
                return;
            }
            PlayerLifeState previous;
            if (!m_LastState.TryGetValue(victim, out previous)) previous = newState;
            m_LastState[victim] = newState;

            // Objeto despawnado (pool) não gera eliminação: disparo tardio
            // fora da partida só atualiza a base acima. A eliminação real
            // chega com o objeto spawnado (delta do NetworkVariable).
            if (!SafeIsSpawned(victim)) return;

            // Sem jogador local = menu (ou o intervalo entre o despawn local
            // e o próximo Update, que solta as assinaturas): transição não
            // vira entrada nem log. Em partida o objeto local persiste
            // eliminado (respawn), então a eliminação do próprio jogador
            // continua entrando no feed.
            if (HudLocalPlayer.Object == null) return;

            if (newState != PlayerLifeState.Eliminated || previous == PlayerLifeState.Eliminated)
                return;

            // Modo demo (-hudDemo, só captura): o feed fica congelado nas 3
            // notificações de referência; eliminações reais não entram nem as
            // empurram para fora. Sem o argumento, este ramo nunca acontece.
            if (IsDemoMode) return;

            // Uma entrada por eliminação: a transição já foi deduplicada pela
            // linha de base acima (previous != Eliminated); a pendência abaixo
            // é a MESMA eliminação aguardando atribuição, não uma segunda.
            // PlayerName é lido UMA vez aqui e passado adiante (o getter do
            // template aloca uma string por leitura); a lista de stats
            // resolvida nesta tentativa vai para a pendência e os retries
            // não repetem GetComponent/reflexão.
            // Getter lançando = nome ainda não replicado, não eliminação
            // descartada: a pendência relê no retry e o prazo final usa o
            // fallback por id. A exceção nunca é logada (pode conter o
            // nome cru).
            string victimRawName;
            try { victimRawName = victim.PlayerName; }
            catch { victimRawName = null; }
            // Pendência anterior da MESMA vítima = eliminação anterior
            // ainda sem atribuição (respawn + nova morte dentro da janela
            // de 0,6 s). Ela é marcada pronta na forma honesta sem
            // eliminador, NO LUGAR dela na fila: postar já furaria a
            // ordem se houvesse pendência mais antiga de outra vítima
            // aguardando, e deixá-la aguardando leria a fonte da morte
            // NOVA (eliminador errado/duplicado). Pré-montada já
            // resolvida não é tocada: a atribuição dela é da época certa.
            // Com a fonte letal já CONGELADA também não é tocada: o retry
            // dela não relê o stat (só espera nome/eliminador), então a
            // morte nova não contamina a atribuição — marcá-la sem
            // eliminador descartava um eliminador já conhecido e certo.
            for (int i = 0; i < m_Pending.Count; i++)
            {
                PendingElimination stale = m_Pending[i];
                if (stale.Victim != victim || stale.HasPrebuilt ||
                    stale.Lethal.Has) continue;
                stale.PrebuiltMessage = null;
                stale.PrebuiltLog = UnknownFeedLog(stale);
                stale.HasPrebuilt = true;
            }
            // Id/local capturados UMA vez, antes da tentativa e de tirar
            // a pendência do pool: mensagem/log usam estes valores (não
            // relêem OwnerClientId/IsLocalPlayer a cada retry, nem
            // misturam dono novo se o objeto for reusado na espera) e,
            // se um getter lançar depois do Obtain, a pendência não vaza
            // fora das duas listas encolhendo o pool p/ sempre em rajada.
            ulong victimId = victim.OwnerClientId;
            bool victimWasLocal = SafeIsLocalPlayer(victim);
            NetworkList<RuntimeStat> healthStats = null;
            // Fonte letal observada já nesta tentativa vai congelada
            // para a pendência (ver PendingElimination.Lethal).
            LethalSource lethal = default(LethalSource);
            string message;
            FeedLog feedLog;
            if (TryBuildMessage(victim, final: false, victimRawName,
                    victimId, victimWasLocal,
                    ref healthStats, ref lethal, out message, out feedLog))
            {
                // Fila cronológica estrita: resolvida na hora só posta
                // direto com a fila vazia. Com pendência mais antiga
                // aguardando, enfileira pré-montada atrás dela — postar
                // já e a antiga depois inverteria o feed (AddEntry
                // insere no topo: a antiga terminaria por cima da nova).
                if (m_Pending.Count == 0 ||
                    !EnqueuePending(victim, victimId, victimWasLocal,
                        victimRawName, healthStats, lethal, message, feedLog,
                        hasPrebuilt: true))
                    PostElimination(message, feedLog, waitMs: 0);
                return;
            }
            if (EnqueuePending(victim, victimId, victimWasLocal,
                    victimRawName, healthStats, lethal, null, default(FeedLog),
                    hasPrebuilt: false))
                return;
            // Sem slot nem fila p/ liberar (só reentrância com a cabeça
            // em pleno post): teto duro de 4 — nenhuma pendência nova é
            // alocada em rajada. Esta eliminação posta já na forma final
            // honesta (sem esperar replicação; sem eliminador inventado),
            // depois da cabeça que já está saindo: ordem preservada.
            if (TryBuildMessage(victim, final: true, victimRawName,
                    victimId, victimWasLocal,
                    ref healthStats, ref lethal, out message, out feedLog))
                PostElimination(message, feedLog, waitMs: 0);
        }

        /// <summary>Enfileira a eliminação no fim da fila cronológica
        /// (pré-montada se já resolvida, aguardando atribuição se não).
        /// Pool cheio (4 pendências): quem sai p/ liberar o slot é a
        /// CABEÇA da fila, na melhor forma honesta dela — a recém-chegada
        /// nunca fura a fila postando antes das mais antigas, e nenhuma
        /// pendência nova é alocada além do teto. False só se não há
        /// slot nem fila (cabeça em pleno post reentrante).</summary>
        private bool EnqueuePending(CorePlayerState victim, ulong victimId,
            bool victimWasLocal, string victimRawName,
            NetworkList<RuntimeStat> healthStats, LethalSource lethal,
            string prebuiltMessage, FeedLog prebuiltLog, bool hasPrebuilt)
        {
            PendingElimination pending = ObtainPendingSlot();
            if (pending == null) return false;
            float now = Time.unscaledTime;
            pending.Victim = victim;
            pending.VictimId = victimId;
            // Só guarda nome de verdade; vazio vira null p/ o retry reler
            // (e o fallback "Jogador {id}" só é montado se postar sem nome).
            pending.VictimName = HasVisibleName(victimRawName)
                ? victimRawName
                : null;
            pending.VictimWasLocal = victimWasLocal;
            pending.HealthStats = healthStats;
            pending.Lethal = lethal;
            pending.NextRetryAt = now + AttributionRetrySeconds;
            pending.Deadline = now + AttributionWaitSeconds;
            pending.StartedAt = now;
            pending.PrebuiltMessage = prebuiltMessage;
            pending.PrebuiltLog = prebuiltLog;
            pending.HasPrebuilt = hasPrebuilt;
            m_Pending.Add(pending);
            return true;
        }

        /// <summary>Pendência livre do pool; com o pool vazio, posta a
        /// cabeça da fila (já removida dela) na melhor forma honesta e
        /// reusa o slot liberado. Laço, não if: postar a cabeça pode
        /// disparar eliminação reentrante que ocupa o slot liberado.</summary>
        private PendingElimination ObtainPendingSlot()
        {
            // Antes de despejar a cabeça em rajada, congela o que já
            // replicou (fonte/nome) em todas as pendências: sem isto a
            // cabeça saía "foi eliminado" se o stat letal tivesse
            // chegado depois do último retry dela (janela de 50 ms) e
            // as seguintes seguiam sem fonte congelada atrás da fila.
            CapturePendingAttribution();
            PendingElimination pending = ObtainPending();
            while (pending == null && m_Pending.Count > 0)
            {
                PendingElimination head = m_Pending[0];
                m_Pending.RemoveAt(0);
                PostPendingBestForm(head);
                pending = ObtainPending();
            }
            return pending;
        }

        /// <summary>Posta uma pendência já removida da fila na melhor
        /// forma disponível (pré-montada; senão a da fonte letal
        /// congelada, se houver; senão honesta sem eliminador) e
        /// devolve o slot ao pool, mesmo se montar/postar lançar.</summary>
        private void PostPendingBestForm(PendingElimination pending)
        {
            if (!pending.HasPrebuilt)
            {
                FlushPendingFrozenOrUnknown(pending);
                return;
            }
            try
            {
                PostElimination(
                    pending.PrebuiltMessage ?? UnknownMessage(pending),
                    pending.PrebuiltLog, WaitMs(pending));
            }
            finally
            {
                ReleasePending(pending);
            }
        }

        /// <summary>
        /// Re-tenta a atribuição das eliminações pendentes a cada frame até a
        /// fonte resolver ou o prazo vencer; no prazo, posta a forma honesta
        /// com o que houver (sem inventar eliminador).
        /// </summary>
        private void ProcessPending()
        {
            // Captura (congelar fonte/nome) de todas as pendências
            // antes de postar: postar continua só pela cabeça abaixo,
            // mas quem espera atrás dela não pode ficar sem congelar
            // enquanto o stat é sobrescrito (ver CapturePendingAttribution).
            CapturePendingAttribution();
            // Fila CRONOLÓGICA estrita (m_Pending nasce em ordem de
            // eliminação): só a CABEÇA tenta/postar. Deixar a seguinte
            // resolvida postar enquanto a cabeça ainda aguardava
            // replicação invertia o feed em rajada — a cabeça postava
            // depois e, como AddEntry insere no topo, terminava por
            // cima da mais nova. A espera extra é limitada pelo prazo
            // da cabeça (0,6 s da eliminação dela); postada ela, a
            // próxima vira cabeça e é processada no mesmo frame.
            while (m_Pending.Count > 0)
            {
                PendingElimination pending = m_Pending[0];
                try
                {
                    if (!ProcessPendingAt(0, pending)) break;
                }
                catch
                {
                    // Falha (getter de vítima/manager morto) não descarta
                    // a eliminação em silêncio nem segura o slot lançando
                    // TODO frame: ainda na lista, ela posta já na forma
                    // honesta sem eliminador, só com id/nome capturados
                    // na transição (exceção nunca logada — pode conter
                    // nome cru). Já removida (postou e falhou depois),
                    // só devolve ao pool, sem postar 2x. Contains/Remove
                    // são O(<=4), sem alocação, só no caminho de falha.
                    // É a cabeça: postar aqui não fura a ordem.
                    if (m_Pending.Contains(pending))
                    {
                        m_Pending.Remove(pending);
                        try { PostPendingBestForm(pending); }
                        catch { ReleasePending(pending); }
                    }
                    else
                    {
                        ReleasePending(pending);
                    }
                }
            }
        }

        /// <returns>True se a pendência saiu de m_Pending (postou);
        /// false se continua aguardando atribuição.</returns>
        private bool ProcessPendingAt(int i, PendingElimination pending)
        {
            // Pré-montada (resolvida atrás da fila, ou marcada sem
            // eliminador pela nova morte da vítima): posta como está
            // ao chegar à cabeça, sem reler época atual nem esperar
            // throttle/prazo.
            if (pending.HasPrebuilt)
            {
                m_Pending.RemoveAt(i);
                PostPendingBestForm(pending);
                return true;
            }
            if (pending.Victim == null || !SafeIsSpawned(pending.Victim) ||
                pending.Victim.OwnerClientId != pending.VictimId ||
                pending.Victim.LifeState != PlayerLifeState.Eliminated)
            {
                // Vítima despawnou, já renasceu ou o objeto foi reusado
                // p/ OUTRO cliente e re-eliminado durante a espera (dono
                // diferente do capturado, LifeState Eliminated de novo):
                // a fonte/nome atuais já são de outra época (heal do
                // respawn troca a fonte; objeto reusado pode ser outro
                // jogador), então posta já sem reler a época atual e sem
                // esperar o prazo segurando slot do pool em rajada: com
                // a fonte letal congelada, a atribuição dela (nome da
                // vítima capturado ou fallback por id/local); sem ela,
                // a forma honesta sem eliminador. Nome só na mensagem,
                // nunca no log.
                m_Pending.RemoveAt(i);
                FlushPendingFrozenOrUnknown(pending);
                return true;
            }
            bool final = Time.unscaledTime >= pending.Deadline;
            // Throttle de retry (ver AttributionRetrySeconds): entre
            // tentativas não relê nome nem fonte; no prazo, a tentativa
            // final roda na hora, sem esperar a janela.
            if (!final && Time.unscaledTime < pending.NextRetryAt)
                return false;
            pending.NextRetryAt =
                Time.unscaledTime + AttributionRetrySeconds;
            // Nome ainda não replicado: relê uma vez por retry (o
            // getter aloca) e guarda assim que chegar; nome já
            // conhecido nunca é relido.
            if (pending.VictimName == null)
            {
                // Getter lançando = nome ainda indisponível neste
                // retry; não derruba a pendência (o prazo final usa o
                // fallback por id). Exceção nunca logada.
                string rawName;
                try { rawName = pending.Victim.PlayerName; }
                catch { rawName = null; }
                if (HasVisibleName(rawName))
                    pending.VictimName = rawName;
            }
            string message;
            FeedLog feedLog;
            if (TryBuildMessage(pending.Victim, final, pending.VictimName,
                    pending.VictimId, pending.VictimWasLocal,
                    ref pending.HealthStats, ref pending.Lethal,
                    out message, out feedLog))
            {
                m_Pending.RemoveAt(i);
                PostElimination(message, feedLog, WaitMs(pending));
                ReleasePending(pending);
                return true;
            }
            return false;
        }

        /// <summary>Congela fonte letal/nome da vítima de TODAS as
        /// pendências, sem postar nada (a ordem cronológica continua
        /// sendo só da cabeça, em ProcessPending). Antes só a cabeça
        /// tentava: pendência atrás dela com o stat ainda não
        /// replicado na transição ficava sem congelar durante toda a
        /// espera, e ao virar cabeça lia o stat já sobrescrito —
        /// dano póstumo no cadáver virava o "eliminador", heal do
        /// respawn apagava a atribuição p/ "foi eliminado", e o
        /// despejo da cabeça em rajada (antes do retry de 50 ms)
        /// descartava fonte já replicada. Fonte é lida a cada frame
        /// (lista cacheada, sem alocação; no máx. 4 pendências) p/
        /// fechar a janela do throttle; nome segue o throttle de
        /// 50 ms (o getter aloca). Época encerrada (despawn/respawn/
        /// objeto reusado p/ outro dono) NÃO é lida: o flush dela
        /// usa o que já estava congelado, ou a forma honesta.</summary>
        private void CapturePendingAttribution()
        {
            for (int i = 0; i < m_Pending.Count; i++)
                CapturePendingAttribution(m_Pending[i]);
        }

        private void CapturePendingAttribution(PendingElimination pending)
        {
            if (pending.HasPrebuilt) return;
            bool needsSource = !pending.Lethal.Has;
            float now = Time.unscaledTime;
            bool needsName = pending.VictimName == null &&
                             now >= pending.NextRetryAt;
            if (!needsSource && !needsName) return;
            // Identidade capturada antes dos getters: se um deles
            // reentrar e esta pendência for despejada/reusada p/
            // outra vítima no meio, nada é escrito na encarnação nova.
            CorePlayerState victim = pending.Victim;
            ulong victimId = pending.VictimId;
            try
            {
                if (victim == null || !SafeIsSpawned(victim) ||
                    victim.OwnerClientId != victimId ||
                    victim.LifeState != PlayerLifeState.Eliminated)
                    return;
                if (pending.Victim != victim ||
                    pending.VictimId != victimId ||
                    !m_Pending.Contains(pending))
                    return;
                if (needsName)
                {
                    pending.NextRetryAt =
                        now + AttributionRetrySeconds;
                    string rawName;
                    try { rawName = victim.PlayerName; }
                    catch { rawName = null; }
                    if (pending.Victim != victim ||
                        pending.VictimId != victimId ||
                        !m_Pending.Contains(pending))
                        return;
                    if (HasVisibleName(rawName))
                        pending.VictimName = rawName;
                }
                if (needsSource)
                {
                    ulong sourceId;
                    ModificationSource sourceType;
                    float health;
                    if (TryReadHealthSource(victim,
                            ref pending.HealthStats,
                            out sourceId, out sourceType, out health) &&
                        health <= 0f &&
                        pending.Victim == victim &&
                        pending.VictimId == victimId &&
                        m_Pending.Contains(pending))
                    {
                        pending.Lethal.Has = true;
                        pending.Lethal.SourceId = sourceId;
                        pending.Lethal.SourceType = sourceType;
                        pending.Lethal.Health = health;
                    }
                }
                // Pronta (fonte congelada + nome): o throttle do nome
                // não segura a postagem quando ela virar cabeça — o
                // retry da cabeça decide na hora (e rearma o throttle
                // se ainda faltar o nome do eliminador).
                if (pending.Lethal.Has && pending.VictimName != null &&
                    pending.NextRetryAt > now)
                    pending.NextRetryAt = now;
            }
            catch
            {
                // Getter de vítima morrendo: não captura neste frame e
                // a cabeça/flush decide na forma honesta. Sem log — a
                // exceção pode conter nome cru.
            }
        }

        // Forma honesta sem eliminador, só com nome/id capturados na
        // transição. Nome só na mensagem visual; o log leva só o id.
        private static string UnknownMessage(PendingElimination pending)
        {
            return string.Concat(
                Sanitize(pending.VictimName ??
                    FallbackName(pending.VictimWasLocal, pending.VictimId)),
                FoiEliminadoSuffix);
        }

        private static FeedLog UnknownFeedLog(PendingElimination pending)
        {
            return new FeedLog
            {
                Kind = HkFeedKind.Unknown,
                VictimId = pending.VictimId,
            };
        }

        /// <summary>Posta uma pendência já removida de m_Pending e
        /// devolve a pendência ao pool. Usado quando a época da
        /// eliminação acabou (despawn/respawn/reuso da vítima), quando
        /// a cabeça sai p/ liberar slot em rajada e no caminho de
        /// falha do ProcessPending — ler fonte/nome atuais atribuiria
        /// a eliminação errada. Com a fonte letal CONGELADA, porém, a
        /// atribuição já é da época certa e não depende do stat atual:
        /// monta a forma final a partir dela (eliminador pelo nome
        /// atual dele ou "Jogador {id}"; vítima pelo nome capturado ou
        /// fallback por id/local) em vez de descartar um eliminador
        /// conhecido como "foi eliminado". Sem fonte congelada, forma
        /// honesta sem eliminador — nunca lê o stat de outra época
        /// p/ inventar um.</summary>
        private void FlushPendingFrozenOrUnknown(PendingElimination pending)
        {
            // finally: montar a mensagem lançando não pode vazar a
            // pendência fora do pool (ela já saiu de m_Pending).
            try
            {
                string message = null;
                FeedLog feedLog = UnknownFeedLog(pending);
                if (pending.Lethal.Has)
                {
                    // TryBuildMessage com Lethal.Has não dereferencia a
                    // vítima (só o ramo sem fonte lê o stat dela):
                    // vítima nula/despawnada/reusada não empresta
                    // fonte nem nome. Falha ao montar cai na forma sem
                    // eliminador, sem logar a exceção (pode conter
                    // nome cru) e sem perder a eliminação.
                    try
                    {
                        TryBuildMessage(pending.Victim, final: true,
                            pending.VictimName, pending.VictimId,
                            pending.VictimWasLocal,
                            ref pending.HealthStats, ref pending.Lethal,
                            out message, out feedLog);
                    }
                    catch
                    {
                        message = null;
                        feedLog = UnknownFeedLog(pending);
                    }
                }
                PostElimination(message ?? UnknownMessage(pending),
                    feedLog, WaitMs(pending));
            }
            finally
            {
                ReleasePending(pending);
            }
        }

        private static int WaitMs(PendingElimination pending)
        {
            return Mathf.Max(0,
                Mathf.RoundToInt((Time.unscaledTime - pending.StartedAt) * 1000f));
        }

        /// <summary>Pendência do pool pré-aquecido, ou null com o pool
        /// vazio (4 ativas): nunca aloca além do teto — quem chama
        /// libera slot postando a cabeça da fila (ObtainPendingSlot).</summary>
        private PendingElimination ObtainPending()
        {
            int last = m_PendingPool.Count - 1;
            if (last < 0) return null;
            PendingElimination pending = m_PendingPool[last];
            m_PendingPool.RemoveAt(last);
            pending.InPool = false;
            return pending;
        }

        private void ReleasePending(PendingElimination pending)
        {
            if (pending == null || pending.InPool) return;
            // Marca terminal ANTES de limpar/guardar: liberar 2x é
            // no-op mesmo quando o pool está cheio e esta pendência é
            // descartada (antes ela ressuscitava no pool num segundo
            // release após o pool drenar). ObtainPending limpa a marca.
            pending.InPool = true;
            // Solta vítima/nome/stats antes de guardar: o pool não retém
            // jogador despawnado, nome nem lista de stats entre partidas.
            pending.Victim = null;
            pending.VictimId = 0;
            pending.VictimName = null;
            pending.VictimWasLocal = false;
            pending.HealthStats = null;
            pending.NextRetryAt = 0f;
            pending.Deadline = 0f;
            pending.StartedAt = 0f;
            pending.PrebuiltMessage = null;
            pending.PrebuiltLog = default(FeedLog);
            pending.HasPrebuilt = false;
            pending.Lethal = default(LethalSource);
            if (m_PendingPool.Count < MaxPooledPending)
                m_PendingPool.Add(pending);
        }

        private void ReleaseAllPending()
        {
            for (int i = 0; i < m_Pending.Count; i++)
                ReleasePending(m_Pending[i]);
            m_Pending.Clear();
        }

        private void PostElimination(string richText, FeedLog feedLog, int waitMs)
        {
            // Log para a prova da Frente 8 (Host+Client): a entrada visual
            // expira em ~4 s, o log fica. Só eliminações reais passam aqui.
            // HkLog recebe só ids/valores — nome bruto nunca é logado.
            // Falha da linha visual (fonte/medição/hierarquia morta em
            // rajada) não come o log de ids, e falha do log não vaza
            // exceção p/ o dispatch do template; nenhuma das duas é
            // logada (a mensagem da exceção pode conter nome cru).
            try { AddEntry(richText); }
            catch { /* sem log: pode conter nome cru */ }
            try
            {
                HkLog.FeedPost(feedLog.Kind, feedLog.KillerId, feedLog.HasKiller,
                    feedLog.VictimId, feedLog.Health, feedLog.HasHealth,
                    feedLog.SourceType, feedLog.HasSourceType,
                    waitMs, m_Entries.Count);
            }
            catch { /* log é observador: nunca derruba quem chamou */ }
        }

        // "#RRGGBB" do vermelho do tema, calculado uma vez: antes cada
        // tentativa de atribuição (1×/frame durante a espera) e cada
        // mensagem geravam a string de novo via ToHtmlStringRGB.
        private static string s_RedHtml;
        private static string RedHtml
        {
            get
            {
                if (s_RedHtml == null)
                    s_RedHtml = "#" + ColorUtility.ToHtmlStringRGB(HudTheme.Red);
                return s_RedHtml;
            }
        }

        // Trechos fixos da mensagem (verbo + tags) montados uma vez a
        // partir do RedHtml: cada entrada aloca só a string final.
        private static string s_EliminouMiddle;
        private static string EliminouMiddle
        {
            get
            {
                if (s_EliminouMiddle == null)
                    s_EliminouMiddle = " <color=" + RedHtml + ">eliminou</color> ";
                return s_EliminouMiddle;
            }
        }

        private static string s_SeEliminouSuffix;
        private static string SeEliminouSuffix
        {
            get
            {
                if (s_SeEliminouSuffix == null)
                    s_SeEliminouSuffix = " <color=" + RedHtml + ">se eliminou</color>";
                return s_SeEliminouSuffix;
            }
        }

        private static string s_FoiEliminadoSuffix;
        private static string FoiEliminadoSuffix
        {
            get
            {
                if (s_FoiEliminadoSuffix == null)
                    s_FoiEliminadoSuffix = " <color=" + RedHtml + ">foi eliminado</color>";
                return s_FoiEliminadoSuffix;
            }
        }

        /// <summary>
        /// Monta a mensagem da eliminação se a atribuição já estiver resolvida
        /// neste cliente. Retorna false (sem mensagem) quando vale esperar a
        /// replicação: stat letal ainda não chegou (vida &gt; 0 ou stat ausente),
        /// eliminador ainda não encontrado, ou nome ainda vazio. Com
        /// <paramref name="final"/> = true sempre monta, na forma honesta:
        /// eliminador conhecido pelo id mas sem nome vira "Jogador {id}";
        /// fonte não identificável vira "Y foi eliminado".
        /// <paramref name="victimRawName"/> é o PlayerName da vítima já lido
        /// UMA vez pelo chamador (null/vazio = ainda não replicou) — aqui ele
        /// nunca é relido, porque o getter do template aloca por leitura.
        /// <paramref name="healthStats"/> cacheia a NetworkList de stats da
        /// vítima entre tentativas (resolvida na primeira, reusada depois).
        /// <paramref name="lethal"/> congela a primeira fonte com vida
        /// zerada: o stat guarda a última modificação, então relê-lo nos
        /// retries deixava dano póstumo no cadáver trocar/apagar o
        /// eliminador enquanto a entrada esperava só o nome replicar.
        /// A única alocação inevitável do caminho resolvido é a string da
        /// mensagem (o texto que vai para a linha do pool).
        /// </summary>
        private bool TryBuildMessage(CorePlayerState victim, bool final,
            string victimRawName, ulong victimId, bool victimWasLocal,
            ref NetworkList<RuntimeStat> healthStats,
            ref LethalSource lethal,
            out string message, out FeedLog feedLog)
        {
            message = null;
            bool victimNameKnown = HasVisibleName(victimRawName);

            ulong sourceId;
            ModificationSource sourceType;
            float health;
            bool hasSource;
            if (lethal.Has)
            {
                // Fonte letal já congelada: não relê o stat (a fonte
                // atual pode já ser dano póstumo/heal de respawn de
                // outra época). Só nome/eliminador ainda podem faltar.
                sourceId = lethal.SourceId;
                sourceType = lethal.SourceType;
                health = lethal.Health;
                hasSource = true;
            }
            else
            {
                hasSource = TryReadHealthSource(victim, ref healthStats,
                    out sourceId, out sourceType, out health);
                if (hasSource && health <= 0f)
                {
                    lethal.Has = true;
                    lethal.SourceId = sourceId;
                    lethal.SourceType = sourceType;
                    lethal.Health = health;
                }
            }
            // Log estruturado (HkLog): só ids/valores; o nome vai só p/ a
            // mensagem visual, nunca p/ o log.
            feedLog = new FeedLog
            {
                Kind = HkFeedKind.Unknown,
                VictimId = victimId,
                Health = health,
                HasHealth = hasSource,
                SourceType = sourceType,
                HasSourceType = hasSource,
            };

            if (hasSource && health <= 0f && sourceType == ModificationSource.Damage)
            {
                if (sourceId == victimId)
                {
                    // Morte própria nunca vira abate de outro.
                    if (!victimNameKnown && !final) return false;
                    message = string.Concat(
                        Sanitize(VictimLabel(victimRawName, victimWasLocal, victimId)),
                        SeEliminouSuffix);
                    feedLog.Kind = HkFeedKind.Self;
                    feedLog.KillerId = sourceId;
                    feedLog.HasKiller = true;
                    return true;
                }

                // Sem nome da vítima ainda: a tentativa já vai esperar —
                // não procura nem lê o nome do eliminador (o getter aloca)
                // p/ descartar; o retry lê uma vez quando puder postar.
                if (!victimNameKnown && !final) return false;
                CorePlayerState killer = FindPlayerByClientId(sourceId);
                if (killer != null)
                {
                    // PlayerName do eliminador lido uma única vez (antes:
                    // teste de vazio + DisplayName relia e alocava de novo).
                    // Getter lançando = nome indisponível: espera o retry
                    // ou, no prazo, fallback "Jogador {id}" — a atribuição
                    // pelo id real não se perde e a exceção nunca é logada
                    // (pode conter o nome cru).
                    string killerRawName;
                    try { killerRawName = killer.PlayerName; }
                    catch { killerRawName = null; }
                    bool killerNameKnown =
                        HasVisibleName(killerRawName);
                    if (!killerNameKnown && !final)
                        return false;
                    message = EliminationMessage(
                        killerNameKnown
                            ? killerRawName
                            : FallbackName(SafeIsLocalPlayer(killer), sourceId),
                        VictimLabel(victimRawName, victimWasLocal, victimId));
                    feedLog.Kind = HkFeedKind.Kill;
                    feedLog.KillerId = sourceId;
                    feedLog.HasKiller = true;
                    return true;
                }

                // Fonte é dano de outro jogador, mas ele não está (mais) na
                // partida: espera um pouco (pode ser lag de spawn) e, no
                // prazo, usa o id real sem inventar nome.
                if (!final) return false;
                message = EliminationMessage(FallbackName(false, sourceId),
                    VictimLabel(victimRawName, victimWasLocal, victimId));
                feedLog.Kind = HkFeedKind.Kill;
                feedLog.KillerId = sourceId;
                feedLog.HasKiller = true;
                return true;
            }

            if (hasSource && health <= 0f)
            {
                // Vida zerada por fonte que não é dano de jogador (ambiente,
                // script, regeneração zerada etc.): definitivo, sem espera
                // além do nome da vítima.
                if (!victimNameKnown && !final) return false;
                message = string.Concat(
                    Sanitize(VictimLabel(victimRawName, victimWasLocal, victimId)),
                    FoiEliminadoSuffix);
                return true;
            }

            // Stat letal ainda não replicou neste cliente (vida > 0 ou stat
            // ausente): espera; no prazo, forma honesta sem eliminador.
            if (!final) return false;
            message = string.Concat(
                Sanitize(VictimLabel(victimRawName, victimWasLocal, victimId)),
                FoiEliminadoSuffix);
            return true;
        }

        /// <summary>"X eliminou Y": nomes em branco, "eliminou" em vermelho.
        /// Usado tanto pelas eliminações reais quanto pelas do modo demo.</summary>
        private static string EliminationMessage(string killerName, string victimName)
        {
            // Uma string só (trecho do verbo já cacheado), sem params.
            return string.Concat(Sanitize(killerName), EliminouMiddle,
                Sanitize(victimName));
        }

        /// <summary>Nome da vítima p/ a mensagem (BRUTO, quem monta a
        /// mensagem sanitiza uma vez): o já lido pelo chamador, ou o
        /// fallback montado só na hora de postar — nunca relê PlayerName.</summary>
        private static string VictimLabel(string rawKnownName,
            bool victimWasLocal, ulong victimId)
        {
            return HasVisibleName(rawKnownName)
                ? rawKnownName
                : FallbackName(victimWasLocal, victimId);
        }

        /// <summary>Fallback de nome vazio, como o CoreHUD do template:
        /// "JogadorBR" (local) ou "Jogador {clientId}" (id real, sem nome
        /// inventado). Só é montado quando a mensagem realmente sai.</summary>
        private static string FallbackName(bool isLocalPlayer, ulong clientId)
        {
            return isLocalPlayer ? "JogadorBR" : "Jogador " + clientId;
        }

        private CorePlayerState FindPlayerByClientId(ulong clientId)
        {
            // Getter lançando (manager/objeto morrendo) não descarta a
            // eliminação nem vaza exceção: cai p/ a varredura dos
            // assinados e, sem candidato, p/ a espera/fallback por id.
            try
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.SpawnManager != null)
                {
                    NetworkObject playerObject = nm.SpawnManager.GetPlayerNetworkObject(clientId);
                    // Mesmo gate do fallback abaixo: objeto despawnado (pool)
                    // ou já reusado p/ outro dono não empresta nome velho ao
                    // eliminador — sem ele, a espera/fallback por id decide.
                    if (playerObject != null && playerObject.IsSpawned &&
                        playerObject.OwnerClientId == clientId &&
                        playerObject.TryGetComponent<CorePlayerState>(out var found))
                        return found;
                }
            }
            catch { /* varredura abaixo ainda pode achar o eliminador */ }
            foreach (var state in m_Handlers.Keys)
            {
                try
                {
                    if (state != null && SafeIsSpawned(state) &&
                        state.OwnerClientId == clientId) return state;
                }
                catch { /* candidato morto: próximo */ }
            }
            return null;
        }

        // A NetworkList de stats é privada e não há acessor público para a fonte do
        // dano; lemos por reflexão (campo cacheado) e qualquer falha vira "sem fonte".
        private static FieldInfo s_RuntimeStatsField;
        private static bool s_RuntimeStatsFieldSearched;

        private static bool TryReadHealthSource(CorePlayerState victim,
            ref NetworkList<RuntimeStat> cachedStats,
            out ulong sourceId, out ModificationSource sourceType, out float health)
        {
            sourceId = 0;
            sourceType = ModificationSource.Unknown;
            health = 0f;
            try
            {
                // Lista já resolvida numa tentativa anterior: retries leem
                // direto o conteúdo replicado, sem GetComponent/reflexão.
                // A lista é criada no Awake do CoreStatsHandler e nunca é
                // trocada; se ainda não resolveu (componente/campo ausente),
                // cachedStats fica null e a próxima tentativa tenta de novo.
                if (cachedStats == null)
                {
                    var stats = victim.GetComponent<CoreStatsHandler>();
                    if (stats == null) return false;

                    if (!s_RuntimeStatsFieldSearched)
                    {
                        s_RuntimeStatsFieldSearched = true;
                        s_RuntimeStatsField = typeof(CoreStatsHandler).GetField("m_RuntimeStats",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                    }
                    if (s_RuntimeStatsField == null) return false;

                    // Cast tipado (o campo é NetworkList<RuntimeStat>): o
                    // foreach sobre IEnumerable boxava cada RuntimeStat e
                    // alocava enumerador a cada tentativa. Índice lê o
                    // struct sem boxing.
                    cachedStats = s_RuntimeStatsField.GetValue(stats)
                        as NetworkList<RuntimeStat>;
                    if (cachedStats == null) return false;
                }
                NetworkList<RuntimeStat> list = cachedStats;

                for (int i = 0; i < list.Count; i++)
                {
                    RuntimeStat stat = list[i];
                    if (stat.StatHash != StatKeys.Health) continue;
                    sourceId = stat.SourcePlayerId;
                    sourceType = stat.SourceType;
                    health = stat.CurrentValue;
                    return true;
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Code points invisíveis/em branco que reordenam o
        /// texto renderizado, quebram a linha ou duplicam visualmente
        /// outro nome: nome remoto com U+202E etc. inverteria quem
        /// eliminou quem; U+2028/U+2029 (separadores de
        /// linha/parágrafo, não são char.IsControl) empurrariam a
        /// vítima p/ fora da linha de 30 px como um \n; e os
        /// default-ignorables fora da lista antiga — tag chars
        /// suplementares (U+E0020–U+E007F, par surrogate: o char
        /// isolado não casava com nada e o nome só deles passava como
        /// "visível"), variation selectors, fillers em branco
        /// (U+3164/U+FFA0/U+115F/U+1160 são Lo, U+2800 é So: nem
        /// whitespace nem controle) e não-caracteres — postavam
        /// eliminador/vítima em branco ou um nome visualmente
        /// idêntico ao de outro jogador ("Ana" + tag). Por code
        /// point, não por char: quem chama decodifica o par
        /// surrogate antes. ZWNJ/ZWJ ficam (uso legítimo em
        /// escrita/emoji); combinantes legítimos também (só não
        /// contam como nome visível sozinhos, ver HasVisibleName).
        /// </summary>
        private static bool IsInvisibleSpoofCodePoint(int c)
        {
            return (c >= 0x202A && c <= 0x202E) ||
                   (c >= 0x2060 && c <= 0x206F) ||
                   (c >= 0xFFF0 && c <= 0xFFFB) ||
                   (c >= 0xFE00 && c <= 0xFE0F) ||
                   (c >= 0x180B && c <= 0x180F) ||
                   (c >= 0xFDD0 && c <= 0xFDEF) ||
                   c == 0x200E || c == 0x200F || c == 0x061C ||
                   c == 0x0890 || c == 0x0891 || c == 0x08E2 ||
                   c == 0xFEFF || c == 0x00AD || c == 0x200B ||
                   c == 0x034F || c == 0x17B4 || c == 0x17B5 ||
                   c == 0x115F || c == 0x1160 ||
                   c == 0x3164 || c == 0xFFA0 || c == 0x2800 ||
                   c == 0x2028 || c == 0x2029 ||
                   // Suplementares: plano de tags/VS inteiro (tag
                   // chars, language tag, VS suplementares e o resto
                   // não atribuído, sem glifo), controles de formato
                   // shorthand/musical/egípcio.
                   (c >= 0xE0000 && c <= 0xE0FFF) ||
                   (c >= 0x1BCA0 && c <= 0x1BCA3) ||
                   (c >= 0x1D173 && c <= 0x1D182) ||
                   (c >= 0x13430 && c <= 0x1343F) ||
                   // Não-caracteres xFFFE/xFFFF de qualquer plano.
                   (c & 0xFFFF) >= 0xFFFE;
        }

        /// <summary>Nome utilizável na linha: tem ao menos um
        /// caractere visível. Nome só de espaços/controles/invisíveis
        /// (ex.: só U+202E, só tag chars, só U+3164) não é
        /// "conhecido" — sem isto ele passava no IsNullOrWhiteSpace,
        /// a sanitização o virava espaços e a linha saía com
        /// eliminador/vítima em branco, sem o fallback honesto por
        /// id. A categoria fecha o resto da classe, sem enumerar
        /// cada code point: formato (Cf, inclui ZWNJ/ZWJ sozinhos),
        /// combinante sem base (Mn/Me), separadores, uso privado e
        /// não atribuído (sem glifo definido p/ a fonte do HUD)
        /// também não contam — misturados a um caractere visível o
        /// nome passa e o Sanitize decide o que sai. Surrogate
        /// solto não tem glifo e não conta; par válido conta pelo
        /// code point (emoji/CJK suplementar continua visível).
        /// Quem chama trata como nome ainda não replicado (espera o
        /// retry; no prazo, fallback).</summary>
        private static bool HasVisibleName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                int codePoint = c;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= name.Length ||
                        !char.IsLowSurrogate(name[i + 1]))
                        continue;
                    codePoint = char.ConvertToUtf32(c, name[i + 1]);
                }
                else if (char.IsLowSurrogate(c))
                {
                    continue;
                }
                UnicodeCategory category =
                    char.GetUnicodeCategory(name, i);
                if (!char.IsWhiteSpace(c) &&
                    !IsInvisibleSpoofCodePoint(codePoint) &&
                    category != UnicodeCategory.Control &&
                    category != UnicodeCategory.Format &&
                    category != UnicodeCategory.NonSpacingMark &&
                    category != UnicodeCategory.EnclosingMark &&
                    category != UnicodeCategory.SpaceSeparator &&
                    category != UnicodeCategory.LineSeparator &&
                    category != UnicodeCategory.ParagraphSeparator &&
                    category != UnicodeCategory.PrivateUse &&
                    category != UnicodeCategory.OtherNotAssigned &&
                    category != UnicodeCategory.Surrogate)
                    return true;
                if (codePoint > 0xFFFF) i++;
            }
            return false;
        }

        /// <summary>Categorias sem glifo definido p/ a fonte do HUD
        /// (as mesmas que HasVisibleName não conta como nome visível):
        /// formato, uso privado e não atribuído. A lista enumerada de
        /// IsInvisibleSpoofCodePoint não cobre todos os Cf (ex.:
        /// U+0600–U+0605, U+06DD, U+070F, U+110BD/U+110CD) nem
        /// PUA/não-atribuído, então misturados a um nome visível eles
        /// sobreviviam à sanitização e "Ana"+invisível renderizava
        /// idêntico a "Ana" (duplicação visual do eliminador/vítima).
        /// ZWNJ/ZWJ ficam: uso legítimo em escrita/emoji.</summary>
        private static bool IsNonVisibleCategory(UnicodeCategory category,
            int codePoint)
        {
            return (category == UnicodeCategory.Format &&
                    codePoint != 0x200C && codePoint != 0x200D) ||
                   category == UnicodeCategory.PrivateUse ||
                   category == UnicodeCategory.OtherNotAssigned;
        }

        /// <summary>Remove marcação rich-text dos nomes (evita quebrar o
        /// layout/cor). Nome comum, sem "&lt;"/"&gt;", volta como está —
        /// zero alocação; os dois Replace antigos alocavam sempre.</summary>
        private static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            // Nome comum volta como está (zero alocação). Além da
            // marcação rich-text, caracteres de controle (\n/\r/\t de
            // nome remoto), invisíveis/em branco (ver
            // IsInvisibleSpoofCodePoint) e as categorias sem glifo
            // (ver IsNonVisibleCategory) viram espaço: quebra de
            // linha empurraria a vítima p/ fora da linha de 30 px e
            // sumiria sem reticências, e invisível embutido faria
            // "Ana"+tag renderizar igual a "Ana". Par surrogate
            // invisível vira um espaço só; surrogate solto idem. Par
            // visível (emoji/CJK) passa intacto. Os espaços são
            // colapsados e aparados nas pontas: sem isto, prefixo de
            // invisíveis/espaços virava dezenas de espaços, o
            // FitToRow truncava o prefixo e a linha saía
            // "... eliminou Y" — eliminador invisível apesar de o
            // nome ter caractere visível. Nome só de
            // invisíveis/espaços volta vazio, mas quem chama já o
            // rejeitou via HasVisibleName e usa o fallback por id.
            bool needsFix = false;
            // true no início: espaço inicial já é excesso (aparar).
            bool previousWasSpace = true;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= name.Length ||
                        !char.IsLowSurrogate(name[i + 1]))
                    {
                        needsFix = true;
                        break;
                    }
                    int codePoint = char.ConvertToUtf32(c, name[i + 1]);
                    if (IsInvisibleSpoofCodePoint(codePoint) ||
                        IsNonVisibleCategory(
                            char.GetUnicodeCategory(name, i), codePoint))
                    {
                        needsFix = true;
                        break;
                    }
                    i++;
                    previousWasSpace = false;
                    continue;
                }
                bool isSpace = char.IsWhiteSpace(c);
                if (c == '<' || c == '>' || char.IsControl(c) ||
                    char.IsLowSurrogate(c) ||
                    IsInvisibleSpoofCodePoint(c) ||
                    IsNonVisibleCategory(
                        char.GetUnicodeCategory(name, i), c) ||
                    (isSpace && (previousWasSpace || c != ' ')))
                {
                    needsFix = true;
                    break;
                }
                previousWasSpace = isSpace;
            }
            // Espaço final também apara (o laço só flagra excesso
            // quando um segundo espaço/o fim o confirma).
            if (!needsFix && previousWasSpace) needsFix = true;
            if (!needsFix) return name;
            char[] chars = new char[name.Length];
            int written = 0;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsHighSurrogate(c))
                {
                    bool validPair = i + 1 < name.Length &&
                                     char.IsLowSurrogate(name[i + 1]);
                    int codePoint = validPair
                        ? char.ConvertToUtf32(c, name[i + 1])
                        : c;
                    if (!validPair ||
                        IsInvisibleSpoofCodePoint(codePoint) ||
                        IsNonVisibleCategory(
                            char.GetUnicodeCategory(name, i), codePoint))
                    {
                        if (written > 0 && chars[written - 1] != ' ')
                            chars[written++] = ' ';
                        if (validPair) i++;
                    }
                    else
                    {
                        chars[written++] = c;
                        chars[written++] = name[i + 1];
                        i++;
                    }
                }
                else if (c == '<') chars[written++] = '‹';
                else if (c == '>') chars[written++] = '›';
                else if (char.IsControl(c) || char.IsWhiteSpace(c) ||
                         char.IsLowSurrogate(c) ||
                         IsInvisibleSpoofCodePoint(c) ||
                         IsNonVisibleCategory(
                             char.GetUnicodeCategory(name, i), c))
                {
                    if (written > 0 && chars[written - 1] != ' ')
                        chars[written++] = ' ';
                }
                else chars[written++] = c;
            }
            if (written > 0 && chars[written - 1] == ' ') written--;
            return new string(chars, 0, written);
        }

        // ------------------------------------------------------------------
        // Apresentação (referência: linhas escuras com fade à direita)
        // ------------------------------------------------------------------

        // pinned=true só no modo demo (-hudDemo, captura): a notificação mantém
        // o alfa próprio cheio, sem fade-out, enquanto o modo estiver ativo
        // (o alfa efetivo ainda multiplica raiz/personalização — no menu a
        // raiz do HudBootstrap está em 0 e nada do HUD aparece).
        private void AddEntry(string richText, bool pinned = false)
        {
            if (m_Container == null) return;
            // Ajusta o texto ANTES de mexer no pool: se a medição lançar,
            // nenhuma linha some do pool nem a mais antiga é soltada à toa
            // (antes a linha obtida vazava fora das duas listas e, após 4
            // falhas, o feed morria com o pool "cheio" de linhas perdidas).
            string fittedText = FitToRow(richText);

            // Teto de ativas não-fixas = tamanho do pool: em rajada (>4
            // eliminações dentro da janela de fade), a mais antiga — já
            // empurrada para fora, sobreposta à 3ª linha e em fade rápido —
            // volta ao pool na hora em vez de uma 5ª linha ser CRIADA e
            // destruída ao expirar. Com o pré-aquecimento do Init, ativas +
            // pool nunca passam de MaxPooledEntries: zero criação/destruição
            // por eliminação, inclusive em rajada. Fixas do demo não contam
            // nem são soltadas.
            if (!pinned)
            {
                for (;;)
                {
                    int active = 0;
                    int oldest = -1;
                    for (int i = 0; i < m_Entries.Count; i++)
                    {
                        if (m_Entries[i].Pinned) continue;
                        active++;
                        oldest = i;
                    }
                    if (active < MaxPooledEntries || oldest < 0) break;
                    ReleaseEntry(m_Entries[oldest]);
                    m_Entries.RemoveAt(oldest);
                }
            }

            Entry entry = ObtainEntry();
            // Pool no teto (4 vivas, nenhuma livre): não cria linha nova.
            // Não deve acontecer no fluxo normal (o teto de ativas acima
            // solta a mais antiga antes; demo usa 3 das 4) — é a rede de
            // segurança do teto duro. O log do PostElimination sai igual.
            if (entry == null) return;
            try
            {
                entry.Age = pinned ? FadeInSeconds : 0f;
                entry.Pinned = pinned;
                entry.TargetY = 0f;
                // Demo nasce em alfa próprio cheio (captura determinística em
                // partida); real faz fade-in.
                entry.Group.alpha = pinned ? 1f : 0f;
                entry.Label.text = fittedText;
            }
            catch
            {
                // Componente morto entre Obtain e o texto: devolve a
                // linha (ReleaseEntry descarta a morta e acerta a conta
                // de vivas) em vez de vazar o slot fora das duas listas
                // — 4 falhas dessas matavam o feed em rajada.
                ReleaseEntry(entry);
                throw;
            }
            m_Entries.Insert(0, entry);

            // Máx. 3 simultâneas: a mais antiga é empurrada para fora com fade bem
            // rápido (0,25s), sem virar uma 4ª linha visível na tela.
            // Notificações fixas do modo demo nunca são empurradas.
            for (int i = MaxEntries; i < m_Entries.Count; i++)
            {
                if (m_Entries[i].Pinned) continue;
                float pushedOutAge = HoldSeconds + FadeOutSeconds - 0.25f;
                if (m_Entries[i].Age < pushedOutAge) m_Entries[i].Age = pushedOutAge;
            }
            LayoutTargets();
        }

        /// <summary>Linha do pool já resetada p/ nascer no topo; linha nova
        /// só p/ repor morta descartada, sem passar de MaxPooledEntries (4)
        /// vivas; null com o pool no teto e nenhuma livre.</summary>
        private Entry ObtainEntry()
        {
            while (m_EntryPool.Count > 0)
            {
                int last = m_EntryPool.Count - 1;
                Entry pooled = m_EntryPool[last];
                m_EntryPool.RemoveAt(last);
                pooled.InPool = false;
                try
                {
                    // Hierarquia destruída por fora (troca de cena/HUD),
                    // componente morto ou container reparentado p/ dentro
                    // da própria linha (SetParent criaria ciclo e
                    // lançaria): descarta e tenta a próxima; nunca reusa
                    // objeto morto nem vaza o slot fora das listas.
                    if (pooled.Rect == null || pooled.Group == null ||
                        pooled.Label == null ||
                        m_Container.IsChildOf(pooled.Rect))
                    {
                        DiscardEntry(pooled);
                        continue;
                    }
                    if (pooled.Rect.parent != m_Container)
                        pooled.Rect.SetParent(m_Container, false);
                    // Linha nova nascia como último filho (por cima das
                    // antigas); a reusada precisa voltar p/ o fim p/ manter
                    // a mesma ordem de desenho.
                    pooled.Rect.SetAsLastSibling();
                    pooled.Rect.offsetMin = new Vector2(-14f, -RowHeight);
                    pooled.Rect.offsetMax = new Vector2(0f, 0f);
                    pooled.Group.blocksRaycasts = false;
                    pooled.Group.interactable = false;
                    pooled.Rect.gameObject.SetActive(true);
                    // Callback do SetActive pode ter destruído a linha:
                    // reconfere antes de entregar (AddEntry dereferenciaria
                    // componente morto e vazaria o slot).
                    if (pooled.Rect == null || pooled.Group == null ||
                        pooled.Label == null)
                    {
                        DiscardEntry(pooled);
                        continue;
                    }
                    return pooled;
                }
                catch
                {
                    // Reset lançando (hierarquia morta no meio): descarta
                    // esta e tenta a próxima/reposição, sem propagar p/
                    // o PostElimination nem perder a conta de vivas.
                    DiscardEntry(pooled);
                }
            }
            if (m_LiveEntries >= MaxPooledEntries) return null;
            try
            {
                return CreateEntry();
            }
            catch
            {
                // Reposição de linha morta falhou: sem linha visual
                // nesta eliminação, mas o log de ids sai igual e o
                // teto/conta ficam íntegros p/ a próxima (CreateEntry
                // já destruiu o órfão parcial). Pré-aquecimento do Init
                // chama CreateEntry direto e continua propagando p/ o
                // rollback do módulo.
                return null;
            }
        }

        /// <summary>Descarta linha morta/inutilizável uma única vez:
        /// marca terminal, desativa antes do Destroy adiado (não fica
        /// visível até o fim do frame ao lado da reposição) e só então
        /// sai da conta de vivas — teto de 4 nunca é furado por
        /// decremento duplo nem por órfão fora da conta.</summary>
        private void DiscardEntry(Entry entry)
        {
            if (entry == null || entry.InPool) return;
            entry.InPool = true;
            entry.Pinned = false;
            try
            {
                if (entry.Rect != null)
                    entry.Rect.gameObject.SetActive(false);
            }
            finally
            {
                try
                {
                    if (entry.Rect != null)
                        Destroy(entry.Rect.gameObject);
                }
                finally
                {
                    if (m_LiveEntries > 0) m_LiveEntries--;
                }
            }
        }

        private Entry CreateEntry()
        {
            RectTransform row = null;
            try
            {
                row = HudTheme.Rect(m_Container, "KillEntry",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(-14f, -RowHeight), new Vector2(0f, 0f));
                var group = row.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.interactable = false;

                // Fundo escuro semitransparente com fade gradual na extremidade direita.
                HudTheme.AddImage(row, KillFeedSprites.RowBackground, Color.white);

                // Ícone de mira no início da linha.
                var icon = HudTheme.RectAt(row, "CrosshairIcon",
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(18f, 18f), new Vector2(11f, 0f));
                HudTheme.AddImage(icon, KillFeedSprites.Crosshair, HudTheme.TextWhite);

                // Nomes em branco, "eliminou" em vermelho (rich text). Tamanho/peso
                // medidos contra a referência (ver FontSize): Normal, sem negrito.
                var textRect = HudTheme.Rect(row, "Text",
                    Vector2.zero, Vector2.one, new Vector2(38f, 0f), new Vector2(-6f, 0f));
                Text text = HudTheme.AddText(textRect, string.Empty, FontSize,
                    TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);
                text.supportRichText = true;
                // Rede de segurança (ex.: proporção muda com a entrada já na tela):
                // quebra e corta na altura da linha em vez de vazar. No caminho
                // normal FitToRow já garante uma linha só, com reticências.
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Truncate;

                var entry = new Entry { Rect = row, Group = group, Label = text };
                // Só conta como viva depois de pronta: falha no meio não
                // infla m_LiveEntries (o teto travaria o pool p/ sempre) nem
                // deixa linha órfã com fundo/ícone congelada no container.
                m_LiveEntries++;
                return entry;
            }
            catch
            {
                if (row != null) Destroy(row.gameObject);
                throw;
            }
        }

        /// <summary>Entrada expirada/removida volta p/ o pool (inativa,
        /// sem texto) em vez de ser destruída; acima do teto do pool —
        /// rajada — destrói como antes. Morta por fora só sai da conta
        /// de vivas (senão o teto travaria o pool p/ sempre).</summary>
        private void ReleaseEntry(Entry entry)
        {
            if (entry == null || entry.InPool) return;
            // Morta (total ou só Group/Label) ou pool cheio: descarte
            // terminal idempotente — antes estes caminhos decrementavam
            // m_LiveEntries a cada release repetido e a conta negativa
            // furava o teto de 4 linhas vivas.
            if (entry.Rect == null || entry.Group == null ||
                entry.Label == null ||
                m_EntryPool.Count >= MaxPooledEntries)
            {
                DiscardEntry(entry);
                return;
            }
            entry.Pinned = false;
            // Marca antes de desativar (release reentrante é no-op),
            // mas só entra na lista do pool por último: callback do
            // SetActive não obtém a linha meio-limpa/com texto velho,
            // e falha na limpeza não vaza o slot (finally guarda).
            entry.InPool = true;
            try
            {
                entry.Rect.gameObject.SetActive(false);
                // Solta a string da mensagem (nomes) enquanto está no pool.
                if (entry.Label != null) entry.Label.text = string.Empty;
                if (entry.Group != null) entry.Group.alpha = 0f;
            }
            finally
            {
                if (m_EntryPool.Count < MaxPooledEntries)
                    m_EntryPool.Add(entry);
                else
                {
                    // Pool encheu num callback: desmarca p/ o descarte
                    // terminal realmente destruir e acertar a conta.
                    entry.InPool = false;
                    DiscardEntry(entry);
                }
            }
        }

        // ------------------------------------------------------------------
        // Nomes longos: reticências em vez de corte seco
        // ------------------------------------------------------------------
        // Sem isto, "NomeGigante... eliminou OutroNomeGigante..." quebrava em
        // 2 linhas (2×~19px) numa linha de 30px: a segunda linha era cortada
        // pelo Truncate e a vítima sumia sem reticências. Aqui medimos o texto
        // na fonte real e, se não couber numa linha, truncamos os NOMES com
        // "..." repartindo o espaço: cada nome tem direito a metade do
        // orçamento e a sobra de um nome curto vai para o longo. O verbo
        // ("eliminou"/"se eliminou"/"foi eliminado") nunca é truncado.
        // Largura útil do texto = largura do container − 38 (ícone) − 6
        // (respiro direito) − 4 (margem p/ arredondamento da medição).
        // Fase 3: container fixo de 340 px em qualquer proporção, então o
        // texto útil é sempre 292 px (~14 caracteres por nome antes de
        // truncar; antes variava 275–367 com a proporção). Como a medição é
        // em unidades locais do container, escala de personalização não
        // afeta o ajuste.

        private const string Ellipsis = "...";

        private string FitToRow(string richText)
        {
            if (string.IsNullOrEmpty(richText)) return richText;

            float rowWidth = m_Container != null ? m_Container.rect.width : 0f;
            // Antes do primeiro layout (ex.: demo no Init) a largura pode vir
            // zerada: usa a largura fixa do container (fase 3). Entradas
            // reais chegam com o HUD já assentado e medem a verdadeira.
            if (rowWidth < 120f) rowWidth = KillFeedModule.FeedWidthPx;
            float available = rowWidth - 38f - 6f - 4f;

            // Formatos gerados aqui dentro (nomes já sanitizados, sem "<"):
            // "{X} <color=..>eliminou</color> {Y}" ou "{Y} <color=..>se eliminou</color>".
            int tagStart = richText.IndexOf(" <color=", StringComparison.Ordinal);
            if (tagStart < 0) return richText;
            int verbStart = richText.IndexOf('>', tagStart) + 1;
            int verbEnd = richText.IndexOf("</color>", verbStart, StringComparison.Ordinal);
            if (verbStart <= 0 || verbEnd < 0) return richText;

            // Medição por faixas (índices), sem Substring: no caminho
            // comum — nomes cabem — nenhuma string nova é criada aqui;
            // antes eram 4-5 substrings + verbo com espaços por entrada,
            // mesmo quando nada precisava truncar.
            int restStart = verbEnd + "</color>".Length;
            bool hasSecond = richText.Length - restStart > 1 &&
                             richText[restStart] == ' ';
            int secondStart = restStart + 1;
            int secondLength = hasSecond ? richText.Length - secondStart : 0;

            // Fonte builtin ausente (strip): sem medição, a mensagem sai
            // como está (o Wrap/Truncate do Text é a rede de segurança)
            // em vez de lançar e perder a entrada + o log feed_post.
            Font font = HudTheme.Font;
            if (font == null) return richText;
            // Glifos da mensagem inteira de uma vez; as faixas abaixo só
            // somam avanços (MeasureRange não pede textura de novo).
            font.RequestCharactersInTexture(richText, FontSize,
                FontStyle.Normal);
            float spaceWidth = MeasureRange(richText, tagStart, 1);
            float verbWidth = spaceWidth +
                MeasureRange(richText, verbStart, verbEnd - verbStart) +
                (hasSecond ? spaceWidth : 0f);
            float budget = available - verbWidth;
            if (budget < 40f) return richText; // estreito demais p/ truncar com sentido

            float firstWidth = MeasureRange(richText, 0, tagStart);
            float secondWidth = hasSecond
                ? MeasureRange(richText, secondStart, secondLength)
                : 0f;
            if (firstWidth + secondWidth <= budget) return richText;

            float firstAlloc;
            float secondAlloc;
            if (!hasSecond)
            {
                firstAlloc = budget;
                secondAlloc = 0f;
            }
            else
            {
                firstAlloc = Mathf.Min(firstWidth, budget * 0.5f);
                secondAlloc = budget - firstAlloc;
                if (secondWidth < secondAlloc) firstAlloc = budget - secondWidth;
            }

            string middle = richText.Substring(tagStart, restStart - tagStart);
            if (!hasSecond)
                return string.Concat(
                    TruncateName(richText, 0, tagStart, firstAlloc), middle);
            return string.Concat(
                TruncateName(richText, 0, tagStart, firstAlloc), middle, " ",
                TruncateName(richText, secondStart, secondLength, secondAlloc));
        }

        /// <summary>Nome (faixa de <paramref name="source"/>) truncado com
        /// reticências p/ caber em <paramref name="alloc"/>. Pressupõe os
        /// glifos de <paramref name="source"/> já pedidos à fonte
        /// (FitToRow pede a mensagem inteira antes).</summary>
        private static string TruncateName(string source, int start,
            int length, float alloc)
        {
            if (MeasureRange(source, start, length) <= alloc)
                return source.Substring(start, length);
            // Nome absurdamente longo: teto de 64 caracteres (já estouram
            // qualquer orçamento), como antes.
            int limit = Mathf.Min(length, 64);
            float ellipsisWidth = EllipsisWidth;
            // Maior prefixo que cabe com as reticências, por busca
            // binária (largura do prefixo é não-decrescente): o laço
            // antigo alocava uma string por caractere removido.
            int lo = 0;
            int hi = limit;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (MeasureRange(source, start, mid) + ellipsisWidth <= alloc)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            // Não deixa metade de um par surrogate pendurada.
            if (lo > 0 && char.IsHighSurrogate(source[start + lo - 1])) lo--;
            return string.Concat(source.Substring(start, lo), Ellipsis);
        }

        // Largura das reticências medida uma vez (fonte/tamanho fixos da
        // linha): cada truncamento pedia os glifos à textura de novo.
        // Zero = ainda não medido (ou fonte ausente: tenta de novo na
        // próxima, sem cachear o zero da fonte que faltava).
        private static float s_EllipsisWidth;
        private static float EllipsisWidth
        {
            get
            {
                if (s_EllipsisWidth <= 0f)
                    s_EllipsisWidth = MeasureText(Ellipsis);
                return s_EllipsisWidth;
            }
        }

        /// <summary>Largura do texto na fonte/tamanho da linha, em px de canvas.</summary>
        private static float MeasureText(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            Font font = HudTheme.Font;
            if (font == null) return 0f;
            font.RequestCharactersInTexture(text, FontSize,
                FontStyle.Normal);
            return MeasureRange(text, 0, text.Length);
        }

        /// <summary>Largura de uma faixa do texto, sem alocar substring.
        /// Pressupõe glifos já pedidos via RequestCharactersInTexture.</summary>
        private static float MeasureRange(string text, int start, int length)
        {
            Font font = HudTheme.Font;
            if (font == null) return 0f;
            float width = 0f;
            for (int i = 0; i < length; i++)
            {
                CharacterInfo info;
                width += font.GetCharacterInfo(text[start + i], out info, FontSize)
                    ? info.advance
                    : FontSize * 0.5f;
            }
            return width;
        }

        private void LayoutTargets()
        {
            for (int i = 0; i < m_Entries.Count; i++)
                m_Entries[i].TargetY = -Mathf.Min(i, MaxEntries - 1) * (RowHeight + RowGap);
        }

        private void AnimateEntries()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = m_Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = m_Entries[i];
                // Morta total ou parcial (Group/Label destruídos com o
                // Rect vivo): antes só o Rect era checado e o acesso ao
                // Group lançava todo frame, prendendo o slot do pool.
                // DiscardEntry é terminal/idempotente e acerta a conta
                // uma vez só; LayoutTargets recoloca as restantes.
                if (entry.Rect == null || entry.Group == null ||
                    entry.Label == null)
                {
                    m_Entries.RemoveAt(i);
                    DiscardEntry(entry);
                    LayoutTargets();
                    continue;
                }

                entry.Age += dt;
                // Modo demo (-hudDemo, só captura): a idade trava no fim do
                // fade-in, então a notificação fica em alfa próprio cheio, sem
                // fade-out e sem expirar, enquanto o modo estiver ativo (no
                // menu o alfa da raiz do HUD é 0: ela só permanece, não aparece).
                if (entry.Pinned && entry.Age > FadeInSeconds)
                    entry.Age = FadeInSeconds;
                if (entry.Age >= HoldSeconds + FadeOutSeconds)
                {
                    ReleaseEntry(entry);
                    m_Entries.RemoveAt(i);
                    LayoutTargets();
                    continue;
                }

                float alpha;
                if (entry.Age < FadeInSeconds)
                    alpha = entry.Age / FadeInSeconds;
                else if (entry.Age > HoldSeconds)
                    alpha = 1f - (entry.Age - HoldSeconds) / FadeOutSeconds;
                else
                    alpha = 1f;
                float clampedAlpha = Mathf.Clamp01(alpha);
                if (!Mathf.Approximately(entry.Group.alpha, clampedAlpha))
                    entry.Group.alpha = clampedAlpha;

                // Desliza para a posição da fila (nova entra no topo, antigas descem)
                // e entra levemente da esquerda, como um feed discreto.
                Vector2 offsetMin = entry.Rect.offsetMin;
                Vector2 offsetMax = entry.Rect.offsetMax;
                float slide = 1f - Mathf.Clamp01(entry.Age / FadeInSeconds);
                float targetLeft = -14f * slide;
                float k = 1f - Mathf.Exp(-14f * dt);
                offsetMin.x = Mathf.Lerp(offsetMin.x, targetLeft, k);
                offsetMin.y = Mathf.Lerp(offsetMin.y, entry.TargetY - RowHeight, k);
                offsetMax.y = Mathf.Lerp(offsetMax.y, entry.TargetY, k);
                // PERFORMANCE: lerp assintótico nunca chega ao alvo e
                // escrever offset todo frame sujava o Canvas inteiro
                // durante todo o tempo de exibição da entrada. Snap +
                // guarda de epsilon: assentado, nada é escrito.
                if (Mathf.Abs(offsetMin.x - targetLeft) < 0.05f)
                    offsetMin.x = targetLeft;
                if (Mathf.Abs(offsetMin.y - (entry.TargetY - RowHeight)) < 0.05f)
                    offsetMin.y = entry.TargetY - RowHeight;
                if (Mathf.Abs(offsetMax.y - entry.TargetY) < 0.05f)
                    offsetMax.y = entry.TargetY;
                if (entry.Rect.offsetMin != offsetMin)
                    entry.Rect.offsetMin = offsetMin;
                if (entry.Rect.offsetMax != offsetMax)
                    entry.Rect.offsetMax = offsetMax;
            }
        }
    }

    /// <summary>Sprites procedurais do kill feed (sem assets externos, sem neon/brilho).</summary>
    internal static class KillFeedSprites
    {
        // Cor do fundo calibrada por MEDIÇÃO de pixel (referência × captura de
        // integração 4), não pelo alfa nominal — projeto em Linear color space:
        // o blend acontece em linear e a saída é codificada em sRGB, então alfa
        // 0,38 sobre fundo quase preto escurece só ~18% no pixel final.
        // Medido na zona sólida da pílula (mediana, faixa superior da linha,
        // sem texto): referência fundo (42,66,105) sobre céu (47,83,143) —
        // razões por canal R 0,89 / G 0,80 / B 0,73, ou seja o azul é suprimido
        // bem mais que o vermelho (fundo cinza-azulado dessaturado, não preto
        // azulado); captura 4 com HudTheme.Panel (0,04/0,06/0,09, alfa 0,38
        // gravados na textura) rendeu (37,61,97) sobre cenário (46,75,117) —
        // razões ~0,81 uniformes, ΔB de só −20 contra −38 da referência:
        // pílula quase sem fundo. Resolvendo out=(1−a)·bg+a·F em linear para
        // casar os canais da referência, F precisa ser um cinza-azulado
        // (~33,41,46 em sRGB) e o alfa nominal sobe para 0,58 — o número passa
        // da faixa de 25–40% do brief, mas o RESULTADO renderizado é o da
        // referência: previsão (40,63,101) sobre o céu dela (2–4/255 mais
        // escuro, compensando o cenário mais escuro da captura) e (39,58,85)
        // sobre o fundo da captura 4 (ΔB −32). Continua translúcido: sobre um
        // fundo claro (190,205,225) prevê (130,142,156), cenário bem visível.
        // Atenção: estes RGB vão para a textura via SetPixels (byte =
        // componente×255, amostrado sRGB→linear), então são valores
        // codificados em sRGB, não lineares como um tint de Image.
        private static readonly Color RowBackgroundColor =
            new Color(0.13f, 0.16f, 0.18f, 0.58f);

        private static Sprite s_RowBackground;
        /// <summary>
        /// Fundo da linha: escuro semitransparente (ver RowBackgroundColor —
        /// calibrado por medição contra a referência em Linear color space),
        /// cantos esquerdos levemente arredondados e alfa caindo até zero
        /// na direita.
        /// </summary>
        public static Sprite RowBackground
        {
            get
            {
                if (s_RowBackground != null) return s_RowBackground;
                const int w = 256, h = 32;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var px = new Color[w * h];
                Color baseColor = RowBackgroundColor;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    // Sólido até ~55% da largura, depois fade suave até sumir na direita.
                    // NÃO usar Mathf.SmoothStep(0.55f, 1f, u) aqui: no Unity ele
                    // interpola ENTRE 0,55 e 1,0 (não é o smoothstep(edge0,edge1,x)
                    // do GLSL), então o fade já nascia em 0,45 na esquerda e o alfa
                    // efetivo caía para ~0,10–0,13 — fundo invisível na captura de
                    // integração. O smoothstep correto é sobre t normalizado:
                    float t = Mathf.Clamp01((u - 0.55f) / 0.45f);
                    float fade = 1f - t * t * (3f - 2f * t);
                    // Cantos arredondados só do lado esquerdo (raio ~7px na textura).
                    float corner = LeftCornerAlpha(x + 0.5f, y + 0.5f, h, 7f);
                    Color c = baseColor;
                    c.a = baseColor.a * fade * corner;
                    px[y * w + x] = c;
                }
                tex.SetPixels(px);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                s_RowBackground = Sprite.Create(tex, new Rect(0, 0, w, h),
                    new Vector2(0.5f, 0.5f), 100f);
                return s_RowBackground;
            }
        }

        private static float LeftCornerAlpha(float x, float y, int height, float radius)
        {
            float cy = Mathf.Clamp(y, radius, height - radius);
            if (x >= radius || Mathf.Approximately(y, cy)) return 1f;
            float dx = radius - x;
            float dy = y - cy;
            float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
            return Mathf.Clamp01(0.5f - d);
        }

        private static Sprite s_Crosshair;
        /// <summary>Ícone de mira: anel fino + 4 traços + ponto central, branco.</summary>
        public static Sprite Crosshair
        {
            get
            {
                if (s_Crosshair != null) return s_Crosshair;
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                float c = size / 2f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c;
                    float dy = y + 0.5f - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    // Anel (raio 17, espessura ~3)
                    a = Mathf.Max(a, Mathf.Clamp01(2f - Mathf.Abs(dist - 17f)));
                    // Traços cardinais do anel para fora (até raio 27, espessura ~3)
                    bool onAxis = Mathf.Abs(dx) < 1.6f || Mathf.Abs(dy) < 1.6f;
                    if (onAxis && dist > 15f && dist < 27f)
                        a = Mathf.Max(a, Mathf.Clamp01(27.5f - dist));
                    // Ponto central
                    a = Mathf.Max(a, Mathf.Clamp01(3.5f - dist));
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
                tex.SetPixels(px);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                s_Crosshair = Sprite.Create(tex, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f), 100f);
                return s_Crosshair;
            }
        }
    }
}
