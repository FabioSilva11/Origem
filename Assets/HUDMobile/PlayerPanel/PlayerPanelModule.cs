using Origem.HudMobile.Customize;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Frente 3 (fase 3) — Painel do jogador + conexão + engrenagem, na coluna
    /// esquerda ABAIXO do bloco minimapa+contador (que foi para o canto
    /// superior esquerdo, Frente 2), como na referência nova
    /// (ref-hud-ff.jpg) com o nosso visual: painel semitransparente de
    /// 310×60 px de canvas com avatar circular, nome do jogador, 4 barras de
    /// sinal + latência real em ms; histórico de eliminações logo abaixo
    /// (KillFeed, mesma coluna); engrenagem de 48 px à direita do painel,
    /// que abre a tela "Personalizar HUD" (arrastar/redimensionar os
    /// controles, layout salvo). Sem saldo/dinheiro e sem opção de
    /// sensibilidade — o slider da fase 1 foi removido a pedido do Fabio
    /// (2026-12-11) e a câmera usa a sensibilidade padrão. O volume continua
    /// ajustável na tela de personalização, aplicado direto em
    /// <see cref="AudioListener.volume"/> e exposto em <see cref="Volume"/>.
    ///
    /// ESCOLHA DA ENGRENAGEM (fase 3): junto ao painel, NÃO no canto superior
    /// direito acima da arma. O medidor de munição da Frente 1 vai para o
    /// topo-direito e a geometria final dela ainda não pousou quando esta
    /// frente foi feita; uma engrenagem fixa no canto poderia cobrir a
    /// munição dependendo da margem que ela adotar. Ao lado do painel ela
    /// nunca cobre a arma em nenhuma proporção, continua com área de toque
    /// de 72×72 px, e é onde o brief original a colocava ("ao lado, botão de
    /// configurações"). Se a integração preferir o canto superior direito,
    /// é mover só o BuildGearButton — nome/id estáveis não mudam.
    ///
    /// Nomes estáveis para a personalização: "PlayerPanel" e
    /// "SettingsGearButton", filhos de "PlayerPanelModule" (ids
    /// "player-panel"/"settings-gear" no catálogo). Este código nunca
    /// reaplica posição/tamanho em runtime, então o layout salvo antigo
    /// continua sendo offset sobre esta nova base, como manda a coordenação.
    /// </summary>
    [HudModule(10)]
    public sealed class PlayerPanelModule : IHudModule
    {
        // ---------- Volume (ajustável na tela de personalização) ----------

        /// <summary>Volume geral 0..1 (já aplicado em AudioListener.volume).</summary>
        public static float Volume { get; private set; } = 1f;

        private const string PrefVolume = "HudMobile.Volume";

        // Chave da sensibilidade da fase 1, removida a pedido do Fabio:
        // apagada na construção para nenhum valor antigo continuar valendo.
        private const string LegacyPrefSensitivity = "HudMobile.CameraSensitivity";

        // ---------- Geometria da coluna esquerda (px de canvas, área segura) ----------
        // Fase 3: minimapa+contador (Frente 2, já pousado) ocupam o canto
        // superior esquerdo: minimapa 227×210 em x 26–253, y 22–232;
        // contador em faixa de 227×50 em y 240–290. O bloco termina em
        // y=290 e esta frente começa em y=302 (12 px de respiro), alinhada
        // em x=26 com o bloco. CONTRATO: se o bloco da Frente 2 mudar de
        // altura, ajustar SÓ as constantes Block* abaixo; painel,
        // engrenagem e kill feed (que lê PanelBottomPx daqui) acompanham.
        private const float BlockMinimapTopPx = 22f;
        private const float BlockMinimapHeightPx = 210f;
        private const float BlockCounterGapPx = 8f;
        private const float BlockCounterHeightPx = 50f;
        internal const float BlockBottomPx =
            BlockMinimapTopPx + BlockMinimapHeightPx +
            BlockCounterGapPx + BlockCounterHeightPx;   // 290

        // Coluna fixa em px de canvas ancorada no topo-esquerdo da área
        // segura (âncora/pivot 0,1) — o mesmo esquema rígido do
        // minimapa/contador: nada distorce com a proporção (CanvasScaler
        // ScaleWithScreenSize 1672×941 match 0,5 → canvas 1672×941 em
        // 16:9, ~1846×852 em 19,5:9, ~1870×841 em 20:9, ~1448×1086 em
        // 4:3) e notch/canto arredondado desloca a coluna inteira sem
        // deformar. A largura do painel deixou de ser fração da tela
        // (18,5%): fixa em 310 px (18,5% em 16:9, 16,6% em 20:9, 21,4%
        // em 4:3) a zona do nome não aperta em tela estreita. O painel é
        // mais largo que o bloco do minimapa (227) porque nome + sinal +
        // latência não cabem em 227 sem truncar nome comum; a borda
        // esquerda é a que alinha com a coluna.
        internal const float ColumnLeftPx = 26f;
        internal const float PanelWidthPx = 310f;
        internal const float PanelHeightPx = 60f;
        internal const float PanelTopPx = BlockBottomPx + 12f;           // 302
        internal const float PanelBottomPx = PanelTopPx + PanelHeightPx; // 362
        private const float GearGapPx = 12f;       // respiro painel→engrenagem
        private const float GearSizePx = 48f;
        // Painel x 26–336, engrenagem x 348–396 (27,3% da largura mesmo em
        // 4:3, longe da mira central e da arma no topo-direito).
        //
        // Sem sobreposição (canvas px, a partir do topo da área segura):
        // bloco da Frente 2 termina em 290 → painel 302–362 → kill feed
        // 372–478 (3 linhas de 30 + 2 vãos de 8; ver KillFeedModule).
        // Vizinho de baixo: joystick (centro a 12,86% da largura e 20,83%
        // da altura a partir da base, base visual Ø210, toque Ø290).
        // Topo do círculo de toque: 600 em 16:9, ~530 em 19,5:9, ~521 em
        // 20:9, ~715 em 4:3 — vão mínimo de ~43 px (20:9) abaixo do feed,
        // e ~83 px até a base visual nesse pior caso. À esquerda/abaixo
        // sobra a faixa x<130 ao lado do joystick para a Frente 5
        // (mochila/kit) — a coluna ocupa até y=478.

        // Fundo do botão da engrenagem (polimento 3): mesmo RGB dos painéis,
        // mas alfa 0,60 em vez dos 0,38 de HudTheme.Panel. No espaço Linear o
        // alfa nominal rende bem mais fraco: na captura 3, sobre o fundo claro
        // atrás do botão (~(124,163,186)), o quadrado a 0,38 media ~(100,131,150)
        // no canto inferior e quase sumia, deixando a engrenagem branca sem
        // contraste. A 0,60 o quadrado compõe ~(90,118,137) sobre esse fundo
        // (contraste ~4,8:1 com o branco do ícone) e ~(52,75,112) sobre o céu
        // da referência — perto do (41,64,103) medido nela, sem virar um bloco
        // opaco. Com a personalização aberta, o botão escurece mais (feedback
        // sincronizado pelo PlayerPanelView).
        internal static readonly Color GearButtonColor = new Color(0.04f, 0.06f, 0.09f, 0.60f);
        internal static readonly Color GearButtonOpenColor = new Color(0.04f, 0.06f, 0.09f, 0.80f);

        public static void SetVolume(float value)
        {
            // Idem: AudioListener.volume = NaN silenciaria/quebraria o áudio.
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 1f;
            Volume = Mathf.Clamp01(value);
            AudioListener.volume = Volume;
            PlayerPrefs.SetFloat(PrefVolume, Volume);
        }

        // ---------- Construção ----------

        public void Build(RectTransform root)
        {
            // Carrega o volume salvo e aplica de imediato. Guarda
            // anti-NaN/infinito: Clamp não saneia NaN (ver SetVolume).
            // A sensibilidade da fase 1 foi removida: apaga a chave antiga.
            PlayerPrefs.DeleteKey(LegacyPrefSensitivity);
            float savedVolume = PlayerPrefs.GetFloat(PrefVolume, AudioListener.volume);
            if (float.IsNaN(savedVolume) || float.IsInfinity(savedVolume)) savedVolume = 1f;
            Volume = Mathf.Clamp01(savedVolume);
            AudioListener.volume = Volume;

            var container = HudTheme.Rect(root, "PlayerPanelModule",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var view = container.gameObject.AddComponent<PlayerPanelView>();

            BuildPlayerPanel(container, view);
            BuildGearButton(container, view);
        }

        private static void BuildPlayerPanel(RectTransform parent, PlayerPanelView view)
        {
            // Caixa fixa de 310×60 px de canvas, x 26–336, topo a 302 px
            // (12 px abaixo do bloco minimapa+contador) em qualquer
            // proporção — ver as constantes de geometria.
            var panel = HudTheme.RectAt(parent, "PlayerPanel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(PanelWidthPx, PanelHeightPx),
                new Vector2(ColumnLeftPx, -PanelTopPx));
            HudTheme.AddImage(panel, HudTheme.RoundedPanel, HudTheme.Panel);

            // Avatar circular de perfil (silhueta gerada por código), 48 px
            // (6 px de margem em cima/baixo no painel de 60).
            var avatar = HudTheme.RectAt(panel, "Avatar",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(48f, 48f), new Vector2(6f, 0f));
            HudTheme.AddImage(avatar, PlayerPanelIcons.Avatar, Color.white);

            // Nome do jogador (real, via HudLocalPlayer.State; fallback "JogadorBR").
            // Tipografia leve da referência (polimento 2): "JogadorBR" mede tinta
            // x113–220 (108 px), caixa-alta de 16 px e traço de ~3 px — ou seja,
            // fonte ~22–23 px em peso normal/semibold. O anterior (27 Bold) dava
            // "Player0" com caixa-alta de 20 px, traço de 5–6 px e 1134 px claros
            // contra 661 px de "JogadorBR" na referência. 23 Normal reproduz a
            // caixa-alta (~16,5 px) e a largura (~110 px p/ "JogadorBR"); sem fonte
            // semibold disponível (só LegacyRuntime), o peso normal é o mais
            // próximo do traço da referência. FitNameText usa o mesmo tamanho.
            // Nome começa 10 px depois do avatar (6+48+10=64) e para 72 px
            // antes da borda direita (zona de conexão): 174 px úteis, fixos
            // em qualquer proporção (FitNameText encolhe/trunca nome longo).
            var nameRect = HudTheme.Rect(panel, "PlayerName",
                Vector2.zero, Vector2.one,
                new Vector2(64f, 0f), new Vector2(-72f, 0f));
            view.NameText = HudTheme.AddText(nameRect, "JogadorBR", 23,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Normal);

            // Zona de conexão à direita: 4 barras de sinal sobre a latência em
            // ms real, recuada 12 px da borda direita do painel (conteúdo de
            // ~42 px de altura centrado nos 60 do painel, margens ≥8 px).
            var signalZone = HudTheme.RectAt(panel, "Connection",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(60f, 48f), new Vector2(-12f, 0f));

            view.SignalBars = new Image[4];
            float[] barHeights = { 7f, 11f, 15f, 19f };
            for (int i = 0; i < 4; i++)
            {
                var bar = HudTheme.RectAt(signalZone, "SignalBar" + i,
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 0f),
                    new Vector2(6f, barHeights[i]),
                    new Vector2(-18f + i * 10f, 3f));
                // Image sem sprite = retângulo sólido tingível.
                view.SignalBars[i] = HudTheme.AddImage(bar, null, HudTheme.Green);
            }

            var latencyRect = HudTheme.RectAt(signalZone, "Latency",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f),
                new Vector2(60f, 20f), new Vector2(0f, 0f));
            // "24 ms" na referência: tinta x288–323 (36 px), dígitos de 10 px de
            // altura e traço de ~2 px = fonte ~14 px normal. O anterior (16)
            // dava dígitos de 12 px na captura. 14 Normal reproduz os dois.
            view.LatencyText = HudTheme.AddText(latencyRect, "-- ms", 14,
                TextAnchor.UpperCenter, HudTheme.TextWhite);
        }

        private static void BuildGearButton(RectTransform parent, PlayerPanelView view)
        {
            // Engrenagem quadrada de 48×48 px de canvas ao lado do painel
            // (escolha documentada no resumo da classe: nunca cobre a munição
            // no topo-direito), 12 px à direita dele (x 348–396), centrada na
            // altura dele: topo a 302 + (60−48)/2 = 308 px. Área de toque de
            // 72×72 com a HitArea abaixo (correção de toque aprovada).
            float gearLeft = ColumnLeftPx + PanelWidthPx + GearGapPx;
            float gearTop = PanelTopPx + (PanelHeightPx - GearSizePx) / 2f;
            var gear = HudTheme.RectAt(parent, "SettingsGearButton",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(GearSizePx, GearSizePx),
                new Vector2(gearLeft, -gearTop));
            // Fundo: quadrado arredondado escuro translúcido (sprite próprio, sem
            // 9-slice — o RoundedPanel do HudTheme virava um disco nesta caixa de
            // 48 px, ver PlayerPanelIcons.GearButton), tingido com
            // GearButtonColor (alfa 0,60; a 0,38 do painel o quadrado sumia
            // sobre fundo claro na captura 3 — ver a constante).
            view.GearBackground = HudTheme.AddImage(gear, PlayerPanelIcons.GearButton,
                GearButtonColor, raycast: true);

            // Área de toque maior que o desenho (conforto no celular):
            // offsets ±12 ⇒ 72×72 sobre o visual de 48×48, sem mover nem
            // redimensionar o botão (layout salvo intacto). A HitArea fica
            // x 336–408 (encosta na borda do painel, que termina em 336,
            // sem sobrepor), y 296–368 a partir do topo (6 px abaixo do
            // bloco minimapa+contador, que termina em 290, e 4 px acima
            // do kill feed, que começa em 372).
            var hit = HudTheme.Rect(gear, "HitArea",
                Vector2.zero, Vector2.one, new Vector2(-12f, -12f), new Vector2(12f, 12f));
            HudTheme.AddImage(hit, null, Color.clear, raycast: true);

            // Ícone sólido de 33 px (48 − 2×7,5; polimento 3 — o anel vazado de
            // 26 px da captura 3 ficou pequeno e apagado sobre fundo claro).
            // Branco puro em alfa 1, como os demais ícones do HUD; o contraste
            // vem do quadrado escuro atrás (GearButtonColor).
            var icon = HudTheme.Rect(gear, "GearIcon",
                Vector2.zero, Vector2.one, new Vector2(7.5f, 7.5f), new Vector2(-7.5f, -7.5f));
            HudTheme.AddImage(icon, PlayerPanelIcons.Gear, Color.white);

            var button = gear.gameObject.AddComponent<Button>();
            button.targetGraphic = view.GearBackground;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ButtonColors();
            // Engrenagem abre a tela "Personalizar HUD" (Frente 7).
            button.onClick.AddListener(HudCustomizeScreen.Toggle);
        }

        private static ColorBlock ButtonColors()
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            return colors;
        }
    }
}
