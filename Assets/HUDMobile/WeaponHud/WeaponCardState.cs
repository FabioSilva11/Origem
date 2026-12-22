using System;
using System.Collections.Generic;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// Fase 4 (Frente 2 — lógica troca/desarmar): estado LÓGICO do card de
    /// armas (contrato do COORDENACAO4.md), sem nenhuma dependência de
    /// Unity/template — quem executa de verdade no personagem é o
    /// <see cref="WeaponHudUpdater"/>, que escuta <see cref="Changed"/>.
    ///
    /// MODELO (pedido do Fabio): o card tem 1 principal + 2 secundárias +
    /// punho. O resto das armas vive só na mochila
    /// (<see cref="StoredWeaponIndices"/>). Índices do loadout do template:
    /// 0 Rifle, 1 Pistola, 2 Escopeta, 3 Lança-granadas.
    /// Padrão: principal Rifle (0), secundárias {Escopeta (2), Pistola (1)}
    /// nessa ordem (como na referência ref-card-armas.jpg: fuzil grande,
    /// embaixo escopeta, pistola e punho); a Lança-granadas (3) começa
    /// guardada na mochila.
    ///
    /// SEMÂNTICA DAS AÇÕES:
    /// - <see cref="SelectSecondary"/>: a secundária TOMA o lugar da
    ///   principal e a principal vai para o slot dela (troca de posições de
    ///   verdade) e o personagem fica armado com a nova principal.
    /// - <see cref="SelectFist"/>: desarma (só mãos). As posições do card
    ///   não mudam — a principal continua sendo a principal, só não está
    ///   equipada.
    /// - <see cref="SelectPrincipal"/>: (re)arma com a principal.
    /// - <see cref="EquipFromBackpack"/>: arma guardada entra no slot do
    ///   card indicado (0 principal, 1/2 secundárias) e a arma deslocada
    ///   vai para a mochila. Entrar como principal também (re)arma; entrar
    ///   como secundária não muda o estado armado/desarmado. Se a arma já
    ///   estiver no card, vira a troca equivalente (ex.: secundária para o
    ///   slot 0 = <see cref="SelectSecondary"/>; principal para slot 1/2 =
    ///   troca com aquela secundária e arma com a nova principal).
    ///
    /// <see cref="Changed"/> dispara em toda ação válida, mesmo quando ela
    /// só reafirma o estado (ex.: tocar na principal já armada) — é o sinal
    /// para o updater reselecionar o modo arma e para o visual redesenhar.
    /// Ação inválida (slot/índice fora do intervalo) é ignorada em
    /// silêncio, sem evento. Só deve ser chamado da thread principal.
    /// </summary>
    public static class WeaponCardState
    {
        /// <summary>Armas do loadout do template (0..3).</summary>
        public const int WeaponCount = 4;

        /// <summary>Slot da principal no card (targetSlot do EquipFromBackpack).</summary>
        public const int SlotPrincipal = 0;
        /// <summary>Primeira secundária (targetSlot 1).</summary>
        public const int SlotSecondary0 = 1;
        /// <summary>Segunda secundária (targetSlot 2).</summary>
        public const int SlotSecondary1 = 2;

        private static int s_PrincipalIndex = 0;                 // Rifle
        private static readonly int[] s_SecondaryIndices = { 2, 1 }; // Escopeta, Pistola
        private static bool s_IsArmed = true;

        /// <summary>Dispara após qualquer ação válida do card (ver doc da classe).</summary>
        public static event Action Changed;

        /// <summary>Índice da arma principal no loadout (padrão 0 = Rifle).</summary>
        public static int PrincipalIndex => s_PrincipalIndex;

        /// <summary>
        /// Índices das 2 secundárias, na ordem dos slots de baixo do card
        /// (padrão {2 Escopeta, 1 Pistola}). Cópia defensiva: mexer no
        /// array devolvido não altera o estado.
        /// </summary>
        public static int[] SecondaryIndices =>
            (int[])s_SecondaryIndices.Clone();

        /// <summary>Secundária do slot 0/1 (atalho sem alocar cópia).</summary>
        public static int GetSecondary(int slot) =>
            slot >= 0 && slot < s_SecondaryIndices.Length
                ? s_SecondaryIndices[slot]
                : -1;

        /// <summary>false = punho selecionado, personagem desarmado.</summary>
        public static bool IsArmed => s_IsArmed;

        /// <summary>
        /// Armas fora do card (só mochila), em ordem crescente de índice.
        /// No padrão: {3} (Lança-granadas).
        /// </summary>
        public static int[] StoredWeaponIndices
        {
            get
            {
                var stored = new List<int>(WeaponCount);
                for (int i = 0; i < WeaponCount; i++)
                    if (SlotOf(i) < 0) stored.Add(i);
                return stored.ToArray();
            }
        }

        /// <summary>
        /// Slot do card onde a arma está: 0 principal, 1/2 secundárias,
        /// -1 guardada na mochila (ou índice inválido).
        /// </summary>
        public static int SlotOf(int weaponIndex)
        {
            if (weaponIndex == s_PrincipalIndex) return SlotPrincipal;
            for (int i = 0; i < s_SecondaryIndices.Length; i++)
                if (s_SecondaryIndices[i] == weaponIndex) return i + 1;
            return -1;
        }

        /// <summary>true se a arma está no card (principal ou secundária).</summary>
        public static bool IsInCard(int weaponIndex) => SlotOf(weaponIndex) >= 0;

        /// <summary>
        /// Tocar numa secundária (slot 0/1): ela vira a principal, a antiga
        /// principal ocupa o slot dela, e o personagem (re)arma com a nova
        /// principal.
        /// </summary>
        public static void SelectSecondary(int slot)
        {
            if (slot < 0 || slot >= s_SecondaryIndices.Length) return;
            int oldPrincipal = s_PrincipalIndex;
            s_PrincipalIndex = s_SecondaryIndices[slot];
            s_SecondaryIndices[slot] = oldPrincipal;
            s_IsArmed = true;
            Changed?.Invoke();
        }

        /// <summary>Tocar no punho: desarma (posições do card intactas).</summary>
        public static void SelectFist()
        {
            s_IsArmed = false;
            Changed?.Invoke();
        }

        /// <summary>Tocar na principal: (re)arma com ela.</summary>
        public static void SelectPrincipal()
        {
            s_IsArmed = true;
            Changed?.Invoke();
        }

        /// <summary>
        /// Equipar arma da mochila para um slot do card (0 principal,
        /// 1/2 secundárias); a arma deslocada vai para a mochila. Ver a
        /// semântica completa na doc da classe.
        /// </summary>
        public static void EquipFromBackpack(int weaponIndex, int targetSlot)
        {
            if (weaponIndex < 0 || weaponIndex >= WeaponCount) return;
            if (targetSlot < SlotPrincipal || targetSlot > SlotSecondary1) return;

            int currentSlot = SlotOf(weaponIndex);
            if (currentSlot == targetSlot)
            {
                // Já está nesse slot: tocar de novo só (re)arma se for a
                // principal; secundária no lugar não muda nada além do
                // sinal de reafirmação.
                if (targetSlot == SlotPrincipal) s_IsArmed = true;
                Changed?.Invoke();
                return;
            }

            if (currentSlot == SlotPrincipal)
            {
                // Principal indo para um slot de secundária: troca com ela
                // e arma com a nova principal (nada vai para a mochila).
                int secondary = targetSlot - 1;
                s_PrincipalIndex = s_SecondaryIndices[secondary];
                s_SecondaryIndices[secondary] = weaponIndex;
                s_IsArmed = true;
            }
            else if (currentSlot > SlotPrincipal && targetSlot == SlotPrincipal)
            {
                // Secundária promovida a principal: troca de posições.
                int secondary = currentSlot - 1;
                s_SecondaryIndices[secondary] = s_PrincipalIndex;
                s_PrincipalIndex = weaponIndex;
                s_IsArmed = true;
            }
            else if (currentSlot > SlotPrincipal)
            {
                // Secundária trocando de slot com a outra secundária.
                int from = currentSlot - 1;
                int to = targetSlot - 1;
                int displaced = s_SecondaryIndices[to];
                s_SecondaryIndices[to] = weaponIndex;
                s_SecondaryIndices[from] = displaced;
            }
            else
            {
                // Guardada na mochila entrando no card: a deslocada sai do
                // card (volta a aparecer em StoredWeaponIndices).
                if (targetSlot == SlotPrincipal)
                {
                    s_PrincipalIndex = weaponIndex;
                    s_IsArmed = true;
                }
                else
                {
                    s_SecondaryIndices[targetSlot - 1] = weaponIndex;
                }
            }
            Changed?.Invoke();
        }

        /// <summary>
        /// Volta ao padrão (principal Rifle, secundárias Escopeta/Pistola,
        /// armado). Para nova sessão/captura; dispara <see cref="Changed"/>.
        /// </summary>
        public static void ResetToDefault()
        {
            s_PrincipalIndex = 0;
            s_SecondaryIndices[0] = 2;
            s_SecondaryIndices[1] = 1;
            s_IsArmed = true;
            Changed?.Invoke();
        }
    }
}
