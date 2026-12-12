using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Customize;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.HealthInventory
{
    /// <summary>
    /// Frente 1 da fase 3 — HP centralizado embaixo + inventário rápido
    /// reposicionado (referência ref-hud-ff.jpg, com o NOSSO visual: fundo
    /// escuro semitransparente calibrado, branco, borda fina discreta, sem
    /// neon e sem amarelo/preto do Free Fire). A lógica (vida real, consumo
    /// de itens, toque) fica em <see cref="HealthInventoryUpdater"/>; os
    /// ícones procedurais em <see cref="HealthInventoryIcons"/>.
    ///
    /// LAYOUT NOVO (px da referência 1672×941, área segura):
    /// - "BarraDeVida": CENTRALIZADA embaixo, como o "HP 200/200" da
    ///   referência — painel fino de 560×44 (33,5% da largura), margem
    ///   inferior 26, centro em x=836. Dentro, numa linha só: coração
    ///   vermelho, texto "HP atual/máx" REAL do template (100/100 — não os
    ///   200 da referência) e barra fina (9px) preenchendo o resto, verde/
    ///   amarelo/vermelho por faixa. Sem barra de escudo.
    ///   Em 16:9 ocupa x 556–1116, y(de cima) 871–915; centro (836, 893).
    /// - "InventarioRapido": logo ACIMA do HP, também centralizado — 3
    ///   slots de 72×58 com vãos de 10 (total 236×58), vão de 10 acima do
    ///   HP: kit médico, energético e granada, com quantidade no canto.
    ///   Toque (correção aprovada): cada slot ganha uma filha invisível
    ///   "HitArea" estendida só na VERTICAL — offsets (0,-7)/(0,+7) ⇒
    ///   altura de toque 72 (58+14), largura igual à do slot, sem invadir
    ///   os vãos de 10 entre slots nem mudar visual/posição/layout salvo.
    ///   Embaixo a HitArea desce até 73 px da base, ainda 3 px acima do
    ///   topo do HP (70 px, sem raycast).
    ///   ESCOLHA DOCUMENTADA (a coordenação pedia acima do HP ou à
    ///   esquerda): acima do HP mantém o conjunto de sobrevivência junto e
    ///   simétrico, sem brigar com joystick/mochila à esquerda nem com os
    ///   botões de ação à direita. O antigo 4º slot (SlotArma) SAIU: a
    ///   fileira de armas no topo direito (WeaponHud/FileiraArmas) assumiu
    ///   a troca/seleção da arma, sem duplicar função; voltar ao modo arma
    ///   é tocar num slot da fileira ou no medidor.
    ///   Em 16:9 ocupa x 718–954, y(de cima) 803–861; centros dos slots em
    ///   x 754/836/918, y 832.
    ///
    /// ÂNCORAS: span horizontal em fração da largura segura (HP
    /// 556–1116/1672, inventário 718–954/1672) com altura/margem fixas em
    /// px de referência — o conjunto fica centrado e proporcional em
    /// qualquer proporção. Conferido por cálculo: em 4:3 (canvas ~1448px)
    /// o HP mede ~485px (x ~482–967), longe do toque do joystick (centro
    /// x~186, raio 145 → até 331) e do agachar (centro a 304 do canto
    /// direito, raio ~56 → a partir de ~1088); em 20:9 (~1870px) o HP mede
    /// ~626px centrado, idem sem sobreposição (33,5% da largura, bem abaixo
    /// dos ~50% que encostariam no agachar em 4:3 — condição da Frente 4).
    /// Slots por span dentro do
    /// inventário (iguais entre si: 72×58 em 16:9, ~62×58 em 4:3).
    /// Pivôs (0,5/0) nos dois elementos, estáveis p/ personalização.
    ///
    /// PERSONALIZAÇÃO (ids estáveis p/ a Frente 6 catalogar):
    /// "HealthInventory/BarraDeVida" e "HealthInventory/InventarioRapido"
    /// (grupo), com slots "HealthInventory/InventarioRapido/SlotKitMedico",
    /// ".../SlotEnergetico" e ".../SlotGranada". O antigo ".../SlotArma"
    /// NÃO EXISTE mais (remover do catálogo). Filhos do HP: Coracao,
    /// VidaTexto, VidaTrilha/VidaPreenchimento, Borda. Filhos de cada slot:
    /// HitArea (invisível, só toque), Icone, Quantidade, Borda.
    ///
    /// FUNDO/BORDA (calibração em espaço Linear, m_ActiveColorSpace: 1,
    /// herdada da fase 2): o alfa nominal rende bem menos que o visual.
    /// <see cref="PanelBackground"/> α0,90 mantém translucidez visível sem
    /// o cenário atravessar; <see cref="BorderColor"/> branco α0,08 com
    /// traço fino reproduz a borda discreta da referência. WeaponHud reusa
    /// os dois para o conjunto arma/munição ter a mesma identidade.
    /// </summary>
    [HudModule(60)]
    public sealed class HealthInventoryModule : IHudModule
    {
        // Fundo escuro translúcido calibrado em Linear (ver doc da classe).
        internal static readonly Color PanelBackground = new Color(0.13f, 0.16f, 0.21f, 0.90f);

        // Borda fina discreta calibrada (ver doc da classe).
        internal static readonly Color BorderColor = new Color(1f, 1f, 1f, 0.08f);

        // Largura de referência do Canvas (1672×941): as bordas horizontais
        // abaixo viram frações dela e são aplicadas como span de âncoras
        // sobre a área segura (ver doc da classe).
        private const float ReferenceWidth = 1672f;

        // HP centralizado embaixo (px da referência): 560×44, centro x=836.
        private const float HealthLeftX = 556f;
        private const float HealthRightX = 1116f; // 560px = 33,5% da largura
        private const float HealthHeight = 44f;
        private const float HealthBottomMargin = 26f;

        // Inventário rápido acima do HP (px da referência): 3 slots de
        // 72×58, vãos de 10, total 236, centro x=836.
        private const float InventoryLeftX = 718f;
        private const float InventoryRightX = 954f;
        private const float InventoryBottomMargin = 80f; // 10 acima do HP (topo em 70)
        private const float SlotWidth = 72f;             // na referência; escala com o inventário
        private const float SlotHeight = 58f;
        private const float SlotGap = 10f;               // na referência; escala com o inventário

        // Cópia viva (contrato IHudModule: Build repetido deixa UMA
        // cópia, sem alocar na repetição). Sem esta guarda cada Build
        // empilhava outro HP/inventário com OUTRO updater — quantidades
        // e cooldown divergentes entre cópias e slot fantasma tocável
        // atrás/ao lado do vivo consumindo da cópia errada. Estado em
        // estáticos porque a instância do módulo é descartada após o
        // Build; referência destruída volta a ser "null" do Unity e
        // libera a reconstrução. Partes cacheadas p/ validar integridade
        // sem busca: BarraDeVida, InventarioRapido, slots E todos os
        // filhos criados (Coracao, VidaTexto, VidaTrilha/
        // VidaPreenchimento, HitArea, Icone, Quantidade, Bordas) —
        // sem os filhos, um VidaTexto/VidaPreenchimento destruído ou
        // desativado por fora deixava o HP em branco p/ sempre e uma
        // HitArea morta encolhia o toque, sem nenhum rebuild enxergar:
        // a cópia lia "completa" e o retorno antecipado eternizava o
        // estrago. Idem os Graphics exatos (destruído = incompleta;
        // desativado é religado no reuso) e o subconjunto de raycast
        // (fundo + HitArea de cada slot: os dois desligados = slot
        // intocável p/ sempre, mesmo com tap/updater vivos).
        private static RectTransform s_BuiltRoot;
        private static HealthInventoryUpdater s_BuiltUpdater;
        private static RectTransform[] s_BuiltParts;
        private static Graphic[] s_BuiltGraphics;
        private static Graphic[] s_BuiltRaycastGraphics;
        private static QuickSlotTap[] s_BuiltTaps;
        // Build reentrante (OnDestroy de fantasma, ouvinte do Init):
        // vira pedido pendente em vez de enxergar a cópia em construção
        // como fantasma e destruí-la; teto de passadas p/ OnDestroy que
        // reconstrói sem parar não prender o Build.
        private static bool s_BuildInProgress;
        private static RectTransform s_PendingRoot;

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
            if (root == null) return;
            // Root dentro da própria cópia: reconstruir destruiria o
            // root do chamador; a cópia já está viva acima dele.
            if (s_BuiltRoot != null && root.IsChildOf(s_BuiltRoot))
                return;

            // Fantasmas diretos sob o root (cópia de Build anterior sem
            // guarda, parcial de Build que lançou no meio): saem antes
            // de reusar/construir, senão o slot fantasma continua
            // tocável disputando o toque com o vivo. Só filhos diretos
            // — é onde o Build pendura a cópia — e sem alocação.
            // SEM exigir o updater: a casca que sobra quando a exceção
            // cai dentro do HudTheme.Rect (GO já criado/pendurado,
            // moduleRoot ainda null p/ o catch destruir) ou quando o
            // updater do fantasma foi destruído sozinho não tem o
            // componente — exigir ele eternizava a casca, que ainda
            // sombreia a cópia viva p/ busca por nome (personalização
            // acha a casca primeiro) e, com gráficos, bloqueia o
            // raycast dos slots vivos. Único homônimo poupado: o que
            // CONTÉM a cópia viva (wrapper da personalização) —
            // destruí-lo mataria a cópia e resetaria o estoque.
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (child == s_BuiltRoot || child.name != "HealthInventory")
                    continue;
                if (s_BuiltRoot != null && s_BuiltRoot.IsChildOf(child))
                    continue;
                Object.DestroyImmediate(child.gameObject);
            }

            if (IsBuiltCopyComplete())
            {
                // Íntegra: reusa (quantidades, cooldown e gesto em curso
                // sobrevivem ao rebuild). Sob outro root, MOVE a
                // subárvore em vez de recriar — recriar zerava o estoque
                // gasto de volta ao inicial a cada troca de canvas.
                if (!s_BuiltRoot.IsChildOf(root))
                {
                    s_BuiltRoot.SetParent(root, false);
                    // SetParent dispara OnDisable/OnEnable síncrono:
                    // se um ouvinte destruiu a cópia no meio, as
                    // âncoras abaixo lançariam — a revalidação no fim
                    // do reparo cai no rebuild.
                    if (s_BuiltRoot != null)
                    {
                        s_BuiltRoot.anchorMin = Vector2.zero;
                        s_BuiltRoot.anchorMax = Vector2.one;
                        s_BuiltRoot.offsetMin = Vector2.zero;
                        s_BuiltRoot.offsetMax = Vector2.zero;
                    }
                }
                // Repara desativação externa da cópia/partes (filhos
                // incluídos)/updater/taps e Graphic desativado ou sem
                // raycast: sem isto o retorno antecipado eternizava HP
                // congelado/em branco e slots mortos/intocáveis. O root
                // do chamador não é religado (mostrar/esconder o HUD é
                // dele), nem os intermediários entre root e cópia
                // (wrapper da personalização decide a própria
                // visibilidade; a cópia direta do Build não tem
                // intermediário). Null do Unity conferido item a item:
                // o OnEnable de um SetActive pode destruir parte/
                // gráfico seguinte, e tocar objeto morto lançaria
                // abortando o Build no meio do reparo.
                if (s_BuiltRoot != null && !s_BuiltRoot.gameObject.activeSelf)
                    s_BuiltRoot.gameObject.SetActive(true);
                for (int i = 0; i < s_BuiltParts.Length; i++)
                {
                    RectTransform part = s_BuiltParts[i];
                    if (part != null && !part.gameObject.activeSelf)
                        part.gameObject.SetActive(true);
                }
                for (int i = 0; i < s_BuiltGraphics.Length; i++)
                {
                    Graphic graphic = s_BuiltGraphics[i];
                    if (graphic != null && !graphic.enabled)
                        graphic.enabled = true;
                }
                for (int i = 0; i < s_BuiltRaycastGraphics.Length; i++)
                {
                    Graphic graphic = s_BuiltRaycastGraphics[i];
                    if (graphic != null && !graphic.raycastTarget)
                        graphic.raycastTarget = true;
                }
                if (s_BuiltUpdater != null && !s_BuiltUpdater.enabled)
                    s_BuiltUpdater.enabled = true;
                for (int i = 0; i < s_BuiltTaps.Length; i++)
                {
                    QuickSlotTap tap = s_BuiltTaps[i];
                    if (tap != null && !tap.enabled)
                        tap.enabled = true;
                }
                // Revalida depois do reparo: OnEnable/OnDisable
                // síncrono do religar pode ter derrubado parte/filho/
                // gráfico da cópia — incompleta cai no rebuild abaixo
                // em vez de ser segurada como pronta p/ sempre.
                if (IsBuiltCopyComplete())
                    return;
            }

            // Parcial/morta: destrói síncrono antes de construir a nova
            // (Destroy adiado deixaria duas cópias vivas por um frame).
            if (s_BuiltRoot != null)
                Object.DestroyImmediate(s_BuiltRoot.gameObject);
            s_BuiltRoot = null;
            s_BuiltUpdater = null;
            s_BuiltParts = null;
            s_BuiltGraphics = null;
            s_BuiltRaycastGraphics = null;
            s_BuiltTaps = null;

            // Construção transacional: a cópia nasce INATIVA e só ativa
            // depois do Init e do registro no cache. Sem isto, exceção
            // no meio (sprite/fonte do HudTheme, Init, alocação) deixava
            // o parcial vivo e TOCÁVEL até o retry — slot já montado
            // consumia kit/energético de verdade (updater sem Init tem
            // quantidades iniciais e HandleSlotTapped é null-safe) e o
            // retry criava estoque cheio de novo; updater parcial ainda
            // zerava o FireHeld no Update. A limpeza do bootstrap só
            // cobre filho novo direto da raiz/canvas: parcial
            // reparentado por ouvinte síncrono (wrapper da
            // personalização) ou Build direto escapava dela. Inativa,
            // a cópia em construção não desenha, não recebe raycast e
            // não roda Update; se algo lançar, o catch destrói o
            // parcial na hora, onde quer que ele esteja pendurado, e
            // re-lança (quarentena/log do bootstrap intactos).
            RectTransform moduleRoot = null;
            try
            {
                moduleRoot = HudTheme.Rect(root, "HealthInventory",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                moduleRoot.gameObject.SetActive(false);
                var updater = moduleRoot.gameObject.AddComponent<HealthInventoryUpdater>();

                // Coleta p/ o cache de integridade (ver s_BuiltParts): só
                // aloca na construção; o reuso confere os arrays prontos.
                var parts = new List<RectTransform>();
                var graphics = new List<Graphic>();
                var raycastGraphics = new List<Graphic>();
                BuildHealthBar(moduleRoot, parts, graphics,
                    out Text healthText, out Image healthFill);
                BuildInventory(moduleRoot, updater, parts, graphics,
                    raycastGraphics,
                    out Image[] slotBorders, out Image[] slotIcons,
                    out Text[] slotQuantities, out QuickSlotTap[] slotTaps);

                updater.Init(healthText, healthFill, slotBorders, slotIcons, slotQuantities);

                // Registra só no fim: se algo acima lançar, nada fica
                // marcado como construído e o catch abaixo destrói o
                // parcial antes do retry reconstruir limpo. Null de
                // nascimento (AddImage/AddText recusando) fica FORA do
                // cache: dentro, a cópia leria incompleta p/ sempre e
                // cada Build destruiria/recriaria o inventário, zerando
                // as quantidades a cada troca de root.
                parts.RemoveAll(part => part == null);
                graphics.RemoveAll(graphic => graphic == null);
                raycastGraphics.RemoveAll(graphic => graphic == null);
                s_BuiltParts = parts.ToArray();
                s_BuiltGraphics = graphics.ToArray();
                s_BuiltRaycastGraphics = raycastGraphics.ToArray();
                s_BuiltTaps = slotTaps;
                s_BuiltUpdater = updater;
                s_BuiltRoot = moduleRoot;

                // Ativa por último, já íntegra e registrada: se o
                // SetActive lançar (ouvinte de OnEnable), o catch
                // destrói esta cópia recém-nascida (quantidades ainda
                // iniciais, nada se perde) e o retry reconstrói.
                moduleRoot.gameObject.SetActive(true);
            }
            catch
            {
                // Limpa o cache sem condição: neste ponto ele só pode
                // estar vazio ou apontar p/ esta construção (a cópia
                // anterior foi limpa acima e Build reentrante só vira
                // pendente) — inclusive registro pela metade (ToArray
                // lançando entre atribuições). Desativar antes de
                // destruir: se o DestroyImmediate falhar no meio, o
                // resíduo ao menos fica inoperável, não tocável. Falha
                // da própria limpeza não mascara a exceção original.
                s_BuiltRoot = null;
                s_BuiltUpdater = null;
                s_BuiltParts = null;
                s_BuiltGraphics = null;
                s_BuiltRaycastGraphics = null;
                s_BuiltTaps = null;
                if (moduleRoot != null)
                {
                    // Desativar e destruir em try separados: juntos, um
                    // SetActive(false) que lançasse (ouvinte síncrono)
                    // pulava o DestroyImmediate e a casca parcial
                    // ficava viva/tocável fora do cache.
                    try { moduleRoot.gameObject.SetActive(false); }
                    catch { /* idem */ }
                    try { Object.DestroyImmediate(moduleRoot.gameObject); }
                    catch { /* exceção original re-lançada abaixo */ }
                }
                throw;
            }
        }

        // Completa = updater, partes (filhos incluídos), gráficos e
        // taps vivos dentro da cópia. Só comparações de referência
        // (null do Unity cobre destruído): Build repetido não aloca
        // nem busca na cena.
        private static bool IsBuiltCopyComplete()
        {
            if (s_BuiltRoot == null || s_BuiltUpdater == null
                || s_BuiltParts == null || s_BuiltGraphics == null
                || s_BuiltRaycastGraphics == null || s_BuiltTaps == null)
                return false;
            if (!s_BuiltUpdater.transform.IsChildOf(s_BuiltRoot))
                return false;
            for (int i = 0; i < s_BuiltParts.Length; i++)
                if (s_BuiltParts[i] == null
                    || !s_BuiltParts[i].IsChildOf(s_BuiltRoot))
                    return false;
            for (int i = 0; i < s_BuiltGraphics.Length; i++)
                if (s_BuiltGraphics[i] == null
                    || !s_BuiltGraphics[i].transform.IsChildOf(s_BuiltRoot))
                    return false;
            for (int i = 0; i < s_BuiltRaycastGraphics.Length; i++)
                if (s_BuiltRaycastGraphics[i] == null
                    || !s_BuiltRaycastGraphics[i].transform
                        .IsChildOf(s_BuiltRoot))
                    return false;
            for (int i = 0; i < s_BuiltTaps.Length; i++)
                if (s_BuiltTaps[i] == null
                    || !s_BuiltTaps[i].transform.IsChildOf(s_BuiltRoot))
                    return false;
            return true;
        }

        // ------------------------------------------------------------------ HP centralizado

        private static void BuildHealthBar(RectTransform parent,
            List<RectTransform> parts, List<Graphic> graphics,
            out Text healthText, out Image healthFill)
        {
            // Span de âncoras centrado (556–1116/1672 da largura segura);
            // altura/margem fixas em px de referência. Pivô (0,5/0).
            var panel = HudTheme.Rect(parent, "BarraDeVida",
                new Vector2(HealthLeftX / ReferenceWidth, 0f),
                new Vector2(HealthRightX / ReferenceWidth, 0f),
                new Vector2(0f, HealthBottomMargin),
                new Vector2(0f, HealthBottomMargin + HealthHeight));
            panel.pivot = new Vector2(0.5f, 0f);
            panel.offsetMin = new Vector2(0f, HealthBottomMargin);
            panel.offsetMax = new Vector2(0f, HealthBottomMargin + HealthHeight);
            parts.Add(panel);
            graphics.Add(AddSlicedImage(panel, HealthInventoryIcons.Panel,
                PanelBackground, raycast: false));

            // Coração vermelho, à esquerda da linha única.
            var heart = HudTheme.RectAt(panel, "Coracao",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(24f, 24f), new Vector2(14f, 0f));
            parts.Add(heart);
            graphics.Add(AddPlainImage(heart, HealthInventoryIcons.Heart,
                Color.white));

            // Texto "HP atual/máx" real (100/100 no template), como o
            // "HP 200/200" da referência mas com os valores verdadeiros.
            var textRect = HudTheme.RectAt(panel, "VidaTexto",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(124f, 26f), new Vector2(46f, 0f));
            parts.Add(textRect);
            healthText = HudTheme.AddText(textRect, "HP 100/100", 17,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);
            graphics.Add(healthText);

            // Barra fina ao lado do texto, preenchendo o resto do painel:
            // trilha escura + preenchimento colorido por faixa de vida
            // (verde/amarelo/vermelho, no updater). O Filled horizontal
            // revela a fração proporcional sem deformar os cantos.
            var track = HudTheme.Rect(panel, "VidaTrilha",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(178f, -4.5f), new Vector2(-16f, 4.5f));
            parts.Add(track);
            graphics.Add(AddPlainImage(track,
                HealthInventoryIcons.BarRoundedRect,
                new Color(0f, 0f, 0f, 0.40f)));

            var fillRect = HudTheme.Rect(track, "VidaPreenchimento",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            parts.Add(fillRect);
            healthFill = AddPlainImage(fillRect, HealthInventoryIcons.BarRoundedRect, HudTheme.Green);
            graphics.Add(healthFill);
            healthFill.type = Image.Type.Filled;
            healthFill.fillMethod = Image.FillMethod.Horizontal;
            healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            healthFill.fillAmount = 1f;

            // Borda fina discreta por cima de tudo (não bloqueia toque/câmera).
            var border = HudTheme.Rect(panel, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            parts.Add(border);
            graphics.Add(AddSlicedImage(border,
                HealthInventoryIcons.BorderThin, BorderColor, raycast: false));
        }

        // ------------------------------------------------------------------ inventário rápido (acima do HP)

        private static void BuildInventory(RectTransform parent, HealthInventoryUpdater updater,
            List<RectTransform> parts, List<Graphic> graphics,
            List<Graphic> raycastGraphics,
            out Image[] slotBorders, out Image[] slotIcons, out Text[] slotQuantities,
            out QuickSlotTap[] slotTaps)
        {
            string[] names = { "SlotKitMedico", "SlotEnergetico", "SlotGranada" };
            Sprite[] icons =
            {
                HealthInventoryIcons.Medkit,
                HealthInventoryIcons.EnergyDrink,
                HealthInventoryIcons.Grenade
            };
            Vector2[] iconSizes =
            {
                new Vector2(40f, 40f),
                new Vector2(38f, 40f),
                new Vector2(38f, 40f)
            };

            // Teto nos arrays visuais daqui: se o VisualSlotCount do
            // updater divergir deles, indexar names/icons/iconSizes
            // lançaria IndexOutOfRange no Build — o catch transacional
            // destruiria a cópia e relançaria em TODO Build, e o
            // HP/inventário nunca mais nasceria. Clampado, monta os
            // slots que têm visual e o Init do updater já tolera
            // arrays mais curtos que o VisualSlotCount dele.
            int count = Mathf.Min(HealthInventoryUpdater.VisualSlotCount,
                Mathf.Min(names.Length,
                    Mathf.Min(icons.Length, iconSizes.Length))); // 3: kit/energético/granada
            float totalWidth = count * SlotWidth + (count - 1) * SlotGap; // 236px na referência

            // Span de âncoras centrado (718–954/1672 da largura segura),
            // logo acima do HP. Pivô (0,5/0).
            var container = HudTheme.Rect(parent, "InventarioRapido",
                new Vector2(InventoryLeftX / ReferenceWidth, 0f),
                new Vector2(InventoryRightX / ReferenceWidth, 0f),
                new Vector2(0f, InventoryBottomMargin),
                new Vector2(0f, InventoryBottomMargin + SlotHeight));
            container.pivot = new Vector2(0.5f, 0f);
            container.offsetMin = new Vector2(0f, InventoryBottomMargin);
            container.offsetMax = new Vector2(0f, InventoryBottomMargin + SlotHeight);
            parts.Add(container);

            slotBorders = new Image[count];
            slotIcons = new Image[count];
            slotQuantities = new Text[count];
            slotTaps = new QuickSlotTap[count];

            for (int i = 0; i < count; i++)
            {
                // Span dentro do inventário: slots iguais entre si e vãos
                // proporcionais em qualquer proporção.
                float x = i * (SlotWidth + SlotGap);
                var slot = HudTheme.Rect(container, names[i],
                    new Vector2(x / totalWidth, 0f),
                    new Vector2((x + SlotWidth) / totalWidth, 1f),
                    Vector2.zero, Vector2.zero);
                slot.pivot = new Vector2(0.5f, 0.5f);
                slot.offsetMin = Vector2.zero;
                slot.offsetMax = Vector2.zero;
                parts.Add(slot);

                // Fundo escuro translúcido arredondado (calibrado, ver doc
                // da classe); visual do slot (72×58px na referência) e
                // parte da área de toque (ver HitArea abaixo).
                Image slotBackground = AddSlicedImage(slot,
                    HealthInventoryIcons.Panel, PanelBackground, raycast: true);
                graphics.Add(slotBackground);
                raycastGraphics.Add(slotBackground);
                // Toque no PointerDown (ver QuickSlotTap abaixo), NÃO em
                // Button.onClick: o onClick só dispara ao SOLTAR o dedo
                // sobre o slot, atrasando cura/+50 de stamina/quantidade/HP
                // até o fim do toque (e cancelando se o dedo deslizar para
                // fora). Sem Button também não há clique de soltar para
                // duplicar o consumo junto com o PointerDown.
                var tap = slot.gameObject.AddComponent<QuickSlotTap>();
                tap.Init(updater, i);
                slotTaps[i] = tap;

                // HitArea invisível (correção de toque aprovada): estende o
                // toque só na vertical — offsets (0,-7)/(0,+7) ⇒ altura
                // 72 (58+14) na referência, largura igual à do slot (sem
                // estender na horizontal: os vãos de 10 entre slots ficam
                // livres e nenhum slot rouba toque do vizinho). Zero
                // mudança visual/posição: é filha do slot, então acompanha
                // mover/redimensionar da personalização, e o toque nela
                // sobe para o QuickSlotTap do slot pai.
                var hit = HudTheme.Rect(slot, "HitArea",
                    Vector2.zero, Vector2.one, new Vector2(0f, -7f), new Vector2(0f, 7f));
                parts.Add(hit);
                Image hitImage = HudTheme.AddImage(hit, null, Color.clear,
                    raycast: true);
                graphics.Add(hitImage);
                raycastGraphics.Add(hitImage);

                // Ícone centralizado e levemente acima do centro (a
                // quantidade ocupa o canto inferior direito).
                var iconRect = HudTheme.RectAt(slot, "Icone",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    iconSizes[i], new Vector2(0f, 4f));
                parts.Add(iconRect);
                slotIcons[i] = AddPlainImage(iconRect, icons[i], Color.white);
                graphics.Add(slotIcons[i]);

                // Quantidade no canto inferior direito.
                var qtyRect = HudTheme.Rect(slot, "Quantidade",
                    new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-38f, 4f), new Vector2(-8f, 24f));
                parts.Add(qtyRect);
                slotQuantities[i] = HudTheme.AddText(qtyRect, "0", 16,
                    TextAnchor.LowerRight, HudTheme.TextWhite, FontStyle.Normal);
                graphics.Add(slotQuantities[i]);

                // Borda (fina discreta; amarela fina quando selecionado — ver updater).
                var borderRect = HudTheme.Rect(slot, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                parts.Add(borderRect);
                slotBorders[i] = AddSlicedImage(borderRect,
                    HealthInventoryIcons.BorderThin, BorderColor, raycast: false);
                graphics.Add(slotBorders[i]);
            }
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

    /// <summary>
    /// Toque de um slot rápido, disparado no PointerDown (encostar o dedo),
    /// sem esperar soltar: <see cref="HealthInventoryUpdater.HandleSlotTapped"/>
    /// consome na hora (kit cura, energético +50 de stamina, granada só
    /// seleciona) e já atualiza quantidade/seleção/HP no mesmo toque, sem
    /// atraso de poll nem de soltar o dedo.
    ///
    /// Anti-duplicidade: só o PRIMEIRO dedo sobre o slot dispara; um segundo
    /// dedo (ou bounce) com algum dedo ainda apoiado é ignorado, e é preciso
    /// levantar todos para tocar de novo. A trava é do CONJUNTO de slots
    /// (dono estático do gesto, janela = cooldown do updater): segundo
    /// dedo em OUTRO slot logo após o primeiro também não dispara — sem
    /// isso, dois dedos simultâneos
    /// (ou bounce entre slots vizinhos) consumiam kit E energético de uma
    /// vez e trocavam a seleção no meio do gesto, pois o cooldown do
    /// updater é por slot. A janela só SOBREVIVE a consumo válido
    /// (quantidade caiu no toque): toque barrado (vida/stamina cheia,
    /// sem item, em cooldown do próprio item) e granada (só seleciona)
    /// selecionam/bloqueiam o tiro sem consumir e liberam o conjunto
    /// já no fim do toque — sem isso, um kit barrado com o dedo ainda
    /// apoiado engolia o energético do segundo dedo por 0,8s, um
    /// cooldown armado sem consumo nenhum. Uso sequencial intencional
    /// continua livre: levantou (ou passou o cooldown), o próximo
    /// toque dispara. É a primeira
    /// trava — a segunda é o cooldown de 0,8s do updater após cada
    /// consumo. Sem Button/onClick, não existe um segundo disparo ao
    /// soltar.
    ///
    /// Guardas (mesmo predicado do AimButton/ActionButtonsStateGuard, em
    /// <see cref="CanUseNow"/>): menu/pause
    /// (GameManager.IsGameplayInputAllowed falso), personalização aberta
    /// (arrastar o slot para mover NÃO pode consumir item), mochila aberta
    /// (toque fora do painel não gasta item), HUD inoperável por
    /// CanvasGroup ancestral (interactable desligado NÃO bloqueia a
    /// entrega do PointerDown — só Selectable respeita; sem a checagem,
    /// toque em HUD escondido atrás de outra tela consumia) e jogador
    /// local morto ou ausente (sem jogador, eliminado ou HP zerado — o
    /// consumo já era barrado no updater, mas o toque ainda selecionava
    /// o slot, zerava o tiro e disparava o evento atrás da tela de
    /// morte) ignoram o toque sem rastrear o dedo — segurar através do
    /// fechamento/respawn não dispara, exige toque novo. Componente
    /// desativado/hierarquia inativa também ignora: o EventSystem
    /// entrega PointerDown a Behaviour desativado.
    ///
    /// Pointer fantasma (PointerUp perdido): além do recapture de mesmo
    /// id e do watchdog do Update, o rastreio guarda a
    /// HudLocalPlayer.Generation do toque — morte+respawn inteiros
    /// entre dois frames leem "vivo" de novo no CanUseNow, mas a
    /// geração divergiu e o dedo velho é esquecido (no Update e já no
    /// PointerDown seguinte, que é toque novo e consome normal, em vez
    /// de ser engolido como "segundo dedo" do fantasma). Segundo plano
    /// (focus/pause) e troca de cena (sceneLoaded/Unloaded, padrão do
    /// ActionButton) também esquecem: o PointerUp de dedo abaixado
    /// nunca chega nesses caminhos e o HUD pode seguir interativo.
    /// </summary>
    internal sealed class QuickSlotTap : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler
    {
        private HealthInventoryUpdater m_Updater;
        private int m_Slot;
        // Rastreio em array fixo pré-alocado (sem List: nada aloca nem
        // cresce no toque/Update — regime estacionário com zero GC).
        // 16 ids >> dedos que cabem num slot de 72px (+mouse/caneta);
        // id além da capacidade não é rastreado, mas também não consome
        // (wasIdle já é falso) e o PointerUp dele é inerte.
        private readonly int[] m_ActivePointers = new int[16];
        private int m_ActivePointerCount;
        // Geração do jogador local (HudLocalPlayer.Generation) quando o
        // rastreio começou: avança em morte, respawn, despawn e troca de
        // identidade/sessão — inclusive num ciclo morte+respawn inteiro
        // entre dois Updates, que o CanUseNow sozinho não enxergaria (no
        // frame seguinte o jogador já lê vivo e o pointerId fantasma
        // bloquearia todo toque de outro id). Divergiu com dedo
        // rastreado: esquece os dedos, exige toque novo (ver doc).
        private bool m_HasTrackedGeneration;
        private int m_TrackedGeneration;

        // Dono do gesto entre TODOS os slots (ver doc da classe): quem
        // disparou por último. A trava vale pela janela do cooldown do
        // updater, não pela duração do apoio: uso é instantâneo no
        // Down, então dedo esquecido apoiado (ou PointerUp perdido —
        // fantasma) não pode bloquear os outros slots para sempre;
        // passado o cooldown, toque em outro slot é uso sequencial
        // intencional e assume a trava. Liberada também quando o
        // rastreio do dono zera (Up, guarda, disable, foco, cena) ou
        // ele é destruído (null do Unity conta como livre).
        private static QuickSlotTap s_GestureOwner;
        private static double s_GestureOwnerUntil;

        // Cache compartilhado das mochilas (sem fachada estática):
        // TODAS, não só a primeira — cópia duplicada da mochila aberta
        // ao lado da fechada cacheada deixava o toque consumir atrás
        // do painel. No PointerDown (decisão de consumir, ritmo do
        // dedo) a busca é forçada se nenhuma cacheada está aberta;
        // no watchdog do Update vale o cache + throttle de 0,5s.
        private static BackpackController[] s_Backpacks;
        private static float s_NextBackpackSearchAt;

        internal void Init(HealthInventoryUpdater updater, int slot)
        {
            // Re-Init idêntico é no-op (não derruba gesto em curso);
            // remapear updater/slot com dedo apoiado esquece o gesto —
            // o Up do dedo velho não pode limpar rastreio do slot novo
            // nem o gesto antigo seguir dono da trava do conjunto.
            if (m_Updater == updater && m_Slot == slot)
                return;
            ForgetPointers();
            m_Updater = updater;
            m_Slot = slot;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Item rápido só com o botão esquerdo (toque = Left, mesmo
            // padrão do ActionButton/CameraDragArea): direito/meio sobre
            // o slot (mirar/girar no editor) não consome nem é rastreado
            // (e o PointerUp dele é filtrado lá também — ver OnPointerUp).
            // ANTES de qualquer limpeza: o mouse usa o MESMO pointerId
            // (-1) p/ todos os botões, então um Down direito não pode
            // descartar o rastreio do esquerdo ainda abaixado.
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            // Desativado/hierarquia inativa ou sem updater: o
            // EventSystem entrega PointerDown a Behaviour desativado e
            // toque ali não pode consumir. Dedo velho improvável é
            // esquecido junto (o OnDisable já esqueceu; isto é a rede),
            // p/ não bloquear o primeiro toque após reativar.
            if (!isActiveAndEnabled || m_Updater == null)
            {
                ForgetPointers();
                return;
            }
            // Morte+respawn (ou troca de identidade/sessão) desde que o
            // rastreio começou: os dedos rastreados são da vida
            // anterior — PointerUp deles pode nunca chegar e, sem
            // esquecer aqui, este toque novo (outro id) seria engolido
            // como segundo dedo do fantasma e não consumiria. Dedo que
            // só CONTINUA abaixado através do respawn não gera
            // PointerDown novo, então nada dispara por ele.
            if (m_ActivePointerCount > 0 && m_HasTrackedGeneration
                && HudLocalPlayer.Generation != m_TrackedGeneration)
                ForgetPointers();
            // PointerDown repetido com o mesmo pointerId não acontece com
            // o dedo ainda abaixado (um Down por toque): se o id já está
            // rastreado, o PointerUp anterior se perdeu (cancelamento do
            // sistema, EventSystem recriado) ou o id foi reusado por um
            // toque novo (mouse é sempre -1). Descartar o rastreio velho e
            // tratar como o toque novo que ele é — sem isto, esse id nunca
            // mais usava o slot. Mesmo padrão do AimButton, inclusive a
            // ordem: descartar ANTES da guarda, para um toque barrado
            // (morto/menu/mochila) também limpar o fantasma em vez de
            // deixá-lo bloqueando o próximo toque válido. Se outros
            // dedos seguem rastreados, wasIdle continua falso e nada
            // consome (primeiro dedo manda, como antes).
            RemovePointer(eventData.pointerId);
            if (!CanUseNow(forceBackpackRefresh: true))
            {
                // Toque barrado encerra o gesto em curso já neste
                // evento (dedos esquecidos), sem esperar o watchdog do
                // Update: menu/morte/mochila/personalização/HUD
                // inoperável não deixam fantasma p/ depois do
                // fechamento/respawn. Segurar através dele não dispara
                // (sem PointerDown novo), exige toque novo.
                ForgetPointers();
                return;
            }
            // Mesmo pointerId rastreado no slot dono: um dedo não gera
            // dois Down, então o Up dele se perdeu — esquece o gesto
            // fantasma do dono já, senão ele bloquearia este toque
            // válido (mouse é sempre -1: clique no kit, Up perdido,
            // clique no energético).
            if (s_GestureOwner != null && s_GestureOwner != this
                && s_GestureOwner.TracksPointer(eventData.pointerId))
                s_GestureOwner.ForgetPointers();
            // Outro slot dentro da janela do gesto: este toque não
            // consome, não seleciona e nem é rastreado — segurar
            // através do fim da janela não dispara (sem PointerDown
            // novo), exige toque novo.
            if (s_GestureOwner != null && s_GestureOwner != this
                && Time.unscaledTimeAsDouble < s_GestureOwnerUntil)
                return;
            bool wasIdle = m_ActivePointerCount == 0;
            if (wasIdle)
            {
                // Baseline da geração deste rastreio (morte/respawn no
                // meio dele esquece os dedos — ver campo/doc).
                m_TrackedGeneration = HudLocalPlayer.Generation;
                m_HasTrackedGeneration = true;
                // Trava do conjunto PROVISÓRIA, armada antes do uso:
                // HandleSlotTapped dispara eventos síncronos
                // (ModifyStat, ItemSlotTapped) e um ouvinte reentrante
                // tocando outro slot no meio consumiria o segundo item
                // junto. Se o toque não consumir, ela cai no finally
                // abaixo (ver doc da classe).
                s_GestureOwner = this;
                s_GestureOwnerUntil = Time.unscaledTimeAsDouble
                    + HealthInventoryUpdater.ConsumableCooldownSeconds;
            }
            if (m_ActivePointerCount < m_ActivePointers.Length)
                m_ActivePointers[m_ActivePointerCount++] = eventData.pointerId;

            // Só a transição ocioso→pressionado usa o item: segundo dedo
            // apoiado no mesmo slot não consome de novo.
            if (!wasIdle)
                return;
            // Updater/slot capturados: o finally compara a quantidade
            // do MESMO par que consumiu — ouvinte síncrono do uso que
            // remapeie este tap via Init (outro updater/slot, ou null)
            // não pode trocar a comparação nem virar NRE no finally
            // mascarando a exceção original do uso.
            HealthInventoryUpdater updater = m_Updater;
            int slot = m_Slot;
            int quantityBefore = updater.GetQuantity(slot);
            try
            {
                updater.HandleSlotTapped(slot);
            }
            finally
            {
                // Cooldown do conjunto só após consumo VÁLIDO
                // (quantidade caiu): toque barrado/granada selecionou
                // sem consumir, então libera já — o segundo dedo em
                // outro slot, com este ainda apoiado, dispara normal
                // em vez de ser engolido por 0,8s. Consumiu: a janela
                // fica (restaurada se um toque reentrante no mesmo
                // slot, sem consumo próprio, a derrubou no finally
                // dele; dedo levantado no meio do evento não restaura
                // — levantar libera, como sempre). Dono trocado por
                // outro slot no meio do evento nunca é roubado nem
                // limpo aqui. finally cobre exceção do uso: sem
                // consumo confirmado, nada fica armado.
                if (updater.GetQuantity(slot) < quantityBefore)
                {
                    if (s_GestureOwner == null && m_ActivePointerCount > 0)
                        s_GestureOwner = this;
                }
                else if (s_GestureOwner == this)
                {
                    s_GestureOwner = null;
                }
            }
        }

        /// <summary>
        /// Único predicado de "pode usar item rápido agora", mesma
        /// semântica do AimButton.CanAimNow /
        /// ActionButtonsStateGuard.LocalPlayerDeadOrAbsent para as
        /// guardas nunca divergirem entre botões: gameplay liberado
        /// (sem menu), sem personalização, sem mochila, HUD operável
        /// (CanvasGroup ancestral — interactable desligado não bloqueia
        /// a entrega do PointerDown, então sem isto toque em HUD
        /// escondido/inoperável consumia se as demais guardas
        /// passassem) e jogador local presente e vivo. "Sem jogador"
        /// cobre menu/late-join/despawn; IsActive falso cobre
        /// eliminado; HP &lt;= 0 só conta com max &gt; 0 (0/0 é stats
        /// ainda não inicializados no spawn, não é morte).
        /// </summary>
        private bool CanUseNow(bool forceBackpackRefresh = false)
        {
            if (!GameManager.IsGameplayInputAllowed)
                return false;
            if (HudCustomizeScreen.IsOpen)
                return false;
            if (IsBackpackOpen(forceBackpackRefresh))
                return false;
            if (!IsHudOperable())
                return false;
            if (!HudLocalPlayer.Exists)
                return false;
            var localState = HudLocalPlayer.State;
            if (localState != null && !localState.IsActive)
                return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return !(maxHealth > 0f && health <= 0f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Só o esquerdo limpa rastreio: o mouse usa o MESMO pointerId
            // (-1) para todos os botões, então soltar o direito/meio com
            // o esquerdo ainda apoiado apagaria o rastreio do esquerdo e
            // um segundo toque consumiria de novo com o primeiro dedo
            // ainda no slot (duplicidade). Toque/caneta já são Left.
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            // Soltar só limpa o rastreio (o uso já aconteceu no encostar).
            // Deslizar para fora e soltar longe, ou cancelamento pelo
            // sistema, cai aqui também — sem toque preso. Sem checar
            // enabled: desativado no meio do toque, o Up ainda limpa.
            RemovePointer(eventData.pointerId);
        }

        private bool TracksPointer(int pointerId)
        {
            for (int i = 0; i < m_ActivePointerCount; i++)
                if (m_ActivePointers[i] == pointerId)
                    return true;
            return false;
        }

        // Remove sem alocação (troca com o último); id ausente é inerte.
        private void RemovePointer(int pointerId)
        {
            for (int i = 0; i < m_ActivePointerCount; i++)
            {
                if (m_ActivePointers[i] != pointerId)
                    continue;
                m_ActivePointerCount--;
                m_ActivePointers[i] = m_ActivePointers[m_ActivePointerCount];
                if (m_ActivePointerCount == 0)
                {
                    m_HasTrackedGeneration = false;
                    if (s_GestureOwner == this)
                        s_GestureOwner = null;
                }
                return;
            }
        }

        // Esquece todos os dedos rastreados (não consome nada): fim de
        // gesto por guarda fechada, morte/respawn, segundo plano, troca
        // de cena ou desativação — caminhos em que o PointerUp pode
        // nunca chegar. Dedo que continua abaixado não gera
        // PointerDown novo, então nada dispara até levantar e tocar
        // de novo.
        private void ForgetPointers()
        {
            m_ActivePointerCount = 0;
            m_HasTrackedGeneration = false;
            if (s_GestureOwner == this)
                s_GestureOwner = null;
        }

        private void OnDestroy()
        {
            // Destruído com dedo apoiado (rebuild parcial, troca de
            // canvas): libera a trava do conjunto já, sem depender de
            // o próximo toque enxergar o null do Unity.
            if (s_GestureOwner == this)
                s_GestureOwner = null;
        }

        private void Update()
        {
            // Watchdog do rastreio (o uso já aconteceu no PointerDown;
            // isto só evita dedo preso se o PointerUp nunca chegar):
            // EventSystem sumido no meio do toque, guarda fechada com o
            // dedo ainda apoiado (morreu, abriu menu/mochila/
            // personalização, HUD inoperável pelo CanvasGroup raiz —
            // HudBootstrap desliga interactable/blocksRaycasts sem
            // OnDisable; na morte o HUD continua operável, então sem o
            // CanUseNow um PointerUp perdido deixava um pointerId
            // fantasma bloqueando todo toque de outro id após o
            // respawn) ou geração divergente (morte+respawn inteiros
            // entre dois Updates já leem vivo no CanUseNow, mas o dedo
            // é da vida anterior). Esquecer os dedos aqui não dispara
            // nada: o dedo que continua abaixado não gera PointerDown
            // novo, então fechar o menu/respawnar exige toque novo,
            // igual aos demais botões. Só roda com dedo rastreado, e o
            // CanUseNow/Generation são O(1) (mochila cacheada, jogador
            // local resolvido por cadeia de campos).
            if (m_ActivePointerCount == 0)
                return;
            if (EventSystem.current == null || !CanUseNow()
                || (m_HasTrackedGeneration
                    && HudLocalPlayer.Generation != m_TrackedGeneration))
                ForgetPointers();
        }

        /// <summary>
        /// HUD operável = nenhum CanvasGroup ancestral (do slot até a
        /// raiz) com interactable ou blocksRaycasts desligado,
        /// respeitando ignoreParentGroups. Ler TODOS os ancestrais, e
        /// não só o mais próximo: o grupo do elemento (opacidade da
        /// personalização) pode espelhar a raiz com atraso. Mesmo
        /// padrão do ActionButton.IsHudOperable; sem alocação, só roda
        /// com dedo pressionado.
        /// </summary>
        private bool IsHudOperable()
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null)
                    continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups)
                    break;
            }
            return true;
        }

        private void OnEnable()
        {
            // Dedo de antes de um disable improvável não sobrevive à
            // reativação (o OnDisable já esqueceu; isto é a rede).
            ForgetPointers();
            // Troca de cena: o EventSystem da cena antiga é destruído
            // com o estado dos ponteiros — o PointerUp de um dedo ainda
            // abaixado nunca chega, e o HUD (DontDestroyOnLoad) pode
            // continuar interativo na cena nova se já houver jogador
            // local. Esquecer nos dois eventos (unload da antiga e load
            // da nova) é idempotente — padrão do ActionButton. O -=
            // antes do += evita assinatura dupla se OnEnable rodar sem
            // OnDisable no meio.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ForgetPointers();
        private void OnSceneUnloaded(Scene scene) => ForgetPointers();

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            // Sem isto, um dedo cujo PointerUp se perdeu (desativar no meio
            // do toque) bloquearia o próximo uso para sempre.
            ForgetPointers();
        }

        // Segundo plano com o dedo abaixado: o PointerUp se perde no
        // cancelamento do sistema e, ao voltar, o fantasma bloquearia
        // toque de outro id (CanUseNow/evento voltam normais). Voltar
        // não dispara nada: exige levantar e tocar de novo.
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ForgetPointers();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ForgetPointers();
        }

        private static bool IsBackpackOpen(bool forceRefresh)
        {
            bool hasAlive = false;
            if (s_Backpacks != null)
                for (int i = 0; i < s_Backpacks.Length; i++)
                {
                    BackpackController backpack = s_Backpacks[i];
                    if (backpack == null)
                        continue;
                    if (backpack.IsOpen)
                        return true;
                    hasAlive = true;
                }
            // Cacheada fechada não prova que OUTRA cópia (rebuild da
            // mochila depois do cache) não abriu: no PointerDown a
            // busca é forçada; no watchdog, cache vivo fechado basta
            // (o consumo já aconteceu no Down; o watchdog só limpa
            // rastreio) e sem cache vale o throttle — inclusive após
            // destruição da cacheada, cuja janela de 0,5s antes
            // deixava consumir com a mochila nova já aberta quando o
            // toque caía dentro dela e o Down força a busca.
            if (!forceRefresh && hasAlive)
                return false;
            if (!forceRefresh && Time.unscaledTime < s_NextBackpackSearchAt)
                return false;
            s_NextBackpackSearchAt = Time.unscaledTime + 0.5f;
            s_Backpacks = FindObjectsByType<BackpackController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < s_Backpacks.Length; i++)
                if (s_Backpacks[i] != null && s_Backpacks[i].IsOpen)
                    return true;
            return false;
        }
    }
}
