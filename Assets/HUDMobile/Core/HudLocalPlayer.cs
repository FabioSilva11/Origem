using System;
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>Acesso rápido ao jogador local e seus sistemas do template (somente leitura/uso normal).</summary>
    public static class HudLocalPlayer
    {
        // IDENTIDADE / SESSÃO / RESPAWN:
        // A fonte autoritativa continua sendo LocalClient.PlayerObject,
        // consultada a cada acesso — cadeia de campos O(1), sem
        // Find/scene search e sem alocação no caminho estacionário
        // (jogador estável: só leituras de campo/propriedade; nenhum
        // GetComponent, delegate, string ou coleção por acesso).
        // O cache guarda só o resultado caro (GameObject +
        // Stats/State), chaveado pela identidade completa:
        // instância do NetworkManager + papel da sessão
        // (IsServer/IsClient/IsHost) + NetworkObject +
        // NetworkObjectId + OwnerClientId. Qualquer troca invalida
        // os componentes na hora e avança Generation.
        //
        // Respawn do template NÃO troca o objeto: o mesmo
        // NetworkObject (mesmo id/dono) só muda LifeState
        // Eliminated -> Respawned, teleporta e restaura a vida
        // (GameManager.RespawnRoutine). Por isso a identidade inclui
        // uma época de vida: toda transição de LifeState observada
        // (evento OnLifeStateChanged do State cacheado, com o poll
        // de Resolve como rede de segurança) avança Generation —
        // morrer avança, renascer avança de novo, e um ciclo
        // morte+respawn inteiro entre dois polls também avança
        // (o evento não depende de poll). Um despawn+respawn de
        // rede do mesmo objeto entre polls (pool, mesmo id/dono/
        // LifeState) também avança: o OnNetworkSpawn do State
        // republica o valor atual e, já assinados, esse replay com
        // o MESMO valor só pode ser uma nova época de spawn — o
        // NetworkVariable não dispara OnValueChanged sem mudança
        // e o dono local não recebe o próprio delta. Sem
        // CorePlayerState no prefab essa época não existe e resta
        // só a identidade do spawn; o template sempre tem o
        // componente.
        //
        // Morte por HP também é época, mesmo sem LifeState: o
        // predicado de morto inclui vida zerada, mas o token só
        // seguia o LifeState — HP zerado com LifeState ainda ativo
        // (depleted sem listener/GameManager, autoHandleLifecycle
        // desligado sem quem elimine, cura de Regeneration
        // revivendo sem passar por Eliminated) era um ciclo
        // morte+revive inteiro invisível p/ quem só faz polling de
        // Generation (joystick/aim/backpack segurados atravessavam
        // a morte sem reset). ObserveHealth fecha isso com poll do
        // Stats.IsAlive no Resolve (stat primário = Health nos
        // StatsConfig do template; atualizado síncrono no
        // OnListChanged, default true pré-spawn — sem ler
        // GetCurrentValue, que logaria warning/alocaria string com
        // o runtime stat ainda ausente e leria morto no spawn).
        // Coalescência p/ não avançar 2x nem flicker: no fluxo
        // normal HP zera e Eliminated chega na mesma pilha — quem
        // sinaliza é o LifeState e o poll de HP só atualiza a
        // baseline; se um poll cair entre o HP zerar e o
        // Eliminated (listener do depleted), o HP sinaliza e o
        // Eliminated seguinte é consumido sem avançar de novo.
        // Idem no revive: cura+Respawned na mesma pilha sinaliza
        // 1x pelo LifeState; revive com LifeState ativo (sem
        // eliminação) sinaliza pelo HP. Morte+revive de HP
        // inteiros entre dois polls continua invisível (não há
        // evento C# no CoreStatsHandler p/ assinar) — quem cobre o
        // ciclo real do template é o LifeState.
        //
        // Sessão: shutdown/desconexão e um novo Start no mesmo
        // NetworkManager (objeto poolado, mesmo papel/id/dono na
        // reconexão) também quebram a identidade, mesmo que nenhum
        // poll tenha visto o intervalo sem jogador — os callbacks
        // do manager assinados 1x por instância de manager limpam
        // o cache e avançam Generation na borda. Assinatura e
        // delegates são alocados só na troca de manager/componente,
        // nunca por frame. Shutdown() sozinho NÃO dispara esses
        // callbacks na hora: ele só agenda o fim (ShutdownInProgress)
        // e o NGO processa depois — no host com clientes remotos, o
        // shutdown gracioso espera desconectar todos (até 5 s) antes
        // do OnPreShutdown, com IsListening/PlayerObject ainda
        // válidos. Sem o gate de ShutdownInProgress no Resolve, esse
        // intervalo inteiro lia como jogador vivo (snapshot aceito,
        // Generation parada, input liberado voltando ao menu); com
        // ele, o pedido de shutdown já é ausência: ClearCache avança
        // Generation uma vez e o OnPreShutdown tardio vira no-op.
        // Shutdown não tem cancelamento, então não há flicker de
        // volta — a próxima identidade só vem de um novo Start.
        // Disparo em voo no MESMO manager: o token de assinatura
        // não distingue sessões do mesmo manager. Um handler
        // anterior na invocação de OnClientStopped/OnServerStopped
        // pode reiniciar a sessão (StartHost/StartClient síncrono,
        // IsListening já true) e amostrar a identidade nova antes
        // do nosso handler de parada rodar — sem guarda, ele
        // limparia a identidade da sessão nova e Generation
        // avançaria duas vezes sem troca de época (reset espúrio
        // de quem amostrou no restart). O disconnect do host tem
        // a mesma janela sem a guarda dos Stopped: ele dispara
        // dentro do ShutdownInternal já com IsListening=false,
        // então handler anterior pode reiniciar e amostrar a
        // sessão nova antes do nosso handler — que, sem a guarda
        // em HandleClientDisconnected, armava o latch contra a
        // identidade nova (tupla poolada ou bloqueio total no
        // restart como cliente) e o HUD ficava cego p/ sempre:
        // o Start da sessão nova já passou e o gate está aberto,
        // nada mais soltava o latch. Idem no Start: no host o
        // NGO spawna o jogador ANTES de OnServerStarted/
        // OnClientStarted (HandleConnectionApproval dentro de
        // StartHost), então handler anterior pode amostrar a
        // identidade nova antes do nosso HandleSessionStarted.
        // A época de fim de sessão abaixo distingue os casos:
        // identidade amostrada depois de um fim de sessão
        // observado (carimbo maior que o do último Start) é da
        // sessão que está começando e não é limpa; identidade com
        // carimbo velho é resto da sessão anterior (parada não
        // vista) e continua sendo limpa no Start. No 1º Start
        // observado o carimbo ainda é 0 == último Start, mas se a
        // assinatura foi feita com o manager parado (menu) a
        // identidade cacheada só pode ter sido amostrada já na
        // sessão que começa (parado não há jogador válido) e
        // também não é limpa — sem isso ela era limpa e
        // reamostrada no poll seguinte (Generation avançando à
        // toa p/ quem amostrou no dispatch).
        //
        // Ressurreição no dispatch de fim: limpar o cache no
        // callback não basta. No disconnect do cliente o NGO
        // dispara OnClientDisconnectCallback ANTES de chamar
        // Shutdown(true) — IsListening=true, ShutdownInProgress=
        // false e PlayerObject ainda spawnado — e no
        // ShutdownInternal direto (OnDestroy/falha de start) o
        // OnPreShutdown roda com o gate ainda passando. Handler
        // posterior ao nosso no mesmo dispatch (ou no
        // OnConnectionEvent logo em seguida) que lesse o HUD
        // reamostrava o jogador da sessão morta: Exists/IsAlive
        // true depois do fim, Generation avançando de novo e a
        // identidade renascendo carimbada com a época nova. O
        // latch de fim abaixo barra a reamostra da mesma tupla
        // (ou de qualquer jogador, se nada estava cacheado p/
        // capturar a tupla) até o próximo Start tratado ou até
        // um Resolve observar o gate fechado (shutdown pedido/
        // não-listening), que é quando o próprio gate já barra.
        // Tupla diferente é jogador novo e amostra normal. Custo
        // aceito: handler anterior ao nosso no dispatch de Start
        // de uma reconexão com a MESMA tupla (pool) e sem nenhum
        // Resolve no intervalo vê ausência até o nosso handler
        // soltar o latch — direção segura, nunca jogador morto;
        // amostrar depois que o Start retorna já funciona.
        //
        // PlayerObject sozinho NÃO basta: no despawn sem destroy o
        // NGO mantém LocalClient.PlayerObject apontando para o
        // objeto morto (só limpa quando destrói). O gate abaixo é
        // IsSpawned + IsPlayerObject + dono == cliente local —
        // exatamente a definição de NetworkObject.IsLocalPlayer,
        // escrita à mão para não dereferenciar o NetworkManager
        // dono interno (que IsLocalPlayer acessa sem checar) num
        // objeto em estado transitório. No spawn não há flicker: o
        // NGO marca IsSpawned antes de atribuir PlayerObject, então
        // jogador válido nunca aparece como null por um frame (quem
        // trata null como "saiu da partida", ex.: KillFeed/
        // Hitmarker, não dispara à toa).
        //
        // Sem jogador (menu, late-join aguardando spawn, despawn):
        // nada é cacheado como definitivo — nem o null. O cache
        // anterior é limpo explicitamente (referência destruída do
        // Unity compara == null e vazaria como "válida" em
        // comparações de identidade) e o próximo acesso tenta de
        // novo pela mesma cadeia O(1).
        //
        // Retry de componente ausente: no máximo 1 GetComponent a
        // cada N frames por componente (não 1 por consumidor por
        // frame), mas sem negative-cache definitivo — componente
        // adicionado tardiamente é encontrado em até N frames.
        // Componente destruído/trocado no mesmo objeto vira
        // fake-null: a 1ª leitura re-resolve na hora (o miss-frame
        // é resetado no sucesso) e, se o substituto ainda não
        // existe, entra no mesmo throttle. Perda, troca E 1ª
        // aquisição (Stats e State) avançam Generation uma vez
        // cada — quem vinculou pelo token precisa saber que o
        // componente morreu mesmo se nenhum substituto aparecer, e
        // de novo quando o substituto chegar. A 1ª aquisição no
        // spawn normal cai no mesmo Resolve da troca de identidade
        // e os avanços coalescem (ninguém observa o token
        // intermediário); a aquisição TARDIA (componente adicionado
        // depois, ou só encontrado no retry) precisa avançar por
        // si — sem isso, quem só faz polling de Generation e
        // vinculou com Stats/State null nunca saberia que o
        // componente chegou (e um morte+respawn inteiro ocorrido
        // antes de o State aparecer só é sinalizado nessa chegada).
        // Stats e State são garantidos dentro do próprio Resolve,
        // então polling só de Generation já observa perda/troca dos
        // dois; estacionário, isso é só o teste fake-null de cada
        // campo cacheado.
        //
        // Tudo aqui assume a main thread (como o resto do HUD);
        // Generation é int e só repete após 2^32 transições.
        private const int ComponentRetryFrames = 30;
        private const int NeverMissed = int.MinValue;

        private static NetworkManager s_Manager;
        private static NetworkObject s_Player;
        private static ulong s_NetworkObjectId;
        private static ulong s_OwnerClientId;
        private static int s_SessionRole;
        private static GameObject s_Object;
        private static CoreStatsHandler s_Stats;
        private static CorePlayerState s_State;
        private static int s_StatsMissFrame = NeverMissed;
        private static int s_StateMissFrame = NeverMissed;
        // Perda do componente cacheado já sinalizada em Generation
        // (não avança de novo a cada poll enquanto o substituto
        // não chega; resetado na aquisição/troca de identidade).
        private static bool s_StatsLossSignaled;
        private static bool s_StateLossSignaled;
        private static PlayerLifeState s_LifeState;
        private static bool s_HasLifeState;
        // Época de morte por HP (ver nota acima): baseline do
        // Stats.IsAlive já observada e se o revive dela ainda deve
        // avançar Generation. Pending só fica true quando a morte
        // por HP foi sinalizada pelo HP (LifeState ativo) ou o
        // LifeState voltou a ativo com HP ainda zerado; morte
        // sinalizada pelo Eliminated deixa pending false, p/ o
        // revive+Respawned não avançar 2x. Resetado em troca de
        // identidade/Stats e no replay de despawn+respawn: a
        // 1ª observação vira baseline (quem sinalizou foi a
        // identidade/aquisição/replay), sem avanço extra.
        private static bool s_HealthDead;
        private static bool s_HasHealthDead;
        private static bool s_HealthRevivePending;
        // Instância de Stats cujo stat runtime Health já foi
        // confirmado presente (GetHealthCore): sem isso, Stats
        // pré-spawn/tardio/substituto (definição existe, runtime
        // ainda não) lia GetCurrentValue=0 com warning a cada
        // leitura e IsDead=true fantasma, enquanto ObserveHealth
        // lia IsAlive default true. Miss frame limita a
        // re-confirmação ao mesmo throttle de componente.
        private static CoreStatsHandler s_HealthRuntimeStats;
        private static int s_HealthRuntimeMissFrame = NeverMissed;
        private static int s_Generation;
        // Época de fim de sessão observada (PreShutdown/Stopped/
        // desconexão local incrementam), carimbo da identidade
        // cacheada e época vigente no último Start tratado.
        // Identidade com carimbo > s_StartedEpoch foi amostrada
        // depois de um fim de sessão observado, ou seja, já é da
        // sessão nova (restart dentro do dispatch de parada, ou
        // amostra de handler anterior no dispatch de Start do
        // host) e o Start não a limpa; carimbo <= é resto da
        // sessão anterior e o Start limpa como antes.
        private static int s_SessionEndEpoch;
        private static int s_IdentityEpoch;
        private static int s_StartedEpoch;
        private static bool s_HasObservedStart;
        // Assinatura vigente foi feita com o manager parado:
        // identidade cacheada no 1º Start observado é da sessão
        // que começa (ver nota de sessão acima).
        private static bool s_SubscribedWhileNotListening;
        // Latch de fim de sessão: tupla da identidade limpa no
        // fim (ou bloqueio total, se nada estava cacheado) que o
        // Resolve não reamostra até o próximo Start/gate fechado.
        private static bool s_SessionEndedLatch;
        private static bool s_LatchBlocksAll;
        private static NetworkManager s_LatchManager;
        private static NetworkObject s_LatchPlayer;
        private static ulong s_LatchNetworkObjectId;
        private static ulong s_LatchOwnerClientId;
        private static int s_LatchRole;

        // Manager atualmente assinado p/ quebra de sessão (pode
        // existir sem jogador: menu com Singleton vivo). Separado
        // de s_Manager, que é o manager da identidade cacheada.
        private static NetworkManager s_SubscribedManager;

        // Assinaturas vigentes (delegates guardados p/ o -= exato)
        // + token de época de cada assinatura. O token existe
        // porque o -= NÃO impede disparo já em voo: a lista de
        // invocação de um evento é um snapshot imutável, então se
        // um handler anterior na mesma invocação trocar o
        // componente/manager (despawn, shutdown, reconexão
        // síncronos), o nosso handler antigo ainda dispara depois
        // — sem o token ele escreveria LifeState velho sobre a
        // identidade nova ou limparia a sessão nova. Cada closure
        // captura o token da sua época e se ignora se ele não for
        // mais o vigente. Closures/delegates/token são alocados só
        // na troca de manager/componente — nunca por frame.
        private static Action<PlayerLifeState> s_LifeStateSubscription;
        private static object s_LifeStateSubscriptionToken;
        private static Action s_PreShutdownSubscription;
        private static Action<bool> s_ServerStoppedSubscription;
        private static Action<bool> s_ClientStoppedSubscription;
        private static Action s_ClientStartedSubscription;
        private static Action<ulong> s_ClientDisconnectedSubscription;
        private static object s_SessionSubscriptionToken;

        /// <summary>
        /// Token monotônico do spawn resolvido: muda sempre que o
        /// jogador local aparece, some, troca de identidade/sessão,
        /// muda de LifeState (morrer e renascer — inclusive no
        /// mesmo GameObject, sem despawn — avançam o token),
        /// morre/revive só por HP com o LifeState ativo (coalescido
        /// com a transição de LifeState do mesmo ciclo: 1 avanço
        /// por morte e 1 por revive, nunca 2),
        /// sofre despawn+respawn de rede reusando o objeto, ou
        /// perde/troca/adquire (inclusive tardiamente) o
        /// Stats/State cacheado.
        /// Comparar o int guardado com o atual detecta respawn
        /// mesmo reusando o mesmo GameObject. A leitura resolve o
        /// jogador (O(1), sem alocação estacionária), então polling
        /// só deste token já observa as trocas.
        /// </summary>
        public static int Generation
        {
            get { Resolve(); return s_Generation; }
        }

        // Desassina do State cacheado e invalida o token: disparo
        // em voo da assinatura antiga (snapshot de invocação) se
        // ignora pelo token, mesmo que uma identidade nova já
        // tenha assinado outro State.
        private static void UnsubscribeLifeState()
        {
            // ReferenceEquals, não ==: componente destruído
            // (fake-null) ainda tem o campo do evento no lado
            // gerenciado e o -= precisa acontecer p/ ele não
            // disparar sobre a próxima identidade se for reusado.
            if (!ReferenceEquals(s_State, null)
                && s_LifeStateSubscription != null)
                s_State.OnLifeStateChanged -= s_LifeStateSubscription;
            s_LifeStateSubscription = null;
            s_LifeStateSubscriptionToken = null;
        }

        // Baseline de HP volta a desconhecida: a próxima observação
        // não avança por si (identidade/aquisição/replay já
        // sinalizaram a época nova).
        private static void ResetHealthEpoch()
        {
            s_HealthDead = false;
            s_HasHealthDead = false;
            s_HealthRevivePending = false;
            // Não reter Stats de identidade/época anterior nem
            // herdar a confirmação de runtime dele.
            s_HealthRuntimeStats = null;
            s_HealthRuntimeMissFrame = NeverMissed;
        }

        // Limpa a identidade cacheada e avança Generation uma vez.
        // Idempotente: sem identidade, não avança (vários callbacks
        // de parada da mesma sessão = uma quebra só).
        private static void ClearCache()
        {
            if (ReferenceEquals(s_Player, null)
                && ReferenceEquals(s_Manager, null))
                return;
            UnsubscribeLifeState();
            s_Manager = null;
            s_Player = null;
            s_NetworkObjectId = 0;
            s_OwnerClientId = 0;
            s_SessionRole = 0;
            s_Object = null;
            s_Stats = null;
            s_State = null;
            s_StatsMissFrame = NeverMissed;
            s_StateMissFrame = NeverMissed;
            s_StatsLossSignaled = false;
            s_StateLossSignaled = false;
            s_HasLifeState = false;
            ResetHealthEpoch();
            s_Generation++;
        }

        // ---- Quebra de sessão (callbacks do NetworkManager) ----
        // Rodam na main thread, fora de Resolve: só escrevem campos
        // estáticos. O próximo acesso re-resolve do zero.

        private static void ClearSessionEndedLatch()
        {
            s_SessionEndedLatch = false;
            s_LatchBlocksAll = false;
            s_LatchManager = null;
            s_LatchPlayer = null;
            s_LatchNetworkObjectId = 0;
            s_LatchOwnerClientId = 0;
            s_LatchRole = 0;
        }

        // Fim de sessão observado: marca a época e arma o latch
        // antes de limpar, p/ handler posterior neste dispatch
        // não reamostrar o jogador morto (ver nota de sessão).
        // Sem identidade cacheada não há tupla p/ capturar: o
        // latch bloqueia qualquer amostra até o próximo Start/
        // gate fechado — amostrar no dispatch de fim nunca é
        // jogador de sessão nova, o Start dela ainda não rodou.
        // Fins repetidos da mesma sessão (disconnect ->
        // PreShutdown -> Stopped) mantêm a tupla original.
        private static void HandleSessionEnded()
        {
            s_SessionEndEpoch++;
            if (!ReferenceEquals(s_Player, null))
            {
                s_LatchBlocksAll = false;
                s_LatchManager = s_Manager;
                s_LatchPlayer = s_Player;
                s_LatchNetworkObjectId = s_NetworkObjectId;
                s_LatchOwnerClientId = s_OwnerClientId;
                s_LatchRole = s_SessionRole;
            }
            else if (!s_SessionEndedLatch)
            {
                s_LatchBlocksAll = true;
                s_LatchManager = s_SubscribedManager;
                s_LatchPlayer = null;
                s_LatchNetworkObjectId = 0;
                s_LatchOwnerClientId = 0;
                s_LatchRole = 0;
            }
            s_SessionEndedLatch = true;
            ClearCache();
        }

        private static void HandleSessionStarted()
        {
            // Identidade cacheada com carimbo posterior ao último
            // Start já é da sessão que está começando: no host o
            // jogador spawna antes do OnServerStarted/
            // OnClientStarted e um handler anterior neste dispatch
            // pode tê-la amostrado. Idem no 1º Start observado com
            // assinatura feita no menu (carimbo 0, mas parado não
            // há jogador válido p/ ter amostrado antes). Resolve
            // valida sem limpar se ela continua sendo o jogador
            // local (se trocou/caiu, o próprio Resolve avança
            // Generation). Carimbo velho = resto da sessão
            // anterior no mesmo manager (a parada não foi vista)
            // e limpa como antes. O latch solta aqui: é o Start
            // da sessão nova, amostrar volta a ser legítimo.
            bool keep = !ReferenceEquals(s_Player, null)
                && (s_IdentityEpoch > s_StartedEpoch
                    || (!s_HasObservedStart
                        && s_SubscribedWhileNotListening
                        && ReferenceEquals(s_Manager,
                            s_SubscribedManager)));
            ClearSessionEndedLatch();
            if (keep)
                Resolve();
            else
                ClearCache();
            s_StartedEpoch = s_SessionEndEpoch;
            s_HasObservedStart = true;
        }

        private static void HandleClientDisconnected(
            NetworkManager nm, ulong clientId)
        {
            // No host isto também dispara p/ clientes remotos:
            // só a desconexão do próprio cliente local quebra a
            // identidade. Vale mesmo com o cache vazio (identidade
            // nunca amostrada ou já limpa por poll): sem armar o
            // latch aqui, handler posterior neste dispatch
            // amostria o jogador morto, pois o NGO só chama
            // Shutdown(true) depois que o dispatch retorna. No
            // shutdown do host o NGO invoca com o LocalClientId.
            if (nm == null || clientId != nm.LocalClientId)
                return;
            // Disconnect em voo da sessão anterior após restart
            // síncrono de handler anterior neste dispatch (ver
            // nota de sessão no topo): não é o fim da sessão
            // vigente e armar o latch aqui cegava o HUD p/ sempre
            // (Start já passou, gate aberto). Distingue do fim
            // legítimo pelo estado: disconnect local de host/
            // servidor só é legítimo com shutdown pedido
            // (OnClientDisconnectFromServer) ou já não-listening
            // (ShutdownInternal) — listening sem shutdown é a
            // sessão nova. Restart como cliente ainda tem
            // LocalClientId == ServerClientId (aprovação
            // pendente, ids remotos começam em 1) e nada
            // cacheado; o disconnect legítimo pré-aprovação
            // também cai aqui, mas sem jogador spawnado quem
            // barra é o gate do Shutdown(true) seguinte e o
            // latch do OnPreShutdown. Cliente aprovado
            // (clientId >= 1) nunca é pulado.
            if (nm.IsListening && !nm.ShutdownInProgress
                && (nm.IsServer
                    || (clientId == NetworkManager.ServerClientId
                        && ReferenceEquals(s_Player, null))))
                return;
            HandleSessionEnded();
        }

        private static void EnsureSessionSubscription(NetworkManager nm)
        {
            if (ReferenceEquals(s_SubscribedManager, nm)) return;

            var old = s_SubscribedManager;
            s_SubscribedManager = nm;
            // Latch é da sessão do manager anterior: manager novo
            // (ou nenhum) não herda o bloqueio, e a identidade
            // antiga cai no gate/troca do próprio Resolve.
            ClearSessionEndedLatch();
            s_SubscribedWhileNotListening =
                nm != null && !nm.IsListening;
            // Start observado é por manager: sem resetar, o 1º
            // Start de um manager novo (recriado entre partidas,
            // fim do anterior não observado) limpava a identidade
            // que handler anterior acabou de amostrar neste
            // dispatch e o poll seguinte reamostrava — Generation
            // avançando 4x sem troca de época. Identidade do
            // manager anterior não entra no keep especial
            // (s_Manager != assinado) e cai no ClearCache.
            s_HasObservedStart = false;
            s_StartedEpoch = s_SessionEndEpoch;
            // Invalida a época anterior antes de desassinar:
            // disparo em voo do manager antigo (snapshot de
            // invocação, com troca de Singleton por handler
            // anterior na mesma invocação) não pode limpar a
            // identidade da sessão nova. Vale mesmo se o Singleton
            // voltar a ser o mesmo manager depois: a época é outra.
            s_SessionSubscriptionToken = null;
            if (old != null)
            {
                // old fake-null (destruído): as assinaturas morreram
                // com ele; desassinar é desnecessário.
                old.OnPreShutdown -= s_PreShutdownSubscription;
                old.OnServerStopped -= s_ServerStoppedSubscription;
                old.OnClientStopped -= s_ClientStoppedSubscription;
                old.OnClientStarted -= s_ClientStartedSubscription;
                old.OnClientDisconnectCallback -=
                    s_ClientDisconnectedSubscription;
            }
            s_PreShutdownSubscription = null;
            s_ServerStoppedSubscription = null;
            s_ClientStoppedSubscription = null;
            s_ClientStartedSubscription = null;
            s_ClientDisconnectedSubscription = null;
            if (nm != null)
            {
                var token = new object();
                s_SessionSubscriptionToken = token;
                s_PreShutdownSubscription = () =>
                {
                    if (ReferenceEquals(s_SessionSubscriptionToken, token))
                        HandleSessionEnded();
                };
                // Stopped em voo após restart síncrono de handler
                // anterior no mesmo dispatch: IsListening já é da
                // sessão nova e este callback é da anterior — não
                // limpa a identidade nova nem marca fim de sessão
                // (o fim da nova sessão terá os próprios callbacks;
                // se ela já pediu shutdown, o gate de
                // ShutdownInProgress no Resolve solta a identidade).
                // Na parada normal IsListening é false aqui.
                s_ServerStoppedSubscription = _ =>
                {
                    if (ReferenceEquals(s_SessionSubscriptionToken, token)
                        && !(nm != null && nm.IsListening))
                        HandleSessionEnded();
                };
                s_ClientStoppedSubscription = _ =>
                {
                    if (ReferenceEquals(s_SessionSubscriptionToken, token)
                        && !(nm != null && nm.IsListening))
                        HandleSessionEnded();
                };
                // Só OnClientStarted trata o Start: o jogador local
                // é do lado cliente e no host o NGO dispara
                // OnServerStarted E OnClientStarted — tratar os
                // dois faria o segundo limpar a identidade nova que
                // o primeiro acabou de manter (carimbo já não é
                // maior que s_StartedEpoch). Start só-servidor não
                // tem jogador local; resto de sessão anterior cai
                // no gate/papel do próximo Resolve.
                s_ClientStartedSubscription = () =>
                {
                    if (ReferenceEquals(s_SessionSubscriptionToken, token))
                        HandleSessionStarted();
                };
                s_ClientDisconnectedSubscription = clientId =>
                {
                    if (ReferenceEquals(s_SessionSubscriptionToken, token))
                        HandleClientDisconnected(nm, clientId);
                };
                nm.OnPreShutdown += s_PreShutdownSubscription;
                nm.OnServerStopped += s_ServerStoppedSubscription;
                nm.OnClientStopped += s_ClientStoppedSubscription;
                nm.OnClientStarted += s_ClientStartedSubscription;
                nm.OnClientDisconnectCallback +=
                    s_ClientDisconnectedSubscription;
            }
        }

        // Transição real de LifeState (evento ou poll do Resolve):
        // avança Generation, exceto o Eliminated de uma morte por
        // HP que o poll já sinalizou (pending) — é o mesmo ciclo,
        // avançar de novo invalidaria quem amostrou o token entre
        // o HP zerar e o Eliminated. Voltar a ativo com HP ainda
        // zerado arma o pending: o revive por HP depois é a
        // transição morto->vivo que falta sinalizar.
        // HP morto AGORA (não a baseline, que pode estar velha:
        // cura+Respawned na mesma pilha chega aqui com a baseline
        // ainda morta e armar o pending avançaria 2x no poll).
        private static bool CurrentHealthDead(out bool known)
        {
            known = s_Stats != null
                && s_Stats.GetMaxValue(StatKeys.Health) > 0f;
            return known && !s_Stats.IsAlive;
        }

        private static void NoteLifeStateTransition(
            PlayerLifeState newState)
        {
            s_LifeState = newState;
            s_HasLifeState = true;
            bool healthDead = CurrentHealthDead(out bool known);
            if (newState == PlayerLifeState.Eliminated
                && s_HealthRevivePending && known && healthDead)
            {
                s_HealthRevivePending = false;
                return;
            }
            // Ativo com HP ainda zerado arma o pending; qualquer
            // outro caso conhecido desarma (o revive já veio ou
            // quem sinaliza é o LifeState).
            if (known)
                s_HealthRevivePending =
                    newState != PlayerLifeState.Eliminated
                    && healthDead;
            s_Generation++;
        }

        private static void HandleLifeStateChanged(PlayerLifeState newState)
        {
            // O token da closure já barrou disparo de assinatura
            // substituída/em voo; este guard cobre só o estado sem
            // State cacheado (perda já sinalizada).
            if (s_State == null) return;
            if (!s_HasLifeState)
            {
                s_LifeState = newState;
                s_HasLifeState = true;
                if (newState == PlayerLifeState.Eliminated)
                    s_HealthRevivePending = false;
                return;
            }
            if (newState != s_LifeState)
            {
                NoteLifeStateTransition(newState);
                return;
            }
            // Mesmo valor já conhecido: não é transição (o
            // NetworkVariable suprime OnValueChanged sem mudança
            // e o dono local não recebe o próprio delta) — é o
            // replay do OnNetworkSpawn do State, ou seja, o objeto
            // sofreu despawn+respawn de rede entre polls reusando
            // identidade/LifeState. Nova época de spawn: avança
            // igual a uma transição. (Um disparo redundante
            // hipotético só avançaria à toa — direção segura:
            // consumidores re-vinculam/resetam.) A baseline de HP
            // reseta junto: HP que mudou durante o despawn vira
            // baseline da época nova, sem avanço extra no próximo
            // poll invalidando quem amostrou no replay.
            ResetHealthEpoch();
            s_Generation++;
        }

        // Época de morte/revive por HP (ver nota no topo). Pressupõe
        // identidade válida e EnsureStats/EnsureState já rodados no
        // Resolve. Estacionário: 1 lookup de dicionário (max) + 1
        // leitura de campo (IsAlive), sem alocação/log. HP
        // desconhecido (sem Stats ou max 0) não é morte nem revive:
        // baseline reseta e quem decide é o LifeState.
        private static void ObserveHealth(CorePlayerState state)
        {
            bool healthDead = CurrentHealthDead(out bool known);
            if (!known)
            {
                ResetHealthEpoch();
                return;
            }
            bool lifeDead = state != null && !state.IsActive;
            if (!s_HasHealthDead)
            {
                // 1ª observação da época: baseline, sem avanço (a
                // identidade/aquisição/replay já sinalizou). Morto
                // por HP com LifeState ativo arma o pending p/ o
                // revive avançar; com Eliminated, quem sinaliza o
                // revive é o Respawned.
                s_HealthDead = healthDead;
                s_HasHealthDead = true;
                s_HealthRevivePending = healthDead && !lifeDead;
                return;
            }
            if (healthDead == s_HealthDead) return;
            s_HealthDead = healthDead;
            if (healthDead)
            {
                // Morte por HP: com Eliminated já vigente o ciclo
                // já foi sinalizado pelo LifeState (fluxo normal,
                // mesma pilha) — só baseline. Com LifeState ativo
                // (ou sem State) é época nova: avança e arma o
                // pending p/ consumir o Eliminated tardio e p/
                // sinalizar o revive.
                if (lifeDead)
                {
                    s_HealthRevivePending = false;
                    return;
                }
                s_HealthRevivePending = true;
                s_Generation++;
                return;
            }
            // Revive por HP: só avança se a morte foi sinalizada
            // pelo HP (pending) e o LifeState já está ativo. Com
            // Eliminated vigente, quem sinaliza é o Respawned
            // seguinte; sem pending, o Respawned já sinalizou.
            if (s_HealthRevivePending && !lifeDead)
                s_Generation++;
            s_HealthRevivePending = false;
        }

        /// <summary>Jogador local spawnado e válido, ou null se ainda não há (menu/late-join/despawn/shutdown pedido).</summary>
        private static NetworkObject Resolve()
        {
            var nm = NetworkManager.Singleton;
            EnsureSessionSubscription(nm);

            // ShutdownInProgress: pedido de shutdown já é ausência
            // (ver nota de sessão acima) — não esperar o NGO
            // processar o fim p/ soltar a identidade. Gate fechado
            // observado também solta o latch de fim: daqui em
            // diante quem barra a reamostra é o próprio gate, e a
            // próxima sessão pode amostrar já no dispatch de
            // Start.
            bool listening = nm != null && nm.IsListening
                && !nm.ShutdownInProgress;
            if (!listening) ClearSessionEndedLatch();
            var player = listening && nm.LocalClient != null
                ? nm.LocalClient.PlayerObject
                : null;

            // NetworkManager do objeto tem de ser o Singleton atual:
            // PlayerObject de um manager antigo (shutdown sem limpar
            // o LocalClient, dois managers na cena) não é o jogador
            // desta sessão, mesmo que continue spawnado nele.
            // (NetworkObject.NetworkManager cai p/ o Singleton se o
            // dono interno for null; nesse estado transitório quem
            // barra é o restante do gate + a identidade completa.)
            if (player == null || !player.IsSpawned || !player.IsPlayerObject
                || player.OwnerClientId != nm.LocalClientId
                || !ReferenceEquals(player.NetworkManager, nm))
            {
                ClearCache();
                return null;
            }

            int role = (nm.IsServer ? 1 : 0)
                | (nm.IsClient ? 2 : 0)
                | (nm.IsHost ? 4 : 0);

            // Latch de fim de sessão: jogador válido pelo gate mas
            // é a tupla que acabou de ser limpa no callback de fim
            // (disconnect/PreShutdown ainda com o gate passando) —
            // ausência, sem reamostrar nem avançar Generation de
            // novo (o fim já avançou). Tupla diferente é jogador
            // novo: solta o latch e amostra normal.
            if (s_SessionEndedLatch
                && ReferenceEquals(nm, s_LatchManager))
            {
                if (s_LatchBlocksAll
                    || (ReferenceEquals(s_LatchPlayer, player)
                        && s_LatchNetworkObjectId
                            == player.NetworkObjectId
                        && s_LatchOwnerClientId
                            == player.OwnerClientId
                        && s_LatchRole == role))
                {
                    ClearCache();
                    return null;
                }
                ClearSessionEndedLatch();
            }

            if (!ReferenceEquals(s_Manager, nm)
                || !ReferenceEquals(s_Player, player)
                || s_NetworkObjectId != player.NetworkObjectId
                || s_OwnerClientId != player.OwnerClientId
                || s_SessionRole != role)
            {
                UnsubscribeLifeState();
                s_Manager = nm;
                s_Player = player;
                s_NetworkObjectId = player.NetworkObjectId;
                s_OwnerClientId = player.OwnerClientId;
                s_SessionRole = role;
                s_IdentityEpoch = s_SessionEndEpoch;
                s_Object = player.gameObject;
                s_Stats = null;
                s_State = null;
                s_StatsMissFrame = NeverMissed;
                s_StateMissFrame = NeverMissed;
                s_StatsLossSignaled = false;
                s_StateLossSignaled = false;
                s_HasLifeState = false;
                ResetHealthEpoch();
                s_Generation++;
            }

            // Stats garantido aqui (não só sob demanda): perda/
            // troca dele avança Generation mesmo p/ quem só faz
            // polling do token. Estacionário: 1 teste fake-null.
            EnsureStats();

            // Época de vida: garante o State (1 GetComponent na
            // troca de identidade/retry; depois só leitura de campo
            // + valor do NetworkVariable) e observa a transição
            // mesmo se o evento tiver sido perdido.
            var state = EnsureState();
            if (state != null)
            {
                var life = state.LifeState;
                if (!s_HasLifeState)
                {
                    s_LifeState = life;
                    s_HasLifeState = true;
                }
                else if (life != s_LifeState)
                {
                    // Transição que o evento perdeu: mesma
                    // coalescência com a época de HP do caminho
                    // por evento.
                    NoteLifeStateTransition(life);
                }
            }

            // Época de HP depois do LifeState: no fluxo normal o
            // Eliminated/Respawned já sinalizou e aqui só a
            // baseline acompanha; morte/revive só por HP avança.
            ObserveHealth(state);
            return player;
        }

        public static GameObject Object
        {
            get
            {
                if (Resolve() == null) return null;
                // Normaliza fake-null p/ null de verdade: consumidor
                // que compara referência não guarda um objeto morto.
                return s_Object != null ? s_Object : null;
            }
        }

        /// <summary>Há jogador local spawnado (vivo ou morto). Sem jogador: false.</summary>
        public static bool Exists => Resolve() != null;

        /// <summary>
        /// Snapshot atômico (objeto + Generation de um único
        /// Resolve): ler Object e Generation em sequência resolve
        /// duas vezes e pode parear objeto de um spawn com token de
        /// outro se a troca cair entre as leituras. Retorna false
        /// sem jogador (objeto null, generation = token atual).
        /// </summary>
        public static bool TryGetSnapshot(out GameObject playerObject,
            out int generation)
        {
            Resolve();
            // Normaliza fake-null p/ null de verdade e deriva o
            // retorno dele: nunca true com objeto null (consumidor
            // que confia no bool dereferenciaria um objeto morto).
            playerObject = s_Object != null ? s_Object : null;
            generation = s_Generation;
            return playerObject != null;
        }

        /// <summary>
        /// Snapshot atômico completo (objeto + Stats + State +
        /// Generation de um único Resolve): ler Exists/State/Stats/
        /// Generation em sequência resolve várias vezes e pode
        /// parear componentes de um spawn/sessão com o token de
        /// outro se morte/respawn/reconexão cair entre as leituras.
        /// Resolve já garante Stats/State (com o throttle de retry),
        /// então aqui é só leitura de campo + normalização de
        /// fake-null — sem alocação no caminho estacionário.
        /// Retorna false sem jogador (tudo null, generation = token
        /// atual); com jogador, Stats/State podem vir null
        /// (componente ausente aguardando retry) sem invalidar o
        /// snapshot — o token já reflete perda/troca observada.
        /// </summary>
        public static bool TryGetSnapshot(out GameObject playerObject,
            out int generation, out CoreStatsHandler stats,
            out CorePlayerState state)
        {
            Resolve();
            playerObject = s_Object != null ? s_Object : null;
            if (playerObject == null)
            {
                stats = null;
                state = null;
                generation = s_Generation;
                return false;
            }
            stats = s_Stats != null ? s_Stats : null;
            state = s_State != null ? s_State : null;
            // Generation por último: é o token da época exata dos
            // campos acima (Resolve já avançou o que tinha de
            // avançar por identidade/sessão/respawn/perda).
            generation = s_Generation;
            return true;
        }

        private static bool RetryDue(int missFrame)
        {
            if (missFrame == NeverMissed) return true;
            int frame = Time.frameCount;
            // frame < missFrame: frameCount reiniciou (nova sessão
            // sem domain reload) ou deu wrap — tenta já, não espera
            // o contador alcançar um valor da sessão anterior. A
            // subtração também é segura no wrap de int.
            return frame < missFrame || frame - missFrame >= ComponentRetryFrames;
        }

        // Pressupõe identidade válida (Resolve acabou de rodar).
        private static CoreStatsHandler EnsureStats()
        {
            if (s_Stats != null) return s_Stats;
            if (!RetryDue(s_StatsMissFrame)) return null;

            // previous pode ser fake-null (componente destruído):
            // a referência é mantida até aqui p/ sinalizar a perda
            // uma vez só, mesmo sem substituto.
            var previous = s_Stats;
            var found = s_Object.GetComponent<CoreStatsHandler>();
            if (found == null)
            {
                s_StatsMissFrame = Time.frameCount;
                if (!ReferenceEquals(previous, null)
                    && !s_StatsLossSignaled)
                {
                    s_StatsLossSignaled = true;
                    // Sem Stats não há época de HP: baseline do
                    // componente morto não vaza p/ o substituto.
                    ResetHealthEpoch();
                    s_Generation++;
                }
                return null;
            }
            // Componente novo = baseline de HP nova (a aquisição
            // abaixo já sinaliza a época; ObserveHealth só grava).
            ResetHealthEpoch();
            s_Stats = found;
            s_StatsMissFrame = NeverMissed;
            s_StatsLossSignaled = false;
            // Aquisição (1ª, tardia ou substituto) sempre avança:
            // no spawn normal coalesce com a troca de identidade
            // no mesmo Resolve; tardia, é o único sinal p/ quem só
            // faz polling de Generation e vinculou com Stats null.
            s_Generation++;
            return found;
        }

        // Pressupõe identidade válida (Resolve acabou de rodar).
        private static CorePlayerState EnsureState()
        {
            if (s_State != null) return s_State;
            if (!RetryDue(s_StateMissFrame)) return null;

            // previous pode ser fake-null (componente destruído):
            // a referência é mantida até aqui p/ detectar a troca
            // de instância, que avança Generation.
            var previous = s_State;
            var found = s_Object.GetComponent<CorePlayerState>();
            if (found == null)
            {
                s_StateMissFrame = Time.frameCount;
                // Perda sem substituto também avança (1x): quem
                // vinculou pelo token não pode seguir com o State
                // morto só porque nada novo apareceu. Desassina e
                // invalida o token já aqui: o componente destruído
                // não pode disparar (nem em voo) sobre a próxima
                // aquisição. s_State mantém a referência fake-null
                // p/ a troca ser detectada quando o substituto vier.
                if (!ReferenceEquals(previous, null)
                    && !s_StateLossSignaled)
                {
                    s_StateLossSignaled = true;
                    UnsubscribeLifeState();
                    // Sem State, o revive por HP é a única
                    // transição morto->vivo observável.
                    if (CurrentHealthDead(out bool known) && known)
                        s_HealthRevivePending = true;
                    s_Generation++;
                }
                return null;
            }
            // Troca: desassina do anterior (pode ser fake-null; o
            // -= gerenciado ainda vale) e invalida o token dele
            // antes de assinar o novo. Na 1ª aquisição não há
            // assinatura anterior (token já null).
            if (!ReferenceEquals(previous, null))
                UnsubscribeLifeState();
            s_State = found;
            s_StateMissFrame = NeverMissed;
            s_StateLossSignaled = false;
            var token = new object();
            s_LifeStateSubscriptionToken = token;
            s_LifeStateSubscription = newState =>
            {
                if (ReferenceEquals(s_LifeStateSubscriptionToken, token))
                    HandleLifeStateChanged(newState);
            };
            found.OnLifeStateChanged += s_LifeStateSubscription;

            // Aquisição (1ª, tardia ou substituto) sempre avança,
            // como no Stats: coalesce no spawn normal e sinaliza
            // a chegada tardia — inclusive um morte+respawn
            // inteiro ocorrido antes de o State existir/ser
            // encontrado, que nenhum evento pôde reportar.
            s_Generation++;
            s_LifeState = found.LifeState;
            s_HasLifeState = true;
            // Baseline de LifeState nova reconcilia o pending de
            // HP: Eliminated consome a morte já sinalizada pelo
            // HP; ativo com HP zerado arma o revive por HP.
            if (found.LifeState == PlayerLifeState.Eliminated)
                s_HealthRevivePending = false;
            else if (CurrentHealthDead(out bool known) && known)
                s_HealthRevivePending = true;
            return found;
        }

        public static CoreStatsHandler Stats
        {
            get
            {
                if (Resolve() == null) return null;
                var stats = EnsureStats();
                return stats != null ? stats : null;
            }
        }

        public static CorePlayerState State
        {
            get
            {
                if (Resolve() == null) return null;
                var state = EnsureState();
                return state != null ? state : null;
            }
        }

        // Pressupõe identidade válida. Vida desconhecida (sem Stats,
        // sem stat Health definido: max 0, ou definição presente
        // mas runtime ainda ausente — Stats pré-spawn, adicionado
        // tardiamente ou substituto cujo OnNetworkSpawn não rodou)
        // sai 0/0 — nunca chama GetCurrentValue nesses casos, que
        // logaria warning com string alocada a cada leitura
        // estacionária e leria 0/max = morto fantasma enquanto
        // ObserveHealth lê IsAlive (default true pré-spawn).
        // A presença do runtime é confirmada 1x por instância de
        // Stats via GetAllStats (enumeração só na confirmação/
        // retry throttled, nunca no caminho estacionário); sem
        // confirmação e IsAlive=false o primário já depletou
        // (UpdateAliveState rodou) e 0/max é a leitura certa sem
        // tocar GetCurrentValue.
        private static void GetHealthCore(out float current, out float max)
        {
            var stats = EnsureStats();
            if (stats == null) { current = 0f; max = 0f; return; }
            max = stats.GetMaxValue(StatKeys.Health);
            if (!(max > 0f)) { current = 0f; max = 0f; return; }
            if (!ReferenceEquals(s_HealthRuntimeStats, stats))
            {
                if (!stats.IsAlive) { current = 0f; return; }
                if (!RetryDue(s_HealthRuntimeMissFrame))
                {
                    current = 0f;
                    max = 0f;
                    return;
                }
                bool present = false;
                foreach (var entry in stats.GetAllStats())
                {
                    if (entry.name == "Health")
                    {
                        present = true;
                        break;
                    }
                }
                if (!present)
                {
                    s_HealthRuntimeMissFrame = Time.frameCount;
                    current = 0f;
                    max = 0f;
                    return;
                }
                s_HealthRuntimeStats = stats;
                s_HealthRuntimeMissFrame = NeverMissed;
            }
            current = stats.GetCurrentValue(StatKeys.Health);
            // NaN não propaga p/ HUD/predicados: stat corrompido
            // lê como vida zerada (morto), não como vivo eterno.
            if (float.IsNaN(current)) current = 0f;
        }

        /// <summary>Vida atual/máxima do jogador local (0/0 se indisponível).</summary>
        public static void GetHealth(out float current, out float max)
        {
            if (Resolve() == null) { current = 0f; max = 0f; return; }
            GetHealthCore(out current, out max);
        }

        // ---- Predicados morto/sem jogador (fonte única) ----
        // Tabela verdade (a mesma p/ todos os consumidores):
        //   sem jogador: Exists=F IsDead=F IsAlive=F IsDeadOrAbsent=T
        //   morto:       Exists=T IsDead=T IsAlive=F IsDeadOrAbsent=T
        //   vivo:        Exists=T IsDead=F IsAlive=T IsDeadOrAbsent=F
        // Morto = State inativo (Eliminated) OU vida conhecida
        // zerada. O OU cobre as duas janelas do template: ao
        // morrer a vida zera antes do LifeState; ao renascer a
        // vida é restaurada ANTES do LifeState virar Respawned —
        // em nenhuma janela o jogador lê como vivo no meio da
        // transição. Vida desconhecida (max 0, spawnando/sem stat)
        // NÃO é morte por si só; quem decide nesse caso é o State.
        // Sem jogador nunca é "morto": menu/desconexão têm caminho
        // próprio (!Exists); IsDeadOrAbsent é o predicado de quem
        // bloqueia input nos dois casos.

        // Pressupõe identidade válida.
        private static bool IsDeadCore()
        {
            var state = EnsureState();
            if (state != null && !state.IsActive) return true;
            GetHealthCore(out float current, out float max);
            return max > 0f && current <= 0f;
        }

        /// <summary>Jogador local existe e está morto. Sem jogador: false.</summary>
        public static bool IsDead => Resolve() != null && IsDeadCore();

        /// <summary>Jogador local existe e não está morto. Sem jogador: false.</summary>
        public static bool IsAlive => Resolve() != null && !IsDeadCore();

        /// <summary>Morto ou sem jogador (bloqueio de input). Vivo: false.</summary>
        public static bool IsDeadOrAbsent => Resolve() == null || IsDeadCore();
    }
}
