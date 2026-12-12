using System;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.Hitmarker
{
    /// <summary>
    /// Hitmarker (X na mira + tick) alimentado SÓ por dados que o template
    /// já sincroniza — nenhum patch no template, nada de arma/esqueleto/
    /// animações:
    ///
    /// FONTE DO ACERTO. O hook local ideal seria
    /// ShootingContext.OnTargetHit (HitscanShooting/ShotgunShooting/
    /// ExplosiveEffect já o invocam), mas ele está DESLIGADO:
    /// ModularWeapon.HandleFiringMechanismShot faz
    /// "m_ShootingContext.OnTargetHit = null" a cada tiro, e não há
    /// evento público equivalente. Ligá-lo exigiria mexer na arma (fora
    /// do escopo). Em vez disso ouvimos a confirmação autoritativa que
    /// já chega a todos os clientes: a NetworkList de stats de cada
    /// jogador (CoreStatsHandler.m_RuntimeStats, leitura p/ todos; campo
    /// privado lido por reflexão com fallback seguro, mesmo padrão do
    /// KillFeedView). Quando a vida de OUTRO jogador cai com
    /// SourceType=Damage e SourcePlayerId = nosso clientId, foi um
    /// acerto nosso confirmado pelo servidor — X + tick na hora.
    ///   - Host: o dano é aplicado localmente e o evento dispara no
    ///     mesmo frame do acerto. Cliente: dispara quando a replicação
    ///     volta (latência de rede), em troca de nunca mostrar acerto
    ///     falso (tiro que o servidor não confirmou não gera X).
    ///   - Escopeta: cada pellet que acerta gera seu evento; o X só
    ///     reinicia a animação e o tick tem throttle — sem spam.
    ///   - Alvos sem stats (caixas/objetos físicos, alvo de treino) não
    ///     geram hitmarker: não há dano replicado para confirmar. É a
    ///     limitação conhecida desta rota sem patch.
    ///
    /// HEADSHOT / KILL (só quando os dados permitem, sem inventar):
    ///   - Kill: o mesmo evento traz a vida zerada (CurrentValue &lt;= 0)
    ///     com fonte = nós → X vermelho, maior, ~0,45 s, tick mais grave.
    ///   - Headshot: o template não sincroniza o ponto do impacto; o que
    ///     ele sincroniza é o dano final. O ShooterHitProcessor dobra o
    ///     dano quando hitPoint.y &gt; posição.y + 1,5 (headshotMultiplier
    ///     2,0). Então, com arma hitscan equipada, dano ≈ 2× o
    ///     weaponDamage base só pode ser headshot → X amarelo, maior
    ///     (1,18×) e um pouco mais longo (~0,30 s) que o comum, tick mais
    ///     agudo — distinto também sem depender só da cor. Fora dessa
    ///     janela (escopeta por pellet, explosivo com
    ///     falloff, colete reduzindo p/ 1,4×, golpe letal clampado em 0,
    ///     troca de arma entre tiro e replicação) cai no X branco comum:
    ///     falso-negativo seguro, nunca falso-positivo.
    ///
    /// TICK. Reaproveita os clips TargetHit do template via
    /// SoundDef_TargetHit (5 clips, pitch já randomizado p/ cima no
    /// asset). O asset não está em Resources nem é exposto ao HUD, mas é
    /// referenciado nas cenas Shooter pelos PhysicsObjectHitProcessor;
    /// localizamos a instância carregada lendo o campo privado
    /// soundDefTargetHit desses componentes (reflexão, cache, retry no
    /// poll até achar). Toca AttachedTo(jogador local) p/ não sofrer a
    /// atenuação espacial do asset (spatialBlend 1, alcance 40) — tick
    /// de interface, sempre audível igual. Sem o asset na cena, o X
    /// funciona e o tick simplesmente não toca (sem erro).
    ///
    /// PATCH MÍNIMO OPCIONAL (NÃO aplicado — só se o Fabio autorizar
    /// mexer na arma um dia): em ModularWeapon, trocar
    /// "m_ShootingContext.OnTargetHit = null;" por uma atribuição que
    /// repasse p/ um evento estático público quando IsOwner, e o HUD
    /// assina esse evento. Ganhos: X instantâneo também no cliente e em
    /// alvos sem stats, headshot pelo hitPoint real. Custo: tocar no
    /// template/arma, que esta frente não faz.
    ///
    /// DESCOBERTA (performance). Mesmo throttle do KillFeedView: mudança
    /// em SpawnedObjectsList.Count (projéteis spawnam/despawnam até
    /// 1×/frame) não varre mais a cena na hora — passa por gate de
    /// 0,25 s leading+trailing (pedido dentro da janela fica pendente e
    /// roda quando o gate abre, nunca é descartado), então no caminho
    /// spawn/poll a varredura (FindObjectsByType) roda no máximo 4×/s.
    /// Init e entrada na partida ignoram o gate (descoberta imediata:
    /// quem já está na partida é assinado antes dos primeiros tiros;
    /// assinatura tardia não gera hitmarker fantasma, pois OnListChanged
    /// só dispara p/ mudanças futuras, sem replay do estado atual).
    /// Sair da partida limpa o pedido pendente junto com as assinaturas.
    /// Tradeoff aceito (igual ao KillFeed): jogador que entra durante
    /// spam de projéteis é assinado até 0,25 s depois — um acerto nosso
    /// nele dentro dessa janela não gera X.
    ///   - O poll de 0,5 s NÃO foi desligado com Netcode ativo
    ///     (diferença p/ o KillFeed): aqui a assinatura exige
    ///     CoreStatsHandler presente e m_RuntimeStats != null, e
    ///     DiscoverPlayers pula quem ainda não está pronto contando com
    ///     o poll p/ tentar de novo (ver lá) — essa prontidão não muda
    ///     SpawnedObjectsList.Count. A contagem também não enxerga
    ///     spawn+despawn que se cancelam entre dois frames (ex.: jogador
    ///     entra no mesmo frame em que um projétil despawna). Sem prova
    ///     de equivalência entre contagem e prontidão, o poll fica; ele
    ///     também passa pelo gate, então não fura o teto de 4
    ///     varreduras/s (o retry atrasa no máximo 0,25 s a mais).
    ///
    /// POOL / IDEMPOTÊNCIA. As assinaturas (Watched) vêm de um pool com
    /// teto: o delegate de cada slot é criado 1× na vida do slot e
    /// entrar/sair/respawnar não aloca Watched nem closure em regime.
    /// Subscribe/Unsubscribe são idempotentes (flag Subscribed): repetir
    /// descoberta, sair e destruir em qualquer ordem nunca duplica o
    /// "+=" (evento C# duplicaria a invocação) nem o "-=". Se a
    /// NetworkList de um jogador já assinado for trocada, a assinatura
    /// migra p/ a lista atual na varredura seguinte, sem linha nova de
    /// subscribe no log. Por acerto não há alocação nossa: Show só
    /// escreve campos, o tick reaproveita override por Kind e é
    /// limitado pelo throttle, e a animação não reescreve alpha/escala
    /// iguais (escrita suja o canvas).
    ///
    /// MORTE / MENU / HIP-ADS. Hip e ADS usam o MESMO caminho e o mesmo
    /// centro (retículo único do template): nenhum ramo por mira, então
    /// acerto confirmado mostra igual mirando ou não. Sem fantasma:
    /// acerto que só replica depois da morte do jogador local (ou já no
    /// menu, entre o despawn e o próximo Update) não mostra X nem tick;
    /// X ativo some no frame em que a morte é observada — inclusive
    /// morte+respawn/sessão trocada entre frames, via
    /// HudLocalPlayer.Generation carimbada no Show — e na saída p/ o
    /// menu. Vítima despawnada/não-spawnada (objeto poolado) também não
    /// gera X: a assinatura sai na varredura e o handler barra evento
    /// tardio dela. Tradeoff: kill-trade cuja replicação chega depois
    /// da nossa morte não mostra o X vermelho (é o preço de nunca
    /// desenhar sobre a tela de morte/menu).
    ///
    /// VISUAL. 4 traços diagonais (16×3,5 px de referência) com vão de
    /// ~11 px do centro — o centro fica livre p/ a mira única do
    /// template. Sombra escura fina p/ ler sobre fundo claro. Pop de
    /// escala 1,25→1, hold curto e fade-out; tudo em tempo real
    /// (unscaled) p/ não travar com timeScale. Sem raycast, fora do
    /// catálogo de personalização (mira não é editável/movível).
    /// </summary>
    public sealed class HitmarkerView : MonoBehaviour
    {
        private enum Kind { Normal = 0, Headshot = 1, Kill = 2 }

        // Geometria/tempos (px de referência 1672×941).
        private const float TickLengthPx = 16f;
        private const float TickThicknessPx = 3.5f;
        // Centro de cada traço a ±13 px na diagonal: a ponta interna fica
        // a ~10,4 px do centro (vão livre p/ o retículo do template).
        private const float TickOffsetPx = 13f;
        private const float HeadshotScale = 1.18f;
        private const float KillScale = 1.35f;
        private const float NormalSeconds = 0.22f;
        private const float HeadshotSeconds = 0.30f;
        private const float KillSeconds = 0.45f;
        private const float HoldFraction = 0.35f; // fração em alpha cheio
        private const float TickThrottleSeconds = 0.045f;
        private const float PollSeconds = 0.5f;
        // Gate da descoberta por spawn/despawn (mesmo do KillFeedView):
        // projéteis mudam a contagem de objetos spawnados até 1×/frame e
        // cada mudança varria a cena inteira (FindObjectsByType +
        // alocação). 0,25 s limita a varredura a 4×/s sem atrasar de
        // forma perceptível a assinatura de quem acabou de entrar.
        private const float DiscoverThrottleSeconds = 0.25f;
        // Janela do headshot inferido: dano/base em [1,8; 2,2] (o
        // multiplicador do template é 2,0; margem p/ float/clamp leve).
        private const float HeadshotRatioMin = 1.8f;
        private const float HeadshotRatioMax = 2.2f;

        private static readonly Color NormalColor = Color.white;
        private static readonly Color HeadshotColor = new Color(1f, 0.78f, 0.15f, 1f);
        private static readonly Color KillColor = new Color(0.95f, 0.22f, 0.22f, 1f);

        private RectTransform m_Container;
        private RectTransform m_SafeRoot;
        private CanvasGroup m_Group;
        private readonly Image[] m_Ticks = new Image[4];
        private bool m_Initialized;

        // Animação do X.
        private Kind m_Kind;
        private float m_Age = float.MaxValue;
        private float m_Duration;
        // Generation do jogador local carimbada no Show: morte, respawn
        // e troca de sessão/identidade avançam o token (inclusive entre
        // frames), e o Update esconde o X ativo se ele mudou — sem
        // depender de observar o instante sem jogador/morto.
        private int m_ShowGeneration;
        private float m_LastTickAt = -10f;
        // Cor já aplicada aos 4 traços (nascem NormalColor no Init):
        // acerto repetido do mesmo Kind não reescreve Image.color
        // (escrita suja o canvas mesmo com o mesmo valor).
        private Kind m_LastColorKind = Kind.Normal;
        // Última escala aplicada ao container: depois do pop (0,07 s) a
        // escala é constante até o fim do fade, e reescrevê-la a cada
        // frame sujava o canvas sem mudar nada. NaN = nada aplicado.
        private float m_LastAppliedScale = float.NaN;

        // Cache do caminho por acerto (EvaluateHit): WeaponController e
        // o HitscanShooting da arma equipada só são buscados via
        // GetComponent quando o jogador local ou a arma atual mudam
        // (comparação de identidade, sem alocação). CurrentWeapon e
        // GetWeaponData() continuam lidos a cada acerto — são leituras
        // de campo, e assim troca de arma e weaponDamage atualizado
        // valem na hora p/ a inferência de headshot. Controller ausente
        // não vira GetComponent por acerto: a nova tentativa é limitada
        // a 4×/s (componente que aparece depois é achado em até 0,25 s;
        // nesse intervalo o acerto só cai no X branco/kill, sem inferir).
        private const float ControllerLookupRetrySeconds = 0.25f;
        private GameObject m_CachedLocal;
        private WeaponController m_CachedController;
        private float m_NextControllerLookupAt;
        private ModularWeapon m_CachedWeapon;
        private bool m_CachedHitscan;
        // Transform do jogador local p/ o tick, cacheado pela identidade
        // do GameObject: sem chamada nativa .transform por acerto.
        private GameObject m_TickLocal;
        private Transform m_TickTransform;

        // Assinaturas nos stats dos outros jogadores. VictimId/State são
        // guardados na assinatura (só p/ o log [HKLOG]: sem nome, só id) e
        // o id é refrescado a cada descoberta pelo State guardado —
        // pareamento direto, sem busca, e sem id velho se o objeto for
        // reusado (pooling).
        //
        // POOL: Watched sai de m_WatchedPool e volta p/ ele ao
        // desassinar (teto WatchedPoolMax; acima disso o GC recolhe).
        // O Handler é criado 1× por slot, no construtor, capturando o
        // próprio slot — alugar/devolver não aloca objeto nem closure,
        // e o Owner (setado no aluguel, limpo na devolução) é quem
        // recebe o evento; evento tardio com o slot livre vira no-op.
        // Subscribe/Unsubscribe idempotentes via Subscribed: nenhum
        // caminho (descoberta repetida, leave + destroy, migração de
        // lista) duplica o "+=" — evento C# invocaria o handler 2× por
        // mudança — nem repete o "-=".
        private sealed class Watched
        {
            public HitmarkerView Owner;
            public CoreStatsHandler Stats;
            // GameObject do Stats, guardado na assinatura: o caminho por
            // acerto compara identidade sem chamada nativa .gameObject.
            public GameObject VictimObject;
            public CorePlayerState State;
            public ulong VictimId;
            public NetworkList<RuntimeStat> List;
            public readonly NetworkList<RuntimeStat>.OnListChangedDelegate Handler;
            public bool Subscribed;

            public Watched()
            {
                Handler = change =>
                {
                    var owner = Owner;
                    if (owner != null) owner.OnStatChanged(this, change);
                };
            }

            public void Subscribe()
            {
                if (Subscribed || List == null) return;
                List.OnListChanged += Handler;
                Subscribed = true;
            }

            public void Unsubscribe()
            {
                if (!Subscribed) return;
                // Flag antes do "-=": se ele lançar (lista já
                // descartada), o slot não fica "assinado" p/ sempre.
                Subscribed = false;
                if (List != null) List.OnListChanged -= Handler;
            }

            // Devolução ao pool: desassina e solta TODAS as referências
            // (slot livre não retém jogador/cena destruídos).
            public void Reset()
            {
                Unsubscribe();
                Owner = null;
                Stats = null;
                VictimObject = null;
                State = null;
                VictimId = 0;
                List = null;
            }
        }
        private const int WatchedPoolMax = 32;
        private readonly List<Watched> m_Watched = new List<Watched>(8);
        private readonly List<Watched> m_WatchedPool = new List<Watched>(8);

        private Watched RentWatched()
        {
            int count = m_WatchedPool.Count;
            if (count == 0) return new Watched();
            var watched = m_WatchedPool[count - 1];
            m_WatchedPool.RemoveAt(count - 1); // último: O(1), sem shift
            return watched;
        }

        private void ReturnWatched(Watched watched)
        {
            // Devolução dupla não pode pôr o mesmo slot 2× no pool
            // (seria alugado 2× e assinaria 2×) nem Resetar um slot já
            // realugado. Contains é O(teto) só na devolução (rara,
            // nunca por acerto/frame).
            if (m_WatchedPool.Contains(watched)) return;
            watched.Reset();
            if (m_WatchedPool.Count < WatchedPoolMax)
                m_WatchedPool.Add(watched);
        }
        private float m_NextPoll;
        private float m_LastDiscoverTime = float.NegativeInfinity;
        // Pedido de descoberta dentro da janela do throttle: roda assim
        // que o gate abre, mesmo se a contagem parar de mudar (trailing
        // edge — o pedido nunca é simplesmente descartado). O via do
        // PRIMEIRO pedido da janela é o que fica p/ o log (pedidos
        // seguintes na janela não trocam o via já pendente).
        private bool m_DiscoverPending;
        private HkVia m_PendingVia;
        private int m_LastSpawnedCount = -1;
        private bool m_HadLocalPlayer;

        // Log [HKLOG]: 1º suprimido de cada episódio de Show tem linha
        // própria (shown=0); os seguintes vão p/ o contador do hit_agg.
        // Contadores de filtro só alimentam o heartbeat verbose.
        private bool m_SuppressedLogged;
        private float m_NextHeartbeat;
        private int m_FilteredOther;
        private int m_FilteredType;

        // Tick (SoundDef_TargetHit localizado na cena; ver resumo).
        private SoundDef m_TargetHitDef;
        // Um SoundDefOverrideData reaproveitado por Kind (criado 1×
        // no Init, fora do caminho por acerto): sem alocação por
        // acerto. Não é um único compartilhado porque o emissor retém
        // a referência e lê VolumeScale durante a reprodução — mutar
        // p/ outro Kind
        // vazaria p/ o tick ainda tocando e apagaria a distinção
        // headshot/kill. Reuso dentro do mesmo Kind só reescreve os
        // mesmos valores (mesmo def + mesmo offset de pitch).
        private readonly SoundEmitter.SoundDefOverrideData[] m_TickOverrides =
            new SoundEmitter.SoundDefOverrideData[3];
        private bool m_TickSearchDone;
        private int m_TickSearchAttempts;
        private float m_NextTickSearch;

        // Compensação centro-da-tela × centro-da-área-segura.
        private Vector2 m_LastCenterOffset = new Vector2(float.NaN, float.NaN);

        public void Init(RectTransform container, RectTransform safeRoot)
        {
            if (m_Initialized) return;
            m_Initialized = true;
            m_Container = container;
            m_SafeRoot = safeRoot;
            m_Group = container.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;

            // 4 traços diagonais formando o X (NE, NW, SE, SW), cada um
            // rotacionado ao longo da sua diagonal.
            var signs = new[] { new Vector2(1f, 1f), new Vector2(-1f, 1f),
                                new Vector2(1f, -1f), new Vector2(-1f, -1f) };
            for (int i = 0; i < 4; i++)
            {
                var tick = HudTheme.RectAt(container, "Tick" + i,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(TickLengthPx, TickThicknessPx),
                    signs[i] * TickOffsetPx);
                tick.localEulerAngles = new Vector3(0f, 0f,
                    Mathf.Atan2(signs[i].y, signs[i].x) * Mathf.Rad2Deg);
                var img = tick.gameObject.AddComponent<Image>();
                img.color = NormalColor;
                img.raycastTarget = false;
                var shadow = tick.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
                shadow.effectDistance = new Vector2(1f, -1f);
                m_Ticks[i] = img;
            }

            // Overrides do tick criados aqui (1× por Kind), nunca no
            // caminho por acerto; PlayTick só reescreve os campos.
            for (int i = 0; i < m_TickOverrides.Length; i++)
                m_TickOverrides[i] = new SoundEmitter.SoundDefOverrideData();

            m_HadLocalPlayer = HudLocalPlayer.Object != null;
            // Bypass do throttle: descoberta imediata no Init (quem já
            // está na partida é assinado antes dos primeiros tiros).
            // Init já em partida conta como init E enter (epoch 1,
            // descoberta de entrada no epoch novo); no menu, epoch 0.
            if (m_HadLocalPlayer)
            {
                HkLog.BeginEnter(HkView.Hit);
                m_NextHeartbeat = Time.unscaledTime + 10f;
            }
            DiscoverPlayers(m_HadLocalPlayer ? HkVia.Enter : HkVia.Init);
            HkLog.Session(HkView.Hit, HkSessionState.Init, m_Watched.Count);
            if (m_HadLocalPlayer)
                HkLog.Session(HkView.Hit, HkSessionState.Enter, m_Watched.Count);
        }

        private void OnDestroy()
        {
            // Flush antes de soltar: hit_agg de saída não se perde, e
            // session leave não sai aqui (só na saída p/ o menu).
            if (m_Initialized) HkLog.FlushHitAgg(HkAggReason.Destroy);
            UnsubscribeAll(HkUnsubscribeReason.Destroy);
        }

        private void OnDisable()
        {
            // Sem Update não há fade: X congelado na tela (e tick de
            // acerto com a view desligada) é fantasma. Esconde já; o
            // handler também barra Show com a view inativa.
            if (m_Initialized) HideMarker();
        }

        private void Update()
        {
            if (!m_Initialized) return;
            bool hasLocalPlayer = HudLocalPlayer.Object != null;
            // Morte (observada ou via Generation: morte+respawn/sessão
            // entre frames) apaga o X ativo antes de animar/desenhar.
            // Só com X ativo: parado, o Update não lê vida nem token.
            if (hasLocalPlayer && m_Age < m_Duration
                && (HudLocalPlayer.Generation != m_ShowGeneration
                    || HudLocalPlayer.IsDead))
                HideMarker();
            CenterOnScreen();
            Animate();

            // Entrou/saiu da partida: sair solta as assinaturas, limpa o
            // pedido de descoberta pendente (e esconde o X); entrar refaz
            // a descoberta na hora.
            if (m_HadLocalPlayer && !hasLocalPlayer)
            {
                // Ordem do log: flush do hit_agg e unsubscribes no epoch
                // velho, session leave por último.
                HkLog.FlushHitAgg(HkAggReason.Leave);
                UnsubscribeAll(HkUnsubscribeReason.Leave);
                m_DiscoverPending = false;
                HideMarker();
                HkLog.Session(HkView.Hit, HkSessionState.Leave, 0);
            }
            if (!m_HadLocalPlayer && hasLocalPlayer)
            {
                // Epoch novo antes da descoberta; session enter depois,
                // com o watched final. Bypass do throttle: quem já está
                // na partida é assinado na hora, sem esperar o gate abrir.
                HkLog.BeginEnter(HkView.Hit);
                m_NextHeartbeat = Time.unscaledTime + 10f;
                DiscoverPlayers(HkVia.Enter);
                HkLog.Session(HkView.Hit, HkSessionState.Enter, m_Watched.Count);
                // Nova partida/cena: se o tick ainda não foi localizado,
                // tenta de novo nesta cena.
                if (m_TargetHitDef == null)
                {
                    m_TickSearchDone = false;
                    m_TickSearchAttempts = 0;
                    m_NextTickSearch = 0f;
                }
            }
            m_HadLocalPlayer = hasLocalPlayer;
            if (!hasLocalPlayer) return;

            // Descoberta quando algo spawna/despawna + poll leve de
            // segurança. A contagem é barata; a varredura completa passa
            // pelo throttle de 0,25 s (mesmo gate do KillFeedView),
            // porque projéteis mudam a contagem até 1×/frame e varrer a
            // cena a cada tiro era o custo dominante desta view.
            var nm = NetworkManager.Singleton;
            int spawnedCount = nm != null && nm.SpawnManager != null
                ? nm.SpawnManager.SpawnedObjectsList.Count
                : -1;

            // Log: fecha a janela de 1 s do hit_agg (1 comparação) e, só
            // no verbose, heartbeat de 10 s (só em partida: no menu o
            // Update já retornou e ausência de linha é o esperado).
            HkLog.TickHitWindow();
            if (HkLog.Verbose && Time.unscaledTime >= m_NextHeartbeat)
            {
                m_NextHeartbeat = Time.unscaledTime + 10f;
                HkLog.Heartbeat(HkView.Hit, m_Watched.Count, m_Watched.Count,
                    m_DiscoverPending ? 1 : 0, -1, spawnedCount,
                    m_FilteredOther, m_FilteredType);
            }

            if (spawnedCount != m_LastSpawnedCount)
            {
                m_LastSpawnedCount = spawnedCount;
                RequestDiscoverPlayers(HkVia.Count);
            }
            else if (m_DiscoverPending)
            {
                // Trailing edge: a contagem parou de mudar dentro da
                // janela, mas o pedido continua valendo — roda quando o
                // gate abre. Sem isto, quem entrou durante o spam de
                // projéteis ficaria sem assinatura até o próximo spawn
                // ou até o poll abaixo (0,5 s). O via executado é o do
                // primeiro pedido da janela (guardado no pendente), não
                // o desta re-tentativa.
                RequestDiscoverPlayers(m_PendingVia);
            }
            else if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollSeconds;
                // Poll MANTIDO mesmo com Netcode ativo (diferença p/ o
                // KillFeedView — ver resumo da classe): a assinatura
                // aqui exige stats/lista prontos, prontidão que não muda
                // a contagem de spawnados, e spawn+despawn podem se
                // cancelar entre frames. Passa pelo mesmo gate p/ não
                // furar o teto de 4 varreduras/s; o pedido pendente roda
                // no trailing edge, então o retry nunca se perde.
                RequestDiscoverPlayers(HkVia.Poll);
            }

            if (!m_TickSearchDone && Time.unscaledTime >= m_NextTickSearch)
            {
                m_NextTickSearch = Time.unscaledTime + PollSeconds;
                FindTargetHitDef();
            }
        }

        // ------------------------------------------------------------------
        // Posição: centro real da tela (onde está a mira do template),
        // compensando o deslocamento da área segura (notch assimétrico).
        // Só escreve quando muda (escrever suja o canvas).
        // ------------------------------------------------------------------
        private void CenterOnScreen()
        {
            if (m_Container == null || m_SafeRoot == null) return;
            if (Screen.width == 0 || Screen.height == 0) return;
            Rect sa = Screen.safeArea;
            var safeCenter = new Vector2(
                (sa.xMin + sa.xMax) * 0.5f / Screen.width,
                (sa.yMin + sa.yMax) * 0.5f / Screen.height);
            var safeSize = new Vector2(sa.width / Screen.width, sa.height / Screen.height);
            if (safeSize.x <= 0f || safeSize.y <= 0f) return;
            Vector2 rootSize = m_SafeRoot.rect.size;
            var offset = new Vector2(
                (0.5f - safeCenter.x) / safeSize.x * rootSize.x,
                (0.5f - safeCenter.y) / safeSize.y * rootSize.y);
            if (Mathf.Abs(offset.x - m_LastCenterOffset.x) < 0.5f
                && Mathf.Abs(offset.y - m_LastCenterOffset.y) < 0.5f)
                return;
            m_LastCenterOffset = offset;
            m_Container.anchoredPosition = offset;
        }

        private static float BaseScale(Kind kind)
        {
            return kind == Kind.Kill ? KillScale
                : kind == Kind.Headshot ? HeadshotScale : 1f;
        }

        // Apaga o X já (morte/menu/disable): estado limpo p/ o próximo
        // acerto não herdar Kind/escala do episódio anterior. Só escreve
        // alpha se ele não já é 0 (escrever suja o canvas).
        private void HideMarker()
        {
            m_Age = float.MaxValue;
            m_Kind = Kind.Normal;
            if (m_Group != null && m_Group.alpha != 0f)
                m_Group.alpha = 0f;
        }

        // ------------------------------------------------------------------
        // Animação do X (pop + hold + fade, tempo real).
        // ------------------------------------------------------------------
        private void Animate()
        {
            if (m_Age >= m_Duration)
            {
                if (m_Group.alpha != 0f) m_Group.alpha = 0f;
                return;
            }
            m_Age += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(m_Age / m_Duration);
            float alpha = t <= HoldFraction
                ? 1f
                : 1f - (t - HoldFraction) / (1f - HoldFraction);
            // Só escreve o que mudou: no hold o alpha é 1 constante e,
            // passado o pop, a escala também — reescrever suja o canvas
            // a cada frame sem efeito visual. Comparação exata basta:
            // hold/pop saturam em constantes exatas (1f/baseScale).
            if (m_Group.alpha != alpha) m_Group.alpha = alpha;
            float pop = Mathf.Lerp(1.25f, 1f, Mathf.Clamp01(m_Age / 0.07f));
            float scale = BaseScale(m_Kind) * pop;
            if (scale != m_LastAppliedScale)
            {
                m_LastAppliedScale = scale;
                m_Container.localScale = Vector3.one * scale;
            }
        }

        /// <summary>
        /// Mostra o X; retorna false se suprimido pelo anti-rebaixamento
        /// (tick=None nesse caso: nem tenta tocar). O estado do tick sai
        /// p/ o log separar played/throttled/searching/missing.
        /// </summary>
        private bool Show(Kind kind, GameObject local, out HkTickState tickState)
        {
            // Kill/headshot recém-mostrado não é rebaixado por um acerto
            // comum logo em seguida (ex.: pellets após o golpe letal).
            if (kind < m_Kind && m_Age < 0.15f)
            {
                tickState = HkTickState.None;
                return false;
            }
            m_Kind = kind;
            m_Age = 0f;
            m_Duration = kind == Kind.Kill ? KillSeconds
                : kind == Kind.Headshot ? HeadshotSeconds : NormalSeconds;
            m_ShowGeneration = HudLocalPlayer.Generation;
            m_SuppressedLogged = false; // episódio novo de supressão
            // Alpha/escala iniciais JÁ no Show: o callback de rede pode
            // rodar depois do Update deste frame, e sem isto o frame
            // desenharia o alpha/escala do episódio anterior (X
            // invisível por 1 frame ou kill-scale num acerto comum) e o
            // pop começaria com um frame de atraso. Só escreve o que
            // mudou, como no Animate.
            if (m_Group.alpha != 1f) m_Group.alpha = 1f;
            float initialScale = BaseScale(kind) * 1.25f;
            if (initialScale != m_LastAppliedScale)
            {
                m_LastAppliedScale = initialScale;
                m_Container.localScale = Vector3.one * initialScale;
            }
            if (kind != m_LastColorKind)
            {
                m_LastColorKind = kind;
                Color color = kind == Kind.Kill ? KillColor
                    : kind == Kind.Headshot ? HeadshotColor
                    : NormalColor;
                for (int i = 0; i < m_Ticks.Length; i++)
                    m_Ticks[i].color = color;
            }
            tickState = PlayTick(kind, local);
            return true;
        }

        // ------------------------------------------------------------------
        // Descoberta/assinatura dos stats dos outros jogadores.
        // ------------------------------------------------------------------

        /// <summary>
        /// Descoberta com throttle (caminho spawn/despawn e poll): roda
        /// na hora se o gate de <see cref="DiscoverThrottleSeconds"/> já
        /// abriu; senão marca pendente e o Update roda quando abrir
        /// (trailing edge — o pedido nunca é simplesmente descartado).
        /// Init e entrada na partida chamam <see cref="DiscoverPlayers"/>
        /// direto, sem passar por aqui.
        /// </summary>
        private void RequestDiscoverPlayers(HkVia via)
        {
            if (Time.unscaledTime - m_LastDiscoverTime >= DiscoverThrottleSeconds)
                DiscoverPlayers(via);
            else if (!m_DiscoverPending)
            {
                // Primeiro pedido da janela vence e guarda o seu via.
                m_DiscoverPending = true;
                m_PendingVia = via;
            }
        }

        private void DiscoverPlayers(HkVia via)
        {
            m_LastDiscoverTime = Time.unscaledTime;
            m_DiscoverPending = false;

            var local = HudLocalPlayer.Object;
            int removed = 0;
            // Remove quem despawnou (destruído OU só não-spawnado:
            // objeto poolado vivo seguiria assinado e um reset de stats
            // dele viraria X fantasma) ou virou o jogador local. O id do
            // unsubscribe é o guardado na assinatura (o objeto destruído
            // já não responde OwnerClientId).
            for (int i = m_Watched.Count - 1; i >= 0; i--)
            {
                var w = m_Watched[i];
                if (w.Stats == null || w.State == null || !w.State.IsSpawned
                    || w.VictimObject == local)
                {
                    w.Unsubscribe(); // idempotente
                    HkLog.Unsubscribe(HkView.Hit, w.VictimId, true,
                        local != null && w.VictimObject == local
                            && w.Stats != null
                            ? HkUnsubscribeReason.BecameLocal
                            : HkUnsubscribeReason.Despawned);
                    m_Watched.RemoveAt(i);
                    ReturnWatched(w); // após o log: Reset zera o VictimId
                    removed++;
                }
            }

            // Refresh do id guardado de quem já está assinado, pelo State
            // da própria assinatura (sem busca quadrática).
            foreach (var w in m_Watched)
                if (w.State != null) w.VictimId = w.State.OwnerClientId;

            int added = 0;
            int notReady = 0;
            if (local != null)
            {
                foreach (var state in FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None))
                {
                    if (state == null || state.gameObject == local) continue;
                    // Ativo mas ainda não spawnado (spawn em curso/objeto
                    // poolado): não assina — stats dele ainda não são de
                    // um jogador em partida. Poll tenta de novo.
                    if (!state.IsSpawned) { notReady++; continue; }
                    var stats = state.GetComponent<CoreStatsHandler>();
                    if (stats == null) { notReady++; continue; }
                    var existing = FindWatched(stats);
                    if (existing != null)
                    {
                        // Já assinado: descoberta repetida é no-op (sem
                        // "+=" duplicado, sem log novo). Só mantém a
                        // assinatura colada na lista ATUAL do jogador:
                        // se m_RuntimeStats foi trocado, migra; se a
                        // leitura volta null mas já há assinatura viva,
                        // mantém a atual (não derruba hitmarker por uma
                        // leitura vazia); sem assinatura e sem lista,
                        // conta notReady p/ o poll tentar de novo.
                        // Custo: 1 leitura por reflexão por jogador
                        // assinado por varredura (≤4/s, junto do
                        // FindObjectsByType que já roda aqui).
                        existing.VictimObject = state.gameObject;
                        existing.State = state;
                        existing.VictimId = state.OwnerClientId;
                        var currentList = ReadRuntimeStats(stats);
                        if (currentList != null
                            && !ReferenceEquals(currentList, existing.List))
                        {
                            existing.Unsubscribe();
                            existing.List = currentList;
                        }
                        else if (currentList == null && !existing.Subscribed)
                        {
                            notReady++;
                            continue;
                        }
                        existing.Subscribe(); // idempotente
                        continue;
                    }
                    var list = ReadRuntimeStats(stats);
                    // Ainda sem lista pronta: o poll de 0,5 s tenta de novo
                    // (é por isto que ele não foi desligado com Netcode —
                    // ver resumo da classe).
                    if (list == null) { notReady++; continue; }
                    var watched = RentWatched();
                    watched.Owner = this;
                    watched.Stats = stats;
                    watched.VictimObject = state.gameObject;
                    watched.State = state;
                    watched.VictimId = state.OwnerClientId;
                    watched.List = list;
                    watched.Subscribe();
                    m_Watched.Add(watched);
                    added++;

                    // Vida atual só p/ o log: atrás de Enabled (const),
                    // no modo OFF a varredura nem compila p/ o caminho.
                    float hp = 0f;
                    bool hasHp = false;
                    if (HkLog.Enabled)
                    {
                        foreach (var stat in list)
                        {
                            if (stat.StatHash != StatKeys.Health) continue;
                            hp = stat.CurrentValue;
                            hasHp = true;
                            break;
                        }
                    }
                    HkLog.SubscribeHit(via, watched.VictimId, hp, hasHp,
                        state.IsSpawned);
                }
            }

            // Discover só loga no Init/entrada (sempre, mesmo zerado) ou
            // quando a varredura muda algo — poll sem novidade é silêncio.
            if (via == HkVia.Init || via == HkVia.Enter || added > 0 || removed > 0)
            {
                var nm = NetworkManager.Singleton;
                int spawned = nm != null && nm.SpawnManager != null
                    ? nm.SpawnManager.SpawnedObjectsList.Count
                    : -1;
                HkLog.Discover(HkView.Hit, via, spawned, added, removed,
                    m_Watched.Count, notReady);
            }
        }

        private Watched FindWatched(CoreStatsHandler stats)
        {
            foreach (var w in m_Watched)
                if (w.Stats == stats) return w;
            return null;
        }

        // Idempotente: leave seguido de destroy (ou o inverso) na 2ª
        // chamada só encontra a lista vazia — sem "-=" repetido, sem
        // linha de log duplicada. Os slots voltam p/ o pool.
        private void UnsubscribeAll(HkUnsubscribeReason reason)
        {
            foreach (var w in m_Watched)
            {
                w.Unsubscribe();
                HkLog.Unsubscribe(HkView.Hit, w.VictimId, true, reason);
            }
            foreach (var w in m_Watched)
                ReturnWatched(w);
            m_Watched.Clear();
            m_LastSpawnedCount = -1;
        }

        private void OnStatChanged(Watched watched, NetworkListEvent<RuntimeStat> change)
        {
            // Evento tardio de slot já devolvido ao pool (snapshot da
            // invocação anterior ao "-=") não gera X fantasma. View
            // desligada também não: sem Update o X nasceria congelado
            // e o tick tocaria sem nada na tela.
            if (watched.Owner != this || !watched.Subscribed) return;
            if (!isActiveAndEnabled) return;
            // Só mudança de valor da vida, caindo, por dano nosso.
            if (change.Type != NetworkListEvent<RuntimeStat>.EventType.Value) return;
            var now = change.Value;
            var before = change.PreviousValue;
            if (now.StatHash != StatKeys.Health || before.StatHash != StatKeys.Health) return;
            if (now.SourceType != ModificationSource.Damage)
            {
                // Regen/cura/outros: zero linhas; só contador do heartbeat.
                if (HkLog.Verbose) m_FilteredType++;
                return;
            }
            var nm = NetworkManager.Singleton;
            if (nm == null || now.SourcePlayerId != nm.LocalClientId)
            {
                if (HkLog.Verbose) m_FilteredOther++;
                return;
            }
            // Jogador local resolvido 1× por acerto e repassado p/
            // EvaluateHit/Show/PlayTick (antes cada um resolvia de novo).
            var local = HudLocalPlayer.Object;
            // Sem jogador local (menu/despawn entre o evento e o
            // próximo Update), vítima despawnada/poolada ou jogador
            // local já morto (replicação atrasada do tiro, hip ou ADS):
            // nenhum X/tick fantasma sobre menu/tela de morte.
            if (local == null || watched.Stats == null
                || watched.VictimObject == local
                || watched.State == null || !watched.State.IsSpawned)
                return;
            if (HudLocalPlayer.IsDead) return;
            float damage = before.CurrentValue - now.CurrentValue;
            if (damage <= 0.01f)
            {
                // Tiny nosso (pellet em cadáver): só contador no hit_agg.
                // Dano negativo (vida subindo) não é tiny. Kill de delta
                // tiny continua filtrado como hoje — limitação declarada
                // no plano, não escondida pelo throttle do log.
                if (damage > 0f) HkLog.NoteTiny(damage, watched.VictimId);
                return;
            }

            bool lethal = now.CurrentValue <= 0f;
            Kind kind = EvaluateHit(local, damage, lethal, out float baseDmg,
                out bool hasBase, out float ratio, out bool hasRatio,
                out bool hitscan, out HkInfer infer);
            bool shown = Show(kind, local, out HkTickState tickState);
            if (!shown && m_SuppressedLogged)
            {
                // Suprimidos seguintes do episódio: só contador. O 1º
                // ganha linha própria abaixo (shown=0 tick=none).
                HkLog.NoteSuppressed(damage, watched.VictimId);
                return;
            }
            if (!shown) m_SuppressedLogged = true;
            HkLog.Hit(
                kind == Kind.Kill ? HkHitKind.Kill
                    : kind == Kind.Headshot ? HkHitKind.Headshot : HkHitKind.Normal,
                watched.VictimId, damage,
                before.CurrentValue, now.CurrentValue,
                now.SourcePlayerId, now.SourceType,
                baseDmg, hasBase, ratio, hasRatio, hitscan, infer,
                shown, tickState);
        }

        /// <summary>
        /// Headshot inferido do dano replicado (ver resumo da classe):
        /// só com arma hitscan equipada e dano ≈ 2× o base. Qualquer
        /// dúvida → X branco. Mesma regra de antes; os outs só nomeiam
        /// p/ o log por que foi ou não headshot (infer) e os números
        /// base/ratio que sustentam a leitura (coalescência vira leitura
        /// de dmg≈2×base em rajada, não prova — plano §2.2/HK-09).
        /// Kill manda vermelho e infer=lethal (clamp em 0 impede inferir).
        /// </summary>
        private Kind EvaluateHit(GameObject local, float damage, bool lethal,
            out float baseDmg, out bool hasBase,
            out float ratio, out bool hasRatio,
            out bool hitscan, out HkInfer infer)
        {
            baseDmg = 0f;
            hasBase = false;
            ratio = 0f;
            hasRatio = false;
            hitscan = false;
            infer = lethal ? HkInfer.Lethal : HkInfer.NoWeapon;
            try
            {
                if (local == null) return lethal ? Kind.Kill : Kind.Normal;
                // GetComponent só na troca de jogador local/arma (ver
                // cache nos campos); controller destruído/trocado vira
                // fake-null e re-resolve, com a nova tentativa limitada
                // a 4×/s p/ ausência permanente não custar 1 GetComponent
                // por acerto. Troca de jogador local zera o limite.
                if (!ReferenceEquals(m_CachedLocal, local))
                {
                    m_CachedLocal = local;
                    m_CachedController = null;
                    m_CachedWeapon = null;
                    m_NextControllerLookupAt = 0f;
                }
                if (m_CachedController == null)
                {
                    float now = Time.unscaledTime;
                    if (now < m_NextControllerLookupAt)
                        return lethal ? Kind.Kill : Kind.Normal;
                    m_CachedController = local.GetComponent<WeaponController>();
                    if (m_CachedController == null)
                    {
                        m_NextControllerLookupAt =
                            now + ControllerLookupRetrySeconds;
                        return lethal ? Kind.Kill : Kind.Normal;
                    }
                    m_CachedWeapon = null;
                }
                if (!(m_CachedController?.CurrentWeapon is ModularWeapon weapon))
                {
                    m_CachedWeapon = null;
                    return lethal ? Kind.Kill : Kind.Normal;
                }
                // Arma destruída mas ainda referenciada: sem inferência
                // (o GetComponent antigo também voltaria null aqui).
                if (weapon == null)
                {
                    m_CachedWeapon = null;
                    return lethal ? Kind.Kill : Kind.Normal;
                }
                if (!ReferenceEquals(m_CachedWeapon, weapon))
                {
                    m_CachedWeapon = weapon;
                    // Escopeta (dano por pellet) e demais comportamentos
                    // têm dano variável: fora da inferência.
                    m_CachedHitscan = weapon.GetComponent<HitscanShooting>() != null;
                }
                hitscan = m_CachedHitscan;
                var data = weapon.GetWeaponData();
                if (data != null && data.weaponDamage > 0f)
                {
                    baseDmg = data.weaponDamage;
                    hasBase = true;
                    ratio = damage / baseDmg;
                    hasRatio = true;
                }
                if (lethal)
                {
                    infer = HkInfer.Lethal;
                    return Kind.Kill;
                }
                if (!hitscan)
                {
                    infer = HkInfer.NonHitscan;
                    return Kind.Normal;
                }
                if (!hasBase)
                {
                    infer = HkInfer.NoWeapon;
                    return Kind.Normal;
                }
                if (ratio < HeadshotRatioMin)
                {
                    infer = HkInfer.RatioBelow;
                    return Kind.Normal;
                }
                if (ratio > HeadshotRatioMax)
                {
                    infer = HkInfer.RatioAbove;
                    return Kind.Normal;
                }
                infer = HkInfer.RatioInWindow;
                return Kind.Headshot;
            }
            catch
            {
                infer = HkInfer.Error;
                return lethal ? Kind.Kill : Kind.Normal;
            }
        }

        // ------------------------------------------------------------------
        // Reflexão (campo privado, cacheado; falha = sem hitmarker, sem erro).
        // ------------------------------------------------------------------
        private static FieldInfo s_RuntimeStatsField;
        private static bool s_RuntimeStatsFieldSearched;
        // Log de reflexão 1× por processo (fecha o silêncio do R10):
        // campo ausente e exceção com campo presente são estados distintos.
        private static bool s_RuntimeStatsReflectionLogged;

        private static NetworkList<RuntimeStat> ReadRuntimeStats(CoreStatsHandler stats)
        {
            if (!s_RuntimeStatsFieldSearched)
            {
                s_RuntimeStatsFieldSearched = true;
                try
                {
                    s_RuntimeStatsField = typeof(CoreStatsHandler).GetField("m_RuntimeStats",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                }
                catch
                {
                    s_RuntimeStatsField = null;
                    LogRuntimeStatsReflection(HkReflectionState.Error);
                    return null;
                }
                if (s_RuntimeStatsField == null)
                    LogRuntimeStatsReflection(HkReflectionState.FieldMissing);
            }
            if (s_RuntimeStatsField == null) return null;
            try
            {
                return s_RuntimeStatsField.GetValue(stats) as NetworkList<RuntimeStat>;
            }
            catch
            {
                LogRuntimeStatsReflection(HkReflectionState.Error);
                return null;
            }
        }

        private static void LogRuntimeStatsReflection(HkReflectionState state)
        {
            if (s_RuntimeStatsReflectionLogged) return;
            s_RuntimeStatsReflectionLogged = true;
            HkLog.Reflection(HkView.Hit, state, "m_RuntimeStats");
        }

        // ------------------------------------------------------------------
        // Tick com os clips TargetHit (SoundDef_TargetHit da cena).
        // ------------------------------------------------------------------
        private static FieldInfo s_TargetHitField;
        private static bool s_TargetHitFieldSearched;
        private static bool s_TargetHitReflectionLogged;

        private void FindTargetHitDef()
        {
            // Retry no poll (2×/s) até achar; nas cenas Shooter o asset
            // existe e a busca para na 1ª tentativa. Cena sem o asset:
            // desiste após 60 tentativas (~30 s) p/ não varrer a cena
            // para sempre; nova partida religa a busca (ver Update).
            // Os três fins sem sucesso são distintos no log (tick_def
            // gave_up|missing_field|error) e podem repetir por partida,
            // porque a busca religa a cada entrada sem def.
            if (++m_TickSearchAttempts > 60)
            {
                m_TickSearchDone = true;
                // Buscas executadas: 60 (a 61ª contagem só encerra).
                HkLog.TickDef(HkTickDefState.GaveUp, m_TickSearchAttempts - 1);
                return;
            }
            try
            {
                if (!s_TargetHitFieldSearched)
                {
                    s_TargetHitFieldSearched = true;
                    s_TargetHitField = typeof(PhysicsObjectHitProcessor).GetField(
                        "soundDefTargetHit", BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (s_TargetHitField == null)
                {
                    m_TickSearchDone = true;
                    LogTargetHitReflection(HkReflectionState.FieldMissing);
                    HkLog.TickDef(HkTickDefState.MissingField, m_TickSearchAttempts);
                    return;
                }
                foreach (var processor in
                    FindObjectsByType<PhysicsObjectHitProcessor>(FindObjectsSortMode.None))
                {
                    if (s_TargetHitField.GetValue(processor) is SoundDef def && def != null)
                    {
                        m_TargetHitDef = def;
                        m_TickSearchDone = true;
                        HkLog.TickDef(HkTickDefState.Found, m_TickSearchAttempts);
                        return;
                    }
                }
            }
            catch
            {
                m_TickSearchDone = true;
                LogTargetHitReflection(HkReflectionState.Error);
                HkLog.TickDef(HkTickDefState.Error, m_TickSearchAttempts);
            }
        }

        private static void LogTargetHitReflection(HkReflectionState state)
        {
            if (s_TargetHitReflectionLogged) return;
            s_TargetHitReflectionLogged = true;
            HkLog.Reflection(HkView.Hit, state, "soundDefTargetHit");
        }

        /// <summary>
        /// Toca o tick e devolve o estado p/ o log. Ordem e comportamento
        /// audível idênticos aos de antes (def ausente não consome o
        /// throttle; throttle consome antes de checar o local).
        /// played = Play chamado, não som ouvido (roteamento é do template).
        /// </summary>
        private HkTickState PlayTick(Kind kind, GameObject local)
        {
            if (m_TargetHitDef == null)
                return m_TickSearchDone ? HkTickState.Missing : HkTickState.Searching;
            float now = Time.unscaledTime;
            if (now - m_LastTickAt < TickThrottleSeconds)
                return HkTickState.Throttled;
            m_LastTickAt = now;
            if (local == null) return HkTickState.None;
            try
            {
                // Mesmo clip; headshot mais agudo (+700 cents), kill mais
                // grave e presente (-500 cents, volume maior). Override
                // reaproveitado por Kind, pré-criado no Init (ver campo):
                // os 3 campos são reescritos com os mesmos valores que o
                // construtor copiaria do def, então trocar de def numa
                // nova cena também vale no próximo tick. As alocações que
                // restam aqui são do builder/SoundInfo do template
                // (RequestAudio/Play), já limitadas pelo throttle acima.
                var overrides = m_TickOverrides[(int)kind];
                overrides.BasePitchInCents = m_TargetHitDef.basePitchInCents
                    + (kind == Kind.Headshot ? 700f : kind == Kind.Kill ? -500f : 0f);
                overrides.VolumeScale = m_TargetHitDef.volumeScale;
                overrides.BaseLowPassCutoff = m_TargetHitDef.baseLowPassCutoff;
                float volume = kind == Kind.Kill ? 0.9f
                    : kind == Kind.Headshot ? 0.75f : 0.6f;
                if (!ReferenceEquals(m_TickLocal, local) || m_TickTransform == null)
                {
                    m_TickLocal = local;
                    m_TickTransform = local.transform;
                }
                CoreDirector.RequestAudio(m_TargetHitDef)
                    .AttachedTo(m_TickTransform)
                    .WithOverrides(overrides)
                    .Play(volume);
                return HkTickState.Played;
            }
            catch
            {
                // Áudio é feedback extra: falha aqui nunca quebra o X.
                return HkTickState.None;
            }
        }
    }
}
