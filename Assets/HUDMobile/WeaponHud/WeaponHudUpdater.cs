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
    /// como camada local/fallback.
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

        private const float PollInterval = 0.05f;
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
        private static bool s_ReflectionReady;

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
        // PERFORMANCE: o poll roda 20×/s e montava as strings de munição
        // (ToString + interpolação + rich-text) mesmo sem mudança. Cache
        // dos inteiros: string só é montada quando a munição muda.
        private int m_LastAmmoCurrent = int.MinValue;
        private int m_LastAmmoMax = int.MinValue;
        private readonly int[] m_LastSlotAmmo = { int.MinValue, int.MinValue, int.MinValue, int.MinValue };
        private readonly int[] m_LastSlotAmmoMax = { int.MinValue, int.MinValue, int.MinValue, int.MinValue };
        private string m_LastStatusText;
        private Sprite m_LastMeterIcon;
        // Layout do IconeArma no card grande: offsets-base capturados
        // uma única vez no Init (retângulo 236×86 do módulo) e flag do
        // layout estreito do punho (ver SetMeterIcon). A captura única
        // impede um Init repetido já desarmado de gravar o layout do
        // punho como se fosse a base das armas.
        private Vector2 m_MeterIconBaseOffsetMin;
        private Vector2 m_MeterIconBaseOffsetMax;
        private bool m_MeterIconBaseCaptured;
        private bool m_FistMeterLayoutApplied;
        private bool m_WasReloading;
        private float m_ReloadStartedAt;
        private float m_ReloadDuration = 1f;
        private float m_ReloadFromFraction;

        // Execução do card no personagem.
        private bool m_EquipRequested;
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
            m_MeterRoot = meterRoot;
            // Ícone novo = layout do punho ainda não aplicado NELE.
            if (meterIcon != m_MeterIcon)
                m_FistMeterLayoutApplied = false;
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
            m_LastStatusText = null;
            for (int i = 0; i < m_LastSlotAmmo.Length; i++)
            {
                m_LastSlotAmmo[i] = int.MinValue;
                m_LastSlotAmmoMax[i] = int.MinValue;
            }
            m_BarFill = barFill;
            m_RowRoot = rowRoot;
            for (int i = 0; i < WeaponHudModule.SlotCount; i++)
            {
                m_SlotRoots[i] = slotRoots[i];
                m_SlotIcons[i] = slotIcons[i];
                m_SlotAmmos[i] = slotAmmos[i];
                m_SlotBorders[i] = slotBorders[i];
            }
            // Punho de verdade (Frente 5) no lugar do placeholder do módulo.
            if (m_SlotIcons[WeaponHudModule.FistSlotIndex] != null)
                FistIcon.ApplyTo(m_SlotIcons[WeaponHudModule.FistSlotIndex]);
            m_Initialized = true;
            Poll();
        }

        private void OnEnable() =>
            WeaponCardState.Changed += OnCardChanged;

        private void OnDisable() =>
            WeaponCardState.Changed -= OnCardChanged;

        // ------------------------------------------------------------------ ações públicas (cliques do card)

        /// <summary>Tocar numa secundária (0/1): troca com a principal e equipa.</summary>
        public void SelectSecondary(int slot) =>
            WeaponCardState.SelectSecondary(slot);

        /// <summary>Tocar no punho: desarma o personagem (só mãos).</summary>
        public void SelectFist() => WeaponCardState.SelectFist();

        /// <summary>Tocar na principal: (re)arma com ela.</summary>
        public void SelectPrincipal() => WeaponCardState.SelectPrincipal();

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
            switch (WeaponCardState.SlotOf(index))
            {
                case WeaponCardState.SlotPrincipal:
                    WeaponCardState.SelectPrincipal();
                    break;
                case WeaponCardState.SlotSecondary0:
                case WeaponCardState.SlotSecondary1:
                    WeaponCardState.SelectSecondary(
                        WeaponCardState.SlotOf(index) - 1);
                    break;
                default:
                    if (index >= 0 && index < WeaponCardState.WeaponCount)
                        WeaponCardState.EquipFromBackpack(
                            index, WeaponCardState.SlotPrincipal);
                    break;
            }
        }

        /// <summary>
        /// Toque no card grande: armado recarrega a principal (só se ela já
        /// é a equipada; durante a troca o toque não recarrega a arma
        /// errada); desarmado rearma a principal.
        /// </summary>
        public void RequestReload()
        {
            if (!WeaponCardState.IsArmed)
            {
                WeaponCardState.SelectPrincipal();
                return;
            }
            if (!IsAlive()) return; // morto não recarrega (nem reseleciona)
            ReselectWeaponMode();
            RefreshController();
            if (m_Controller == null ||
                m_Controller.CurrentWeaponIndex != WeaponCardState.PrincipalIndex)
                return;
            var weapon = WeaponAt(WeaponCardState.PrincipalIndex);
            if (weapon == null || !weapon.IsSpawned || !weapon.IsOwner) return;
            if (weapon.GetCurrentState() == WeaponState.Reloading) return;
            if (!weapon.NeedsReload()) return;
            weapon.TryReload();
            Poll();
        }

        // ------------------------------------------------------------------ execução do card

        /// <summary>
        /// Pede a sincronização equipada→principal: retry a cada 0,3 s
        /// enquanto vivo, sem deadline abandonando; aos 6 s só avisa.
        /// </summary>
        private void RequestEquipPrincipal()
        {
            m_EquipRequested = true;
            m_EquipWarnAt = Time.unscaledTime + EquipWarnAfter;
            m_EquipWarned = false;
            m_NextEquipRetry = 0f;
        }

        private void OnCardChanged()
        {
            if (WeaponCardState.IsArmed)
            {
                ReselectWeaponMode();
                RequestEquipPrincipal();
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
                TryEquipPrincipal();
            }
            else
            {
                m_EquipRequested = false;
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

            RefreshController();
            if (m_Controller?.CurrentWeapon is ModularWeapon current)
                current.StopFiring();
            if (IsAlive())
            {
                HideCurrentWeapon();
                // Punho em rede: hasWeapon falso + arma detachada (remoto
                // e late-join sem arma/pose). O Hide acima mantém o
                // registro local como fallback de religar ao rearmar.
                m_Controller?.SetUnequipped(true);
            }
            SetUpperBodyWeight(0f);
        }

        /// <summary>Reafirma o estado do card a cada poll (morte/respawn/teclado).</summary>
        private void EnforceCardState()
        {
            if (m_Controller == null) return;

            if (!IsAlive())
            {
                // Morto: ShooterAddon.OnEliminated manda na visibilidade.
                m_WasDead = true;
                m_EquipRequested = false;
                return;
            }
            if (m_WasDead)
            {
                m_WasDead = false;
                if (WeaponCardState.IsArmed)
                {
                    // Rearmou morto ou respawn armado: re-attacha/religa
                    // no template antes de mostrar pelo registro local.
                    m_Controller.SetUnequipped(false);
                    ShowHiddenWeapons();
                    RequestEquipPrincipal();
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
            }

            if (!WeaponCardState.IsArmed)
            {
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

            if (!m_EquipRequested) return;
            if (m_Controller.CurrentWeapon != null &&
                m_Controller.CurrentWeaponIndex ==
                    WeaponCardState.PrincipalIndex)
            {
                m_EquipRequested = false; // equipada de verdade
                m_EquipWarned = false;
                return;
            }
            if (!m_EquipWarned && Time.unscaledTime > m_EquipWarnAt)
            {
                // Aviso aos 6 s SEM cancelar: enquanto vivo e principal
                // ≠ equipada, o retry (e o aviso no status) continuam.
                m_EquipWarned = true;
                Debug.LogWarning("[HudMobile][Armas] troca para a principal " +
                    $"({WeaponCardState.PrincipalIndex}) ainda não confirmada " +
                    "pelo template após 6 s (recarga/obstrução?); seguindo " +
                    "tentando a cada 0,3 s até equipar.");
            }
            if (Time.unscaledTime >= m_NextEquipRetry)
            {
                m_NextEquipRetry = Time.unscaledTime + EquipRetryInterval;
                TryEquipPrincipal();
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
        private void TryEquipPrincipal()
        {
            RefreshController();
            if (m_Controller == null || m_Controller.CurrentWeapon == null)
                return; // loadout ainda spawnando; o poll tenta de novo
            int count = m_Controller.WeaponCount;
            int target = WeaponCardState.PrincipalIndex;
            if (count <= 1 || target < 0 || target >= count) return;
            if (m_Controller.CurrentWeaponIndex == target)
            {
                m_PendingTarget = -1; // já equipada; nada a disparar
                return;
            }

            int current = EffectiveCurrentIndex();
            if (target == current) return; // passo em animação já mira nela

            // Pré-checagens = guardas do HandleNext/Previous: disparar
            // bloqueado perderia o passo e mentiria o pendente.
            if (!IsAlive()) return;
            if (m_Controller.CurrentWeapon.GetCurrentState() ==
                WeaponState.Reloading)
                return;
            // HUD MOBILE (troca no hip obstruído): espelha a guarda do
            // template — obstrução só bloqueia mirando (ADS); no hip o
            // passo é disparado (IsWeaponObstructed já garante não-nulo).
            if (IsWeaponObstructed() && m_AimController.IsAiming) return;

            EnsureReflection();
            var next = s_NextWeaponField?.GetValue(m_Controller) as GameEvent;
            var previous =
                s_PreviousWeaponField?.GetValue(m_Controller) as GameEvent;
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
            // Pendente só ao disparar de verdade (template retargeta a
            // troca em animação a cada passo, então 1 passo/retry anda).
            m_PendingFrom = m_Controller.CurrentWeaponIndex;
            m_PendingTarget = step;
            m_PendingUntil = Time.unscaledTime + 2f;
        }

        private int EffectiveCurrentIndex()
        {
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

        private void HideCurrentWeapon()
        {
            RefreshController();
            if (m_Controller == null || !m_Controller.IsOwner ||
                !m_Controller.IsSpawned)
                return;
            if (!(m_Controller.CurrentWeapon is ModularWeapon current) ||
                !current.IsSpawned)
                return;
            int index = m_Controller.CurrentWeaponIndex;
            if (m_HiddenWeaponIndices.Contains(index) &&
                AttachableEnabledState(index) != true)
                return; // já escondida (ou estado ilegível: confia no registro)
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

        /// <summary>ComponentController (Netcode) do attachable da arma.</summary>
        private Component FindComponentController(int weaponIndex)
        {
            EnsureReflection();
            if (s_AttachablesField?.GetValue(m_Controller)
                    is IList attachables &&
                weaponIndex >= 0 && weaponIndex < attachables.Count &&
                attachables[weaponIndex] is Component attachable)
            {
                foreach (var component in
                         attachable.GetComponents<Component>())
                {
                    if (component != null &&
                        component.GetType().Name == "ComponentController")
                        return component;
                }
            }
            return null;
        }

        /// <summary>
        /// EnabledState real do ComponentController (null = ilegível).
        /// Detecta religação por fora do registro (respawn do addon).
        /// </summary>
        private bool? AttachableEnabledState(int weaponIndex)
        {
            var controller = FindComponentController(weaponIndex);
            return controller?.GetType()
                .GetProperty("EnabledState")?.GetValue(controller) as bool?;
        }

        private void SetAttachableEnabled(int weaponIndex, bool enabled)
        {
            var controller = FindComponentController(weaponIndex);
            controller?.GetType()
                .GetMethod("SetEnabled", new[] { typeof(bool) })
                ?.Invoke(controller, new object[] { enabled });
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

        private static bool IsAlive()
        {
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

            EnforceCardState();
            RefreshMeter();
            RefreshRow();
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
                m_Animator = player != null
                    ? player.GetComponentInChildren<Animator>(true)
                    : null;
                m_UpperBodyLayer = m_Animator != null
                    ? m_Animator.GetLayerIndex("UpperBody")
                    : -1;
                if (m_UpperBodyLayer < 0 && m_Animator != null &&
                    m_Animator.layerCount > 1)
                    m_UpperBodyLayer = 1; // mesmo índice fixo do template
                m_PendingTarget = -1;
                m_HiddenWeaponIndices.Clear();
                m_LayerLowered = false;
                m_WasDead = false;
                // Novo personagem: se o card está armado, equipa a
                // principal; desarmado, o Enforce esconde ao spawnar.
                if (WeaponCardState.IsArmed) RequestEquipPrincipal();
            }
            else if (m_Controller == null && player != null)
            {
                m_Controller =
                    player.GetComponentInChildren<WeaponController>(true);
                CacheAimController();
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

        private ModularWeapon WeaponAt(int index) =>
            index >= 0 && index < m_Weapons.Count ? m_Weapons[index] : null;

        private void RefreshMeter()
        {
            if (!WeaponCardState.IsArmed)
            {
                // Desarmado: punho, sem munição falsa, barra vazia.
                m_LastAmmoCurrent = int.MinValue;
                SetAmmoText("—", string.Empty, HudTheme.TextDim);
                SetStatusText("Desarmado", HudTheme.TextWhite);
                SetMeterIcon(FistIcon.Sprite);
                if (m_BarFill != null) m_BarFill.fillAmount = 0f;
                m_WasReloading = false;
                return;
            }

            var weapon = WeaponAt(WeaponCardState.PrincipalIndex);
            if (weapon == null)
            {
                m_LastAmmoCurrent = int.MinValue;
                SetAmmoText("--", "/ --", HudTheme.TextDim);
                bool obstructedOnly = IsWeaponObstructed();
                SetStatusText(obstructedOnly ? "Obstruída" : "Recarregar",
                    obstructedOnly ? HudTheme.Yellow : HudTheme.TextDim);
                SetMeterIcon(null);
                if (m_BarFill != null) m_BarFill.fillAmount = 0f;
                m_WasReloading = false;
                return;
            }

            var data = weapon.GetWeaponData();
            ReadAmmo(weapon, out int current, out int max);
            // Barra segue a principal; status, principal OU equipada.
            bool reloading =
                weapon.GetCurrentState() == WeaponState.Reloading;
            var equipped = m_Controller != null
                ? WeaponAt(m_Controller.CurrentWeaponIndex) : null;
            bool anyReloading = reloading ||
                (equipped != null &&
                    equipped.GetCurrentState() == WeaponState.Reloading);
            bool swapping = m_EquipRequested &&
                m_Controller != null &&
                m_Controller.CurrentWeaponIndex !=
                    WeaponCardState.PrincipalIndex;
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
            else if (m_AmmoText != null)
            {
                m_AmmoText.color = ammoColor;
            }
            SetMeterIcon(data != null ? data.weaponIcon : null);

            if (reloading)
            {
                if (!m_WasReloading)
                {
                    m_ReloadStartedAt = Time.unscaledTime;
                    m_ReloadDuration = data != null && data.reloadTime > 0f
                        ? data.reloadTime : 1f;
                    m_ReloadFromFraction = fraction;
                }
                float t = Mathf.Clamp01(
                    (Time.unscaledTime - m_ReloadStartedAt) /
                    m_ReloadDuration);
                if (m_BarFill != null)
                    m_BarFill.fillAmount =
                        Mathf.Lerp(m_ReloadFromFraction, 1f, t);
            }
            else if (m_BarFill != null)
            {
                m_BarFill.fillAmount = fraction;
            }
            m_WasReloading = reloading;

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

            if (m_BarFill != null)
            {
                m_BarFill.color = reloading || fraction > 0.3f
                    ? HudTheme.TextWhite
                    : fraction > 0f ? HudTheme.Yellow : HudTheme.Red;
            }
        }

        private void RefreshRow()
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
                    active = !WeaponCardState.IsArmed;
                    // Ícone do punho já aplicado no Init; sem munição.
                    m_LastSlotAmmo[slot] = int.MinValue;
                    m_LastSlotAmmoMax[slot] = int.MinValue;
                    if (m_SlotAmmos[slot] != null &&
                        m_SlotAmmos[slot].text.Length > 0)
                        m_SlotAmmos[slot].text = string.Empty;
                }
                else
                {
                    int weaponIndex = WeaponCardState.GetSecondary(slot);
                    var weapon = WeaponAt(weaponIndex);
                    var data = weapon != null
                        ? weapon.GetWeaponData() : null;
                    if (m_SlotIcons[slot] != null)
                    {
                        m_SlotIcons[slot].sprite =
                            data != null && data.weaponIcon != null
                                ? data.weaponIcon
                                : HealthInventoryIcons.Rifle;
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
                            m_SlotAmmos[slot].color =
                                max > 0 && ammo <= 0
                                    ? HudTheme.Red
                                    : max > 0 && ammo <= max * 0.3f
                                        ? HudTheme.Yellow
                                        : HudTheme.TextDim;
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
                            m_SlotAmmos[slot].color = HudTheme.TextDim;
                        }
                    }
                    // Destaque só na secundária AINDA equipada (troca
                    // pendente); equipada normal é a principal, no card.
                    active = WeaponCardState.IsArmed &&
                        weaponIndex == equipped &&
                        weaponIndex != WeaponCardState.PrincipalIndex;
                }

                if (m_SlotBorders[slot] != null)
                {
                    m_SlotBorders[slot].sprite = active
                        ? HealthInventoryIcons.BorderSelected
                        : HealthInventoryIcons.BorderThin;
                    m_SlotBorders[slot].color = active
                        ? ActiveBorderColor
                        : HealthInventoryModule.BorderColor;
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
        }

        // ------------------------------------------------------------------ visual (só escreve quando muda)

        private void SetAmmoText(string current, string max, Color color)
        {
            if (m_AmmoText == null) return;
            string text =
                $"<size=40><b>{current}</b></size><size=20> {max}</size>";
            if (text != m_LastAmmoText)
            {
                m_LastAmmoText = text;
                m_AmmoText.text = text;
            }
            m_AmmoText.color = color;
        }

        private void SetStatusText(string text, Color color)
        {
            if (m_StatusText == null) return;
            if (text != m_LastStatusText)
            {
                m_LastStatusText = text;
                m_StatusText.text = text;
            }
            m_StatusText.color = color;
        }

        private void SetMeterIcon(Sprite icon)
        {
            if (m_MeterIcon == null) return;
            var sprite = icon != null ? icon : HealthInventoryIcons.Rifle;

            // Punho encostado à direita do card grande: o retângulo-base
            // é 236×86 (x 124–360) e o sprite quadrado do punho, com
            // preserveAspect, exibia 86×86 CENTRADO (x 199–285), com
            // 75px mortos à direita — enquanto o rifle termina em
            // x ~352, a 8px da borda. Desarmado, o retângulo vira
            // 86×86 nos mesmos 8px de respiro (x 266–352); rearmar
            // restaura os offsets-base exatos capturados no Init.
            // Só offsetMin/offsetMax mudam — âncoras, pivô e
            // preserveAspect ficam como o módulo montou, e nenhuma
            // outra arma (pistola inclusive) ganha layout próprio:
            // qualquer sprite ≠ punho usa o retângulo-base.
            // A detecção roda ANTES do retorno por sprite repetido: o
            // layout acompanha o sprite mesmo se ele já era o exibido
            // (ex.: Init novo com o punho já no card), e a flag evita
            // reescrever os offsets a cada poll.
            bool fist = sprite == FistIcon.Sprite;
            if (m_MeterIconBaseCaptured &&
                m_MeterIcon.rectTransform != null &&
                fist != m_FistMeterLayoutApplied)
            {
                var rect = m_MeterIcon.rectTransform;
                if (fist)
                {
                    rect.offsetMin = new Vector2(-94f, -94f);
                    rect.offsetMax = new Vector2(-8f, -8f);
                }
                else
                {
                    rect.offsetMin = m_MeterIconBaseOffsetMin;
                    rect.offsetMax = m_MeterIconBaseOffsetMax;
                }
                m_FistMeterLayoutApplied = fist;
            }

            if (sprite == m_LastMeterIcon) return;
            m_LastMeterIcon = sprite;
            m_MeterIcon.sprite = sprite;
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
        }
    }
}
