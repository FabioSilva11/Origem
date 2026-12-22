using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.HealthInventory
{
    /// <summary>
    /// Frente 1 da fase 3 — comportamento em tempo de execução do HP
    /// centralizado embaixo e do inventário rápido acima dele (a construção
    /// visual fica em <see cref="HealthInventoryModule"/>).
    ///
    /// Ligações com os sistemas reais do template:
    /// - Vida: <see cref="HudLocalPlayer.GetHealth"/> (CoreStatsHandler / StatKeys.Health),
    ///   lida a cada 0,1s; texto "HP atual/máx" REAL (100/100 no template,
    ///   não os 200 da referência) e barra fina colorida por faixa
    ///   (verde &gt; 50%, amarelo 25–50%, vermelho ≤ 25%). Sem barra de escudo.
    /// - Kit médico (slot 0, qtd inicial 2): UM toque seleciona E consome 1,
    ///   curando <see cref="MedkitHealAmount"/> de verdade via
    ///   CoreStatsHandler.ModifyStat(StatKeys.Health, +, Healing), sem passar do máximo.
    ///   Com a vida cheia (ou morto, ou sem kit) NÃO consome, só seleciona.
    ///   A quantidade só diminui DEPOIS de reler a vida e confirmar que ela subiu
    ///   (ModifyStat é void e pode ser no-op silencioso — ver AUTORIDADE), e há
    ///   trava de <see cref="ConsumableCooldownSeconds"/> após cada uso para
    ///   toque repetido/dois dedos no mesmo slot não consumirem em duplicidade.
    /// - Energético (slot 1, qtd inicial 3): mesma semântica — um toque seleciona
    ///   e consome 1, restaurando <see cref="EnergyStaminaAmount"/> de stamina de
    ///   verdade via ModifyStat(StatKeys.Stamina, +), sem passar do máximo, com
    ///   confirmação pós-uso e a mesma trava. Com a stamina cheia (ou morto, ou
    ///   sem item) NÃO consome, só seleciona.
    ///
    /// AUTORIDADE (auditoria da fase 2, conferida no código do template):
    /// os stats do template são OWNER-AUTHORITATIVE, não server-authoritative.
    /// CoreStatsHandler cria a NetworkList com leitura para todos e escrita só do
    /// DONO (NetworkVariableWritePermission.Owner); ModifyStat/TryConsumeStat
    /// começam com "if (!IsOwner) return;" e NÃO existe Rpc/ServerRpc nem checagem
    /// IsServer/IsHost no handler. Como HudLocalPlayer.Stats é o CoreStatsHandler
    /// do NetworkManager.LocalClient.PlayerObject — objeto cujo dono é o próprio
    /// cliente local (não há ChangeOwnership no template) —, IsOwner é true aqui
    /// tanto como Host quanto como cliente puro (inclusive na topologia
    /// DistributedAuthority configurada no prefab/cenas do template,
    /// NetworkTopology: 1). Ou seja: curar/restaurar o PRÓPRIO jogador chamando
    /// ModifyStat direto é o caminho correto e sincroniza para todos via
    /// NetworkList; não é preciso (nem permitido) configurar servidor/Rpc novo.
    /// Limitações honestas desse modelo: (a) só dá para alterar os próprios
    /// stats — curar outro jogador é impossível sem editar o template, pois a
    /// chamada num objeto alheio é um no-op silencioso; por isso os métodos de
    /// uso abaixo conferem IsSpawned/IsOwner ANTES de consumir o item, para
    /// nunca gastar kit/energético numa chamada que seria ignorada;
    /// (b) o cliente é confiável (pode forjar valores) — é o desenho do
    /// template, igual ao consumo de stamina de pulo/corrida e à regeneração,
    /// que também rodam só no dono; (c) as quantidades dos itens são locais
    /// do HUD (o template não tem inventário consumível em rede).
    ///
    /// VALORES REAIS (Assets/Core/Data/PlayerStats.asset → HealthStat.asset /
    /// StaminaStat.asset; o prefab Shooter usa o mesmo PlayerStats e o
    /// Platformer reusa os mesmos Health/Stamina): vida 0–100 (inicial 100,
    /// regen 5/s após 3s), stamina 0–100 (inicial 100, regen 20/s após 1s).
    /// Logo +50 = metade da barra nos dois casos — proporcional e mantido.
    /// - Granada (slot 2, qtd inicial 1): tocar só seleciona (borda amarela fina,
    ///   HudInputBridge.SelectedSlot = 2, evento ItemSlotTapped). O lançamento é
    ///   mecânica futura (não existe granada no template) — nenhum item é
    ///   consumido aqui. A seleção é real e consistente: enquanto o slot
    ///   selecionado NÃO é a arma, o tiro touch é bloqueado (FireHeld é zerado
    ///   aqui a cada frame e na troca de slot; o ActionButton da Frente 5
    ///   detecta o reset externo e solta o botão, exigindo re-pressionar depois
    ///   de reselecionar a arma — semântica já prevista lá). Limite honesto: o
    ///   tiro de DISPOSITIVO (mouse/teclado, m_DeviceFire) e uma eventual
    ///   corrida de um frame entre o PointerDown do atirar e este Update só são
    ///   fechados com patch da Frente 8 no CoreInputHandler.RaiseMergedFire
    ///   (gate por HudInputBridge.SelectedSlot == 3) — fora desta pasta,
    ///   reportado na entrega da fase 2.
    /// - Arma (slot LÓGICO 3, sem slot visual na fase 3): o antigo SlotArma
    ///   saiu do inventário rápido — a fileira de armas no topo direito
    ///   (WeaponHud/FileiraArmas) assumiu troca/seleção, e o medidor mostra
    ///   ícone/munição reais. SelectedSlot = 3 continua sendo o "modo arma"
    ///   (padrão; mira/tiro liberados): tocar num slot da fileira ou no
    ///   medidor reseleciona esse modo (WeaponHudUpdater). Nenhum slot visual
    ///   fica com borda amarela nesse modo. As quantidades continuam
    ///   acessíveis via <see cref="GetQuantity"/> (ex.: mochila da Frente 5).
    ///
    /// Todo toque atualiza HudInputBridge.SelectedSlot, desenha a borda amarela fina
    /// no slot selecionado (sem brilho) e dispara HudInputBridge.RaiseItemSlotTapped.
    /// </summary>
    public sealed class HealthInventoryUpdater : MonoBehaviour
    {
        /// <summary>
        /// Vida restaurada por kit médico: 50 = 50% do máximo real (100,
        /// HealthStat.asset). Equivale a 10s da regeneração passiva (5/s),
        /// mas instantâneo e sem esperar o delay de 3s.
        /// </summary>
        public const float MedkitHealAmount = 50f;

        /// <summary>
        /// Stamina restaurada por energético: 50 = 50% do máximo real (100,
        /// StaminaStat.asset). A regeneração passiva é rápida (20/s após 1s),
        /// então o ganho é o uso instantâneo no meio da corrida/pulo.
        /// </summary>
        public const float EnergyStaminaAmount = 50f;

        public const int SlotMedkit = 0;
        public const int SlotEnergy = 1;
        public const int SlotGrenade = 2;
        /// <summary>Modo arma (lógico, sem slot visual na fase 3 — ver doc da classe).</summary>
        public const int SlotWeapon = 3;
        /// <summary>
        /// Sentinela "desarmado" (mesmo valor de WeaponHudUpdater.SlotUnarmed):
        /// fora dos slots lógicos 0..3, bloqueia tiro/mira pelos gates
        /// SelectedSlot == SlotWeapon sem selecionar item nenhum. NÃO é um
        /// slot: não entra em SlotCount, quantidades nem HandleSlotTapped —
        /// mas o clamp do Init PRECISA preservá-lo (0..SlotUnarmed), senão um
        /// rebuild do HUD desarmado o convertia em SlotWeapon e reabria o
        /// gate de tiro sem arma equipada.
        /// </summary>
        public const int SlotUnarmed = 4;
        /// <summary>Slots lógicos (3 itens + modo arma); índices estáveis p/ bridge/teste.</summary>
        public const int SlotCount = 4;
        /// <summary>Slots visuais do inventário rápido (kit/energético/granada).</summary>
        public const int VisualSlotCount = 3;

        private const float PollInterval = 0.1f;

        /// <summary>
        /// Trava anti-duplicidade após consumir kit/energético: toques repetidos
        /// (bounce, dois dedos no mesmo slot, clique duplo acidental) dentro
        /// desta janela selecionam, mas NÃO consomem de novo. Curta o bastante
        /// para um segundo uso intencional logo em seguida continuar possível.
        /// </summary>
        public const float ConsumableCooldownSeconds = 0.8f;

        // Referências visuais (preenchidas pelo módulo em Init).
        private Text m_HealthText;
        private Image m_HealthFill;
        private readonly Image[] m_SlotBorders = new Image[VisualSlotCount];
        private readonly Image[] m_SlotIcons = new Image[VisualSlotCount];
        private readonly Text[] m_SlotQuantities = new Text[VisualSlotCount];

        // Estado do inventário rápido (quantidades locais do HUD; o template não
        // tem sistema de inventário de itens consumíveis para sincronizar).
        private readonly int[] m_Quantities = { 2, 3, 1, 0 };

        private float m_TargetHealthFraction = 1f;
        private float m_DisplayedHealthFraction = 1f;
        private string m_LastHealthText;
        // PERFORMANCE: poll 10×/s montava a string "HP x/y" mesmo sem
        // mudança; cache dos inteiros exibidos.
        private int m_LastHealthShown = int.MinValue;
        private int m_LastHealthMaxShown = int.MinValue;
        private int m_LastSelectionShown = int.MinValue;
        private float m_NextPoll;
        private readonly float[] m_ConsumableReadyAt = new float[SlotCount];

        /// <summary>Quantidade atual do slot (3 = arma, sem quantidade; usar a munição).</summary>
        public int GetQuantity(int slot) =>
            slot >= 0 && slot < SlotCount ? m_Quantities[slot] : 0;

        public void Init(Text healthText, Image healthFill,
            Image[] slotBorders, Image[] slotIcons, Text[] slotQuantities)
        {
            m_HealthText = healthText;
            m_HealthFill = healthFill;
            // Rebuild: textos/bordas novos precisam ser escritos de novo.
            m_LastHealthShown = int.MinValue;
            m_LastHealthMaxShown = int.MinValue;
            m_LastHealthText = null;
            m_LastSelectionShown = int.MinValue;
            for (int i = 0; i < VisualSlotCount; i++)
            {
                m_SlotBorders[i] = slotBorders[i];
                m_SlotIcons[i] = slotIcons[i];
                m_SlotQuantities[i] = slotQuantities[i];
            }

            // 0..SlotUnarmed (não SlotCount-1): preserva o sentinela
            // desarmado (4) num rebuild; clamp p/ 3 reabriria o tiro.
            HudInputBridge.SelectedSlot = Mathf.Clamp(HudInputBridge.SelectedSlot, 0, SlotUnarmed);
            RefreshSelection();
            RefreshQuantities();
            Poll();
        }

        private void Update()
        {
            // Seleção consistente: sem a arma selecionada (granada/kit/
            // energético), o botão de atirar não dispara a arma. Zerar aqui
            // faz o ActionButton soltar o hold (watchdog de reset externo da
            // Frente 5) e exige re-pressionar após reselecionar a arma.
            if (HudInputBridge.SelectedSlot != SlotWeapon && HudInputBridge.FireHeld)
                HudInputBridge.FireHeld = false;

            if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollInterval;
                Poll();
            }

            // A barra desliza suavemente até a fração real (sem efeito/brilho).
            if (m_HealthFill != null &&
                !Mathf.Approximately(m_DisplayedHealthFraction, m_TargetHealthFraction))
            {
                m_DisplayedHealthFraction = Mathf.MoveTowards(
                    m_DisplayedHealthFraction, m_TargetHealthFraction,
                    Time.unscaledDeltaTime * 2.5f);
                m_HealthFill.fillAmount = m_DisplayedHealthFraction;
            }
        }

        // ------------------------------------------------------------------ toque

        /// <summary>Chamado pelo botão de cada slot (toque funcional).</summary>
        public void HandleSlotTapped(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return;

            // Consumível: um toque seleciona E usa (com trava anti-duplicidade
            // e sem consumir com vida/stamina cheia, morto ou sem item).
            // Granada: toque só seleciona (lançamento é mecânica futura).
            // SlotWeapon (3) só chega programaticamente (fileira/medidor).
            switch (slot)
            {
                case SlotMedkit:
                    TryUseMedkit();
                    break;
                case SlotEnergy:
                    TryUseEnergyDrink();
                    break;
            }

            HudInputBridge.SelectedSlot = slot;
            if (slot != SlotWeapon)
                HudInputBridge.FireHeld = false; // trocar p/ granada/item corta o tiro na hora
            RefreshSelection();
            HudInputBridge.RaiseItemSlotTapped(slot);
            Poll(); // reflete cura/stamina/seleção imediatamente, sem esperar o próximo ciclo
        }

        /// <summary>
        /// Stats do jogador local prontos para escrita: spawnado e de nossa
        /// propriedade. ModifyStat é um no-op silencioso se !IsOwner (ver
        /// "AUTORIDADE" no topo da classe), então sem esta checagem um toque
        /// antes do spawn — ou numa eventual troca de dono — gastaria o item
        /// sem curar/restaurar nada.
        /// </summary>
        private static CoreStatsHandler WritableLocalStats()
        {
            var stats = HudLocalPlayer.Stats;
            if (stats == null || !stats.IsSpawned || !stats.IsOwner || !stats.IsAlive)
                return null;
            return stats;
        }

        private void TryUseMedkit()
        {
            if (m_Quantities[SlotMedkit] <= 0) return;
            if (Time.unscaledTime < m_ConsumableReadyAt[SlotMedkit]) return; // toque repetido

            var stats = WritableLocalStats();
            if (stats == null) return;

            HudLocalPlayer.GetHealth(out float current, out float max);
            if (max <= 0f || current >= max - 0.01f) return; // vida cheia: não consome

            float heal = Mathf.Min(MedkitHealAmount, max - current);
            stats.ModifyStat(StatKeys.Health, heal, stats.OwnerClientId, ModificationSource.Healing);

            // Só gasta o kit se a vida REAL subiu (ModifyStat pode ser no-op).
            HudLocalPlayer.GetHealth(out float after, out _);
            if (after <= current + 0.01f) return;

            m_Quantities[SlotMedkit]--;
            m_ConsumableReadyAt[SlotMedkit] = Time.unscaledTime + ConsumableCooldownSeconds;
            RefreshQuantities();
        }

        private void TryUseEnergyDrink()
        {
            if (m_Quantities[SlotEnergy] <= 0) return;
            if (Time.unscaledTime < m_ConsumableReadyAt[SlotEnergy]) return; // toque repetido

            var stats = WritableLocalStats();
            if (stats == null) return;

            float current = stats.GetCurrentValue(StatKeys.Stamina);
            float max = stats.GetMaxValue(StatKeys.Stamina);
            if (max <= 0f || current >= max - 0.01f) return; // stamina cheia: não consome

            float restore = Mathf.Min(EnergyStaminaAmount, max - current);
            stats.ModifyStat(StatKeys.Stamina, restore, stats.OwnerClientId, ModificationSource.Direct);

            // Só gasta o energético se a stamina REAL subiu (idem kit médico).
            if (stats.GetCurrentValue(StatKeys.Stamina) <= current + 0.01f) return;

            m_Quantities[SlotEnergy]--;
            m_ConsumableReadyAt[SlotEnergy] = Time.unscaledTime + ConsumableCooldownSeconds;
            RefreshQuantities();
        }

        // ------------------------------------------------------------------ leitura dos sistemas reais

        private void Poll()
        {
            RefreshHealth();

            // Se outra frente/integração mudar a seleção, a borda acompanha.
            RefreshSelection();
        }

        private void RefreshHealth()
        {
            if (m_HealthText == null || m_HealthFill == null) return;

            HudLocalPlayer.GetHealth(out float current, out float max);
            if (max <= 0f) return; // jogador ainda não spawnou: mantém o último valor

            current = Mathf.Clamp(current, 0f, max);
            m_TargetHealthFraction = current / max;
            if (m_LastHealthText == null)
            {
                // Primeira leitura válida: barra já nasce na vida real, sem
                // deslizar desde o 100% inicial do placeholder.
                m_DisplayedHealthFraction = m_TargetHealthFraction;
                m_HealthFill.fillAmount = m_DisplayedHealthFraction;
            }

            int shown = Mathf.CeilToInt(current);
            int shownMax = Mathf.RoundToInt(max);
            if (shown != m_LastHealthShown || shownMax != m_LastHealthMaxShown)
            {
                m_LastHealthShown = shown;
                m_LastHealthMaxShown = shownMax;
                string text = $"HP {shown}/{shownMax}";
                m_LastHealthText = text;
                m_HealthText.text = text;
            }

            // Verde vida alta, amarelo intermediária, vermelho baixa.
            m_HealthFill.color = m_TargetHealthFraction > 0.5f
                ? HudTheme.Green
                : m_TargetHealthFraction > 0.25f
                    ? HudTheme.Yellow
                    : HudTheme.Red;
        }

        // ------------------------------------------------------------------ visual dos slots

        private void RefreshSelection()
        {
            // Só exibição (não grava no bridge): 3 (arma) e 4 (desarmado)
            // não destacam slot visual nenhum; itens 0..2 inalterados.
            int selected = Mathf.Clamp(HudInputBridge.SelectedSlot, 0, SlotUnarmed);
            // PERFORMANCE: chamado a cada poll (10×/s); sem mudança de
            // seleção, não reescreve sprite/cor das bordas.
            if (selected == m_LastSelectionShown) return;
            m_LastSelectionShown = selected;
            for (int i = 0; i < VisualSlotCount; i++)
            {
                var border = m_SlotBorders[i];
                if (border == null) continue;
                if (i == selected)
                {
                    // Borda amarela fina = selecionado, sem brilho.
                    border.sprite = HealthInventoryIcons.BorderSelected;
                    border.color = HudTheme.SelectedBorder;
                }
                else
                {
                    // Borda fina discreta calibrada (ver HealthInventoryModule):
                    // branco α0,08, não o α0,28 do HudTheme.Border.
                    border.sprite = HealthInventoryIcons.BorderThin;
                    border.color = HealthInventoryModule.BorderColor;
                }
            }
        }

        private void RefreshQuantities()
        {
            for (int i = 0; i < VisualSlotCount; i++)
            {
                int qty = m_Quantities[i];
                if (m_SlotQuantities[i] != null)
                {
                    m_SlotQuantities[i].text = qty.ToString();
                    m_SlotQuantities[i].color = qty > 0 ? HudTheme.TextWhite : HudTheme.TextDim;
                }
                if (m_SlotIcons[i] != null)
                {
                    // Item esgotado: ícone apagado (sem brilho), slot continua tocável.
                    var color = m_SlotIcons[i].color;
                    color.a = qty > 0 ? 1f : 0.35f;
                    m_SlotIcons[i].color = color;
                }
            }
        }
    }
}
