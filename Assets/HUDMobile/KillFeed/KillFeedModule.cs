using System;
using Origem.HudMobile.PlayerPanel;
using UnityEngine;

namespace Origem.HudMobile.KillFeed
{
    /// <summary>
    /// Frente 3 (fase 3) — Histórico de eliminações (kill feed / abate) na
    /// coluna esquerda, logo abaixo do painel do jogador, que por sua vez
    /// fica abaixo do bloco minimapa+contador (Frente 2, canto superior
    /// esquerdo) — pilha: minimapa → contador → painel → histórico, sem
    /// sobreposição. Até 3 notificações de 30 px de altura e 340 px de
    /// largura, fundo escuro semitransparente com fade gradual na
    /// extremidade direita, ícone de mira no início, nomes em branco e a
    /// palavra "eliminou" em vermelho (nomes longos truncam com reticências
    /// numa linha só, sem empurrar a vítima para fora). Cada notificação
    /// some sozinha após ~4 s (fade-out); uma nova eliminação entra no topo
    /// e empurra as antigas. Exceção só para captura/verificação visual:
    /// lançado com <c>-hudDemo</c>, o feed mostra fixas (sem fade-out) as 3
    /// notificações da referência — ver KillFeedView. Sem esse argumento, o
    /// comportamento é exatamente o real.
    ///
    /// Geometria (px de canvas a partir do topo-esquerdo da área segura,
    /// coluna fixa como minimapa/contador/painel — nada distorce com a
    /// proporção): x 26–366 (alinhado em x=26 com o bloco da Frente 2 e
    /// com o painel; 21,9% da largura em 16:9, 19,6% em 20:9, 25,3% em
    /// 4:3), topo a 372 px = fim do painel do jogador (362) + 10 de
    /// respiro, altura 3×30 + 2×8 = 106, fundo a 478 px. O topo é
    /// DERIVADO de <see cref="PlayerPanelModule.PanelBottomPx"/>: se o
    /// bloco da Frente 2 mudar de altura, painel e feed descem juntos.
    /// Vão até o círculo de toque do joystick: ~122 px em 16:9, ~52 em
    /// 19,5:9, ~43 em 20:9 (o menor) e ~237 em 4:3 — sem sobreposição
    /// em nenhuma proporção (e o feed nem é raycastTarget).
    ///
    /// Nome estável para a personalização: "KillFeed" na raiz da área
    /// segura (id "kill-feed" no catálogo); este código nunca reaplica
    /// posição/tamanho em runtime.
    ///
    /// Build idempotente e instância única (rebuild/respawn do HUD): a
    /// view é quem assina CorePlayerState.OnLifeStateChanged de cada
    /// jogador, então duas views vivas = cada eliminação postada e
    /// logada em dobro, dois polls/descobertas e a cópia antiga vazando
    /// assinaturas até ser destruída. Por isso um Build repetido
    /// reaproveita a view existente (mesmas assinaturas, mesma linha de
    /// base, entradas/pendências preservadas — nada re-assina), apaga
    /// views duplicadas e contêineres legados sem view, e só cria do
    /// zero quando não há view nenhuma. A busca é global, não só nos
    /// filhos do root recebido: num rebuild com raiz nova, a view da
    /// raiz antiga continuaria assinando se só olhássemos o root novo;
    /// nesse caso ela é reparentada (sem reaplicar geometria — a
    /// personalização salva continua valendo). A remoção das duplicadas
    /// é SÍNCRONA (DestroyImmediate): com o Destroy adiado, a duplicada
    /// seguiria assinada até o fim do frame — eliminação nesse intervalo
    /// postaria/logaria em dobro — e um segundo Build no mesmo frame
    /// poderia escolher a view já condenada como sobrevivente, repará-la
    /// e perdê-la (com as assinaturas) no fim do frame. O único log
    /// deste módulo é texto fixo: nenhum nome de jogador é logado aqui,
    /// e exceção de Init/rollback propaga sem ser logada (a mensagem
    /// poderia carregar nome cru vindo da view).
    ///
    /// Throttle/sem alocação estacionária: Build repetido dentro de
    /// 0,25 s da última varredura completa retorna pelo cache estático da
    /// view sobrevivente — sem FindObjectsByType, sem array, sem closure
    /// e sem re-chamar Init, então nem assinatura nem demo duplicam —
    /// MAS só enquanto ele não muta nada: reparentar p/ a raiz recebida
    /// ou religar objeto/componente dispara callback
    /// (OnTransformParentChanged/OnEnable da subárvore), e callback pode
    /// clonar a view/placeholder ou desfazer o reparo (desligar,
    /// renomear, reparentar p/ dentro de placeholder). Retornar direto
    /// aí deixava a duplicada assinada postando/logando em dobro, com o
    /// carimbo ainda escondendo-a do próximo Build dentro da janela —
    /// e sem Build novo, para sempre. Por isso mutação no caminho
    /// rápido roda a mesma conferência em gerações da varredura
    /// completa (identidade conhecida preservada: o clone nunca herda
    /// o lugar da sobrevivente) seguida de re-reparo, até uma
    /// conferência limpa não precisar de reparo nenhum; só então o
    /// cache é recarimbado. Alternar de raiz em rajada (A→B→A) paga
    /// essa conferência por troca — é mutação/callback, não regime
    /// estacionário — e o Build repetido sem mudança continua sem
    /// varrer/alocar. Cache morto (view/contêiner destruídos), cache
    /// incoerente (view fora do contêiner guardado), raiz dentro do
    /// próprio contêiner ou janela vencida fazem a varredura global
    /// completa de novo; duplicada/placeholder criados por fora dentro
    /// da janela, sem mutação nossa, só saem nessa varredura seguinte
    /// (sem Build novo eles ficariam de qualquer forma, e o carimbo —
    /// gravado só na CONCLUSÃO de uma conferência limpa e estável, em
    /// relógio double p/ a janela não degradar com a precisão do float
    /// em sessão longa — não é renovado pelo caminho rápido
    /// estacionário, então a janela vence 0,25 s após essa conclusão
    /// mesmo sob rajada contínua ou varredura lenta). Build reentrante
    /// (callback de OnDestroy/OnEnable/Init chamando Build de novo no
    /// meio de uma varredura) é coalescido: sem isso, a varredura
    /// interna poderia escolher outra sobrevivente e a externa, com o
    /// snapshot velho, criaria uma segunda view. Se a sobrevivente
    /// morrer num callback do caminho rápido/reparo, o mesmo Build cai
    /// para a varredura completa/criação em vez de tocar objeto morto
    /// ou terminar sem view.
    /// View colada no root ou num ancestral
    /// dele nunca é a sobrevivente: repará-la reparentaria/renomearia a
    /// raiz compartilhada e o rollback destruiria o HUD inteiro — ela cai
    /// como duplicada e perde só o componente.
    ///
    /// Conferência final da varredura completa: o snapshot inicial não
    /// vê duplicada/placeholder criados por callback durante a própria
    /// varredura (OnDestroy de duplicada, SetParent/SetActive/Init do
    /// reparo ou da criação clonando o contêiner) — sem revarrer, o
    /// Build terminava com duas views assinadas e o carimbo do throttle
    /// ainda escondia a duplicada do caminho rápido. Por isso, com a
    /// sobrevivente pronta (reparo ou criação), uma segunda varredura
    /// global apaga qualquer outra view e placeholder surgidos no meio
    /// do caminho antes de cachear/carimbar; se a sobrevivente morrer
    /// nessa conferência, o mesmo Build recria (reparo) ou destrói o
    /// contêiner órfão sem view (criação) em vez de deixar dois
    /// "KillFeed" disputando o id da personalização. A conferência
    /// roda em gerações: remover uma duplicada/placeholder também é
    /// callback (OnDestroy/OnDisable), que pode clonar outra — uma
    /// geração só deixava essa nova duplicada assinada em dobro e o
    /// carimbo do throttle ainda a escondia do caminho rápido até um
    /// próximo Build que talvez nunca viesse. Por isso ela revarre
    /// até uma geração inteira não achar duplicada nem placeholder
    /// (limite de gerações p/ um spawner inesgotável não travar o
    /// Build; estourado o limite, nada é cacheado/carimbado e o
    /// próximo Build revarre já, sem a janela esconder o resíduo).
    /// Sobrevivente
    /// também não é "a primeira do array" (ordem indefinida): vale a
    /// canônica, depois o contêiner "KillFeed" de raiz antiga (a view
    /// viva, com entradas/assinaturas), depois filha direta do root e
    /// só então qualquer outra — uma view estranha não pode matar o
    /// feed vivo e herdar o lugar dele. Empate de identidade (duas
    /// canônicas, duas "KillFeed" de raiz antiga etc.) desempata pelo
    /// cache da última varredura completa: pontuação igual não é
    /// identidade igual, e um clone empatado vindo antes no array
    /// mataria a view conhecida viva — com entradas, assinaturas e
    /// linha de base — e herdaria o lugar dela. Só sem cache elegível
    /// no empate é que a primeira se mantém.
    ///
    /// Estado final conferido, não presumido: Init e a conferência
    /// final são callbacks e podem desfazer o reparo/criação depois
    /// do último reparo (reparentar p/ fora do root — ou o root p/
    /// dentro do contêiner —, renomear, desligar objeto/componente).
    /// Sem reconferir, o Build cacheava/carimbava um feed fora do
    /// lugar/invisível e, sem Build novo, ele ficava assim para
    /// sempre (o caminho rápido já tinha o laço reparo/conferência;
    /// a varredura completa não). Por isso reparo e criação só
    /// cacheiam com pai/nome/ativo/enabled conferidos APÓS a
    /// conferência final; desfeito, o mesmo Build revarre em
    /// tentativas limitadas (esgotadas, sem cache/carimbo e o
    /// próximo Build revarre) — a revarredura adota/repara a mesma
    /// view ou, com o root dentro do contêiner, ela perde só o
    /// componente e uma nova nasce no root. Rollback de Init/
    /// AddComponent também não destrói contêiner que um callback
    /// transformou em ancestral do root: destruí-lo levaria o HUD
    /// inteiro junto; ele perde só a view.
    ///
    /// Remoção de duplicada/placeholder também é ponto de callback:
    /// o SetActive(false) prévio dispara OnDisable da subárvore, que
    /// pode destruir o próprio objeto, a raiz ou irmãos, ou reparentar
    /// raiz/sobrevivente para dentro do objeto condenado. Por isso as
    /// remoções capturam o GameObject antes, reconferem fake-null e a
    /// hierarquia compartilhada depois do SetActive e limitam o
    /// índice de filho ao childCount atual — sem isso, o acesso a
    /// .gameObject de objeto já destruído (MissingReferenceException)
    /// ou um GetChild fora do intervalo lançava no meio da varredura,
    /// abortava o Build e o bootstrap marcava o módulo como falho
    /// sem retry até a troca de cena, com duplicada ainda assinada.
    /// </summary>
    [HudModule(20)]
    public sealed class KillFeedModule : IHudModule
    {
        // Largura das linhas: 340 px (o bloco do minimapa tem 227, estreito
        // demais p/ "nome eliminou nome" sem truncar; a esquerda alinha).
        internal const float FeedWidthPx = 340f;
        private const float GapBelowPanelPx = 10f;

        // Nome estável do contêiner (id "kill-feed" no catálogo de
        // personalização); é também a chave p/ reconhecer legado/
        // placeholder sem view entre os filhos diretos do root.
        private const string ContainerName = "KillFeed";

        // Janela do throttle da varredura global (mesmo valor do gate de
        // descoberta da view): Build é raro, mas um rebuild/respawn que o
        // repita em rajada não pode varrer a cena nem alocar o array de
        // views a cada chamada.
        private const double FullScanThrottleSeconds = 0.25;
        private const double NullRootLogThrottleSeconds = 1.0;

        // Teto de gerações da conferência final (ver resumo): cada
        // geração que acha duplicada/placeholder pode ter gerado outra
        // no callback da remoção, então só uma geração limpa encerra;
        // o teto impede um OnDestroy que sempre clona de travar o
        // Build em loop — estourado, sem cache/carimbo (próximo Build
        // revarre sem esperar a janela do throttle).
        private const int MaxEnforceGenerations = 8;

        // Teto de revarreduras do mesmo Build quando um callback de
        // Init/conferência desfaz o reparo/criação (ver resumo): cada
        // tentativa é uma varredura completa que adota/repara a view
        // ou a substitui; o teto impede um callback que sempre desfaz
        // de travar o Build — esgotado, sem cache/carimbo.
        private const int MaxBuildAttempts = 8;

        // Cache da sobrevivente da última varredura completa. Estático
        // porque cada Build recebe uma instância nova do módulo
        // (HudBootstrap usa Activator). Objeto destruído compara == null
        // (fake-null do Unity), então cache de sessão/cena anterior nunca
        // é reaproveitado; os tempos são de Time.unscaledTimeAsDouble e
        // diferença negativa (relógio zerado numa sessão nova sem domain
        // reload) conta como janela vencida, nunca como throttle ativo.
        // Nenhuma raiz é guardada: reter a raiz antiga só a manteria
        // viva sem uso (o caminho rápido compara com o pai atual).
        private static KillFeedView s_View;
        private static RectTransform s_Container;
        private static double s_LastFullScanTime = double.NegativeInfinity;
        private static double s_LastNullRootLogTime = double.NegativeInfinity;

        // Guarda de reentrância: callbacks disparados no meio do Build
        // (OnDestroy de duplicada, OnEnable ao religar, Init) que chamem
        // Build de novo são coalescidos — a chamada externa já está
        // garantindo a view única e o próximo Build corrige raiz/estado.
        private static bool s_Building;

        private static void Remember(
            KillFeedView view, RectTransform container)
        {
            s_View = view;
            s_Container = container;
            // Carimbo na conclusão: varredura lenta não nasce com a
            // janela já vencida, e falha no meio não carimba nada (o
            // cache esquecido faz o próximo Build varrer de novo).
            s_LastFullScanTime = Time.unscaledTimeAsDouble;
        }

        private static void Forget()
        {
            s_View = null;
            s_Container = null;
        }

        public void Build(RectTransform root)
        {
            if (s_Building) return;
            s_Building = true;
            try
            {
                BuildCore(root, 0);
            }
            finally
            {
                s_Building = false;
            }
        }

        // attempt > 0 só na revarredura interna (callback desfez o
        // reparo/criação, ver resumo): chama BuildCore direto, sem
        // passar pela guarda s_Building, que continua valendo p/
        // Build externo reentrante durante toda a cadeia.
        private static void BuildCore(RectTransform root, int attempt)
        {
            double now = Time.unscaledTimeAsDouble;
            if (root == null)
            {
                // Texto fixo, sem nome de jogador — e com throttle, p/
                // Build sem root em rajada não virar spam de log/alocação.
                if (now < s_LastNullRootLogTime ||
                    now - s_LastNullRootLogTime >= NullRootLogThrottleSeconds)
                {
                    s_LastNullRootLogTime = now;
                    Debug.LogWarning(
                        "[HudMobile][KillFeed] Build sem root; " +
                        "histórico de eliminações não criado.");
                }
                return;
            }

            // Caminho rápido estacionário (ver resumo): cache vivo e
            // coerente dentro da janela e NADA p/ mutar — retorna sem
            // varrer/alocar e sem re-chamar Init (assinaturas e demo
            // intactos). Nome/geometria não são relidos aqui
            // (Object.name aloca): renomeação externa e duplicada/
            // placeholder criados por fora dentro da janela, sem
            // mutação nossa, são reparados na próxima varredura. Raiz
            // igual/dentro do contêiner (IsChildOf inclui o próprio)
            // nunca entra aqui: reparentar criaria ciclo, e a varredura
            // completa trata essa view como duplicada sem destruir a
            // raiz compartilhada.
            //
            // Mutação (raiz mudou, contêiner reparentado/desligado por
            // fora) é ponto de callback igual ao da varredura completa:
            // SetParent/SetActive/enabled podem clonar duplicada/
            // placeholder ou desfazer o reparo. Retornar direto
            // deixava a duplicada assinada em dobro sob o carimbo
            // vigente. Por isso, mutou => conferência global em
            // gerações com a identidade conhecida como sobrevivente +
            // re-reparo (inclusive nome, já que a conferência aloca de
            // qualquer forma), até conferência limpa sem reparo
            // seguinte; só aí recarimba. Não limpou no teto, a
            // sobrevivente morreu ou a raiz caiu p/ dentro do
            // contêiner: cai p/ a varredura completa abaixo no mesmo
            // Build (a identidade capturada ainda desempata a escolha)
            // — ou, com a raiz morta, esquece o cache p/ o próximo
            // Build varrer já em vez de o caminho rápido esconder o
            // resíduo dentro da janela.
            double sinceFullScan = now - s_LastFullScanTime;
            if (s_View != null && s_Container != null &&
                s_View.transform == s_Container &&
                !root.IsChildOf(s_Container) &&
                sinceFullScan >= 0.0 &&
                sinceFullScan < FullScanThrottleSeconds)
            {
                if (RepairCachedView(root, false, out bool mutated))
                {
                    if (!mutated) return;
                    for (int generation = 0;
                         generation < MaxEnforceGenerations; generation++)
                    {
                        if (!EnforceSingleView(root, s_View, s_Container))
                            break;
                        if (!RepairCachedView(root, true, out mutated))
                            break;
                        if (!mutated)
                        {
                            // Conferência limpa (nenhum callback de
                            // remoção nela) e re-reparo sem mutação
                            // (nenhum callback depois): view única,
                            // sem placeholder, na raiz, ligada e com o
                            // nome estável — só agora recarimba.
                            Remember(s_View, s_Container);
                            return;
                        }
                    }
                }
                if (root == null)
                {
                    Forget();
                    return;
                }
            }
            // Cache só volta a valer no fim de uma varredura que concluiu
            // (Remember, que também carimba o throttle): se algo lançar
            // no meio, o cache esquecido faz o próximo Build varrer de
            // novo em vez de o caminho rápido esconder duplicada restante.
            // A identidade guardada é capturada antes do Forget só p/
            // desempatar a escolha da sobrevivente abaixo (ver resumo):
            // referência local, não volta ao cache se a varredura falhar
            // — e cache morto/incoerente simplesmente não empata com
            // view viva nenhuma na seleção.
            KillFeedView cachedView = s_View;
            RectTransform cachedContainer = s_Container;
            Forget();

            // Instância única GLOBAL (ver resumo da classe): inclui
            // inativas — uma view desativada num rebuild/respawn continua
            // com os delegates assinados nos jogadores (SetActive/
            // enabled não desassinam evento), então ela conta como a
            // view viva e é reparada abaixo, nunca ignorada em favor de
            // uma segunda. FindObjectsByType aloca o array, mas esta
            // varredura completa é rara e limitada pelo throttle acima
            // (nascimento/rebuild do HUD), nunca estacionária por frame.
            KillFeedView[] views =
                UnityEngine.Object.FindObjectsByType<KillFeedView>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);

            // Sobrevivente por identidade, não pela ordem (indefinida)
            // do FindObjectsByType — passada única com pontuação:
            // canônica (filha direta deste root, nome estável) >
            // contêiner "KillFeed" de raiz antiga (rebuild trocou a
            // raiz: é a view viva, com entradas/assinaturas/linha de
            // base) > filha direta do root renomeada > qualquer outra
            // com RectTransform (reparentada/renomeada no reparo).
            // Sem isto, uma view estranha/clonada que viesse antes no
            // array matava o feed vivo e herdava o lugar dele, perdendo
            // histórico e baseline. View sem RectTransform não pode
            // ser o contêiner: cai como duplicada. Idem view no
            // root/ancestral dele (IsChildOf inclui o próprio root):
            // o reparo reparentaria a raiz compartilhada para dentro
            // dela mesma e o rollback a destruiria. Empate de
            // pontuação NÃO é identidade igual: desempata a view do
            // cache (capturada antes do Forget, com o contêiner
            // coerente) — clone empatado vindo antes no array não
            // mata a conhecida viva. Cache morto/incoerente ou
            // inelegível aqui (sem RectTransform, root dentro dele)
            // não desempata nada, e sem cache no empate a primeira
            // se mantém. Pontuação maior continua vencendo o cache:
            // o desempate é só dentro da mesma identidade.
            KillFeedView keptView = null;
            RectTransform keptContainer = null;
            int keptScore = -1;
            bool keptIsCached = false;
            for (int i = 0; i < views.Length; i++)
            {
                RectTransform rect = views[i] != null
                    ? views[i].transform as RectTransform
                    : null;
                if (rect == null || root.IsChildOf(rect)) continue;
                bool named = string.Equals(rect.name, ContainerName,
                    StringComparison.Ordinal);
                bool directChild = rect.parent == root;
                int score = named
                    ? (directChild ? 3 : 2)
                    : (directChild ? 1 : 0);
                bool isCached = views[i] == cachedView &&
                    rect == cachedContainer;
                if (score < keptScore ||
                    (score == keptScore && (keptIsCached || !isCached)))
                    continue;
                keptView = views[i];
                keptContainer = rect;
                keptScore = score;
                keptIsCached = isCached;
                // Teto de pontuação só encerra a passada se ninguém
                // mais pode desempatar: a guardada já é a do cache,
                // ou não há cache p/ desempatar. Com cache vivo fora
                // do array até aqui, uma canônica empatada dele pode
                // vir depois — parar na primeira mataria a viva.
                if (score == 3 && (isCached || cachedView == null))
                    break;
            }

            if (!DestroyDuplicateViews(views, keptView, keptContainer,
                    root, out _))
                return;

            // Placeholder/legado "KillFeed" sem view entre os filhos
            // diretos do root: bloquearia a localização pela
            // personalização (id "kill-feed") e, com entradas órfãs,
            // ficaria congelado na tela. De trás para frente p/ não
            // bagunçar os índices ainda não visitados (a remoção é
            // síncrona e desloca os filhos seguintes, já visitados).
            // Exceção: placeholder ANCESTRAL da sobrevivente (view num
            // descendente dele, GetComponent no placeholder não a vê) —
            // destruí-lo destruiria a sobrevivente e as assinaturas
            // dela. Ele só sai na segunda passada, depois que o reparo
            // abaixo reparenta a sobrevivente p/ o root e o placeholder
            // fica de fato órfão. View duplicada em descendente já saiu
            // acima, então placeholder sem a sobrevivente dentro está
            // órfão já na primeira passada.
            RemoveLegacyPlaceholders(root, keptContainer, out _);
            if (root == null) return;

            if (keptView != null && keptContainer != null)
            {
                // Reparo sem re-assinar: reparenta p/ a raiz atual se o
                // rebuild trocou de raiz (worldPositionStays=false
                // preserva âncoras/offsets — geometria personalizada
                // intacta, nada é reaplicado), restaura o nome estável
                // e religa objeto/componente que um rebuild/respawn
                // tenha desligado (desligada, a view seguiria assinada
                // postando entradas que nunca animam/expiram). O Init é
                // idempotente na view: no-op na que já roda (assinaturas,
                // linha de base e demo intactos) e inicializa uma única
                // vez a que nasceu sem Init.
                if (keptContainer.parent != root)
                    keptContainer.SetParent(root, false);
                // Segunda passada: placeholder que era ancestral da
                // sobrevivente ficou órfão com o reparent e sai agora,
                // em vez de bloquear o id "kill-feed" até o próximo Build.
                RemoveLegacyPlaceholders(root, keptContainer, out _);
                if (root == null) return;
                // Callback de SetParent/placeholder pode ter destruído a
                // sobrevivente: nesse caso cai p/ a criação abaixo
                // (duplicadas/placeholders já removidos) em vez de tocar
                // objeto morto. Idem após SetActive/enabled/Init.
                if (keptView != null && keptContainer != null)
                {
                    if (!string.Equals(keptContainer.name, ContainerName,
                            StringComparison.Ordinal))
                        keptContainer.name = ContainerName;
                    if (!keptContainer.gameObject.activeSelf)
                        keptContainer.gameObject.SetActive(true);
                    if (keptView != null && keptContainer != null)
                    {
                        if (!keptView.enabled)
                            keptView.enabled = true;
                        if (keptView != null && keptContainer != null)
                        {
                            try
                            {
                                keptView.Init(keptContainer);
                            }
                            catch
                            {
                                // Init de view ainda não inicializada
                                // falhou no meio: ela já se marcou
                                // inicializada, então reaproveitá-la no
                                // próximo Build a manteria meio-pronta
                                // para sempre (assinaturas parciais, sem
                                // nova tentativa). Destruir já desassina o
                                // que foi assinado (OnDestroy) e o próximo
                                // Build cria do zero. View que já rodava
                                // não entra aqui: o Init dela é no-op e
                                // não lança.
                                Forget();
                                DestroyContainerSafely(root, keptView,
                                    keptContainer);
                                throw;
                            }
                            if (keptView != null && keptContainer != null)
                            {
                                // Conferência final (ver resumo):
                                // duplicada/placeholder criados por
                                // callback durante esta varredura não
                                // estavam no snapshot inicial. Só
                                // cacheia/carimba com a sobrevivente
                                // e a raiz vivas depois dela — se ela
                                // morreu na conferência, cai p/ a
                                // criação abaixo no mesmo Build; se a
                                // raiz morreu, o próximo Build adota/
                                // recria sem o throttle esconder nada.
                                bool clean = EnforceSingleView(root,
                                    keptView, keptContainer);
                                if (keptView != null &&
                                    keptContainer != null && root != null)
                                {
                                    // Init/conferência são callbacks
                                    // e podem ter desfeito o reparo
                                    // depois dele (reparentar,
                                    // renomear, desligar): sem esta
                                    // conferência de estado, o Build
                                    // cacheava/carimbava feed fora
                                    // do lugar/invisível p/ sempre.
                                    // Desfeito, revarre já neste
                                    // Build (a revarredura adota/
                                    // repara a mesma view, ou ela
                                    // perde só o componente se o
                                    // root caiu p/ dentro dela);
                                    // tentativas esgotadas, retorna
                                    // sem cache/carimbo — nunca cai
                                    // p/ a criação aqui, que faria
                                    // uma segunda view.
                                    if (!IsFeedInPlace(root, keptView,
                                            keptContainer))
                                    {
                                        if (attempt + 1 < MaxBuildAttempts)
                                            BuildCore(root, attempt + 1);
                                        return;
                                    }
                                    // Sem geração limpa (teto
                                    // estourado): sobrevivente viva
                                    // não ganha cache/carimbo — o
                                    // próximo Build revarre já em vez
                                    // de o caminho rápido esconder a
                                    // duplicada residual.
                                    if (clean)
                                        Remember(keptView, keptContainer);
                                    return;
                                }
                            }
                        }
                    }
                }
            }
            if (root == null) return;

            // Sobrevivente morta em callback do reparo/conferência pode
            // ter deixado o contêiner "KillFeed" sem view como filho
            // direto do root (componente destruído, objeto vivo): sem
            // esta passada, a criação abaixo fazia um SEGUNDO
            // "KillFeed" e o órfão (linhas desativadas pelo OnDestroy)
            // disputava o id "kill-feed" da personalização. Aqui não
            // há sobrevivente p/ proteger — qualquer "KillFeed" sem
            // view entre os filhos diretos é placeholder/órfão.
            RemoveLegacyPlaceholders(root, null, out _);
            if (root == null) return;

            float feedTop = PlayerPanelModule.PanelBottomPx + GapBelowPanelPx;
            float feedHeight = 3f * KillFeedView.RowHeight + 2f * KillFeedView.RowGap;
            var container = HudTheme.RectAt(root, ContainerName,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(FeedWidthPx, feedHeight),
                new Vector2(PlayerPanelModule.ColumnLeftPx, -feedTop));

            if (container == null || root == null) return;
            var view = container.gameObject.AddComponent<KillFeedView>();
            if (view == null || container == null)
            {
                // Awake/OnEnable destruiu a view recém-criada: não deixa
                // contêiner órfão com o nome estável e não carimba o
                // throttle — o próximo Build cria do zero. (Se o
                // callback pôs o root dentro do contêiner, ele fica:
                // destruí-lo levaria o HUD junto.)
                DestroyContainerSafely(root, view, container);
                return;
            }
            try
            {
                view.Init(container);
            }
            catch
            {
                // Mesmo rollback do reparo: sem ele, o contêiner com a
                // view meio-inicializada seria reaproveitado como pronto
                // no próximo Build. DestroyImmediate desassina já o que
                // o Init parcial assinou (OnDestroy) e libera o nome
                // estável p/ a criação limpa seguinte.
                Forget();
                DestroyContainerSafely(root, view, container);
                throw;
            }
            // Conferência final também na criação: duplicada/
            // placeholder criados por callback de RectAt/AddComponent/
            // Init não estavam no snapshot inicial.
            bool createdClean = false;
            if (view != null && container != null && root != null)
                createdClean = EnforceSingleView(root, view, container);
            if (view != null && container != null && root != null)
            {
                // Mesmo desfazer por callback do reparo (Init/
                // conferência reparentando, renomeando ou desligando
                // a view recém-criada): revarre neste Build em vez
                // de cachear/carimbar feed fora do lugar/invisível;
                // a revarredura adota/repara esta view, ou ela perde
                // só o componente se o root caiu p/ dentro dela e
                // uma nova nasce no root.
                if (!IsFeedInPlace(root, view, container))
                {
                    if (attempt + 1 < MaxBuildAttempts)
                        BuildCore(root, attempt + 1);
                    return;
                }
                // Sem geração limpa: sem cache/carimbo (próximo Build
                // revarre já); a view criada fica — destruí-la aqui
                // deixaria o feed sem view por um resíduo que a
                // próxima varredura remove.
                if (createdClean)
                    Remember(view, container);
            }
            else if (view == null && container != null)
            {
                // Init/conferência destruiu só o componente: o
                // contêiner órfão com o nome estável não fica p/
                // disputar o id "kill-feed" nem é cacheado/carimbado
                // — o próximo Build varre e cria do zero. (Root
                // dentro dele por callback: ele fica, ver
                // DestroyContainerSafely.)
                DestroyContainerSafely(root, view, container);
            }
            // Raiz morta com view viva fora dela: sem cache/carimbo, o
            // próximo Build com raiz viva adota a view na varredura.
        }

        // Estado final exigido p/ cachear/carimbar após reparo/
        // criação: filha direta do root (o que também exclui root
        // dentro do contêiner — hierarquia não tem ciclo), nome
        // estável, objeto ativo e componente ligado. activeSelf/
        // enabled, não as versões "in hierarchy": root desligado é
        // estado do HUD, não desfazer do feed. Só roda após varredura
        // completa/conferência (já alocou); o pai é conferido antes
        // do nome p/ nem alocar a string quando já está fora.
        private static bool IsFeedInPlace(
            RectTransform root, KillFeedView view,
            RectTransform container)
        {
            return root != null && view != null && container != null &&
                container.parent == root &&
                string.Equals(container.name, ContainerName,
                    StringComparison.Ordinal) &&
                container.gameObject.activeSelf && view.enabled;
        }

        // Rollback (Init/AddComponent falhou ou view morreu deixando
        // órfão): destrói o contêiner p/ não disputar o id
        // "kill-feed" nem congelar linhas na tela — EXCETO se um
        // callback pôs o root dentro dele: aí destruir o objeto
        // levaria o HUD inteiro junto, então ele perde só a view (se
        // ainda existir) e o próximo Build trata o contêiner
        // ancestral como duplicada/legado sem tocar no root.
        private static void DestroyContainerSafely(
            RectTransform root, KillFeedView view,
            RectTransform container)
        {
            if (container == null) return;
            if (root != null && root.IsChildOf(container))
            {
                if (view != null)
                    UnityEngine.Object.DestroyImmediate(view);
                return;
            }
            UnityEngine.Object.DestroyImmediate(container.gameObject);
        }

        // Reparo da sobrevivente cacheada no caminho rápido: reparenta
        // p/ a raiz recebida (worldPositionStays=false preserva
        // âncoras/offsets — geometria personalizada intacta) e religa
        // objeto/componente que um rebuild/respawn desligou (desligada,
        // a view seguiria assinada postando entradas que nunca
        // animam/expiram). restoreName só no re-reparo pós-conferência:
        // Object.name aloca, então o caminho estacionário não o lê —
        // mas quem já pagou a conferência global restaura também o
        // nome estável que um callback tenha trocado. mutated marca
        // qualquer chamada que dispare callback (SetParent/SetActive/
        // enabled/nome), mesmo se o callback desfizer o reparo: é o
        // sinal p/ o chamador conferir view única antes de retornar/
        // carimbar. Retorna false se raiz/sobrevivente morreram num
        // callback ou se a raiz caiu p/ dentro do contêiner (reparentar
        // criaria ciclo — a varredura completa trata essa view como
        // duplicada sem destruir a raiz compartilhada); fake-null é
        // reconferido após cada mutação p/ nunca tocar objeto morto.
        private static bool RepairCachedView(
            RectTransform root, bool restoreName, out bool mutated)
        {
            mutated = false;
            if (root == null || s_View == null || s_Container == null ||
                root.IsChildOf(s_Container))
                return false;
            if (s_Container.parent != root)
            {
                mutated = true;
                s_Container.SetParent(root, false);
                if (root == null || s_View == null || s_Container == null ||
                    root.IsChildOf(s_Container))
                    return false;
            }
            if (restoreName &&
                !string.Equals(s_Container.name, ContainerName,
                    StringComparison.Ordinal))
            {
                mutated = true;
                s_Container.name = ContainerName;
                if (root == null || s_View == null || s_Container == null ||
                    root.IsChildOf(s_Container))
                    return false;
            }
            if (!s_Container.gameObject.activeSelf)
            {
                mutated = true;
                s_Container.gameObject.SetActive(true);
                if (root == null || s_View == null || s_Container == null ||
                    root.IsChildOf(s_Container))
                    return false;
            }
            if (!s_View.enabled)
            {
                mutated = true;
                s_View.enabled = true;
                if (root == null || s_View == null || s_Container == null ||
                    root.IsChildOf(s_Container))
                    return false;
            }
            return true;
        }

        // Duplicadas saem já, de forma SÍNCRONA: DestroyImmediate
        // dispara o OnDestroy da view ainda dentro deste Build, que
        // desassina todos os jogadores (UnsubscribeAll) — a duplicada
        // não posta nem loga nenhuma eliminação posterior, nem no
        // resto deste frame, e um segundo Build no mesmo frame já não
        // a encontra p/ escolhê-la como sobrevivente. (Build roda na
        // construção/rebuild do HUD, nunca em callback de física nem
        // por frame, então o custo/risco do DestroyImmediate não se
        // aplica aqui; a lista é um snapshot, destruir durante o laço
        // não a invalida.)
        // Duplicada no MESMO GameObject da sobrevivente — ou num
        // ANCESTRAL dela ou do root (ex.: view colada no canvas/raiz
        // compartilhada) — perde só o componente: destruir/desativar o
        // objeto mataria a sobrevivente, as entradas dela e o HUD
        // inteiro. Nos demais casos o objeto sai junto, senão o
        // contêiner órfão ficaria congelado na tela sem Update.
        // Retorna false se a raiz morreu no meio (OnDestroy de
        // duplicada): sem raiz não há onde reparar/criar — o próximo
        // Build com raiz viva varre de novo (cache já esquecido).
        // foundDuplicate marca qualquer duplicada do snapshot, mesmo
        // a que o próprio callback destrói: remover é callback e
        // pode ter clonado outra fora do snapshot — a conferência
        // final usa isso p/ decidir se precisa de outra geração.
        private static bool DestroyDuplicateViews(
            KillFeedView[] views, KillFeedView keptView,
            RectTransform keptContainer, RectTransform root,
            out bool foundDuplicate)
        {
            foundDuplicate = false;
            for (int i = 0; i < views.Length; i++)
            {
                if (root == null) return false;
                KillFeedView duplicate = views[i];
                if (duplicate == null || duplicate == keptView) continue;
                foundDuplicate = true;
                // Capturar objeto/transform ANTES de qualquer chamada
                // que dispare callback (enabled/SetActive): o OnDisable
                // da subárvore pode destruir a duplicada, a raiz ou a
                // sobrevivente, ou reparentar raiz/sobrevivente para
                // dentro da duplicada. Acessar duplicate.gameObject
                // depois disso lançaria MissingReferenceException e
                // abortaria a varredura com duplicada ainda assinada;
                // destruir o objeto sem reconferir a hierarquia
                // mataria raiz/sobrevivente recém-reparentadas.
                GameObject duplicateObject = duplicate.gameObject;
                Transform duplicateTransform = duplicate.transform;
                duplicate.enabled = false;
                if (duplicateObject == null) continue;
                if (SharesHierarchy(root, keptContainer,
                        duplicateTransform))
                {
                    if (duplicate != null)
                        UnityEngine.Object.DestroyImmediate(duplicate);
                    continue;
                }
                if (duplicateObject != null)
                    duplicateObject.SetActive(false);
                if (duplicateObject == null) continue;
                // Objeto vivo => transform vivo. Se o callback pôs
                // raiz/sobrevivente dentro da duplicada, ela perde só
                // o componente (se ainda existir); o reparo extrai a
                // sobrevivente e a passada de placeholder limpa o
                // contêiner que sobrar como filho direto do root.
                if (SharesHierarchy(root, keptContainer,
                        duplicateTransform))
                {
                    if (duplicate != null)
                        UnityEngine.Object.DestroyImmediate(duplicate);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(duplicateObject);
                }
            }
            return root != null;
        }

        // Revarredura global de conferência ao fim da varredura
        // completa e após mutação no caminho rápido (ver resumo da
        // classe): apaga duplicada surgida por callback durante o
        // próprio Build e placeholder criado depois da última
        // passada. Aloca o array de views de novo, mas só nesses
        // pontos raros de callback — nunca no caminho rápido
        // estacionário sem mutação. Em gerações: a
        // remoção desta conferência também dispara OnDestroy/
        // OnDisable, que pode clonar duplicada/placeholder novos —
        // com uma geração só, eles ficavam assinados/disputando o id
        // e o carimbo gravado logo depois os escondia do caminho
        // rápido. Só retorna true após uma geração inteira sem
        // achar duplicada nem placeholder (aí nenhum callback de
        // remoção rodou nela, logo nada nasceu fora do snapshot);
        // teto de gerações estourado ou sobrevivente/raiz mortas
        // retornam false e o chamador não cacheia/carimba.
        private static bool EnforceSingleView(
            RectTransform root, KillFeedView keptView,
            RectTransform keptContainer)
        {
            for (int generation = 0;
                 generation < MaxEnforceGenerations; generation++)
            {
                if (root == null || keptView == null ||
                    keptContainer == null)
                    return false;
                KillFeedView[] views =
                    UnityEngine.Object.FindObjectsByType<KillFeedView>(
                        FindObjectsInactive.Include,
                        FindObjectsSortMode.None);
                if (!DestroyDuplicateViews(views, keptView,
                        keptContainer, root, out bool foundDuplicate))
                    return false;
                RemoveLegacyPlaceholders(root, keptContainer,
                    out bool foundPlaceholder);
                if (root == null || keptView == null ||
                    keptContainer == null)
                    return false;
                if (!foundDuplicate && !foundPlaceholder)
                    return true;
            }
            return false;
        }

        // Raiz/sobrevivente dentro do objeto condenado (IsChildOf
        // inclui o próprio): destruir o objeto mataria o HUD/feed
        // vivo, então ele perde só o componente. Guardas de fake-null
        // porque callback pode ter destruído raiz/sobrevivente — e
        // chamar IsChildOf em objeto destruído lança. O chamador só
        // passa transform de objeto vivo.
        private static bool SharesHierarchy(
            RectTransform root, RectTransform keptContainer,
            Transform candidate)
        {
            return (root != null && root.IsChildOf(candidate)) ||
                   (keptContainer != null &&
                    keptContainer.IsChildOf(candidate));
        }

        // Método estático (não função local): função local capturando
        // root/keptContainer alocaria uma closure a cada Build.
        // foundPlaceholder marca qualquer placeholder elegível, mesmo
        // o que o callback destrói ou o que fica por compartilhar
        // hierarquia: a conferência final usa isso p/ decidir se
        // precisa de outra geração (remover é callback e pode ter
        // clonado duplicada/placeholder fora do snapshot).
        private static void RemoveLegacyPlaceholders(
            RectTransform root, RectTransform keptContainer,
            out bool foundPlaceholder)
        {
            foundPlaceholder = false;
            if (root == null) return;
            // De trás para frente, mas com o índice limitado ao
            // childCount ATUAL a cada volta: OnDisable/OnDestroy de
            // placeholder pode destruir/reparentar irmãos e encolher
            // a lista — sem o limite, GetChild(i) fora do intervalo
            // lançava e abortava o Build. Filho novo criado por
            // callback no fim da lista fica p/ a próxima geração da
            // conferência final/próximo Build (foundPlaceholder já
            // garante a geração seguinte quando a remoção o criou).
            int i = root.childCount - 1;
            while (i >= 0)
            {
                // OnDestroy de placeholder pode destruir a raiz.
                if (root == null) return;
                if (i >= root.childCount)
                {
                    i = root.childCount - 1;
                    continue;
                }
                Transform child = root.GetChild(i);
                i--;
                if (child == null || child == keptContainer ||
                    (keptContainer != null &&
                     keptContainer.IsChildOf(child)) ||
                    !string.Equals(child.name, ContainerName,
                        StringComparison.Ordinal) ||
                    child.GetComponent<KillFeedView>() != null)
                    continue;
                foundPlaceholder = true;
                // Capturar antes do SetActive: o OnDisable da
                // subárvore pode destruir o placeholder (ou a raiz,
                // levando-o junto) — child.gameObject depois disso
                // lançaria MissingReferenceException no meio da
                // varredura. E se o callback reparentou raiz/
                // sobrevivente para dentro do placeholder, destruí-lo
                // mataria o HUD/feed vivo: ele fica p/ a passada
                // seguinte, depois que o reparo extrair a
                // sobrevivente p/ o root.
                GameObject childObject = child.gameObject;
                childObject.SetActive(false);
                if (childObject == null ||
                    SharesHierarchy(root, keptContainer, child))
                    continue;
                UnityEngine.Object.DestroyImmediate(childObject);
            }
        }
    }
}
