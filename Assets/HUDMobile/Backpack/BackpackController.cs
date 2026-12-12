using System;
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
    ///   própria p/ não brigar com ela. Toda troca daqui valida o
    ///   índice contra o contrato/loadout atual e CONFERE o estado
    ///   depois (slot alvo, deslocada fora do card, punho preservado
    ///   ao mexer só nas secundárias) antes de anunciar no status —
    ///   sem arma fantasma "equipada" de punho ativo nem guardada de
    ///   índice que o contrato recusa. Decisão e conferência de
    ///   equipar leem o estado VIVO (LatestSnapshot), nunca a foto
    ///   fixada da rodada de Changed: chamado de dentro de um handler
    ///   que já trocou o card, ler o pin equiparia a arma errada
    ///   (guardada do pin já no card viraria troca interna) e
    ///   anunciaria falha de uma troca que aconteceu. A pintura dos
    ///   cartões segue o pin (a rodada final coalescida repinta).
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
    /// são desativados (inclusive os que nascem depois da abertura, via
    /// redescoberta no poll), toques em curso são soltos no bridge, a mira
    /// é desligada e o painel (por cima de tudo) reivindica os toques da
    /// sua área. Fechar devolve tudo. Só abre viva, com jogador local e
    /// fora do menu/pause; morrer, desconectar, abrir o menu ou trocar a
    /// geração do jogador local (respawn inclusive no mesmo objeto) com a
    /// mochila aberta FECHA no próprio controlador — sem depender só da
    /// guarda do módulo — e equipar/trocar item (dedo ou API) só vale
    /// aberta, viva, em Playing e na mesma geração da abertura: fora
    /// disso nada equipa e o painel fecha sem fantasma. A abertura
    /// revalida vida/menu/geração DEPOIS de cada passo que pode
    /// disparar handler síncrono (cancelar arrastos, RefreshWeapons,
    /// mostrar painel, reset, desligar controles, RefreshAll) e
    /// amarra a geração capturada antes deles: morrer/abrir o menu/
    /// renascer num handler não abre painel atrás da morte/do menu
    /// nem adota o spawn novo. Equipar/trocar revalida igual depois
    /// do RefreshWeapons e depois da ação do card (handler de
    /// Changed pode matar/abrir menu no meio), e ação que lança
    /// (handler de outro sistema) recoloca/repinta ou fecha antes
    /// de relançar. Sem loadout vivo (WeaponController ausente/
    /// desligado/despawnado/não-dono/fora do jogador atual ou
    /// WeaponCount 0, revalidado no gate da ação) nada equipa
    /// pelo contrato p/ aplicar fantasma no spawn seguinte —
    /// e o loadout é revalidado DEPOIS da ação e da leitura da
    /// foto de conferência, antes de anunciar: handler de
    /// Changed/leitura que despawna/desliga/destrói o
    /// WeaponController sem morte/menu/geração mudarem não
    /// gera anúncio de "equipada" sem ninguém p/ aplicar.
    /// Gesto/toque/seleção capturam a ÉPOCA da abertura
    /// (m_OpenEpoch, avança em todo fechar/abrir/re-Init): handler
    /// síncrono da repintura que fecha e REABRE (morte+respawn+
    /// abrir, menu que abre e fecha, Init+Open) não deixa o drop/
    /// toque da abertura anterior equipar/anunciar na nova — o
    /// enforce sozinho passaria, pois a nova abertura é utilizável.
    /// Arrastar guardada→card passa a foto da decisão ao
    /// EquipStoredToCore: card trocado num handler do refresh
    /// dele aborta sem equipar a guardada nova no lugar da
    /// arrastada. Open durante o cancelamento de arrastos também
    /// é barrado (como equipar/toque/Init já eram). O gesto amarra
    /// a foto do card/grade e da arma exibida no início do arrasto
    /// (m_DragCard): card/grade/display trocados durante o arrasto
    /// sem fechar o painel abortam o drop em vez de equipar/trocar
    /// a arma/item que entrou no slot/célula no lugar do cartão
    /// pegado.
    /// Transições têm trava: Open reentrante (handler da própria
    /// abertura ou do fechamento) não abre por cima, Init durante
    /// abertura/fechamento/cancelamento de arrastos/refresh/
    /// Update assenta depois deles (trocar a view no meio do
    /// laço deixava arrasto/pintura da view velha fantasma),
    /// equipar/trocar/toque durante o cancelamento de arrastos
    /// não muta por baixo dele, equipar/trocar
    /// reentrante (handler de Changed/refresh chamando Swap/Equip/
    /// Select/Item, ou Open/Init no meio da ação) não muta por
    /// baixo da ação externa nem reabre/adota view na vida nova —
    /// fechar (morte/menu) continua valendo no meio e a ação
    /// externa não anuncia sucesso depois dele, destroy/disable
    /// no meio da abertura aborta, e view sem root/pai ou com
    /// ancestral desligado não abre (IsOpen sem desligar entrada
    /// ou com painel invisível seria fantasma equipável pela
    /// API). Troca de
    /// jogador/geração também solta os caches de inventário/
    /// personalização e as seleções: quantidade/editor/seleção da
    /// vida anterior não viram item fantasma na nova, e item sem
    /// inventário (quantidade desconhecida) não aparece na grade.
    /// Upgrade mudo no fechamento (handler de passo que mata/
    /// respawna/abre o editor sem chamar CloseInternal) é
    /// recomputado a cada volta do laço de religar/reset — morte
    /// durante o reset comum não preserva agachado e editor aberto
    /// durante o religar recebe os controles em vez de entrada
    /// viva atrás dele. Desligar controles para no meio se um
    /// handler fechar/desativar/destruir (seguir prendia controle
    /// sem Update p/ recolher). Anúncio de equipar/dica só sai se
    /// o estado vivo ainda for a foto conferida, utilizável e com
    /// loadout vivo depois de toda leitura com handler
    /// (CanAnnounceEquip). Cache de inventário desligado não lê
    /// quantidade congelada, cache ativo fora do root atual é
    /// revalidado p/ o inventário deste HUD (rebuild/re-Init não
    /// lê quantidade do HUD anterior) e WeaponController morto
    /// na mesma geração é re-resolvido p/ um substituto vivo.
    /// Fechar (inclusive personalização por cima/OnDisable/OnDestroy/
    /// re-Init e Close já fechada) cancela o arrasto de todos os cartões
    /// (CancelAllDrags): cartão recolocado sem troca, destaque limpo
    /// e dedo esquecido — nenhum gesto sobrevive ao fechamento nem
    /// retoma ao reabrir/respawnar. Todo fechamento passa pelo mesmo
    /// CloseInternal, com cada passo contido (um passo que lança não
    /// impede esconder/religar/resetar os demais) e zera a ação em curso
    /// e a mira (ResetActionAndAimInput: ResetActionInput no fechamento
    /// comum/menu, ResetAllInput em morte/desconexão/geração trocada,
    /// sempre em sanduíche com HudAimState.Reset), p/ nenhum latch de
    /// tiro/corrida/mira/giro atravessar o fechamento e retomar sozinho
    /// com o dedo ainda abaixado.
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
    /// fazem/leem o mesmo que o dedo faz/vê — equipar/trocar pela API
    /// tem o mesmo gate do dedo (aberta, viva, Playing, mesma geração);
    /// inspecionar (equip: false) e ler slots valem fechada. Slots:
    /// 0 principal,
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
        private float m_NextCustomizeSearchAt;
        // Busca do inventário quando o cache morreu/desligou: teto
        // de 2/s p/ a grade não varrer a cena a cada célula.
        private float m_NextInventorySearchAt;

        private int m_RootSiblingIndex = -1;
        private int m_SelectedWeaponSlot = 0;
        // Qual guardada o cartão "NA MOCHILA" mostra (se houver >1).
        private int m_StoredPick;
        private int m_SelectedItemCell = -1;
        // CancelDrag de um cartão reentra aqui via
        // OnCardDropped(-10000,-10000) -> RefreshAll -> RefreshWeapons,
        // que pode detectar troca de jogador e pedir outro cancelamento
        // geral: a guarda corta a recursão (o laço externo já passa por
        // todos os cartões, então nada fica sem cancelar).
        private bool m_CancellingDrags;
        // Refresh/Update em curso: Init pedido por handler de
        // pintura/poll não troca a view no meio do laço externo
        // (que seguiria pintando/cancelando na view nova com
        // estado da velha); fica pendente e assenta no fim do
        // mais externo, como nas demais transições.
        private int m_RefreshDepth;
        private bool m_InUpdate;
        // Fechamento em curso: esconder o painel pode disparar o
        // OnDisable aninhado (se o controlador estiver sob o painel);
        // ele só cancela arrastos e NÃO repete o fechamento — senão
        // religaria os controles que o fechamento externo está
        // entregando à personalização (AdoptDisabledWhileOpen).
        private bool m_Closing;
        // Upgrade de um fechamento reentrante: se durante o fechamento
        // externo chegar um pedido mais forte (morte = ResetAll, ou
        // entrega à personalização), ele não se perde — o fechamento
        // externo adota o reset/entrega mais forte no passo final.
        private bool m_ClosingResetAll;
        private HudCustomizeController m_ClosingHandOff;
        // Abertura em curso: handler síncrono de um passo dela
        // (cancelar arrasto, mostrar painel, reset) que chame Open/
        // Toggle de novo não abre uma segunda vez por cima — sem a
        // trava, a abertura interna terminava de pé e a externa
        // seguia mexendo (sibling/controles/status) sobre ela, e
        // Open chamado de dentro do fechamento (m_Closing) era
        // desfeito pelo fechamento externo, deixando IsOpen true
        // com painel oculto e geração desamarrada (fantasma).
        private bool m_Opening;
        // Init em curso: Init/Open reentrantes de handler dela não
        // trocam/abrem a view debaixo dos passos externos (o Init
        // pendente assenta no fim; abrir aqui abria a view velha e
        // o InitNow trocava p/ a nova com IsOpen true = fantasma).
        private bool m_Initializing;
        // Close explícito durante a abertura, antes do IsOpen
        // virar true: aborta a abertura em vez de ela seguir e
        // abrir por cima do fechamento pedido no handler.
        private bool m_OpeningAborted;
        // Equipar/trocar em curso (Swap/Equip/item, do gate ao
        // anúncio): handler síncrono da ação/refresh (Changed,
        // reparo do LatestSnapshot, ligar cartão) que chame outra
        // ação, Open ou Init não muta/reabre/troca a view por
        // baixo da externa — sem a trava, a interna equipava e a
        // externa anunciava falha/seleção da foto velha, ou
        // fechava (morte) e reabria já na geração nova anunciando
        // a equipada da vida anterior no painel novo. Close NÃO é
        // barrado (morte/menu fecham no meio; o enforce pós-ação
        // cala o anúncio) e Init fica pendente p/ assentar no fim.
        private bool m_Equipping;
        // Init pedido durante abertura/fechamento: aplicar na hora
        // trocava a view debaixo dos passos externos (o fechamento
        // restaurava o sibling na view NOVA, a abertura mostrava o
        // painel novo sem amarrar). Fica pendente e roda quando a
        // transição termina, sobre o estado já assentado.
        private bool m_HasPendingInit;
        private BackpackView m_PendingInitView;
        // Destroy já passou: referência guardada por fora não
        // ressuscita o controlador (Init/Open pós-destroy não
        // assinam Changed nem abrem painel sem Update/OnDestroy
        // p/ recolher), e destroy no meio da abertura aborta ela.
        private bool m_Destroyed;
        // Geração do jogador local na abertura: equipar/trocar só vale
        // nela; geração trocada com o painel aberto fecha (respawn não
        // herda mochila, arrasto nem troca da vida anterior). O bool
        // separa "sem geração amarrada" de uma geração que por acaso
        // valha o sentinela (int.MinValue após 2^32 transições):
        // sentinela sozinho deixaria essa geração sem enforce.
        private int m_OpenGeneration = int.MinValue;
        private bool m_HasOpenGeneration;
        // Época da abertura: avança em todo fechamento, abertura e
        // re-Init. Gesto/toque/seleção capturam na entrada e
        // conferem depois de cada passo com handler síncrono —
        // fechar+reabrir no meio (nova vida/menu/Init) invalida o
        // gesto da abertura anterior mesmo com a nova utilizável
        // (o enforce, sozinho, aprovaria equipar nela).
        private long m_OpenEpoch;
        // Última geração vista em RefreshWeapons (troca de spawn mesmo
        // reusando o GameObject) e logs de erro de entrada uma vez por
        // episódio (o poll de redescoberta/retry não spamma).
        private int m_PlayerGeneration = int.MinValue;
        private bool m_InputErrorLogged;
        // Logs de falha de fechamento/cancelamento/reset uma vez
        // por episódio: o retry do Update (resíduo) repete o
        // fechamento a cada poll e logar toda vez spammava.
        private bool m_CloseErrorLogged;
        private bool m_CancelErrorLogged;
        private bool m_ResetErrorLogged;

        public bool IsOpen { get; private set; }

        public void Init(BackpackView view)
        {
            if (m_Destroyed)
            {
                // Pós-destroy não ressuscita: sem assinatura nova
                // nem view p/ um Open fantasma sem Update.
                WeaponCardState.Changed -= OnCardStateChanged;
                return;
            }
            if (m_Opening || m_Closing || m_Initializing ||
                m_Equipping || m_CancellingDrags ||
                m_RefreshDepth > 0 || m_InUpdate)
            {
                // Transição em curso: aplica quando ela assentar
                // (fim do Open/CloseInternal), sem trocar a view
                // debaixo dos passos externos. Último pedido vence.
                m_HasPendingInit = true;
                m_PendingInitView = view;
                return;
            }
            InitNow(view);
        }

        private void ApplyPendingInit()
        {
            // Só assenta fora de qualquer transição/laço externo:
            // quem chama no fim de uma transição interna (equipar
            // dentro do Update, fechar dentro do refresh) não
            // troca a view debaixo do laço que ainda vai seguir —
            // o fim do mais externo chama de novo.
            if (!m_HasPendingInit || m_Destroyed || m_Opening ||
                m_Closing || m_Initializing || m_Equipping ||
                m_CancellingDrags || m_RefreshDepth > 0 ||
                m_InUpdate) return;
            var view = m_PendingInitView;
            m_HasPendingInit = false;
            m_PendingInitView = null;
            try { InitNow(view); }
            catch (Exception e)
            {
                Debug.LogError("[HudMobile] Init pendente da mochila " +
                    $"lançou ao assentar a transição: {e}");
            }
        }

        private void InitNow(BackpackView view)
        {
            m_Initializing = true;
            try { InitNowBody(view); }
            finally
            {
                m_Initializing = false;
                // Init pedido por handler dos passos acima (inclusive
                // o que o CloseInternal interno assentaria cedo
                // demais, antes da troca de view) vale agora, por
                // cima desta view já assentada — nunca sobrescrito
                // pelo restante do Init externo.
                ApplyPendingInit();
            }
        }

        private void InitNowBody(BackpackView view)
        {
            // Re-init é um fechamento da view antiga: cancela todos os
            // arrastos, esconde o painel, devolve os controles e zera
            // ação/mira (CloseInternal) — sem isto IsOpen seguiria true
            // com o painel novo oculto e o bloqueio de entrada preso.
            // Na primeira Init (sem view/controles presos) é no-op.
            if (m_View != null || IsOpen || m_DisabledWhileOpen.Count > 0)
                CloseInternal(resetAll: IsDeadOrAbsentSafe());
            else
                CancelAllDrags();
            if (m_Destroyed)
            {
                // Destroy num handler do fechamento/cancelamento:
                // não troca a view nem reassina Changed pós-destroy.
                WeaponCardState.Changed -= OnCardStateChanged;
                return;
            }
            m_OpenEpoch++;
            m_View = view;
            m_Initialized = view != null;
            m_HighlightIndex = -1;
            // Seleção/pick da view anterior não apontam p/ a nova.
            m_SelectedWeaponSlot = 0;
            m_StoredPick = 0;
            m_SelectedItemCell = -1;
            // View nova pode morar sob outro root: o cache de
            // inventário revalida já na próxima leitura (ver
            // ItemQuantity), sem esperar o teto de busca vencer
            // lendo quantidade do HUD anterior.
            m_NextInventorySearchAt = 0f;
            m_OpenGeneration = int.MinValue;
            m_HasOpenGeneration = false;
            try
            {
                if (m_View?.Panel != null) m_View.Panel.SetActive(false);
            }
            catch (Exception e)
            {
                Debug.LogError("[HudMobile] Esconder o painel na Init " +
                    $"da mochila lançou: {e}");
            }
            if (m_Destroyed)
            {
                // Destroy no OnDisable do SetActive(false) acima.
                m_Initialized = false;
                WeaponCardState.Changed -= OnCardStateChanged;
                return;
            }
            // Card mudou (troca/punho/equipar): cartões refletem na hora.
            // O poll de 0,1 s continua como rede de segurança. Init(null)
            // desassina: sem view não há o que refrescar nem assinatura
            // fantasma até o OnDestroy.
            WeaponCardState.Changed -= OnCardStateChanged;
            if (m_Initialized)
                WeaponCardState.Changed += OnCardStateChanged;
        }

        private void OnCardStateChanged()
        {
            // Repintar pode disparar handler (ligar cartão) que
            // mata/abre menu/editor: enforce no finally fecha já,
            // sem esperar o Update com o painel atrás da morte.
            if (IsOpen && m_Initialized) RefreshAllAndEnforce();
        }

        private void OnDestroy()
        {
            m_Destroyed = true;
            m_HasPendingInit = false;
            m_PendingInitView = null;
            WeaponCardState.Changed -= OnCardStateChanged;
            // Destruir aberto também é fechamento: mesmo sem OnDisable
            // antes (destroy direto), nenhum arrasto, controle preso
            // nem latch de ação/mira sobrevive ao controlador. Se o
            // OnDisable já fechou, é a segunda chamada idempotente.
            CloseInternal(resetAll: IsDeadOrAbsentSafe());
        }

        // ------------------------------------------------------------------ abrir/fechar

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            // Reentrante (handler de passo da própria abertura ou
            // do fechamento) e pós-destroy: não abre por cima da
            // transição — quem chamou pode abrir de novo quando
            // ela assentar; abrir aqui deixava fantasma (ver
            // m_Opening).
            if (m_Opening || m_Closing || m_Initializing ||
                m_Equipping || m_CancellingDrags || m_Destroyed) return;
            m_Opening = true;
            m_OpeningAborted = false;
            try
            {
                OpenNow();
            }
            finally
            {
                m_Opening = false;
                m_OpeningAborted = false;
                ApplyPendingInit();
            }
        }

        private void OpenNow()
        {
            if (IsOpen || !m_Initialized || !isActiveAndEnabled) return;
            // Fail-closed no próprio controlador (não só no botão/guarda
            // do módulo): morto, sem jogador, menu/pause ou
            // personalização aberta não abre painel fantasma atrás do
            // menu/da tela de morte, nem desliga controles à toa.
            if (!CanOpenNow())
            {
                // Fechamento inteiro, não só cancelar/resetar:
                // resíduo de fechamento por fora (painel visível,
                // controle preso na lista) não pode sobreviver a
                // uma abertura recusada por morte/menu/editor —
                // era painel fantasma até o retry do Update (que
                // nem roda se um ancestral estiver desligado).
                CloseInternal(resetAll: IsDeadOrAbsentSafe());
                return;
            }
            // Geração de quem pediu a abertura, capturada ANTES de
            // qualquer passo com handler síncrono: é ela que a
            // abertura amarra — renascer num handler do cancelamento/
            // RefreshWeapons não adota o painel p/ o spawn novo.
            int openGeneration = HudLocalPlayer.Generation;
            // Grade nasce com busca fresca de inventário (cache
            // desligado de um HUD anterior não esconde item vivo
            // atrás do teto de busca).
            m_NextInventorySearchAt = 0f;
            // Nenhum gesto de antes da abertura (fechamento por fora
            // que pulou o CancelAllDrags, dedo ainda abaixado) retoma
            // no painel novo: abrir também é borda de cancelamento.
            CancelAllDrags();
            // Revalida depois do cancelamento: handler síncrono pode
            // ter matado o jogador, aberto menu/personalização ou
            // trocado a geração entre o CanOpenNow e aqui — sem isto
            // a abertura seguia e só o Update seguinte fecharia,
            // com painel/controles mexidos atrás da morte/do menu.
            if (m_OpeningAborted ||
                HudLocalPlayer.Generation != openGeneration ||
                !CanOpenNow())
            {
                // Idem: abortar a abertura recolhe resíduo pelo
                // caminho único (esconde/entrega/religa/reset).
                CloseInternal(resetAll: IsDeadOrAbsentSafe() ||
                    HudLocalPlayer.Generation != openGeneration);
                return;
            }
            IsOpen = true;
            m_OpenEpoch++;
            try
            {
                RefreshWeapons();
                if (!IsOpen)
                {
                    // Handler síncrono fechou no meio da abertura:
                    // não seguir abrindo por cima do fechamento
                    // (painel visível/controles desligados com
                    // IsOpen false = fantasma que o Update, se este
                    // controlador foi desativado no caminho, nem
                    // recolhe). Limpa o resíduo e desiste.
                    CloseInternal(resetAll: IsDeadOrAbsentSafe());
                    return;
                }
                // RefreshWeapons também dispara handler (cancelar
                // arrasto da troca de spawn): mesma revalidação, com
                // o painel ainda oculto (EnforceUsableOrClose exige
                // painel visível, então aqui é CanOpenNow + geração).
                if (HudLocalPlayer.Generation != openGeneration ||
                    !CanOpenNow())
                {
                    CloseInternal(resetAll: IsDeadOrAbsentSafe() ||
                        HudLocalPlayer.Generation != openGeneration);
                    return;
                }
                // Amarra a abertura a este spawn: qualquer troca de
                // geração depois fecha em vez de herdar o painel.
                m_OpenGeneration = openGeneration;
                m_HasOpenGeneration = true;
                // Começa nos atributos da principal do card (equipada, ou a
                // que volta ao rearmar se estiver de punho).
                m_SelectedWeaponSlot = 0;
                m_StoredPick = 0;
                m_SelectedItemCell = -1;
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
                ResetActionAndAimInput();
                SetGameplayInputEnabled(false);
                if (!IsOpen)
                {
                    // Fechou (morte/menu/personalização/disable) num
                    // handler síncrono do reset/desligar: o painel já
                    // foi escondido pelo fechamento, mas os passos
                    // acima podem ter religado resíduo depois dele —
                    // recolhe sem reabrir nem anunciar abertura.
                    CloseInternal(resetAll: IsDeadOrAbsentSafe());
                    return;
                }
                // Mostrar painel/reset/desligar controles também
                // disparam handler síncrono (OnEnable, assinante da
                // mira): morreu/abriu menu/editor/geração trocou sem
                // ninguém fechar ainda, o Enforce fecha já com a
                // semântica certa (ResetAll/entrega ao editor) em
                // vez de anunciar abertura atrás da morte/do menu.
                if (!EnforceUsableOrClose(refreshCustomize: true))
                    return;
                RefreshAll();
                if (!IsOpen)
                {
                    // Geração trocou no RefreshAll final e ele já
                    // fechou limpo; só garante que nada do passo
                    // final ficou por cima do fechamento.
                    CloseInternal(resetAll: IsDeadOrAbsentSafe());
                    return;
                }
                // Status DEPOIS da repintura: handler dela pode ter
                // equipado/desarmado e o texto lido antes anunciava
                // punho/guardada que já não são o estado vivo.
                SetStatus(OpenStatusText());
                // RefreshAll liga/desliga cartões (OnEnable) e a
                // leitura do status pode disparar reparo: mesma
                // revalidação final antes de anunciar a abertura.
                if (!EnforceUsableOrClose(refreshCustomize: true))
                    return;
            }
            catch
            {
                // Abertura pela metade não fica fantasma (IsOpen true com
                // painel oculto ou controles presos): fecha limpo pelo
                // caminho único e relança p/ quem chamou enxergar.
                CloseInternal(resetAll: IsDeadOrAbsentSafe());
                throw;
            }
            // Um handler síncrono pode ter fechado no meio da abertura
            // (morte/menu): não anuncia abertura que não ficou de pé.
            if (IsOpen) Debug.Log("[HudMobile] Mochila aberta.");
        }

        public void Close()
        {
            if (m_Opening) m_OpeningAborted = true;
            bool wasOpen = IsOpen;
            // Mesmo já fechada, roda o fechamento inteiro: gesto,
            // painel visível, controle preso ou latch podem ter
            // sobrevivido a um fechamento por fora (painel escondido
            // sem passar por aqui) e nada disso pode ficar fantasma.
            // Morto/sem jogador usa a semântica de morte (ResetAll).
            CloseInternal(resetAll: IsDeadOrAbsentSafe());
            if (wasOpen) Debug.Log("[HudMobile] Mochila fechada.");
        }

        /// <summary>
        /// ÚNICO caminho de fechamento (Close, morte/menu/desconexão/
        /// geração trocada no Update, personalização por cima,
        /// OnDisable, OnDestroy e re-Init): IsOpen=false ANTES de
        /// cancelar (o RefreshAll reentrante não aceita toque/arrasto
        /// novo e o cartão volta p/ a célula/slot ainda com o painel
        /// visível — o OnDisable dos cartões no SetActive(false) vira
        /// segunda chamada idempotente), cancela TODOS os arrastos,
        /// esconde o painel, restaura a ordem do root, religa os
        /// controles — ou os entrega à personalização
        /// (<paramref name="handOffTo"/>), que vira dona do bloqueio —
        /// e zera ação/mira por último. CADA passo é contido: um passo
        /// que lança (painel destruído, Adopt/religar com erro) não
        /// impede os demais — sem isto, exceção ao esconder deixava os
        /// controles presos e exceção ao religar deixava o latch vivo.
        /// Não relança (teardown seguro); o primeiro erro é logado.
        /// Controle que não religou/entregou fica na lista p/ o retry
        /// do Update. Idempotente.
        /// </summary>
        private void CloseInternal(
            HudCustomizeController handOffTo = null, bool resetAll = false)
        {
            if (m_Closing)
            {
                // Reentrante (OnDisable aninhado do SetActive(false),
                // morte detectada no meio do fechamento): só cancela
                // arrastos e registra o pedido mais forte — repetir o
                // fechamento religaria os controles que o externo está
                // entregando à personalização, e ignorar o pedido
                // perderia o ResetAll da morte/a entrega.
                if (resetAll) m_ClosingResetAll = true;
                if (handOffTo != null) m_ClosingHandOff = handOffTo;
                CancelAllDrags();
                return;
            }
            IsOpen = false;
            m_OpenEpoch++;
            m_Closing = true;
            m_ClosingResetAll = resetAll;
            m_ClosingHandOff = handOffTo;
            Exception firstFailure = null;
            try
            {
                RunCloseStep(CancelAllDrags, ref firstFailure);
                RunCloseStep(() =>
                {
                    if (m_View?.Panel != null)
                        m_View.Panel.SetActive(false);
                }, ref firstFailure);
                RunCloseStep(RestoreRootSiblingIndex, ref firstFailure);
                // Religar/entregar + reset em laço curto: pedido mais
                // forte que chega TARDE (ResetAll da morte detectada
                // num handler do próprio reset final, entrega à
                // personalização aberta num OnEnable ao religar) não
                // se perde no finally — sem o laço, o upgrade
                // registrado em m_ClosingResetAll/m_ClosingHandOff
                // depois do passo que o consumiria era apagado sem
                // rodar (agachar atravessava a morte; controle
                // religado ficava vivo atrás do editor). Cada volta
                // só roda o que o upgrade pede, sempre terminando em
                // reset (latch religado por OnEnable/Adopt morre
                // aqui); teto contra handler em ping-pong.
                bool controlsSettled = false;
                bool controlsStepFailed = false;
                bool controlsRelit = false;
                bool appliedResetAll = false;
                int appliedResetGeneration = int.MinValue;
                HudCustomizeController appliedHandOff = null;
                for (int pass = 0; pass < 4; pass++)
                {
                    // Upgrade nem sempre é REGISTRADO: handler de um
                    // passo pode matar/respawnar/abrir o editor sem
                    // chamar CloseInternal de novo — só o estado
                    // muda. Recomputar morte/geração/editor a cada
                    // volta pega esse upgrade mudo: sem isto, morrer
                    // durante o reset comum preservava o agachado
                    // (ResetAction) através da morte e editor aberto
                    // durante o religar (ele pulou os controles
                    // ainda desligados; o laço religou o resto atrás
                    // dele) ficava com entrada viva e nenhum resíduo
                    // p/ o Update recolher. A busca do editor só
                    // força depois de religar (antes disso o passo
                    // de controles já a faz quando há lista).
                    bool wantResetAll = m_ClosingResetAll ||
                        IsDeadOrAbsentSafe() ||
                        OpenGenerationChangedSafe();
                    HudCustomizeController wantHandOff =
                        m_ClosingHandOff;
                    if (wantHandOff == null && controlsRelit)
                    {
                        HudCustomizeController customize;
                        try { customize = RefreshCustomizeCache(); }
                        catch (Exception) { customize = m_Customize; }
                        if (customize != null && customize.IsOpen)
                            wantHandOff = customize;
                    }
                    bool needControls = (!controlsSettled &&
                            !controlsStepFailed) ||
                        (!controlsStepFailed &&
                         wantHandOff != null &&
                         wantHandOff != appliedHandOff);
                    // ResetAll aplicado vale p/ a geração em que
                    // rodou: respawn durante o próprio reset pede
                    // outra volta, senão o latch religado pelo
                    // handler do reset atravessa p/ a vida nova.
                    bool needReset = pass == 0 || needControls ||
                        (wantResetAll && (!appliedResetAll ||
                         CurrentGenerationSafe() !=
                             appliedResetGeneration));
                    if (!needControls && !needReset) break;
                    bool controlsFailed = false;
                    if (needControls)
                    {
                        Exception before = firstFailure;
                        RunCloseStep(() =>
                        {
                            var handOff = wantHandOff ??
                                m_ClosingHandOff;
                            if (handOff == null &&
                                m_DisabledWhileOpen.Count > 0)
                            {
                                // Fechamento comum com a
                                // personalização JÁ aberta por cima
                                // (morte/menu no mesmo frame em que
                                // ela abriu, antes do hand-off do
                                // Update): entregar a ela em vez de
                                // religar os controles atrás do
                                // editor — ela pulou os já desligados
                                // ao abrir, então não são dela ainda.
                                // Busca que lança aqui não pode
                                // pular o religar/entregar: cai
                                // p/ o cache conhecido.
                                HudCustomizeController customize;
                                try
                                {
                                    customize =
                                        RefreshCustomizeCache();
                                }
                                catch (Exception)
                                {
                                    customize = m_Customize;
                                }
                                if (customize != null &&
                                    customize.IsOpen)
                                    handOff = customize;
                            }
                            if (handOff != null)
                            {
                                if (controlsRelit && handOff.IsOpen &&
                                    m_DisabledWhileOpen.Count == 0)
                                {
                                    // Entrega tardia depois de já ter
                                    // religado: redesliga p/ ter o
                                    // que entregar (senão o Adopt de
                                    // lista vazia deixava tudo vivo
                                    // atrás do editor).
                                    SetGameplayInputEnabled(false);
                                }
                                // Só limpa a lista depois da entrega
                                // aceita: Adopt que lança mantém a
                                // lista p/ retry (Update) em vez de
                                // esquecer controle preso.
                                handOff.AdoptDisabledWhileOpen(
                                    m_DisabledWhileOpen);
                                m_DisabledWhileOpen.Clear();
                                appliedHandOff = handOff;
                                controlsRelit = false;
                            }
                            else
                            {
                                SetGameplayInputEnabled(true);
                                controlsRelit = true;
                            }
                            controlsSettled = true;
                        }, ref firstFailure);
                        controlsFailed = firstFailure != before;
                    }
                    // Depois de religar/entregar: latch religado por
                    // OnEnable de controle também morre aqui. Morte/
                    // respawn num handler do passo de controles entra
                    // já nesta volta (recomputado, não só registrado).
                    bool useResetAll = wantResetAll ||
                        m_ClosingResetAll || IsDeadOrAbsentSafe() ||
                        OpenGenerationChangedSafe();
                    RunCloseStep(
                        () => ResetActionAndAimInput(useResetAll),
                        ref firstFailure);
                    appliedResetAll = useResetAll;
                    appliedResetGeneration = CurrentGenerationSafe();
                    // Passo de controles que lançou não repete já
                    // (retry é do Update); upgrade de ResetAll que
                    // chegou durante o reset ainda roda na volta
                    // seguinte, sem repetir o passo que falhou.
                    if (controlsFailed) controlsStepFailed = true;
                }
            }
            finally
            {
                m_Closing = false;
                m_ClosingResetAll = false;
                m_ClosingHandOff = null;
                m_OpenGeneration = int.MinValue;
                m_HasOpenGeneration = false;
                // Init pedido no meio do fechamento assenta agora,
                // sobre a view antiga já fechada (não debaixo dos
                // passos acima). Se uma abertura/equipar externa
                // ainda está em curso (fechamento dentro dela —
                // morte no meio da ação), quem aplica é o fim dela:
                // trocar a view aqui deixava a ação externa
                // pintando/anunciando na view nova.
                if (!m_Opening && !m_Initializing && !m_Equipping)
                    ApplyPendingInit();
            }
            if (firstFailure != null)
            {
                if (!m_CloseErrorLogged)
                {
                    m_CloseErrorLogged = true;
                    Debug.LogError("[HudMobile] Passo do fechamento da " +
                        "mochila lançou; demais passos rodaram (sem " +
                        $"fantasma): {firstFailure}");
                }
            }
            else m_CloseErrorLogged = false;
        }

        private static void RunCloseStep(Action step,
            ref Exception firstFailure)
        {
            try { step(); }
            catch (Exception e) { firstFailure ??= e; }
        }

        /// <summary>
        /// Cancela o gesto de TODOS os cartões (armas e itens), sem
        /// trocar nada de lugar: quem estava arrastando volta p/ a
        /// célula/slot via OnCardDropped(-10000,-10000) ("soltou fora"),
        /// quem só tinha o dedo abaixado esquece o dono e o clique
        /// seguinte é suprimido. Idempotente, contido (cartão que lança
        /// não poupa os demais nem aborta quem chamou) e seguro com o
        /// painel fechado, sem jogador ou sem view. Chamado em todo
        /// fechamento (CloseInternal), ao trocar de jogador/geração
        /// (RefreshWeapons) e ao ir p/ segundo plano — nenhum arrasto
        /// sobrevive a esses eventos.
        /// </summary>
        private void CancelAllDrags()
        {
            if (m_CancellingDrags) return;
            // Foto do gesto também morre aqui: fechar/morte/foco/
            // troca de spawn não deixam captura p/ um drop tardio
            // validar contra o estado de outro gesto.
            ClearDragCapture();
            if (m_View == null)
            {
                m_HighlightIndex = -1; // sem view, sem destaque fantasma
                return;
            }
            m_CancellingDrags = true;
            Exception firstFailure = null;
            try
            {
                for (int i = 0; i < WeaponSlotCount; i++)
                {
                    try { m_View.WeaponSlots[i]?.Draggable?.CancelDrag(); }
                    catch (Exception e) { firstFailure ??= e; }
                }
                for (int i = 0; i < GridCellCount; i++)
                {
                    try { m_View.ItemCells[i]?.Draggable?.CancelDrag(); }
                    catch (Exception e) { firstFailure ??= e; }
                }
            }
            finally
            {
                m_CancellingDrags = false;
            }
            // Destaque órfão (sem arrasto p/ disparar o OnCardDropped
            // que o limpa, ou índice já perdido) também não sobrevive:
            // repinta as bordas no estado normal, mesmo sem inicializar.
            try
            {
                m_HighlightIndex = -1;
                RefreshWeaponCards();
                RefreshItemCells();
            }
            catch (Exception e) { firstFailure ??= e; }
            if (firstFailure != null)
            {
                if (!m_CancelErrorLogged)
                {
                    m_CancelErrorLogged = true;
                    Debug.LogError("[HudMobile] Cancelar arrastos da " +
                        "mochila lançou; todos foram " +
                        $"tentados: {firstFailure}");
                }
            }
            else m_CancelErrorLogged = false;
            // Pintar as bordas pode disparar handler que mata/
            // abre menu/editor: fecha já, sem painel atrás da
            // morte/do menu até o Update. Na abertura não: o
            // painel ainda oculto reprovaria o enforce e fecharia
            // a abertura à toa — lá o OpenNow revalida logo depois.
            if (IsOpen && !m_Opening)
            {
                try { EnforceUsableOrClose(refreshCustomize: true); }
                catch (Exception e)
                {
                    Debug.LogError("[HudMobile] Enforce após " +
                        $"cancelar arrastos da mochila lançou: {e}");
                }
            }
            // Init pedido por handler do cancelamento assenta
            // agora; se uma transição externa segue em curso, as
            // guardas do ApplyPendingInit seguram p/ o fim dela.
            ApplyPendingInit();
        }

        /// <summary>
        /// Jogador local morto: estado inativo ou vida zerada com máximo
        /// conhecido — mesma leitura do BackpackDraggable/DeathHud.
        /// Vida indisponível (max 0, ex.: spawnando) não é morte, e sem
        /// jogador quem trata é o caminho de desconexão (!Exists).
        /// </summary>
        private static bool IsLocalPlayerDead()
        {
            var state = HudLocalPlayer.State;
            if (state != null && !state.IsActive) return true;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return maxHealth > 0f && health <= 0f;
        }

        /// <summary>Morto ou sem jogador; predicado que lança = false
        /// (ResetAction, sem levantar o agachado por erro de leitura —
        /// mesmo critério da guarda do módulo).</summary>
        private static bool IsDeadOrAbsentSafe()
        {
            try { return !HudLocalPlayer.Exists || IsLocalPlayerDead(); }
            catch (Exception) { return false; }
        }

        /// <summary>Geração atual; leitura que lança = sentinela
        /// (comparações de "mudou" caem p/ o caminho registrado).</summary>
        private static int CurrentGenerationSafe()
        {
            try { return HudLocalPlayer.Generation; }
            catch (Exception) { return int.MinValue; }
        }

        /// <summary>A geração amarrada na abertura já trocou
        /// (respawn/nova sessão durante um passo síncrono)?</summary>
        private bool OpenGenerationChangedSafe() =>
            m_HasOpenGeneration &&
            CurrentGenerationSafe() != m_OpenGeneration;

        /// <summary>
        /// Redescobre a personalização preferindo uma ABERTA: cache
        /// de um editor antigo já fechado (HUD reconstruído na mesma
        /// geração, editor novo aberto) não pode esconder o editor
        /// de verdade — equipar atrás dele era o furo do cache
        /// não-null. Só nas bordas de ação (aloca o array); por
        /// frame/arrasto vale o cache. Inclui inativos: editor
        /// aberto com o objeto desligado por fora continua dono
        /// do bloqueio até fechar.
        /// </summary>
        private HudCustomizeController RefreshCustomizeCache(
            bool force = true)
        {
            // Poll do Update não varre a cena a cada 0,1 s: sem
            // força, no máximo 2 buscas/s (editor novo aberto é
            // pego no poll seguinte e, antes de equipar, a borda
            // de ação força a busca de qualquer jeito).
            if (!force &&
                Time.unscaledTime < m_NextCustomizeSearchAt)
                return m_Customize;
            m_NextCustomizeSearchAt = Time.unscaledTime + 0.5f;
            HudCustomizeController first = null;
            HudCustomizeController firstOpen = null;
            var hudRoot = m_View?.Root != null
                ? m_View.Root.parent : null;
            foreach (var candidate in FindObjectsByType
                         <HudCustomizeController>(
                             FindObjectsInactive.Include,
                             FindObjectsSortMode.None))
            {
                if (candidate == null) continue;
                if (candidate.IsOpen)
                {
                    // Aberta sob o MESMO root do HUD vence na
                    // hora: editor aberto de um HUD anterior ainda
                    // na cena não pode receber a entrega dos
                    // controles deste HUD (nem bloquear no lugar
                    // do editor de verdade). Sem nenhuma sob o
                    // root, vale qualquer aberta (bloqueio).
                    if (hudRoot != null &&
                        candidate.transform.IsChildOf(hudRoot))
                    {
                        m_Customize = candidate;
                        return candidate;
                    }
                    if (firstOpen == null) firstOpen = candidate;
                }
                if (first == null) first = candidate;
            }
            if (firstOpen != null)
            {
                m_Customize = firstOpen;
                return firstOpen;
            }
            // Nenhuma aberta: mantém o cache conhecido se ele ainda
            // existe (identidade p/ entrega futura), senão o 1º.
            if (m_Customize == null) m_Customize = first;
            return m_Customize;
        }

        /// <summary>
        /// View capaz de abrir de verdade: painel e root existem,
        /// painel dentro do root, root dentro do HUD (pai p/
        /// desligar os controles) e a cadeia acima do painel
        /// ativa. Sem isto, abrir com root/pai ausente ou ancestral
        /// desligado ligava IsOpen sem desligar entrada nenhuma
        /// (ou com o painel invisível) e equipar pela API valia
        /// atrás de um painel que ninguém vê — fantasma.
        /// </summary>
        private bool HasUsableView()
        {
            if (!m_Initialized || m_Destroyed ||
                !isActiveAndEnabled || m_View?.Panel == null ||
                m_View.Root == null || m_View.Root.parent == null ||
                !m_View.Root.gameObject.activeInHierarchy ||
                m_View.Panel.transform == m_View.Root ||
                !m_View.Panel.transform.IsChildOf(m_View.Root))
                return false;
            for (var t = m_View.Panel.transform.parent;
                 t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf) return false;
                if (t == m_View.Root) break;
            }
            return true;
        }

        /// <summary>
        /// Pode abrir agora: jogador local vivo, fora do menu/pause e
        /// sem a personalização aberta por cima. Fail-closed: predicado
        /// que lança = não abre.
        /// </summary>
        private bool CanOpenNow()
        {
            try
            {
                if (!HasUsableView() ||
                    !HudLocalPlayer.Exists || IsLocalPlayerDead() ||
                    !GameManager.IsGameplayInputAllowed)
                    return false;
                var customize = RefreshCustomizeCache();
                return customize == null || !customize.IsOpen;
            }
            catch (Exception e)
            {
                Debug.LogError("[HudMobile] Predicado de abertura da " +
                    $"mochila lançou; fail-closed: {e}");
                return false;
            }
        }

        /// <summary>
        /// Painel utilizável p/ equipar/trocar/inspecionar agora:
        /// aberto, vivo, em Playing, na geração da abertura e sem a
        /// personalização aberta por cima. Se está aberto mas
        /// inutilizável (morreu, menu, desconectou, geração trocou,
        /// painel escondido por fora, editor aberto), FECHA limpo já
        /// — com ResetAll em morte/desconexão/geração e entregando os
        /// controles ao editor quando ele está aberto — em vez de
        /// deixar a ação cair num estado fantasma, equipar atrás do
        /// editor (drop/API no mesmo frame em que ele abriu, antes
        /// do Update entregar) ou o painel aberto atrás do menu/da
        /// morte. Fechado só devolve false (quem chama decide se
        /// inspecionar fechado é permitido; equipar nunca é).
        /// <paramref name="refreshCustomize"/>: nas bordas de ação
        /// (abrir, equipar, trocar item, toque — frequência baixa),
        /// redescobre a personalização preferindo uma aberta:
        /// editor criado/aberto depois da mochila (cache null ou
        /// de um editor antigo fechado) e antes do poll do Update
        /// não pode receber equipar atrás dele. Nos caminhos por
        /// frame/arrasto fica só o objeto conhecido, sem Find.
        /// </summary>
        private bool EnforceUsableOrClose(
            bool refreshCustomize = false)
        {
            if (!IsOpen) return false;
            bool deadOrAbsent;
            bool generationChanged;
            bool customizeOpen;
            bool usable;
            try
            {
                deadOrAbsent = !HudLocalPlayer.Exists ||
                    IsLocalPlayerDead();
                generationChanged = m_HasOpenGeneration &&
                    HudLocalPlayer.Generation != m_OpenGeneration;
                if (refreshCustomize) RefreshCustomizeCache();
                // Destruído compara == null e não bloqueia.
                customizeOpen = m_Customize != null && m_Customize.IsOpen;
                // activeInHierarchy, não activeSelf: ancestral
                // desligado por fora esconde o painel sem passar
                // pelo fechamento — equipar atrás dele é fantasma.
                // Controlador desligado/destruído idem (disable no
                // meio da abertura, antes do IsOpen, não tinha
                // OnDisable p/ fechar o que ainda não abriu).
                usable = !deadOrAbsent && !generationChanged &&
                    !customizeOpen && m_Initialized && !m_Destroyed &&
                    isActiveAndEnabled &&
                    GameManager.IsGameplayInputAllowed &&
                    m_View?.Panel != null &&
                    m_View.Panel.activeInHierarchy &&
                    m_View.Root != null && m_View.Root.parent != null &&
                    m_View.Root.gameObject.activeInHierarchy &&
                    m_View.Panel.transform != m_View.Root &&
                    m_View.Panel.transform.IsChildOf(m_View.Root);
            }
            catch (Exception e)
            {
                // Sem leitura confiável não equipa nem mantém aberto.
                Debug.LogError("[HudMobile] Predicado de uso da " +
                    $"mochila lançou; fechando fail-closed: {e}");
                CloseInternal(resetAll: IsDeadOrAbsentSafe());
                return false;
            }
            if (usable) return true;
            CloseInternal(
                handOffTo: customizeOpen ? m_Customize : null,
                resetAll: deadOrAbsent || generationChanged);
            return false;
        }

        private void Update()
        {
            // Init pedido por handler do poll assenta no fim do
            // Update, não no meio dele (ver m_InUpdate).
            m_InUpdate = true;
            try { UpdateBody(); }
            finally
            {
                m_InUpdate = false;
                ApplyPendingInit();
            }
        }

        private void UpdateBody()
        {
            if (IsOpen)
            {
                // Morte/menu/desconexão/geração/painel escondido por
                // fora fecham no frame, sem esperar o poll de 0,1 s —
                // dedo parado atrás do menu/da morte não gera evento
                // de drag e um drop nesse intervalo não pode trocar
                // nada. (A guarda do módulo faz o mesmo; aqui é a rede
                // do próprio controlador se ela estiver desligada.)
                if (!EnforceUsableOrClose()) return;
                // Engrenagem acessível: personalização aberta por cima
                // fecha a mochila entregando os controles desligados
                // ao editor (dono único do bloqueio), sem religar nada
                // atrás dele. Conhecida, checa todo frame; a busca do
                // objeto fica no poll.
                if (m_Customize != null && m_Customize.IsOpen)
                {
                    CloseInternal(handOffTo: m_Customize);
                    return;
                }
                if (Time.unscaledTime < m_NextPoll) return;
                m_NextPoll = Time.unscaledTime + PollInterval;
                RefreshCustomizeCache(force: false);
                if (m_Customize != null && m_Customize.IsOpen)
                {
                    CloseInternal(handOffTo: m_Customize);
                    return;
                }
                // Época desta abertura: handler síncrono de qualquer
                // passo do poll que fecha+reabre (morte+respawn,
                // menu, Init+Open) invalida os passos restantes —
                // sem isto, info/atributos capturados p/ a abertura
                // anterior pintavam sobre a nova (que já se pintou
                // no Open) até o poll seguinte. O enforce vai no
                // finally (mesmo padrão do RefreshAllAndEnforce):
                // exceção num passo de pintura não pode pular o
                // fechamento por morte/menu/editor detectado nele.
                long pollEpoch = m_OpenEpoch;
                try
                {
                    // Controle de entrada que nasceu depois da abertura
                    // também desliga (redescoberta acumulativa, sem perder
                    // quem já estava desligado).
                    SetGameplayInputEnabled(false);
                    if (!IsOpen)
                    {
                        // Fechou num handler do desligar (morte/menu/
                        // editor/disable): recolhe qualquer resíduo já
                        // (o fechamento comum entrega ao editor se ele
                        // abriu) em vez de pintar painel fechado e só
                        // recolher no poll seguinte.
                        CloseInternal(resetAll: IsDeadOrAbsentSafe());
                        return;
                    }
                    if (pollEpoch != m_OpenEpoch) return;
                    RefreshWeapons();
                    if (!IsOpen || pollEpoch != m_OpenEpoch) return;
                    RefreshWeaponCards();
                    if (!IsOpen || pollEpoch != m_OpenEpoch) return;
                    RefreshItemCells();
                    if (!IsOpen || pollEpoch != m_OpenEpoch) return;
                    RefreshCapacity();
                    if (!IsOpen || pollEpoch != m_OpenEpoch) return;
                    // Info/atributos no mesmo poll: quantidade que muda
                    // com o painel aberto (outro sistema consome/repõe
                    // item) ou arma do slot selecionado que troca sem
                    // Changed do card (controller substituto re-resolvido
                    // no RefreshWeapons acima) deixava título/quantidade
                    // do item e atributos da arma anterior defasados por
                    // tempo indeterminado — células/capacidade novas ao
                    // lado de info velha, até um toque forçar RefreshAll.
                    RefreshAttributes();
                    if (!IsOpen || pollEpoch != m_OpenEpoch) return;
                    RefreshItemInfo();
                }
                finally
                {
                    // Handler síncrono de desligar/repintar pode ter
                    // matado/aberto menu/editor neste poll: fecha já,
                    // sem um frame de painel atrás da morte/do menu.
                    if (IsOpen)
                        EnforceUsableOrClose(refreshCustomize: true);
                }
                return;
            }
            // Fechada com resíduo (painel visível por fora ou controle
            // que não religou/entregou num fechamento com erro): retry
            // do fechamento no ritmo do poll — sem resetar a entrada
            // todo frame se o resíduo persistir. Com a personalização
            // aberta, entrega a ela em vez de religar atrás do editor.
            bool residue = (m_View?.Panel != null &&
                    m_View.Panel.activeSelf) ||
                m_DisabledWhileOpen.Count > 0;
            if (!residue || Time.unscaledTime < m_NextPoll) return;
            m_NextPoll = Time.unscaledTime + PollInterval;
            if (m_DisabledWhileOpen.Count > 0)
            {
                RefreshCustomizeCache(force: false);
                if (m_Customize != null && m_Customize.IsOpen)
                {
                    CloseInternal(handOffTo: m_Customize);
                    return;
                }
            }
            CloseInternal(resetAll: IsDeadOrAbsentSafe());
        }

        private void OnEnable()
        {
            // Religado com resíduo de abertura (disable que não passou
            // pelo OnDisable daqui): mesmo enforce do Update, já.
            if (IsOpen) EnforceUsableOrClose(refreshCustomize: true);
            else if ((m_View?.Panel != null &&
                      m_View.Panel.activeSelf) ||
                     m_DisabledWhileOpen.Count > 0)
            {
                // Fechada mas com resíduo (painel visível/controle
                // que não religou): recolhe na borda em vez de
                // esperar o poll do Update com painel fantasma.
                CloseInternal(resetAll: IsDeadOrAbsentSafe());
            }
        }

        private void OnDisable()
        {
            // Aberta ou já fechada: disable é fechamento completo
            // (arrastos, painel, controles, ação/mira) — resíduo de
            // fechamento por fora também não sobrevive ao disable.
            CloseInternal(resetAll: IsDeadOrAbsentSafe());
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // Segundo plano com o painel aberto: cancela arrasto e ação
            // em curso sem fechar (mesma semântica da guarda); morte/
            // menu ocorridos fora fecham no primeiro Update ao voltar
            // e dedo segurado através não retoma nada.
            if (!hasFocus && IsOpen)
            {
                CancelAllDrags();
                ResetActionAndAimInput(IsDeadOrAbsentSafe());
            }
            else if (hasFocus && IsOpen && !m_Opening)
            {
                // Voltou do segundo plano já morto/no menu/editor:
                // fecha na borda, sem um frame de painel fantasma
                // nem equipar pela API antes do primeiro Update.
                EnforceUsableOrClose(refreshCustomize: true);
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && IsOpen)
            {
                CancelAllDrags();
                ResetActionAndAimInput(IsDeadOrAbsentSafe());
            }
            else if (!paused && IsOpen && !m_Opening)
                EnforceUsableOrClose(refreshCustomize: true);
        }

        private void RestoreRootSiblingIndex()
        {
            if (m_View?.Root != null && m_RootSiblingIndex >= 0)
                m_View.Root.SetSiblingIndex(m_RootSiblingIndex);
            m_RootSiblingIndex = -1;
        }

        // ------------------------------------------------------------------ ações (dedo e integração)

        /// <summary>
        /// Cartão da view ATUAL, no slot/célula que ele declara:
        /// cartão de view anterior (re-Init), estrangeiro ou com
        /// Index/IsWeapon mexidos por fora não inspeciona, não
        /// arrasta nem solta sobre esta abertura — o gesto dele
        /// era de outro painel/conteúdo.
        /// </summary>
        private bool IsCurrentCard(BackpackDraggable card)
        {
            if (card == null || m_View == null) return false;
            return card.IsWeapon
                ? ValidSlot(card.Index) &&
                  m_View.WeaponSlots[card.Index]?.Draggable == card
                : card.Index >= 0 && card.Index < GridCellCount &&
                  m_View.ItemCells[card.Index]?.Draggable == card;
        }

        /// <summary>
        /// Toque num cartão INSPECIONA (atributos da arma / descrição do
        /// item) sem equipar; equipar/trocar é arrastando. Na guardada, o
        /// toque também mostra a dica de arrastar (e alterna a guardada
        /// exibida se houver mais de uma fora do card).
        /// </summary>
        public void OnCardTapped(BackpackDraggable card)
        {
            // Toque reentrante no meio de equipar/cancelar não
            // troca a seleção/pick por baixo do anúncio externo
            // nem do cancelamento em curso.
            if (m_Equipping || m_CancellingDrags) return;
            long epoch = m_OpenEpoch;
            // Toque só inspeciona com o painel utilizável; morto/no
            // menu/geração trocada fecha em vez de inspecionar
            // fantasma — inclusive toque inválido/estrangeiro
            // (enforce antes de validar o cartão, como nas
            // demais ações).
            if (!EnforceUsableOrClose(refreshCustomize: true) ||
                epoch != m_OpenEpoch || !IsCurrentCard(card)) return;
            if (!card.IsWeapon)
            {
                SelectItemCell(card.Index);
                return;
            }
            // Foto VIVA antes de inspecionar: se um handler da
            // pintura equipar/desarmar no meio, o status da dica
            // não sobrescreve o anúncio dessa ação, e a guardada
            // anunciada é a viva (a do pin da rodada de Changed
            // pode já estar no card — dica de arma fantasma).
            var before = WeaponCardState.LatestSnapshot;
            // Reparo da leitura pode fechar+reabrir num handler:
            // toque da abertura anterior não seleciona/anuncia na nova.
            if (epoch != m_OpenEpoch) return;
            if (card.Index == StoredSlot)
            {
                var stored = EffectiveStoredIndices();
                if (epoch != m_OpenEpoch) return;
                if (stored.Count > 1)
                    m_StoredPick = (m_StoredPick + 1) % stored.Count;
                SelectWeaponSlot(StoredSlot, equip: false);
                int displayed = StoredWeaponIndexCore();
                var live = WeaponCardState.LatestSnapshot;
                // Enforce por último, depois de toda leitura que
                // pode disparar handler (reparo/pintura): morte/
                // menu/editor aí fecha sem anunciar a dica atrás
                // deles nem em painel já fechado.
                if (!EnforceUsableOrClose(refreshCustomize: true) ||
                    epoch != m_OpenEpoch)
                    return;
                if (live.Equals(before) && displayed >= 0 &&
                    displayed == live.StoredWeaponIndex &&
                    !live.IsInCard(displayed) && HasLiveLoadout())
                    SetStatus($"{WeaponName(displayed)} está guardada na " +
                        "mochila. Arraste p/ Principal ou Secundária " +
                        "p/ equipar (a deslocada volta p/ a mochila).");
                return;
            }
            SelectWeaponSlot(card.Index, equip: false);
            // Punho pelo estado VIVO: toque dentro de uma rodada
            // de Changed leria o pin e anunciaria o punho errado.
            var liveAfter = WeaponCardState.LatestSnapshot;
            if (!EnforceUsableOrClose(refreshCustomize: true) ||
                epoch != m_OpenEpoch) return;
            if (card.Index == 0 && liveAfter.Equals(before) &&
                !liveAfter.IsArmed && HasLiveLoadout())
                SetStatus("Desarmado (punho). Arraste a principal p/ " +
                    "ela mesma p/ rearmar, ou uma secundária/guardada " +
                    "p/ a Principal.");
        }

        private bool m_HighlightIsWeapon;
        private int m_HighlightIndex = -1;

        // Foto do gesto em curso, amarrada no início do arrasto
        // (só no DragStarted) e consumida no drop:
        // card/grade podem trocar DURANTE o arrasto (outro sistema
        // equipa/desarma, API reorganiza a grade, pick da guardada
        // alterna) sem fechar o painel nem trocar a época — sem a
        // foto, o drop operava sobre o slot/célula pelo índice e
        // equipava/trocava a arma/item que entrou no lugar, não o
        // cartão que o dedo pegou (anunciando a errada como a do
        // gesto). Display (pin/pick) também entra: cartão exibindo
        // arma diferente da viva do slot (pin velho da rodada de
        // Changed, guardada exibida que não é a do contrato) não
        // equipa a viva no lugar da exibida.
        private BackpackDraggable m_DragCard;
        private long m_DragEpoch;
        private WeaponCardState.CardSnapshot? m_DragSnapshot;
        private int m_DragWeaponIndex = -1;
        private int[] m_DragGrid;

        private void ClearDragCapture()
        {
            m_DragCard = null;
            m_DragSnapshot = null;
            m_DragWeaponIndex = -1;
            m_DragGrid = null;
        }

        private void CaptureDragStart(BackpackDraggable card, long epoch)
        {
            m_DragCard = card;
            m_DragEpoch = epoch;
            if (card.IsWeapon)
            {
                m_DragSnapshot = WeaponCardState.LatestSnapshot;
                m_DragWeaponIndex = SlotWeaponIndex(card.Index);
                m_DragGrid = null;
            }
            else
            {
                m_DragSnapshot = null;
                m_DragWeaponIndex = -1;
                m_DragGrid = (int[])s_Grid.Clone();
            }
            // Leitura da foto pode disparar handler (reparo) que
            // fecha+reabre, mata, abre menu/editor ou troca a
            // view: captura dessa abertura não vale p/ o drop.
            if (epoch != m_OpenEpoch || !IsCurrentCard(card) ||
                !EnforceUsableOrClose(refreshCustomize: true))
                ClearDragCapture();
        }

        /// <summary>A foto do início do gesto ainda é o estado
        /// vivo/exibido? Não = drop aborta sem equipar/trocar e
        /// repinta o estado atual (o dedo solta e tenta de novo
        /// sobre o cartão certo).</summary>
        private bool DragCaptureStillValid(BackpackDraggable card,
            WeaponCardState.CardSnapshot? snapshot, int weaponIndex,
            int[] grid, long epoch)
        {
            if (!IsCurrentCard(card)) return false;
            if (card.IsWeapon)
            {
                if (!snapshot.HasValue) return false;
                var live = WeaponCardState.LatestSnapshot;
                // Enforce depois da leitura (handler do reparo) e
                // display/viva conferidos contra a foto: pin que
                // repintou p/ outra arma no slot, ou exibida que
                // nunca foi a viva do slot, aborta.
                return live.Equals(snapshot.Value) &&
                    SlotWeaponIndex(card.Index) == weaponIndex &&
                    LiveSlotWeaponIndex(live, card.Index) ==
                        weaponIndex &&
                    epoch == m_OpenEpoch &&
                    EnforceUsableOrClose(refreshCustomize: true);
            }
            if (grid == null || grid.Length != GridCellCount)
                return false;
            for (int cell = 0; cell < GridCellCount; cell++)
                if (s_Grid[cell] != grid[cell]) return false;
            return true;
        }

        /// <summary>Durante o arrasto, destaca a célula/slot de destino.</summary>
        public void OnCardDragMoved(BackpackDraggable card,
            Vector2 screenPoint)
        {
            long epoch = m_OpenEpoch;
            if (m_Equipping || m_CancellingDrags ||
                !EnforceUsableOrClose() || epoch != m_OpenEpoch ||
                !IsCurrentCard(card)) return;
            // Sem captura deste gesto nesta abertura, o movimento
            // NÃO recaptura: DragStarted rejeitado (equipar/
            // cancelar em curso) ou captura invalidada (handler
            // fechou+reabriu, matou, abriu menu/editor) é gesto
            // morto — recapturar aqui ressuscitava o dedo da
            // abertura anterior na nova e o drop equipava pelo
            // índice o que estivesse no slot/célula. O BeginDrag
            // sempre chama OnCardDragStarted antes do primeiro
            // Drag, então gesto legítimo já chega capturado;
            // sem captura, só limpa o destaque e o drop aborta.
            if (m_DragCard != card || m_DragEpoch != epoch)
            {
                ClearDragHighlight();
                return;
            }
            int target = FindDropTarget(screenPoint, card.IsWeapon);
            if (target == m_HighlightIndex &&
                card.IsWeapon == m_HighlightIsWeapon)
                return;
            ClearDragHighlight();
            // Repintura do Clear pode fechar+reabrir ou matar/
            // abrir menu sem fechar: destaque do gesto anterior
            // não nasce na abertura nova nem atrás da morte.
            if (epoch != m_OpenEpoch ||
                !EnforceUsableOrClose()) return;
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
            if (m_View == null) return; // sem view não há borda p/ repintar
            // Repinta as bordas no estado normal (equipada/selecionada).
            RefreshWeaponCards();
            RefreshItemCells();
        }

        public void OnCardDragStarted(BackpackDraggable card)
        {
            // Borda do gesto: redescobre a personalização, p/
            // arrasto não nascer atrás de editor recém-aberto.
            long epoch = m_OpenEpoch;
            if (m_Equipping || m_CancellingDrags ||
                !EnforceUsableOrClose(refreshCustomize: true) ||
                epoch != m_OpenEpoch || !IsCurrentCard(card)) return;
            // Índice fora da grade/slots não vira seleção: célula
            // inválida guardada aqui estourava o RefreshItemInfo
            // (s_Grid[índice]) em todo RefreshAll seguinte.
            if (card.IsWeapon)
            {
                if (ValidSlot(card.Index))
                    m_SelectedWeaponSlot = card.Index;
            }
            else if (card.Index >= 0 && card.Index < GridCellCount)
            {
                m_SelectedItemCell = card.Index;
            }
            CaptureDragStart(card, epoch);
        }

        /// <summary>
        /// Soltou o cartão: troca de lugar com o alvo sob o dedo.
        /// Ponto bem fora da tela (-10000,-10000, o cancelamento do
        /// BackpackDraggable.CancelDrag) significa SEMPRE "soltou fora":
        /// nenhuma troca, destaque limpo e cartão recolocado via
        /// RefreshAll/LayoutCards — mesmo com o painel já fechado ou o
        /// jogador morto/desconectado, e sem depender de nenhum retângulo
        /// conter (ou não) esse ponto.
        /// </summary>
        public void OnCardDropped(BackpackDraggable card, Vector2 screenPoint)
        {
            long epoch = m_OpenEpoch;
            bool droppedOutside = screenPoint.x <= -10000f &&
                screenPoint.y <= -10000f;
            // Consome a foto do gesto (ver m_DragCard): drop
            // repetido/sem início não reusa captura velha, e
            // captura de outro cartão (segundo dedo) não é
            // consumida por este drop.
            bool hasCapture = card != null && m_DragCard == card &&
                m_DragEpoch == epoch;
            var dragSnapshot = hasCapture ? m_DragSnapshot : null;
            int dragWeaponIndex = hasCapture ? m_DragWeaponIndex : -1;
            var dragGrid = hasCapture ? m_DragGrid : null;
            if (card != null && m_DragCard == card)
                ClearDragCapture();
            if (!IsCurrentCard(card))
            {
                // Cartão nulo/de view anterior/estrangeiro: nada
                // troca (quem recoloca o cartão velho é o
                // finally do próprio draggable). Cancelamento
                // dele não limpa o destaque do gesto atual; drop
                // de verdade limpa/repinta e, aberto mas
                // inutilizável, fecha — drop inválido não deixa
                // destaque nem painel fantasma atrás da morte.
                if (!droppedOutside)
                {
                    if (m_Equipping || m_CancellingDrags)
                        m_HighlightIndex = -1;
                    else
                    {
                        ClearDragHighlight();
                        RefreshAllAndEnforce();
                    }
                }
                return;
            }
            if ((m_Equipping || m_CancellingDrags) && !droppedOutside)
            {
                // Drop de verdade reentrante no meio de equipar/
                // cancelar:
                // não troca nada; a ação externa recoloca/repinta
                // no fim (destaque zerado aqui p/ não sobrar índice
                // órfão). O cancelamento (-10000) passa: é o
                // caminho de fechar/morte recolhendo os cartões.
                m_HighlightIndex = -1;
                return;
            }
            ClearDragHighlight();
            if (epoch != m_OpenEpoch)
            {
                // Fechou+reabriu (morte/respawn/menu/Init) num
                // handler da repintura do Clear: este drop é da
                // abertura anterior e NÃO equipa/troca na nova,
                // mesmo ela estando utilizável — só repinta o
                // estado atual (e o enforce recolhe se a nova
                // abertura já nasceu morta/no menu).
                RefreshAllAndEnforce();
                return;
            }
            if (IsOpen && !EnforceUsableOrClose(
                    refreshCustomize: true))
            {
                // Soltou morto/no menu/editor ou com o jogador/
                // geração trocados no meio do gesto (respawn/nova
                // sessão): o drop era do estado anterior e não pode
                // trocar arma/item do novo. Vale também p/ o
                // cancelamento (-10000): aberto mas inutilizável
                // fecha aqui em vez de só repintar atrás da morte/
                // do menu esperando o Update. Já fechado (o
                // CancelAllDrags do fechamento chama aqui com
                // IsOpen false) só recoloca, sem reabrir nada.
                // AndEnforce: handler da repintura que mata/abre
                // menu depois de um reabrir explícito fecha já.
                RefreshAllAndEnforce();
                return;
            }
            if (!IsOpen && !droppedOutside)
            {
                // Drop de verdade com o painel fechado: gesto de
                // um estado anterior, nada troca; só recoloca.
                RefreshAllAndEnforce();
                return;
            }
            if (!droppedOutside &&
                (!hasCapture ||
                 !DragCaptureStillValid(card, dragSnapshot,
                     dragWeaponIndex, dragGrid, epoch)))
            {
                // Sem captura (DragStarted rejeitado, captura
                // invalidada/limpa no meio, captura de outro
                // cartão ou de outra época) ou card/grade/display
                // trocados durante o arrasto: equipar/trocar pelo
                // índice moveria a arma/item que entrou no slot/
                // célula, não o cartão pegado — inclusive gesto
                // da abertura anterior equipando na nova, que o
                // enforce sozinho aprovaria. Aborta, recoloca e
                // repinta o estado atual; o dedo tenta de novo.
                RefreshAllAndEnforce();
                return;
            }
            if (card.IsWeapon)
            {
                int target = droppedOutside
                    ? -1 : FindDropTarget(screenPoint, weapons: true);
                if (target >= 0)
                    SwapWeaponSlots(card.Index, target);
                else
                    RefreshAllAndEnforce(); // soltou fora: volta
            }
            else
            {
                int target = droppedOutside
                    ? -1 : FindDropTarget(screenPoint, weapons: false);
                if (target >= 0 && target != card.Index)
                    SwapItemCells(card.Index, target);
                else
                    RefreshAllAndEnforce();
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
            // Reentrante (equipar/cancelar): ver m_Equipping.
            if (m_Equipping || m_CancellingDrags) return;
            m_Equipping = true;
            try { SwapWeaponSlotsCore(fromSlot, toSlot); }
            finally
            {
                m_Equipping = false;
                ApplyPendingInit();
            }
        }

        private void SwapWeaponSlotsCore(int fromSlot, int toSlot)
        {
            // Equipar/trocar só com o painel utilizável (aberto, vivo,
            // Playing, mesma geração): API/dedo fora disso não equipa
            // fantasma nem mexe no card atrás do menu/da morte.
            if (!EnforceUsableOrClose(refreshCustomize: true))
            {
                RefreshAllAndEnforce();
                return;
            }
            if (!ValidSlot(fromSlot) || !ValidSlot(toSlot))
            {
                RefreshAllAndEnforce();
                return;
            }
            // Valida contra o loadout do jogador ATUAL (respawn/troca
            // de personagem com a mochila fechada não pode deixar o
            // arrasto operar sobre a contagem de armas antiga).
            RefreshWeapons();
            if (!IsOpen) return; // geração trocou no RefreshWeapons
            // RefreshWeapons cancela arrasto da troca de spawn e isso
            // dispara handler síncrono: menu/editor aberto ou morte
            // nesse handler fecha aqui, antes de equipar atrás deles
            // (o Enforce de entrada já tinha passado).
            if (!EnforceUsableOrClose(refreshCustomize: true))
            {
                RefreshAllAndEnforce();
                return;
            }
            if (!HasLiveLoadout())
            {
                // Sem WeaponController/loadout vivo não equipa pelo
                // contrato: a troca aplicaria fantasma no spawn
                // seguinte, quando o updater enforçasse o card.
                RefreshAllAndEnforce();
                return;
            }
            // Estado VIVO, não o pin da rodada de Changed (ver doc da
            // classe): decisão e conferência sobre a mesma foto.
            var before = WeaponCardState.LatestSnapshot;
            int dragged = LiveSlotWeaponIndex(before, fromSlot);
            if (!IsValidWeaponIndex(dragged))
            {
                // Slot vazio ou índice fora do loadout do card: nada de
                // equipar "arma fantasma" — só recoloca o cartão.
                RefreshAllAndEnforce();
                return;
            }
            bool wasArmed = before.IsArmed;

            if (fromSlot == StoredSlot && toSlot == StoredSlot)
            {
                // A leitura do LatestSnapshot acima pode ter
                // disparado handler (reparo) que matou/abriu menu
                // ou despawnou o loadout: sem revalidar, a dica
                // anunciava guardada equipável atrás da morte/do
                // menu ou sem ninguém p/ equipar.
                if (!RevalidateEquipAnnounce() ||
                    !CanAnnounceEquip(before)) return;
                m_SelectedWeaponSlot = StoredSlot;
                SetStatus($"{WeaponName(dragged)} está guardada na " +
                    "mochila. Arraste p/ Principal ou Secundária p/ equipar.");
                RefreshAllAndEnforce();
                return;
            }
            if (fromSlot == StoredSlot || toSlot == StoredSlot)
            {
                // Equipar a guardada no slot do card envolvido.
                int targetSlot = fromSlot == StoredSlot ? toSlot : fromSlot;
                EquipStoredToCore(targetSlot, before);
                return;
            }
            if (fromSlot == 0 && toSlot == 0)
            {
                // Rearma do punho (ou reafirma a principal já na mão);
                // nunca desarma nem muda as posições do card.
                if (!TryRunCardAction(
                        WeaponCardState.SelectPrincipal, before)) return;
                var after = WeaponCardState.LatestSnapshot;
                // Handler da leitura (reparo) pode ter matado/
                // aberto menu/editor ou despawnado o loadout
                // depois do gate do TryRun: sem anunciar sucesso
                // atrás disso (ver RevalidateEquipAnnounce e o
                // gate final CanAnnounceEquip).
                if (!RevalidateEquipAnnounce() ||
                    !CanAnnounceEquip(after)) return;
                m_SelectedWeaponSlot = 0;
                if (!after.IsArmed ||
                    after.PrincipalIndex != dragged ||
                    after.Secondary0Index != before.Secondary0Index ||
                    after.Secondary1Index != before.Secondary1Index ||
                    after.StoredWeaponIndex != before.StoredWeaponIndex)
                {
                    SetStatus("Não foi possível equipar a principal; " +
                        "nada mudou.");
                }
                else
                {
                    SetStatus(wasArmed
                        ? $"{WeaponName(dragged)} já estava equipada " +
                          "(principal)."
                        : $"{WeaponName(dragged)} equipada (principal); " +
                          "punho guardado.");
                }
                RefreshAllAndEnforce();
                return;
            }
            if (fromSlot >= 1 && toSlot >= 1 && fromSlot != toSlot)
            {
                // Secundária↔secundária: troca de slot no card, sem
                // mexer na principal nem no punho (armado continua
                // armado; de punho, o punho continua ativo).
                int displaced = LiveSlotWeaponIndex(before, toSlot);
                if (!TryRunCardAction(() =>
                        WeaponCardState.EquipFromBackpack(
                            dragged, toSlot), before)) return;
                var after = WeaponCardState.LatestSnapshot;
                if (!RevalidateEquipAnnounce() ||
                    !CanAnnounceEquip(after))
                    return; // idem principal: leitura disparou handler
                m_SelectedWeaponSlot = LiveSlotOfWeapon(after, dragged);
                if (LiveSlotWeaponIndex(after, toSlot) != dragged ||
                    LiveSlotWeaponIndex(after, fromSlot) != displaced ||
                    after.PrincipalIndex != before.PrincipalIndex ||
                    after.StoredWeaponIndex != before.StoredWeaponIndex ||
                    after.IsArmed != wasArmed)
                {
                    SetStatus("Não foi possível trocar as secundárias; " +
                        "confira os slots.");
                }
                else
                {
                    SetStatus($"{WeaponName(dragged)} agora é a " +
                        $"secundária {toSlot}." +
                        FistSuffix(after.IsArmed));
                }
                RefreshAllAndEnforce();
                return;
            }
            // Principal↔secundária (ou secundária solta nela mesma):
            // a secundária envolvida toma o lugar da principal e o
            // personagem (re)arma com ela — sai do punho se estava nele.
            int secondarySlot = fromSlot >= 1 ? fromSlot : toSlot;
            int secondaryWeapon =
                LiveSlotWeaponIndex(before, secondarySlot);
            int oldPrincipal = before.PrincipalIndex;
            if (!IsValidWeaponIndex(secondaryWeapon) ||
                !IsValidWeaponIndex(oldPrincipal))
            {
                RefreshAllAndEnforce();
                return;
            }
            if (!TryRunCardAction(() =>
                    WeaponCardState.SelectSecondary(
                        secondarySlot - 1), before)) return;
            var afterSwap = WeaponCardState.LatestSnapshot;
            if (!RevalidateEquipAnnounce() ||
                !CanAnnounceEquip(afterSwap))
                return; // idem principal: leitura disparou handler
            m_SelectedWeaponSlot =
                LiveSlotOfWeapon(afterSwap, dragged);
            int otherSecondary = secondarySlot == 1
                ? afterSwap.Secondary1Index : afterSwap.Secondary0Index;
            int otherBefore = secondarySlot == 1
                ? before.Secondary1Index : before.Secondary0Index;
            if (afterSwap.PrincipalIndex != secondaryWeapon ||
                LiveSlotWeaponIndex(afterSwap, secondarySlot) !=
                    oldPrincipal ||
                otherSecondary != otherBefore ||
                afterSwap.StoredWeaponIndex != before.StoredWeaponIndex ||
                !afterSwap.IsArmed)
            {
                SetStatus("Não foi possível trocar a principal; " +
                    "confira os slots.");
            }
            else
            {
                SetStatus($"{WeaponName(secondaryWeapon)} agora é a " +
                    "principal (equipada); " +
                    $"{WeaponName(oldPrincipal)} virou a secundária " +
                    $"{secondarySlot}.");
            }
            RefreshAllAndEnforce();
        }

        /// <summary>
        /// Equipa a arma guardada na mochila num slot do card
        /// (0 principal, 1/2 secundárias); a deslocada volta p/ a mochila.
        /// É a ação do arrasto guardada→card, chamável p/ capturas.
        /// </summary>
        public void EquipStoredTo(int targetSlot)
        {
            if (m_Equipping || m_CancellingDrags) return;
            m_Equipping = true;
            try { EquipStoredToCore(targetSlot, null); }
            finally
            {
                m_Equipping = false;
                ApplyPendingInit();
            }
        }

        // expected: foto da decisão do arrasto (SwapWeaponSlots).
        // Sem ela (API EquipStoredTo), a guardada é a viva de agora;
        // com ela, card trocado num handler do RefreshWeapons/
        // enforce abaixo aborta — equipar a guardada NOVA no lugar
        // da arrastada seria arma errada anunciada como a do gesto.
        private void EquipStoredToCore(int targetSlot,
            WeaponCardState.CardSnapshot? expected)
        {
            if (!EnforceUsableOrClose(refreshCustomize: true))
            {
                RefreshAllAndEnforce();
                return;
            }
            RefreshWeapons(); // idem SwapWeaponSlots: loadout atual
            if (!IsOpen) return; // geração trocou no RefreshWeapons
            // Idem SwapWeaponSlots: handler do RefreshWeapons pode
            // ter aberto menu/editor ou matado o jogador.
            if (!EnforceUsableOrClose(refreshCustomize: true) ||
                !HasLiveLoadout())
            {
                RefreshAllAndEnforce();
                return;
            }
            // Guardada do estado VIVO: a do pin da rodada pode já
            // estar no card e equipar viraria troca interna.
            var before = WeaponCardState.LatestSnapshot;
            if (expected.HasValue && !before.Equals(expected.Value))
            {
                RefreshAllAndEnforce();
                return;
            }
            int stored = before.StoredWeaponIndex;
            // Só equipa guardada de verdade: índice válido do loadout e
            // fora do card. Se o cartão "NA MOCHILA" mostrasse uma arma
            // que já está no card (estado inconsistente), chamar
            // EquipFromBackpack viraria uma troca interna do card e a
            // "deslocada" nunca iria p/ a mochila — arma fantasma.
            if (!IsValidWeaponIndex(stored) ||
                before.IsInCard(stored) ||
                targetSlot < 0 || targetSlot > 2)
            {
                RefreshAllAndEnforce();
                return;
            }
            int displaced = LiveSlotWeaponIndex(before, targetSlot);
            bool wasArmed = before.IsArmed;
            if (!TryRunCardAction(() =>
                    WeaponCardState.EquipFromBackpack(
                        stored, targetSlot), before)) return;
            var after = WeaponCardState.LatestSnapshot;
            if (!RevalidateEquipAnnounce() ||
                !CanAnnounceEquip(after))
                return; // idem Swap: leitura disparou handler

            // Confere o resultado antes de anunciar: a guardada tem de
            // estar no slot alvo, a deslocada fora do card (na mochila)
            // e o punho só sai se ela entrou como principal; entrando
            // como secundária, armado/desarmado não muda.
            bool armedOk = targetSlot == 0
                ? after.IsArmed
                : after.IsArmed == wasArmed;
            bool displacedOk = !IsValidWeaponIndex(displaced) ||
                displaced == stored ||
                !after.IsInCard(displaced);
            // Só o slot alvo e a guardada mudam: os demais slots do
            // card têm de continuar os de antes e a guardada nova é a
            // deslocada (nada some nem duplica no caminho).
            bool othersOk =
                (targetSlot == 0 ||
                    after.PrincipalIndex == before.PrincipalIndex) &&
                (targetSlot == 1 ||
                    after.Secondary0Index == before.Secondary0Index) &&
                (targetSlot == 2 ||
                    after.Secondary1Index == before.Secondary1Index) &&
                (!IsValidWeaponIndex(displaced) ||
                    after.StoredWeaponIndex == displaced);
            if (LiveSlotWeaponIndex(after, targetSlot) != stored ||
                !armedOk || !displacedOk || !othersOk)
            {
                m_SelectedWeaponSlot = LiveSlotOfWeapon(after, stored);
                SetStatus($"Não foi possível equipar " +
                    $"{WeaponName(stored)}; confira os slots.");
                RefreshAllAndEnforce();
                return;
            }

            m_StoredPick = 0;
            m_SelectedWeaponSlot = targetSlot;
            string where = targetSlot == 0
                ? "principal (equipada)"
                : $"secundária {targetSlot}";
            string displacedText =
                IsValidWeaponIndex(displaced) && displaced != stored
                    ? $"; {WeaponName(displaced)} foi p/ a mochila"
                    : "";
            // "Equipada" só p/ a principal na mão; secundária de punho
            // ativo não está na mão — o status diz isso em vez de
            // sugerir uma arma fantasma equipada.
            SetStatus(targetSlot == 0
                ? $"{WeaponName(stored)} equipada como {where}" +
                  displacedText + "."
                : $"{WeaponName(stored)} agora é a {where}" +
                  displacedText + "." + FistSuffix(after.IsArmed));
            RefreshAllAndEnforce();
        }

        /// <summary>Troca dois itens de célula (célula vazia = só move).</summary>
        public void SwapItemCells(int fromCell, int toCell)
        {
            if (m_Equipping || m_CancellingDrags) return;
            m_Equipping = true;
            try { SwapItemCellsCore(fromCell, toCell); }
            finally
            {
                m_Equipping = false;
                ApplyPendingInit();
            }
        }

        private void SwapItemCellsCore(int fromCell, int toCell)
        {
            if (!EnforceUsableOrClose(refreshCustomize: true))
            {
                RefreshAllAndEnforce();
                return;
            }
            SanitizeGrid();
            if (fromCell < 0 || fromCell >= GridCellCount ||
                toCell < 0 || toCell >= GridCellCount || fromCell == toCell)
            {
                RefreshAllAndEnforce();
                return;
            }
            // Origem tem de ser item vivo visível (quantidade > 0),
            // como o dedo: célula vazia, item zerado ou sem
            // inventário (quantidade desconhecida) não reorganiza a
            // grade pela API — mover fantasma faria o item reaparecer
            // noutra célula quando a quantidade voltasse.
            int fromItem = s_Grid[fromCell];
            if (fromItem < 0 || ItemQuantity(fromItem) <= 0)
            {
                RefreshAllAndEnforce();
                return;
            }
            // ItemQuantity busca o inventário e lê a quantidade:
            // morte/menu/editor/geração num handler daí não pode
            // reorganizar a grade atrás deles p/ a vida seguinte.
            if (!EnforceUsableOrClose(refreshCustomize: true))
            {
                RefreshAllAndEnforce();
                return;
            }
            int tmp = s_Grid[fromCell];
            s_Grid[fromCell] = s_Grid[toCell];
            s_Grid[toCell] = tmp;
            m_SelectedItemCell = toCell;
            // RefreshAll liga/desliga cartões: morte/menu num handler
            // fecha já, sem esperar o Update com o painel aberto.
            RefreshAllAndEnforce();
        }

        /// <summary>
        /// Seleciona um slot de arma (atributos). Com
        /// <paramref name="equip"/>: principal = SelectPrincipal,
        /// secundária = SelectSecondary (vira principal), guardada =
        /// EquipFromBackpack p/ a principal.
        /// </summary>
        public void SelectWeaponSlot(int slot, bool equip = true)
        {
            long epoch = m_OpenEpoch;
            if (m_Equipping || m_CancellingDrags) return;
            // Inspecionar fechado é leitura (captura); aberto mas
            // inutilizável fecha — inclusive slot inválido
            // (enforce antes da validade, como Swap/Equip).
            // Equipar exige painel utilizável (as ações abaixo
            // conferem de novo).
            if (equip ? !EnforceUsableOrClose(refreshCustomize: true)
                      : IsOpen && !EnforceUsableOrClose(
                            refreshCustomize: true)) return;
            // Fechar+reabrir num handler do enforce: seleção/equipar
            // pedidos p/ a abertura anterior não caem na nova.
            if (epoch != m_OpenEpoch || !ValidSlot(slot)) return;
            m_SelectedWeaponSlot = slot;
            if (equip)
            {
                if (slot == 0) SwapWeaponSlots(0, 0);
                else if (slot == StoredSlot) EquipStoredTo(0);
                else SwapWeaponSlots(slot, slot);
                // (wrappers públicos: a trava m_Equipping nasce
                // neles; Select em si não a segura, p/ inspecionar
                // fechado seguir sendo leitura sem transição)
                return;
            }
            RefreshAllAndEnforce();
        }

        public void SelectItemCell(int cell)
        {
            long epoch = m_OpenEpoch;
            if (m_Equipping || m_CancellingDrags) return;
            if (IsOpen &&
                !EnforceUsableOrClose(refreshCustomize: true)) return;
            if (epoch != m_OpenEpoch ||
                cell < 0 || cell >= GridCellCount) return;
            m_SelectedItemCell = cell;
            RefreshAllAndEnforce();
        }

        private static bool ValidSlot(int slot) =>
            slot >= 0 && slot < WeaponSlotCount;

        /// <summary>
        /// Índice que o contrato do card aceita (0..WeaponCount-1:
        /// Rifle/Pistola/Escopeta/Lança-granadas) e que existe no
        /// loadout atual do template, quando ele já é conhecido
        /// (WeaponCount 0 = ainda não populado, não suprime nada).
        /// Fora disso é arma fantasma: não exibe como equipável nem
        /// arrasta. Sem jogador (captura/API), vale só o contrato.
        /// </summary>
        private bool IsValidWeaponIndex(int weaponIndex)
        {
            if (weaponIndex < 0 ||
                weaponIndex >= WeaponCardState.WeaponCount)
                return false;
            return m_Controller == null ||
                m_Controller.WeaponCount <= 0 ||
                weaponIndex < m_Controller.WeaponCount;
        }

        /// <summary>
        /// Loadout vivo p/ equipar: WeaponController do jogador atual
        /// resolvido, dentro dele, dono, spawnado, ativo e com
        /// armas. Sem ele (spawn ainda sem armas, controller
        /// trocado/destruído/desligado/despawnado, loadout limpo no
        /// despawn) equipar só mudaria o contrato e o updater
        /// aplicaria a troca no spawn seguinte — arma fantasma da
        /// vida anterior, anunciada como equipada sem ninguém p/
        /// aplicar. A exibição/captura fechada segue valendo pelo
        /// contrato (IsValidWeaponIndex), só a AÇÃO exige loadout
        /// vivo.
        /// </summary>
        private bool HasLiveLoadout() =>
            m_PlayerObject != null &&
            IsLiveController(m_Controller) &&
            m_Controller.transform.IsChildOf(m_PlayerObject.transform);

        /// <summary>Controller capaz de aplicar a troca agora:
        /// existe, ativo, spawnado, dono e com armas.</summary>
        private static bool IsLiveController(
            WeaponController controller) =>
            controller != null && controller.isActiveAndEnabled &&
            controller.IsSpawned && controller.IsOwner &&
            controller.WeaponCount > 0;

        /// <summary>Controller do jogador preferindo um VIVO
        /// (substituto spawnado ao lado do despawnado); sem vivo,
        /// o primeiro filho (exibição/captura pelo contrato).</summary>
        private static WeaponController ResolveController(
            GameObject player)
        {
            if (player == null) return null;
            WeaponController first = null;
            foreach (var candidate in player
                         .GetComponentsInChildren<WeaponController>(true))
            {
                if (candidate == null) continue;
                if (IsLiveController(candidate)) return candidate;
                if (first == null) first = candidate;
            }
            return first;
        }

        /// <summary>
        /// Executa uma ação do card com gate dos dois lados: antes
        /// (inclusive DEPOIS da leitura do LatestSnapshot, cujo
        /// reparo pode disparar handler que abriu menu/morreu sem
        /// mudar a foto — sem revalidar aí, a ação equipava atrás
        /// do menu/da morte) e depois
        /// (handler de Changed da própria ação idem; fechou aqui =
        /// sem anunciar sucesso em painel fechado). Devolve false
        /// se o painel fechou num dos gates e quem chamou não deve
        /// anunciar nada. Ação que lança (handler de outro sistema
        /// relançado pelo WeaponCardState depois de entregar a
        /// todos): a mutação já aconteceu, então recoloca/repinta
        /// ou fecha fail-closed antes de relançar — sem isto o
        /// painel ficava aberto mostrando os slots de antes da
        /// troca até o poll, com o cartão solto fora do lugar.
        /// </summary>
        private bool TryRunCardAction(Action action,
            WeaponCardState.CardSnapshot expected)
        {
            // Loadout revalidado aqui, não só na decisão: handler
            // da leitura do LatestSnapshot pode ter destruído/
            // desligado/despawnado o WeaponController na mesma
            // geração (morte/menu o enforce pega; controller
            // morto sozinho, não) e a ação anunciaria equipada
            // sem ninguém p/ aplicar no template.
            RefreshWeapons();
            if (!IsOpen ||
                !EnforceUsableOrClose(refreshCustomize: true) ||
                !HasLiveLoadout())
            {
                RefreshAllAndEnforce();
                return false;
            }
            // A decisão (arma arrastada/guardada/deslocada) nasceu da
            // foto `expected`, mas RefreshWeapons/enforce acima
            // disparam handler síncrono que pode ter trocado o card
            // (outro sistema equipou/desarmou) ou encolhido o
            // loadout na mesma geração: executar a ação velha
            // equiparia a arma errada (guardada já no card viraria
            // troca interna; índice fora do loadout novo, fantasma)
            // e a conferência posterior só anunciaria a falha de
            // uma mutação que não devia ter acontecido. Foto viva
            // diferente da decisão = aborta sem mutar e repinta o
            // estado atual; a 2ª leitura cobre handler da 1ª.
            var live = WeaponCardState.LatestSnapshot;
            if (!live.Equals(expected) ||
                !WeaponCardState.LatestSnapshot.Equals(live) ||
                !IsValidWeaponIndex(live.PrincipalIndex) ||
                !IsValidWeaponIndex(live.Secondary0Index) ||
                !IsValidWeaponIndex(live.Secondary1Index) ||
                !IsValidWeaponIndex(live.StoredWeaponIndex))
            {
                RefreshAllAndEnforce();
                return false;
            }
            // A leitura acima pode ter reparado o card e o handler
            // do reparo matado o jogador/aberto menu/editor (ou
            // destruído o controller) SEM mudar a foto: o gate de
            // entrada já tinha passado e, sem revalidar aqui, a
            // ação equipava atrás da morte/do menu. Este é o
            // último passo antes da ação — enforce/loadout não
            // disparam handler no caminho utilizável, então nada
            // muda entre ele e o action(). Se o card mudou num
            // handler do fechamento, o painel já fechou e quem
            // chamou não anuncia nada.
            if (!IsOpen ||
                !EnforceUsableOrClose(refreshCustomize: true) ||
                !HasLiveLoadout())
            {
                RefreshAllAndEnforce();
                return false;
            }
            try
            {
                action();
            }
            catch
            {
                try
                {
                    if (EnforceUsableOrClose(refreshCustomize: true))
                        RefreshAllAndEnforce();
                }
                catch (Exception cleanupError)
                {
                    Debug.LogError("[HudMobile] Limpeza após ação " +
                        "do card que lançou também lançou: " +
                        cleanupError);
                }
                throw;
            }
            // Pós-ação igual ao pré-ação: handler de Changed pode
            // ter matado/aberto menu OU despawnado/desligado/
            // destruído o WeaponController sem morte/menu/geração
            // mudarem — anunciar "equipada" aí era fantasma sem
            // ninguém p/ aplicar no template.
            return RevalidateEquipAnnounce();
        }

        /// <summary>
        /// Último gate antes de anunciar equipar/dica: re-resolve
        /// o loadout (controller trocado na mesma geração entra,
        /// destruído/despawnado sai), exige painel utilizável
        /// (vivo, Playing, mesma geração, sem editor) e loadout
        /// vivo. Handler da ação/leitura da foto que matou, abriu
        /// menu/editor, trocou a geração ou matou o loadout sem
        /// fechar o painel cai aqui: repinta/fechado fail-closed
        /// e quem chamou não anuncia nada.
        /// </summary>
        private bool RevalidateEquipAnnounce()
        {
            RefreshWeapons();
            if (IsOpen &&
                EnforceUsableOrClose(refreshCustomize: true) &&
                HasLiveLoadout())
                return true;
            RefreshAllAndEnforce();
            return false;
        }

        /// <summary>
        /// Gate FINAL do anúncio, depois do Revalidate: o estado
        /// VIVO ainda é exatamente a foto conferida, o painel
        /// continua utilizável e o loadout continua vivo. O
        /// RefreshWeapons do Revalidate dispara handler quando o
        /// objeto do jogador trocou na mesma geração (cancelar
        /// arrastos) e a própria leitura do LatestSnapshot pode
        /// disparar o reparo — handler aí que troca o card, mata,
        /// abre menu/editor ou despawna o controller sem fechar o
        /// painel fazia o status anunciar "equipada" de um estado
        /// que já não existe (fantasma de texto sobre cartões
        /// certos). Não passou: repinta o estado atual e quem
        /// chamou não anuncia nada.
        /// </summary>
        private bool CanAnnounceEquip(
            WeaponCardState.CardSnapshot snapshot)
        {
            if (WeaponCardState.LatestSnapshot.Equals(snapshot) &&
                EnforceUsableOrClose(refreshCustomize: true) &&
                HasLiveLoadout())
                return true;
            RefreshAllAndEnforce();
            return false;
        }

        /// <summary>
        /// Arma de um slot numa foto VIVA do card (decisão/
        /// conferência de equipar), com o mesmo filtro de loadout
        /// da exibição. Slot 3 = guardada da foto.
        /// </summary>
        private int LiveSlotWeaponIndex(
            WeaponCardState.CardSnapshot snapshot, int slot)
        {
            int weapon = slot == StoredSlot
                ? snapshot.StoredWeaponIndex
                : snapshot.WeaponAtSlot(slot);
            return IsValidWeaponIndex(weapon) ? weapon : -1;
        }

        /// <summary>Slot (0..3, 3 = mochila) da arma numa foto viva.</summary>
        private int LiveSlotOfWeapon(
            WeaponCardState.CardSnapshot snapshot, int weaponIndex)
        {
            for (int slot = 0; slot < WeaponSlotCount; slot++)
                if (LiveSlotWeaponIndex(snapshot, slot) == weaponIndex)
                    return slot;
            return 0;
        }

        /// <summary>Lembra no status que o punho segue ativo, se for o
        /// caso — pelo armado da foto viva conferida, não pelo pin.</summary>
        private static string FistSuffix(bool isArmed) =>
            isArmed ? "" : " Punho continua ativo.";

        // ------------------------------------------------------------------ sincronia com o card

        /// <summary>Índice no loadout da arma exibida num slot (-1 = vazio).
        /// Leitura pública revalida o jogador/loadout antes: respawn
        /// com a mochila fechada não deixa a captura ler slot pela
        /// contagem de armas da vida anterior.</summary>
        public int WeaponIndexAtSlot(int slot)
        {
            if (!m_Destroyed) RefreshWeapons();
            return SlotWeaponIndex(slot);
        }

        /// <summary>Arma guardada exibida no cartão "NA MOCHILA" (-1 = nenhuma).</summary>
        public int StoredWeaponIndex
        {
            get
            {
                if (!m_Destroyed) RefreshWeapons();
                return StoredWeaponIndexCore();
            }
        }

        private int StoredWeaponIndexCore()
        {
            var stored = EffectiveStoredIndices();
            if (stored.Count == 0) return -1;
            // Módulo (não clamp): se a lista de guardadas encolheu
            // por uma troca fora da mochila, o pick velho continua
            // apontando p/ uma guardada real e o toque que alterna
            // não pula nenhuma.
            int pick = ((m_StoredPick % stored.Count) + stored.Count) %
                stored.Count;
            return stored[pick];
        }

        private int SlotWeaponIndex(int slot)
        {
            int weapon;
            switch (slot)
            {
                case 0: weapon = WeaponCardState.PrincipalIndex; break;
                case 1: weapon = WeaponCardState.SecondaryIndices[0]; break;
                case 2: weapon = WeaponCardState.SecondaryIndices[1]; break;
                case StoredSlot: weapon = StoredWeaponIndexCore(); break;
                default: return -1;
            }
            // Índice fora do loadout conhecido = slot vazio na tela
            // (sem nome/ícone arrastável de arma que não existe).
            return IsValidWeaponIndex(weapon) ? weapon : -1;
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
                if (!IsValidWeaponIndex(weapon) || weapon == principal ||
                    weapon == secondaries[0] || weapon == secondaries[1] ||
                    stored.Contains(weapon))
                    continue;
                stored.Add(weapon);
            }
            if (stored.Count == 0)
            {
                // Teto = loadout do CONTRATO (4), nunca o do template:
                // se o template tiver mais implementações que o card
                // conhece, inventar guardada de índice >= WeaponCount
                // criaria um cartão arrastável que o EquipFromBackpack
                // recusa em silêncio (arma fantasma).
                int loadoutCount = WeaponCardState.WeaponCount;
                if (m_Controller != null && m_Controller.WeaponCount > 0)
                    loadoutCount = Mathf.Min(loadoutCount,
                        m_Controller.WeaponCount);
                for (int weapon = 0; weapon < loadoutCount; weapon++)
                {
                    if (weapon != principal && weapon != secondaries[0] &&
                        weapon != secondaries[1])
                        stored.Add(weapon);
                }
            }
            return stored;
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
            // Estado VIVO, não o pin: abrir de dentro de um handler
            // de Changed anunciaria punho/guardada da rodada
            // anterior. A pintura segue o pin e a rodada final
            // coalescida repinta; o status não é repintado.
            var live = WeaponCardState.LatestSnapshot;
            // Sem loadout vivo o arrasto não equipa (gate do
            // HasLiveLoadout): status só de inspeção, sem
            // prometer troca que o drop recusaria em silêncio.
            if (!HasLiveLoadout())
                return "Toque p/ inspecionar os atributos.";
            int stored = live.StoredWeaponIndex;
            string storedText = IsValidWeaponIndex(stored)
                ? $"{WeaponName(stored)} guardada na mochila — arraste " +
                  "p/ Principal/Secundária p/ equipar. "
                : "";
            return live.IsArmed
                ? storedText + "Toque p/ inspecionar; arraste p/ trocar."
                : "Desarmado (punho). " + storedText +
                  "Arraste a principal p/ ela mesma p/ rearmar.";
        }

        private int FindDropTarget(Vector2 screenPoint, bool weapons)
        {
            if (m_View == null) return -1;
            if (weapons)
            {
                for (int i = 0; i < WeaponSlotCount; i++)
                {
                    var rect = m_View.WeaponSlots[i]?.Slot;
                    if (rect != null && rect.gameObject.activeInHierarchy &&
                        RectTransformUtility
                            .RectangleContainsScreenPoint(rect, screenPoint, null))
                        return i;
                }
            }
            else
            {
                for (int i = 0; i < GridCellCount; i++)
                {
                    var rect = m_View.ItemCells[i]?.Cell;
                    if (rect != null && rect.gameObject.activeInHierarchy &&
                        RectTransformUtility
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
            int generation = HudLocalPlayer.Generation;
            if (player != m_PlayerObject ||
                generation != m_PlayerGeneration)
            {
                // Troca de jogador local OU de geração (respawn no
                // mesmo objeto, nova sessão, desconexão p/ null ou
                // primeiro spawn): nenhum arrasto/dedo do spawn
                // anterior sobrevive e o WeaponController é resolvido
                // de novo (componente pode ter trocado com o spawn).
                // Atualizar os campos ANTES de cancelar é o que impede
                // recursão — o RefreshAll reentrante do cancelamento
                // chama RefreshWeapons de novo e já encontra o spawn
                // novo registrado (a guarda m_CancellingDrags cobre o
                // caminho inverso, Close -> cancelar -> aqui).
                m_PlayerObject = player;
                m_PlayerGeneration = generation;
                m_Controller = ResolveController(player);
                // Caches/seleções da vida/sessão anterior não atravessam:
                // inventário velho (ainda vivo numa cena/sessão anterior)
                // mostraria quantidade fantasma, personalização velha
                // bloquearia/entregaria p/ o objeto errado e seleção de
                // item/slot apontaria p/ conteúdo que já trocou. A
                // redescoberta é preguiçosa (ItemQuantity/Enforce/poll).
                // O CloseInternal logo abaixo, se fechar, redescobre a
                // personalização p/ entregar os controles a ela.
                m_Inventory = null;
                m_NextInventorySearchAt = 0f;
                m_Customize = null;
                m_SelectedWeaponSlot = 0;
                m_StoredPick = 0;
                m_SelectedItemCell = -1;
                CancelAllDrags();
                // Aberta numa geração e o spawn trocou debaixo dela
                // (morte+respawn entre polls, card mudou e chamou
                // RefreshAll): fecha com semântica de morte em vez de
                // o spawn novo herdar painel/arrasto da vida anterior.
                // Na abertura ainda não há geração amarrada e quem
                // amarra é o Open logo depois daqui.
                if (IsOpen && m_HasOpenGeneration &&
                    generation != m_OpenGeneration)
                    CloseInternal(resetAll: true);
            }
            else if (player != null &&
                     (m_Controller == null ||
                      !m_Controller.transform.IsChildOf(
                          player.transform) ||
                      !IsLiveController(m_Controller)))
            {
                // Controller destruído (fake-null), solto do
                // jogador ou morto na mesma geração (desligado/
                // despawnado/sem armas, com um substituto vivo ao
                // lado): re-resolve preferindo o vivo em vez de
                // operar sobre o órfão — armas/contagem dele são
                // fantasma do spawn atual e equipar ficava barrado
                // p/ sempre pelo loadout morto mesmo com substituto.
                // Sem vivo nenhum, mantém o filho atual p/ exibição
                // (o gate de equipar continua barrando).
                var resolved = ResolveController(player);
                if (resolved != null &&
                    (IsLiveController(resolved) ||
                     m_Controller == null ||
                     !m_Controller.transform.IsChildOf(
                         player.transform)))
                    m_Controller = resolved;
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
            // Cache desligado/destruído (HUD reconstruído na mesma
            // geração, módulo antigo desativado) não lê quantidade
            // congelada: item gasto no inventário novo aparecia
            // vivo na grade e a troca de célula operava sobre
            // fantasma. Cache ATIVO mas fora do root atual idem:
            // ele foi adquirido do HUD anterior (antes do rebuild/
            // re-Init) e, sem revalidar, a preferência por root da
            // busca nunca rodava — a grade/capacidade/info e o
            // gate de troca liam a quantidade do inventário velho
            // p/ sempre, mesmo com o inventário deste HUD ativo
            // ao lado. Rebusca preferindo um ativo sob o root
            // (teto 2/s p/ não varrer a cena por célula); sem
            // nenhum sob o root, o cache ativo segue como reserva
            // (mesmo critério da busca) e sem inventário ativo a
            // quantidade é desconhecida (-1, item não aparece).
            var hudRoot = m_View?.Root != null
                ? m_View.Root.parent : null;
            bool cacheUsable = m_Inventory != null &&
                m_Inventory.isActiveAndEnabled;
            bool cacheUnderRoot = cacheUsable &&
                (hudRoot == null ||
                 m_Inventory.transform.IsChildOf(hudRoot));
            if (!cacheUnderRoot)
            {
                if (Time.unscaledTime >= m_NextInventorySearchAt)
                {
                    m_NextInventorySearchAt =
                        Time.unscaledTime + 0.5f;
                    HealthInventoryUpdater firstActive = null;
                    HealthInventoryUpdater underRoot = null;
                    foreach (var candidate in FindObjectsByType
                                 <HealthInventoryUpdater>(
                                     FindObjectsInactive.Include,
                                     FindObjectsSortMode.None))
                    {
                        if (candidate == null ||
                            !candidate.isActiveAndEnabled)
                            continue;
                        // Ativo sob o MESMO root do HUD vence:
                        // inventário de um HUD anterior ainda
                        // ativo na cena leria quantidade fantasma
                        // da sessão passada. Sem nenhum sob o
                        // root, vale o primeiro ativo.
                        if (hudRoot != null &&
                            candidate.transform.IsChildOf(hudRoot))
                        {
                            underRoot = candidate;
                            break;
                        }
                        if (firstActive == null)
                            firstActive = candidate;
                    }
                    // Sob o root troca já; sem ele, cache ativo de
                    // fora continua reserva (não some com o item
                    // só porque o root mudou) e cache morto/null
                    // cai p/ o primeiro ativo, se houver.
                    if (underRoot != null)
                        m_Inventory = underRoot;
                    else if (!cacheUsable)
                        m_Inventory = firstActive;
                }
                else if (!cacheUsable && m_Inventory != null)
                {
                    m_Inventory = null; // não lê o congelado
                }
            }
            return m_Inventory != null
                ? m_Inventory.GetQuantity(item) : -1;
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
            // Init pedido por handler da pintura assenta no fim
            // do refresh mais externo (ver m_RefreshDepth), sem
            // trocar a view debaixo dos passos que faltam.
            m_RefreshDepth++;
            try
            {
                RefreshWeapons();
                LayoutCards();
                RefreshWeaponCards();
                RefreshItemCells();
                RefreshCapacity();
                RefreshAttributes();
                RefreshItemInfo();
            }
            finally
            {
                m_RefreshDepth--;
                if (m_RefreshDepth == 0) ApplyPendingInit();
            }
        }

        /// <summary>
        /// RefreshAll de pós-ação com enforce no finally: repintar
        /// liga/desliga cartões e dispara handler síncrono que
        /// pode matar/abrir menu/editor — ou lançar. Sem o
        /// finally, exceção da repintura pulava o enforce que
        /// vinha depois e o painel ficava aberto atrás da morte/
        /// do menu até o Update (equipar pela API nesse intervalo
        /// já era barrado pelo enforce dela; o painel fantasma,
        /// não). A exceção original segue p/ quem chamou.
        /// </summary>
        private void RefreshAllAndEnforce()
        {
            try { RefreshAll(); }
            finally
            {
                if (IsOpen)
                    EnforceUsableOrClose(refreshCustomize: true);
            }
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
                    // Sem arma/dados reais o ícone some (o sprite de
                    // reserva é um rifle: apagado, ele viraria um
                    // rifle fantasma no slot de outra arma).
                    color.a = !hasWeapon ? 0f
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
                ApplyDragHighlightBorder(view.Border, true, slot);
            }
        }

        /// <summary>
        /// Borda do destino do arrasto por cima da repintura
        /// comum: o poll/Changed repinta as bordas no estado
        /// normal e, sem reaplicar aqui, o destaque sumia no
        /// meio do gesto (e o OnCardDragMoved seguinte, no mesmo
        /// alvo, nem reaplicava). Cancelar/soltar zera o índice
        /// antes de repintar, então nada fica destacado órfão.
        /// </summary>
        private void ApplyDragHighlightBorder(Image border,
            bool isWeapon, int index)
        {
            if (border == null || m_HighlightIndex != index ||
                m_HighlightIsWeapon != isWeapon) return;
            border.sprite = HealthInventoryIcons.BorderSelected;
            border.color = Color.white;
        }

        /// <summary>
        /// Grade íntegra: cada item (kit/energético/granada) no máximo
        /// uma vez, índice inválido vira célula vazia e item que sumiu
        /// da grade volta p/ a primeira célula vazia — nunca item
        /// duplicado em duas células nem item real sem célula na
        /// mochila. Quantidade zero não sai da grade (só esconde o
        /// cartão; ao voltar a quantidade, reaparece na mesma célula).
        /// </summary>
        private static void SanitizeGrid()
        {
            var seen = new bool[ItemNames.Length];
            for (int cell = 0; cell < GridCellCount; cell++)
            {
                int item = s_Grid[cell];
                if (item < 0) { s_Grid[cell] = -1; continue; }
                if (item >= ItemNames.Length || seen[item])
                {
                    s_Grid[cell] = -1;
                    continue;
                }
                seen[item] = true;
            }
            for (int item = 0; item < ItemNames.Length; item++)
            {
                if (seen[item]) continue;
                for (int cell = 0; cell < GridCellCount; cell++)
                {
                    if (s_Grid[cell] >= 0) continue;
                    s_Grid[cell] = item;
                    break;
                }
            }
        }

        private void RefreshItemCells()
        {
            SanitizeGrid();
            for (int cell = 0; cell < GridCellCount; cell++)
            {
                var view = m_View.ItemCells[cell];
                if (view == null) continue;
                int item = s_Grid[cell];
                int quantity = item >= 0 ? ItemQuantity(item) : 0;
                // Quantidade desconhecida (sem inventário: -1) não é
                // item: mostrar "--" arrastável era fantasma de uma
                // sessão/inventário que já não existe.
                bool hasItem = item >= 0 && quantity > 0;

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
                    ApplyDragHighlightBorder(view.Border, false, cell);
                    continue;
                }

                if (view.Icon != null)
                {
                    view.Icon.sprite = item == 0 ? HealthInventoryIcons.Medkit
                        : item == 1 ? HealthInventoryIcons.EnergyDrink
                        : HealthInventoryIcons.Grenade;
                }
                if (view.Quantity != null)
                    view.Quantity.text = quantity.ToString();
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
                ApplyDragHighlightBorder(view.Border, false, cell);
            }
        }

        private void RefreshCapacity()
        {
            if (m_View.Capacity == null) return;
            SanitizeGrid();
            int used = 0;
            for (int cell = 0; cell < GridCellCount; cell++)
            {
                int item = s_Grid[cell];
                if (item >= 0 && ItemQuantity(item) > 0) used++;
            }
            m_View.Capacity.text = $"{used} / {GridCellCount} espaços";
        }

        private void RefreshItemInfo()
        {
            if (m_View == null) return;
            // Grade íntegra antes de ler (como células/capacidade):
            // info chamada sem o RefreshItemCells antes — ou após
            // handler que mexeu na grade — não lê item duplicado/
            // fora do teto nem estoura ItemNames/ItemDescriptions.
            SanitizeGrid();
            long epoch = m_OpenEpoch;
            int selectedCell = m_SelectedItemCell;
            // Teto também: seleção fora da grade (estado mexido por
            // fora) não estoura s_Grid nem mostra item fantasma.
            int item = selectedCell >= 0 &&
                    selectedCell < GridCellCount
                ? s_Grid[selectedCell] : -1;
            if (item >= ItemNames.Length) item = -1;
            int quantity = item >= 0 ? ItemQuantity(item) : 0;
            // Leitura da quantidade pode disparar handler que
            // fecha+reabre ou troca a seleção: não pintar a info
            // capturada sobre a abertura/seleção nova (ela já se
            // pintou; o poll seguinte confere de novo).
            if (epoch != m_OpenEpoch ||
                selectedCell != m_SelectedItemCell ||
                (selectedCell >= 0 && selectedCell < GridCellCount &&
                 s_Grid[selectedCell] != item)) return;
            // Sem early-return por título ausente: corpo sem título
            // também limpa, senão a descrição velha ficava órfã.
            if (item < 0 || quantity <= 0)
            {
                if (m_View.ItemInfoTitle != null)
                    m_View.ItemInfoTitle.text = "";
                if (m_View.ItemInfoBody != null) m_View.ItemInfoBody.text = "";
                return;
            }
            if (m_View.ItemInfoTitle != null)
                m_View.ItemInfoTitle.text =
                    $"{ItemNames[item]}  ×{quantity}";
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
            if (m_View == null) return;
            // Foto da abertura/seleção: arma e atributos são
            // capturados antes do laço, e ligar/desligar linha
            // (SetActive) dispara handler síncrono que pode
            // fechar+reabrir ou trocar a seleção — seguir o laço
            // pintava atributos da arma anterior sobre a abertura
            // nova até o poll seguinte. Época/seleção mudaram:
            // aborta (a abertura nova já se pintou no Open).
            long epoch = m_OpenEpoch;
            int selectedSlot = m_SelectedWeaponSlot;
            int selectedWeapon = SlotWeaponIndex(selectedSlot);
            var weapon = WeaponAtSlot(selectedSlot);
            var data = weapon != null ? weapon.GetWeaponData() : null;
            var attributes = data != null
                ? BuildAttributes(weapon, data)
                : new List<Attribute>();
            // Idem arma do slot trocada no handler (equipar/card
            // substituto sem fechar): a repintura aninhada já
            // mostrou a nova; não sobrescrever com a foto velha.
            if (epoch != m_OpenEpoch ||
                selectedSlot != m_SelectedWeaponSlot ||
                SlotWeaponIndex(selectedSlot) != selectedWeapon ||
                WeaponAtSlot(selectedSlot) != weapon) return;
            if (m_View.AttributeTitle != null)
            {
                m_View.AttributeTitle.text = data != null
                    ? $"{DisplayName(data).ToUpperInvariant()} [{CategoryName(data)}]"
                    : selectedWeapon >= 0
                        ? WeaponName(selectedWeapon).ToUpperInvariant()
                        : "SEM ARMA";
            }

            for (int i = 0; i < AttributeRowCount; i++)
            {
                if (epoch != m_OpenEpoch ||
                    selectedSlot != m_SelectedWeaponSlot ||
                    SlotWeaponIndex(selectedSlot) != selectedWeapon ||
                    WeaponAtSlot(selectedSlot) != weapon) return;
                var row = m_View.AttributeRows[i];
                if (row == null) continue;
                bool visible = i < attributes.Count;
                // Linha oculta/sem root também limpa texto/barra:
                // resíduo reativado por fora não mostra atributo
                // da arma anterior.
                if (row.Label != null)
                    row.Label.text = visible ? attributes[i].Label : "";
                if (row.Value != null)
                    row.Value.text = visible ? attributes[i].Value : "";
                if (row.BarFill != null)
                {
                    row.BarFill.fillAmount = visible &&
                            attributes[i].Bar >= 0f
                        ? Mathf.Clamp01(attributes[i].Bar) : 0f;
                    var color = row.BarFill.color;
                    color.a = visible && attributes[i].Bar >= 0f
                        ? 0.9f : 0f;
                    row.BarFill.color = color;
                }
                if (row.Root != null && row.Root.activeSelf != visible)
                    row.Root.SetActive(visible);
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

        /// <summary>
        /// Desligar é acumulativo e repetível (poll de redescoberta):
        /// controle que nasceu depois da abertura também desliga, sem
        /// limpar a lista e esquecer quem já estava desligado — limpar
        /// aqui era o caminho p/ controle preso p/ sempre. Quem já
        /// está desligado é pulado (não entra na lista, então fechar
        /// não religa o que outro sistema desligou). Cada componente é
        /// contido: um que lança ao desligar sai da lista p/ o poll
        /// tentar de novo; um que lança ao religar FICA na lista p/ o
        /// retry do Update — nenhum erro aborta os demais nem spamma
        /// (log uma vez por episódio).
        /// </summary>
        private void SetGameplayInputEnabled(bool enabled)
        {
            Exception firstFailure = null;
            if (!enabled)
            {
                if (m_View?.Root == null) return;
                var hudRoot = m_View.Root.parent;
                if (hudRoot == null) return;
                foreach (Behaviour b in
                         hudRoot.GetComponentsInChildren<Behaviour>(true))
                {
                    // Handler de um OnDisable pode fechar (morte/
                    // menu), desativar ou destruir o controlador no
                    // meio do laço: o fechamento já religou/entregou
                    // a lista e seguir desligando o resto prendia
                    // controles com a mochila fechada — sem Update
                    // (disable/destroy) nem resíduo recolhível.
                    // Dentro do CloseInternal (entrega tardia) o
                    // laço continua: quem desliga ali é o próprio
                    // fechamento, p/ entregar ao editor.
                    if (!IsOpen && !m_Closing) break;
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
                    bool tracked = m_DisabledWhileOpen.Contains(b);
                    if (!tracked) m_DisabledWhileOpen.Add(b);
                    try
                    {
                        b.enabled = false;
                    }
                    catch (Exception e)
                    {
                        firstFailure ??= e;
                        if (!tracked) m_DisabledWhileOpen.Remove(b);
                    }
                }
            }
            else
            {
                // Cópia: sucesso sai da lista, falha fica p/ retry.
                foreach (Behaviour b in
                         m_DisabledWhileOpen.ToArray())
                {
                    if (b == null)
                    {
                        m_DisabledWhileOpen.Remove(b);
                        continue;
                    }
                    try
                    {
                        b.enabled = true;
                        m_DisabledWhileOpen.Remove(b);
                    }
                    catch (Exception e) { firstFailure ??= e; }
                }
            }
            if (firstFailure != null)
            {
                if (!m_InputErrorLogged)
                {
                    m_InputErrorLogged = true;
                    Debug.LogError("[HudMobile] " +
                        (enabled ? "Religar" : "Desligar") +
                        " controle de entrada da mochila lançou; " +
                        $"demais seguiram e há retry: {firstFailure}");
                }
            }
            else
            {
                m_InputErrorLogged = false;
            }
        }

        /// <summary>
        /// Zera ação em curso + mira numa borda da mochila (abrir, TODO
        /// fechamento via CloseInternal e segundo plano) pelo reset
        /// atômico da ponte, não por subconjunto manual: a lista à mão
        /// esquecia o espelho da mira (AimingHeld), a posse do giro
        /// (dono preso bloqueia a câmera ou deixa o dedo antigo retomar
        /// o giro) e o estado da âncora do joystick×correr/exausto.
        /// <paramref name="resetAll"/> escolhe a semântica:
        /// ResetActionInput (menu/fechamento comum, CrouchToggled
        /// preservado — fechar a mochila não levanta o jogador
        /// agachado) ou ResetAllInput (morte/desconexão/geração
        /// trocada: renasce em pé, tudo exige toque novo). A ponte só
        /// tem o ESPELHO da mira, então HudAimState.Reset() no meio do
        /// sanduíche desliga a fonte, dispara AimingChanged (sair do
        /// ADS) e o segundo reset apaga qualquer latch que um assinante
        /// religue de forma síncrona. Cada passo é contido: passo que
        /// lança não impede os demais (sem isto, exceção no primeiro
        /// reset deixava a mira ligada). Idempotente: já sem mira, não
        /// dispara evento. Nos fechamentos roda DEPOIS de
        /// religar/entregar os controles, p/ latch religado por
        /// OnEnable também morrer aqui; dedo que continua abaixado não
        /// retoma nada, exige toque novo.
        /// </summary>
        private void ResetActionAndAimInput(bool resetAll = false)
        {
            Exception firstFailure = null;
            RunCloseStep(() =>
            {
                if (resetAll) HudInputBridge.ResetAllInput();
                else HudInputBridge.ResetActionInput();
            }, ref firstFailure);
            RunCloseStep(HudAimState.Reset, ref firstFailure);
            RunCloseStep(() =>
            {
                if (resetAll) HudInputBridge.ResetAllInput();
                else HudInputBridge.ResetActionInput();
            }, ref firstFailure);
            if (firstFailure != null)
            {
                if (!m_ResetErrorLogged)
                {
                    m_ResetErrorLogged = true;
                    Debug.LogError("[HudMobile] Reset de ação/mira da " +
                        "mochila lançou; demais passos " +
                        $"rodaram: {firstFailure}");
                }
            }
            else m_ResetErrorLogged = false;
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
