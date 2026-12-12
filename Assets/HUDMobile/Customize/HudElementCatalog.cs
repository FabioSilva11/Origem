using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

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
        private readonly string[] m_Paths;
        private readonly string[] m_FallbackNames;

        public string Id { get; }
        public string DisplayName { get; }

        /// <summary>
        /// Id do grupo personalizável que contém este elemento (slot),
        /// ou null p/ elemento sem grupo. Espelha o ParentIdOf privado
        /// do <see cref="HudLayoutStore"/>: é esse aninhamento que faz
        /// escala/opacidade do grupo multiplicarem as do slot e o piso
        /// efetivo grupo×slot valer na leitura/prévia. Hoje o único
        /// grupo é "quick-inventory" com os 3 slots de item rápido;
        /// BuildCatalog descarta slot cujo pai declarado não seja
        /// exatamente esse par registrado na loja (ver
        /// IsCoherentGroupSlot), p/ catálogo e loja nunca dessincronizarem.
        /// </summary>
        public string ParentId { get; }

        // Cópias defensivas: quem recebe não altera o catálogo (nem o
        // array passado ao construtor altera a definição depois).
        public string[] Paths => (string[])m_Paths.Clone();
        public string[] FallbackNames => (string[])m_FallbackNames.Clone();

        public HudElementDefinition(string id, string displayName,
            string[] paths, string[] fallbackNames = null,
            string parentId = null)
        {
            Id = id;
            DisplayName = displayName;
            ParentId = parentId;
            m_Paths = paths != null
                ? (string[])paths.Clone() : new string[0];
            m_FallbackNames = fallbackNames != null
                ? (string[])fallbackNames.Clone() : new string[0];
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
    /// Confirmado no código pousado da fase 4 (2026-12-11, reativação):
    /// o card grande segue "WeaponHud/MedidorMunicao" e a fileira segue
    /// "WeaponHud/FileiraArmas", com filhos SlotSecundaria0,
    /// SlotSecundaria1 e SlotPunho (os SlotArma0..3 saíram). Caminhos e
    /// nomes de reserva deste catálogo são SÓ os nomes reais atuais —
    /// as reservas especulativas de renomeações que nunca pousaram
    /// (CardPrincipal, FileiraSecundarias, BarraHP, BotaoMira etc.)
    /// foram removidas: nome de reserva é procurado em qualquer
    /// profundidade, então uma reserva especulativa poderia capturar
    /// um elemento errado/transitório se ele um dia surgisse com esse
    /// nome. Renomear um elemento exige atualizar este catálogo no
    /// mesmo ciclo, mantendo o id.
    ///
    /// Pivôs do layout novo (escalar cresce a partir do pivô; o clamp do
    /// controlador usa os cantos reais do elemento, então vale p/
    /// qualquer pivô): MedidorMunicao e FileiraArmas (1,1) crescem
    /// p/ esquerda/baixo (fase 4: card grande e fileira secundárias+
    /// punho, mesmo pivô); BarraDeVida e InventarioRapido (0,5/0)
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
    /// - AimButton, filho direto da raiz (botão de mirar,
    ///   AimButton.ElementId = "AimButton"; não é a mira central)
    /// - WeaponHud/MedidorMunicao (frente arma, fase 2; na fase 3 sobe p/
    ///   o canto superior direito, mesmo nome/id "ammo-meter"; na fase 4
    ///   é o card grande da arma principal) — arrastar/redimensionar/
    ///   opacidade como os demais.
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
    /// - Mira central: FORA do sistema de personalização por completo,
    ///   sempre (correção do Fabio, 2026-12-11, ao ver as capturas
    ///   fase2-25/26/27). Hoje ela é só o retículo do template
    ///   ("player-reticle"/"reticle-container", UI Toolkit, fixo no
    ///   centro exato da tela, de onde sai o raio de tiro) — o HUD não
    ///   desenha mira própria e o CrosshairModule apaga qualquer
    ///   retículo UGUI legado ("Crosshair", "CrosshairContainer",
    ///   "Reticle", "PlayerReticle"). Nenhum desses nomes é id, caminho
    ///   ou nome de reserva aqui: sem moldura/alça de edição, sem
    ///   seleção, sem arrastar, sem redimensionar e sem opacidade. Um
    ///   layout "crosshair" salvo por uma versão anterior é apagado na
    ///   construção do controlador (ver HudCustomizeController.Init) e
    ///   nunca é aplicado. Quem é personalizável é só o BOTÃO de mirar
    ///   ("aim-button" = AimButton, filho direto da raiz) — mover o
    ///   botão nunca move o retículo.
    /// - Hitmarker, DeathHud e a tela de loading: transitórios/centrais
    ///   (marcador de acerto no centro, overlay de morte, carregamento),
    ///   não são controles estáveis — fora, pelo mesmo critério do
    ///   painel da mochila aberta.
    /// - Proibidos pelo Fabio, nunca customizáveis nem criados como
    ///   opção: habilidades, pet/mascote, acessórios de arma e as opções
    ///   Controles/Informação/Sensibilidade/Vibração/Gravação. Nenhum
    ///   deles é elemento do HUD nem entra aqui; "settings-gear" é só o
    ///   botão de engrenagem já existente, sem essas opções.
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
        // Tokens (sem acento/caixa, separados por não-alfanumérico e
        // por camelCase) que nunca podem ser id, nome exibido, trecho
        // de caminho ou nome de reserva de um elemento personalizável:
        // a mira central e as opções proibidas pelo Fabio
        // (habilidades, pet/mascote, acessórios de arma e
        // Controles/Informação/Sensibilidade/Vibração/Gravação).
        // Comparação por token inteiro: "Mirar"/"aim-button" (o BOTÃO)
        // passam; "mira"/"crosshair"/"reticle" não.
        // Singular E plural (PT/EN): "Gravações"/"Informações"/
        // "Vibrações" normalizam p/ gravacoes/informacoes/vibracoes e
        // escapariam se só o singular estivesse aqui.
        private static readonly HashSet<string> ForbiddenTokens =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "crosshair", "crosshairs", "reticle", "reticles",
                "reticulo", "reticulos", "reticula", "reticulas",
                "reticule", "reticules", "mira", "miras", "aimpoint",
                "aimpoints", "gunsight", "gunsights",
                "ironsight", "ironsights", "xhair", "xhairs",
                // "sight" = mira/acessório de arma; só como token
                // inteiro ("insight" é legítimo e não casa).
                "sight", "sights",
                // Sinônimos da mira que controlador/loja/fachada já
                // barram e daqui escapavam: ponto central
                // (aimdot/centerdot/centredot), retículo
                // (graticule/graticula), fios (crosswire),
                // sightline e mirilla (ES)/mirino (IT) — estes não
                // contêm "mira", então a whitelist não os alcançava.
                // Token inteiro aqui; colado/separado/leet cai em
                // GluedForbiddenTerms/FlatHasCrosshairTerm. "aim"/
                // "center"/"dot"/"wire" sozinhos e o botão
                // "aim-button"/"Mirar" seguem legítimos.
                "aimdot", "aimdots", "centerdot", "centerdots",
                "centredot", "centredots", "graticule", "graticules",
                "graticula", "graticulas", "crosswire", "crosswires",
                "sightline", "sightlines", "mirilla", "mirillas",
                "mirino", "mirinos",
                "habilidade", "habilidades", "ability", "abilities",
                "skill", "skills",
                "pet", "pets", "mascote", "mascotes", "mascot",
                "mascots",
                "companheiro", "companheiros",
                "companion", "companions",
                "acessorio", "acessorios", "accessory", "accessories",
                "attachment", "attachments",
                // Mira/acessório de arma em inglês: token inteiro
                // ("escopeta"/"telescope" não casam; composto colado
                // cai nos termos de GluedForbiddenTerms).
                "scope", "scopes", "scoped", "optic", "optics",
                "controle", "controles", "control", "controls",
                "informacao", "informacoes", "information", "info",
                "infos",
                "sensibilidade", "sensibilidades",
                "sensitivity", "sensitivities", "sensivel", "sensiveis",
                "vibracao", "vibracoes", "vibration", "vibrations",
                "vibrate", "vibrating", "haptic", "haptics",
                "gravacao", "gravacoes", "recording", "recordings",
                "record", "records",
            };

        // Termos longos/inequívocos também proibidos COLADOS entre
        // separadores ("cross-hair", "CrossHair", "mi-ra" não — mira
        // tem regra própria abaixo, "sensibili-dade"): comparados no
        // texto só-alfanumérico. Curtos ("pet", "skill") ficam fora:
        // "repetir" contém "pet" e é legítimo.
        private static readonly string[] GluedForbiddenTerms =
        {
            "crosshair", "xhair", "reticle", "reticulo", "reticula",
            "reticule", "aimpoint", "gunsight", "ironsight",
            // Sinônimos da mira (idem ForbiddenTokens): colados
            // também barram ("CenterDotButton"/"player-mirino");
            // plural contém o singular, não precisa repetir.
            "aimdot", "centerdot", "centredot", "graticule",
            "graticula", "crosswire", "sightline", "mirilla",
            "mirino",
            "habilidade", "habilidades", "ability", "abilities",
            "mascote", "mascotes", "companheiro", "companheiros",
            "companion", "companions", "acessorio", "acessorios",
            "accessory", "accessories", "attachment", "attachments",
            "controle", "controles",
            "informacao", "informacoes", "information",
            "sensibilidade", "sensibilidades", "sensitivity",
            "sensitivities", "sensivel", "sensiveis",
            "vibracao", "vibracoes", "vibration", "vibrations",
            "gravacao", "gravacoes", "recording", "recordings",
            // Curtos colados só nos compostos de HUD inequívocos:
            // "skill"/"pet" soltos no texto plano pegariam
            // "repetir"/"petisco", mas skill-bar/pet-button (com ou
            // sem separador) são habilidade/pet disfarçados.
            "skillbar", "skillbutton", "skillicon", "skillslot",
            "skillpanel", "skillmenu", "skillcard", "skillcooldown",
            "petbar", "petbutton", "peticon", "petslot",
            "petpanel", "petmenu", "petcard",
            // Inequívocos colados que faltavam: "mascotbutton"/
            // "hapticbutton"/"vibratebutton" não contêm nenhum
            // termo acima e o token inteiro não casa o proibido.
            "mascot", "mascots", "haptic", "haptics",
            "vibrate", "vibrating", "reddot",
            // Curtos/ambíguos só nos compostos de HUD, como
            // skill/pet: "scope" solto pegaria "escopeta",
            // "record" pegaria "recordar", "info"/"optic"
            // pegariam palavras legítimas maiores.
            "scopebar", "scopebutton", "scopeicon", "scopeslot",
            "scopepanel", "scopemenu", "scopecard",
            "opticbar", "opticbutton", "opticicon", "opticslot",
            "opticpanel", "opticmenu", "opticcard",
            "infobar", "infobutton", "infoicon", "infoslot",
            "infopanel", "infomenu", "infocard",
            "recordbar", "recordbutton", "recordicon", "recordslot",
            "recordpanel", "recordmenu", "recordcard",
        };

        // Únicas palavras com "mira" permitidas: o BOTÃO de mirar e
        // derivados. Token começando por "mira" fora daqui ("mirinha",
        // "miracentral") é a mira central disfarçada.
        private static readonly HashSet<string> MiraWhitelist =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "mirar", "mirando", "mirada", "miradas",
                "mirante", "mirantes", "mirador", "miradores",
            };

        // Único aninhamento grupo×slot registrado no HudLayoutStore
        // (ParentIdOf/ChildIdsOf privados de lá — manter em sincronia
        // dos dois lados se outro surgir; sem o registro na loja o
        // piso efetivo grupo×slot não vale, então BuildCatalog não
        // aceita nenhum outro pai nem slot solto com estes ids).
        private const string QuickInventoryId = "quick-inventory";
        private static readonly string[] QuickInventorySlotIds =
        {
            "slot-medkit", "slot-energy", "slot-grenade",
        };

        // Ids aposentados: nunca reusar. "slot-weapon" saiu na fase
        // 3 e o controlador apaga o layout salvo dele a cada
        // construção — se o id voltasse ao catálogo, a personalização
        // dele seria purgada a cada abertura e o resíduo antigo
        // ressuscitaria como offset de um elemento novo. (A mira
        // aposentada já cai nos tokens proibidos acima.)
        private static readonly HashSet<string> RetiredIds =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "slot-weapon",
            };

        // BuildCatalog é a trava, não só o comentário: descarta id
        // fora do formato estável (kebab-case minúsculo — id é chave
        // de PlayerPrefs "HudMobile.Layout.v1.<id>.x/.y/.s/.a", então
        // ponto/espaço/caixa alta colidiria com o sufixo ou criaria
        // variante do mesmo elemento), id duplicado (o primeiro
        // vence, p/ o layout salvo seguir apontando p/ o mesmo
        // elemento), caminho/reserva já reivindicado por outro id
        // (dois ids no mesmo RectTransform = um layout pisando no
        // outro), definição sem caminho nem reserva (indescobrível),
        // grupo×slot incoerente com o HudLayoutStore e qualquer
        // entrada de mira ou de opção proibida que um dia volte p/
        // esta lista — ela nunca vira elemento personalizável. Os
        // ids/caminhos/nomes abaixo NÃO mudam com a trava: todos
        // passam como estão.
        private static readonly HudElementDefinition[] s_All = BuildCatalog(
            new HudElementDefinition[]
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
            // mesmo elemento/id.
            new HudElementDefinition("health-bar", "Barra de vida",
                new[] { "HealthInventory/BarraDeVida" },
                new[] { "BarraDeVida" }),
            new HudElementDefinition("quick-inventory", "Itens rápidos",
                new[] { "HealthInventory/InventarioRapido" },
                new[] { "InventarioRapido" }),
            // Cada slot também é um controle próprio (nomes estáveis da
            // frente de inventário): a alça do grupo fica atrás e as dos
            // slots por cima, então arrastar um slot move só ele e arrastar
            // as bordas/vãos do grupo move o inventário inteiro.
            new HudElementDefinition("slot-medkit", "Kit médico",
                new[] { "HealthInventory/InventarioRapido/SlotKitMedico" },
                new[] { "SlotKitMedico" },
                parentId: "quick-inventory"),
            new HudElementDefinition("slot-energy", "Energético",
                new[] { "HealthInventory/InventarioRapido/SlotEnergetico" },
                new[] { "SlotEnergetico" },
                parentId: "quick-inventory"),
            new HudElementDefinition("slot-grenade", "Granada",
                new[] { "HealthInventory/InventarioRapido/SlotGranada" },
                new[] { "SlotGranada" },
                parentId: "quick-inventory"),
            // (Sem "slot-weapon": o SlotArma do inventário rápido saiu na
            // fase 3 — a fileira de armas assumiu a troca. Layout salvo
            // dele é apagado na construção do controlador.)
            // Card grande da arma principal (fase 2 medidor de munição
            // acima do inventário rápido; fase 3 no canto superior
            // direito, pivô 1,1; fase 4 card principal com munição +
            // "Recarregar" + silhueta — id estável "ammo-meter", só o
            // nome exibido acompanha o formato novo; o elemento segue
            // "WeaponHud/MedidorMunicao"). Os slots da mochila
            // (SlotArmaPrincipal etc.) nunca são reserva deste id.
            new HudElementDefinition("ammo-meter", "Arma principal",
                new[] { "WeaponHud/MedidorMunicao" },
                new[] { "MedidorMunicao" }),
            // Fileira de slots abaixo do card (fase 3: WeaponHud/
            // FileiraArmas com SlotArma0..3, as 4 armas; fase 4: 3 slots
            // — SlotSecundaria0, SlotSecundaria1 e SlotPunho; tocar numa
            // secundária troca de lugar com a principal, o punho
            // desarma). Id estável "weapon-row", pivô 1,1 esperado. Os
            // slots individuais NÃO são ids próprios nem reserva deste
            // id: a fileira inteira arrasta/redimensiona/tem opacidade
            // como um controle só — slot solto editável quebraria a
            // ordem/leitura do seletor, e a busca de reserva capturaria
            // um slot sozinho se o contêiner fosse renomeado.
            new HudElementDefinition("weapon-row", "Secundárias e punho",
                new[] { "WeaponHud/FileiraArmas" },
                new[] { "FileiraArmas" }),
            // NOVO na fase 3: botão que abre a mochila
            // (Backpack/BotaoMochila, pivô 0/0,5, borda esquerda). O
            // painel da mochila aberta (PainelMochila) é transitório e
            // fica fora — "Mochila" e "PainelMochila" NÃO são reservas
            // deste id (ver o resumo da classe).
            new HudElementDefinition("backpack-button", "Mochila",
                new[] { "Backpack/BotaoMochila" },
                new[] { "BotaoMochila" }),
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
            // Botão de mirar (AimButton.ElementId), filho direto da raiz
            // e único com esse nome (CrosshairModule garante). NÃO é a
            // mira central: nenhum caminho passa por contêiner de mira
            // ("Crosshair/AimButton" era legado apagado pelo módulo) e
            // nenhuma reserva usa nome de mira (BotaoMira/MiraButton) —
            // só o botão exato entra, e a busca periódica o encontra
            // mesmo se criado depois da abertura do HUD.
            new HudElementDefinition("aim-button", "Mirar",
                new[] { "AimButton" },
                new[] { "AimButton" }),
        });

        /// <summary>
        /// Elementos personalizáveis, na ordem do catálogo. Cópia a
        /// cada leitura (como <see cref="Ids"/>): o array interno
        /// nunca sai, então ninguém reescreve um id estável nem
        /// injeta uma "crosshair" por fora do BuildCatalog.
        /// </summary>
        public static HudElementDefinition[] All =>
            (HudElementDefinition[])s_All.Clone();

        /// <summary>
        /// Todos os ids do catálogo (para restaurar/limpar). Cópia a
        /// cada leitura: devolver o array interno deixaria um cast
        /// p/ string[] reescrever os ids estáveis por fora.
        /// </summary>
        public static IReadOnlyList<string> Ids
        {
            get
            {
                var ids = new string[s_All.Length];
                for (int i = 0; i < s_All.Length; i++) ids[i] = s_All[i].Id;
                return ids;
            }
        }

        /// <summary>
        /// Definição do id exato (ordinal: id estável não tem
        /// variante de caixa), ou null — inclusive p/ "crosshair" e
        /// qualquer id de mira/proibido, que nunca estão no catálogo.
        /// </summary>
        public static HudElementDefinition Find(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return null;
            for (int i = 0; i < s_All.Length; i++)
                if (s_All[i].Id == elementId) return s_All[i];
            return null;
        }

        private static HudElementDefinition[] BuildCatalog(
            HudElementDefinition[] definitions)
        {
            // 1) Forma: id estável, nome visível, descobrível,
            //    caminho/reserva bem formados e nada proibido.
            var candidates = new List<HudElementDefinition>(
                definitions.Length);
            foreach (HudElementDefinition def in definitions)
            {
                if (def == null || !IsStableId(def.Id) ||
                    RetiredIds.Contains(def.Id)) continue;
                if (string.IsNullOrWhiteSpace(def.DisplayName)) continue;
                string[] paths = def.Paths;
                string[] fallbacks = def.FallbackNames;
                if (paths.Length == 0 && fallbacks.Length == 0)
                    continue;
                if (IsForbidden(def)) continue;
                // Caminho malformado (segmento vazio) nunca é achado
                // pelo Transform.Find e só esconderia erro de digitação.
                bool wellFormed = true;
                foreach (string path in paths)
                    if (!IsWellFormedPath(path)) wellFormed = false;
                foreach (string name in fallbacks)
                    if (name == null || name.IndexOf('/') >= 0 ||
                        !IsWellFormedSegment(name))
                        wellFormed = false;
                // Reserva igual a segmento NÃO-final do próprio caminho
                // capturaria o contêiner pai, não o elemento.
                foreach (string name in fallbacks)
                foreach (string path in paths)
                {
                    string[] segments = path.Split('/');
                    for (int i = 0; i < segments.Length - 1; i++)
                        if (segments[i] == name) wellFormed = false;
                }
                if (!wellFormed) continue;
                // Morto intrínseco nunca entra nem como contexto:
                // slot registrado sem pai (ou sem caminho), pai
                // errado e não-slot com pai declarado são
                // incoerentes em qualquer companhia, então não
                // podem envenenar a coerência dos outros — ex. 1ª
                // definição inválida de "slot-medkit" sem pai em
                // "HealthInventory" derrubava health-bar, o grupo
                // e os 3 slots, e a 2ª definição válida do slot
                // morria órfã junto. Fora dos candidatos, a
                // duplicata válida promove e os legítimos ficam.
                bool registeredSlot = false;
                foreach (string slotId in QuickInventorySlotIds)
                    if (def.Id == slotId) registeredSlot = true;
                if (registeredSlot
                        ? def.ParentId != QuickInventoryId ||
                          paths.Length == 0
                        : def.ParentId != null)
                    continue;
                candidates.Add(def);
            }
            // Coerência+reivindicação iteram até ponto fixo (ver o
            // fim do laço): quem cai na coerência final sai dos
            // candidatos e a rodada seguinte promove a duplicata
            // válida e os vizinhos que ele bloqueou ao reivindicar.
            while (true)
            {
            // Slot cujo caminho não está dentro de NENHUMA definição
            // do grupo ainda candidata também está morto (o grupo
            // mantido é subconjunto dos candidatos): poda antes da
            // coerência p/ não envenenar descendente legítimo nem
            // reivindicar id/caminho de duplicata válida dentro do
            // grupo que de fato vencer. Grupo sombra conta como
            // possível vencedor, então slot dentro dele sobrevive
            // até a reivindicação decidir.
            var groupPaths = new List<string>();
            foreach (HudElementDefinition def in candidates)
                if (def.Id == QuickInventoryId)
                    groupPaths.AddRange(def.Paths);
            candidates.RemoveAll(def =>
            {
                if (def.ParentId == null) return false;
                foreach (string path in def.Paths)
                {
                    bool inside = false;
                    foreach (string parentPath in groupPaths)
                        if (path.StartsWith(parentPath + "/",
                                StringComparison.Ordinal))
                            inside = true;
                    if (!inside) return true;
                }
                return false;
            });
            // 2) Grupo×slot coerente com o HudLayoutStore, ANTES de
            //    reivindicar caminho/reserva: slot falso não bloqueia
            //    o dono legítimo do caminho que ele tentou tomar.
            //    Duplicata (2ª definição do mesmo id) NÃO é contexto
            //    de coerência das outras (ver IsCoherentGroupSlot):
            //    ela só entra se a primeira cair, então caminho
            //    ancestral/outro dela não derruba nem rouba a
            //    legítima antes da reivindicação.
            var coherent = new List<HudElementDefinition>(
                candidates.Count);
            foreach (HudElementDefinition def in candidates)
                if (IsCoherentGroupSlot(def, candidates))
                    coherent.Add(def);
            // 3) Reivindicação na ordem da lista (primeiro VÁLIDO
            //    vence): id/caminho/reserva repetidos fariam dois ids
            //    capturarem o mesmo RectTransform. Reserva também não
            //    pode ser segmento de caminho alheio (a busca é por
            //    nome exato em qualquer profundidade: capturaria o
            //    elemento ou o contêiner dele) — exceção só p/ o
            //    segmento do grupo registrado no caminho do seu slot.
            var kept = new List<HudElementDefinition>(coherent.Count);
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var claimedPaths = new HashSet<string>(
                StringComparer.Ordinal);
            var claimedFallbacks = new HashSet<string>(
                StringComparer.Ordinal);
            foreach (HudElementDefinition def in
                     ClaimOrder(coherent, candidates))
            {
                if (seenIds.Contains(def.Id)) continue;
                bool claimable = true;
                foreach (string path in def.Paths)
                    if (claimedPaths.Contains(path)) claimable = false;
                foreach (string name in def.FallbackNames)
                    if (claimedFallbacks.Contains(name))
                        claimable = false;
                foreach (HudElementDefinition other in kept)
                {
                    if (FallbackCapturesOther(def, other) ||
                        FallbackCapturesOther(other, def))
                        claimable = false;
                    // Dentro de já mantido (fora o grupo registrado
                    // do slot) é aninhamento sem registro: a
                    // coerência prévia já barrava, exceto quando o
                    // ancestral era contexto excluído por conflito
                    // de reivindicação e mesmo assim venceu — aí
                    // quem cai é este, sem bloquear os seguintes
                    // até a coerência final.
                    if (other.Id != def.ParentId)
                        foreach (string path in def.Paths)
                        foreach (string otherPath in other.Paths)
                            if (path.StartsWith(otherPath + "/",
                                    StringComparison.Ordinal))
                                claimable = false;
                }
                if (!claimable) continue;
                seenIds.Add(def.Id);
                foreach (string path in def.Paths)
                    claimedPaths.Add(path);
                foreach (string name in def.FallbackNames)
                    claimedFallbacks.Add(name);
                kept.Add(def);
            }
            // Grupo derrubado na reivindicação (ex.: caminho duplicado)
            // não deixa slot órfão no catálogo final.
            var final = new List<HudElementDefinition>(kept.Count);
            foreach (HudElementDefinition def in kept)
                if (IsCoherentGroupSlot(def, kept))
                    final.Add(def);
            if (final.Count == kept.Count) return final.ToArray();
            // Quem reivindicou mas caiu na coerência final (slot
            // dentro só do grupo perdedor, descendente de ancestral
            // que venceu depois dele etc.) é resíduo morto: sem
            // removê-lo, ele já bloqueou a 2ª definição válida do
            // próprio id (seenIds) e os vizinhos de caminho/reserva
            // que disputou, e o id sumia do catálogo mesmo com
            // duplicata válida na lista. Remove só os derrubados
            // — os mantidos finais seguem vencendo na rodada
            // seguinte — e repete; cada rodada remove ao menos um
            // candidato, então termina. Definição barrada na
            // coerência prévia por ancestral que aqui caiu também
            // revive na rodada seguinte, sem o ancestral morto
            // envenenando o contexto.
            candidates.RemoveAll(def =>
                kept.Contains(def) && !final.Contains(def));
            }
        }

        // A reserva de "owner" capturaria "other" (nome igual a algum
        // segmento do caminho dele)? Par grupo×slot registrado é a
        // única exceção, e só no segmento do grupo dentro do caminho
        // do slot — nunca na folha (o slot em si).
        private static bool FallbackCapturesOther(
            HudElementDefinition owner, HudElementDefinition other)
        {
            bool registeredPair =
                other.ParentId == owner.Id ||
                owner.ParentId == other.Id;
            foreach (string name in owner.FallbackNames)
            foreach (string path in other.Paths)
            {
                string[] segments = path.Split('/');
                for (int i = 0; i < segments.Length; i++)
                {
                    if (segments[i] != name) continue;
                    bool groupSegmentInSlot =
                        registeredPair &&
                        other.ParentId == owner.Id &&
                        i < segments.Length - 1;
                    if (!groupSegmentInSlot) return true;
                }
            }
            return false;
        }

        // Id estável: [a-z][a-z0-9]*(-[a-z0-9]+)* — minúsculo,
        // kebab-case, sem ponto (colidiria com o sufixo .x/.y/.s/.a
        // da chave no HudLayoutStore), sem espaço/caixa (variante do
        // mesmo elemento com layout salvo separado). Renomear id =
        // órfão no layout salvo; formato travado evita o acidente.
        private static bool IsStableId(string id)
        {
            if (string.IsNullOrEmpty(id) || id[0] < 'a' || id[0] > 'z')
                return false;
            bool afterHyphen = false;
            for (int i = 1; i < id.Length; i++)
            {
                char c = id[i];
                if (c == '-')
                {
                    if (afterHyphen) return false;
                    afterHyphen = true;
                }
                else if ((c >= 'a' && c <= 'z') ||
                         (c >= '0' && c <= '9'))
                {
                    afterHyphen = false;
                }
                else return false;
            }
            return !afterHyphen;
        }

        private static bool IsWellFormedPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            // Segmento "."/".." ou com espaço nas pontas capturaria o
            // mesmo RectTransform de outro caminho ("AimButton/." x
            // "AimButton") sem colidir na reivindicação de caminhos —
            // dois ids, um elemento, um layout pisando no outro.
            foreach (string segment in path.Split('/'))
                if (!IsWellFormedSegment(segment)) return false;
            return true;
        }

        private static bool IsWellFormedSegment(string segment)
        {
            if (string.IsNullOrEmpty(segment) ||
                segment == "." || segment == ".." ||
                segment.Trim() != segment)
                return false;
            foreach (char c in segment)
                if (c == '\\' || char.IsControl(c) ||
                    CharUnicodeInfo.GetUnicodeCategory(c) ==
                        UnicodeCategory.Format)
                    return false;
            return true;
        }

        // Coerência grupo×slot com o HudLayoutStore, nos dois sentidos:
        // - slot com ParentId declarado só entra se for um dos 3 slots
        //   registrados da loja, com pai "quick-inventory" presente no
        //   catálogo e caminho de fato dentro do caminho do grupo
        //   (senão o piso efetivo da loja multiplicaria um grupo que
        //   não contém o elemento na hierarquia);
        // - id de slot registrado sem ParentId não entra (a loja
        //   aplicaria o piso de um grupo que o catálogo nega);
        // - elemento sem pai cujo caminho está dentro do caminho de
        //   outro elemento do catálogo não entra: aninhamento novo
        //   sem registro na loja ficaria sem piso efetivo (grupo e
        //   filho a 15%/60% = filho invisível/minúsculo) — registrar
        //   primeiro no HudLayoutStore e aqui, depois liberar.
        // Grupo sem algum slot (slot removido um dia) continua
        // válido: Changed da loja p/ id ausente é inofensivo.
        //
        // Duplicata não envenena a coerência: como contexto das
        // OUTRAS definições só conta a 1ª definição (na forma) de
        // cada id — a 2ª só pode vencer se a 1ª cair na coerência
        // ou na reivindicação, então o caminho dela (ancestral do
        // legítimo, outro caminho do grupo etc.) não derruba quem
        // vai vencer nem rouba o lugar dele. Definições do MESMO
        // id também não se derrubam entre si: quem decide é a
        // ordem na reivindicação (primeiro válido vence), o que
        // preserva 1ª inválida/2ª válida mesmo se a 1ª for
        // ancestral da 2ª. Se a duplicata de fato vencer (1ª
        // inválida), a coerência final contra os mantidos a
        // trata como a definição real que ela virou.
        private static bool IsCoherentGroupSlot(
            HudElementDefinition def,
            List<HudElementDefinition> candidates)
        {
            bool registeredSlot = false;
            foreach (string slotId in QuickInventorySlotIds)
                if (def.Id == slotId) registeredSlot = true;
            if (def.ParentId != null)
            {
                if (!registeredSlot ||
                    def.ParentId != QuickInventoryId) return false;
                if (def.Paths.Length == 0) return false;
                // TODOS os caminhos dentro do grupo: caminho extra
                // fora dele adotaria elemento sem o piso grupo×slot.
                // Vale ALGUMA definição do grupo conter o slot, não
                // a última da lista: duplicata do grupo com outro
                // caminho (ou só reserva) derrubava os slots mesmo
                // com o grupo legítimo presente, e 1ª definição do
                // grupo inválida/2ª válida precisa dos slots vivos
                // p/ a 2ª vencer com eles. Quem de fato vencer é
                // revalidado na coerência final contra os mantidos:
                // slot só dentro da duplicata perdedora cai lá.
                foreach (string path in def.Paths)
                {
                    bool inside = false;
                    foreach (HudElementDefinition other in candidates)
                    {
                        if (other.Id != def.ParentId) continue;
                        foreach (string parentPath in other.Paths)
                            if (path.StartsWith(parentPath + "/",
                                    StringComparison.Ordinal))
                                inside = true;
                    }
                    if (!inside) return false;
                }
                // Nem um nível a mais: slot dentro de outro slot (ou
                // de um contêiner personalizável acima do grupo)
                // seria triplo aninhamento — a loja só conhece o
                // piso grupo×slot, então o terceiro nível
                // multiplicaria escala/opacidade sem piso. Só o
                // grupo registrado pode ser ancestral do slot; quem
                // estiver dentro do slot cai na própria checagem
                // (sem pai registrado, ou slot interno idem), então
                // o slot legítimo não é derrubado pelo invasor. (Id
                // duplicado do grupo não conta como "outro": a
                // reivindicação fica com o primeiro e a coerência
                // final revalida contra os mantidos. Duplicata de
                // qualquer id e definição do mesmo id também não
                // contam, pelo mesmo motivo.)
                foreach (HudElementDefinition other in candidates)
                {
                    if (other == def || other.Id == def.Id ||
                        other.Id == def.ParentId ||
                        IsShadowDuplicate(other, candidates) ||
                        HasEarlierClaimConflict(other, candidates,
                            def.Id))
                        continue;
                    if (IsMutualAncestorWinner(def, other,
                            candidates))
                        continue;
                    foreach (string path in def.Paths)
                    foreach (string otherPath in other.Paths)
                        if (path.StartsWith(otherPath + "/",
                                StringComparison.Ordinal))
                            return false;
                }
                return true;
            }
            if (registeredSlot) return false;
            foreach (HudElementDefinition other in candidates)
            {
                // Duplicata ancestral (ex.: 2º "minimap" em
                // "CounterMinimap", 2º "health-bar" em
                // "HealthInventory") não derruba o legítimo nem
                // os vizinhos dele: ela só venceria se a 1ª
                // definição caísse, e aí a coerência final contra
                // os mantidos decide. Mesmo id idem.
                if (other == def || other.Id == def.Id ||
                    IsShadowDuplicate(other, candidates) ||
                    HasEarlierClaimConflict(other, candidates,
                        def.Id))
                    continue;
                if (IsMutualAncestorWinner(def, other, candidates))
                    continue;
                foreach (string path in def.Paths)
                foreach (string otherPath in other.Paths)
                    if (path.StartsWith(otherPath + "/",
                            StringComparison.Ordinal))
                        return false;
            }
            return true;
        }

        // Ancestral mútuo (só com vários caminhos: um caminho de
        // cada um dentro de um caminho do outro, ex. a em
        // "P/Q/R"+"H" e c em "P/Q"+"H/I") derrubava os DOIS na
        // coerência e o catálogo perdia ambos. Empate se resolve
        // pela ordem da lista, como na reivindicação: o primeiro
        // fica, o segundo cai por estar dentro dele.
        private static bool IsMutualAncestorWinner(
            HudElementDefinition def, HudElementDefinition other,
            List<HudElementDefinition> candidates)
        {
            return candidates.IndexOf(def) <
                       candidates.IndexOf(other) &&
                   IsAncestorOf(def, other) &&
                   IsAncestorOf(other, def);
        }

        private static bool IsAncestorOf(
            HudElementDefinition ancestor, HudElementDefinition def)
        {
            foreach (string path in def.Paths)
            foreach (string ancestorPath in ancestor.Paths)
                if (path.StartsWith(ancestorPath + "/",
                        StringComparison.Ordinal))
                    return true;
            return false;
        }

        // Ordem de reivindicação: a da lista, exceto duplicata
        // cuja 1ª definição caiu na coerência por um ancestral
        // ainda coerente — ela reivindica DEPOIS desse ancestral
        // se o bloquearia (caminho/reserva iguais, reserva que
        // captura ou ancestral dentro do caminho dela). Sem isto
        // a sombra promovida matava quem legitimamente derrubou
        // a 1ª (ver HasEarlierClaimConflict) e tomava o lugar
        // dele; com isto o resultado é o mesmo de sem duplicata,
        // e vizinho sem relação com a queda mantém a ordem da
        // lista contra a duplicata. Pré-requisito em ciclo (só
        // com vários caminhos) se rompe pela ordem da lista.
        private static List<HudElementDefinition> ClaimOrder(
            List<HudElementDefinition> coherent,
            List<HudElementDefinition> candidates)
        {
            var prerequisites =
                new Dictionary<HudElementDefinition,
                    List<HudElementDefinition>>();
            foreach (HudElementDefinition def in coherent)
            {
                HudElementDefinition first = null;
                foreach (HudElementDefinition candidate in candidates)
                    if (candidate.Id == def.Id)
                    {
                        first = candidate;
                        break;
                    }
                if (first == null || first == def ||
                    coherent.Contains(first))
                    continue;
                var list = new List<HudElementDefinition>();
                foreach (HudElementDefinition other in coherent)
                {
                    if (other == def || other.Id == def.Id)
                        continue;
                    if (IsAncestorOf(other, first) &&
                        ClaimBlocks(def, other))
                        list.Add(other);
                }
                if (list.Count > 0) prerequisites[def] = list;
            }
            var order = new List<HudElementDefinition>(
                coherent.Count);
            var remaining = new List<HudElementDefinition>(
                coherent);
            while (remaining.Count > 0)
            {
                HudElementDefinition next = null;
                foreach (HudElementDefinition def in remaining)
                {
                    List<HudElementDefinition> list;
                    if (!prerequisites.TryGetValue(def, out list) ||
                        list.TrueForAll(p => order.Contains(p)))
                    {
                        next = def;
                        break;
                    }
                }
                if (next == null) next = remaining[0];
                order.Add(next);
                remaining.Remove(next);
            }
            return order;
        }

        // "def" mantida impediria "other" de reivindicar depois?
        private static bool ClaimBlocks(
            HudElementDefinition def, HudElementDefinition other)
        {
            foreach (string path in def.Paths)
            foreach (string otherPath in other.Paths)
                if (path == otherPath) return true;
            foreach (string name in def.FallbackNames)
            foreach (string otherName in other.FallbackNames)
                if (name == otherName) return true;
            if (FallbackCapturesOther(def, other) ||
                FallbackCapturesOther(other, def))
                return true;
            return other.ParentId != def.Id &&
                   IsAncestorOf(def, other);
        }

        // Ancestral que perderia a reivindicação p/ uma definição
        // anterior (caminho/reserva já tomados ou reserva que
        // captura o vizinho) não derruba ninguém na coerência:
        // ex. 1º "minimap" ancestral em "CounterMinimap" com
        // reserva "PlayersRemainingPanel" derrubava
        // "players-remaining" e vencia sem a captura aparecer.
        // Excluir do contexto não o salva: se o vizinho anterior
        // de fato ficar, a reivindicação o barra e a 2ª definição
        // válida do id entra; se o vizinho cair por outro motivo,
        // ele ainda pode vencer na reivindicação e a coerência
        // final decide os aninhados — e o laço do BuildCatalog
        // remove o aninhado derrubado e promove a duplicata
        // válida dele, então excluir a mais não perde legítimo.
        // Conflito com duplicata sombra anterior também conta:
        // ela vence quando a 1ª definição do id dela cai (ex.
        // caminho já tomado), e pular a sombra escondia a perda
        // certa do ancestral, que envenenava o descendente na
        // coerência e depois perdia a reivindicação p/ a sombra.
        // Na lista dos mantidos não há conflito anterior, então
        // lá isto é inócuo.
        private static bool HasEarlierClaimConflict(
            HudElementDefinition def,
            List<HudElementDefinition> candidates,
            string victimId)
        {
            foreach (HudElementDefinition earlier in candidates)
            {
                if (earlier == def) return false;
                if (earlier.Id == def.Id) continue;
                // Conflito só com a duplicata sombra da PRÓPRIA
                // vítima não mata o ancestral: a sombra só vence
                // se a vítima cair, e a vítima só cairia por este
                // ancestral — círculo. Ex. a0 em "G/S1", a1 (sombra)
                // em "Q/R", ancestral "G" com reserva "R": contar
                // o conflito com a1 excluía o ancestral, a0 e ele
                // reivindicavam, a0 caía na coerência final e era
                // removida p/ sempre, a1 promovia e matava o
                // ancestral — a sombra trocava o vencedor legítimo
                // (sem ela: ancestral) por si mesma. Sem contar,
                // a0 cai na coerência prévia e o ClaimOrder faz
                // a1 reivindicar depois do ancestral, que fica.
                if (earlier.Id == victimId &&
                    IsShadowDuplicate(earlier, candidates))
                    continue;
                foreach (string path in def.Paths)
                foreach (string earlierPath in earlier.Paths)
                    if (path == earlierPath) return true;
                foreach (string name in def.FallbackNames)
                foreach (string earlierName in earlier.FallbackNames)
                    if (name == earlierName) return true;
                if (FallbackCapturesOther(def, earlier) ||
                    FallbackCapturesOther(earlier, def))
                    return true;
            }
            return false;
        }

        // 2ª+ definição do mesmo id entre os candidatos na forma:
        // sombra da 1ª, só promovida se a 1ª cair na coerência ou
        // na reivindicação. Na coerência final a lista é a dos
        // mantidos (ids únicos), então nada é sombra lá.
        private static bool IsShadowDuplicate(
            HudElementDefinition def,
            List<HudElementDefinition> candidates)
        {
            foreach (HudElementDefinition other in candidates)
                if (other.Id == def.Id) return other != def;
            return false;
        }

        private static bool IsForbidden(HudElementDefinition def)
        {
            if (HasForbiddenToken(def.Id) ||
                HasForbiddenToken(def.DisplayName) ||
                HasForbiddenToken(def.ParentId)) return true;
            foreach (string path in def.Paths)
                if (HasForbiddenToken(path)) return true;
            foreach (string name in def.FallbackNames)
                if (HasForbiddenToken(name)) return true;
            return false;
        }

        // Regra da mira alinhada com loja/controlador/alças/fachada
        // (união, sem ficar atrás de nenhum): o catálogo era o elo
        // fraco — só token exato sem acento/caixa, então escapavam
        // "reticula"/"reticule"/"gunsight"/"ironsight"/"xhair",
        // leet de dígito/símbolo ("m1ra", "mir@", "@impoint",
        // "cro$$hair", "r3t1c1e", "$ight", "si-ght"), dígito/símbolo
        // inserido ("cross2hair", "mi1ra", "si-2-ght", "si§ght"),
        // símbolo com desenho de letra ("©rosshair", "mi®a",
        // "₥ira", "×hair", "m¡ra", "retic│e") e homóglifo fora da
        // tabelinha antiga (cirílico/grego/armênio/copta/cherokee/
        // lisu, μ/Η ambíguos, cercado/parentesado, matemático
        // astral, dígito de outro sistema) — todos já barrados nas
        // outras frentes e nascendo aqui como item personalizável.
        // Auditoria seguinte fechou o resto da união: token de
        // mira explícito ("mir@ar"/"miradæ"), filler Hangul
        // invisível, dígito parentesado/sobrescrito, grego
        // matemático/letra parentesada astral, os ~300 homóglifos
        // que só loja/alças tinham (∀/ℳ/З/Ч/Ϻ/η=h...) e composto
        // colado de termo proibido ("mascotbutton"/"infobutton"/
        // "recordbutton"/"scope-button"/"reddot").
        // Auditoria seguinte: faltavam os 9 sinônimos da mira que
        // controlador/loja/fachada já barravam (aimdot/centerdot/
        // centredot/graticule/graticula/crosswire/sightline/
        // mirilla/mirino) — 0 deles aqui, então "CenterDot"/
        // "Mirino" nascia personalizável no catálogo; agora estão
        // nos tokens, nos colados e no texto plano, como lá.
        // O botão de mirar ("aim-button"/"mirar"/"BotaoMirar"/
        // "mirar1"/"m1rar") e ids legítimos ("minimap", "insight",
        // "repetir", "petisco", "slot1") continuam passando: sight
        // só vale inteiro/partido entre tokens e "mira" coberta
        // pela whitelist do botão não é a mira central. Os termos
        // proibidos do catálogo (habilidades/pet/acessórios/
        // Controles/Informação/Sensibilidade/Vibração/Gravação)
        // usam a MESMA leitura alias: "h4bilidade", "sk1ll-bar",
        // "p3t-button" e "c0ntroles" também não entram.
        private static bool HasForbiddenToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string normalized = NormalizeIdText(text);
            // Texto plano: alfanumérico + símbolo-leet (separador
            // some; símbolo-leet pode ser a letra ou só separador,
            // quem decide é o MatchAliasAt).
            var flatBuilder = new StringBuilder(normalized.Length);
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if (char.IsLetterOrDigit(c) || IsLeetSymbol(c))
                    flatBuilder.Append(NormalizeGluedChar(c));
            }
            string flat = flatBuilder.ToString();
            if (FlatHasCrosshairTerm(flat)) return true;
            // Dígito/símbolo INSERIDO no meio do termo
            // ("cross2hair", "mi1ra"): só-letras o termo volta.
            // "mirar1"/"aim-button"/"insight" seguem passando.
            var lettersBuilder = new StringBuilder(flat.Length);
            foreach (char c in flat)
                if (char.IsLetter(c)) lettersBuilder.Append(c);
            string lettersOnly = lettersBuilder.ToString();
            if (lettersOnly.Length != flat.Length &&
                FlatHasCrosshairTerm(lettersOnly))
                return true;
            // Termos proibidos longos colados, mesma leitura alias
            // (com e sem dígito/símbolo inserido).
            foreach (string term in GluedForbiddenTerms)
                if (ContainsAlias(flat, term) ||
                    ContainsAlias(lettersOnly, term))
                    return true;
            // Tokens (separador, camelCase e letra<->dígito;
            // símbolo-leet é caractere de token, p/ "$ight"/
            // "si#ht" não partirem em pedaços inocentes).
            var tokens = new List<string>();
            var token = new StringBuilder();
            for (int i = 0; i <= normalized.Length; i++)
            {
                char c = i < normalized.Length ? normalized[i] : '\0';
                bool boundary = i == normalized.Length ||
                    (!char.IsLetterOrDigit(c) && !IsLeetSymbol(c)) ||
                    (token.Length > 0 &&
                     (char.IsDigit(c) !=
                          char.IsDigit(normalized[i - 1]) ||
                      (char.IsUpper(c) &&
                       (char.IsLower(normalized[i - 1]) ||
                        char.IsDigit(normalized[i - 1]) ||
                        (char.IsUpper(normalized[i - 1]) &&
                         i + 1 < normalized.Length &&
                         char.IsLower(normalized[i + 1]))))));
                if (boundary && token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Length = 0;
                }
                if (i < normalized.Length &&
                    (char.IsLetterOrDigit(c) || IsLeetSymbol(c)))
                    token.Append(NormalizeGluedChar(c));
            }
            if (TokensMatchSight(tokens)) return true;
            if (TokensMatchForbiddenWord(tokens)) return true;
            // Token começando por "mira"/"mirinh" fora da whitelist
            // do botão: no texto plano a whitelist cobria
            // "mir@ar"/"mira@r"/"miradæ"/"m|irar" (o plano vira
            // mirar/mirada), mas o token explícito é a mira —
            // mesma regra do controlador/loja/alças, que já
            // barravam todos estes e daqui escapavam p/ item.
            foreach (string t in tokens)
                if (TokenIsUncoveredMira(t)) return true;
            // Token sem letra não separa os vizinhos ("si-2-ght")
            // e símbolo-leet inserido dentro do token também não
            // ("si§ght"): segunda leitura sem símbolos e sem
            // token só de dígito/símbolo. "ins-2-ight" continua
            // passando: a junção é "insight", nunca "sight".
            var letterTokens = new List<string>();
            foreach (string t in tokens)
            {
                var stripped = new StringBuilder(t.Length);
                bool hasLetter = false;
                foreach (char c in t)
                {
                    if (char.IsLetter(c)) hasLetter = true;
                    if (!IsLeetSymbol(c)) stripped.Append(c);
                }
                if (hasLetter) letterTokens.Add(stripped.ToString());
            }
            return TokensMatchSight(letterTokens) ||
                   TokensMatchForbiddenWord(letterTokens);
        }

        // Token (ou junção de tokens vizinhos, como o sight
        // partido) é exatamente um termo proibido do catálogo,
        // com leet desfeito e sufixo dígito/símbolo ignorado
        // ("p3t", "skill!", "pet2", "inf0"). Exato, não contém:
        // "repetir"/"petisco"/"configuracoes" não casam.
        private static bool TokensMatchForbiddenWord(
            List<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                string joined = tokens[i];
                for (int j = i; ; j++)
                {
                    if (j > i) joined += tokens[j];
                    if (WordMatchesForbidden(joined)) return true;
                    if (j + 1 >= tokens.Count ||
                        joined.Length >= 16) break;
                }
            }
            return false;
        }

        private static bool WordMatchesForbidden(string word)
        {
            foreach (string term in ForbiddenTokens)
                if (ExactAliasMatch(word, term)) return true;
            int end = word.Length;
            while (end > 0 && (char.IsDigit(word[end - 1]) ||
                   IsLeetSymbol(word[end - 1]))) end--;
            if (end == word.Length || end == 0) return false;
            string stripped = word.Substring(0, end);
            foreach (string term in ForbiddenTokens)
                if (ExactAliasMatch(stripped, term)) return true;
            return false;
        }

        private static bool FlatHasCrosshairTerm(string flat)
        {
            // "xhair": ×/✕/✖/╳/✗/✘ viram x na normalização, então
            // "×hair" (cross abreviado) e "cross×hair" (× inserido)
            // caem aqui — sem o termo, mapear ×=x não barrava nada,
            // pois nenhum termo acima contém x.
            return ContainsAlias(flat, "crosshair") ||
                   ContainsAlias(flat, "xhair") ||
                   ContainsAlias(flat, "reticle") ||
                   ContainsAlias(flat, "reticulo") ||
                   ContainsAlias(flat, "reticula") ||
                   ContainsAlias(flat, "reticule") ||
                   ContainsAlias(flat, "aimpoint") ||
                   ContainsAlias(flat, "gunsight") ||
                   ContainsAlias(flat, "ironsight") ||
                   // Sinônimos que controlador/loja/fachada já
                   // barravam no texto plano e daqui escapavam p/
                   // item personalizável ("CenterDot"/"Mirino"
                   // nascia no catálogo enquanto a loja recusava
                   // gravar e o controlador recusava adotar):
                   // ponto central, retículo, fios, sightline
                   // (token único: a regra do sight exato não o
                   // alcançava colado) e mirilla/mirino. Mesma
                   // leitura alias dos vizinhos — separador,
                   // camelCase, leet, homóglifo e dígito inserido
                   // (via só-letras) não disfarçam; "aim-button"/
                   // "mirar" seguem passando.
                   ContainsAlias(flat, "aimdot") ||
                   ContainsAlias(flat, "centerdot") ||
                   ContainsAlias(flat, "centredot") ||
                   ContainsAlias(flat, "graticule") ||
                   ContainsAlias(flat, "graticula") ||
                   ContainsAlias(flat, "crosswire") ||
                   ContainsAlias(flat, "sightline") ||
                   ContainsAlias(flat, "mirilla") ||
                   ContainsAlias(flat, "mirino") ||
                   ContainsUncoveredMira(flat);
        }

        private static bool TokensMatchSight(
            System.Collections.Generic.List<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                if (TokenMatchesSight(tokens[i])) return true;
                string joined = tokens[i];
                for (int j = i + 1;
                     j < tokens.Count && joined.Length < 7; j++)
                {
                    joined += tokens[j];
                    if (TokenMatchesSight(joined)) return true;
                }
            }
            return false;
        }

        private static bool ContainsUncoveredMira(string flat)
        {
            for (int start = 0; start < flat.Length; start++)
            {
                if (MatchAliasAt(flat, start, "mirinh")) return true;
                if (!MatchAliasAt(flat, start, "mira")) continue;
                bool covered = false;
                foreach (string allowed in MiraWhitelist)
                    if (MatchAliasAt(flat, start, allowed))
                    {
                        covered = true;
                        break;
                    }
                if (!covered) return true;
            }
            return false;
        }

        // Token começando por "mira"/"mirinh" sem ser exatamente
        // palavra da whitelist do botão (alias por caractere):
        // "mir@ar"/"mira@r"/"m|irar"/"miradae" (miradæ) são a
        // mira; "mirar"/"mir@r"/"m1rar"/"mirada" são o botão.
        // Símbolo/dígito nas pontas é só enfeite ("|mirar"/
        // "mirar!" passam; "|mira" não).
        private static bool TokenIsUncoveredMira(string token)
        {
            int start = 0;
            int end = token.Length;
            while (start < end && IsLeetSymbol(token[start])) start++;
            while (end > start &&
                   (char.IsDigit(token[end - 1]) ||
                    IsLeetSymbol(token[end - 1]))) end--;
            if (end <= start) return false;
            string word = token.Substring(start, end - start);
            if (!MatchAliasAt(word, 0, "mira") &&
                !MatchAliasAt(word, 0, "mirinh"))
                return false;
            foreach (string allowed in MiraWhitelist)
                if (ExactAliasMatch(word, allowed)) return false;
            return true;
        }

        private static bool ContainsAlias(string flat, string term)
        {
            for (int start = 0; start < flat.Length; start++)
                if (MatchAliasAt(flat, start, term)) return true;
            return false;
        }

        private static bool MatchAliasAt(string flat, int start,
            string term)
        {
            var positions =
                new System.Collections.Generic.HashSet<int> { start };
            foreach (char termChar in term)
            {
                var next =
                    new System.Collections.Generic.HashSet<int>();
                foreach (int pos in positions)
                {
                    for (int p = pos; p < flat.Length; p++)
                    {
                        if (CharMatchesAlias(flat[p], termChar))
                            next.Add(p + 1);
                        if (!IsLeetSymbol(flat[p])) break;
                    }
                }
                if (next.Count == 0) return false;
                positions = next;
            }
            return positions.Count > 0;
        }

        private static bool TokenMatchesSight(string word)
        {
            if (ExactAliasMatch(word, "sight") ||
                ExactAliasMatch(word, "sights"))
                return true;
            int end = word.Length;
            while (end > 0 && (char.IsDigit(word[end - 1]) ||
                   IsLeetSymbol(word[end - 1]))) end--;
            if (end == word.Length) return false;
            string stripped = word.Substring(0, end);
            return ExactAliasMatch(stripped, "sight") ||
                   ExactAliasMatch(stripped, "sights");
        }

        private static bool ExactAliasMatch(string word, string term)
        {
            if (word.Length != term.Length) return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(word[i], term[i])) return false;
            return true;
        }

        private static char NormalizeGluedChar(char c)
        {
            if (IsLeetSymbol(c) || char.IsDigit(c) ||
                IsAmbiguousPlaceholder(c))
                return c;
            return NormalizeIdChar(c);
        }

        private static char NormalizeIdChar(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case 'á': case 'à': case 'â': case 'ã': case 'ä':
                    return 'a';
                case 'é': case 'è': case 'ê': case 'ë': return 'e';
                case 'í': case 'ì': case 'î': case 'ï': return 'i';
                case 'ó': case 'ò': case 'ô': case 'õ': case 'ö':
                    return 'o';
                case 'ú': case 'ù': case 'û': case 'ü': return 'u';
                case 'ç': return 'c';
                case 'ñ': return 'n';
                default: return char.ToLowerInvariant(c);
            }
        }

        private static string NormalizeIdText(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char raw = text[i];
                if (char.IsHighSurrogate(raw) &&
                    i + 1 < text.Length &&
                    char.IsLowSurrogate(text[i + 1]))
                {
                    int cp = char.ConvertToUtf32(raw, text[i + 1]);
                    char math = MathAlphanumeric(cp);
                    if (math != '\0')
                    {
                        sb.Append(math);
                        i++;
                        continue;
                    }
                }
                AppendNormalizedChar(sb, raw);
            }
            string decomposed = sb.ToString()
                .Normalize(NormalizationForm.FormKD);
            var clean = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                UnicodeCategory category =
                    CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark ||
                    category == UnicodeCategory.EnclosingMark)
                    continue;
                AppendNormalizedChar(clean, c);
            }
            return clean.ToString();
        }

        private static char MathAlphanumeric(int codePoint)
        {
            if (codePoint >= 0x1D400 && codePoint <= 0x1D6A3)
            {
                int idx = (codePoint - 0x1D400) % 52;
                return (char)(idx < 26 ? 'A' + idx : 'a' + idx - 26);
            }
            if (codePoint >= 0x1D7CE && codePoint <= 0x1D7FF)
                return (char)('0' + (codePoint - 0x1D7CE) % 10);
            // Dotless i/j matemático e grego matemático (𝛼/𝜇/𝜌/
            // 𝜒/𝜂...): sem isto o par de surrogates era descartado
            // do texto plano e "𝜇ira" passava. Blocos de estilo
            // de 58 (maiúsculas, minúsculas, símbolos) a partir de
            // 1D6A8; a letra devolvida é a mesma imitação latina/
            // placeholder do mapa BMP (μ/γ/η/ν/р/с/σ/υ/φ/х/ω).
            if (codePoint == 0x1D6A4) return 'i';
            if (codePoint == 0x1D6A5) return 'j';
            if (codePoint >= 0x1D6A8 && codePoint <= 0x1D7C9)
            {
                const string greek =
                    "ab\u03B3de" + "z\u03B7oikl" + "\u03BC\u03BD" +
                    "eo" + "n\u0440o\u03C3t" + "\u03C5\u03C6" +
                    "\u0445y\u03C9" + "\0" +
                    "ab\u03B3de" + "z\u03B7oikl" + "\u03BC\u03BD" +
                    "eo" + "n\u0440\u0441\u03C3t" + "\u03C5\u03C6" +
                    "\u0445y\u03C9" + "deok\u03C6\u0440\u03C9";
                return greek[(codePoint - 0x1D6A8) % 58];
            }
            // Letra parentesada astral (🄐-🄩) e dígito com
            // ponto/vírgula/cercado astral: idem cercada do BMP,
            // "🄼ira" não pode depender do FormKD do runtime.
            if (codePoint >= 0x1F110 && codePoint <= 0x1F129)
                return (char)('A' + codePoint - 0x1F110);
            if (codePoint == 0x1F12A) return 'S';
            if (codePoint == 0x1F12B) return 'C';
            if (codePoint == 0x1F12C) return 'R';
            if (codePoint >= 0x1F100 && codePoint <= 0x1F10A)
                return (char)('0' + Math.Max(0,
                    codePoint - 0x1F101));
            if (codePoint >= 0x1F10B && codePoint <= 0x1F10D)
                return '0';
            // Cercadas/quadradas/regionais astrais: sem isto o par
            // de surrogates quebrava o token e "🄼ira"/"🇲ira"
            // passavam com o resto ASCII inocente.
            if ((codePoint >= 0x1F130 && codePoint <= 0x1F149) ||
                (codePoint >= 0x1F150 && codePoint <= 0x1F169) ||
                (codePoint >= 0x1F170 && codePoint <= 0x1F189) ||
                (codePoint >= 0x1F1E6 && codePoint <= 0x1F1FF))
            {
                int start = codePoint >= 0x1F1E6 ? 0x1F1E6 :
                    codePoint >= 0x1F170 ? 0x1F170 :
                    codePoint >= 0x1F150 ? 0x1F150 : 0x1F130;
                return (char)('A' + codePoint - start);
            }
            return '\0';
        }

        private static bool IsLeetSymbol(char c)
        {
            switch (c)
            {
                case '@': case '$': case '!': case '+':
                case '\u20AC': case '|': case '(': case '<':
                case '#': case '\u00A3': case '\u00A2':
                case '\u00A5': case '\u00A7':
                // Símbolo com desenho de letra (©/®, letterlike
                // ℗/ℛ/℡/ℼ e moeda ₡/₥/₦/₧/₨/₪/₮/₱/₲/₳/₵/₷/₹/₺/
                // ₼/₽/₾/₿): o FormKD do Mono não desfaz nenhum e,
                // fora da tabela, ele era descartado do texto
                // plano e o termo quebrava ("©rosshair"/"mi®a"/
                // "₥ira"/"aim₧oint" nasciam como zona morta).
                // Como símbolo leet ele vale a letra no alias E
                // pode ser só separador na leitura partida do
                // "sight" — mapear p/ letra no normalizador
                // perderia a segunda leitura.
                case '\u00A9': case '\u00AE':
                case '\u2117': case '\u211B': case '\u211C':
                case '\u211D': case '\u2121': case '\u213C':
                case '\u20A1': case '\u20A2': case '\u20A3':
                case '\u20A4': case '\u20A5': case '\u20A6':
                case '\u20A7': case '\u20A8': case '\u20A9':
                case '\u20AA': case '\u20AB': case '\u20AD':
                case '\u20AE': case '\u20B1': case '\u20B2':
                case '\u20B3': case '\u20B5': case '\u20B7':
                case '\u20B8': case '\u20B9': case '\u20BA':
                case '\u20BC': case '\u20BD': case '\u20BE':
                case '\u20BF': case '\u20AF': case '\u20B4':
                case '\u20B6': case '\u00B0': case '\u00D7':
                case '\u2715': case '\u2716': case '\u2573':
                case '\u2717': case '\u2718': case '\u212E':
                case '\u2139': case '\uE000': case '\uE001':
                case '\uE002':
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsAmbiguousPlaceholder(char c)
        {
            switch (c)
            {
                case '\u03BC': case '\u03C5': case '\u0440':
                case '\u0441': case '\u0445': case '\u043D':
                case '\u0397': case '\u03B7': case '\u03BD':
                case '\u0438': case '\u03FA': case '\u0552':
                case '\u0433': case '\u043B': case '\u03B3':
                case '\u03C3': case '\u03C9': case '\u0578':
                case '\u057D': case '\u0574': case '\u03C6':
                case '\u0263':
                    return true;
                default:
                    return false;
            }
        }

        private static bool CharMatchesAlias(char c, char termChar)
        {
            if (c == termChar) return true;
            switch (c)
            {
                case '0': return termChar == 'o';
                case '1': case '!': case '|':
                    return termChar == 'i' || termChar == 'l';
                case '2': return termChar == 'z';
                case '3': case '\u20AC': return termChar == 'e';
                case '4': case '@': return termChar == 'a';
                case '5': case '$': case '\u00A7':
                    return termChar == 's';
                case '6': return termChar == 'g';
                case '7': return termChar == 't' || termChar == 'l';
                case '8': return termChar == 'b';
                case '9': return termChar == 'g' || termChar == 'q';
                case '+': return termChar == 't';
                case '(': case '<': case '\u00A2':
                    return termChar == 'c';
                case '#': return termChar == 'h';
                case '\u00A3': case '\u20A4': case '\u20BE':
                    return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                case '\u00A9': case '\u20A1': case '\u20A2':
                case '\u20B5':
                    return termChar == 'c';
                case '\u00AE': case '\u211B': case '\u211C':
                case '\u211D': case '\u20A8': case '\u20B9':
                    return termChar == 'r';
                case '\u2117': case '\u20A7': case '\u20B1':
                    return termChar == 'p';
                case '\u213C': // ℼ pi: p de aimpoint, o de crosshair
                    return termChar == 'p' || termChar == 'o';
                case '\u20BD': // ₽: p e r
                    return termChar == 'p' || termChar == 'r';
                case '\u2121': case '\u20AE': case '\u20B8':
                case '\u20BA':
                    return termChar == 't';
                case '\u20A3': return termChar == 'f';
                case '\u20A5': case '\u20BC':
                    return termChar == 'm';
                case '\u20A6': return termChar == 'n';
                case '\u20A9': return termChar == 'w';
                case '\u20AA': case '\u20B7':
                    return termChar == 's';
                case '\u20AB': case '\u20AF':
                    return termChar == 'd';
                case '\u20B4': return termChar == 'h';
                case '\u20B6': return termChar == 'l';
                case '\u20AD': return termChar == 'k';
                case '\u20B2': return termChar == 'g';
                case '\u20B3': return termChar == 'a';
                case '\u20BF': return termChar == 'b';
                case '\u00B0': return termChar == 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    return termChar == 'x';
                case '\u212E': return termChar == 'e';
                case '\u2139': return termChar == 'i' || termChar == 'l';
                case '\uE000': return termChar == 'x';
                // ℼ: p/o das alças e n do π que o FormKD gera
                // nas outras frentes ("miriℼha"/"aimpoiℼt").
                case '\uE001':
                    return termChar == 'p' || termChar == 'o' ||
                           termChar == 'n';
                // ꓦ Lisu: glifo V, som HA — vale v E h
                // ("ꓦibracao"/"crossꓦair" não escapam).
                case '\uE002':
                    return termChar == 'v' || termChar == 'h';
                case '\u03C6': // φ/ф sentinela: o e p
                    return termChar == 'o' || termChar == 'p';
                case '\u03BC': // μ
                    return termChar == 'm' || termChar == 'u';
                case '\u03C5': case '\u0443': // υ / у
                    return termChar == 'u' || termChar == 'y';
                case '\u0440': case '\u03C1': // р / ρ
                    return termChar == 'p' || termChar == 'r';
                case '\u0441': // с / ς / ϲ
                    return termChar == 'c' || termChar == 's';
                case '\u0445': case '\u03C7': // х / χ
                    return termChar == 'x' || termChar == 'h';
                case '\u043D': // н
                    return termChar == 'h' || termChar == 'n';
                case '\u0397': case '\u03B7': // Η/η = h/n
                    return termChar == 'h' || termChar == 'n';
                case '\u03FA': // Ϻ san = c/s (alças) e m (loja)
                    return termChar == 'c' || termChar == 's' ||
                           termChar == 'm';
                case '\u0552': // Ւ = v (catálogo/alças) e w (loja)
                    return termChar == 'v' || termChar == 'w';
                case '\u03BD': // ν
                    return termChar == 'v' || termChar == 'n';
                case '\u0438': // и = i/n/u (loja: itálico imita u)
                    return termChar == 'i' || termChar == 'n' ||
                           termChar == 'u';
                case '\u0433': // г
                    return termChar == 'r' || termChar == 'g';
                case '\u043B': // л
                    return termChar == 'l' || termChar == 'n';
                case '\u03B3': // γ
                    return termChar == 'r' || termChar == 'y';
                case '\u03C3': // σ
                    return termChar == 'o' || termChar == 's';
                case '\u03C9': // ω
                    return termChar == 'w' || termChar == 'o';
                case '\u0578': // ո = n/u/o (loja)
                    return termChar == 'n' || termChar == 'u' ||
                           termChar == 'o';
                case '\u057D': // ս
                    return termChar == 'u' || termChar == 's';
                case '\u0574': // մ
                    return termChar == 'm' || termChar == 'u';
                case '\u0263': // ɣ = r/g (loja)
                    return termChar == 'r' || termChar == 'g';
                default: return false;
            }
        }

        private static void AppendNormalizedChar(StringBuilder sb, char c)
        {
            // Filler invisível de categoria LETRA (Hangul filler
            // U+115F/U+1160/U+3164/U+FFA0, braille em branco
            // U+2800): entrava no texto plano e quebrava o termo
            // ("miㅤra" nascia como item; loja/alças já descartam).
            if (c == '\u115F' || c == '\u1160' || c == '\u3164' ||
                c == '\uFFA0' || c == '\u2800')
                return;
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            // Dígito decimal de outro sistema (١٢٣, १२३...): o
            // valor é o mesmo dígito ASCII p/ leet/sufixo.
            if (category == UnicodeCategory.DecimalDigitNumber)
            {
                int digit = CharUnicodeInfo.GetDigitValue(c);
                if (digit >= 0 && digit <= 9)
                {
                    sb.Append((char)('0' + digit));
                    return;
                }
            }
            // Dígito cercado do BMP (①-⑨, ⓪, ❶-❾...): o FormKD
            // decompõe em alguns runtimes e não em outros (Mono);
            // mapear à mão p/ "m①ra" não depender do runtime.
            if (c >= '\u2460' && c <= '\u2468')
            {
                sb.Append((char)('1' + (c - '\u2460')));
                return;
            }
            if (c == '\u24EA')
            {
                sb.Append('0');
                return;
            }
            if (c >= '\u2776' && c <= '\u277E')
            {
                sb.Append((char)('1' + (c - '\u2776')));
                return;
            }
            if (c >= '\u2780' && c <= '\u2788')
            {
                sb.Append((char)('1' + (c - '\u2780')));
                return;
            }
            if (c >= '\u278A' && c <= '\u2792')
            {
                sb.Append((char)('1' + (c - '\u278A')));
                return;
            }
            // Letra cercada/parentesada do BMP (ⓜⓘⓡⓐ, ⒨⒤⒭⒜,
            // Ⓐ-Ⓩ): idem dígito cercado — loja/alças já mapeavam à
            // mão e a fachada dependia do FormKD do runtime.
            if (c >= '\u24B6' && c <= '\u24CF')
            {
                sb.Append((char)('A' + (c - '\u24B6')));
                return;
            }
            if (c >= '\u24D0' && c <= '\u24E9')
            {
                sb.Append((char)('a' + (c - '\u24D0')));
                return;
            }
            if (c >= '\u249C' && c <= '\u24B5')
            {
                sb.Append((char)('a' + (c - '\u249C')));
                return;
            }
            // Dígito sobrescrito/subscrito/parentesado/com ponto/
            // duplamente cercado (¹₁⑴⒈⓵⓿ e os de dois dígitos
            // ⑽-⒇/⒑-⒛/⓾): o FormKD do Mono decompõe uns e não
            // outros ("m⑴ra"/"mir⓸"/"sigh⓻" escapavam; loja/
            // alças já mapeiam à mão).
            if (c == '\u2070' || c == '\u2080' || c == '\u24FF')
            {
                sb.Append('0');
                return;
            }
            if (c == '\u00B9')
            {
                sb.Append('1');
                return;
            }
            if (c == '\u00B2' || c == '\u00B3')
            {
                sb.Append((char)('0' + (c - '\u00B0')));
                return;
            }
            if (c >= '\u2074' && c <= '\u2079')
            {
                sb.Append((char)('4' + (c - '\u2074')));
                return;
            }
            if (c >= '\u2081' && c <= '\u2089')
            {
                sb.Append((char)('1' + (c - '\u2081')));
                return;
            }
            if (c >= '\u2474' && c <= '\u247C')
            {
                sb.Append((char)('1' + (c - '\u2474')));
                return;
            }
            if (c >= '\u2488' && c <= '\u2490')
            {
                sb.Append((char)('1' + (c - '\u2488')));
                return;
            }
            if (c >= '\u24F5' && c <= '\u24FD')
            {
                sb.Append((char)('1' + (c - '\u24F5')));
                return;
            }
            if (c >= '\u247D' && c <= '\u2487')
            {
                sb.Append(10 + (c - '\u247D'));
                return;
            }
            if (c >= '\u2491' && c <= '\u249B')
            {
                sb.Append(10 + (c - '\u2491'));
                return;
            }
            if (c == '\u24FE')
            {
                sb.Append("10");
                return;
            }
            // Símbolo de letra (ℯ=e, ℴ=o, ℊ=g): idem, sem
            // depender do FormKD ("ℊunsight" é a mira).
            if (c == '\u212F')
            {
                sb.Append('e');
                return;
            }
            if (c == '\u2134')
            {
                sb.Append('o');
                return;
            }
            if (c == '\u210A')
            {
                sb.Append('g');
                return;
            }
            // Cherokee minúsculo (ꭰ-ꮿ) é a forma pequena da
            // maiúscula (Ꭰ-Ᏼ): converte p/ a maiúscula e o mapa
            // abaixo decide a latina que ela imita (alças).
            if (c >= '\uAB70' && c <= '\uABBF')
                c = (char)(c - 0xAB70 + 0x13A0);
            switch (c)
            {
                case '\u0430': case '\u0410':
                case '\u03B1': case '\u0391':
                case '\u0251': case '\u0250': case '\u1D00':
                case '\u1D2C': case '\u1D43': case '\u2090':
                case '\u2C6D': case '\u2C6F': case '\u2C70':
                case '\u2C80': case '\u2C81':
                case '\u0561': case '\u0531': case '\u13AA':
                // Lisu ꓮ (glifo A): sem ele "ꓟꓲꓣꓮ" (MIRA visual)
                // e crosshair/skill/pet em Lisu escapavam — o mapa
                // tinha M/I/C/S/O/P/T/L/N/G de Lisu, mas não os
                // glifos A/B/D/E/F/H/K/R/U/X/Y que os termos
                // proibidos usam (ꓐ/ꓓ/ꓰ/ꓝ/ꓧ/ꓗ/ꓣ/ꓴ/ꓫ/ꓬ
                // nos grupos abaixo; glifos conferidos na fonte).
                case '\u0252': case '\u00AA': case '\uA4EE':
                    sb.Append('a'); break;
                case '\u00E6': case '\u00C6': case '\u1D01':
                    sb.Append("ae"); break;
                case '\u0432': case '\u0412':
                case '\u03B2': case '\u0392':
                case '\u0299': case '\u1D03': case '\u1D47':
                case '\u13CF': case '\uA4D0':
                    sb.Append('b'); break;
                case '\u1D04': case '\u1D9C':
                case '\u2CA4': case '\u2CA5': case '\u13DF':
                case '\u0186': case '\u0188': case '\u0187':
                case '\u2183': case '\u2184': case '\uA4DA':
                case '\u216D': case '\u217D':
                    sb.Append('c'); break;
                // с/ς/ϲ: placeholder ambíguo c/s.
                case '\u0441': case '\u0421':
                case '\u03C2': case '\u03F2': case '\u03F9':
                    sb.Append('\u0441'); break;
                case '\u0111': case '\u0110':
                case '\u0434': case '\u0414':
                case '\u03B4': case '\u0394':
                case '\u00F0': case '\u00D0':
                case '\u1D05': case '\u1D06': case '\u1D30':
                case '\u1D48': case '\u13A0':
                case '\u216E': case '\u217E': case '\uA4D3':
                    sb.Append('d'); break;
                case '\u0435': case '\u0415':
                case '\u0454': case '\u0404':
                case '\u044D': case '\u042D':
                case '\u03B5': case '\u0395': case '\u03F5':
                case '\u0258': case '\u0259': case '\u025A':
                case '\u025B': case '\u025C': case '\u01DD':
                case '\u1D07': case '\u1D08': case '\u1D31':
                case '\u1D49': case '\u2091':
                case '\u2C88': case '\u2C89': case '\u2C7B':
                case '\u0565': case '\u0567': case '\u13AC':
                case '\u0190': case '\u029A': case '\uA4F0':
                    sb.Append('e'); break;
                case '\u0192': case '\uA730': case '\u1D4A':
                case '\uA4DD':
                    sb.Append('f'); break;
                case '\u0261': case '\u0262': case '\u0581':
                case '\u1D33': case '\u1D4D': case '\u13A6':
                case '\u0193': case '\u0260': case '\uA4D6':
                    sb.Append('g'); break;
                // г: placeholder ambíguo r/g.
                case '\u0433': case '\u0413':
                    sb.Append('\u0433'); break;
                // γ: placeholder ambíguo r/y.
                case '\u03B3': case '\u0393':
                    sb.Append('\u03B3'); break;
                case '\u04BB': case '\u04BA':
                case '\u0570': case '\u0540': case '\u029C':
                case '\u0126': case '\u0127': case '\u02B0':
                case '\u2095': case '\u13BB': case '\u0266':
                case '\uA4E7':
                    sb.Append('h'); break;
                // ꓦ: sentinela ambígua v/h (ver CharMatchesAlias).
                case '\uA4E6':
                    sb.Append('\uE002'); break;
                // Η/η: placeholder ambíguo h/n ("sigηt" com η=h
                // escapava com a leitura única η=n; alças idem).
                case '\u0397': case '\u03B7':
                    sb.Append('\u03B7'); break;
                // н: placeholder ambíguo h/n.
                case '\u043D': case '\u041D':
                    sb.Append('\u043D'); break;
                case '\u0131':
                case '\u0456': case '\u0406':
                case '\u0457': case '\u0407':
                case '\u03B9': case '\u0399':
                case '\u0268': case '\u0269': case '\u026A':
                case '\u0196': case '\u0197':
                case '\u1D09': case '\u1D7B': case '\u1D35':
                case '\u2071': case '\u1D62':
                case '\u2C92': case '\u2C93':
                case '\u056B': case '\u13A5':
                case '\u04C0': case '\u04CF': case '\uA4F2':
                case '\u2160': case '\u2170':
                    sb.Append('i'); break;
                // и: placeholder ambíguo i/n.
                case '\u0438': case '\u0418':
                    sb.Append('\u0438'); break;
                case '\u0133': case '\u0132':
                    sb.Append("ij"); break;
                case '\u0458': case '\u0408':
                case '\u03F3': case '\u1D0A': case '\u1D7C':
                case '\u1D36': case '\u02B2': case '\u2C7C':
                case '\u13D9':
                    sb.Append('j'); break;
                case '\u03BA': case '\u039A':
                case '\u043A': case '\u041A':
                case '\u1D0B': case '\u1D37': case '\u1D4F':
                case '\u2096': case '\u2C94': case '\u2C95':
                case '\u056F': case '\u13E6': case '\uA4D7':
                    sb.Append('k'); break;
                case '\u0142': case '\u0141':
                case '\u0285': case '\u2113':
                case '\u029F': case '\u1D0C': case '\u1D38':
                case '\u02E1': case '\u2097':
                case '\u056C': case '\u13DE':
                case '\u019A': case '\u026D': case '\uA4E1':
                case '\u03BB': case '\u216C': case '\u217C':
                    sb.Append('l'); break;
                // л: placeholder ambíguo l/n.
                case '\u043B': case '\u041B':
                    sb.Append('\u043B'); break;
                case '\u043C': case '\u041C':
                case '\u039C': case '\u0271': case '\u026F':
                case '\u1D0D': case '\u1D39': case '\u1D50':
                case '\u2098': case '\u2C6E':
                case '\u2C98': case '\u2C99': case '\u13B7':
                case '\uA4DF': case '\u0270':
                case '\u216F': case '\u217F':
                    sb.Append('m'); break;
                // μ/µ: placeholder ambíguo m/u.
                case '\u03BC': case '\u00B5':
                    sb.Append('\u03BC'); break;
                // մ: placeholder ambíguo m/u.
                case '\u0574': case '\u0544':
                    sb.Append('\u0574'); break;
                case '\u03C0': case '\u03A0':
                case '\u043F': case '\u041F':
                case '\u0274': case '\u1D0E': case '\u1D28':
                case '\u1D2B': case '\u1D3A': case '\u207F':
                case '\u2099': case '\u0576':
                case '\u2C9A': case '\u2C9B': case '\u13C1':
                case '\u014A': case '\u014B':
                case '\u019D': case '\u019E':
                case '\u0272': case '\u0273': case '\uA4E0':
                    sb.Append('n'); break;
                // ν: placeholder ambíguo v/n.
                case '\u03BD': case '\u039D':
                    sb.Append('\u03BD'); break;
                // ո: placeholder ambíguo n/u.
                case '\u0578': case '\u0548':
                    sb.Append('\u0578'); break;
                case '\u00F8': case '\u00D8':
                case '\u00BA': case '\u0264':
                case '\u043E': case '\u041E':
                case '\u03BF': case '\u039F':
                case '\u03B8': case '\u0398':
                case '\u0275': case '\u0254': case '\u1D0F':
                case '\u1D10': case '\u1D3C': case '\u1D52':
                case '\u2092': case '\u0585': case '\u0555':
                case '\u2C9E': case '\u2C9F': case '\u13A3':
                case '\u019F': case '\u2126': case '\uA4F3':
                    sb.Append('o'); break;
                // σ/Σ: placeholder ambíguo o/s.
                case '\u03C3': case '\u03A3':
                    sb.Append('\u03C3'); break;
                // ω/Ω: placeholder ambíguo w/o.
                case '\u03C9': case '\u03A9':
                    sb.Append('\u03C9'); break;
                case '\u0153': case '\u0152': case '\u0276':
                    sb.Append("oe"); break;
                case '\u1D18': case '\u1D29': case '\u1D7D':
                case '\u1D3E': case '\u1D56': case '\u209A':
                case '\u0584': case '\u057A':
                case '\u2CA2': case '\u2CA3':
                case '\u00FE': case '\u00DE': case '\u13E2':
                case '\uA4D1':
                    sb.Append('p'); break;
                // р/ρ: placeholder ambíguo p/r.
                case '\u0440': case '\u0420':
                case '\u03C1': case '\u03A1': case '\u03F1':
                    sb.Append('\u0440'); break;
                case '\u044F': case '\u042F':
                case '\u0279': case '\u0280': case '\u0281':
                case '\u1D19': case '\u1D1A':
                case '\u1D26': case '\u1D3F': case '\u02B3':
                case '\u1D63': case '\u0580': case '\u13A1':
                case '\u01A6':
                case '\u027C': case '\u027D': case '\u027E':
                case '\uA4E3':
                    sb.Append('r'); break;
                case '\u0455': case '\u0405':
                case '\u017F': case '\u0282': case '\u0283':
                case '\uA731': case '\u02E2': case '\u209B':
                case '\u13CD':
                case '\u01A7': case '\u01A8': case '\u01A9':
                case '\uA4E2':
                    sb.Append('s'); break;
                case '\u00DF':
                    sb.Append("ss"); break;
                case '\u0442': case '\u0422':
                case '\u03C4': case '\u03A4':
                case '\u0288': case '\u0287': case '\u1D1B':
                case '\u1D40': case '\u1D57': case '\u209C':
                case '\u0166': case '\u0167':
                case '\u057F': case '\u2CA6': case '\u2CA7':
                case '\u01AC': case '\u01AD': case '\u01AE':
                case '\uA4D4': case '\u13A2':
                    sb.Append('t'); break;
                case '\u0289': case '\u028A':
                case '\u1D1C': case '\u1D7E': case '\u1D1D':
                case '\u1D41': case '\u1D58': case '\u1D64':
                case '\u13ED': case '\u01B1': case '\uA4F4':
                    sb.Append('u'); break;
                // υ/у: placeholder ambíguo u/y.
                case '\u03C5': case '\u03A5': case '\u03D2':
                case '\u0443': case '\u0423':
                    sb.Append('\u03C5'); break;
                // ս: placeholder ambíguo u/s.
                case '\u057D': case '\u054D':
                    sb.Append('\u057D'); break;
                case '\u028B': case '\u028C': case '\u1D20':
                case '\u1D65': case '\u057E': case '\u13E4':
                case '\u2164': case '\u2174':
                    sb.Append('v'); break;
                case '\u0448': case '\u0428':
                case '\u0449': case '\u0429':
                case '\u1D21': case '\u1D42': case '\u02B7':
                case '\u0582': case '\u13B3':
                    sb.Append('w'); break;
                case '\u2CAC': case '\u2CAD':
                case '\u02E3': case '\u2093':
                case '\u2169': case '\u2179': case '\uA4EB':
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    // Sentinela x das alças, não a letra x: como
                    // símbolo-leet ele também pode ser só separador
                    // inserido ("mi×ra" -> só-letras "mira"), leitura
                    // que mapear p/ 'x' perdia.
                    sb.Append('\uE000'); break;
                // х/χ: placeholder ambíguo x/h.
                case '\u0445': case '\u0425':
                case '\u03C7': case '\u03A7':
                    sb.Append('\u0445'); break;
                case '\u028F': case '\u1D7F': case '\u02B8':
                case '\u0575': case '\u2CA8': case '\u2CA9':
                case '\u13EF': case '\uA4EC':
                    sb.Append('y'); break;
                case '\u03B6': case '\u0396': case '\u1D22':
                case '\u0292': case '\u1DBB': case '\u13C3':
                    sb.Append('z'); break;
                // Símbolo vertical disfarçado de i/l ("m¡ra",
                // "m│ra", "retic│e"): sem mapear, ele era descartado
                // do texto plano e o termo quebrava — o controlador
                // já barrava e a fachada não. Vira o '|' leet, que
                // CharMatchesAlias lê como i E l e o MatchAliasAt
                // também pode pular como separador.
                case '\u00A1': case '\u00A6': case '\u2502':
                case '\u01C0': case '\u01C1': case '\u2223':
                case '\u2758':
                    sb.Append('|'); break;
                // União com as alças: armênio/copta que a fachada
                // não tinha e sentinelas de símbolo-letra
                // (ℛ/ℜ/ℝ/₨ -> ®=r, ℡ -> +=t, ℼ -> p/o,
                // φ/ф -> o/p) p/ o CharMatchesAlias decidir.
                case '\u0535': case '\u0537':
                    sb.Append('e'); break;
                case '\u053B': sb.Append('i'); break;
                case '\u053F': sb.Append('k'); break;
                case '\u053C': case '\u2C96': case '\u2C97':
                    sb.Append('l'); break;
                case '\u0546': sb.Append('n'); break;
                case '\u2CB0': case '\u2CB1':
                    sb.Append('o'); break;
                case '\u054A': case '\u2CA0': case '\u2CA1':
                    sb.Append('p'); break;
                case '\u054C': case '\u0550':
                    sb.Append('r'); break;
                case '\u054F': sb.Append('t'); break;
                case '\u054E': sb.Append('v'); break;
                // Ւ: placeholder ambíguo v/w (loja lê w).
                case '\u0552': sb.Append('\u0552'); break;
                // Ϻ/ϻ san: placeholder ambíguo c/s/m; ϼ: ρ p/r.
                case '\u03FA': case '\u03FB':
                    sb.Append('\u03FA'); break;
                case '\u03FC': sb.Append('\u0440'); break;
                case '\u0545': sb.Append('y'); break;
                case '\u211B': case '\u211C': case '\u211D':
                case '\u20A8':
                    sb.Append('\u00AE'); break;
                case '\u2121': sb.Append('+'); break;
                // ℹ vale i E l (alças): sentinela '|' p/ o
                // CharMatchesAlias testar as duas ("reticℹe").
                case '\u2139': sb.Append('|'); break;
                // °=o e ℮=e como dígito (0/3, alças): a leitura
                // substituição vale pelo alias e a inserida some
                // no só-letras ("mi°ra"/"r℮ticle" não escapam).
                case '\u00B0': sb.Append('0'); break;
                case '\u212E': sb.Append('3'); break;
                // ɣ placeholder ambíguo r/g (loja), não só r.
                case '\u0263': sb.Append('\u0263'); break;
                case '\u213C': sb.Append('\uE001'); break;
                case '\u03C6': case '\u03A6':
                case '\u0444': case '\u0424':
                    sb.Append('\u03C6'); break;
                // União com loja/alças (auditoria: o catálogo era
                // o elo fraco — estes homóglifos já barravam nas
                // outras frentes e aqui nasciam como item): letra
                // latina estendida/IPA/modificadora/combinante,
                // small caps, letterlike, símbolo matemático,
                // grego/cirílico/armênio restantes e numeral
                // romano composto (ⅱ=ii em "skⅱl"). Agrupado pela
                // letra imitada; placeholder ambíguo idem acima.
                case '\u0417': case '\u0437':
                    sb.Append('3'); break;
                case '\u0427': case '\u0447':
                    sb.Append('4'); break;
                case '\u023A': case '\u0363': case '\u039B': case '\u1D8F':
                case '\u1DF2': case '\u212B': case '\u2200': case '\u2C65':
                case '\uAB31':
                    sb.Append('a'); break;
                case '\u042C': case '\u044C': case '\u1D2E': case '\u1D5D':
                case '\u1D66': case '\u212C':
                    sb.Append('b'); break;
                case '\u023B': case '\u023C': case '\u0255': case '\u0368':
                case '\u03F6': case '\u03FD': case '\u03FE': case '\u03FF':
                case '\u0551': case '\u1DD7': case '\u2102': case '\u212D':
                case '\u2282': case '\uA792': case '\uA793': case '\uA794':
                case '\uA7C4': case '\uA7F2':
                    sb.Append('c'); break;
                case '\u018A': case '\u018B': case '\u018C': case '\u0221':
                case '\u0256': case '\u0257': case '\u0369': case '\u1D5F':
                case '\u1D6D': case '\u1D81': case '\u1D91': case '\u20AF':
                case '\u2145': case '\u2146': case '\u2202': case '\uA7C7':
                case '\uA7C8':
                    sb.Append('d'); break;
                case '\u0246': case '\u0247': case '\u0364': case '\u039E':
                case '\u03BE': case '\u1D92': case '\u2107': case '\u2130':
                case '\u2147': case '\u2203': case '\u2208': case '\u2C78':
                case '\uAB32': case '\uAB34':
                    sb.Append('e'); break;
                case '\u0556': case '\u0586': case '\u1DA0': case '\u2131':
                case '\u214E': case '\uA7F3':
                    sb.Append('f'); break;
                case '\u01E4': case '\u01E5': case '\u029B': case '\u1D83':
                case '\u1DDA': case '\u1DDB': case '\u2141': case '\uA7A0':
                case '\uA7A1':
                    sb.Append('g'); break;
                case '\u036A': case '\u1D34': case '\u210B':
                case '\u210C': case '\u210D': case '\u210E': case '\u2C67':
                case '\u2C68': case '\u2C8E': case '\u2C8F': case '\uA795':
                case '\uA7AA':
                    sb.Append('h'); break;
                case '\u0365': case '\u1D96': case '\u2110': case '\u2111':
                case '\u2129': case '\u2148': case '\uA7AE': case '\uA7FE':
                    sb.Append('i'); break;
                case '\u2161': case '\u2171':
                    sb.Append("ii"); break;
                case '\u2162': case '\u2172':
                    sb.Append("iii"); break;
                case '\u2163': case '\u2173':
                    sb.Append("iv"); break;
                case '\u2168': case '\u2178':
                    sb.Append("ix"); break;
                case '\u2149':
                    sb.Append('j'); break;
                case '\u0198': case '\u0199': case '\u1D84': case '\u1DDC':
                case '\u212A': case '\u2C69': case '\u2C6A': case '\uA740':
                case '\uA741': case '\uA742': case '\uA743': case '\uA744':
                case '\uA745': case '\uA7A2': case '\uA7A3':
                    sb.Append('k'); break;
                case '\u0234': case '\u023D': case '\u026B': case '\u026C':
                case '\u1D85': case '\u1DDD': case '\u1DDE': case '\u1DEC':
                case '\u2112': case '\u2142': case '\u2143':
                case '\u2C60': case '\u2C61': case '\u2C62': case '\uA748':
                case '\uA749': case '\uA78E': case '\uA7AD': case '\uAB37':
                case '\uAB38': case '\uAB39':
                    sb.Append('l'); break;
                case '\u036B': case '\u1D6F': case '\u1D86': case '\u1DDF':
                case '\u2133': case '\uAB3A':
                    sb.Append('m'); break;
                case '\u0149': case '\u0220': case '\u0235': case '\u1D70':
                case '\u1D87': case '\u1DE0': case '\u1DE1': case '\u2115':
                case '\u220F': case '\u2229': case '\uA790': case '\uA791':
                case '\uA7A4': case '\uA7A5': case '\uAB3B':
                    sb.Append('n'); break;
                case '\u0366': case '\u03F4': case '\u1DED': case '\u1DF3':
                case '\u2C7A': case '\uA74A': case '\uA74B': case '\uA74C':
                case '\uA74D': case '\uAB3D': case '\uAB3E':
                    sb.Append('o'); break;
                case '\u01A4': case '\u01A5': case '\u0553': case '\u0583':
                case '\u1D71': case '\u1D88': case '\u1DEE': case '\u2118':
                case '\u2119': case '\u2C63': case '\uA750': case '\uA751':
                case '\uA752': case '\uA753': case '\uA754': case '\uA755':
                    sb.Append('p'); break;
                case '\u024A': case '\u024B': case '\u02A0': case '\u03D8':
                case '\u03D9': case '\u211A': case '\u213A': case '\uA756':
                case '\uA757': case '\uA758': case '\uA759': case '\uA7AF':
                case '\uA7F4':
                    sb.Append('q'); break;
                case '\u024C': case '\u024D': case '\u036C': case '\u057C':
                case '\u1D72': case '\u1D73': case '\u1D89': case '\u1DCA':
                case '\u1DE2': case '\u1DE3': case '\u211E': case '\u211F':
                case '\u2C64': case '\uA75A': case '\uA75B': case '\uA7A6':
                case '\uA7A7': case '\uAB46': case '\uAB47': case '\uAB49':
                    sb.Append('r'); break;
                case '\u023F': case '\u1D74': case '\u1D8A': case '\u1DE4':
                case '\u2C7E': case '\uA7A8': case '\uA7A9': case '\uA7C5':
                case '\uA7C9': case '\uA7CA':
                    sb.Append('s'); break;
                case '\u01AB': case '\u0236': case '\u023E': case '\u036D':
                case '\u1D75': case '\u22A4': case '\u22A5': case '\u2C66':
                    sb.Append('t'); break;
                case '\u0244': case '\u0367': case '\u1D99': case '\u1DF0':
                case '\u1DF4': case '\u222A': case '\uA7B8': case '\uA7B9':
                case '\uAB4E': case '\uAB4F': case '\uAB52':
                    sb.Append('u'); break;
                case '\u01B2': case '\u036E': case '\u1D5B': case '\u1D8C':
                case '\u2123': case '\u2228': case '\u2C71': case '\u2C74':
                case '\u2C7D': case '\uA75E': case '\uA75F':
                    sb.Append('v'); break;
                case '\u2165': case '\u2175':
                    sb.Append("vi"); break;
                case '\u2166': case '\u2176':
                    sb.Append("vii"); break;
                case '\u2167': case '\u2177':
                    sb.Append("viii"); break;
                case '\u216A': case '\u217A':
                    sb.Append("xi"); break;
                case '\u216B': case '\u217B':
                    sb.Append("xii"); break;
                case '\u01B3': case '\u01B4': case '\u024E': case '\u024F':
                case '\u03A8': case '\u03C8': case '\u1EFE': case '\u1EFF':
                case '\u2144': case '\uAB5A':
                    sb.Append('y'); break;
                case '\u0536': case '\u2124': case '\u2128':
                    sb.Append('z'); break;
                case '\u0194': case '\u02E0': case '\u1D5E': case '\u1D67':
                    sb.Append('\u0263'); break;
                case '\u2211':
                    sb.Append('\u03C3'); break;
                case '\u1D60': case '\u1D69':
                    sb.Append('\u03C6'); break;
                case '\u1D68':
                    sb.Append('\u0440'); break;
                case '\u1D61': case '\u1D6A':
                    sb.Append('\u0445'); break;
                default: sb.Append(c); break;
            }
        }

    }
}
