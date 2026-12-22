using Origem.HudMobile.HealthInventory;
using UnityEngine;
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

        public void Build(RectTransform root)
        {
            var moduleRoot = HudTheme.Rect(root, "Backpack",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var controller =
                moduleRoot.gameObject.AddComponent<BackpackController>();
            var view = new BackpackView { Root = moduleRoot };

            BuildOpenButton(moduleRoot, controller);
            BuildPanel(moduleRoot, controller, view);

            controller.Init(view);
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
            uiButton.onClick.AddListener(controller.Toggle);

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
            view.Capacity = HudTheme.AddText(capacityRect, "0 / 12 espaços",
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
            button.onClick.AddListener(controller.Close);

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
}
