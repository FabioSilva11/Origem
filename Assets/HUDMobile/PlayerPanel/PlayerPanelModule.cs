using Origem.HudMobile.Customize;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Frente 3 (fase 3) — Painel do jogador + conexão + engrenagem, na coluna
    /// esquerda ABAIXO do bloco minimapa+contador (que foi para o canto
    /// superior esquerdo, Frente 2), como na referência nova
    /// (ref-hud-ff.jpg) com o nosso visual: painel semitransparente de
    /// 310×60 px de canvas com avatar circular, nome do jogador, 4 barras de
    /// sinal + latência real em ms; histórico de eliminações logo abaixo
    /// (KillFeed, mesma coluna); engrenagem de 48 px à direita do painel,
    /// que abre a tela "Personalizar HUD" (arrastar/redimensionar os
    /// controles, layout salvo). Sem saldo/dinheiro e sem opção de
    /// sensibilidade — o slider da fase 1 foi removido a pedido do Fabio
    /// (2026-12-11) e a câmera usa a sensibilidade padrão. O volume continua
    /// ajustável na tela de personalização, aplicado direto em
    /// <see cref="AudioListener.volume"/> e exposto em <see cref="Volume"/>.
    ///
    /// ESCOLHA DA ENGRENAGEM (fase 3): junto ao painel, NÃO no canto superior
    /// direito acima da arma. O medidor de munição da Frente 1 vai para o
    /// topo-direito e a geometria final dela ainda não pousou quando esta
    /// frente foi feita; uma engrenagem fixa no canto poderia cobrir a
    /// munição dependendo da margem que ela adotar. Ao lado do painel ela
    /// nunca cobre a arma em nenhuma proporção, continua com área de toque
    /// de 72×72 px, e é onde o brief original a colocava ("ao lado, botão de
    /// configurações"). Se a integração preferir o canto superior direito,
    /// é mover só o BuildGearButton — nome/id estáveis não mudam.
    ///
    /// Nomes estáveis para a personalização: "PlayerPanel" e
    /// "SettingsGearButton", filhos de "PlayerPanelModule" (ids
    /// "player-panel"/"settings-gear" no catálogo). Este código nunca
    /// reaplica posição/tamanho em runtime, então o layout salvo antigo
    /// continua sendo offset sobre esta nova base, como manda a coordenação.
    ///
    /// Frente 24 — linha de status leve sob o nome, DENTRO do mesmo painel
    /// (geometria/ids intactos): "HP atual/máx · Fôlego N" (ou EXAUSTO)
    /// + fio de 4 px de stamina, sem barra elaborada e sem nenhuma opção
    /// nova. Este módulo só CONSTRÓI a linha, nascendo em "--" com o fio
    /// vazio (nunca um 100 inventado); quem escreve nela é SOMENTE o
    /// PlayerPanelView — escritor único, sem um segundo componente aqui
    /// para o takeover dele precisar desligar/anular (dois escritores
    /// disputando texto/cor/fio geravam fantasma de um frame e lógica
    /// duplicada divergindo). É o View que assina a NetworkList de stats
    /// (HP/stamina por evento, mesmo frame), detecta a borda do EXAUSTO
    /// no LateUpdate dele e cai para o poll público sem alocação quando
    /// não há lista assinável. CONTRATO com ele: os nomes
    /// "PlayerStatus" e "StaminaTrack/StaminaFill" sob "PlayerPanel" são
    /// como ele localiza a linha — não renomear nem reparentar.
    ///
    /// Escritor único também na construção: o Build é idempotente
    /// (contrato IHudModule) — repetido com a cópia viva e íntegra sob
    /// o mesmo root é no-op sem alocação, nunca um segundo
    /// PlayerPanelView assinando os mesmos eventos de morte/respawn/
    /// troca de jogador nem uma segunda engrenagem disputando o
    /// Toggle; cópia parcial, sob outro root, duplicada sem registro
    /// nos estáticos ou peça órfã reparentada p/ fora do contêiner sai
    /// síncrona antes da nova (varredura de duplicadas no rebuild e,
    /// vencida a janela curta, também no Build repetido íntegro).
    /// Íntegra inclui os nomes estáveis acháveis por Find — renomear
    /// ou sombrear painel/linha/engrenagem quebra View e
    /// personalização sem destruir nada, então também reconstrói.
    /// E o contêiner só ativa com painel/linha/engrenagem já
    /// construídos e referências ligadas: o OnEnable do View (takeover
    /// + vínculo + 1ª pintura de HP/stamina/EXAUSTO) nunca roda sobre
    /// hierarquia pela metade mostrando nome/sinal inventados por um
    /// frame. A ativação (e a reativação de cópia íntegra) é conferida
    /// DEPOIS do callback síncrono dela: duplicada criada ali dentro
    /// (segundo escritor) sai na varredura pós-ativação e cópia
    /// quebrada/desativada ali dentro é reconstruída/reativada numa
    /// segunda tentativa limitada do mesmo Build — nunca carimbada
    /// como pronta p/ a janela de varredura esconder o estrago.
    /// Homônimo sem View depois da cópia (placeholder que o Find não
    /// devolve porque a peça certa vem antes) também sai na varredura:
    /// linha congelada ao lado da viva é duplicada visual mesmo sem
    /// escritor. Íntegra inclui a identidade de TODAS as peças e
    /// imagens construídas (nome/latência/barras/fundo da engrenagem
    /// guardados em estáticos próprios, não só nas refs do View:
    /// View destruído não pode perder as órfãs reparentadas, e ref do
    /// View trocada por fora p/ outra peça sob o painel não passa
    /// como íntegra escrevendo no lugar errado). View duplicado
    /// posto SOBRE uma peça rastreada (painel/linha/fio/engrenagem…)
    /// ou sobre objeto alheio (outro MonoBehaviour no mesmo objeto)
    /// perde só o componente — destruir o objeto levaria a peça/layout
    /// ou o dono alheio junto; só clone nosso morre inteiro. Homônimo
    /// sob as peças sai também no caso ancestral (root dentro do
    /// contêiner), onde nenhum rebuild repara o congelado. Homônimo
    /// visível/clicável FORA do pai esperado (linha órfã reparentada p/
    /// o root/contêiner, clone "(Clone)"/"(1)" aninhado ou em outra
    /// hierarquia) também sai na varredura global de gráficos/botões —
    /// a limpeza por filho direto não o alcançava e ele ficava como
    /// linha congelada ao lado da viva. E a varredura repete (limitada)
    /// até uma passada limpa: duplicada/homônimo criado no callback
    /// síncrono da destruição anterior não escapa carimbado pela
    /// janela; se o callback insistir além do limite, a janela não
    /// carimba e o próximo Build varre de novo na hora. Casca
    /// homônima/órfã que CONTÉM o root (root reparentado p/ dentro de
    /// um clone ou de uma peça órfã) não pode morrer inteira sem
    /// levar o root junto, mas também não fica: gráfico/selecionável/
    /// CanvasGroup dela fora do root e fora das peças rastreadas sai
    /// componente a componente, e a casca vazia que sobra não desenha,
    /// não clica, não apaga nem bloqueia a cópia viva dentro dela —
    /// inclusive o contêiner rastreado, se um callback mover o root
    /// p/ dentro dele antes do rebuild (destruí-lo levaria o root do
    /// chamador junto). Duplicada no
    /// nível do componente também sai na varredura: segundo
    /// Graphic/Selectable no mesmo objeto de uma peça (segundo Text
    /// sobre o PlayerStatus, segundo Button sobre a engrenagem — a
    /// limpeza por nome não o via porque o objeto é a própria peça
    /// viva) e filho extra com gráfico/selecionável sob uma peça
    /// (clone renomeado dentro do painel/track), que nenhum outro
    /// sistema constrói ali. No caso ancestral, contêiner desativado
    /// reativa e a varredura roda na reativação como no caminho
    /// íntegro, com segunda tentativa se ela não limpar. A
    /// contenção é reconferida DEPOIS do SetActive(false) que precede
    /// cada destruição de objeto: callback síncrono dele que
    /// reparentar root/cópia p/ dentro do condenado troca a
    /// destruição por strip da casca (reativada se estava ativa) —
    /// destruir levaria root/cópia junto — inclusive o contêiner
    /// rastreado, que era o único objeto destruído sem esse
    /// SetActive/reconferência. E o strip protege root e
    /// peça rastreada movidos p/ dentro da subárvore no callback,
    /// pois ele re-consulta os filhos a cada fase, e também o
    /// componente que o callback tirou da subárvore depois da foto
    /// da fase (a proteção por contenção atual o desprotegia fora
    /// dela e o strip apagava gráfico do HUD/cópia vivos). Íntegra
    /// também exige as 4 barras distintas — componente E objeto — e
    /// fora do objeto da latência: o
    /// array é exposto pelo View e conteúdo aliasado passava na
    /// filiação, com barra órfã congelada e tier pintado em dobro
    /// no mesmo objeto p/ sempre. O caso ancestral (root dentro do
    /// contêiner) só preserva a cópia se ela estiver íntegra nessa
    /// mesma conferência (só a filiação contêiner→root e o Find a
    /// partir do root são dispensados): View/painel/engrenagem
    /// destruídos, peça reparentada/renomeada/sombreada ou barra
    /// aliasada ali dentro não têm rebuild no caminho normal, então
    /// aceitar sem conferir congelava o painel morto p/ sempre —
    /// cópia ancestral quebrada cai p/ o rebuild, que mantém a
    /// casca ancestral vazia e constrói a nova sob o root.
    /// </summary>
    [HudModule(10)]
    public sealed class PlayerPanelModule : IHudModule
    {
        // ---------- Volume (ajustável na tela de personalização) ----------

        /// <summary>Volume geral 0..1 (já aplicado em AudioListener.volume).</summary>
        public static float Volume { get; private set; } = 1f;

        private const string PrefVolume = "HudMobile.Volume";

        // Chave da sensibilidade da fase 1, removida a pedido do Fabio:
        // apagada na construção para nenhum valor antigo continuar valendo.
        private const string LegacyPrefSensitivity = "HudMobile.CameraSensitivity";

        // ---------- Geometria da coluna esquerda (px de canvas, área segura) ----------
        // Fase 3: minimapa+contador (Frente 2, já pousado) ocupam o canto
        // superior esquerdo: minimapa 227×210 em x 26–253, y 22–232;
        // contador em faixa de 227×50 em y 240–290. O bloco termina em
        // y=290 e esta frente começa em y=302 (12 px de respiro), alinhada
        // em x=26 com o bloco. CONTRATO: se o bloco da Frente 2 mudar de
        // altura, ajustar SÓ as constantes Block* abaixo; painel,
        // engrenagem e kill feed (que lê PanelBottomPx daqui) acompanham.
        private const float BlockMinimapTopPx = 22f;
        private const float BlockMinimapHeightPx = 210f;
        private const float BlockCounterGapPx = 8f;
        private const float BlockCounterHeightPx = 50f;
        internal const float BlockBottomPx =
            BlockMinimapTopPx + BlockMinimapHeightPx +
            BlockCounterGapPx + BlockCounterHeightPx;   // 290

        // Coluna fixa em px de canvas ancorada no topo-esquerdo da área
        // segura (âncora/pivot 0,1) — o mesmo esquema rígido do
        // minimapa/contador: nada distorce com a proporção (CanvasScaler
        // ScaleWithScreenSize 1672×941 match 0,5 → canvas 1672×941 em
        // 16:9, ~1846×852 em 19,5:9, ~1870×841 em 20:9, ~1448×1086 em
        // 4:3) e notch/canto arredondado desloca a coluna inteira sem
        // deformar. A largura do painel deixou de ser fração da tela
        // (18,5%): fixa em 310 px (18,5% em 16:9, 16,6% em 20:9, 21,4%
        // em 4:3) a zona do nome não aperta em tela estreita. O painel é
        // mais largo que o bloco do minimapa (227) porque nome + sinal +
        // latência não cabem em 227 sem truncar nome comum; a borda
        // esquerda é a que alinha com a coluna.
        internal const float ColumnLeftPx = 26f;
        internal const float PanelWidthPx = 310f;
        internal const float PanelHeightPx = 60f;
        internal const float PanelTopPx = BlockBottomPx + 12f;           // 302
        internal const float PanelBottomPx = PanelTopPx + PanelHeightPx; // 362
        private const float GearGapPx = 12f;       // respiro painel→engrenagem
        private const float GearSizePx = 48f;
        // Painel x 26–336, engrenagem x 348–396 (27,3% da largura mesmo em
        // 4:3, longe da mira central e da arma no topo-direito).
        //
        // Sem sobreposição (canvas px, a partir do topo da área segura):
        // bloco da Frente 2 termina em 290 → painel 302–362 → kill feed
        // 372–478 (3 linhas de 30 + 2 vãos de 8; ver KillFeedModule).
        // Vizinho de baixo: joystick (centro a 12,86% da largura e 20,83%
        // da altura a partir da base, base visual Ø210, toque Ø290).
        // Topo do círculo de toque: 600 em 16:9, ~530 em 19,5:9, ~521 em
        // 20:9, ~715 em 4:3 — vão mínimo de ~43 px (20:9) abaixo do feed,
        // e ~83 px até a base visual nesse pior caso. À esquerda/abaixo
        // sobra a faixa x<130 ao lado do joystick para a Frente 5
        // (mochila/kit) — a coluna ocupa até y=478.

        // Fundo do botão da engrenagem (polimento 3): mesmo RGB dos painéis,
        // mas alfa 0,60 em vez dos 0,38 de HudTheme.Panel. No espaço Linear o
        // alfa nominal rende bem mais fraco: na captura 3, sobre o fundo claro
        // atrás do botão (~(124,163,186)), o quadrado a 0,38 media ~(100,131,150)
        // no canto inferior e quase sumia, deixando a engrenagem branca sem
        // contraste. A 0,60 o quadrado compõe ~(90,118,137) sobre esse fundo
        // (contraste ~4,8:1 com o branco do ícone) e ~(52,75,112) sobre o céu
        // da referência — perto do (41,64,103) medido nela, sem virar um bloco
        // opaco. Com a personalização aberta, o botão escurece mais (feedback
        // sincronizado pelo PlayerPanelView).
        internal static readonly Color GearButtonColor = new Color(0.04f, 0.06f, 0.09f, 0.60f);
        internal static readonly Color GearButtonOpenColor = new Color(0.04f, 0.06f, 0.09f, 0.80f);

        public static void SetVolume(float value)
        {
            // Idem: AudioListener.volume = NaN silenciaria/quebraria o áudio.
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 1f;
            Volume = Mathf.Clamp01(value);
            AudioListener.volume = Volume;
            PlayerPrefs.SetFloat(PrefVolume, Volume);
        }

        // ---------- Construção ----------

        // Cópia viva construída (contrato IHudModule): referências
        // EXATAS comparadas com o null da Unity — destruída conta como
        // ausente e libera a reconstrução. Sem isto, um Build repetido
        // (retry do bootstrap, troca de cena, Init duplicado) criava um
        // segundo contêiner com um segundo PlayerPanelView: dois
        // escritores da linha de status assinando nome/stats do mesmo
        // jogador (morte/respawn/troca pintados em dobro, um por cima
        // do outro) e duas engrenagens cujo Toggle se cancelava.
        // A instância do módulo é descartável após o Build, então a
        // guarda vive em estáticos, nunca em campo de instância.
        private static RectTransform s_Container;
        private static PlayerPanelView s_View;
        private static RectTransform s_Panel;
        private static Image s_PanelImage;
        private static RectTransform s_Avatar;
        private static Image s_AvatarImage;
        private static Text s_NameText;
        private static Text s_StatusText;
        private static RectTransform s_StaminaTrack;
        private static Image s_StaminaTrackImage;
        private static RectTransform s_StaminaFill;
        private static Image s_StaminaFillImage;
        private static RectTransform s_Connection;
        private static Image[] s_SignalBars;
        private static Text s_LatencyText;
        private static Button s_GearButton;
        private static Image s_GearBackground;
        private static RectTransform s_GearHitArea;
        private static Image s_GearHitImage;
        private static RectTransform s_GearIcon;
        private static Image s_GearIconImage;
        // Última varredura global de duplicadas (ver RemoveDuplicateViews):
        // dentro da janela o Build repetido íntegro é o no-op sem
        // alocação do contrato; vencida, ele varre de novo — duplicada
        // criada por fora (prefab, cópia de estáticos perdidos) é um
        // segundo escritor da linha e não pode esperar um rebuild.
        private static double s_LastDuplicateScanTime = double.NegativeInfinity;
        private const double DuplicateScanThrottleSeconds = 0.25;
        // Reentrância: ativar o contêiner dispara o OnEnable do View
        // síncrono; se essa cadeia chamasse Build de volta, ela veria a
        // cópia ainda em construção e duplicaria. O Build externo é o
        // dono; o reentrante é no-op.
        private static bool s_Building;

        public void Build(RectTransform root)
        {
            // Root null/destruído: no-op sem lançar, sem efeito colateral
            // (volume/prefs intactos, nenhum órfão na cena) e sem se
            // marcar como construído — chamada posterior com root válido
            // constrói (contrato IHudModule).
            if (root == null || s_Building) return;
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

        // Tentativas limitadas: a ativação/reativação dispara callback
        // síncrono (OnEnable do View e o que ele encadear) que pode
        // quebrar/desativar a cópia ou criar uma duplicada depois de
        // todas as conferências. Uma segunda tentativa repara no mesmo
        // Build; se o callback insistir, o próximo Build externo
        // repara — nunca um laço síncrono sem fim disputando com ele.
        private static void BuildCore(RectTransform root)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (TryBuildCore(root, attempt == 0, attempt == 1))
                    return;
                if (root == null) return;
            }
        }

        // true = Build encerrado (cópia íntegra ativa no lugar, caso
        // ancestral, root morto no meio ou última tentativa esgotada);
        // false = callback da ativação quebrou/desativou a cópia e vale
        // a segunda tentativa. loadPrefs só na primeira: reconstruir na
        // segunda não reaplica o volume salvo por cima de um SetVolume
        // que o callback da primeira tenha feito.
        private static bool TryBuildCore(RectTransform root,
            bool loadPrefs, bool lastAttempt)
        {
            double now = Time.unscaledTimeAsDouble;

            // Exceção patológica: contêiner sendo o próprio root ou
            // ancestral dele (IsChildOf inclui o próprio) — destruí-lo
            // ou reconstruir sob o root levaria o root do chamador
            // junto ou aninharia uma segunda cópia dentro da primeira.
            // Cópia ÍNTEGRA já está na hierarquia: só as duplicadas de
            // fora dela saem, para ela seguir sendo a única. Cópia
            // ancestral QUEBRADA (View/painel/engrenagem destruídos,
            // peça reparentada/renomeada/sombreada, ref do View
            // trocada, barra aliasada) NÃO é preservada: sem conferir
            // a integridade aqui, nenhum Build futuro a reconstruía
            // (o contêiner continua ancestral p/ sempre) e o painel
            // ficava morto/congelado em definitivo. Ela cai p/ o
            // rebuild abaixo, cujo DestroyTrackedCopy mantém a casca
            // ancestral vazia/ativa e constrói a cópia nova sob o
            // root — layout perdido, mas painel vivo e único.
            if (s_Container != null && root.IsChildOf(s_Container) &&
                IsBuiltCopyIntact(root, true))
            {
                // Contêiner desativado reativa como no caminho íntegro
                // abaixo: sem isto o View nunca roda e a linha congela
                // invisível. A reativação dispara o OnEnable síncrono,
                // então a varredura roda nela mesmo dentro da janela
                // (duplicada criada nesse callback é segundo escritor),
                // e varredura que não limpa pede a segunda tentativa
                // como nos outros caminhos.
                bool reactivated = !s_Container.gameObject.activeSelf;
                if (reactivated)
                    s_Container.gameObject.SetActive(true);
                if (root == null) return true;
                // Callback da reativação pode ter quebrado a cópia
                // (destruído/reparentado peça, aliasado barra) com o
                // root ainda dentro do contêiner: não varre nem
                // carimba como pronta — cai p/ o rebuild abaixo neste
                // mesmo Build, como a cópia ancestral já quebrada.
                if (s_Container != null && root.IsChildOf(s_Container) &&
                    !IsBuiltCopyIntact(root, true))
                {
                    // Rebuild abaixo.
                }
                else
                {
                    bool clean = true;
                    if (reactivated || DuplicateScanDue(now))
                    {
                        // Só carimba com passada limpa: duplicada
                        // criada no callback da destruição não fica
                        // escondida pela janela (ver SweepDuplicates).
                        clean = SweepDuplicates(root, s_View);
                        if (root == null) return true;
                        s_LastDuplicateScanTime = clean
                            ? Time.unscaledTimeAsDouble
                            : double.NegativeInfinity;
                    }
                    if (s_Container != null &&
                        root.IsChildOf(s_Container))
                    {
                        // Callback da varredura pode ter quebrado a
                        // cópia: rebuild abaixo, não retorno pronto.
                        if (!IsBuiltCopyIntact(root, true))
                        {
                            // Rebuild abaixo.
                        }
                        else
                        {
                            // Varredura que não limpou pede a segunda
                            // tentativa (ela varre de novo na hora,
                            // janela sem carimbo), como nos outros
                            // caminhos.
                            if (!clean) return lastAttempt;
                            // Callback pode ter desativado o contêiner
                            // de novo (View parado, linha congelada
                            // invisível): pede a segunda tentativa p/
                            // reativar neste mesmo Build, como no
                            // caminho íntegro — carimbar como pronto
                            // aqui deixaria o painel morto até um
                            // Build externo qualquer.
                            if (!s_Container.gameObject.activeSelf)
                                return lastAttempt;
                            return true;
                        }
                    }
                    // Callback tirou o root de dentro do contêiner (ou
                    // o destruiu com o root já fora): o caso ancestral
                    // acabou e o fluxo normal abaixo reaproveita ou
                    // reconstrói.
                }
            }

            if (IsBuiltCopyIntact(root))
            {
                // Já construído, vivo e íntegro sob ESTE root: mantém a
                // cópia — nada de destruir/recriar (fantasma de um frame,
                // View reassinado, layout personalizado perdido) a cada
                // Build repetido. Só comparações de referência/filiação
                // acima: retorno sem alocação. Contêiner desativado por
                // fora reativa: sem isto o View nunca roda e nome/
                // HP/EXAUSTO congelam invisíveis; ao reativar, o
                // OnEnable dele religa e faz snapshot do jogador atual
                // (morte/respawn/troca ocorridos com o painel inativo
                // aparecem já neste frame, sem valor velho). O SetActive
                // pode disparar callback que destrua root/peça: reconfere
                // antes de dar a cópia por pronta, senão cai p/ o rebuild
                // abaixo neste mesmo Build.
                bool reactivated = !s_Container.gameObject.activeSelf;
                if (reactivated)
                    s_Container.gameObject.SetActive(true);
                if (root == null) return true;
                if (IsBuiltCopyIntact(root))
                {
                    // Janela vencida OU reativação: varre duplicadas
                    // (segundo escritor criado por fora — inclusive no
                    // callback síncrono da reativação, que a janela
                    // esconderia) e homônimos sem View mesmo com a cópia
                    // íntegra; sem reativação e dentro da janela, nenhum
                    // array/busca — no-op do contrato. Callback da
                    // destruição pode quebrar a cópia: só retorna se ela
                    // seguir íntegra e ativa, senão rebuild abaixo (ou
                    // segunda tentativa, se só desativaram de novo —
                    // destruir cópia boa por isso perderia o layout).
                    bool intactSweepClean = true;
                    if (reactivated || DuplicateScanDue(now))
                    {
                        intactSweepClean = SweepDuplicates(root, s_View);
                        if (root == null) return true;
                        s_LastDuplicateScanTime = intactSweepClean
                            ? Time.unscaledTimeAsDouble
                            : double.NegativeInfinity;
                    }
                    if (IsBuiltCopyIntact(root))
                    {
                        // Varredura que não limpou (callback insiste em
                        // criar duplicada/homônimo a cada destruição)
                        // pede a segunda tentativa neste mesmo Build,
                        // como nos caminhos ancestral e pós-ativação:
                        // retornar pronto aqui deixaria o segundo
                        // escritor vivo até o próximo Build externo,
                        // mesmo com a janela sem carimbo.
                        if (s_Container.gameObject.activeSelf)
                            return intactSweepClean || lastAttempt;
                        return lastAttempt;
                    }
                }
            }

            // Cópia parcial (peça destruída/reparentada — o takeover do
            // View só acha a linha sob o contêiner, então painel fora
            // dele é linha congelada), resíduo de um Build que lançou no
            // meio sem a limpeza do bootstrap, cópia viva sob OUTRO root
            // ou duplicada sem registro nos estáticos (prefab, estáticos
            // perdidos): tudo sai síncrono antes da nova — exatamente uma
            // cópia viva, nunca duas. DestroyImmediate desassina o View
            // velho (OnDisable/OnDestroy) antes de o novo assinar: nenhum
            // evento de morte/respawn/troca é entregue a dois escritores
            // nem se perde entre eles (a troca é síncrona e o novo
            // vínculo faz snapshot). Callback de destruição pode matar o
            // root: sem root não há onde construir e o próximo Build com
            // root vivo refaz a limpeza (estáticos ainda apontam p/ o
            // resíduo, que o fake-null/órfã abaixo reconhece).
            DestroyTrackedCopy(root);
            if (root == null) return true;
            RemoveDuplicateViews(root, null);
            if (root == null) return true;
            RemoveRootPlaceholders(root, null);
            if (root == null) return true;
            // Homônimo visível/clicável fora do pai esperado também
            // sai antes da nova cópia (a varredura pós-ativação pega o
            // que callback criar durante a construção): se a construção
            // lançar no meio, nenhuma linha congelada fica para trás.
            RemoveHomonymDuplicates(root);
            if (root == null) return true;
            s_LastDuplicateScanTime = Time.unscaledTimeAsDouble;

            // Carrega o volume salvo e aplica de imediato. Guarda
            // anti-NaN/infinito: Clamp não saneia NaN (ver SetVolume).
            // A sensibilidade da fase 1 foi removida: apaga a chave antiga.
            // Só na construção de verdade: Build repetido (acima) não
            // reaplica o pref por cima de um SetVolume da sessão.
            if (loadPrefs)
            {
                PlayerPrefs.DeleteKey(LegacyPrefSensitivity);
                float savedVolume = PlayerPrefs.GetFloat(PrefVolume, AudioListener.volume);
                if (float.IsNaN(savedVolume) || float.IsInfinity(savedVolume)) savedVolume = 1f;
                Volume = Mathf.Clamp01(savedVolume);
                AudioListener.volume = Volume;
            }

            var container = HudTheme.Rect(root, "PlayerPanelModule",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Registrado já na criação: se algo abaixo lançar, a guarda
            // reconhece o resíduo parcial no próximo Build e o remove
            // (acima) em vez de duplicar por cima dele.
            s_Container = container;
            // Nasce inativo e só ativa completo (abaixo): AddComponent
            // num objeto ativo dispara o OnEnable do View na hora, antes
            // de painel/linha existirem e das referências serem ligadas
            // — ele pintava sobre o vazio (nome fallback, barras verdes
            // de nascença) e a 1ª pintura de verdade esperava o Start
            // do frame seguinte. Inativo, nenhum callback roda sobre a
            // hierarquia pela metade.
            container.gameObject.SetActive(false);
            var view = container.gameObject.AddComponent<PlayerPanelView>();
            s_View = view;

            BuildPlayerPanel(container, view);
            BuildGearButton(container, view);

            // Ativa só agora: o OnEnable do View já encontra painel,
            // linha de status e todas as referências, assume a linha
            // (escritor único), vincula o jogador atual e pinta nome/
            // latência/HP/stamina/EXAUSTO corretos ainda neste frame —
            // inclusive num Build tardio (morte/respawn/troca já
            // ocorridos entram pelo snapshot do vínculo, sem fantasma).
            container.gameObject.SetActive(true);
            if (root == null) return true;
            // Callback da ativação pode ter desativado o contêiner de
            // novo (View parado, linha congelada invisível): reativa
            // uma vez antes de conferir; se insistir, a segunda
            // tentativa (caminho íntegro) tenta de novo e a última
            // desiste sem destruir a cópia.
            if (s_Container != null &&
                !s_Container.gameObject.activeSelf)
                s_Container.gameObject.SetActive(true);
            if (root == null) return true;
            // E pode ter criado duplicada/homônimo depois da limpeza
            // pré-construção: varre agora (alocação só no caminho de
            // construção, nunca no no-op estacionário) em vez de
            // carimbar a janela e esconder o segundo escritor dela.
            bool sweepClean = SweepDuplicates(root, s_View);
            if (root == null) return true;
            if (!IsBuiltCopyIntact(root))
            {
                // Quebrada no callback: não carimba a janela (o
                // próximo Build varre/reconstrói sem esperar) e pede
                // a segunda tentativa, se houver.
                s_LastDuplicateScanTime = double.NegativeInfinity;
                return lastAttempt;
            }
            if (!sweepClean)
            {
                // Callback insistiu em criar duplicada/homônimo a
                // cada destruição: não carimba a janela e pede a
                // segunda tentativa (caminho íntegro varre de novo
                // na hora); esgotada, o próximo Build externo varre
                // sem esperar a janela.
                s_LastDuplicateScanTime = double.NegativeInfinity;
                return lastAttempt;
            }
            // Cópia única e íntegra conferida depois da ativação:
            // carimba a janela p/ o Build repetido imediato ser o
            // no-op sem alocação.
            s_LastDuplicateScanTime = Time.unscaledTimeAsDouble;
            if (s_Container.gameObject.activeSelf) return true;
            return lastAttempt;
        }

        private static bool DuplicateScanDue(double now)
        {
            double since = now - s_LastDuplicateScanTime;
            // Relógio reiniciado (troca de cena/editor) também vence.
            return since < 0.0 || since >= DuplicateScanThrottleSeconds;
        }

        // Varredura completa (View duplicado + homônimo sem View)
        // repetida até uma passada sem remoção, limitada: destruir
        // duplicada/homônimo dispara callback síncrono (OnDisable/
        // OnDestroy) que pode criar OUTRA duplicada/homônimo depois
        // da foto do FindObjectsByType — uma passada só a deixaria
        // como segundo escritor e o carimbo da janela a esconderia.
        // true = passada limpa (pode carimbar a janela); false =
        // limite esgotado com remoção na última passada ou root
        // morto no meio — quem chamou não carimba. Passada limpa é
        // o caso normal: sem duplicada, é uma passada só, como antes.
        private static bool SweepDuplicates(RectTransform root,
            PlayerPanelView keep)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool removed = RemoveDuplicateViews(root, keep);
                if (root == null) return false;
                // Placeholder filho direto do root só com root FORA do
                // contêiner: root sendo o próprio contêiner (caso
                // ancestral) tem painel/engrenagem como filhos diretos
                // com os nomes que essa limpeza removeria. Os homônimos
                // SOB contêiner/painel/track varrem também no caso
                // ancestral — pular a varredura inteira deixava linha/
                // painel/engrenagem congelados duplicados ao lado dos
                // vivos justamente quando nenhum rebuild vem reparar.
                // Filho que contém o root é protegido em
                // RemoveExtraNamedChildren, então root dentro de uma
                // peça (ou de um homônimo) nunca é destruído aqui.
                removed |= RemoveNamedDuplicates(root,
                    s_Container == null || !root.IsChildOf(s_Container));
                if (root == null) return false;
                // Homônimo fora do pai esperado (órfã no root/
                // contêiner, clone aninhado/alheio): a limpeza por
                // filho direto acima não o alcança.
                removed |= RemoveHomonymDuplicates(root);
                if (root == null) return false;
                // Duplicada no nível do componente/filho extra sob as
                // peças vivas: a limpeza por nome a protege junto com
                // a peça (o objeto É a peça) e ela ficaria como texto/
                // fio congelado ou segundo botão clicável.
                removed |= RemoveExtraPieceDuplicates(root);
                if (root == null) return false;
                if (!removed) return true;
            }
            return false;
        }

        // Segundo escritor sem registro: PlayerPanelView que não é o
        // guardado (prefab na cena, cópia de estáticos perdidos, segundo
        // componente no mesmo objeto) assina nome/stats e disputa a
        // linha — sai síncrono, inclusive inativo (desativado ele volta
        // a escrever ao religar). Aloca o array da busca, por isso só no
        // rebuild ou com a janela vencida, nunca no no-op estacionário.
        // Duplicada no root/ancestral dele, no objeto/ancestral da
        // cópia guardada ou SOBRE uma peça rastreada (painel/linha/
        // fio/engrenagem…) perde só o componente: destruir o objeto
        // levaria root/cópia/peça+layout junto e forçaria rebuild (ou,
        // no caso ancestral, deixaria a cópia quebrada sem rebuild).
        // Idem duplicada sobre objeto ALHEIO (contêiner de outro
        // módulo, personagem): ele carrega outro MonoBehaviour que não
        // é nosso, e destruir o objeto levaria o dono junto — só o
        // componente (e homônimos nossos sob ele) sai. Objeto sem
        // outro MonoBehaviour é clone nosso (contêiner/painel só têm
        // RectTransform/Image/Button + o View): sai junto, senão o
        // contêiner órfão ficaria congelado na tela. Callback de
        // destruição pode matar o root: para na hora e quem chamou
        // decide (sem root não há
        // onde construir/reparar). Retorna se removeu algo (p/ a
        // varredura saber se precisa de outra passada).
        private static bool RemoveDuplicateViews(RectTransform root,
            PlayerPanelView keep)
        {
            bool removed = false;
            PlayerPanelView[] views =
                UnityEngine.Object.FindObjectsByType<PlayerPanelView>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
            Transform keepTransform = keep != null ? keep.transform : null;
            for (int i = 0; i < views.Length; i++)
            {
                if (root == null) return removed;
                PlayerPanelView duplicate = views[i];
                if (duplicate == null || duplicate == keep) continue;
                removed = true;
                // Para de escrever antes de qualquer callback de
                // destruição poder religá-lo ou entregar evento a ele.
                // O OnDisable síncrono pode destruir o próprio objeto:
                // sem reconferir, o .transform seguinte lançaria
                // MissingReference e abortaria o Build no meio.
                duplicate.enabled = false;
                if (duplicate == null || root == null) continue;
                Transform duplicateTransform = duplicate.transform;
                bool sharesHierarchy =
                    root.IsChildOf(duplicateTransform) ||
                    (keepTransform != null &&
                     keepTransform.IsChildOf(duplicateTransform)) ||
                    IsTrackedPieceTransform(duplicateTransform);
                // keepTransform pode ter morrido num callback anterior:
                // o fake-null acima já o exclui da próxima volta.
                // Clone nosso sem hierarquia compartilhada morre
                // inteiro, mas a contenção é reconferida depois do
                // SetActive(false): o OnDisable síncrono dele pode
                // reparentar root/cópia p/ dentro do objeto condenado,
                // e destruir o objeto levaria os dois junto. Nesse
                // caso cai p/ o caminho de só-componente abaixo e o
                // objeto (casca agora ancestral) reativa se estava
                // ativo — desativado ele apagaria a cópia dentro dele.
                bool reactivateShell = false;
                if (!sharesHierarchy &&
                    !HasForeignMonoBehaviour(duplicateTransform))
                {
                    // Captura antes: o SetActive dispara OnDisable
                    // síncrono que pode destruí-lo, e
                    // duplicate.gameObject depois disso lançaria.
                    GameObject duplicateObject = duplicate.gameObject;
                    bool wasActive = duplicateObject.activeSelf;
                    duplicateObject.SetActive(false);
                    if (duplicateObject == null || root == null)
                        continue;
                    sharesHierarchy =
                        root.IsChildOf(duplicateTransform) ||
                        (keepTransform != null &&
                         keepTransform.IsChildOf(duplicateTransform)) ||
                        IsTrackedPieceTransform(duplicateTransform);
                    if (!sharesHierarchy)
                    {
                        UnityEngine.Object.DestroyImmediate(
                            duplicateObject);
                        continue;
                    }
                    reactivateShell = wasActive;
                }
                // Objeto alheio (outro MonoBehaviour além do View
                // duplicado) também perde só o componente.
                if (sharesHierarchy ||
                    HasForeignMonoBehaviour(duplicateTransform))
                {
                    UnityEngine.Object.DestroyImmediate(duplicate);
                    if (root == null) return removed;
                    // Casca que virou ancestral no SetActive acima:
                    // reativa (se estava ativa) já sem o View
                    // duplicado, senão root/cópia dentro dela ficam
                    // invisíveis com o contêiner activeSelf. Callback
                    // da reativação pode tirar root/cópia de dentro ou
                    // criar outra duplicada: a limpeza abaixo confere
                    // contenção por filho e a varredura repete.
                    if (reactivateShell && duplicateTransform != null &&
                        (root.IsChildOf(duplicateTransform) ||
                         (keepTransform != null &&
                          keepTransform.IsChildOf(duplicateTransform))))
                        duplicateTransform.gameObject.SetActive(true);
                    if (root == null) return removed;
                    // Só o componente saiu (o objeto é root/ancestral
                    // da cópia ou peça dela e não pode morrer), mas o
                    // painel/engrenagem DELE, filhos desse objeto,
                    // ficariam como linha congelada ao lado da viva.
                    // Saem os homônimos que não são as peças guardadas
                    // nem contêm root/cópia; duplicada no mesmo objeto
                    // da cópia tem painel/engrenagem == guardados e
                    // nada aqui toca neles. duplicateTransform pode ter
                    // morrido no callback: RemoveExtraNamedChildren
                    // trata pai fake-null como ausente.
                    Transform gearKeep = s_GearButton != null
                        ? s_GearButton.transform : null;
                    removed |= RemoveExtraNamedChildren(duplicateTransform,
                        "PlayerPanel", s_Panel, root);
                    if (root == null) return removed;
                    removed |= RemoveExtraNamedChildren(duplicateTransform,
                        "SettingsGearButton", gearKeep, root);
                    if (root == null) return removed;
                    removed |= RemoveExtraNamedChildren(duplicateTransform,
                        "PlayerPanelModule", s_Container, root);
                }
            }
            return removed;
        }

        // Objeto da duplicada tem dono alheio? Nosso clone
        // (contêiner/painel/engrenagem/linha) só carrega
        // RectTransform + uGUI (Image/Text/Button/Outline são
        // UIBehaviour, ou seja, MonoBehaviour — excluídos aqui como
        // em HasForeignOwnerScript; sem a exclusão todo clone de
        // painel/engrenagem contava como "alheio", perdia só o
        // componente e, renomeado/sem nome estável p/ a varredura de
        // homônimos alcançar, ficava como retângulo congelado) + o(s)
        // PlayerPanelView duplicado(s) — esse pode morrer inteiro.
        // Qualquer outro MonoBehaviour (View de outro módulo, script
        // do personagem) marca objeto alheio que só recebeu um View
        // nosso por engano/prefab: destruir o objeto levaria o dono
        // junto, então sai só o componente. GetComponents aloca, mas
        // só no caminho de remoção de duplicada, que já alocou o
        // array da busca global.
        private static bool HasForeignMonoBehaviour(Transform piece)
        {
            MonoBehaviour[] behaviours =
                piece.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] != null &&
                    !(behaviours[i] is UIBehaviour) &&
                    !(behaviours[i] is PlayerPanelView))
                    return true;
            return false;
        }

        // Peça construída rastreada nos estáticos (identidade exata):
        // View duplicado posto sobre ela perde só o componente em
        // RemoveDuplicateViews. Estático fake-null nunca casa com o
        // transform vivo comparado (igualdade Unity), e componente
        // rastreado ausente é pulado sem tocar no .transform dele.
        private static bool IsTrackedPieceTransform(Transform piece)
        {
            if (piece == s_Container || piece == s_Panel ||
                piece == s_Avatar || piece == s_StaminaTrack ||
                piece == s_StaminaFill || piece == s_Connection ||
                piece == s_GearHitArea || piece == s_GearIcon)
                return true;
            if ((s_NameText != null && piece == s_NameText.transform) ||
                (s_StatusText != null &&
                 piece == s_StatusText.transform) ||
                (s_LatencyText != null &&
                 piece == s_LatencyText.transform) ||
                (s_GearButton != null &&
                 piece == s_GearButton.transform))
                return true;
            if (s_SignalBars != null)
                for (int i = 0; i < s_SignalBars.Length; i++)
                    if (s_SignalBars[i] != null &&
                        piece == s_SignalBars[i].transform)
                        return true;
            return false;
        }

        // Destrói a cópia registrada E as peças dela que sobreviveriam
        // fora do contêiner: painel/engrenagem/linha reparentados p/ fora
        // (ou contêiner destruído depois do reparent) não morrem com o
        // contêiner e ficariam como duplicada visível/clicável ao lado
        // da nova — engrenagem órfã cujo Toggle cancela o da nova, linha
        // órfã congelada no último HP. Peça viva depois do contêiner é,
        // por definição, órfã; peça que é o root ou ancestral dele nunca
        // é destruída (levaria o root do chamador junto).
        private static void DestroyTrackedCopy(RectTransform root)
        {
            // Fotografa os transforms ANTES de destruir o contêiner:
            // depois dele o View é fake-null e as referências dele
            // (nome/latência/barras/fundo da engrenagem reparentados p/
            // fora) não são mais alcançáveis p/ limpar as órfãs.
            Transform statusTransform =
                s_StatusText != null ? s_StatusText.transform : null;
            Transform gearTransform =
                s_GearButton != null ? s_GearButton.transform : null;
            // Nome/latência/barras/fundo vêm dos estáticos próprios:
            // com o View já destruído, as refs dele não existem mais e
            // peça reparentada p/ fora sobreviveria como órfã congelada
            // ao lado da cópia nova. As refs do View são só reserva p/
            // resíduo parcial em que o estático não chegou a ser ligado.
            Text nameText = s_NameText != null ? s_NameText
                : s_View != null ? s_View.NameText : null;
            Text latencyText = s_LatencyText != null ? s_LatencyText
                : s_View != null ? s_View.LatencyText : null;
            Image gearBackground = s_GearBackground != null
                ? s_GearBackground
                : s_View != null ? s_View.GearBackground : null;
            Image[] signalBars = s_SignalBars != null ? s_SignalBars
                : s_View != null ? s_View.SignalBars : null;
            Transform nameTransform =
                nameText != null ? nameText.transform : null;
            Transform latencyTransform =
                latencyText != null ? latencyText.transform : null;
            Transform gearBackgroundTransform =
                gearBackground != null ? gearBackground.transform : null;
            Transform[] signalTransforms = null;
            if (signalBars != null)
            {
                signalTransforms = new Transform[signalBars.Length];
                for (int i = 0; i < signalTransforms.Length; i++)
                    if (signalBars[i] != null)
                        signalTransforms[i] = signalBars[i].transform;
            }

            if (s_Container != null)
            {
                // Callback anterior (varredura do caminho íntegro) pode
                // ter movido o root p/ dentro do contêiner depois da
                // conferência do caso ancestral: destruí-lo levaria o
                // root do chamador junto. A casca fica vazia (gráfico/
                // selecionável/CanvasGroup fora do root sai; painel/
                // engrenagem órfãos morrem nos DestroyOrphan abaixo e o
                // View sai no RemoveDuplicateViews seguinte) e a cópia
                // nova nasce sob o root dentro dela, única e visível.
                // Casca desativada reativa (View desligado antes, p/
                // não religar o escritor velho): sem isto a cópia nova
                // nascia sob root dentro de casca inativa, invisível e
                // com o OnEnable nunca rodando, carimbada como pronta.
                if (root != null && root.IsChildOf(s_Container))
                {
                    if (s_View != null) s_View.enabled = false;
                    if (root != null && s_Container != null &&
                        root.IsChildOf(s_Container))
                    {
                        StripGraphicsAndSelectables(
                            root, s_Container, root);
                        if (root != null && s_Container != null &&
                            root.IsChildOf(s_Container) &&
                            !s_Container.gameObject.activeSelf)
                            s_Container.gameObject.SetActive(true);
                    }
                    else if (s_Container != null)
                        // Callback do OnDisable tirou o root (ou o
                        // matou): a casca não é mais ancestral e morre
                        // inteira, sem deixar contêiner vazio p/ trás.
                        UnityEngine.Object.DestroyImmediate(
                            s_Container.gameObject);
                }
                else
                {
                    // Único objeto que ainda morria sem o guard das
                    // outras limpezas: DestroyImmediate direto dispara
                    // o OnDisable do View já com a destruição em curso,
                    // e callback dele reparentando o root p/ dentro do
                    // contêiner condenava o root junto. SetActive(false)
                    // primeiro + reconferência, como em DestroyOrphan:
                    // virou casca ancestral, strip + reativa se estava
                    // ativa (View desligado antes de religar a casca).
                    GameObject containerObject = s_Container.gameObject;
                    bool wasActive = containerObject.activeSelf;
                    containerObject.SetActive(false);
                    if (containerObject != null && root != null &&
                        s_Container != null &&
                        root.IsChildOf(s_Container))
                    {
                        if (s_View != null) s_View.enabled = false;
                        if (root != null && s_Container != null &&
                            root.IsChildOf(s_Container))
                        {
                            StripGraphicsAndSelectables(
                                root, s_Container, root);
                            if (wasActive && root != null &&
                                s_Container != null &&
                                root.IsChildOf(s_Container))
                                containerObject.SetActive(true);
                        }
                        else if (s_Container != null)
                            UnityEngine.Object.DestroyImmediate(
                                containerObject);
                    }
                    else if (containerObject != null)
                        UnityEngine.Object.DestroyImmediate(
                            containerObject);
                }
            }
            DestroyOrphan(s_Panel, root);
            DestroyOrphan(s_Avatar, root);
            DestroyOrphan(statusTransform, root);
            DestroyOrphan(s_StaminaTrack, root);
            DestroyOrphan(s_StaminaFill, root);
            DestroyOrphan(s_Connection, root);
            DestroyOrphan(nameTransform, root);
            DestroyOrphan(latencyTransform, root);
            if (signalTransforms != null)
                for (int i = 0; i < signalTransforms.Length; i++)
                    DestroyOrphan(signalTransforms[i], root);
            DestroyOrphan(gearBackgroundTransform, root);
            DestroyOrphan(gearTransform, root);
            DestroyOrphan(s_GearHitArea, root);
            DestroyOrphan(s_GearIcon, root);

            // Root morreu no meio (callback de destruição): as órfãs fora
            // dele não foram alcançadas — mantém os estáticos p/ o
            // próximo Build retentar a limpeza em vez de perdê-las de
            // vista como duplicada sem registro.
            if (root == null) return;
            s_Container = null;
            s_View = null;
            s_Panel = null;
            s_PanelImage = null;
            s_Avatar = null;
            s_AvatarImage = null;
            s_NameText = null;
            s_StatusText = null;
            s_StaminaTrack = null;
            s_StaminaTrackImage = null;
            s_StaminaFill = null;
            s_StaminaFillImage = null;
            s_Connection = null;
            s_SignalBars = null;
            s_LatencyText = null;
            s_GearButton = null;
            s_GearBackground = null;
            s_GearHitArea = null;
            s_GearHitImage = null;
            s_GearIcon = null;
            s_GearIconImage = null;
        }

        private static void DestroyOrphan(Transform piece, RectTransform root)
        {
            if (piece == null || root == null || piece == root)
                return;
            // Peça órfã ancestral do root (root reparentado p/ dentro
            // dela, ou callback da destruição anterior moveu o root
            // p/ lá): destruí-la levaria o root junto, mas deixá-la
            // intacta é painel/linha/engrenagem congelados em volta
            // da cópia nova — e CanvasGroup dela apagando/bloqueando
            // tudo dentro. Sai só o visível/clicável da subárvore fora
            // do root; a casca vazia não desenha nem clica e o Find a
            // partir do root não a enxerga.
            if (root.IsChildOf(piece))
            {
                StripGraphicsAndSelectables(root, piece, root);
                // Casca inativa com o root dentro: a cópia nova nasce
                // sob o root nela e ficaria invisível (OnEnable nunca
                // roda) carimbada como pronta — reativa a casca vazia.
                if (piece != null && root != null &&
                    root.IsChildOf(piece) &&
                    !piece.gameObject.activeSelf)
                    piece.gameObject.SetActive(true);
                return;
            }
            // Captura antes: o OnDisable síncrono do SetActive pode
            // destruir a peça, e piece.gameObject depois lançaria.
            // E pode reparentar o root p/ dentro dela depois da
            // conferência acima: reconfere antes de destruir, senão
            // o root do chamador morre junto. Virou casca ancestral:
            // strip fora do root e reativa se estava ativa (root
            // dentro de casca desativada some), como no caso
            // ancestral da entrada. Root morto no callback: não
            // destrói — os estáticos ficam p/ o próximo Build
            // retentar a limpeza.
            GameObject pieceObject = piece.gameObject;
            bool wasActive = pieceObject.activeSelf;
            pieceObject.SetActive(false);
            if (pieceObject == null || root == null) return;
            if (root.IsChildOf(piece))
            {
                StripGraphicsAndSelectables(root, piece, root);
                if (wasActive && pieceObject != null && root != null &&
                    root.IsChildOf(piece))
                    pieceObject.SetActive(true);
                return;
            }
            UnityEngine.Object.DestroyImmediate(pieceObject);
        }

        // Placeholder sem View entre os filhos diretos do root com nome
        // estável nosso (resíduo de cópia sem registro): sombreia a busca
        // por caminho da personalização ("PlayerPanelModule/PlayerPanel"
        // acha o primeiro) e ficaria congelado na tela ao lado da cópia
        // nova. Painel/engrenagem de verdade nunca são filhos diretos do
        // root — vivem sob o contêiner — então filho direto com esses
        // nomes é órfão. De trás p/ frente: a remoção síncrona desloca
        // os índices seguintes, já visitados. Só no rebuild (ler nome
        // aloca; o no-op estacionário não passa aqui).
        // keep = contêiner guardado quando a limpeza roda com a cópia
        // viva (varredura do caminho íntegro/pós-ativação): ele é filho
        // direto do root com nome nosso e nunca sai; no rebuild a cópia
        // já morreu e keep vem null.
        private static bool RemoveRootPlaceholders(RectTransform root,
            RectTransform keep)
        {
            bool removed = false;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                if (root == null || i >= root.childCount) continue;
                Transform child = root.GetChild(i);
                if (keep != null && keep.IsChildOf(child)) continue;
                string childName = child.name;
                if (childName != "PlayerPanelModule" &&
                    childName != "PlayerPanel" &&
                    childName != "SettingsGearButton")
                    continue;
                removed = true;
                // Callback do SetActive pode reparentar root/cópia
                // p/ dentro do placeholder depois da conferência
                // acima: reconfere antes de destruir (destruir
                // levaria os dois junto) e, virado casca ancestral,
                // strip fora do root/cópia + reativa se estava ativo.
                GameObject childObject = child.gameObject;
                bool wasActive = childObject.activeSelf;
                childObject.SetActive(false);
                if (childObject == null || root == null)
                    return removed;
                if (root.IsChildOf(child) ||
                    (keep != null && keep.IsChildOf(child)))
                {
                    StripGraphicsAndSelectables(root, child, root);
                    if (wasActive && childObject != null &&
                        root != null &&
                        (root.IsChildOf(child) ||
                         (keep != null && keep.IsChildOf(child))))
                        childObject.SetActive(true);
                    continue;
                }
                UnityEngine.Object.DestroyImmediate(childObject);
            }
            return removed;
        }

        // Homônimo sem View DEPOIS da peça certa: o Find devolve a
        // certa (a primeira), a conferência de identidade passa, e o
        // homônimo fica como painel/linha/engrenagem congelados ao
        // lado dos vivos — duplicada visual, e engrenagem homônima
        // ainda clicável disputando o Toggle. Roda só junto da
        // varredura de duplicadas (ler nome aloca; o no-op
        // estacionário não passa aqui) e só remove filho com nome
        // estável nosso que não é a peça guardada nem contém
        // root/peça guardada. Callback de destruição pode matar
        // root/pai: para e quem chamou reconfere a cópia.
        // includeRootPlaceholders=false no caso ancestral (root dentro
        // do contêiner): só a limpeza de filho direto do root é pulada,
        // os homônimos sob as peças guardadas continuam saindo.
        private static bool RemoveNamedDuplicates(RectTransform root,
            bool includeRootPlaceholders)
        {
            bool removed = includeRootPlaceholders &&
                RemoveRootPlaceholders(root, s_Container);
            if (root == null || s_Container == null) return removed;
            Transform gearKeep = s_GearButton != null
                ? s_GearButton.transform : null;
            removed |= RemoveExtraNamedChildren(s_Container, "PlayerPanel",
                s_Panel, root);
            if (root == null || s_Container == null) return removed;
            removed |= RemoveExtraNamedChildren(s_Container,
                "SettingsGearButton", gearKeep, root);
            if (root == null || s_Panel == null) return removed;
            Transform statusKeep = s_StatusText != null
                ? s_StatusText.transform : null;
            removed |= RemoveExtraNamedChildren(s_Panel, "PlayerStatus",
                statusKeep, root);
            if (root == null || s_Panel == null) return removed;
            removed |= RemoveExtraNamedChildren(s_Panel, "StaminaTrack",
                s_StaminaTrack, root);
            if (root == null || s_StaminaTrack == null) return removed;
            removed |= RemoveExtraNamedChildren(s_StaminaTrack,
                "StaminaFill", s_StaminaFill, root);
            return removed;
        }

        private static bool RemoveExtraNamedChildren(Transform parent,
            string childName, Transform keep, RectTransform root)
        {
            bool removed = false;
            if (parent == null || root == null) return removed;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                if (root == null || parent == null ||
                    i >= parent.childCount)
                    return removed;
                Transform child = parent.GetChild(i);
                if (child == keep || root.IsChildOf(child) ||
                    (keep != null && keep.IsChildOf(child)))
                    continue;
                if (child.name != childName) continue;
                removed = true;
                // Idem placeholder do root: callback do SetActive
                // pode reparentar root/peça guardada p/ dentro do
                // homônimo depois da conferência acima — reconfere
                // antes de destruir; virado casca ancestral, strip
                // fora do root/peça e reativa se estava ativo.
                GameObject childObject = child.gameObject;
                bool wasActive = childObject.activeSelf;
                childObject.SetActive(false);
                if (childObject == null || root == null)
                    return removed;
                if (root.IsChildOf(child) ||
                    (keep != null && keep.IsChildOf(child)))
                {
                    StripGraphicsAndSelectables(root, child, root);
                    if (wasActive && childObject != null &&
                        root != null &&
                        (root.IsChildOf(child) ||
                         (keep != null && keep.IsChildOf(child))))
                        childObject.SetActive(true);
                    continue;
                }
                UnityEngine.Object.DestroyImmediate(childObject);
            }
            return removed;
        }

        // Homônimo visível/clicável fora do pai esperado: linha órfã
        // reparentada p/ o root ou p/ o contêiner (RemoveRootPlaceholders
        // e RemoveNamedDuplicates só conhecem Module/Painel/Engrenagem
        // nesses pais e PlayerStatus/StaminaTrack sob o painel), clone
        // Instantiate/editor ("PlayerStatus (Clone)", "PlayerPanel (1)")
        // aninhado sob outra peça ou em hierarquia alheia — sem View,
        // nenhuma limpeza anterior o alcançava e ele ficava como linha/
        // painel congelados (engrenagem ainda clicável) ao lado dos
        // vivos. A busca é por Graphic/Button, não por Transform:
        // homônimo vazio sem gráfico fora da nossa hierarquia não
        // desenha, não clica e não sombreia Find nenhum (sombreamento
        // só existe sob root/contêiner/painel/track, já varrido acima);
        // gráfico/botão é exatamente o que torna a duplicada visível/
        // clicável. Aloca os arrays e lê nomes — só na varredura
        // (rebuild, reativação ou janela vencida), nunca no no-op.
        private static bool RemoveHomonymDuplicates(RectTransform root)
        {
            bool removed = false;
            Graphic[] graphics =
                UnityEngine.Object.FindObjectsByType<Graphic>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (root == null) return removed;
                if (graphics[i] != null)
                    removed |= RemoveHomonymComponent(root, graphics[i]);
            }
            if (root == null) return removed;
            // Engrenagem duplicada sem gráfico nenhum (só o
            // selecionável) continua clicável disputando o Toggle.
            Selectable[] selectables =
                UnityEngine.Object.FindObjectsByType<Selectable>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < selectables.Length; i++)
            {
                if (root == null) return removed;
                if (selectables[i] != null)
                    removed |= RemoveHomonymComponent(root, selectables[i]);
            }
            if (root == null) return removed;
            // Casca homônima sem gráfico/selecionável mas com
            // CanvasGroup: alpha 0/blocksRaycasts dela apaga e bloqueia
            // a subárvore inteira — se o root (ou uma peça) foi
            // reparentado p/ dentro dela, a cópia viva some sem nenhum
            // gráfico duplicado p/ as buscas acima alcançarem. O grupo
            // legítimo da personalização vive SOBRE a peça rastreada
            // (transparência do elemento) e é protegido em
            // RemoveHomonymComponent como o gráfico dela.
            CanvasGroup[] groups =
                UnityEngine.Object.FindObjectsByType<CanvasGroup>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < groups.Length; i++)
            {
                if (root == null) return removed;
                if (groups[i] != null)
                    removed |= RemoveHomonymComponent(root, groups[i]);
            }
            return removed;
        }

        // Sobe do gráfico/botão/grupo até o ancestral homônimo mais
        // alto que pode morrer: o clone inteiro sai de uma vez (painel
        // clone leva nome/status/conexão juntos, sem deixar casca).
        // Ancestral que contém o root ou qualquer peça rastreada nunca
        // é candidato — é a cópia viva (ou o caminho até ela/root), e
        // um homônimo mais baixo que não os contém ainda sai. Mas a
        // casca protegida em si pode ser o clone: root reparentado p/
        // dentro de um "PlayerPanel" congelado, peça rastreada
        // reparentada p/ dentro de um clone, View duplicado ancestral
        // com filhos renomeados — o componente fora do root e fora de
        // qualquer peça rastreada é a duplicada visível/clicável (ou o
        // CanvasGroup que apaga/bloqueia a cópia viva dentro da
        // casca) e sai sozinho, sem tocar na casca que contém o root
        // nem na cópia viva. Componente sob o root é HUD legítimo de
        // outro módulo dentro da casca; sob peça rastreada é a cópia
        // viva ou filho extra dela (RemoveExtraPieceDuplicates). Sem
        // candidato e sem casca, o componente é de objeto sem nome
        // nosso: intacto. Candidato com script dono alheio (não uGUI,
        // não o View) perde só o gráfico/botão/grupo, como o View
        // duplicado sobre objeto alheio: o objeto sobrevive, a
        // duplicada visível/clicável não. Clone nosso (só
        // RectTransform/gráficos/efeitos uGUI/CanvasGroup) morre
        // inteiro.
        private static bool RemoveHomonymComponent(RectTransform root,
            Component component)
        {
            Transform candidate = null;
            for (Transform current = component.transform;
                 current != null; current = current.parent)
            {
                if (!IsStableHomonymName(current.name)) continue;
                // Ancestral protegido contém root/peça rastreada — e
                // todo ancestral acima dele também contém: nenhum
                // candidato mais alto existe, para de subir.
                if (root.IsChildOf(current) ||
                    ContainsTrackedPiece(current))
                {
                    if (candidate != null) break;
                    if (component.transform.IsChildOf(root) ||
                        IsUnderTrackedPiece(component.transform))
                        return false;
                    DestroyComponentWithEffects(component);
                    return true;
                }
                candidate = current;
            }
            if (candidate == null) return false;
            if (HasForeignOwnerScript(candidate))
            {
                DestroyComponentWithEffects(component);
                return true;
            }
            // Captura antes: o OnDisable síncrono do SetActive pode
            // destruir o objeto, e candidate.gameObject depois
            // lançaria. E pode reparentar root/peça rastreada p/
            // dentro do candidato depois da subida acima: reconfere
            // antes de destruir (destruir levaria os dois junto);
            // virado casca ancestral, strip fora do root/peças e
            // reativa se estava ativo, como a casca protegida da
            // subida. Root morto no callback: nada mais sai aqui.
            GameObject candidateObject = candidate.gameObject;
            bool wasActive = candidateObject.activeSelf;
            candidateObject.SetActive(false);
            if (candidateObject == null || root == null) return true;
            if (root.IsChildOf(candidate) ||
                ContainsTrackedPiece(candidate))
            {
                StripGraphicsAndSelectables(root, candidate, root);
                if (wasActive && candidateObject != null &&
                    root != null &&
                    (root.IsChildOf(candidate) ||
                     ContainsTrackedPiece(candidate)))
                    candidateObject.SetActive(true);
                return true;
            }
            UnityEngine.Object.DestroyImmediate(candidateObject);
            return true;
        }

        // Nome estável nosso, com os sufixos que Instantiate (" (Clone)",
        // repetido em clone de clone) e a duplicação do editor
        // (" (1)") acrescentam — sem eles o clone escapava de toda
        // comparação por nome. Substring só quando há sufixo.
        private static bool IsStableHomonymName(string name)
        {
            while (true)
            {
                if (name.EndsWith(" (Clone)"))
                {
                    name = name.Substring(0, name.Length - 8);
                    continue;
                }
                int i = name.Length - 2;
                while (i >= 0 && name[i] >= '0' && name[i] <= '9') i--;
                if (i < name.Length - 2 && i >= 1 &&
                    name[i] == '(' && name[i - 1] == ' ' &&
                    name[name.Length - 1] == ')')
                {
                    name = name.Substring(0, i - 1);
                    continue;
                }
                break;
            }
            return name == "PlayerPanelModule" ||
                   name == "PlayerPanel" ||
                   name == "SettingsGearButton" ||
                   name == "PlayerStatus" ||
                   name == "StaminaTrack" ||
                   name == "StaminaFill";
        }

        // O ancestral contém (ou é) alguma peça construída rastreada?
        // Então é a cópia viva ou o caminho até ela — nunca candidato
        // a destruição, mesmo com nome homônimo (contêiner/painel/
        // linha vivos têm os nomes estáveis). Identidade exata via
        // filiação; estático fake-null é pulado sem tocar no
        // .transform dele.
        private static bool ContainsTrackedPiece(Transform ancestor)
        {
            if ((s_Container != null && s_Container.IsChildOf(ancestor)) ||
                (s_Panel != null && s_Panel.IsChildOf(ancestor)) ||
                (s_Avatar != null && s_Avatar.IsChildOf(ancestor)) ||
                (s_StaminaTrack != null &&
                 s_StaminaTrack.IsChildOf(ancestor)) ||
                (s_StaminaFill != null &&
                 s_StaminaFill.IsChildOf(ancestor)) ||
                (s_Connection != null &&
                 s_Connection.IsChildOf(ancestor)) ||
                (s_GearHitArea != null &&
                 s_GearHitArea.IsChildOf(ancestor)) ||
                (s_GearIcon != null && s_GearIcon.IsChildOf(ancestor)))
                return true;
            if ((s_PanelImage != null &&
                 s_PanelImage.transform.IsChildOf(ancestor)) ||
                (s_AvatarImage != null &&
                 s_AvatarImage.transform.IsChildOf(ancestor)) ||
                (s_NameText != null &&
                 s_NameText.transform.IsChildOf(ancestor)) ||
                (s_StatusText != null &&
                 s_StatusText.transform.IsChildOf(ancestor)) ||
                (s_StaminaTrackImage != null &&
                 s_StaminaTrackImage.transform.IsChildOf(ancestor)) ||
                (s_StaminaFillImage != null &&
                 s_StaminaFillImage.transform.IsChildOf(ancestor)) ||
                (s_LatencyText != null &&
                 s_LatencyText.transform.IsChildOf(ancestor)) ||
                (s_GearButton != null &&
                 s_GearButton.transform.IsChildOf(ancestor)) ||
                (s_GearBackground != null &&
                 s_GearBackground.transform.IsChildOf(ancestor)) ||
                (s_GearHitImage != null &&
                 s_GearHitImage.transform.IsChildOf(ancestor)) ||
                (s_GearIconImage != null &&
                 s_GearIconImage.transform.IsChildOf(ancestor)))
                return true;
            if (s_SignalBars != null)
                for (int i = 0; i < s_SignalBars.Length; i++)
                    if (s_SignalBars[i] != null &&
                        s_SignalBars[i].transform.IsChildOf(ancestor))
                        return true;
            return false;
        }

        // O transform é uma peça rastreada ou vive sob uma? Então o
        // componente é da cópia viva (nome/status/barras sob o painel,
        // hit-area/ícone sob a engrenagem, grupo de transparência da
        // personalização sobre a peça) ou filho extra dela, que
        // RemoveExtraPieceDuplicates já trata — a limpeza da casca
        // homônima não pode alcançá-lo só porque um ancestral acima
        // da peça contém root/peça. Espelho de ContainsTrackedPiece
        // no sentido inverso; estático fake-null é pulado.
        private static bool IsUnderTrackedPiece(Transform piece)
        {
            if ((s_Container != null && piece.IsChildOf(s_Container)) ||
                (s_Panel != null && piece.IsChildOf(s_Panel)) ||
                (s_Avatar != null && piece.IsChildOf(s_Avatar)) ||
                (s_StaminaTrack != null &&
                 piece.IsChildOf(s_StaminaTrack)) ||
                (s_StaminaFill != null &&
                 piece.IsChildOf(s_StaminaFill)) ||
                (s_Connection != null &&
                 piece.IsChildOf(s_Connection)) ||
                (s_GearHitArea != null &&
                 piece.IsChildOf(s_GearHitArea)) ||
                (s_GearIcon != null && piece.IsChildOf(s_GearIcon)))
                return true;
            if ((s_NameText != null &&
                 piece.IsChildOf(s_NameText.transform)) ||
                (s_StatusText != null &&
                 piece.IsChildOf(s_StatusText.transform)) ||
                (s_LatencyText != null &&
                 piece.IsChildOf(s_LatencyText.transform)) ||
                (s_GearButton != null &&
                 piece.IsChildOf(s_GearButton.transform)))
                return true;
            if (s_SignalBars != null)
                for (int i = 0; i < s_SignalBars.Length; i++)
                    if (s_SignalBars[i] != null &&
                        piece.IsChildOf(s_SignalBars[i].transform))
                        return true;
            return false;
        }

        // Remove só o componente duplicado: efeito de malha
        // (Outline/Shadow do clone) exige o Graphic no mesmo objeto e
        // bloquearia a remoção dele, então sai antes, no mesmo objeto.
        private static void DestroyComponentWithEffects(Component component)
        {
            BaseMeshEffect[] effects =
                component.GetComponents<BaseMeshEffect>();
            for (int i = 0; i < effects.Length; i++)
                if (effects[i] != null)
                    UnityEngine.Object.DestroyImmediate(effects[i]);
            if (component != null)
                UnityEngine.Object.DestroyImmediate(component);
        }

        // Script dono alheio no candidato? Efeito/layout/selecionável
        // uGUI (UIBehaviour: Graphic, Button, Outline, LayoutGroup…)
        // e o próprio View são parte do clone nosso; qualquer outro
        // MonoBehaviour marca objeto de outro sistema que só carrega
        // um nome nosso — ele perde só o gráfico/botão duplicado.
        // GetComponents aloca, mas só quando há candidato homônimo.
        private static bool HasForeignOwnerScript(Transform candidate)
        {
            MonoBehaviour[] behaviours =
                candidate.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] != null &&
                    !(behaviours[i] is UIBehaviour) &&
                    !(behaviours[i] is PlayerPanelView))
                    return true;
            return false;
        }

        // Duplicada no nível do componente e filho extra sob as peças
        // vivas — o buraco das limpezas por nome: segundo Text/Image no
        // MESMO objeto do PlayerStatus/StaminaFill (texto/fio congelado
        // sobre o que o View escreve; ele só escreve no primeiro
        // componente) ou segundo Button no objeto da engrenagem (Toggle
        // em dobro se cancela) não é homônimo nem clone: o objeto é a
        // própria peça rastreada, e a varredura de homônimos o protege
        // junto com ela. Idem filho extra com gráfico/selecionável sob
        // uma peça (clone renomeado dentro do painel/track, sem nome
        // estável p/ a limpeza por filho direto): só este módulo
        // constrói filhos sob o contêiner — a personalização desenha
        // as alças em camada própria e o View só acrescenta o Outline
        // do status — então gráfico/selecionável fora do conjunto
        // construído é duplicada visual/clicável. Filho extra perde só
        // gráficos/selecionáveis/efeitos da subárvore (casca e script
        // dono alheio sobrevivem, como no homônimo de objeto alheio);
        // filho vazio não desenha nem clica e fica. Peça cujo gráfico/
        // selecionável guardado morreu (cópia quebrada no caso
        // ancestral, sem rebuild) não tem os gráficos conferidos: sem
        // identidade p/ comparar, remover "os outros" levaria um
        // substituto posto por fora. Aloca os arrays dos
        // GetComponents — só na varredura, nunca no no-op.
        private static bool RemoveExtraPieceDuplicates(RectTransform root)
        {
            bool removed = false;
            removed |= RemoveExtraOnPiece(root, s_Container,
                null, null, true, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_Panel,
                s_PanelImage, null, s_PanelImage != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_Avatar,
                s_AvatarImage, null, s_AvatarImage != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root,
                s_NameText != null ? s_NameText.transform : null,
                s_NameText, null, s_NameText != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root,
                s_StatusText != null ? s_StatusText.transform : null,
                s_StatusText, null, s_StatusText != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_StaminaTrack,
                s_StaminaTrackImage, null,
                s_StaminaTrackImage != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_StaminaFill,
                s_StaminaFillImage, null,
                s_StaminaFillImage != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_Connection,
                null, null, true, true);
            if (root == null) return removed;
            if (s_SignalBars != null)
                for (int i = 0; i < s_SignalBars.Length; i++)
                {
                    if (s_SignalBars[i] == null) continue;
                    removed |= RemoveExtraOnPiece(root,
                        s_SignalBars[i].transform, s_SignalBars[i],
                        null, true, true);
                    if (root == null) return removed;
                }
            removed |= RemoveExtraOnPiece(root,
                s_LatencyText != null ? s_LatencyText.transform : null,
                s_LatencyText, null, s_LatencyText != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root,
                s_GearButton != null ? s_GearButton.transform : null,
                s_GearBackground, s_GearButton,
                s_GearBackground != null, s_GearButton != null);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_GearHitArea,
                s_GearHitImage, null, s_GearHitImage != null, true);
            if (root == null) return removed;
            removed |= RemoveExtraOnPiece(root, s_GearIcon,
                s_GearIconImage, null, s_GearIconImage != null, true);
            return removed;
        }

        private static bool RemoveExtraOnPiece(RectTransform root,
            Transform piece, Graphic keepGraphic,
            Selectable keepSelectable, bool checkGraphics,
            bool checkSelectables)
        {
            bool removed = false;
            if (root == null || piece == null) return removed;
            // Selecionável extra primeiro: Button duplicado sobre a
            // peça continua clicável mesmo sem gráfico próprio.
            if (checkSelectables)
            {
                Selectable[] selectables =
                    piece.GetComponents<Selectable>();
                for (int i = 0; i < selectables.Length; i++)
                {
                    if (root == null || piece == null) return removed;
                    if (selectables[i] == null ||
                        selectables[i] == keepSelectable)
                        continue;
                    removed = true;
                    UnityEngine.Object.DestroyImmediate(selectables[i]);
                }
            }
            if (root == null || piece == null) return removed;
            if (checkGraphics)
            {
                Graphic[] graphics = piece.GetComponents<Graphic>();
                bool hasExtra = false;
                for (int i = 0; i < graphics.Length; i++)
                    if (graphics[i] != null &&
                        graphics[i] != keepGraphic)
                        hasExtra = true;
                if (hasExtra)
                {
                    removed = true;
                    // Efeito de malha exige o Graphic do objeto e
                    // bloquearia a remoção do extra (ver homônimo de
                    // objeto alheio). O Outline legítimo do status sai
                    // junto só neste caso raro e o View o repõe na
                    // sincronização do frame (cache fake-null força o
                    // reparo antes da pintura).
                    BaseMeshEffect[] effects =
                        piece.GetComponents<BaseMeshEffect>();
                    for (int i = 0; i < effects.Length; i++)
                    {
                        if (root == null || piece == null)
                            return removed;
                        if (effects[i] != null)
                            UnityEngine.Object.DestroyImmediate(effects[i]);
                    }
                    for (int i = 0; i < graphics.Length; i++)
                    {
                        if (root == null || piece == null)
                            return removed;
                        if (graphics[i] != null &&
                            graphics[i] != keepGraphic)
                            UnityEngine.Object.DestroyImmediate(graphics[i]);
                    }
                }
            }
            // Filho extra visível/clicável sob a peça (clone renomeado):
            // filho rastreado, filho que contém o root ou outra peça
            // (reparent patológico) nunca é tocado. De trás p/ frente,
            // como nas outras limpezas por filho.
            for (int i = piece.childCount - 1; i >= 0; i--)
            {
                if (root == null || piece == null ||
                    i >= piece.childCount)
                    return removed;
                Transform child = piece.GetChild(i);
                if (IsTrackedPieceTransform(child) ||
                    root.IsChildOf(child) ||
                    ContainsTrackedPiece(child))
                    continue;
                if (child.GetComponentInChildren<Graphic>(true) == null &&
                    child.GetComponentInChildren<Selectable>(true) == null)
                    continue;
                removed = true;
                StripGraphicsAndSelectables(root, child);
            }
            return removed;
        }

        // Tira só o visível/clicável da subárvore: selecionáveis,
        // depois efeitos (exigem o Graphic), depois gráficos e
        // CanvasGroups (alpha/blocksRaycasts da casca apagando ou
        // bloqueando o que vive dentro dela). Casca/script alheio
        // sobrevivem; sem gráfico, selecionável nem grupo, a próxima
        // passada da varredura não o conta de novo e a passada limpa
        // fecha. excludeSubtree (o root, quando a subárvore é casca
        // ancestral dele) nunca é tocada: o HUD legítimo dentro do
        // root não é duplicada da casca. A filiação é conferida na
        // hora de cada remoção — callback que mover o root p/ fora
        // (ou um componente p/ dentro) muda o que é casca e o que é
        // HUD no meio do strip. Idem sem excludeSubtree (filho extra
        // sob uma peça): cada fase re-consulta os filhos, então
        // callback de uma fase que reparentar o root ou uma peça
        // rastreada p/ dentro da subárvore faria a fase seguinte
        // capturar e apagar o HUD/a cópia vivos — IsStripProtected
        // confere a filiação atual antes de cada remoção.
        private static void StripGraphicsAndSelectables(
            RectTransform root, Transform subtree,
            Transform excludeSubtree = null)
        {
            Selectable[] selectables =
                subtree.GetComponentsInChildren<Selectable>(true);
            for (int i = 0; i < selectables.Length; i++)
            {
                if (root == null || subtree == null) return;
                if (selectables[i] != null &&
                    !IsStripProtected(selectables[i].transform,
                        subtree, root, excludeSubtree))
                    UnityEngine.Object.DestroyImmediate(selectables[i]);
            }
            if (root == null || subtree == null) return;
            BaseMeshEffect[] effects =
                subtree.GetComponentsInChildren<BaseMeshEffect>(true);
            for (int i = 0; i < effects.Length; i++)
            {
                if (root == null || subtree == null) return;
                if (effects[i] != null &&
                    !IsStripProtected(effects[i].transform,
                        subtree, root, excludeSubtree))
                    UnityEngine.Object.DestroyImmediate(effects[i]);
            }
            if (root == null || subtree == null) return;
            Graphic[] graphics =
                subtree.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (root == null || subtree == null) return;
                if (graphics[i] != null &&
                    !IsStripProtected(graphics[i].transform,
                        subtree, root, excludeSubtree))
                    UnityEngine.Object.DestroyImmediate(graphics[i]);
            }
            if (root == null || subtree == null) return;
            CanvasGroup[] groups =
                subtree.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                if (root == null || subtree == null) return;
                if (groups[i] != null &&
                    !IsStripProtected(groups[i].transform,
                        subtree, root, excludeSubtree))
                    UnityEngine.Object.DestroyImmediate(groups[i]);
            }
        }

        // Componente fora do strip: já fora da subárvore (a foto da
        // fase o capturou dentro, mas callback de uma remoção
        // anterior tirou root/peça viva de dentro dela — as
        // proteções por contenção abaixo são avaliadas na filiação
        // atual e o desprotegiam justamente ao sair, apagando
        // gráfico do HUD/cópia vivos já fora da casca), sob a
        // subárvore excluída, sob o
        // root quando o root vive DENTRO da subárvore (casca
        // ancestral — sem o root dentro, tudo sob o root inclui a
        // própria duplicada e nada sairia), ou sob peça rastreada
        // descendente própria da subárvore (movida p/ dentro dela no
        // callback, ou filha da casca órfã — essa sai no
        // DestroyOrphan dela, não aqui). Peça rastreada que É a
        // subárvore não protege o gráfico dela mesma: é a casca.
        private static bool IsStripProtected(Transform piece,
            Transform subtree, RectTransform root,
            Transform excludeSubtree)
        {
            if (!piece.IsChildOf(subtree))
                return true;
            if (excludeSubtree != null &&
                piece.IsChildOf(excludeSubtree))
                return true;
            if (root.IsChildOf(subtree) && piece.IsChildOf(root))
                return true;
            return IsUnderTrackedPieceInside(piece, subtree);
        }

        private static bool IsUnderTrackedPieceInside(Transform piece,
            Transform subtree)
        {
            if (IsTrackedInside(s_Container, piece, subtree) ||
                IsTrackedInside(s_Panel, piece, subtree) ||
                IsTrackedInside(s_Avatar, piece, subtree) ||
                IsTrackedInside(s_StaminaTrack, piece, subtree) ||
                IsTrackedInside(s_StaminaFill, piece, subtree) ||
                IsTrackedInside(s_Connection, piece, subtree) ||
                IsTrackedInside(s_GearHitArea, piece, subtree) ||
                IsTrackedInside(s_GearIcon, piece, subtree))
                return true;
            if ((s_NameText != null &&
                 IsTrackedInside(s_NameText.transform, piece,
                     subtree)) ||
                (s_StatusText != null &&
                 IsTrackedInside(s_StatusText.transform, piece,
                     subtree)) ||
                (s_LatencyText != null &&
                 IsTrackedInside(s_LatencyText.transform, piece,
                     subtree)) ||
                (s_GearButton != null &&
                 IsTrackedInside(s_GearButton.transform, piece,
                     subtree)))
                return true;
            if (s_SignalBars != null)
                for (int i = 0; i < s_SignalBars.Length; i++)
                    if (s_SignalBars[i] != null &&
                        IsTrackedInside(s_SignalBars[i].transform,
                            piece, subtree))
                        return true;
            return false;
        }

        private static bool IsTrackedInside(Transform tracked,
            Transform piece, Transform subtree)
        {
            return tracked != null && tracked != subtree &&
                   tracked.IsChildOf(subtree) &&
                   piece.IsChildOf(tracked);
        }

        // Cópia reaproveitável: as peças EXATAS construídas, vivas e na
        // filiação que o View espera (painel/engrenagem filhos do
        // contêiner, status/fio sob o painel) sob ESTE root, com as
        // referências do View ligadas nas peças certas. Peça presente
        // mas reparentada não conta: o takeover dele procura
        // "PlayerPanel" só entre os filhos do contêiner. Nome estável
        // também é contrato (View acha a linha por
        // PlayerStatus/StaminaTrack/StaminaFill; personalização acha
        // PlayerPanelModule/PlayerPanel e .../SettingsGearButton):
        // peça renomeada por fora — ou sombreada por um homônimo antes
        // dela entre os irmãos, que é quem o Find devolve — quebra os
        // dois sem destruir nada, então a identidade via Find (literal,
        // sem ler Object.name, que aloca) entra na conferência.
        // Identidade completa, não só presença sob o pai certo: ref do
        // View trocada por fora p/ outra peça sob o painel (nome
        // escrito no texto errado, fundo da engrenagem de outro objeto)
        // e Image construída destruída (fundo do track/painel/avatar,
        // hit-area ou ícone sumidos p/ sempre, que o View não repõe)
        // também quebram a cópia. Estado de exibição (painel/
        // engrenagem ocultos, View desabilitado por fora) NÃO
        // invalida — quem escondeu decide;
        // reconstruir desfaria a decisão e o layout personalizado.
        // containerIsAncestor (root dentro do contêiner): dispensa
        // só a filiação contêiner→root e o Find do contêiner a
        // partir do root, impossíveis nesse caso; todo o resto —
        // peças, refs do View, barras distintas, Find internos —
        // continua exigido, senão cópia ancestral quebrada era
        // preservada p/ sempre sem nenhum rebuild a reparar.
        // Só leituras de campo/filiação/Find: sem alocação.
        private static bool IsBuiltCopyIntact(RectTransform root,
            bool containerIsAncestor = false)
        {
            if (s_Container == null ||
                (!containerIsAncestor && s_Container.parent != root) ||
                s_View == null || s_View.transform != s_Container ||
                s_Panel == null || s_Panel.parent != s_Container ||
                s_PanelImage == null ||
                s_PanelImage.transform != s_Panel ||
                s_Avatar == null || s_Avatar.parent != s_Panel ||
                s_AvatarImage == null ||
                s_AvatarImage.transform != s_Avatar ||
                s_NameText == null ||
                s_NameText.transform.parent != s_Panel ||
                s_View.NameText != s_NameText ||
                s_StatusText == null ||
                s_StatusText.transform.parent != s_Panel ||
                s_StaminaTrack == null || s_StaminaTrack.parent != s_Panel ||
                s_StaminaTrackImage == null ||
                s_StaminaTrackImage.transform != s_StaminaTrack ||
                s_StaminaFill == null || s_StaminaFill.parent != s_StaminaTrack ||
                s_StaminaFillImage == null ||
                s_StaminaFillImage.transform != s_StaminaFill ||
                s_Connection == null || s_Connection.parent != s_Panel ||
                s_LatencyText == null ||
                s_LatencyText.transform.parent != s_Connection ||
                s_View.LatencyText != s_LatencyText ||
                s_GearButton == null ||
                s_GearButton.transform.parent != s_Container ||
                s_GearBackground == null ||
                s_GearBackground.transform != s_GearButton.transform ||
                s_View.GearBackground != s_GearBackground ||
                s_GearButton.targetGraphic != s_GearBackground ||
                s_GearHitArea == null ||
                s_GearHitArea.parent != s_GearButton.transform ||
                s_GearHitImage == null ||
                s_GearHitImage.transform != s_GearHitArea ||
                s_GearIcon == null ||
                s_GearIcon.parent != s_GearButton.transform ||
                s_GearIconImage == null ||
                s_GearIconImage.transform != s_GearIcon ||
                s_SignalBars == null || s_SignalBars.Length != 4 ||
                s_View.SignalBars != s_SignalBars)
                return false;
            // Barras distintas e fora do objeto da latência: o array
            // é exposto pelo View (SignalBars), então o conteúdo é a
            // única peça que código de fora consegue aliasar sem
            // tocar nos estáticos — barra repetida (ou posta sobre a
            // latência) passa na filiação acima, o View pinta o tier
            // em dobro no mesmo objeto e a barra original vira órfã
            // congelada sob a conexão p/ sempre. Distinta é também o
            // OBJETO: segundo Image no mesmo objeto de outra barra é
            // componente diferente (passava na igualdade acima) com
            // o mesmo transform — mesmo tier em dobro, mesma órfã.
            for (int i = 0; i < 4; i++)
            {
                if (s_SignalBars[i] == null ||
                    s_SignalBars[i].transform.parent != s_Connection ||
                    s_SignalBars[i].transform ==
                        s_LatencyText.transform)
                    return false;
                for (int j = i + 1; j < 4; j++)
                    if (s_SignalBars[i] == s_SignalBars[j] ||
                        (s_SignalBars[j] != null &&
                         s_SignalBars[i].transform ==
                             s_SignalBars[j].transform))
                        return false;
            }
            return (containerIsAncestor ||
                    root.Find("PlayerPanelModule") == s_Container) &&
                   s_Container.Find("PlayerPanel") == s_Panel &&
                   s_Container.Find("SettingsGearButton") ==
                       s_GearButton.transform &&
                   s_Panel.Find("PlayerStatus") == s_StatusText.transform &&
                   s_Panel.Find("StaminaTrack/StaminaFill") == s_StaminaFill;
        }

        private static void BuildPlayerPanel(RectTransform parent, PlayerPanelView view)
        {
            // Caixa fixa de 310×60 px de canvas, x 26–336, topo a 302 px
            // (12 px abaixo do bloco minimapa+contador) em qualquer
            // proporção — ver as constantes de geometria.
            var panel = HudTheme.RectAt(parent, "PlayerPanel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(PanelWidthPx, PanelHeightPx),
                new Vector2(ColumnLeftPx, -PanelTopPx));
            s_Panel = panel;
            s_PanelImage = HudTheme.AddImage(panel,
                HudTheme.RoundedPanel, HudTheme.Panel);

            // Avatar circular de perfil (silhueta gerada por código), 48 px
            // (6 px de margem em cima/baixo no painel de 60).
            var avatar = HudTheme.RectAt(panel, "Avatar",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(48f, 48f), new Vector2(6f, 0f));
            s_Avatar = avatar;
            s_AvatarImage = HudTheme.AddImage(avatar,
                PlayerPanelIcons.Avatar, Color.white);

            // Nome do jogador (real, via HudLocalPlayer.State; fallback "JogadorBR").
            // Tipografia leve da referência (polimento 2): "JogadorBR" mede tinta
            // x113–220 (108 px), caixa-alta de 16 px e traço de ~3 px — ou seja,
            // fonte ~22–23 px em peso normal/semibold. O anterior (27 Bold) dava
            // "Player0" com caixa-alta de 20 px, traço de 5–6 px e 1134 px claros
            // contra 661 px de "JogadorBR" na referência. 23 Normal reproduz a
            // caixa-alta (~16,5 px) e a largura (~110 px p/ "JogadorBR"); sem fonte
            // semibold disponível (só LegacyRuntime), o peso normal é o mais
            // próximo do traço da referência. FitNameText usa o mesmo tamanho.
            // Nome começa 10 px depois do avatar (6+48+10=64) e para 72 px
            // antes da borda direita (zona de conexão): 174 px úteis, fixos
            // em qualquer proporção (FitNameText encolhe/trunca nome longo).
            // Frente 24: o nome sobe para a metade superior (y 26–58 dos
            // 60 do painel) e a linha de status HP/Fôlego ocupa y 4–26 na
            // mesma coluna de 174 px — painel, avatar e conexão não mudam.
            var nameRect = HudTheme.Rect(panel, "PlayerName",
                Vector2.zero, Vector2.one,
                new Vector2(64f, 26f), new Vector2(-72f, -2f));
            s_NameText = HudTheme.AddText(nameRect, "JogadorBR", 23,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);
            view.NameText = s_NameText;

            BuildStatusLine(panel);

            // Zona de conexão à direita: 4 barras de sinal sobre a latência em
            // ms real, recuada 12 px da borda direita do painel (conteúdo de
            // ~42 px de altura centrado nos 60 do painel, margens ≥8 px).
            var signalZone = HudTheme.RectAt(panel, "Connection",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(60f, 48f), new Vector2(-12f, 0f));
            s_Connection = signalZone;

            s_SignalBars = new Image[4];
            view.SignalBars = s_SignalBars;
            for (int i = 0; i < 4; i++)
            {
                var bar = HudTheme.RectAt(signalZone, "SignalBar" + i,
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 0f),
                    new Vector2(6f, 7f + i * 4f),
                    new Vector2(-18f + i * 10f, 3f));
                // Image sem sprite = retângulo sólido tingível. Nasce
                // APAGADA (mesma cor inativa do View), combinando com o
                // "-- ms" abaixo: sinal verde de nascença seria conexão
                // inventada antes da 1ª leitura de latência dele.
                s_SignalBars[i] = HudTheme.AddImage(bar, null,
                    new Color(1f, 1f, 1f, 0.22f));
            }

            var latencyRect = HudTheme.RectAt(signalZone, "Latency",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f),
                new Vector2(60f, 20f), new Vector2(0f, 0f));
            // "24 ms" na referência: tinta x288–323 (36 px), dígitos de 10 px de
            // altura e traço de ~2 px = fonte ~14 px normal. O anterior (16)
            // dava dígitos de 12 px na captura. 14 Normal reproduz os dois.
            s_LatencyText = HudTheme.AddText(latencyRect, "-- ms", 14,
                TextAnchor.UpperCenter, HudTheme.TextWhite);
            view.LatencyText = s_LatencyText;
        }

        // Linha de status (Frente 24): texto de 14 px (y 10–26) + fio de
        // stamina de 4 px (y 4–8), ambos na coluna do nome (x 64–238,
        // 174 px). Só leitura: nenhum raycast, nenhum botão/opção. O
        // preenchimento é um retângulo simples cuja âncora direita é a
        // fração de stamina — acompanha qualquer largura do painel
        // personalizado sem constante de largura para dessincronizar.
        //
        // SEM componente escritor aqui: o PlayerPanelView é o único dono
        // da linha (evento de HP/stamina no mesmo frame, borda do
        // EXAUSTO no LateUpdate, fallback sem alocação — ver o resumo da
        // classe). Nasce em "--"/fio vazio para nenhum valor inventado
        // aparecer antes da 1ª leitura dele, que localiza a linha pelos
        // nomes estáveis abaixo (contrato: não renomear/reparentar).
        private static void BuildStatusLine(RectTransform panel)
        {
            var statusRect = HudTheme.Rect(panel, "PlayerStatus",
                Vector2.zero, Vector2.one,
                new Vector2(64f, 10f), new Vector2(-72f, -34f));
            s_StatusText = HudTheme.AddText(statusRect,
                "HP --/-- · Fôlego --", 14,
                TextAnchor.MiddleLeft, HudTheme.TextWhite);

            var track = HudTheme.Rect(panel, "StaminaTrack",
                Vector2.zero, Vector2.one,
                new Vector2(64f, 4f), new Vector2(-72f, -52f));
            s_StaminaTrack = track;
            s_StaminaTrackImage = HudTheme.AddImage(track, null,
                new Color(1f, 1f, 1f, 0.18f));

            var fill = HudTheme.Rect(track, "StaminaFill",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            s_StaminaFill = fill;
            fill.anchorMax = new Vector2(0f, 1f); // nasce vazio: "--" até a 1ª leitura
            s_StaminaFillImage =
                HudTheme.AddImage(fill, null, HudTheme.Yellow);
        }

        private static void BuildGearButton(RectTransform parent, PlayerPanelView view)
        {
            // Engrenagem quadrada de 48×48 px de canvas ao lado do painel
            // (escolha documentada no resumo da classe: nunca cobre a munição
            // no topo-direito), 12 px à direita dele (x 348–396), centrada na
            // altura dele: topo a 302 + (60−48)/2 = 308 px. Área de toque de
            // 72×72 com a HitArea abaixo (correção de toque aprovada).
            float gearLeft = ColumnLeftPx + PanelWidthPx + GearGapPx;
            float gearTop = PanelTopPx + (PanelHeightPx - GearSizePx) / 2f;
            var gear = HudTheme.RectAt(parent, "SettingsGearButton",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(GearSizePx, GearSizePx),
                new Vector2(gearLeft, -gearTop));
            // Fundo: quadrado arredondado escuro translúcido (sprite próprio, sem
            // 9-slice — o RoundedPanel do HudTheme virava um disco nesta caixa de
            // 48 px, ver PlayerPanelIcons.GearButton), tingido com
            // GearButtonColor (alfa 0,60; a 0,38 do painel o quadrado sumia
            // sobre fundo claro na captura 3 — ver a constante).
            s_GearBackground = HudTheme.AddImage(gear,
                PlayerPanelIcons.GearButton, GearButtonColor,
                raycast: true);
            view.GearBackground = s_GearBackground;

            // Área de toque maior que o desenho (conforto no celular):
            // offsets ±12 ⇒ 72×72 sobre o visual de 48×48, sem mover nem
            // redimensionar o botão (layout salvo intacto). A HitArea fica
            // x 336–408 (encosta na borda do painel, que termina em 336,
            // sem sobrepor), y 296–368 a partir do topo (6 px abaixo do
            // bloco minimapa+contador, que termina em 290, e 4 px acima
            // do kill feed, que começa em 372).
            var hit = HudTheme.Rect(gear, "HitArea",
                Vector2.zero, Vector2.one, new Vector2(-12f, -12f), new Vector2(12f, 12f));
            s_GearHitArea = hit;
            s_GearHitImage = HudTheme.AddImage(hit, null, Color.clear,
                raycast: true);

            // Ícone sólido de 33 px (48 − 2×7,5; polimento 3 — o anel vazado de
            // 26 px da captura 3 ficou pequeno e apagado sobre fundo claro).
            // Branco puro em alfa 1, como os demais ícones do HUD; o contraste
            // vem do quadrado escuro atrás (GearButtonColor).
            var icon = HudTheme.Rect(gear, "GearIcon",
                Vector2.zero, Vector2.one, new Vector2(7.5f, 7.5f), new Vector2(-7.5f, -7.5f));
            s_GearIcon = icon;
            s_GearIconImage = HudTheme.AddImage(icon,
                PlayerPanelIcons.Gear, Color.white);

            var button = gear.gameObject.AddComponent<Button>();
            s_GearButton = button;
            button.targetGraphic = s_GearBackground;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ButtonColors();
            // Engrenagem abre a tela "Personalizar HUD" (Frente 7).
            button.onClick.AddListener(HudCustomizeScreen.Toggle);
        }

        private static ColorBlock ButtonColors()
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            return colors;
        }
    }
}
