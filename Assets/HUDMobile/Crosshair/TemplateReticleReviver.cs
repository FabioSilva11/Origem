using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Customize;
using Origem.HudMobile.WeaponHud;
using UnityEngine;
using UnityEngine.UIElements;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// REVIVE SÓ A MIRA DO TEMPLATE (correção prioritária, 2026-12-11).
    ///
    /// O problema: <c>CoreHUD.k_ReplacedByMobileHud = true</c> faz o
    /// <c>OnNetworkSpawn</c> do jogador local chamar
    /// <c>DisableForNonOwner()</c>, que desliga o <c>UIDocument</c> E o
    /// componente — e o <c>WeaponHUD</c> herda de <c>CoreHUD</c>, então o
    /// retículo do template ("player-reticle" dentro de
    /// "reticle-container", WeaponHUD.uxml) nunca aparecia. Como a mira
    /// própria do HUD mobile foi removida (mira central única = a do
    /// template, ver <see cref="CrosshairModule"/>), mirar ficou sem
    /// mira nenhuma na tela.
    ///
    /// O shim (sem tocar template/esqueleto/animações/arma):
    /// 1. Localiza o <c>WeaponHUD</c> do jogador LOCAL
    ///    (<see cref="HudLocalPlayer"/>) e religa SÓ o
    ///    <c>UIDocument</c> dele. O componente <c>WeaponHUD</c> continua
    ///    DESLIGADO de propósito: nada de <c>Initialize()</c> por
    ///    reflexão nem listeners do template (munição/notificação/
    ///    overlay de respawn continuam mortos e duplicariam o HUD
    ///    mobile). Quem dirige o retículo é este shim.
    /// 2. Oculta todo o resto do HUD antigo: todos os filhos de topo da
    ///    raiz do documento exceto "reticle-container" ganham
    ///    <c>display: none</c> (weapon-info-container,
    ///    health-info-container, notification-container,
    ///    message-overlay), qualquer outro <c>UIDocument</c> do jogador
    ///    local fica desligado e o indicador UGUI de recarga
    ///    (<c>weaponReload</c>, campo privado lido por reflexão) fica
    ///    inativo. Irmão duplicado some TODO frame em DriveReticle,
    ///    não só no isolamento periódico: filho da raiz que não é o
    ///    contêiner (segundo "reticle-container"/HUD antigo religado
    ///    entre ticks de 1 s), irmão do retículo no contêiner
    ///    (segundo "player-reticle") e filho do próprio retículo —
    ///    qualquer um seria uma segunda mira, inclusive com o
    ///    retículo dirigido oculto por menu/desarmado/morte. E
    ///    instância extra deste reviver se desliga sozinha no
    ///    OnEnable (singleton auto-defendido: um único driver, sem
    ///    piscar/duplicar).
    /// 3. <c>pickingMode = Ignore</c> na raiz e em TODOS os
    ///    descendentes: a mira nunca intercepta toque/clique (o
    ///    joystick, a câmera e os botões do HUD mobile recebem tudo).
    /// 4. Dirige imagem/visibilidade/tamanho a cada frame a partir do
    ///    estado real: visível armado mirando OU sem mirar (Frente Hip
    ///    Fire — o tiro sem mirar sai para o centro da tela e precisa
    ///    do indicador central; hip e ADS mostram o MESMO retículo
    ///    único, sem gate de mira e sem gate de tipo de arma — a
    ///    pistola usa o reticleImage/tamanho do WeaponData dela),
    ///    desde que armado
    ///    (<see cref="WeaponCardState.IsArmed"/>; desarmado/punho não
    ///    tem mira), com o slot da arma selecionado
    ///    (<c>HudInputBridge.SelectedSlot == 3</c>), vivo, FORA de
    ///    qualquer menu (menu/pause/sessão do template —
    ///    <c>GameManager.IsGameplayInputAllowed</c> —, mochila e
    ///    personalização do HUD, que abrem em Playing e escapam do
    ///    gate do template) E com arma atual
    ///    (<c>WeaponController.CurrentWeapon</c>). O gate de menu é
    ///    deste shim (antes só o guarda do CrosshairModule escondia
    ///    no menu; os dois predicados agora coincidem e fechar o
    ///    menu restaura a mira no mesmo frame, hip ou ADS). A imagem é o
    ///    <c>WeaponData.reticleImage</c> da arma equipada e o tamanho
    ///    segue a fórmula do próprio template
    ///    (<c>WeaponHUD.UpdateReticleSpread</c>:
    ///    reticleBaseSize + dispersão atual × reticleSpreadMultiplier),
    ///    multiplicado pela escala <see cref="ReticleScale"/> (1,5) e
    ///    aplicado igual em largura/altura, preservando a proporção
    ///    quadrada do retículo. Em tela larga (aspect acima do de
    ///    referência do PanelSettings, 1200×800 = 1,5) entra ainda,
    ///    todo frame e SEM fundir com o 1,5, o fator
    ///    <c>Min(1, aspectReferência/aspect)</c>: o painel escala
    ///    pela largura (ScaleWithScreenSize, match width), então sem
    ///    isso a mira cresceria em relação à altura num ultrawide;
    ///    com o fator ela mantém a mesma fração da altura, e em
    ///    aspect ≤ referência nada muda (fator 1, sem ampliar).
    /// 5. Mira FIXA no centro: o contêiner é forçado a ocupar a tela
    ///    inteira com justify/align center (o mesmo centramento do
    ///    WeaponHUD.uss, reafirmado inline para não depender de USS) e
    ///    o retículo fica em posição relativa, sem left/top. Ela NÃO
    ///    entra na personalização (sem item no HudElementCatalog, sem
    ///    arrastar/redimensionar) — ordem do Fabio. A apresentação
    ///    inteira (raiz/contêiner/retículo: display, centramento,
    ///    opacidade/visibilidade, transform identidade, picking
    ///    Ignore, fundo 100%×100% e tint branco) é reafirmada TODO
    ///    frame em DriveReticle, com escrita só em divergência:
    ///    escrita externa entre os isolamentos de 1 s — ou o guarda
    ///    do CrosshairModule ausente/morto — não apaga, desloca,
    ///    gira, tinge nem torna clicável a mira única em hip/ADS.
    ///
    /// Auto-instalável via <c>RuntimeInitializeOnLoadMethod</c> (mesmo
    /// padrão do HudBootstrap): nenhum módulo/cena/prefab precisa ser
    /// editado. Poll barato: revalida o jogador local e reaplica o
    /// isolamento do documento a cada 0,25 s (cobre qualquer coisa
    /// que religue o HUD antigo) e, a cada 0,5 s, re-consulta
    /// WeaponHUD/UIDocument/WeaponController no jogador — componente
    /// trocado no mesmo spawn sem virar fake-null não deixa o cache
    /// dirigindo documento/arma do componente antigo (segunda mira
    /// ou mira morta); o documento antigo é ocultado/desligado antes
    /// de ser esquecido, igual à troca de jogador. Troca de spawn —
    /// inclusive respawn
    /// reusando o MESMO GameObject, invisível a comparação de
    /// referência — é detectada todo frame pelo token
    /// <c>HudLocalPlayer.Generation</c> (O(1), sem alocação) e força
    /// revalidação + isolamento completo já no frame seguinte, sem
    /// janela de até 1 s com documento/recarga do spawn anterior.
    /// Desligar/destruir o driver oculta o retículo e desliga o
    /// documento (nada de mira congelada sem dono); religar
    /// revalida no próximo LateUpdate. Imagem/visibilidade/tamanho
    /// só escrevem estilo quando mudam e nenhum caminho por frame
    /// aloca (loops indexados, buffer de documentos reusado).
    /// Fail-closed: se o contêiner/retículo não forem (re)encontrados
    /// na raiz (parent inválido/destacado ou nome ausente no UXML), o
    /// documento é DESLIGADO em vez de ficar ligado mostrando o HUD
    /// antigo inteiro sem isolamento, com um único log por episódio.
    /// E quando o jogador local some/troca, o documento antigo é
    /// desligado e o retículo ocultado ANTES de esquecer os campos
    /// (o objeto pode seguir vivo sem ser o jogador local).
    /// </summary>
    public sealed class TemplateReticleReviver : MonoBehaviour
    {
        /// <summary>Escala da mira revivida sobre o tamanho do template (1,5×, proporção preservada).</summary>
        public const float ReticleScale = 1.5f;

        private const float RevalidateInterval = 0.25f;
        // PERFORMANCE: a parte cara do Revalidate (GetComponentsInChildren
        // alocando + Query<VisualElement> na árvore inteira + dezenas de
        // style sets que sujam layout/repaint do UIToolkit) rodava 4×/s
        // para sempre. Validação barata (jogador/documento/árvore) segue
        // a 4×/s; o isolamento completo roda a 1×/s e sempre que a árvore
        // muda — se o template religar outro documento, ele some em até
        // 1 s (antes 0,25 s), troca aceita pelo custo.
        private const float FullIsolateInterval = 1f;
        private float m_NextFullIsolate;

        private static TemplateReticleReviver s_Instance;

        // Campo privado do WeaponHUD (indicador UGUI de recarga).
        private static readonly FieldInfo s_WeaponReloadField =
            typeof(WeaponHUD).GetField("weaponReload",
                BindingFlags.NonPublic | BindingFlags.Instance);

        private GameObject m_PlayerObject;
        // Token do spawn resolvido (HudLocalPlayer.Generation): muda
        // em spawn/despawn/respawn mesmo reusando o mesmo GameObject.
        private int m_PlayerGeneration = int.MinValue;
        // Buffer reusado do isolamento completo (sem array novo a
        // cada tique de 1 s).
        private readonly List<UIDocument> m_DocumentBuffer =
            new List<UIDocument>(4);
        private WeaponHUD m_WeaponHud;
        private UIDocument m_Document;
        private WeaponController m_Controller;
        private VisualElement m_Root;
        private VisualElement m_Container;
        private VisualElement m_Reticle;
        private float m_NextRevalidate;
        // Re-consulta de componentes (WeaponHUD/UIDocument/
        // WeaponController) com throttle: 0,5 s, mesmo ritmo do
        // guarda do CrosshairModule. Cache nulo re-consulta já no
        // poll de 0,25 s (spawn montando), sem esperar o throttle.
        private float m_NextComponentRevalidate;
        // Log do fail-closed já emitido neste episódio (reset ao
        // reencontrar o retículo ou ao trocar de jogador).
        private bool m_FailClosedLogged;
        // Instância extra (singleton já ocupado por outro reviver):
        // fica desligada e nunca dirige o retículo — dois drivers no
        // mesmo elemento piscariam/duplicariam a mira. Se o
        // CrosshairModule promover esta instância a keeper (registra
        // em s_Instance e religa), o OnEnable limpa a marca.
        private bool m_IsDuplicate;
        // Aspect de referência do PanelSettings, relido só no poll de
        // revalidação (0,25 s), nunca por frame. Default = 1200×800.
        private float m_ReferenceAspect = 1.5f;
        // Mochila sem fachada estática: cache + busca com throttle,
        // mesmo padrão do AimButton.CanAimNow/guarda do CrosshairModule.
        private BackpackController m_Backpack;
        private float m_NextBackpackSearchAt;

        // Últimos valores aplicados (evita sujar layout todo frame).
        private Sprite m_AppliedImage;
        private bool m_AppliedVisible;
        private float m_AppliedSize = -1f;
        private bool m_StateApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject("TemplateReticleReviver");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<TemplateReticleReviver>();
        }

        private void OnEnable()
        {
            // Singleton auto-defendido: a primeira instância dirige;
            // qualquer extra desliga a si mesma já no nascimento (sem
            // depender do CrosshairModule limpar depois). Se esta
            // instância for promovida a keeper (s_Instance apontando
            // para ela, ou livre após o keeper anterior ser destruído)
            // e religada, assume normalmente.
            if (s_Instance == null || s_Instance == this)
            {
                s_Instance = this;
                m_IsDuplicate = false;
                // Religado após OnDisable ter ocultado a mira e
                // desligado o documento: revalida já no próximo
                // LateUpdate, sem esperar o poll de 0,25 s.
                m_NextRevalidate = 0f;
            }
            else
            {
                m_IsDuplicate = true;
                enabled = false;
            }
        }

        private void OnDisable()
        {
            // Driver desligado não deixa mira congelada na tela:
            // oculta o retículo e desliga o documento revivido.
            // Instância duplicada (desligada pelo próprio OnEnable)
            // nunca tocou no documento — não pode desligar o do
            // keeper.
            if (m_IsDuplicate || s_Instance != this) return;
            HideReticleAndDisableDocument();
            m_StateApplied = false;
            m_AppliedVisible = false;
        }

        private void OnDestroy()
        {
            if (s_Instance != this) return;
            s_Instance = null;
            // Destruído sem OnDisable prévio (ex.: Destroy direto):
            // mesmo fail-closed do OnDisable. Se o OnDisable já
            // rodou, é idempotente (display/documento já desligados).
            HideReticleAndDisableDocument();
        }

        /// <summary>
        /// Oculta o retículo dirigido e desliga o documento do
        /// WeaponHUD. Seguro com referências destruídas (fake-null
        /// do Unity) e com retículo solto de árvore destacada
        /// (display:none inofensivo).
        /// </summary>
        private void HideReticleAndDisableDocument()
        {
            if (m_Reticle != null
                && m_Reticle.style.display.value != DisplayStyle.None)
                m_Reticle.style.display = DisplayStyle.None;
            if (m_Document != null && m_Document.enabled)
                m_Document.enabled = false;
        }

        private void LateUpdate()
        {
            if (m_IsDuplicate) return;
            // LateUpdate: depois do HudAimIntegrator/WeaponController do
            // frame, a mira reflete o estado já sincronizado.
            // Parent inválido (destacado da árvore) revalida já, sem
            // esperar o poll. Retículo nulo NÃO força revalidação todo
            // frame: quem está sem jogador ou em fail-closed só tenta
            // de novo no poll de 0,25 s (sem ligar/desligar o
            // documento a cada frame).
            bool parentInvalid = m_Reticle != null
                && (m_Container == null || m_Container.parent == null
                    || m_Reticle.parent == null);
            // Respawn reusando o mesmo GameObject não muda a
            // referência do jogador, mas avança a Generation: sem
            // isto os caches (documento/controlador/estado aplicado)
            // do spawn anterior seguiriam dirigindo a mira até o
            // poll — e indefinidamente se o componente tivesse sido
            // trocado sem virar fake-null.
            bool spawnChanged =
                HudLocalPlayer.Generation != m_PlayerGeneration;
            if (Time.unscaledTime >= m_NextRevalidate || parentInvalid
                || spawnChanged)
            {
                m_NextRevalidate = Time.unscaledTime + RevalidateInterval;
                Revalidate();
            }
            // Documento desligado (fail-closed, OnDisable ou escrita
            // externa) não renderiza nada: não dirigir o retículo
            // numa árvore morta — o poll religa e revalida.
            if (m_Reticle == null || m_Document == null
                || !m_Document.enabled)
                return;
            DriveReticle();
        }

        /// <summary>
        /// (Re)liga o documento do WeaponHUD do jogador local e isola o
        /// reticle-container. Idempotente; roda no spawn e a cada 0,25 s.
        /// </summary>
        private void Revalidate()
        {
            var player = HudLocalPlayer.Object;
            int generation = HudLocalPlayer.Generation;
            if (player != m_PlayerObject
                || generation != m_PlayerGeneration)
            {
                // Spawn/respawn/troca de personagem — ou o jogador
                // simplesmente sumiu. ANTES de esquecer os campos:
                // oculta o retículo e desliga o documento antigo. O
                // objeto pode continuar vivo (pool/ownership) sem ser
                // o jogador local; sem isso a mira ficaria congelada
                // na tela, dirigida por ninguém. Se já foi destruído,
                // o == do Unity trata m_Document como nulo e o
                // retículo solto só recebe display:none (inofensivo).
                HideReticleAndDisableDocument();
                m_PlayerObject = player;
                m_PlayerGeneration = generation;
                // Spawn novo: isolamento completo já neste tique
                // (outros documentos/recarga do spawn anterior fora
                // sem esperar o intervalo de 1 s).
                m_NextFullIsolate = 0f;
                m_NextComponentRevalidate = 0f;
                m_WeaponHud = null;
                m_Document = null;
                m_Controller = null;
                m_Root = null;
                m_Container = null;
                m_Reticle = null;
                m_StateApplied = false;
                m_AppliedImage = null;
                m_AppliedSize = -1f;
                m_FailClosedLogged = false;
                m_ReferenceAspect = 1.5f;
            }
            if (player == null) return;

            // Componentes re-consultados com throttle (0,5 s), não só
            // quando o cache vira fake-null: WeaponHUD/UIDocument/
            // WeaponController substituídos no mesmo jogador/spawn
            // (antigo desligado mas vivo) deixariam este shim
            // dirigindo o documento/arma antigos — segunda mira na
            // tela ou mira da arma errada em hip e ADS — enquanto o
            // guarda do CrosshairModule, que revalida, escreveria no
            // retículo novo. Cache nulo (spawn montando) re-consulta
            // já, sem esperar o throttle.
            if (m_WeaponHud == null || m_Document == null
                || m_Controller == null
                || Time.unscaledTime >= m_NextComponentRevalidate)
            {
                m_NextComponentRevalidate = Time.unscaledTime + 0.5f;
                var hud = player.GetComponentInChildren<WeaponHUD>(true);
                var document = hud != null
                    ? hud.GetComponent<UIDocument>()
                    : null;
                if (hud != m_WeaponHud || document != m_Document)
                {
                    // ANTES de esquecer: oculta o retículo e desliga
                    // o documento antigos (podem seguir vivos sem
                    // ser mais o HUD do jogador local).
                    HideReticleAndDisableDocument();
                    m_WeaponHud = hud;
                    m_Document = document;
                    m_Root = null;
                    m_Container = null;
                    m_Reticle = null;
                    m_StateApplied = false;
                    m_AppliedImage = null;
                    m_AppliedSize = -1f;
                    m_FailClosedLogged = false;
                    // Documento novo: isolamento completo já neste
                    // tique, sem janela com o HUD antigo inteiro.
                    m_NextFullIsolate = 0f;
                }
                // Controlador trocado/removido vale já: removido
                // (null) esconde a mira em DriveReticle em vez de
                // seguir lendo a arma do controlador antigo.
                m_Controller =
                    player.GetComponentInChildren<WeaponController>(true);
            }
            if (m_WeaponHud == null || m_Document == null) return;
            RefreshReferenceAspect();

            // O componente do template fica desligado (sem listeners/
            // Initialize); só o documento religa, e só para o retículo.
            if (m_WeaponHud.enabled) m_WeaponHud.enabled = false;

            bool fullIsolate = Time.unscaledTime >= m_NextFullIsolate;
            if (fullIsolate)
            {
                m_NextFullIsolate = Time.unscaledTime + FullIsolateInterval;
                // Nenhum outro documento de HUD antigo do jogador
                // local (buffer reusado: sem array novo por tique).
                m_DocumentBuffer.Clear();
                player.GetComponentsInChildren(true, m_DocumentBuffer);
                for (int i = 0; i < m_DocumentBuffer.Count; i++)
                {
                    var doc = m_DocumentBuffer[i];
                    if (doc != m_Document && doc.enabled)
                        doc.enabled = false;
                }
                m_DocumentBuffer.Clear();

                // Indicador UGUI de recarga do HUD antigo: fora.
                if (s_WeaponReloadField?.GetValue(m_WeaponHud)
                        is UnityEngine.UI.Image reload
                    && reload.gameObject.activeSelf)
                {
                    reload.gameObject.SetActive(false);
                }
            }

            if (!m_Document.enabled) m_Document.enabled = true;

            var root = m_Document.rootVisualElement;
            if (root == null) return; // painel ainda anexando; próximo poll

            // Árvore ainda válida? Raiz trocada (documento religado)
            // ou parent inválido (contêiner fora da raiz / retículo
            // fora do contêiner, ex.: UXML reconstruído) obriga
            // re-consultar os dois na raiz atual.
            bool treeValid = root == m_Root
                && m_Container != null && m_Container.parent == root
                && m_Reticle != null && m_Reticle.parent == m_Container;
            if (!treeValid)
            {
                var container = root.Q<VisualElement>("reticle-container");
                // Retículo consultado DENTRO do contêiner: um
                // "player-reticle" duplicado fora dele (antes na
                // árvore) nunca vira o dirigido — ele some como
                // irmão da raiz/duplicado em HideDuplicateSiblings.
                var reticle = container?.Q<VisualElement>("player-reticle");
                bool changed = root != m_Root
                    || container != m_Container || reticle != m_Reticle;
                m_Root = root;
                m_Container = container;
                m_Reticle = reticle;
                if (changed)
                {
                    m_StateApplied = false;
                    m_AppliedImage = null;
                    m_AppliedSize = -1f;
                }
                if (m_Container == null || m_Reticle == null
                    || m_Container.parent != root
                    || m_Reticle.parent != m_Container)
                {
                    // FAIL-CLOSED: sem contêiner/retículo na estrutura
                    // exata do template (contêiner filho da raiz,
                    // retículo filho do contêiner) não há como isolar
                    // a mira com certeza; documento ligado mostraria o
                    // HUD antigo inteiro ou uma segunda mira. Desliga
                    // (o próximo poll tenta de novo) e loga uma vez
                    // por episódio.
                    if (m_Document.enabled) m_Document.enabled = false;
                    if (!m_FailClosedLogged)
                    {
                        m_FailClosedLogged = true;
                        Debug.LogWarning(
                            "[HudMobile][Mira] reticle-container/player-reticle " +
                            "ausentes ou fora da estrutura do WeaponHUD; " +
                            "documento desligado " +
                            "(fail-closed, sem HUD antigo na tela).");
                    }
                    return;
                }
                m_FailClosedLogged = false;
                if (changed)
                    Debug.Log("[HudMobile][Mira] Retículo do template revivido " +
                              "(só reticle-container; resto do HUD antigo oculto).");
            }

            // Árvore recém-(re)consultada sempre isola já; árvore estável
            // só no tique completo (ver FullIsolateInterval).
            if (!treeValid || fullIsolate)
                IsolateReticle(root);
        }

        /// <summary>Oculta tudo exceto o reticle-container e desliga o picking de tudo.</summary>
        private void IsolateReticle(VisualElement root)
        {
            root.pickingMode = PickingMode.Ignore;
            IgnorePickingRecursive(root);

            // Só o contêiner na raiz e só o retículo nele
            // (reafirmado todo frame em DriveReticle).
            HideDuplicateSiblings();

            // Centro fixo, tela inteira (mesmo centramento do
            // WeaponHUD.uss, reafirmado inline).
            var c = m_Container.style;
            c.position = Position.Absolute;
            c.left = 0f;
            c.top = 0f;
            c.width = Length.Percent(100f);
            c.height = Length.Percent(100f);
            c.justifyContent = Justify.Center;
            c.alignItems = Align.Center;

            var r = m_Reticle.style;
            r.position = Position.Relative;
            r.left = StyleKeyword.Auto;
            r.top = StyleKeyword.Auto;
            r.marginLeft = 0f;
            r.marginRight = 0f;
            r.marginTop = 0f;
            r.marginBottom = 0f;
            r.flexShrink = 0f;
            // background-size do USS já é 100% 100%; reafirma p/ a
            // imagem preencher a caixa quadrada sem deformar a mira.
            r.backgroundSize = new BackgroundSize(
                Length.Percent(100f), Length.Percent(100f));
        }

        private static void IgnorePickingRecursive(VisualElement element)
        {
            if (element.pickingMode != PickingMode.Ignore)
                element.pickingMode = PickingMode.Ignore;
            int count = element.childCount;
            for (int i = 0; i < count; i++)
                IgnorePickingRecursive(element[i]);
        }

        /// <summary>
        /// Imagem/visibilidade/tamanho a partir do estado real. SEM
        /// gate de mira: hip e ADS mostram o mesmo retículo único, com
        /// qualquer arma armada (inclusive pistola — imagem/tamanho
        /// vêm do WeaponData dela). Some desarmado, morto e em
        /// qualquer menu. Custo por frame: gates baratos primeiro
        /// (menu/desarmado/morto sai sem tocar arma/tela/estilo),
        /// escrita de estilo só em mudança real e tamanho quantizado.
        /// </summary>
        private void DriveReticle()
        {
            // Segunda mira nunca: duplicado na raiz, no contêiner ou
            // dentro do retículo fica oculto todo frame, mesmo com o
            // retículo dirigido oculto (menu/desarmado/morto) — o
            // isolamento periódico (1 s) deixava janela para um
            // duplicado/HUD antigo religado aparecer entre ticks.
            HideDuplicateSiblings();

            // Apresentação reafirmada todo frame (ver item 5 da
            // classe): sem isto, display:none na raiz, opacity 0,
            // visibility hidden, translate/rotate/scale, tint
            // transparente ou picking ligado escritos por fora
            // entre isolamentos apagavam/deslocavam a mira única
            // em hip e ADS — o guarda do CrosshairModule cobre,
            // mas este shim não depende dele estar vivo.
            EnforceReticlePresentation();

            // FRENTE HIP FIRE: o retículo fica visível armado mirando OU
            // sem mirar — o hip fire sai para o centro da tela, então o
            // jogador precisa do indicador central também sem mirar
            // (antes: visível só mirando). Continua sendo SÓ o retículo
            // do template, fixo no centro, fora da personalização.
            // Some desarmado (punho) e com item do inventário rápido
            // selecionado (SelectedSlot != 3: tiro bloqueado pelo
            // CoreInputHandler, retículo seria mentira).
            // REVISÃO HIP FIRE: some também morto/eliminado. Antes o
            // retículo só aparecia mirando e a morte desligava a mira
            // (ResetAimState); agora, visível sem mirar, IsArmed/slot
            // continuam verdadeiros durante a eliminação e a mira
            // ficaria na tela do respawn. LocalPlayerDeadOrAbsent já
            // trata spawn sem vida replicada (0/0) como vivo.
            // GATE DE MENU (neste shim, não só no guarda do
            // CrosshairModule): menu/pause/sessão do template
            // (IsGameplayInputAllowed falso — sem GameManager na cena
            // ele é verdadeiro, então cena de teste não perde a mira)
            // e os menus do HUD mobile que abrem em Playing e escapam
            // desse gate: personalização (fachada estática) e mochila
            // (cache com throttle). Armado, o retículo ficava
            // desenhado atrás do menu; fechar restaura no mesmo frame
            // porque o cache m_AppliedVisible acompanha o display que
            // este shim escreve (o guarda escreve o mesmo valor).
            // Ordem = custo: bools estáticos, int estático, guarda
            // de morte (cadeia O(1) cacheada), mochila cacheada;
            // arma/tela só se passar. Mochila por último: desarmado,
            // morto ou em menu do template nem procura o controlador
            // (retículo já oculto de qualquer forma).
            bool visible = GameManager.IsGameplayInputAllowed
                           && !HudCustomizeScreen.IsOpen
                           && WeaponCardState.IsArmed
                           && HudInputBridge.SelectedSlot == 3
                           && !ActionButtons.ActionButtonsStateGuard
                               .LocalPlayerDeadOrAbsent
                           && !IsBackpackOpen();

            // Arma atual só com os gates abertos: troca rifle/pistola/
            // shotgun reflete no mesmo frame (imagem do WeaponData da
            // equipada), sem cache que pudesse segurar a arma anterior.
            var weapon = visible && m_Controller != null
                ? m_Controller.CurrentWeapon
                : null;
            var data = weapon?.GetWeaponData();
            visible = visible && data != null && data.reticleImage != null;

            // Display conferido no estilo real, não só no cache:
            // escrita externa (ou o guarda ausente/morto) não deixa
            // a mira presa visível em menu/morte/mochila/
            // personalização nem presa oculta em hip/ADS — o
            // predicado acima tem a palavra final todo frame.
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m_StateApplied || visible != m_AppliedVisible
                || m_Reticle.style.display.value != display)
            {
                m_Reticle.style.display = display;
                m_AppliedVisible = visible;
            }
            if (!visible)
            {
                m_StateApplied = true;
                return;
            }

            // Imagem também conferida no estilo real: inline limpo/
            // trocado por fora volta a ser o reticleImage da arma
            // equipada no mesmo frame (hip e ADS, qualquer arma).
            if (!m_StateApplied || data.reticleImage != m_AppliedImage
                || m_Reticle.style.backgroundImage.value.sprite
                    != data.reticleImage)
            {
                m_Reticle.style.backgroundImage =
                    new StyleBackground(data.reticleImage);
                m_AppliedImage = data.reticleImage;
            }

            // Fórmula do template (UpdateReticleSpread) × escala 1,5,
            // igual nos dois eixos = proporção preservada. Entradas
            // saneadas: dispersão/base/multiplicador NaN, infinito
            // ou negativo (dado quebrado) não pode virar width/height
            // NaN/negativo no UIToolkit (layout quebrado, mira
            // some/deforma); cai no padrão do template (base 80,
            // sem dispersão) e a mira continua visível e quadrada.
            float spread = weapon is ModularWeapon modular
                ? modular.GetCurrentSpreadAngle()
                : 0f;
            if (!(spread > 0f) || float.IsInfinity(spread))
                spread = 0f;
            float baseSize = data.reticleBaseSize;
            if (!(baseSize > 0f) || float.IsInfinity(baseSize))
                baseSize = 80f;
            float spreadMultiplier = data.reticleSpreadMultiplier;
            if (!(spreadMultiplier > 0f)
                || float.IsInfinity(spreadMultiplier))
                spreadMultiplier = 0f;
            float size = (baseSize + spread * spreadMultiplier)
                         * ReticleScale;

            // Fator de tela larga, separado do ReticleScale. O
            // PanelSettings do template é ScaleWithScreenSize com
            // match width e referência 1200×800 (aspect 1,5): a
            // escala do painel cresce com a largura, então num
            // ultrawide a mira ocuparia uma fração cada vez maior da
            // altura. Min(1, aspectReferência/aspect) compensa
            // exatamente isso — acima do aspect de referência a mira
            // mantém a mesma fração da altura; nele ou abaixo, fator
            // 1 (não amplia em tela estreita/retrato). O aspect da
            // tela é lido por frame (rotação/resize entram na hora);
            // o de referência vem do cache do poll (m_ReferenceAspect).
            float aspect = Screen.height > 0
                ? (float)Screen.width / Screen.height
                : 0f;
            if (aspect > 0f)
                size *= Mathf.Min(1f, m_ReferenceAspect / aspect);

            // Quantiza em passos de 0,5 px: a dispersão varia um
            // tico por frame andando/atirando e escrever width/height
            // a cada micro-variação suja layout/repaint do UIToolkit
            // sem diferença visível. Passo de 0,5 é exato em float,
            // então a comparação com o cache é igualdade simples.
            size = Mathf.Round(size * 2f) * 0.5f;
            // Última rede: produto/aspect ainda podem estourar para
            // infinito com valores extremos finitos; tamanho inválido
            // nunca é escrito (mantém o último válido, ou o padrão
            // do template se nenhum foi aplicado ainda).
            if (!(size > 0f) || float.IsInfinity(size))
                size = m_AppliedSize > 0f ? m_AppliedSize : 80f * ReticleScale;
            // Largura/altura conferidas no estilo real (valor E
            // unidade px): redimensionamento externo — inclusive
            // via personalização, onde a mira nem entra — é desfeito
            // no mesmo frame, sem depender só do cache.
            var width = m_Reticle.style.width.value;
            var height = m_Reticle.style.height.value;
            if (!m_StateApplied || size != m_AppliedSize
                || width.unit != LengthUnit.Pixel || width.value != size
                || height.unit != LengthUnit.Pixel
                || height.value != size)
            {
                m_Reticle.style.width = size;
                m_Reticle.style.height = size;
                m_AppliedSize = size;
            }
            m_StateApplied = true;
        }

        /// <summary>
        /// Oculta todo duplicado que seria uma segunda mira: filho
        /// da raiz que não é o contêiner (segundo "reticle-container"
        /// ou HUD antigo religado entre os ticks de isolamento de
        /// 1 s), irmão do retículo dentro do contêiner (segundo
        /// "player-reticle"/enfeite no UXML) e filho do próprio
        /// retículo. O contêiner dirigido é reafirmado visível
        /// (display Flex + picking Ignore): quem some nos gates é só
        /// o retículo, nunca o contêiner por escrita externa.
        /// Chamado no isolamento e todo frame em DriveReticle —
        /// loops indexados sobre os poucos filhos de cada nível,
        /// escrita de estilo só em mudança, zero alocação. Sem
        /// árvore válida (contêiner fora da raiz / retículo fora do
        /// contêiner): nada a fazer aqui — quem trata é o Revalidate
        /// (fail-closed).
        /// </summary>
        private void HideDuplicateSiblings()
        {
            if (m_Root == null || m_Container == null
                || m_Reticle == null
                || m_Container.parent != m_Root
                || m_Reticle.parent != m_Container)
                return;
            int rootCount = m_Root.childCount;
            for (int i = 0; i < rootCount; i++)
            {
                var child = m_Root[i];
                if (child == m_Container)
                {
                    if (child.style.display.value != DisplayStyle.Flex)
                        child.style.display = DisplayStyle.Flex;
                }
                else if (child.style.display.value != DisplayStyle.None)
                {
                    child.style.display = DisplayStyle.None;
                }
                if (child.pickingMode != PickingMode.Ignore)
                    child.pickingMode = PickingMode.Ignore;
            }
            HideChildrenExcept(m_Container, m_Reticle);
            HideChildrenExcept(m_Reticle, null);
        }

        private static void HideChildrenExcept(
            VisualElement parent, VisualElement keeper)
        {
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                var child = parent[i];
                if (child == keeper) continue;
                if (child.style.display.value != DisplayStyle.None)
                    child.style.display = DisplayStyle.None;
                if (child.pickingMode != PickingMode.Ignore)
                    child.pickingMode = PickingMode.Ignore;
            }
        }

        /// <summary>
        /// Apresentação da mira única imposta todo frame, escrita de
        /// estilo só em divergência (caminho estável não suja
        /// layout/repaint e não aloca): raiz visível, contêiner
        /// absoluto tela-inteira centrando nos dois eixos, retículo
        /// relativo sem offsets/margens e sem crescer/encolher no
        /// flex, fundo preenchendo a caixa quadrada com tint branco
        /// (repouso do template; o cinza de cooldown é de coroutine
        /// do WeaponHUD desligado e ficaria preso), nenhum dos três
        /// com opacidade/visibilidade apagadas, transform ou
        /// picking ligado. Exigir keyword Undefined (inline com
        /// valor; Null = sem inline) faz parte da imposição: sem
        /// inline, style.X.value é o default do tipo e não o que o
        /// USS resolveu — conferir só o valor deixaria um USS
        /// deslocar/apagar a mira para sempre. Display do
        /// retículo NÃO é tocado aqui (é do predicado de
        /// DriveReticle: menu/morte/mochila/personalização/punho);
        /// raiz/contêiner em Flex com retículo oculto não desenha
        /// nada e picking Ignore não intercepta toque. Sem árvore
        /// válida: nada a fazer — quem trata é o Revalidate
        /// (fail-closed desliga o documento, e o LateUpdate nem
        /// chama DriveReticle).
        /// </summary>
        private void EnforceReticlePresentation()
        {
            if (m_Root == null || m_Container == null
                || m_Reticle == null
                || m_Container.parent != m_Root
                || m_Reticle.parent != m_Container)
                return;

            if (m_Root.style.display.keyword != StyleKeyword.Undefined
                || m_Root.style.display.value != DisplayStyle.Flex)
                m_Root.style.display = DisplayStyle.Flex;
            EnforceVisibleOpaqueUntransformed(m_Root);

            IStyle c = m_Container.style;
            if (c.position.keyword != StyleKeyword.Undefined
                || c.position.value != Position.Absolute)
                c.position = Position.Absolute;
            if (c.left.keyword != StyleKeyword.Undefined
                || c.left.value.value != 0f)
                c.left = 0f;
            if (c.top.keyword != StyleKeyword.Undefined
                || c.top.value.value != 0f)
                c.top = 0f;
            if (c.right.keyword != StyleKeyword.Auto)
                c.right = StyleKeyword.Auto;
            if (c.bottom.keyword != StyleKeyword.Auto)
                c.bottom = StyleKeyword.Auto;
            if (c.width.keyword != StyleKeyword.Undefined
                || c.width.value.unit != LengthUnit.Percent
                || c.width.value.value != 100f)
                c.width = Length.Percent(100f);
            if (c.height.keyword != StyleKeyword.Undefined
                || c.height.value.unit != LengthUnit.Percent
                || c.height.value.value != 100f)
                c.height = Length.Percent(100f);
            if (c.justifyContent.keyword != StyleKeyword.Undefined
                || c.justifyContent.value != Justify.Center)
                c.justifyContent = Justify.Center;
            if (c.alignItems.keyword != StyleKeyword.Undefined
                || c.alignItems.value != Align.Center)
                c.alignItems = Align.Center;
            // Margem/padding assimétricos deslocariam o centro do
            // conteúdo mesmo com justify/align center.
            if (c.marginLeft.keyword != StyleKeyword.Undefined
                || c.marginLeft.value.value != 0f)
                c.marginLeft = 0f;
            if (c.marginRight.keyword != StyleKeyword.Undefined
                || c.marginRight.value.value != 0f)
                c.marginRight = 0f;
            if (c.marginTop.keyword != StyleKeyword.Undefined
                || c.marginTop.value.value != 0f)
                c.marginTop = 0f;
            if (c.marginBottom.keyword != StyleKeyword.Undefined
                || c.marginBottom.value.value != 0f)
                c.marginBottom = 0f;
            if (c.paddingLeft.keyword != StyleKeyword.Undefined
                || c.paddingLeft.value.value != 0f)
                c.paddingLeft = 0f;
            if (c.paddingRight.keyword != StyleKeyword.Undefined
                || c.paddingRight.value.value != 0f)
                c.paddingRight = 0f;
            if (c.paddingTop.keyword != StyleKeyword.Undefined
                || c.paddingTop.value.value != 0f)
                c.paddingTop = 0f;
            if (c.paddingBottom.keyword != StyleKeyword.Undefined
                || c.paddingBottom.value.value != 0f)
                c.paddingBottom = 0f;
            EnforceVisibleOpaqueUntransformed(m_Container);

            IStyle r = m_Reticle.style;
            if (r.position.keyword != StyleKeyword.Undefined
                || r.position.value != Position.Relative)
                r.position = Position.Relative;
            if (r.left.keyword != StyleKeyword.Auto)
                r.left = StyleKeyword.Auto;
            if (r.top.keyword != StyleKeyword.Auto)
                r.top = StyleKeyword.Auto;
            if (r.right.keyword != StyleKeyword.Auto)
                r.right = StyleKeyword.Auto;
            if (r.bottom.keyword != StyleKeyword.Auto)
                r.bottom = StyleKeyword.Auto;
            if (r.marginLeft.keyword != StyleKeyword.Undefined
                || r.marginLeft.value.value != 0f)
                r.marginLeft = 0f;
            if (r.marginRight.keyword != StyleKeyword.Undefined
                || r.marginRight.value.value != 0f)
                r.marginRight = 0f;
            if (r.marginTop.keyword != StyleKeyword.Undefined
                || r.marginTop.value.value != 0f)
                r.marginTop = 0f;
            if (r.marginBottom.keyword != StyleKeyword.Undefined
                || r.marginBottom.value.value != 0f)
                r.marginBottom = 0f;
            // align-self/flex fora do padrão tiram o retículo do
            // centro ou deformam a caixa quadrada. Sem inline
            // (Null), quem manda é o USS: conferir o resolvido.
            if (r.alignSelf.value != Align.Auto
                || (r.alignSelf.keyword == StyleKeyword.Null
                    && m_Reticle.resolvedStyle.alignSelf != Align.Auto))
                r.alignSelf = Align.Auto;
            if (r.flexGrow.value != 0f
                || (r.flexGrow.keyword == StyleKeyword.Null
                    && m_Reticle.resolvedStyle.flexGrow != 0f))
                r.flexGrow = 0f;
            if (r.flexShrink.value != 0f
                || (r.flexShrink.keyword == StyleKeyword.Null
                    && m_Reticle.resolvedStyle.flexShrink != 0f))
                r.flexShrink = 0f;
            // Fundo: imagem preenchendo a caixa (100%×100%) e tint
            // branco — tint com alpha 0 é mira invisível mesmo com
            // display Flex e imagem certa.
            if (r.backgroundSize.keyword != StyleKeyword.Undefined
                || r.backgroundSize.value.x.unit != LengthUnit.Percent
                || r.backgroundSize.value.x.value != 100f
                || r.backgroundSize.value.y.unit != LengthUnit.Percent
                || r.backgroundSize.value.y.value != 100f)
                r.backgroundSize = new BackgroundSize(
                    Length.Percent(100f), Length.Percent(100f));
            if (r.unityBackgroundImageTintColor.keyword
                    != StyleKeyword.Undefined
                || r.unityBackgroundImageTintColor.value != Color.white)
                r.unityBackgroundImageTintColor =
                    new StyleColor(Color.white);
            EnforceVisibleOpaqueUntransformed(m_Reticle);
        }

        private static void EnforceVisibleOpaqueUntransformed(
            VisualElement element)
        {
            if (element.pickingMode != PickingMode.Ignore)
                element.pickingMode = PickingMode.Ignore;
            IStyle style = element.style;
            // Opacidade/visibilidade: display Flex com opacity 0 ou
            // visibility hidden é mira invisível em hip e ADS.
            if (style.opacity.value != 1f
                || (style.opacity.keyword == StyleKeyword.Null
                    && element.resolvedStyle.opacity != 1f))
                style.opacity = 1f;
            if (style.visibility.value != Visibility.Visible
                || (style.visibility.keyword == StyleKeyword.Null
                    && element.resolvedStyle.visibility
                        != Visibility.Visible))
                style.visibility = Visibility.Visible;
            // Transform é o caminho clássico de "mover" elemento de
            // UI Toolkit sem tocar em left/top (arrastar da
            // personalização usa translate): zerar os três.
            if (IsTranslated(style.translate.value)
                || (style.translate.keyword == StyleKeyword.Null
                    && IsTranslated(element.resolvedStyle.translate)))
                style.translate = new Translate(0f, 0f, 0f);
            if (style.rotate.value.angle.value != 0f
                || (style.rotate.keyword == StyleKeyword.Null
                    && element.resolvedStyle.rotate.angle.value != 0f))
                style.rotate = new Rotate(Angle.Degrees(0f));
            if (style.scale.value.value != Vector3.one
                || (style.scale.keyword == StyleKeyword.Null
                    && element.resolvedStyle.scale.value
                        != Vector3.one))
                style.scale = new Scale(Vector3.one);
        }

        private static bool IsTranslated(Translate translate) =>
            translate.x.value != 0f || translate.y.value != 0f
            || translate.z != 0f;

        /// <summary>
        /// Mochila aberta? Sem fachada estática: cacheia o
        /// BackpackController e procura de novo com throttle —
        /// 0,5 s enquanto ele não existir (mesmo padrão do
        /// AimButton.CanAimNow) e 1 s mesmo com cache válido, para
        /// controlador substituído sem virar fake-null (rebuild do
        /// HUD mantendo o antigo vivo) não deixar o gate lendo o
        /// IsOpen do controlador errado: mochila nova aberta com
        /// mira desenhada atrás, ou cache preso aberto escondendo a
        /// mira em hip/ADS para sempre. Busca vazia transitória não
        /// apaga cache válido (não ressuscita a mira com a mochila
        /// aberta); referência destruída volta a ser "null" do
        /// Unity e a busca recomeça. Só é chamado quando os gates
        /// anteriores já passaram (curto-circuito em DriveReticle),
        /// então menu/morte/desarmado não pagam a busca.
        /// </summary>
        private bool IsBackpackOpen()
        {
            if (Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                var found = FindFirstObjectByType<BackpackController>(
                    FindObjectsInactive.Include);
                if (found != null || m_Backpack == null)
                    m_Backpack = found;
                m_NextBackpackSearchAt = Time.unscaledTime
                    + (m_Backpack == null ? 0.5f : 1f);
            }
            return m_Backpack != null && m_Backpack.IsOpen;
        }

        /// <summary>
        /// Relê o aspect de referência do painel (referenceResolution
        /// do PanelSettings do documento: 1200×800 = 1,5 nos assets do
        /// template) para o cache. Só no poll de revalidação, nunca
        /// por frame. Sem PanelSettings/resolução válida, cai no 1,5.
        /// </summary>
        private void RefreshReferenceAspect()
        {
            var settings = m_Document != null ? m_Document.panelSettings : null;
            float aspect = settings != null
                           && settings.referenceResolution.y > 0f
                ? settings.referenceResolution.x
                  / settings.referenceResolution.y
                : 1.5f;
            // Resolução de referência quebrada (x NaN/infinito/≤0)
            // não pode envenenar o fator de tela larga todo frame.
            m_ReferenceAspect = aspect > 0f && !float.IsInfinity(aspect)
                ? aspect
                : 1.5f;
        }
    }
}
