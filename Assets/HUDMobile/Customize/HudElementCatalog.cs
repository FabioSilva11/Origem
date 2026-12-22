using System.Collections.Generic;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Definição de um elemento personalizável do HUD: id estável (chave no
    /// <see cref="HudLayoutStore"/>), nome exibido na tela de personalização e
    /// como localizar o elemento na hierarquia do HUD sem editar os módulos
    /// das outras frentes (caminho relativo à raiz da área segura e, como
    /// reserva, nomes procurados em qualquer profundidade).
    /// </summary>
    public sealed class HudElementDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string[] Paths { get; }
        public string[] FallbackNames { get; }

        public HudElementDefinition(string id, string displayName,
            string[] paths, string[] fallbackNames = null)
        {
            Id = id;
            DisplayName = displayName;
            Paths = paths ?? new string[0];
            FallbackNames = fallbackNames ?? new string[0];
        }
    }

    /// <summary>
    /// Catálogo dos elementos do HUD atual que podem ser movidos,
    /// redimensionados e ter a opacidade ajustada na tela "Personalizar
    /// HUD" (Frente 7, fase 2; atualizado p/ o layout novo na fase 3,
    /// Frente 6) — todos os controles visíveis personalizáveis (auditoria
    /// 2026-12-11, pedido do Fabio: "tudo ajustável de tamanho"), com as
    /// exceções documentadas abaixo.
    ///
    /// FASE 3 (reorganização + mochila, COORDENACAO3.md): minimapa vai p/
    /// o canto superior esquerdo, contador junto/abaixo, painel do
    /// jogador + histórico abaixo deles, arma/munição + fileira de armas
    /// no canto superior direito, HP centralizado embaixo, botão da
    /// mochila (+ kit) à esquerda. Os ids são ESTÁVEIS entre fases: quem
    /// só muda de lugar mantém o id (minimap, players-remaining,
    /// player-panel, kill-feed, settings-gear, ammo-meter, health-bar
    /// etc.), então o layout salvo antigo continua valendo como OFFSET
    /// sobre a nova posição base de cada elemento (a base é capturada na
    /// descoberta, a cada sessão) e "Restaurar padrão" (offset zero,
    /// escala 1, opacidade 1) = exatamente o layout novo. Elementos
    /// NOVOS da fase 3 ganham id próprio: "weapon-row" (fileira de slots
    /// de armas) e "backpack-button" (botão que abre a mochila).
    ///
    /// Confirmado no código pousado da fase 3 (2026-12-11):
    /// "weapon-row" = WeaponHud/FileiraArmas (pivô 1,1; slots
    /// SlotArma0..3 dentro dela) e "backpack-button" =
    /// Backpack/BotaoMochila (pivô 0/0,5). "slot-weapon" SAIU do
    /// catálogo: o InventarioRapido/SlotArma não existe mais (a fileira
    /// assumiu a troca; inventário rápido ficou com 3 slots) e o layout
    /// salvo dele é apagado na construção do controlador, como o antigo
    /// "crosshair". O popup SeletorArma também foi removido pela
    /// frente 1 — não há mais exceção p/ ele.
    ///
    /// FASE 4 (correção do card de armas, COORDENACAO4.md): o card
    /// superior direito vira card grande da arma PRINCIPAL (munição +
    /// "Recarregar" + silhueta) com, embaixo, a fileira de 3 slots —
    /// SlotSecundaria0, SlotSecundaria1 e SlotPunho (desarmar). Os ids
    /// NÃO mudam: "ammo-meter" = card grande (nome exibido "Arma
    /// principal") e "weapon-row" = fileira secundárias+punho (nome
    /// exibido "Secundárias e punho"), então o layout salvo da fase 3
    /// continua valendo como offset sobre a nova base e nada precisa
    /// ser apagado (nenhum id some nesta fase). Do formato antigo somem
    /// os slots SlotArma0..3 (as 4 armas na fileira; a 4ª, lança-
    /// granadas, fica só na mochila) — eles nunca foram ids próprios,
    /// então a remoção não quebra catálogo nem layout salvo. Os slots
    /// novos também NÃO ganham id próprio, pela mesma razão da fase 3:
    /// a fileira é um seletor só (clicar numa secundária troca de
    /// lugar com a principal; o punho desarma) e slot solto editável
    /// quebraria a ordem/leitura do conjunto. Por isso
    /// "SlotSecundaria0/1" e "SlotPunho" NÃO estão nos caminhos nem nos
    /// nomes de reserva de "weapon-row" — se estivessem, a busca de
    /// reserva poderia capturar um slot sozinho no lugar da fileira.
    /// Idem "SlotArmaPrincipal"/"SlotArmaSecundaria" etc.: são slots
    /// do painel da MOCHILA (Backpack), nunca reserva do card.
    /// NOTA (2026-12-11, frente 4 personalização): os nomes novos
    /// ainda não pousaram no WeaponHud (segue MedidorMunicao +
    /// FileiraArmas/SlotArma0..3); os caminhos/reservas abaixo já
    /// cobrem as renomeações prováveis do card grande e da fileira
    /// (CardPrincipal, FileiraSecundarias, agrupamento em CardArmas)
    /// sem tirar os nomes atuais, que têm prioridade. Conferir no
    /// ciclo de integração: nome real do card grande e da fileira,
    /// pivô (1,1) mantido nos dois e filhos SlotSecundaria0/1 +
    /// SlotPunho dentro da fileira (não soltos na raiz).
    ///
    /// Pivôs do layout novo (escalar cresce a partir do pivô; o clamp do
    /// controlador usa os cantos reais do elemento, então vale p/
    /// qualquer pivô): MedidorMunicao e FileiraArmas (1,1) crescem
    /// p/ esquerda/baixo (fase 4: card grande e fileira secundárias+
    /// punho, mesmo pivô esperado — conferir quando pousar);
    /// BarraDeVida e InventarioRapido (0,5/0)
    /// crescem p/ cima a partir do centro inferior; PlayerPanel e
    /// KillFeed (0,1) crescem p/ direita/baixo a partir do canto da
    /// coluna esquerda; BotaoMochila (0/0,5) cresce p/ direita.
    ///
    /// Nomes/caminhos conferidos no código das frentes (2026-12-11):
    /// - PlayerPanelModule/PlayerPanel e .../SettingsGearButton (Frente 1/PlayerPanel)
    /// - KillFeed (KillFeed), CounterMinimap/PlayersRemainingPanel e
    ///   CounterMinimap/Minimap (CounterMinimap)
    /// - Joystick (Joystick), HealthInventory/BarraDeVida e
    ///   HealthInventory/InventarioRapido (HealthInventory; o grupo e cada
    ///   um dos 3 slots — kit/energético/granada — são controles próprios)
    /// - ActionButtons/FireButton|JumpButton|CrouchButton|SprintButton
    /// - AimButton, filho direto da raiz (botão de mira novo da Frente 4,
    ///   AimButton.ElementId = "AimButton")
    /// - WeaponHud/MedidorMunicao (frente arma, fase 2; na fase 3 sobe p/
    ///   o canto superior direito, mesmo nome/id "ammo-meter"; na fase 4
    ///   é o card grande da arma principal, com reservas p/ uma eventual
    ///   renomeação) — arrastar/redimensionar/opacidade como os demais.
    ///   O toque de recarregar dele (Button no próprio elemento) já é
    ///   desligado enquanto o editor está aberto, como o dos slots; o
    ///   mesmo vale p/ os botões da fileira (secundárias e punho — tocar
    ///   neles troca/desarma, então desligados no editor como todo
    ///   Button fora do overlay, exceto a engrenagem).
    ///
    /// Contrato p/ as frentes da fase 3 (p/ a personalização funcionar):
    /// posição/tamanho base definidos na construção (Build) e nunca
    /// reaplicados depois (a base é capturada uma vez na descoberta);
    /// sem CanvasGroup próprio na raiz do elemento personalizável (a
    /// opacidade usa um grupo nosso ali — se a frente precisar bloquear
    /// toque, use Button.interactable ou um grupo num filho); elemento
    /// transitório (painel da mochila aberta, popup) NÃO entra no
    /// catálogo — só o botão estável que o abre.
    ///
    /// Fora do catálogo, de propósito (exceções documentadas):
    /// - Mira central (Crosshair, Frente 4): FORA do sistema de
    ///   personalização por completo, sempre — inclusive na fase 4, em
    ///   que o card de armas é refeito (correção do Fabio, 2026-12-11, ao
    ///   ver as capturas fase2-25/26/27). Ela não pode ser mudada de lugar
    ///   nunca — a posição dela É o centro exato da tela, de onde sai o
    ///   raio de tiro do template — e não aparece como item modificável:
    ///   sem moldura/alça de edição, sem seleção, sem arrastar, sem
    ///   redimensionar e sem opacidade. Fica sempre no centro, com o
    ///   tamanho e a opacidade padrão do HUD. Um layout "crosshair" salvo
    ///   por uma versão anterior é apagado na construção do controlador
    ///   (ver HudCustomizeController.Init) e nunca é aplicado.
    /// - CameraTouchArea: área INVISÍVEL de arrastar a câmera (metade direita
    ///   da tela), não é um controle visível — não há o que redimensionar
    ///   nem deixar transparente, e mover/encolher quebraria o controle de
    ///   câmera. Os controles visíveis sobre ela já são todos ajustáveis.
    /// - Painel da mochila aberta (Backpack/PainelMochila, fase 3): tela
    ///   TRANSITÓRIA (nasce oculta, abre/fecha, itens arrastáveis dentro
    ///   dela) — não é um controle estável, então não entra: sem
    ///   moldura/alça, sem arrastar, sem redimensionar e sem opacidade.
    ///   Só o botão que abre a mochila ("backpack-button", estável e
    ///   visível à esquerda) é personalizável; por isso
    ///   "Mochila"/"PainelMochila" NÃO estão nos nomes de reserva dele.
    ///   (O antigo popup SeletorArma da fase 2 foi removido na fase 3;
    ///   a troca de arma é a fileira visível "weapon-row".)
    /// </summary>
    public static class HudElementCatalog
    {
        public static readonly HudElementDefinition[] All =
        {
            new HudElementDefinition("player-panel", "Painel do jogador",
                new[] { "PlayerPanelModule/PlayerPanel" },
                new[] { "PlayerPanel" }),
            new HudElementDefinition("settings-gear", "Botão de configurações",
                new[] { "PlayerPanelModule/SettingsGearButton" },
                new[] { "SettingsGearButton" }),
            new HudElementDefinition("kill-feed", "Histórico de eliminações",
                new[] { "KillFeed" }),
            new HudElementDefinition("players-remaining", "Jogadores restantes",
                new[] { "CounterMinimap/PlayersRemainingPanel" },
                new[] { "PlayersRemainingPanel" }),
            new HudElementDefinition("minimap", "Minimapa",
                new[] { "CounterMinimap/Minimap" },
                new[] { "Minimap" }),
            new HudElementDefinition("joystick", "Joystick",
                new[] { "Joystick" }),
            // HP: na fase 3 centralizado embaixo (barra fina "HP atual/máx"),
            // mesmo elemento/id; reservas cobrem uma eventual renomeação
            // p/ BarraHP/HpBar pela frente 1.
            new HudElementDefinition("health-bar", "Barra de vida",
                new[] { "HealthInventory/BarraDeVida", "HealthInventory/BarraHP" },
                new[] { "BarraDeVida", "BarraHP", "HpBar", "HealthBar" }),
            new HudElementDefinition("quick-inventory", "Itens rápidos",
                new[] { "HealthInventory/InventarioRapido" },
                new[] { "InventarioRapido" }),
            // Cada slot também é um controle próprio (nomes estáveis da
            // frente de inventário): a alça do grupo fica atrás e as dos
            // slots por cima, então arrastar um slot move só ele e arrastar
            // as bordas/vãos do grupo move o inventário inteiro.
            // Kit médico: na fase 3 pode virar botão próprio à esquerda
            // (junto ao botão da mochila) em vez de slot do inventário
            // rápido — as reservas BotaoKitMedico/MedkitButton cobrem
            // isso; se slot E botão existirem, o caminho do slot vence e
            // o botão entra como id novo no ciclo seguinte.
            new HudElementDefinition("slot-medkit", "Kit médico",
                new[] { "HealthInventory/InventarioRapido/SlotKitMedico" },
                new[] { "SlotKitMedico", "BotaoKitMedico", "MedkitButton" }),
            new HudElementDefinition("slot-energy", "Energético",
                new[] { "HealthInventory/InventarioRapido/SlotEnergetico" },
                new[] { "SlotEnergetico" }),
            new HudElementDefinition("slot-grenade", "Granada",
                new[] { "HealthInventory/InventarioRapido/SlotGranada" },
                new[] { "SlotGranada" }),
            // (Sem "slot-weapon": o SlotArma do inventário rápido saiu na
            // fase 3 — a fileira de armas assumiu a troca. Layout salvo
            // dele é apagado na construção do controlador.)
            // Card grande da arma principal (fase 2 medidor de munição
            // acima do inventário rápido; fase 3 no canto superior
            // direito, pivô 1,1; fase 4 card principal com munição +
            // "Recarregar" + silhueta — id estável "ammo-meter", só o
            // nome exibido acompanha o formato novo). Caminhos/reservas
            // cobrem renomeação p/ CardPrincipal/CardArmaPrincipal/
            // CardMunicao e agrupamento card+fileira em CardArmas; o
            // nome atual tem prioridade. "ArmaPrincipal" só como caminho
            // escopado em WeaponHud/, nunca reserva solta (a mochila tem
            // SlotArmaPrincipal e não pode ser capturada por engano).
            new HudElementDefinition("ammo-meter", "Arma principal",
                new[]
                {
                    "WeaponHud/MedidorMunicao",
                    "WeaponHud/CardPrincipal",
                    "WeaponHud/CardArmaPrincipal",
                    "WeaponHud/ArmaPrincipal",
                    "WeaponHud/CardMunicao",
                    "WeaponHud/CardArmas/MedidorMunicao",
                    "WeaponHud/CardArmas/CardPrincipal",
                    "WeaponHud/CardArmas/CardArmaPrincipal",
                },
                new[]
                {
                    "MedidorMunicao", "MedidorDeMunicao",
                    "CardPrincipal", "CardArmaPrincipal", "CardMunicao",
                }),
            // Fileira de slots abaixo do card (fase 3: WeaponHud/
            // FileiraArmas com SlotArma0..3, as 4 armas; fase 4: 3 slots
            // — SlotSecundaria0, SlotSecundaria1 e SlotPunho; tocar numa
            // secundária troca de lugar com a principal, o punho
            // desarma). Id estável "weapon-row", pivô 1,1 esperado. Os
            // slots individuais NÃO são ids próprios nem reserva deste
            // id: a fileira inteira arrasta/redimensiona/tem opacidade
            // como um controle só — slot solto editável quebraria a
            // ordem/leitura do seletor, e a busca de reserva capturaria
            // um slot sozinho se o contêiner fosse renomeado p/ algo
            // fora da lista. Reservas cobrem renomeação do contêiner p/
            // FileiraSecundarias/SlotsSecundarias e agrupamento em
            // CardArmas; o nome atual tem prioridade.
            new HudElementDefinition("weapon-row", "Secundárias e punho",
                new[]
                {
                    "WeaponHud/FileiraArmas", "WeaponHud/FileiraDeArmas",
                    "WeaponHud/FileiraSecundarias",
                    "WeaponHud/FileiraSecundariasPunho",
                    "WeaponHud/SlotsSecundarias",
                    "WeaponHud/SlotsArmas", "WeaponHud/WeaponRow",
                    "WeaponHud/CardArmas/FileiraArmas",
                    "WeaponHud/CardArmas/FileiraSecundarias",
                    "HealthInventory/FileiraArmas",
                },
                new[]
                {
                    "FileiraArmas", "FileiraDeArmas",
                    "FileiraSecundarias", "FileiraSecundariasPunho",
                    "SlotsSecundarias", "SlotsArmas",
                    "WeaponRow", "WeaponSlotsRow",
                }),
            // NOVO na fase 3: botão que abre a mochila
            // (Backpack/BotaoMochila, pivô 0/0,5, borda esquerda). O
            // painel da mochila aberta (PainelMochila) é transitório e
            // fica fora — "Mochila" e "PainelMochila" NÃO são reservas
            // deste id (ver o resumo da classe).
            new HudElementDefinition("backpack-button", "Mochila",
                new[]
                {
                    "Backpack/BotaoMochila", "Backpack/BackpackButton",
                    "Backpack/MochilaButton", "BotaoMochila",
                    "HealthInventory/BotaoMochila",
                },
                new[]
                {
                    "BotaoMochila", "BackpackButton", "MochilaButton",
                    "BotaoDaMochila",
                }),
            new HudElementDefinition("fire-button", "Atirar",
                new[] { "ActionButtons/FireButton" },
                new[] { "FireButton" }),
            new HudElementDefinition("jump-button", "Pular",
                new[] { "ActionButtons/JumpButton" },
                new[] { "JumpButton" }),
            new HudElementDefinition("crouch-button", "Agachar",
                new[] { "ActionButtons/CrouchButton" },
                new[] { "CrouchButton" }),
            new HudElementDefinition("sprint-button", "Correr",
                new[] { "ActionButtons/SprintButton" },
                new[] { "SprintButton" }),
            // Botão de mira da Frente 4 (AimButton.ElementId). Os nomes de
            // reserva cobrem uma eventual renomeação/mudança de pai; a busca
            // é refeita periodicamente, então ele entra mesmo se for criado
            // depois da abertura do HUD.
            new HudElementDefinition("aim-button", "Mirar",
                new[] { "AimButton", "Crosshair/AimButton", "ActionButtons/AimButton" },
                new[] { "AimButton", "AimToggleButton", "BotaoMira", "MiraButton" }),
        };

        private static string[] s_Ids;

        /// <summary>Todos os ids do catálogo (para restaurar/limpar).</summary>
        public static IReadOnlyList<string> Ids
        {
            get
            {
                if (s_Ids == null)
                {
                    s_Ids = new string[All.Length];
                    for (int i = 0; i < All.Length; i++) s_Ids[i] = All[i].Id;
                }
                return s_Ids;
            }
        }

        public static HudElementDefinition Find(string elementId)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Id == elementId) return All[i];
            return null;
        }
    }
}
