using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.Customize;
using Origem.HudMobile.HealthInventory;
using Origem.HudMobile.WeaponHud;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.Backpack
{
    /// <summary>Referências visuais de um slot de arma do equipamento.</summary>
    public sealed class BackpackWeaponSlotView
    {
        public RectTransform Slot;
        public RectTransform Card;
        public Image Icon;
        public Text Caption;
        public Text Name;
        public Text Ammo;
        public Text EquippedTag;
        public Image Border;
        public BackpackDraggable Draggable;
    }

    /// <summary>Referências visuais de uma célula da grade de itens.</summary>
    public sealed class BackpackItemCellView
    {
        public RectTransform Cell;
        public RectTransform Card;
        public Image Icon;
        public Text Quantity;
        public Text Name;
        public Image Border;
        public BackpackDraggable Draggable;
    }

    /// <summary>Uma linha de atributo da arma selecionada.</summary>
    public sealed class BackpackAttributeRowView
    {
        public GameObject Root;
        public Text Label;
        public Text Value;
        public Image BarFill;
    }

    /// <summary>Tudo que o módulo construiu e o controlador anima/lê.</summary>
    public sealed class BackpackView
    {
        public RectTransform Root;
        public GameObject Panel;
        public Text Capacity;
        public Text Status;
        public Text ItemInfoTitle;
        public Text ItemInfoBody;
        public Text AttributeTitle;
        public readonly BackpackWeaponSlotView[] WeaponSlots =
            new BackpackWeaponSlotView[BackpackController.WeaponSlotCount];
        public readonly BackpackItemCellView[] ItemCells =
            new BackpackItemCellView[BackpackController.GridCellCount];
        public readonly BackpackAttributeRowView[] AttributeRows =
            new BackpackAttributeRowView[BackpackController.AttributeRowCount];
    }

    /// <summary>
    /// Frente 5 (fase 3) — MOCHILA aberta. A construção visual fica em
    /// <see cref="BackpackModule"/>; aqui fica a lógica.
    ///
    /// O QUE É REAL (conferido no template/HUD, nada inventado):
    /// - Armas: as 4 do loadout (Rifle, Pistola, Escopeta, Lança-granadas),
    ///   ícone real (WeaponData.weaponIcon), nome em PT e munição real do
    ///   pente (atual/tamanho do pente; o template não tem munição reserva).
    /// - SINCRONIA COM O CARD (fase 4, Frente 3): a mochila NÃO tem mais
    ///   posições próprias. Os 4 cartões de equipamento DERIVAM do contrato
    ///   WeaponCardState (Frente 2): Principal,
    ///   Secundária 1, Secundária 2 e NA MOCHILA (a arma fora do card —
    ///   no padrão, o Lança-granadas). Nenhuma arma aparece em dois
    ///   lugares: o cartão "guardada" filtra qualquer arma que esteja no
    ///   card e, se o estado vier sem guardada, mostra a que falta no
    ///   card. Desarmado (punho no card): nenhum cartão diz EQUIPADA e a
    ///   principal mostra "PUNHO ATIVO" (ela continua no card, não vai
    ///   p/ a mochila). Arrastar a guardada p/ Principal/Secundária chama
    ///   EquipFromBackpack e a deslocada volta p/ a mochila; arrastar uma
    ///   arma do card p/ o cartão da mochila faz a mesma troca; arrastar
    ///   principal↔secundária chama SelectSecondary (troca de posições);
    ///   soltar a principal nela mesma chama SelectPrincipal (rearma do
    ///   punho); secundária↔secundária troca de slot via
    ///   EquipFromBackpack. Toque só inspeciona atributos (na guardada,
    ///   mostra a dica de arrastar; se houver mais de uma guardada, o
    ///   toque alterna qual aparece). Quem equipa/desarma no template é
    ///   a Frente 2 (dona do WeaponCardState, executado pelo
    ///   WeaponHudUpdater); a mochila não dispara troca por conta
    ///   própria p/ não brigar com ela.
    /// - Itens: kit médico, energético e granada com as quantidades REAIS do
    ///   inventário rápido (HealthInventoryUpdater.GetQuantity). Arrastar um
    ///   item para outra célula da grade troca os dois de lugar (ou move
    ///   para célula vazia); a organização persiste na sessão (campos
    ///   estáticos — não é PlayerPrefs e não muda a ordem do inventário
    ///   rápido, que é da frente 1). Capacidade = espaços ocupados / total
    ///   de células da grade (3×4 = 12) — os itens do template não têm peso,
    ///   então não inventamos "unidades de carga".
    /// - Colete/capacete/mochila: slots VAZIOS. O template não tem armadura
    ///   nem mochila equipável — sem stats nem itens inventados.
    /// - Atributos da arma selecionada, só valores reais: dano
    ///   (WeaponData.weaponDamage; na escopeta, damagePerPellet × pelletCount
    ///   do comportamento de tiro, que é o dano que ela aplica de verdade),
    ///   cadência (intervalo do mecanismo de disparo; no rifle, rajada de N
    ///   tiros — o BurstMechanism não tem cadência contínua honesta),
    ///   alcance (maxRange do comportamento de tiro; o lança-granadas é
    ///   projétil e não tem maxRange, então a linha não aparece para ele),
    ///   dispersão (min/maxSpreadAngle em graus — é a "precisão" real do
    ///   template), tamanho do pente e tempo de recarga. Barras são relativas
    ///   ao maior valor entre as armas do loadout (calculado dos dados).
    /// - NÃO existe aqui: habilidades, companheiro/pet, acessórios de arma
    ///   (mira 2x, espaços de melhoria) — ordem do Fabio.
    ///
    /// ENTRADA DO JOGO: a partida NÃO pausa (multiplayer). Com a mochila
    /// aberta, a entrada é bloqueada como na personalização: componentes de
    /// entrada do HUD (joystick/botões/mira/câmera) e botões fora da mochila
    /// são desativados, toques em curso são soltos no bridge, a mira é
    /// desligada e o painel (por cima de tudo) reivindica os toques da sua
    /// área. Fechar devolve tudo. Desconexão com a mochila aberta fecha.
    ///
    /// PERSONALIZAÇÃO: elemento estável = "Backpack/BotaoMochila" (id
    /// sugerido "backpack-button", nome de reserva "BotaoMochila"). O painel
    /// "Backpack/PainelMochila" é TRANSITÓRIO (nasce oculto) e não deve
    /// entrar na personalização — mesmo critério do SeletorArma.
    ///
    /// API p/ integração/capturas: Open()/Close()/Toggle()/IsOpen,
    /// SwapItemCells(a, b), SwapWeaponSlots(a, b) (= arrastar de a p/ b),
    /// EquipStoredTo(slot) (guardada -> 0 principal/1/2 secundárias),
    /// SelectWeaponSlot(i), WeaponIndexAtSlot(i) e StoredWeaponIndex
    /// fazem/leem o mesmo que o dedo faz/vê. Slots: 0 principal,
    /// 1 secundária 1, 2 secundária 2, 3 guardada na mochila.
    /// </summary>
    public sealed class BackpackController : MonoBehaviour
    {
        public const int WeaponSlotCount = 4;
        public const int GridColumns = 3;
        public const int GridRows = 4;
        public const int GridCellCount = GridColumns * GridRows; // 12 espaços
        public const int AttributeRowCount = 6;

        private const float PollInterval = 0.1f;

        // Posições de arma NÃO moram aqui (fase 4): derivam do
        // WeaponCardState (ver SlotWeaponIndex).
        // Organização da sessão dos itens (persiste entre aberturas).
        // Célula da grade -> item (0=kit, 1=energético, 2=granada, -1=vazia).
        private static readonly int[] s_Grid =
        {
            0, 1, 2,
            -1, -1, -1,
            -1, -1, -1,
            -1, -1, -1,
        };

        // Slot 3 = arma fora do card, guardada na mochila.
        private const int StoredSlot = 3;
        private static readonly string[] SlotCaptions =
            { "PRINCIPAL", "SECUNDÁRIA 1", "SECUNDÁRIA 2", "NA MOCHILA" };
        // Nome por índice do loadout (dicas/status sem depender do spawn).
        private static readonly string[] WeaponNames =
            { "Rifle", "Pistola", "Escopeta", "Lança-granadas" };
        private static readonly string[] ItemNames =
            { "Kit médico", "Energético", "Granada" };
        private static readonly string[] ItemDescriptions =
        {
            "Restaura 50 de vida ao usar no inventário rápido.",
            "Restaura 50 de energia ao usar no inventário rápido.",
            "Item guardado na mochila.",
        };
        // Componentes de entrada do HUD desligados com a mochila aberta
        // (por nome de tipo, mesmo padrão da personalização).
        private static readonly string[] GameplayInputTypeNames =
            { "VirtualJoystick", "ActionButton", "AimButton", "CameraDragArea" };

        // Reflection nos campos privados do WeaponController (mesmo caminho
        // da frente arma — ver WeaponHudUpdater).
        private static FieldInfo s_ImplementationsField;
        private static bool s_ReflectionReady;

        private BackpackView m_View;
        private bool m_Initialized;
        private readonly List<Behaviour> m_DisabledWhileOpen =
            new List<Behaviour>();

        private GameObject m_PlayerObject;
        private WeaponController m_Controller;
        private readonly List<ModularWeapon> m_Weapons =
            new List<ModularWeapon>();
        private HealthInventoryUpdater m_Inventory;
        private HudCustomizeController m_Customize;
        private float m_NextPoll;

        private int m_RootSiblingIndex = -1;
        private int m_SelectedWeaponSlot = 0;
        // Qual guardada o cartão "NA MOCHILA" mostra (se houver >1).
        private int m_StoredPick;
        private int m_SelectedItemCell = -1;

        public bool IsOpen { get; private set; }

        public void Init(BackpackView view)
        {
            m_View = view;
            m_Initialized = view != null;
            if (m_View?.Panel != null) m_View.Panel.SetActive(false);
            // Card mudou (troca/punho/equipar): cartões refletem na hora.
            // O poll de 0,1 s continua como rede de segurança.
            WeaponCardState.Changed -= OnCardStateChanged;
            WeaponCardState.Changed += OnCardStateChanged;
        }

        private void OnCardStateChanged()
        {
            if (IsOpen && m_Initialized) RefreshAll();
        }

        private void OnDestroy()
        {
            WeaponCardState.Changed -= OnCardStateChanged;
        }

        // ------------------------------------------------------------------ abrir/fechar

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (IsOpen || !m_Initialized) return;
            IsOpen = true;
            RefreshWeapons();
            // Começa nos atributos da principal do card (equipada, ou a
            // que volta ao rearmar se estiver de punho).
            m_SelectedWeaponSlot = 0;
            m_StoredPick = 0;
            m_View.Panel.SetActive(true);
            // Por cima de câmera/botões: o root da mochila vai para o fim
            // da área segura (senão a área de câmera, construída depois,
            // roubaria os arrastos da coluna direita da grade). O índice
            // original volta no fechamento, p/ a personalização (ordem 90)
            // continuar por cima como sempre.
            if (m_View.Root != null)
            {
                m_RootSiblingIndex = m_View.Root.GetSiblingIndex();
                m_View.Root.SetAsLastSibling();
            }
            HudAimState.SetAiming(false);
            ClearBridgeInput();
            SetGameplayInputEnabled(false);
            SetStatus(OpenStatusText());
            RefreshAll();
            Debug.Log("[HudMobile] Mochila aberta.");
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (m_View?.Panel != null) m_View.Panel.SetActive(false);
            RestoreRootSiblingIndex();
            SetGameplayInputEnabled(true);
            ClearBridgeInput();
            Debug.Log("[HudMobile] Mochila fechada.");
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (Time.unscaledTime < m_NextPoll) return;
            m_NextPoll = Time.unscaledTime + PollInterval;
            if (!HudLocalPlayer.Exists)
            {
                Close(); // desconexão/menu: não reabre na próxima partida
                return;
            }
            // Engrenagem acessível: se a personalização abriu por cima, a
            // mochila fecha e o editor assume o bloqueio de entrada (o
            // fundo dele reivindica os toques; ao fechar, ele devolve os
            // botões que desativou, inclusive o da mochila).
            if (m_Customize == null)
                m_Customize = FindFirstObjectByType<HudCustomizeController>();
            if (m_Customize != null && m_Customize.IsOpen)
            {
                IsOpen = false;
                if (m_View?.Panel != null) m_View.Panel.SetActive(false);
                RestoreRootSiblingIndex();
                foreach (Behaviour b in m_DisabledWhileOpen)
                    if (b != null) b.enabled = true;
                m_DisabledWhileOpen.Clear();
                ClearBridgeInput();
                return;
            }
            RefreshWeapons();
            RefreshWeaponCards();
            RefreshItemCells();
            RefreshCapacity();
        }

        private void OnDisable()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (m_View?.Panel != null) m_View.Panel.SetActive(false);
            RestoreRootSiblingIndex();
            SetGameplayInputEnabled(true);
            ClearBridgeInput();
        }

        private void RestoreRootSiblingIndex()
        {
            if (m_View?.Root != null && m_RootSiblingIndex >= 0)
                m_View.Root.SetSiblingIndex(m_RootSiblingIndex);
            m_RootSiblingIndex = -1;
        }

        // ------------------------------------------------------------------ ações (dedo e integração)

        /// <summary>
        /// Toque num cartão INSPECIONA (atributos da arma / descrição do
        /// item) sem equipar; equipar/trocar é arrastando. Na guardada, o
        /// toque também mostra a dica de arrastar (e alterna a guardada
        /// exibida se houver mais de uma fora do card).
        /// </summary>
        public void OnCardTapped(BackpackDraggable card)
        {
            if (card == null || !IsOpen) return;
            if (!card.IsWeapon)
            {
                SelectItemCell(card.Index);
                return;
            }
            if (card.Index == StoredSlot)
            {
                var stored = EffectiveStoredIndices();
                if (stored.Count > 1)
                    m_StoredPick = (m_StoredPick + 1) % stored.Count;
                SelectWeaponSlot(StoredSlot, equip: false);
                int weapon = StoredWeaponIndex;
                if (weapon >= 0)
                    SetStatus($"{WeaponName(weapon)} está guardada na " +
                        "mochila. Arraste p/ Principal ou Secundária " +
                        "p/ equipar (a deslocada volta p/ a mochila).");
                return;
            }
            SelectWeaponSlot(card.Index, equip: false);
            if (card.Index == 0 && !WeaponCardState.IsArmed)
                SetStatus("Desarmado (punho). Arraste a principal p/ " +
                    "ela mesma p/ rearmar, ou uma secundária/guardada " +
                    "p/ a Principal.");
        }

        private bool m_HighlightIsWeapon;
        private int m_HighlightIndex = -1;

        /// <summary>Durante o arrasto, destaca a célula/slot de destino.</summary>
        public void OnCardDragMoved(BackpackDraggable card,
            Vector2 screenPoint)
        {
            if (card == null || !IsOpen) return;
            int target = FindDropTarget(screenPoint, card.IsWeapon);
            if (target == m_HighlightIndex &&
                card.IsWeapon == m_HighlightIsWeapon)
                return;
            ClearDragHighlight();
            if (target < 0 || target == card.Index) return;
            m_HighlightIsWeapon = card.IsWeapon;
            m_HighlightIndex = target;
            var border = card.IsWeapon
                ? m_View.WeaponSlots[target]?.Border
                : m_View.ItemCells[target]?.Border;
            if (border != null)
            {
                border.sprite = HealthInventoryIcons.BorderSelected;
                border.color = Color.white;
            }
        }

        private void ClearDragHighlight()
        {
            if (m_HighlightIndex < 0) return;
            m_HighlightIndex = -1;
            // Repinta as bordas no estado normal (equipada/selecionada).
            RefreshWeaponCards();
            RefreshItemCells();
        }

        public void OnCardDragStarted(BackpackDraggable card)
        {
            if (card == null) return;
            if (card.IsWeapon) m_SelectedWeaponSlot = card.Index;
            else m_SelectedItemCell = card.Index;
        }

        /// <summary>Soltou o cartão: troca de lugar com o alvo sob o dedo.</summary>
        public void OnCardDropped(BackpackDraggable card, Vector2 screenPoint)
        {
            if (card == null) return;
            ClearDragHighlight();
            if (card.IsWeapon)
            {
                int target = FindDropTarget(screenPoint, weapons: true);
                if (target >= 0)
                    SwapWeaponSlots(card.Index, target);
                else
                    RefreshAll(); // soltou fora: volta para o lugar
            }
            else
            {
                int target = FindDropTarget(screenPoint, weapons: false);
                if (target >= 0 && target != card.Index)
                    SwapItemCells(card.Index, target);
                else
                    RefreshAll();
            }
        }

        /// <summary>
        /// Arrastar de um slot p/ outro (slots 0 principal, 1/2
        /// secundárias, 3 guardada), traduzido p/ o contrato do card:
        /// guardada→card e card→guardada = EquipFromBackpack (a deslocada
        /// volta p/ a mochila); principal↔secundária = SelectSecondary
        /// (troca de posições); principal→principal = SelectPrincipal
        /// (rearma do punho); secundária→ela mesma = SelectSecondary
        /// (ela vira principal); secundária↔secundária = troca de slot
        /// via EquipFromBackpack; guardada→guardada só avisa a dica.
        /// </summary>
        public void SwapWeaponSlots(int fromSlot, int toSlot)
        {
            if (!ValidSlot(fromSlot) || !ValidSlot(toSlot))
            {
                RefreshAll();
                return;
            }
            int dragged = SlotWeaponIndex(fromSlot);
            if (dragged < 0)
            {
                RefreshAll();
                return;
            }

            if (fromSlot == StoredSlot && toSlot == StoredSlot)
            {
                m_SelectedWeaponSlot = StoredSlot;
                SetStatus($"{WeaponName(dragged)} está guardada na " +
                    "mochila. Arraste p/ Principal ou Secundária p/ equipar.");
                RefreshAll();
                return;
            }
            if (fromSlot == StoredSlot || toSlot == StoredSlot)
            {
                // Equipar a guardada no slot do card envolvido.
                int targetSlot = fromSlot == StoredSlot ? toSlot : fromSlot;
                EquipStoredTo(targetSlot);
                return;
            }
            if (fromSlot == 0 && toSlot == 0)
            {
                WeaponCardState.SelectPrincipal();
                m_SelectedWeaponSlot = 0;
                SetStatus(WeaponCardState.IsArmed
                    ? $"{WeaponName(dragged)} equipada (principal)."
                    : "Desarmado (punho).");
                RefreshAll();
                return;
            }
            if (fromSlot >= 1 && toSlot >= 1 && fromSlot != toSlot)
            {
                // Secundária↔secundária: troca de slot no card, sem
                // mexer na principal nem no punho.
                WeaponCardState.EquipFromBackpack(dragged, toSlot);
                m_SelectedWeaponSlot = toSlot;
                SetStatus($"{WeaponName(dragged)} agora é a " +
                    $"secundária {toSlot}.");
                RefreshAll();
                return;
            }
            // Principal↔secundária (ou secundária solta nela mesma):
            // a secundária envolvida toma o lugar da principal.
            int secondarySlot = fromSlot >= 1 ? fromSlot : toSlot;
            WeaponCardState.SelectSecondary(secondarySlot - 1);
            m_SelectedWeaponSlot = SlotOfWeapon(dragged);
            SetStatus($"{WeaponName(WeaponCardState.PrincipalIndex)} " +
                "agora é a principal (equipada).");
            RefreshAll();
        }

        /// <summary>
        /// Equipa a arma guardada na mochila num slot do card
        /// (0 principal, 1/2 secundárias); a deslocada volta p/ a mochila.
        /// É a ação do arrasto guardada→card, chamável p/ capturas.
        /// </summary>
        public void EquipStoredTo(int targetSlot)
        {
            int stored = StoredWeaponIndex;
            if (stored < 0 || targetSlot < 0 || targetSlot > 2)
            {
                RefreshAll();
                return;
            }
            int displaced = SlotWeaponIndex(targetSlot);
            WeaponCardState.EquipFromBackpack(stored, targetSlot);
            m_StoredPick = 0;
            m_SelectedWeaponSlot = targetSlot;
            string where = targetSlot == 0
                ? "principal (equipada)"
                : $"secundária {targetSlot}";
            SetStatus(displaced >= 0 && displaced != stored
                ? $"{WeaponName(stored)} equipada como {where}; " +
                  $"{WeaponName(displaced)} foi p/ a mochila."
                : $"{WeaponName(stored)} equipada como {where}.");
            RefreshAll();
        }

        /// <summary>Troca dois itens de célula (célula vazia = só move).</summary>
        public void SwapItemCells(int fromCell, int toCell)
        {
            if (fromCell < 0 || fromCell >= GridCellCount ||
                toCell < 0 || toCell >= GridCellCount || fromCell == toCell)
            {
                RefreshAll();
                return;
            }
            int tmp = s_Grid[fromCell];
            s_Grid[fromCell] = s_Grid[toCell];
            s_Grid[toCell] = tmp;
            m_SelectedItemCell = toCell;
            RefreshAll();
        }

        /// <summary>
        /// Seleciona um slot de arma (atributos). Com
        /// <paramref name="equip"/>: principal = SelectPrincipal,
        /// secundária = SelectSecondary (vira principal), guardada =
        /// EquipFromBackpack p/ a principal.
        /// </summary>
        public void SelectWeaponSlot(int slot, bool equip = true)
        {
            if (!ValidSlot(slot)) return;
            m_SelectedWeaponSlot = slot;
            if (equip)
            {
                if (slot == 0) SwapWeaponSlots(0, 0);
                else if (slot == StoredSlot) EquipStoredTo(0);
                else SwapWeaponSlots(slot, slot);
                return;
            }
            RefreshAll();
        }

        public void SelectItemCell(int cell)
        {
            if (cell < 0 || cell >= GridCellCount) return;
            m_SelectedItemCell = cell;
            RefreshAll();
        }

        private static bool ValidSlot(int slot) =>
            slot >= 0 && slot < WeaponSlotCount;

        // ------------------------------------------------------------------ sincronia com o card

        /// <summary>Índice no loadout da arma exibida num slot (-1 = vazio).</summary>
        public int WeaponIndexAtSlot(int slot) => SlotWeaponIndex(slot);

        /// <summary>Arma guardada exibida no cartão "NA MOCHILA" (-1 = nenhuma).</summary>
        public int StoredWeaponIndex
        {
            get
            {
                var stored = EffectiveStoredIndices();
                if (stored.Count == 0) return -1;
                return stored[Mathf.Clamp(m_StoredPick, 0, stored.Count - 1)];
            }
        }

        private int SlotWeaponIndex(int slot)
        {
            switch (slot)
            {
                case 0: return WeaponCardState.PrincipalIndex;
                case 1: return WeaponCardState.SecondaryIndices[0];
                case 2: return WeaponCardState.SecondaryIndices[1];
                case StoredSlot: return StoredWeaponIndex;
                default: return -1;
            }
        }

        /// <summary>
        /// Guardadas de verdade p/ exibição: as do contrato, sem repetir
        /// arma que esteja no card (nunca duplicar). Se o contrato vier
        /// sem guardada mas faltar arma no card, a que falta é a guardada
        /// (nunca sumir com uma arma).
        /// </summary>
        private List<int> EffectiveStoredIndices()
        {
            int principal = WeaponCardState.PrincipalIndex;
            int[] secondaries = WeaponCardState.SecondaryIndices;
            var stored = new List<int>();
            foreach (int weapon in WeaponCardState.StoredWeaponIndices)
            {
                if (weapon < 0 || weapon == principal ||
                    weapon == secondaries[0] || weapon == secondaries[1] ||
                    stored.Contains(weapon))
                    continue;
                stored.Add(weapon);
            }
            if (stored.Count == 0)
            {
                int loadoutCount = m_Controller != null
                    ? m_Controller.WeaponCount : WeaponNames.Length;
                for (int weapon = 0; weapon < loadoutCount; weapon++)
                {
                    if (weapon != principal && weapon != secondaries[0] &&
                        weapon != secondaries[1])
                        stored.Add(weapon);
                }
            }
            return stored;
        }

        private int SlotOfWeapon(int weaponIndex)
        {
            for (int slot = 0; slot < WeaponSlotCount; slot++)
                if (SlotWeaponIndex(slot) == weaponIndex) return slot;
            return 0;
        }

        private string WeaponName(int weaponIndex)
        {
            if (weaponIndex >= 0 && weaponIndex < m_Weapons.Count &&
                m_Weapons[weaponIndex] != null)
            {
                var data = m_Weapons[weaponIndex].GetWeaponData();
                if (data != null) return DisplayName(data);
            }
            return weaponIndex >= 0 && weaponIndex < WeaponNames.Length
                ? WeaponNames[weaponIndex] : "Arma";
        }

        private string OpenStatusText()
        {
            int stored = StoredWeaponIndex;
            string storedText = stored >= 0
                ? $"{WeaponName(stored)} guardada na mochila — arraste " +
                  "p/ Principal/Secundária p/ equipar. "
                : "";
            return WeaponCardState.IsArmed
                ? storedText + "Toque p/ inspecionar; arraste p/ trocar."
                : "Desarmado (punho). " + storedText +
                  "Arraste a principal p/ ela mesma p/ rearmar.";
        }

        private int FindDropTarget(Vector2 screenPoint, bool weapons)
        {
            if (weapons)
            {
                for (int i = 0; i < WeaponSlotCount; i++)
                {
                    var rect = m_View.WeaponSlots[i]?.Slot;
                    if (rect != null && RectTransformUtility
                            .RectangleContainsScreenPoint(rect, screenPoint, null))
                        return i;
                }
            }
            else
            {
                for (int i = 0; i < GridCellCount; i++)
                {
                    var rect = m_View.ItemCells[i]?.Cell;
                    if (rect != null && RectTransformUtility
                            .RectangleContainsScreenPoint(rect, screenPoint, null))
                        return i;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------------ leitura do template/HUD

        private void RefreshWeapons()
        {
            var player = HudLocalPlayer.Object;
            if (player != m_PlayerObject)
            {
                m_PlayerObject = player;
                m_Controller = player != null
                    ? player.GetComponentInChildren<WeaponController>(true)
                    : null;
            }
            else if (m_Controller == null && player != null)
            {
                m_Controller =
                    player.GetComponentInChildren<WeaponController>(true);
            }

            m_Weapons.Clear();
            if (m_Controller == null) return;
            EnsureReflection();
            if (s_ImplementationsField?.GetValue(m_Controller)
                    is List<IWeapon> implementations)
            {
                foreach (var weapon in implementations)
                    m_Weapons.Add(weapon as ModularWeapon);
            }
        }

        private ModularWeapon WeaponAtSlot(int slot)
        {
            int index = SlotWeaponIndex(slot);
            return index >= 0 && index < m_Weapons.Count
                ? m_Weapons[index] : null;
        }

        private int ItemQuantity(int item)
        {
            if (m_Inventory == null)
                m_Inventory = FindFirstObjectByType<HealthInventoryUpdater>();
            return m_Inventory != null ? m_Inventory.GetQuantity(item) : -1;
        }

        private static void ReadAmmo(ModularWeapon weapon,
            out int current, out int max)
        {
            weapon.GetAmmoInfo(out current, out max);
            // Arma ainda não spawnada: o pente só inicializa no spawn e o
            // valor real ao equipar é o pente cheio (mesmo tratamento da
            // frente arma/inventário).
            if (max > 0 && !weapon.IsSpawned && current <= 0) current = max;
        }

        /// <summary>Categoria descritiva em PT pelo weaponTypeID.</summary>
        private static string CategoryName(WeaponData data)
        {
            switch (data.weaponTypeID)
            {
                case 0: return "FUZIL";
                case 1: return "ARMA CURTA";
                case 2: return "ESPINGARDA";
                case 3: return "EXPLOSIVA";
                default: return "ARMA";
            }
        }

        private static string DisplayName(WeaponData data)
        {
            if (data == null) return "Arma";
            switch (data.weaponTypeID)
            {
                case 0: return "Rifle";
                case 1: return "Pistola";
                case 2: return "Escopeta";
                case 3: return "Lança-granadas";
                default: return "Arma";
            }
        }

        // ------------------------------------------------------------------ visual

        private void RefreshAll()
        {
            if (!m_Initialized) return;
            RefreshWeapons();
            LayoutCards();
            RefreshWeaponCards();
            RefreshItemCells();
            RefreshCapacity();
            RefreshAttributes();
            RefreshItemInfo();
        }

        /// <summary>Recoloca cada cartão na sua célula/slot (fim de arrasto).</summary>
        private void LayoutCards()
        {
            for (int i = 0; i < WeaponSlotCount; i++)
            {
                var view = m_View.WeaponSlots[i];
                if (view?.Card == null || view.Slot == null) continue;
                view.Card.SetParent(view.Slot, false);
                view.Card.anchorMin = Vector2.zero;
                view.Card.anchorMax = Vector2.one;
                view.Card.pivot = new Vector2(0.5f, 0.5f);
                view.Card.offsetMin = Vector2.zero;
                view.Card.offsetMax = Vector2.zero;
            }
            for (int i = 0; i < GridCellCount; i++)
            {
                var view = m_View.ItemCells[i];
                if (view?.Card == null || view.Cell == null) continue;
                view.Card.SetParent(view.Cell, false);
                view.Card.anchorMin = Vector2.zero;
                view.Card.anchorMax = Vector2.one;
                view.Card.pivot = new Vector2(0.5f, 0.5f);
                view.Card.offsetMin = Vector2.zero;
                view.Card.offsetMax = Vector2.zero;
            }
        }

        private void RefreshWeaponCards()
        {
            // Posições vêm do card (WeaponCardState): principal,
            // secundárias e guardada — nunca a mesma arma em dois cartões.
            bool armed = WeaponCardState.IsArmed;
            int storedCount = EffectiveStoredIndices().Count;
            for (int slot = 0; slot < WeaponSlotCount; slot++)
            {
                var view = m_View.WeaponSlots[slot];
                if (view == null) continue;
                int weaponIndex = SlotWeaponIndex(slot);
                var weapon = WeaponAtSlot(slot);
                var data = weapon != null ? weapon.GetWeaponData() : null;
                bool hasWeapon = weapon != null && data != null;
                // Equipada = principal com arma na mão. De punho, nenhum
                // cartão é a equipada (a principal segue no card).
                bool isEquipped = slot == 0 && armed && weaponIndex >= 0;
                bool isSelected = slot == m_SelectedWeaponSlot;

                if (view.Caption != null)
                {
                    view.Caption.text = slot == StoredSlot && storedCount > 1
                        ? $"NA MOCHILA (+{storedCount - 1})"
                        : SlotCaptions[slot];
                }
                if (view.Name != null)
                {
                    view.Name.text = weaponIndex >= 0
                        ? WeaponName(weaponIndex)
                        : slot == StoredSlot ? "Nenhuma guardada" : "—";
                }
                if (view.Icon != null)
                {
                    view.Icon.sprite = hasWeapon && data.weaponIcon != null
                        ? data.weaponIcon : HealthInventoryIcons.Rifle;
                    var color = view.Icon.color;
                    // Guardada e principal de punho: ícone apagado (fora
                    // da mão), sem sumir com a arma.
                    color.a = !hasWeapon ? 0.25f
                        : slot == StoredSlot || (slot == 0 && !armed)
                            ? 0.55f : 1f;
                    view.Icon.color = color;
                }
                if (view.Ammo != null)
                {
                    if (hasWeapon)
                    {
                        ReadAmmo(weapon, out int current, out int max);
                        view.Ammo.text = max > 0 ? $"{current}/{max}" : "--/--";
                        view.Ammo.color = max > 0 && current <= 0
                            ? HudTheme.Red : HudTheme.TextWhite;
                    }
                    else
                    {
                        view.Ammo.text = "";
                    }
                }
                if (view.EquippedTag != null)
                {
                    view.EquippedTag.text =
                        isEquipped ? "EQUIPADA"
                        : slot == 0 && !armed && weaponIndex >= 0
                            ? "PUNHO ATIVO"
                        : slot == StoredSlot && weaponIndex >= 0
                            ? "GUARDADA"
                        : slot == StoredSlot ? "VAZIA" : "";
                    view.EquippedTag.color = isEquipped
                        ? HudTheme.SelectedBorder
                        : new Color(1f, 1f, 1f, 0.75f);
                }
                if (view.Border != null)
                {
                    // Equipada: borda amarela fina (convenção do HUD).
                    // Selecionada p/ atributos: borda branca. Demais: fina.
                    if (isEquipped)
                    {
                        view.Border.sprite = HealthInventoryIcons.BorderSelected;
                        view.Border.color = HudTheme.SelectedBorder;
                    }
                    else if (isSelected)
                    {
                        view.Border.sprite = HealthInventoryIcons.BorderSelected;
                        view.Border.color = new Color(1f, 1f, 1f, 0.85f);
                    }
                    else
                    {
                        view.Border.sprite = HealthInventoryIcons.BorderThin;
                        view.Border.color = HealthInventoryModule.BorderColor;
                    }
                }
                if (view.Draggable != null)
                    view.Draggable.DragEnabled = weaponIndex >= 0;
            }
        }

        private void RefreshItemCells()
        {
            for (int cell = 0; cell < GridCellCount; cell++)
            {
                var view = m_View.ItemCells[cell];
                if (view == null) continue;
                int item = s_Grid[cell];
                int quantity = item >= 0 ? ItemQuantity(item) : 0;
                bool hasItem = item >= 0 && quantity != 0;

                if (view.Card != null && view.Card.gameObject.activeSelf != hasItem)
                    view.Card.gameObject.SetActive(hasItem);
                if (!hasItem)
                {
                    if (view.Draggable != null) view.Draggable.DragEnabled = false;
                    if (view.Border != null)
                    {
                        view.Border.sprite = HealthInventoryIcons.BorderThin;
                        view.Border.color = HealthInventoryModule.BorderColor;
                    }
                    continue;
                }

                if (view.Icon != null)
                {
                    view.Icon.sprite = item == 0 ? HealthInventoryIcons.Medkit
                        : item == 1 ? HealthInventoryIcons.EnergyDrink
                        : HealthInventoryIcons.Grenade;
                }
                if (view.Quantity != null)
                    view.Quantity.text = quantity > 0 ? quantity.ToString() : "--";
                if (view.Name != null) view.Name.text = ItemNames[item];
                if (view.Border != null)
                {
                    bool isSelected = cell == m_SelectedItemCell;
                    view.Border.sprite = isSelected
                        ? HealthInventoryIcons.BorderSelected
                        : HealthInventoryIcons.BorderThin;
                    view.Border.color = isSelected
                        ? new Color(1f, 1f, 1f, 0.85f)
                        : HealthInventoryModule.BorderColor;
                }
                if (view.Draggable != null) view.Draggable.DragEnabled = true;
            }
        }

        private void RefreshCapacity()
        {
            if (m_View.Capacity == null) return;
            int used = 0;
            for (int cell = 0; cell < GridCellCount; cell++)
            {
                int item = s_Grid[cell];
                if (item >= 0 && ItemQuantity(item) != 0) used++;
            }
            m_View.Capacity.text = $"{used} / {GridCellCount} espaços";
        }

        private void RefreshItemInfo()
        {
            if (m_View.ItemInfoTitle == null) return;
            int item = m_SelectedItemCell >= 0
                ? s_Grid[m_SelectedItemCell] : -1;
            if (item < 0 || ItemQuantity(item) == 0)
            {
                m_View.ItemInfoTitle.text = "";
                if (m_View.ItemInfoBody != null) m_View.ItemInfoBody.text = "";
                return;
            }
            int quantity = ItemQuantity(item);
            m_View.ItemInfoTitle.text = quantity > 0
                ? $"{ItemNames[item]}  ×{quantity}" : ItemNames[item];
            if (m_View.ItemInfoBody != null)
                m_View.ItemInfoBody.text = ItemDescriptions[item];
        }

        // ------------------------------------------------------------------ atributos reais

        private struct Attribute
        {
            public string Label;
            public string Value;
            public float Bar; // 0..1, ou -1 = sem barra
        }

        private void RefreshAttributes()
        {
            var weapon = WeaponAtSlot(m_SelectedWeaponSlot);
            var data = weapon != null ? weapon.GetWeaponData() : null;
            if (m_View.AttributeTitle != null)
            {
                int selectedWeapon = SlotWeaponIndex(m_SelectedWeaponSlot);
                m_View.AttributeTitle.text = data != null
                    ? $"{DisplayName(data).ToUpperInvariant()} [{CategoryName(data)}]"
                    : selectedWeapon >= 0
                        ? WeaponName(selectedWeapon).ToUpperInvariant()
                        : "SEM ARMA";
            }

            var attributes = data != null
                ? BuildAttributes(weapon, data)
                : new List<Attribute>();

            for (int i = 0; i < AttributeRowCount; i++)
            {
                var row = m_View.AttributeRows[i];
                if (row?.Root == null) continue;
                bool visible = i < attributes.Count;
                if (row.Root.activeSelf != visible) row.Root.SetActive(visible);
                if (!visible) continue;
                if (row.Label != null) row.Label.text = attributes[i].Label;
                if (row.Value != null) row.Value.text = attributes[i].Value;
                if (row.BarFill != null)
                {
                    row.BarFill.fillAmount = attributes[i].Bar >= 0f
                        ? Mathf.Clamp01(attributes[i].Bar) : 0f;
                    var color = row.BarFill.color;
                    color.a = attributes[i].Bar >= 0f ? 0.9f : 0f;
                    row.BarFill.color = color;
                }
            }
        }

        private List<Attribute> BuildAttributes(ModularWeapon weapon,
            WeaponData data)
        {
            var list = new List<Attribute>();

            // Dano: escopeta aplica damagePerPellet por projétil (o
            // weaponDamage dela não é o dano aplicado); as demais usam
            // weaponDamage.
            float damageTotal = DamageTotal(weapon, data, out string damageText);
            list.Add(new Attribute
            {
                Label = "Dano",
                Value = damageText,
                Bar = RelativeBar(damageTotal, w => DamageTotal(w,
                    w.GetWeaponData(), out _)),
            });

            // Cadência: intervalo real do mecanismo. Rajada não vira
            // "tiros/min" inventado: mostra os tiros por rajada.
            var mechanism = weapon.GetComponent<IFiringMechanism>();
            if (mechanism is BurstMechanism burst)
            {
                list.Add(new Attribute
                {
                    Label = "Cadência",
                    Value = $"{burst.ShotsPerBurst} tiros por rajada",
                    Bar = -1f,
                });
            }
            else if (mechanism != null && mechanism.FireRate > 0f)
            {
                float perMinute = 60f / mechanism.FireRate;
                list.Add(new Attribute
                {
                    Label = "Cadência",
                    Value = $"{Mathf.RoundToInt(perMinute)} tiros/min",
                    Bar = RelativeBar(perMinute, w =>
                    {
                        var m = w.GetComponent<IFiringMechanism>();
                        return m != null && !(m is BurstMechanism) &&
                               m.FireRate > 0f ? 60f / m.FireRate : 0f;
                    }),
                });
            }

            // Alcance: só quem tem maxRange (projétil não tem — sem linha).
            float range = ReadFloatField(weapon.GetComponent<IShootingBehavior>(),
                "maxRange", -1f);
            if (range > 0f)
            {
                list.Add(new Attribute
                {
                    Label = "Alcance",
                    Value = $"{Format(range, 0)} m",
                    Bar = RelativeBar(range, w => ReadFloatField(
                        w.GetComponent<IShootingBehavior>(), "maxRange", 0f)),
                });
            }

            // Dispersão: a precisão real do template, em graus.
            list.Add(new Attribute
            {
                Label = "Dispersão",
                Value = $"{Format(data.minSpreadAngle, 1)}°–" +
                        $"{Format(data.maxSpreadAngle, 1)}°",
                Bar = -1f,
            });

            list.Add(new Attribute
            {
                Label = "Pente",
                Value = $"{data.clipSize} tiros",
                Bar = RelativeBar(data.clipSize,
                    w => w.GetWeaponData()?.clipSize ?? 0),
            });

            list.Add(new Attribute
            {
                Label = "Recarga",
                Value = $"{Format(data.reloadTime, 1)} s",
                Bar = -1f,
            });

            return list;
        }

        private float DamageTotal(ModularWeapon weapon, WeaponData data,
            out string text)
        {
            var behavior = weapon != null
                ? weapon.GetComponent<IShootingBehavior>() : null;
            float perPellet = ReadFloatField(behavior, "damagePerPellet", -1f);
            int pellets = ReadIntField(behavior, "pelletCount", -1);
            if (perPellet > 0f && pellets > 0)
            {
                text = $"{Format(perPellet, 0)} × {pellets} projéteis";
                return perPellet * pellets;
            }
            float damage = data != null ? data.weaponDamage : 0f;
            text = Format(damage, 0);
            return damage;
        }

        /// <summary>Barra relativa ao maior valor do loadout (dados reais).</summary>
        private float RelativeBar(float value,
            System.Func<ModularWeapon, float> measure)
        {
            float max = 0f;
            foreach (var weapon in m_Weapons)
            {
                if (weapon == null) continue;
                max = Mathf.Max(max, measure(weapon));
            }
            return max > 0f ? value / max : -1f;
        }

        private static float ReadFloatField(object target, string field,
            float fallback)
        {
            if (target == null) return fallback;
            var info = target.GetType().GetField(field,
                BindingFlags.NonPublic | BindingFlags.Instance);
            return info?.GetValue(target) is float value ? value : fallback;
        }

        private static int ReadIntField(object target, string field,
            int fallback)
        {
            if (target == null) return fallback;
            var info = target.GetType().GetField(field,
                BindingFlags.NonPublic | BindingFlags.Instance);
            return info?.GetValue(target) is int value ? value : fallback;
        }

        /// <summary>Número em PT (vírgula decimal), sem zeros à toa.</summary>
        private static string Format(float value, int decimals)
        {
            string format = decimals > 0 ? "0." + new string('#', decimals) : "0";
            return value.ToString(format,
                System.Globalization.CultureInfo.InvariantCulture)
                .Replace('.', ',');
        }

        private void SetStatus(string text)
        {
            if (m_View?.Status != null) m_View.Status.text = text;
        }

        // ------------------------------------------------------------------ bloqueio de entrada

        private void SetGameplayInputEnabled(bool enabled)
        {
            if (!enabled)
            {
                m_DisabledWhileOpen.Clear();
                if (m_View?.Root == null) return;
                var hudRoot = m_View.Root.parent;
                if (hudRoot == null) return;
                foreach (Behaviour b in
                         hudRoot.GetComponentsInChildren<Behaviour>(true))
                {
                    if (b == null || !b.enabled) continue;
                    if (b.transform.IsChildOf(m_View.Root)) continue; // nós
                    string typeName = b.GetType().Name;
                    bool isGameplayInput = false;
                    foreach (string name in GameplayInputTypeNames)
                        if (typeName == name) { isGameplayInput = true; break; }
                    // Botões fora da mochila (slots, medidor...): nada do
                    // jogo responde com a mochila aberta. A engrenagem fica
                    // acessível (checklist); se a personalização abrir, ela
                    // assume o bloqueio (ver Update).
                    if (!isGameplayInput && b is Button &&
                        b.gameObject.name != "SettingsGearButton")
                        isGameplayInput = true;
                    if (!isGameplayInput) continue;
                    b.enabled = false;
                    m_DisabledWhileOpen.Add(b);
                }
            }
            else
            {
                foreach (Behaviour b in m_DisabledWhileOpen)
                    if (b != null) b.enabled = true;
                m_DisabledWhileOpen.Clear();
            }
        }

        private static void ClearBridgeInput()
        {
            HudInputBridge.Move = Vector2.zero;
            HudInputBridge.SprintHeld = false;
            HudInputBridge.FireHeld = false;
            HudInputBridge.ConsumeLookDelta();
            // CrouchToggled é estado: abrir a mochila não levanta o jogador.
        }

        private static void EnsureReflection()
        {
            if (s_ReflectionReady) return;
            s_ReflectionReady = true;
            const BindingFlags flags =
                BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(WeaponController);
            s_ImplementationsField = type.GetField("m_WeaponImplementations", flags);
        }
    }
}
