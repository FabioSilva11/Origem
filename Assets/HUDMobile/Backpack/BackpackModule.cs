using System;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.HealthInventory;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.Backpack
{
    /// <summary>
    /// Frente 5 (fase 3) — MOCHILA: botão na esquerda + painel aberto à
    /// esquerda, no NOSSO visual (escuro semitransparente calibrado do HUD,
    /// branco, bordas finas, sem neon e sem o amarelo/preto do Free Fire;
    /// a única borda amarela é a fina de "equipada", convenção já existente
    /// do HUD). A lógica fica em <see cref="BackpackController"/>.
    ///
    /// LAYOUT (frações da área segura / do painel, referência 1672×941):
    /// - Botão "BotaoMochila": 74×74 ancorado FIXO a partir do topo
    ///   (x=14, topo em y=486 da referência 1672×941 — fim do histórico de
    ///   eliminações y372–478 + 8px de vão, auditoria geométrica). Não sobe
    ///   com proporção/notch e fica fora do toque do joystick (vão ≥37,6px
    ///   no pior caso, 20:9), na faixa x&lt;130 ao lado dele, como na
    ///   referência (mochila na esquerda).
    /// - Painel "PainelMochila": encostado na esquerda, largura 62% da área
    ///   segura (como a referência), EQUIPAMENTO e ITEM simultâneos lado a
    ///   lado (não são abas que escondem um do outro); o cenário continua
    ///   visível à direita, a faixa inferior fica livre para o HP
    ///   centralizado continuar visível e a engrenagem (topo direito) não
    ///   é coberta. A partida não pausa.
    ///   - Cabeçalho: "EQUIPAMENTO" sobre a coluna de equipamento, aba
    ///     "ITEM" sobre a grade e capacidade ("3 / 12 espaços") à direita.
    ///   - Equipamento (esquerda do painel): trilho de colete/capacete/
    ///     mochila VAZIOS + cartões que espelham o card de armas (fase 4):
    ///     Principal (grande), Secundária 1 e 2 (lado a lado) e NA
    ///     MOCHILA (grande, fundo mais apagado: a arma fora do card,
    ///     guardada p/ equipar depois — no padrão, o Lança-granadas),
    ///     ícone real + nome + munição. A sincronização/arrasto fica no
    ///     controlador (WeaponCardState); aqui só geometria.
    ///   - Atributos da arma selecionada embaixo do equipamento.
    ///   - Grade de itens 3×4 à direita, com nome/quantidade reais;
    ///     embaixo, o item selecionado e a dica de arrastar.
    ///   - Aba de fechar ("‹") na borda direita do painel, no meio da
    ///     altura, como o "fechar" da referência.
    /// - Sem habilidades, sem companheiro/pet, sem acessórios de arma
    ///   (nada de mira 2x nem espaços de melhoria sob as armas).
    ///
    /// INPUT/MORTE/MENU: abrir/fechar cancela a ação em curso já no
    /// PointerDown dos botões e de novo em sanduíche na transição
    /// (ResetActionInput + HudAimState.Reset). O clique só vale se o
    /// toque que o gerou nasceu limpo e na mesma geração de jogador
    /// (token do <see cref="BackpackPointerDownInputCanceller"/>):
    /// dedo abaixado morto/no menu que renasce/volta antes do
    /// PointerUp não abre nada, e dois dedos no botão alternam uma
    /// vez só. Com o painel aberto o <see cref="BackpackStateGuard"/>
    /// repete o cancelamento em nível (FixedUpdate+Update+LateUpdate)
    /// e fecha limpo — arrasto cancelado pelo controlador, sem
    /// fantasma — se o jogador morrer/sumir (ResetAllInput) ou o
    /// menu/pause abrir (no ato do MenuStateChanged, sem esperar o
    /// próximo frame nem o EventSystem processar um arrasto atrás do
    /// menu). Morto/sem jogador/com menu aberto o botão também não
    /// abre. Predicado ou cancelamento que lança nunca impede o
    /// fechamento nem deixa a mira ligada: fail-closed contido, com
    /// log uma vez por episódio.
    ///
    /// PERSONALIZAÇÃO: elemento estável = "Backpack/BotaoMochila" (id
    /// sugerido "backpack-button", nome de reserva "BotaoMochila", pivô
    /// 0/0,5). O painel é transitório (nasce oculto) e fica fora, como o
    /// SeletorArma. A mira central não é tocada.
    /// </summary>
    [HudModule(66)]
    public sealed class BackpackModule : IHudModule
    {
        // Painel: largura em fração da área segura.
        private const float PanelWidthFraction = 0.62f;

        // Colunas dentro do painel (frações da largura do painel).
        private const float RailLeft = 0.020f;
        private const float RailRight = 0.145f;
        private const float WeaponLeft = 0.165f;
        private const float WeaponRight = 0.580f;
        private const float GridLeft = 0.625f;
        private const float GridRight = 0.980f;

        private static readonly Color CardBackground =
            new Color(0f, 0f, 0f, 0.30f);
        private static readonly Color EmptySlotBackground =
            new Color(0f, 0f, 0f, 0.22f);
        private static readonly Color TabBackground =
            new Color(1f, 1f, 1f, 0.16f);

        // Cópia construída (contrato IHudModule: Build repetido,
        // reentrante ou com root novo deixa exatamente UMA cópia
        // viva; a instância do módulo pode ser descartada após o
        // Build, então o registro é estático). Sem isto, retry do
        // bootstrap/Init duplicado empilhava botão, painel,
        // controlador e guarda: duas guardas cancelando em nível,
        // dois painéis disputando raycast/arrasto e o botão de cima
        // alternando um controlador enquanto o outro seguia vivo
        // atrás. Root null criava a cópia órfã fora de qualquer
        // canvas, com guarda assinada no menu.
        private static RectTransform s_BuiltRoot;
        private static BackpackController s_BuiltController;
        private static BackpackStateGuard s_BuiltGuard;
        private static GameObject s_BuiltButton;
        private static GameObject s_BuiltPanel;

        // Build em andamento + root pedido por um Build reentrante
        // (assinante de Init/OnEnable/OnDestroy reconstruindo o HUD
        // no meio deste Build): reentrante vira pedido — mesmo root,
        // o externo já satisfaz; root diferente, o externo repete
        // p/ ele ao terminar (teto de passadas p/ OnDestroy que
        // reconstrói sem parar não prender o Build).
        private static bool s_Building;
        private static RectTransform s_PendingRoot;

        // Época de estado aberto/fechado: sobe em TODA transição
        // (Toggle/Close deste arquivo, fechamento da guarda,
        // destruição de cópia/fantasma e flip externo observado
        // por um canceller). O token do toque amarra a época do
        // PointerDown: dedo segurado através de abrir+fechar (ou
        // fechar+reabrir) volta ao mesmo booleano, mas não à
        // mesma época — sem isto o Click velho alternava um
        // painel que já tinha trocado de estado duas vezes no
        // meio do toque (ABA).
        private static int s_StateEpoch;

        internal static int StateEpoch => s_StateEpoch;

        internal static void BumpStateEpoch()
        {
            unchecked { s_StateEpoch++; }
        }

        public void Build(RectTransform root)
        {
            // Root null/destruído: no-op sem lançar e sem se marcar
            // como construído (contrato IHudModule).
            if (root == null) return;
            if (s_Building)
            {
                s_PendingRoot = root;
                return;
            }
            s_Building = true;
            try
            {
                for (int pass = 0; pass < 4; pass++)
                {
                    s_PendingRoot = null;
                    BuildCore(root);
                    RectTransform pending = s_PendingRoot;
                    if (pending == null || pending == root) break;
                    root = pending;
                }
            }
            finally
            {
                s_Building = false;
                s_PendingRoot = null;
            }
        }

        private static void BuildCore(RectTransform root)
        {
            if (root == null) return;
            // Root É a cópia ou está DENTRO dela (reparentamento
            // estranho): destruir/reconstruir mataria o próprio
            // root; manter a cópia é o fail-safe, o próximo Build
            // com root válido decide.
            if (s_BuiltRoot != null && root.IsChildOf(s_BuiltRoot))
                return;
            // Root DENTRO de fantasma sem dono (painel/botão de
            // cópia não registrada, renomeada ou não): construir
            // aqui dentro nascia sob painel oculto e a guarda/
            // controlador do fantasma seguiam vivos alternando a
            // cópia nova. Fail-safe: não constrói; o próximo
            // Build com root válido destrói o fantasma e decide.
            if (IsInsideGhostCopy(root)) return;
            // Root É peça nossa (botão/painel/aba/cartão): idem,
            // construir dentro da peça é sempre root errado.
            if (root.GetComponent<BackpackPointerDownInputCanceller>()
                    != null
                || root.GetComponent<BackpackDraggable>() != null)
                return;
            // Root carrega controlador/guarda sem dono (root do
            // fantasma passado como root do Build, ou componente
            // avulso no root do HUD): sem remover, o fantasma
            // seguia vivo ao lado da cópia nova — guarda
            // cancelando em nível e fechando por cima dela.
            // Remove só os componentes (o root é do chamador) e
            // as peças dele saem na varredura de fantasmas.
            bool destroyedGhost = StripGhostComponentsOnRoot(root);
            // Fantasmas diretos sob o root (cópia duplicada que
            // sobreviveu sem dono no registro — domain reload sem
            // reset, prefab, Build de outro dono): sem isto o
            // Build empilhava uma segunda cópia e duas guardas/
            // painéis disputavam raycast, arrasto e cancelamento
            // em nível, com o botão de cima alternando um
            // controlador e o outro vivo atrás.
            destroyedGhost = DestroyGhostCopies(root) || destroyedGhost;
            // O OnDestroy síncrono do fantasma pode ter destruído
            // o próprio root; construir sob morto lançaria.
            if (root == null) return;
            RepairDisabledParts(root);
            if (root == null) return;
            // Já construída, viva e íntegra sob ESTE root: mantém
            // a cópia (destruir/recriar a cada Build repetido
            // piscaria o botão e fecharia um painel aberto) —
            // caminho rápido sem alocação.
            if (IsBuiltCopyIntact() && s_BuiltRoot.IsChildOf(root))
            {
                // O fechamento do fantasma religa os controles de
                // gameplay; com ESTE painel aberto eles têm de
                // seguir cancelados já, sem esperar o próximo
                // Enforce da guarda.
                if (destroyedGhost && s_BuiltController.IsOpen)
                    CancelGameplayInput(SafeIsDeadOrAbsent());
                return;
            }
            // Cópia parcial (controlador/guarda/botão/painel
            // destruídos ou escapados p/ fora do root do módulo,
            // root do módulo desligado), sob outro root, ou só
            // sobreviventes no registro com o root do módulo já
            // destruído: sai inteira antes de construir a nova,
            // p/ nunca coexistirem duas. O teste é por qualquer
            // peça viva, não só s_BuiltRoot: botão/painel
            // reparentados p/ fora sobrevivem à destruição do
            // root do módulo e, sem esta limpeza, ficavam órfãos
            // tocáveis ao lado da cópia nova.
            if (s_BuiltRoot != null || s_BuiltController != null
                || s_BuiltGuard != null || s_BuiltButton != null
                || s_BuiltPanel != null)
            {
                DestroyBuiltCopy();
                if (root == null) return;
                // Fantasma que segurava peça registrada escapada
                // foi poupado na primeira varredura (não matar o
                // contêiner com a peça dentro); sem a peça, ele
                // sai agora, antes de a cópia nova nascer ao
                // lado dele.
                DestroyGhostCopies(root);
                if (root == null) return;
            }

            var moduleRoot = HudTheme.Rect(root, "Backpack",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Registra já na criação: se o Build lançar no meio, a
            // cópia parcial fica registrada (não íntegra, falta a
            // guarda) e o retry a destrói em vez de empilhar outra.
            s_BuiltRoot = moduleRoot;
            var controller =
                moduleRoot.gameObject.AddComponent<BackpackController>();
            s_BuiltController = controller;
            var view = new BackpackView { Root = moduleRoot };

            BuildOpenButton(moduleRoot, controller);
            // Registra botão/painel assim que existem (não só no
            // fim): se Init/guarda lançar e um handler reparentar
            // uma peça p/ fora, o retry a enxerga no registro e a
            // destrói junto, em vez de deixá-la órfã tocável.
            Transform builtButton = moduleRoot.Find("BotaoMochila");
            s_BuiltButton = builtButton != null
                ? builtButton.gameObject : null;
            BuildPanel(moduleRoot, controller, view);
            s_BuiltPanel = view.Panel;

            controller.Init(view);
            // Guarda no MESMO root (sempre ativo, painel aberto ou
            // não): é ele que fecha em morte/menu e mantém o input
            // zerado em nível com o painel aberto. Init depois do
            // controlador p/ nunca vigiar uma view pela metade.
            var guard = moduleRoot.gameObject
                .AddComponent<BackpackStateGuard>();
            guard.Init(controller);
            s_BuiltGuard = guard;
        }

        // Íntegra = peças vivas E ainda dentro da cópia:
        // controlador/guarda no root do módulo, botão/painel
        // sob ele. Só não-null deixava passar peça reparentada
        // p/ outro canvas (painel órfão bloqueando raycast,
        // botão alternando fora da cópia) e o Build repetido
        // eternizava o arranjo quebrado. Estado de exibição
        // (painel oculto fechado, botão oculto por
        // personalização) NÃO invalida; enabled de
        // controlador/guarda é reparado em RepairDisabledParts,
        // não aqui.
        private static bool IsBuiltCopyIntact() =>
            s_BuiltRoot != null
            && s_BuiltRoot.gameObject.activeSelf
            && s_BuiltController != null
            && s_BuiltController.transform == s_BuiltRoot
            && s_BuiltGuard != null
            && s_BuiltGuard.transform == s_BuiltRoot
            && s_BuiltButton != null
            && s_BuiltButton.transform.IsChildOf(s_BuiltRoot)
            && s_BuiltPanel != null
            && s_BuiltPanel.transform.IsChildOf(s_BuiltRoot);

        // Controlador/guarda desligados por fora: a guarda
        // desligada fecha o painel no OnDisable, mas sem reparo
        // o botão reabria a mochila SEM guarda — sem
        // cancelamento em nível e sem fechar em morte/menu até
        // um rebuild que o caminho rápido nunca fazia. Religa
        // no lugar (preserva painel/layout) só com a cópia
        // contida; o OnEnable síncrono pode destruir peças, e
        // quem chama revalida com IsBuiltCopyIntact depois.
        private static void RepairDisabledParts(RectTransform root)
        {
            // Só a cópia sob ESTE root: a de outro root sai
            // inteira logo abaixo, religar antes só dispararia
            // OnEnable à toa numa cópia morrendo.
            if (!IsBuiltCopyIntact()
                || !s_BuiltRoot.IsChildOf(root)) return;
            if (s_BuiltController != null
                && !s_BuiltController.enabled)
                s_BuiltController.enabled = true;
            if (s_BuiltGuard != null && !s_BuiltGuard.enabled)
                s_BuiltGuard.enabled = true;
        }

        // Root dentro de cópia sem dono: algum ancestral carrega
        // controlador/guarda/canceller/arrastável nosso e não é
        // a cópia registrada (essa já retornou antes). Só sobe
        // a cadeia de pais (profundidade do HUD), sem busca.
        private static bool IsInsideGhostCopy(RectTransform root)
        {
            for (Transform p = root.parent; p != null; p = p.parent)
            {
                if (p == s_BuiltRoot) return false;
                if (p.GetComponent<BackpackController>() != null
                    || p.GetComponent<BackpackStateGuard>() != null
                    || p.GetComponent<
                        BackpackPointerDownInputCanceller>() != null
                    || p.GetComponent<BackpackDraggable>() != null)
                    return true;
            }
            return false;
        }

        // Controlador/guarda sem dono no próprio root: guarda
        // primeiro (o OnDestroy dela fecha limpo e cancela o
        // arrasto), controlador depois. Peças (botão/painel)
        // saem na varredura de fantasmas logo em seguida.
        private static bool StripGhostComponentsOnRoot(
            RectTransform root)
        {
            var guard = root.GetComponent<BackpackStateGuard>();
            var controller = root.GetComponent<BackpackController>();
            if (guard == null && controller == null) return false;
            if (guard != null)
                UnityEngine.Object.DestroyImmediate(guard);
            if (root == null) return true;
            if (controller != null)
                UnityEngine.Object.DestroyImmediate(controller);
            BumpStateEpoch();
            return true;
        }

        // Cópias sem dono penduradas direto no root (é onde o
        // Build pendura a cópia), identificadas por COMPONENTE,
        // não por nome: cópia renomeada ("Backpack (Clone)",
        // rename da personalização) escapava da exigência de
        // nome "Backpack" e seguia viva — guarda cancelando em
        // nível, painel disputando raycast/arrasto e botão
        // alternando um controlador fantasma ao lado da cópia
        // nova. Três formas, todas só em filhos diretos:
        // - carrega controlador/guarda nosso (root do módulo,
        //   renomeado ou não): é cópia, sai inteira;
        // - é peça nossa escapada (botão/painel/aba/cartão,
        //   renomeados ou não): sai a peça;
        // - contêiner sem controlador/guarda cujos filhos são
        //   TODOS peças nossas (parcial com controlador/guarda
        //   já destruídos e painel aberto bloqueando raycast).
        // Contêiner estrangeiro com conteúdo misto, ou segurando
        // peça REGISTRADA escapada, nunca sai aqui: a peça
        // registrada é do DestroyBuiltCopy, e matar o contêiner
        // levaria módulos alheios junto. Custo só no Build
        // (nunca por frame): GetComponent nos filhos diretos e
        // netos, sem alocação nem busca na cena.
        private static bool DestroyGhostCopies(RectTransform root)
        {
            bool destroyed = false;
            // While com teto recalculado: o OnDestroy síncrono de
            // um fantasma pode destruir irmãos e encolher
            // childCount abaixo do índice corrente.
            int i = root.childCount - 1;
            while (i >= 0)
            {
                if (root == null) break;
                if (i >= root.childCount) i = root.childCount - 1;
                if (i < 0) break;
                Transform child = root.GetChild(i);
                i--;
                if (child == s_BuiltRoot) continue;
                if (!IsGhostChild(child)) continue;
                UnityEngine.Object.DestroyImmediate(child.gameObject);
                destroyed = true;
                if (root == null) break;
            }
            // Token segurado em botão sobrevivente não atravessa
            // a destruição de um fantasma (estado pode ter
            // flipado no fechamento síncrono dele).
            if (destroyed) BumpStateEpoch();
            return destroyed;
        }

        private static bool IsGhostChild(Transform child)
        {
            // Peça registrada escapada p/ dentro deste filho (ou
            // ele próprio): quem destrói é o DestroyBuiltCopy.
            if (s_BuiltButton != null
                && s_BuiltButton.transform.IsChildOf(child))
                return false;
            if (s_BuiltPanel != null
                && s_BuiltPanel.transform.IsChildOf(child))
                return false;
            if (child.GetComponent<BackpackController>() != null
                || child.GetComponent<BackpackStateGuard>() != null)
                return true;
            if (IsBackpackPiece(child)) return true;
            if (child.childCount == 0) return false;
            for (int j = 0; j < child.childCount; j++)
            {
                if (!IsBackpackPiece(child.GetChild(j)))
                    return false;
            }
            return true;
        }

        // Peça nossa mesmo renomeada: nome conhecido OU
        // componente que só a mochila tem nela mesma (canceller
        // no botão/aba de fechar, arrastável no cartão). Painel
        // renomeado não carrega componente próprio: reconhece
        // pela aba de fechar (nome) ou pelos cartões arrastáveis
        // nos slots/células (netos). Filho direto com canceller
        // NÃO identifica o pai como peça: contêiner estrangeiro
        // segurando um botão escapado seria destruído inteiro
        // junto com o módulo alheio — esse resíduo contrived
        // fica, matar módulo alheio é pior.
        private static bool IsBackpackPiece(Transform t)
        {
            if (t.name == "BotaoMochila" || t.name == "PainelMochila"
                || t.name == "BotaoFecharMochila")
                return true;
            if (t.GetComponent<BackpackPointerDownInputCanceller>()
                    != null
                || t.GetComponent<BackpackDraggable>() != null)
                return true;
            // Painel intacto tem 16 cartões (4 armas + 12 itens);
            // exigir vários evita condenar contêiner alheio com
            // um cartão escapado num subgrupo.
            int cards = 0;
            for (int j = 0; j < t.childCount; j++)
            {
                Transform c = t.GetChild(j);
                if (c.name == "BotaoFecharMochila") return true;
                for (int k = 0; k < c.childCount; k++)
                {
                    if (c.GetChild(k)
                            .GetComponent<BackpackDraggable>() != null
                        && ++cards >= 4)
                        return true;
                }
            }
            return false;
        }

        private static void DestroyBuiltCopy()
        {
            RectTransform old = s_BuiltRoot;
            GameObject button = s_BuiltButton;
            GameObject panel = s_BuiltPanel;
            // Limpa o registro ANTES: o OnDestroy síncrono da
            // guarda fecha a mochila e pode disparar Build
            // reentrante, que não pode enxergar a cópia morrendo
            // como a cópia viva.
            s_BuiltRoot = null;
            s_BuiltController = null;
            s_BuiltGuard = null;
            s_BuiltButton = null;
            s_BuiltPanel = null;
            if (old != null) UnityEngine.Object.DestroyImmediate(
                old.gameObject);
            // Peça escapada (reparentada p/ fora antes) sobrevive
            // à destruição do root do módulo: sai junto, senão o
            // botão/painel órfão segue tocável ao lado da cópia
            // nova. Peça que estava dentro já é fake-null aqui.
            // Depois do root de propósito: a guarda/controlador
            // fecham e cancelam arrasto antes de o painel sumir.
            if (button != null) UnityEngine.Object.DestroyImmediate(
                button);
            if (panel != null) UnityEngine.Object.DestroyImmediate(
                panel);
            // Token segurado em qualquer botão sobrevivente morre
            // com a cópia: a nova nasce fechada e toque velho não
            // alterna a cópia nova.
            BumpStateEpoch();
        }

        // ------------------------------------------------------------------ abrir/fechar sem input preso

        /// <summary>
        /// Abrir OU fechar cancela tiro, mira e corrida e não deixa
        /// input preso: limpa a ponte ANTES da transição (nenhum frame
        /// atira/mira/corre com a mochila trocando de estado) e DEPOIS
        /// dela (o controlador desliga os controles ao abrir e religa
        /// ao fechar — qualquer latch que um OnEnable/OnDisable desses
        /// controles religue no caminho é apagado aqui; dedo que
        /// continua abaixado não retoma nada, precisa levantar e tocar
        /// de novo, mesma semântica dos watchdogs dos botões). O
        /// finally garante o cancelamento de saída mesmo se a
        /// transição lançar. Redundante de propósito com o
        /// ClearBridgeInput/SetAiming do controlador: se um dos dois
        /// caminhos mudar, o outro continua segurando a regra.
        /// CrouchToggled fica intacto (postura, não ação em curso —
        /// mesmo critério do controlador e da guarda de menu).
        /// </summary>
        private static void ToggleBackpack(BackpackController controller,
            BackpackPointerDownInputCanceller press)
        {
            bool wasOpen = controller != null && controller.IsOpen;
            // O clique só alterna se o toque nasceu neste estado
            // (aberto/fechado), na mesma geração de jogador e — p/
            // abrir — limpo (vivo e em Playing já no PointerDown).
            // Sem token válido (dedo que atravessou morte/respawn/
            // menu, segundo dedo, clique sem toque) nada abre nem
            // fecha: só cancela, e exige levantar e tocar de novo.
            // Fechar não exige toque limpo: fechar é sempre seguro.
            if (press == null || !press.ConsumePress(requireClean: !wasOpen))
            {
                CancelGameplayInput(SafeIsDeadOrAbsent());
                return;
            }
            if (controller == null)
            {
                CancelGameplayInput(SafeIsDeadOrAbsent());
                return;
            }
            if (!wasOpen && !CanOpenNow())
            {
                // Morto, sem jogador local ou menu/pause aberto: não
                // abre (o HUD pode seguir tocável atrás do menu e o
                // botão continua visível com o jogador morto) e o
                // toque não religa nada — só cancela o que houver.
                CancelGameplayInput(SafeIsDeadOrAbsent());
                return;
            }
            bool all = SafeIsDeadOrAbsent();
            CancelGameplayInput(all);
            try { controller.Toggle(); }
            finally
            {
                // Transição (ou tentativa que flipou no meio e
                // lançou): token de outro dedo segurado não
                // atravessa p/ alternar de volta no Click dele.
                BumpStateEpoch();
                CancelGameplayInput(all);
            }
        }

        /// <summary>
        /// Clique na aba de fechar: mesmo token do abrir (toque na
        /// mesma geração, com o painel aberto já no PointerDown),
        /// sem exigir toque limpo — morreu entre o Down e o Up, a
        /// guarda já fechou e o clique velho não fecha um painel
        /// reaberto depois; segue aberto morto (guarda ainda não
        /// rodou neste frame), fecha com ResetAllInput.
        /// </summary>
        private static void CloseFromTab(BackpackController controller,
            BackpackPointerDownInputCanceller press)
        {
            if (press == null || !press.ConsumePress(requireClean: false))
            {
                CancelGameplayInput(SafeIsDeadOrAbsent());
                return;
            }
            CloseBackpack(controller, SafeIsDeadOrAbsent());
        }

        internal static void CloseBackpack(
            BackpackController controller, bool all)
        {
            CancelGameplayInput(all);
            try
            {
                if (controller != null) controller.Close();
            }
            finally
            {
                BumpStateEpoch();
                CancelGameplayInput(all);
            }
        }

        /// <summary>
        /// Pode abrir agora: jogador local vivo (mesma leitura do
        /// BackpackDraggable/DeathHud — estado inativo ou vida zerada
        /// com máximo conhecido é morte; vida indisponível no spawn
        /// não é) e fora do menu/pause. Sem GameManager na cena,
        /// IsGameplayInputAllowed é verdadeiro e nada muda.
        /// Fail-closed: predicado que lança = não pode abrir.
        /// </summary>
        internal static bool CanOpenNow()
        {
            try
            {
                return TryIsDeadOrAbsent(out bool deadOrAbsent)
                    && !deadOrAbsent
                    && GameManager.IsGameplayInputAllowed;
            }
            catch (Exception e)
            {
                LogPredicateErrorOnce(e);
                return false;
            }
        }

        /// <summary>
        /// Morto/sem jogador p/ escolher a semântica do cancelamento
        /// (all). Predicado que lança devolve false (ResetActionInput,
        /// agachar preservado) — mesma escolha fail-closed da guarda
        /// de menu do bootstrap, que também não levanta o jogador por
        /// erro de leitura. Quem precisa distinguir erro de "vivo"
        /// (guarda: erro fecha o painel) usa TryIsDeadOrAbsent.
        /// </summary>
        internal static bool SafeIsDeadOrAbsent() =>
            TryIsDeadOrAbsent(out bool deadOrAbsent) && deadOrAbsent;

        internal static bool TryIsDeadOrAbsent(out bool deadOrAbsent)
        {
            try
            {
                deadOrAbsent = IsDeadOrAbsent();
                s_PredicateErrorLogged = false;
                return true;
            }
            catch (Exception e)
            {
                deadOrAbsent = false;
                LogPredicateErrorOnce(e);
                return false;
            }
        }

        private static bool s_PredicateErrorLogged;

        private static void LogPredicateErrorOnce(Exception e)
        {
            if (s_PredicateErrorLogged) return;
            s_PredicateErrorLogged = true;
            Debug.LogError(
                $"[HudMobile] Predicado de morte/menu da mochila lançou; " +
                $"fail-closed (não abre, painel fecha): {e}");
        }

        private static bool IsDeadOrAbsent()
        {
            if (!HudLocalPlayer.Exists) return true;
            var state = HudLocalPlayer.State;
            if (state != null && !state.IsActive) return true;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return maxHealth > 0f && health <= 0f;
        }

        /// <summary>
        /// all=false: semântica de mochila/menu (ResetActionInput,
        /// CrouchToggled preservado). all=true: semântica de
        /// morte/sem jogador (ResetAllInput, levanta do agachar —
        /// respawn exige toque novo em tudo, igual à guarda de
        /// morte/menu do bootstrap).
        /// </summary>
        internal static void CancelGameplayInput(bool all)
        {
            // Contido passo a passo (padrão da guarda de menu do
            // bootstrap): um passo que lança não pode impedir os
            // outros nem quem chamou — sem isto, exceção no primeiro
            // reset deixava a mira ligada e, no CloseBackpack, o
            // painel aberto p/ sempre com a guarda relançando todo
            // frame. Log uma vez por episódio: a guarda chama em
            // nível (Fixed/Update/Late) com o painel aberto.
            bool ok = ResetBridgeContained(all);
            // A ponte só tem o ESPELHO da mira (a assembly dela não
            // enxerga HudAimState): sem este Reset, Aiming seguiria
            // ligado, sem AimingChanged e sem sair do ADS. No meio do
            // sanduíche de propósito: assinante do evento já vê os
            // latches limpos e qualquer latch que ele religue de
            // forma síncrona morre no segundo reset. Idempotente: já
            // sem mira, não dispara evento.
            try { HudAimState.Reset(); }
            catch (Exception e) { ok = false; LogCancelErrorOnce(e); }
            ok = ResetBridgeContained(all) && ok;
            if (ok) s_CancelErrorLogged = false;
        }

        private static bool s_CancelErrorLogged;

        private static bool ResetBridgeContained(bool all)
        {
            // Ponto único da ponte: tiro, espelho da mira, corrida
            // (+ exausto e âncora do joystick), Move, delta de look
            // acumulado e posse do giro — a limpeza à mão anterior
            // esquecia posse/âncora/exausto.
            try
            {
                if (all) HudInputBridge.ResetAllInput();
                else HudInputBridge.ResetActionInput();
                return true;
            }
            catch (Exception e)
            {
                LogCancelErrorOnce(e);
                return false;
            }
        }

        private static void LogCancelErrorOnce(Exception e)
        {
            if (s_CancelErrorLogged) return;
            s_CancelErrorLogged = true;
            Debug.LogError(
                $"[HudMobile] Cancelamento de input da mochila lançou; " +
                $"demais passos seguem (fechamento não é impedido): {e}");
        }

        // ------------------------------------------------------------------ botão de abrir

        private static void BuildOpenButton(RectTransform parent,
            BackpackController controller)
        {
            // Nome estável p/ personalização: Backpack/BotaoMochila.
            // Ancorado do topo: topo em y=486 (fim do feed + 8), x=14.
            var button = HudTheme.RectAt(parent, "BotaoMochila",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(74f, 74f), new Vector2(14f, -486f));
            var background = AddSlicedImage(button, HealthInventoryIcons.Panel,
                HealthInventoryModule.PanelBackground, raycast: true);
            var uiButton = button.gameObject.AddComponent<Button>();
            uiButton.transition = Selectable.Transition.None;
            uiButton.navigation = new Navigation { mode = Navigation.Mode.None };
            uiButton.targetGraphic = background;
            // Cancela já no PointerDown, não só no Click (que só vem
            // no PointerUp): outro dedo segurando tiro/joystick/mira
            // para no ato de tocar p/ abrir, sem atirar/mover durante
            // o toque. Deslizar p/ fora e não abrir também não retoma
            // nada — exige levantar e tocar de novo. O mesmo
            // componente guarda o token do toque que o Click consome.
            var press = button.gameObject
                .AddComponent<BackpackPointerDownInputCanceller>();
            press.Init(controller);
            uiButton.onClick.AddListener(
                () => ToggleBackpack(controller, press));

            var iconRect = HudTheme.Rect(button, "Icone",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-23f, -52f), new Vector2(23f, -6f));
            AddPlainImage(iconRect, BackpackIcons.Backpack, Color.white);

            var labelRect = HudTheme.Rect(button, "Rotulo",
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(2f, 5f), new Vector2(-2f, 23f));
            HudTheme.AddText(labelRect, "Mochila", 13,
                TextAnchor.MiddleCenter, HudTheme.TextWhite);

            var border = HudTheme.Rect(button, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(border, HealthInventoryIcons.BorderThin,
                HealthInventoryModule.BorderColor, raycast: false);
        }

        // ------------------------------------------------------------------ painel

        private static void BuildPanel(RectTransform parent,
            BackpackController controller, BackpackView view)
        {
            // Faixa inferior livre (8,5%): o HP centralizado embaixo
            // continua visível com a mochila aberta.
            var panel = HudTheme.Rect(parent, "PainelMochila",
                new Vector2(0f, 0.085f), new Vector2(PanelWidthFraction, 1f),
                Vector2.zero, Vector2.zero);
            view.Panel = panel.gameObject;
            // Fundo do painel reivindica os toques da sua área.
            AddSlicedImage(panel, HealthInventoryIcons.Panel,
                HealthInventoryModule.PanelBackground, raycast: true);
            var panelBorder = HudTheme.Rect(panel, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(panelBorder, HealthInventoryIcons.BorderThin,
                HealthInventoryModule.BorderColor, raycast: false);

            BuildHeader(panel, view);
            BuildEmptyRail(panel);
            BuildWeaponSlots(panel, controller, view);
            BuildAttributes(panel, view);
            BuildItemGrid(panel, controller, view);
            BuildItemInfo(panel, view);
            BuildCloseTab(panel, controller);

            panel.gameObject.SetActive(false); // nasce oculto; botão abre
        }

        private static void BuildHeader(RectTransform panel, BackpackView view)
        {
            var titleRect = Rect(panel, "TituloEquipamento",
                RailLeft, 0.935f, WeaponRight, 0.985f);
            HudTheme.AddText(titleRect, "EQUIPAMENTO", 26,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            // Aba ITEM sobre a grade (como na referência, as duas colunas
            // ficam visíveis juntas).
            var tab = Rect(panel, "AbaItem", GridLeft, 0.938f, 0.790f, 0.982f);
            AddSlicedImage(tab, HealthInventoryIcons.Panel, TabBackground,
                raycast: false);
            var tabBorder = HudTheme.Rect(tab, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(tabBorder, HealthInventoryIcons.BorderThin,
                HealthInventoryModule.BorderColor, raycast: false);
            var tabText = HudTheme.Rect(tab, "Texto",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddText(tabText, "ITEM", 24,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            var capacityRect = Rect(panel, "Capacidade",
                0.800f, 0.938f, GridRight, 0.982f);
            // Capacidade vem da grade (3×4 = 12), nunca de literal solto:
            // o controlador sobrescreve o "usados" ao abrir e no poll.
            view.Capacity = HudTheme.AddText(capacityRect,
                $"0 / {BackpackController.GridCellCount} espaços",
                20, TextAnchor.MiddleRight, HudTheme.TextWhite);

            // Divisória vertical entre equipamento e itens.
            var divider = Rect(panel, "Divisoria",
                0.600f, 0.030f, 0.602f, 0.925f);
            var dividerImage = divider.gameObject.AddComponent<Image>();
            dividerImage.color = new Color(1f, 1f, 1f, 0.14f);
            dividerImage.raycastTarget = false;
        }

        /// <summary>Colete/capacete/mochila: vazios (template sem armadura).</summary>
        private static void BuildEmptyRail(RectTransform panel)
        {
            string[] names = { "SlotColete", "SlotCapacete", "SlotMochila" };
            string[] labels = { "Colete", "Capacete", "Mochila" };
            Sprite[] icons =
            {
                BackpackIcons.Vest, BackpackIcons.Helmet, BackpackIcons.Backpack,
            };
            // Linhas alinhadas aos cartões de arma (topo -> baixo).
            float[] tops = { 0.920f, 0.725f, 0.530f };
            float[] bottoms = { 0.740f, 0.545f, 0.400f };

            for (int i = 0; i < names.Length; i++)
            {
                var slot = Rect(panel, names[i],
                    RailLeft, bottoms[i], RailRight, tops[i]);
                AddSlicedImage(slot, HealthInventoryIcons.Panel,
                    EmptySlotBackground, raycast: false);
                var border = HudTheme.Rect(slot, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                AddSlicedImage(border, HealthInventoryIcons.BorderThin,
                    HealthInventoryModule.BorderColor, raycast: false);

                var iconRect = HudTheme.Rect(slot, "Icone",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(-34f, -18f), new Vector2(34f, 50f));
                // Apagado: slot vazio, sem item nem stat inventado.
                AddPlainImage(iconRect, icons[i],
                    new Color(1f, 1f, 1f, 0.38f));

                var labelRect = HudTheme.Rect(slot, "Rotulo",
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(2f, 22f), new Vector2(-2f, 42f));
                HudTheme.AddText(labelRect, labels[i], 14,
                    TextAnchor.MiddleCenter, HudTheme.TextDim);
                var emptyRect = HudTheme.Rect(slot, "Vazio",
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(2f, 4f), new Vector2(-2f, 22f));
                HudTheme.AddText(emptyRect, "vazio", 12,
                    TextAnchor.MiddleCenter,
                    new Color(1f, 1f, 1f, 0.45f));
            }
        }

        private static void BuildWeaponSlots(RectTransform panel,
            BackpackController controller, BackpackView view)
        {
            // Espelho do card: Principal (grande), Secundária 1/2 lado a
            // lado, NA MOCHILA (guardada, grande) embaixo.
            float[] lefts = { WeaponLeft, WeaponLeft, 0.380f, WeaponLeft };
            float[] rights = { WeaponRight, 0.365f, WeaponRight, WeaponRight };
            float[] tops = { 0.920f, 0.725f, 0.725f, 0.530f };
            float[] bottoms = { 0.740f, 0.545f, 0.545f, 0.400f };
            string[] names =
            {
                "SlotArmaPrincipal", "SlotArmaSecundaria1",
                "SlotArmaSecundaria2", "SlotArmaGuardada",
            };

            for (int i = 0; i < BackpackController.WeaponSlotCount; i++)
            {
                var slot = Rect(panel, names[i],
                    lefts[i], bottoms[i], rights[i], tops[i]);
                // Fundo do slot (área de soltar o arrasto).
                AddSlicedImage(slot, HealthInventoryIcons.Panel,
                    EmptySlotBackground, raycast: true);

                var card = HudTheme.Rect(slot, "Cartao",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                // Guardada: fundo mais apagado (fora do card, na mochila).
                var cardBackground = AddSlicedImage(card,
                    HealthInventoryIcons.Panel,
                    i == 3 ? EmptySlotBackground : CardBackground,
                    raycast: true);

                var captionRect = HudTheme.Rect(card, "Posicao",
                    new Vector2(0f, 1f), new Vector2(0.6f, 1f),
                    new Vector2(12f, -30f), new Vector2(0f, -6f));
                var caption = HudTheme.AddText(captionRect, "", 14,
                    TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Bold);

                var ammoRect = HudTheme.Rect(card, "Municao",
                    new Vector2(0.6f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -34f), new Vector2(-12f, -4f));
                var ammo = HudTheme.AddText(ammoRect, "--/--", 22,
                    TextAnchor.MiddleRight, HudTheme.TextWhite,
                    FontStyle.Bold);

                // Ícone REAL da arma (WeaponData.weaponIcon), sem deformar.
                // Principal e guardada são largas; secundárias, estreitas.
                bool large = i == 0 || i == 3;
                var iconRect = HudTheme.Rect(card, "Icone",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(large ? -150f : -85f, large ? -42f : -34f),
                    new Vector2(large ? 150f : 85f, large ? 42f : 30f));
                var icon = AddPlainImage(iconRect,
                    HealthInventoryIcons.Rifle, Color.white);
                icon.preserveAspect = true;

                var nameRect = HudTheme.Rect(card, "Nome",
                    new Vector2(0f, 0f), new Vector2(0.65f, 0f),
                    new Vector2(12f, 6f), new Vector2(0f, 34f));
                var name = HudTheme.AddText(nameRect, "Arma", 20,
                    TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

                var tagRect = HudTheme.Rect(card, "Equipada",
                    new Vector2(0.65f, 0f), new Vector2(1f, 0f),
                    new Vector2(0f, 6f), new Vector2(-12f, 34f));
                var tag = HudTheme.AddText(tagRect, "", 13,
                    TextAnchor.MiddleRight, HudTheme.SelectedBorder,
                    FontStyle.Bold);

                var borderRect = HudTheme.Rect(card, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var border = AddSlicedImage(borderRect,
                    HealthInventoryIcons.BorderThin,
                    HealthInventoryModule.BorderColor, raycast: false);

                var draggable = card.gameObject.AddComponent<BackpackDraggable>();
                draggable.IsWeapon = true;
                draggable.Index = i;
                draggable.Init(controller, card, panel);
                _ = cardBackground;

                view.WeaponSlots[i] = new BackpackWeaponSlotView
                {
                    Slot = slot,
                    Card = card,
                    Icon = icon,
                    Caption = caption,
                    Name = name,
                    Ammo = ammo,
                    EquippedTag = tag,
                    Border = border,
                    Draggable = draggable,
                };
            }
        }

        private static void BuildAttributes(RectTransform panel,
            BackpackView view)
        {
            var area = Rect(panel, "AtributosArma",
                RailLeft, 0.025f, WeaponRight, 0.385f);

            var titleRect = HudTheme.Rect(area, "Titulo",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(4f, -38f), new Vector2(-4f, -4f));
            view.AttributeTitle = HudTheme.AddText(titleRect, "ARMA", 24,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

            // 6 linhas; as que não existirem p/ a arma somem (ex.: alcance
            // do lança-granadas) e as demais sobem na ordem.
            const float rowTop = -44f;
            const float rowHeight = 44f;
            for (int i = 0; i < BackpackController.AttributeRowCount; i++)
            {
                float top = rowTop - i * rowHeight;
                var row = HudTheme.Rect(area, $"Atributo{i}",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(4f, top - rowHeight + 6f),
                    new Vector2(-4f, top));

                var labelRect = HudTheme.Rect(row, "Rotulo",
                    new Vector2(0f, 0f), new Vector2(0.30f, 1f),
                    Vector2.zero, Vector2.zero);
                var label = HudTheme.AddText(labelRect, "", 17,
                    TextAnchor.MiddleLeft, HudTheme.TextDim);

                var track = HudTheme.Rect(row, "Trilha",
                    new Vector2(0.31f, 0.5f), new Vector2(0.72f, 0.5f),
                    new Vector2(0f, -4f), new Vector2(0f, 4f));
                AddPlainImage(track, HealthInventoryIcons.BarRoundedRect,
                    new Color(0f, 0f, 0f, 0.40f));
                var fillRect = HudTheme.Rect(track, "Preenchimento",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var fill = AddPlainImage(fillRect,
                    HealthInventoryIcons.BarRoundedRect,
                    new Color(1f, 1f, 1f, 0.9f));
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.fillAmount = 0f;

                var valueRect = HudTheme.Rect(row, "Valor",
                    new Vector2(0.73f, 0f), new Vector2(1f, 1f),
                    Vector2.zero, Vector2.zero);
                var value = HudTheme.AddText(valueRect, "", 17,
                    TextAnchor.MiddleRight, HudTheme.TextWhite);

                view.AttributeRows[i] = new BackpackAttributeRowView
                {
                    Root = row.gameObject,
                    Label = label,
                    Value = value,
                    BarFill = fill,
                };
            }
        }

        private static void BuildItemGrid(RectTransform panel,
            BackpackController controller, BackpackView view)
        {
            const float gridTop = 0.920f;
            const float gridBottom = 0.400f;
            float cellW = (GridRight - GridLeft) / BackpackController.GridColumns;
            float cellH = (gridTop - gridBottom) / BackpackController.GridRows;
            const float gapX = 0.008f;
            const float gapY = 0.010f;

            for (int row = 0; row < BackpackController.GridRows; row++)
            for (int col = 0; col < BackpackController.GridColumns; col++)
            {
                int index = row * BackpackController.GridColumns + col;
                float left = GridLeft + col * cellW + gapX * 0.5f;
                float right = GridLeft + (col + 1) * cellW - gapX * 0.5f;
                float top = gridTop - row * cellH - gapY * 0.5f;
                float bottom = gridTop - (row + 1) * cellH + gapY * 0.5f;

                var cell = Rect(panel, $"CelulaItem{index}",
                    left, bottom, right, top);
                AddSlicedImage(cell, HealthInventoryIcons.Panel,
                    EmptySlotBackground, raycast: true);
                var cellBorderRect = HudTheme.Rect(cell, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var cellBorder = AddSlicedImage(cellBorderRect,
                    HealthInventoryIcons.BorderThin,
                    HealthInventoryModule.BorderColor, raycast: false);

                var card = HudTheme.Rect(cell, "Cartao",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                AddSlicedImage(card, HealthInventoryIcons.Panel,
                    CardBackground, raycast: true);

                // Badge de quantidade (pílula escura + número branco).
                var badgeRect = HudTheme.Rect(card, "BadgeQuantidade",
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(6f, -34f), new Vector2(44f, -4f));
                AddSlicedImage(badgeRect, HealthInventoryIcons.Panel,
                    new Color(0f, 0f, 0f, 0.55f), raycast: false);
                var qtyRect = HudTheme.Rect(badgeRect, "Quantidade",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var quantity = HudTheme.AddText(qtyRect, "0", 20,
                    TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

                var iconRect = HudTheme.Rect(card, "Icone",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(-36f, -24f), new Vector2(36f, 44f));
                var icon = AddPlainImage(iconRect,
                    HealthInventoryIcons.Medkit, Color.white);
                icon.preserveAspect = true;

                var nameRect = HudTheme.Rect(card, "Nome",
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(4f, 5f), new Vector2(-4f, 30f));
                var name = HudTheme.AddText(nameRect, "Item", 15,
                    TextAnchor.MiddleCenter, HudTheme.TextWhite);

                var draggable = card.gameObject.AddComponent<BackpackDraggable>();
                draggable.IsWeapon = false;
                draggable.Index = index;
                draggable.Init(controller, card, panel);

                view.ItemCells[index] = new BackpackItemCellView
                {
                    Cell = cell,
                    Card = card,
                    Icon = icon,
                    Quantity = quantity,
                    Name = name,
                    Border = cellBorder,
                    Draggable = draggable,
                };
            }
        }

        private static void BuildItemInfo(RectTransform panel,
            BackpackView view)
        {
            var titleRect = Rect(panel, "ItemSelecionado",
                GridLeft, 0.330f, GridRight, 0.375f);
            view.ItemInfoTitle = HudTheme.AddText(titleRect, "", 22,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

            var bodyRect = Rect(panel, "ItemDescricao",
                GridLeft, 0.255f, GridRight, 0.330f);
            view.ItemInfoBody = HudTheme.AddText(bodyRect, "", 17,
                TextAnchor.UpperLeft, HudTheme.TextDim);
            view.ItemInfoBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            view.ItemInfoBody.verticalOverflow = VerticalWrapMode.Truncate;

            var statusRect = Rect(panel, "Dica",
                GridLeft, 0.030f, GridRight, 0.110f);
            view.Status = HudTheme.AddText(statusRect, "", 16,
                TextAnchor.UpperLeft, HudTheme.TextDim);
            view.Status.horizontalOverflow = HorizontalWrapMode.Wrap;
            view.Status.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private static void BuildCloseTab(RectTransform panel,
            BackpackController controller)
        {
            // Fechar claro na borda direita do painel: ícone da mochila +
            // "Fechar" (sem ícone de porta/sair — não é sair da partida).
            var tab = HudTheme.RectAt(panel, "BotaoFecharMochila",
                new Vector2(1f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(140f, 68f), Vector2.zero);
            var background = AddSlicedImage(tab, HealthInventoryIcons.Panel,
                HealthInventoryModule.PanelBackground, raycast: true);
            var button = tab.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.targetGraphic = background;
            // Idem abrir: o cancelamento começa no PointerDown; o
            // Click fecha (controlador cancela qualquer arrasto em
            // curso de outro dedo — sem cartão fantasma) e o
            // sanduíche do CloseBackpack apaga latch religado ao
            // religar os controles. Token do toque idem abrir.
            var press = tab.gameObject
                .AddComponent<BackpackPointerDownInputCanceller>();
            press.Init(controller);
            button.onClick.AddListener(
                () => CloseFromTab(controller, press));

            var iconRect = HudTheme.Rect(tab, "Icone",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(10f, -20f), new Vector2(50f, 20f));
            AddPlainImage(iconRect, BackpackIcons.Backpack, Color.white);
            var labelRect = HudTheme.Rect(tab, "Rotulo",
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(54f, 0f), new Vector2(-6f, 0f));
            HudTheme.AddText(labelRect, "‹ Fechar", 22,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

            var border = HudTheme.Rect(tab, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(border, HealthInventoryIcons.BorderThin,
                HealthInventoryModule.BorderColor, raycast: false);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Retângulo por frações (esquerda, baixo, direita, cima).</summary>
        private static RectTransform Rect(RectTransform parent, string name,
            float left, float bottom, float right, float top)
        {
            return HudTheme.Rect(parent, name,
                new Vector2(left, bottom), new Vector2(right, top),
                Vector2.zero, Vector2.zero);
        }

        private static Image AddSlicedImage(RectTransform rt, Sprite sprite,
            Color color, bool raycast)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private static Image AddPlainImage(RectTransform rt, Sprite sprite,
            Color color)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }
    }

    /// <summary>
    /// PointerDown nos botões de abrir/fechar da mochila: cancela a
    /// ação de gameplay em curso no ato do toque (o Click do Button
    /// só dispara no PointerUp, e até lá outro dedo seguiria
    /// atirando/correndo/mirando) e guarda o TOKEN do toque p/ o
    /// Click consumir — mesmo padrão de posse do BackpackDraggable:
    /// - dono é o primeiro pointerId; segundo dedo no mesmo botão
    ///   cancela input igual, mas não ganha token próprio, então
    ///   dois dedos alternam uma vez só (o segundo Click encontra o
    ///   token já consumido);
    /// - o token amarra geração do jogador local, estado
    ///   aberto/fechado e "toque limpo" (vivo e em Playing) do
    ///   PointerDown: dedo abaixado morto/no menu que renasce/volta
    ///   antes do PointerUp, ou painel que abriu/fechou por outro
    ///   caminho no meio do toque, não alterna nada no Click;
    /// - desligar o botão ou ir p/ segundo plano entre Down e Up
    ///   apaga o token (clique velho não age ao voltar);
    /// - arrastar p/ fora e soltar fora do botão não gera Click e
    ///   o token expira no frame seguinte ao PointerUp do dono:
    ///   sem isto ele sobrevivia e o próximo dedo (outro
    ///   pointerId, tratado como segundo dedo) não ganhava token
    ///   próprio — o Click dele consumia o token velho, rejeitado
    ///   se geração/estado mudaram no meio (um toque morto) ou
    ///   aceito com o "limpo" de um toque que não era o dele;
    /// - o token amarra a ÉPOCA de estado do PointerDown e morre
    ///   no Update se aberto/fechado ou "limpo" fliparem com o
    ///   dedo segurado: abrir+fechar (ou menu abre+fecha) no meio
    ///   do toque volta ao mesmo booleano, mas o Click velho não
    ///   alterna de novo (ABA). Controlador destruído ou
    ///   EventSystem sumido/desligado com o dedo segurado também
    ///   mata o token, em vez de ele bloquear o próximo dedo
    ///   como "segundo dedo" para sempre.
    /// Não abre nem fecha nada — quem decide é o onClick consumindo
    /// o token; aqui só nenhum input atravessa o toque.
    /// </summary>
    internal sealed class BackpackPointerDownInputCanceller :
        MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private BackpackController m_Controller;
        private bool m_HasPress;
        private int m_PointerId;
        private int m_Generation;
        private bool m_PressClean;
        private bool m_PressWasOpen;
        private int m_PressEpoch;
        // Frame do PointerUp do dono (-1 = dedo ainda abaixado).
        // O Click vem no mesmo despacho do Up, então a expiração
        // só pode ser no frame seguinte (Update), nunca no Up.
        private int m_PressUpFrame = -1;

        public void Init(BackpackController controller)
        {
            m_Controller = controller;
            // Re-init não herda token do controlador anterior.
            m_HasPress = false;
            m_PressUpFrame = -1;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            BackpackModule.CancelGameplayInput(
                BackpackModule.SafeIsDeadOrAbsent());
            // Segundo dedo não rouba nem renova o token; o mesmo
            // pointerId (mouse é sempre -1) tocando de novo, sim.
            if (m_HasPress && eventData.pointerId != m_PointerId)
                return;
            m_HasPress = true;
            m_PointerId = eventData.pointerId;
            m_PressUpFrame = -1;
            m_PressClean = BackpackModule.CanOpenNow();
            m_PressWasOpen = m_Controller != null && m_Controller.IsOpen;
            m_PressEpoch = BackpackModule.StateEpoch;
            try { m_Generation = HudLocalPlayer.Generation; }
            catch (Exception)
            {
                // Sem geração confiável o token nasce inválido
                // (fail-closed): o Click só cancela, não alterna.
                m_PressClean = false;
                m_Generation = int.MinValue;
            }
        }

        /// <summary>
        /// Consome o token no Click (válido ou não, ele morre aqui:
        /// pointerId reciclado nunca reaproveita toque velho).
        /// requireClean só p/ abrir; fechar exige token na mesma
        /// geração e com o painel ainda no estado do PointerDown.
        /// </summary>
        public void OnPointerUp(PointerEventData eventData)
        {
            // Só o Up do DONO agenda a expiração: segundo dedo
            // soltando fora do botão não pode matar o token do
            // dono ainda abaixado (o Click dele ainda vem).
            if (m_HasPress && eventData.pointerId == m_PointerId)
                m_PressUpFrame = Time.frameCount;
        }

        private void Update()
        {
            if (!m_HasPress) return;
            // Soltou fora (sem Click p/ consumir): token morre no
            // frame seguinte, p/ o próximo dedo ganhar token
            // próprio em vez de herdar este.
            if (m_PressUpFrame >= 0
                && Time.frameCount > m_PressUpFrame)
            {
                m_HasPress = false;
                m_PressUpFrame = -1;
                return;
            }
            // Resíduo com o dedo segurado: controlador destruído
            // ou EventSystem sumido (PointerUp nunca vem) — sem
            // matar o token aqui, todo dedo seguinte era tratado
            // como segundo dedo e nunca ganhava token próprio.
            if (m_Controller == null || EventSystem.current == null)
            {
                m_HasPress = false;
                m_PressUpFrame = -1;
                return;
            }
            // Flip de estado com o dedo segurado (transição por
            // outro caminho que não bumpou a época): mata o
            // token e bumpa a época p/ envenenar tokens dos
            // outros botões — ABA não alterna no Click velho.
            if (m_Controller.IsOpen != m_PressWasOpen)
            {
                m_HasPress = false;
                m_PressUpFrame = -1;
                BackpackModule.BumpStateEpoch();
                return;
            }
            // Flip do "limpo" (morreu, menu abriu, ou o inverso)
            // com o dedo segurado: idem, mesmo que volte ao
            // valor do PointerDown antes do PointerUp.
            if (BackpackModule.CanOpenNow() != m_PressClean)
            {
                m_HasPress = false;
                m_PressUpFrame = -1;
            }
        }

        public bool ConsumePress(bool requireClean)
        {
            if (!m_HasPress) return false;
            m_HasPress = false;
            m_PressUpFrame = -1;
            int generation;
            try { generation = HudLocalPlayer.Generation; }
            catch (Exception) { return false; }
            if (generation != m_Generation) return false;
            if (m_PressEpoch != BackpackModule.StateEpoch)
                return false;
            if (m_Controller != null
                && m_PressWasOpen != m_Controller.IsOpen)
                return false;
            return !requireClean || m_PressClean;
        }

        private void OnDisable()
        {
            m_HasPress = false;
            m_PressUpFrame = -1;
        }

        private void OnDestroy()
        {
            m_HasPress = false;
            m_PressUpFrame = -1;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) OnDisable();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) OnDisable();
        }
    }

    /// <summary>
    /// Guarda de estado da mochila aberta, no root do módulo (ativo
    /// com o painel aberto ou fechado; o painel em si nasce oculto e
    /// um Update nele não rodaria fechado):
    /// - Morto ou sem jogador local (desconexão/despawn/menu de
    ///   sessão): fecha limpo via CloseBackpack(all: true) — o
    ///   controlador cancela todos os arrastos antes de esconder o
    ///   painel (cartão recolocado sem troca, dedo esquecido, clique
    ///   suprimido: nenhum fantasma retoma no respawn) e o sanduíche
    ///   ResetAllInput + HudAimState.Reset roda antes/depois, p/
    ///   latch religado ao religar os controles também morrer.
    /// - Menu/pause aberto com jogador vivo
    ///   (GameManager.IsGameplayInputAllowed falso): fecha do mesmo
    ///   jeito, com ResetActionInput (agachar preservado), no ATO da
    ///   troca (MenuStateChanged, mesmo padrão da guarda do
    ///   bootstrap) e não só no próximo Update: a ordem Update ×
    ///   EventSystem não é garantida, e um arrasto em curso
    ///   continuaria recebendo OnDrag (blocksRaycasts não corta drag
    ///   já capturado) e podia trocar arma/item atrás do menu no
    ///   frame da abertura. O poll em nível continua como rede
    ///   (GameManager que nasce depois ou é trocado: a assinatura é
    ///   reconciliada por identidade a cada Enforce).
    /// - Aberta, viva e em Playing: cancelamento em NÍVEL
    ///   (FixedUpdate, Update e LateUpdate), não só nas bordas —
    ///   produtor que religue latch atrás do painel (toque em
    ///   controle não desligado pelo controlador, escrita síncrona
    ///   de assinante) é apagado antes de qualquer consumidor da
    ///   ponte no frame. Idempotente e barato (sem mira,
    ///   HudAimState.Reset não dispara evento); não toca no arrasto
    ///   dos cartões, que não usa a ponte.
    /// - Predicado que lança: fecha limpo (fail-closed, log uma vez
    ///   por episódio) em vez de relançar todo frame com o painel
    ///   aberto atrás de um menu/morte que não conseguimos ler.
    /// - Segundo plano (pause/foco): cancela a ação em curso sem
    ///   fechar o painel (mesma semântica da personalização); ao
    ///   voltar, morte/menu ocorridos fora fecham no primeiro
    ///   Enforce e dedo segurado através não retoma nada.
    /// - Fechada: não escreve nada na ponte; quem manda é o toque
    ///   (só reconcilia a assinatura do menu).
    /// </summary>
    internal sealed class BackpackStateGuard : MonoBehaviour
    {
        private BackpackController m_Controller;
        private GameManager m_MenuManager;
        private bool m_EnforceErrorLogged;

        public void Init(BackpackController controller)
        {
            m_Controller = controller;
            EnsureMenuSubscription();
            Enforce();
        }

        private void OnEnable()
        {
            // Religada depois de um OnDisable que desassinou (e
            // fechou): reassinatura + Enforce já, p/ painel aberto
            // por fora enquanto a guarda estava desligada não ficar
            // sem vigia até o próximo frame.
            EnsureMenuSubscription();
            Enforce();
        }

        private void FixedUpdate() => Enforce();

        private void Update() => Enforce();

        private void LateUpdate() => Enforce();

        private void Enforce()
        {
            EnsureMenuSubscription();
            if (m_Controller == null || !m_Controller.IsOpen) return;
            try
            {
                if (!BackpackModule.TryIsDeadOrAbsent(
                        out bool deadOrAbsent))
                    BackpackModule.CloseBackpack(m_Controller, all: false);
                else if (deadOrAbsent)
                    BackpackModule.CloseBackpack(m_Controller, all: true);
                else if (!GameManager.IsGameplayInputAllowed)
                    BackpackModule.CloseBackpack(m_Controller, all: false);
                else
                    BackpackModule.CancelGameplayInput(all: false);
                m_EnforceErrorLogged = false;
            }
            catch (Exception e)
            {
                // Fechamento/cancelamento que lança não derruba o
                // frame nem spamma: log uma vez por episódio e o
                // próximo Enforce tenta de novo se ainda estiver
                // aberta. A ponte é zerada mesmo assim.
                if (!m_EnforceErrorLogged)
                {
                    m_EnforceErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Guarda da mochila lançou ao " +
                        $"fechar/cancelar; tenta de novo no próximo " +
                        $"frame: {e}");
                }
                BackpackModule.CancelGameplayInput(all: false);
            }
        }

        // MenuStateChanged aplica a guarda no ato da troca, antes
        // de qualquer toque/arrasto do mesmo frame; o estado vem do
        // predicado atual no Enforce, não do parâmetro (manager
        // antigo trocado não fecha/abre pela palavra dele).
        private void OnMenuStateChanged(GameManager.MenuStates state) =>
            Enforce();

        // O GameManager pode nascer depois do módulo ou ser
        // trocado; reconcilia por identidade (ReferenceEquals: um
        // manager destruído compara == null no Unity, mas o -= no
        // objeto gerenciado continua válido). Contido: assinatura é
        // otimização de latência, o poll em nível segue valendo.
        private void EnsureMenuSubscription()
        {
            try
            {
                GameManager current = GameManager.Instance;
                if (ReferenceEquals(m_MenuManager, current)) return;
                if (!ReferenceEquals(m_MenuManager, null))
                    m_MenuManager.MenuStateChanged -= OnMenuStateChanged;
                m_MenuManager = current;
                if (!ReferenceEquals(m_MenuManager, null))
                    m_MenuManager.MenuStateChanged += OnMenuStateChanged;
            }
            catch (Exception)
            {
                m_MenuManager = null;
            }
        }

        private void UnsubscribeMenu()
        {
            if (!ReferenceEquals(m_MenuManager, null))
                m_MenuManager.MenuStateChanged -= OnMenuStateChanged;
            m_MenuManager = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && m_Controller != null && m_Controller.IsOpen)
                BackpackModule.CancelGameplayInput(
                    BackpackModule.SafeIsDeadOrAbsent());
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && m_Controller != null && m_Controller.IsOpen)
                BackpackModule.CancelGameplayInput(
                    BackpackModule.SafeIsDeadOrAbsent());
        }

        private void OnDisable()
        {
            UnsubscribeMenu();
            CloseIfOpen();
        }

        private void OnDestroy()
        {
            UnsubscribeMenu();
            // Destruída sozinha com a mochila aberta (sem OnDisable
            // antes): fecha limpo em vez de deixar painel aberto sem
            // guarda. No teardown dos dois, o segundo a rodar
            // encontra IsOpen falso/controlador fake-null e é no-op.
            CloseIfOpen();
        }

        private void CloseIfOpen()
        {
            // Root/HUD desligado (ou guarda desligada/destruída) com
            // a mochila aberta: fecha limpo já, sem depender da
            // ordem entre este caminho e o OnDisable do controlador
            // (o segundo a rodar encontra IsOpen falso e o
            // fechamento é idempotente). Contido: exceção aqui não
            // pode abortar o teardown dos demais componentes.
            if (m_Controller == null || !m_Controller.IsOpen) return;
            try
            {
                BackpackModule.CloseBackpack(m_Controller,
                    BackpackModule.SafeIsDeadOrAbsent());
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"[HudMobile] Fechar a mochila no disable/destroy " +
                    $"da guarda lançou: {e}");
                BackpackModule.CancelGameplayInput(all: false);
            }
        }
    }
}
