using System.Collections.Generic;
using Origem.HudMobile.PlayerPanel;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Construção visual da tela "Personalizar HUD" (parte do
    /// <see cref="HudCustomizeController"/>): fundo escuro semitransparente
    /// sobre o jogo, alças de contorno branco sobre cada controle na posição
    /// real e um painel compacto no topo-centro (área livre do HUD) com
    /// título, ações, tamanho/opacidade do selecionado e volume. O painel
    /// minimiza num ícone pequeno no mesmo lugar (botão "–" no canto dele;
    /// tocar no ícone reabre), para liberar a área atrás dele sem perder a
    /// edição. Mesma identidade do HUD: escuro translúcido, branco, bordas
    /// finas, sem neon e sem amarelo/preto. Nenhuma aba/opção de outro
    /// jogo: só personalizar o HUD.
    /// </summary>
    public sealed partial class HudCustomizeController
    {
        private static readonly Color DimColor = new Color(0.02f, 0.03f, 0.05f, 0.22f);
        private static readonly Color ClusterColor = new Color(0.04f, 0.06f, 0.09f, 0.66f);
        private static readonly Color ButtonColor = new Color(0.10f, 0.13f, 0.18f, 0.88f);
        private static readonly Color SaveButtonColor = new Color(1f, 1f, 1f, 0.92f);
        private static readonly Color DarkText = new Color(0.08f, 0.10f, 0.14f, 1f);
        private static readonly Color WarningColor = new Color(1f, 0.55f, 0.50f, 1f);
        private static readonly Color HandleFillNormal = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color HandleFillSelected = new Color(1f, 1f, 1f, 0.13f);
        private static readonly Color HandleOutlineNormal = new Color(1f, 1f, 1f, 0.45f);
        private static readonly Color HandleOutlineSelected = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color HandleOutlineWarning = new Color(1f, 0.45f, 0.42f, 0.95f);

        private const float HandlePadding = 6f;
        private const float LabelWidth = 240f;
        private const float LabelHeight = 32f;
        // Alça de canto: desenho de 44u, mas área de toque de 64u
        // (auditoria de responsividade: 44u ≈ 3,4 mm num celular
        // 19,5:9/20:9 — metade do alvo confortável; 64u ≈ 5,0 mm sem
        // cobrir a alça de arrastar de um elemento pequeno selecionado).
        private const float GripVisualSize = 44f;
        private const float GripHitSize = 64f;

        private RectTransform m_Overlay;
        private RectTransform m_PanelLayer;
        private CanvasGroup m_PanelGroup;
        private RectTransform m_Cluster;
        private RectTransform m_MinimizedIcon;
        private Text m_SelectedText;
        private Text m_WarningText;
        private Slider m_SizeSlider;
        private Text m_SizeValueText;
        private Slider m_AlphaSlider;
        private Text m_AlphaValueText;
        private Slider m_VolumeSlider;
        private Text m_VolumeValueText;
        private bool m_UpdatingCluster;
        private string m_LastWarning;

        private void BuildOverlay()
        {
            m_Overlay = HudTheme.Rect(m_Root, "HudCustomizeOverlay",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Fundo que escurece de leve e reivindica todos os toques fora
            // das alças/botões (nada vaza para câmera/joystick/botões).
            HudTheme.AddImage(m_Overlay, null, DimColor, raycast: true);
            m_Overlay.gameObject.AddComponent<HudCustomizeTouchBlocker>();

            var handlesLayer = HudTheme.Rect(m_Overlay, "Handles",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            foreach (Entry e in m_Entries) BuildHandle(handlesLayer, e);

            // Painel expandido e ícone minimizado vivem numa camada própria
            // POR CIMA das alças (defeito da captura fase2-26: com o joystick
            // movido para a área do painel, o rótulo/preenchimento da alça
            // cobria parte do ícone minimizado e roubava o toque de reabrir).
            // Não basta a ordem de irmãos na construção: um Canvas aninhado
            // com overrideSorting garante a ordem de DESENHO e, com o
            // GraphicRaycaster próprio, a prioridade de TOQUE acima de
            // qualquer alça/rótulo/alça de canto, mesmo que algo reordene a
            // hierarquia depois. O bloqueio continua mínimo: a camada não
            // tem gráfico próprio, o fundo do painel não recebe toque (só
            // botões/sliders) e o ícone bloqueia só os seus 64×64u — as
            // alças ao redor seguem arrastáveis, inclusive atrás do painel
            // expandido.
            m_PanelLayer = HudTheme.Rect(m_Overlay, "PanelLayer",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var panelCanvas = m_PanelLayer.gameObject.AddComponent<Canvas>();
            panelCanvas.overrideSorting = true;
            Canvas rootCanvas = m_Root != null
                ? m_Root.GetComponentInParent<Canvas>() : null;
            if (rootCanvas != null)
            {
                panelCanvas.sortingLayerID = rootCanvas.sortingLayerID;
                panelCanvas.sortingOrder = rootCanvas.sortingOrder + 10;
            }
            else
            {
                panelCanvas.sortingOrder = 510;
            }
            m_PanelLayer.gameObject.AddComponent<GraphicRaycaster>();
            // Espelha o grupo raiz do HUD (EnsurePanelOnTop): sem isso, o
            // Canvas aninhado poderia escapar do some/aparece do HUD.
            m_PanelGroup = m_PanelLayer.gameObject.AddComponent<CanvasGroup>();

            BuildCluster(m_PanelLayer);
            BuildMinimizedIcon(m_PanelLayer);
            EnsurePanelOnTop();
        }

        /// <summary>
        /// Reafirma a camada do painel como última irmã do overlay e espelha
        /// alpha/interactable/blocksRaycasts do grupo raiz do HUD nela (o
        /// bootstrap liga/desliga o HUD por esse grupo; alpha é 0 ou 1, então
        /// mesmo se a herança atravessar o Canvas aninhado não há dupla
        /// aplicação visível). Chamado na construção, ao minimizar/reabrir e
        /// a cada SyncHandles — barato: só mexe se algo saiu do lugar.
        /// </summary>
        private void EnsurePanelOnTop()
        {
            if (m_PanelLayer == null) return;
            if (m_PanelLayer.GetSiblingIndex() !=
                m_PanelLayer.parent.childCount - 1)
                m_PanelLayer.SetAsLastSibling();
            if (m_PanelGroup == null) return;
            if (m_RootGroup == null && m_Root != null)
                m_RootGroup = m_Root.GetComponentInParent<CanvasGroup>();
            float alpha = m_RootGroup != null ? m_RootGroup.alpha : 1f;
            bool interactable =
                m_RootGroup == null || m_RootGroup.interactable;
            bool blocks =
                m_RootGroup == null || m_RootGroup.blocksRaycasts;
            if (!Mathf.Approximately(m_PanelGroup.alpha, alpha))
                m_PanelGroup.alpha = alpha;
            if (m_PanelGroup.interactable != interactable)
                m_PanelGroup.interactable = interactable;
            if (m_PanelGroup.blocksRaycasts != blocks)
                m_PanelGroup.blocksRaycasts = blocks;
        }

        private void BuildHandle(RectTransform parent, Entry entry)
        {
            var handle = HudTheme.RectAt(parent, "Handle_" + entry.Def.Id,
                Vector2.zero, Vector2.zero, new Vector2(10f, 10f), Vector2.zero);
            entry.Handle = handle;
            entry.HandleFill = HudTheme.AddImage(handle, HudTheme.RoundedPanel,
                HandleFillNormal, raycast: true);

            var outline = HudTheme.Rect(handle, "Outline",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            entry.HandleOutline = HudTheme.AddImage(outline,
                HudCustomizeSprites.Outline, HandleOutlineNormal);
            entry.HandleOutline.type = Image.Type.Sliced;

            var drag = handle.gameObject.AddComponent<HudDragHandle>();
            drag.Controller = this;
            drag.ElementId = entry.Def.Id;

            // Rótulo do elemento selecionado, acima da alça.
            var label = HudTheme.RectAt(handle, "Label",
                new Vector2(0f, 1f), new Vector2(0f, 0f),
                new Vector2(LabelWidth, LabelHeight), new Vector2(0f, 6f));
            HudTheme.AddImage(label, HudTheme.RoundedPanel,
                new Color(0.04f, 0.06f, 0.09f, 0.78f));
            var labelTextRect = HudTheme.Rect(label, "Text",
                Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f));
            entry.HandleLabelText = HudTheme.AddText(labelTextRect,
                entry.Def.DisplayName, 16, TextAnchor.MiddleLeft, HudTheme.TextWhite);
            entry.HandleLabel = label.gameObject;
            entry.HandleLabel.SetActive(false);

            // Alça de tamanho no canto inferior direito (só no selecionado).
            // O desenho continua 44u; uma área invisível de 64u centrada
            // nele recebe o toque (o gesto borbulha para o HudResizeGrip
            // deste objeto). Encostada na borda, a parte da área que sai
            // da área segura simplesmente não recebe toque — sobram
            // ≥54u úteis, ainda mais que os 44u do desenho.
            var grip = HudTheme.RectAt(handle, "ResizeGrip",
                new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(GripVisualSize, GripVisualSize), Vector2.zero);
            HudTheme.AddImage(grip, HudCustomizeSprites.ResizeGrip,
                Color.white, raycast: true);
            var gripHit = HudTheme.RectAt(grip, "HitArea",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(GripHitSize, GripHitSize), Vector2.zero);
            HudTheme.AddImage(gripHit, null, Color.clear, raycast: true);
            var resize = grip.gameObject.AddComponent<HudResizeGrip>();
            resize.Controller = this;
            resize.ElementId = entry.Def.Id;
            entry.ResizeGrip = grip.gameObject;
            entry.ResizeGrip.SetActive(false);

            handle.gameObject.SetActive(false);
        }

        private void BuildCluster(RectTransform parent)
        {
            // Painel no topo-centro: área livre entre a engrenagem e o
            // contador/minimapa, sem cobrir os controles das bordas. O fundo
            // NÃO recebe toque — só botões e sliders — para um controle
            // arrastado para trás do painel continuar arrastável. Desenha
            // acima das alças (camada do painel), então o controle atrás
            // dele fica visível através do fundo translúcido, sem o
            // preenchimento/rótulo da alça passar por cima do painel.
            var cluster = HudTheme.RectAt(parent, "Cluster",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(740f, 298f), new Vector2(0f, -14f));
            m_Cluster = cluster;
            HudTheme.AddImage(cluster, HudTheme.RoundedPanel, ClusterColor);

            var title = HudTheme.Rect(cluster, "Title",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, -46f), new Vector2(-24f, -10f));
            HudTheme.AddText(title, "Personalizar HUD", 27,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            var hint = HudTheme.Rect(cluster, "Hint",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, -72f), new Vector2(-24f, -48f));
            HudTheme.AddText(hint,
                "Arraste um controle para mover; Tamanho e Opacidade ajustam o selecionado.",
                17, TextAnchor.MiddleCenter, HudTheme.TextDim);

            // Minimizar: botão pequeno no canto superior direito do painel.
            // Vira um ícone de 64u no topo-centro e libera a área do painel
            // para mover controles para lá (pedido do Fabio).
            var minimize = HudTheme.Rect(cluster, "MinimizeButton",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(684f, -56f), new Vector2(728f, -12f));
            Image minimizeBg = HudTheme.AddImage(minimize,
                HudTheme.RoundedPanel, ButtonColor, raycast: true);
            var minimizeLabel = HudTheme.Rect(minimize, "Label",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddText(minimizeLabel, "-", 30,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            var minimizeButton = minimize.gameObject.AddComponent<Button>();
            minimizeButton.targetGraphic = minimizeBg;
            minimizeButton.navigation =
                new Navigation { mode = Navigation.Mode.None };
            minimizeButton.colors = ButtonColors();
            minimizeButton.onClick.AddListener(
                () => SetPanelMinimized(true));

            var warning = HudTheme.Rect(cluster, "Warning",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, -94f), new Vector2(-24f, -74f));
            m_WarningText = HudTheme.AddText(warning, "", 16,
                TextAnchor.MiddleCenter, WarningColor);

            BuildButton(cluster, "RestoreButton", "Restaurar padrão",
                24f, 230f, ButtonColor, HudTheme.TextWhite,
                RestoreDefaultsPreview);
            BuildButton(cluster, "CancelButton", "Cancelar",
                266f, 200f, ButtonColor, HudTheme.TextWhite,
                () => Close(save: false));
            BuildButton(cluster, "SaveButton", "Salvar",
                478f, 238f, SaveButtonColor, DarkText,
                () => Close(save: true));

            // Linha do elemento selecionado + tamanho.
            var selected = HudTheme.Rect(cluster, "Selected",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -196f), new Vector2(274f, -160f));
            m_SelectedText = HudTheme.AddText(selected, "", 18,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

            var sizeLabel = HudTheme.Rect(cluster, "SizeLabel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(282f, -196f), new Vector2(368f, -160f));
            HudTheme.AddText(sizeLabel, "Tamanho", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim);

            var sizeSlider = HudTheme.Rect(cluster, "SizeSlider",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(372f, -196f), new Vector2(612f, -160f));
            m_SizeSlider = BuildSlider(sizeSlider,
                HudLayoutStore.MinScale, HudLayoutStore.MaxScale, 1f,
                OnSizeSliderChanged);

            var sizeValue = HudTheme.Rect(cluster, "SizeValue",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(620f, -196f), new Vector2(716f, -160f));
            m_SizeValueText = HudTheme.AddText(sizeValue, "100%", 18,
                TextAnchor.MiddleRight, HudTheme.TextDim);

            // Opacidade do elemento selecionado (transparência por controle,
            // pedido do Fabio). Rótulo "Opacidade" para o % ser inequívoco:
            // 100% = totalmente opaco, 15% = o mais transparente permitido.
            var alphaLabel = HudTheme.Rect(cluster, "AlphaLabel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -238f), new Vector2(274f, -202f));
            HudTheme.AddText(alphaLabel, "Opacidade", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim);

            var alphaSlider = HudTheme.Rect(cluster, "AlphaSlider",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(372f, -238f), new Vector2(612f, -202f));
            m_AlphaSlider = BuildSlider(alphaSlider,
                HudLayoutStore.MinAlpha, HudLayoutStore.MaxAlpha, 1f,
                OnAlphaSliderChanged);

            var alphaValue = HudTheme.Rect(cluster, "AlphaValue",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(620f, -238f), new Vector2(716f, -202f));
            m_AlphaValueText = HudTheme.AddText(alphaValue, "100%", 18,
                TextAnchor.MiddleRight, HudTheme.TextDim);

            // Volume (única preferência da fase 1 que continua; a de
            // sensibilidade foi removida a pedido do Fabio).
            var volumeLabel = HudTheme.Rect(cluster, "VolumeLabel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -280f), new Vector2(144f, -244f));
            HudTheme.AddText(volumeLabel, "Volume", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim);

            var volumeSlider = HudTheme.Rect(cluster, "VolumeSlider",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(372f, -280f), new Vector2(612f, -244f));
            m_VolumeSlider = BuildSlider(volumeSlider, 0f, 1f,
                PlayerPanelModule.Volume, OnVolumeSliderChanged);

            var volumeValue = HudTheme.Rect(cluster, "VolumeValue",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(620f, -280f), new Vector2(716f, -244f));
            m_VolumeValueText = HudTheme.AddText(volumeValue, "", 18,
                TextAnchor.MiddleRight, HudTheme.TextDim);
        }

        /// <summary>
        /// Ícone do painel minimizado: 64×64u no topo-centro (onde o painel
        /// fica), fundo escuro translúcido + símbolo de ajustes (três linhas
        /// com botões, desenho próprio). Tocar reabre o painel. Só ele
        /// recebe toque — o resto da área que o painel ocupava fica livre
        /// para as alças. Na camada do painel (acima das alças no desenho e
        /// no toque): um controle movido para cima dele não cobre o ícone
        /// nem rouba o toque de reabrir; em troca, só os 64×64u do ícone
        /// deixam de arrastar o controle que estiver atrás dele.
        /// </summary>
        private void BuildMinimizedIcon(RectTransform parent)
        {
            var icon = HudTheme.RectAt(parent, "MinimizedPanelIcon",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(64f, 64f), new Vector2(0f, -14f));
            m_MinimizedIcon = icon;
            Image bg = HudTheme.AddImage(icon, HudTheme.RoundedPanel,
                new Color(0.04f, 0.06f, 0.09f, 0.82f), raycast: true);

            var glyph = HudTheme.Rect(icon, "Glyph",
                Vector2.zero, Vector2.one,
                new Vector2(14f, 14f), new Vector2(-14f, -14f));
            HudTheme.AddImage(glyph, HudCustomizeSprites.PanelIcon,
                Color.white);

            var button = icon.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ButtonColors();
            button.onClick.AddListener(() => SetPanelMinimized(false));
            icon.gameObject.SetActive(false);
        }

        private static void BuildButton(RectTransform cluster, string name,
            string label, float x, float width, Color background, Color textColor,
            UnityEngine.Events.UnityAction onClick)
        {
            // Linha de botões: topo a -98, altura 56 (base a -154).
            // Auditoria: 48u ≈ 3,7 mm de altura num celular — alvo baixo
            // demais para Salvar/Cancelar; 56u ≈ 4,4 mm (6,8 mm em tablet
            // 4:3 já com a escala responsiva do painel) sem o painel
            // crescer: título/dica/aviso cederam 10u no total.
            var rect = HudTheme.Rect(cluster, name,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -154f), new Vector2(x + width, -98f));
            Image bg = HudTheme.AddImage(rect, HudTheme.RoundedPanel,
                background, raycast: true);
            var labelRect = HudTheme.Rect(rect, "Label",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddText(labelRect, label, 19,
                TextAnchor.MiddleCenter, textColor, FontStyle.Bold);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ButtonColors();
            button.onClick.AddListener(onClick);
        }

        /// <summary>
        /// Seekbar uGUI em código, no acabamento do HUD (minimalista,
        /// semitransparente, branco, bordas finas, sem neon): trilha em
        /// sulco escuro com borda fina, parte preenchida branca em degradê
        /// suave bem distinta da vazia, alça circular branca com contorno e
        /// sombra discretos e, ao tocar/arrastar, alça um pouco maior com
        /// halo suave (HudSliderFeedback). Função e faixas inalteradas.
        /// </summary>
        private static Slider BuildSlider(RectTransform rect, float min, float max,
            float value, UnityEngine.Events.UnityAction<float> onChanged)
        {
            // Área de toque invisível cobrindo a linha inteira (36u):
            // sem ela, só a trilha desenhada (12u ≈ 0,9 mm no celular) e a
            // alça recebiam toque — tocar "no slider" um pouco acima ou
            // abaixo da trilha não fazia nada (auditoria de
            // responsividade). O gesto borbulha para o Slider da raiz.
            var hit = HudTheme.Rect(rect, "HitArea",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddImage(hit, null, Color.clear, raycast: true);

            // Trilha vazia: pílula de 12u, sulco escuro semitransparente
            // com borda fina (sprite próprio, 9-slice).
            var background = HudTheme.Rect(rect, "Background",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0f, -6f), new Vector2(0f, 6f));
            Image trackImage = HudTheme.AddImage(background,
                HudCustomizeSprites.SliderTrack, Color.white);
            trackImage.type = Image.Type.Sliced;

            // Preenchimento: pílula branca de 10u encaixada dentro da
            // trilha (sobra 1u de sulco/borda ao redor), começando rente à
            // ponta esquerda e terminando sob a alça em qualquer valor.
            var fillArea = HudTheme.Rect(rect, "Fill Area",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, -5f), new Vector2(-11f, 5f));
            var fill = HudTheme.Rect(fillArea, "Fill",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image fillImage = HudTheme.AddImage(fill,
                HudCustomizeSprites.SliderFill,
                new Color(1f, 1f, 1f, 0.94f));
            fillImage.type = Image.Type.Sliced;

            // Alça: retângulo de 36×36u (a linha inteira de altura); o
            // disco desenhado tem ~28u e a margem do sprite é a sombra.
            // O deslocamento de -1u em y compensa o disco ficar 4 px acima
            // do centro do sprite, centrando-o na trilha.
            var handleArea = HudTheme.Rect(rect, "Handle Slide Area",
                Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
            var handle = HudTheme.Rect(handleArea, "Handle",
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(-18f, -1f), new Vector2(18f, -1f));
            Image handleImage = HudTheme.AddImage(handle,
                HudCustomizeSprites.SliderKnob, Color.white, raycast: true);

            // Halo de toque ao redor da alça (filho dela, acompanha o
            // arrasto e o crescimento; centro transparente, sem toque).
            var halo = HudTheme.RectAt(handle, "TouchHalo",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(54f, 54f), new Vector2(0f, 1f));
            Image haloImage = HudTheme.AddImage(halo,
                HudCustomizeSprites.SliderHalo, Color.clear);

            var slider = rect.gameObject.AddComponent<Slider>();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.value = value;
            // Sem escurecer ao pressionar: o estado de toque é o
            // crescimento + halo do feedback, não um tom cinza.
            ColorBlock colors = ButtonColors();
            colors.pressedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            slider.colors = colors;
            slider.onValueChanged.AddListener(onChanged);

            var feedback = rect.gameObject.AddComponent<HudSliderFeedback>();
            feedback.Slider = slider;
            feedback.Knob = handle;
            feedback.Halo = haloImage;
            feedback.Fill = fillImage;
            feedback.Track = trackImage;
            return slider;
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

        // ---------- sincronização visual ----------

        /// <summary>
        /// Escala responsiva do painel topo-centro (auditoria por cálculo,
        /// CanvasScaler 1672×941 match 0,5): em 16:9/19,5:9/20:9 a área
        /// segura tem 1672–1870u de largura e o painel de 740u deixa
        /// 63–195u de respiro até a engrenagem/histórico (esquerda) e o
        /// contador (direita) nas posições padrão — escala 1. Em 4:3 a
        /// área segura cai para 1448u: o painel encostava na engrenagem
        /// (−1u), deixava 6u até o histórico e cobria 16u do contador.
        /// Abaixo de ~1540u de largura segura (4:3 ou notch lateral
        /// grande) o painel encolhe em torno do pivô topo-centro só o
        /// bastante para manter ≥24u de respiro dos dois lados nas
        /// posições padrão (engrenagem termina em 21,23% da largura +48u;
        /// contador começa a 370u da direita). Em 4:3 a escala é 0,89
        /// (painel de 660u; num tablet o tamanho físico continua maior
        /// que no celular). Piso de 0,80 para o texto/botões não
        /// encolherem demais numa área segura extrema — aí o respiro
        /// diminui, mas o fundo do painel não recebe toque, então os
        /// controles atrás continuam arrastáveis.
        /// </summary>
        private void FitClusterToRoot(Rect rootRect)
        {
            if (m_Cluster == null || rootRect.width <= 0f) return;
            float half = rootRect.width * 0.5f;
            float scale = Mathf.Min(1f, Mathf.Min(
                (half - 394f) / 370f,               // respiro até o contador
                (0.2877f * rootRect.width - 72f) / 370f)); // até a engrenagem
            scale = Mathf.Clamp(scale, 0.80f, 1f);
            if (!Mathf.Approximately(m_Cluster.localScale.x, scale))
                m_Cluster.localScale = new Vector3(scale, scale, 1f);
        }

        private void SyncHandles()
        {
            if (m_Overlay == null || m_Root == null) return;
            // Painel/ícone sempre acima das alças (desenho e toque).
            EnsurePanelOnTop();
            Rect rootRect = m_Root.rect;
            FitClusterToRoot(rootRect);
            HashSet<string> overlapping = ComputeOverlappingButtons();
            bool buttonsOverlap = overlapping.Count > 0;
            bool weaponPairOverlap = AddWeaponCardRowOverlap(overlapping);

            foreach (Entry e in m_Entries)
            {
                if (e.Handle == null) continue;
                // Só elemento encontrado E visível ganha alça: id ainda
                // não pousado pelas frentes (fase 3: fileira de armas,
                // botão da mochila) ou elemento oculto pela própria
                // frente não deixa moldura flutuando — e nunca há moldura
                // no centro, porque a mira central não é um item do
                // catálogo.
                bool show = IsOpen && e.Found &&
                            e.Target.gameObject.activeInHierarchy;
                if (e.Handle.gameObject.activeSelf != show)
                    e.Handle.gameObject.SetActive(show);
                if (!show) continue;

                BoundsInRoot(e, out Vector2 min, out Vector2 max);
                e.Handle.anchoredPosition =
                    min - rootRect.min - new Vector2(HandlePadding, HandlePadding);
                e.Handle.sizeDelta = (max - min) +
                    new Vector2(HandlePadding * 2f, HandlePadding * 2f);

                bool selected = e.Def.Id == m_SelectedId;
                e.HandleFill.color = selected
                    ? HandleFillSelected : HandleFillNormal;
                e.HandleOutline.color = overlapping.Contains(e.Def.Id)
                    ? HandleOutlineWarning
                    : selected ? HandleOutlineSelected : HandleOutlineNormal;
                if (e.HandleLabel.activeSelf != selected)
                    e.HandleLabel.SetActive(selected);
                if (e.ResizeGrip.activeSelf != selected)
                    e.ResizeGrip.SetActive(selected);
                if (selected)
                {
                    PositionLabel(e, min, max, rootRect);
                    PositionGrip(e, min, max, rootRect);
                }
            }

            // Linha de aviso: sobreposição de botões circulares e/ou do
            // par retangular card×fileira (a mira central não é um item
            // editável — sem moldura no centro e sem aviso sobre ela).
            // Textos curtos de propósito: o aviso é uma linha só, sem
            // quebra, dentro do painel de 740u.
            string warning =
                buttonsOverlap && weaponPairOverlap
                    ? "Controles sobrepostos: o toque pode ir para o da frente."
                    : weaponPairOverlap
                        ? "Arma principal e secundárias sobrepostas: toque vai p/ a fileira."
                        : buttonsOverlap
                            ? "Botões sobrepostos: o toque pode ir para o botão da frente."
                            : "";
            if (warning != m_LastWarning)
            {
                m_LastWarning = warning;
                if (m_WarningText != null)
                {
                    m_WarningText.text = warning;
                    m_WarningText.color = WarningColor;
                }
            }
        }

        /// <summary>
        /// Alça de canto centrada no canto inferior direito da alça, mas
        /// deslizada para dentro quando o elemento está encostado na borda
        /// direita/inferior da tela (senão metade dela sairia da tela).
        /// </summary>
        private void PositionGrip(Entry e, Vector2 min, Vector2 max, Rect rootRect)
        {
            var grip = (RectTransform)e.ResizeGrip.transform;
            // Só o desenho (44u) precisa caber na área segura; a área de
            // toque de 64u pode passar da borda sem prejuízo.
            const float half = GripVisualSize * 0.5f;
            float centerX = max.x + HandlePadding;
            float centerY = min.y - HandlePadding;
            float shiftX = Mathf.Min(0f, rootRect.xMax - half - centerX);
            float shiftY = Mathf.Max(0f, rootRect.yMin + half - centerY);
            grip.anchoredPosition = new Vector2(shiftX, shiftY);
        }

        private void PositionLabel(Entry e, Vector2 min, Vector2 max, Rect rootRect)
        {
            var label = (RectTransform)e.HandleLabel.transform;
            // Perto do topo, o rótulo vai para dentro da alça. Na
            // horizontal ele desliza o mínimo para ficar INTEIRO dentro
            // da área segura: a fórmula anterior (xMax − borda direita −
            // largura, com piso de −larguraDoElemento+40) deixava o
            // rótulo de um elemento pequeno encostado na direita sair
            // até 176u da tela (engrenagem de 48u: rótulo de 240u quase
            // todo fora/notch) e afastava demais o de elementos largos.
            bool nearTop = max.y + HandlePadding + LabelHeight + 6f > rootRect.yMax;
            float handleLeft = min.x - HandlePadding;
            float labelX = Mathf.Clamp(0f,
                rootRect.xMin - handleLeft,
                rootRect.xMax - LabelWidth - handleLeft);
            label.pivot = nearTop ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
            label.anchoredPosition = new Vector2(labelX, nearTop ? -6f : 6f);
        }

        /// <summary>
        /// Botões circulares (ação + mira) cujos círculos de toque se
        /// sobrepõem no layout atual — ampliar demais cria sobreposição
        /// (o vencedor do toque continua determinístico, mas o editor avisa
        /// com contorno avermelhado e texto).
        /// </summary>
        private HashSet<string> ComputeOverlappingButtons()
        {
            var overlapping = new HashSet<string>();
            var circles = new List<(string Id, Vector2 Center, float Radius)>();
            foreach (string id in CircularButtonIds)
            {
                if (!m_ById.TryGetValue(id, out Entry e) || !e.Found) continue;
                BoundsInRoot(e, out Vector2 min, out Vector2 max);
                circles.Add((id, (min + max) * 0.5f,
                    Mathf.Min(max.x - min.x, max.y - min.y) * 0.5f));
            }
            for (int i = 0; i < circles.Count; i++)
            for (int j = i + 1; j < circles.Count; j++)
            {
                float distance = Vector2.Distance(
                    circles[i].Center, circles[j].Center);
                if (distance < circles[i].Radius + circles[j].Radius - 1f)
                {
                    overlapping.Add(circles[i].Id);
                    overlapping.Add(circles[j].Id);
                }
            }
            return overlapping;
        }

        /// <summary>
        /// Par retangular card da arma principal × fileira de
        /// secundárias/punho: se os retângulos escalados se cruzam de
        /// verdade (mais de 1u nos dois eixos, mesma tolerância dos
        /// círculos), os dois ids entram no conjunto de sobrepostos —
        /// contorno vermelho nas duas alças e texto de aviso, no mesmo
        /// padrão dos botões circulares. Escalar o card não chega aqui
        /// (o reflow de SetElementScale empurra a fileira mantendo o
        /// vão de 10u); quem chega é a sobreposição intencional por
        /// arrasto (ou residual de clamp na borda da tela), que continua
        /// permitida, só avisada — a fileira desenha e recebe toque por
        /// cima do card. Elemento oculto pela própria frente não avisa.
        /// </summary>
        private bool AddWeaponCardRowOverlap(HashSet<string> overlapping)
        {
            if (!m_ById.TryGetValue(AmmoMeterId, out Entry card) ||
                !card.Found || !card.Target.gameObject.activeInHierarchy)
                return false;
            if (!m_ById.TryGetValue(WeaponRowId, out Entry row) ||
                !row.Found || !row.Target.gameObject.activeInHierarchy)
                return false;
            BoundsInRoot(card, out Vector2 cardMin, out Vector2 cardMax);
            BoundsInRoot(row, out Vector2 rowMin, out Vector2 rowMax);
            bool overlap =
                cardMin.x < rowMax.x - 1f && rowMin.x < cardMax.x - 1f &&
                cardMin.y < rowMax.y - 1f && rowMin.y < cardMax.y - 1f;
            if (!overlap) return false;
            overlapping.Add(AmmoMeterId);
            overlapping.Add(WeaponRowId);
            return true;
        }

        private void UpdateCluster()
        {
            if (m_SelectedText == null) return;
            m_UpdatingCluster = true;
            Entry selected = null;
            if (m_SelectedId != null) m_ById.TryGetValue(m_SelectedId, out selected);
            // Só o nome: "Selecionado: Histórico de eliminações" não
            // caberia nos 250u da coluna sem invadir o rótulo Tamanho.
            m_SelectedText.text = selected != null
                ? selected.Def.DisplayName : "—";
            if (m_SizeSlider != null)
            {
                m_SizeSlider.interactable = selected != null;
                if (selected != null) m_SizeSlider.value = selected.Current.Scale;
            }
            if (m_SizeValueText != null)
                m_SizeValueText.text = selected != null
                    ? Mathf.RoundToInt(selected.Current.Scale * 100f) + "%" : "—";
            if (m_AlphaSlider != null)
            {
                m_AlphaSlider.interactable = selected != null;
                if (selected != null) m_AlphaSlider.value = selected.Current.Alpha;
            }
            if (m_AlphaValueText != null)
                m_AlphaValueText.text = selected != null
                    ? Mathf.RoundToInt(selected.Current.Alpha * 100f) + "%" : "—";
            if (m_VolumeSlider != null) m_VolumeSlider.value = PlayerPanelModule.Volume;
            if (m_VolumeValueText != null)
                m_VolumeValueText.text =
                    Mathf.RoundToInt(PlayerPanelModule.Volume * 100f) + "%";
            m_UpdatingCluster = false;
        }

        private void OnSizeSliderChanged(float value)
        {
            if (m_UpdatingCluster || m_SelectedId == null) return;
            SetElementScale(m_SelectedId, value);
        }

        private void OnAlphaSliderChanged(float value)
        {
            if (m_UpdatingCluster || m_SelectedId == null) return;
            SetElementAlpha(m_SelectedId, value);
        }

        private void OnVolumeSliderChanged(float value)
        {
            if (m_UpdatingCluster) return;
            PlayerPanelModule.SetVolume(value);
            if (m_VolumeValueText != null)
                m_VolumeValueText.text =
                    Mathf.RoundToInt(PlayerPanelModule.Volume * 100f) + "%";
        }
    }
}
