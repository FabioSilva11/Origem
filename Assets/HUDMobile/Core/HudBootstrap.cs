using System;
using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Origem.HudMobile.ActionButtons;
using Origem.HudMobile.Crosshair;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile
{
    /// <summary>
    /// Cria o Canvas do HUD mobile automaticamente nas cenas de gameplay do template
    /// (sem editar nenhuma cena) e instancia todos os módulos marcados com [HudModule].
    /// O HUD só aparece quando existe um jogador local na cena (some nos menus de sessão).
    /// </summary>
    public class HudBootstrap : MonoBehaviour
    {
        private static HudBootstrap s_Instance;
        private static bool s_BridgeResetErrorLogged;
        private GameObject m_CanvasGo;
        private RectTransform m_SafeRoot;
        private CanvasGroup m_Group;
        // Idempotência do Build: módulos já construídos nesta raiz e
        // catálogo descoberto (reflexão uma vez só). Um Build repetido
        // (retry após falha, troca de cena, Init duplicado) constrói
        // só o que falta — nunca um segundo canvas/módulo por cima.
        private readonly HashSet<Type> m_BuiltModules = new HashSet<Type>();
        // Filhos diretos da raiz que cada módulo criou no Build:
        // permitem inserir um módulo recuperado depois (retry de
        // falha/recusa, catálogo que completou) na posição de camada
        // da ordem dele, em vez de anexado por cima de todos.
        private readonly Dictionary<Type, List<Transform>> m_ModuleRoots
            = new Dictionary<Type, List<Transform>>();
        // Evidência de vida de cada módulo construído: tudo que o
        // Build dele criou na raiz/canvas (filhos diretos dos dois e
        // componentes pendurados neles). Sem isto, módulo cuja
        // subárvore foi destruída/reparentada p/ fora do canvas com
        // a casca intacta ficava "construído" p/ sempre — canvas,
        // companheiros e EventSystem se recuperam em 1 s, o módulo
        // nunca. Se NENHUMA evidência continua viva sob o canvas, o
        // registro cai e o Build reconstrói (contrato IHudModule:
        // Build idempotente, repetir é seguro). Evidência parcial
        // viva não reconstrói: módulo que substituiu parte da
        // própria subárvore não vira rebuild/recusa em loop.
        private readonly Dictionary<Type, List<UnityEngine.Object>>
            m_ModuleEvidence
            = new Dictionary<Type, List<UnityEngine.Object>>();
        private List<KeyValuePair<Type, int>> m_ModuleTypes;
        // Módulo que recusou o Build sem lançar e sem criar nada
        // (ex.: personalização em transição): não entra no registro
        // de construídos e o Update tenta de novo com respiro —
        // diferente do que lança, que só tenta na troca de cena.
        private bool m_ModuleRetryScheduled;
        private float m_NextModuleRetryAt;
        // Teto do retry de recusa POR MÓDULO: transição real acaba
        // em segundos; módulo que nunca cria nada não vira Build a
        // cada segundo p/ sempre (a troca de cena continua
        // tentando). Contador global queimava o teto de um módulo
        // com as recusas de outro e zerava a cada sucesso alheio.
        private readonly Dictionary<Type, int> m_RefusedAttempts
            = new Dictionary<Type, int>();
        private readonly HashSet<Type> m_RefusedModuleLogged
            = new HashSet<Type>();
        // Módulo que LANÇOU no Build: só tenta de novo na troca de
        // cena/Init/reativação, nunca nos passes de 1 s do Update
        // (recusa de outro módulo, módulo morto, casca quebrada) —
        // sem isto, um lançador permanente virava exceção+log a
        // cada segundo enquanto qualquer retry estivesse ativo, e
        // a recuperação de módulo morto tinha de ficar refém de
        // "todos construídos" p/ não acordá-lo.
        private readonly HashSet<Type> m_ThrowFailedModules
            = new HashSet<Type>();
        // Evidência viva mas FORA do canvas de módulo podado
        // (subárvore reparentada p/ fora da guarda): guardada até
        // o rebuild decidir — quem sabe se recuperar reparenta de
        // volta no Build (KillFeed/Hitmarker) e mantém o estado;
        // quem constrói cópia nova (ou recusa) tem o órfão
        // destruído na hora, senão ele seguia desenhando/tocável
        // em duplicidade fora da guarda de menu/morte p/ sempre.
        private readonly Dictionary<Type, List<Transform>>
            m_PrunedOrphans = new Dictionary<Type, List<Transform>>();
        // Catálogo parcial (assembly/tipo que lançou na descoberta)
        // não fica cacheado p/ sempre: a próxima troca de cena
        // redescobre e constrói só o que faltava. Assembly carregada
        // DEPOIS da descoberta (plugin/Addressables) idem: a troca
        // de cena compara a contagem e redescobre só se mudou.
        private bool m_CatalogIncomplete;
        private int m_CatalogAssemblyCount = -1;
        // Redescoberta pedida pela troca de cena, consumida no
        // BuildCanvasCore DEPOIS do PruneDeadModules do passe:
        // zerar m_ModuleTypes já no OnSceneLoaded desligava o
        // prune (catálogo null) e o módulo morto continuava
        // "construído", pulado pelo loop — órfão fora da guarda
        // até o passe de 1 s do Update (p/ sempre, se desligado).
        private bool m_CatalogRediscoveryPending;
        private bool m_Building;
        // sceneLoaded disparado NO MEIO de um Build (load aditivo
        // síncrono dentro do Build de um módulo): processar na hora
        // zerava m_ModuleTypes sob o loop do passe em curso
        // (NullReference, passe abortado) e o ResetAll da cena
        // rodava antes dos módulos restantes construírem — latch
        // escrito por eles depois sobrevivia à troca de cena.
        // Adia p/ o fim do passe (finally do BuildCanvas), onde o
        // handler roda inteiro, na ordem normal. Loads repetidos
        // durante o mesmo passe coalescem num só: o handler não
        // usa scene/mode, só reafirma estado (idempotente).
        private bool m_SceneLoadPending;
        // OnDisable/OnDestroy NO MEIO de um passe de Build: o reset
        // deles não é a última palavra (módulos restantes ainda
        // constroem depois, e religar no mesmo passe esconderia o
        // episódio da conferência de enabled no finally).
        private bool m_ResetAfterBuildPending;
        private bool m_IsDuplicate;
        // Frame em que o duplicado nasceu: a decisão promover/
        // destruir só roda num frame posterior (ver Awake/Update).
        private int m_DuplicateCreatedFrame;
        // OnDestroy em curso: callback reentrante do teardown
        // (sceneLoaded, Init, menu) não pode reconstruir casca nem
        // reassinar nada num bootstrap que está morrendo — a casca
        // nova ficaria órfã, operável e sem watchdog.
        private bool m_Destroying;
        // Duplicado criado pelo próprio Init num objeto dele:
        // não promovendo, o objeto vazio morre junto em vez de
        // ficar órfão DontDestroyOnLoad p/ sempre. Duplicado em
        // objeto alheio nunca leva o hospedeiro junto.
        private bool m_DestroyObjectWithDuplicate;
        // Já passou pelo EnsureInitialized: distingue o 1º OnEnable
        // (logo após o Awake, antes do Init montar qualquer coisa —
        // construir ali seria antes da cena terminar de carregar) de
        // uma reativação posterior, que deve reafirmar tudo.
        private bool m_Initialized;
        private bool m_SceneLoadSubscribed;
        private float m_NextBuildRetryAt;
        private float m_NextCompanionCheckAt;
        // Argumentos de linha de comando não mudam em runtime:
        // avaliar uma vez só (a checagem de companheiros repete).
        private bool m_TestDriverChecked;
        private bool m_TestDriverRequested;
        // EventSystem criado pelo bootstrap (filho dele, sobrevive à
        // cena) e o da cena eleito canônico: sem rastrear os dois, o
        // próprio duplicava com o da cena seguinte e dois
        // EventSystems disputavam o toque.
        private GameObject m_OwnEventSystem;
        private EventSystem m_CanonicalEventSystem;

        // Singleton também fora do Init: um segundo HudBootstrap
        // (componente adicionado à mão, Init concorrente) se destrói
        // em vez de disputar canvas/guarda com o vigente. Comparação
        // Unity (== null) de propósito: instância destruída de sessão
        // anterior sem domain reload conta como vaga livre.
        private void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                // Fica LIGADO de propósito, só como watchdog da
                // própria decisão (Update): desligado, desativar e
                // reativar o GameObject não gera OnEnable/Update
                // (componente desligado não recebe nenhum dos dois)
                // e a coroutine de promoção morria na desativação —
                // duplicado zumbi p/ sempre, sem promover quando o
                // vigente morresse depois. Ligado é seguro: todo
                // callback que constrói/reseta/guarda (Update fora a
                // decisão, LateUpdate, pause/focus, OnDisable,
                // sceneLoaded, menu, RefreshVisibility, Build)
                // retorna cedo p/ duplicado.
                m_IsDuplicate = true;
                m_DuplicateCreatedFrame = Time.frameCount;
                // Clone do GameObject inteiro (Instantiate do
                // bootstrap): destruir só este componente deixaria
                // canvas/módulos/companheiros clonados vivos em
                // duplicidade, disputando toque e estado com o HUD
                // vigente. Neutraliza a cópia sem destruir o objeto
                // hospedeiro (um segundo componente adicionado à mão
                // num objeto de cena não pode levar o objeto junto);
                // duplicado no MESMO objeto do vigente não toca em
                // nada — canvas e companheiros são do HUD vivo.
                if (gameObject != s_Instance.gameObject)
                    NeutralizeDuplicateClone();
                // Não destrói já: Destroy do vigente é adiado p/ o
                // fim do frame, então "destruir e recriar no mesmo
                // frame" (ou recriar durante o teardown dele) fazia
                // o substituto se suicidar como duplicado e o
                // antigo morrer em seguida — sessão sem HUD e sem
                // quem o recrie. Neutralizado, ele espera um frame
                // e o Update decide (DecideDuplicate): vaga livre
                // promove a vigente (sanduíche de reset +
                // inicialização); vigente vivo, aí sim se destrói.
                // Desativar o objeto só pausa o Update; reativar
                // retoma a decisão no mesmo frame (o frame de
                // carência já passou) — nenhuma coroutine p/ morrer
                // na desativação.
                return;
            }
            s_Instance = this;
        }

        // Casca compartilhada com o vigente (referências copiadas
        // p/ um duplicado/stale em outro objeto, ex.: Paste
        // Component Values, ou casca do vigente reparentada p/
        // dentro da subárvore dele): o teardown do duplicado não
        // pode destruir nem inertar o HUD vivo junto. A
        // neutralização do Awake já protegia a referência exata,
        // mas o DestroyShell do OnDestroy destruía canvas/raiz
        // compartilhados sem conferir — módulos, estado e latch
        // do vigente morriam por teardown alheio.
        private bool HasOtherVigente
            => s_Instance != null && s_Instance != this;

        private bool IsVigenteOwned(Transform t)
        {
            if (t == null || !HasOtherVigente) return false;
            return t == s_Instance.transform
                || (s_Instance.m_CanvasGo != null
                    && t == s_Instance.m_CanvasGo.transform)
                || (s_Instance.m_SafeRoot != null
                    && t == s_Instance.m_SafeRoot)
                || (s_Instance.m_OwnEventSystem != null
                    && t == s_Instance.m_OwnEventSystem.transform);
        }

        // t é do vigente ou contém algo dele: destruir t levaria
        // o HUD vivo (ou o próprio bootstrap vigente) junto.
        private bool ContainsVigenteOwned(Transform t)
        {
            if (t == null || !HasOtherVigente) return false;
            return IsVigenteOwned(t)
                || s_Instance.transform.IsChildOf(t)
                || (s_Instance.m_CanvasGo != null
                    && s_Instance.m_CanvasGo.transform.IsChildOf(t))
                || (s_Instance.m_SafeRoot != null
                    && s_Instance.m_SafeRoot.IsChildOf(t))
                || (s_Instance.m_OwnEventSystem != null
                    && s_Instance.m_OwnEventSystem.transform
                        .IsChildOf(t));
        }

        // Tira o que é do vigente de dentro da subárvore condenada
        // antes de destruí-la, em vez de só poupar o contêiner
        // (que ficaria órfão desenhando/tocável): canvas e
        // EventSystem voltam p/ o bootstrap vigente, a raiz p/
        // dentro do canvas dele. Contido e fail-closed: se o
        // resgate falhar, ContainsVigenteOwned continua verdadeiro
        // e quem chama não destrói nada.
        private void RescueVigenteShell(Transform doomed)
        {
            if (doomed == null || !HasOtherVigente
                || IsVigenteOwned(doomed))
                return;
            try
            {
                if (s_Instance.transform.IsChildOf(doomed))
                {
                    // O vigente inteiro estava dentro da subárvore:
                    // sai p/ a raiz e reafirma a persistência.
                    s_Instance.transform.SetParent(null, false);
                    DontDestroyOnLoad(s_Instance.gameObject);
                    return;
                }
                if (s_Instance.m_CanvasGo != null
                    && s_Instance.m_CanvasGo.transform
                        .IsChildOf(doomed))
                    s_Instance.m_CanvasGo.transform.SetParent(
                        s_Instance.transform, false);
                if (s_Instance.m_OwnEventSystem != null
                    && s_Instance.m_OwnEventSystem.transform
                        .IsChildOf(doomed))
                    s_Instance.m_OwnEventSystem.transform.SetParent(
                        s_Instance.transform, false);
                if (s_Instance.m_SafeRoot != null
                    && s_Instance.m_SafeRoot.IsChildOf(doomed))
                    s_Instance.m_SafeRoot.SetParent(
                        s_Instance.m_CanvasGo != null
                            ? s_Instance.m_CanvasGo.transform
                            : s_Instance.transform,
                        false);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao resgatar casca do vigente: {e}");
            }
        }

        // Destrói objeto de casca DESTA instância sem nunca levar
        // o do vigente: referência compartilhada exata fica, e
        // contêiner próprio só morre depois do resgate acima.
        // Sem vigente alheio (vigente sou eu ou vaga livre) é o
        // DestroyImmediate de sempre — HUD morto não fica operável.
        private bool DestroyOwnShellObject(Transform t)
        {
            if (t == null || IsVigenteOwned(t)) return false;
            RescueVigenteShell(t);
            if (t == null || ContainsVigenteOwned(t)) return false;
            DestroyImmediate(t.gameObject);
            return t == null;
        }

        // Só a subárvore/companheiros que o próprio bootstrap cria:
        // filhos com os nomes do canvas/EventSystem próprios e os
        // componentes companheiros neste objeto. Imediato p/ a cópia
        // não desenhar nem receber toque neste frame; o OnDisable
        // dos guardas clonados pode zerar a ponte (direção segura:
        // nenhum latch sobrevive, o toque legítimo exige dedo novo).
        private void NeutralizeDuplicateClone()
        {
            try
            {
                // Pelos campos primeiro: clone de canvas/EventSystem
                // renomeado ou reparentado p/ fora deste objeto
                // escapava da varredura por nome abaixo e seguia
                // desenhando/disputando toque. Compartilhado com o
                // vigente (referência copiada, não clonada) nunca.
                if (m_CanvasGo != null)
                    DestroyOwnShellObject(m_CanvasGo.transform);
                if (m_OwnEventSystem != null)
                    DestroyOwnShellObject(
                        m_OwnEventSystem.transform);
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if (child != null
                        && (IsShellName(child.name)
                            || child.name == "HudMobileEventSystem"
                            || child.name.StartsWith(
                                "HudMobileEventSystem (")
                            || child.name.StartsWith(
                                "HudMobileEventSystem(")))
                        DestroyOwnShellObject(child);
                }
                DestroyDuplicateCompanions<HudAimIntegrator>();
                DestroyDuplicateCompanions<HudHipCarryPose>();
                DestroyDuplicateCompanions<HipReloadSound>();
                DestroyDuplicateCompanions<HudTestDriver>();
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao neutralizar bootstrap duplicado: {e}");
            }
        }

        private void DestroyDuplicateCompanions<T>() where T : Component
        {
            foreach (T companion in GetComponents<T>())
                if (companion != null) DestroyImmediate(companion);
        }

        // Decisão do duplicado, chamada pelo Update dele: só num
        // frame posterior ao nascimento (carência p/ o Destroy
        // adiado do vigente consumar). Objeto desativado pausa o
        // Update e reativar retoma aqui — sem coroutine, nada se
        // perde na desativação.
        private void DecideDuplicate()
        {
            if (m_Destroying || !m_IsDuplicate
                || Time.frameCount <= m_DuplicateCreatedFrame)
                return;
            if (!TryPromoteDuplicate())
            {
                // Objeto do duplicado pode ter virado pai da casca
                // do vigente (reparentada): resgata antes, e se o
                // resgate falhar morre só o componente — objeto
                // vazio órfão é menor que matar o HUD vivo.
                if (m_DestroyObjectWithDuplicate)
                {
                    RescueVigenteShell(transform);
                    if (!ContainsVigenteOwned(transform))
                        Destroy(gameObject);
                    else Destroy(this);
                }
                else Destroy(this);
            }
        }

        // Vaga livre (vigente destruído, inclusive o Destroy
        // adiado dele já consumado): este duplicado vira o vigente
        // em vez de morrer junto. Flags de assinatura de um clone
        // são cópia das do original — a assinatura real era dele
        // e morreu com ele — então zeram p/ assinar de verdade;
        // registro de módulos idem se a casca neutralizada morreu
        // (o DestroyShell do rebuild limpa). Sanduíche igual ao
        // Start: companheiros, ResetAll, inicialização completa.
        private bool TryPromoteDuplicate()
        {
            if (!m_IsDuplicate || m_Destroying
                || (s_Instance != null && s_Instance != this))
                return false;
            m_IsDuplicate = false;
            s_Instance = this;
            m_SceneLoadSubscribed = false;
            m_SubscribedGameManager = null;
            enabled = true;
            EnsureCompanions();
            ResetBridgeInput(all: true);
            EnsureInitialized();
            return true;
        }

        // Sessão nova sem domain reload: estático da sessão
        // anterior (instância destruída, flag de log) não atravessa.
        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_Instance = null;
            s_BridgeResetErrorLogged = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            // Laço limitado: cada passo abaixo pode disparar
            // callback alheio (assinante de AimingChanged no reset,
            // Awake de companheiro) que destrói o vigente ou cria
            // outro bootstrap. Sem reconferir, o Init sobrescrevia
            // s_Instance com um duplicado condenado (o criado no
            // callback virava stale sem assinatura de cena) ou
            // inicializava uma instância já destruída e a sessão
            // ficava sem HUD. Mudou o vigente no meio: reavalia do
            // topo, no máximo 3 vezes; persistindo a troca, o
            // vigente que restar se inicializa pelo Start/Update/
            // promoção dele e a ponte fica resetada (fail-closed).
            for (int attempt = 0; attempt < 3; attempt++)
            {
                HudBootstrap instance = s_Instance;
                // Já existe (criado antes ou Init repetido): só
                // completa o que faltar, sem resetar a ponte de
                // novo — pode já haver toque legítimo em curso.
                // Desligado/inativo não: sem watchdog, latch escrito
                // enquanto ele dormia (produtores filhos seguem
                // vivos ao desligar só o componente) não é toque
                // legítimo e não atravessa a reativação. Nunca
                // inicializado (posto na cena à mão) idem: ainda não
                // há HUD nem toque legítimo, e latch da sessão
                // anterior sem domain reload não pode atravessar.
                if (instance != null && !instance.m_IsDuplicate
                    && !instance.m_Destroying)
                {
                    if (!instance.enabled
                        || !instance.gameObject.activeInHierarchy
                        || !instance.m_Initialized)
                    {
                        instance.EnsureCompanions();
                        if (s_Instance != instance) continue;
                        ResetBridgeInput(all: true);
                        if (s_Instance != instance) continue;
                    }
                    instance.EnsureInitialized();
                    return;
                }
                // Ponte/mira são estáticas: sem domain reload (Play
                // Mode rápido, recriação do bootstrap) um latch da
                // sessão anterior (atirar/correr/mirar/Move/posse do
                // giro) sobreviveria e agiria no 1º frame, antes de
                // qualquer toque. Aqui ainda não existe HUD nem
                // toque legítimo, então ResetAll é seguro — e roda
                // ANTES de adicionar os componentes/módulos, p/
                // nenhum assinante novo receber um AimingChanged
                // espúrio da limpeza.
                ResetBridgeInput(all: true);
                if (s_Instance != instance) continue;
                var go = new GameObject("HudMobileBootstrap");
                DontDestroyOnLoad(go);
                HudBootstrap created = go.AddComponent<HudBootstrap>();
                // Duplicado: um vigente vivo/morrendo apareceu no
                // Awake dele — a promoção dele (frame seguinte, se
                // a vaga abrir) ou o vigente resolvem; nunca
                // sobrescrever s_Instance com ele.
                if (created.m_IsDuplicate)
                {
                    created.m_DestroyObjectWithDuplicate = true;
                    return;
                }
                s_Instance = created;
                created.EnsureInitialized();
                return;
            }
            ResetBridgeInput(all: true);
            Debug.LogError(
                "[HudMobile] Init com troca repetida de bootstrap; HUD se inicializa pelo ciclo de vida do vigente.");
        }

        // Cada passo isolado e idempotente: exceção num companheiro
        // ou no Build não impede os demais nem a assinatura de cena
        // (sem ela, troca de cena nunca reaplicaria guarda/safe area
        // nem tentaria completar o Build).
        // Instância substituída (outro bootstrap assumiu s_Instance,
        // ex.: esta foi destruída — Destroy é adiado — e um Init novo
        // já criou a vigente): ela não pode construir canvas, aplicar
        // guarda nem resetar o input do HUD vivo nos callbacks que
        // ainda receber neste frame (sceneLoaded/pause/focus/menu).
        // Destruída também é stale: sceneLoaded/MenuStateChanged
        // despacham por snapshot, então um assinante anterior pode
        // destruir o bootstrap (DestroyImmediate) e o handler dele
        // ainda rodar — sem isto, o OnSceneLoaded reconstruía um
        // canvas órfão fora da guarda (SetParent no transform morto
        // vira raiz da cena) e o RefreshVisibility reassinava o
        // menu num objeto morto. O reset final da destruição não
        // passa por aqui (OnDestroy não consulta IsStaleInstance).
        private bool IsStaleInstance
            => this == null
                || (s_Instance != null && s_Instance != this);

        private void EnsureInitialized()
        {
            if (m_IsDuplicate || m_Destroying || IsStaleInstance)
                return;
            // Vaga livre (vigente morreu e esta instância ficou):
            // reivindica em vez de operar sem ser o s_Instance —
            // sem isto um segundo bootstrap criado depois disputava
            // com um dono que o Awake dele nem enxergava.
            if (s_Instance == null) s_Instance = this;
            m_Initialized = true;
            DontDestroyOnLoad(gameObject);
            // Assinatura ANTES de companheiros/Build/EventSystem:
            // load síncrono reentrante num callback deles (OnDestroy
            // alheio ao destruir o EventSystem próprio, Build de
            // módulo) disparava sceneLoaded sem o bootstrap assinado
            // e a troca de cena passava sem ResetAll/catálogo/guarda
            // dele. Assinado aqui, durante o Build ele só agenda
            // (m_SceneLoadPending); fora dele, o handler aninhado é
            // idempotente e o restante deste método só reafirma.
            // Handler nomeado (não lambda): o OnDestroy desassina.
            // Uma lambda nunca sairia do SceneManager e, após
            // destruir/recriar o bootstrap (ex.: Play Mode sem
            // domain reload), chamaria o s_Instance novo em
            // duplicidade. Flag própria: EnsureInitialized repetido
            // não assina duas vezes.
            if (!m_SceneLoadSubscribed)
            {
                m_SceneLoadSubscribed = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            EnsureCompanions();
            // Companheiro que destruiu/substituiu este bootstrap
            // no Awake: nada de construir casca de morto/stale.
            if (m_Destroying || IsStaleInstance) return;
            // Init/reativação é evento raro: módulo que lançou antes
            // ganha nova chance aqui (nos passes de 1 s, não).
            BuildCanvas(retryThrowFailed: true);
            if (m_Destroying || IsStaleInstance) return;
            // Atalho "tudo construído" do BuildCanvas não passa pelo
            // BuildCanvasCore, único outro lugar que garante o
            // EventSystem neste caminho: destruído enquanto o
            // bootstrap dormia, o HUD religava desenhado mas surdo
            // a toque até o passe de 1 s do Update. (No OnSceneLoaded
            // ele já é garantido antes do Build; aqui é depois,
            // porque companheiros sobem antes dos módulos e o
            // EventSystem só precisa estar de pé p/ o toque.)
            EnsureEventSystem();
            RefreshVisibility();
        }

        // Bootstrap criado à mão DEPOIS do Init (recriado após o
        // vigente ser destruído, componente adicionado em runtime):
        // o Init não roda de novo, então sem isto ele nunca assinava
        // sceneLoaded nem resetava a ponte — o Update construía um
        // HUD operável sem reset de troca de cena e o OnDisable nem
        // resetava (m_Initialized falso). Start roda antes do 1º
        // Update (e só com componente ligado/GameObject ativo), com
        // o mesmo sanduíche da reativação: companheiros de pé p/
        // receber a saída do ADS, ResetAll, inicialização completa.
        // Quem veio do Init já está inicializado: no-op.
        private void Start()
        {
            // Duplicado cuja vaga abriu antes do Start (vigente
            // morreu no mesmo frame da criação): promove já, sem
            // esperar a decisão do Update.
            if (m_IsDuplicate)
            {
                TryPromoteDuplicate();
                return;
            }
            if (m_Destroying || IsStaleInstance || m_Initialized)
                return;
            EnsureCompanions();
            ResetBridgeInput(all: true);
            EnsureInitialized();
        }

        // Reativação (componente ou GameObject religado): reafirma
        // companheiros/canvas/guarda e o reset em nível de menu/
        // morte, tudo idempotente. O 1º OnEnable (m_Initialized
        // falso) não constrói nada — quem monta é o Init, depois da
        // cena carregada e do ResetAll inicial.
        private void OnEnable()
        {
            // Religar NO MEIO de um passe de Build: o reset abaixo
            // roda antes dos módulos restantes construírem, então
            // ele não é a última palavra — o finally do BuildCanvas
            // repete (mesmo papel do OnDisable no meio do passe).
            if (m_Building && !m_IsDuplicate)
                m_ResetAfterBuildPending = true;
            if (m_IsDuplicate)
            {
                // Objeto reativado ou religado à mão: vaga livre
                // promove agora; vigente vivo, NÃO desliga — o
                // Update decide (frame de carência já passou se a
                // desativação durou frames). Desligar aqui era o
                // zumbi: reativar o objeto com o componente
                // desligado não gera OnEnable nem Update.
                TryPromoteDuplicate();
                return;
            }
            if (m_Destroying || IsStaleInstance || !m_Initialized)
                return;
            // O OnDisable resetou, mas os produtores (filhos) seguem
            // vivos com o componente desligado e podem ter religado
            // latch/atirar/mirar sem watchdog de menu/morte: religar
            // exige toque novo, como o OnDisable promete. Sanduíche
            // DEPOIS dos companheiros (integrador de mira presente
            // p/ receber a saída do ADS; hip volta sozinha) e ANTES
            // de reconstruir módulo — nenhum Build lê latch velho.
            EnsureCompanions();
            ResetBridgeInput(all: true);
            EnsureInitialized();
        }

        // Desligar o bootstrap desliga o watchdog de menu/morte
        // (Update/LateUpdate param): nenhum latch (atirar/correr/
        // mirar/Move/posse do giro/agachar) pode sobreviver sem
        // quem o solte, então reseta tudo no ato — a mira sai pelo
        // HudAimState.Reset, que avisa o integrador p/ sair do ADS
        // limpo (hip volta sozinha, sem pose presa). Religar exige
        // toque novo em tudo, igual a morte/respawn. Duplicado ou
        // stale não toca no input do HUD vigente. Na destruição o
        // OnDestroy repete o reset (idempotente).
        private void OnDisable()
        {
            // Mesmo stale/não inicializado: se é o passe dele em
            // curso, o finally do BuildCanvas precisa saber.
            if (m_Building && !m_IsDuplicate)
                m_ResetAfterBuildPending = true;
            if (m_IsDuplicate) return;
            // Sem watchdog (Update/LateUpdate param) o HUD não pode
            // continuar operável: os produtores filhos seguem vivos
            // e escreveriam latch atrás de menu/morte sem ninguém
            // p/ resetar em nível. Inerte até religar — o
            // RefreshVisibility da reativação reaplica o estado
            // real. Vale também p/ stale: o grupo é o dele, nunca
            // o do HUD vigente.
            SetGuardInert();
            if (IsStaleInstance || !m_Initialized)
                return;
            ResetBridgeInput(all: true);
        }

        // Grupo raiz (e grupos que escapam dele) inoperáveis, sem
        // mexer no alpha: HUD visível mas surdo enquanto não há
        // watchdog. m_GuardApplied cai p/ o próximo
        // RefreshVisibility varrer os aninhados de novo mesmo se
        // operable/alpha coincidirem com o último estado aplicado.
        // Contido: roda em OnDisable/OnDestroy, onde lançar é pior
        // que ficar operável.
        private void SetGuardInert()
        {
            try
            {
                // Casca/grupo compartilhados com o vigente (stale
                // desligando ou teardown de duplicado): inertar
                // aqui inertava o HUD vivo, cuja guarda já aplicada
                // não necessariamente reaplica no frame seguinte.
                // Casca própria distinta segue inertando normal.
                if (HasOtherVigente
                    && ((m_Group != null
                            && m_Group == s_Instance.m_Group)
                        || (m_CanvasGo != null
                            && ContainsVigenteOwned(
                                m_CanvasGo.transform))
                        || ContainsVigenteOwned(m_SafeRoot)))
                    return;
                if (m_Group != null)
                {
                    // Grupo desabilitado não aplica alpha/raycast/
                    // interactable: sem religar, "inerte" era só
                    // valor guardado e o HUD seguia tocável atrás
                    // de menu/morte sem watchdog.
                    if (!m_Group.enabled) m_Group.enabled = true;
                    if (m_Group.blocksRaycasts)
                        m_Group.blocksRaycasts = false;
                    if (m_Group.interactable)
                        m_Group.interactable = false;
                }
                // Varre MESMO sem grupo raiz (destruído por fora,
                // rebuild ainda pendente): painel com raycaster
                // próprio/ignoreParentGroups não passa pela raiz
                // de qualquer jeito, e sem watchdog ele ficava
                // tocável atrás de menu/morte até religar. Alpha
                // NaN = preservar o do painel (sem raiz não há
                // alpha p/ espelhar; inerte é só raycast/interação).
                SweepNestedRaycasterGroups(
                    m_Group != null ? m_Group.alpha : float.NaN,
                    false);
                m_LastOperable = false;
                m_GuardApplied = false;
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao deixar o HUD inerte: {e}");
            }
        }

        // Ordem fixa dos companheiros, antes dos módulos: integrador
        // de mira (ADS) primeiro, depois a pose hip e o som de
        // recarga hip — quem lê o estado da mira no OnEnable já
        // encontra o integrador de pé. Idempotente (AddCompanion só
        // adiciona o que falta; companheiro presente mas desligado
        // é respeitado, não religado). Repetido pelo Update com
        // respiro: companheiro destruído no meio da cena volta sem
        // esperar a troca de cena, igual ao canvas.
        private void EnsureCompanions()
        {
            // Fase 2 (Frente 8): mira do HUD -> sistema de mira do template.
            AddCompanion<HudAimIntegrator>();
            // Hip carry pose: arma levantada fora da mira, reusando a
            // camada UpperBody do template (ver HudHipCarryPose).
            AddCompanion<HudHipCarryPose>();
            // Frente Reload Hip: som de recarga por código quando sem
            // mirar (a animação/evento de som do template são gated por
            // IsAiming; mirando, quem toca é o template, sem duplicar).
            AddCompanion<HipReloadSound>();
            // Fase 2 (Frente 8): driver de testes só com argumento de linha
            // de comando (-hudTestState/-hudTestDumpUi/-hudTestDamage).
            // Presente sem argumento (adicionado à mão/clone) não é
            // removido, mas passa pelo AddCompanion p/ duplicado dele
            // também ser neutralizado.
            try
            {
                if (!m_TestDriverChecked)
                {
                    m_TestDriverChecked = true;
                    m_TestDriverRequested = HudTestDriver.Requested;
                }
                if (m_TestDriverRequested
                    || GetComponent<HudTestDriver>() != null)
                    AddCompanion<HudTestDriver>();
            }
            catch (Exception e)
            {
                Debug.LogError($"[HudMobile] Falha ao avaliar HudTestDriver: {e}");
            }
        }

        // Idempotente E deduplicador: dois companheiros do mesmo
        // tipo (clone, adição manual) disputariam o mesmo estado —
        // dois integradores de mira assinando AimingChanged, dois
        // sons de recarga, duas poses hip escrevendo peso de camada.
        // Fica o primeiro LIGADO (ou o primeiro, se todos desligados:
        // desligado presente continua respeitado, não religado) e os
        // demais saem na hora, antes de rodarem neste frame.
        private void AddCompanion<T>() where T : Component
        {
            // Bootstrap destruído/substituído NO MEIO do
            // EnsureCompanions (Awake/OnDestroy de companheiro com
            // DestroyImmediate só do componente, GameObject vivo):
            // o teardown já destruiu casca e companheiros, então
            // adicionar os restantes aqui os deixava órfãos
            // DontDestroyOnLoad, sem watchdog e duplicando os do
            // próximo bootstrap. A conferência pós-EnsureCompanions
            // dos chamadores não desfazia isso. Duplicado/stale idem:
            // companheiro é só do vigente (ou da vaga livre, que
            // IsStaleInstance não bloqueia).
            if (m_Destroying || m_IsDuplicate || IsStaleInstance)
                return;
            try
            {
                T[] existing = GetComponents<T>();
                if (existing.Length == 0)
                {
                    gameObject.AddComponent<T>();
                    return;
                }
                T keep = existing[0];
                for (int i = 0; i < existing.Length; i++)
                {
                    var behaviour = existing[i] as Behaviour;
                    if (behaviour != null && behaviour.enabled)
                    {
                        keep = existing[i];
                        break;
                    }
                }
                for (int i = 0; i < existing.Length; i++)
                    if (existing[i] != null && existing[i] != keep)
                        DestroyImmediate(existing[i]);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao adicionar {typeof(T).Name}: {e}");
            }
        }

        // Idempotente e resumível: repetir não duplica canvas nem
        // módulo; o que falhou (canvas, raiz, grupo ou módulo) é
        // tentado de novo na próxima chamada (troca de cena ou o
        // retry do Update), sem reconstruir o que já está de pé.
        // Exceção em qualquer passo é registrada e contida aqui —
        // nunca derruba o HUD inteiro nem quem chamou.
        private void BuildCanvas(bool retryThrowFailed = false)
        {
            if (m_Building || m_IsDuplicate || m_Destroying
                || IsStaleInstance) return;
            // Tudo de pé e todos os módulos construídos: nada a
            // reconstruir (nem reflexão de descoberta a cada troca
            // de cena) — mas a casca é do bootstrap e é reafirmada:
            // canvas/raiz desativados ou com componente removido por
            // fora não podem deixar o HUD morto/invisível p/ sempre
            // só porque os objetos continuam existindo. A conferência
            // de módulos é por tipo, não por contagem: um catálogo
            // redescoberto (parcial -> completo) pode ter o mesmo
            // tamanho com tipos diferentes.
            // Prune e atalho DENTRO do try/m_Building: exceção neles
            // (evidência, ReassertCanvasShell) fora da contenção
            // abortava quem chamou — no OnSceneLoaded, os handlers
            // seguintes dos produtores e o ResetAll final; no
            // EnsureInitialized, EventSystem/assinatura/guarda.
            m_Building = true;
            try
            {
                // Antes do atalho "tudo construído": módulo que
                // perdeu a subárvore com a casca intacta sai do
                // registro e este mesmo passe reconstrói só ele, na
                // ordem do catálogo. Redescoberta pendente veta o
                // atalho: módulo novo do catálogo ainda não existe.
                PruneDeadModules();
                if (CanvasShellIntact() && m_ModuleTypes != null
                    && !m_CatalogRediscoveryPending
                    && AllModulesBuilt())
                {
                    m_ModuleRetryScheduled = false;
                    ReassertCanvasShell();
                    return;
                }
                // Ordem garantida aqui, não só nos chamadores: um
                // rebuild disparado pelo retry do Update (canvas e
                // companheiro destruídos no mesmo episódio) também
                // sobe integrador de mira (ADS) -> pose hip -> som
                // de recarga hip ANTES de qualquer módulo construir
                // ou ler estado de mira. Idempotente: presente é só
                // GetComponent, desligado é respeitado.
                EnsureCompanions();
                BuildCanvasCore(retryThrowFailed);
            }
            catch (Exception e)
            {
                m_NextBuildRetryAt = Time.realtimeSinceStartup + 1f;
                Debug.LogError($"[HudMobile] Falha ao construir o HUD: {e}");
            }
            finally
            {
                m_Building = false;
                // Cena carregada durante o passe: handler inteiro
                // agora, depois de todos os módulos construírem —
                // o ResetAll dele é a última palavra sobre latch
                // que qualquer Build deste passe tenha escrito.
                if (m_SceneLoadPending)
                {
                    // Limpa sempre: pendência presa em instância
                    // duplicada/stale/morrendo dispararia handler
                    // velho se ela um dia reivindicasse a vaga (a
                    // reivindicação já reseta e redescobre catálogo).
                    m_SceneLoadPending = false;
                    if (!m_IsDuplicate && !m_Destroying
                        && !IsStaleInstance)
                        OnSceneLoaded(default, LoadSceneMode.Single);
                }
                // Desligado/inativo/destruído DURANTE o passe (módulo
                // mexeu no bootstrap): o reset do OnDisable/OnDestroy
                // rodou no meio, e latch escrito pelos módulos
                // restantes sobreviveria sem watchdog de menu/morte.
                // Última palavra do passe, depois do sceneLoaded
                // pendente. Curto-circuito: destruído não lê enabled.
                bool resetAfterBuild = m_ResetAfterBuildPending;
                m_ResetAfterBuildPending = false;
                if (!m_IsDuplicate
                    && (resetAfterBuild || this == null || !enabled
                        || !gameObject.activeInHierarchy))
                    ResetBridgeInput(all: true);
            }
        }

        // Casca estrutural de pé E no lugar certo: canvas filho do
        // bootstrap (sobrevive à troca de cena com ele) e raiz filha
        // do canvas. Reparentado p/ um objeto de cena, o HUD morreria
        // no unload ou escaparia da guarda — conta como quebrado e
        // o Build reconstrói do zero.
        private bool CanvasShellIntact()
        {
            return m_CanvasGo != null && m_SafeRoot != null
                && m_Group != null
                && m_CanvasGo.transform.parent == transform
                && m_SafeRoot.parent == m_CanvasGo.transform;
        }

        private bool AllModulesBuilt()
        {
            for (int i = 0; i < m_ModuleTypes.Count; i++)
                if (!m_BuiltModules.Contains(m_ModuleTypes[i].Key))
                    return false;
            return true;
        }

        private void ClearBuiltModules()
        {
            m_BuiltModules.Clear();
            m_ModuleRoots.Clear();
            m_ModuleEvidence.Clear();
        }

        // Módulo registrado cuja evidência inteira morreu ou saiu
        // debaixo do canvas (destruído por fora, reparentado p/
        // cena): desregistra p/ o Build deste passe reconstruir na
        // ordem do catálogo. Só com casca intacta e catálogo
        // conhecido; evidência vazia/ausente (registro antigo sem
        // coleta) não desregistra — sem prova de morte, vale o
        // registro. Componente evidência tem de continuar no
        // objeto onde nasceu (raiz ou canvas); filho, sob o canvas
        // (reparentar p/ dentro de outro módulo/painel continua
        // sob a guarda e conta como vivo).
        private bool PruneDeadModules(List<Type> prunedTypes = null)
        {
            if (!CanvasShellIntact() || m_ModuleTypes == null)
                return false;
            bool pruned = false;
            for (int i = 0; i < m_ModuleTypes.Count; i++)
            {
                Type type = m_ModuleTypes[i].Key;
                if (!IsModuleDead(type)) continue;
                // Evidência ainda viva fora do canvas vira órfão
                // guardado (ver m_PrunedOrphans): o rebuild deste
                // passe ou a recupera p/ dentro da guarda, ou ela é
                // destruída — nunca fica duplicada fora dela.
                if (m_ModuleEvidence.TryGetValue(
                        type, out List<UnityEngine.Object> evidence))
                {
                    foreach (UnityEngine.Object item in evidence)
                    {
                        var orphan = item as Transform;
                        if (orphan == null
                            || orphan.IsChildOf(m_CanvasGo.transform))
                            continue;
                        if (!m_PrunedOrphans.TryGetValue(
                                type, out List<Transform> orphans))
                            m_PrunedOrphans[type]
                                = orphans = new List<Transform>();
                        if (!orphans.Contains(orphan))
                            orphans.Add(orphan);
                    }
                }
                m_BuiltModules.Remove(type);
                m_ModuleRoots.Remove(type);
                m_ModuleEvidence.Remove(type);
                pruned = true;
                if (prunedTypes != null) prunedTypes.Add(type);
                Debug.LogWarning(
                    $"[HudMobile] Módulo {type.Name} perdeu a subárvore (destruída/reparentada); reconstruindo.");
            }
            return pruned;
        }

        // Destrói os órfãos podados que o rebuild NÃO recuperou
        // (keep = evidência nova; órfão reparentado de volta p/
        // baixo do canvas também fica). Descendente que é raiz/
        // evidência de OUTRO módulo construído é resgatado p/ a
        // raiz segura antes — destruir o órfão não leva módulo
        // saudável que tenha sido reparentado p/ dentro dele.
        private void DestroyPrunedOrphans(Type type,
            List<UnityEngine.Object> keep)
        {
            if (!m_PrunedOrphans.TryGetValue(
                    type, out List<Transform> orphans))
                return;
            m_PrunedOrphans.Remove(type);
            HashSet<Transform> protectedRoots = null;
            foreach (Transform orphan in orphans)
            {
                if (orphan == null) continue;
                if (m_CanvasGo != null
                    && orphan.IsChildOf(m_CanvasGo.transform))
                    continue;
                if (keep != null && keep.Contains(orphan)) continue;
                // Órfão ancestral do canvas/raiz: destruir levaria o
                // HUD inteiro — quem resolve é o rebuild da casca.
                if (m_CanvasGo != null
                    && m_CanvasGo.transform.IsChildOf(orphan))
                    continue;
                try
                {
                    if (protectedRoots == null)
                        protectedRoots = CollectProtectedRoots(type);
                    if (m_SafeRoot != null
                        && !m_SafeRoot.IsChildOf(orphan))
                        foreach (Transform descendant in orphan
                            .GetComponentsInChildren<Transform>(true))
                            if (descendant != null
                                && descendant != orphan
                                && protectedRoots.Contains(descendant))
                                descendant.SetParent(m_SafeRoot, false);
                    DestroyImmediate(orphan.gameObject);
                }
                catch (Exception e)
                {
                    Debug.LogError(
                        $"[HudMobile] Falha ao destruir órfão de {type.Name}: {e}");
                }
            }
        }

        // Raízes/evidência dos módulos construídos (menos o dono
        // excluído): o que limpeza de resíduo/órfão nunca destrói.
        private HashSet<Transform> CollectProtectedRoots(Type exclude)
        {
            var protectedRoots = new HashSet<Transform>();
            foreach (KeyValuePair<Type, List<Transform>> pair
                in m_ModuleRoots)
            {
                if (pair.Key == exclude) continue;
                foreach (Transform root in pair.Value)
                    if (root != null) protectedRoots.Add(root);
            }
            foreach (KeyValuePair<Type, List<UnityEngine.Object>> pair
                in m_ModuleEvidence)
            {
                if (pair.Key == exclude) continue;
                foreach (UnityEngine.Object item in pair.Value)
                    if (item is Transform t && t != null)
                        protectedRoots.Add(t);
            }
            return protectedRoots;
        }

        // Descendentes atuais das raízes construídas viram
        // evidência (ver Update): painel de runtime reparentado
        // p/ fora do canvas depois passa a ser alcançado pela
        // varredura restritiva da guarda e pela limpeza da
        // casca, em vez de ficar tocável fora dela p/ sempre.
        private void RefreshModuleEvidenceDescendants()
        {
            try
            {
                foreach (KeyValuePair<Type, List<Transform>> pair
                    in m_ModuleRoots)
                {
                    if (!m_ModuleEvidence.TryGetValue(
                            pair.Key,
                            out List<UnityEngine.Object> evidence))
                        continue;
                    var seen
                        = new HashSet<UnityEngine.Object>(evidence);
                    foreach (Transform root in pair.Value)
                    {
                        if (root == null || !IsInsideShell(root))
                            continue;
                        foreach (RectTransform descendant in root
                            .GetComponentsInChildren<RectTransform>(
                                true))
                            if (descendant != null
                                && seen.Add(descendant))
                                evidence.Add(descendant);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao registrar descendentes de módulo: {e}");
            }
        }

        // Sem efeito colateral (o Update só pergunta; quem
        // desregistra é o PruneDeadModules dentro do BuildCanvas).
        private bool HasDeadModule()
        {
            for (int i = 0; i < m_ModuleTypes.Count; i++)
                if (IsModuleDead(m_ModuleTypes[i].Key)) return true;
            return false;
        }

        private bool IsModuleDead(Type type)
        {
            if (!m_BuiltModules.Contains(type)) return false;
            if (!m_ModuleEvidence.TryGetValue(
                    type, out List<UnityEngine.Object> evidence)
                || evidence.Count == 0)
                return false;
            for (int j = 0; j < evidence.Count; j++)
            {
                var child = evidence[j] as Transform;
                if (child != null)
                {
                    if (child.IsChildOf(m_CanvasGo.transform))
                        return false;
                    continue;
                }
                var component = evidence[j] as Component;
                if (component != null
                    && (component.gameObject == m_CanvasGo
                        || component.gameObject
                            == m_SafeRoot.gameObject))
                    return false;
            }
            return true;
        }

        // Nome de casca do bootstrap, incluindo os sufixos que o
        // Unity põe em clone/duplicação manual: Instantiate usa
        // "(Clone)" SEM espaço ("HudMobileCanvas(Clone)"), a
        // duplicação no editor usa " (1)" com espaço. Só o padrão
        // com espaço deixava o clone de Instantiate invisível p/
        // toda varredura por nome — casca duplicada desenhando e
        // recebendo toque fora da guarda p/ sempre.
        private static bool IsShellName(string name)
        {
            return name == "HudMobileCanvas"
                || name.StartsWith("HudMobileCanvas (")
                || name.StartsWith("HudMobileCanvas(")
                || name == "SafeArea"
                || name.StartsWith("SafeArea (")
                || name.StartsWith("SafeArea(");
        }

        // Casca duplicada sob o bootstrap ou dentro do canvas
        // canônico (clone do canvas/raiz, cópia que sobreviveu à
        // morte da casca dos campos): os campos apontam p/ uma só,
        // então sem esta varredura a outra desenhava/recebia toque
        // fora da guarda p/ sempre — o atalho "tudo construído" do
        // BuildCanvas nem entra no core, e o rebuild criava a
        // segunda casca ao lado dela. Filhos diretos dos dois
        // donos (bootstrap/canvas) e, p/ a casca clonada inteira
        // fora deles (raiz da cena, aninhada, sob outro canvas),
        // varredura de cena no fim: módulo legítimo vive sob a
        // SafeArea e nunca tem nome de casca.
        // Duplicada que contém a casca canônica/bootstrap/módulo
        // saudável (reparentados p/ dentro dela): o resgate tira
        // os saudáveis antes e só então ela sai; resgate que
        // falha não destrói nada (quem resolve é o rebuild).
        // Retorna se destruiu alguma (o chamador decide o reset:
        // produtor da cópia pode ter latch vivo ou religá-lo no
        // OnDestroy — fail-closed, igual ao clone neutralizado).
        private bool DestroyDuplicateShells()
        {
            bool destroyed = false;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child == null || !IsShellName(child.name)) continue;
                if (m_CanvasGo != null
                    && child == m_CanvasGo.transform) continue;
                if (m_SafeRoot != null && child == m_SafeRoot)
                    continue;
                if (m_CanvasGo != null
                    && m_CanvasGo.transform.IsChildOf(child)) continue;
                if (m_SafeRoot != null && m_SafeRoot.IsChildOf(child))
                    continue;
                destroyed |= DestroyDuplicateShell(child);
            }
            if (m_CanvasGo != null)
            {
                Transform canvas = m_CanvasGo.transform;
                for (int i = canvas.childCount - 1; i >= 0; i--)
                {
                    Transform child = canvas.GetChild(i);
                    if (child == null || !IsShellName(child.name))
                        continue;
                    if (m_SafeRoot != null && child == m_SafeRoot)
                        continue;
                    if (m_SafeRoot != null
                        && m_SafeRoot.IsChildOf(child)) continue;
                    destroyed |= DestroyDuplicateShell(child);
                }
            }
            // Clone da casca INTEIRA fora dos dois donos acima:
            // Instantiate(m_CanvasGo) nasce na raiz da cena (ou
            // aninhado sob a SafeArea/outro canvas) com nome
            // "HudMobileCanvas(Clone)" e o CanvasGroup clonado —
            // desenhava e recebia toque fora da guarda de menu/
            // morte p/ sempre, com produtores duplicados
            // escrevendo latch, e nenhuma varredura local o
            // alcançava. A varredura é por RectTransform com nome
            // de casca, não só por Canvas: clone da SafeArea
            // (Instantiate(m_SafeRoot), sem Canvas próprio) na
            // raiz da cena, aninhado na SafeArea canônica ou sob
            // outro canvas escapava da busca por Canvas e seguia
            // desenhando/tocável em duplicidade — idem o clone do
            // canvas com o componente Canvas removido, cuja
            // SafeArea interna continuava viva. O nome é exclusivo
            // do bootstrap (nenhum módulo/template cria
            // "HudMobileCanvas"/"SafeArea"), então todo
            // RectTransform com nome de casca que não é o canônico
            // é duplicata. Só o vigente (ou vaga livre) varre a
            // cena: no teardown de stale/duplicado a casca com
            // nome de casca "alheia" é justamente a do HUD
            // vigente, e destruí-la aqui mataria o HUD vivo.
            // Ancestral do bootstrap/casca/EventSystem próprio
            // também não sai sem resgate (ver
            // DestroyDuplicateShell). Inativos incluídos: clone
            // desativado que religar depois já nasce duplicado
            // operável.
            if (s_Instance == null || s_Instance == this)
                foreach (RectTransform clone
                    in FindObjectsByType<RectTransform>(
                        FindObjectsInactive.Include,
                        FindObjectsSortMode.None))
                {
                    // OnDestroy de um clone destruído acima pode
                    // ter trocado o vigente (destruiu este, criou
                    // outro com canvas próprio): a varredura para
                    // aqui em vez de matar o canvas do novo HUD.
                    if (s_Instance != null && s_Instance != this)
                        break;
                    if (clone == null) continue;
                    Transform child = clone.transform;
                    if (!IsShellName(child.name)) continue;
                    if (m_CanvasGo != null
                        && child == m_CanvasGo.transform) continue;
                    if (m_SafeRoot != null && child == m_SafeRoot)
                        continue;
                    if (child == transform
                        || transform.IsChildOf(child)) continue;
                    if (m_CanvasGo != null
                        && m_CanvasGo.transform.IsChildOf(child))
                        continue;
                    if (m_SafeRoot != null
                        && m_SafeRoot.IsChildOf(child)) continue;
                    if (m_OwnEventSystem != null
                        && m_OwnEventSystem.transform
                            .IsChildOf(child)) continue;
                    destroyed |= DestroyDuplicateShell(child);
                }
            return destroyed;
        }

        private bool DestroyDuplicateShell(Transform duplicate)
        {
            // Varredura a partir de casca compartilhada alcança a
            // SafeArea/canvas do vigente: nunca é duplicata. A
            // própria casca/bootstrap/EventSystem idem — a
            // conferência é aqui, não só nos chamadores, p/
            // nenhum caminho novo destruir o HUD vivo.
            if (duplicate == null || duplicate == transform
                || IsVigenteOwned(duplicate)
                || (m_CanvasGo != null
                    && duplicate == m_CanvasGo.transform)
                || (m_SafeRoot != null && duplicate == m_SafeRoot)
                || (m_OwnEventSystem != null
                    && duplicate == m_OwnEventSystem.transform))
                return false;
            RescueVigenteShell(duplicate);
            if (ContainsVigenteOwned(duplicate)) return false;
            // Saudável reparentado p/ dentro da duplicata
            // (bootstrap, casca canônica, EventSystem próprio,
            // raiz direta de módulo construído) sai de lá antes;
            // se o resgate não esvaziar a duplicata, ela fica —
            // resíduo inerte é menor que matar o HUD vivo junto,
            // e o rebuild da casca resolve depois. Só raiz
            // direta, não evidência descendente: clone da
            // SafeArea construído num Build vira raiz/evidência
            // registrada do módulo que o criou, e resgatar os
            // descendentes dele preservaria a cópia duplicada
            // fora do clone. A própria duplicata registrada como
            // raiz também não se protege: ela morre e o prune
            // reconstrói o módulo dono.
            var protectedRoots = new HashSet<Transform>();
            foreach (List<Transform> roots in m_ModuleRoots.Values)
                foreach (Transform root in roots)
                    if (root != null && root != duplicate)
                        protectedRoots.Add(root);
            RescueShellAndProtected(duplicate, protectedRoots);
            if (duplicate == null) return true;
            if (ContainsShellOrProtected(duplicate, protectedRoots))
                return false;
            try
            {
                DestroyImmediate(duplicate.gameObject);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao destruir casca duplicada ({duplicate.name}): {e}");
                return false;
            }
            if (duplicate != null) return false;
            Debug.LogWarning(
                "[HudMobile] Casca duplicada do HUD destruída; resta só a canônica.");
            return true;
        }

        // t contém (ou é) bootstrap/casca canônica/EventSystem
        // próprio/raiz protegida: destruir t levaria saudável
        // junto.
        private bool ContainsShellOrProtected(Transform t,
            HashSet<Transform> protectedRoots)
        {
            if (t == null) return false;
            if (t == transform || transform.IsChildOf(t)
                || (m_CanvasGo != null
                    && (t == m_CanvasGo.transform
                        || m_CanvasGo.transform.IsChildOf(t)))
                || (m_SafeRoot != null
                    && (t == m_SafeRoot || m_SafeRoot.IsChildOf(t)))
                || (m_OwnEventSystem != null
                    && (t == m_OwnEventSystem.transform
                        || m_OwnEventSystem.transform.IsChildOf(t))))
                return true;
            if (protectedRoots != null)
                foreach (Transform root in protectedRoots)
                    if (root != null
                        && (root == t || root.IsChildOf(t)))
                        return true;
            return false;
        }

        // Tira bootstrap/casca canônica/EventSystem/raízes
        // protegidas de dentro da subárvore condenada (duplicata
        // ou resíduo fora do canvas), em vez de só poupar o
        // contêiner. Contido e fail-closed: quem chama confere
        // ContainsShellOrProtected depois e não destrói se algo
        // saudável continuar lá dentro.
        private void RescueShellAndProtected(Transform doomed,
            HashSet<Transform> protectedRoots)
        {
            if (doomed == null) return;
            try
            {
                if (transform.IsChildOf(doomed))
                {
                    transform.SetParent(null, false);
                    DontDestroyOnLoad(gameObject);
                }
                if (m_CanvasGo != null
                    && m_CanvasGo.transform != doomed
                    && m_CanvasGo.transform.IsChildOf(doomed))
                    m_CanvasGo.transform.SetParent(transform, false);
                if (m_OwnEventSystem != null
                    && m_OwnEventSystem.transform != doomed
                    && m_OwnEventSystem.transform.IsChildOf(doomed))
                    m_OwnEventSystem.transform
                        .SetParent(transform, false);
                if (m_SafeRoot != null && m_SafeRoot != doomed
                    && m_SafeRoot.IsChildOf(doomed))
                    m_SafeRoot.SetParent(
                        m_CanvasGo != null
                            && !m_CanvasGo.transform.IsChildOf(doomed)
                            ? m_CanvasGo.transform
                            : transform,
                        false);
                if (protectedRoots == null) return;
                Transform rescueParent = m_SafeRoot != null
                        && !m_SafeRoot.IsChildOf(doomed)
                    ? m_SafeRoot
                    : transform;
                foreach (Transform root in protectedRoots)
                {
                    if (root == null || root == doomed
                        || !root.IsChildOf(doomed)
                        || root == m_SafeRoot
                        || (m_CanvasGo != null
                            && root == m_CanvasGo.transform))
                        continue;
                    // Só o protegido mais externo: o interno sobe
                    // junto, sem achatar o módulo saudável.
                    bool nested = false;
                    for (Transform p = root.parent;
                        p != null && p != doomed; p = p.parent)
                        if (protectedRoots.Contains(p))
                        {
                            nested = true;
                            break;
                        }
                    if (!nested && root.parent != rescueParent)
                        root.SetParent(rescueParent, false);
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao resgatar saudável de resíduo ({doomed.name}): {e}");
            }
        }

        // Componente de casca duplicado no MESMO objeto do canvas
        // (clone de componente, adição manual): o GetComponent do
        // Reassert só configura o primeiro — CanvasGroup extra
        // multiplica alpha/raycast fora da guarda, raycaster extra
        // processa o toque em dobro. Fica o canônico (m_Group p/ o
        // grupo, o primeiro p/ os demais) e o resto sai na hora.
        // Sem reset: não há produtor novo, o toque legítimo fica.
        private void DestroyExtraShellComponents<T>(T keep)
            where T : Component
        {
            foreach (T extra in m_CanvasGo.GetComponents<T>())
                if (extra != null && extra != keep)
                    DestroyImmediate(extra);
        }

        // Reafirma só a casca (nunca módulos): ativo, componentes do
        // canvas presentes e configurados, grupo sem escape. Só
        // escreve na divergência. Componente removido por fora
        // (Canvas/Scaler/Raycaster) é reposto no lugar, sem
        // reconstruir módulo nenhum.
        // Retorna se destruiu casca duplicada: quem chama no meio
        // de um passe de Build (core) fecha o sanduíche com reset
        // também no fim dele, depois dos módulos construírem.
        private bool ReassertCanvasShell()
        {
            if (m_CanvasGo == null) return false;
            // Duplicada nascida com a casca intacta (clone em cena)
            // não passa pelo DestroyShell do rebuild: sai aqui, no
            // passe de 1 s/atalho/core. Stale/duplicado não varre
            // nem reseta — a casca sob ele pode ser a do vigente.
            bool duplicateDestroyed = !m_IsDuplicate
                && !m_Destroying && !IsStaleInstance
                && DestroyDuplicateShells();
            // A varredura pode ter levado a própria casca como
            // descendente de uma duplicada destruída por callback
            // alheio no meio dela: sem casca, nada a reafirmar —
            // o rebuild do próximo passe recria do zero.
            if (m_CanvasGo == null) return duplicateDestroyed;
            if (!m_CanvasGo.activeSelf) m_CanvasGo.SetActive(true);
            if (m_SafeRoot != null && !m_SafeRoot.gameObject.activeSelf)
                m_SafeRoot.gameObject.SetActive(true);
            var canvas = m_CanvasGo.GetComponent<Canvas>()
                ?? m_CanvasGo.AddComponent<Canvas>();
            // Componente desabilitado por fora é o mesmo acidente
            // que removido: canvas desligado não desenha, scaler
            // desligado quebra a escala, raycaster desligado deixa
            // o HUD surdo e grupo desligado fura a guarda de
            // menu/morte (alpha/raycast deixam de valer).
            if (!canvas.enabled) canvas.enabled = true;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            if (canvas.sortingOrder != 500) canvas.sortingOrder = 500;
            var scaler = m_CanvasGo.GetComponent<CanvasScaler>()
                ?? m_CanvasGo.AddComponent<CanvasScaler>();
            if (!scaler.enabled) scaler.enabled = true;
            if (scaler.uiScaleMode
                    != CanvasScaler.ScaleMode.ScaleWithScreenSize)
                scaler.uiScaleMode
                    = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            if (scaler.referenceResolution != new Vector2(1672f, 941f))
                scaler.referenceResolution = new Vector2(1672f, 941f);
            if (!Mathf.Approximately(scaler.matchWidthOrHeight, 0.5f))
                scaler.matchWidthOrHeight = 0.5f;
            var raycaster = m_CanvasGo.GetComponent<GraphicRaycaster>()
                ?? m_CanvasGo.AddComponent<GraphicRaycaster>();
            if (!raycaster.enabled) raycaster.enabled = true;
            if (m_Group != null && !m_Group.enabled)
                m_Group.enabled = true;
            if (m_Group != null && m_Group.ignoreParentGroups)
                m_Group.ignoreParentGroups = false;
            DestroyExtraShellComponents(canvas);
            DestroyExtraShellComponents(scaler);
            DestroyExtraShellComponents(raycaster);
            if (m_Group != null) DestroyExtraShellComponents(m_Group);
            // Última palavra sobre o latch da cópia destruída (ou
            // religado pelo OnDestroy dela): sem HUD duplicado, o
            // toque recomeça limpo. Só quando houve duplicada —
            // reafirmar casca saudável nunca zera toque legítimo.
            if (duplicateDestroyed) ResetBridgeInput(all: true);
            return duplicateDestroyed;
        }

        // Destrói a casca (raiz ANTES do canvas, mesmo reparentada
        // p/ fora dele: destruir só o canvas deixava a raiz órfã
        // viva com todos os módulos desenhando/tocáveis em
        // duplicidade ao lado do HUD reconstruído) e zera o
        // registro. Reset em sanduíche DEPOIS de destruir: produtor
        // morto não solta latch sozinho e OnDisable alheio pode
        // religar input — sem HUD, toque novo em tudo (companheiros
        // já estão de pé, o integrador recebe a saída do ADS).
        // resetBridge falso só no teardown de stale/duplicado com
        // vigente vivo: destruir a casca órfã não pode zerar o
        // toque legítimo do HUD vigente (quem chama reseta se não
        // houver vigente).
        private void DestroyShell(bool resetBridge = true)
        {
            // Evidência/raízes/órfãos FORA da casca (subárvore
            // reparentada p/ cena ou p/ outro canvas) não morrem
            // com ela: coletar antes e destruir depois, senão o
            // registro zerava, o rebuild criava a segunda cópia e
            // a primeira seguia desenhando/tocável fora da guarda
            // de menu/morte p/ sempre (o PruneDeadModules só
            // recolhe órfão com a casca intacta; aqui ela quebrou).
            List<Transform> outside = CollectOutsideEvidence();
            // Compartilhada com o vigente, a casca fica de pé (e o
            // resgate tira o que é dele de dentro da própria):
            // teardown de duplicado/stale só destrói o que é dele.
            if (m_SafeRoot != null)
                DestroyOwnShellObject(m_SafeRoot);
            if (m_CanvasGo != null)
                DestroyOwnShellObject(m_CanvasGo.transform);
            m_CanvasGo = null;
            m_SafeRoot = null;
            m_Group = null;
            DestroyOutsideEvidence(outside);
            // Cópia da casca sob o bootstrap não é evidência de
            // módulo nenhum: sem sair aqui, o rebuild criava a
            // casca nova ao lado dela (duas desenhando/tocáveis,
            // uma fora da guarda). Antes do reset do fim, p/ o
            // OnDestroy da cópia não religar latch depois dele.
            DestroyDuplicateShells();
            ClearBuiltModules();
            m_PrunedOrphans.Clear();
            // Retry de recusa da casca velha não atravessa: o
            // rebuild reagenda o que ainda recusar, e o passe de
            // casca quebrada do Update já cobre a reconstrução.
            m_ModuleRetryScheduled = false;
            m_SafeAreaApplied = false;
            m_GuardApplied = false;
            if (resetBridge) ResetBridgeInput(all: true);
        }

        private bool IsInsideShell(Transform t)
        {
            return (m_CanvasGo != null
                    && t.IsChildOf(m_CanvasGo.transform))
                || (m_SafeRoot != null && t.IsChildOf(m_SafeRoot));
        }

        private List<Transform> CollectOutsideEvidence()
        {
            var outside = new List<Transform>();
            var seen = new HashSet<Transform>();
            foreach (List<UnityEngine.Object> evidence
                in m_ModuleEvidence.Values)
                foreach (UnityEngine.Object item in evidence)
                    if (item is Transform t && t != null
                        && !IsInsideShell(t) && seen.Add(t))
                        outside.Add(t);
            foreach (List<Transform> roots in m_ModuleRoots.Values)
                foreach (Transform t in roots)
                    if (t != null && !IsInsideShell(t) && seen.Add(t))
                        outside.Add(t);
            foreach (List<Transform> orphans in m_PrunedOrphans.Values)
                foreach (Transform t in orphans)
                    if (t != null && !IsInsideShell(t) && seen.Add(t))
                        outside.Add(t);
            return outside;
        }

        private void DestroyOutsideEvidence(List<Transform> outside)
        {
            foreach (Transform t in outside)
            {
                // Pode ter morrido como descendente de um anterior
                // da lista, ou um OnDestroy alheio pode tê-lo
                // reparentado p/ dentro da casca (que já morreu:
                // IsInsideShell com canvas/raiz null é falso, e o
                // objeto solto continua sendo duplicidade).
                if (t == null) continue;
                // Ancestral do bootstrap: destruir levaria o HUD
                // inteiro (companheiros/EventSystem) junto — quem
                // resolve é o rebuild da casca, não esta limpeza.
                if (t == transform || transform.IsChildOf(t))
                    continue;
                // Evidência registrada que é/contém a casca do
                // vigente não morre no teardown alheio.
                try { DestroyOwnShellObject(t); }
                catch (Exception e)
                {
                    Debug.LogError(
                        $"[HudMobile] Falha ao destruir evidência fora da casca ({t.name}): {e}");
                }
            }
        }

        // Curto-circuito na ordem: destruído/stale não lê enabled
        // nem gameObject.
        private bool WatchdogLostDuringBuild(bool watchdogAtStart)
        {
            return watchdogAtStart
                && (m_IsDuplicate || IsStaleInstance || !enabled
                    || !gameObject.activeInHierarchy);
        }

        private void BuildCanvasCore(bool retryThrowFailed)
        {
            // Casca recriada neste passe: sanduíche de reset fecha
            // no fim do core (ver lá). Passe que só completa módulo
            // com a casca de pé NÃO reseta — toque legítimo em curso
            // atravessa o retry de recusa/módulo morto.
            bool shellRebuilt = false;
            if (m_CanvasGo == null || m_SafeRoot == null
                || m_CanvasGo.transform.parent != transform
                || m_SafeRoot.parent != m_CanvasGo.transform)
            {
                shellRebuilt = true;
                // Canvas/raiz destruídos (ou 1ª vez): os módulos que
                // viviam na raiz antiga morreram com ela, então o
                // registro de construídos zera junto — senão o retry
                // pularia todos e o HUD renasceria vazio.
                DestroyShell();
                // Raiz nova é chance nova: quem lançou/recusou na
                // casca velha (ex.: sem Canvas pai) tenta de novo
                // neste passe, sem herdar teto/quarentena dela.
                m_ThrowFailedModules.Clear();
                m_RefusedAttempts.Clear();
                m_RefusedModuleLogged.Clear();

                m_CanvasGo = new GameObject("HudMobileCanvas",
                    typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                m_CanvasGo.transform.SetParent(transform, false);
                var canvas = m_CanvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 500;
                var scaler = m_CanvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1672f, 941f); // proporção da referência
                scaler.matchWidthOrHeight = 0.5f;

                // Raiz dentro da área segura (notch/bordas arredondadas).
                // SÓ elementos do HUD vivem aqui dentro: a mira central é o
                // retículo UI Toolkit do template, centrado na tela crua e
                // fora deste Canvas — a safe area nunca a move, e ela nunca
                // entra no catálogo de personalização (quem é customizável
                // é o AimButton, elemento do HUD dentro da área segura; o
                // hitmarker compensa a própria posição p/ o centro real).
                m_SafeRoot = HudTheme.Rect(m_CanvasGo.transform, "SafeArea",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            if (m_Group == null)
            {
                // Grupo destruído com canvas/raiz vivos: repõe só ele,
                // sem reconstruir módulo nenhum.
                m_Group = m_CanvasGo.GetComponent<CanvasGroup>()
                    ?? m_CanvasGo.AddComponent<CanvasGroup>();
                m_GuardApplied = false;
            }
            // Duplicada destruída aqui já resetou no Reassert, mas
            // os módulos ainda vão construir: o reset final do
            // passe (shellRebuilt) fecha o sanduíche também p/ ela.
            shellRebuilt |= ReassertCanvasShell();

            EnsureEventSystem();

            // Safe area e guarda de menu ANTES de construir os módulos:
            // quem lê a geometria da raiz ou o grupo raiz no Build
            // (clamp da personalização, espelhos de alpha/raycast) já
            // enxerga o retângulo seguro e o estado real do menu, não
            // os defaults (tela cheia, alpha 1, operável) até o
            // primeiro Update. Os espelhos por frame reconciliam as
            // transições seguintes normalmente.
            ApplySafeArea();
            RefreshVisibility();

            // Redescoberta só aqui, depois do prune com o catálogo
            // velho (ver m_CatalogRediscoveryPending); a pendência
            // só cai com o catálogo novo de pé — descoberta que
            // lança mantém o velho e tenta no próximo passe.
            if (m_ModuleTypes == null || m_CatalogRediscoveryPending)
            {
                var discovered = DiscoverModules(
                    out bool incomplete, out int assemblyCount);
                m_ModuleTypes = discovered;
                m_CatalogIncomplete = incomplete;
                m_CatalogAssemblyCount = assemblyCount;
                m_CatalogRediscoveryPending = false;
            }
            // Catálogo capturado p/ o passe inteiro: um sceneLoaded
            // reentrante (adiado, ver m_SceneLoadPending) ou uma
            // redescoberta não troca a lista sob o loop — ordem e
            // índices de inserção são os deste passe, do início ao
            // fim, mesmo se o campo mudar no meio.
            List<KeyValuePair<Type, int>> catalog = m_ModuleTypes;
            ReconcileCatalog(catalog);

            // Recusa transitória reagenda a si mesma no BuildModule;
            // limpar aqui evita retry fantasma de recusa já resolvida.
            m_ModuleRetryScheduled = false;
            // Watchdog de pé no início do passe e perdido no meio
            // (módulo desligou/destruiu o bootstrap, outro assumiu):
            // parar de construir — módulo novo sem watchdog de
            // menu/morte nasce operável atrás deles, e em casca de
            // instância morta/stale vira duplicidade fora da guarda.
            // Quem completa é a reativação/cena/Init (ou o bootstrap
            // vigente, na casca dele). Passe que já nasceu desligado
            // (pré-build do Init) continua como antes: guarda inerte
            // e reset final do BuildCanvas cobrem.
            bool watchdogAtStart = enabled
                && gameObject.activeInHierarchy;
            for (int i = 0; i < catalog.Count; i++)
            {
                if (WatchdogLostDuringBuild(watchdogAtStart))
                {
                    SetGuardInert();
                    return;
                }
                var m = catalog[i];
                if (m_BuiltModules.Contains(m.Key)) continue;
                if (m_SafeRoot == null || m_CanvasGo == null
                    || m_CanvasGo.transform.parent != transform
                    || m_SafeRoot.parent != m_CanvasGo.transform)
                {
                    // Um módulo destruiu/reparentou a raiz ou o
                    // canvas: os já construídos morreram com ela ou
                    // vivem fora da guarda. Aborta, destrói a casca
                    // órfã JÁ (esperar o retry deixava HUD tocável
                    // fora da guarda por 1 s) e agenda a reconstrução
                    // do zero, em vez de construir o resto numa raiz
                    // morta/fora do canvas.
                    DestroyShell();
                    m_NextBuildRetryAt = Time.realtimeSinceStartup + 1f;
                    Debug.LogError(
                        "[HudMobile] Raiz do HUD destruída/reparentada durante o Build; reconstrução agendada.");
                    return;
                }
                if (!retryThrowFailed
                    && m_ThrowFailedModules.Contains(m.Key))
                {
                    // Lançador em quarentena neste passe de 1 s; o
                    // órfão dele não fica fora da guarda esperando a
                    // próxima cena.
                    DestroyPrunedOrphans(m.Key, null);
                    continue;
                }
                BuildModule(m.Key, i, catalog);
            }
            if (WatchdogLostDuringBuild(watchdogAtStart))
            {
                // Último módulo derrubou o watchdog: não ressuscitar
                // companheiros/EventSystem nem reafirmar guarda
                // operável numa casca sem dono.
                SetGuardInert();
                return;
            }
            if (m_SafeRoot == null || m_CanvasGo == null
                || m_CanvasGo.transform.parent != transform
                || m_SafeRoot.parent != m_CanvasGo.transform)
            {
                // O ÚLTIMO módulo mexeu na casca: sem esta conferência
                // o HUD ficaria órfão/fora da guarda até a próxima
                // cena, com todos os módulos marcados construídos.
                DestroyShell();
                m_NextBuildRetryAt = Time.realtimeSinceStartup + 1f;
                Debug.LogError(
                    "[HudMobile] Raiz do HUD destruída/reparentada no fim do Build; reconstrução agendada.");
                return;
            }
            if (m_Group == null)
            {
                // Grupo destruído por um módulo: repõe só ele, sem
                // reconstruir módulo nenhum (mesmo caminho do topo).
                m_Group = m_CanvasGo.GetComponent<CanvasGroup>()
                    ?? m_CanvasGo.AddComponent<CanvasGroup>();
            }

            // Módulo posterior destruiu/reparentou a subárvore de um
            // anterior NESTE passe: o prune do início já tinha
            // rodado e o anterior ficava "construído" e ausente (ou
            // órfão fora da guarda) até o passe de 1 s do Update.
            // Uma segunda passada limitada, só dos podados agora e
            // na ordem do catálogo — recusa/quarentena deste passe
            // não são re-tentadas, e vítima que mata o algoz ao
            // reconstruir espera o Update (sem loop de rebuild).
            var prunedInPass = new List<Type>();
            if (PruneDeadModules(prunedInPass))
            {
                for (int i = 0; i < catalog.Count; i++)
                {
                    if (!prunedInPass.Contains(catalog[i].Key))
                        continue;
                    if (WatchdogLostDuringBuild(watchdogAtStart))
                    {
                        SetGuardInert();
                        return;
                    }
                    if (m_SafeRoot == null || m_CanvasGo == null
                        || m_CanvasGo.transform.parent != transform
                        || m_SafeRoot.parent != m_CanvasGo.transform)
                    {
                        DestroyShell();
                        m_NextBuildRetryAt =
                            Time.realtimeSinceStartup + 1f;
                        Debug.LogError(
                            "[HudMobile] Raiz do HUD destruída/reparentada na reconstrução do passe; reconstrução agendada.");
                        return;
                    }
                    BuildModule(catalog[i].Key, i, catalog);
                }
                if (WatchdogLostDuringBuild(watchdogAtStart))
                {
                    SetGuardInert();
                    return;
                }
                if (m_SafeRoot == null || m_CanvasGo == null
                    || m_CanvasGo.transform.parent != transform
                    || m_SafeRoot.parent != m_CanvasGo.transform)
                {
                    DestroyShell();
                    m_NextBuildRetryAt =
                        Time.realtimeSinceStartup + 1f;
                    Debug.LogError(
                        "[HudMobile] Raiz do HUD destruída/reparentada no fim da reconstrução do passe; reconstrução agendada.");
                    return;
                }
                if (m_Group == null)
                    m_Group = m_CanvasGo.GetComponent<CanvasGroup>()
                        ?? m_CanvasGo.AddComponent<CanvasGroup>();
            }

            // Um módulo pode ter destruído/duplicado companheiro ou
            // EventSystem durante o Build (os dois só eram garantidos
            // ANTES dos módulos): sem reafirmar aqui, integrador de
            // mira/pose hip mortos ou HUD surdo a toque só voltavam
            // no passe de 1 s do Update — e duplicado criado no Build
            // disputava toque/estado até lá. Idempotente: presente e
            // único é só conferência, na mesma ordem da subida
            // (companheiros antes do EventSystem).
            EnsureCompanions();
            EnsureEventSystem();

            // Um módulo pode ter mexido na raiz/grupo durante o Build
            // (desativar canvas, mover âncoras da safe area, ligar
            // ignoreParentGroups): a guarda central e a safe area são
            // do bootstrap, então ele reafirma as duas ao final.
            ReassertCanvasShell();
            m_SafeAreaApplied = false;
            m_GuardApplied = false;
            ApplySafeArea();
            RefreshVisibility();
            // Metade final do sanduíche do rebuild de casca: a
            // primeira é o reset do DestroyShell (depois de matar a
            // casca velha e as duplicadas), mas módulo/produtor novo
            // construindo depois podia escrever latch no Build/
            // OnEnable e ele sobrevivia sem toque nenhum. Casca
            // nova = nenhum gesto legítimo em curso nela (o dedo
            // que estava na velha não re-dispara PointerDown na
            // nova), então ResetAll aqui só mata latch espúrio.
            // Depois da guarda, igual à troca de cena: se o reset da
            // mira lançar, safe area/guarda já estão aplicadas.
            if (shellRebuilt) ResetBridgeInput(all: true);
        }

        // Descoberta isolada por assembly E por tipo: um tipo que
        // lança ao ser inspecionado (atributo, base quebrada) perde
        // só a si mesmo, não o catálogo inteiro. ReflectionTypeLoad
        // ainda aproveita os tipos que carregaram.
        private static List<KeyValuePair<Type, int>> DiscoverModules(
            out bool incomplete, out int assemblyCount)
        {
            incomplete = false;
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            assemblyCount = assemblies.Length;
            var found = new List<KeyValuePair<Type, int>>();
            var seen = new HashSet<Type>();
            // Mesmo FullName em duas assemblies (cópia do módulo
            // compilada em dois lugares) são Types distintos p/ o
            // HashSet acima e construiriam o módulo duas vezes.
            var seenNames = new HashSet<string>();
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException e)
                {
                    // Aproveita os que carregaram, mas o catálogo
                    // nasce parcial: redescobrir na próxima cena.
                    incomplete = true;
                    types = e.Types;
                }
                catch (Exception e)
                {
                    incomplete = true;
                    Debug.LogWarning(
                        $"[HudMobile] Assembly ignorado na descoberta de módulos ({assembly.GetName().Name}): {e.Message}");
                    continue;
                }
                if (types == null) continue;
                foreach (var t in types)
                {
                    try
                    {
                        if (t == null || t.IsAbstract || t.IsInterface
                            || t.IsGenericTypeDefinition
                            || !typeof(IHudModule).IsAssignableFrom(t)
                            || !seen.Add(t))
                            continue;
                        var attr = (HudModuleAttribute)Attribute
                            .GetCustomAttribute(t, typeof(HudModuleAttribute));
                        if (attr == null) continue;
                        // Contrato do IHudModule: construtor público
                        // sem parâmetros. Sem ele o Activator lançaria
                        // em todo retry de cena (log repetido e módulo
                        // pendente p/ sempre): fora do catálogo já na
                        // descoberta, com um aviso só. Não marca
                        // incompleto — é permanente, redescobrir não
                        // muda nada.
                        if (t.GetConstructor(Type.EmptyTypes) == null)
                        {
                            Debug.LogWarning(
                                $"[HudMobile] Módulo sem construtor público sem parâmetros ignorado: {t.FullName}");
                            continue;
                        }
                        if (!seenNames.Add(t.FullName))
                        {
                            Debug.LogWarning(
                                $"[HudMobile] Módulo duplicado em outra assembly ignorado: {t.FullName} ({t.Assembly.GetName().Name})");
                            continue;
                        }
                        found.Add(new KeyValuePair<Type, int>(t, attr.Order));
                    }
                    catch (Exception e)
                    {
                        incomplete = true;
                        Debug.LogWarning(
                            $"[HudMobile] Tipo ignorado na descoberta de módulos ({t}): {e.Message}");
                    }
                }
            }
            // Ordem crescente; empate desempata pelo nome completo
            // (ordinal): List.Sort é instável e a enumeração de
            // assemblies não é garantida, então sem desempate dois
            // módulos com a mesma ordem poderiam trocar de camada
            // entre execuções. Hoje as ordens são únicas (10..90).
            found.Sort((a, b) =>
            {
                int byOrder = a.Value.CompareTo(b.Value);
                return byOrder != 0 ? byOrder
                    : string.CompareOrdinal(
                        a.Key.FullName, b.Key.FullName);
            });
            return found;
        }

        // Reconcilia o registro com o catálogo deste passe. O
        // dedup por FullName da descoberta escolhe UMA cópia do
        // módulo entre assemblies, mas a ordem de enumeração não é
        // garantida: numa redescoberta (assembly nova carregada) o
        // vencedor pode trocar de assembly — Type novo, mesmo
        // FullName, registro de construído preso no Type velho.
        // Sem transferir, o loop construía a segunda cópia ao lado
        // da subárvore viva da primeira. Transfere construído/
        // raízes/evidência/órfãos e também teto de recusa/
        // quarentena (trocar de assembly não é chance nova).
        // Órfão podado de tipo que saiu do catálogo também sai
        // aqui: nenhum Build futuro o resolveria e ele ficaria
        // desenhando/tocável fora da guarda p/ sempre. Registro de
        // construído de tipo ausente fica (catálogo parcial pode
        // trazê-lo de volta; o prune do retorno confere a
        // evidência).
        private void ReconcileCatalog(
            List<KeyValuePair<Type, int>> catalog)
        {
            var catalogTypes = new HashSet<Type>();
            foreach (var entry in catalog) catalogTypes.Add(entry.Key);
            foreach (var entry in catalog)
            {
                Type type = entry.Key;
                if (m_BuiltModules.Contains(type)) continue;
                Type stale = FindStaleSameName(type, catalogTypes);
                if (stale == null) continue;
                if (m_BuiltModules.Remove(stale))
                    m_BuiltModules.Add(type);
                MoveRegistryEntry(m_ModuleRoots, stale, type);
                MoveRegistryEntry(m_ModuleEvidence, stale, type);
                MoveRegistryEntry(m_PrunedOrphans, stale, type);
                if (m_RefusedAttempts.TryGetValue(
                        stale, out int attempts))
                {
                    m_RefusedAttempts.Remove(stale);
                    if (!m_RefusedAttempts.TryGetValue(
                            type, out int current)
                        || attempts > current)
                        m_RefusedAttempts[type] = attempts;
                }
                if (m_RefusedModuleLogged.Remove(stale))
                    m_RefusedModuleLogged.Add(type);
                if (m_ThrowFailedModules.Remove(stale))
                    m_ThrowFailedModules.Add(type);
                Debug.LogWarning(
                    $"[HudMobile] Módulo {type.FullName} trocou de assembly no catálogo; registro transferido sem reconstruir.");
                // Evidência transferida já morta (o prune deste
                // passe rodou com o catálogo velho, sem este tipo):
                // desregistra já, com os órfãos guardados, p/ o
                // loop deste passe reconstruir na ordem — esperar
                // o próximo passe deixava o módulo ausente e o
                // órfão fora da guarda até lá.
                if (IsModuleDead(type))
                {
                    if (m_ModuleEvidence.TryGetValue(
                            type, out List<UnityEngine.Object> evidence))
                        foreach (UnityEngine.Object item in evidence)
                        {
                            var orphan = item as Transform;
                            if (orphan == null
                                || orphan.IsChildOf(
                                    m_CanvasGo.transform))
                                continue;
                            if (!m_PrunedOrphans.TryGetValue(
                                    type, out List<Transform> orphans))
                                m_PrunedOrphans[type]
                                    = orphans = new List<Transform>();
                            if (!orphans.Contains(orphan))
                                orphans.Add(orphan);
                        }
                    m_BuiltModules.Remove(type);
                    m_ModuleRoots.Remove(type);
                    m_ModuleEvidence.Remove(type);
                }
            }
            List<Type> orphanTypes = null;
            foreach (Type orphanType in m_PrunedOrphans.Keys)
                if (!catalogTypes.Contains(orphanType))
                    (orphanTypes ??= new List<Type>()).Add(orphanType);
            if (orphanTypes != null)
                foreach (Type orphanType in orphanTypes)
                    DestroyPrunedOrphans(orphanType, null);
        }

        private Type FindStaleSameName(Type type,
            HashSet<Type> catalogTypes)
        {
            foreach (Type candidate in m_BuiltModules)
                if (IsStaleSameName(candidate, type, catalogTypes))
                    return candidate;
            foreach (Type candidate in m_ModuleRoots.Keys)
                if (IsStaleSameName(candidate, type, catalogTypes))
                    return candidate;
            foreach (Type candidate in m_PrunedOrphans.Keys)
                if (IsStaleSameName(candidate, type, catalogTypes))
                    return candidate;
            foreach (Type candidate in m_ThrowFailedModules)
                if (IsStaleSameName(candidate, type, catalogTypes))
                    return candidate;
            foreach (Type candidate in m_RefusedAttempts.Keys)
                if (IsStaleSameName(candidate, type, catalogTypes))
                    return candidate;
            return null;
        }

        private static bool IsStaleSameName(Type candidate, Type type,
            HashSet<Type> catalogTypes)
        {
            return candidate != type
                && !catalogTypes.Contains(candidate)
                && candidate.FullName == type.FullName;
        }

        private static void MoveRegistryEntry<T>(
            Dictionary<Type, List<T>> registry, Type stale, Type type)
        {
            if (!registry.TryGetValue(stale, out List<T> entries))
                return;
            registry.Remove(stale);
            if (registry.TryGetValue(type, out List<T> existing))
                foreach (T entry in entries)
                    if (!existing.Contains(entry)) existing.Add(entry);
            else
                registry[type] = entries;
        }

        // Um módulo que lança no meio do Build não derruba os demais
        // nem deixa resíduo operável: o que ele pendurou na raiz OU
        // no canvas antes de lançar é destruído na hora, e ele NÃO
        // entra no registro de construídos — o próximo Build tenta
        // de novo, limpo, sem duplicar a metade que sobreviveu.
        // Resíduo de UI fora do canvas também sai na hora, lance
        // ou não: painel criado como filho da cena (raiz nova),
        // sob outro canvas ou reparentado p/ fora durante o Build
        // não é evidência, não passa pela guarda de menu/morte e
        // duplicava a cada retry — o snapshot de transforms do
        // passe identifica o que nasceu no Build e o que nasceu
        // fora da casca com UI (Canvas/Graphic/CanvasGroup/
        // raycaster/nome de casca) é destruído, com resgate do
        // saudável que estiver dentro. Objeto fora do canvas SEM
        // UI (driver DontDestroyOnLoad do Crosshair, câmera do
        // minimapa) e estado estático continuam responsabilidade
        // do módulo se deduplicar, como já fazem.
        //
        // Recusa sem lançar também não marca construído: módulo que
        // retorna sem criar filho/componente na raiz/canvas (ex.:
        // personalização recusando Build em transição, guarda de
        // reentrância) antes era dado como pronto p/ sempre e sumia
        // do HUD até a raiz ser destruída. Agora agenda retry com
        // respiro de 1 s pelo Update (transição acaba; quem lança
        // continua só tentando na troca de cena). Módulo que só
        // constrói fora da raiz/canvas cai no mesmo retry — o
        // contrato IHudModule exige idempotência, então repetir é
        // seguro, só não é dado como pronto.
        private void BuildModule(Type type, int catalogIndex,
            List<KeyValuePair<Type, int>> catalog)
        {
            var childrenBefore = SnapshotChildren(m_SafeRoot);
            var canvasChildrenBefore =
                SnapshotChildren(m_CanvasGo.transform);
            var rootComponentsBefore = new HashSet<Component>(
                m_SafeRoot.GetComponents<Component>());
            var canvasComponentsBefore = new HashSet<Component>(
                m_CanvasGo.GetComponents<Component>());
            // Cópia pré-existente sem dono no registro (duplicada
            // que sobreviveu, Build direto de outro dono): vários
            // módulos reusam/reparam a cópia completa em vez de
            // criar outra (ActionButtons/CameraTouch/WeaponHud) —
            // sem snapshot dela, reparar (componente/filho novo
            // DENTRO dela) era lido como recusa: retry até o teto,
            // nunca registrado, fora da ordem de camada e do prune.
            // Snapshot só das subárvores sem dono: na construção
            // normal não há nenhuma e o custo é zero.
            SnapshotUnclaimedSubtrees(
                out List<Transform> unclaimedRoots,
                out HashSet<Transform> unclaimedTransformsBefore,
                out HashSet<Component> unclaimedComponentsBefore);
            // Snapshot de TODOS os transforms: sem ele, painel que
            // o Build cria fora da raiz/canvas (filho da cena, sob
            // outro canvas) é invisível p/ evidência/limpeza e
            // fica operável fora da guarda, duplicando no retry.
            // Só no passe de Build (nunca por frame); falhar o
            // snapshot não derruba o módulo, só volta ao
            // comportamento antigo neste passe.
            Dictionary<Transform, Transform> transformsBefore
                = SnapshotAllTransforms();
            try
            {
                var module = (IHudModule)Activator.CreateInstance(type);
                module.Build(m_SafeRoot);
                var newRoots = new List<Transform>();
                if (m_SafeRoot != null)
                    for (int i = 0; i < m_SafeRoot.childCount; i++)
                    {
                        Transform child = m_SafeRoot.GetChild(i);
                        if (!childrenBefore.Contains(child))
                            newRoots.Add(child);
                    }
                var evidence = new List<UnityEngine.Object>();
                foreach (Transform root in newRoots) evidence.Add(root);
                CollectNewChildren(m_CanvasGo, canvasChildrenBefore,
                    evidence);
                CollectNewComponents(
                    m_SafeRoot != null ? m_SafeRoot.gameObject : null,
                    rootComponentsBefore, evidence);
                CollectNewComponents(m_CanvasGo,
                    canvasComponentsBefore, evidence);
                // Nada novo na raiz/canvas, mas reparou a cópia sem
                // dono: ela vira a cópia registrada deste módulo
                // (evidência + ordem de camada), não recusa. Reuso
                // sem tocar em nada continua indistinguível de
                // recusa e segue no retry — repetir é seguro pelo
                // contrato, e a cópia já está de pé e operável.
                if (evidence.Count == 0)
                    ClaimRepairedUnclaimedRoots(unclaimedRoots,
                        unclaimedTransformsBefore,
                        unclaimedComponentsBefore, newRoots, evidence);
                // Descendentes novos dentro da casca viram
                // evidência também: painel filho reparentado p/
                // fora do canvas DEPOIS do Build escapava da
                // varredura da guarda e da limpeza da casca (só a
                // raiz direta era registrada) e seguia tocável
                // fora da guarda com o módulo "construído".
                CollectNewInsideRects(transformsBefore, evidence);
                // Resíduo de UI fora do canvas criado neste Build
                // sai já, tenha o módulo construído dentro ou não:
                // fora da guarda ele desenharia/receberia toque
                // atrás de menu/morte e duplicaria no retry.
                bool outsideResidueDestroyed
                    = DestroyNewOutsideUiResidue(transformsBefore);
                bool builtSomething = evidence.Count > 0;
                if (!builtSomething)
                {
                    // Não recuperou o órfão podado nem criou cópia:
                    // o órfão fora da guarda sai já (senão o retry
                    // seguinte, ao construir, duplicava com ele).
                    DestroyPrunedOrphans(type, null);
                    // Recusar não é lançar: sai da quarentena p/ o
                    // retry de recusa do Update poder chamá-lo.
                    m_ThrowFailedModules.Remove(type);
                    m_RefusedAttempts.TryGetValue(type, out int attempts);
                    m_RefusedAttempts[type] = attempts + 1;
                    if (attempts + 1 <= 30)
                    {
                        m_ModuleRetryScheduled = true;
                        m_NextModuleRetryAt =
                            Time.realtimeSinceStartup + 1f;
                    }
                    if (m_RefusedModuleLogged.Add(type))
                        Debug.LogWarning(
                            $"[HudMobile] Módulo {type.Name} recusou o Build sem criar nada; retry agendado.");
                    // Produtor do resíduo fora da guarda pode ter
                    // latch vivo ou religá-lo no OnDestroy:
                    // fail-closed, igual à casca duplicada.
                    if (outsideResidueDestroyed)
                        ResetBridgeInput(all: true);
                    return;
                }
                m_RefusedModuleLogged.Remove(type);
                m_RefusedAttempts.Remove(type);
                m_ThrowFailedModules.Remove(type);
                m_BuiltModules.Add(type);
                m_ModuleRoots[type] = newRoots;
                m_ModuleEvidence[type] = evidence;
                // Cópia nova de pé: órfão podado não recuperado é
                // duplicidade fora da guarda e sai na hora.
                DestroyPrunedOrphans(type, evidence);
                InsertModuleRootsInOrder(catalogIndex, newRoots, catalog);
                if (outsideResidueDestroyed)
                    ResetBridgeInput(all: true);
                Debug.Log($"[HudMobile] Módulo carregado: {type.Name}");
            }
            catch (Exception e)
            {
                // Quarentena até cena/Init/reativação/casca nova
                // (ver m_ThrowFailedModules).
                m_ThrowFailedModules.Add(type);
                Debug.LogError($"[HudMobile] Falha ao construir {type.Name}: {e}");
                CleanupFailedModule(childrenBefore, canvasChildrenBefore,
                    rootComponentsBefore, canvasComponentsBefore);
                // Resíduo DENTRO da cópia sem dono também sai:
                // deixá-lo fazia o retry reusar a cópia "completa"
                // sem criar nada e cair na recusa até o teto.
                CleanupUnclaimedResidue(unclaimedRoots,
                    unclaimedTransformsBefore,
                    unclaimedComponentsBefore);
                // Resíduo novo fora do canvas (filho da cena/outro
                // canvas) e aninhado dentro de módulo saudável
                // também sai: as limpezas acima só alcançam filhos
                // diretos da raiz/canvas e a cópia sem dono, então
                // o painel fora da guarda sobrevivia ao throw e
                // duplicava no retry.
                bool residueDestroyed
                    = DestroyNewUiResidue(transformsBefore);
                // Órfão podado não recuperado sai já: em quarentena
                // ele ficaria fora da guarda até a próxima cena.
                DestroyPrunedOrphans(type, null);
                if (residueDestroyed) ResetBridgeInput(all: true);
            }
        }

        private static HashSet<Transform> SnapshotChildren(Transform parent)
        {
            var children = new HashSet<Transform>();
            for (int i = 0; i < parent.childCount; i++)
                children.Add(parent.GetChild(i));
            return children;
        }

        // Todos os transforms vivos e o pai de cada um antes do
        // Build: o diff identifica o que o módulo criou (e onde
        // terminou), e o pai original permite resgatar objeto
        // pré-existente (painel do template, cópia sem dono) que
        // o módulo tenha reparentado p/ dentro do resíduo.
        private Dictionary<Transform, Transform> SnapshotAllTransforms()
        {
            try
            {
                var snapshot = new Dictionary<Transform, Transform>();
                foreach (Transform t in FindObjectsByType<Transform>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None))
                    if (t != null) snapshot[t] = t.parent;
                return snapshot;
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao fotografar transforms p/ limpeza de resíduo: {e}");
                return null;
            }
        }

        private void CollectNewInsideRects(
            Dictionary<Transform, Transform> before,
            List<UnityEngine.Object> evidence)
        {
            if (before == null) return;
            try
            {
                var seen = new HashSet<UnityEngine.Object>(evidence);
                foreach (RectTransform rt
                    in FindObjectsByType<RectTransform>(
                        FindObjectsInactive.Include,
                        FindObjectsSortMode.None))
                    if (rt != null && !before.ContainsKey(rt)
                        && IsInsideShell(rt) && seen.Add(rt))
                        evidence.Add(rt);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao coletar evidência do módulo: {e}");
            }
        }

        // Sucesso/recusa: só o resíduo de UI FORA da casca sai
        // (dentro é o módulo construído). Throw: todo resíduo de
        // UI novo sai, inclusive aninhado em módulo saudável.
        private bool DestroyNewOutsideUiResidue(
            Dictionary<Transform, Transform> before)
            => DestroyNewUiResidueCore(before, outsideOnly: true);

        private bool DestroyNewUiResidue(
            Dictionary<Transform, Transform> before)
            => DestroyNewUiResidueCore(before, outsideOnly: false);

        private bool DestroyNewUiResidueCore(
            Dictionary<Transform, Transform> before, bool outsideOnly)
        {
            if (before == null) return false;
            bool destroyed = false;
            try
            {
                var newTransforms = new HashSet<Transform>();
                var newRects = new List<RectTransform>();
                foreach (Transform t in FindObjectsByType<Transform>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None))
                {
                    if (t == null || before.ContainsKey(t)) continue;
                    newTransforms.Add(t);
                    if (t is RectTransform rt) newRects.Add(rt);
                }
                if (newRects.Count == 0) return false;
                HashSet<Transform> protectedRoots
                    = CollectProtectedRoots(null);
                var candidates = new List<Transform>();
                var candidateSet = new HashSet<Transform>();
                foreach (RectTransform rt in newRects)
                {
                    if (rt == null) continue;
                    // Ancestral novo mais externo: contêiner novo
                    // (filho da cena) morre junto com o painel,
                    // sem deixar objeto vazio acumulando no retry.
                    Transform top = rt;
                    while (top.parent != null
                        && newTransforms.Contains(top.parent))
                        top = top.parent;
                    if (!candidateSet.Add(top)) continue;
                    if (top == transform
                        || (m_CanvasGo != null
                            && top == m_CanvasGo.transform)
                        || (m_SafeRoot != null && top == m_SafeRoot)
                        || (m_OwnEventSystem != null
                            && top == m_OwnEventSystem.transform))
                        continue;
                    if (outsideOnly && IsInsideShell(top)) continue;
                    if (!HasUiResidue(top)) continue;
                    candidates.Add(top);
                }
                // Mais profundo primeiro: resíduo aninhado via
                // objeto pré-existente sai antes do resgate dele
                // devolver o pai original (com o resíduo dentro).
                candidates.Sort((a, b) =>
                    TransformDepth(b).CompareTo(TransformDepth(a)));
                foreach (Transform candidate in candidates)
                {
                    if (candidate == null) continue;
                    RescueVigenteShell(candidate);
                    if (ContainsVigenteOwned(candidate)) continue;
                    RescueShellAndProtected(candidate, protectedRoots);
                    if (candidate == null)
                    {
                        destroyed = true;
                        continue;
                    }
                    RescuePreExisting(candidate, before);
                    if (candidate == null)
                    {
                        destroyed = true;
                        continue;
                    }
                    if (ContainsShellOrProtected(
                            candidate, protectedRoots))
                        continue;
                    try
                    {
                        DestroyImmediate(candidate.gameObject);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError(
                            $"[HudMobile] Falha ao destruir resíduo de UI ({candidate.name}): {e}");
                        continue;
                    }
                    if (candidate != null) continue;
                    destroyed = true;
                    Debug.LogWarning(
                        "[HudMobile] Resíduo de UI fora do canvas destruído; HUD fica só na casca canônica.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao limpar resíduo de UI do Build: {e}");
            }
            return destroyed;
        }

        private static int TransformDepth(Transform t)
        {
            int depth = 0;
            for (Transform p = t != null ? t.parent : null;
                p != null; p = p.parent)
                depth++;
            return depth;
        }

        // UI de verdade ou nome de casca: objeto novo fora do
        // canvas sem nenhum dos dois (driver, câmera) não é
        // resíduo do bootstrap.
        private static bool HasUiResidue(Transform top)
        {
            foreach (Transform t in top
                .GetComponentsInChildren<Transform>(true))
                if (t != null && IsShellName(t.name)) return true;
            return top.GetComponentInChildren<Canvas>(true) != null
                || top.GetComponentInChildren<CanvasGroup>(true)
                    != null
                || top.GetComponentInChildren<Graphic>(true) != null
                || top.GetComponentInChildren<GraphicRaycaster>(true)
                    != null;
        }

        // Objeto pré-existente reparentado p/ dentro do resíduo
        // volta p/ o pai original antes da destruição: limpar o
        // resíduo não pode gutar painel do template nem cópia
        // sem dono que o módulo tenha movido p/ lá.
        private void RescuePreExisting(Transform doomed,
            Dictionary<Transform, Transform> before)
        {
            try
            {
                var descendants = new List<Transform>(
                    doomed.GetComponentsInChildren<Transform>(true));
                foreach (Transform t in descendants)
                {
                    if (t == null || t == doomed
                        || !before.TryGetValue(
                            t, out Transform originalParent))
                        continue;
                    // Só o pré-existente mais externo: o interno
                    // sobe junto, sem achatar a subárvore dele.
                    bool nested = false;
                    for (Transform p = t.parent;
                        p != null && p != doomed; p = p.parent)
                        if (before.ContainsKey(p))
                        {
                            nested = true;
                            break;
                        }
                    if (nested) continue;
                    // Pai original dentro do condenado (ele também
                    // foi movido p/ cá): o resgate dele, mais
                    // externo, leva este junto.
                    if (originalParent != null
                        && originalParent.IsChildOf(doomed))
                        continue;
                    t.SetParent(originalParent, false);
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao resgatar objeto pré-existente de resíduo ({doomed.name}): {e}");
            }
        }

        private void SnapshotUnclaimedSubtrees(
            out List<Transform> roots,
            out HashSet<Transform> transforms,
            out HashSet<Component> components)
        {
            roots = new List<Transform>();
            transforms = new HashSet<Transform>();
            components = new HashSet<Component>();
            HashSet<Transform> claimed = CollectProtectedRoots(null);
            if (m_SafeRoot != null)
                for (int i = 0; i < m_SafeRoot.childCount; i++)
                {
                    Transform child = m_SafeRoot.GetChild(i);
                    if (child != null && !claimed.Contains(child))
                        roots.Add(child);
                }
            if (m_CanvasGo != null)
            {
                Transform canvas = m_CanvasGo.transform;
                for (int i = 0; i < canvas.childCount; i++)
                {
                    Transform child = canvas.GetChild(i);
                    if (child != null && child != m_SafeRoot
                        && !claimed.Contains(child)
                        && !roots.Contains(child))
                        roots.Add(child);
                }
            }
            foreach (Transform root in roots)
            {
                foreach (Transform t in root
                    .GetComponentsInChildren<Transform>(true))
                    if (t != null) transforms.Add(t);
                foreach (Component c in root
                    .GetComponentsInChildren<Component>(true))
                    if (c != null) components.Add(c);
            }
        }

        private void ClaimRepairedUnclaimedRoots(
            List<Transform> unclaimedRoots,
            HashSet<Transform> transformsBefore,
            HashSet<Component> componentsBefore,
            List<Transform> newRoots,
            List<UnityEngine.Object> evidence)
        {
            foreach (Transform root in unclaimedRoots)
            {
                if (root == null) continue;
                bool underSafeRoot = m_SafeRoot != null
                    && root.parent == m_SafeRoot;
                bool underCanvas = m_CanvasGo != null
                    && root.parent == m_CanvasGo.transform;
                if (!underSafeRoot && !underCanvas) continue;
                bool changed = false;
                foreach (Transform t in root
                    .GetComponentsInChildren<Transform>(true))
                    if (t != null && !transformsBefore.Contains(t))
                    {
                        changed = true;
                        break;
                    }
                if (!changed)
                    foreach (Component c in root
                        .GetComponentsInChildren<Component>(true))
                        if (c != null
                            && !componentsBefore.Contains(c))
                        {
                            changed = true;
                            break;
                        }
                if (!changed) continue;
                evidence.Add(root);
                // Descendentes da cópia reivindicada também são
                // evidência: painel filho reparentado p/ fora do
                // canvas depois escapava da guarda/limpeza se só
                // a raiz fosse registrada.
                foreach (RectTransform descendant in root
                    .GetComponentsInChildren<RectTransform>(true))
                    if (descendant != null
                        && !evidence.Contains(descendant))
                        evidence.Add(descendant);
                if (underSafeRoot && !newRoots.Contains(root))
                    newRoots.Add(root);
            }
        }

        private void CleanupUnclaimedResidue(
            List<Transform> unclaimedRoots,
            HashSet<Transform> transformsBefore,
            HashSet<Component> componentsBefore)
        {
            if (unclaimedRoots.Count == 0) return;
            try
            {
                HashSet<Transform> protectedRoots
                    = CollectProtectedRoots(null);
                foreach (Transform root in unclaimedRoots)
                {
                    if (root == null) continue;
                    var residue = new List<Transform>();
                    foreach (Transform t in root
                        .GetComponentsInChildren<Transform>(true))
                        if (t != null && t != root
                            && !transformsBefore.Contains(t)
                            && !protectedRoots.Contains(t)
                            && t != m_SafeRoot
                            && (m_CanvasGo == null
                                || t != m_CanvasGo.transform)
                            && t != transform)
                            residue.Add(t);
                    // Módulo saudável reparentado p/ dentro do
                    // resíduo volta p/ a raiz segura antes de
                    // destruir — a limpeza não guta o vizinho.
                    if (m_SafeRoot != null)
                        foreach (Transform t in root
                            .GetComponentsInChildren<Transform>(true))
                        {
                            if (t == null
                                || !protectedRoots.Contains(t)
                                || t.parent == m_SafeRoot)
                                continue;
                            bool insideResidue = false;
                            for (Transform p = t.parent;
                                p != null && p != root; p = p.parent)
                                if (residue.Contains(p))
                                {
                                    insideResidue = true;
                                    break;
                                }
                            if (insideResidue
                                && !m_SafeRoot.IsChildOf(t))
                                t.SetParent(m_SafeRoot, false);
                        }
                    foreach (Transform t in residue)
                    {
                        if (t == null) continue;
                        // Só o resíduo mais externo: o interno morre
                        // junto com o ancestral.
                        bool nested = false;
                        for (Transform p = t.parent;
                            p != null && p != root; p = p.parent)
                            if (residue.Contains(p))
                            {
                                nested = true;
                                break;
                            }
                        if (!nested) DestroyImmediate(t.gameObject);
                    }
                    if (root == null) continue;
                    foreach (Component c in root
                        .GetComponentsInChildren<Component>(true))
                    {
                        if (c == null || c is Transform
                            || componentsBefore.Contains(c))
                            continue;
                        try { DestroyImmediate(c); }
                        catch (Exception e)
                        {
                            Debug.LogError(
                                $"[HudMobile] Falha ao remover componente residual {c.GetType().Name}: {e}");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao limpar resíduo em cópia sem dono: {e}");
            }
        }

        private static void CollectNewChildren(GameObject parent,
            HashSet<Transform> before,
            List<UnityEngine.Object> evidence)
        {
            if (parent == null) return;
            Transform t = parent.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform child = t.GetChild(i);
                // Só filho NOVO: a casca pré-existente (raiz segura)
                // está no snapshot e nunca vira evidência de módulo
                // (ela sobreviveria ao módulo).
                if (child != null && !before.Contains(child))
                    evidence.Add(child);
            }
        }

        private static void CollectNewComponents(GameObject go,
            HashSet<Component> before,
            List<UnityEngine.Object> evidence)
        {
            if (go == null) return;
            foreach (Component c in go.GetComponents<Component>())
                if (c != null && !before.Contains(c)) evidence.Add(c);
        }

        // Módulo recuperado depois dos vizinhos (retry/recusa/
        // catálogo que completou) nasce no fim da raiz, por cima de
        // camadas que deviam cobri-lo. Insere os filhos dele logo
        // após os filhos dos módulos anteriores no catálogo, sem
        // mexer na ordem relativa dos que já estavam (quem se
        // rebaixa sozinho todo frame, ex.: área de câmera no fundo,
        // continua dono da própria posição). Só age na recuperação
        // fora de ordem (já existe módulo posterior construído): na
        // construção inicial em ordem não mexe em nada, inclusive
        // no rebaixamento que o próprio módulo fez no Build.
        private void InsertModuleRootsInOrder(int catalogIndex,
            List<Transform> newRoots,
            List<KeyValuePair<Type, int>> catalog)
        {
            if (m_SafeRoot == null || newRoots.Count == 0) return;
            // Faixa ocupada pelos módulos ANTERIORES já construídos
            // (filhos diretos): o alvo é logo depois dela, não a
            // CONTAGEM de raízes anteriores — contagem só coincide
            // com índice se elas ocuparem 0..n-1, e não ocupam: a
            // área de câmera (ordem 80) é invariante no índice 0,
            // na frente de todos os anteriores de quem se recupera.
            int earlierMinIndex = int.MaxValue;
            int earlierMaxIndex = -1;
            for (int i = 0; i < catalogIndex
                && i < catalog.Count; i++)
            {
                if (!m_ModuleRoots.TryGetValue(
                        catalog[i].Key, out List<Transform> roots))
                    continue;
                foreach (Transform root in roots)
                {
                    if (root == null || root.parent != m_SafeRoot)
                        continue;
                    int index = root.GetSiblingIndex();
                    earlierMinIndex = Math.Min(earlierMinIndex, index);
                    earlierMaxIndex = Math.Max(earlierMaxIndex, index);
                }
            }
            // Primeiro índice ocupado por módulo POSTERIOR já
            // construído NA REGIÃO NORMAL de camadas: posterior
            // auto-rebaixado p/ a frente de todos os anteriores
            // (área de câmera no índice 0, invariante dela) é fundo
            // de propósito e NÃO capa a inserção — capar por ele
            // jogava todo módulo recuperado de ordem < 80 p/ o
            // índice 0, e o rebaixamento da câmera no frame
            // seguinte o deixava no índice 1, ABAIXO de todos os
            // módulos anteriores (botões sob joystick/mochila).
            // Raiz nova já antes do primeiro posterior normal está
            // em ordem (inclusive auto-rebaixada no próprio Build,
            // ex.: a própria câmera se recuperando — mover p/ o
            // alvo desfazia o rebaixamento e ela cobria os botões
            // até o próximo frame dela). Sem posterior normal como
            // filho direto, nada a corrigir: a raiz nova nasceu no
            // fim, acima dos anteriores, ou se rebaixou sozinha.
            int backgroundThreshold = earlierMaxIndex < 0
                ? -1 : earlierMinIndex;
            int firstLaterIndex = int.MaxValue;
            for (int i = catalogIndex + 1; i < catalog.Count; i++)
            {
                if (!m_ModuleRoots.TryGetValue(
                        catalog[i].Key, out List<Transform> roots))
                    continue;
                foreach (Transform root in roots)
                    if (root != null && root.parent == m_SafeRoot)
                    {
                        int index = root.GetSiblingIndex();
                        if (index > backgroundThreshold)
                            firstLaterIndex = Math.Min(
                                firstLaterIndex, index);
                    }
            }
            if (firstLaterIndex == int.MaxValue) return;
            // Logo depois do último anterior, mas nunca por cima do
            // primeiro posterior normal (hierarquia embaralhada por
            // fora, ex.: mochila aberta erguida p/ o fim: o teto é
            // ficar antes do posterior, abaixo do painel erguido).
            int target = Math.Min(
                earlierMaxIndex + 1, firstLaterIndex);
            foreach (Transform root in newRoots)
            {
                if (root == null || root.parent != m_SafeRoot) continue;
                if (root.GetSiblingIndex() < firstLaterIndex)
                    continue;
                if (root.GetSiblingIndex() != target)
                    root.SetSiblingIndex(target);
                target++;
                firstLaterIndex++;
            }
        }

        private void CleanupFailedModule(HashSet<Transform> childrenBefore,
            HashSet<Transform> canvasChildrenBefore,
            HashSet<Component> rootComponentsBefore,
            HashSet<Component> canvasComponentsBefore)
        {
            try
            {
                // Raízes/evidência de módulos já construídos também
                // são resgatáveis, não só filhos diretos do snapshot:
                // módulo que reparentou um neto saudável p/ dentro do
                // resíduo não pode gutar o vizinho ao lançar (a
                // evidência dele seguiria viva e nada reconstruiria).
                HashSet<Transform> protectedRoots
                    = CollectProtectedRoots(null);
                if (m_SafeRoot != null)
                {
                    CleanupAddedChildren(m_SafeRoot, childrenBefore,
                        protectedRoots);
                    DestroyAddedComponents(m_SafeRoot.gameObject,
                        rootComponentsBefore);
                }
                if (m_CanvasGo != null)
                {
                    // Filho pendurado direto no canvas (fora da área
                    // segura) também é resíduo: antes só os
                    // componentes do canvas eram limpos e o elemento
                    // sobrevivia desenhável, duplicando no retry.
                    CleanupAddedChildren(m_CanvasGo.transform,
                        canvasChildrenBefore, protectedRoots);
                    DestroyAddedComponents(m_CanvasGo, canvasComponentsBefore);
                }
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao limpar resíduo de módulo: {e}");
            }
        }

        private void CleanupAddedChildren(Transform parent,
            HashSet<Transform> childrenBefore,
            HashSet<Transform> protectedRoots)
        {
            // Coleta antes de destruir (destruir muda a lista).
            var added = new List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (!childrenBefore.Contains(child)) added.Add(child);
            }
            foreach (var child in added)
            {
                if (child == null) continue;
                // Resgata filho pré-existente que o módulo tenha
                // reparentado para dentro do resíduo (inclusive a
                // própria raiz segura dentro de um resíduo do
                // canvas): destruir o resíduo não pode levar um
                // módulo saudável junto.
                var descendants =
                    child.GetComponentsInChildren<Transform>(true);
                foreach (var d in descendants)
                {
                    if (d == null || d == child
                        || (!childrenBefore.Contains(d)
                            && !protectedRoots.Contains(d)))
                        continue;
                    // Só o resgatável mais externo: o interno já
                    // sobe junto com o ancestral, sem achatar a
                    // subárvore do módulo saudável.
                    bool nested = false;
                    for (Transform p = d.parent;
                        p != null && p != child; p = p.parent)
                        if (childrenBefore.Contains(p)
                            || protectedRoots.Contains(p))
                        {
                            nested = true;
                            break;
                        }
                    if (nested) continue;
                    // Resíduo no canvas: raiz de módulo volta p/ a
                    // área segura, não p/ o canvas cru; a própria
                    // raiz segura volta p/ o canvas (parent).
                    Transform rescueParent = parent;
                    if (m_SafeRoot != null && d != m_SafeRoot
                        && parent != m_SafeRoot
                        && !m_SafeRoot.IsChildOf(child))
                        rescueParent = m_SafeRoot;
                    d.SetParent(rescueParent, false);
                }
                // Imediato: Destroy adiado deixaria o resíduo
                // desenhável/tocável por um frame e com nome
                // duplicado p/ quem busca por nome no Build
                // do módulo seguinte.
                DestroyImmediate(child.gameObject);
            }
        }

        private static void DestroyAddedComponents(GameObject go,
            HashSet<Component> before)
        {
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null || before.Contains(c)) continue;
                try { DestroyImmediate(c); }
                catch (Exception e)
                {
                    Debug.LogError(
                        $"[HudMobile] Falha ao remover componente residual {c.GetType().Name}: {e}");
                }
            }
        }

        /// <summary>
        /// Garante um EventSystem que leia TOQUE. O projeto é InputSystem-only
        /// (activeInputHandler: 1), então StandaloneInputModule não recebe toque;
        /// é preciso InputSystemUIInputModule (que assume as ações padrão no
        /// OnEnable quando criado por código). As cenas de gameplay do template
        /// (Shooter/Core/Platformer) já têm EventSystem + InputSystemUIInputModule;
        /// este método cobre cenas sem EventSystem e corrige um eventual
        /// StandaloneInputModule herdado, sem editar cena nenhuma.
        /// </summary>
        private void EnsureEventSystem()
        {
            if (m_IsDuplicate || m_Destroying || IsStaleInstance)
                return;
            // Contido: sem EventSystem o HUD desenha mas não recebe
            // toque — ruim, mas não pode impedir os módulos de
            // construir nem a guarda de menu de aplicar.
            try
            {
                // Próprio reparentado p/ fora do bootstrap morreria
                // no unload da cena ou escaparia do ciclo de vida:
                // volta p/ cá antes de qualquer decisão.
                if (m_OwnEventSystem != null
                    && m_OwnEventSystem.transform.parent != transform)
                    m_OwnEventSystem.transform.SetParent(transform, false);

                EventSystem[] all = FindObjectsByType<EventSystem>(
                    FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                // Canônico estável entre chamadas (a ordem da busca
                // não é garantida; trocar de canônico a cada checagem
                // ligaria/desligaria duplicados em alternância).
                EventSystem canonical = null;
                if (m_CanonicalEventSystem != null
                    && (m_OwnEventSystem == null
                        || m_CanonicalEventSystem.gameObject
                            != m_OwnEventSystem))
                {
                    foreach (EventSystem es in all)
                        if (es == m_CanonicalEventSystem)
                        {
                            canonical = es;
                            break;
                        }
                }
                if (canonical == null)
                    foreach (EventSystem es in all)
                        if (es != null && (m_OwnEventSystem == null
                            || es.gameObject != m_OwnEventSystem))
                        {
                            canonical = es;
                            break;
                        }

                if (canonical != null)
                {
                    m_CanonicalEventSystem = canonical;
                    // Cena tem EventSystem próprio: o do bootstrap
                    // (criado numa cena anterior sem um) sai na hora
                    // — dois vivos disputam EventSystem.current e o
                    // toque pode ir p/ o módulo errado. Se o da cena
                    // morrer/unload, a próxima checagem recria o
                    // próprio. Duplicado de cena não é destruído
                    // (objeto da cena), só desligado: um só pode ser
                    // o current de qualquer forma.
                    if (m_OwnEventSystem != null)
                    {
                        DestroyImmediate(m_OwnEventSystem);
                        m_OwnEventSystem = null;
                    }
                    foreach (EventSystem es in all)
                        if (es != null && es != canonical && es.enabled)
                            es.enabled = false;
                }
                else
                {
                    m_CanonicalEventSystem = null;
                    if (m_OwnEventSystem == null)
                    {
                        m_OwnEventSystem = new GameObject(
                            "HudMobileEventSystem",
                            typeof(EventSystem),
                            typeof(InputSystemUIInputModule));
                        m_OwnEventSystem.transform.SetParent(
                            transform, false);
                    }
                    if (!m_OwnEventSystem.activeSelf)
                        m_OwnEventSystem.SetActive(true);
                    canonical = m_OwnEventSystem
                        .GetComponent<EventSystem>()
                        ?? m_OwnEventSystem.AddComponent<EventSystem>();
                    // Segundo EventSystem no MESMO objeto próprio
                    // escapava da busca acima (o objeto inteiro é
                    // excluído dela) e disputava o current/toque
                    // p/ sempre: o objeto é do bootstrap, o extra sai.
                    foreach (EventSystem extra in m_OwnEventSystem
                        .GetComponents<EventSystem>())
                        if (extra != null && extra != canonical)
                            DestroyImmediate(extra);
                }

                if (!canonical.enabled) canonical.enabled = true;
                // Um módulo de toque só, ligado: duplicado processa
                // o mesmo toque duas vezes; desligado deixa o HUD
                // desenhado mas surdo. Standalone herdado continua
                // desligado (não lê toque neste projeto).
                InputSystemUIInputModule[] modules = canonical
                    .GetComponents<InputSystemUIInputModule>();
                if (modules.Length == 0)
                {
                    canonical.gameObject
                        .AddComponent<InputSystemUIInputModule>();
                    Debug.Log("[HudMobile] EventSystem sem InputSystemUIInputModule: módulo de toque adicionado.");
                }
                else
                {
                    if (!modules[0].enabled) modules[0].enabled = true;
                    for (int i = 1; i < modules.Length; i++)
                        if (modules[i] != null)
                            DestroyImmediate(modules[i]);
                }
                foreach (StandaloneInputModule standalone in canonical
                    .GetComponents<StandaloneInputModule>())
                    if (standalone != null && standalone.enabled)
                        standalone.enabled = false;
            }
            catch (Exception e)
            {
                Debug.LogError($"[HudMobile] Falha ao garantir EventSystem: {e}");
            }
        }

        // Contido na borda: exceção aqui abortaria os handlers
        // seguintes dos produtores no mesmo dispatch do SceneManager
        // (ForceRelease deles) e, vindo do finally do BuildCanvas,
        // o reset final do passe. Fail-closed no catch: guarda
        // inerte + ResetAll, nunca latch da cena anterior vivo.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                OnSceneLoadedCore(scene, mode);
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha no handler de troca de cena; HUD inerte e input resetado: {e}");
                SetGuardInert();
                ResetBridgeInput(all: true);
            }
        }

        private void OnSceneLoadedCore(Scene scene, LoadSceneMode mode)
        {
            // Teardown em curso (load disparado por OnDestroy de
            // módulo/companheiro): reconstruir aqui ressuscitava
            // casca órfã sem watchdog. O substituto (promoção/
            // Start/Init) inicializa já na cena nova, com reset.
            if (m_IsDuplicate || m_Destroying || IsStaleInstance)
                return;
            // Load síncrono dentro do Build de um módulo: adiar o
            // handler inteiro p/ o fim do passe (ver
            // m_SceneLoadPending) — nada de catálogo zerado sob o
            // loop nem ResetAll antes de módulo construir.
            if (m_Building)
            {
                m_SceneLoadPending = true;
                return;
            }
            // sceneLoaded dispara mesmo com o componente desligado/
            // GameObject inativo (assinatura é do SceneManager, não
            // do ciclo de vida): construir companheiros/módulos/
            // EventSystem aqui ressuscitava o HUD sem watchdog de
            // menu/morte até religar. Adia p/ a reativação
            // (OnEnable -> EnsureInitialized reconstrói e reseta),
            // preservando as promessas desta troca de cena: teto de
            // recusa zerado, redescoberta de catálogo pendente e
            // latch da cena anterior morto já (sem watchdog, ele
            // não pode esperar religar).
            if (!enabled || !gameObject.activeInHierarchy)
            {
                m_RefusedAttempts.Clear();
                m_RefusedModuleLogged.Clear();
                if (m_CatalogIncomplete
                    || AppDomain.CurrentDomain.GetAssemblies().Length
                        != m_CatalogAssemblyCount)
                    m_CatalogRediscoveryPending = true;
                SetGuardInert();
                ResetBridgeInput(all: true);
                return;
            }
            // Cena nova zera teto de recusa e quarentena de quem
            // lançou: é o retry prometido aos dois.
            m_RefusedAttempts.Clear();
            m_RefusedModuleLogged.Clear();
            EnsureEventSystem();
            EnsureCompanions();
            // Sanduíche de reset da troca de cena, primeira metade:
            // latch da cena anterior morre ANTES de qualquer módulo
            // construir/ler estado (companheiros já de pé, o
            // integrador recebe a saída do ADS); a metade final,
            // depois do Build/guarda, tem a última palavra sobre o
            // que um Build ou produtor tenha religado no meio.
            ResetBridgeInput(all: true);
            // Catálogo parcial não é definitivo, e assembly carregada
            // depois da descoberta pode trazer módulo novo:
            // redescobre no Build abaixo (uma vez por cena, nunca por
            // frame) e ele constrói só os módulos que faltavam — os
            // já construídos continuam registrados e não duplicam.
            // Só marca a pendência: zerar o catálogo aqui desligaria
            // o prune de módulo morto deste mesmo passe.
            if (m_CatalogIncomplete
                || AppDomain.CurrentDomain.GetAssemblies().Length
                    != m_CatalogAssemblyCount)
                m_CatalogRediscoveryPending = true;
            // Completa o que tiver falhado antes (módulo, canvas,
            // grupo): idempotente, sem custo quando está tudo de pé.
            BuildCanvas(retryThrowFailed: true);
            // A troca de cena pode vir junto de rotação/resize: a raiz
            // já acerta a safe area aqui, sem esperar o próximo Update
            // (cuja ordem vs. os Updates dos módulos não é garantida).
            ApplySafeArea();
            RefreshVisibility();
            // Troca de cena = ResetAll da ponte (semântica do
            // HudInputBridge: renasce/entrar em pé, parado, sem
            // atirar/mirar/correr e sem look/posse presos da cena
            // anterior; SelectedSlot é preservado pela ponte). Os
            // produtores já soltam os gestos neste mesmo evento
            // (ForceRelease/Release), mas os LATCHES (correr/agachar)
            // e o delta/posse do giro só zeram aqui — sem isto,
            // agachar e correr atravessavam a troca de cena. Vale
            // também p/ load aditivo, igual ao ForceRelease dos
            // produtores. DEPOIS do RefreshVisibility: se o reset da
            // mira lançar (assinante), a guarda de menu/safe area
            // desta cena já foi aplicada; o helper ainda assim
            // completa o reset da ponte.
            ResetBridgeInput(all: true);
        }

        private void Update()
        {
            // Duplicado ligado só p/ isto: promover se a vaga
            // abriu, destruir-se se o vigente segue vivo (depois
            // do frame de carência). Nada mais roda p/ ele.
            if (m_IsDuplicate)
            {
                DecideDuplicate();
                return;
            }
            if (m_Destroying || IsStaleInstance)
                return;
            // Não é o vigente mas a vaga está livre (vigente morreu
            // e esta instância — stale ou nunca inicializada —
            // ficou): reivindica com o sanduíche completo em vez
            // de construir HUD sem assinatura de cena nem reset,
            // que era o que o corpo abaixo fazia sozinho. Catálogo
            // parcial/assembly nova durante o período stale também
            // redescobre, como numa troca de cena perdida.
            if (s_Instance != this)
            {
                if (m_CatalogIncomplete
                    || AppDomain.CurrentDomain.GetAssemblies().Length
                        != m_CatalogAssemblyCount)
                    m_CatalogRediscoveryPending = true;
                EnsureCompanions();
                ResetBridgeInput(all: true);
                EnsureInitialized();
                return;
            }
            // Recuperação estrutural: canvas/raiz/grupo destruídos ou
            // reparentados p/ fora do bootstrap (ou descoberta que
            // nunca completou) não podem deixar o HUD morto/unguarded
            // até a próxima troca de cena. Retry com respiro de 1 s
            // (realtime: vale com o jogo pausado) p/ falha persistente
            // não virar tentativa+log todo frame. Módulo pendente NÃO
            // entra aqui: um que lança sempre viraria rebuild
            // parcial+log a cada segundo; ele só tenta de novo na
            // troca de cena (OnSceneLoaded). Exceção: recusa
            // transitória sem lançar (m_ModuleRetryScheduled) tenta
            // de novo aqui com o mesmo respiro — a transição que a
            // causou acaba em segundos, não na próxima cena.
            if ((!CanvasShellIntact() || m_ModuleTypes == null)
                && Time.realtimeSinceStartup >= m_NextBuildRetryAt)
            {
                m_NextBuildRetryAt = Time.realtimeSinceStartup + 1f;
                BuildCanvas();
            }
            else if (m_ModuleRetryScheduled
                && Time.realtimeSinceStartup >= m_NextModuleRetryAt)
            {
                m_ModuleRetryScheduled = false;
                BuildCanvas();
            }
            // Companheiro destruído no meio da cena (integrador de
            // mira/hip/recarga) volta com o mesmo respiro, sem
            // esperar a troca de cena; presente, é só GetComponent.
            if (Time.realtimeSinceStartup >= m_NextCompanionCheckAt)
            {
                m_NextCompanionCheckAt = Time.realtimeSinceStartup + 1f;
                // EventSystem da cena destruído no meio dela deixaria
                // o HUD desenhado mas surdo a toque até a troca de
                // cena; no mesmo respiro ele volta (presente e com o
                // módulo de toque é só uma busca, sem escrita).
                EnsureEventSystem();
                EnsureCompanions();
                // Componente da casca removido/desabilitado no meio
                // da cena (Canvas/Scaler/Raycaster/grupo) com os
                // objetos vivos: CanvasShellIntact não vê, e sem
                // isto o HUD ficava morto/surdo/sem guarda até a
                // troca de cena. Reassert só escreve na divergência
                // e só com a casca no lugar (órfã não é religada).
                if (CanvasShellIntact()) ReassertCanvasShell();
                // Painel criado em runtime (abrir mochila/
                // personalização) não nasceu no Build e não é
                // evidência: se depois ele for reparentado p/
                // fora do canvas, escapava da guarda/limpeza.
                // Registrar os descendentes atuais das raízes no
                // mesmo respiro fecha a janela em 1 s.
                if (CanvasShellIntact())
                    RefreshModuleEvidenceDescendants();
                // Módulo que perdeu a subárvore no meio da cena
                // (casca intacta) volta no mesmo respiro, sem
                // esperar troca de cena nem os pendentes: quem
                // lançou está em quarentena e este passe não o
                // acorda, e recusa tem teto próprio. Presente, é só
                // conferir a evidência (sem alocação). BuildCanvas
                // poda e reconstrói só o que morreu, companheiros
                // antes.
                if (CanvasShellIntact() && m_ModuleTypes != null
                    && HasDeadModule())
                    BuildCanvas();
                // Grupo que escapa da raiz (raycaster próprio ou
                // ignoreParentGroups) nascido/ligado DEPOIS da
                // transição de menu/morte não foi varrido: a varredura
                // só roda na transição. Revarre no respiro de 1 s,
                // mas só na direção restritiva (inoperável/invisível)
                // p/ não brigar com fade legítimo de painel em
                // Playing; o RefreshVisibility do fim deste Update
                // faz a varredura ao ver m_GuardApplied falso.
                if (CanvasShellIntact() && m_GuardApplied
                    && (!m_LastOperable || m_LastAlpha < 1f))
                    m_GuardApplied = false;
            }
            // Visibilidade do HUD é só alpha do grupo (menu/morte):
            // canvas/raiz desativados por fora são sempre acidente,
            // nunca estado legítimo — religa no frame, sem esperar
            // cena/retry (2 comparações, sem alocação).
            if (m_CanvasGo != null && !m_CanvasGo.activeSelf)
                m_CanvasGo.SetActive(true);
            if (m_SafeRoot != null && !m_SafeRoot.gameObject.activeSelf)
                m_SafeRoot.gameObject.SetActive(true);
            ApplySafeArea();
            RefreshVisibility();
        }

        // Segunda passada da guarda no fim do frame: a ordem dos
        // Update não é garantida, então um latch escrito DEPOIS do
        // Update do bootstrap neste frame (produtor que ainda viu o
        // dedo abaixado no frame da morte — morte não tem evento
        // como o menu — ou toque atrás do menu recém-aberto) seria
        // lido pelo template no frame seguinte antes de qualquer
        // reset. RefreshVisibility é idempotente e só escreve na
        // transição; vivo e em Playing não reseta nem escreve nada
        // (só relê os predicados), então o toque legítimo e o ADS/
        // hip em curso atravessam o LateUpdate intactos.
        private void LateUpdate()
        {
            if (m_IsDuplicate || m_Destroying || IsStaleInstance)
                return;
            RefreshVisibility();
        }

        // PERFORMANCE: escrever anchorMin/anchorMax/offset da RAIZ do HUD
        // todo frame suja o RectTransform pai de todos os módulos e força
        // rebuild do Canvas inteiro (malha de todos os gráficos) a cada
        // frame, mesmo parado. Só escreve quando a safe area/resolução
        // realmente muda (rotação, dobra, split-screen).
        private Rect m_LastSafeArea;
        private int m_LastScreenWidth;
        private int m_LastScreenHeight;
        private bool m_SafeAreaApplied;
        private Vector2 m_ExpectedAnchorMin;
        private Vector2 m_ExpectedAnchorMax = Vector2.one;

        private void ApplySafeArea()
        {
            if (m_SafeRoot == null || Screen.width == 0 || Screen.height == 0) return;
            Rect sa = Screen.safeArea;
            if (m_SafeAreaApplied && sa == m_LastSafeArea
                && Screen.width == m_LastScreenWidth
                && Screen.height == m_LastScreenHeight)
            {
                // Safe area não mudou, mas a raiz é do bootstrap: se
                // algo moveu as âncoras dela por fora, corrige sem
                // esperar rotação/resize. Só compara (4 vetores) e
                // escreve na divergência — sem sujar o canvas parado.
                WriteSafeAnchors(m_ExpectedAnchorMin, m_ExpectedAnchorMax);
                return;
            }
            m_SafeAreaApplied = true;
            m_LastSafeArea = sa;
            m_LastScreenWidth = Screen.width;
            m_LastScreenHeight = Screen.height;
            // Clamp 0..1 e fallback p/ tela cheia se a safe area vier
            // degenerada/fora da tela (alguns aparelhos/foldables
            // reportam retângulo vazio ou deslocado): âncora invertida
            // ou raiz colapsada quebraria o clamp/posicionamento de
            // todos os módulos; tela cheia é o comportamento antigo.
            // O cache guarda o valor CRU, então quando a safe area
            // voltar a ser válida a raiz reaplica sozinha.
            Vector2 anchorMin = Vector2.zero;
            Vector2 anchorMax = Vector2.one;
            if (sa.width > 0f && sa.height > 0f)
            {
                anchorMin = new Vector2(
                    Mathf.Clamp01(sa.xMin / Screen.width),
                    Mathf.Clamp01(sa.yMin / Screen.height));
                anchorMax = new Vector2(
                    Mathf.Clamp01(sa.xMax / Screen.width),
                    Mathf.Clamp01(sa.yMax / Screen.height));
                if (anchorMax.x <= anchorMin.x
                    || anchorMax.y <= anchorMin.y)
                {
                    anchorMin = Vector2.zero;
                    anchorMax = Vector2.one;
                }
            }
            m_ExpectedAnchorMin = anchorMin;
            m_ExpectedAnchorMax = anchorMax;
            WriteSafeAnchors(anchorMin, anchorMax);
        }

        private void WriteSafeAnchors(Vector2 anchorMin, Vector2 anchorMax)
        {
            if (m_SafeRoot.anchorMin != anchorMin)
                m_SafeRoot.anchorMin = anchorMin;
            if (m_SafeRoot.anchorMax != anchorMax)
                m_SafeRoot.anchorMax = anchorMax;
            if (m_SafeRoot.offsetMin != Vector2.zero)
                m_SafeRoot.offsetMin = Vector2.zero;
            if (m_SafeRoot.offsetMax != Vector2.zero)
                m_SafeRoot.offsetMax = Vector2.zero;
        }

        // GUARDA DE MENU/MORTE (bug B2): com o menu de sessão/pause
        // aberto (GameManager.MenuState != Playing, ou seja,
        // IsGameplayInputAllowed falso) ou o jogador local morto/
        // ausente, o HUD continua DESENHADO atrás do menu/tela de
        // morte (alpha segue só o jogador local, como antes), mas
        // nenhum botão/painel dele é operável: blocksRaycasts e
        // interactable do grupo RAIZ desligam juntos. É a guarda
        // central dos elementos sem guarda própria de PointerDown —
        // Buttons uGUI de arma/recarga, slots, mochila, engrenagem e
        // os painéis abertos (mochila/personalização) — enquanto
        // joystick/câmera/ação/mira mantêm as guardas próprias deles
        // (mesmo predicado). Nenhum CanvasGroup do HUD usa
        // ignoreParentGroups, então o grupo raiz alcança todos; os
        // grupos de opacidade por elemento espelham a raiz por frame.
        // Única rota de escape: Canvas aninhado com GraphicRaycaster
        // próprio (camada do painel de personalização) — o raycast
        // dele não passa pelo grupo raiz, e o espelho dela só roda no
        // LateUpdate, deixando o resto do frame da abertura do menu
        // tocável atrás dele. Por isso, na TRANSIÇÃO de alpha/operável
        // o RefreshVisibility força alpha/interactable/blocksRaycasts
        // nesses grupos na hora (SweepNestedRaycasterGroups); o
        // espelho por frame continua reconciliando depois, com os
        // mesmos valores. Grupos sem raycaster próprio nunca são
        // tocados aqui (ex.: overlay de morte/hitmarker, desligados
        // de propósito, não são religados ao fechar o menu), e o
        // canvas da tela de loading nem é descendente deste — o toque
        // de falha dele no menu continua funcionando.
        //
        // Não quebra abertura/fechamento nem customização:
        // - abrir/fechar o menu é Esc/UI Toolkit do template, nunca
        //   um toque no HUD, então desligar o raycast do HUD não
        //   prende o menu aberto nem impede reabri-lo;
        // - mochila e personalização abrem em Playing
        //   (IsGameplayInputAllowed verdadeiro): operáveis como
        //   antes. Se o menu abrir com um painel aberto, ele fica
        //   inerte atrás do menu e volta operável ao fechar, sem
        //   perder estado (ninguém fecha painel por causa daqui);
        // - sem GameManager na cena, IsGameplayInputAllowed é
        //   verdadeiro e nada muda;
        // - toque em curso ao abrir o menu: os watchdogs que já leem
        //   interactable/blocksRaycasts do grupo (joystick, botões de
        //   ação, câmera, mira) soltam e esquecem o dedo, igual ao
        //   sumiço do HUD sem jogador local — fechar o menu com o
        //   dedo ainda abaixado não retoma gesto nenhum.
        //
        // Sem throttle: o poll de 0,25 s deixaria uma janela tocável
        // atrás do menu recém-aberto (e HUD morto ao fechar). Poll
        // por frame é barato (Exists/IsGameplayInputAllowed já são
        // lidos todo frame por vários módulos) e só ESCREVE na
        // transição, campo a campo (escrever em CanvasGroup suja o
        // canvas; abrir o menu não pode sujar o alpha à toa). Além
        // do poll, MenuStateChanged aplica a guarda no ato da troca
        // de estado, antes de qualquer processamento de toque do
        // mesmo frame, sem depender da ordem dos Update.
        private GameManager m_SubscribedGameManager;
        private bool m_GuardApplied;
        private bool m_LastOperable;
        private float m_LastAlpha;

        private bool m_GuardErrorLogged;
        private bool m_MenuSubErrorLogged;

        private void RefreshVisibility()
        {
            if (m_IsDuplicate || m_Destroying || IsStaleInstance)
                return;
            // Sem grupo (canvas destruído, retry de rebuild pendente)
            // a guarda visual não tem onde escrever, mas assinatura
            // de menu e reset em nível da ponte NÃO podem parar junto:
            // é justamente com o HUD quebrado que um latch de
            // atirar/correr/mirar ficaria sem ninguém p/ soltar atrás
            // do menu ou durante a morte. Por isso nada de return
            // antecipado aqui — só as escritas no grupo são puladas.
            // A raiz não pode escapar de ancestrais nem ser desligada
            // por fora: ignoreParentGroups nela não muda a guarda dos
            // filhos (quem escaparia são grupos filhos), mas manter o
            // invariante evita surpresa se um pai futuro ganhar grupo.
            if (m_Group != null && m_Group.ignoreParentGroups)
                m_Group.ignoreParentGroups = false;
            // Grupo desabilitado ignora alpha/blocksRaycasts/
            // interactable escritos abaixo: HUD tocável atrás do
            // menu e visível sem jogador. Religa no frame (e no
            // evento de menu), sem esperar o passe de 1 s.
            if (m_Group != null && !m_Group.enabled)
                m_Group.enabled = true;
            EnsureMenuSubscription();
            bool operable;
            float alpha;
            bool predicatesOk = true;
            // Snapshot único de menu E morte, lido ANTES de
            // escrever no grupo: lidos em dois blocos, o segundo
            // lançando (ou mudando entre as leituras) deixava o
            // grupo já escrito operável com morte/menu desconhecido
            // — fail-open justamente no caminho fail-closed.
            bool deadOrAbsent = true;
            bool menuAllowed = false;
            try
            {
                bool hasLocalPlayer = HudLocalPlayer.Exists;
                deadOrAbsent
                    = ActionButtonsStateGuard.LocalPlayerDeadOrAbsent;
                menuAllowed = GameManager.IsGameplayInputAllowed;
                // Desligado/inativo não tem watchdog de menu/morte:
                // operável só com o bootstrap de pé (o handler de
                // menu continua chamando isto com ele desligado e
                // não pode religar o raycast que o OnDisable
                // desligou). Morto presente também inerta: sem isto
                // os Buttons sem guarda própria de morte (arma/
                // recarga, mochila, engrenagem) seguiam tocáveis
                // atrás da tela de morte — trocar de arma/recarregar/
                // abrir painel morto — enquanto produtores e o
                // ResetAll em nível já tratavam a morte como input
                // morto; o respawn religa na transição, sem perder
                // estado de painel (igual ao menu). Alpha segue só
                // o jogador local (morto continua desenhado).
                operable = hasLocalPlayer && !deadOrAbsent
                    && menuAllowed
                    && enabled && gameObject.activeInHierarchy;
                alpha = hasLocalPlayer ? 1f : 0f;
            }
            catch (Exception e)
            {
                // Fail-closed: se o predicado da guarda lança, o HUD
                // fica INOPERÁVEL (nunca tocável atrás do menu por
                // acidente) e mantém o alpha atual (não some da tela
                // por erro transitório). Log uma vez por episódio —
                // isto roda todo frame.
                predicatesOk = false;
                operable = false;
                alpha = m_Group != null ? m_Group.alpha : 0f;
                if (!m_GuardErrorLogged)
                {
                    m_GuardErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Predicado da guarda de menu lançou; HUD inoperável até recuperar: {e}");
                }
            }
            if (m_Group != null)
            {
                if (!Mathf.Approximately(m_Group.alpha, alpha))
                    m_Group.alpha = alpha;
                if (m_Group.blocksRaycasts != operable)
                    m_Group.blocksRaycasts = operable;
                if (m_Group.interactable != operable)
                    m_Group.interactable = operable;
            }
            // Só na transição: a varredura aloca o array de grupos,
            // mas roda apenas ao abrir/fechar menu ou spawn/despawn —
            // nunca por frame.
            if (!m_GuardApplied || operable != m_LastOperable
                || !Mathf.Approximately(alpha, m_LastAlpha))
            {
                m_LastOperable = operable;
                m_LastAlpha = alpha;
                // Só marca aplicada se a varredura completou:
                // lançando no meio, grupo aninhado que escapa da
                // raiz ficava operável atrás do menu e a marca
                // impedia retentar até a próxima transição/1 s.
                m_GuardApplied
                    = SweepNestedRaycasterGroups(alpha, operable);
            }
            // RESETS DA PONTE EM NÍVEL (não só na borda): os resets do
            // HudInputBridge são idempotentes e seguros todo frame
            // (contrato da ponte), e nível cobre o que a borda não
            // cobre — dedo que continua abaixado escrevendo Move/look
            // atrás do menu ou durante a morte, latch religado por
            // toque atrás do menu, delta de look acumulado que
            // despejaria na câmera ao fechar o menu/respawnar.
            // - Morto ou sem jogador local: ResetAll (levanta do
            //   agachar; respawn exige toque novo em tudo). Mesmo
            //   predicado do ActionButtonsStateGuard — fonte única,
            //   sem cópia p/ divergir; o guarda continua zerando
            //   correr/atirar/agachar/mira em nível, e aqui entram
            //   também Move, delta e posse do giro, que ele não toca.
            // - Menu/pause aberto com jogador vivo: ResetAction
            //   (preserva o agachar, postura; correr/atirar/mirar/
            //   Move/look exigem toque novo ao fechar).
            // Vivo e em Playing não escreve nada: quem manda é o
            // toque. Mochila/personalização abertas em Playing seguem
            // com os resets próprios delas (bootstrap não conhece
            // painel). DEPOIS da guarda acima: se o reset da mira
            // lançar, raycast/alpha já estão no estado certo neste
            // frame; o helper completa o reset da ponte mesmo assim.
            if (!predicatesOk)
            {
                // Sem predicado confiável, mesmo fail-closed do toque:
                // nada de latch sobrevivendo atrás de um menu que não
                // conseguimos enxergar. ResetAll, não ResetAction: o
                // estado desconhecido pode ser morte/sem jogador, e
                // preservar o agachar (postura do menu) deixaria o
                // latch dele vivo sem watchdog confiável.
                ResetBridgeInput(all: true);
                return;
            }
            // Mesmo snapshot que escreveu o grupo acima.
            if (deadOrAbsent) ResetBridgeInput(all: true);
            else if (!menuAllowed) ResetBridgeInput(all: false);
            m_GuardErrorLogged = false;
        }

        // Ponto único dos resets da ponte neste arquivo, em
        // SANDUÍCHE igual ao ActionButtonsStateGuard e à fachada da
        // personalização: ponte, mira, ponte de novo. O primeiro
        // reset faz o assinante de AimingChanged já enxergar os
        // latches limpos durante o dispatch (hip/ADS não lê
        // atirar/correr/Move velho ao sair da mira); a mira sai via
        // HudAimState.Reset() (nunca só o espelho AimingHeld):
        // publica o espelho e dispara AimingChanged p/ o integrador
        // sair do ADS; o reset final tem a última palavra, mesmo se
        // um assinante religar latch de forma síncrona. Assinante
        // que lança não pode impedir os resets da ponte nem
        // derrubar quem chamou (Init ficaria sem HUD; sceneLoaded
        // abortaria os handlers seguintes dos produtores) — o
        // estado da mira já está consistente quando a exceção é
        // relançada pelo HudAimState, então basta registrar e
        // seguir p/ o reset final (finally). Como o Reset só
        // dispara em mudança real, um assinante quebrado não gera
        // log todo frame no reset em nível.
        private static void ResetBridgeInput(bool all)
        {
            ResetBridgeOnly(all);
            try
            {
                HudAimState.Reset();
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Assinante de AimingChanged lançou no reset da mira: {e}");
            }
            finally
            {
                ResetBridgeOnly(all);
            }
        }

        // Idem p/ ponte: reset roda no Init (antes do HUD existir)
        // e todo frame atrás do menu/morte — lançar aqui abortaria
        // a criação do HUD ou o RefreshVisibility do frame.
        private static void ResetBridgeOnly(bool all)
        {
            try
            {
                if (all) HudInputBridge.ResetAllInput();
                else HudInputBridge.ResetActionInput();
                s_BridgeResetErrorLogged = false;
            }
            catch (Exception e)
            {
                // Uma vez por episódio: o reset em nível roda todo
                // frame atrás do menu/morte.
                if (!s_BridgeResetErrorLogged)
                {
                    s_BridgeResetErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Reset da ponte de input lançou: {e}");
                }
            }
        }

        // Força o estado da guarda nos CanvasGroups descendentes que
        // escapam do grupo raiz: GraphicRaycaster próprio (ver
        // comentário da guarda B2) ou ignoreParentGroups (ignora
        // alpha/raycast/interactable de todos os ancestrais — nenhum
        // módulo do HUD usa, mas se um ligar, a guarda central não
        // pode ser furada por isso). Grupos comuns continuam
        // intocados (overlay de morte/hitmarker desligados de
        // propósito não são religados). Inclui inativos: painel
        // fechado que reabrir já nasce com o estado certo, mesmo
        // antes do espelho por frame dele.
        private bool m_SweepErrorLogged;

        // true = varredura completa (ou nada a varrer); false =
        // lançou no meio e quem chama não marca a guarda aplicada.
        private bool SweepNestedRaycasterGroups(float alpha, bool operable)
        {
            // Sem retorno antecipado sem casca: painel reparentado
            // p/ fora do canvas+SafeArea continua alcançável pela
            // evidência registrada do módulo (ver core), e é
            // justamente com a casca destruída por fora e o
            // bootstrap desligado (OnDisable/handler de menu são
            // quem chamam aqui) que ele ficava tocável atrás de
            // menu/morte sem watchdog nenhum p/ inertá-lo.
            // Contido: isto roda dentro do MenuStateChanged — uma
            // exceção aqui abortaria os assinantes seguintes do
            // template no mesmo dispatch e o reset em nível deste
            // RefreshVisibility. A guarda do grupo raiz (já escrita
            // antes) e o espelho por frame dos painéis seguem
            // valendo; log uma vez por episódio.
            try
            {
                SweepNestedRaycasterGroupsCore(alpha, operable);
                m_SweepErrorLogged = false;
                return true;
            }
            catch (Exception e)
            {
                if (!m_SweepErrorLogged)
                {
                    m_SweepErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Varredura de grupos aninhados lançou; guarda da raiz segue ativa: {e}");
                }
                return false;
            }
        }

        private void SweepNestedRaycasterGroupsCore(float alpha,
            bool operable)
        {
            // A partir do CANVAS, não só da SafeArea: painel
            // reparentado p/ filho direto do canvas continua sob
            // a guarda (evidência viva, módulo "construído"), mas
            // escapava da varredura — com raycaster próprio ou
            // ignoreParentGroups ele seguia tocável atrás do
            // menu. SafeArea fora do canvas (reparentada) varre
            // também; dentro dele, já veio na primeira passada.
            if (m_CanvasGo != null)
                SweepGroupsUnder(m_CanvasGo.transform, alpha, operable);
            if (m_SafeRoot != null
                && (m_CanvasGo == null
                    || !m_SafeRoot.IsChildOf(m_CanvasGo.transform)))
                SweepGroupsUnder(m_SafeRoot, alpha, operable);
            SweepOutsideEvidenceGroups(alpha, operable);
        }

        // Subárvores registradas (evidência/raízes/órfãos podados)
        // FORA da casca: reparentadas p/ cena/outro canvas, elas
        // não passam pelo grupo raiz nem pelas varreduras acima.
        // Ancestral do bootstrap/casca não varre (levaria a UI da
        // cena junto; quem resolve é o rebuild), nem referência
        // compartilhada com o vigente (stale inertando a própria
        // casca não pode inertar o painel do HUD vivo).
        private void SweepOutsideEvidenceGroups(float alpha,
            bool operable)
        {
            var seen = new HashSet<Transform>();
            foreach (List<UnityEngine.Object> evidence
                in m_ModuleEvidence.Values)
                foreach (UnityEngine.Object item in evidence)
                    if (item is Transform t)
                        SweepOutsideRoot(t, alpha, operable, seen);
            foreach (List<Transform> roots in m_ModuleRoots.Values)
                foreach (Transform t in roots)
                    SweepOutsideRoot(t, alpha, operable, seen);
            foreach (List<Transform> orphans in m_PrunedOrphans.Values)
                foreach (Transform t in orphans)
                    SweepOutsideRoot(t, alpha, operable, seen);
        }

        private void SweepOutsideRoot(Transform root, float alpha,
            bool operable, HashSet<Transform> seen)
        {
            if (root == null || !seen.Add(root) || IsInsideShell(root)
                || root == transform || transform.IsChildOf(root)
                || (m_CanvasGo != null
                    && m_CanvasGo.transform.IsChildOf(root))
                || (m_SafeRoot != null && m_SafeRoot.IsChildOf(root)))
                return;
            if (s_Instance != null && s_Instance != this
                && (root.IsChildOf(s_Instance.transform)
                    || s_Instance.HasRegisteredRoot(root)))
                return;
            SweepGroupsUnder(root, alpha, operable,
                restrictivePlainGroups: true);
            // Painel fora do canvas SEM CanvasGroup escapava da
            // varredura acima: sob canvas alheio, o raycaster
            // próprio dele seguia tocável atrás de menu/morte.
            // Só a direção restritiva, igual aos grupos comuns:
            // religar é do rebuild/recuperação p/ dentro da
            // casca, nunca daqui.
            if (!operable)
                foreach (GraphicRaycaster raycaster in root
                    .GetComponentsInChildren<GraphicRaycaster>(true))
                    if (raycaster != null && raycaster.enabled)
                        raycaster.enabled = false;
        }

        private bool HasRegisteredRoot(Transform root)
        {
            foreach (List<UnityEngine.Object> evidence
                in m_ModuleEvidence.Values)
                foreach (UnityEngine.Object item in evidence)
                    if (item as Transform == root) return true;
            foreach (List<Transform> roots in m_ModuleRoots.Values)
                if (roots.Contains(root)) return true;
            foreach (List<Transform> orphans in m_PrunedOrphans.Values)
                if (orphans.Contains(root)) return true;
            return false;
        }

        private void SweepGroupsUnder(Transform root, float alpha,
            bool operable, bool restrictivePlainGroups = false)
        {
            CanvasGroup[] groups =
                root.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                CanvasGroup group = groups[i];
                if (group == null || group == m_Group) continue;
                if (!group.ignoreParentGroups
                    && group.GetComponent<GraphicRaycaster>() == null)
                {
                    // Fora da casca, grupo comum também escapa da
                    // raiz (vive sob canvas alheio): só a direção
                    // restritiva é forçada — inertar/escurecer
                    // atrás de menu/morte/sem watchdog. Religar é
                    // do rebuild/prune, nunca daqui, p/ overlay
                    // desligado de propósito não ressuscitar ao
                    // fechar o menu.
                    if (!restrictivePlainGroups) continue;
                    if (!operable)
                    {
                        if (!group.enabled) group.enabled = true;
                        if (group.blocksRaycasts)
                            group.blocksRaycasts = false;
                        if (group.interactable)
                            group.interactable = false;
                    }
                    if (!float.IsNaN(alpha) && alpha < group.alpha)
                    {
                        if (!group.enabled) group.enabled = true;
                        group.alpha = alpha;
                    }
                    continue;
                }
                // Desabilitado, o grupo que escapa da raiz ignora
                // os valores da guarda e o painel segue tocável
                // atrás do menu pelo raycaster próprio.
                if (!group.enabled) group.enabled = true;
                // Alpha NaN (SetGuardInert sem grupo raiz):
                // preservar o do painel, forçar só a inércia.
                if (!float.IsNaN(alpha)
                    && !Mathf.Approximately(group.alpha, alpha))
                    group.alpha = alpha;
                if (group.blocksRaycasts != operable)
                    group.blocksRaycasts = operable;
                if (group.interactable != operable)
                    group.interactable = operable;
            }
        }

        // O GameManager pode nascer depois do bootstrap (ordem de
        // cena) ou ser trocado; o poll por frame reconcilia a
        // assinatura pela identidade da instância. ReferenceEquals
        // de propósito: um GameManager destruído compara == null no
        // Unity, mas o -= no objeto gerenciado continua válido e
        // evita deixar o delegate pendurado nele.
        private void EnsureMenuSubscription()
        {
            // Contido: assinatura é otimização de latência (guarda no
            // ato da troca); o poll por frame do RefreshVisibility
            // continua valendo se ela falhar. Sem isto, uma exceção
            // aqui abortaria a guarda inteira do frame.
            GameManager current = null;
            try
            {
                current = GameManager.Instance;
                if (ReferenceEquals(m_SubscribedGameManager, current))
                {
                    m_MenuSubErrorLogged = false;
                    return;
                }
                // Só limpa/registra DEPOIS de cada passo confirmar:
                // se o -= ou o += lançar, o campo continua dizendo
                // onde o delegate realmente está e a próxima
                // tentativa não assina em duplicidade nem perde o
                // rastro de uma assinatura viva.
                if (!ReferenceEquals(m_SubscribedGameManager, null))
                {
                    m_SubscribedGameManager.MenuStateChanged
                        -= OnMenuStateChanged;
                    m_SubscribedGameManager = null;
                }
                if (!ReferenceEquals(current, null))
                {
                    current.MenuStateChanged += OnMenuStateChanged;
                    m_SubscribedGameManager = current;
                }
            }
            catch (Exception e)
            {
                // Se o += lançou no meio, o delegate pode ter entrado
                // sem o campo registrar: tenta tirar p/ a retentativa
                // não duplicar. Falhar aqui também é contido — o
                // RefreshVisibility é idempotente, duplicidade só
                // custaria uma chamada a mais por troca de estado.
                if (!ReferenceEquals(current, null)
                    && !ReferenceEquals(m_SubscribedGameManager, current))
                {
                    try { current.MenuStateChanged -= OnMenuStateChanged; }
                    catch { /* contido: ver acima */ }
                }
                if (!m_MenuSubErrorLogged)
                {
                    m_MenuSubErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Falha ao assinar MenuStateChanged (poll por frame segue ativo): {e}");
                }
            }
        }

        // Contido na borda, igual ao sceneLoaded: exceção aqui
        // abortaria os assinantes seguintes do template no mesmo
        // dispatch. Fail-closed: inerte + ResetAll (estado do menu
        // desconhecido pode ser morte/sem jogador).
        private void OnMenuStateChanged(GameManager.MenuStates state)
        {
            try
            {
                RefreshVisibility();
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha no handler de menu; HUD inerte e input resetado: {e}");
                if (!m_IsDuplicate && !IsStaleInstance)
                {
                    SetGuardInert();
                    ResetBridgeInput(all: true);
                }
            }
        }

        // Segundo plano: mesma semântica de menu (ResetAction,
        // agachar preservado). Os produtores já soltam gesto/hold
        // nestes eventos; aqui zera também Move/delta/posse do
        // giro, p/ nada acumulado despejar na câmera ao voltar.
        // Morto/sem jogador é ResetAll, igual ao nível do
        // RefreshVisibility: preservar o agachar aqui deixava o
        // latch dele atravessar o segundo plano se a morte
        // aconteceu sem Update rodando (rede em background), e o
        // respawn nascia agachado sem toque. Predicado que lança
        // também é ResetAll (fail-closed, como na guarda).
        private void ResetBridgeForBackground()
        {
            bool all;
            try
            {
                all = ActionButtonsStateGuard.LocalPlayerDeadOrAbsent;
            }
            catch (Exception e)
            {
                if (!m_GuardErrorLogged)
                {
                    m_GuardErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Predicado de morte lançou no segundo plano; ResetAll: {e}");
                }
                all = true;
            }
            ResetBridgeInput(all);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && !m_IsDuplicate && !IsStaleInstance)
                ResetBridgeForBackground();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && !m_IsDuplicate && !IsStaleInstance)
                ResetBridgeForBackground();
        }

        // Casca/companheiros/EventSystem próprios morrem com o
        // bootstrap (vigente, stale ou duplicado): destruir só o
        // componente deixaria canvas/módulos vivos sem watchdog —
        // inerte mas VISÍVEL e duplicado ao lado do HUD vigente,
        // companheiros assinando/escrevendo junto. Contido: falha
        // aqui não pode impedir limpar s_Instance nem o reset
        // final do OnDestroy.
        private void TeardownOwnShell(bool resetBridge)
        {
            try
            {
                DestroyShell(resetBridge);
                if (m_OwnEventSystem != null)
                {
                    DestroyOwnShellObject(
                        m_OwnEventSystem.transform);
                    m_OwnEventSystem = null;
                }
                DestroyDuplicateCompanions<HudAimIntegrator>();
                DestroyDuplicateCompanions<HudHipCarryPose>();
                DestroyDuplicateCompanions<HipReloadSound>();
                DestroyDuplicateCompanions<HudTestDriver>();
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao destruir a casca do bootstrap: {e}");
                // Sem exigir grupo vivo: grupo destruído + casca
                // viva é justamente o caso em que a varredura do
                // SetGuardInert precisa rodar. Só não inerta casca
                // compartilhada com o vigente.
                if ((m_CanvasGo != null || m_SafeRoot != null)
                    && (s_Instance == null || s_Instance == this
                        || (m_CanvasGo != s_Instance.m_CanvasGo
                            && m_SafeRoot != s_Instance.m_SafeRoot)))
                    SetGuardInert();
            }
        }

        private void OnDestroy()
        {
            // Desde o início: callback do teardown (sceneLoaded/
            // Init/menu disparado por OnDestroy alheio) não
            // reconstrói casca neste bootstrap morrendo.
            m_Destroying = true;
            if (m_Building && !m_IsDuplicate)
                m_ResetAfterBuildPending = true;
            // Desassinar contido: exceção aqui não pode impedir
            // limpar s_Instance nem o reset final abaixo (latch sem
            // dono p/ um bootstrap futuro).
            try { SceneManager.sceneLoaded -= OnSceneLoaded; }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao desassinar sceneLoaded: {e}");
            }
            try
            {
                if (!ReferenceEquals(m_SubscribedGameManager, null))
                    m_SubscribedGameManager.MenuStateChanged
                        -= OnMenuStateChanged;
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Falha ao desassinar MenuStateChanged: {e}");
            }
            m_SubscribedGameManager = null;
            bool vigente = s_Instance == this;
            // Objeto próprio (não o do vigente): a casca dele morre
            // junto, vigente ou não — stale/duplicado só inerte
            // continuava desenhando e com companheiros vivos ao
            // lado do HUD vigente. Mesmo objeto do vigente: casca
            // e companheiros são dele, não tocar (nem inertar o
            // grupo compartilhado). Sem reset da ponte p/ stale/
            // duplicado com vigente vivo: toque legítimo dele não
            // morre por teardown alheio.
            bool ownObject = vigente || s_Instance == null
                || gameObject != s_Instance.gameObject;
            if (ownObject) TeardownOwnShell(resetBridge: vigente);
            // Idem sem exigir grupo vivo (ver TeardownOwnShell):
            // casca própria neste objeto, grupo destruído, painel
            // que escapa da raiz não fica tocável sem dono.
            else if ((m_CanvasGo != null || m_SafeRoot != null)
                && m_CanvasGo != s_Instance.m_CanvasGo
                && m_SafeRoot != s_Instance.m_SafeRoot)
                SetGuardInert();
            if (vigente)
            {
                s_Instance = null;
                // Sem HUD não há quem solte um latch: não deixar
                // atirar/correr/Move presos p/ um bootstrap futuro
                // (o Init também reseta, isto é a outra ponta).
                ResetBridgeInput(all: true);
            }
            else if (s_Instance == null)
            {
                // Stale/duplicado sem vigente: latch que os
                // produtores dele escreveram não fica sem dono
                // (promoção pendente de outro duplicado reseta de
                // novo ao promover, idempotente).
                ResetBridgeInput(all: true);
            }
        }
    }
}
