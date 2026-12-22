using System;
using System.Collections;
using System.Collections.Generic;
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
    ///     1×/frame e cada mudança disparava uma varredura completa da cena
    ///     (FindObjectsByType). Com o gate, a varredura roda no máximo 4×/s;
    ///     pedido dentro da janela não é descartado — fica pendente e roda
    ///     quando o gate abre (trailing edge), então quem entrou durante o
    ///     spam de projéteis é assinado no máximo 0,25 s depois. Entrar na
    ///     partida (jogador local aparece) ignora o throttle: a linha de base
    ///     é refeita na hora.
    ///   * Atribuição com espera curta (até 0,6 s): se o estado Eliminated chega
    ///     antes do stat letal/nome replicarem neste cliente, a entrada aguarda a
    ///     fonte resolver em vez de sair como "foi eliminado" por lag. Resolvida
    ///     a fonte (caso normal), a entrada sai na hora, sem atraso.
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
    ///     próxima mudança de contagem. Em vez de reativar o FindObjectsByType
    ///     periódico (varredura de cena + alocação 2×/s, custo já removido),
    ///     o poll só percorre a SpawnedObjectsList já em memória
    ///     (TryGetComponent por objeto spawnado, sem alocação; jogadores são
    ///     poucos e projéteis/pickups não têm CorePlayerState) e assina quem
    ///     falta, com a mesma linha de base do late join. A varredura de cena
    ///     continua só no caminho de mudança de contagem, sob o throttle de
    ///     0,25 s (máx. 4×/s), e na entrada/Init (imediata). Limite aceito:
    ///     CorePlayerState NÃO spawnado pelo Netcode que apareça em partida
    ///     sem mudar a contagem só é assinado na próxima mudança/entrada —
    ///     jogadores reais são spawnados pelo Netcode e caem no poll.
    ///   * Cada eliminação real é logada ("[KillFeed] ...") para a prova da
    ///     Frente 8 não depender só da captura dentro da janela de ~4 s.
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
        // objetos spawnados até 1×/frame e cada mudança varria a cena inteira
        // (FindObjectsByType + alocação). 0,25 s limita a varredura a 4×/s sem
        // atrasar de forma perceptível a assinatura de quem acabou de entrar.
        private const float DiscoverThrottleSeconds = 0.25f;
        // Espera máxima pela replicação do stat letal/nome antes de postar a
        // forma honesta sem eliminador (ver resumo da classe). No caso normal
        // a fonte já está aqui e nada espera.
        private const float AttributionWaitSeconds = 0.6f;

        private RectTransform m_Container;
        private readonly List<Entry> m_Entries = new List<Entry>();
        private readonly Dictionary<CorePlayerState, PlayerLifeState> m_LastState =
            new Dictionary<CorePlayerState, PlayerLifeState>();
        private readonly Dictionary<CorePlayerState, Action<PlayerLifeState>> m_Handlers =
            new Dictionary<CorePlayerState, Action<PlayerLifeState>>();
        private readonly List<PendingElimination> m_Pending = new List<PendingElimination>();
        private readonly List<CorePlayerState> m_DeadScratch = new List<CorePlayerState>();
        private float m_NextPoll;
        private float m_LastDiscoverTime = float.NegativeInfinity;
        // Pedido de descoberta dentro da janela do throttle: roda assim que o
        // gate abre, mesmo se a contagem parar de mudar (trailing edge).
        private bool m_DiscoverPending;
        private int m_LastSpawnedCount = -1;
        private bool m_HadLocalPlayer;
        private bool m_Initialized;

        /// <summary>Eliminação aguardando a fonte do dano/nome replicarem.</summary>
        private sealed class PendingElimination
        {
            public CorePlayerState Victim;
            public ulong VictimId;
            // Nome capturado na transição: se a vítima despawnar durante a
            // espera, a entrada ainda sai com o nome certo.
            public string VictimName;
            public float Deadline;
        }

        private sealed class Entry
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Age;
            public float TargetY;
            // Só as notificações do modo demo (-hudDemo, captura): nunca expiram
            // nem são empurradas para fora. Entradas reais têm sempre false.
            public bool Pinned;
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
            Debug.Log("[KillFeed] Modo demo (-hudDemo): notificações de referência " +
                      "fixas, só para captura/verificação visual.");
            AddEntry(EliminationMessage("ViniX", "RuanGG"), pinned: true);
            AddEntry(EliminationMessage("AnaFPS", "Darkzin"), pinned: true);
            AddEntry(EliminationMessage("PlayerLucas", "MateusR7"), pinned: true);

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
            if (m_Initialized) return;
            m_Initialized = true;
            m_Container = container;
            m_HadLocalPlayer = HudLocalPlayer.Object != null;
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

        private void OnDestroy()
        {
            UnsubscribeAll();
            m_Pending.Clear();
        }

        private void UnsubscribeAll()
        {
            foreach (var pair in m_Handlers)
            {
                if (pair.Key != null) pair.Key.OnLifeStateChanged -= pair.Value;
            }
            m_Handlers.Clear();
            m_LastState.Clear();
        }

        private void Update()
        {
            // Entrou/saiu da partida: sair limpa o feed real e solta as
            // assinaturas; entrar refaz a linha de base na hora (quem já
            // estava eliminado não gera notificação fantasma).
            bool hasLocalPlayer = HudLocalPlayer.Object != null;
            if (m_HadLocalPlayer && !hasLocalPlayer) OnLeftMatch();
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
            // varredura completa passa pelo throttle de 0,25 s, porque
            // projéteis mudam a contagem até 1×/frame e varrer a cena a cada
            // tiro era o custo dominante desta view.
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
                // sem FindObjectsByType/alocação — não fura o teto de
                // varreduras de cena do throttle de 0,25 s.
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
            m_Pending.Clear();
            for (int i = m_Entries.Count - 1; i >= 0; i--)
            {
                if (m_Entries[i].Pinned) continue;
                if (m_Entries[i].Rect != null) Destroy(m_Entries[i].Rect.gameObject);
                m_Entries.RemoveAt(i);
            }
            LayoutTargets();
            UnsubscribeAll();
            m_DiscoverPending = false;
            m_LastSpawnedCount = -1;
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

        /// <summary>Varredura completa da cena (FindObjectsByType): só na
        /// entrada/Init e no caminho de mudança de contagem, sob o throttle
        /// de 0,25 s. O poll de segurança usa a lista spawnada, sem varrer.</summary>
        private void DiscoverPlayers()
        {
            m_LastDiscoverTime = Time.unscaledTime;
            m_DiscoverPending = false;
            PruneDeadPlayers();

            var players = FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None);
            foreach (var state in players) SubscribePlayer(state);
        }

        /// <summary>
        /// Poll de segurança de 0,5 s p/ spawn+despawn que se cancelam entre
        /// frames (contagem igual, jogador novo sem assinatura). Custo baixo
        /// de propósito: percorre a SpawnedObjectsList já em memória com
        /// TryGetComponent (sem alocação, sem varrer a cena) — bem mais
        /// barato que reativar o FindObjectsByType periódico de 2×/s, e não
        /// mexe no gate de 0,25 s das varreduras. Quem falta é assinado com
        /// a mesma linha de base do late join (já eliminado = sem fantasma).
        /// O jogador local entra explicitamente: no join ele pode ainda não
        /// estar na lista spawnada, e a eliminação dele é do feed também.
        /// </summary>
        private void SafetyDiscoverSpawnedPlayers()
        {
            PruneDeadPlayers();
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null)
            {
                foreach (NetworkObject netObj in nm.SpawnManager.SpawnedObjectsList)
                {
                    if (netObj == null) continue;
                    if (netObj.TryGetComponent<CorePlayerState>(out var state))
                        SubscribePlayer(state);
                }
            }
            SubscribePlayer(HudLocalPlayer.State);
        }

        private void PruneDeadPlayers()
        {
            // Limpa jogadores destruídos/despawnados (lista reutilizada).
            var dead = m_DeadScratch;
            dead.Clear();
            foreach (var pair in m_Handlers)
            {
                if (pair.Key == null) dead.Add(pair.Key);
            }
            foreach (var state in dead)
            {
                m_Handlers.Remove(state);
                m_LastState.Remove(state);
            }
        }

        private void SubscribePlayer(CorePlayerState state)
        {
            if (state == null || m_Handlers.ContainsKey(state)) return;
            // Estado atual como base: quem já está eliminado ao ser descoberto
            // NÃO gera notificação (só transições novas geram).
            m_LastState[state] = state.LifeState;
            CorePlayerState captured = state;
            Action<PlayerLifeState> handler = newState => OnLifeStateChanged(captured, newState);
            m_Handlers[state] = handler;
            state.OnLifeStateChanged += handler;
        }

        private void OnLifeStateChanged(CorePlayerState victim, PlayerLifeState newState)
        {
            if (victim == null) return;
            PlayerLifeState previous;
            if (!m_LastState.TryGetValue(victim, out previous)) previous = newState;
            m_LastState[victim] = newState;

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
            string message;
            string logInfo;
            if (TryBuildMessage(victim, final: false, out message, out logInfo))
            {
                PostElimination(message, logInfo);
                return;
            }
            m_Pending.RemoveAll(p => p.Victim == victim);
            m_Pending.Add(new PendingElimination
            {
                Victim = victim,
                VictimId = victim.OwnerClientId,
                VictimName = DisplayName(victim),
                Deadline = Time.unscaledTime + AttributionWaitSeconds,
            });
        }

        /// <summary>
        /// Re-tenta a atribuição das eliminações pendentes a cada frame até a
        /// fonte resolver ou o prazo vencer; no prazo, posta a forma honesta
        /// com o que houver (sem inventar eliminador).
        /// </summary>
        private void ProcessPending()
        {
            for (int i = m_Pending.Count - 1; i >= 0; i--)
            {
                PendingElimination pending = m_Pending[i];
                if (pending.Victim == null)
                {
                    // Vítima despawnou durante a espera: posta com o nome
                    // capturado na transição, sem eliminador inventado.
                    m_Pending.RemoveAt(i);
                    PostElimination(
                        Sanitize(pending.VictimName) + " <color=" +
                        "#" + ColorUtility.ToHtmlStringRGB(HudTheme.Red) +
                        ">foi eliminado</color>",
                        "victimId=" + pending.VictimId + " source=despawned-during-wait");
                    continue;
                }
                bool final = Time.unscaledTime >= pending.Deadline;
                string message;
                string logInfo;
                if (TryBuildMessage(pending.Victim, final, out message, out logInfo))
                {
                    m_Pending.RemoveAt(i);
                    PostElimination(message, logInfo);
                }
            }
        }

        private void PostElimination(string richText, string logInfo)
        {
            // Log para a prova da Frente 8 (Host+Client): a entrada visual
            // expira em ~4 s, o log fica. Só eliminações reais passam aqui.
            Debug.Log("[KillFeed] " + logInfo);
            AddEntry(richText);
        }

        /// <summary>
        /// Monta a mensagem da eliminação se a atribuição já estiver resolvida
        /// neste cliente. Retorna false (sem mensagem) quando vale esperar a
        /// replicação: stat letal ainda não chegou (vida &gt; 0 ou stat ausente),
        /// eliminador ainda não encontrado, ou nome ainda vazio. Com
        /// <paramref name="final"/> = true sempre monta, na forma honesta:
        /// eliminador conhecido pelo id mas sem nome vira "Jogador {id}";
        /// fonte não identificável vira "Y foi eliminado".
        /// </summary>
        private bool TryBuildMessage(CorePlayerState victim, bool final,
            out string message, out string logInfo)
        {
            message = null;
            string victimDisplay = DisplayName(victim);
            string victimName = Sanitize(victimDisplay);
            bool victimNameKnown = !string.IsNullOrEmpty(victim.PlayerName);
            string red = "#" + ColorUtility.ToHtmlStringRGB(HudTheme.Red);

            ulong sourceId;
            ModificationSource sourceType;
            float health;
            bool hasSource = TryReadHealthSource(victim, out sourceId, out sourceType, out health);
            logInfo = "victim=" + victimDisplay + " victimId=" + victim.OwnerClientId +
                      " health=" + (hasSource ? health.ToString("0.#") : "?") +
                      " sourceId=" + (hasSource ? sourceId.ToString() : "?") +
                      " sourceType=" + (hasSource ? sourceType.ToString() : "?");

            if (hasSource && health <= 0f && sourceType == ModificationSource.Damage)
            {
                if (sourceId == victim.OwnerClientId)
                {
                    // Morte própria nunca vira abate de outro.
                    if (!victimNameKnown && !final) return false;
                    message = victimName + " <color=" + red + ">se eliminou</color>";
                    logInfo = victimDisplay + " se eliminou (" + logInfo + ")";
                    return true;
                }

                CorePlayerState killer = FindPlayerByClientId(sourceId);
                if (killer != null)
                {
                    if ((!victimNameKnown || string.IsNullOrEmpty(killer.PlayerName)) && !final)
                        return false;
                    message = EliminationMessage(DisplayName(killer), victimName);
                    logInfo = DisplayName(killer) + " eliminou " + victimDisplay +
                              " (" + logInfo + ")";
                    return true;
                }

                // Fonte é dano de outro jogador, mas ele não está (mais) na
                // partida: espera um pouco (pode ser lag de spawn) e, no
                // prazo, usa o id real sem inventar nome.
                if (!final) return false;
                message = EliminationMessage("Jogador " + sourceId, victimName);
                logInfo = "Jogador " + sourceId + " eliminou " + victimDisplay +
                          " (" + logInfo + ", eliminador fora da partida)";
                return true;
            }

            if (hasSource && health <= 0f)
            {
                // Vida zerada por fonte que não é dano de jogador (ambiente,
                // script, regeneração zerada etc.): definitivo, sem espera
                // além do nome da vítima.
                if (!victimNameKnown && !final) return false;
                message = victimName + " <color=" + red + ">foi eliminado</color>";
                logInfo = victimDisplay + " foi eliminado (" + logInfo + ")";
                return true;
            }

            // Stat letal ainda não replicou neste cliente (vida > 0 ou stat
            // ausente): espera; no prazo, forma honesta sem eliminador.
            if (!final) return false;
            message = victimName + " <color=" + red + ">foi eliminado</color>";
            logInfo = victimDisplay + " foi eliminado (" + logInfo +
                      ", fonte não resolvida no prazo)";
            return true;
        }

        /// <summary>"X eliminou Y": nomes em branco, "eliminou" em vermelho.
        /// Usado tanto pelas eliminações reais quanto pelas do modo demo.</summary>
        private static string EliminationMessage(string killerName, string victimName)
        {
            string red = "#" + ColorUtility.ToHtmlStringRGB(HudTheme.Red);
            return Sanitize(killerName) +
                   " <color=" + red + ">eliminou</color> " + Sanitize(victimName);
        }

        private static string DisplayName(CorePlayerState state)
        {
            string name = state.PlayerName;
            if (!string.IsNullOrEmpty(name)) return name;
            return state.IsLocalPlayer ? "JogadorBR" : "Jogador " + state.OwnerClientId;
        }

        private CorePlayerState FindPlayerByClientId(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null)
            {
                NetworkObject playerObject = nm.SpawnManager.GetPlayerNetworkObject(clientId);
                if (playerObject != null &&
                    playerObject.TryGetComponent<CorePlayerState>(out var found))
                    return found;
            }
            foreach (var state in m_Handlers.Keys)
            {
                if (state != null && state.OwnerClientId == clientId) return state;
            }
            return null;
        }

        // A NetworkList de stats é privada e não há acessor público para a fonte do
        // dano; lemos por reflexão (campo cacheado) e qualquer falha vira "sem fonte".
        private static FieldInfo s_RuntimeStatsField;
        private static bool s_RuntimeStatsFieldSearched;

        private static bool TryReadHealthSource(CorePlayerState victim,
            out ulong sourceId, out ModificationSource sourceType, out float health)
        {
            sourceId = 0;
            sourceType = ModificationSource.Unknown;
            health = 0f;
            try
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

                var list = s_RuntimeStatsField.GetValue(stats) as IEnumerable;
                if (list == null) return false;

                foreach (object item in list)
                {
                    if (!(item is RuntimeStat stat)) continue;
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

        /// <summary>Remove marcação rich-text dos nomes (evita quebrar o layout/cor).</summary>
        private static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            return name.Replace("<", "‹").Replace(">", "›");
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

            var row = HudTheme.Rect(m_Container, "KillEntry",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(-14f, -RowHeight), new Vector2(0f, 0f));
            var group = row.gameObject.AddComponent<CanvasGroup>();
            // Demo nasce em alfa próprio cheio (captura determinística em
            // partida); real faz fade-in.
            group.alpha = pinned ? 1f : 0f;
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
            Text text = HudTheme.AddText(textRect, FitToRow(richText), FontSize,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);
            text.supportRichText = true;
            // Rede de segurança (ex.: proporção muda com a entrada já na tela):
            // quebra e corta na altura da linha em vez de vazar. No caminho
            // normal FitToRow já garante uma linha só, com reticências.
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;

            m_Entries.Insert(0, new Entry
            {
                Rect = row, Group = group,
                Age = pinned ? FadeInSeconds : 0f, Pinned = pinned,
            });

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

            string first = richText.Substring(0, tagStart);
            string verb = richText.Substring(verbStart, verbEnd - verbStart);
            string rest = richText.Substring(verbEnd + "</color>".Length);
            bool hasSecond = rest.Length > 1 && rest[0] == ' ';
            string second = hasSecond ? rest.Substring(1) : string.Empty;

            float verbWidth = MeasureText(hasSecond ? " " + verb + " " : " " + verb);
            float budget = available - verbWidth;
            if (budget < 40f) return richText; // estreito demais p/ truncar com sentido

            float firstWidth = MeasureText(first);
            float secondWidth = hasSecond ? MeasureText(second) : 0f;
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

            string fitted = TruncateName(first, firstAlloc) +
                            richText.Substring(tagStart, verbEnd + "</color>".Length - tagStart);
            if (hasSecond) fitted += " " + TruncateName(second, secondAlloc);
            return fitted;
        }

        private static string TruncateName(string name, float alloc)
        {
            if (MeasureText(name) <= alloc) return name;
            // Nome absurdamente longo: corta antes do laço (64 caracteres já
            // estouram qualquer orçamento; o laço só apara o final).
            if (name.Length > 64) name = name.Substring(0, 64);
            while (name.Length > 0 && MeasureText(name + Ellipsis) > alloc)
            {
                name = name.Substring(0, name.Length - 1);
                // Não deixa metade de um par surrogate pendurada.
                if (name.Length > 0 && char.IsHighSurrogate(name[name.Length - 1]))
                    name = name.Substring(0, name.Length - 1);
            }
            return name + Ellipsis;
        }

        /// <summary>Largura do texto na fonte/tamanho da linha, em px de canvas.</summary>
        private static float MeasureText(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            Font font = HudTheme.Font;
            font.RequestCharactersInTexture(text, FontSize, FontStyle.Normal);
            float width = 0f;
            foreach (char c in text)
            {
                CharacterInfo info;
                width += font.GetCharacterInfo(c, out info, FontSize)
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
                if (entry.Rect == null)
                {
                    m_Entries.RemoveAt(i);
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
                    Destroy(entry.Rect.gameObject);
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
