using System.Reflection;
using Blocks.Gameplay.Shooter;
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
    ///    inativo.
    /// 3. <c>pickingMode = Ignore</c> na raiz e em TODOS os
    ///    descendentes: a mira nunca intercepta toque/clique (o
    ///    joystick, a câmera e os botões do HUD mobile recebem tudo).
    /// 4. Dirige imagem/visibilidade/tamanho a cada frame a partir do
    ///    estado real: visível armado E mirando, desde que armado
    ///    (<see cref="WeaponCardState.IsArmed"/>; desarmado/punho não
    ///    tem mira), com o slot da arma selecionado
    ///    (<c>HudInputBridge.SelectedSlot == 3</c>) E com arma atual
    ///    (<c>WeaponController.CurrentWeapon</c>). A imagem é o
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
    ///    arrastar/redimensionar) — ordem do Fabio.
    ///
    /// Auto-instalável via <c>RuntimeInitializeOnLoadMethod</c> (mesmo
    /// padrão do HudBootstrap): nenhum módulo/cena/prefab precisa ser
    /// editado. Poll barato: revalida o jogador local e reaplica o
    /// isolamento do documento a cada 0,25 s (cobre spawn/respawn/troca
    /// de personagem e qualquer coisa que religue o HUD antigo);
    /// imagem/visibilidade/tamanho só escrevem estilo quando mudam.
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
        private WeaponHUD m_WeaponHud;
        private UIDocument m_Document;
        private WeaponController m_Controller;
        private VisualElement m_Root;
        private VisualElement m_Container;
        private VisualElement m_Reticle;
        private float m_NextRevalidate;
        // Log do fail-closed já emitido neste episódio (reset ao
        // reencontrar o retículo ou ao trocar de jogador).
        private bool m_FailClosedLogged;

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

        private void LateUpdate()
        {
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
            if (Time.unscaledTime >= m_NextRevalidate || parentInvalid)
            {
                m_NextRevalidate = Time.unscaledTime + RevalidateInterval;
                Revalidate();
            }
            if (m_Reticle == null) return;
            DriveReticle();
        }

        /// <summary>
        /// (Re)liga o documento do WeaponHUD do jogador local e isola o
        /// reticle-container. Idempotente; roda no spawn e a cada 0,25 s.
        /// </summary>
        private void Revalidate()
        {
            var player = HudLocalPlayer.Object;
            if (player != m_PlayerObject)
            {
                // Spawn/respawn/troca de personagem — ou o jogador
                // simplesmente sumiu. ANTES de esquecer os campos:
                // oculta o retículo e desliga o documento antigo. O
                // objeto pode continuar vivo (pool/ownership) sem ser
                // o jogador local; sem isso a mira ficaria congelada
                // na tela, dirigida por ninguém. Se já foi destruído,
                // o == do Unity trata m_Document como nulo e o
                // retículo solto só recebe display:none (inofensivo).
                if (m_Reticle != null)
                    m_Reticle.style.display = DisplayStyle.None;
                if (m_Document != null && m_Document.enabled)
                    m_Document.enabled = false;
                m_PlayerObject = player;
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
            }
            if (player == null) return;

            if (m_WeaponHud == null)
                m_WeaponHud = player.GetComponentInChildren<WeaponHUD>(true);
            if (m_WeaponHud == null) return;
            if (m_Controller == null)
                m_Controller = player.GetComponentInChildren<WeaponController>(true);
            if (m_Document == null)
                m_Document = m_WeaponHud.GetComponent<UIDocument>();
            if (m_Document == null) return;

            // O componente do template fica desligado (sem listeners/
            // Initialize); só o documento religa, e só para o retículo.
            if (m_WeaponHud.enabled) m_WeaponHud.enabled = false;

            bool fullIsolate = Time.unscaledTime >= m_NextFullIsolate;
            if (fullIsolate)
            {
                m_NextFullIsolate = Time.unscaledTime + FullIsolateInterval;
                // Nenhum outro documento de HUD antigo do jogador local.
                foreach (var doc in player.GetComponentsInChildren<UIDocument>(true))
                {
                    if (doc != m_Document && doc.enabled) doc.enabled = false;
                }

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
                var reticle = root.Q<VisualElement>("player-reticle");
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
                if (m_Container == null || m_Reticle == null)
                {
                    // FAIL-CLOSED: sem contêiner/retículo não há como
                    // isolar a mira; documento ligado mostraria o HUD
                    // antigo inteiro. Desliga (o próximo poll tenta de
                    // novo) e loga uma vez por episódio.
                    if (m_Document.enabled) m_Document.enabled = false;
                    if (!m_FailClosedLogged)
                    {
                        m_FailClosedLogged = true;
                        Debug.LogWarning(
                            "[HudMobile][Mira] reticle-container/player-reticle " +
                            "não encontrados no WeaponHUD; documento desligado " +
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
            foreach (var child in root.Children())
            {
                bool isReticle = child == m_Container;
                var display = isReticle ? DisplayStyle.Flex : DisplayStyle.None;
                if (child.style.display.value != display)
                    child.style.display = display;
            }
            IgnorePickingRecursive(root);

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

        /// <summary>Imagem/visibilidade/tamanho a partir de HudAimState + arma atual.</summary>
        private void DriveReticle()
        {
            // Fator de tela larga, recalculado TODO frame (rotação/
            // resize entram na hora), separado do ReticleScale. O
            // PanelSettings do template é ScaleWithScreenSize com
            // match width e referência 1200×800 (aspect 1,5): a
            // escala do painel cresce com a largura, então num
            // ultrawide a mira ocuparia uma fração cada vez maior da
            // altura. Min(1, aspectReferência/aspect) compensa
            // exatamente isso — acima do aspect de referência a mira
            // mantém a mesma fração da altura; nele ou abaixo, fator
            // 1 (não amplia em tela estreita/retrato).
            float aspect = Screen.height > 0
                ? (float)Screen.width / Screen.height
                : 0f;
            float wideFactor = aspect > 0f
                ? Mathf.Min(1f, ReferenceAspect() / aspect)
                : 1f;

            var weapon = m_Controller != null ? m_Controller.CurrentWeapon : null;
            var data = weapon?.GetWeaponData();
            // Retículo visível só armado E mirando (tiro exige mira).
            // Some desarmado (punho), com item do inventário rápido
            // selecionado e morto/eliminado.
            bool visible = HudAimState.Aiming
                           && WeaponCardState.IsArmed
                           && HudInputBridge.SelectedSlot == 3
                           && !ActionButtons.ActionButtonsStateGuard
                               .LocalPlayerDeadOrAbsent
                           && data != null && data.reticleImage != null;

            if (!m_StateApplied || visible != m_AppliedVisible)
            {
                m_Reticle.style.display =
                    visible ? DisplayStyle.Flex : DisplayStyle.None;
                m_AppliedVisible = visible;
            }
            if (!visible)
            {
                m_StateApplied = true;
                return;
            }

            if (!m_StateApplied || data.reticleImage != m_AppliedImage)
            {
                m_Reticle.style.backgroundImage =
                    new StyleBackground(data.reticleImage);
                m_AppliedImage = data.reticleImage;
            }

            // Fórmula do template (UpdateReticleSpread) × escala 1,5,
            // igual nos dois eixos = proporção preservada.
            float spread = weapon is ModularWeapon modular
                ? modular.GetCurrentSpreadAngle()
                : 0f;
            float size = (data.reticleBaseSize
                          + spread * data.reticleSpreadMultiplier)
                         * ReticleScale;

            // Compensação de tela larga (ver wideFactor acima); o
            // cache m_AppliedSize detecta mudança de aspect.
            size *= wideFactor;
            if (!m_StateApplied || !Mathf.Approximately(size, m_AppliedSize))
            {
                m_Reticle.style.width = size;
                m_Reticle.style.height = size;
                m_AppliedSize = size;
            }
            m_StateApplied = true;
        }

        /// <summary>
        /// Aspect de referência do painel (referenceResolution do
        /// PanelSettings do documento: 1200×800 = 1,5 nos assets do
        /// template). Sem PanelSettings/resolução válida, cai no 1,5.
        /// </summary>
        private float ReferenceAspect()
        {
            var settings = m_Document != null ? m_Document.panelSettings : null;
            if (settings != null && settings.referenceResolution.y > 0f)
                return settings.referenceResolution.x
                       / settings.referenceResolution.y;
            return 1.5f;
        }
    }
}
