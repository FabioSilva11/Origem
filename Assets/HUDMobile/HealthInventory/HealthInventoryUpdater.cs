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
    /// - Vida: CoreStatsHandler / StatKeys.Health via HudLocalPlayer.Stats,
    ///   conferida em LateUpdate a cada frame (leitura O(1): resolve cacheado
    ///   + varredura dos 2 stats, sem alocação — inclusive o texto, cacheado
    ///   por máximo) e escrita na UI SÓ quando o valor muda — dano/cura de
    ///   qualquer Update aparece no mesmo frame, sem deslize da barra, e sem
    ///   reescrever texto/cor/fill à toa; texto "HP atual/máx" REAL (100/100 no template,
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
    ///
    /// MORTE/RESPAWN/SESSÃO (sem fantasma): a época HudLocalPlayer.Generation
    /// é conferida no LateUpdate e em cada toque; trocou, o cooldown dos
    /// consumíveis da vida anterior é esquecido e HP/borda/quantidades são
    /// reescritos mesmo com valores iguais (quantidades e seleção NÃO
    /// resetam aqui — ver m_PlayerGeneration). Sem jogador/stat válido o
    /// HP mostra "HP --/--" com barra vazia, escrito uma única vez, em vez
    /// de manter o valor da vida anterior; item/granada não seleciona nem
    /// consome morto/sem jogador (SlotWeapon continua liberado p/ reset).
    /// Valores NaN/infinitos de stat nunca envenenam a UI nem o ModifyStat.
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

        // Quantidades exibidas são pequenas (0..3): strings prontas evitam
        // alocação do ToString() a cada consumo/rebuild.
        private static readonly string[] SmallQuantityTexts =
            { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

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

        // Cache do último valor REAL lido/exibido: frame sem mudança de
        // vida sai antes de qualquer escrita de UI ou montagem de string.
        // NaN = nada exibido ainda (comparação com NaN é sempre falsa,
        // então a primeira leitura válida sempre escreve).
        private float m_LastHealthCurrent = float.NaN;
        private float m_LastHealthMax = float.NaN;
        private int m_LastHealthShown = int.MinValue;
        private int m_LastHealthMaxShown = int.MinValue;
        private int m_LastHealthBand = -1; // 0 verde, 1 amarelo, 2 vermelho
        private int m_LastSelectionShown = int.MinValue;
        private readonly int[] m_LastQuantityShown =
            { int.MinValue, int.MinValue, int.MinValue };
        // double (unscaledTimeAsDouble): em sessão longa o float
        // unscaledTime perde precisão e a janela de 0,8s vira fantasma
        // (expira tarde/nunca). Comparação de double não aloca.
        private readonly double[] m_ConsumableReadyAt = new double[SlotCount];

        // Época do jogador local (HudLocalPlayer.Generation): avança em
        // morte, respawn, despawn e troca de identidade/sessão — inclusive
        // morte+respawn inteiros entre dois frames, que o valor de HP
        // sozinho não enxerga (100 -> 0 -> 100 lê "sem mudança").
        // Divergiu: cooldown da vida anterior é esquecido (senão o 1º
        // toque pós-respawn era engolido por uma trava invisível) e os
        // caches de exibição são invalidados p/ HP/borda/quantidades
        // serem reescritos na vida nova mesmo com valores iguais.
        // Quantidades e SelectedSlot NÃO são resetados aqui: item gasto
        // continua gasto (refill é decisão de gameplay) e a seleção
        // morte/respawn é dona de DeathHud/WeaponHud (sentinela punho).
        private bool m_HasPlayerGeneration;
        private int m_PlayerGeneration;

        // "Sem jogador/stat" já exibido: sem esta trava, o caminho
        // desconhecido reescreveria texto/fill todo frame (dirty de
        // canvas estacionário); com ela, escreve uma vez e cala.
        private bool m_HealthUnknownShown;
        private const string HealthUnknownText = "HP --/--";

        // Cache "HP n/máx" por máximo exibido: montado uma vez quando o
        // máximo muda (101 strings p/ o máximo real 100) e reusado para
        // sempre — nem a regeneração (texto muda ~5x/s) aloca string.
        // Máximo absurdo (> 10000) cai na interpolação, sem cache gigante.
        private string[] m_HealthTexts;
        private int m_HealthTextsMax = -1;

        /// <summary>Quantidade atual do slot (3 = arma, sem quantidade; usar a munição).</summary>
        public int GetQuantity(int slot) =>
            slot >= 0 && slot < SlotCount ? m_Quantities[slot] : 0;

        public void Init(Text healthText, Image healthFill,
            Image[] slotBorders, Image[] slotIcons, Text[] slotQuantities)
        {
            m_HealthText = healthText;
            m_HealthFill = healthFill;
            // Rebuild: textos/bordas novos precisam ser escritos de novo.
            m_LastHealthCurrent = float.NaN;
            m_LastHealthMax = float.NaN;
            m_LastHealthShown = int.MinValue;
            m_LastHealthMaxShown = int.MinValue;
            m_LastHealthBand = -1;
            m_LastSelectionShown = int.MinValue;
            m_HealthUnknownShown = false;
            // Generation de propósito NÃO é carimbada aqui: se o respawn
            // caiu entre o último frame e este Init, o próximo
            // SyncPlayerGeneration ainda enxerga a troca e limpa o
            // cooldown da vida anterior em vez de adotá-lo como atual.
            for (int i = 0; i < VisualSlotCount; i++)
            {
                m_LastQuantityShown[i] = int.MinValue;
                // Array curto/null vira slot sem visual (refresh já trata
                // null), não exceção que derruba o Build do HUD inteiro.
                m_SlotBorders[i] = slotBorders != null && i < slotBorders.Length
                    ? slotBorders[i] : null;
                m_SlotIcons[i] = slotIcons != null && i < slotIcons.Length
                    ? slotIcons[i] : null;
                m_SlotQuantities[i] = slotQuantities != null && i < slotQuantities.Length
                    ? slotQuantities[i] : null;
            }

            // 0..SlotUnarmed (não SlotCount-1): preserva o sentinela
            // desarmado (4) num rebuild; clamp p/ 3 reabriria o tiro.
            HudInputBridge.SelectedSlot = Mathf.Clamp(HudInputBridge.SelectedSlot, 0, SlotUnarmed);
            RefreshSelection();
            RefreshQuantities();
            RefreshHealth();
        }

        private void Update()
        {
            // Seleção consistente: sem a arma selecionada (granada/kit/
            // energético), o botão de atirar não dispara a arma. Zerar aqui
            // faz o ActionButton soltar o hold (watchdog de reset externo da
            // Frente 5) e exige re-pressionar após reselecionar a arma.
            // Frente SOCO: o sentinela desarmado (SlotUnarmed) é exceção —
            // lá o botão de ação é o soco (um por toque, borda no
            // CoreInputHandler.RaiseMergedFire) e segurar/arrastar tem que
            // continuar girando a câmera como no tiro; zerar aqui matava o
            // hold (e, conforme a ordem dos Updates, a própria borda do
            // soco) no frame seguinte ao toque.
            if (HudInputBridge.SelectedSlot != SlotWeapon
                && HudInputBridge.SelectedSlot != SlotUnarmed
                && HudInputBridge.FireHeld)
                HudInputBridge.FireHeld = false;
        }

        private void LateUpdate()
        {
            // HP sem atraso: LateUpdate roda depois de TODOS os Update do
            // frame (dano, cura, regeneração, troca de seleção feitos por
            // qualquer sistema) e antes do render — a mudança real aparece
            // NESTE frame, não no seguinte, seja qual for a ordem dos
            // Updates. As leituras são O(1) e sem alocação (Stats cacheado,
            // GetMax/GetCurrentValue varrem ≤2 stats) e cada Refresh sai
            // cedo sem tocar na UI quando nada mudou: frame parado custa
            // só comparar floats/ints. Sem deslize: a regeneração já move
            // o valor real suavemente.
            SyncPlayerGeneration();
            RefreshHealth();
            RefreshSelection();
        }

        // Borda morte/respawn/sessão (ver m_PlayerGeneration). Leitura da
        // Generation resolve o jogador local em O(1) sem alocação; sem
        // troca, custa uma comparação de int por frame/toque.
        private void SyncPlayerGeneration()
        {
            int generation = HudLocalPlayer.Generation;
            if (m_HasPlayerGeneration && generation == m_PlayerGeneration)
                return;
            m_HasPlayerGeneration = true;
            m_PlayerGeneration = generation;

            for (int i = 0; i < SlotCount; i++)
                m_ConsumableReadyAt[i] = 0d;
            m_LastHealthCurrent = float.NaN;
            m_LastHealthMax = float.NaN;
            m_LastHealthShown = int.MinValue;
            m_LastHealthMaxShown = int.MinValue;
            m_LastHealthBand = -1;
            m_HealthUnknownShown = false;
            m_LastSelectionShown = int.MinValue;
            for (int i = 0; i < VisualSlotCount; i++)
                m_LastQuantityShown[i] = int.MinValue;
            RefreshQuantities();
        }

        // ------------------------------------------------------------------ toque

        /// <summary>Chamado pelo botão de cada slot (toque funcional).</summary>
        public void HandleSlotTapped(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return;

            // Respawn pode ter caído depois do último LateUpdate: sem
            // sincronizar aqui, este toque ainda obedecia ao cooldown
            // (e aos caches) da vida anterior.
            SyncPlayerGeneration();

            // Segunda linha da guarda do QuickSlotTap.CanUseNow: item/
            // granada não seleciona nem consome morto/sem jogador (a
            // seleção fantasma atravessaria o respawn bloqueando o
            // tiro). SlotWeapon fica liberado: é o caminho de reset
            // p/ o modo arma, inclusive fora de partida.
            if (slot != SlotWeapon && HudLocalPlayer.IsDeadOrAbsent)
                return;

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
            // Quantidade já foi escrita no consumo (RefreshQuantity); aqui
            // a vida reflete a cura neste mesmo toque, sem esperar frame.
            RefreshHealth();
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
            if (Time.unscaledTimeAsDouble < m_ConsumableReadyAt[SlotMedkit]) return; // toque repetido

            var stats = WritableLocalStats();
            if (stats == null) return;

            // Máx primeiro (como RefreshHealth): sem definição de vida não
            // chama GetCurrentValue, que logaria warning.
            float max = stats.GetMaxValue(StatKeys.Health);
            // !(max > 0) barra 0/negativo/NaN; infinito idem. Sem isto,
            // current NaN passava nas comparações e heal NaN envenenava
            // o stat via ModifyStat.
            if (!(max > 0f) || float.IsInfinity(max)) return;
            float rawCurrent = stats.GetCurrentValue(StatKeys.Health);
            if (float.IsNaN(rawCurrent)) return;
            float current = Mathf.Clamp(rawCurrent, 0f, max);
            if (current >= max - 0.01f) return; // vida cheia: não consome

            // Arma a trava ANTES do ModifyStat: ele dispara OnListChanged/
            // evento de stat de forma síncrona, e um ouvinte reentrante
            // tocando o slot de novo veria quantidade/cooldown antigos e
            // consumiria em duplicidade. Se o uso não confirmar, desfaz.
            double previousReadyAt = m_ConsumableReadyAt[SlotMedkit];
            m_ConsumableReadyAt[SlotMedkit] = Time.unscaledTimeAsDouble + ConsumableCooldownSeconds;

            float heal = Mathf.Min(MedkitHealAmount, max - current);
            stats.ModifyStat(StatKeys.Health, heal, stats.OwnerClientId, ModificationSource.Healing);

            // Só gasta o kit se a vida REAL subiu (ModifyStat pode ser no-op).
            if (!(stats.GetCurrentValue(StatKeys.Health) > current + 0.01f))
            {
                m_ConsumableReadyAt[SlotMedkit] = previousReadyAt;
                return;
            }

            m_Quantities[SlotMedkit]--;
            RefreshQuantity(SlotMedkit); // quantidade cai neste toque, sem poll
        }

        private void TryUseEnergyDrink()
        {
            if (m_Quantities[SlotEnergy] <= 0) return;
            if (Time.unscaledTimeAsDouble < m_ConsumableReadyAt[SlotEnergy]) return; // toque repetido

            var stats = WritableLocalStats();
            if (stats == null) return;

            float max = stats.GetMaxValue(StatKeys.Stamina);
            if (!(max > 0f) || float.IsInfinity(max)) return; // idem kit: NaN não envenena
            // Clamp antes da conta: +50 nunca passa do máximo (ex.: 80/100
            // restaura 20, não 50) — ModifyStat também clampa, mas o valor
            // pedido já nasce certo. Stamina cheia: não consome.
            float rawCurrent = stats.GetCurrentValue(StatKeys.Stamina);
            if (float.IsNaN(rawCurrent)) return;
            float current = Mathf.Clamp(rawCurrent, 0f, max);
            if (current >= max - 0.01f) return;

            // Trava armada antes do ModifyStat (anti-reentrância, idem kit
            // médico); toque repetido/dois dedos na janela de 0,8s
            // selecionam, mas não consomem. Uso não confirmado desfaz.
            double previousReadyAt = m_ConsumableReadyAt[SlotEnergy];
            m_ConsumableReadyAt[SlotEnergy] = Time.unscaledTimeAsDouble + ConsumableCooldownSeconds;

            float restore = Mathf.Min(EnergyStaminaAmount, max - current);
            stats.ModifyStat(StatKeys.Stamina, restore, stats.OwnerClientId, ModificationSource.Direct);

            // Só gasta o energético se a stamina REAL subiu (idem kit médico).
            if (!(stats.GetCurrentValue(StatKeys.Stamina) > current + 0.01f))
            {
                m_ConsumableReadyAt[SlotEnergy] = previousReadyAt;
                return;
            }

            m_Quantities[SlotEnergy]--;
            RefreshQuantity(SlotEnergy); // quantidade cai neste toque, sem poll
        }

        // ------------------------------------------------------------------ leitura dos sistemas reais

        private void RefreshHealth()
        {
            if (m_HealthText == null || m_HealthFill == null) return;

            // Sem jogador spawnado (menu/despawn/desconexão): NÃO mantém
            // o último HP — barra da vida anterior em menu/respawn é
            // fantasma. Mostra desconhecido uma vez (ver
            // ShowHealthUnknown) e o spawn aparece sem atraso: a
            // checagem é só leitura de campo cacheado, sem warning.
            var stats = HudLocalPlayer.Stats;
            if (stats == null || !stats.IsSpawned)
            {
                ShowHealthUnknown();
                return;
            }

            // Máx primeiro: sem definição de vida nem chama
            // GetCurrentValue, que logaria warning a cada frame.
            // !(max > 0) barra 0/negativo/NaN (max NaN passava no
            // <= 0 e envenenava fill/texto todo frame); infinito idem.
            float max = stats.GetMaxValue(StatKeys.Health);
            if (!(max > 0f) || float.IsInfinity(max))
            {
                ShowHealthUnknown();
                return;
            }

            float rawCurrent = stats.GetCurrentValue(StatKeys.Health);
            // NaN lê como 0 (mesma regra de HudLocalPlayer.GetHealth):
            // sem isto, current NaN nunca igualava o cache e fill/
            // texto/cor eram reescritos todo frame no regime parado.
            if (float.IsNaN(rawCurrent)) rawCurrent = 0f;
            float current = Mathf.Clamp(rawCurrent, 0f, max);
            m_HealthUnknownShown = false;

            // Frame parado (sem dano/cura/regen): nada de UI, string ou cor.
            if (current == m_LastHealthCurrent && max == m_LastHealthMax) return;
            m_LastHealthCurrent = current;
            m_LastHealthMax = max;

            // Barra direta no valor real, neste frame — sem deslize/atraso.
            // Na regeneração o próprio valor real sobe suave (5/s).
            float fraction = current / max;
            m_HealthFill.fillAmount = fraction;

            int shown = Mathf.CeilToInt(current);
            int shownMax = Mathf.RoundToInt(max);
            if (shown != m_LastHealthShown || shownMax != m_LastHealthMaxShown)
            {
                m_LastHealthShown = shown;
                m_LastHealthMaxShown = shownMax;
                // Mesmo objeto string (cache) não reatribui: Text.text
                // suja o canvas mesmo com valor idêntico (ex.: shown
                // 101 clampado p/ o texto de 100 já exibido).
                string text = HealthText(shown, shownMax);
                if (!ReferenceEquals(m_HealthText.text, text))
                    m_HealthText.text = text;
            }

            // Verde vida alta, amarelo intermediária, vermelho baixa —
            // cor só é reescrita quando a faixa muda.
            int band = fraction > 0.5f ? 0 : fraction > 0.25f ? 1 : 2;
            if (band != m_LastHealthBand)
            {
                m_LastHealthBand = band;
                m_HealthFill.color = band == 0
                    ? HudTheme.Green
                    : band == 1 ? HudTheme.Yellow : HudTheme.Red;
            }
        }

        // Sem jogador/stat válido: barra vazia + "HP --/--", escrito UMA
        // vez (trava m_HealthUnknownShown) — nada de HP fantasma da vida
        // anterior nem de escrita de UI todo frame no menu. Invalida os
        // caches p/ o próximo valor válido reescrever tudo, mesmo que
        // seja igual ao de antes do despawn.
        private void ShowHealthUnknown()
        {
            if (m_HealthUnknownShown) return;
            m_HealthUnknownShown = true;
            m_LastHealthCurrent = float.NaN;
            m_LastHealthMax = float.NaN;
            m_LastHealthShown = int.MinValue;
            m_LastHealthMaxShown = int.MinValue;
            m_LastHealthBand = -1;
            m_HealthFill.fillAmount = 0f;
            if (!ReferenceEquals(m_HealthText.text, HealthUnknownText))
                m_HealthText.text = HealthUnknownText;
        }

        /// <summary>"HP n/máx" sem alocação no regime estacionário (ver cache).</summary>
        private string HealthText(int shown, int shownMax)
        {
            if (shownMax < 0 || shownMax > 10000)
                return $"HP {shown}/{shownMax}";
            if (m_HealthTextsMax != shownMax)
            {
                m_HealthTextsMax = shownMax;
                m_HealthTexts = new string[shownMax + 1];
                for (int i = 0; i <= shownMax; i++)
                    m_HealthTexts[i] = $"HP {i}/{shownMax}";
            }
            // shown vem de current clampado em [0, max]; o clamp aqui só
            // cobre arredondamento (max 100,4 → shownMax 100, shown 101).
            return m_HealthTexts[Mathf.Clamp(shown, 0, shownMax)];
        }

        // ------------------------------------------------------------------ visual dos slots

        private void RefreshSelection()
        {
            // Só exibição (não grava no bridge): 3 (arma) e 4 (desarmado)
            // não destacam slot visual nenhum; itens 0..2 inalterados.
            int selected = Mathf.Clamp(HudInputBridge.SelectedSlot, 0, SlotUnarmed);
            // PERFORMANCE: chamado todo frame; sem mudança de seleção
            // (comparação de int), não reescreve sprite/cor das bordas.
            // Se outra frente mudar a seleção, a borda acompanha no frame.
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
                RefreshQuantity(i);
        }

        /// <summary>
        /// Escreve a quantidade de UM slot, só se mudou desde a última
        /// escrita (quantidades só mudam aqui, no consumo — não há poll
        /// de quantidade; o decremento confirmado aparece no mesmo toque).
        /// </summary>
        private void RefreshQuantity(int slot)
        {
            if (slot < 0 || slot >= VisualSlotCount) return;
            int qty = m_Quantities[slot];
            if (qty == m_LastQuantityShown[slot]) return;
            m_LastQuantityShown[slot] = qty;

            if (m_SlotQuantities[slot] != null)
            {
                m_SlotQuantities[slot].text = qty >= 0 && qty < SmallQuantityTexts.Length
                    ? SmallQuantityTexts[qty]
                    : qty.ToString();
                m_SlotQuantities[slot].color =
                    qty > 0 ? HudTheme.TextWhite : HudTheme.TextDim;
            }
            if (m_SlotIcons[slot] != null)
            {
                // Item esgotado: ícone apagado (sem brilho), slot continua tocável.
                var color = m_SlotIcons[slot].color;
                color.a = qty > 0 ? 1f : 0.35f;
                m_SlotIcons[slot].color = color;
            }
        }
    }
}
