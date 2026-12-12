using Origem.HudMobile.HealthInventory;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// Frente 1 da fase 4 — CARD DE ARMAS no formato da referência
    /// (ref-card-armas.jpg; Fabio não gostou do card da fase 3), com o
    /// NOSSO visual: fundo escuro semitransparente calibrado, branco,
    /// bordas finas, sem amarelo Free Fire e sem neon. A lógica
    /// (troca principal↔secundária, desarmar pelo punho, munição real)
    /// é da Frente 2 via WeaponCardState/WeaponHudUpdater; aqui só a
    /// construção visual e as referências que o updater consome.
    ///
    /// FORMATO (organização do exemplo, px da referência 1672×941,
    /// área segura; medição da Frente 6 sobre a referência):
    /// - "MedidorMunicao" (card grande): canto SUPERIOR DIREITO,
    ///   360×113, margem direita 24, margem superior 20 (a margem de
    ///   88 da fase 3 era p/ uma engrenagem no canto que acabou
    ///   ficando à esquerda, junto ao painel do jogador — o topo
    ///   direito está livre). Dentro: munição grande à esquerda
    ///   ("atual / pente", fonte ~40), "Recarregar" embaixo dela
    ///   (fonte 21), silhueta/ícone REAL da arma principal ocupando
    ///   o card até perto da borda direita, como na referência
    ///   (polimento: antes terminava a 68px da borda, com espaço
    ///   morto onde a referência tem a faixa amarela; agora o
    ///   retângulo do ícone é 236×86 encostado à direita e a
    ///   silhueta do rifle 256×100, preserveAspect sem deformar,
    ///   exibe ~220×86 em x 132–352 do card — só ~8px de respiro à
    ///   direita e começo logo após a munição; ícones mais altos
    ///   que largos, ex. pistola 128×100 ou o punho desarmado,
    ///   exibem 86 de altura centrados no mesmo retângulo), barra fina do
    ///   pente na base com inset 10. SEM nome da arma (como na
    ///   referência). Borda com destaque/acento branco (mais grossa e
    ///   clara que a dos slots, sem amarelo). Tocar no card recarrega
    ///   (updater.RequestReload; desarmado, a Frente 2 decide se o
    ///   toque rearma a principal — SelectPrincipal do contrato).
    ///   Em 16:9 ocupa x 1288–1648, y(de cima) 20–133; centro (1468, 76,5).
    /// - "FileiraArmas": logo ABAIXO, vão de 10, mesma largura e
    ///   bordas alinhadas com o card (360×115) — 3 slots quadrados
    ///   de ~114,7×115 com vãos de 8: "SlotSecundaria0",
    ///   "SlotSecundaria1" e "SlotPunho" (nomes estáveis da fase 4;
    ///   os SlotArma0..3 da fase 3 saíram). Cada slot: ícone grande
    ///   centrado na parte alta (arma real da secundária; punho no
    ///   terceiro) e munição real pequena no canto inferior esquerdo
    ///   (fonte 16, "atual/pente"; no punho, nada — sem "∞"
    ///   inventado, o template não tem munição reserva). Polimento
    ///   dos ícones: secundárias em retângulo 104×72 (quase a
    ///   largura toda do slot de ~114,7; rifle 256×100 exibe
    ///   ~104×41 em vez dos ~88×34 de antes, pistola 128×100 exibe
    ///   ~92×72) e punho em 68×68 — o punho é quadrado, então um
    ///   retângulo menor que o das armas equilibra a área visual
    ///   entre os três slots em vez de o punho dominar a fileira.
    ///   Sem nome
    ///   nos slots, bordas neutras finas. Tocar numa secundária troca
    ///   com a principal (updater.SelectSecondary(slot)); tocar no
    ///   punho desarma (updater.SelectFist()).
    ///   Em 16:9 ocupa x 1288–1648, y(de cima) 143–258; centros dos
    ///   slots em x 1345,3/1468/1590,7, y 200,5.
    /// - Bloco total: termina a 258px do topo — dentro do teto de
    ///   260px combinado com os botões de ação (vão ≥215,9px até o
    ///   toque do botão de correr no pior caso, 20:9). Não crescer
    ///   além disso.
    ///
    /// ÂNCORAS: canto superior direito (1,1) com tamanho fixo em px de
    /// referência, como os botões de ação — o conjunto fica colado no
    /// canto em qualquer proporção (em 4:3, canvas ~1448px, ocupa
    /// x 1064–1424, longe do minimapa superior esquerdo; em 20:9 idem
    /// à direita). Pivô (1,1) nos dois elementos: redimensionar na
    /// personalização cresce para a esquerda/baixo, mantendo o canto
    /// ancorado.
    ///
    /// CONTRATO COM A FRENTE 2 (updater/WeaponCardState):
    /// - Init recebe as mesmas referências de antes, com os arrays de
    ///   slots agora de tamanho SlotCount=3 na ordem
    ///   [secundária 0, secundária 1, punho].
    /// - nameText vai NULL (card sem nome da arma, como a referência)
    ///   e slotNames vai com os 3 itens NULL (slots sem nome) — o
    ///   updater NÃO deve escrever neles; estado "desarmado" se
    ///   comunica pelo StatusMunicao/ícone/munição do card.
    /// - Cliques chamam updater.RequestReload() (card),
    ///   updater.SelectSecondary(0|1) e updater.SelectFist() — a
    ///   Frente 2 expõe esses métodos delegando ao WeaponCardState
    ///   (SelectSecondary/SelectFist/SelectPrincipal do
    ///   COORDENACAO4.md). Armado, o toque no card recarrega a
    ///   principal (pistola inclusive, quando ela é a principal);
    ///   desarmado, rearma a principal.
    /// - Destaque de seleção sem amarelo: slot ativo (secundária
    ///   equipada ou punho desarmado) com BorderSelected tingido de
    ///   branco forte (α~0,9), NÃO HudTheme.SelectedBorder (amarelo).
    /// - Ícone do punho: FistIcon.Sprite (Frente 5), aplicado já na
    ///   construção do SlotPunho — sem placeholder duplicado aqui.
    /// - Estado inicial já reflete o WeaponCardState, lido UMA vez
    ///   via WeaponCardState.Current (foto única p/ card+fileira,
    ///   sem mistura de estados; nunca leituras separadas de
    ///   IsArmed/PrincipalIndex/GetSecondary):
    ///   desarmado, o card nasce com punho/"—"/"Desarmado"/barra
    ///   vazia e o SlotPunho destacado; armado, nasce com a
    ///   silhueta da principal REAL (rifle/pistola/escopeta/
    ///   lança-granadas — nunca rifle genérico p/ outra arma),
    ///   munição "--" e barra vazia (desconhecidas até o updater
    ///   escrever as reais no Poll do Init; nada de barra cheia
    ///   inventada). As secundárias nascem com a silhueta da arma
    ///   de CADA slot (padrão: escopeta e pistola — nunca dois
    ///   rifles duplicados) e "--/--"; o updater troca pelas
    ///   silhuetas/munições reais (WeaponData) no mesmo Poll.
    ///   A foto já vem autorreparada pelo Current (3 armas
    ///   distintas do loadout, 4ª na mochila, armado/punho
    ///   preservado): aqui não há fallback local p/ o padrão,
    ///   que apagaria posições válidas da foto — a mesma arma
    ///   nunca aparece duas vezes no card.
    ///   Sem opções proibidas: nada de habilidade, pet ou
    ///   acessório de arma neste card — só principal +
    ///   2 secundárias + punho.
    ///
    /// PERSONALIZAÇÃO (ids estáveis p/ a Frente 4 catalogar):
    /// "WeaponHud/MedidorMunicao" e "WeaponHud/FileiraArmas" (grupo),
    /// com slots "WeaponHud/FileiraArmas/SlotSecundaria0",
    /// ".../SlotSecundaria1" e ".../SlotPunho". Filhos do card:
    /// IconeArma, Municao, StatusMunicao,
    /// MunicaoTrilha/MunicaoPreenchimento, Borda. Filhos de cada
    /// slot: Icone, Municao, Borda. A mira central continua fora da
    /// personalização, fixa no centro (nada aqui mexe nela).
    /// </summary>
    [HudModule(65)]
    public sealed class WeaponHudModule : IHudModule
    {
        /// <summary>Slots da fileira: secundária 0, secundária 1 e punho.</summary>
        public const int SlotCount = 3;

        /// <summary>Índice do slot do punho nos arrays passados ao updater.</summary>
        public const int FistSlotIndex = 2;

        /// <summary>
        /// Alias do nome da fase 3 (o updater antigo dimensiona os
        /// arrays por ele); na fase 4 vale SlotCount. A Frente 2 pode
        /// migrar p/ SlotCount e este alias sai depois.
        /// </summary>
        public const int MaxOptions = SlotCount;

        // Conjunto card+fileira (px da referência): canto superior direito.
        private const float ClusterWidth = 360f;
        private const float RightMargin = 24f;
        private const float MeterTopMargin = 20f; // topo livre (engrenagem ficou à esquerda)
        private const float MeterHeight = 113f;
        private const float RowGap = 10f;
        private const float RowHeight = 115f; // slot ~114,7 de largura ⇒ quadrado
        private const float SlotGap = 8f;

        // Destaque do card grande: branco mais presente que o dos slots
        // (acento da referência sem o amarelo).
        private static readonly Color MeterBorderColor = new Color(1f, 1f, 1f, 0.40f);

        // Destaque do slot selecionado (punho desarmado já na
        // construção; o updater mantém o mesmo branco forte α~0,9
        // nos refreshes seguintes — sem amarelo).
        private static readonly Color ActiveBorderColor = new Color(1f, 1f, 1f, 0.9f);

        private static readonly string[] SlotNames =
            { "SlotSecundaria0", "SlotSecundaria1", "SlotPunho" };

        // Cópia viva construída (contrato IHudModule): referência
        // estática comparada com o null da Unity — destruída conta
        // como ausente e libera a reconstrução.
        private static RectTransform s_BuiltRoot;

        // Updater e os 4 botões EXATOS da cópia construída (card da
        // primária + secundária 0 + secundária 1 + punho). A
        // reaproveitação valida ESTAS referências, nunca uma contagem
        // de Buttons na subárvore: um botão estranho/fantasma aninhado
        // não pode "completar" um card que perdeu o slot da pistola,
        // do fuzil ou do punho (a contagem antiga, >= 4, aceitava).
        private static WeaponHudUpdater s_BuiltUpdater;
        private static Button[] s_BuiltButtons;

        // Partes e visuais EXATOS da cópia construída (card, fileira
        // e os 3 slots; ícone/munição/status/barra do card e
        // ícone/munição/borda de cada slot): a reaproveitação valida
        // TODOS vivos sob o card. Antes só os botões eram validados
        // — ícone, texto ou borda destruídos (o updater guarda a
        // referência morta e pula a escrita) mantinham para sempre
        // um card em branco/sem munição, sem rebuild. As partes
        // também são a lista de preservação da varredura de
        // fantasmas: MedidorMunicao/FileiraArmas/slots LEGÍTIMOS
        // são exatamente estas; qualquer outro nó com esses nomes
        // sob o root é parte desanexada de cópia antiga.
        private static RectTransform[] s_BuiltParts;
        private static Component[] s_BuiltVisuals;

        // Fundo (targetGraphic) EXATO de cada botão, no mesmo
        // GameObject dele, e o listener EXATO de cada clique
        // (recarregar/rearmar, secundária 0, secundária 1, punho),
        // na mesma ordem de s_BuiltButtons. Fundo desativado ou
        // trocado por gráfico de outro elemento é clique morto que
        // a checagem antiga (não-nulo + raycastTarget) aceitava;
        // listener removido/duplicado por fora não é inspecionável
        // (UnityEvent não expõe os runtime), então a reaproveitação
        // REASSINA estes delegates cacheados — sem alocar delegate
        // novo e sem clique morto nem troca dupla (secundária
        // trocando duas vezes = volta à principal) por listener
        // estranho acumulado no botão do card.
        private static Image[] s_BuiltTargets;
        private static UnityAction[] s_BuiltListeners;

        // Arrays EXATOS passados ao updater.Init, cacheados p/ a
        // reaproveitação RE-inicializar o updater com as mesmas
        // referências sem alocar array novo: o Init zera os caches
        // de texto/munição dele (m_LastAmmoText, m_LastStatusText,
        // m_LastSlotAmmo, m_FistSlotAmmoCleared, m_FistMeterApplied)
        // e o Poll dele reescreve munição/status/slots. Sem isto,
        // texto corrompido por fora (munição/status/slot/punho)
        // ficava para sempre: o cache do updater dizia "já escrito"
        // e ele nunca relia o Text. O módulo NÃO escreve texto do
        // updater — quem reescreve é ele, no re-Init. Os nomes de
        // slot vão null por contrato, num array estático único.
        private static GameObject[] s_BuiltSlotRoots;
        private static Image[] s_BuiltSlotIcons;
        private static Text[] s_BuiltSlotAmmos;
        private static Image[] s_BuiltSlotBorders;
        private static readonly Text[] s_NullSlotNames =
            new Text[SlotCount];

        // Buffer reutilizável da varredura de fantasmas: o Build
        // repetido não aloca coleção nova (contrato IHudModule).
        // Limpo ao sair da varredura, inclusive por exceção — nunca
        // retém referência entre chamadas. Build reentrante durante
        // a varredura (DestroyImmediate dispara OnDestroy) usa
        // lista local em vez de corromper o buffer em uso.
        private static readonly System.Collections.Generic.List<Transform>
            s_GhostBuffer = new System.Collections.Generic.List<Transform>();
        private static bool s_GhostBufferInUse;

        // Buffer reutilizável p/ enumerar TODOS os updaters de um nó
        // (GetComponent só devolve o primeiro: um segundo updater no
        // mesmo GameObject — contêiner, ancestral ou parte legítima —
        // sobrevivia assinado disputando a troca). Mesmo cuidado de
        // reentrância do buffer de fantasmas.
        private static readonly System.Collections.Generic.List<WeaponHudUpdater>
            s_UpdaterBuffer =
                new System.Collections.Generic.List<WeaponHudUpdater>();
        private static bool s_UpdaterBufferInUse;

        // Buffer idem p/ varrer componentes estranhos nos nós
        // construídos (ver RemoveStrayControls): uma passada só por
        // nó, com todos os tipos que disputam clique/desenho/layout.
        private static readonly System.Collections.Generic.List<Component>
            s_ComponentBuffer =
                new System.Collections.Generic.List<Component>();
        private static bool s_ComponentBufferInUse;

        // Build em andamento + root pedido por um Build reentrante.
        // Sem a guarda, um Build disparado de dentro do próprio
        // Build (OnDestroy de fantasma, OnEnable/Poll do Init via
        // WeaponCardState.Changed) via a cópia EM CONSTRUÇÃO como
        // fantasma — ela ainda não está em s_BuiltRoot, que só é
        // registrado no fim — e a destruía; o Build externo então
        // registrava a cópia morta e retornava "pronto" sem card
        // (ou, no reaproveitamento, destruía/rebuildava a cópia
        // que o externo estava reparando). Reentrante vira pedido:
        // mesmo root, o externo já satisfaz; root diferente, o
        // externo repete p/ ele ao terminar (teto de passadas p/
        // OnDestroy que reconstrói sem parar não prender o Build).
        private static bool s_BuildInProgress;
        private static RectTransform s_PendingRoot;

        // Última varredura de cena LIMPA por updater duplicado
        // (ver SweepSceneStrayUpdaters): a busca global aloca o
        // array de resultados, então o Build repetido dentro da
        // janela é o no-op sem alocação do contrato IHudModule —
        // duplicado criado depois da varredura sai no primeiro
        // Build após a janela, nunca fica assinado para sempre.
        private static double s_LastSceneSweepTime =
            double.NegativeInfinity;
        private const double SceneSweepThrottleSeconds = 0.25;

        public void Build(RectTransform root)
        {
            // Root null/destruído: no-op sem lançar e sem se marcar
            // como construído (contrato IHudModule).
            if (root == null) return;
            if (s_BuildInProgress)
            {
                s_PendingRoot = root;
                return;
            }
            s_BuildInProgress = true;
            try
            {
                for (int pass = 0; pass < 4; pass++)
                {
                    s_PendingRoot = null;
                    BuildInternal(root);
                    RectTransform pending = s_PendingRoot;
                    if (pending == null || pending == root) break;
                    root = pending;
                }
            }
            finally
            {
                s_BuildInProgress = false;
                s_PendingRoot = null;
            }
        }

        private static void BuildInternal(RectTransform root)
        {
            // Root null/destruído: no-op sem lançar e sem se marcar
            // como construído (contrato IHudModule).
            if (root == null) return;

            // Já construído, vivo e ÍNTEGRO sob ESTE root: mantém a
            // cópia (nada de destruir/recriar — fantasma de um frame,
            // updater reassinado — a cada Build repetido), mas ANTES
            // varre duplicados: o retorno antecipado antigo deixava
            // um segundo WeaponHud (ex.: cópia anterior reparentada
            // pela personalização) vivo e clicável ao lado do card.
            // Cópia parcial (updater vivo, mas card/slots destruídos)
            // NÃO conta como pronta: cai no rebuild abaixo em vez de
            // segurar para sempre um card sem os botões de troca.
            // Updater fantasma no PRÓPRIO root (cópia antiga cujo
            // contêiner virou o root da reconstrução): a varredura só
            // vê filhos, então ele sobreviveria assinado no
            // WeaponCardState disputando a troca com o novo. Saem
            // TODOS os updaters do root, menos o construído quando o
            // root É o contêiner dele (root == s_BuiltRoot); updater
            // construído MOVIDO p/ o root também sai — preservá-lo
            // aqui o deixava vivo fora da cópia destruída no rebuild,
            // disputando com o novo. Sai só o componente — o root é
            // do chamador e não é destruído.
            RemoveStrayUpdaters(root);
            // O OnDestroy síncrono do updater estranho pode
            // destruir o próprio root: sem root não há onde
            // construir/reparar — sair sem lançar (o próximo Build
            // com root válido constrói), em vez de tocar objeto
            // morto nas varreduras abaixo.
            if (root == null) return;
            // Idem nos ANCESTRAIS do root: contêiner de cópia antiga
            // que virou pai do root (reparentamento da
            // personalização) guardava um updater assinado fora do
            // alcance da varredura de filhos, disputando a troca com
            // o card vivo. O único updater legítimo mora no
            // contêiner construído; qualquer outro acima do root é
            // fantasma — sai só o componente, o nó fica. Se o
            // contêiner construído É um ancestral, ele é preservado
            // aqui e sai inteiro no rebuild (DestroyPreviousCopy
            // tira o root de dentro dele antes de destruir).
            for (Transform ancestor = root.parent; ancestor != null;)
            {
                // Pai capturado ANTES: o OnDestroy do updater
                // estranho pode destruir o ancestral (ou a cadeia
                // acima dele) e ancestor.parent depois disso
                // lançaria MissingReference no meio do Build.
                Transform parent = ancestor.parent;
                RemoveStrayUpdaters(ancestor);
                if (root == null) return;
                ancestor = parent;
            }

            // Updater duplicado FORA da subárvore do root e dos
            // ancestrais dele (clone/prefab em outro canvas,
            // cópia DontDestroyOnLoad, segundo componente em
            // objeto alheio): nenhuma varredura por filhos o
            // alcançava e ele ficava assinado no WeaponCardState
            // disputando primária/secundárias/punho com o card
            // vivo — exatamente uma cópia viva é o contrato.
            SweepSceneStrayUpdaters(root);
            if (root == null) return;

            // Varre os fantasmas ANTES de validar a cópia mantida,
            // preservando-a tentativamente: validar antes contava
            // botões de um fantasma aninhado dentro dela como se
            // fossem os slots dela — a varredura destruía o fantasma
            // e o retorno antecipado segurava um card parcial, sem o
            // botão de troca que o fantasma fingia ser.
            RectTransform candidate = s_BuiltRoot != null &&
                s_BuiltRoot.IsChildOf(root) ? s_BuiltRoot : null;
            DestroyGhostCopies(root, candidate);
            // Overlay FORA do contêiner: filho estranho DENTRO do
            // card a varredura de baixo tira, mas overlay irmão do
            // contêiner dentro de um wrapper entre root e card (ou
            // componente gráfico/clicável no próprio wrapper)
            // escapava de tudo — nome genérico não é fantasma e o
            // DestroyStrayChildren só desce no candidate — e
            // desenhava/clicava por cima da primária/secundárias/
            // punho reaproveitados E do card reconstruído (o
            // wrapper sobrevive ao rebuild). Módulo nasce filho
            // direto do root e a personalização age em card/fileira,
            // nunca num wrapper: wrapper entre root e contêiner é
            // resíduo dedicado ao card, então irmão dele ali é
            // overlay estranho. Roda mesmo com o candidate parcial
            // (rebuild não pode herdar o overlay). Overlay genérico
            // filho direto do ROOT não é varrido: ali moram os
            // outros módulos (mochila, morte, personalização por
            // cima do card são legítimos) e ele é indistinguível
            // deles — só os nomes únicos do card saem, na varredura
            // de fantasmas.
            if (candidate != null)
                DestroyStrayAncestors(candidate, root);
            // Callback de destruição de fantasma pode ter levado o
            // root junto (reparentado p/ dentro de outro fantasma
            // ainda não destruído): sem root, sair sem lançar em
            // vez de construir/reparar em objeto morto.
            if (root == null) return;
            // Filho estranho DENTRO do card mantido (clone de
            // ícone/munição/borda/botão, overlay) não tem nome de
            // parte nem updater, então escapava da varredura acima
            // e desenhava/clicava por cima da primária/
            // secundárias/punho reaproveitados — arma velha visível
            // após a troca. DestroyStrayChildren tira esses nós
            // (preservando partes/visuais exatos e wrappers) e
            // revalida: se o OnDestroy de um estranho derrubou a
            // cópia, cai no rebuild em vez de reparar objeto morto.
            if (candidate != null && IsCompleteCard(candidate) &&
                DestroyStrayChildren(candidate) && root != null)
            {
                // Card íntegro mas com o contêiner desativado por
                // fora: sem reativar, o updater nunca roda (OnEnable/
                // Poll) e primária/secundárias/punho ficam invisíveis
                // e inclicáveis para sempre. Quem decide mostrar
                // card+fileira continua sendo o Poll do updater
                // (sem sistema de armas, ele os mantém ocultos).
                if (!candidate.gameObject.activeSelf)
                    candidate.gameObject.SetActive(true);
                // Idem no contêiner intermediário entre root e card
                // (wrapper da personalização desativado por fora):
                // religar só o candidate não basta — com o ancestral
                // inativo o updater continua sem OnEnable/Update e o
                // card segue invisível/inclicável. O root em si não
                // é religado: mostrar/esconder o HUD inteiro é do
                // chamador. Candidate SENDO o root não tem
                // intermediário: sem a guarda, a subida passava do
                // root e religava TODOS os ancestrais acima dele
                // (canvas/menu que o chamador escondeu de propósito).
                // SetActive dispara OnEnable síncrono, que pode
                // destruir candidate/root/wrapper: pai capturado
                // antes e vivos reconferidos a cada passo — morto
                // no meio, o reparo abaixo só pula o que morreu e
                // a revalidação final cai no rebuild.
                if (candidate != null && candidate != root)
                    for (Transform t = candidate.parent;
                        t != null && t != root;)
                    {
                        Transform parent = t.parent;
                        if (!t.gameObject.activeSelf)
                            t.gameObject.SetActive(true);
                        if (candidate == null || root == null) break;
                        t = parent;
                    }
                // Repara no lugar slot/visual desativado ou
                // desabilitado por fora: o Poll só alterna card/
                // fileira inteiros (e religa o slot, mas não os
                // filhos ícone/munição/borda, nem religa munição/
                // status/barra/trilha/bordas desabilitados) — sem
                // isto, secundária/punho sumiam ou o card ficava em
                // branco para sempre, sem rebuild. Só os ícones
                // (0, 4–6) ficam como estão: o updater os desliga em
                // estados legítimos e religa no Poll. Card/fileira
                // (partes 0–1) não são religados aqui: quem mostra
                // é o Poll, conforme o sistema de armas.
                for (int i = 2; i < s_BuiltParts.Length; i++)
                {
                    // OnEnable de um SetActive anterior pode ter
                    // destruído esta parte: pular a morta (a
                    // revalidação final cai no rebuild) em vez de
                    // lançar MissingReference e abortar o Build.
                    RectTransform part = s_BuiltParts[i];
                    if (part != null && !part.gameObject.activeSelf)
                        part.gameObject.SetActive(true);
                }
                // Wrapper intermediário inativo entre o contêiner e
                // card/fileira/slot esconde a parte mesmo religada
                // (e o Poll só alterna card/fileira, nunca o
                // wrapper). Religa os intermediários de TODAS as
                // partes; card/fileira em si seguem decisão do Poll.
                for (int i = 0; i < s_BuiltParts.Length; i++)
                {
                    RectTransform part = s_BuiltParts[i];
                    if (part == null) continue;
                    for (Transform t = part.parent;
                        t != null && t != candidate;)
                    {
                        Transform parent = t.parent;
                        if (!t.gameObject.activeSelf)
                            t.gameObject.SetActive(true);
                        if (part == null || candidate == null) break;
                        t = parent;
                    }
                }
                for (int i = 0; i < s_BuiltVisuals.Length; i++)
                {
                    Component visual = s_BuiltVisuals[i];
                    if (visual == null) continue;
                    if (!visual.gameObject.activeSelf)
                        visual.gameObject.SetActive(true);
                    // O OnEnable acima pode ter destruído o visual
                    // ou o candidate: sem reconferir, visual.transform
                    // lançaria e abortaria o Build no meio do reparo.
                    if (visual == null || candidate == null) continue;
                    // Wrapper intermediário inativo entre a parte
                    // (card/fileira/slot) e o visual esconde o
                    // visual mesmo com ele religado. Religa os
                    // intermediários, parando NA parte: card/fileira
                    // continuam decisão do Poll e slot já foi
                    // religado acima.
                    for (Transform t = visual.transform.parent;
                        t != null && t != candidate &&
                        !IsBuiltPart(t, candidate);)
                    {
                        Transform parent = t.parent;
                        if (!t.gameObject.activeSelf)
                            t.gameObject.SetActive(true);
                        if (visual == null || candidate == null) break;
                        t = parent;
                    }
                    if (visual == null) continue;
                    bool iconMayBeDisabled =
                        i == 0 || (i >= 4 && i <= 6);
                    var behaviour = visual as Behaviour;
                    if (!iconMayBeDisabled && behaviour != null &&
                        !behaviour.enabled)
                        behaviour.enabled = true;
                }
                // Button/Graphic duplicados nos nós construídos
                // saem antes de reassinar: um segundo Button no
                // slot (componente clonado/adicionado por fora)
                // disputava o clique da troca e um segundo
                // Image/Text no nó do ícone/munição desenhava a
                // arma/munição VELHA por cima da que o updater
                // escreve no visual exato — fantasma da troca que
                // nenhuma checagem de referência via. Só o
                // componente estranho sai; o nó e o exato ficam.
                RemoveStrayControls(candidate, null, null, false);
                for (int i = 0; i < s_BuiltParts.Length; i++)
                {
                    // Partes: card=botão 0, fileira=sem botão,
                    // slots=botões 1–3; fundo exato idem (fileira
                    // não tem fundo próprio). Card/fileira são os
                    // elementos da personalização: o CanvasGroup de
                    // opacidade (e um eventual Canvas dinâmico) deles
                    // é legítimo e fica; nos slots, não.
                    int buttonIndex = i == 0 ? 0 : i - 1;
                    bool hasButton = i != 1;
                    RemoveStrayControls(s_BuiltParts[i],
                        hasButton ? s_BuiltButtons[buttonIndex] : null,
                        hasButton ? s_BuiltTargets[buttonIndex] : null,
                        i <= 1);
                }
                for (int i = 0; i < s_BuiltVisuals.Length; i++)
                {
                    Component visual = s_BuiltVisuals[i];
                    // Nó de visual que seja parte/contêiner já foi
                    // tratado acima com o botão/fundo certos.
                    if (visual == null ||
                        visual.transform == candidate ||
                        IsBuiltPart(visual.transform, candidate))
                        continue;
                    RemoveStrayControls(visual.transform, null,
                        visual as Graphic, false);
                }
                // DestroyImmediate de componente estranho dispara
                // OnDestroy síncrono, que pode derrubar parte/visual
                // da cópia mantida: sem revalidar aqui, o reparo e a
                // reassinação abaixo tocariam objeto morto e o
                // retorno seguraria um card parcial para sempre.
                // Incompleto cai no rebuild abaixo.
                if (root != null && candidate != null &&
                    IsCompleteCard(candidate))
                {
                    RepairBuiltProperties(candidate, root);
                    // Reassina o clique EXATO de cada botão (ver
                    // s_BuiltListeners): listener removido por fora era
                    // clique morto indetectável e listener duplicado
                    // trocava a secundária duas vezes. Delegates
                    // cacheados da construção — nada aloca aqui.
                    // RemoveAllListeners NÃO tira listener
                    // PERSISTENTE (serializado no botão, ex.: cópia
                    // vinda de prefab/cena ou botão editado no
                    // Inspector): ele continuava disparando junto do
                    // runtime — troca dupla da secundária, recarga/
                    // desarmar fantasma — e nenhuma reassinação o
                    // via. Não há remoção runtime de persistente;
                    // desligar todos (Off) é o equivalente: nunca
                    // disparam, e o único clique vivo é o exato.
                    for (int i = 0; i < s_BuiltButtons.Length; i++)
                    {
                        Button button = s_BuiltButtons[i];
                        for (int p = 0;
                            p < button.onClick
                                .GetPersistentEventCount(); p++)
                            if (button.onClick
                                    .GetPersistentListenerState(p) !=
                                UnityEventCallState.Off)
                                button.onClick
                                    .SetPersistentListenerState(p,
                                        UnityEventCallState.Off);
                        button.onClick.RemoveAllListeners();
                        button.onClick.AddListener(
                            s_BuiltListeners[i]);
                    }
                    // Re-Init do updater com as referências EXATAS
                    // (ver s_BuiltSlotRoots): zera os caches de
                    // texto/munição dele e o Poll reescreve munição
                    // do card, status, munições dos slots e o vazio
                    // do punho — texto corrompido por fora não sai
                    // pelo Poll comum, cujo cache diz "já escrito"
                    // sem reler o Text, e o módulo não escreve texto
                    // que é do updater. Também reafirma referências
                    // internas do updater, layout do ícone do punho
                    // e card/fileira visíveis conforme o sistema de
                    // armas. O Init já é feito p/ reaplicar no mesmo
                    // visual: pedido de equipar p/ a mesma principal
                    // é preservado e principal já na mão é
                    // confirmada sem disparar passo.
                    //
                    // EXCEÇÃO — armado com OUTRA arma na mão: o
                    // Init pede equipar a principal, e o Poll/
                    // Enforce dele dispara os passos next/previous
                    // até ela pousar. Troca p/ secundária feita
                    // pelo teclado/template não muda o card (segue
                    // armado, principal ≠ mão) e o Poll comum não
                    // a desfaz sem pedido — mas o re-Init
                    // incondicional desfazia: um Build repetido
                    // (retry de recusa do bootstrap a cada 1 s,
                    // rebuild de canvas/cena), que pelo contrato
                    // IHudModule é idempotente, roubava a arma da
                    // mão do jogador e voltava p/ a principal.
                    // Nesse estado o re-Init é pulado: varredura,
                    // reparo e reassinação acima já rodaram, o
                    // Poll periódico do updater mantém visual e
                    // visibilidade, e equipar já pedido pelo card
                    // continua no Enforce dele. A reescrita de
                    // texto corrompido só adia p/ o próximo Build
                    // com a principal na mão ou desarmado, quando
                    // o Init não dispara passo nenhum. Sem
                    // controller (EquippedWeaponIndex -1) idem: o
                    // equipar do spawn é pedido pelo
                    // RefreshController do Poll quando ele surge.
                    WeaponHudUpdater builtUpdater = s_BuiltUpdater;
                    WeaponCardState.CardSnapshot foto =
                        WeaponCardState.Current;
                    bool reinitWouldStealWeapon =
                        builtUpdater == null ||
                        (foto.IsArmed &&
                         builtUpdater.EquippedWeaponIndex !=
                             foto.PrincipalIndex);
                    if (!reinitWouldStealWeapon)
                        builtUpdater.Init(
                            s_BuiltParts[0].gameObject,
                            (Image)s_BuiltVisuals[0],
                            (Text)s_BuiltVisuals[1], null,
                            (Text)s_BuiltVisuals[2],
                            (Image)s_BuiltVisuals[3],
                            s_BuiltParts[1].gameObject,
                            s_BuiltSlotRoots, s_BuiltSlotIcons,
                            s_NullSlotNames, s_BuiltSlotAmmos,
                            s_BuiltSlotBorders);
                    // Poll/handler do re-Init pode ter derrubado a
                    // cópia (ou trocado os s_Built*): só retorna
                    // reaproveitando se continua a MESMA cópia
                    // íntegra; senão cai no rebuild abaixo em vez de
                    // segurar card parcial/morto como pronto.
                    if (root != null && candidate != null &&
                        s_BuiltRoot == candidate &&
                        s_BuiltUpdater == builtUpdater &&
                        IsCompleteCard(candidate))
                        return;
                }
            }

            // Cópia viva sob OUTRO root (ou parcial sob este): sai
            // síncrona antes da nova — exatamente uma cópia viva do
            // card (primária + 2 secundárias + punho), nunca duas.
            // Inclui as partes/visuais EXATOS desanexados dela
            // (renomeados ou fora deste root escapavam da varredura
            // por nome e de DestroyCopy(s_BuiltRoot), ficando
            // visíveis/clicáveis ao lado do card novo) e preserva o
            // root do chamador mesmo se ele for/estiver dentro da
            // cópia antiga.
            RectTransform previousRoot = s_BuiltRoot;
            DestroyPreviousCopy(root);
            // DestroyImmediate dispara OnDestroy síncrono, que pode
            // reconstruir o card reentrante e trocar os s_Built*:
            // apagar os estáticos sem olhar desregistrava essa cópia
            // nova (viva, assinada, mas órfã) e este Build construía
            // uma segunda ao lado — dois updaters disputando a
            // troca. Cópia reentrante íntegra sob este root é
            // reaproveitada; qualquer outra sai também antes de
            // construir (uma só vez: OnDestroy que reconstrói sem
            // parar não pode prender o Build em loop).
            if (s_BuiltRoot != previousRoot && s_BuiltRoot != null)
            {
                if (s_BuiltRoot.IsChildOf(root) &&
                    IsCompleteCard(s_BuiltRoot))
                    return;
                DestroyPreviousCopy(root);
                if (s_BuiltRoot != previousRoot && s_BuiltRoot != null &&
                    s_BuiltRoot.IsChildOf(root) &&
                    IsCompleteCard(s_BuiltRoot))
                    return;
            }
            s_BuiltRoot = null;
            s_BuiltUpdater = null;
            s_BuiltButtons = null;
            s_BuiltParts = null;
            s_BuiltVisuals = null;
            s_BuiltTargets = null;
            s_BuiltListeners = null;
            s_BuiltSlotRoots = null;
            s_BuiltSlotIcons = null;
            s_BuiltSlotAmmos = null;
            s_BuiltSlotBorders = null;

            // Callback de destruição da cópia velha pode ter levado
            // o root: construir nele lançaria — sair sem lançar e
            // sem se marcar construído; o próximo Build com root
            // válido constrói do zero (estáticos já limpos acima).
            if (root == null) return;

            var moduleRoot = HudTheme.Rect(root, "WeaponHud",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Fora do try p/ o catch alcançar o updater exato:
            // callback síncrono pode tê-lo movido p/ fora do
            // contêiner antes de lançar, e DestroyCopy do
            // contêiner não o desassinaria.
            WeaponHudUpdater updater = null;
            try
            {
                updater = moduleRoot.gameObject.AddComponent<WeaponHudUpdater>();

                // Foto ÚNICA do estado p/ card+fileira: uma só leitura de
                // WeaponCardState.Current e a foto é passada adiante —
                // card e fileira nascem do mesmo
                // principal/secundárias/armado, sem reler o estado no
                // meio da construção (troca/rebuild nunca mistura
                // principal de um estado com secundárias de outro). A
                // foto já vem autorreparada (3 armas distintas, 4ª na
                // mochila), então não há validação/fallback local aqui.
                WeaponCardState.CardSnapshot foto = WeaponCardState.Current;

                // Awake/OnEnable do updater (AddComponent) ou
                // handler do estado pode ter derrubado root/
                // contêiner: construir em objeto morto lançava
                // MissingReference e abortava o Build. Sai sem
                // registrar (próximo Build reconstrói) e sem
                // deixar contêiner órfão assinado se só o root
                // morreu desanexado dele.
                if (moduleRoot == null || root == null ||
                    updater == null)
                {
                    DestroyCopy(moduleRoot);
                    // Movido p/ fora do contêiner pelo callback:
                    // sem isto ficava assinado disputando a troca
                    // com o card do próximo Build.
                    if (updater != null)
                        Object.DestroyImmediate(updater);
                    return;
                }

                BuildMeter(moduleRoot, updater, foto,
                    out Image meterIcon, out Text ammoText,
                    out Text statusText, out Image barFill, out RectTransform meter,
                    out Button meterButton, out Image meterTrack,
                    out Image meterBorder);
                BuildWeaponRow(moduleRoot, updater, foto,
                    out RectTransform row,
                    out GameObject[] slotRoots, out Image[] slotIcons,
                    out Text[] slotAmmos, out Image[] slotBorders,
                    out Button[] slotButtons);

                // Cliques do card, um listener por botão, criados UMA
                // vez e cacheados p/ a reaproveitação reassinar os
                // mesmos delegates (ver s_BuiltListeners). Ordem:
                // primária (recarregar/rearmar), secundária 0,
                // secundária 1, punho (desarmar).
                var listeners = new UnityAction[]
                {
                    updater.RequestReload,
                    () => updater.SelectSecondary(0),
                    () => updater.SelectSecondary(1),
                    updater.SelectFist,
                };
                var buttons = new[]
                {
                    meterButton, slotButtons[0], slotButtons[1],
                    slotButtons[FistSlotIndex],
                };
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].onClick.AddListener(listeners[i]);

                // Sem nome da arma no card e sem nome nos slots (referência):
                // nameText e slotNames vão null — ver contrato no doc da classe.
                updater.Init(meter.gameObject, meterIcon, ammoText, null,
                    statusText, barFill, row.gameObject,
                    slotRoots, slotIcons, s_NullSlotNames, slotAmmos, slotBorders);

                // Poll/handler do Init pode ter derrubado root,
                // contêiner ou parte do card recém-construído:
                // registrar os s_Built* mesmo assim marcava cópia
                // morta/parcial como pronta e o Build retornava
                // "sucesso" sem card. Não registra, tira o
                // resíduo e sai — o próximo Build reconstrói.
                if (moduleRoot == null || root == null ||
                    updater == null || meter == null ||
                    row == null || meterButton == null ||
                    slotButtons[0] == null ||
                    slotButtons[1] == null ||
                    slotButtons[FistSlotIndex] == null)
                {
                    DestroyCopy(moduleRoot);
                    if (updater != null)
                        Object.DestroyImmediate(updater);
                    return;
                }

                // Só marca como construído no fim: se algo acima lançar,
                // a guarda não segura uma cópia parcial como se estivesse
                // pronta — o catch abaixo destrói o resíduo na hora e o
                // próximo Build tenta de novo, limpo.
                s_BuiltRoot = moduleRoot;
                s_BuiltUpdater = updater;
                s_BuiltButtons = buttons;
                s_BuiltListeners = listeners;
                s_BuiltParts = new[]
                {
                    meter, row,
                    (RectTransform)slotRoots[0].transform,
                    (RectTransform)slotRoots[1].transform,
                    (RectTransform)slotRoots[FistSlotIndex].transform,
                };
                // Ordem fixa (IsCompleteCard usa os índices p/ saber
                // quais visuais o updater pode desligar): 0 ícone do
                // card, 1–3 munição/status/barra, 4–6 ícones dos
                // slots, 7–9 munições, 10–12 bordas dos slots,
                // 13 trilha e 14 borda do card (antes fora da lista:
                // destruídas, nunca voltavam e o card ficava sem
                // borda/trilha para sempre, sem rebuild).
                s_BuiltVisuals = new Component[]
                {
                    meterIcon, ammoText, statusText, barFill,
                    slotIcons[0], slotIcons[1], slotIcons[FistSlotIndex],
                    slotAmmos[0], slotAmmos[1], slotAmmos[FistSlotIndex],
                    slotBorders[0], slotBorders[1], slotBorders[FistSlotIndex],
                    meterTrack, meterBorder,
                };
                s_BuiltTargets = new[]
                {
                    (Image)meterButton.targetGraphic,
                    (Image)slotButtons[0].targetGraphic,
                    (Image)slotButtons[1].targetGraphic,
                    (Image)slotButtons[FistSlotIndex].targetGraphic,
                };
                // Arrays do Init cacheados p/ o re-Init da
                // reaproveitação (ver s_BuiltSlotRoots).
                s_BuiltSlotRoots = slotRoots;
                s_BuiltSlotIcons = slotIcons;
                s_BuiltSlotAmmos = slotAmmos;
                s_BuiltSlotBorders = slotBorders;
                }
            catch
            {
                // Construção parcial não fica para trás: sem isto, um
                // updater assinado no WeaponCardState mas sem Init
                // (ou um card já mostrado pelo Poll do Init que
                // lançou no meio) sobrevivia visível/clicável até o
                // próximo Build varrer o fantasma. Destrói síncrono
                // (OnDisable desassina) e relança — quem chamou
                // continua sabendo que o Build falhou. O updater
                // exato sai também se um callback o moveu p/ fora
                // do contêiner antes de lançar.
                DestroyCopy(moduleRoot);
                if (updater != null)
                    Object.DestroyImmediate(updater);
                throw;
            }
        }

        /// <summary>
        /// Card íntegro p/ reaproveitar: o updater EXATO construído
        /// vivo e habilitado (desabilitado, o Poll nunca mostra/
        /// atualiza o card e o clique troca sem a tela acompanhar) e
        /// os 4 botões EXATOS de troca vivos sob o card (primária +
        /// secundária 0 + secundária 1 + punho), habilitados,
        /// interagíveis e com o fundo/alvo de raycast EXATO vivo e
        /// habilitado — botão presente mas não interagível, sem
        /// raycast ou com o fundo desativado/trocado é clique morto
        /// na troca pistola↔fuzil e no punho — e card/fileira/slots
        /// e todos os visuais escritos pelo updater vivos sob o
        /// card (destruídos/desanexados, o Poll não os recria e o
        /// card ficava em branco). Os GameObjects podem estar
        /// inativos (nascem ocultos até o Poll; quem mostra é o
        /// updater). Sem depender de nomes — renomear na
        /// personalização não força rebuild — e sem contar botões
        /// estranhos/fantasmas na subárvore.
        /// </summary>
        private static bool IsCompleteCard(RectTransform builtRoot)
        {
            if (s_BuiltUpdater == null || !s_BuiltUpdater.enabled ||
                s_BuiltUpdater.transform != builtRoot)
                return false;
            if (s_BuiltButtons == null ||
                s_BuiltButtons.Length != SlotCount + 1 ||
                s_BuiltTargets == null ||
                s_BuiltTargets.Length != SlotCount + 1 ||
                s_BuiltListeners == null ||
                s_BuiltListeners.Length != SlotCount + 1 ||
                s_BuiltParts == null ||
                s_BuiltParts.Length != SlotCount + 2 ||
                s_BuiltVisuals == null || s_BuiltVisuals.Length != 15 ||
                s_BuiltSlotRoots == null ||
                s_BuiltSlotRoots.Length != SlotCount ||
                s_BuiltSlotIcons == null ||
                s_BuiltSlotIcons.Length != SlotCount ||
                s_BuiltSlotAmmos == null ||
                s_BuiltSlotAmmos.Length != SlotCount ||
                s_BuiltSlotBorders == null ||
                s_BuiltSlotBorders.Length != SlotCount)
                return false;
            // Arrays do re-Init têm de ser os MESMOS objetos das
            // partes/visuais exatos: array dessincronizado faria o
            // re-Init registrar no updater um slot/ícone/munição/
            // borda que não é o do card mantido (updater escrevendo
            // no nó errado, clique trocando outra posição).
            for (int i = 0; i < SlotCount; i++)
                if (s_BuiltSlotRoots[i] == null ||
                    s_BuiltSlotRoots[i].transform !=
                        s_BuiltParts[2 + i] ||
                    s_BuiltSlotIcons[i] != s_BuiltVisuals[4 + i] ||
                    s_BuiltSlotAmmos[i] != s_BuiltVisuals[7 + i] ||
                    s_BuiltSlotBorders[i] != s_BuiltVisuals[10 + i])
                    return false;
            for (int i = 0; i < s_BuiltButtons.Length; i++)
            {
                Button button = s_BuiltButtons[i];
                Image target = s_BuiltTargets[i];
                // Fundo EXATO construído, vivo, habilitado e no
                // mesmo GameObject do botão: fundo desativado sai
                // do registro de raycast (clique morto + card
                // invisível) e fundo trocado p/ gráfico de outro
                // elemento desloca a área de toque — os dois
                // passavam na checagem antiga (não-nulo + raycast).
                if (button == null || !button.enabled ||
                    !button.interactable ||
                    !button.transform.IsChildOf(builtRoot) ||
                    target == null || !target.enabled ||
                    !target.raycastTarget ||
                    button.targetGraphic != target ||
                    target.transform != button.transform ||
                    s_BuiltListeners[i] == null)
                    return false;
            }
            // Card, fileira e slots EXATOS vivos sob o card, e
            // todos os visuais vivos sob o card: parte/ícone/texto/
            // barra/borda destruídos ou desanexados não voltam pelo
            // Poll (ele guarda a referência e pula null) — sem isto
            // o card parcial era reaproveitado para sempre.
            // Desativado/desabilitado NÃO entra aqui: isso o Build
            // repara no lugar ao reaproveitar (religa slot/visual),
            // sem rebuild que perderia a personalização. CanvasGroup
            // também não entra: a personalização põe grupo próprio
            // no card/fileira e espelha interactable/blocksRaycasts
            // do root — tratar isso como defeito rebuildaria o card
            // (perdendo layout/opacidade) a cada menu/edição.
            for (int i = 0; i < s_BuiltParts.Length; i++)
            {
                RectTransform part = s_BuiltParts[i];
                if (part == null || !part.IsChildOf(builtRoot))
                    return false;
            }
            for (int i = 0; i < s_BuiltVisuals.Length; i++)
            {
                Component visual = s_BuiltVisuals[i];
                if (visual == null ||
                    !visual.transform.IsChildOf(builtRoot))
                    return false;
                // Texto posto null por fora: construção e updater
                // nunca escrevem null, e o Poll lê .Length do
                // texto do punho — reaproveitar lançaria NRE no
                // re-Init/Poll e abortaria todo Build. Incompleto
                // cai no rebuild, sem o módulo escrever texto do
                // updater p/ "consertar".
                if (visual is Text text && text.text == null)
                    return false;
            }
            // Hierarquia EXATA das posições (wrapper intermediário
            // continua válido): botão fora da sua parte, slot fora
            // da fileira ou visual sob a parte ERRADA passavam na
            // checagem "sob o card" — ex.: ícone/munição da
            // secundária 0 reparentados p/ o slot 1 faziam a
            // fileira mostrar a arma trocada/duplicada enquanto o
            // clique (listener do slot) trocava a outra, e o
            // updater escrevia certo no nó errado p/ sempre, sem
            // rebuild. Partes: 0 card, 1 fileira, 2–4 slots;
            // botões: 0 card, 1–3 slots. Visuais do card
            // (0–2, 13, 14) sob o card, preenchimento (3) sob a
            // TRILHA (13) — sob o card ele cobria o card inteiro
            // em vez da barra fina — e ícone/munição/borda de
            // cada slot (4+i, 7+i, 10+i) sob o slot i.
            // Ancestralidade sozinha não basta: slot reparentado
            // p/ DENTRO de outro slot, fileira dentro do card (ou
            // o card dentro da fileira/slot) e visual dentro de
            // outro visual continuam "sob" o dono certo, mas o
            // retângulo deles passa a ser relativo ao nó exato
            // errado e o RepairBuiltGeometry só restaura filho
            // DIRETO do pai de construção — posição/área de
            // clique erradas para sempre, sem rebuild. A cadeia
            // até o dono só pode ter wrapper: nenhum outro nó
            // exato construído no caminho (IsUnderOwner).
            for (int i = 0; i < s_BuiltButtons.Length; i++)
            {
                RectTransform part = s_BuiltParts[i == 0 ? 0 : i + 1];
                if (s_BuiltButtons[i].transform != part)
                    return false;
            }
            if (!IsUnderOwner(s_BuiltParts[0], builtRoot,
                    builtRoot) ||
                !IsUnderOwner(s_BuiltParts[1], builtRoot,
                    builtRoot))
                return false;
            for (int i = 0; i < SlotCount; i++)
                if (!IsUnderOwner(s_BuiltParts[2 + i],
                        s_BuiltParts[1], builtRoot))
                    return false;
            for (int i = 0; i < s_BuiltVisuals.Length; i++)
            {
                Transform owner = i == 3
                    ? s_BuiltVisuals[13].transform
                    : i <= 2 || i >= 13
                        ? (Transform)s_BuiltParts[0]
                        : s_BuiltParts[2 + (i - 4) % SlotCount];
                if (!IsUnderOwner(s_BuiltVisuals[i].transform,
                        owner, builtRoot))
                    return false;
            }
            // Arrays do re-Init são os MESMOS objetos entregues
            // ao updater na construção: entrada trocada/nula
            // neles (o updater guarda a referência do array)
            // fazia o re-Init reaplicar o updater sobre nó/
            // ícone/munição/borda errados ou nulos, mesmo com
            // partes/visuais exatos íntegros. Identidade com as
            // partes/visuais validados acima, ou rebuild.
            if (s_BuiltSlotRoots == null ||
                s_BuiltSlotRoots.Length != SlotCount ||
                s_BuiltSlotIcons == null ||
                s_BuiltSlotIcons.Length != SlotCount ||
                s_BuiltSlotAmmos == null ||
                s_BuiltSlotAmmos.Length != SlotCount ||
                s_BuiltSlotBorders == null ||
                s_BuiltSlotBorders.Length != SlotCount)
                return false;
            for (int i = 0; i < SlotCount; i++)
                if (s_BuiltSlotRoots[i] !=
                        s_BuiltParts[2 + i].gameObject ||
                    s_BuiltSlotIcons[i] !=
                        (Image)s_BuiltVisuals[4 + i] ||
                    s_BuiltSlotAmmos[i] !=
                        (Text)s_BuiltVisuals[7 + i] ||
                    s_BuiltSlotBorders[i] !=
                        (Image)s_BuiltVisuals[10 + i])
                    return false;
            return true;
        }

        // Nó sob o dono de construção com só wrapper no caminho:
        // sobe a cadeia de pais até o dono; qualquer outro nó
        // EXATO construído (parte/visual/botão/fundo) antes dele
        // é hierarquia errada — slot dentro de slot, fileira
        // dentro do card, visual dentro de visual — e invalida a
        // cópia p/ rebuild, em vez de reaproveitar posição/área
        // de clique relativas ao nó errado para sempre. Wrapper
        // da personalização (nó não exato) continua válido.
        private static bool IsUnderOwner(Transform node,
            Transform owner, RectTransform builtRoot)
        {
            for (Transform t = node.parent; t != null;
                t = t.parent)
            {
                if (t == owner) return true;
                if (IsBuiltPart(t, builtRoot) ||
                    IsBuiltVisualNode(t, builtRoot))
                    return false;
            }
            return false;
        }

        /// <summary>
        /// Destrói, síncrono, toda cópia fantasma do card sob
        /// <paramref name="root"/> — pelo nome ("WeaponHud" ou uma
        /// PARTE do card: "MedidorMunicao", "FileiraArmas",
        /// "SlotSecundaria0/1", "SlotPunho") OU pelo
        /// WeaponHudUpdater, em QUALQUER profundidade (a varredura
        /// antiga só via filhos diretos: cópia reparentada p/ dentro
        /// de um contêiner da personalização sobrevivia visível e
        /// clicável ao lado da nova, com o updater velho assinado no
        /// WeaponCardState disputando a troca; e parte DESANEXADA da
        /// cópia antiga — card/fileira/slot reparentado p/ fora do
        /// WeaponHud, já sem updater — escapava da varredura por
        /// nome+updater e ficava visível/clicável por cima do card
        /// novo, com o botão ainda chamando o updater morto).
        /// Preserva <paramref name="keep"/>, os ancestrais dele
        /// (destruir um ancestral destruiria o card mantido) e as
        /// partes EXATAS construídas sob ele (s_BuiltParts — são o
        /// card/fileira/slots legítimos; outro nó com o mesmo nome,
        /// inclusive aninhado dentro do mantido, é fantasma).
        /// Coleta antes de destruir: DestroyImmediate no meio da
        /// travessia invalidaria os filhos ainda não vistos. Só o
        /// nó mais alto de cada cópia entra na lista — destruir o
        /// pai já leva os descendentes. Travessia recursiva com
        /// buffer reutilizável: Build repetido não aloca coleção
        /// (contrato IHudModule).
        /// </summary>
        private static void DestroyGhostCopies(RectTransform root,
            RectTransform keep)
        {
            bool useBuffer = !s_GhostBufferInUse;
            var ghosts = useBuffer
                ? s_GhostBuffer
                : new System.Collections.Generic.List<Transform>();
            if (useBuffer) s_GhostBufferInUse = true;
            try
            {
                CollectGhosts(root, keep, ghosts);
                for (int i = 0; i < ghosts.Count; i++)
                    DestroyCopy(ghosts[i]);
            }
            finally
            {
                ghosts.Clear();
                if (useBuffer) s_GhostBufferInUse = false;
            }
        }

        /// <summary>
        /// Destrói, síncrono, todo WeaponHudUpdater de
        /// <paramref name="node"/> que não seja o construído NO
        /// contêiner construído — o único lugar legítimo dele.
        /// Updater duplicado no mesmo GameObject, updater em
        /// ancestral/parte legítima e o próprio construído movido
        /// p/ fora do contêiner são fantasmas assinados no
        /// WeaponCardState disputando primária/secundárias/punho
        /// com o card vivo. Só o componente sai; o nó fica.
        /// </summary>
        private static void RemoveStrayUpdaters(Transform node)
        {
            bool useBuffer = !s_UpdaterBufferInUse;
            var updaters = useBuffer
                ? s_UpdaterBuffer
                : new System.Collections.Generic.List<WeaponHudUpdater>();
            if (useBuffer) s_UpdaterBufferInUse = true;
            try
            {
                node.GetComponents(updaters);
                for (int i = 0; i < updaters.Count; i++)
                {
                    WeaponHudUpdater updater = updaters[i];
                    // DestroyImmediate dispara OnDestroy síncrono,
                    // que pode destruir os demais da lista (fake
                    // null) ou reconstruir o card (s_Built* novos):
                    // reler os estáticos a cada item preserva o
                    // updater legítimo vigente, nunca o velho.
                    if (updater == null) continue;
                    if (updater == s_BuiltUpdater &&
                        node == (Transform)s_BuiltRoot)
                        continue;
                    Object.DestroyImmediate(updater);
                }
            }
            finally
            {
                updaters.Clear();
                if (useBuffer) s_UpdaterBufferInUse = false;
            }
        }

        /// <summary>
        /// Varredura de CENA por WeaponHudUpdater duplicado: clone
        /// em outro canvas, prefab na cena, cópia DontDestroyOnLoad
        /// ou segundo updater em objeto alheio ficam fora da
        /// subárvore do root e dos ancestrais dele — nenhuma
        /// varredura por filhos os alcançava e o fantasma seguia
        /// assinado no WeaponCardState disputando a troca
        /// primária/secundárias/punho com o card vivo. A busca
        /// global aloca, então roda no máximo a cada
        /// SceneSweepThrottleSeconds (Build repetido dentro da
        /// janela é o no-op sem alocação do contrato) e repete
        /// até uma passada limpa, limitada: destruir duplicado
        /// dispara callback síncrono que pode criar outro depois
        /// da foto da busca. Só passada limpa carimba a janela;
        /// limite esgotado com remoção não carimba e o próximo
        /// Build varre de novo.
        /// </summary>
        private static void SweepSceneStrayUpdaters(
            RectTransform root)
        {
            double now = Time.unscaledTimeAsDouble;
            double since = now - s_LastSceneSweepTime;
            // Relógio reiniciado (troca de cena/editor) também vence.
            if (since >= 0.0 && since < SceneSweepThrottleSeconds)
                return;
            for (int pass = 0; pass < 3; pass++)
            {
                if (!RemoveSceneStrayUpdaters(root))
                {
                    if (root != null) s_LastSceneSweepTime = now;
                    return;
                }
                if (root == null) return;
            }
        }

        // Uma passada da varredura de cena; devolve se removeu
        // algo. O único updater legítimo é o construído NO
        // contêiner construído. Duplicado sobre root/ancestral
        // dele, contêiner/parte/visual construído ou wrapper
        // deles perde só o componente (destruir o objeto levaria
        // root/card junto). Clone nosso (contêiner ou parte com
        // nome do card, sem script alheio) sai inteiro — só o
        // componente deixaria o card fantasma congelado na tela.
        // Objeto alheio (outro MonoBehaviour além do updater e
        // dos uGUI) perde só o componente e os filhos com nome
        // de parte do card: destruir o objeto levaria o dono.
        private static bool RemoveSceneStrayUpdaters(
            RectTransform root)
        {
            WeaponHudUpdater[] updaters =
                Object.FindObjectsByType<WeaponHudUpdater>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
            bool removed = false;
            for (int i = 0; i < updaters.Length; i++)
            {
                if (root == null) return removed;
                WeaponHudUpdater updater = updaters[i];
                if (updater == null) continue;
                // Reler os estáticos a cada item: callback de uma
                // remoção anterior pode ter reconstruído o card.
                if (updater == s_BuiltUpdater &&
                    updater.transform == (Transform)s_BuiltRoot)
                    continue;
                removed = true;
                // Para de escrever/assinar antes de qualquer
                // callback de destruição poder religá-lo. O
                // OnDisable síncrono pode destruir o objeto:
                // reconferir antes de tocar transform.
                updater.enabled = false;
                if (updater == null || root == null) continue;
                Transform node = updater.transform;
                if (IsProtectedSceneNode(node, root))
                {
                    Object.DestroyImmediate(updater);
                    continue;
                }
                // Updater numa parte do clone (MedidorMunicao/
                // slot): sobe até o contêiner do clone p/ a
                // fileira não ficar congelada ao lado do card
                // vivo. Para em pai protegido (contém root/card
                // construído) — destruir esse pai levaria os dois.
                Transform clone = node;
                while (clone.parent != null &&
                    IsCardPartName(clone.parent.name) &&
                    !IsProtectedSceneNode(clone.parent, root))
                    clone = clone.parent;
                if (clone == null || root == null) continue;
                // Só clone com nome do card E sem dono alheio na
                // subárvore inteira morre inteiro. Updater posto
                // num contêiner genérico (canvas/HUD de outro
                // módulo, fora da subárvore do root) destruía o
                // contêiner com todos os irmãos legítimos; e
                // script alheio num FILHO do clone (a checagem
                // antiga só via o nó do clone) morria junto com
                // ele. Nesses casos sai só o componente e as
                // partes do card abaixo dele; clone com nome de
                // parte e dono alheio é desativado — o objeto do
                // dono fica, mas o card fantasma não desenha nem
                // clica ao lado do vivo.
                if (!IsCardPartName(clone.name) ||
                    HasForeignMonoBehaviour(clone))
                {
                    Transform foreignParent = clone.parent;
                    Object.DestroyImmediate(updater);
                    if (clone != null && root != null &&
                        IsCardPartName(clone.name))
                        clone.gameObject.SetActive(false);
                    DestroyCardPartChildren(clone, root, null);
                    // Subida parou em pai protegido com nome de
                    // parte: partes irmãs do clone também são
                    // fantasma congelado, menos a cadeia do clone
                    // (dono alheio preservado acima).
                    if (foreignParent != null && root != null &&
                        IsCardPartName(foreignParent.name))
                        DestroyCardPartChildren(foreignParent,
                            root, clone);
                    continue;
                }
                // Pai capturado antes: se a subida parou num pai
                // protegido com nome de parte (contêiner do clone
                // contendo o root, ou o próprio card construído),
                // as partes irmãs do clone ficariam congeladas ao
                // lado do card vivo — saem as não protegidas, as
                // exatas e a que contém o root ficam.
                Transform cloneParent = clone.parent;
                DestroyCopy(clone);
                if (cloneParent != null && root != null &&
                    IsCardPartName(cloneParent.name))
                    DestroyCardPartChildren(cloneParent, root,
                        null);
            }
            return removed;
        }

        // Nó que a varredura de cena nunca destrói inteiro: root,
        // ancestral do root, contêiner construído, ancestral dele
        // e parte/visual/wrapper EXATOS da cópia construída.
        // Parte exata DESANEXADA do contêiner não é protegida
        // (IsBuiltPart só preserva sob o contêiner): é fantasma.
        private static bool IsProtectedSceneNode(Transform node,
            RectTransform root)
        {
            if (node == null) return true;
            if (node == root ||
                (root != null && root.IsChildOf(node)))
                return true;
            if (s_BuiltRoot != null &&
                (node == (Transform)s_BuiltRoot ||
                 s_BuiltRoot.IsChildOf(node)))
                return true;
            return IsBuiltPart(node, s_BuiltRoot) ||
                IsBuiltVisualNode(node, s_BuiltRoot) ||
                IsBuiltAncestor(node, s_BuiltRoot);
        }

        // Objeto tem dono alheio? Clone nosso só carrega
        // RectTransform + uGUI (Image/Text/Button são
        // UIBehaviour) + o updater duplicado — esse pode morrer
        // inteiro. Qualquer outro MonoBehaviour NA SUBÁRVORE
        // marca dono alheio que só recebeu um updater por
        // engano/prefab: script num filho do clone (outro
        // módulo reparentado p/ dentro dele) não pode morrer
        // junto na destruição inteira. Aloca, mas só no caminho
        // de remoção, que já alocou o array da busca global.
        private static bool HasForeignMonoBehaviour(Transform node)
        {
            MonoBehaviour[] behaviours =
                node.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] != null &&
                    !(behaviours[i] is
                        UnityEngine.EventSystems.UIBehaviour) &&
                    !(behaviours[i] is WeaponHudUpdater))
                    return true;
            return false;
        }

        // Partes do card sob objeto alheio/genérico que perdeu
        // só o updater, em QUALQUER profundidade: sem isto o
        // MedidorMunicao/FileiraArmas dele ficava congelado e
        // clicável ao lado do card vivo — inclusive aninhado
        // num wrapper genérico, que a varredura antiga (só
        // filhos diretos) não alcançava. Nó genérico nunca sai
        // (é do dono), só se desce nele. Filho protegido
        // (contém root/card construído ou é parte exata) e a
        // cadeia de <paramref name="keep"/> nunca saem aqui.
        private static void DestroyCardPartChildren(
            Transform parent, RectTransform root, Transform keep)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                // DestroyImmediate dispara OnDestroy síncrono,
                // que pode destruir parent/root ou encolher os
                // filhos no meio da travessia.
                if (parent == null || root == null) return;
                if (i >= parent.childCount) continue;
                Transform child = parent.GetChild(i);
                if (keep != null &&
                    (child == keep || keep.IsChildOf(child)))
                {
                    DestroyCardPartChildren(child, root, keep);
                    continue;
                }
                if (IsProtectedSceneNode(child, root)) continue;
                if (IsCardPartName(child.name))
                    DestroyCopy(child);
                else
                    DestroyCardPartChildren(child, root, keep);
            }
        }

        /// <summary>
        /// Remove, síncrono, todo componente estranho de
        /// <paramref name="node"/> que dispute clique, desenho ou
        /// layout com o card construído. Duplicado no mesmo
        /// GameObject não aparece em varredura por nome/updater:
        /// Selectable extra (Button/Toggle/Slider) disputava o
        /// clique da troca primária/secundárias/punho, Graphic
        /// extra no nó do ícone/munição desenhava a arma/munição
        /// velha por cima da escrita do updater no visual exato,
        /// Shadow duplicava o desenho deslocado, Mask/RectMask2D
        /// recortava o card, LayoutGroup/LayoutElement/fitters
        /// reposicionavam, Animator/Animation sobrescreviam
        /// posição/alpha a cada frame contra qualquer reparo,
        /// slots/visuais, CanvasScaler quebrava a escala do raiz,
        /// GraphicRaycaster roubava o toque, EventTrigger
        /// interceptava o ponteiro e Canvas/CanvasGroup fora dos
        /// elementos da personalização escondiam o card (alpha 0/
        /// blocksRaycasts) ou o vazavam sobre o menu
        /// (ignoreParentGroups/overrideSorting). Só o componente
        /// sai; o nó fica. Em card/fileira
        /// (<paramref name="allowElementGroup"/>) o primeiro
        /// CanvasGroup — opacidade da personalização — e um
        /// eventual Canvas dinâmico são legítimos e ficam, mas o
        /// grupo nunca pode ignorar os ancestrais: é o alpha do
        /// raiz que esconde o HUD nos menus. Grupo extra no mesmo
        /// elemento multiplicaria por fora do que a personalização
        /// escreve no primeiro. Buffer reutilizável com o mesmo
        /// cuidado de reentrância dos demais.
        /// </summary>
        private static void RemoveStrayControls(Transform node,
            Button keepButton, Graphic keepGraphic,
            bool allowElementGroup)
        {
            if (node == null) return;
            bool useBuffer = !s_ComponentBufferInUse;
            var components = useBuffer
                ? s_ComponentBuffer
                : new System.Collections.Generic.List<Component>();
            if (useBuffer) s_ComponentBufferInUse = true;
            try
            {
                node.GetComponents(components);
                bool keptGroup = false;
                for (int i = 0; i < components.Count; i++)
                {
                    Component component = components[i];
                    // DestroyImmediate dispara OnDestroy síncrono,
                    // que pode destruir os demais da lista.
                    if (component == null ||
                        component is Transform ||
                        component == keepButton ||
                        component == keepGraphic ||
                        component is WeaponHudUpdater)
                        continue;
                    if (component is CanvasGroup group)
                    {
                        if (allowElementGroup && !keptGroup)
                        {
                            keptGroup = true;
                            if (group.ignoreParentGroups)
                                group.ignoreParentGroups = false;
                            continue;
                        }
                        Object.DestroyImmediate(group);
                        continue;
                    }
                    if (allowElementGroup &&
                        (component is Canvas ||
                         component is HudDynamicCanvas))
                        continue;
                    if (component is Selectable ||
                        component is Graphic ||
                        component is Shadow ||
                        component is Mask ||
                        component is RectMask2D ||
                        component is LayoutGroup ||
                        component is LayoutElement ||
                        component is ContentSizeFitter ||
                        component is AspectRatioFitter ||
                        component is Animator ||
                        component is Animation ||
                        component is Canvas ||
                        component is CanvasScaler ||
                        component is GraphicRaycaster ||
                        component is HudDynamicCanvas ||
                        component is
                            UnityEngine.EventSystems.EventTrigger)
                        Object.DestroyImmediate(component);
                }
            }
            finally
            {
                components.Clear();
                if (useBuffer) s_ComponentBufferInUse = false;
            }
        }

        /// <summary>
        /// Restaura, na cópia reaproveitada, as propriedades que
        /// nem a validação de referências nem o Poll do updater
        /// restauram: fundo/borda/trilha com sprite, cor ou tipo
        /// trocados por fora ficavam invisíveis/deformados para
        /// sempre (o Poll só escreve sprite/cor das bordas dos
        /// slots e cor/fração da barra; borda e trilha do card
        /// grande e os fundos ninguém reescreve), ícone sem
        /// preserveAspect deformava a arma, texto com fonte/
        /// tamanho/overflow trocados sumia, material custom
        /// ignorava o alpha do menu, raycastTarget num visual
        /// roubava o toque do botão, alphaHitTest alto no fundo
        /// matava o clique nas bordas do slot e transição
        /// ColorTint transparente escondia o botão clicável.
        /// Sprite/cor que o Poll escreve (ícones, textos, barra,
        /// bordas dos slots) NÃO são tocados aqui — só o que é
        /// invariante da construção. Geometria da personalização
        /// (posição/tamanho/escala/opacidade de card/fileira)
        /// também não. Já a geometria FINITA do contêiner, dos
        /// slots e dos visuais é invariante da construção — a
        /// personalização só move/escala card e fileira, e o Poll
        /// não restaura retângulo nenhum: slot/visual colapsado,
        /// deslocado, girado ou reordenado p/ trás do fundo por
        /// fora ficava invisível/inclicável para sempre sem
        /// rebuild. RepairBuiltGeometry restaura esses retângulos
        /// e a ordem de desenho; o retângulo do ícone do card é
        /// do updater (layout do punho) e fica p/ o re-Init.
        /// </summary>
        private static void RepairBuiltProperties(
            RectTransform candidate, RectTransform root)
        {
            // Foto única p/ a silhueta de cada posição (ícone
            // detectavelmente errado, abaixo): mesma regra da
            // construção, nunca leituras separadas do estado.
            WeaponCardState.CardSnapshot foto =
                WeaponCardState.Current;
            RepairDegenerateTransform(candidate);
            for (int i = 0; i < s_BuiltParts.Length; i++)
                RepairDegenerateTransform(s_BuiltParts[i]);

            for (int i = 0; i < s_BuiltButtons.Length; i++)
            {
                Button button = s_BuiltButtons[i];
                if (button.transition != Selectable.Transition.None)
                    button.transition = Selectable.Transition.None;
                if (button.navigation.mode != Navigation.Mode.None)
                    button.navigation =
                        new Navigation { mode = Navigation.Mode.None };
                Image target = s_BuiltTargets[i];
                RepairImage(target, HealthInventoryIcons.Panel,
                    Image.Type.Sliced,
                    HealthInventoryModule.PanelBackground, true);
                if (target.alphaHitTestMinimumThreshold != 0f &&
                    (target.sprite == null || target.sprite.texture == null
                        || target.sprite.texture.isReadable))
                    target.alphaHitTestMinimumThreshold = 0f;
                // Padding de raycast encolhido matava o toque nas
                // bordas do slot/card; expandido roubava o toque
                // do vizinho. Alpha/cor do CanvasRenderer são
                // multiplicadores fora da cor do Graphic: zerados
                // ou pretos por fora, escondiam o fundo sem tocar
                // na cor reparada acima — e ninguém os reescreve
                // (o Poll não escreve fundo nem renderer), então
                // o card/slot ficava invisível mas clicável para
                // sempre, sem rebuild. Opacidade legítima é o
                // CanvasGroup de card/fileira, nunca o renderer.
                if (target.raycastPadding != Vector4.zero)
                    target.raycastPadding = Vector4.zero;
                CanvasRenderer targetRenderer = target.canvasRenderer;
                if (targetRenderer.GetAlpha() != 1f)
                    targetRenderer.SetAlpha(1f);
                if (targetRenderer.GetColor() != Color.white)
                    targetRenderer.SetColor(Color.white);
            }

            for (int i = 0; i < s_BuiltVisuals.Length; i++)
            {
                Component visual = s_BuiltVisuals[i];
                RepairDegenerateTransform(
                    (RectTransform)visual.transform);
                var graphic = (MaskableGraphic)visual;
                if (graphic.raycastTarget) graphic.raycastTarget = false;
                if (graphic.material != null) graphic.material = null;
                if (!graphic.maskable) graphic.maskable = true;
                // Alpha/cor do CanvasRenderer são multiplicadores
                // fora da cor do Graphic: zerados ou pretos por
                // fora, ícone/munição/status/barra/borda sumiam
                // com cor e sprite certos, e o Poll (que só
                // escreve cor/sprite/texto do Graphic) nunca os
                // relia — card invisível mas clicável para sempre.
                // Opacidade legítima é CanvasGroup de card/fileira.
                CanvasRenderer renderer = graphic.canvasRenderer;
                if (renderer.GetAlpha() != 1f)
                    renderer.SetAlpha(1f);
                if (renderer.GetColor() != Color.white)
                    renderer.SetColor(Color.white);
                // CanvasRenderer.cull posto por fora: gráfico
                // íntegro e habilitado, mas nunca desenhado — o
                // Poll escreve sprite/texto e não religa o cull,
                // então ícone/munição sumiam para sempre.
                if (renderer.cull)
                    renderer.cull = false;

                // Índices fixos de s_BuiltVisuals (ver construção):
                // 0 ícone do card, 1 munição, 2 status, 3 barra,
                // 4–6 ícones, 7–9 munições, 10–12 bordas dos
                // slots, 13 trilha, 14 borda do card.
                if (i == 0 || (i >= 4 && i <= 6))
                {
                    var icon = (Image)visual;
                    if (icon.type != Image.Type.Simple)
                        icon.type = Image.Type.Simple;
                    if (!icon.preserveAspect)
                        icon.preserveAspect = true;
                    if (icon.color != Color.white)
                        icon.color = Color.white;
                    // Sprite detectavelmente errado volta p/ a
                    // silhueta da posição na foto: null/textura
                    // morta renderiza branco/vazio e o Poll, sem
                    // ícone real ainda, só esconde o ícone em vez
                    // de restaurar a silhueta; punho no lugar de
                    // arma idem (o Poll preserva "a silhueta desta
                    // arma" sem conferir o sprite exibido no card,
                    // e no slot o exclui da preservação e esconde).
                    // Sprite arbitrário vivo não é tocado: pode ser
                    // o ícone real que o Poll escreveu, e trocá-lo
                    // pela silhueta a cada Build sujaria o canvas
                    // à toa — o Poll o substitui quando o real
                    // existe. Punho do slot é do Poll (ApplyTo).
                    if (i == 0 && foto.IsArmed)
                        RepairIconSprite(icon,
                            InitialWeaponIcon(foto.PrincipalIndex));
                    else if (i >= 4 && i < 4 + FistSlotIndex)
                        RepairIconSprite(icon, InitialWeaponIcon(
                            foto.GetSecondary(i - 4)));
                }
                else if (i == 3)
                {
                    var fill = (Image)visual;
                    RepairImage(fill,
                        HealthInventoryIcons.BarRoundedRect,
                        Image.Type.Filled, null, false);
                    if (fill.fillMethod !=
                        Image.FillMethod.Horizontal)
                        fill.fillMethod = Image.FillMethod.Horizontal;
                    if (fill.fillOrigin !=
                        (int)Image.OriginHorizontal.Left)
                        fill.fillOrigin =
                            (int)Image.OriginHorizontal.Left;
                }
                else if (i >= 10 && i <= 12)
                {
                    // Sprite/cor da borda do slot são do Poll
                    // (destaque da troca); tipo/9-slice são daqui.
                    RepairImage((Image)visual, null,
                        Image.Type.Sliced, null, false);
                }
                else if (i == 13)
                {
                    RepairImage((Image)visual,
                        HealthInventoryIcons.BarRoundedRect,
                        Image.Type.Simple,
                        new Color(0f, 0f, 0f, 0.40f), false);
                }
                else if (i == 14)
                {
                    RepairImage((Image)visual,
                        HealthInventoryIcons.BorderSelected,
                        Image.Type.Sliced, MeterBorderColor, false);
                }
                else
                {
                    var text = (Text)visual;
                    int fontSize = i == 1 ? 40 : i == 2 ? 21 : 16;
                    if (text.fontSize != fontSize)
                        text.fontSize = fontSize;
                    FontStyle style = i == 1
                        ? FontStyle.Bold : FontStyle.Normal;
                    if (text.fontStyle != style)
                        text.fontStyle = style;
                    if (text.alignment != TextAnchor.MiddleLeft)
                        text.alignment = TextAnchor.MiddleLeft;
                    // Fonte trocada por outra (não só null):
                    // munição/status ilegíveis para sempre, o
                    // Poll só escreve o texto. A de construção é
                    // sempre HudTheme.Font (AddText).
                    if (HudTheme.Font != null &&
                        text.font != HudTheme.Font)
                        text.font = HudTheme.Font;
                    if (!text.supportRichText)
                        text.supportRichText = true;
                    if (text.resizeTextForBestFit)
                        text.resizeTextForBestFit = false;
                    if (text.horizontalOverflow !=
                        HorizontalWrapMode.Overflow)
                        text.horizontalOverflow =
                            HorizontalWrapMode.Overflow;
                    if (text.verticalOverflow !=
                        VerticalWrapMode.Overflow)
                        text.verticalOverflow =
                            VerticalWrapMode.Overflow;
                    if (text.lineSpacing != 1f)
                        text.lineSpacing = 1f;
                    if (text.alignByGeometry)
                        text.alignByGeometry = false;
                    // Texto em si NÃO é escrito aqui, nem o do
                    // punho: é do updater, e o re-Init da
                    // reaproveitação zera o cache de "já limpo"
                    // dele p/ ele mesmo limpar/reescrever no Poll.
                }
            }
            RepairBuiltGeometry(candidate, root);
        }

        // Retângulos invariantes da construção (ver doc de
        // RepairBuiltProperties). Só restaura nó filho DIRETO do
        // pai de construção: com wrapper intermediário, o
        // retângulo local é relativo ao wrapper e restaurar o
        // valor de construção deslocaria o visual legítimo —
        // wrapper continua só com o reparo degenerado. Escala/
        // rotação de slot/visual/contêiner são identidade da
        // construção (personalização escala card/fileira, nunca
        // eles); rotação de card/fileira idem, sem tocar na
        // posição/tamanho/escala personalizados deles.
        private static void RepairBuiltGeometry(
            RectTransform candidate, RectTransform root)
        {
            // Candidate SENDO o root: retângulo/escala/rotação
            // dele são do chamador, nunca restaurados aqui.
            if (candidate != root)
            {
                RestoreRect(candidate, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero);
                if (candidate.localScale != Vector3.one)
                    candidate.localScale = Vector3.one;
                if (candidate.localRotation != Quaternion.identity)
                    candidate.localRotation = Quaternion.identity;
            }
            for (int i = 0; i < s_BuiltParts.Length; i++)
            {
                RectTransform part = s_BuiltParts[i];
                if (part.localRotation != Quaternion.identity)
                    part.localRotation = Quaternion.identity;
                if (i < 2)
                {
                    // Card/fileira: posição/tamanho/escala são da
                    // personalização, mas o pivô (1,1) é
                    // invariante do catálogo (cresce p/ esquerda/
                    // baixo ao redimensionar). Pivô trocado por
                    // fora deslocava a origem da escala p/ sempre
                    // e o clamp da personalização passava a
                    // trabalhar sobre o canto errado.
                    if (part.pivot != Vector2.one)
                        part.pivot = Vector2.one;
                    continue;
                }
                if (part.localScale != Vector3.one)
                    part.localScale = Vector3.one;
                if (part.parent != s_BuiltParts[1]) continue;
                float slotWidth = (ClusterWidth -
                    (SlotCount - 1) * SlotGap) / SlotCount;
                float x = (i - 2) * (slotWidth + SlotGap);
                RestoreRect(part,
                    new Vector2(x / ClusterWidth, 0f),
                    new Vector2((x + slotWidth) / ClusterWidth, 1f),
                    Vector2.zero, Vector2.zero);
            }
            for (int i = 0; i < s_BuiltVisuals.Length; i++)
            {
                var rect =
                    (RectTransform)s_BuiltVisuals[i].transform;
                if (rect.localScale != Vector3.one)
                    rect.localScale = Vector3.one;
                if (rect.localRotation != Quaternion.identity)
                    rect.localRotation = Quaternion.identity;
                // Pai de construção de cada visual: card (0–3,
                // 13, 14), slot dono (4–12) ou a trilha (barra 3).
                Transform owner = i == 3
                    ? s_BuiltVisuals[13].transform
                    : i <= 2 || i >= 13
                        ? s_BuiltParts[0]
                        : s_BuiltParts[2 + (i - 4) % SlotCount];
                if (rect.parent != owner || i == 0) continue;
                switch (i)
                {
                    case 1: // munição do card
                        RestoreRect(rect, new Vector2(0f, 1f),
                            new Vector2(0f, 1f),
                            new Vector2(14f, -62f),
                            new Vector2(140f, -10f));
                        break;
                    case 2: // status do card
                        RestoreRect(rect, Vector2.zero, Vector2.zero,
                            new Vector2(14f, 18f),
                            new Vector2(174f, 46f));
                        break;
                    case 3: // preenchimento, dentro da trilha
                    case 10:
                    case 11:
                    case 12: // bordas dos slots
                    case 14: // borda do card
                        RestoreRect(rect, Vector2.zero, Vector2.one,
                            Vector2.zero, Vector2.zero);
                        break;
                    case 13: // trilha da barra
                        RestoreRect(rect, new Vector2(0f, 0f),
                            new Vector2(1f, 0f),
                            new Vector2(10f, 7f),
                            new Vector2(-10f, 12f));
                        break;
                    default:
                        if (i >= 4 && i <= 6)
                        {
                            bool fist = i - 4 == FistSlotIndex;
                            RestoreRect(rect,
                                new Vector2(0.5f, 1f),
                                new Vector2(0.5f, 1f),
                                fist
                                    ? new Vector2(-34f, -80f)
                                    : new Vector2(-52f, -82f),
                                fist
                                    ? new Vector2(34f, -12f)
                                    : new Vector2(52f, -10f));
                        }
                        else // munição do slot (7–9)
                        {
                            RestoreRect(rect, Vector2.zero,
                                Vector2.zero,
                                new Vector2(10f, 9f),
                                new Vector2(80f, 31f));
                        }
                        break;
                }
            }
            // Ordem de desenho da construção: visual reordenado
            // p/ trás do fundo do card/slot some mesmo íntegro, e
            // o Poll não reordena. Só quando os filhos diretos
            // são exatamente os construídos (sem wrapper).
            if (candidate.childCount == 2 &&
                s_BuiltParts[0].parent == candidate &&
                s_BuiltParts[1].parent == candidate)
            {
                SetSibling(s_BuiltParts[0], 0);
                SetSibling(s_BuiltParts[1], 1);
            }
            RectTransform meter = s_BuiltParts[0];
            if (meter.childCount == 5 &&
                s_BuiltVisuals[1].transform.parent == meter &&
                s_BuiltVisuals[0].transform.parent == meter &&
                s_BuiltVisuals[2].transform.parent == meter &&
                s_BuiltVisuals[13].transform.parent == meter &&
                s_BuiltVisuals[14].transform.parent == meter)
            {
                SetSibling(s_BuiltVisuals[1].transform, 0);
                SetSibling(s_BuiltVisuals[0].transform, 1);
                SetSibling(s_BuiltVisuals[2].transform, 2);
                SetSibling(s_BuiltVisuals[13].transform, 3);
                SetSibling(s_BuiltVisuals[14].transform, 4);
            }
            RectTransform row = s_BuiltParts[1];
            if (row.childCount == SlotCount &&
                s_BuiltParts[2].parent == row &&
                s_BuiltParts[3].parent == row &&
                s_BuiltParts[4].parent == row)
                for (int i = 0; i < SlotCount; i++)
                    SetSibling(s_BuiltParts[2 + i], i);
            for (int i = 0; i < SlotCount; i++)
            {
                RectTransform slot = s_BuiltParts[2 + i];
                if (slot.childCount != 3 ||
                    s_BuiltVisuals[4 + i].transform.parent != slot ||
                    s_BuiltVisuals[7 + i].transform.parent != slot ||
                    s_BuiltVisuals[10 + i].transform.parent != slot)
                    continue;
                SetSibling(s_BuiltVisuals[4 + i].transform, 0);
                SetSibling(s_BuiltVisuals[7 + i].transform, 1);
                SetSibling(s_BuiltVisuals[10 + i].transform, 2);
            }
        }

        // Só escreve o que difere: setter de RectTransform suja
        // o layout do Canvas e Build repetido é no-op. Pivô
        // (0,5; 0,5) é o de construção de contêiner/slot/visual.
        private static void RestoreRect(RectTransform rect,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rect.anchorMin != anchorMin)
                rect.anchorMin = anchorMin;
            if (rect.anchorMax != anchorMax)
                rect.anchorMax = anchorMax;
            if (rect.pivot != new Vector2(0.5f, 0.5f))
                rect.pivot = new Vector2(0.5f, 0.5f);
            if (rect.offsetMin != offsetMin)
                rect.offsetMin = offsetMin;
            if (rect.offsetMax != offsetMax)
                rect.offsetMax = offsetMax;
        }

        private static void SetSibling(Transform node, int index)
        {
            if (node.GetSiblingIndex() != index)
                node.SetSiblingIndex(index);
        }

        // Só sprite detectavelmente errado (ver RepairBuilt-
        // Properties): null, textura morta ou o punho no lugar
        // de uma arma. O desejado é a silhueta da posição; o
        // Poll troca pelo ícone real no re-Init seguinte.
        private static void RepairIconSprite(Image icon,
            Sprite silhouette)
        {
            if (icon.sprite == null ||
                icon.sprite.texture == null ||
                icon.sprite == FistIcon.Sprite)
                icon.sprite = silhouette;
        }

        // Sprite/cor null = propriedade do Poll, não tocar.
        private static void RepairImage(Image image, Sprite sprite,
            Image.Type type, Color? color, bool raycast)
        {
            if (sprite != null && image.sprite != sprite)
                image.sprite = sprite;
            if (image.type != type) image.type = type;
            if (color.HasValue && image.color != color.Value)
                image.color = color.Value;
            if (image.raycastTarget != raycast)
                image.raycastTarget = raycast;
            if (image.material != null) image.material = null;
            if (!image.maskable) image.maskable = true;
            // Fundo do botão com cull: clicável mas invisível
            // para sempre (ninguém reescreve o fundo).
            if (image.canvasRenderer.cull)
                image.canvasRenderer.cull = false;
            if (type == Image.Type.Sliced)
            {
                if (!image.fillCenter) image.fillCenter = true;
                if (image.pixelsPerUnitMultiplier != 1f)
                    image.pixelsPerUnitMultiplier = 1f;
            }
        }

        // Escala zero/NaN/∞ esconde e mata o clique do nó para
        // sempre sem rebuild; âncora/pivô/offset/rotação NaN/∞
        // envenenam o layout e o batch do Canvas inteiro (mesmo
        // critério do HudTheme.Rect). Valor finito — inclusive
        // posição/tamanho/escala da personalização — não é tocado.
        private static void RepairDegenerateTransform(
            RectTransform rect)
        {
            if (rect == null) return;
            Vector3 scale = rect.localScale;
            Vector3 fixedScale = new Vector3(
                IsFinite(scale.x) && scale.x != 0f ? scale.x : 1f,
                IsFinite(scale.y) && scale.y != 0f ? scale.y : 1f,
                IsFinite(scale.z) && scale.z != 0f ? scale.z : 1f);
            if (fixedScale != scale) rect.localScale = fixedScale;
            Quaternion rotation = rect.localRotation;
            if (!IsFinite(rotation.x) || !IsFinite(rotation.y) ||
                !IsFinite(rotation.z) || !IsFinite(rotation.w))
                rect.localRotation = Quaternion.identity;
            // Só escreve se algo mudou: setter de RectTransform
            // suja o layout do Canvas, e Build repetido é no-op.
            Vector2 finite = Finite(rect.anchorMin);
            if (finite != rect.anchorMin) rect.anchorMin = finite;
            finite = Finite(rect.anchorMax);
            if (finite != rect.anchorMax) rect.anchorMax = finite;
            finite = Finite(rect.pivot);
            if (finite != rect.pivot) rect.pivot = finite;
            finite = Finite(rect.offsetMin);
            if (finite != rect.offsetMin) rect.offsetMin = finite;
            finite = Finite(rect.offsetMax);
            if (finite != rect.offsetMax) rect.offsetMax = finite;
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static Vector2 Finite(Vector2 value) =>
            new Vector2(
                IsFinite(value.x) ? value.x : 0f,
                IsFinite(value.y) ? value.y : 0f);

        private static void CollectGhosts(Transform parent,
            RectTransform keep,
            System.Collections.Generic.List<Transform> ghosts)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                // DestroyImmediate do updater estranho abaixo
                // dispara OnDestroy síncrono, que pode remover
                // filhos, encolher a lista ou até destruir o pai/a
                // subárvore no meio da travessia (rebuild reentrante).
                if (parent == null) return;
                if (i >= parent.childCount) continue;
                Transform node = parent.GetChild(i);
                bool keepOrAncestor = keep != null &&
                    (node == keep || keep.IsChildOf(node));
                bool builtPart = IsBuiltPart(node, keep);
                // Nó EXATO de um visual/botão/fundo construído sob o
                // mantido (IconeArma, Municao, Borda…): updater
                // duplicado NELE não pode derrubar o nó inteiro —
                // antes a regra "tem updater ⇒ fantasma" destruía o
                // ícone/texto legítimo, o IsCompleteCard falhava e
                // cada Build rebuildava o card (perdendo a
                // personalização) por um componente estranho. Sai
                // só o updater, como nas partes.
                bool builtVisualNode = IsBuiltVisualNode(node, keep);
                // Wrapper entre o contêiner e uma parte/visual
                // legítimo (personalização): updater estranho NELE
                // não pode derrubar o wrapper inteiro — a regra
                // "tem updater ⇒ fantasma" destruía card/slot
                // legítimo junto e forçava rebuild (perdendo a
                // personalização) por um componente estranho. Sai
                // só o updater, como nas partes.
                bool builtAncestor = IsBuiltAncestor(node, keep);
                if (!keepOrAncestor && !builtPart && !builtVisualNode &&
                    !builtAncestor &&
                    (IsCardPartName(node.name) ||
                     node.GetComponent<WeaponHudUpdater>() != null))
                {
                    ghosts.Add(node);
                    continue; // descendentes vão junto com o pai
                }
                if (keepOrAncestor || builtPart || builtVisualNode ||
                    builtAncestor)
                {
                    // Contêiner mantido, ancestral dele e parte
                    // legítima (card/fileira/slot) não podem ser
                    // destruídos, mas updater fantasma NELES — inclusive
                    // um segundo updater no mesmo GameObject, que o
                    // GetComponent antigo nem via — sairia assinado
                    // disputando a troca com o construído: sai só o
                    // componente, o nó fica.
                    RemoveStrayUpdaters(node);
                    if (node == null) continue; // destruído no OnDestroy
                }
                // Desce inclusive na subárvore do mantido: um
                // WeaponHud (ou parte duplicada) aninhado DENTRO
                // dele também é fantasma.
                CollectGhosts(node, keep, ghosts);
            }
        }

        // Nomes estáveis do card e das suas partes (contrato de
        // personalização): nenhum outro módulo cria nós com estes
        // nomes, então nó assim fora das partes exatas construídas
        // é resíduo de cópia antiga do card. Inclui o sufixo que a
        // Unity põe ao duplicar/instanciar ("SlotPunho (Clone)",
        // "WeaponHud (1)"): parte clonada sem updater escapava da
        // igualdade exata e ficava visível/clicável ao lado do
        // card novo. Parte legítima renomeada assim continua
        // preservada — quem decide é IsBuiltPart, antes do nome.
        // Inclui também os nomes ÚNICOS dos visuais do card
        // (IconeArma/StatusMunicao/MunicaoTrilha/
        // MunicaoPreenchimento — nenhum outro módulo os cria):
        // visual desanexado/clonado FORA do contêiner, filho do
        // root, escapava da varredura (só partes eram nomeadas) e
        // desenhava arma/status/barra velhos por cima do card.
        // Os nomes genéricos dos demais visuais (Icone/Municao/
        // Borda) NÃO entram: mochila e inventário criam nós com
        // esses nomes e seriam destruídos como fantasma.
        private static bool IsCardPartName(string name) =>
            IsCardPartName(name, "WeaponHud") ||
            IsCardPartName(name, "MedidorMunicao") ||
            IsCardPartName(name, "FileiraArmas") ||
            IsCardPartName(name, SlotNames[0]) ||
            IsCardPartName(name, SlotNames[1]) ||
            IsCardPartName(name, SlotNames[FistSlotIndex]) ||
            IsCardPartName(name, "IconeArma") ||
            IsCardPartName(name, "StatusMunicao") ||
            IsCardPartName(name, "MunicaoTrilha") ||
            IsCardPartName(name, "MunicaoPreenchimento");

        private static bool IsCardPartName(string name, string part) =>
            name == part ||
            (name.Length > part.Length + 2 &&
             name.StartsWith(part, System.StringComparison.Ordinal) &&
             name[part.Length] == ' ' &&
             name[part.Length + 1] == '(');

        // Parte EXATA da cópia mantida (card/fileira/slot legítimo):
        // só preserva sob o keep — a mesma parte desanexada p/ fora
        // dele (ou sem keep, cópia antiga inteira) é fantasma.
        private static bool IsBuiltPart(Transform node,
            RectTransform keep)
        {
            if (keep == null || s_BuiltParts == null ||
                !node.IsChildOf(keep))
                return false;
            for (int i = 0; i < s_BuiltParts.Length; i++)
                if (node == s_BuiltParts[i]) return true;
            return false;
        }

        // Nó EXATO que hospeda um visual/botão/fundo construído sob
        // o mantido: preservado na varredura (só o updater
        // estranho dele sai). Fora do mantido não preserva nada —
        // visual desanexado é fantasma como qualquer parte.
        private static bool IsBuiltVisualNode(Transform node,
            RectTransform keep)
        {
            if (keep == null || !node.IsChildOf(keep)) return false;
            if (s_BuiltVisuals != null)
                for (int i = 0; i < s_BuiltVisuals.Length; i++)
                    if (s_BuiltVisuals[i] != null &&
                        node == s_BuiltVisuals[i].transform)
                        return true;
            if (s_BuiltButtons != null)
                for (int i = 0; i < s_BuiltButtons.Length; i++)
                    if (s_BuiltButtons[i] != null &&
                        node == s_BuiltButtons[i].transform)
                        return true;
            if (s_BuiltTargets != null)
                for (int i = 0; i < s_BuiltTargets.Length; i++)
                    if (s_BuiltTargets[i] != null &&
                        node == s_BuiltTargets[i].transform)
                        return true;
            return false;
        }

        // Ancestral (wrapper) de uma parte/visual/botão/fundo
        // EXATO sob o mantido: preservado nas varreduras — só os
        // componentes estranhos dele saem. Fora do mantido não
        // preserva nada.
        private static bool IsBuiltAncestor(Transform node,
            RectTransform keep)
        {
            if (keep == null || node == keep ||
                !node.IsChildOf(keep))
                return false;
            if (s_BuiltParts != null)
                for (int i = 0; i < s_BuiltParts.Length; i++)
                    if (s_BuiltParts[i] != null &&
                        s_BuiltParts[i] != node &&
                        s_BuiltParts[i].IsChildOf(node))
                        return true;
            if (s_BuiltVisuals != null)
                for (int i = 0; i < s_BuiltVisuals.Length; i++)
                    if (s_BuiltVisuals[i] != null &&
                        s_BuiltVisuals[i].transform != node &&
                        s_BuiltVisuals[i].transform.IsChildOf(node))
                        return true;
            if (s_BuiltButtons != null)
                for (int i = 0; i < s_BuiltButtons.Length; i++)
                    if (s_BuiltButtons[i] != null &&
                        s_BuiltButtons[i].transform != node &&
                        s_BuiltButtons[i].transform.IsChildOf(node))
                        return true;
            if (s_BuiltTargets != null)
                for (int i = 0; i < s_BuiltTargets.Length; i++)
                    if (s_BuiltTargets[i] != null &&
                        s_BuiltTargets[i].transform != node &&
                        s_BuiltTargets[i].transform.IsChildOf(node))
                        return true;
            return false;
        }

        /// <summary>
        /// Destrói, síncrono, o overlay FORA do contêiner mas
        /// dentro de wrapper entre <paramref name="root"/> e o
        /// card: irmão estranho do contêiner (ou do wrapper
        /// seguinte) e componente estranho do próprio wrapper
        /// (Graphic/Button/Mask/Layout/CanvasGroup desenhando,
        /// clicando, recortando ou escondendo o card), com a
        /// escala degenerada do wrapper reparada. Candidate
        /// filho direto do root (o normal) ou SENDO o root: nada
        /// acima dele é tocado — irmãos no root são os outros
        /// módulos. DestroyImmediate dispara OnDestroy síncrono,
        /// que pode destruir candidate/wrapper/root no meio:
        /// vivos reconferidos a cada passo. Devolve se o card
        /// continua íntegro depois da varredura.
        /// </summary>
        private static bool DestroyStrayAncestors(
            RectTransform candidate, RectTransform root)
        {
            if (candidate == null || root == null ||
                candidate == root)
                return candidate != null &&
                    IsCompleteCard(candidate);
            for (Transform wrapper = candidate.parent;
                wrapper != null && wrapper != root;)
            {
                Transform parent = wrapper.parent;
                RemoveStrayControls(wrapper, null, null, false);
                if (candidate == null || root == null ||
                    wrapper == null)
                    break;
                RepairDegenerateTransform(
                    wrapper as RectTransform);
                for (int i = wrapper.childCount - 1; i >= 0; i--)
                {
                    if (wrapper == null || candidate == null ||
                        root == null)
                        break;
                    if (i >= wrapper.childCount) continue;
                    Transform child = wrapper.GetChild(i);
                    // O nó da cadeia até o card fica; qualquer
                    // outro filho do wrapper é overlay/resíduo.
                    if (child == candidate ||
                        candidate.IsChildOf(child))
                        continue;
                    DestroyCopy(child);
                }
                if (candidate == null || root == null) break;
                wrapper = parent;
            }
            return candidate != null && IsCompleteCard(candidate);
        }

        /// <summary>
        /// Destrói, síncrono, todo filho estranho dentro do card
        /// mantido: nó que não é parte/visual/botão/fundo EXATO
        /// nem wrapper de um deles é resíduo/clone (ícone, munição,
        /// borda ou botão duplicado desenhando/clicando por cima
        /// da primária/secundárias/punho). Wrapper preservado
        /// perde Button/Graphic estranho próprio (overlay
        /// clicável/desenhado sobre a parte). Coleta antes de
        /// destruir, buffer reutilizável. Devolve se o card
        /// continua íntegro depois da varredura.
        /// </summary>
        private static bool DestroyStrayChildren(
            RectTransform candidate)
        {
            bool useBuffer = !s_GhostBufferInUse;
            var strays = useBuffer
                ? s_GhostBuffer
                : new System.Collections.Generic.List<Transform>();
            if (useBuffer) s_GhostBufferInUse = true;
            try
            {
                CollectStrayChildren(candidate, candidate, strays);
                for (int i = 0; i < strays.Count; i++)
                    DestroyCopy(strays[i]);
            }
            finally
            {
                strays.Clear();
                if (useBuffer) s_GhostBufferInUse = false;
            }
            return candidate != null && IsCompleteCard(candidate);
        }

        private static void CollectStrayChildren(Transform parent,
            RectTransform candidate,
            System.Collections.Generic.List<Transform> strays)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                // DestroyImmediate de controle estranho dispara
                // OnDestroy síncrono, que pode encolher os filhos
                // ou destruir a subárvore no meio da travessia.
                if (parent == null) return;
                if (i >= parent.childCount) continue;
                Transform node = parent.GetChild(i);
                bool builtPart = IsBuiltPart(node, candidate);
                bool builtVisualNode =
                    IsBuiltVisualNode(node, candidate);
                if (!builtPart && !builtVisualNode &&
                    !IsBuiltAncestor(node, candidate))
                {
                    strays.Add(node);
                    continue; // descendentes vão junto com o pai
                }
                if (!builtPart && !builtVisualNode)
                {
                    // Wrapper: componente próprio é overlay
                    // estranho sobre a parte legítima (grupo/máscara/
                    // layout dele escondiam/recortavam a parte), e
                    // escala degenerada dele idem.
                    RemoveStrayControls(node, null, null, false);
                    if (node == null) continue;
                    RepairDegenerateTransform(node as RectTransform);
                }
                CollectStrayChildren(node, candidate, strays);
            }
        }

        private static void DestroyCopy(Transform copy)
        {
            if (copy == null) return;
            // SetActive(false) antes: cobre até um DestroyImmediate
            // recusado — fantasma invisível e não clicável, nunca um
            // frame visível ao lado do card novo. O OnDisable
            // síncrono pode destruir a própria cópia: sem
            // reconferir, copy.gameObject lançava
            // MissingReference e abortava o Build inteiro por um
            // fantasma que já tinha saído.
            copy.gameObject.SetActive(false);
            if (copy == null) return;
            Object.DestroyImmediate(copy.gameObject);
        }

        /// <summary>
        /// Destrói a cópia construída anterior inteira antes do
        /// rebuild, sem levar o root do chamador junto:
        /// - partes/visuais/botões/fundos EXATOS desanexados do
        ///   contêiner (reparentados p/ fora, renomeados ou sob
        ///   outro root) são destruídos um a um — DestroyCopy do
        ///   contêiner não os alcança e a varredura por nome só vê
        ///   este root com o nome original; sem isto o slot/card
        ///   desanexado ficava visível e clicável (listener ainda
        ///   chamando o updater morto) ao lado do card novo;
        /// - root DENTRO da cópia antiga (ou de uma parte
        ///   desanexada) é tirado de lá antes da destruição —
        ///   destruir a cópia destruía o root e o Build seguinte
        ///   construía num objeto morto;
        /// - root SENDO o contêiner antigo: o nó fica (é do
        ///   chamador), saem o updater e os filhos (card/fileira).
        /// Arrays capturados em locais: DestroyImmediate dispara
        /// OnDestroy síncrono, que pode reconstruir o card e trocar
        /// os s_Built* no meio do caminho — esta limpeza só pode
        /// tocar na cópia VELHA, nunca na recém-construída.
        /// </summary>
        private static void DestroyPreviousCopy(RectTransform root)
        {
            RectTransform builtRoot = s_BuiltRoot;
            WeaponHudUpdater builtUpdater = s_BuiltUpdater;
            RectTransform[] parts = s_BuiltParts;
            Component[] visuals = s_BuiltVisuals;
            Button[] buttons = s_BuiltButtons;
            Image[] targets = s_BuiltTargets;

            if (parts != null)
                for (int i = 0; i < parts.Length; i++)
                    DestroyDetachedNode(parts[i], builtRoot, root);
            if (visuals != null)
                for (int i = 0; i < visuals.Length; i++)
                    if (visuals[i] != null)
                        DestroyDetachedNode(visuals[i].transform,
                            builtRoot, root);
            if (buttons != null)
                for (int i = 0; i < buttons.Length; i++)
                    if (buttons[i] != null)
                        DestroyDetachedNode(buttons[i].transform,
                            builtRoot, root);
            if (targets != null)
                for (int i = 0; i < targets.Length; i++)
                    if (targets[i] != null)
                        DestroyDetachedNode(targets[i].transform,
                            builtRoot, root);

            // Root sendo um nó EXATO da cópia velha (contêiner, card,
            // slot ou nó de visual/botão que virou o root): o nó
            // fica — é do chamador — mas filhos e botão dele são
            // resíduo clicável do card velho e saem; o contêiner
            // velho, se for outro nó, sai inteiro como abaixo.
            bool rootIsOldNode = builtRoot == root ||
                IsExactOldNode(root, parts, visuals, buttons, targets);
            if (builtRoot != null && builtRoot != root)
            {
                RescueRoot(root, builtRoot);
                DestroyCopy(builtRoot);
            }
            // Updater EXATO movido p/ fora do contêiner (nó alheio
            // fora do root e dos ancestrais dele, ou movido por
            // callback síncrono depois da varredura de cena, que
            // ainda tem throttle): DestroyCopy do contêiner e das
            // partes desanexadas não o alcança e ele ficava
            // assinado no WeaponCardState disputando a troca com
            // o card reconstruído. A referência exata é conhecida,
            // então sai o componente aqui, sem depender de
            // varredura — o nó que o hospeda fica. No contêiner
            // destruído acima ele já é fake null e isto é no-op.
            if (builtUpdater != null)
                Object.DestroyImmediate(builtUpdater);
            if (!rootIsOldNode || root == null) return;
            // Cada DestroyImmediate abaixo dispara OnDestroy
            // síncrono, que pode destruir o próprio root: sem
            // reconferir a cada passo, root.GetComponent/
            // childCount lançava MissingReference e abortava o
            // Build em vez de sair sem root (o chamador já
            // trata root morto sem construir).
            if (builtUpdater != null &&
                builtUpdater.transform == root)
                Object.DestroyImmediate(builtUpdater);
            Button staleButton;
            while (root != null &&
                (staleButton = root.GetComponent<Button>()) != null)
                Object.DestroyImmediate(staleButton);
            // Fundo/ícone/texto do nó velho desenhariam por trás do
            // card novo construído sob este root.
            Graphic staleGraphic;
            while (root != null &&
                (staleGraphic = root.GetComponent<Graphic>()) != null)
                Object.DestroyImmediate(staleGraphic);
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                if (root == null) return;
                if (i >= root.childCount) continue;
                DestroyCopy(root.GetChild(i));
            }
        }

        private static bool IsExactOldNode(Transform node,
            RectTransform[] parts, Component[] visuals,
            Button[] buttons, Image[] targets)
        {
            if (parts != null)
                for (int i = 0; i < parts.Length; i++)
                    if (node == parts[i]) return true;
            if (visuals != null)
                for (int i = 0; i < visuals.Length; i++)
                    if (visuals[i] != null &&
                        node == visuals[i].transform)
                        return true;
            if (buttons != null)
                for (int i = 0; i < buttons.Length; i++)
                    if (buttons[i] != null &&
                        node == buttons[i].transform)
                        return true;
            if (targets != null)
                for (int i = 0; i < targets.Length; i++)
                    if (targets[i] != null &&
                        node == targets[i].transform)
                        return true;
            return false;
        }

        // Nó exato da cópia velha fora do contêiner dela: fantasma
        // desanexado, destrói. Sob o contêiner, vai junto com ele.
        // Nó que É o root do chamador fica (só os filhos dele são
        // resíduo, tratados pelo chamador desta limpeza quando o
        // root é o contêiner); root dentro do nó é resgatado antes.
        private static void DestroyDetachedNode(Transform node,
            RectTransform builtRoot, RectTransform root)
        {
            if (node == null || node == root) return;
            if (builtRoot != null && node.IsChildOf(builtRoot))
                return;
            RescueRoot(root, node);
            DestroyCopy(node);
        }

        // Tira o root do chamador de dentro de um nó prestes a ser
        // destruído, p/ o pai desse nó (ou p/ a raiz da cena):
        // destruir o nó destruiria o root junto. worldPositionStays
        // false preserva os valores locais do RectTransform — o
        // root do HUD é ancorado (stretch) e continua válido sob o
        // novo pai, em vez de herdar a escala/posição do fantasma.
        private static void RescueRoot(RectTransform root,
            Transform doomed)
        {
            if (root != null && doomed != null && root != doomed &&
                root.IsChildOf(doomed))
                root.SetParent(doomed.parent, false);
        }

        // ------------------------------------------------------------------ card grande (principal, topo direito)

        private static void BuildMeter(RectTransform parent, WeaponHudUpdater updater,
            WeaponCardState.CardSnapshot foto,
            out Image meterIcon, out Text ammoText,
            out Text statusText, out Image barFill, out RectTransform meter,
            out Button meterButton, out Image meterTrack,
            out Image meterBorder)
        {
            // Só da foto única recebida — nunca reler WeaponCardState.
            bool armed = foto.IsArmed;
            int principalIndex = foto.PrincipalIndex;

            // Ancorado no canto superior direito, tamanho fixo em px de
            // referência (ver doc da classe). Pivô (1,1) estável.
            meter = HudTheme.Rect(parent, "MedidorMunicao",
                Vector2.one, Vector2.one,
                new Vector2(-(RightMargin + ClusterWidth), -(MeterTopMargin + MeterHeight)),
                new Vector2(-RightMargin, -MeterTopMargin));
            meter.pivot = Vector2.one;
            meter.offsetMin = new Vector2(-(RightMargin + ClusterWidth),
                -(MeterTopMargin + MeterHeight));
            meter.offsetMax = new Vector2(-RightMargin, -MeterTopMargin);
            // Nasce oculto (sem fantasma inicial): quem mostra é o
            // Poll do updater.Init, e só se houver sistema de armas
            // na cena — menu/sem controller nunca exibe o card, nem
            // por um frame entre a construção e o primeiro Poll.
            meter.gameObject.SetActive(false);

            // Fundo calibrado; é a área de toque (recarregar).
            var background = AddSlicedImage(meter, HealthInventoryIcons.Panel,
                HealthInventoryModule.PanelBackground, raycast: true);
            var button = meter.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None; // sem brilho ao tocar
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.targetGraphic = background;
            // Listener (RequestReload) é assinado no Build, junto
            // dos demais, p/ ficar cacheado em s_BuiltListeners.
            meterButton = button;

            // Munição grande à esquerda: atual em destaque + "/ pente"
            // menor (rich text montado pelo updater, fonte ~40/20). Sem
            // reserva: o template não tem munição reserva. Nasce já no
            // estado do card: desarmado mostra "—" (sem munição falsa
            // do punho); armado, "--" até o updater escrever a munição
            // real da principal (ex.: pistola 12/12).
            var ammoRect = HudTheme.Rect(meter, "Municao",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -62f), new Vector2(140f, -10f));
            ammoText = HudTheme.AddText(ammoRect, armed ? "--" : "—", 40,
                TextAnchor.MiddleLeft,
                armed ? HudTheme.TextWhite : HudTheme.TextDim, FontStyle.Bold);

            // Silhueta/ícone REAL da arma principal (WeaponData.weaponIcon,
            // trocado pelo updater), ocupando o card até perto da borda
            // direita como na referência, sem rotação e sem deformar
            // (preserveAspect). Polimento: o retângulo antigo (180×70,
            // x 112–292) deixava 68px mortos à direita, onde a
            // referência tem a faixa amarela (que não copiamos). Agora
            // são 236×86 encostados à direita (x 124–360, topo 8–94):
            // o rifle 256×100 exibe ~220×86 centrado (x ~132–352, só
            // ~8px de respiro à direita, começo logo após a munição e
            // o "Recarregar", sem cobri-los); pistola/punho, mais
            // altos, exibem 86 de altura centrados no mesmo espaço.
            // A base (94) fica acima da barra do pente (topo 101).
            var iconRect = HudTheme.Rect(meter, "IconeArma",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-236f, -94f), new Vector2(0f, -8f));
            // Desarmado, o card já nasce com o punho (o updater só
            // ajusta o retângulo p/ encostar à direita); armado, nasce
            // com a silhueta da principal REAL da foto (após uma
            // troca+rebuild, pistola/escopeta não nascem rifle) e o
            // Poll do Init troca pelo ícone real (WeaponData) na
            // mesma chamada.
            meterIcon = AddPlainImage(iconRect,
                armed ? InitialWeaponIcon(principalIndex) : FistIcon.Sprite,
                Color.white);
            meterIcon.preserveAspect = true;

            // "Recarregar" embaixo da munição, sempre visível como na
            // referência (o updater troca p/ "Recarregando…" durante a
            // recarga — pistola inclusive — e clareia o texto quando
            // falta munição no pente). Desarmado nasce "Desarmado",
            // nunca "Recarregar": punho não recarrega.
            var statusRect = HudTheme.Rect(meter, "StatusMunicao",
                Vector2.zero, Vector2.zero,
                new Vector2(14f, 18f), new Vector2(174f, 46f));
            statusText = HudTheme.AddText(statusRect,
                armed ? "Recarregar" : "Desarmado", 21,
                TextAnchor.MiddleLeft,
                armed ? HudTheme.TextDim : HudTheme.TextWhite, FontStyle.Normal);

            // Barra fina do pente na base, inset 10 (fração atual/máximo;
            // sobe durante a recarga).
            var track = HudTheme.Rect(meter, "MunicaoTrilha",
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(10f, 7f), new Vector2(-10f, 12f));
            meterTrack = AddPlainImage(track,
                HealthInventoryIcons.BarRoundedRect,
                new Color(0f, 0f, 0f, 0.40f));
            var fillRect = HudTheme.Rect(track, "MunicaoPreenchimento",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            barFill = AddPlainImage(fillRect, HealthInventoryIcons.BarRoundedRect,
                HudTheme.TextWhite);
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            barFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            // Barra vazia nos dois casos: desarmado não tem pente e,
            // armado, a fração ainda é desconhecida ("--" acima) —
            // barra cheia inventaria munição; o updater acerta a
            // fração real da principal no Poll do Init.
            barFill.fillAmount = 0f;

            // Borda de destaque do card (acento branco, mais grossa/clara
            // que a neutra dos slots; sem amarelo).
            var border = HudTheme.Rect(meter, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            meterBorder = AddSlicedImage(border,
                HealthInventoryIcons.BorderSelected,
                MeterBorderColor, raycast: false);
        }

        // ------------------------------------------------------------------ fileira de slots (abaixo do card)

        private static void BuildWeaponRow(RectTransform parent, WeaponHudUpdater updater,
            WeaponCardState.CardSnapshot foto,
            out RectTransform row,
            out GameObject[] slotRoots, out Image[] slotIcons,
            out Text[] slotAmmos, out Image[] slotBorders,
            out Button[] slotButtons)
        {
            // Só da foto única recebida — nunca reler WeaponCardState.
            bool armed = foto.IsArmed;
            int secondary0Index = foto.Secondary0Index;
            int secondary1Index = foto.Secondary1Index;

            float rowTop = MeterTopMargin + MeterHeight + RowGap; // 143 na referência
            row = HudTheme.Rect(parent, "FileiraArmas",
                Vector2.one, Vector2.one,
                new Vector2(-(RightMargin + ClusterWidth), -(rowTop + RowHeight)),
                new Vector2(-RightMargin, -rowTop));
            row.pivot = Vector2.one;
            row.offsetMin = new Vector2(-(RightMargin + ClusterWidth), -(rowTop + RowHeight));
            row.offsetMax = new Vector2(-RightMargin, -rowTop);
            // Nasce oculta junto do card (sem fantasma inicial): o
            // Poll do updater.Init mostra card+fileira juntos, só
            // com sistema de armas na cena.
            row.gameObject.SetActive(false);

            slotRoots = new GameObject[SlotCount];
            slotIcons = new Image[SlotCount];
            slotAmmos = new Text[SlotCount];
            slotBorders = new Image[SlotCount];
            slotButtons = new Button[SlotCount];

            float slotWidth = (ClusterWidth - (SlotCount - 1) * SlotGap) / SlotCount; // ~114,7
            for (int i = 0; i < SlotCount; i++)
            {
                float x = i * (slotWidth + SlotGap);
                var slot = HudTheme.Rect(row, SlotNames[i],
                    new Vector2(x / ClusterWidth, 0f),
                    new Vector2((x + slotWidth) / ClusterWidth, 1f),
                    Vector2.zero, Vector2.zero);
                slot.pivot = new Vector2(0.5f, 0.5f);
                slot.offsetMin = Vector2.zero;
                slot.offsetMax = Vector2.zero;
                slotRoots[i] = slot.gameObject;

                var background = AddSlicedImage(slot, HealthInventoryIcons.Panel,
                    HealthInventoryModule.PanelBackground, raycast: true);
                var button = slot.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None; // sem brilho ao tocar
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.targetGraphic = background;
                slotButtons[i] = button;
                // Listener (SelectSecondary(i) nas secundárias,
                // SelectFist no punho) é assinado no Build, junto
                // dos demais, p/ ficar cacheado em s_BuiltListeners.

                // Ícone grande centrado na parte alta do slot: arma real da
                // secundária (WeaponData.weaponIcon, via updater — a
                // pistola secundária mostra o ícone/munição dela) ou o
                // punho real (FistIcon.Sprite, Frente 5).
                // Polimento: o retângulo único antigo (88×64) deixava o
                // rifle 256×100 exibindo só ~88×34 — pequeno e achatado
                // no slot de ~114,7×115 — enquanto o punho quadrado
                // exibia 64×64 e dominava a fileira. Agora as
                // secundárias usam 104×72 (quase a largura toda do
                // slot: rifle ~104×41, pistola 128×100 ~92×72) e o
                // punho 68×68, equilibrando a área visual dos três.
                // Base do ícone (82 do topo nas secundárias, 80 no
                // punho) fica acima da munição do canto inferior.
                bool isFist = i == FistSlotIndex;
                var iconRect = HudTheme.Rect(slot, "Icone",
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    isFist ? new Vector2(-34f, -80f) : new Vector2(-52f, -82f),
                    isFist ? new Vector2(34f, -12f) : new Vector2(52f, -10f));
                // Silhueta inicial da arma DESTE slot na foto (padrão:
                // escopeta no 0, pistola no 1 — nunca dois rifles
                // duplicados); o updater troca pela real no Poll.
                slotIcons[i] = AddPlainImage(iconRect,
                    isFist
                        ? FistIcon.Sprite
                        : InitialWeaponIcon(i == 0
                            ? secondary0Index
                            : secondary1Index),
                    Color.white);
                slotIcons[i].preserveAspect = true;

                // Munição real pequena no canto inferior esquerdo (onde a
                // referência põe o "∞" — aqui número real ou nada: no
                // punho nasce vazia e o updater mantém vazia).
                var ammoRect = HudTheme.Rect(slot, "Municao",
                    new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(10f, 9f), new Vector2(80f, 31f));
                slotAmmos[i] = HudTheme.AddText(ammoRect,
                    i == FistSlotIndex ? string.Empty : "--/--", 16,
                    TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);

                // Borda fina neutra; o destaque branco do slot ativo é
                // mantido pelo updater (sem amarelo). O punho já nasce
                // destacado quando o card está desarmado (selecionado),
                // p/ a construção refletir o estado sem depender do
                // primeiro refresh; secundárias nascem neutras (a
                // selecionada é a principal, no card grande).
                bool fistSelected = isFist && !armed;
                var borderRect = HudTheme.Rect(slot, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                slotBorders[i] = AddSlicedImage(borderRect,
                    fistSelected
                        ? HealthInventoryIcons.BorderSelected
                        : HealthInventoryIcons.BorderThin,
                    fistSelected
                        ? ActiveBorderColor
                        : HealthInventoryModule.BorderColor,
                    raycast: false);
            }
        }

        // ------------------------------------------------------------------ estado inicial (foto do card)

        // Silhuetas iniciais por arma do loadout (0 Rifle, 1 Pistola,
        // 2 Escopeta, 3 Lança-granadas — ordem do WeaponCardState).
        // Só p/ a construção nascer com a arma certa em cada posição;
        // o updater substitui pelo ícone real (WeaponData.weaponIcon)
        // no Poll do Init e a cada troca. Cache estático: rebuild não
        // realoca textura. A checagem é com o == da Unity, NUNCA
        // ??= — um sprite destruído (UnloadUnusedAssets/troca de
        // cena sem o card na tela) é "fake null": não é null p/ o
        // C#, então ??= devolveria o fantasma destruído e o slot
        // nasceria em branco até o Poll trocar o ícone.
        private static Sprite s_PistolIcon;
        private static Sprite s_ShotgunIcon;
        private static Sprite s_GrenadeLauncherIcon;
        private static Sprite s_TransparentIcon;

        private static Sprite InitialWeaponIcon(int weaponIndex)
        {
            switch (weaponIndex)
            {
                case 0: // Rifle/fuzil
                    return HealthInventoryIcons.Rifle;
                case 1: // Pistola — silhueta própria, nunca o fuzil
                    return CachedIcon(ref s_PistolIcon,
                        "WeaponHudPistola", PistolPolygons);
                case 2:
                    return CachedIcon(ref s_ShotgunIcon,
                        "WeaponHudEscopeta", ShotgunPolygons);
                case 3:
                    return CachedIcon(ref s_GrenadeLauncherIcon,
                        "WeaponHudLancaGranadas", GrenadeLauncherPolygons);
                default:
                    // Índice fora do loadout não deveria vir da foto
                    // (Current autorrepara), mas se vier, NUNCA cair
                    // no rifle: ele já pode estar em outra posição do
                    // card e duplicaria a arma. Transparente (sprite
                    // null num Image desenha um retângulo branco —
                    // outro fantasma); o Poll do Init escreve o real.
                    return CachedIcon(ref s_TransparentIcon,
                        "WeaponHudTransparente", NoPolygons);
            }
        }

        // Cache válido só com sprite E textura vivos (== da Unity):
        // sprite vivo com a textura destruída renderizaria vazio
        // para sempre — slot "fantasma" em branco mesmo com a arma
        // certa na posição (ex.: pistola secundária invisível).
        private static Sprite CachedIcon(ref Sprite cache, string name,
            Vector2[][] polygons)
        {
            if (cache == null || cache.texture == null)
            {
                // Sprite vivo com a textura morta: destrói o órfão
                // HideAndDontSave antes de trocar o cache — sem
                // isto ele vazava inalcançável a cada regeneração
                // (mesmo cuidado do FistIcon).
                if (cache != null) Object.DestroyImmediate(cache);
                cache = BuildSilhouette(name, polygons);
            }
            return cache;
        }

        private static readonly Vector2[][] NoPolygons = new Vector2[0][];

        // Polígonos em coordenadas 0..1 (y p/ cima), apontando p/ a
        // direita como o rifle. Formas simples e distintas entre si:
        // pistola curta com empunhadura, escopeta longa com pump sob
        // o cano (sem carregador/luneta) e lança-granadas de tubo
        // grosso com tambor.
        private static readonly Vector2[][] PistolPolygons =
        {
            // Ferrolho/cano.
            new[]
            {
                new Vector2(0.16f, 0.86f), new Vector2(0.88f, 0.86f),
                new Vector2(0.92f, 0.78f), new Vector2(0.92f, 0.66f),
                new Vector2(0.20f, 0.66f), new Vector2(0.14f, 0.74f),
            },
            // Armação + empunhadura inclinada.
            new[]
            {
                new Vector2(0.18f, 0.68f), new Vector2(0.62f, 0.68f),
                new Vector2(0.60f, 0.56f), new Vector2(0.48f, 0.56f),
                new Vector2(0.40f, 0.14f), new Vector2(0.20f, 0.16f),
                new Vector2(0.24f, 0.56f), new Vector2(0.18f, 0.56f),
            },
            // Alça de mira traseira.
            new[]
            {
                new Vector2(0.18f, 0.86f), new Vector2(0.24f, 0.94f),
                new Vector2(0.30f, 0.86f),
            },
        };

        private static readonly Vector2[][] ShotgunPolygons =
        {
            // Coronha, receptor e cano longo.
            new[]
            {
                new Vector2(0.02f, 0.68f), new Vector2(0.16f, 0.62f),
                new Vector2(0.34f, 0.64f), new Vector2(0.97f, 0.68f),
                new Vector2(0.97f, 0.56f), new Vector2(0.40f, 0.52f),
                new Vector2(0.34f, 0.44f), new Vector2(0.38f, 0.28f),
                new Vector2(0.30f, 0.26f), new Vector2(0.26f, 0.42f),
                new Vector2(0.14f, 0.40f), new Vector2(0.03f, 0.36f),
            },
            // Pump (guarda-mão móvel) sob o cano.
            new[]
            {
                new Vector2(0.58f, 0.52f), new Vector2(0.80f, 0.54f),
                new Vector2(0.80f, 0.40f), new Vector2(0.58f, 0.38f),
            },
        };

        private static readonly Vector2[][] GrenadeLauncherPolygons =
        {
            // Tubo grosso.
            new[]
            {
                new Vector2(0.30f, 0.80f), new Vector2(0.96f, 0.80f),
                new Vector2(0.96f, 0.56f), new Vector2(0.30f, 0.56f),
            },
            // Coronha + empunhadura.
            new[]
            {
                new Vector2(0.02f, 0.72f), new Vector2(0.30f, 0.68f),
                new Vector2(0.30f, 0.50f), new Vector2(0.24f, 0.50f),
                new Vector2(0.28f, 0.28f), new Vector2(0.20f, 0.26f),
                new Vector2(0.14f, 0.44f), new Vector2(0.03f, 0.38f),
            },
            // Tambor (octógono) sob o receptor.
            new[]
            {
                new Vector2(0.36f, 0.58f), new Vector2(0.44f, 0.62f),
                new Vector2(0.52f, 0.58f), new Vector2(0.56f, 0.48f),
                new Vector2(0.52f, 0.36f), new Vector2(0.44f, 0.32f),
                new Vector2(0.36f, 0.36f), new Vector2(0.32f, 0.48f),
            },
        };

        /// <summary>
        /// Rasteriza a silhueta branca (união dos polígonos) num
        /// sprite 256×128, mesmo formato largo do rifle — o
        /// preserveAspect dos retângulos existentes exibe sem
        /// deformar no card e nos slots.
        /// </summary>
        private static Sprite BuildSilhouette(string name, Vector2[][] polygons)
        {
            const int width = 256;
            const int height = 128;
            var pixels = new Color[width * height];
            var white = new Color(0.95f, 0.96f, 0.97f, 1f);
            for (int py = 0; py < height; py++)
            {
                float v = (py + 0.5f) / height;
                for (int px = 0; px < width; px++)
                {
                    float u = (px + 0.5f) / width;
                    for (int i = 0; i < polygons.Length; i++)
                    {
                        if (!InsidePolygon(u, v, polygons[i])) continue;
                        pixels[py * width + px] = white;
                        break;
                    }
                }
            }

            var texture = new Texture2D(width, height,
                TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels(pixels);
            texture.Apply();
            // HideAndDontSave (como o FistIcon): sem isto, um
            // UnloadUnusedAssets/troca de cena com o card fora da
            // tela destruía textura/sprite só referenciados pelo
            // cache estático e a próxima construção nascia com a
            // silhueta morta. Também nunca serializa em cena/prefab.
            texture.hideFlags = HideFlags.HideAndDontSave;
            var sprite = Sprite.Create(texture,
                new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>Paridade de raio horizontal: ponto dentro do polígono?</summary>
        private static bool InsidePolygon(float x, float y, Vector2[] points)
        {
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                Vector2 a = points[j];
                Vector2 b = points[i];
                if ((a.y > y) != (b.y > y) &&
                    x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        // ------------------------------------------------------------------ helpers

        private static Image AddSlicedImage(RectTransform rt, Sprite sprite, Color color, bool raycast)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private static Image AddPlainImage(RectTransform rt, Sprite sprite, Color color)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }
    }
}
