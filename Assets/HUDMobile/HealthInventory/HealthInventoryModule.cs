using UnityEngine;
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

        public void Build(RectTransform root)
        {
            var moduleRoot = HudTheme.Rect(root, "HealthInventory",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var updater = moduleRoot.gameObject.AddComponent<HealthInventoryUpdater>();

            BuildHealthBar(moduleRoot, out Text healthText, out Image healthFill);
            BuildInventory(moduleRoot, updater,
                out Image[] slotBorders, out Image[] slotIcons, out Text[] slotQuantities);

            updater.Init(healthText, healthFill, slotBorders, slotIcons, slotQuantities);
        }

        // ------------------------------------------------------------------ HP centralizado

        private static void BuildHealthBar(RectTransform parent,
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
            AddSlicedImage(panel, HealthInventoryIcons.Panel, PanelBackground, raycast: false);

            // Coração vermelho, à esquerda da linha única.
            var heart = HudTheme.RectAt(panel, "Coracao",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(24f, 24f), new Vector2(14f, 0f));
            AddPlainImage(heart, HealthInventoryIcons.Heart, Color.white);

            // Texto "HP atual/máx" real (100/100 no template), como o
            // "HP 200/200" da referência mas com os valores verdadeiros.
            var textRect = HudTheme.RectAt(panel, "VidaTexto",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(124f, 26f), new Vector2(46f, 0f));
            healthText = HudTheme.AddText(textRect, "HP 100/100", 17,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);

            // Barra fina ao lado do texto, preenchendo o resto do painel:
            // trilha escura + preenchimento colorido por faixa de vida
            // (verde/amarelo/vermelho, no updater). O Filled horizontal
            // revela a fração proporcional sem deformar os cantos.
            var track = HudTheme.Rect(panel, "VidaTrilha",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(178f, -4.5f), new Vector2(-16f, 4.5f));
            AddPlainImage(track, HealthInventoryIcons.BarRoundedRect,
                new Color(0f, 0f, 0f, 0.40f));

            var fillRect = HudTheme.Rect(track, "VidaPreenchimento",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            healthFill = AddPlainImage(fillRect, HealthInventoryIcons.BarRoundedRect, HudTheme.Green);
            healthFill.type = Image.Type.Filled;
            healthFill.fillMethod = Image.FillMethod.Horizontal;
            healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            healthFill.fillAmount = 1f;

            // Borda fina discreta por cima de tudo (não bloqueia toque/câmera).
            var border = HudTheme.Rect(panel, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(border, HealthInventoryIcons.BorderThin, BorderColor, raycast: false);
        }

        // ------------------------------------------------------------------ inventário rápido (acima do HP)

        private static void BuildInventory(RectTransform parent, HealthInventoryUpdater updater,
            out Image[] slotBorders, out Image[] slotIcons, out Text[] slotQuantities)
        {
            int count = HealthInventoryUpdater.VisualSlotCount; // 3: kit/energético/granada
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

            slotBorders = new Image[count];
            slotIcons = new Image[count];
            slotQuantities = new Text[count];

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

                // Fundo escuro translúcido arredondado (calibrado, ver doc
                // da classe); visual do slot (72×58px na referência) e
                // parte da área de toque (ver HitArea abaixo).
                var background = AddSlicedImage(slot, HealthInventoryIcons.Panel,
                    PanelBackground, raycast: true);
                var button = slot.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None; // sem brilho ao selecionar/tocar
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.targetGraphic = background;
                int captured = i;
                button.onClick.AddListener(() => updater.HandleSlotTapped(captured));

                // HitArea invisível (correção de toque aprovada): estende o
                // toque só na vertical — offsets (0,-7)/(0,+7) ⇒ altura
                // 72 (58+14) na referência, largura igual à do slot (sem
                // estender na horizontal: os vãos de 10 entre slots ficam
                // livres e nenhum slot rouba toque do vizinho). Zero
                // mudança visual/posição: é filha do slot, então acompanha
                // mover/redimensionar da personalização, e o clique nela
                // sobe para o Button do slot pai.
                var hit = HudTheme.Rect(slot, "HitArea",
                    Vector2.zero, Vector2.one, new Vector2(0f, -7f), new Vector2(0f, 7f));
                HudTheme.AddImage(hit, null, Color.clear, raycast: true);

                // Ícone centralizado e levemente acima do centro (a
                // quantidade ocupa o canto inferior direito).
                var iconRect = HudTheme.RectAt(slot, "Icone",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    iconSizes[i], new Vector2(0f, 4f));
                slotIcons[i] = AddPlainImage(iconRect, icons[i], Color.white);

                // Quantidade no canto inferior direito.
                var qtyRect = HudTheme.Rect(slot, "Quantidade",
                    new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-38f, 4f), new Vector2(-8f, 24f));
                slotQuantities[i] = HudTheme.AddText(qtyRect, "0", 16,
                    TextAnchor.LowerRight, HudTheme.TextWhite, FontStyle.Normal);

                // Borda (fina discreta; amarela fina quando selecionado — ver updater).
                var borderRect = HudTheme.Rect(slot, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                slotBorders[i] = AddSlicedImage(borderRect,
                    HealthInventoryIcons.BorderThin, BorderColor, raycast: false);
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
}
