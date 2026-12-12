using System;
using UnityEngine;

namespace Origem.HudMobile.Hitmarker
{
    /// <summary>
    /// FRENTE HITMARKER — confirmação de acerto no centro da tela: um "X"
    /// transitório (4 traços diagonais ao redor da mira do template, sem
    /// tocar no centro) + tick sonoro reaproveitando os clips TargetHit do
    /// template (SoundDef_TargetHit). Variantes: branco = acerto, amarelo
    /// = headshot, vermelho maior e mais longo = eliminação. Ver
    /// <see cref="HitmarkerView"/> para a fonte dos dados (dano replicado
    /// com fonte = jogador local) e por que NÃO usamos o hook
    /// ShootingContext.OnTargetHit (ele existe no template, mas o
    /// ModularWeapon o zera a cada tiro — ligá-lo exigiria patch na arma,
    /// fora do escopo desta frente; o patch mínimo opcional está
    /// documentado na view).
    ///
    /// Regras respeitadas:
    /// - A mira central continua ÚNICA e do template: o X só aparece por
    ///   ~0,2 s após um acerto confirmado e some; não é uma segunda mira,
    ///   não tem ponto central e não substitui o retículo.
    /// - NÃO é elemento personalizável: fora do HudElementCatalog (como a
    ///   mira central), sem opção na interface de personalização, sem
    ///   raycast — não bloqueia toque nem entra no modo de edição.
    /// - Nenhuma opção proibida (Controles/Informação/Sensibilidade/
    ///   Vibração/Gravação, habilidades, pet, acessórios) é criada. O
    ///   headshot distinto (amarelo + tick mais agudo) é comportamento
    ///   fixo da view, não um ajuste ligável/desligável.
    /// - Build idempotente e instância única GLOBAL: um segundo Build
    ///   reaproveita a view existente onde ela estiver (nesta raiz ou
    ///   numa raiz antiga de rebuild), reparenta/renomeia/religa sem
    ///   re-assinar e apaga duplicadas/legados de forma SÍNCRONA
    ///   (DestroyImmediate): com o Destroy adiado, a duplicada seguiria
    ///   assinada até o fim do frame — acerto nesse intervalo geraria
    ///   X/tick em dobro, cada view com seu throttle — e um segundo
    ///   Build no mesmo frame poderia escolher a view já condenada como
    ///   sobrevivente, repará-la e perdê-la (com as assinaturas) no fim
    ///   do frame. É isso que faz os
    ///   throttles da view (tick 45 ms, descoberta 250 ms) valerem
    ///   globalmente — duas views teriam gates próprios, tick duplicado
    ///   e varredura/alocação em dobro por tiro. É a mesma view p/ tiro
    ///   hip e ADS (a view não tem ramo por mira): duplicada dobraria
    ///   X/tick nos dois modos, e nenhuma das duas é "a do ADS".
    /// - Throttle/sem alocação estacionária (mesmo padrão do
    ///   KillFeedModule): Build repetido dentro de 0,25 s da última
    ///   varredura completa retorna pelo cache estático da view
    ///   sobrevivente — só reparenta p/ a raiz recebida se ela mudou e
    ///   religa objeto/componente se algo os desligou — sem
    ///   FindObjectsByType, sem array, sem closure, sem ler nome
    ///   (Object.name aloca) e sem re-chamar Init, então nem assinatura
    ///   nem throttle da view são tocados e alternar de raiz em rajada
    ///   (A→B→A) ou um reparent externo do contêiner não furam o
    ///   throttle. Cache morto (view/contêiner destruídos), cache
    ///   incoerente (view fora do contêiner guardado), raiz dentro do
    ///   próprio contêiner ou janela vencida fazem a varredura global
    ///   completa de novo; duplicada/legado/renomeação criados por fora
    ///   dentro da janela só saem nessa varredura seguinte (sem Build
    ///   novo eles ficariam de qualquer forma, e o carimbo — gravado só
    ///   na CONCLUSÃO de uma varredura bem-sucedida, em relógio double
    ///   p/ a janela não degradar com a precisão do float em sessão
    ///   longa — não é renovado pelo caminho rápido, então a janela
    ///   vence 0,25 s após essa conclusão mesmo sob rajada contínua ou
    ///   varredura lenta). Build reentrante (callback de
    ///   OnDestroy/OnEnable/Init chamando Build de novo no meio de uma
    ///   varredura) é coalescido: sem isso, a varredura interna poderia
    ///   escolher outra sobrevivente e a externa, com o snapshot velho,
    ///   criaria uma segunda view assinada. Se a sobrevivente morrer
    ///   num callback do caminho rápido/reparo, o mesmo Build cai para
    ///   a varredura completa/criação em vez de tocar objeto morto ou
    ///   terminar sem view (sem hitmarker nem hip nem ADS). A varredura
    ///   completa aloca um array, mas é rara e limitada por esse
    ///   throttle (nascimento/rebuild do HUD), nunca por frame nem por
    ///   tiro — o caminho por acerto não passa por este módulo.
    /// - Template intocado: nada de esqueleto, animações ou arma; só
    ///   leitura do estado que o template já sincroniza (mesmo padrão do
    ///   KillFeed).
    ///
    /// Ordem 45: logo após o botão de mira (40) e abaixo dos demais
    /// módulos de gameplay/personalização (50–90) — o X fica sobre o
    /// cenário e a mira, sem tampar botões nem a tela de edição.
    /// Geometria em px de referência (1672×941), centrada na TELA (a view
    /// compensa o deslocamento da área segura para o X cair exatamente
    /// sobre a mira do template, que é centrada na tela).
    /// </summary>
    [HudModule(45)]
    public sealed class HitmarkerModule : IHudModule
    {
        /// <summary>
        /// Contrato explícito: hitmarker nunca é personalizável (sem item
        /// no catálogo, sem arrastar/redimensionar/opacidade e sem opção
        /// para o headshot) — mesmo padrão do retículo central.
        /// </summary>
        public const bool Customizable = false;

        // Nome estável do contêiner (não catalogado p/ personalização);
        // é também a chave da idempotência do Build.
        private const string ContainerName = "Hitmarker";

        // Janela do throttle da varredura global (mesmo valor do gate
        // de descoberta da view e do KillFeedModule): Build é raro, mas
        // um rebuild/respawn que o repita em rajada — inclusive durante
        // uma rajada de tiros — não pode varrer a cena nem alocar o
        // array de views a cada chamada.
        private const double FullScanThrottleSeconds = 0.25;
        private const double NullRootLogThrottleSeconds = 1.0;

        // Cache da sobrevivente da última varredura completa. Estático
        // porque cada Build recebe uma instância nova do módulo
        // (HudBootstrap usa Activator). Objeto destruído compara == null
        // (fake-null do Unity), então cache de sessão/cena anterior
        // nunca é reaproveitado; os tempos são de
        // Time.unscaledTimeAsDouble e diferença negativa (relógio
        // zerado numa sessão nova sem domain reload) conta como janela
        // vencida, nunca como throttle ativo. Nenhuma raiz é guardada:
        // reter a raiz antiga só a manteria viva sem uso (o caminho
        // rápido compara com o pai atual).
        private static HitmarkerView s_View;
        private static RectTransform s_Container;
        private static double s_LastFullScanTime = double.NegativeInfinity;
        private static double s_LastNullRootLogTime =
            double.NegativeInfinity;

        // Guarda de reentrância: callbacks disparados no meio do Build
        // (OnDestroy de duplicada/legado, OnEnable ao religar, Init)
        // que chamem Build de novo são coalescidos — a chamada externa
        // já está garantindo a view única e o próximo Build corrige
        // raiz/estado. Sem ela, a varredura interna poderia eleger
        // outra sobrevivente e a externa, com o snapshot velho,
        // repararia/criaria uma segunda view: assinatura, X e tick em
        // dobro no hip e no ADS, cada uma com seu throttle.
        private static bool s_Building;

        private static void Remember(
            HitmarkerView view, RectTransform container)
        {
            s_View = view;
            s_Container = container;
            // Carimbo na conclusão: varredura lenta não nasce com a
            // janela já vencida, e falha/morte no meio não carimba nada
            // (o cache esquecido faz o próximo Build varrer de novo).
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
                BuildCore(root);
            }
            finally
            {
                s_Building = false;
            }
        }

        private static void BuildCore(RectTransform root)
        {
            double now = Time.unscaledTimeAsDouble;
            if (root == null)
            {
                // Texto fixo — e com throttle, p/ Build sem root em
                // rajada não virar spam de log/alocação.
                if (now < s_LastNullRootLogTime ||
                    now - s_LastNullRootLogTime >=
                        NullRootLogThrottleSeconds)
                {
                    s_LastNullRootLogTime = now;
                    Debug.LogWarning(
                        "[HudMobile][Hitmarker] Build sem root; " +
                        "hitmarker não criado.");
                }
                return;
            }

            // Caminho rápido estacionário (ver resumo): cache vivo e
            // coerente dentro da janela — retorna sem varrer/alocar e
            // sem re-chamar Init (assinaturas e throttles da view
            // intactos), mesmo se a raiz mudou ou o contêiner foi
            // reparentado por fora: a sobrevivente conhecida é
            // reparentada p/ a raiz recebida (worldPositionStays=false
            // preserva âncoras/offsets, como no reparo da varredura
            // completa — o offset de centro preservado continua certo
            // p/ a mesma tela), então alternar de raiz em rajada não
            // fura o throttle nem cria segunda view. Só religa o que um
            // rebuild/respawn desligou; nome/geometria não são relidos
            // aqui (Object.name aloca) — renomeação externa,
            // geometria mexida e duplicada/legado criados dentro da
            // janela são reparados na próxima varredura completa. Raiz
            // igual/dentro do contêiner (IsChildOf inclui o próprio)
            // nunca entra aqui: reparentar criaria ciclo, e a varredura
            // completa trata essa view como duplicada sem destruir a
            // raiz compartilhada.
            double sinceFullScan = now - s_LastFullScanTime;
            if (s_View != null && s_Container != null &&
                s_View.transform == s_Container &&
                !root.IsChildOf(s_Container) &&
                sinceFullScan >= 0.0 &&
                sinceFullScan < FullScanThrottleSeconds)
            {
                // SetParent/SetActive/enabled disparam callbacks que
                // podem destruir a sobrevivente: reconferir fake-null
                // após cada um e, se ela morreu, cair p/ a varredura
                // completa abaixo (recria/repara no mesmo Build) em vez
                // de tocar objeto morto ou terminar sem view. Raiz
                // morta no callback: nada p/ construir, próximo Build
                // com raiz viva reparenta/recria.
                if (s_Container.parent != root)
                    s_Container.SetParent(root, false);
                if (s_View != null && s_Container != null)
                {
                    if (!s_Container.gameObject.activeSelf)
                        s_Container.gameObject.SetActive(true);
                    if (s_View != null && s_Container != null)
                    {
                        if (!s_View.enabled)
                            s_View.enabled = true;
                        if (s_View != null && s_Container != null)
                            return;
                    }
                }
                if (root == null) return;
            }
            // Cache só volta a valer no fim de uma varredura que
            // concluiu (Remember, que também carimba o throttle): se
            // algo lançar ou morrer no meio, o cache esquecido faz o
            // próximo Build varrer de novo em vez de o caminho rápido
            // esconder duplicada restante.
            Forget();

            // Instância única GLOBAL, não só entre os filhos deste root:
            // num rebuild com raiz nova, a view da raiz antiga seguiria
            // assinada nos stats dos jogadores (delegates não morrem com
            // SetActive/enabled) e criar outra aqui duplicaria assinatura,
            // tick e descoberta — cada uma com seu throttle, ou seja,
            // throttle nenhum na prática. Inclui inativas pelo mesmo
            // motivo: view desligada conta como a viva e é reparada
            // abaixo, nunca ignorada em favor de uma segunda.
            // FindObjectsByType aloca o array, mas só nesta varredura
            // completa (rara e limitada pelo throttle acima); o caminho
            // por tiro continua sem alocação nenhuma aqui.
            HitmarkerView[] views =
                UnityEngine.Object.FindObjectsByType<HitmarkerView>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);

            // Sobrevivente: prefere a canônica (filha direta deste root,
            // nome estável, RectTransform); sem ela, a primeira com
            // RectTransform (reparentada/renomeada no reparo). View sem
            // RectTransform não pode ser o contêiner: cai como duplicada
            // e o contêiner canônico nasce do zero abaixo. View colada
            // no root ou num ancestral dele (canvas/raiz compartilhada)
            // também nunca é sobrevivente: o reparo reparentaria um
            // ancestral p/ dentro do próprio descendente e escreveria
            // a geometria pontual do contêiner sobre o canvas/root —
            // ela cai como duplicada e perde só o componente abaixo.
            HitmarkerView keptView = null;
            RectTransform keptContainer = null;
            for (int i = 0; i < views.Length && keptView == null; i++)
            {
                RectTransform rect = views[i] != null
                    ? views[i].transform as RectTransform
                    : null;
                if (rect == null || rect.parent != root ||
                    !string.Equals(rect.name, ContainerName,
                        StringComparison.Ordinal))
                    continue;
                keptView = views[i];
                keptContainer = rect;
            }
            for (int i = 0; i < views.Length && keptView == null; i++)
            {
                RectTransform rect = views[i] != null
                    ? views[i].transform as RectTransform
                    : null;
                if (rect == null || root.IsChildOf(rect)) continue;
                keptView = views[i];
                keptContainer = rect;
            }

            // Duplicadas saem já, de forma SÍNCRONA: DestroyImmediate
            // dispara o OnDestroy da view ainda dentro deste Build, que
            // desassina todos os stats — a duplicada não mostra X nem
            // toca tick de nenhum acerto posterior, nem no resto deste
            // frame (enabled/SetActive(false) NÃO desassinam delegate:
            // com o Destroy adiado ela seguiria recebendo OnListChanged
            // com throttle próprio até o fim do frame), e um segundo
            // Build no mesmo frame já não a encontra p/ escolhê-la como
            // sobrevivente. (Build roda na construção/rebuild do HUD,
            // nunca em callback de rede/física nem por frame/tiro,
            // então o custo/risco do DestroyImmediate não se aplica
            // aqui; a lista é um snapshot, destruir durante o laço não
            // a invalida — mesmo padrão do KillFeedModule.)
            // Duplicada no MESMO objeto da sobrevivente — ou num
            // ANCESTRAL dela ou do root (ex.: view colada no canvas/
            // raiz compartilhada) — perde só o componente: destruir/
            // desativar o objeto mataria a sobrevivente ou o HUD
            // inteiro junto. Nos demais casos o objeto sai junto,
            // senão o contêiner órfão ficaria congelado na tela.
            for (int i = 0; i < views.Length; i++)
            {
                // OnDestroy de duplicada pode destruir a raiz (e a
                // sobrevivente, que o fake-null trata abaixo): sem raiz
                // não há onde reparar/criar — aborta e o próximo Build
                // com raiz viva varre de novo (cache já esquecido, sem
                // carimbo novo).
                if (root == null) return;
                HitmarkerView duplicate = views[i];
                if (duplicate == null || duplicate == keptView) continue;
                duplicate.enabled = false;
                // OnDisable pode ter destruído a própria duplicada ou a
                // raiz: não tocar objeto morto no passo seguinte.
                if (duplicate == null) continue;
                if (root == null) return;
                Transform duplicateTransform = duplicate.transform;
                bool sharesHierarchy =
                    root.IsChildOf(duplicateTransform) ||
                    (keptContainer != null &&
                     keptContainer.IsChildOf(duplicateTransform));
                if (sharesHierarchy)
                {
                    UnityEngine.Object.DestroyImmediate(duplicate);
                }
                else
                {
                    duplicate.gameObject.SetActive(false);
                    // OnDisable pode ter destruído a própria duplicada.
                    if (duplicate != null)
                        UnityEngine.Object.DestroyImmediate(
                            duplicate.gameObject);
                }
            }

            // Legado "Hitmarker" sem view entre os filhos diretos do
            // root: bloquearia a chave de idempotência e ficaria como
            // contêiner fantasma. Ancestral da sobrevivente não sai
            // nesta passada (a sobrevivente mora dentro dele); sai na
            // segunda, depois que o reparo a reparenta p/ o root.
            RemoveLegacyPlaceholders(root, keptContainer);
            if (root == null) return;

            if (keptView != null && keptContainer != null)
            {
                // Reparo sem re-assinar e sem tocar nos throttles: os
                // gates (tick/descoberta) e as assinaturas vivem na view
                // sobrevivente e seguem exatamente como estavam.
                // worldPositionStays=false preserva âncoras/offsets no
                // reparent; anchoredPosition e localScale são da view
                // (compensação de centro e pop do X) e não são resetados
                // — o offset preservado continua certo p/ a mesma tela.
                if (keptContainer.parent != root)
                    keptContainer.SetParent(root, false);
                if (root == null) return;
                // Segunda passada: legado que era ancestral da
                // sobrevivente ficou órfão com o reparent e sai agora,
                // em vez de bloquear a chave de idempotência (e ficar
                // como fantasma na tela) até o próximo Build. Mesmo se
                // o callback do SetParent destruiu a sobrevivente: a
                // passada protege contêiner vivo (IsChildOf) e ignora
                // contêiner morto (fake-null), e o órfão sem view sai
                // no caminho de criação abaixo.
                RemoveLegacyPlaceholders(root, keptContainer);
                if (root == null) return;
                // Callback de SetParent/legado pode ter destruído a
                // sobrevivente: nesse caso cai p/ a criação abaixo
                // (duplicadas/legados já removidos) em vez de tocar
                // objeto morto. Idem após SetActive/enabled/Init.
                if (keptView != null && keptContainer != null)
                {
                    if (!string.Equals(keptContainer.name, ContainerName,
                            StringComparison.Ordinal))
                        keptContainer.name = ContainerName;
                    // Geometria canônica do contêiner pontual, escrevendo
                    // só o que divergir (escrever suja o canvas à toa).
                    var center = new Vector2(0.5f, 0.5f);
                    if (keptContainer.anchorMin != center)
                        keptContainer.anchorMin = center;
                    if (keptContainer.anchorMax != center)
                        keptContainer.anchorMax = center;
                    if (keptContainer.pivot != center)
                        keptContainer.pivot = center;
                    if (keptContainer.sizeDelta != Vector2.zero)
                        keptContainer.sizeDelta = Vector2.zero;
                    // Religa objeto/componente que um rebuild tenha
                    // desligado: desligada, a view seguiria assinada
                    // (tick tocando) sem Update p/ animar/expirar o X
                    // nem p/ descobrir jogadores. Reconferir fake-null
                    // após cada religamento (callback pode destruí-la):
                    // morta, cai p/ a criação abaixo.
                    if (!keptContainer.gameObject.activeSelf)
                        keptContainer.gameObject.SetActive(true);
                    if (keptView != null && keptContainer != null)
                    {
                        if (!keptView.enabled)
                            keptView.enabled = true;
                        if (keptView != null && keptContainer != null)
                        {
                            // Init é idempotente na view: inicializa uma
                            // única vez a que nasceu sem Init e é no-op na
                            // que já está rodando (assinaturas e throttles
                            // intactos). No-op também mantém o m_SafeRoot
                            // antigo da view: se a raiz velha morreu, a
                            // compensação de centro vira no-op e vale o
                            // anchoredPosition preservado acima; se ela
                            // vive com o mesmo tamanho, o offset
                            // recalculado é o mesmo.
                            try
                            {
                                keptView.Init(keptContainer, root);
                            }
                            catch
                            {
                                // Init de view ainda não inicializada
                                // falhou no meio: ela já se marcou
                                // inicializada, então reaproveitá-la no
                                // próximo Build a manteria meio-pronta
                                // para sempre (assinaturas parciais,
                                // throttles resetados, sem nova
                                // tentativa). Destruir já desassina o
                                // que foi assinado (OnDestroy) e o
                                // próximo Build cria do zero. View que
                                // já rodava não entra aqui: o Init dela
                                // é no-op e não lança.
                                Forget();
                                if (keptContainer != null)
                                    UnityEngine.Object.DestroyImmediate(
                                        keptContainer.gameObject);
                                throw;
                            }
                            // Init que destrói a própria view não é
                            // cacheado nem carimbado: cai p/ a criação
                            // abaixo no mesmo Build.
                            if (keptView != null && keptContainer != null)
                            {
                                Remember(keptView, keptContainer);
                                return;
                            }
                        }
                    }
                }
            }
            if (root == null) return;
            // Sobrevivente morreu em callback mas o contêiner ficou
            // (componente destruído, objeto vivo): sem view ele é um
            // legado com os traços congelados — sai já, senão a criação
            // abaixo deixaria dois contêineres "Hitmarker", um fantasma
            // sobre a mira. Nunca se a raiz foi parar dentro dele.
            if (keptView == null && keptContainer != null &&
                !root.IsChildOf(keptContainer))
                UnityEngine.Object.DestroyImmediate(
                    keptContainer.gameObject);
            else if (keptView != null && keptContainer == null)
                // Inverso (contêiner morto, view viva e assinada):
                // criar outra sem desassinar esta duplicaria X/tick.
                UnityEngine.Object.DestroyImmediate(keptView);
            if (root == null) return;

            // Contêiner pontual no centro da área segura; a view ajusta a
            // posição para o centro real da tela e desenha os 4 traços
            // fixos (array de 4, cores struct: mostrar o X não aloca).
            var container = HudTheme.RectAt(root, ContainerName,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);

            if (container == null || root == null) return;
            var newView = container.gameObject.AddComponent<HitmarkerView>();
            if (newView == null || container == null)
            {
                // Awake/OnEnable destruiu a view recém-criada: não deixa
                // contêiner órfão com o nome estável e não carimba o
                // throttle — o próximo Build cria do zero.
                if (container != null)
                    UnityEngine.Object.DestroyImmediate(container.gameObject);
                return;
            }
            try
            {
                newView.Init(container, root);
            }
            catch
            {
                // Mesmo rollback do reparo: sem ele, o contêiner com a
                // view meio-inicializada seria reaproveitado como pronto
                // no próximo Build. DestroyImmediate desassina já o que
                // o Init parcial assinou (OnDestroy) e libera o nome
                // estável p/ a criação limpa seguinte.
                Forget();
                if (container != null)
                    UnityEngine.Object.DestroyImmediate(container.gameObject);
                throw;
            }
            // Init que destrói a própria view não é cacheado nem
            // carimbado: o próximo Build varre e cria do zero.
            if (newView != null && container != null)
                Remember(newView, container);
        }

        // Legados "Hitmarker" sem view entre os filhos diretos do root,
        // removidos de forma síncrona (um segundo Build no mesmo frame
        // já não os encontra). De trás para frente p/ a remoção não
        // bagunçar os índices ainda não visitados. Nunca apaga a
        // sobrevivente nem um ancestral dela. Método estático (sem
        // closure): Build não aloca além do array da varredura global.
        private static void RemoveLegacyPlaceholders(
            RectTransform root, RectTransform keptContainer)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                // OnDestroy de legado pode destruir a raiz.
                if (root == null) return;
                Transform child = root.GetChild(i);
                if (child == null || child == keptContainer ||
                    (keptContainer != null &&
                        keptContainer.IsChildOf(child)) ||
                    !string.Equals(child.name, ContainerName,
                        StringComparison.Ordinal) ||
                    child.GetComponent<HitmarkerView>() != null)
                    continue;
                child.gameObject.SetActive(false);
                // OnDisable pode ter destruído o próprio legado.
                if (child != null)
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }
    }
}
