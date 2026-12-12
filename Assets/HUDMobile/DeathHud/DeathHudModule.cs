using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.HealthInventory;
using Origem.HudMobile.WeaponHud;
using UnityEngine;

namespace Origem.HudMobile.DeathHud
{
    /// <summary>
    /// Overlay de morte/respawn do HUD mobile.
    ///
    /// Contexto: a contagem de respawn do template era desenhada pelo CoreHUD
    /// (UI Toolkit), que foi desligado no jogador local quando o HUD mobile o
    /// substituiu (k_ReplacedByMobileHud) — a contagem continuou sendo
    /// levantada pelo GameManager, mas ninguém mais a escutava, e o HUD
    /// mobile não tinha overlay de morte. Este módulo fecha esse buraco sem
    /// tocar no template: escuta o mesmo evento/estado que o CoreHUD escutava
    /// (ver DeathHudView) e desenha um card mínimo no visual do HUD mobile.
    ///
    /// Ordem 85: acima dos módulos de gameplay (10–80, inclusive a área de
    /// câmera forçada para o fundo) e abaixo da personalização (90), para o
    /// card não tampar a tela de editar o HUD. O overlay NÃO é um elemento
    /// editável (não entra no catálogo da personalização): é um aviso
    /// transitório centrado, sem raycast — não bloqueia toque nenhum.
    ///
    /// Geometria (px de referência 1672×941, centrado na área segura):
    /// card 560×250, título "Você foi eliminado", linha "Renascendo em" e o
    /// número da contagem grande embaixo. Sem contagem (ex.: autoRespawn
    /// desligado no template) o card mostra só o título.
    ///
    /// Junto do overlay nasce o <see cref="DeathHudStateGuard"/>: a mesma
    /// transição morte/respawn que mostra/esconde o card também reseta o
    /// estado de ação do HUD (tiro/mira/corrida/soco) e sincroniza o
    /// punho/armado com o template AINDA morto, para o respawn não piscar
    /// a arma nem retomar ação sem toque novo (ver a guarda).
    /// </summary>
    [HudModule(85)]
    public sealed class DeathHudModule : IHudModule
    {
        // Cópia viva conhecida (contrato IHudModule): Build repetido
        // é no-op sem busca/alocação por esta referência; destruída
        // conta como ausente (fake-null) e libera reparo/reconstrução.
        // Sem isto, rebuild sob raiz NOVA com a antiga ainda viva
        // criava um segundo par card+guarda (dois overlays, reset/
        // sync em dobro, OnDisable de um zerando o toque do outro).
        private static DeathHudView s_View;
        private static DeathHudStateGuard s_Guard;
        private static RectTransform s_Container;
        private static bool s_Building;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_View = null;
            s_Guard = null;
            s_Container = null;
            s_Building = false;
        }

        public void Build(RectTransform root)
        {
            // Raiz nula/destruída: no-op sem se marcar construído.
            // Reentrante (assinante de OnEnable/Init reconstruindo o
            // HUD no meio deste Build): a chamada externa completa o
            // par; a interna não cria um segundo nem destrói o dono
            // em construção — quem chamou reconstrói depois se a
            // raiz era outra (aí o caminho rápido só reparenta).
            if (root == null || s_Building)
                return;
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
            // Caminho rápido: par coerente conhecido. Sob outra raiz
            // (HUD reconstruído) o container NOSSO muda de pai em vez
            // de nascer um segundo par; âncoras 0..1/offsets zero
            // seguem certos p/ a mesma área segura.
            if (s_View != null && s_Guard != null &&
                s_Container != null &&
                s_View.transform == s_Container &&
                s_Guard.transform == s_Container)
            {
                // Raiz dentro do próprio container: reparentar
                // criaria ciclo e destruir o container destruiria a
                // raiz — a cópia única fica como está.
                if (root.IsChildOf(s_Container))
                    return;
                // Container sob ancestral inativo entre ele e a
                // raiz (painel desligado de um Build antigo): o
                // ReactivatePair religa container/componentes, mas
                // Update/LateUpdate/onBeforeRender nunca rodam e o
                // cache carimbado escondia a ausência p/ sempre —
                // nem overlay, nem reset/sync. Cache incoerente:
                // esquece e cai p/ a varredura, que rejeita esse
                // hospedeiro e recria o par direto sob a raiz.
                if (HasInactiveAncestorBetween(s_Container, root))
                {
                    s_View = null;
                    s_Guard = null;
                    s_Container = null;
                }
                else if (s_Container.parent != root)
                    s_Container.SetParent(root, false);
                // Callback de hierarquia pode ter destruído o par
                // ou a raiz: morto não se toca; sem raiz, o próximo
                // Build com raiz viva reparenta/recria.
                if (root == null)
                    return;
                if (s_View != null && s_Guard != null &&
                    s_Container != null && ReactivatePair())
                    return;
                // Par morreu no callback: cai p/ a varredura/reparo.
            }

            // Sobra do cache fora da raiz: caminho rápido não
            // fechou (par incoerente, ex.: view destruída com a
            // guarda viva sob a raiz ANTIGA, ou vice-versa) e a
            // varredura abaixo só enxerga sob a raiz nova — sem
            // destruir a sobra conhecida, ela seguia tickando/
            // desenhando em duplicidade com o par novo (reset/
            // sync em dobro, overlay fantasma), violando a cópia
            // única. Sob a raiz não se toca aqui: a varredura
            // adota o canônico e destrói o excedente.
            DestroyCachedOutsideRoot(root);
            if (root == null)
                return;

            // Varredura de reparo (cache ausente/incoerente): TODAS
            // as cópias sob a raiz, não só a primeira — duplicadas
            // de um Build antigo/quebrado sobreviviam ao retorno
            // antecipado anterior e seguiam tickando/desenhando.
            DeathHudView[] views =
                root.GetComponentsInChildren<DeathHudView>(true);
            DeathHudStateGuard[] guards =
                root.GetComponentsInChildren<DeathHudStateGuard>(true);

            // Hospedeiro canônico: RectTransform próprio (nunca a
            // raiz compartilhada nem objeto sem Rect, onde o Init
            // nem rodava e a view ficava morta p/ sempre), de
            // preferência já com o par completo, ativo e com o nome
            // estável. View/guarda em objetos separados são
            // consolidados nele; o excedente é destruído abaixo.
            GameObject host = null;
            int bestScore = -1;
            foreach (DeathHudView view in views)
                ConsiderHost(view, root, views, guards,
                    ref host, ref bestScore);
            foreach (DeathHudStateGuard guard in guards)
                ConsiderHost(guard, root, views, guards,
                    ref host, ref bestScore);

            DeathHudView canonicalView = null;
            DeathHudStateGuard canonicalGuard = null;
            foreach (DeathHudView view in views)
            {
                // OnDisable de excedente já destruído pode ter
                // destruído esta entrada (ou o hospedeiro/raiz):
                // fake-null não se toca (.gameObject lançaria).
                if (view == null)
                    continue;
                if (host != null && view.gameObject == host &&
                    canonicalView == null)
                    canonicalView = view;
                else
                    // Só o componente: o objeto pode ser
                    // compartilhado. O OnDisable da view esconde o
                    // overlay órfão já neste frame (DestroyImmediate
                    // não espera o fim do frame p/ coexistir).
                    Object.DestroyImmediate(view);
            }
            foreach (DeathHudStateGuard guard in guards)
            {
                if (guard == null)
                    continue;
                if (host != null && guard.gameObject == host &&
                    canonicalGuard == null)
                    canonicalGuard = guard;
                else
                    // OnDisable da guarda excedente zera o input uma
                    // vez (Build é montagem, não gesto em curso) —
                    // melhor que duas guardas disputando o latch.
                    Object.DestroyImmediate(guard);
            }
            if (root == null)
                return;

            RectTransform container;
            if (host != null)
            {
                container = (RectTransform)host.transform;
            }
            else
            {
                // Raiz em tela cheia (área segura) só como âncora do
                // card centrado; nome estável "DeathHud".
                container = HudTheme.Rect(root, "DeathHud",
                    Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero);
                host = container.gameObject;
            }

            // Guarda ANTES da view: se o Init lançar, o reset/sync
            // de morte já está de pé e o retry só completa a view
            // (cache não é carimbado, ver abaixo). Mesmo objeto
            // sempre ativo do overlay: o CanvasGroup do bootstrap
            // só mexe em alpha/interactable, então o
            // Update/LateUpdate dela roda morto, no menu e no respawn.
            if (canonicalGuard == null)
                canonicalGuard =
                    host.AddComponent<DeathHudStateGuard>();
            // OnEnable de assinante pode ter destruído o hospedeiro:
            // não adicionar componente em objeto morto (lançaria e
            // mascararia o teardown); próximo Build repara.
            if (host == null || canonicalGuard == null)
                return;
            if (canonicalView == null)
                canonicalView = host.AddComponent<DeathHudView>();
            if (host == null || canonicalView == null ||
                canonicalGuard == null)
                return;
            // Init já é idempotente (segundo Init é no-op).
            canonicalView.Init(container);
            if (canonicalView == null || canonicalGuard == null ||
                container == null)
                return;

            s_View = canonicalView;
            s_Guard = canonicalGuard;
            s_Container = container;
            // Par inativo/desabilitado não protege nem desenha:
            // Build repara religando (quem desliga por CanvasGroup
            // é o bootstrap, e isso não é tocado aqui).
            if (!ReactivatePair())
            {
                // Morreu num callback do religar: cache esquecido
                // p/ o próximo Build varrer/reparar em vez de o
                // caminho rápido esconder a ausência.
                if (s_View == null || s_Guard == null ||
                    s_Container == null)
                {
                    // Sem ResetStatics: s_Building é da chamada em
                    // curso e só o finally do Build o libera.
                    s_View = null;
                    s_Guard = null;
                    s_Container = null;
                }
            }
        }

        // Destrói view/guarda cacheadas vivas fora da raiz (ver
        // BuildCore). Só o componente, nunca o objeto: o
        // hospedeiro pode ser compartilhado e o OnDisable da view
        // esconde o overlay órfão já neste frame; o da guarda
        // zera o input uma vez (Build é montagem, não gesto em
        // curso). Raiz reconferida entre as destruições:
        // assinante síncrono do OnDisable pode destruí-la, e
        // IsChildOf com raiz morta não é tocado.
        private static void DestroyCachedOutsideRoot(
            RectTransform root)
        {
            if (s_View != null &&
                !s_View.transform.IsChildOf(root))
            {
                Object.DestroyImmediate(s_View);
                s_View = null;
            }
            if (root == null)
                return;
            if (s_Guard != null &&
                !s_Guard.transform.IsChildOf(root))
            {
                Object.DestroyImmediate(s_Guard);
                s_Guard = null;
            }
            // Container que só hospedava a sobra destruída vira
            // referência morta p/ o cache: esquecer p/ o caminho
            // rápido nunca parear container velho com par novo.
            if (s_View == null && s_Guard == null)
                s_Container = null;
        }

        private static void ConsiderHost(Component candidate,
            RectTransform root, DeathHudView[] views,
            DeathHudStateGuard[] guards, ref GameObject host,
            ref int bestScore)
        {
            GameObject candidateHost = candidate.gameObject;
            if (candidateHost == root.gameObject ||
                !(candidateHost.transform is RectTransform) ||
                // Filho direto da raiz, como o Build cria: hospedeiro
                // aninhado sob painel ativo herdava geometria/escala
                // do painel e morria junto se ele desligasse depois
                // (sem Build novo, guarda/overlay sumiam em silêncio).
                // Rejeitado, os componentes são destruídos como
                // excedente e o par renasce direto sob a raiz.
                candidateHost.transform.parent != root ||
                // Sob ancestral inativo o par nunca ticka/desenha
                // (ver caminho rápido): hospedeiro rejeitado, os
                // componentes dele são destruídos como excedente
                // e o par renasce direto sob a raiz.
                HasInactiveAncestorBetween(
                    candidateHost.transform, root))
                return;
            bool hasView = false;
            bool hasGuard = false;
            foreach (DeathHudView view in views)
                hasView |= view.gameObject == candidateHost;
            foreach (DeathHudStateGuard guard in guards)
                hasGuard |= guard.gameObject == candidateHost;
            int score = (hasView && hasGuard ? 4 : 0) +
                (candidateHost.activeSelf ? 2 : 0) +
                (candidateHost.name == "DeathHud" ? 1 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                host = candidateHost;
            }
        }

        // Ancestral desligado (activeSelf falso) estritamente
        // entre o objeto e a raiz: religar o objeto não basta, o
        // par segue fora da hierarquia ativa. A própria raiz não
        // conta (o bootstrap pode construir antes de ativá-la) e
        // objeto fora da raiz também não (caminho rápido
        // reparenta p/ a raiz nova, sem duplicar o par).
        private static bool HasInactiveAncestorBetween(
            Transform transform, RectTransform root)
        {
            bool inactive = false;
            for (Transform parent = transform.parent;
                 parent != null; parent = parent.parent)
            {
                if (parent == root)
                    return inactive;
                inactive |= !parent.gameObject.activeSelf;
            }
            return false;
        }

        // Religa container/par se algo os desligou; false se algum
        // morreu num callback (fake-null reconferido após cada
        // escrita que dispara OnEnable/OnDisable).
        private static bool ReactivatePair()
        {
            // Geometria de criação restaurada: container encolhido/
            // girado/deslocado por fora (personalização/layout salvo)
            // deixava o overlay invisível/fora da área segura com a
            // guarda viva — Build de reparo tem de reparar isto
            // também, não só active/enabled. Âncoras 0..1 + offsets
            // zero = tela cheia da raiz, como o HudTheme.Rect cria.
            s_Container.anchorMin = Vector2.zero;
            s_Container.anchorMax = Vector2.one;
            s_Container.offsetMin = Vector2.zero;
            s_Container.offsetMax = Vector2.zero;
            s_Container.pivot = new Vector2(0.5f, 0.5f);
            s_Container.localScale = Vector3.one;
            s_Container.localRotation = Quaternion.identity;
            if (s_View == null || s_Guard == null ||
                s_Container == null)
                return false;
            if (!s_Container.gameObject.activeSelf)
                s_Container.gameObject.SetActive(true);
            if (s_View == null || s_Guard == null ||
                s_Container == null)
                return false;
            if (!s_Guard.enabled)
                s_Guard.enabled = true;
            if (s_View == null || s_Guard == null ||
                s_Container == null)
                return false;
            if (!s_View.enabled)
                s_View.enabled = true;
            return s_View != null && s_Guard != null &&
                s_Container != null;
        }
    }

    /// <summary>
    /// Frente 23 — reset de estado do HUD na morte/respawn, sem tocar no
    /// fluxo de respawn do template (quem renasce, teleporta, cura e
    /// re-attacha a arma continua sendo GameManager/ShooterAddon/
    /// WeaponController; aqui só limpamos o que é nosso e registramos a
    /// intenção armado/punho antes de ele agir).
    ///
    /// O que já existia e continua valendo: ActionButtonsStateGuard zera
    /// correr/atirar/agachar morto, AimButton desliga a mira morto e o
    /// WeaponHudUpdater reaplica o card no respawn (poll de 0,05 s). Os
    /// buracos que esta guarda fecha são os de BORDA e de ordem:
    ///
    /// 1. FLASH DE ARMA ao renascer desarmado: tocar no punho JÁ MORTO
    ///    (ou morrer no mesmo instante da troca) não chama
    ///    WeaponController.SetUnequipped(true) — DisarmNow só chama vivo
    ///    e o EnforceCardState retorna cedo morto. O card dizia punho,
    ///    mas o template seguia "armado", então o SetEliminated(false)
    ///    do respawn re-attachava/religava a arma e ela piscava na mão
    ///    até o poll do updater esconder (até 50 ms, visível). Idem o
    ///    inverso: rearmar morto não registrava a intenção e a arma só
    ///    aparecia no poll. Correção: morto (e de novo na borda do
    ///    respawn, antes do render), se o card e o IsUnequipped do
    ///    template divergem, chamamos SetUnequipped com o valor do card.
    ///    Morto isso é seguro por construção do template: desarmar só
    ///    esconde/detacha (já escondida/detachada na eliminação) e
    ///    rearmar com CanShowWeapon falso só registra a intenção, sem
    ///    attach/show no cadáver — quem mostra no respawn é o fluxo
    ///    normal. Morto só chamamos na divergência (cada chamada
    ///    mexe em rede/attach), nunca em nível; na borda do
    ///    respawn/assentamento há UMA reafirmação forçada mesmo
    ///    convergido, p/ visual/pose em rede divergidos por fora
    ///    da flag (attach de late-join/loadout tardio no punho,
    ///    hasWeapon preso da morte armado) não esperarem o poll.
    /// 2. SOCO enfileirado: o trigger "Punch" disparado um instante
    ///    antes de morrer (ou o estado Punch em curso na camada
    ///    PunchUpperBody) sobrevivia à morte — ninguém resetava trigger
    ///    nem estado — e o personagem podia renascer socando sem toque
    ///    novo. Morto e na borda do respawn: ResetTrigger("Punch") e,
    ///    se a camada está no estado Punch (ou entrando nele), crossfade
    ///    curto para PunchEmpty. Sem camada/parâmetro (controller
    ///    variante) é no-op silencioso, igual ao TryPunch. O vínculo
    ///    camada/trigger é re-derivado se o RuntimeAnimatorController
    ///    trocar/sumir depois do cache (skin/variante no respawn):
    ///    cache velho resetava parâmetro inexistente todo frame morto
    ///    (warning em loop) e mirava a camada errada do controller
    ///    novo; animator presente mas ainda sem controller na borda
    ///    mantém a pendência do item 4 até o controller nascer, em
    ///    vez de consumir a limpeza única sem ter limpado nada.
    /// 3. TIRO/MIRA/CORRIDA na borda: além do nível morto das outras
    ///    guardas, repetimos o reset UMA vez no primeiro frame vivo
    ///    após morto/ausente, pelo ponto único da ponte
    ///    (HudInputBridge.ResetAllInput em sanduíche com
    ///    HudAimState.Reset — tiro/mira+espelho/corrida+exausto/
    ///    agachar/Move/delta e posse do giro/âncoras zerados de uma
    ///    vez; o subconjunto manual anterior esquecia posse do giro
    ///    e âncoras, que vazavam p/ a vida seguinte) e StopFiring
    ///    morto E na borda — rajada/auto em curso não atravessa. A
    ///    borda também dispara no primeiro frame vivo da guarda
    ///    (HUD construído já em partida, com latch de antes) e numa
    ///    troca de spawn vivo->vivo sem frame morto no meio (troca
    ///    de sessão/reconexão/objeto poolado: HudLocalPlayer.
    ///    Generation muda), que antes passava direto p/ o regime com
    ///    input e caches do personagem anterior. Com
    ///    DefaultExecutionOrder negativo isto roda antes dos Updates
    ///    de ordem padrão que leem a ponte (CoreInputHandler), então
    ///    dedo segurado através da morte não vaza nem um frame de
    ///    tiro/corrida/mira no respawn; retomar exige toque novo, mesma
    ///    semântica dos watchdogs dos botões. SelectedSlot também é
    ///    reafirmado nos dois sentidos (desarmado volta ao sentinela
    ///    do punho 4 se algo o recolocou no modo arma 3 morto;
    ///    armado volta ao modo arma 3 se ficou no sentinela 4, que
    ///    o poll do updater não corrige em regime) — slot de item
    ///    (0..2) é respeitado, como no WeaponHudUpdater. A mesma máquina de borda roda de novo no
    ///    LateUpdate (Tick compartilhado, idempotente pela flag de
    ///    borda): respawn/spawn que só acontece DEPOIS do Update da
    ///    guarda (callback de rede/corrotina no meio do frame) era
    ///    desenhado um frame com a arma/latch da vida anterior antes
    ///    da correção no frame seguinte — agora a borda fecha antes
    ///    do render, e toque fresco não é comido (input de toque só é
    ///    processado em Update; borda detectada no LateUpdate é de
    ///    transição posterior ao Update, e em regime vivo o LateUpdate
    ///    só faz o assentamento do item 4). Terceira passada em
    ///    Application.onBeforeRender fecha o produtor em LateUpdate
    ///    de ordem padrão (morte/respawn/attach/latch religado
    ///    DEPOIS do LateUpdate -1000 da guarda desenhava um frame
    ///    fantasma): borda/morte detectada ali é transição posterior
    ///    ao LateUpdate, então o reset não come toque fresco (input
    ///    de toque já foi processado no Update) e em regime vivo é
    ///    só o assentamento, como no LateUpdate. Assinante síncrono
    ///    que troca o spawn, mata/cura (sem Generation nova) ou vira
    ///    o card no meio do Tick — no reset, no StopFiring, no
    ///    SetUnequipped ou no ClearPunch — também não vaza: o
    ///    snapshot (objeto + Generation + classificação morto/vivo)
    ///    e o card são reconferidos entre as escritas e, se algo
    ///    trocou, o Tick repete na MESMA passada (retry limitado),
    ///    sem escrever no jogador velho nem consumir as pendências
    ///    do assentamento com o estado anterior — esperar a passada
    ///    seguinte desenharia um frame fantasma quando a troca cai
    ///    no onBeforeRender. Latch religado pelo mesmo assinante
    ///    depois do reset (tiro/mira-fonte/corrida/look/agachar)
    ///    idem: reconferido no fim do Tick morto/da borda e o
    ///    retry reseta de novo — na borda rearmando a borda, não
    ///    caindo no assentamento, que nunca reseta p/ não comer
    ///    toque fresco (toque fresco não nasce dentro da chamada
    ///    síncrona do Tick). Desativar/reativar a guarda no meio do
    ///    Tick (assinante) idem: época de enable reconferida junto.
    ///    Guarda desativada/
    ///    reativada atravessando morte->respawn no MESMO objeto (sem
    ///    Generation mudar e sem frame morto observado) também é
    ///    borda: OnDisable reseta o input (latch não fica vivo sem
    ///    guarda) e OnEnable força borda + re-resolve, igual ao
    ///    primeiro frame. O bootstrap só mexe em CanvasGroup, então
    ///    em uso normal OnEnable/OnDisable são só construção/teardown.
    /// 4. SPAWN TARDIO pós-borda: controller/animator podem só existir
    ///    (ou spawnar em rede) DEPOIS do primeiro frame vivo — sem
    ///    isto a borda passava, o regime vivo não escrevia nada e a
    ///    arma do loadout tardio piscava no punho (ou o trigger de
    ///    soco enfileirado disparava ao animator nascer) até o poll
    ///    do updater. Janela de assentamento limitada após a borda:
    ///    sincroniza armado/punho até convergir uma vez (seguindo o
    ///    card, como o updater já faz em regime), limpa o soco UMA
    ///    vez quando o animator aparecer e para o mecanismo de tiro
    ///    UMA vez quando controller+arma do dono aparecerem (latch
    ///    de rajada pré-morte em sistema tardio retomava o fogo sem
    ///    toque novo; StopFiring é só-owner, nunca na réplica).
    ///    NÃO repete o reset de
    ///    FireHeld/etc. na janela — toque fresco pós-respawn é
    ///    legítimo e não pode ser comido: FireHeld religado nesta
    ///    vida consome a pendência de tiro (armado) ou de soco
    ///    (desarmado) sem parar/limpar, e o trigger já descartado
    ///    não é re-resetado na repetição do assentamento. O
    ///    supersede lê a foto da ENTRADA da passada e latch que
    ///    liga DURANTE as escritas do assentamento é forjado por
    ///    assinante síncrono (toque não nasce nem termina nessa
    ///    pilha) e é apagado seletivamente na saída; latch
    ///    legítimo da entrada desligado por ele (direto ou como
    ///    dano colateral das invariantes da ponte) é restaurado
    ///    na saída, sem comer o toque fresco já presente. Arma
    ///    trocada ou controller/animator
    ///    degradado (dono/spawn/ativo) no meio das escritas da
    ///    borda/assentamento reabre a pendência correspondente
    ///    forçada — o stop/limpeza valeu p/ o estado anterior e
    ///    toque fresco não supera o stop da arma nova. Troca de
    ///    IDENTIDADE do controller/animator entre passadas do
    ///    assentamento (substituto descoberto pelo Resolve,
    ///    inclusive depois de as pendências já terem assentado
    ///    no anterior, dentro da janela) idem: sync/stop ou soco
    ///    reabrem p/ o sistema novo, nunca verificado — sem isto
    ///    o assentamento já encerrado nem resolvia de novo e o
    ///    substituto piscava a arma/retomava tiro ou soco
    ///    pré-morte sem toque novo. Troca de
    ///    spawn (Generation) em qualquer momento
    ///    vivo — dentro ou fora da janela — é borda nova (item 3):
    ///    reset total + assentamento recomeçado p/ o personagem novo,
    ///    nunca só a sincronização.
    /// 5. CACHE DE COMPONENTE: o controller/animator cacheado pode
    ///    deixar de ser o real sem troca de objeto/Generation —
    ///    destruído (fake-null), detachado, desativado com substituto
    ///    ativo ao lado, ou ainda sem spawn/dono quando cacheado.
    ///    Resolve re-varre com throttle enquanto o cache é suspeito
    ///    (controller não spawnado/não-owner/inativo, animator
    ///    inativo/desabilitado) e só troca p/ candidato melhor
    ///    (spawnado+dono+ativo, desempate p/ o mais raso — o
    ///    controller do template vive na raiz do jogador; animator
    ///    de soco ativo+habilitado); convergência de variante
    ///    inativa não assenta o sync. Perda (destruído/detachado)
    ///    re-resolve já, sem throttle. Perda no meio das escritas
    ///    (assinante síncrono) não assenta pendência nem espera a
    ///    próxima passada: retry na mesma, como o item 3.
    ///
    /// Vivo em regime, fora da janela de assentamento, NÃO escrevemos
    /// nada: quem manda é o toque/card.
    /// "Morto/ausente" usa a mesma semântica das outras guardas: sem
    /// jogador local, LifeState eliminado ou vida &lt;= 0 com max &gt; 0
    /// (0/0 no spawn é stats não inicializados, não morte; sem state e
    /// sem vida legível falha aberto para não travar prefab variante).
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class DeathHudStateGuard : MonoBehaviour
    {
        private static readonly int s_PunchTriggerHash =
            Animator.StringToHash("Punch");
        private static readonly int s_PunchStateHash =
            Animator.StringToHash("Punch");
        private static readonly int s_PunchEmptyStateHash =
            Animator.StringToHash("PunchEmpty");
        private const string PunchLayerName = "PunchUpperBody";
        private const float PunchClearFadeSeconds = 0.01f;
        private const float ResolveRetryInterval = 0.25f;
        // Na janela de assentamento o retry de resolve encurta p/ o
        // poll do WeaponHudUpdater (0,05 s): controller/animator que
        // só aparece depois da borda (componente adicionado tarde)
        // não pode esperar o throttle de regime (0,25 s) com a arma
        // divergente na tela — era flash de até 250 ms, pior que o
        // poll que a guarda existe p/ antecipar. Só vale com
        // pendência aberta e sistema faltando; achou os dois, o
        // resolve nem varre.
        private const float SettleResolveRetryInterval = 0.05f;
        // Janela de assentamento pós-respawn (item 4 do cabeçalho):
        // teto p/ controller que nunca spawna/converge (ex.: sem
        // autoridade, SetUnequipped é no-op) não virar escrita em
        // nível para sempre. O soco pendente tem teto menor: trigger
        // enfileirado pré-morte dispara ao animator nascer/habilitar,
        // e limpar tarde demais cancelaria soco legítimo pós-respawn.
        private const float SettleSyncWindowSeconds = 10f;
        private const float SettlePunchWindowSeconds = 2f;

        // Cache por objeto de jogador (morte NÃO troca o objeto; troca
        // de spawn invalida via Generation no Tick, mesmo reusando
        // o GameObject). Controller/animator podem
        // nascer depois do objeto: enquanto faltar algum, re-resolve com
        // throttle em vez de varrer a hierarquia todo frame.
        private GameObject m_PlayerObject;
        private WeaponController m_Controller;
        private Animator m_Animator;
        // Controller do animator na última derivação camada/trigger:
        // troca/remoção em runtime (skin/variante) invalida o vínculo
        // cacheado e RefreshPunchBinding re-deriva (item 2).
        private RuntimeAnimatorController m_AnimatorController;
        private int m_PunchLayer = -1;
        private bool m_HasPunchTrigger;
        private float m_NextResolveAt;
        private readonly List<Animator> m_AnimatorScratch =
            new List<Animator>();
        private readonly List<WeaponController> m_ControllerScratch =
            new List<WeaponController>();

        // True se o frame anterior foi morto/ausente: a borda
        // morto->vivo é o respawn (ou spawn inicial após menu).
        // Nasce true: o primeiro frame vivo da guarda é borda mesmo
        // se o HUD foi construído já em partida (latch anterior à
        // construção não atravessa p/ o gameplay). OnEnable reafirma:
        // reativação após atravessar morte/respawn sem observar frame
        // morto (mesmo objeto, Generation igual) também é borda.
        private bool m_WasDeadOrAbsent = true;

        // Generation do spawn local no frame anterior: troca vivo->
        // vivo (sessão/reconexão/pool) muda o token sem frame morto
        // e tem de virar borda (item 3 do cabeçalho). Flag separada
        // em vez de sentinela -1: o token é int monotônico e um dia
        // passa por -1 no wrap — sentinela colidiria e a troca
        // daquele frame sairia sem borda.
        private int m_LastGeneration;
        private bool m_HasGeneration;

        // Assentamento pós-borda (item 4): prazos em tempo não
        // escalado (respawn/contagem não dependem de timeScale).
        // m_SyncSettled = controller spawnado e IsUnequipped já igual
        // ao card uma vez após a borda; m_PunchClearPending = animator
        // ainda não existia na borda, limpar o soco uma vez ao nascer.
        private float m_SettleSyncUntil = float.NegativeInfinity;
        private float m_SettlePunchUntil = float.NegativeInfinity;
        private bool m_SyncSettled = true;
        private bool m_PunchClearPending;
        // Idem p/ o mecanismo de tiro: controller/arma que só
        // resolve/spawna DEPOIS da borda (throttle, variante
        // inativa, loadout tardio) podia trazer o latch de rajada
        // pré-morte e retomar o fogo sem toque novo, porque o
        // assentamento só sincronizava punho/soco e o StopFiring
        // da borda tinha caído em controller/arma ausente. Fica
        // pendente até um StopFiring verificado no dono (mesmo
        // teto curto do soco: parar tarde demais comeria tiro
        // legítimo pós-respawn; toque fresco armado também
        // consome a pendência sem parar, ver assentamento).
        private bool m_StopFiringPending;
        private float m_SettleStopUntil = float.NegativeInfinity;
        // Stop forçado: a arma/controller trocou ou degradou DURANTE
        // as escritas da borda/assentamento (assinante síncrono do
        // SetUnequipped finalizando troca/equipando outra arma), ou
        // seja, o StopFiring já feito valeu p/ a arma velha e o latch
        // da nova não foi parado. Toque fresco NÃO supera esta
        // pendência (o FireHeld segurado era da arma anterior; a
        // troca já quebrou o gesto) — só um StopFiring verificado na
        // arma corrente, sem nova troca no meio, a consome.
        private bool m_StopFiringForced;
        // Trigger de soco já descartado p/ o controller atual do
        // animator: no assentamento a repetição só tenta o
        // crossfade de saída — re-resetar o trigger comeria soco
        // legítimo enfileirado com o animator ainda desabilitado.
        // Morto/na borda o reset continua em nível (produtor que
        // religa trigger no cadáver não atravessa).
        private bool m_PunchTriggerCleared;
        // Card p/ o qual o assentamento já reafirmou slot/sync:
        // virar o card depois de convergir (assinante síncrono na
        // borda/no ClearPunch) reabre a pendência dentro da janela,
        // senão o sentinela do punho ficava p/ o poll do updater.
        private bool m_SettleCardArmed = true;
        // Reafirmação única do sync na borda/assentamento, mesmo
        // com IsUnequipped já igual ao card: a flag pode ter
        // convergido morto e o VISUAL/pose em rede divergir por
        // outro caminho (attach forçado de late-join/loadout
        // tardio religando renderers no punho, hasWeapon preso
        // falso da morte no respawn armado) — sync só na
        // divergência da flag nunca chamava SetUnequipped e o
        // flash/pose errada esperava o poll do updater. Uma
        // chamada forçada no controller dono+spawnado+ativo
        // (desarmado esconde/detacha/para tiro; armado republica
        // hasWeapon/pose) fecha sem virar escrita em nível.
        private bool m_SyncReassertPending;

        // Época de enable: assinante síncrono que desativa/reativa a
        // guarda no meio do Tick invalida o snapshot em curso (o
        // OnEnable armou borda nova; o Tick velho não pode consumi-la
        // escrevendo por cima). Comparada junto do snapshot.
        private int m_EnableEpoch;

        private void OnEnable()
        {
            // Construção (AddComponent no Build) já nasce assim; numa
            // REATIVAÇÃO isto é a borda que o tempo desativado escondeu
            // (morte->respawn no mesmo objeto não muda a Generation e
            // nenhum frame morto foi observado). Caches invalidados:
            // controller/animator podem ter trocado sem a guarda ver.
            m_EnableEpoch++;
            m_WasDeadOrAbsent = true;
            m_PlayerObject = null;
            m_NextResolveAt = 0f;
            // Terceira passada pré-render (item 3): -= antes do +=
            // para nunca assinar duas vezes se um OnEnable repetir
            // sem OnDisable no meio.
            Application.onBeforeRender -= Tick;
            Application.onBeforeRender += Tick;
        }

        private void OnDisable()
        {
            m_EnableEpoch++;
            Application.onBeforeRender -= Tick;
            // Sem guarda não há quem zere latch: desativar no meio do
            // tiro/mira/corrida não pode deixar o CoreInputHandler
            // lendo FireHeld/AimingHeld/SprintHeld da vida anterior
            // até a reativação. Mesmo reset total da morte (inclui
            // levantar do agachar); HudAimState.Reset nunca lança por
            // assinante quebrado, então teardown/unload é seguro.
            ResetHudActionState();
        }

        private void Update() => Tick();

        // Segunda passada antes do render (ver cabeçalho, item 3):
        // fecha borda de respawn/spawn que aconteceu depois do Update
        // e latch religado morto por produtor de ordem padrão. Em
        // regime vivo sem troca de spawn é só o assentamento (item
        // 4) — nunca reset, toque fresco do Update fica intacto. A
        // terceira passada é o onBeforeRender assinado no OnEnable,
        // p/ produtor em LateUpdate de ordem padrão (depois desta).
        private void LateUpdate() => Tick();

        // Retry limitado na mesma passada quando um assinante
        // síncrono troca spawn/classificação/card/época no meio do
        // TickOnce (ver cabeçalho, item 3): a iteração seguinte lê
        // snapshot novo e trata a troca como borda/assentamento já
        // antes do render. Teto p/ assinante que troca a cada
        // iteração não virar loop — o resto fica p/ a próxima
        // passada (m_LastGeneration não avançou p/ o estado final).
        private void Tick()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (!TickOnce() || !isActiveAndEnabled)
                    return;
            }
        }

        // true = estado trocou no meio das escritas, repetir já.
        private bool TickOnce()
        {
            int epoch = m_EnableEpoch;
            // Snapshot atômico COMPLETO (objeto + Generation +
            // Stats + State de um único Resolve): o predicado
            // morto/vivo sai dos componentes do snapshot, nunca de
            // HudLocalPlayer.State/GetHealth relidos depois — cada
            // releitura resolve de novo e pode parear o objeto/token
            // de um spawn com o LifeState/vida de outro se a troca
            // cair entre as leituras (borda um Tick atrasada =
            // flash/latch de um frame desenhado). Sem jogador:
            // player/stats/state null e generation é o token atual,
            // então sumir também avança a comparação.
            HudLocalPlayer.TryGetSnapshot(out GameObject player,
                out int generation, out CoreStatsHandler stats,
                out CorePlayerState state);
            bool spawnChanged = m_HasGeneration &&
                generation != m_LastGeneration;
            m_LastGeneration = generation;
            m_HasGeneration = true;
            if (spawnChanged)
            {
                // Troca de spawn: os caches são do personagem
                // anterior (mesmo GameObject poolado pode ter
                // controller/animator novos), então força
                // re-resolve — morto ou vivo. E a borda fica armada
                // JÁ, antes do predicado/reset/sync que podem
                // lançar: exceção num deles não pode consumir a
                // troca (o token já foi commitado acima) e deixar
                // latch/flash do personagem anterior sem borda no
                // Tick seguinte, quando a Generation já não muda.
                m_PlayerObject = null;
                m_WasDeadOrAbsent = true;
            }
            bool deadOrAbsent = IsDeadOrAbsent(player, stats, state);

            if (deadOrAbsent)
            {
                // Borda armada ANTES das chamadas que podem lançar
                // (reset/sync/clear de sistema variante): morte só
                // por vida (sem LifeState virar, logo sem Generation
                // nova no respawn) com sync lançando todo frame
                // morto não pode chegar viva com m_WasDeadOrAbsent
                // ainda false e pular o reset da borda.
                m_WasDeadOrAbsent = true;
                // Reset ANTES de capturar o card: leitura do card
                // lançando (reparo do snapshot) não pode pular o
                // reset total deste frame morto; a captura pós-
                // reset também já reflete virada de assinante
                // síncrono do reset, e a comparação final segue
                // detectando virada nas escritas seguintes.
                ResetHudActionState();
                bool cardArmed = CardArmed();
                // Assinante trocou spawn/classificação/época: não
                // escrever (sync/soco) no jogador velho; o retry da
                // mesma passada trata o estado novo (Generation
                // ainda não commitada p/ ele, ver
                // SnapshotStillCurrent).
                if (!SnapshotStillCurrent(player, generation,
                        deadOrAbsent: true, epoch))
                    return true;
                bool hadController = false;
                bool hadAnimator = false;
                if (player != null)
                {
                    ResolvePlayerSystems(player);
                    hadController = m_Controller != null;
                    hadAnimator = m_Animator != null;
                    // Morto: para o mecanismo de tiro já (o OnDisable do
                    // controller também faz, mas a janela vida=0 antes
                    // do LifeState virar ainda está com ele habilitado).
                    // Só no dono spawnado: fallback não-owner é
                    // réplica/variante e parar o tiro dela mexeria no
                    // visual replicado alheio; quando o dono chegar,
                    // o próximo frame morto (ou a pendência da borda)
                    // para o latch certo.
                    StopFiringIfOwner();
                    if (!SnapshotStillCurrent(player, generation,
                            deadOrAbsent: true, epoch))
                        return true;
                    SyncUnequippedWithCard();
                    if (!SnapshotStillCurrent(player, generation,
                            deadOrAbsent: true, epoch))
                        return true;
                    ClearPunch();
                }
                // Card virou durante as escritas: slot/sync foram
                // decididos pelo estado anterior — repetir já.
                // Idem assinante que recolocou o slot divergente
                // do card depois do reset, mesmo sem virar o
                // card (ou virando ida e volta), ou que destruiu/
                // detachou o controller/animator cacheado no meio
                // (sync/soco foram p/ o componente velho; o novo
                // divergente/enfileirado não espera a próxima
                // passada — no onBeforeRender ela é o frame
                // seguinte, já desenhado com flash/soco).
                // InputDirty: assinante síncrono das escritas
                // (StopFiring/SetUnequipped/ClearPunch/leitura do
                // card) religando tiro/mira/corrida/look/agachar
                // DEPOIS do reset deste Tick — dentro da mesma
                // chamada síncrona não há toque fresco legítimo,
                // então repetir já e resetar de novo na mesma
                // passada, sem desenhar o latch.
                return CardArmed() != cardArmed ||
                    CardSlotDivergent() ||
                    CachedSystemLost(player, hadController,
                        hadAnimator) ||
                    InputDirty() ||
                    !SnapshotStillCurrent(player, generation,
                        deadOrAbsent: true, epoch);
            }

            if (!m_WasDeadOrAbsent)
            {
                // Vivo em regime: só o assentamento escreve.
                return SettleAfterRespawn(player, generation, epoch);
            }
            m_WasDeadOrAbsent = false;

            // Borda do respawn/spawn: reset final antes do render e
            // antes de quem lê a ponte em ordem padrão. A sincronização
            // armado/punho aqui é só rede de segurança (o normal é já
            // ter sincronizado morto): se divergir, corrigir neste frame
            // ainda evita o flash, pois Tick (Update/LateUpdate) roda antes de desenhar.
            // Janela de assentamento armada ANTES de qualquer chamada
            // que pode lançar — inclusive o reset (assinante da mira
            // religando latch é síncrono): a borda já foi consumida
            // acima (m_WasDeadOrAbsent = false), então uma exceção
            // sem a janela armada deixaria o flash/soco sem a rede do
            // item 4 pelo resto da vida. Nasce pendente e só assenta
            // no fim, com o resultado real da borda; se StopFiring/
            // sync/clear lançar no meio, as pendências ficam de pé e
            // o assentamento repete sync e a limpeza do soco.
            m_SyncSettled = false;
            m_SyncReassertPending = true;
            m_SettleSyncUntil = Time.unscaledTime +
                SettleSyncWindowSeconds;
            m_PunchClearPending = true;
            m_SettlePunchUntil = Time.unscaledTime +
                SettlePunchWindowSeconds;
            m_StopFiringPending = true;
            m_StopFiringForced = false;
            m_SettleStopUntil = Time.unscaledTime +
                SettlePunchWindowSeconds;
            m_NextResolveAt = 0f;
            // Reset antes da captura do card (idem ramo morto):
            // a borda já foi consumida acima, então leitura do
            // card lançando antes do reset deixaria o latch da
            // vida anterior vivo e o assentamento — que nunca
            // repete o reset p/ não comer toque fresco — não
            // teria como desfazer isso.
            ResetHudActionState();
            bool cardArmedAtEdge = CardArmed();
            // Spawn/classificação/época trocou dentro do reset:
            // aborta sem sync no jogador velho e sem consumir as
            // pendências armadas acima; o retry da mesma passada
            // vê a Generation nova como borda de novo
            // (m_LastGeneration continua a deste snapshot).
            if (!SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch))
                return true;
            // Resolve sem esperar o throttle: sistema que nasceu entre
            // o último frame morto e este tem de ser pego já na borda.
            // Intervalo do assentamento já aqui: se resolve/sync/clear
            // lançar, o deadline que fica é o de 0,05 s, não o de
            // regime (0,25 s) que o clamp do fim não alcançaria.
            ResolvePlayerSystems(player, SettleResolveRetryInterval);
            bool hadControllerAtEdge = m_Controller != null;
            bool hadAnimatorAtEdge = m_Animator != null;
            // Foto pré-escritas p/ troca/degradação no meio delas
            // (ver m_StopFiringForced): arma corrente, score do
            // controller (dono/spawn/ativo) e animator utilizável.
            IWeapon weaponAtEdge = CurrentWeaponRef();
            int controllerScoreAtEdge = m_Controller != null
                ? ControllerScore(m_Controller) : -1;
            bool animatorGoodAtEdge = AnimatorGood();
            bool firingStopped = StopFiringIfOwner();
            if (!SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch))
                return true;
            SyncUnequippedWithCard(forceReassert: true);
            if (!SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch))
                return true;
            bool punchCleared = ClearPunch();
            if (!SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch))
                return true;

            // Componente cacheado destruído/detachado por assinante
            // no meio das escritas: sync/limpeza valeram p/ o velho,
            // então as pendências NÃO nascem assentadas mesmo se o
            // velho tinha convergido/limpado — o retry cai no
            // assentamento, que re-resolve já (perda zera o
            // throttle no Resolve) e fecha no componente novo.
            bool controllerLost = CachedControllerLost(player,
                hadControllerAtEdge);
            bool animatorLost = CachedAnimatorLost(player,
                hadAnimatorAtEdge);
            // Troca/degradação sem perda: assinante equipou outra
            // arma (latch dela não parado), tirou dono/spawn/ativo
            // do controller ou desligou o animator no meio das
            // escritas — o que foi parado/limpo valeu p/ o estado
            // anterior e a pendência correspondente reabre forçada
            // (retry já, re-resolve sem throttle p/ achar substituto
            // ativo ao lado em vez de esperar o poll de 0,05 s).
            bool weaponChanged = !ReferenceEquals(weaponAtEdge,
                CurrentWeaponRef());
            bool controllerDegraded = (m_Controller != null
                    ? ControllerScore(m_Controller) : -1) <
                controllerScoreAtEdge;
            bool animatorDegraded = animatorGoodAtEdge &&
                !AnimatorGood();
            if (controllerDegraded || animatorDegraded)
                m_NextResolveAt = 0f;

            // O que a borda não conseguiu fechar (controller ainda não
            // spawnado/divergente, animator ausente ou ainda sem
            // RuntimeAnimatorController) fica para a janela de
            // assentamento; o resto já nasce assentado e o regime
            // vivo não escreve nada.
            m_SyncSettled = !controllerLost && IsSyncSettled();
            // Não assentou (perdido, sem dono/spawn, inativo ou
            // divergente): a reafirmação forçada não pode ter
            // sido consumida pela chamada que não fechou — ex.:
            // dono perdido entre o sync e aqui fazia o
            // assentamento ver a flag convergida e nunca
            // republicar visual/pose quando o dono voltasse.
            if (!m_SyncSettled)
                m_SyncReassertPending = true;
            m_SettleCardArmed = cardArmedAtEdge;
            m_PunchClearPending = !punchCleared || animatorLost ||
                animatorDegraded;
            m_StopFiringPending = !firingStopped || controllerLost ||
                weaponChanged || controllerDegraded;
            m_StopFiringForced = weaponChanged || controllerDegraded;
            // O resolve da borda deixou deadline de regime (0,25 s);
            // com pendência aberta o primeiro retry do assentamento
            // é em 0,05 s, não 0,25 s depois (clamp único aqui — no
            // assentamento quem espaça é o intervalo do resolve).
            if (!m_SyncSettled || m_PunchClearPending ||
                m_StopFiringPending)
            {
                float settleRetryAt = Time.unscaledTime +
                    SettleResolveRetryInterval;
                if (m_NextResolveAt > settleRetryAt)
                    m_NextResolveAt = settleRetryAt;
            }
            // Card virou durante as escritas: as pendências acima já
            // refletem o card novo (IsSyncSettled relê), mas o slot
            // foi reafirmado pelo estado anterior — o retry cai no
            // assentamento (sem reset: toque fresco fica intacto),
            // que reafirma o slot e re-sincroniza. Idem
            // componente perdido acima.
            // Input sujo é diferente: religado por assinante
            // síncrono das escritas DEPOIS do reset da borda,
            // dentro desta mesma chamada — toque fresco legítimo
            // não nasce aqui dentro, e o assentamento nunca
            // reseta (comeria toque de verdade). Rearma a borda
            // p/ o retry resetar de novo já nesta passada; se o
            // teto de tentativas do Tick esgotar com o religador
            // persistindo, m_WasDeadOrAbsent fica de pé e a
            // próxima passada (LateUpdate/onBeforeRender/Update
            // -1000, antes dos produtores de toque) é borda de
            // novo, não regime com latch da vida anterior.
            // Dirty por último: a leitura do card (autorreparo
            // notificando) também pode religar o latch.
            bool cardFlipped = CardArmed() != cardArmedAtEdge ||
                CardSlotDivergent();
            bool inputDirty = InputDirty();
            if (inputDirty)
                m_WasDeadOrAbsent = true;
            // Snapshot por último, como nos ramos morto/assentamento:
            // a leitura final do card acima também pode disparar
            // assinante síncrono que troca o spawn, mata/cura ou
            // desativa/reativa a guarda DEPOIS da reconferência
            // pós-ClearPunch. Sem isto, essa troca só era vista na
            // passada seguinte — se esta borda caiu no
            // onBeforeRender, o frame desenhava o jogador novo com
            // arma/latch/soco da vida anterior (flash de um frame).
            // O retry trata o estado novo já nesta passada
            // (Generation/época/classificação divergem do snapshot).
            return cardFlipped ||
                controllerLost || animatorLost || inputDirty ||
                weaponChanged || controllerDegraded ||
                animatorDegraded ||
                !SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch);
        }

        /// <summary>
        /// Janela pós-respawn (item 4): só sincronização armado/punho
        /// até convergir e limpeza única do soco quando o animator
        /// aparecer — nunca reset de FireHeld/mira/corrida, que
        /// comeria toque fresco legítimo. Expira pelos prazos mesmo
        /// sem convergir (sem autoridade/spawn que nunca vem).
        ///
        /// Toque fresco × assinante síncrono: o supersede de
        /// tiro/soco e a foto do latch são da ENTRADA, antes de
        /// qualquer leitura/escrita desta passada. Antes o
        /// supersede lia FireHeld/card/slot DEPOIS do sync — o
        /// assinante síncrono do SetUnequipped (onWeaponChanged,
        /// NetworkVariable) religando FireHeld+card armado forjava
        /// "toque fresco", consumia a pendência sem parar/limpar e
        /// o latch atravessava; e latch religado por ele
        /// (tiro/mira/corrida/agachar/Move) nunca era resetado,
        /// pois o assentamento não reseta. Toque legítimo não
        /// nasce dentro desta pilha síncrona (produtores rodam em
        /// Update, fora dela), então latch que LIGA durante a
        /// passada é forjado e é apagado seletivamente na saída
        /// (finally, inclusive em exceção/retorno antecipado).
        /// O inverso idem: latch legítimo da entrada DESLIGADO
        /// pelo assinante — direto (FireHeld=false, Reset da
        /// mira) ou como dano colateral das invariantes da ponte
        /// (slot forjado p/ item corta o tiro e o espelho da
        /// mira; tiro/mira/agachar forjados cancelam a corrida
        /// legítima) — é RESTAURADO na saída: toque também não
        /// TERMINA dentro desta pilha, e sem restaurar o dedo
        /// fresco segurado era comido (watchdog do botão lê
        /// FireHeld falso com dedo abaixado como corte externo,
        /// esquece o pointerId e exige toque novo) mesmo com o
        /// supersede tendo protegido a pendência. Só a posse de
        /// câmera era restaurada; o resto do estado da entrada
        /// não. Restaurar exige o mesmo snapshot vivo e o mesmo
        /// card da entrada (morte/troca de spawn/época ou virada
        /// de card no meio da passada têm dono próprio — retry
        /// morto/borda/assentamento e o corte do DisarmNow — e
        /// restaurar por cima ressuscitaria ação da vida/card
        /// anterior).
        /// </summary>
        private bool SettleAfterRespawn(GameObject player,
            int generation, int epoch)
        {
            bool fireHeldAtEntry = HudInputBridge.FireHeld;
            int slotAtEntry = HudInputBridge.SelectedSlot;
            bool sprintAtEntry = HudInputBridge.SprintHeld;
            bool sprintExhaustedAtEntry =
                HudInputBridge.SprintExhausted;
            bool crouchAtEntry = HudInputBridge.CrouchToggled;
            bool aimingHeldAtEntry = HudInputBridge.AimingHeld;
            bool aimAtEntry = HudAimState.Aiming;
            Vector2 moveAtEntry = HudInputBridge.Move;
            HudInputBridge.LookSource lookOwnerAtEntry =
                HudInputBridge.LookOwner;
            // Foto do delta de câmera pendente: a ponte não tem
            // getter, mas consumir+redepositar na mesma pilha é
            // leitura sem efeito observável (main thread, nenhum
            // produtor/consumidor intercala; o acumulado já vem
            // grampeado ao teto, então o redepósito é exato).
            // Sem a foto, delta forjado somado durante a passada
            // — via AddLookDelta sem posse, ou como o próprio
            // dono da entrada — era indistinguível do legítimo
            // sempre que havia qualquer toque ativo na entrada e
            // girava a câmera no respawn (até o teto da ponte);
            // e no caminho de posse trocada o delta legítimo da
            // entrada era consumido junto com o forjado. Com a
            // foto, a saída restaura o delta exato da entrada.
            Vector2 lookDeltaAtEntry =
                HudInputBridge.ConsumeLookDelta();
            if (lookDeltaAtEntry != Vector2.zero)
                HudInputBridge.AddLookDelta(lookDeltaAtEntry);
            // Identidade completa do dono (fonte+pointerId): só a
            // fonte não distingue o dedo legítimo de um forjado da
            // mesma fonte com outro id no meio da passada.
            int lookOwnerIdAtEntry =
                HudInputBridge.LookOwnerPointerId;
            // Card DEPOIS da foto dos latches: a leitura pode
            // disparar assinante (autorreparo do snapshot) e
            // latch forjado por ele tem de cair na foto, não
            // virar "entrada". Slot esperado na saída = slot da
            // entrada já com a correção legítima do
            // ReaffirmCardSlot (3↔4 divergente do card): restaurar
            // o slot cru desfaria a reafirmação toda passada e o
            // slot divergente nunca assentava antes do render.
            bool cardArmedAtEntry = CardArmed();
            int expectedSlotAtEntry = !cardArmedAtEntry &&
                    slotAtEntry ==
                        HealthInventoryUpdater.SlotWeapon
                ? WeaponHudUpdater.SlotUnarmed
                : cardArmedAtEntry &&
                    slotAtEntry == WeaponHudUpdater.SlotUnarmed
                    ? HealthInventoryUpdater.SlotWeapon
                    : slotAtEntry;
            try
            {
                return SettleCore(player, generation, epoch,
                    fireHeldAtEntry, slotAtEntry, cardArmedAtEntry);
            }
            finally
            {
                ClearForgedSettleLatch(player, generation, epoch,
                    fireHeldAtEntry, expectedSlotAtEntry,
                    cardArmedAtEntry, sprintAtEntry,
                    sprintExhaustedAtEntry, crouchAtEntry,
                    aimingHeldAtEntry, aimAtEntry, moveAtEntry,
                    lookDeltaAtEntry, lookOwnerAtEntry,
                    lookOwnerIdAtEntry);
            }
        }

        // Apaga o que ligou e restaura o que desligou durante a
        // passada de assentamento (ver acima). Mira primeiro: o
        // Reset dispara AimingChanged e o assinante pode forjar
        // outro latch na saída — o laço limitado reconfere, como
        // o sanduíche do ResetHudActionState. Ordem das
        // restaurações p/ as invariantes da ponte não comerem o
        // restaurado: slot (o setter corta tiro/espelho ao
        // cruzar item) antes de mira/tiro; Move/agachar/mira/
        // tiro antes da corrida (todos cancelam a corrida ao
        // ligar — inclusive o Move restaurado, borda de subida
        // acima do limiar), e a corrida religada por último já
        // ancora no Move restaurado, então nem Move minúsculo
        // ampliado pelo assinante segue resíduo. Coexistências
        // que a ponte proíbe (corrida+agachar/mira) não são
        // restauradas juntas: agachar/mira da entrada vencem e
        // a corrida não religa por cima (o setter dela levantaria
        // o agachar). Mira só restaura com slot esperado de arma
        // (mira da entrada com punho/item é resíduo impossível,
        // não toque fresco). Look: a posse é comparada pela
        // identidade completa (fonte+pointerId, via
        // LookOwnerPointerId) — toque legítimo não nasce nem
        // termina dentro desta pilha síncrona, então QUALQUER
        // troca de dono durante a passada é forjada: posse nova
        // (inclusive id ≠ 0, que o ReleaseLook com id 0 antigo
        // nunca soltava e bloqueava a outra fonte até o watchdog
        // do produtor, mesmo com tiro legítimo segurado — o gate
        // !AnyTouchActive antigo também a preservava) sai pelo
        // id exato. Dono legítimo da entrada substituído ou
        // só liberado pelo assinante é RESTAURADO: sem isto o
        // dedo legítimo parado perdia a arbitragem e o outro
        // dedo roubava o giro sem ele levantar (reivindicar de
        // novo só aconteceria no próximo drag dele). Restaurar
        // exige delta não-zero (a ponte não reivindica com zero
        // de propósito): epsilon de 1e-18 px reivindica sem
        // girar a câmera. O delta acumulado é normalizado p/ a
        // foto exata da entrada em TODOS os caminhos (com ou
        // sem troca de dono): forjado somado durante a passada
        // — via AddLookDelta sem posse ou como o próprio dono
        // da entrada — sai, e o legítimo pendente não é comido
        // junto no caminho de posse trocada nem o epsilon da
        // restauração fica de resíduo. Snapshot trocado no
        // meio da passada zera o delta em vez de restaurar o
        // da vida anterior (quem limpa o resto é o reset do
        // retry morto/borda). Reescala de sensibilidade
        // síncrona do pendente durante a passada é desfeita
        // pela normalização, como qualquer outra escrita na
        // pilha: o próximo drag já usa a sensibilidade nova.
        private void ClearForgedSettleLatch(GameObject player,
            int generation, int epoch, bool fireHeldAtEntry,
            int expectedSlotAtEntry, bool cardArmedAtEntry,
            bool sprintAtEntry, bool sprintExhaustedAtEntry,
            bool crouchAtEntry, bool aimingHeldAtEntry,
            bool aimAtEntry, Vector2 moveAtEntry,
            Vector2 lookDeltaAtEntry,
            HudInputBridge.LookSource lookOwnerAtEntry,
            int lookOwnerIdAtEntry)
        {
            bool expectedPrimary = expectedSlotAtEntry ==
                    HealthInventoryUpdater.SlotWeapon ||
                expectedSlotAtEntry ==
                    WeaponHudUpdater.SlotUnarmed;
            bool restoreSprint = sprintAtEntry && !crouchAtEntry &&
                !aimAtEntry && !aimingHeldAtEntry &&
                !(fireHeldAtEntry && expectedPrimary);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // Restaurar só no mesmo snapshot vivo; ação
                // (slot/tiro/mira) só também com o mesmo card —
                // virada de card tem o corte próprio do updater
                // e o retry assenta o card novo. Apagar forjado
                // vale sempre (nunca ressuscita nada).
                bool snapshotCurrent = SnapshotStillCurrent(
                    player, generation, deadOrAbsent: false, epoch);
                bool restoreAction = snapshotCurrent &&
                    CardArmed() == cardArmedAtEntry;
                if (!aimAtEntry && HudAimState.Aiming)
                    HudAimState.Reset();
                if (!fireHeldAtEntry && HudInputBridge.FireHeld)
                    HudInputBridge.FireHeld = false;
                if (!sprintAtEntry && HudInputBridge.SprintHeld)
                    HudInputBridge.SprintHeld = false;
                if (!crouchAtEntry && HudInputBridge.CrouchToggled)
                    HudInputBridge.CrouchToggled = false;
                if (!aimingHeldAtEntry && HudInputBridge.AimingHeld)
                    HudInputBridge.AimingHeld = false;
                if (restoreAction &&
                    HudInputBridge.SelectedSlot !=
                        expectedSlotAtEntry)
                    HudInputBridge.SelectedSlot =
                        expectedSlotAtEntry;
                if (snapshotCurrent
                        ? HudInputBridge.Move != moveAtEntry
                        : moveAtEntry == Vector2.zero &&
                            HudInputBridge.Move != Vector2.zero)
                    HudInputBridge.Move = moveAtEntry;
                if (snapshotCurrent && crouchAtEntry &&
                    !HudInputBridge.CrouchToggled)
                    HudInputBridge.CrouchToggled = true;
                if (restoreAction && aimAtEntry &&
                    expectedSlotAtEntry ==
                        HealthInventoryUpdater.SlotWeapon &&
                    !HudAimState.Aiming)
                    HudAimState.SetAiming(true);
                if (restoreAction && aimingHeldAtEntry &&
                    expectedSlotAtEntry ==
                        HealthInventoryUpdater.SlotWeapon &&
                    !HudInputBridge.AimingHeld)
                    HudInputBridge.AimingHeld = true;
                // SetAiming despacha: assinante pode ter matado/
                // trocado spawn ou virado o card durante a
                // restauração da mira — reconferir antes de
                // religar tiro/corrida/posse por cima.
                snapshotCurrent = SnapshotStillCurrent(player,
                    generation, deadOrAbsent: false, epoch);
                restoreAction = snapshotCurrent &&
                    CardArmed() == cardArmedAtEntry;
                if (restoreAction && fireHeldAtEntry &&
                    !HudInputBridge.FireHeld)
                    HudInputBridge.FireHeld = true;
                if (snapshotCurrent && restoreSprint &&
                    !HudInputBridge.SprintHeld)
                    HudInputBridge.SprintHeld = true;
                if (snapshotCurrent && sprintExhaustedAtEntry &&
                    HudInputBridge.SprintHeld &&
                    !HudInputBridge.SprintExhausted)
                    HudInputBridge.SprintExhausted = true;
                HudInputBridge.LookSource lookOwnerNow =
                    HudInputBridge.LookOwner;
                int lookOwnerIdNow =
                    HudInputBridge.LookOwnerPointerId;
                bool lookOwnerChanged =
                    lookOwnerNow != lookOwnerAtEntry ||
                    (lookOwnerNow !=
                            HudInputBridge.LookSource.None &&
                        lookOwnerIdNow != lookOwnerIdAtEntry);
                if (lookOwnerChanged)
                {
                    if (lookOwnerNow !=
                            HudInputBridge.LookSource.None)
                    {
                        // Posse forjada sai pelo id exato; o
                        // delta é normalizado abaixo.
                        HudInputBridge.ReleaseLook(
                            lookOwnerNow, lookOwnerIdNow);
                    }
                    // Sem restaurar dono da vida anterior se
                    // o snapshot trocou no meio da passada:
                    // quem limpa é o reset do retry morto/
                    // borda, não a posse religada aqui.
                    if (snapshotCurrent &&
                        lookOwnerAtEntry !=
                            HudInputBridge.LookSource.None)
                        RestoreLookOwner(lookOwnerAtEntry,
                            lookOwnerIdAtEntry);
                }
                // Delta exato da entrada, em todos os caminhos
                // (ver comentário acima): consumir o acumulado
                // corrente — forjado somado, legítimo comido ou
                // epsilon da restauração — e redepositar só a
                // foto. Snapshot trocado: foto é da vida
                // anterior, zera sem redepositar.
                HudInputBridge.ConsumeLookDelta();
                if (snapshotCurrent &&
                    lookDeltaAtEntry != Vector2.zero)
                    HudInputBridge.AddLookDelta(lookDeltaAtEntry);
                // Divergência restante nos DOIS sentidos (forjado
                // ligado ou legítimo ainda desligado), só onde a
                // restauração era devida — snapshot/card trocado
                // não vira laço até o teto por estado que o retry
                // vai resetar/assentar.
                bool forgedLeft =
                    (!aimAtEntry && HudAimState.Aiming) ||
                    (restoreAction && aimAtEntry &&
                        expectedSlotAtEntry ==
                            HealthInventoryUpdater.SlotWeapon &&
                        !HudAimState.Aiming) ||
                    (!fireHeldAtEntry && HudInputBridge.FireHeld) ||
                    (restoreAction && fireHeldAtEntry &&
                        !HudInputBridge.FireHeld) ||
                    (!sprintAtEntry && HudInputBridge.SprintHeld) ||
                    (snapshotCurrent && restoreSprint &&
                        !HudInputBridge.SprintHeld) ||
                    (!crouchAtEntry &&
                        HudInputBridge.CrouchToggled) ||
                    (snapshotCurrent && crouchAtEntry &&
                        !HudInputBridge.CrouchToggled) ||
                    (!aimingHeldAtEntry &&
                        HudInputBridge.AimingHeld) ||
                    (restoreAction && aimingHeldAtEntry &&
                        expectedSlotAtEntry ==
                            HealthInventoryUpdater.SlotWeapon &&
                        !HudInputBridge.AimingHeld) ||
                    (restoreAction &&
                        HudInputBridge.SelectedSlot !=
                            expectedSlotAtEntry) ||
                    (snapshotCurrent
                        ? HudInputBridge.Move != moveAtEntry
                        : moveAtEntry == Vector2.zero &&
                            HudInputBridge.Move != Vector2.zero) ||
                    (snapshotCurrent
                        ? HudInputBridge.LookOwner !=
                                lookOwnerAtEntry ||
                            (HudInputBridge.LookOwner !=
                                    HudInputBridge.LookSource
                                        .None &&
                                HudInputBridge
                                    .LookOwnerPointerId !=
                                    lookOwnerIdAtEntry)
                        : lookOwnerChanged &&
                            HudInputBridge.LookOwner !=
                                HudInputBridge.LookSource.None);
                if (!forgedLeft)
                    return;
            }
        }

        // Devolve a posse do giro ao dedo legítimo da entrada do
        // assentamento (ver ClearForgedSettleLatch). Delta
        // epsilon: o menor que a ponte aceita como reivindicação
        // (sqrMagnitude > 0) sem girar a câmera de forma
        // perceptível nem somar ao gesto seguinte.
        private static void RestoreLookOwner(
            HudInputBridge.LookSource source, int pointerId) =>
            HudInputBridge.TryAddLookDelta(source, pointerId,
                new Vector2(1e-18f, 0f));

        private bool SettleCore(GameObject player,
            int generation, int epoch, bool fireHeldAtEntry,
            int slotAtEntry, bool cardArmedAtEntry)
        {
            bool cardArmed = CardArmed();
            // Slot efetivo da entrada: divergência que o
            // ReaffirmCardSlot corrige nesta passada (punho com
            // slot 3 vira 4, armado com slot 4 vira 3) — o toque
            // fresco nesse estado é a ação do card (soco/tiro),
            // não a do slot velho. Card da FOTO da entrada, não
            // o relido aqui: a leitura do card na entrada pode
            // disparar assinante síncrono que vira o card, e
            // parear o FireHeld/slot da entrada com o card novo
            // forjava o supersede abaixo — dedo de soco segurado
            // com o card virando p/ armado consumia a pendência
            // de tiro sem StopFiring (rajada pré-morte retomava
            // na arma nova), e o inverso consumia a do soco sem
            // limpar o trigger pré-morte.
            int effectiveSlotAtEntry = !cardArmedAtEntry &&
                    slotAtEntry ==
                        HealthInventoryUpdater.SlotWeapon
                ? WeaponHudUpdater.SlotUnarmed
                : cardArmedAtEntry &&
                    slotAtEntry == WeaponHudUpdater.SlotUnarmed
                    ? HealthInventoryUpdater.SlotWeapon
                    : slotAtEntry;
            // Card virou dentro da janela: a reafirmação feita
            // p/ o estado anterior não cobre visual/pose do novo.
            if (cardArmed != m_SettleCardArmed)
                m_SyncReassertPending = true;
            // Troca de identidade ENTRE passadas (ver item 4):
            // as verificações de perda/degradação abaixo só
            // olham o meio das escritas desta passada; substituto
            // descoberto pelo Resolve numa passada posterior —
            // inclusive com o assentamento já encerrado no
            // sistema anterior, quando o retorno antecipado nem
            // resolvia — nunca tinha sync/stop/soco verificados
            // e piscava/retomava ação pré-morte. Resolve já aqui,
            // antes do cálculo das pendências, enquanto a janela
            // ou alguma pendência estiver aberta (fora dela é
            // regime e não se escreve nem se varre); identidade
            // que trocou reabre só a pendência do seu sistema,
            // com prazo novo curto. Nascimento (null -> sistema)
            // não reabre nem força: a pendência já estava de pé
            // e toque fresco continua superando stop/soco.
            if (Time.unscaledTime <= m_SettleSyncUntil ||
                m_PunchClearPending || m_StopFiringPending)
            {
                WeaponController previousController = m_Controller;
                Animator previousAnimator = m_Animator;
                ResolvePlayerSystems(player,
                    SettleResolveRetryInterval);
                if (!ReferenceEquals(previousController, null) &&
                    !ReferenceEquals(previousController,
                        m_Controller))
                {
                    m_SyncSettled = false;
                    m_SyncReassertPending = true;
                    float syncUntil = Time.unscaledTime +
                        SettlePunchWindowSeconds;
                    if (m_SettleSyncUntil < syncUntil)
                        m_SettleSyncUntil = syncUntil;
                    m_StopFiringPending = true;
                    m_StopFiringForced = true;
                    m_SettleStopUntil = Time.unscaledTime +
                        SettlePunchWindowSeconds;
                }
                if (!ReferenceEquals(previousAnimator, null) &&
                    !ReferenceEquals(previousAnimator, m_Animator))
                {
                    m_PunchClearPending = true;
                    m_SettlePunchUntil = Time.unscaledTime +
                        SettlePunchWindowSeconds;
                }
            }
            // Divergência de slot fica fora do teto da janela:
            // armado+4 ninguém corrige em regime (ver
            // CardSlotDivergent) e desarmado+3 só o poll do
            // updater corrige — expirar aqui deixava o botão de
            // ação na ação errada até a próxima troca de card.
            // Corrigida, a passada seguinte já não tem pendência;
            // assinante re-forjando todo Tick é o único custo, e
            // ele já disputava o slot com o poll.
            bool syncPending = ((!m_SyncSettled ||
                    m_SyncReassertPending ||
                    cardArmed != m_SettleCardArmed) &&
                Time.unscaledTime <= m_SettleSyncUntil) ||
                CardSlotDivergent();
            bool punchPending = m_PunchClearPending &&
                Time.unscaledTime <= m_SettlePunchUntil;
            bool stopPending = m_StopFiringPending &&
                Time.unscaledTime <= m_SettleStopUntil;
            // Pendência expirada não reativa depois (limpar tarde
            // comeria ação legítima); o sync segue na janela dele.
            if (!punchPending)
                m_PunchClearPending = false;
            if (!stopPending)
            {
                m_StopFiringPending = false;
                m_StopFiringForced = false;
            }
            if (!syncPending && !punchPending && !stopPending)
            {
                // Janela encerrada (convergido ou expirada): não
                // deixar pendência velha reativar numa troca de
                // jogador muito depois.
                m_SyncSettled = true;
                m_SyncReassertPending = false;
                return false;
            }

            // Troca de spawn dentro da janela não chega aqui: o
            // Tick a detecta pela Generation e a trata como borda
            // nova (reset total + janela recomeçada), vivo ou morto.
            // Retry de resolve no ritmo do poll do updater enquanto
            // há pendência (ver SettleResolveRetryInterval).
            ResolvePlayerSystems(player, SettleResolveRetryInterval);
            bool hadControllerAtEdge = m_Controller != null;
            bool hadAnimatorAtEdge = m_Animator != null;
            // Foto pré-escritas, idem borda: troca de arma ou
            // degradação de controller/animator durante o sync/
            // stop/punch reabre a pendência correspondente.
            IWeapon weaponBeforeWrites = CurrentWeaponRef();
            int controllerScoreBeforeWrites = m_Controller != null
                ? ControllerScore(m_Controller) : -1;
            bool animatorGoodBeforeWrites = AnimatorGood();
            // Mesmo anti-fantasma do Tick: spawn/classificação/
            // época trocou desde o snapshot, não sincronizar no
            // jogador velho — o retry é borda/morte nova.
            if (!SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch))
                return true;
            if (syncPending)
            {
                // Card pode ter virado DEPOIS do reset da borda
                // (assinante síncrono/toque no mesmo frame): sem
                // reafirmar o slot aqui, SelectedSlot fica no modo
                // arma (3) desarmado até o poll do updater (botão
                // não soca nesse vão) ou no sentinela do punho (4)
                // armado p/ sempre (botão soca com arma na mão).
                // Slot de item (0..2) continua respeitado, como
                // no reset.
                ReaffirmCardSlot();
                SyncUnequippedWithCard(forceReassert: true);
                m_SyncSettled = IsSyncSettled();
                // Idem borda: não assentou, reafirmação segue
                // pendente p/ quando dono/spawn/ativo fechar.
                if (!m_SyncSettled)
                    m_SyncReassertPending = true;
                m_SettleCardArmed = cardArmed;
                if (!SnapshotStillCurrent(player, generation,
                        deadOrAbsent: false, epoch))
                    return true;
            }
            // Toque fresco pós-respawn manda mais que a pendência:
            // dedo no botão de ação já nesta vida (FireHeld religado
            // DEPOIS do reset da borda — dedo segurado através da
            // morte não religa, o watchdog esqueceu o pointerId)
            // consome a pendência sem parar tiro/limpar soco, senão
            // o assentamento comia a primeira ação legítima quando
            // o sistema tardio aparecia no mesmo frame do toque.
            // Armado vale p/ o tiro; desarmado, p/ o soco — o outro
            // continua sendo limpo (latch de tiro com punho na mão
            // não é ação legítima, e vice-versa). Foto da ENTRADA
            // (ver SettleAfterRespawn): card/slot/FireHeld lidos
            // aqui, depois do sync, seriam forjáveis pelo assinante
            // síncrono. Stop forçado (arma trocou nas escritas de
            // uma passada anterior) não é superado por toque.
            // Card virado entre a foto da entrada e esta passada
            // não supera nada: o gesto segurado era da ação do
            // card anterior (ver effectiveSlotAtEntry) — para/
            // limpa mesmo assim, o retry assenta o card novo.
            bool cardFlippedSinceEntry =
                cardArmed != cardArmedAtEntry;
            bool stopSuperseded = stopPending &&
                !m_StopFiringForced && cardArmedAtEntry &&
                !cardFlippedSinceEntry &&
                effectiveSlotAtEntry ==
                    HealthInventoryUpdater.SlotWeapon &&
                fireHeldAtEntry;
            bool firingStopped = stopPending && !stopSuperseded &&
                StopFiringIfOwner();
            if (stopPending && !SnapshotStillCurrent(player,
                    generation, deadOrAbsent: false, epoch))
                return true;
            bool punchSuperseded = punchPending &&
                !cardArmedAtEntry && !cardFlippedSinceEntry &&
                effectiveSlotAtEntry ==
                    WeaponHudUpdater.SlotUnarmed &&
                fireHeldAtEntry;
            // Só consome a pendência quando a limpeza foi de fato
            // verificada no controller atual: animator presente
            // mas ainda sem RuntimeAnimatorController não limpa
            // nada e a pendência fica até ele nascer (ou expirar).
            // Sem re-resetar trigger já descartado (ver
            // m_PunchTriggerCleared): repetição é só crossfade.
            bool punchCleared = punchPending && !punchSuperseded &&
                m_Animator != null &&
                ClearPunch(resetTrigger: false);
            // Componente perdido no meio das escritas (assinante
            // destruiu/detachou o cacheado): convergência/limpeza
            // do velho não assenta o novo — pendências ficam de pé
            // e o retry re-resolve já, na mesma passada.
            bool controllerLost = CachedControllerLost(player,
                hadControllerAtEdge);
            bool animatorLost = CachedAnimatorLost(player,
                hadAnimatorAtEdge);
            // Troca/degradação sem perda, idem borda: o stop/sync/
            // limpeza valeu p/ a arma/controller/animator anterior.
            // Pendências reabrem com prazo novo curto (a janela
            // original pode já ter expirado p/ o stop/soco — sem
            // prazo novo a reabertura expiraria na passada
            // seguinte sem ter parado/limpo o substituto) e o
            // re-resolve do retry é imediato, sem throttle.
            bool weaponChanged = !ReferenceEquals(
                weaponBeforeWrites, CurrentWeaponRef());
            bool controllerDegraded = (m_Controller != null
                    ? ControllerScore(m_Controller) : -1) <
                controllerScoreBeforeWrites;
            bool animatorDegraded = animatorGoodBeforeWrites &&
                !AnimatorGood();
            if (controllerLost || controllerDegraded)
            {
                m_SyncSettled = false;
                m_SyncReassertPending = true;
                float syncUntil = Time.unscaledTime +
                    SettlePunchWindowSeconds;
                if (m_SettleSyncUntil < syncUntil)
                    m_SettleSyncUntil = syncUntil;
            }
            if (weaponChanged || controllerDegraded)
            {
                m_StopFiringPending = true;
                m_StopFiringForced = true;
                m_SettleStopUntil = Time.unscaledTime +
                    SettlePunchWindowSeconds;
            }
            else if (stopSuperseded ||
                (firingStopped && !controllerLost))
            {
                // Uma vez só, ver item 4.
                m_StopFiringPending = false;
                m_StopFiringForced = false;
            }
            // Soco superado por toque fresco da entrada não reabre
            // pela degradação: o estado Punch do substituto pode
            // ser o soco legítimo em curso.
            if (animatorDegraded && !punchSuperseded)
            {
                m_PunchClearPending = true;
                m_SettlePunchUntil = Time.unscaledTime +
                    SettlePunchWindowSeconds;
            }
            else if (punchSuperseded ||
                (punchCleared && !animatorLost))
                m_PunchClearPending = false; // uma vez só, ver item 4.
            // Perda (não degradação) com pendência ainda de pé:
            // o prazo curto original não pode expirar antes de o
            // substituto aparecer — o sync já ganhava prazo novo
            // na perda acima, mas stop/soco não, e perda perto do
            // fim da janela deixava o latch/trigger do substituto
            // sem parada/limpeza. Só estende pendência viva:
            // superada por toque fresco ou já verificada, a perda
            // não reabre nada (não comer ação legítima).
            if (controllerLost && m_StopFiringPending)
            {
                float stopUntil = Time.unscaledTime +
                    SettlePunchWindowSeconds;
                if (m_SettleStopUntil < stopUntil)
                    m_SettleStopUntil = stopUntil;
            }
            if (animatorLost && m_PunchClearPending)
            {
                float punchUntil = Time.unscaledTime +
                    SettlePunchWindowSeconds;
                if (m_SettlePunchUntil < punchUntil)
                    m_SettlePunchUntil = punchUntil;
            }
            if (controllerDegraded || animatorDegraded)
                m_NextResolveAt = 0f;
            return CardArmed() != cardArmed ||
                CardSlotDivergent() ||
                controllerLost || animatorLost ||
                weaponChanged || controllerDegraded ||
                animatorDegraded ||
                !SnapshotStillCurrent(player, generation,
                    deadOrAbsent: false, epoch);
        }

        // Armado p/ esta guarda = foto da rodada E estado vivo do
        // card armados. WeaponCardState.IsArmed sozinho é a foto
        // PINADA durante uma rodada de notificação: se a guarda
        // rodar dentro dela (assinante síncrono de reset/StopFiring/
        // SetUnequipped que virou o card p/ punho e chamou de volta,
        // ou Tick alcançado de um handler do card), o pin ainda dizia
        // armado e o sync/slot reafirmavam a arma que o estado vivo
        // já tinha desarmado — flash/tiro no respawn. LatestSnapshot
        // sozinho teria o buraco inverso (rearmou no meio da rodada
        // do punho: mostrar arma antes da rodada final coalescida
        // aplicar o estado). O AND tem viés punho nos dois sentidos
        // (mesmo critério do AimButton/CrosshairModule): divergência
        // pin×vivo lê desarmado, e quando a rodada fecha o valor
        // muda e as comparações de card dos retries detectam a
        // virada e repetem na mesma passada. Fora de rodada pin e
        // vivo são idênticos: comportamento inalterado.
        private static bool CardArmed() =>
            WeaponCardState.IsArmed &&
            WeaponCardState.LatestSnapshot.IsArmed;

        // Slot em desacordo com o card, nos DOIS sentidos:
        // desarmado com o slot ainda no modo arma (3) atiraria em
        // vez de socar; armado com o slot ainda no sentinela do
        // punho (4) socaria em vez de atirar — e este segundo o
        // poll do updater NÃO corrige em regime (o ramo armado do
        // EnforceCardState não mexe no slot; só a transição do
        // card chama ReselectWeaponMode), então rearmar com o
        // updater desligado ou assinante forjando o slot 4 no
        // sync deixava o botão de ação socando com a arma na mão
        // até a próxima troca de card. Slot de item (0..2) não é
        // divergência em nenhum sentido (respeitado, como no
        // updater).
        private static bool CardSlotDivergent() =>
            CardArmed()
                ? HudInputBridge.SelectedSlot ==
                    WeaponHudUpdater.SlotUnarmed
                : HudInputBridge.SelectedSlot ==
                    HealthInventoryUpdater.SlotWeapon;

        // Ativo na hierarquia também: variante inativa dono+spawnada
        // convergida assentava a pendência e o controller real
        // ativo/divergente ao lado nunca era sincronizado pela
        // guarda (flash até o poll do updater) — o resolve só
        // troca p/ candidato melhor enquanto há pendência aberta.
        private bool IsSyncSettled() =>
            !m_SyncReassertPending &&
            m_Controller != null && m_Controller.IsSpawned &&
            m_Controller.IsOwner &&
            m_Controller.gameObject.activeInHierarchy &&
            m_Controller.IsUnequipped == !CardArmed();

        // Reconferência anti-fantasma: o snapshot do Tick continua
        // sendo o estado atual depois de chamadas com assinantes
        // síncronos (reset da mira, StopFiring, SetUnequipped,
        // ClearPunch)? Objeto + Generation + classificação
        // morto/vivo de um novo snapshot atômico completo (morte/
        // cura só por vida não muda a Generation, mas muda a
        // classificação — continuar escrevendo pelo ramo velho
        // consumia pendência/respawn) e época de enable da guarda;
        // divergiu, quem chamou aborta sem escrever no jogador
        // velho e o retry da mesma passada trata o estado novo,
        // pois m_LastGeneration não avançou p/ ele.
        private bool SnapshotStillCurrent(GameObject player,
            int generation, bool deadOrAbsent, int epoch)
        {
            if (epoch != m_EnableEpoch)
                return false;
            HudLocalPlayer.TryGetSnapshot(out GameObject current,
                out int currentGeneration,
                out CoreStatsHandler stats,
                out CorePlayerState state);
            return currentGeneration == generation &&
                ReferenceEquals(current, player) &&
                IsDeadOrAbsent(current, stats, state) == deadOrAbsent;
        }

        // Só componentes do snapshot atômico do Tick (ver lá):
        // nenhuma releitura de HudLocalPlayer aqui. Mesma tabela do
        // GetHealthCore: max <= 0 (stats não inicializados/sem stat)
        // é vida desconhecida, não morte — e GetCurrentValue nem é
        // chamado nesse caso (logaria warning a cada Tick); vida
        // NaN lê como zerada (!(current > 0)), nunca vivo eterno.
        private static bool IsDeadOrAbsent(GameObject player,
            CoreStatsHandler stats, CorePlayerState state)
        {
            if (player == null)
                return true;
            if (state != null && !state.IsActive)
                return true;
            if (stats == null)
                return false;
            float max = stats.GetMaxValue(StatKeys.Health);
            return max > 0f &&
                !(stats.GetCurrentValue(StatKeys.Health) > 0f);
        }

        /// <summary>
        /// Reset total pelo ponto único da ponte, em sanduíche com a
        /// mira (mesma ordem da ActionButtonsStateGuard): o primeiro
        /// ResetAllInput limpa tiro/mira-espelho/corrida+exausto/
        /// agachar/Move/delta e posse do giro/âncoras antes do
        /// evento; HudAimState.Reset zera a fonte e dispara
        /// AimingChanged p/ o integrador sair do ADS (só dispara se
        /// estava mirando — sem toggle fantasma no respawn); o
        /// segundo, em finally, apaga qualquer latch da ponte
        /// religado por assinante síncrono e roda mesmo se um
        /// assinante lançar. Mas o sanduíche sozinho não apaga a
        /// FONTE da mira religada dentro do próprio dispatch
        /// (assinante de AimingChanged(false) chamando
        /// SetAiming(true): o segundo ResetAllInput só zerava o
        /// espelho e HudAimState.Aiming atravessava a borda) nem
        /// latch religado na leitura do card do sentinela — por
        /// isso o sanduíche repete, limitado, enquanto
        /// InputDirty; persistindo além do teto, quem fecha é a
        /// reconferência de fim de Tick (morto repete; borda
        /// rearma), nunca o assentamento.
        /// Idempotente e seguro todo frame morto/ausente e na borda:
        /// dedo segurado através da morte não retoma nada — os
        /// watchdogs dos botões esquecem o pointerId e retomar
        /// exige toque novo. SelectedSlot o ResetAllInput não toca
        /// de propósito: o slot do card é reafirmado aqui nos dois
        /// sentidos (slot de item 0..2 respeitado).
        /// </summary>
        private static void ResetHudActionState()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                HudInputBridge.ResetAllInput();
                try
                {
                    HudAimState.Reset();
                }
                finally
                {
                    HudInputBridge.ResetAllInput();
                }
                ReaffirmCardSlot();
                if (!InputDirty())
                    return;
            }
        }

        // Algum latch de ação de pé: fonte da mira (o espelho
        // sozinho não basta, ver acima), ponte inteira
        // (tiro/mira-espelho/corrida/Move/posse+delta do giro)
        // e agachar, que AnyTouchActive exclui de propósito
        // (postura) mas o reset total levanta.
        private static bool InputDirty() =>
            HudAimState.Aiming ||
            HudInputBridge.AnyTouchActive ||
            HudInputBridge.CrouchToggled;

        // Reafirma o slot do card nos dois sentidos (ver
        // CardSlotDivergent). O setter 4->3 não corta FireHeld
        // (corte é só transição p/ item), então toque fresco
        // armado com slot forjado vira tiro, não é comido; 3->4
        // limpa o espelho da mira, como o DisarmNow do updater.
        private static void ReaffirmCardSlot()
        {
            if (CardArmed())
            {
                if (HudInputBridge.SelectedSlot ==
                        WeaponHudUpdater.SlotUnarmed)
                    HudInputBridge.SelectedSlot =
                        HealthInventoryUpdater.SlotWeapon;
            }
            else if (HudInputBridge.SelectedSlot ==
                    HealthInventoryUpdater.SlotWeapon)
                HudInputBridge.SelectedSlot =
                    WeaponHudUpdater.SlotUnarmed;
        }

        /// <summary>
        /// Para o mecanismo de tiro só no controller spawnado E dono
        /// (mesmo gate do sync): fallback não-owner é réplica/
        /// variante e o StopFiring dela mexeria no visual replicado
        /// alheio. Retorna true só quando parou de fato numa arma
        /// atual — controller/arma ausente ou sem dono mantém a
        /// pendência do assentamento de pé até o sistema tardio
        /// aparecer (ou o teto curto expirar).
        /// </summary>
        private bool StopFiringIfOwner()
        {
            if (m_Controller == null || !m_Controller.IsSpawned ||
                !m_Controller.IsOwner)
                return false;
            var weapon = m_Controller.CurrentWeapon;
            // IWeapon é interface: arma destruída (fake-null) não
            // é == null por ela, e StopFiring no objeto morto
            // consumia a pendência sem parar o mecanismo da
            // arma substituta.
            if (weapon == null ||
                (weapon is Object weaponObject &&
                 weaponObject == null))
                return false;
            weapon.StopFiring();
            return true;
        }

        /// <summary>
        /// Card × template divergindo = flash (punho) ou arma atrasada
        /// (rearmou morto). Na divergência e só com o controller
        /// spawnado e dono (antes disso o mismatch persiste e o
        /// próximo frame morto/borda tenta de novo). Ver item 1.
        /// forceReassert (borda/assentamento, uma vez por vida/
        /// virada de card): chama mesmo convergido, p/ visual/
        /// pose em rede divergidos por fora da flag — só consome
        /// a pendência em controller ativo na hierarquia, senão
        /// variante inativa gastava a reafirmação e o controller
        /// real ativo ao lado seguia com o flash.
        /// </summary>
        private void SyncUnequippedWithCard(
            bool forceReassert = false)
        {
            if (m_Controller == null || !m_Controller.IsSpawned ||
                !m_Controller.IsOwner)
                return;
            bool unequipped = !CardArmed();
            bool reassert = forceReassert &&
                m_SyncReassertPending &&
                m_Controller.gameObject.activeInHierarchy;
            if (m_Controller.IsUnequipped != unequipped ||
                reassert)
                m_Controller.SetUnequipped(unequipped);
            // Só depois da chamada retornar: exceção mantém a
            // pendência p/ o assentamento repetir.
            if (reassert)
                m_SyncReassertPending = false;
        }

        /// <summary>
        /// Soco não atravessa a morte: trigger pendente é descartado e
        /// o estado Punch em curso sai para PunchEmpty. Não mexe no
        /// peso da camada (quem manda é o HudHipCarryPose, que zera ao
        /// ver o estado vazio) nem em esqueleto/animação. Retorna
        /// true só quando a limpeza foi verificada no
        /// RuntimeAnimatorController atual (presente, com ou sem
        /// camada/trigger de soco — variante sem soco não tem o que
        /// enfileirar); animator ausente, ainda sem controller ou
        /// desabilitado/inativo (ragdoll/componentes desligados na
        /// eliminação — trigger descartado, mas o estado Punch só
        /// sai por crossfade com ele habilitado) retorna false e a
        /// pendência do assentamento fica de pé até habilitar.
        /// </summary>
        // resetTrigger=false (assentamento): trigger já descartado
        // uma vez p/ este controller não é re-resetado, p/ soco
        // legítimo enfileirado com o animator desabilitado não ser
        // comido pela repetição que só busca o crossfade de saída.
        private bool ClearPunch(bool resetTrigger = true)
        {
            if (m_Animator == null)
                return false;
            if (!RefreshPunchBinding())
                return false;
            if (m_HasPunchTrigger &&
                (resetTrigger || !m_PunchTriggerCleared))
            {
                m_Animator.ResetTrigger(s_PunchTriggerHash);
                m_PunchTriggerCleared = true;
            }
            if (!m_Animator.isActiveAndEnabled)
                return false;
            // layerCount confere o índice derivado: controller
            // trocado já re-deriva acima, mas encolher camadas sem
            // trocar o asset não pode fazer
            // GetCurrentAnimatorStateInfo fora do intervalo lançar.
            if (m_PunchLayer < 0 ||
                m_PunchLayer >= m_Animator.layerCount)
                return true;
            // Camada com estado Punch mas sem PunchEmpty p/ onde
            // sair: limpeza NÃO verificada — retornar true
            // consumia a pendência com o soco ainda no estado
            // (controller variante/trocado no meio da janela).
            // Sem Punch também, não há o que limpar.
            if (!m_Animator.HasState(m_PunchLayer,
                    s_PunchEmptyStateHash))
                return !m_Animator.HasState(m_PunchLayer,
                    s_PunchStateHash);

            bool inPunch = m_Animator
                .GetCurrentAnimatorStateInfo(m_PunchLayer).shortNameHash ==
                s_PunchStateHash;
            bool transitioning = m_Animator.IsInTransition(m_PunchLayer);
            int nextHash = transitioning
                ? m_Animator.GetNextAnimatorStateInfo(m_PunchLayer)
                    .shortNameHash
                : 0;
            // Já saindo para PunchEmpty: não reiniciar o crossfade todo
            // frame morto, senão a transição nunca pousa.
            if ((inPunch || nextHash == s_PunchStateHash) &&
                nextHash != s_PunchEmptyStateHash)
            {
                m_Animator.CrossFadeInFixedTime(s_PunchEmptyStateHash,
                    PunchClearFadeSeconds, m_PunchLayer, 0f);
            }
            return true;
        }

        // Vínculo camada/trigger × controller atual do animator.
        // Comparação de referência por chamada (sem alocação); só
        // re-deriva — GetLayerIndex + varredura de parameters, que
        // aloca o array — quando o RuntimeAnimatorController troca,
        // some ou nasce depois do cache. Sem controller: vínculo
        // zerado e false (nada a limpar ainda, e nenhum
        // ResetTrigger em parâmetro inexistente gerando warning
        // todo frame morto).
        private bool RefreshPunchBinding()
        {
            var controller = m_Animator.runtimeAnimatorController;
            if (controller != null &&
                ReferenceEquals(controller, m_AnimatorController))
                return true;
            m_AnimatorController = controller;
            // Controller novo = trigger novo p/ descartar (o já
            // limpo era do asset/instância anterior).
            m_PunchTriggerCleared = false;
            m_PunchLayer = controller != null
                ? m_Animator.GetLayerIndex(PunchLayerName)
                : -1;
            m_HasPunchTrigger = controller != null &&
                HasPunchTrigger(m_Animator);
            return controller != null;
        }

        // Arma corrente p/ comparação de identidade pré/pós
        // escritas: controller ausente/destruído lê null (a troca
        // p/ null também é troca — quem cobre o substituto é a
        // pendência forçada reaberta).
        private IWeapon CurrentWeaponRef() =>
            m_Controller != null ? m_Controller.CurrentWeapon : null;

        // Animator utilizável p/ limpar o soco: presente, ativo/
        // habilitado e com a camada de soco no controller atual.
        // Sem camada (variante) nasce "não bom" e degradar exige
        // ter sido bom antes — variante não reabre pendência.
        private bool AnimatorGood() =>
            m_Animator != null && m_Animator.isActiveAndEnabled &&
            m_Animator.GetLayerIndex(PunchLayerName) >= 0;

        // Cache que existia antes das escritas e foi destruído
        // (fake-null) ou saiu da hierarquia durante elas: o que foi
        // sincronizado/limpo valeu p/ o componente velho. Sem cache
        // anterior não é perda (sistema ainda não nasceu — quem
        // cobre é a pendência do assentamento/próximo frame morto).
        private bool CachedControllerLost(GameObject player,
            bool hadController) =>
            hadController && (m_Controller == null ||
                !m_Controller.transform.IsChildOf(player.transform));

        private bool CachedAnimatorLost(GameObject player,
            bool hadAnimator) =>
            hadAnimator && (m_Animator == null ||
                !m_Animator.transform.IsChildOf(player.transform));

        private bool CachedSystemLost(GameObject player,
            bool hadController, bool hadAnimator) =>
            CachedControllerLost(player, hadController) ||
            CachedAnimatorLost(player, hadAnimator);

        // Quem pode sincronizar o punho é o controller spawnado E
        // dono (SetUnequipped é no-op sem IsOwner); ativo na
        // hierarquia desempata variante/modelo desligado. Sem isto
        // o primeiro filho vencia p/ sempre: variante inativa ou
        // ainda não-owner cacheada na frente do controller real
        // (troca de skin que desativa o velho e adiciona o novo
        // sem detachar) recebia o sync e o real piscava a arma.
        private static int ControllerScore(WeaponController candidate) =>
            (candidate.IsOwner ? 4 : 0) +
            (candidate.IsSpawned ? 2 : 0) +
            (candidate.gameObject.activeInHierarchy ? 1 : 0);

        // Profundidade na hierarquia (sem alocação): desempate p/ o
        // componente mais perto da raiz do jogador — o controller
        // do template vive no objeto do jogador (GetComponent do
        // ShooterAddon), variante/efeito aninhado com o mesmo score
        // não pode vencer o real só por ordem de varredura.
        private static int Depth(Transform transform)
        {
            int depth = 0;
            for (Transform parent = transform.parent;
                 parent != null; parent = parent.parent)
                depth++;
            return depth;
        }

        private void ResolvePlayerSystems(GameObject player,
            float retryInterval = ResolveRetryInterval)
        {
            if (player != m_PlayerObject)
            {
                m_PlayerObject = player;
                m_Controller = null;
                m_Animator = null;
                m_AnimatorController = null;
                m_PunchLayer = -1;
                m_HasPunchTrigger = false;
                m_PunchTriggerCleared = false;
                m_NextResolveAt = 0f;
            }
            // Componente cacheado que saiu da hierarquia do jogador
            // (troca de modelo/skin reparenta ou detacha o velho sem
            // mudar objeto nem Generation) ou foi destruído
            // (fake-null: referência gerenciada presente, == null):
            // sincronizar/limpar nele é escrever no personagem
            // anterior e o novo pisca/soca. Invalida só o que saiu
            // e re-resolve já, sem esperar o throttle — destruído
            // logo após uma varredura recente esperava até 0,25 s
            // morto (0,05 s no assentamento) com o cache morto.
            if (!ReferenceEquals(m_Controller, null) &&
                (m_Controller == null ||
                 !m_Controller.transform.IsChildOf(player.transform)))
            {
                m_Controller = null;
                m_NextResolveAt = 0f;
            }
            if (!ReferenceEquals(m_Animator, null) &&
                (m_Animator == null ||
                 !m_Animator.transform.IsChildOf(player.transform)))
            {
                m_Animator = null;
                m_AnimatorController = null;
                m_PunchLayer = -1;
                m_HasPunchTrigger = false;
                m_PunchTriggerCleared = false;
                m_NextResolveAt = 0f;
            }
            // Cache suspeito também re-varre (com throttle): dono/
            // spawn que chega tarde, ou substituto ativo ao lado do
            // velho desativado, só é descoberto varrendo — cache
            // spawnado+dono+ativo e animator ativo+habilitado não
            // varrem nunca. Animator desabilitado É suspeito: o
            // ClearPunch nele nunca fecha o crossfade (pendência
            // expirava) e um substituto habilitado ao lado nunca
            // era descoberto; a varredura é throttled e só troca
            // p/ score melhor, então morto com animator desligado
            // sem substituto mantém o cache.
            bool controllerSuspect = m_Controller == null ||
                ControllerScore(m_Controller) < 7;
            // Sem camada de soco também é suspeito mesmo ativo+
            // habilitado: cache só-trigger (efeito/variante)
            // nunca re-varria e o animator do personagem que
            // nascesse depois, com o estado Punch p/ limpar,
            // nunca era descoberto.
            bool animatorSuspect = m_Animator == null ||
                !m_Animator.isActiveAndEnabled ||
                m_Animator.GetLayerIndex(PunchLayerName) < 0;
            if (!controllerSuspect && !animatorSuspect)
                return;
            if (Time.unscaledTime < m_NextResolveAt)
                return;
            m_NextResolveAt = Time.unscaledTime + retryInterval;

            if (controllerSuspect)
            {
                m_ControllerScratch.Clear();
                player.GetComponentsInChildren(true,
                    m_ControllerScratch);
                WeaponController best = m_Controller;
                int bestScore = best != null
                    ? ControllerScore(best) : -1;
                int bestDepth = best != null
                    ? Depth(best.transform) : int.MaxValue;
                foreach (WeaponController candidate in
                         m_ControllerScratch)
                {
                    if (candidate == null)
                        continue;
                    int score = ControllerScore(candidate);
                    int depth = Depth(candidate.transform);
                    if (score > bestScore ||
                        (score == bestScore && depth < bestDepth))
                    {
                        best = candidate;
                        bestScore = score;
                        bestDepth = depth;
                    }
                }
                m_ControllerScratch.Clear();
                // Só troca p/ melhor: varredura sem substituto
                // mantém o cache (fallback continua sincronizando
                // quando spawn/dono chegarem nele mesmo).
                m_Controller = best;
            }
            if (!animatorSuspect)
                return;

            // O Animator certo é o do personagem (camada PunchUpperBody
            // ou trigger Punch), não um Animator de arma/efeito na
            // hierarquia — mesmo critério do HudHipCarryPose. Score
            // (AnimatorScore): completude do vínculo primeiro
            // (camada+trigger > camada > só trigger), ativo/
            // habilitado só desempata entre iguais — antes, um
            // animator de efeito ativo+habilitado só com trigger
            // vencia o do personagem inativo/desabilitado com
            // camada, o ClearPunch nele retornava "limpo" sem
            // estado p/ sair e o Punch real atravessava o respawn
            // quando a variante ativava. Desempate final p/ o
            // mais raso; sem nenhum ativo, o melhor inativo
            // continua fallback (modelo escondido morto). Só
            // troca p/ score maior (ou igual mais raso).
            m_AnimatorScratch.Clear();
            player.GetComponentsInChildren(true, m_AnimatorScratch);
            Animator bestAnimator = null;
            int bestAnimatorScore = -1;
            int bestAnimatorDepth = int.MaxValue;
            foreach (Animator candidate in m_AnimatorScratch)
            {
                if (candidate == null)
                    continue;
                int layer = candidate.GetLayerIndex(PunchLayerName);
                bool hasTrigger = HasPunchTrigger(candidate);
                if (layer < 0 && !hasTrigger)
                    continue;
                int score = AnimatorScore(candidate, layer >= 0,
                    hasTrigger);
                int depth = Depth(candidate.transform);
                if (score > bestAnimatorScore ||
                    (score == bestAnimatorScore &&
                     depth < bestAnimatorDepth))
                {
                    bestAnimator = candidate;
                    bestAnimatorScore = score;
                    bestAnimatorDepth = depth;
                }
            }
            m_AnimatorScratch.Clear();
            if (bestAnimator != null &&
                !ReferenceEquals(bestAnimator, m_Animator))
            {
                // Cache que perdeu o vínculo de soco (controller
                // trocado sem camada/trigger) não segura a troca.
                int cachedScore = -1;
                if (m_Animator != null)
                {
                    bool cachedLayer = m_Animator
                        .GetLayerIndex(PunchLayerName) >= 0;
                    bool cachedTrigger =
                        HasPunchTrigger(m_Animator);
                    if (cachedLayer || cachedTrigger)
                        cachedScore = AnimatorScore(m_Animator,
                            cachedLayer, cachedTrigger);
                }
                if (m_Animator == null ||
                    bestAnimatorScore > cachedScore ||
                    (bestAnimatorScore == cachedScore &&
                     bestAnimatorDepth < Depth(m_Animator.transform)))
                {
                    m_Animator = bestAnimator;
                    // Instância nova = trigger novo p/ descartar,
                    // mesmo com o mesmo asset de controller.
                    m_PunchTriggerCleared = false;
                    // Vínculo derivado do controller atual (não dos
                    // valores da seleção): se ele trocar depois,
                    // RefreshPunchBinding re-deriva no ClearPunch.
                    m_AnimatorController = null;
                    RefreshPunchBinding();
                }
            }
        }

        // Completude domina (camada vale mais que trigger: é
        // nela que o estado Punch mora; trigger sozinho só
        // descarta enfileirado), ativo/habilitado desempata
        // entre vínculos iguais.
        private static int AnimatorScore(Animator candidate,
            bool hasLayer, bool hasTrigger) =>
            ((hasLayer ? 2 : 0) + (hasTrigger ? 1 : 0)) * 4 +
            (candidate.gameObject.activeInHierarchy ? 2 : 0) +
            (candidate.enabled ? 1 : 0);

        private static bool HasPunchTrigger(Animator animator)
        {
            foreach (AnimatorControllerParameter parameter in
                     animator.parameters)
            {
                if (parameter.nameHash == s_PunchTriggerHash &&
                    parameter.type == AnimatorControllerParameterType.Trigger)
                    return true;
            }
            return false;
        }
    }
}
