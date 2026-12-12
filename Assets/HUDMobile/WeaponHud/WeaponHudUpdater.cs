using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.HealthInventory;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// Fase 4 (Frente 2 — lógica troca/desarmar): executa no personagem o
    /// estado do card (<see cref="WeaponCardState"/>: principal + 2
    /// secundárias + punho; resto na mochila) e alimenta o visual do card
    /// (WeaponHudModule: card grande = principal, slots [secundária 0,
    /// secundária 1, punho]). nameText/slotNames chegam null (card sem
    /// nome, como a referência) e nunca são escritos.
    ///
    /// TROCA principal↔secundária: o WeaponController não expõe troca
    /// pública — só escuta os GameEvents privados
    /// onNextWeaponPressedEvent/onPreviousWeaponPressedEvent (os mesmos das
    /// teclas, via ShooterInputHandler). Lemos esses eventos (e
    /// m_WeaponImplementations) por reflection, como nas fases 2/3, e
    /// disparamos next/previous pelo caminho mais curto até a nova
    /// principal, UM passo por tentativa. Pré-checamos as guardas do
    /// template (morto, recarregando, arma obstruída via
    /// AimController.IsWeaponObstructed cacheado) antes de disparar —
    /// passo recusado não vira "pendente" imaginário. Se a guarda
    /// bloquear, o pedido fica pendente e é tentado de novo a cada
    /// 0,3 s SEM deadline abandonando a sincronização enquanto vivo:
    /// aos 6 s sai um aviso (log + status) e a tentativa continua até
    /// equipar de verdade — o card já mostra a nova principal e o
    /// StatusMunicao mostra o motivo (prioridade: Desarmado >
    /// Recarregando > Obstruída > Trocando > Recarregar); a secundária
    /// ainda equipada fica com a borda de destaque
    /// branca nesse intervalo (nada de fingir que já trocou). Só
    /// disparamos com CurrentWeapon != null (HandleNext/Previous do
    /// template desreferenciam CurrentWeapon sem checar null).
    ///
    /// DESARMAR (punho) — o que o template tem de verdade, conferido:
    /// NÃO existe unequip/sem-arma no WeaponController: depois do spawn do
    /// loadout CurrentWeapon nunca volta a null e
    /// PlayerWeaponState.hasWeapon é sempre (CurrentWeapon != null).
    /// O caminho honesto sem tocar esqueleto/animações/modelo nem o
    /// template:
    /// 1. Esconder a arma da mão/costas: WeaponController.
    ///    SetCurrentWeaponActive(false) — API pública do template, a mesma
    ///    que o ShooterAddon usa ao eliminar o jogador. Ela desliga os
    ///    componentes visuais da arma via ComponentController do Netcode,
    ///    que SINCRONIZA em rede (outros jogadores também não veem a arma).
    ///    As demais armas do loadout já nascem inativas; só a equipada é
    ///    visível, então esconder a equipada = nenhuma arma no corpo.
    ///    Chamamos só em transição (SetEnabled manda RPC a cada chamada).
    /// 2. Pose de mãos livres: o próprio template zera o peso da camada
    ///    "UpperBody" do Animator quando hasWeapon é falso
    ///    (ApplyPlayerWeaponState). Reproduzimos esse estado localmente
    ///    (SetLayerWeight 0, reaplicado no poll se algo restaurar) sem
    ///    editar animação/esqueleto nenhum; ao rearmar volta a 1.
    ///    Limite honesto (histórico): hasWeapon em rede continuava true e
    ///    a pose remota permanecia — corrigido pelo patch SetUnequipped
    ///    abaixo, que este updater agora chama.
    /// 3. Bloquear atirar/mirar pelo caminho que já existe: desarmado,
    ///    HudInputBridge.SelectedSlot sai do modo arma (3) para o sentinela
    ///    <see cref="SlotUnarmed"/> (4) — o CoreInputHandler só dispara o
    ///    evento de tiro com SelectedSlot == 3 (touch E dispositivo), o
    ///    AimButton desliga a mira com SelectedSlot != 3 e a mira central
    ///    apaga. Somamos FireHeld=false, StopFiring() e
    ///    HudAimState.SetAiming(false) (o HudAimIntegrator destoggle a mira
    ///    do template; sem mirar o template nem atira —
    ///    HandleFirePressed exige m_IsAiming). Se o jogador selecionar
    ///    kit/energético/granada desarmado, o slot do item é respeitado
    ///    (tiro/mira continuam bloqueados, != 3). Com o patch abaixo, o
    ///    toggle de mira por dispositivo também é recusado desarmado
    ///    (ShooterAddon.HandleAimToggled) e tiro/recarga/troca têm gate
    ///    no próprio WeaponController. Tocar no botão de mira desarmado
    ///    liga e o watchdog do AimButton (SelectedSlot != 3) desliga no
    ///    mesmo frame; nosso poll também força desligado.
    /// 4. Recarga/morte/rede: desarmar durante a recarga não a cancela (o
    ///    timer do AmmoHandler termina escondido; rearmar mostra o pente
    ///    recarregado). Morto, quem manda na visibilidade é o ShooterAddon
    ///    (OnEliminated) — não tocamos em nada até renascer; no respawn
    ///    reaplicamos o estado do card (desarmado volta a esconder SÓ a
    ///    equipada que o addon religou, preservando o registro das
    ///    demais escondidas não-equipadas p/ religar ao rearmar — limpar
    ///    o registro todo perdia essas armas p/ sempre; armado reequipa
    ///    a principal). Com o patch, o respawn desarmado nem religa a
    ///    arma (SetEliminated respeita o punho) e a troca por teclado
    ///    desarmado é recusada no WeaponController; o poll/registro
    ///    seguem como fallback.
    ///
    /// REARMAR: tocar no card (principal), numa secundária ou equipar da
    /// mochila para a principal: mostra a arma, restaura a camada
    /// UpperBody, SelectedSlot volta a 3 (modo arma) e equipa a principal
    /// pelo sistema do template. Tocar no card ARMADO recarrega (como na
    /// referência); DESARMADO, tocar no card rearma a principal.
    ///
    /// MEDIDOR: sempre a PRINCIPAL (ícone real WeaponData.weaponIcon,
    /// munição real do pente — template não tem reserva, sem "∞").
    /// Desarmado: ícone do punho (FistIcon, Frente 5), munição "—",
    /// StatusMunicao "Desarmado", barra vazia — nenhuma munição falsa.
    /// Secundárias mostram ícone/munição reais daquela arma; punho sem
    /// munição. Destaque do slot ativo: borda branca forte (sem amarelo).
    ///
    /// PATCH APLICADO (frente punho em rede): WeaponController.
    /// SetUnequipped(bool)/IsUnequipped + SetEliminated(bool) — hasWeapon
    /// falso em rede desarmado (UpperBody zerada em todos os clientes e
    /// no late-join), gates de tiro/recarga/troca no WeaponController e
    /// de mira no ShooterAddon.HandleAimToggled, e arma equipada
    /// escondida E detachada desarmado/morto (só esconder não bastava: o
    /// AttachableBehaviour força os renderers no attach, inclusive no
    /// OnNetworkSessionSynchronized do late-join). Este updater chama
    /// SetUnequipped no DisarmNow, no rearmar (antes de mostrar/trocar)
    /// e no poll do EnforceCardState quando a transição se perdeu
    /// (spawn já desarmado, rearmou morto); os passos 1–3 acima seguem
    /// como camada local/fallback. Dependência conhecida: o peso
    /// UpperBody local ainda tem o HudHipCarryPose amortecendo para 1,0
    /// com o gate fechado (desarmado) contra o 0 deste poll, e o
    /// NetworkAnimator sincroniza esse peso para os remotos — a pose
    /// remota só fica estável quando aquela frente alinhar o peso
    /// desarmado. Attach/detach/SetEnabled exigem autoridade do objeto
    /// (Distributed Authority: dono; client-server não-host já não
    /// attachava antes) — confirmar a topologia real em runtime.
    /// </summary>
    public sealed class WeaponHudUpdater : MonoBehaviour
    {
        /// <summary>
        /// SelectedSlot sentinela "desarmado" (fora dos slots 0..3 do
        /// inventário rápido): bloqueia tiro/mira pelos gates existentes
        /// sem selecionar item nenhum. O HealthInventoryUpdater faz clamp
        /// só na exibição (nenhum slot visual destacado).
        /// </summary>
        public const int SlotUnarmed = 4;

        // Poll de 20×/s, mas LEVE no estado estacionário: sem reflection
        // repetida, sem alocação e sem escrita em UI quando nada mudou
        // (ver caches abaixo). O template não expõe evento público por
        // arma de munição/estado (os GameEvents do AmmoHandler são
        // serializados e compartilhados), então o poll continua sendo
        // quem detecta tiro/recarga/obstrução/morte — baixar a
        // frequência atrasaria munição, "Recarregando…" e o enforce do
        // punho; o custo é que tinha de cair, não a cadência.
        private const float PollInterval = 0.05f;
        // Re-checagem do EnabledState da arma já escondida (religação
        // por respawn perdida entre polls): reflection+boxing, então
        // 5×/s basta — o caminho normal (WasDead) nem passa por aqui.
        private const float HiddenRecheckInterval = 0.2f;
        // Componente tardio (controller/animator/aim ainda ausentes no
        // jogador): nova busca no máximo 2×/s — sem isto o poll fazia
        // GetComponentInChildren (e reflection do aim) 20×/s enquanto
        // o componente não existia (ex.: cena sem WeaponController).
        private const float ComponentRetryInterval = 0.5f;
        private const float EquipRetryInterval = 0.3f;
        // NÃO é deadline: aos 6 s só avisa; a sincronização continua
        // tentando enquanto vivo até a principal equipar de verdade.
        private const float EquipWarnAfter = 6f;

        // Destaque do slot ativo: branco forte, sem amarelo (contrato F1).
        private static readonly Color ActiveBorderColor =
            new Color(1f, 1f, 1f, 0.9f);

        // Reflection nos campos privados do WeaponController (ver doc).
        private static FieldInfo s_ImplementationsField;
        private static FieldInfo s_AttachablesField;
        private static FieldInfo s_NextWeaponField;
        private static FieldInfo s_PreviousWeaponField;
        private static FieldInfo s_AimControllerField;
        // Destino da troca em animação no template (m_PendingWeaponIndex,
        // -1 = nenhuma): fonte autoritativa do "passo em andamento".
        // Sem lê-lo, o pendente local expirava em tempo não-escalado
        // (pausa/timeScale baixo) com a troca ainda viva no template e
        // o retry disparava outro next/previous — que o template conta
        // a partir do pendente dele, ultrapassando a principal.
        private static FieldInfo s_PendingWeaponField;
        private static bool s_ReflectionReady;
        // Membros do ComponentController (tipo do Netcode, só via
        // reflection): resolvidos 1× por tipo, não a cada poll. O uso
        // repetido (re-checagem do escondido, 5×/s desarmado) vai por
        // delegates bound à instância (cache por índice, abaixo):
        // GetValue/Invoke por reflection boxeava o bool a cada
        // re-checagem; delegate bound não boxeia nem reflete. Os
        // MethodInfo ficam como fallback se CreateDelegate recusar.
        private static System.Type s_ComponentControllerType;
        private static MethodInfo s_EnabledStateGetter;
        private static MethodInfo s_SetEnabledMethod;
        private static readonly object[] s_EnabledTrueArgs = { true };
        private static readonly object[] s_EnabledFalseArgs = { false };

        // Referências visuais (preenchidas pelo módulo em Init).
        private GameObject m_MeterRoot;
        private Image m_MeterIcon;
        private Text m_AmmoText;
        private Text m_StatusText;
        private Image m_BarFill;
        private GameObject m_RowRoot;
        private readonly GameObject[] m_SlotRoots =
            new GameObject[WeaponHudModule.SlotCount];
        private readonly Image[] m_SlotIcons =
            new Image[WeaponHudModule.SlotCount];
        private readonly Text[] m_SlotAmmos =
            new Text[WeaponHudModule.SlotCount];
        private readonly Image[] m_SlotBorders =
            new Image[WeaponHudModule.SlotCount];
        private bool m_Initialized;

        // Estado lido do template.
        private GameObject m_PlayerObject;
        private WeaponController m_Controller;
        // Mesmo AimController que o WeaponController consulta nas
        // guardas (campo privado dele, lido 1x por personagem).
        private AimController m_AimController;
        private Animator m_Animator;
        private int m_UpperBodyLayer = -1;
        private readonly List<ModularWeapon> m_Weapons =
            new List<ModularWeapon>();
        private float m_NextPoll;
        private string m_LastAmmoText;
        // Últimos pedaços passados a SetAmmoText: punho/sem-arma chamam
        // com os mesmos literais a cada poll — sem isto a interpolação
        // rich-text alocava 20×/s mesmo com o texto já exibido.
        private string m_LastAmmoCurrentText;
        private string m_LastAmmoMaxText;
        // Caches por personagem/controller (invalidados na troca):
        // as listas do WeaponController são readonly e só são
        // limpas/repreenchidas no spawn — guardar a referência e
        // conferir contagem/elementos (≤4) substitui o GetValue de
        // reflection + reconstrução de m_Weapons a cada poll/chamada.
        private WeaponController m_CachesForController;
        private List<IWeapon> m_Implementations;
        private IList m_Attachables;
        private Component[] m_AttachableCache = new Component[4];
        private Component[] m_ComponentControllerCache =
            new Component[4];
        // Delegates bound ao ComponentController de cada índice
        // (EnabledState/SetEnabled sem reflection nem boxing);
        // invalidados junto do cache acima quando o attachable troca.
        private System.Func<bool>[] m_EnabledStateCache =
            new System.Func<bool>[4];
        private System.Action<bool>[] m_SetEnabledCache =
            new System.Action<bool>[4];
        // GameEvents next/previous do controller atual, lidos por
        // reflection 1× por controller: o retry de equipar (0,3 s,
        // enquanto a troca está bloqueada) não reflete a cada passo.
        private WeaponController m_EventsForController;
        private GameEvent m_NextWeaponEvent;
        private GameEvent m_PreviousWeaponEvent;
        private float m_NextHiddenRecheck;
        private float m_NextComponentRetry;
        // PERFORMANCE: o poll roda 20×/s e montava as strings de munição
        // (ToString + interpolação + rich-text) mesmo sem mudança. Cache
        // dos inteiros: string só é montada quando a munição muda.
        private int m_LastAmmoCurrent = int.MinValue;
        private int m_LastAmmoMax = int.MinValue;
        private readonly int[] m_LastSlotAmmo = { int.MinValue, int.MinValue, int.MinValue, int.MinValue };
        private readonly int[] m_LastSlotAmmoMax = { int.MinValue, int.MinValue, int.MinValue, int.MinValue };
        private string m_LastStatusText;
        private Sprite m_LastMeterIcon;
        // Arma à qual o sprite exibido no card pertence (-1 punho/
        // nenhuma) e idem por slot secundário. É o que permite ao
        // fallback NÃO sobrescrever a silhueta correta: o módulo já
        // nasce com a silhueta da arma daquela posição (pistola/
        // escopeta/lança-granadas, não rifle) e, enquanto o ícone
        // real (WeaponData.weaponIcon) não existe — loadout ainda
        // spawnando, arma null, data sem ícone —, o sprite exibido
        // dessa mesma arma é mantido em vez de virar o rifle
        // genérico. Só cai no fallback quando o sprite atual é de
        // outra arma (ou do punho) e não há ícone real p/ mostrar.
        private int m_MeterIconForIndex = -1;
        private readonly int[] m_SlotIconForIndex =
            { -1, -1, -1, -1 };
        // Último sprite que este updater registrou em cada slot
        // (par do m_LastMeterIcon do card): o Poll só preserva a
        // silhueta de um slot se o sprite EXIBIDO ainda é esse —
        // sprite trocado por fora (outra arma viva) não é a
        // silhueta da secundária, mesmo com o dono registrado
        // certo. Sprite trocado que chega pelo Init (reparo do
        // módulo: morto/punho → silhueta da posição) é registrado
        // lá, da foto do card.
        private readonly Sprite[] m_LastSlotIconSprite =
            new Sprite[WeaponHudModule.SlotCount];
        // Layout do IconeArma no card grande: offsets-base capturados
        // uma única vez no Init (retângulo 236×86 do módulo) e flag do
        // layout estreito do punho (ver SetMeterIcon). A captura única
        // impede um Init repetido já desarmado de gravar o layout do
        // punho como se fosse a base das armas.
        private Vector2 m_MeterIconBaseOffsetMin;
        private Vector2 m_MeterIconBaseOffsetMax;
        private bool m_MeterIconBaseCaptured;
        private bool m_FistMeterLayoutApplied;
        // Poll leve desarmado: medidor do punho já aplicado (ícone/
        // "—"/"Desarmado"/barra vazia) não é reaplicado a cada poll —
        // os Set* já não escreviam nada com os mesmos literais, mas
        // pagavam comparações de string, o getter do FistIcon.Sprite
        // (checagens fake-null + textura) e leituras de cor/fill.
        // Cai ao armar (qualquer ramo armado do RefreshMeter) e no
        // Init (visual novo). Os relógios de recarga NÃO dependem
        // disto: ObserveReloads roda antes, armado ou punho.
        private bool m_FistMeterApplied;
        // Sprite do punho cacheado neste updater: o getter do
        // FistIcon já cacheia, mas cada leitura confere sprite E
        // textura com o == da Unity; aqui basta 1 checagem (a do
        // sprite guardado) e, se ele morrer (fake-null), a próxima
        // leitura volta ao getter, que regenera/reusa a textura.
        private Sprite m_FistSprite;
        // Texto de munição do slot punho já garantido vazio neste
        // visual (Init reseta): sem reler Text.text todo poll.
        private bool m_FistSlotAmmoCleared;
        // Recarga cronometrada POR ARMA (índice do loadout), observada
        // p/ o loadout inteiro a cada poll — não só principal/
        // equipada: duas armas podem recarregar ao mesmo tempo (a
        // equipada e a principal da troca pendente) e qualquer uma
        // pode virar principal no meio (troca, rearmar do punho,
        // equipar da mochila). Com um relógio só, a segunda herdava o
        // relógio da primeira ou reiniciava do zero ao virar
        // principal. Ver ObserveReloads.
        private readonly bool[] m_ReloadObserved =
            new bool[WeaponCardState.WeaponCount];
        private readonly ModularWeapon[] m_ReloadWeapons =
            new ModularWeapon[WeaponCardState.WeaponCount];
        private readonly float[] m_ReloadStartedAt =
            new float[WeaponCardState.WeaponCount];
        private readonly float[] m_ReloadDuration =
            new float[WeaponCardState.WeaponCount];
        private readonly float[] m_ReloadFromFraction =
            new float[WeaponCardState.WeaponCount];
        // Estado Reloading por arma NESTE poll (preenchido por
        // ObserveReloads, que roda antes do medidor): RefreshMeter
        // lê daqui em vez de re-consultar GetCurrentState da
        // principal/equipada — uma leitura de estado por arma/poll.
        private readonly bool[] m_ReloadingNow =
            new bool[WeaponCardState.WeaponCount];

        // Execução do card no personagem.
        private bool m_EquipRequested;
        // Principal do pedido vigente (-1 = nenhum): pedir de novo a
        // MESMA principal (OnEnable/Init por cima de um pedido já em
        // andamento) não reseta aviso nem o gate de retry — zerar o
        // retry fazia o Enforce do Poll seguinte disparar um segundo
        // passo next/previous a <0,3 s do passo já disparado.
        private int m_EquipTargetIndex = -1;
        private float m_EquipWarnAt;        // aviso aos 6 s, sem cancelar
        private bool m_EquipWarned;
        private float m_NextEquipRetry;
        private int m_PendingTarget = -1;   // passo disparado, em animação
        private int m_PendingFrom = -1;     // equipada real ao disparar
        private float m_PendingUntil;
        private readonly HashSet<int> m_HiddenWeaponIndices =
            new HashSet<int>();
        private bool m_LayerLowered;
        private bool m_WasDead;
        // Recarga pedida tocando no card durante a troca p/ a
        // principal (equipada ainda é a secundária): sem fila, o
        // toque era descartado e a principal pousava sem recarregar
        // (o template enfileira o reload por tecla na troca; o toque
        // no card chamava TryReload direto e nem chegava lá). A fila
        // é da arma principal do toque e morre em qualquer mudança
        // de card, morte ou troca de personagem — nunca recarrega
        // outra arma nem depois de desarmar.
        private int m_ReloadQueuedForIndex = -1;
        // Última foto do card APLICADA no personagem (contrato
        // HasSameEquippedAs): mudança só de secundária/guardada —
        // ou de principal com o punho ativo nos dois estados — não
        // reequipa nem re-desarma (sem roubar o slot de item, sem
        // resetar o aviso de troca, sem RPC repetido); só remonta o
        // visual via Poll, cujo EnforceCardState continua cobrindo
        // deriva do template (respawn, arma religada, equipar já
        // pedido). m_HasAppliedCard falso = nada aplicado ainda
        // (nascimento, re-enable, Init sem sistema de armas): a
        // primeira aplicação é sempre inteira, fora do teste —
        // nunca semear com default(CardSnapshot) p/ pulá-la.
        private WeaponCardState.CardSnapshot m_LastAppliedCard;
        private bool m_HasAppliedCard;

        /// <summary>Índice da arma equipada no loadout (-1 sem sistema; captura/teste).</summary>
        public int EquippedWeaponIndex =>
            m_Controller != null ? m_Controller.CurrentWeaponIndex : -1;

        /// <summary>Estado do card (atalhos p/ captura/teste).</summary>
        public bool IsArmed => WeaponCardState.IsArmed;
        public int PrincipalIndex => WeaponCardState.PrincipalIndex;

        public void Init(GameObject meterRoot, Image meterIcon, Text ammoText,
            Text nameText, Text statusText, Image barFill,
            GameObject rowRoot,
            GameObject[] slotRoots, Image[] slotIcons, Text[] slotNames,
            Text[] slotAmmos, Image[] slotBorders)
        {
            // nameText/slotNames: null por contrato (card sem nomes).
            _ = nameText;
            _ = slotNames;
            // Foto ÚNICA p/ registrar a quem pertencem os sprites com
            // que o visual nasceu: IsArmed/PrincipalIndex/GetSecondary
            // lidos em sequência podiam misturar estados se uma leitura
            // disparasse autorreparo+notificação e um handler trocasse
            // o card no meio — dono registrado de um estado, slots de
            // outro, e o fallback preservava a silhueta errada.
            var card = WeaponCardState.Current;
            m_MeterRoot = meterRoot;
            // Ícone novo = layout do punho ainda não aplicado NELE, e
            // o sprite com que ele nasceu é a silhueta da posição
            // atual do card (módulo constrói assim: principal armada
            // ou punho) — registrar a quem ele pertence p/ o fallback
            // não o sobrescrever com rifle antes do ícone real.
            // Re-Init com o MESMO ícone e o MESMO sprite preserva o
            // registro: o sprite exibido continua sendo o da arma
            // registrada, mesmo se o card mudou desde então. Sprite
            // DIFERENTE do último registrado só pode ter vindo do
            // módulo (construção/reparo: punho/morto → silhueta da
            // principal da foto, ex.: rearmou com o updater
            // desligado) — registra da foto, como ícone novo; sem
            // isto o dono velho (punho/outra arma) fazia o Poll
            // esconder a silhueta correta até o ícone real existir.
            if (meterIcon != m_MeterIcon)
                m_FistMeterLayoutApplied = false;
            if (meterIcon != m_MeterIcon ||
                (meterIcon != null &&
                 meterIcon.sprite != m_LastMeterIcon))
            {
                m_LastMeterIcon =
                    meterIcon != null ? meterIcon.sprite : null;
                m_MeterIconForIndex = card.IsArmed
                    ? card.PrincipalIndex : -1;
            }
            m_MeterIcon = meterIcon;
            // Offsets-base do IconeArma, capturados uma única vez: é o
            // retângulo que o módulo montou p/ as armas (236×86,
            // offsetMin(-236,-94)/offsetMax(0,-8) nas âncoras (1,1)) e
            // p/ onde o rearmar volta exato (ver SetMeterIcon).
            if (!m_MeterIconBaseCaptured && m_MeterIcon != null &&
                m_MeterIcon.rectTransform != null)
            {
                m_MeterIconBaseOffsetMin =
                    m_MeterIcon.rectTransform.offsetMin;
                m_MeterIconBaseOffsetMax =
                    m_MeterIcon.rectTransform.offsetMax;
                m_MeterIconBaseCaptured = true;
            }
            m_AmmoText = ammoText;
            m_StatusText = statusText;
            // Rebuild: textos novos precisam ser escritos de novo.
            m_LastAmmoCurrent = int.MinValue;
            m_LastAmmoMax = int.MinValue;
            m_LastAmmoText = null;
            m_LastAmmoCurrentText = null;
            m_LastAmmoMaxText = null;
            m_LastStatusText = null;
            for (int i = 0; i < m_LastSlotAmmo.Length; i++)
            {
                m_LastSlotAmmo[i] = int.MinValue;
                m_LastSlotAmmoMax[i] = int.MinValue;
            }
            m_FistMeterApplied = false;
            m_FistSlotAmmoCleared = false;
            m_BarFill = barFill;
            m_RowRoot = rowRoot;
            for (int i = 0; i < WeaponHudModule.SlotCount; i++)
            {
                // Arrays curtos/nulos viram slot ausente (o Poll já
                // trata cada referência null) em vez de derrubar o
                // Init inteiro com IndexOutOfRange/NullReference.
                m_SlotRoots[i] = At(slotRoots, i);
                // Slot novo nasce com a silhueta da secundária dele
                // (módulo): registrar a quem o sprite pertence p/ o
                // fallback preservar (ver m_MeterIconForIndex), da
                // mesma foto única do card grande.
                var slotIcon = At(slotIcons, i);
                // Slot novo, ou mesmo slot com sprite trocado pelo
                // módulo (reparo morto/punho → silhueta da
                // secundária da foto): registra dono+sprite da
                // foto. Mesmo sprite preserva o registro, mesmo se
                // o card mudou (sprite continua o da arma antiga e
                // o Poll esconde/troca, nunca preserva como dela).
                if ((slotIcon != m_SlotIcons[i] ||
                     (slotIcon != null &&
                      slotIcon.sprite != m_LastSlotIconSprite[i])) &&
                    i < m_SlotIconForIndex.Length)
                {
                    m_SlotIconForIndex[i] =
                        i == WeaponHudModule.FistSlotIndex
                            ? -1
                            : card.GetSecondary(i);
                    m_LastSlotIconSprite[i] =
                        slotIcon != null ? slotIcon.sprite : null;
                }
                m_SlotIcons[i] = slotIcon;
                m_SlotAmmos[i] = At(slotAmmos, i);
                m_SlotBorders[i] = At(slotBorders, i);
            }
            // Punho de verdade (Frente 5) no lugar do placeholder do módulo.
            if (m_SlotIcons[WeaponHudModule.FistSlotIndex] != null)
            {
                FistIcon.ApplyTo(m_SlotIcons[WeaponHudModule.FistSlotIndex]);
                m_LastSlotIconSprite[WeaponHudModule.FistSlotIndex] =
                    m_SlotIcons[WeaponHudModule.FistSlotIndex].sprite;
            }
            m_Initialized = true;
            // Init é aplicação de verdade também com o MESMO
            // jogador/controller já conhecidos: sem pedir aqui, o
            // RefreshController do Poll não pede (só pede em troca
            // de personagem/controller tardio), a foto semeada
            // abaixo fazia a próxima mudança só de secundária cair
            // no HasSameEquippedAs e pular — e principal fora da
            // mão (ex.: troca por teclado) nunca equipava. Já
            // pedido p/ a mesma principal, o pedido é preservado
            // (sem segundo passo); já equipada, o Enforce confirma
            // e limpa sem disparar passo. Punho: o Poll/Enforce
            // esconde, como antes.
            var initCard = WeaponCardState.Current;
            if (initCard.IsArmed)
                RequestEquipPrincipal(initCard.PrincipalIndex);
            Poll();
            // Init com sistema de armas é uma aplicação de verdade
            // (Poll/Enforce + equipar pedido no RefreshController):
            // semeia a última aplicada p/ a próxima mudança só de
            // secundária não reequipar. Sem controller ainda, NÃO
            // semeia — a primeira mudança aplica inteira e pede o
            // equipar que o Poll sem sistema não pôde pedir.
            if (m_Controller != null)
            {
                m_LastAppliedCard = WeaponCardState.Current;
                m_HasAppliedCard = true;
            }
            else
            {
                // Re-Init sem sistema também apaga a foto de uma
                // aplicação anterior: mantê-la fazia a próxima
                // mudança só de secundária cair no HasSameEquippedAs
                // e pular a primeira aplicação inteira neste visual.
                m_HasAppliedCard = false;
            }
        }

        private static T At<T>(T[] array, int index) where T : class =>
            array != null && index >= 0 && index < array.Length
                ? array[index] : null;

        private void OnEnable()
        {
            WeaponCardState.Changed += OnCardChanged;
            // Mudança de card com o updater desligado não chegou
            // aqui (sem assinatura, sem Update/Poll): ao religar,
            // reaplica o estado vigente uma vez — armado pede o
            // equipar da principal (o Enforce confirma e limpa se
            // já é ela), punho o Enforce esconde/mantém. Sem isto,
            // principal trocada desligado nunca equipava. Só semeia
            // a última aplicada se havia sistema p/ aplicar nela.
            if (!m_Initialized) return;
            var card = WeaponCardState.Current;
            if (card.IsArmed)
                RequestEquipPrincipal(card.PrincipalIndex);
            Poll();
            if (m_Controller != null)
            {
                // Foto fresca pós-Poll, não a de antes dele: o Poll
                // pode disparar mudança de card (recarga enfileirada,
                // reparo) cujo OnCardChanged já aplicou e registrou
                // o estado novo — semear a foto velha por cima fazia
                // a próxima mudança só de secundária parecer troca
                // de equipada e reequipar/re-desarmar à toa.
                m_LastAppliedCard = WeaponCardState.Current;
                m_HasAppliedCard = true;
            }
            else
            {
                m_HasAppliedCard = false;
            }
        }

        private void OnDisable()
        {
            WeaponCardState.Changed -= OnCardChanged;
            // Desligado, mudança de card não chega aqui: equipar/
            // recarga enfileirados de antes do desligar não podem
            // sobreviver a um punho (e rearmar) que ninguém viu e
            // disparar depois, como se o toque fosse de agora. O
            // OnEnable pede o equipar da principal vigente de novo;
            // a fila de recarga é toque desta sessão do visual e
            // morre aqui, como a do template morre no SetUnequipped.
            m_EquipRequested = false;
            m_EquipTargetIndex = -1;
            m_ReloadQueuedForIndex = -1;
        }

        // ------------------------------------------------------------------ ações públicas (cliques do card)

        /// <summary>
        /// Tocar num slot do CARD pela numeração do card (0
        /// principal, 1/2 secundárias — WeaponCardState.
        /// SlotPrincipal/SlotSecondary0/SlotSecondary1): principal
        /// (re)arma, secundária troca de lugar com ela e equipa.
        /// Punho fica fora dos slots (SelectFist).
        /// </summary>
        public void SelectCardSlot(int slot) =>
            WeaponCardState.SelectCardSlot(slot);

        /// <summary>
        /// Tocar numa secundária pelo ÍNDICE dela na fileira (0/1,
        /// como o módulo chama): troca com a principal e equipa.
        /// NÃO é o slot do card — índice 0 é o SlotSecondary0 (1) e
        /// índice 1 é o SlotSecondary1 (2); passar o índice direto
        /// ao SelectCardSlot selecionaria a principal/a outra
        /// secundária. Índice inválido cai na ação inválida do
        /// contrato (só autorreparo, sem toque) — em especial -1
        /// nunca vira SelectCardSlot(0) e rearma sem querer.
        /// </summary>
        public void SelectSecondary(int slot)
        {
            if (slot == 0 || slot == 1)
                WeaponCardState.SelectCardSlot(slot + 1);
            else
                WeaponCardState.SelectSecondary(slot);
        }

        /// <summary>Tocar no punho: desarma o personagem (só mãos).</summary>
        public void SelectFist() => WeaponCardState.SelectFist();

        /// <summary>Tocar na principal: (re)arma com ela.</summary>
        public void SelectPrincipal() =>
            WeaponCardState.SelectCardSlot(
                WeaponCardState.SlotPrincipal);

        /// <summary>Equipar da mochila p/ slot do card (0 principal, 1/2 secundárias).</summary>
        public void EquipFromBackpack(int weaponIndex, int targetSlot) =>
            WeaponCardState.EquipFromBackpack(weaponIndex, targetSlot);

        /// <summary>
        /// Compatibilidade fases 2/3 (capturas): traz a arma do loadout
        /// para principal e arma — principal: rearma; secundária: troca de
        /// lugar; guardada na mochila: entra como principal.
        /// </summary>
        public void SelectWeapon(int index)
        {
            // Foto única: SlotOf relido 3× podia decidir por um estado
            // e agir em outro se a 1ª leitura reparasse/notificasse e
            // um handler mexesse no card entre as leituras.
            int slot = WeaponCardState.Current.SlotOf(index);
            if (slot >= 0)
            {
                // SlotOf já devolve a numeração do card (0/1/2):
                // SelectCardSlot direto, sem traduzir p/ índice de
                // secundária na mão (slot-1 selecionava certo, mas
                // era a tradução que o contrato manda evitar).
                WeaponCardState.SelectCardSlot(slot);
            }
            else if (index >= 0 && index < WeaponCardState.WeaponCount)
            {
                WeaponCardState.EquipFromBackpack(
                    index, WeaponCardState.SlotPrincipal);
            }
        }

        /// <summary>
        /// Toque no card grande: armado recarrega a principal;
        /// durante a troca p/ ela o toque ENFILEIRA a recarga dela
        /// (nunca recarrega a secundária ainda equipada, e o toque
        /// não se perde — a principal recarrega ao pousar, como o
        /// reload por tecla do template); desarmado rearma a
        /// principal.
        /// </summary>
        public void RequestReload()
        {
            // Foto única da decisão: IsArmed/PrincipalIndex relidos
            // podiam misturar estados (reparo+notificação no meio).
            var card = WeaponCardState.Current;
            if (!card.IsArmed)
            {
                // Punho tocando no card rearma a principal (slot 0
                // do card); recarga só armado, abaixo.
                WeaponCardState.SelectCardSlot(
                    WeaponCardState.SlotPrincipal);
                return;
            }
            if (!IsAlive()) return; // morto não recarrega (nem reseleciona)
            ReselectWeaponMode();
            // Reselect dispara evento de slot: um handler pode ter
            // trocado o card (punho/outra principal) — relê UMA foto
            // fresca e decide tudo dela, nunca da foto anterior.
            card = WeaponCardState.Current;
            if (!card.IsArmed || !IsAlive()) return;
            RefreshController();
            if (m_Controller == null) return;
            if (m_Controller.CurrentWeaponIndex != card.PrincipalIndex)
            {
                // Só enfileira se a principal está a caminho (equipar
                // pedido ou troca em animação p/ ela): sem troca
                // vindo, a fila dispararia muito depois, quando a
                // principal equipasse por outro motivo qualquer.
                int? templatePending = TemplatePendingIndex();
                // Pedido de equipar só conta se o alvo dele é ESTA
                // principal: pedido velho p/ outra arma (mudança
                // perdida) enfileirava a recarga e ela disparava
                // muito depois, quando a principal pousasse por
                // outro motivo qualquer.
                if ((m_EquipRequested &&
                     m_EquipTargetIndex == card.PrincipalIndex) ||
                    templatePending == card.PrincipalIndex)
                    m_ReloadQueuedForIndex = card.PrincipalIndex;
                return;
            }
            m_ReloadQueuedForIndex = -1;
            TryReloadPrincipal(card);
            Poll();
        }

        /// <summary>
        /// Recarrega a principal da foto, se ela é a equipada. Sem
        /// Poll: quem chama de dentro do Poll (fila da troca) não
        /// pode reentrar no Poll.
        /// </summary>
        private void TryReloadPrincipal(WeaponCardState.CardSnapshot card)
        {
            // Punho é gate aqui também, não só nos chamadores: card
            // armado com o template ainda desarmado (transição de
            // rearmar perdida) recarregava a arma escondida/
            // detachada pelo TryReload direto, furando o gate de
            // recarga do WeaponController (HandleReloadPressed).
            // Morto idem. O Poll/Enforce rearma o template e o
            // próximo toque recarrega.
            if (!card.IsArmed || !IsAlive() || m_Controller == null ||
                m_Controller.IsUnequipped ||
                m_Controller.CurrentWeaponIndex != card.PrincipalIndex)
                return;
            var weapon = WeaponAt(card.PrincipalIndex);
            if (weapon == null || !weapon.IsSpawned || !weapon.IsOwner) return;
            if (weapon.GetCurrentState() == WeaponState.Reloading) return;
            if (!weapon.NeedsReload()) return;
            weapon.TryReload();
            // Captura exata do início (sem esperar o próximo poll) e
            // à prova de recarga anterior que terminou e esta começou
            // entre polls: o relógio desta arma é refeito aqui, não
            // herdado do ciclo anterior.
            if (weapon.GetCurrentState() == WeaponState.Reloading)
                CaptureReload(card.PrincipalIndex, weapon);
        }

        // ------------------------------------------------------------------ execução do card

        /// <summary>
        /// Pede a sincronização equipada→principal: retry a cada 0,3 s
        /// enquanto vivo, sem deadline abandonando; aos 6 s só avisa.
        /// </summary>
        private void RequestEquipPrincipal(int principalIndex)
        {
            // Já pedido p/ a MESMA principal: é o mesmo pedido
            // (OnEnable/Init/RefreshController por cima do
            // OnCardChanged) — preservar aviso e gate de retry.
            // Resetar aqui adiava o aviso de 6 s e, pior, zerava o
            // retry: o Enforce do Poll logo em seguida disparava
            // um segundo passo a <0,3 s do passo já em animação.
            if (m_EquipRequested &&
                m_EquipTargetIndex == principalIndex)
                return;
            bool alreadyRequested = m_EquipRequested;
            m_EquipRequested = true;
            m_EquipTargetIndex = principalIndex;
            // Aviso em tempo ESCALADO: a troca/recarga do template
            // anda em Time.time — em pausa/timeScale baixo, 6 s de
            // relógio de parede não são 6 s de troca bloqueada e o
            // aviso/status "sem confirmação" saíam falsos.
            m_EquipWarnAt = Time.time + EquipWarnAfter;
            m_EquipWarned = false;
            // Alvo novo com pedido já em andamento mantém o gate:
            // quem trocou o alvo pelo card chama TryEquipPrincipal
            // direto em seguida (retarget a partir do pendente do
            // template); os demais caminhos esperam ≤0,3 s no
            // Enforce em vez de empilhar passo sobre passo.
            if (!alreadyRequested) m_NextEquipRetry = 0f;
        }

        private void OnCardChanged()
        {
            // Foto da rodada (pin do WeaponCardState): a mesma p/
            // decidir armado/punho e p/ o alvo do equipar — reler
            // IsArmed aqui e PrincipalIndex no TryEquip podia mirar
            // a principal de outro estado se um handler anterior
            // tivesse mexido no card nesta rodada.
            var card = WeaponCardState.Current;
            // Handler anterior NESTA rodada já trocou a arma na mão
            // (ex.: punho, ou outra principal): Current é a foto
            // pinada da rodada e LatestSnapshot é o estado vivo —
            // aplicar a foto velha aqui rearmava/mostrava a arma e
            // disparava passo p/ a principal antiga depois do
            // punho, p/ a rodada final coalescida desfazer (RPC e
            // passo duplos). Quem aplica é a rodada final, com a
            // foto vigente; fila de recarga e última aplicada
            // também só avançam nela. Divergência só de secundária
            // (mesma equipada) segue o caminho normal abaixo.
            if (WeaponCardState.LatestSnapshot.EquippedIndex !=
                card.EquippedIndex)
                return;
            // Punho ou outra principal supersedem a recarga
            // enfileirada; mudança que mantém a principal (ex.:
            // secundária da mochila) preserva a fila dela.
            if (!card.IsArmed ||
                m_ReloadQueuedForIndex != card.PrincipalIndex)
                m_ReloadQueuedForIndex = -1;
            // Contrato HasSameEquippedAs: evento de card nem sempre
            // é troca da arma na mão — guardada entrando numa
            // secundária, secundárias trocando de lugar ou reparo
            // só de secundária notificam com a equipada intacta, e
            // punho→punho (principal muda embaixo do punho) também.
            // Nesses casos NÃO reequipar/re-desarmar: nada de
            // ReselectWeaponMode roubando o slot de item escolhido,
            // RequestEquipPrincipal resetando o aviso de 6 s da
            // troca em andamento, SetUnequipped/ShowHiddenWeapons/
            // DisarmNow repetidos (RPC/corte de mira à toa). Só o
            // Poll remonta o visual — e o EnforceCardState dele
            // segue cobrindo deriva (equipar já pedido continua
            // tentando, punho continua escondido, respawn reaplica).
            // A foto avança mesmo no skip: a próxima comparação é
            // contra o estado vigente, não contra um antigo.
            bool sameEquipped = m_HasAppliedCard &&
                card.HasSameEquippedAs(m_LastAppliedCard);
            m_LastAppliedCard = card;
            m_HasAppliedCard = true;
            if (sameEquipped)
            {
                if (m_Initialized) Poll();
                return;
            }
            if (card.IsArmed)
            {
                ReselectWeaponMode();
                // RaiseItemSlotTapped pode ter trocado o card num
                // handler (punho/outra principal, coalescido p/ a
                // rodada final): não pedir/mostrar/equipar a foto
                // velha por cima — a rodada final aplica a vigente.
                if (WeaponCardState.LatestSnapshot.EquippedIndex !=
                    card.EquippedIndex)
                    return;
                RequestEquipPrincipal(card.PrincipalIndex);
                if (IsAlive())
                {
                    // Punho em rede: rearmar no template ANTES de mostrar/
                    // trocar — os gates de troca do WeaponController
                    // recusam passo desarmado. Morto, quem rearma é o
                    // EnforceCardState no respawn (arma não aparece no corpo).
                    RefreshController();
                    m_Controller?.SetUnequipped(false);
                    ShowHiddenWeapons();
                }
                TryEquipPrincipal(card);
            }
            else
            {
                m_EquipRequested = false;
                m_EquipTargetIndex = -1;
                DisarmNow();
            }
            if (m_Initialized) Poll();
        }

        private void DisarmNow()
        {
            // Corta tiro/mira na hora, pelos gates que já existem (doc).
            HudInputBridge.FireHeld = false;
            HudAimState.SetAiming(false);
            if (HudInputBridge.SelectedSlot ==
                HealthInventoryUpdater.SlotWeapon)
                HudInputBridge.SelectedSlot = SlotUnarmed;
            // Cortar a mira pode disparar handler que rearma o card
            // (SelectCardSlot/SelectSecondary): esconder/detachar
            // depois disso desfazia o rearmar que o OnCardChanged
            // (rodada final, se coalescido) acabou de aplicar.
            // DisarmNow só é chamado em contexto de punho — card
            // vivo armado aqui é sempre troca posterior a ele.
            if (WeaponCardState.LatestSnapshot.IsArmed) return;

            RefreshController();
            if (m_Controller?.CurrentWeapon is ModularWeapon current)
                current.StopFiring();
            if (IsAlive())
            {
                HideCurrentWeapon(forceRecheck: true);
                // Punho em rede: hasWeapon falso + arma detachada (remoto
                // e late-join sem arma/pose). O Hide acima mantém o
                // registro local como fallback de religar ao rearmar.
                m_Controller?.SetUnequipped(true);
            }
            SetUpperBodyWeight(0f);
        }

        /// <summary>Reafirma o estado do card a cada poll (morte/respawn/teclado).</summary>
        private void EnforceCardState(WeaponCardState.CardSnapshot card)
        {
            if (m_Controller == null) return;

            if (!IsAlive())
            {
                // Morto: ShooterAddon.OnEliminated manda na visibilidade.
                m_WasDead = true;
                m_EquipRequested = false;
                m_EquipTargetIndex = -1;
                m_ReloadQueuedForIndex = -1;
                return;
            }
            if (m_WasDead)
            {
                m_WasDead = false;
                // Morte+respawn entre polls: a fila de antes da morte
                // não recarrega no respawn.
                m_ReloadQueuedForIndex = -1;
                if (card.IsArmed)
                {
                    // Rearmou morto ou respawn armado: re-attacha/religa
                    // no template antes de mostrar pelo registro local.
                    m_Controller.SetUnequipped(false);
                    ShowHiddenWeapons();
                    RequestEquipPrincipal(card.PrincipalIndex);
                }
                else
                {
                    // Respawn religa SÓ a equipada (addon): remover só o
                    // índice atual p/ o DisarmNow reesconder, preservando
                    // o registro das escondidas não-equipadas (limpar
                    // tudo as perdia invisíveis p/ sempre ao rearmar).
                    m_HiddenWeaponIndices.Remove(
                        m_Controller.CurrentWeaponIndex);
                    DisarmNow();
                }
                // Callback do respawn (mira/RPC) pode ter trocado a
                // arma na mão do card: a foto deste Poll ficou
                // velha e o ramo abaixo esconderia/rearmaria por
                // cima da troca que o OnCardChanged já aplicou (ou
                // a rodada final vai aplicar).
                if (WeaponCardState.LatestSnapshot.EquippedIndex !=
                    card.EquippedIndex)
                    return;
            }

            if (!card.IsArmed)
            {
                // Punho cancela equipar/recarga enfileirados, também
                // quando o SelectFist chegou com o updater desligado
                // ou antes do Init (OnCardChanged não rodou p/
                // limpar): sem isto, rearmar a mesma principal
                // herdava o pedido velho (aviso de 6 s já vencido,
                // gate de retry de outra época) e a fila de recarga
                // de antes do punho disparava ao pousar. Antes dos
                // callbacks abaixo: handler que rearma durante eles
                // pede o equipar dele e não é apagado aqui.
                m_EquipRequested = false;
                m_EquipTargetIndex = -1;
                m_ReloadQueuedForIndex = -1;
                if (HudAimState.Aiming) HudAimState.SetAiming(false);
                if (HudInputBridge.FireHeld) HudInputBridge.FireHeld = false;
                // Reafirma o sentinela: algo recolocar o modo arma (3)
                // desarmado reabriria tiro/mira; slot de item (0..2)
                // continua respeitado.
                if (HudInputBridge.SelectedSlot ==
                    HealthInventoryUpdater.SlotWeapon)
                    HudInputBridge.SelectedSlot = SlotUnarmed;
                HideCurrentWeapon(); // cobre troca por teclado desarmado
                // Punho em rede: cobre spawn já desarmado (card punho
                // antes do loadout/controller existir) e transição
                // perdida; só chama na transição (RPC a cada poll, não).
                if (m_Controller.IsSpawned && !m_Controller.IsUnequipped)
                    m_Controller.SetUnequipped(true);
                SetUpperBodyWeight(0f);
                return;
            }

            // Transição perdida (rearmou morto): armado vivo ainda
            // desarmado no template rearma aqui, antes de mostrar/trocar.
            if (m_Controller.IsSpawned && m_Controller.IsUnequipped)
                m_Controller.SetUnequipped(false);
            if (m_LayerLowered && m_Controller.CurrentWeapon != null)
                SetUpperBodyWeight(1f);
            // Transição perdida (rearmou morto, respawn entre polls):
            // armado com arma ainda escondida religa no poll — sem isso
            // a principal equipava invisível e nada mais religava.
            if (m_HiddenWeaponIndices.Count > 0) ShowHiddenWeapons();

            // Recarga enfileirada no toque durante a troca: a
            // principal pousou, recarrega ela (só ela — fila de
            // outra arma é descartada, nunca transferida).
            if (m_ReloadQueuedForIndex >= 0 &&
                m_Controller.CurrentWeapon != null &&
                m_Controller.CurrentWeaponIndex == card.PrincipalIndex)
            {
                bool queuedForPrincipal =
                    m_ReloadQueuedForIndex == card.PrincipalIndex;
                m_ReloadQueuedForIndex = -1;
                if (queuedForPrincipal) TryReloadPrincipal(card);
            }

            // Idem: callback acima (recarga/mostrar arma) trocou a
            // equipada do card — não concluir nem disparar passo
            // p/ a principal da foto velha; o OnCardChanged da
            // troca (ou a rodada final) é quem equipa a vigente.
            if (WeaponCardState.LatestSnapshot.EquippedIndex !=
                card.EquippedIndex)
                return;
            if (!m_EquipRequested) return;
            // Equipada de verdade = principal na mão E nenhuma troca
            // em animação p/ outra arma: com pendente p/ secundária
            // (tecla no meio do equipar), concluir aqui abandonava a
            // sincronização e a secundária pousava sem ninguém pedir
            // a principal de volta — card e mão divergiam p/ sempre.
            int? templatePending = TemplatePendingIndex();
            if (m_Controller.CurrentWeapon != null &&
                m_Controller.CurrentWeaponIndex == card.PrincipalIndex &&
                (templatePending == null || templatePending < 0 ||
                 templatePending == card.PrincipalIndex))
            {
                m_EquipRequested = false; // equipada de verdade
                m_EquipTargetIndex = -1;
                m_EquipWarned = false;
                return;
            }
            if (!m_EquipWarned && Time.time > m_EquipWarnAt)
            {
                // Aviso aos 6 s SEM cancelar: enquanto vivo e principal
                // ≠ equipada, o retry (e o aviso no status) continuam.
                m_EquipWarned = true;
                Debug.LogWarning("[HudMobile][Armas] troca para a principal " +
                    $"({card.PrincipalIndex}) ainda não confirmada " +
                    "pelo template após 6 s (recarga/obstrução?); seguindo " +
                    "tentando a cada 0,3 s até equipar.");
            }
            if (Time.unscaledTime >= m_NextEquipRetry)
            {
                m_NextEquipRetry = Time.unscaledTime + EquipRetryInterval;
                TryEquipPrincipal(card);
            }
        }

        /// <summary>Arma obstruída (mesma guarda do template; cacheado).</summary>
        private bool IsWeaponObstructed() =>
            m_AimController != null && m_AimController.IsWeaponObstructed;

        /// <summary>
        /// Equipa a principal pelos eventos next/previous do template:
        /// pré-checa morto/recarregando/obstruído (as guardas dele) e
        /// dispara UM passo por tentativa — passo que seria recusado
        /// nem é disparado, e o pendente só existe após disparar.
        /// </summary>
        private void TryEquipPrincipal(WeaponCardState.CardSnapshot card)
        {
            if (!card.IsArmed) return; // punho não equipa
            RefreshController();
            // Toda tentativa agenda o próximo retry: o OnCardChanged
            // chama isto direto e logo depois Poll/Enforce — sem
            // agendar aqui, o Enforce via o retry ainda vencido
            // (pedido novo zera) e disparava um SEGUNDO
            // passo next/previous no mesmo frame, contado a partir
            // do pendente do template (ultrapassava a principal em
            // troca de 2 passos). Um passo por tentativa, retry em
            // EquipRetryInterval — inclusive tentativa bloqueada.
            m_NextEquipRetry = Time.unscaledTime + EquipRetryInterval;
            if (m_Controller == null || m_Controller.CurrentWeapon == null)
                return; // loadout ainda spawnando; o poll tenta de novo
            int count = m_Controller.WeaponCount;
            // Alvo da foto recebida, nunca relido: o equipar persegue
            // a mesma principal que medidor/fileira/status mostram
            // neste poll/rodada.
            int target = card.PrincipalIndex;
            if (count <= 1 || target < 0 || target >= count) return;

            // Efetiva = destino da troca em animação, se houver:
            // principal na mão mas com pendente p/ outra arma NÃO é
            // "já equipada" — o passo abaixo retargeta a troca de
            // volta p/ a principal antes de ela pousar na outra.
            int current = EffectiveCurrentIndex();
            if (target == current) return; // já nela, ou passo já mira nela

            // Pré-checagens = guardas do HandleNext/Previous: disparar
            // bloqueado perderia o passo e mentiria o pendente.
            // IsUnequipped incluído: transição de rearmar perdida
            // (template ainda punho) recusava o passo em silêncio e
            // o pendente local fingia uma troca que nunca existiu.
            if (!IsAlive() || m_Controller.IsUnequipped) return;
            if (m_Controller.CurrentWeapon.GetCurrentState() ==
                WeaponState.Reloading)
                return;
            // HUD MOBILE (troca no hip obstruído): espelha a guarda do
            // template — obstrução só bloqueia mirando (ADS); no hip o
            // passo é disparado (IsWeaponObstructed já garante não-nulo).
            if (IsWeaponObstructed() && m_AimController.IsAiming) return;

            // Eventos lidos por reflection 1× por controller e
            // cacheados: retry bloqueado (recarga/obstrução) não
            // reflete a cada 0,3 s. São campos serializados do
            // controller, estáveis durante a vida dele.
            if (!ReferenceEquals(m_EventsForController, m_Controller))
            {
                EnsureReflection();
                m_NextWeaponEvent =
                    s_NextWeaponField?.GetValue(m_Controller) as GameEvent;
                m_PreviousWeaponEvent =
                    s_PreviousWeaponField?.GetValue(m_Controller)
                        as GameEvent;
                // Só cacheia quando os dois existem: campo ainda não
                // atribuído não pode envenenar o cache p/ sempre —
                // nesse caso (quebrado) o retry relê, como antes.
                if (m_NextWeaponEvent != null &&
                    m_PreviousWeaponEvent != null)
                    m_EventsForController = m_Controller;
            }
            var next = m_NextWeaponEvent;
            var previous = m_PreviousWeaponEvent;
            if (next == null || previous == null) return;

            int forward = (target - current + count) % count;
            int backward = (current - target + count) % count;
            int step;
            if (forward <= backward)
            {
                next.Raise();
                step = (current + 1) % count;
            }
            else
            {
                previous.Raise();
                step = (current - 1 + count) % count;
            }
            // Pendente só se o passo REGISTROU no template: guarda
            // que as pré-checagens não veem (eliminado interno dele,
            // dono/spawn) recusa o Raise em silêncio — sem conferir,
            // o pendente local fingia a troca até expirar e o retry
            // nem tentava de verdade nesse intervalo. Passo aceito
            // ou já pousou (troca instantânea) ou é o pendente dele.
            int? templatePending = TemplatePendingIndex();
            if (templatePending != null && templatePending != step &&
                m_Controller.CurrentWeaponIndex != step)
            {
                m_PendingTarget = -1;
                return;
            }
            m_PendingFrom = m_Controller.CurrentWeaponIndex;
            m_PendingTarget = step;
            m_PendingUntil = Time.unscaledTime + 2f;
        }

        /// <summary>
        /// Destino da troca em animação no template
        /// (m_PendingWeaponIndex via reflection): ≥0 trocando p/
        /// ele, -1 nenhuma troca, null = campo ilegível (template
        /// mudou) e o chamador cai no pendente local com expiração.
        /// </summary>
        private int? TemplatePendingIndex()
        {
            if (m_Controller == null) return null;
            EnsureReflection();
            if (s_PendingWeaponField == null) return null;
            return s_PendingWeaponField.GetValue(m_Controller) is int pending
                ? pending : (int?)null;
        }

        private int EffectiveCurrentIndex()
        {
            // Pendente do template manda: cobre troca por tecla (que
            // o pendente local nem viu), retarget e pausa longa sem
            // expirar — expirar em tempo não-escalado com a troca
            // viva fazia o retry disparar outro passo contado a
            // partir do pendente dele, ultrapassando a principal.
            int? templatePending = TemplatePendingIndex();
            if (templatePending != null && m_Controller != null)
            {
                if (templatePending >= 0)
                {
                    m_PendingTarget = templatePending.Value;
                    return templatePending.Value;
                }
                // Sem troca no template: pendente local é resíduo
                // (pousou, foi cancelado na morte/punho ou recusado).
                m_PendingTarget = -1;
                return m_Controller.CurrentWeaponIndex;
            }
            if (m_PendingTarget >= 0 && m_Controller != null)
            {
                int real = m_Controller.CurrentWeaponIndex;
                if (real == m_PendingTarget)
                {
                    m_PendingTarget = -1; // passo pousou
                }
                else if (Time.unscaledTime >= m_PendingUntil ||
                    (real != m_PendingFrom && m_PendingFrom >= 0))
                {
                    // Expirou, ou a equipada mudou por fora (teclado):
                    // pendente não vale mais, recalcular do real.
                    m_PendingTarget = -1;
                }
                else
                {
                    return m_PendingTarget; // passo ainda em animação
                }
            }
            return m_Controller != null ? m_Controller.CurrentWeaponIndex : 0;
        }

        // ------------------------------------------------------------------ esconder/mostrar a arma

        private void HideCurrentWeapon(bool forceRecheck = false)
        {
            // Caminho quente desarmado (poll via EnforceCardState, que
            // já fez RefreshController neste Poll): equipada já
            // escondida e re-checagem ainda não vencida = nada a
            // fazer, sem repetir Resolve/sincronização do loadout.
            // Troca por teclado muda CurrentWeaponIndex e cai fora do
            // fast-path (índice novo não está no registro).
            if (!forceRecheck && m_Controller != null &&
                Time.unscaledTime < m_NextHiddenRecheck &&
                m_HiddenWeaponIndices.Contains(
                    m_Controller.CurrentWeaponIndex))
                return;
            RefreshController();
            if (m_Controller == null || !m_Controller.IsOwner ||
                !m_Controller.IsSpawned)
                return;
            if (!(m_Controller.CurrentWeapon is ModularWeapon current) ||
                !current.IsSpawned)
                return;
            int index = m_Controller.CurrentWeaponIndex;
            if (m_HiddenWeaponIndices.Contains(index))
            {
                // Já escondida: só a re-checagem periódica do estado
                // real (religação por respawn perdida entre polls)
                // justifica reflection — 5×/s, não 20×/s. Índice novo
                // (troca por teclado desarmado) esconde na hora, e o
                // DisarmNow força a checagem.
                if (!forceRecheck &&
                    Time.unscaledTime < m_NextHiddenRecheck)
                    return;
                m_NextHiddenRecheck =
                    Time.unscaledTime + HiddenRecheckInterval;
                if (AttachableEnabledState(index) != true)
                    return; // escondida (ou ilegível: confia no registro)
            }
            else if (AttachableEnabledState(index) == false)
            {
                // Já escondida por outro caminho (SetUnequipped/
                // eliminação anteriores): só registra p/ religar ao
                // rearmar. Chamar SetCurrentWeaponActive(false) de
                // novo — e o SetUnequipped(true) logo depois chama
                // outra vez — mandava RPC duplicado a cada desarmar.
                m_HiddenWeaponIndices.Add(index);
                return;
            }
            // API pública do template (mesma da eliminação); sincroniza
            // em rede via ComponentController. Só em transição: cada
            // chamada manda RPC. Se o registro dizia escondida mas o
            // EnabledState diz religada, a transição de respawn se
            // perdeu entre polls (addon religou) — reesconde aqui.
            m_Controller.SetCurrentWeaponActive(false);
            m_HiddenWeaponIndices.Add(index);
        }

        private void ShowHiddenWeapons()
        {
            RefreshController();
            if (m_Controller == null || m_HiddenWeaponIndices.Count == 0)
                return;
            foreach (int index in m_HiddenWeaponIndices)
            {
                // Já religada (o SetUnequipped(false) chamado antes
                // religa a equipada): SetEnabled(true) de novo seria
                // RPC duplicado a cada rearmar.
                if (AttachableEnabledState(index) == true) continue;
                if (index == m_Controller.CurrentWeaponIndex)
                {
                    m_Controller.SetCurrentWeaponActive(true);
                }
                else
                {
                    // Escondida quando era a equipada e outra assumiu
                    // (teclado desarmado): religa o ComponentController
                    // dela direto, senão voltaria invisível ao equipar.
                    SetAttachableEnabled(index, true);
                }
            }
            m_HiddenWeaponIndices.Clear();
        }

        /// <summary>
        /// ComponentController (Netcode) do attachable da arma, cacheado
        /// por índice e validado pela identidade do attachable: respawn
        /// recria os attachables (a lista é limpa/repreenchida) e o
        /// cache cai sozinho. Sem isto, cada poll desarmado fazia
        /// GetValue + GetComponents (aloca array) + GetProperty.
        /// </summary>
        private Component FindComponentController(int weaponIndex,
            bool retryIfMissing = false)
        {
            if (m_Controller == null || weaponIndex < 0) return null;
            if (m_Attachables == null)
            {
                EnsureReflection();
                m_Attachables = s_AttachablesField
                    ?.GetValue(m_Controller) as IList;
                if (m_Attachables == null) return null;
            }
            if (weaponIndex >= m_Attachables.Count) return null;
            if (!(m_Attachables[weaponIndex] is Component attachable) ||
                attachable == null)
                return null;

            if (weaponIndex >= m_AttachableCache.Length)
            {
                System.Array.Resize(ref m_AttachableCache,
                    weaponIndex + 1);
                System.Array.Resize(ref m_ComponentControllerCache,
                    weaponIndex + 1);
                System.Array.Resize(ref m_EnabledStateCache,
                    weaponIndex + 1);
                System.Array.Resize(ref m_SetEnabledCache,
                    weaponIndex + 1);
            }
            // Cache hit: devolve o guardado. Controller null guardado
            // (ainda não existia na 1ª busca) só é re-buscado quando o
            // chamador pede (transição de religar): na re-checagem
            // periódica, repetir a busca alocaria à toa — lá o null
            // significa "confia no registro", como antes. Sem o
            // retry, arma escondida cujo ComponentController nasceu
            // depois da 1ª busca nunca religava ao rearmar.
            if (m_AttachableCache[weaponIndex] == attachable &&
                (m_ComponentControllerCache[weaponIndex] != null ||
                 !retryIfMissing))
                return m_ComponentControllerCache[weaponIndex];

            // Tipo já conhecido: GetComponent(tipo) não aloca o array
            // de GetComponents. A varredura completa fica p/ a 1ª
            // descoberta do tipo (ou tipo diferente do cacheado).
            Component found = s_ComponentControllerType != null
                ? attachable.GetComponent(s_ComponentControllerType)
                : null;
            if (found == null)
            {
                foreach (var component in
                         attachable.GetComponents<Component>())
                {
                    if (component != null &&
                        component.GetType().Name == "ComponentController")
                    {
                        found = component;
                        break;
                    }
                }
            }
            m_AttachableCache[weaponIndex] = attachable;
            m_ComponentControllerCache[weaponIndex] = found;
            // Delegates bound à NOVA instância (os antigos apontavam
            // p/ o attachable anterior); null = usa o fallback por
            // reflection em AttachableEnabledState/SetAttachableEnabled.
            m_EnabledStateCache[weaponIndex] = null;
            m_SetEnabledCache[weaponIndex] = null;
            if (found != null)
            {
                EnsureComponentControllerMembers(found);
                m_EnabledStateCache[weaponIndex] =
                    CreateBound<System.Func<bool>>(
                        s_EnabledStateGetter, found);
                m_SetEnabledCache[weaponIndex] =
                    CreateBound<System.Action<bool>>(
                        s_SetEnabledMethod, found);
            }
            return found;
        }

        private static void EnsureComponentControllerMembers(
            Component controller)
        {
            var type = controller.GetType();
            if (s_ComponentControllerType == type) return;
            s_ComponentControllerType = type;
            s_EnabledStateGetter =
                type.GetProperty("EnabledState")?.GetGetMethod();
            s_SetEnabledMethod =
                type.GetMethod("SetEnabled", new[] { typeof(bool) });
        }

        /// <summary>
        /// Delegate bound à instância a partir do MethodInfo (1× por
        /// attachable): o uso repetido vira chamada direta, sem
        /// reflection nem boxing do bool. Assinatura inesperada
        /// devolve null e o chamador cai no Invoke/GetValue antigo.
        /// </summary>
        private static T CreateBound<T>(MethodInfo method,
            Component target) where T : System.Delegate
        {
            if (method == null) return null;
            try
            {
                return (T)System.Delegate.CreateDelegate(
                    typeof(T), target, method);
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// EnabledState real do ComponentController (null = ilegível).
        /// Detecta religação por fora do registro (respawn do addon).
        /// </summary>
        private bool? AttachableEnabledState(int weaponIndex)
        {
            var controller = FindComponentController(weaponIndex);
            if (controller == null) return null;
            if (weaponIndex < m_EnabledStateCache.Length &&
                m_EnabledStateCache[weaponIndex] != null)
                return m_EnabledStateCache[weaponIndex]();
            EnsureComponentControllerMembers(controller);
            return s_EnabledStateGetter?.Invoke(controller, null)
                as bool?;
        }

        private void SetAttachableEnabled(int weaponIndex, bool enabled)
        {
            // Transição (religar ao rearmar): vale re-buscar um
            // ComponentController que faltava na 1ª procura.
            var controller = FindComponentController(weaponIndex,
                retryIfMissing: true);
            if (controller == null) return;
            if (weaponIndex < m_SetEnabledCache.Length &&
                m_SetEnabledCache[weaponIndex] != null)
            {
                m_SetEnabledCache[weaponIndex](enabled);
                return;
            }
            EnsureComponentControllerMembers(controller);
            s_SetEnabledMethod?.Invoke(controller,
                enabled ? s_EnabledTrueArgs : s_EnabledFalseArgs);
        }

        /// <summary>
        /// Peso da camada UpperBody (pose de segurar arma), como o
        /// template faz com hasWeapon falso. Lê o valor real a cada vez:
        /// se o template restaurar (mudança de estado em rede), o poll
        /// reaplica o 0 desarmado.
        /// </summary>
        private void SetUpperBodyWeight(float weight)
        {
            if (m_Animator == null || m_UpperBodyLayer < 0) return;
            if (Mathf.Approximately(
                    m_Animator.GetLayerWeight(m_UpperBodyLayer), weight))
            {
                if (weight <= 0f) m_LayerLowered = true;
                else m_LayerLowered = false;
                return;
            }
            m_Animator.SetLayerWeight(m_UpperBodyLayer, weight);
            m_LayerLowered = weight <= 0f;
        }

        // Vivo = HP > 0 E fora de Eliminated: cadáver curado (heal antes
        // do LifeState virar) não rearma/mostra/recarrega. Sem jogador
        // (stats/state nulos) falha aberto como antes; o poll reaplica.
        private static bool IsAlive()
        {
            var state = HudLocalPlayer.State;
            if (state != null &&
                state.LifeState == PlayerLifeState.Eliminated)
                return false;
            var stats = HudLocalPlayer.Stats;
            return stats == null || stats.IsAlive;
        }

        /// <summary>Volta ao modo arma (SelectedSlot=3) ao (re)armar.</summary>
        private static void ReselectWeaponMode()
        {
            if (HudInputBridge.SelectedSlot ==
                HealthInventoryUpdater.SlotWeapon)
                return;
            HudInputBridge.SelectedSlot =
                HealthInventoryUpdater.SlotWeapon;
            HudInputBridge.RaiseItemSlotTapped(
                HealthInventoryUpdater.SlotWeapon);
        }

        // ------------------------------------------------------------------ leitura do template / visual

        private void Update()
        {
            if (!m_Initialized) return;
            if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollInterval;
                Poll();
            }
        }

        private void Poll()
        {
            RefreshController();

            // Sem WeaponController (menu, cena Platformer) não há card.
            bool hasWeaponSystem = m_Controller != null;
            if (m_MeterRoot != null &&
                m_MeterRoot.activeSelf != hasWeaponSystem)
                m_MeterRoot.SetActive(hasWeaponSystem);
            if (m_RowRoot != null && m_RowRoot.activeSelf != hasWeaponSystem)
                m_RowRoot.SetActive(hasWeaponSystem);
            if (!hasWeaponSystem) return;

            // Foto única do card p/ o poll inteiro: IsArmed/
            // PrincipalIndex/GetSecondary relidos pagavam, cada um,
            // CaptureRepaired (autorreparo + foto) — ~10×/poll.
            // Struct por valor, sem alocação; e medidor/fileira/
            // enforce enxergam o MESMO estado (antes uma troca no
            // meio do poll misturava principal velha com fileira
            // nova). O equipar do enforce persegue a principal DESTA
            // foto; troca durante o poll chega pelo OnCardChanged
            // (Poll imediato) ou no próximo poll.
            var card = WeaponCardState.Current;
            EnforceCardState(card);
            // Antes do medidor e fora dele: recarga continua
            // desarmado/morto e em arma que não é principal/equipada
            // — o relógio de cada arma tem de andar mesmo quando o
            // card mostra o punho.
            ObserveReloads();
            RefreshMeter(card);
            RefreshRow(card);
        }

        /// <summary>
        /// Cacheia o AimController do próprio WeaponController (a
        /// instância que as guardas dele consultam), 1x por personagem.
        /// </summary>
        private void CacheAimController()
        {
            EnsureReflection();
            m_AimController = m_Controller != null
                ? s_AimControllerField?.GetValue(m_Controller)
                    as AimController
                : null;
        }

        /// <summary>Animator do jogador + índice da camada UpperBody.</summary>
        private void CaptureAnimator(GameObject player)
        {
            m_Animator = player != null
                ? player.GetComponentInChildren<Animator>(true)
                : null;
            m_UpperBodyLayer = m_Animator != null
                ? m_Animator.GetLayerIndex("UpperBody")
                : -1;
            if (m_UpperBodyLayer < 0 && m_Animator != null &&
                m_Animator.layerCount > 1)
                m_UpperBodyLayer = 1; // mesmo índice fixo do template
        }

        private void RefreshController()
        {
            var player = HudLocalPlayer.Object;
            if (player != m_PlayerObject)
            {
                m_PlayerObject = player;
                m_Controller = player != null
                    ? player.GetComponentInChildren<WeaponController>(true)
                    : null;
                CacheAimController();
                CaptureAnimator(player);
                m_NextComponentRetry = 0f;
                m_PendingTarget = -1;
                m_PendingFrom = -1;
                m_HiddenWeaponIndices.Clear();
                m_LayerLowered = false;
                m_WasDead = false;
                // Pedidos do personagem anterior não valem p/ o novo:
                // equipar/recarregar enfileirados perseguiriam a
                // principal no corpo errado.
                m_EquipRequested = false;
                m_EquipTargetIndex = -1;
                m_ReloadQueuedForIndex = -1;
                // Novo personagem: se o card está armado, equipa a
                // principal; desarmado, o Enforce esconde ao spawnar.
                var newPlayerCard = WeaponCardState.Current;
                if (newPlayerCard.IsArmed)
                    RequestEquipPrincipal(
                        newPlayerCard.PrincipalIndex);
            }
            else if (player != null &&
                (m_Controller == null || m_Animator == null ||
                 m_AimController == null) &&
                Time.unscaledTime >= m_NextComponentRetry)
            {
                // Componente tardio no mesmo jogador (controller/
                // animator montados depois, aimController atribuído
                // depois, ou destruído e recriado): sem recapturar, o
                // punho nunca baixava a camada UpperBody e a guarda
                // de obstrução ficava cega p/ sempre. Busca throttled
                // (ComponentRetryInterval), não a cada poll.
                m_NextComponentRetry =
                    Time.unscaledTime + ComponentRetryInterval;
                if (m_Controller == null)
                {
                    m_Controller = player
                        .GetComponentInChildren<WeaponController>(true);
                    CacheAimController();
                    // Controller tardio no mesmo jogador: armado,
                    // pede o equipar da principal como na troca de
                    // personagem — sem isto, principal ≠ arma
                    // inicial do loadout nunca equipava se nenhum
                    // evento de card viesse depois (o Init sem
                    // sistema também não semeia a última aplicada,
                    // mas evento futuro pode ser só de secundária).
                    // Punho não precisa: o Enforce esconde no Poll.
                    var lateCard = WeaponCardState.Current;
                    if (m_Controller != null && lateCard.IsArmed)
                        RequestEquipPrincipal(
                            lateCard.PrincipalIndex);
                }
                else if (m_AimController == null)
                {
                    CacheAimController();
                }
                if (m_Animator == null) CaptureAnimator(player);
            }

            if (m_Controller == null)
            {
                if (m_Weapons.Count > 0) m_Weapons.Clear();
                m_CachesForController = null;
                m_Implementations = null;
                m_Attachables = null;
                m_EventsForController = null;
                m_NextWeaponEvent = null;
                m_PreviousWeaponEvent = null;
                ClearReloadObservation();
                return;
            }
            if (!ReferenceEquals(m_CachesForController, m_Controller))
            {
                // Controller novo (spawn/respawn/troca de personagem):
                // listas, ComponentControllers, eventos e relógios de
                // recarga cacheados são do antigo.
                m_CachesForController = m_Controller;
                m_Implementations = null;
                m_Attachables = null;
                m_EventsForController = null;
                m_NextWeaponEvent = null;
                m_PreviousWeaponEvent = null;
                System.Array.Clear(m_AttachableCache, 0,
                    m_AttachableCache.Length);
                System.Array.Clear(m_ComponentControllerCache, 0,
                    m_ComponentControllerCache.Length);
                System.Array.Clear(m_EnabledStateCache, 0,
                    m_EnabledStateCache.Length);
                System.Array.Clear(m_SetEnabledCache, 0,
                    m_SetEnabledCache.Length);
                ClearReloadObservation();
                m_Weapons.Clear();
            }
            if (m_Implementations == null)
            {
                EnsureReflection();
                m_Implementations = s_ImplementationsField
                    ?.GetValue(m_Controller) as List<IWeapon>;
                if (m_Implementations == null)
                {
                    if (m_Weapons.Count > 0) m_Weapons.Clear();
                    return;
                }
            }
            // Sincroniza só se o loadout mudou (spawn preenche a lista
            // depois do controller existir; despawn limpa): conferir
            // ≤4 referências é o custo total do poll estacionário aqui.
            bool same = m_Weapons.Count == m_Implementations.Count;
            for (int i = 0; same && i < m_Implementations.Count; i++)
                same = ReferenceEquals(m_Weapons[i],
                    m_Implementations[i]);
            if (same) return;
            m_Weapons.Clear();
            foreach (var weapon in m_Implementations)
                m_Weapons.Add(weapon as ModularWeapon);
        }

        private ModularWeapon WeaponAt(int index) =>
            index >= 0 && index < m_Weapons.Count ? m_Weapons[index] : null;

        private void RefreshMeter(WeaponCardState.CardSnapshot card)
        {
            if (!card.IsArmed)
            {
                // Estacionário desarmado: punho já aplicado, nada a
                // reaplicar (ver m_FistMeterApplied). A recarga das
                // armas segue cronometrada no ObserveReloads, e
                // rearmar cai nos ramos armados abaixo, que derrubam
                // a flag e reescrevem munição/status/ícone/barra.
                // m_FistSprite vivo E ainda exibido são parte da
                // condição: sprite morto, trocado ou ícone escondido
                // por fora caem p/ reaplicar (getter regenera) em vez
                // de o card ficar sem punho p/ sempre. O layout
                // estreito íntegro também: offset/âncora mexidos por
                // fora (ex.: reparo degenerado do módulo zerando
                // NaN) com a flag dizendo "aplicado" deixavam o
                // punho com retângulo quebrado p/ sempre, porque o
                // fast-path nem chamava o SetMeterIcon que restaura.
                if (m_FistMeterApplied && m_FistSprite != null &&
                    m_FistSprite.texture != null &&
                    (m_MeterIcon == null ||
                     (m_MeterIcon.enabled &&
                      m_MeterIcon.sprite == m_FistSprite &&
                      MeterIconLayoutIntact(fist: true))))
                    return;
                // Desarmado: punho, sem munição falsa, barra vazia.
                // Os relógios de recarga NÃO são zerados aqui:
                // desarmar não cancela a recarga (doc da classe),
                // ObserveReloads segue cronometrando cada arma e
                // rearmar no meio retoma a barra de onde ela está.
                m_LastAmmoCurrent = int.MinValue;
                m_LastAmmoMax = int.MinValue;
                SetAmmoText("—", string.Empty, HudTheme.TextDim);
                SetStatusText("Desarmado", HudTheme.TextWhite);
                SetMeterIcon(FistSprite(), -1);
                SetBarFill(0f);
                SetBarColor(HudTheme.TextDim);
                m_FistMeterApplied = true;
                return;
            }
            m_FistMeterApplied = false;

            var weapon = WeaponAt(card.PrincipalIndex);
            if (weapon == null)
            {
                m_LastAmmoCurrent = int.MinValue;
                m_LastAmmoMax = int.MinValue;
                SetAmmoText("--", "/ --", HudTheme.TextDim);
                // Mesma prioridade do ramo armado: a equipada pode
                // estar recarregando/trocando enquanto a principal
                // ainda spawna — mostrar só "Recarregar" escondia a
                // recarga em andamento e o motivo da troca parada.
                int equippedNow = m_Controller != null
                    ? m_Controller.CurrentWeaponIndex : -1;
                bool equippedReloadingNow = equippedNow >= 0 &&
                    equippedNow < m_ReloadingNow.Length &&
                    m_ReloadingNow[equippedNow];
                bool swappingNow = m_EquipRequested &&
                    equippedNow != card.PrincipalIndex;
                if (equippedReloadingNow)
                    SetStatusText("Recarregando…", HudTheme.Yellow);
                else if (IsWeaponObstructed())
                    SetStatusText("Obstruída", HudTheme.Yellow);
                else if (swappingNow && m_EquipWarned)
                    SetStatusText("Trocando… (sem confirmação)",
                        HudTheme.Yellow);
                else if (swappingNow)
                    SetStatusText("Trocando…", HudTheme.TextWhite);
                else
                    SetStatusText("Recarregar", HudTheme.TextDim);
                // Sem arma ainda (loadout spawnando): ícone null com
                // o índice da principal = preservar a silhueta dela
                // se já é a exibida (pistola não vira rifle).
                SetMeterIcon(null, card.PrincipalIndex);
                SetBarFill(0f);
                SetBarColor(HudTheme.TextDim);
                return;
            }

            var data = weapon.GetWeaponData();
            ReadAmmo(weapon, out int current, out int max);
            // Barra segue a principal; status, principal OU equipada.
            // Estado vem do ObserveReloads deste mesmo Poll (roda
            // antes do medidor): sem re-consultar GetCurrentState.
            // Fora do loadout conhecido (índice ≥ WeaponCount), cai
            // na consulta direta daquela arma.
            int principal = card.PrincipalIndex;
            bool reloading = principal >= 0 &&
                    principal < m_ReloadingNow.Length
                ? m_ReloadingNow[principal]
                : weapon.GetCurrentState() == WeaponState.Reloading;
            int equippedIndex = m_Controller != null
                ? m_Controller.CurrentWeaponIndex : -1;
            bool equippedReloading;
            if (equippedIndex >= 0 &&
                equippedIndex < m_ReloadingNow.Length)
            {
                equippedReloading = equippedIndex != principal &&
                    m_ReloadingNow[equippedIndex];
            }
            else
            {
                var equipped = WeaponAt(equippedIndex);
                equippedReloading = equipped != null &&
                    !ReferenceEquals(equipped, weapon) &&
                    equipped.GetCurrentState() == WeaponState.Reloading;
            }
            bool anyReloading = reloading || equippedReloading;
            // Trocando também com a principal na mão mas troca em
            // animação p/ outra arma (pendente do template): sem
            // isso o status dizia "Recarregar" no instante em que a
            // mão estava prestes a deixar de ser a principal.
            // Só com equipar pendente: sem pedido, swapping é falso
            // e a reflection do pendente não roda no poll estacionário.
            int? templatePending = m_EquipRequested
                ? TemplatePendingIndex() : null;
            bool swapping = m_EquipRequested &&
                m_Controller != null &&
                (m_Controller.CurrentWeaponIndex != principal ||
                 (templatePending != null && templatePending >= 0 &&
                  templatePending != principal));
            float fraction =
                max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

            Color ammoColor = HudTheme.TextWhite;
            if (max > 0 && current <= 0) ammoColor = HudTheme.Red;
            else if (max > 0 && current <= max * 0.3f)
                ammoColor = HudTheme.Yellow;
            if (current != m_LastAmmoCurrent || max != m_LastAmmoMax)
            {
                m_LastAmmoCurrent = current;
                m_LastAmmoMax = max;
                SetAmmoText(max > 0 ? current.ToString() : "--",
                    max > 0 ? $"/ {max}" : "/ --", ammoColor);
            }
            else if (m_AmmoText != null && m_AmmoText.color != ammoColor)
            {
                m_AmmoText.color = ammoColor;
            }
            SetMeterIcon(data != null ? data.weaponIcon : null, principal);

            // Barra da recarga da PRINCIPAL, do relógio dela
            // (ObserveReloads cronometra o loadout inteiro, então
            // principal que já recarregava como secundária/equipada
            // entra com o tempo real decorrido, sem reiniciar).
            if (reloading && principal >= 0 &&
                principal < m_ReloadObserved.Length &&
                m_ReloadObserved[principal] &&
                ReferenceEquals(m_ReloadWeapons[principal], weapon))
            {
                // Tempo ESCALADO, como o timer do template
                // (Time.deltaTime): em pausa/timeScale baixo a barra
                // não enche antes do pente.
                float t = Mathf.Clamp01(
                    (Time.time - m_ReloadStartedAt[principal]) /
                    m_ReloadDuration[principal]);
                // Max com a fração real: o pente enche (Reload) um
                // instante antes do estado sair de Reloading — a barra
                // não pode ficar atrás da munição já exibida.
                SetBarFill(Mathf.Max(fraction,
                    Mathf.Lerp(m_ReloadFromFraction[principal], 1f, t)));
            }
            else
            {
                SetBarFill(fraction);
            }

            // Prioridade: Desarmado (retorno acima) > Recarregando >
            // Obstruída > Trocando > Recarregar. Após o aviso de 6 s o
            // status mantém o aviso enquanto principal ≠ equipada.
            if (anyReloading)
                SetStatusText("Recarregando…", HudTheme.Yellow);
            else if (IsWeaponObstructed())
                SetStatusText("Obstruída", HudTheme.Yellow);
            else if (swapping && m_EquipWarned)
                SetStatusText("Trocando… (sem confirmação)",
                    HudTheme.Yellow);
            else if (swapping)
                SetStatusText("Trocando…", HudTheme.TextWhite);
            else
                SetStatusText("Recarregar",
                    max > 0 && current < max
                        ? HudTheme.TextWhite
                        : HudTheme.TextDim);

            SetBarColor(reloading || fraction > 0.3f
                ? HudTheme.TextWhite
                : fraction > 0f ? HudTheme.Yellow : HudTheme.Red);
        }

        /// <summary>
        /// Cronometra a recarga de CADA arma do loadout (borda de
        /// subida do estado Reloading), não só da principal/equipada:
        /// qualquer arma pode virar principal no meio da recarga
        /// (troca pendente, rearmar do punho, mochila) e duas podem
        /// recarregar ao mesmo tempo — cada uma com seu relógio,
        /// duração (reloadTime dela) e fração inicial. Custo
        /// estacionário: 1 GetCurrentState por arma (≤4), sem
        /// reflection/alocação; munição/data só são lidos na borda.
        /// Sem recaptura por "relógio vencido": relógio da barra em
        /// Time.time, o mesmo tempo escalado do timer do template
        /// (Time.deltaTime) — em pausa/timeScale baixo a barra
        /// congela junto com a recarga em vez de encher antes do
        /// pente, e recapturar faria a barra reiniciar em loop.
        /// Início real pode ser até 1 poll (50 ms) antes da
        /// captura; toque no card captura exato em RequestReload.
        /// Instância nova no mesmo índice (respawn) recaptura: o
        /// relógio da instância anterior não vale p/ ela.
        /// </summary>
        private void ObserveReloads()
        {
            int count = m_Weapons.Count < m_ReloadObserved.Length
                ? m_Weapons.Count : m_ReloadObserved.Length;
            for (int i = 0; i < count; i++)
            {
                var weapon = m_Weapons[i];
                bool reloading = weapon != null &&
                    weapon.GetCurrentState() == WeaponState.Reloading;
                m_ReloadingNow[i] = reloading;
                if (!reloading)
                {
                    m_ReloadObserved[i] = false;
                    m_ReloadWeapons[i] = null;
                    continue;
                }
                if (m_ReloadObserved[i] &&
                    ReferenceEquals(m_ReloadWeapons[i], weapon))
                    continue; // mesma recarga, relógio andando
                CaptureReload(i, weapon);
            }
            for (int i = count; i < m_ReloadObserved.Length; i++)
            {
                m_ReloadingNow[i] = false;
                m_ReloadObserved[i] = false;
                m_ReloadWeapons[i] = null;
            }
        }

        /// <summary>
        /// (Re)inicia o relógio de recarga da arma do índice agora:
        /// duração e fração inicial são DELA (pistola 2 s/12, rifle
        /// 1 s/30 etc., do WeaponData/munição reais).
        /// </summary>
        private void CaptureReload(int index, ModularWeapon weapon)
        {
            if (index < 0 || index >= m_ReloadObserved.Length ||
                weapon == null)
                return;
            var data = weapon.GetWeaponData();
            ReadAmmo(weapon, out int current, out int max);
            m_ReloadObserved[index] = true;
            m_ReloadWeapons[index] = weapon;
            m_ReloadStartedAt[index] = Time.time;
            m_ReloadDuration[index] =
                data != null && data.reloadTime > 0f
                    ? data.reloadTime : 1f;
            m_ReloadFromFraction[index] =
                max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        }

        private void ClearReloadObservation()
        {
            System.Array.Clear(m_ReloadObserved, 0,
                m_ReloadObserved.Length);
            System.Array.Clear(m_ReloadWeapons, 0,
                m_ReloadWeapons.Length);
            System.Array.Clear(m_ReloadingNow, 0,
                m_ReloadingNow.Length);
        }

        private void SetBarFill(float fill)
        {
            if (m_BarFill != null && m_BarFill.fillAmount != fill)
                m_BarFill.fillAmount = fill;
        }

        private void SetBarColor(Color color)
        {
            if (m_BarFill != null && m_BarFill.color != color)
                m_BarFill.color = color;
        }

        private void RefreshRow(WeaponCardState.CardSnapshot card)
        {
            int equipped = m_Controller != null
                ? m_Controller.CurrentWeaponIndex : -1;
            for (int slot = 0; slot < WeaponHudModule.SlotCount; slot++)
            {
                if (m_SlotRoots[slot] != null &&
                    !m_SlotRoots[slot].activeSelf)
                    m_SlotRoots[slot].SetActive(true);

                bool active;
                if (slot == WeaponHudModule.FistSlotIndex)
                {
                    active = !card.IsArmed;
                    // Punho reafirmado: aplicado no Init, mas sprite
                    // morto/trocado ou ícone escondido por fora
                    // deixava o slot em branco ou com arma fantasma
                    // p/ sempre — só escreve quando difere.
                    if (m_SlotIcons[slot] != null &&
                        (m_SlotIcons[slot].sprite != FistSprite() ||
                         !m_SlotIcons[slot].enabled))
                    {
                        FistIcon.ApplyTo(m_SlotIcons[slot]);
                        m_SlotIcons[slot].enabled = true;
                    }
                    if (m_SlotIcons[slot] != null)
                        m_LastSlotIconSprite[slot] =
                            m_SlotIcons[slot].sprite;
                    // Sem munição no punho.
                    m_LastSlotAmmo[slot] = int.MinValue;
                    m_LastSlotAmmoMax[slot] = int.MinValue;
                    if (!m_FistSlotAmmoCleared &&
                        m_SlotAmmos[slot] != null)
                    {
                        if (m_SlotAmmos[slot].text.Length > 0)
                            m_SlotAmmos[slot].text = string.Empty;
                        m_FistSlotAmmoCleared = true;
                    }
                }
                else
                {
                    int weaponIndex = card.GetSecondary(slot);
                    var weapon = WeaponAt(weaponIndex);
                    var data = weapon != null
                        ? weapon.GetWeaponData() : null;
                    if (m_SlotIcons[slot] != null)
                    {
                        // Ícone real da secundária (pistola inclusive);
                        // só escreve se mudou — sprite= a cada poll
                        // sujava o canvas 20×/s à toa. Sem ícone real
                        // (arma ainda spawnando/data sem ícone/ícone
                        // com textura morta), NÃO sobrescreve a
                        // silhueta correta já exibida desta arma (o
                        // módulo nasce com ela: pistola/escopeta não
                        // viram rifle). Sprite de OUTRA arma não vira
                        // rifle genérico — duplicaria o rifle se ele
                        // é a principal e mentiria a secundária —:
                        // esconde o ícone até existir o correto (o
                        // rifle genérico só p/ o próprio rifle).
                        var realIcon = data != null ? data.weaponIcon : null;
                        if (realIcon != null && realIcon.texture == null)
                            realIcon = null; // fantasma em branco
                        var slotIcon = m_SlotIcons[slot];
                        // Preservar exige o sprite exibido ser o
                        // registrado p/ ela: sprite de outra arma
                        // trocado por fora, com o dono certo no
                        // registro, era preservado como silhueta
                        // dela p/ sempre (ícone obsoleto/errado).
                        bool silhouetteIsHers =
                            slot < m_SlotIconForIndex.Length &&
                            m_SlotIconForIndex[slot] == weaponIndex &&
                            slotIcon.sprite != null &&
                            slotIcon.sprite ==
                                m_LastSlotIconSprite[slot] &&
                            slotIcon.sprite.texture != null &&
                            slotIcon.sprite != FistSprite();
                        if (realIcon != null)
                        {
                            if (slotIcon.sprite != realIcon)
                                slotIcon.sprite = realIcon;
                            if (!slotIcon.enabled) slotIcon.enabled = true;
                            if (slot < m_SlotIconForIndex.Length)
                                m_SlotIconForIndex[slot] = weaponIndex;
                            m_LastSlotIconSprite[slot] = realIcon;
                        }
                        else if (silhouetteIsHers)
                        {
                            if (!slotIcon.enabled) slotIcon.enabled = true;
                        }
                        else if (weaponIndex ==
                            WeaponCardState.RifleIndex)
                        {
                            var fallback = HealthInventoryIcons.Rifle;
                            if (slotIcon.sprite != fallback)
                                slotIcon.sprite = fallback;
                            if (!slotIcon.enabled) slotIcon.enabled = true;
                            if (slot < m_SlotIconForIndex.Length)
                                m_SlotIconForIndex[slot] = weaponIndex;
                            m_LastSlotIconSprite[slot] = fallback;
                        }
                        else
                        {
                            if (slotIcon.enabled) slotIcon.enabled = false;
                            // -2 = nenhum sprite correto exibido: não
                            // registrar a arma como dona do sprite
                            // errado, senão o próximo poll o
                            // "preservava" como se fosse dela. O
                            // sprite errado fica registrado como
                            // exibido p/ um re-Init não o adotar
                            // como silhueta da posição.
                            if (slot < m_SlotIconForIndex.Length)
                                m_SlotIconForIndex[slot] = -2;
                            m_LastSlotIconSprite[slot] =
                                slotIcon.sprite;
                        }
                    }
                    if (m_SlotAmmos[slot] != null)
                    {
                        if (weapon != null)
                        {
                            ReadAmmo(weapon, out int ammo, out int max);
                            if (ammo != m_LastSlotAmmo[slot]
                                || max != m_LastSlotAmmoMax[slot])
                            {
                                m_LastSlotAmmo[slot] = ammo;
                                m_LastSlotAmmoMax[slot] = max;
                                m_SlotAmmos[slot].text =
                                    max > 0 ? $"{ammo}/{max}" : "--/--";
                            }
                            Color slotColor =
                                max > 0 && ammo <= 0
                                    ? HudTheme.Red
                                    : max > 0 && ammo <= max * 0.3f
                                        ? HudTheme.Yellow
                                        : HudTheme.TextDim;
                            if (m_SlotAmmos[slot].color != slotColor)
                                m_SlotAmmos[slot].color = slotColor;
                        }
                        else
                        {
                            if (m_LastSlotAmmo[slot] != int.MinValue
                                || m_SlotAmmos[slot].text != "--/--")
                            {
                                m_LastSlotAmmo[slot] = int.MinValue;
                                m_LastSlotAmmoMax[slot] = int.MinValue;
                                m_SlotAmmos[slot].text = "--/--";
                            }
                            if (m_SlotAmmos[slot].color != HudTheme.TextDim)
                                m_SlotAmmos[slot].color = HudTheme.TextDim;
                        }
                    }
                    // Destaque só na secundária AINDA equipada (troca
                    // pendente); equipada normal é a principal, no card.
                    active = card.IsArmed &&
                        weaponIndex == equipped &&
                        weaponIndex != card.PrincipalIndex;
                }

                if (m_SlotBorders[slot] != null)
                {
                    var borderSprite = active
                        ? HealthInventoryIcons.BorderSelected
                        : HealthInventoryIcons.BorderThin;
                    if (m_SlotBorders[slot].sprite != borderSprite)
                        m_SlotBorders[slot].sprite = borderSprite;
                    Color borderColor = active
                        ? ActiveBorderColor
                        : HealthInventoryModule.BorderColor;
                    if (m_SlotBorders[slot].color != borderColor)
                        m_SlotBorders[slot].color = borderColor;
                }
            }
        }

        /// <summary>
        /// Munição real do pente. Arma ainda não spawnada em rede: o
        /// AmmoHandler só inicializa o pente (cheio) no OnNetworkSpawn —
        /// o valor real ao equipar é o pente cheio (fases 2/3).
        /// </summary>
        private static void ReadAmmo(ModularWeapon weapon,
            out int current, out int max)
        {
            weapon.GetAmmoInfo(out current, out max);
            if (max > 0 && !weapon.IsSpawned && current <= 0)
                current = max;
            // Pente nunca fora de [0, max] na tela: valor de rede
            // transitório (clipSize trocado, delta antigo) mostrava
            // "35/30" ou negativo no card/slot.
            if (max > 0)
                current = Mathf.Clamp(current, 0, max);
            else if (current < 0)
                current = 0;
        }

        // ------------------------------------------------------------------ visual (só escreve quando muda)

        private void SetAmmoText(string current, string max, Color color)
        {
            if (m_AmmoText == null) return;
            // Punho/sem-arma repetem os mesmos literais todo poll:
            // nem montar a string rich-text quando nada mudou.
            // ReferenceEquals primeiro: literal internado é a mesma
            // instância, sem varrer a string na comparação de valor.
            bool sameText =
                (ReferenceEquals(current, m_LastAmmoCurrentText) ||
                 current == m_LastAmmoCurrentText) &&
                (ReferenceEquals(max, m_LastAmmoMaxText) ||
                 max == m_LastAmmoMaxText);
            if (!sameText)
            {
                m_LastAmmoCurrentText = current;
                m_LastAmmoMaxText = max;
                string text =
                    $"<size=40><b>{current}</b></size><size=20> {max}</size>";
                if (text != m_LastAmmoText)
                {
                    m_LastAmmoText = text;
                    m_AmmoText.text = text;
                }
            }
            if (m_AmmoText.color != color) m_AmmoText.color = color;
        }

        private void SetStatusText(string text, Color color)
        {
            if (m_StatusText == null) return;
            if (!ReferenceEquals(text, m_LastStatusText) &&
                text != m_LastStatusText)
            {
                m_LastStatusText = text;
                m_StatusText.text = text;
            }
            if (m_StatusText.color != color) m_StatusText.color = color;
        }

        /// <summary>
        /// Ícone do card grande p/ a arma do índice (-1 = punho).
        /// icon null = sem ícone real agora (arma spawnando/data sem
        /// ícone/textura morta): se o sprite exibido já pertence a
        /// ESTA arma — a silhueta correta com que o módulo nasceu,
        /// ou o ícone real dela — ele é PRESERVADO. Sprite de outra
        /// arma/do punho não vira rifle genérico (duplicaria o rifle
        /// da fileira e mentiria a principal, ex.: pistola virando
        /// rifle): o ícone some até existir o correto; o genérico
        /// só p/ o próprio rifle.
        /// </summary>
        /// <summary>Sprite do punho cacheado (ver m_FistSprite).</summary>
        private Sprite FistSprite()
        {
            // Textura morta também invalida: sprite vivo sem textura
            // renderiza em branco (o getter do FistIcon regenera).
            if (m_FistSprite == null || m_FistSprite.texture == null)
                m_FistSprite = FistIcon.Sprite;
            return m_FistSprite;
        }

        private void SetMeterIcon(Sprite icon, int weaponIndex)
        {
            if (m_MeterIcon == null) return;
            var fistSprite = FistSprite();
            // Ícone real com textura morta renderiza em branco p/
            // sempre: trata como sem ícone (preserva a silhueta).
            if (icon != null && icon.texture == null) icon = null;
            // Preservar exige o sprite EXIBIDO ser o registrado:
            // sem conferir, sprite de outra arma trocado por fora
            // (dono certo no registro) era mantido como silhueta
            // desta arma p/ sempre. Sprite novo legítimo chega
            // pelo Init (reparo do módulo), que o registra da foto.
            if (icon == null && weaponIndex >= 0 &&
                m_MeterIconForIndex == weaponIndex &&
                m_LastMeterIcon != null &&
                m_MeterIcon.sprite == m_LastMeterIcon &&
                m_LastMeterIcon.texture != null &&
                m_LastMeterIcon != fistSprite)
            {
                // Preserva a silhueta/ícone correto desta arma; só
                // garante o layout de arma (não o estreito do punho)
                // e que ele está visível (pode ter sido escondido
                // num estado sem sprite correto).
                ApplyMeterIconLayout(fist: false);
                if (!m_MeterIcon.enabled) m_MeterIcon.enabled = true;
                return;
            }
            if (icon == null && weaponIndex >= 0 &&
                weaponIndex != WeaponCardState.RifleIndex)
            {
                // Nada correto p/ mostrar desta arma: esconde em vez
                // de rifle genérico duplicado/mentiroso. -2 = nenhum
                // sprite correto exibido (não registrar a arma como
                // dona do sprite errado, e o errado fica como
                // exibido registrado p/ um re-Init não o adotar
                // como silhueta da principal).
                ApplyMeterIconLayout(fist: false);
                m_MeterIconForIndex = -2;
                m_LastMeterIcon = m_MeterIcon.sprite;
                if (m_MeterIcon.enabled) m_MeterIcon.enabled = false;
                return;
            }
            var sprite = icon != null ? icon : HealthInventoryIcons.Rifle;

            // Punho encostado à direita do card grande: o retângulo-base
            // é 236×86 (x 124–360) e o sprite quadrado do punho, com
            // preserveAspect, exibia 86×86 CENTRADO (x 199–285), com
            // 75px mortos à direita — enquanto o rifle termina em
            // x ~352, a 8px da borda. Desarmado, o retângulo vira
            // 86×86 nos mesmos 8px de respiro (x 266–352); rearmar
            // restaura os offsets-base exatos capturados no Init.
            // Só offsetMin/offsetMax mudam — âncoras, pivô e
            // preserveAspect ficam como o módulo montou (âncora
            // divergente é restaurada p/ (1,1), a de construção), e
            // nenhuma outra arma (pistola inclusive) ganha layout
            // próprio: qualquer sprite ≠ punho usa o retângulo-base.
            // A detecção roda ANTES do retorno por sprite repetido: o
            // layout acompanha o sprite mesmo se ele já era o exibido
            // (ex.: Init novo com o punho já no card), e a conferência
            // dos offsets reais evita reescrevê-los a cada poll sem
            // confiar só na flag (ver ApplyMeterIconLayout).
            ApplyMeterIconLayout(sprite == fistSprite);

            // Registra o dono mesmo se o sprite é o mesmo (o registro
            // acompanha a arma, não o sprite) e religa a visibilidade
            // (ícone pode ter sido escondido sem sprite correto).
            m_MeterIconForIndex = weaponIndex;
            if (!m_MeterIcon.enabled) m_MeterIcon.enabled = true;
            if (sprite == m_LastMeterIcon &&
                m_MeterIcon.sprite == sprite)
                return;
            m_LastMeterIcon = sprite;
            m_MeterIcon.sprite = sprite;
        }

        /// <summary>
        /// Retângulo do IconeArma: estreito encostado à direita só
        /// p/ o punho; base capturada no Init p/ qualquer arma
        /// (pistola inclusive, sem layout próprio). A chamada roda
        /// mesmo quando o sprite não muda (Init novo com punho já
        /// no card) e confere âncoras/offsets REAIS, só escrevendo
        /// o que difere: confiar só na flag
        /// m_FistMeterLayoutApplied deixava o retângulo quebrado
        /// p/ sempre quando algo mexia nos offsets por fora sem
        /// trocar armado↔punho — ex.: o reparo degenerado do
        /// módulo zera offset NaN p/ 0 e o re-Init dele, que pelo
        /// contrato reafirma este layout, caía no retorno cedo da
        /// flag (o módulo não restaura o retângulo do ícone, que
        /// é deste updater). Âncora (1,1) é a de construção do
        /// módulo e faz parte do layout: offset certo com âncora
        /// trocada exibe o ícone no lugar/tamanho errados.
        /// Leituras de RectTransform sem alocação; escrita (que
        /// suja o layout do Canvas) só na divergência.
        /// </summary>
        private void ApplyMeterIconLayout(bool fist)
        {
            if (!m_MeterIconBaseCaptured || m_MeterIcon == null ||
                m_MeterIcon.rectTransform == null)
                return;
            var rect = m_MeterIcon.rectTransform;
            MeterIconOffsets(fist, out Vector2 offsetMin,
                out Vector2 offsetMax);
            if (rect.anchorMin != Vector2.one)
                rect.anchorMin = Vector2.one;
            if (rect.anchorMax != Vector2.one)
                rect.anchorMax = Vector2.one;
            if (rect.offsetMin != offsetMin)
                rect.offsetMin = offsetMin;
            if (rect.offsetMax != offsetMax)
                rect.offsetMax = offsetMax;
            m_FistMeterLayoutApplied = fist;
        }

        /// <summary>
        /// O retângulo exibido ainda é o do layout pedido (âncoras
        /// de construção + offsets)? Sem base capturada/ícone não
        /// há layout aplicado p/ conferir — íntegro por vacuidade,
        /// como o ApplyMeterIconLayout, que também não escreve.
        /// </summary>
        private bool MeterIconLayoutIntact(bool fist)
        {
            if (!m_MeterIconBaseCaptured || m_MeterIcon == null ||
                m_MeterIcon.rectTransform == null)
                return true;
            var rect = m_MeterIcon.rectTransform;
            MeterIconOffsets(fist, out Vector2 offsetMin,
                out Vector2 offsetMax);
            return rect.anchorMin == Vector2.one &&
                rect.anchorMax == Vector2.one &&
                rect.offsetMin == offsetMin &&
                rect.offsetMax == offsetMax;
        }

        private void MeterIconOffsets(bool fist,
            out Vector2 offsetMin, out Vector2 offsetMax)
        {
            if (fist)
            {
                offsetMin = new Vector2(-94f, -94f);
                offsetMax = new Vector2(-8f, -8f);
            }
            else
            {
                offsetMin = m_MeterIconBaseOffsetMin;
                offsetMax = m_MeterIconBaseOffsetMax;
            }
        }

        private static void EnsureReflection()
        {
            if (s_ReflectionReady) return;
            s_ReflectionReady = true;
            const BindingFlags flags =
                BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(WeaponController);
            s_ImplementationsField =
                type.GetField("m_WeaponImplementations", flags);
            s_AttachablesField =
                type.GetField("m_SpawnedWeaponAttachables", flags);
            s_NextWeaponField =
                type.GetField("onNextWeaponPressedEvent", flags);
            s_PreviousWeaponField =
                type.GetField("onPreviousWeaponPressedEvent", flags);
            s_AimControllerField = type.GetField("aimController", flags);
            s_PendingWeaponField =
                type.GetField("m_PendingWeaponIndex", flags);
        }
    }
}
