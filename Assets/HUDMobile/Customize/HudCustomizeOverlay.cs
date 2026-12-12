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
        private static readonly Color MinimizedIconColor = new Color(0.04f, 0.06f, 0.09f, 0.82f);
        private static readonly Color MinimizedIconWarningColor = new Color(0.38f, 0.09f, 0.08f, 0.88f);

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
        private Image m_DimImage;
        private HudCustomizeTouchBlocker m_TouchBlocker;
        private RectTransform m_HandlesLayer;
        private RectTransform m_PanelLayer;
        private Canvas m_PanelCanvas;
        private GraphicRaycaster m_PanelRaycaster;
        private CanvasGroup m_PanelGroup;
        private RectTransform m_Cluster;
        private Button m_MinimizeButton;
        private Button m_RestoreButton;
        private Button m_CancelButton;
        private Button m_SaveButton;
        private RectTransform m_MinimizedIcon;
        private Button m_MinimizedIconButton;
        private Image m_MinimizedIconBg;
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
        // Selecionado editável (encontrado e visível) na última
        // sincronização do painel: SyncHandles compara com o estado
        // atual p/ religar/desligar tamanho/opacidade na transição
        // (elemento que some/aparece com o editor aberto), sem
        // resincronizar o painel inteiro a cada frame.
        private bool m_SelectedShownEditable;
        // Lista reaproveitada da varredura de estado de renderização
        // (RepairGraphicRenderState roda a cada SyncHandles).
        private readonly List<Graphic> m_GraphicScratch =
            new List<Graphic>();

        private void BuildOverlay()
        {
            // Reconstrução autolimpante: peça que sobreviveu desanexada
            // do overlay destruído (painel, ícone, camada de alças,
            // DimFallback, alças) morre antes da nova nascer, sem
            // depender de o chamador lembrar — órfão vivo duplicaria
            // Salvar/alça ou bloquearia o toque fora da quarentena.
            DestroyPanelOrphans();
            m_Overlay = HudTheme.Rect(m_Root, "HudCustomizeOverlay",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Fundo que escurece de leve e reivindica todos os toques fora
            // das alças/botões (nada vaza para câmera/joystick/botões).
            // Referências guardadas: EnsureOverlayBlocker reafirma os
            // três a cada SyncHandles (destruído/desligado por fora, o
            // toque vazaria p/ o gameplay atrás do editor).
            m_DimImage = HudTheme.AddImage(m_Overlay, null, DimColor,
                raycast: true);
            m_TouchBlocker =
                m_Overlay.gameObject.AddComponent<HudCustomizeTouchBlocker>();

            var handlesLayer = HudTheme.Rect(m_Overlay, "Handles",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            m_HandlesLayer = handlesLayer;
            // Mira central NUNCA é item deste editor (pedido do Fabio):
            // nem alça nasce para ela aqui, mesmo se um id de mira/alias
            // um dia voltar ao catálogo/entradas — defesa nesta camada,
            // além do filtro do controlador e do catálogo. O botão de
            // mirar ("aim-button") não é a mira e segue editável.
            foreach (Entry e in m_Entries)
            {
                // Reconstrução após overlay destruído: alça órfã que
                // sobreviveu desanexada morre antes, sem duplicar.
                DestroyHandleParts(e);
                if (!IsCrosshairHandleId(e.Def.Id))
                    BuildHandle(handlesLayer, e);
            }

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
            BuildPanelLayer();
            BuildCluster(m_PanelLayer);
            BuildMinimizedIcon(m_PanelLayer);
            EnsurePanelOnTop();
            SyncPanelVisibility();
        }

        // Camada do painel (canvas aninhado + raycaster + grupo
        // espelho). Extraída da construção porque EnsurePanelOnTop a
        // reconstrói se ela for destruída por fora com o editor
        // aberto: sem camada não há painel nem ícone, e minimizado
        // não sobraria como reabrir, salvar ou cancelar.
        private void BuildPanelLayer()
        {
            m_PanelLayer = HudTheme.Rect(m_Overlay, "PanelLayer",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            m_PanelCanvas = m_PanelLayer.gameObject.AddComponent<Canvas>();
            m_PanelCanvas.overrideSorting = true;
            SyncPanelCanvasSorting();
            m_PanelRaycaster =
                m_PanelLayer.gameObject.AddComponent<GraphicRaycaster>();
            // Espelha o grupo raiz do HUD (EnsurePanelOnTop): sem isso, o
            // Canvas aninhado poderia escapar do some/aparece do HUD.
            m_PanelGroup = m_PanelLayer.gameObject.AddComponent<CanvasGroup>();
        }

        /// <summary>
        /// Id da mira central ou alias dela. União das duas regras que
        /// já existem — a do controlador e a das alças
        /// (<see cref="HudHandlePointerClaim.IsCrosshairId"/>, a mais
        /// forte): a do controlador sozinha deixava passar "mira2"/
        /// "cross-hair" (token com sufixo numérico e o par cross+hair),
        /// e um id assim que furasse o catálogo viraria entrada com
        /// alça, moldura, rótulo e grip desenhados nesta camada — a
        /// mira como item editável, ainda que a alça em si recusasse o
        /// toque. Com a união, nenhuma das camadas fica atrás da outra:
        /// sem alça construída, sem moldura no SyncHandles, sem
        /// seleção/sliders e sem aviso de sobreposição para a mira.
        /// "aim-button"/"mirar" (botão de mirar) não entra: para
        /// "mira" vale só o token inteiro nas duas regras.
        /// </summary>
        private static bool IsCrosshairHandleId(string elementId)
        {
            return IsCrosshairId(elementId) ||
                   HudHandlePointerClaim.IsCrosshairId(elementId);
        }

        /// <summary>
        /// Camada do painel sempre 10 acima do Canvas raiz do HUD (mesma
        /// sorting layer): é isso que põe painel/ícone minimizado acima
        /// das alças no desenho E na prioridade de toque do
        /// GraphicRaycaster próprio. Reafirmado a cada
        /// <see cref="EnsurePanelOnTop"/>, não só na construção: se o
        /// bootstrap mudar o sortingOrder do raiz depois (ele fixa 500)
        /// ou o HUD for reparentado para outro Canvas, um valor só de
        /// construção deixaria o painel/ícone ATRÁS do fundo bloqueador
        /// e das alças — ícone de reabrir coberto e inclicável, botões
        /// Restaurar/Salvar mortos e o toque caindo nas alças/fundo em
        /// vez do painel. Só escreve se algo saiu do lugar.
        /// </summary>
        private void SyncPanelCanvasSorting()
        {
            if (m_PanelCanvas == null) return;
            // Canvas desligado por fora some com painel/ícone e mata o
            // toque deles (o raycaster só serve canvas ligado): com o
            // painel minimizado não sobraria como reabrir nem salvar.
            if (!m_PanelCanvas.enabled) m_PanelCanvas.enabled = true;
            if (!m_PanelCanvas.overrideSorting)
                m_PanelCanvas.overrideSorting = true;
            // includeInactive: raiz desligada (HUD/menu) não pode fazer
            // a busca devolver null e o painel cair no 510 fixo com a
            // sorting layer velha quando a raiz voltar sob outro canvas.
            Canvas rootCanvas = m_Root != null
                ? m_Root.GetComponentInParent<Canvas>(true) : null;
            if (rootCanvas != null && rootCanvas != m_PanelCanvas)
            {
                if (m_PanelCanvas.sortingLayerID != rootCanvas.sortingLayerID)
                    m_PanelCanvas.sortingLayerID = rootCanvas.sortingLayerID;
                // Sem overflow: raiz perto de int.MaxValue + 10 viraria
                // negativo e jogaria painel/ícone para trás de tudo.
                int order = rootCanvas.sortingOrder > int.MaxValue - 10
                    ? int.MaxValue
                    : rootCanvas.sortingOrder + 10;
                if (m_PanelCanvas.sortingOrder != order)
                    m_PanelCanvas.sortingOrder = order;
            }
            else if (m_PanelCanvas.sortingOrder != 510)
            {
                m_PanelCanvas.sortingOrder = 510;
            }
        }

        /// <summary>
        /// Painel expandido XOR ícone minimizado, conforme
        /// <see cref="PanelMinimized"/> — reafirmado na construção e a
        /// cada SyncHandles (só mexe se algo saiu do lugar). Assim o
        /// ícone pequeno de reabrir nunca some nem fica clicável por
        /// cima do painel aberto, mesmo se o estado for alternado
        /// antes da construção ou algo mexer na hierarquia. Não toca
        /// em seleção/edição: minimizar só libera a área do painel
        /// para mover controles para lá.
        /// </summary>
        private void SyncPanelVisibility()
        {
            if (m_Cluster != null &&
                m_Cluster.gameObject.activeSelf == PanelMinimized)
                m_Cluster.gameObject.SetActive(!PanelMinimized);
            if (m_MinimizedIcon != null &&
                m_MinimizedIcon.gameObject.activeSelf != PanelMinimized)
                m_MinimizedIcon.gameObject.SetActive(PanelMinimized);
            // Botão desligado por fora prenderia o editor minimizado
            // (ícone visível mas morto, sem Salvar/Cancelar), sem
            // como minimizar ou — o mesmo defeito nos botões de ação,
            // que antes nem referência guardavam — com
            // Restaurar/Cancelar/Salvar visíveis mas mortos e nenhuma
            // saída pela quarentena: quem gateia de verdade é o grupo
            // raiz espelhado na camada, então os botões em si ficam
            // sempre interactable, com o gráfico-alvo ligado e
            // recebendo toque (rótulo não recebe: sem raycast no
            // fundo, o botão inteiro fica inclicável). Componente/
            // fundo/rótulo destruídos por fora são refeitos no lugar
            // (RepairEssentialButtons) antes desta reafirmação.
            RepairEssentialButtons();
            EnsureButtonAlive(m_MinimizeButton);
            EnsureButtonAlive(m_MinimizedIconButton);
            EnsureButtonAlive(m_RestoreButton);
            EnsureButtonAlive(m_CancelButton);
            EnsureButtonAlive(m_SaveButton);
        }

        private static void EnsureButtonAlive(Button button)
        {
            if (button == null) return;
            // Host escondido ou componente desligado por fora mata o
            // botão do mesmo jeito que interactable=false (o clique
            // nem é despachado): os três voltam sempre. O host do
            // botão pode ficar ativo com o painel minimizado/ícone
            // expandido — quem some é o pai (cluster/ícone).
            if (!button.gameObject.activeSelf)
                button.gameObject.SetActive(true);
            if (!button.enabled) button.enabled = true;
            if (!button.interactable) button.interactable = true;
            Graphic target = button.targetGraphic;
            if (target == null) return;
            if (!target.enabled) target.enabled = true;
            if (!target.raycastTarget) target.raycastTarget = true;
        }

        /// <summary>
        /// Botões essenciais (minimizar, Restaurar, Cancelar, Salvar
        /// e o ícone de reabrir) refeitos no lugar se o componente
        /// Button, o fundo (gráfico-alvo/raycast) ou o rótulo forem
        /// destruídos por fora com o editor aberto: antes só
        /// "desligado" era reafirmado, e um Salvar destruído deixava
        /// o editor sem saída (produtores em quarentena) e um ícone
        /// sem Button prendia o painel minimizado para sempre. Host
        /// inteiro destruído é outro caminho: EnsurePanelOnTop
        /// reconstrói o cluster. Listener refeito passa pela mesma
        /// fachada/quarentena da construção.
        /// </summary>
        private void RepairEssentialButtons()
        {
            if (m_Cluster != null)
            {
                m_MinimizeButton = RepairButton(m_Cluster, "MinimizeButton",
                    m_MinimizeButton, ButtonColor, "-", 30, HudTheme.TextWhite,
                    () => SetPanelMinimizedViaFacade(true));
                // Área de toque de 64u do minimizar escondida/
                // desligada/encolhida: voltava o alvo de 44u sem
                // nenhum reparo olhar (o host existia, então nem a
                // reconstrução do cluster disparava).
                Transform minimizeHit =
                    m_Cluster.Find("MinimizeButton/HitArea");
                if (minimizeHit != null)
                {
                    RepairStrayCanvasAndGroup(minimizeHit.gameObject);
                    if (!minimizeHit.gameObject.activeSelf)
                        minimizeHit.gameObject.SetActive(true);
                    RestoreRectAt((RectTransform)minimizeHit,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Vector2(64f, 64f), Vector2.zero,
                        restorePosition: true);
                    Image hitImage = minimizeHit.GetComponent<Image>();
                    if (hitImage == null)
                        HudTheme.AddImage((RectTransform)minimizeHit,
                            null, Color.clear, raycast: true);
                    else
                    {
                        if (!hitImage.enabled) hitImage.enabled = true;
                        if (!hitImage.raycastTarget)
                            hitImage.raycastTarget = true;
                        if (hitImage.color != Color.clear)
                            hitImage.color = Color.clear;
                        if (hitImage.sprite != null)
                            hitImage.sprite = null;
                    }
                    // Área de toque é folha: filho estranho nela
                    // interceptava o minimizar antes do Button.
                    DestroyStrayChildren((RectTransform)minimizeHit);
                }
                m_RestoreButton = RepairButton(m_Cluster, "RestoreButton",
                    m_RestoreButton, ButtonColor, "Restaurar padrão", 19,
                    HudTheme.TextWhite, RestoreDefaultsViaFacade);
                m_CancelButton = RepairButton(m_Cluster, "CancelButton",
                    m_CancelButton, ButtonColor, "Cancelar", 19,
                    HudTheme.TextWhite, () => CloseViaFacade(save: false));
                m_SaveButton = RepairButton(m_Cluster, "SaveButton",
                    m_SaveButton, SaveButtonColor, "Salvar", 19, DarkText,
                    () => CloseViaFacade(save: true));
            }
            if (m_MinimizedIcon != null)
            {
                m_MinimizedIconButton = RepairButton(m_MinimizedIcon, null,
                    m_MinimizedIconButton,
                    string.IsNullOrEmpty(m_LastWarning)
                        ? MinimizedIconColor : MinimizedIconWarningColor,
                    null, 0, HudTheme.TextWhite,
                    () => SetPanelMinimizedViaFacade(false));
                // Fundo do ícone é também o sinal de aviso minimizado:
                // a referência acompanha o gráfico refeito.
                if (m_MinimizedIconButton != null)
                    m_MinimizedIconBg =
                        m_MinimizedIconButton.targetGraphic as Image;
                // Glifo destruído: ícone clicável mas sem desenho.
                // Escondido/desligado/com raycast é o mesmo defeito
                // (sem desenho, ou roubando o clique do fundo).
                Transform glyph = m_MinimizedIcon.Find("Glyph");
                if (glyph == null)
                {
                    var glyphRect = HudTheme.Rect(m_MinimizedIcon, "Glyph",
                        Vector2.zero, Vector2.one,
                        new Vector2(14f, 14f), new Vector2(-14f, -14f));
                    HudTheme.AddImage(glyphRect,
                        HudCustomizeSprites.PanelIcon, Color.white,
                        raycast: false);
                }
                else
                {
                    RepairStrayCanvasAndGroup(glyph.gameObject);
                    if (!glyph.gameObject.activeSelf)
                        glyph.gameObject.SetActive(true);
                    RestoreRect((RectTransform)glyph,
                        Vector2.zero, Vector2.one,
                        new Vector2(14f, 14f), new Vector2(-14f, -14f));
                    Image glyphImage = glyph.GetComponent<Image>();
                    if (glyphImage == null)
                        HudTheme.AddImage((RectTransform)glyph,
                            HudCustomizeSprites.PanelIcon, Color.white,
                            raycast: false);
                    else
                    {
                        if (!glyphImage.enabled) glyphImage.enabled = true;
                        if (glyphImage.raycastTarget)
                            glyphImage.raycastTarget = false;
                        if (glyphImage.sprite !=
                            HudCustomizeSprites.PanelIcon)
                            glyphImage.sprite =
                                HudCustomizeSprites.PanelIcon;
                        if (glyphImage.color != Color.white)
                            glyphImage.color = Color.white;
                    }
                }
                // Ícone só tem o glifo e o glifo é folha: filho
                // estranho num dos dois, com handler próprio por
                // cima dos 64u, prendia o painel minimizado (sem
                // reabrir, Salvar nem Cancelar). Reafirmado aqui,
                // depois do reparo/recriação do glifo, além da
                // varredura do EnsurePanelOnTop.
                Transform glyphNow = m_MinimizedIcon.Find("Glyph");
                DestroyStrayChildren(m_MinimizedIcon, glyphNow);
                if (glyphNow != null)
                    DestroyStrayChildren((RectTransform)glyphNow);
            }
        }

        private static Button RepairButton(RectTransform parent,
            string hostName, Button current, Color background, string label,
            int labelSize, Color labelColor,
            UnityEngine.Events.UnityAction onClick)
        {
            RectTransform host = hostName == null
                ? parent
                : parent.Find(hostName) as RectTransform;
            if (host == null) return current;
            // Canvas/raycaster/grupo estranho no host do botão:
            // fundo fora do raycaster da camada do painel (Salvar/
            // Restaurar/minimizar/ícone mortos) mesmo com Button,
            // fundo e rótulo refeitos logo abaixo.
            RepairStrayCanvasAndGroup(host.gameObject);
            Image bg = host.GetComponent<Image>();
            if (bg == null)
                bg = HudTheme.AddImage(host, HudTheme.RoundedPanel,
                    background, raycast: true);
            Button button = current != null &&
                            current.gameObject == host.gameObject
                ? current : host.GetComponent<Button>();
            if (button == null)
            {
                button = host.gameObject.AddComponent<Button>();
                button.navigation =
                    new Navigation { mode = Navigation.Mode.None };
                button.colors = ButtonColors();
                button.onClick.AddListener(onClick);
            }
            // Gráfico-alvo trocado por fora (rótulo/outro gráfico)
            // deixava o fundo sem raycast reafirmado e o tint de
            // pressionado no gráfico errado: o alvo é sempre o fundo.
            if (bg != null && button.targetGraphic != bg)
                button.targetGraphic = bg;
            // Fundo apagado/trocado por fora: Salvar branco virando
            // transparente (ou ícone sem o avermelhado do aviso)
            // não voltava nunca — a cor só era escrita na construção
            // e na troca do aviso.
            if (bg != null)
            {
                if (bg.color != background) bg.color = background;
                if (bg.sprite != HudTheme.RoundedPanel)
                    bg.sprite = HudTheme.RoundedPanel;
                if (bg.type != Image.Type.Sliced)
                    bg.type = Image.Type.Sliced;
            }
            if (label != null)
            {
                Transform labelHost = host.Find("Label");
                if (labelHost == null)
                {
                    var labelRect = HudTheme.Rect(host, "Label",
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    HudTheme.AddText(labelRect, label, labelSize,
                        TextAnchor.MiddleCenter, labelColor, FontStyle.Bold);
                }
                else
                {
                    RepairStrayCanvasAndGroup(labelHost.gameObject);
                    // Rótulo escondido/desligado/apagado/trocado:
                    // botão clicável mas sem texto ou com o texto do
                    // vizinho (Salvar/Cancelar indistinguíveis).
                    // Raycast ligado no rótulo também volta: quem
                    // recebe o toque é o fundo do botão inteiro.
                    if (!labelHost.gameObject.activeSelf)
                        labelHost.gameObject.SetActive(true);
                    RestoreRect((RectTransform)labelHost,
                        Vector2.zero, Vector2.one,
                        Vector2.zero, Vector2.zero);
                    Text labelText = labelHost.GetComponent<Text>();
                    if (labelText == null)
                        HudTheme.AddText((RectTransform)labelHost, label,
                            labelSize, TextAnchor.MiddleCenter, labelColor,
                            FontStyle.Bold);
                    else
                    {
                        if (!labelText.enabled) labelText.enabled = true;
                        if (labelText.raycastTarget)
                            labelText.raycastTarget = false;
                        if (labelText.text != label)
                            labelText.text = label;
                        if (labelText.color != labelColor)
                            labelText.color = labelColor;
                        if (labelText.fontSize != labelSize)
                            labelText.fontSize = labelSize;
                    }
                }
                // Rótulo é folha: filho estranho nele, grande e com
                // handler próprio, interceptava Salvar/Cancelar/
                // Restaurar/minimizar antes do Button do host.
                Transform labelNow = host.Find("Label");
                if (labelNow != null)
                    DestroyStrayChildren((RectTransform)labelNow);
            }
            return button;
        }

        // Hosts que o BuildCluster cria: qualquer um destruído
        // inteiro (slider/texto/botão) ou o fundo do painel
        // destruído não tem reparo no lugar que preserve a
        // geometria — o cluster inteiro é reconstruído.
        private static readonly string[] ClusterHosts =
        {
            "Title", "Hint", "MinimizeButton", "MinimizeButton/HitArea",
            "Warning", "RestoreButton", "CancelButton", "SaveButton",
            "Selected", "SizeLabel", "SizeSlider", "SizeValue",
            "AlphaLabel", "AlphaSlider", "AlphaValue",
            "VolumeLabel", "VolumeSlider", "VolumeValue",
        };

        // Textos estáticos sem campo guardado: componente destruído
        // com host vivo também só volta reconstruindo o cluster
        // (os dinâmicos têm reparo no lugar em RepairClusterControls).
        private static readonly string[] ClusterTextHosts =
        {
            "Title", "Hint", "SizeLabel", "AlphaLabel", "VolumeLabel",
        };

        private bool IsClusterBroken()
        {
            if (m_Cluster == null) return true;
            if (m_Cluster.GetComponent<Image>() == null) return true;
            foreach (string host in ClusterHosts)
                if (m_Cluster.Find(host) == null) return true;
            foreach (string host in ClusterTextHosts)
            {
                Transform textHost = m_Cluster.Find(host);
                if (textHost == null ||
                    textHost.GetComponent<Text>() == null)
                    return true;
            }
            return SliderInternalsBroken(m_SizeSlider, "SizeSlider") ||
                   SliderInternalsBroken(m_AlphaSlider, "AlphaSlider") ||
                   SliderInternalsBroken(m_VolumeSlider, "VolumeSlider");
        }

        /// <summary>
        /// Slider vivo mas com peça interna destruída (trilha,
        /// preenchimento, alça, halo, área de toque ou o feedback):
        /// antes só o componente Slider destruído era refeito e a
        /// seekbar ficava morta/sem desenho em silêncio — tamanho,
        /// opacidade ou volume inalcançáveis com o painel aberto.
        /// Slider destruído inteiro não é "quebrado" aqui:
        /// RepairClusterControls o refaz no lugar, sem reconstruir
        /// o painel inteiro à toa.
        /// </summary>
        private bool SliderInternalsBroken(Slider slider, string hostName)
        {
            if (slider == null) return false;
            Transform host = m_Cluster.Find(hostName);
            if (host == null || slider.transform != host) return true;
            if (slider.fillRect == null || slider.handleRect == null ||
                slider.targetGraphic == null)
                return true;
            if (host.Find("HitArea") == null ||
                host.Find("Background") == null ||
                host.Find("Fill Area/Fill") == null ||
                host.Find("Handle Slide Area/Handle/TouchHalo") == null)
                return true;
            var feedback = host.GetComponent<HudSliderFeedback>();
            return feedback == null || feedback.Slider != slider ||
                   feedback.Knob != slider.handleRect ||
                   feedback.Halo == null || feedback.Fill == null ||
                   feedback.Fill.transform != slider.fillRect ||
                   feedback.Track == null;
        }

        /// <summary>
        /// Camada de tela cheia (overlay/alças/painel) com geometria
        /// mexida por fora encolhia a quarentena: fundo bloqueador
        /// menor que a tela vaza toque p/ câmera/joystick nas
        /// bordas e painel/ícone fora do lugar ficam inalcançáveis.
        /// Âncoras/offsets/escala/rotação voltam ao da construção.
        /// </summary>
        private static void RestoreFullStretch(RectTransform rect)
        {
            if (rect == null) return;
            if (rect.anchorMin != Vector2.zero)
                rect.anchorMin = Vector2.zero;
            if (rect.anchorMax != Vector2.one)
                rect.anchorMax = Vector2.one;
            if (rect.offsetMin != Vector2.zero)
                rect.offsetMin = Vector2.zero;
            if (rect.offsetMax != Vector2.zero)
                rect.offsetMax = Vector2.zero;
            if (rect.localScale != Vector3.one)
                rect.localScale = Vector3.one;
            if (rect.localRotation != Quaternion.identity)
                rect.localRotation = Quaternion.identity;
        }

        // Painel/ícone no topo-centro, geometria da construção. A
        // escala do cluster não entra: quem manda nela é o
        // FitClusterToRoot (responsivo); a do ícone é sempre 1.
        private static void RestoreTopCenter(RectTransform rect,
            Vector2 size, bool restoreScale)
        {
            if (rect == null) return;
            var anchor = new Vector2(0.5f, 1f);
            if (rect.anchorMin != anchor) rect.anchorMin = anchor;
            if (rect.anchorMax != anchor) rect.anchorMax = anchor;
            if (rect.pivot != anchor) rect.pivot = anchor;
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            var position = new Vector2(0f, -14f);
            if (rect.anchoredPosition != position)
                rect.anchoredPosition = position;
            if (restoreScale && rect.localScale != Vector3.one)
                rect.localScale = Vector3.one;
            if (rect.localRotation != Quaternion.identity)
                rect.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Peças que sobreviveram desanexadas de um overlay destruído:
        /// sem destruí-las antes de reconstruir, virariam um segundo
        /// painel tocável fora da quarentena (Salvar duplicado sobre
        /// o jogo) ao lado do novo. Vale também p/ a camada de alças
        /// e o DimFallback (fundo bloqueador órfão com raycast comia
        /// o toque do gameplay com o editor fechado — antes só
        /// painel/ícone eram limpos e as referências de
        /// botão/slider/texto seguiam apontando p/ órfãos que o
        /// EnsureButtonAlive religava). Referências zeradas: peça
        /// morta não é religada por reparo nenhum.
        /// </summary>
        private void DestroyPanelOrphans()
        {
            if (m_PanelLayer != null)
            {
                m_PanelLayer.gameObject.SetActive(false);
                Object.Destroy(m_PanelLayer.gameObject);
                m_PanelLayer = null;
            }
            if (m_Cluster != null)
            {
                m_Cluster.gameObject.SetActive(false);
                Object.Destroy(m_Cluster.gameObject);
                m_Cluster = null;
            }
            if (m_MinimizedIcon != null)
            {
                m_MinimizedIcon.gameObject.SetActive(false);
                Object.Destroy(m_MinimizedIcon.gameObject);
                m_MinimizedIcon = null;
            }
            if (m_HandlesLayer != null)
            {
                m_HandlesLayer.gameObject.SetActive(false);
                Object.Destroy(m_HandlesLayer.gameObject);
                m_HandlesLayer = null;
            }
            // Fundo vivo com o overlay morto só pode ser o filho
            // DimFallback desanexado (o do host morria junto).
            if (m_DimImage != null)
            {
                m_DimImage.gameObject.SetActive(false);
                Object.Destroy(m_DimImage.gameObject);
                m_DimImage = null;
            }
            if (m_TouchBlocker != null)
            {
                Object.Destroy(m_TouchBlocker);
                m_TouchBlocker = null;
            }
            foreach (Entry e in m_Entries) DestroyHandleParts(e);
            m_PanelCanvas = null;
            m_PanelRaycaster = null;
            m_PanelGroup = null;
            m_MinimizeButton = null;
            m_RestoreButton = null;
            m_CancelButton = null;
            m_SaveButton = null;
            m_MinimizedIconButton = null;
            m_MinimizedIconBg = null;
            m_SelectedText = null;
            m_WarningText = null;
            m_SizeSlider = null;
            m_SizeValueText = null;
            m_AlphaSlider = null;
            m_AlphaValueText = null;
            m_VolumeSlider = null;
            m_VolumeValueText = null;
        }

        /// <summary>
        /// Filho estranho numa camada nossa (overlay/alças/painel)
        /// ou dentro de um host individual (cluster, ícone, botão,
        /// slider e suas peças, alça/grip/rótulo, texto, fundo):
        /// duplicata de Salvar/slider/alça reparentada p/ cá, resíduo
        /// de mira ou host órfão de cluster reconstruído — tocável
        /// por cima das alças e fora de qualquer referência. Dentro
        /// de um host o estrago é maior: um filho estranho grande
        /// com handler próprio (Button/slider/arrasto) por cima de
        /// Salvar ou do ícone minimizado intercepta o toque antes
        /// do dono do host (o evento não borbulha além do handler
        /// do filho) e prende o editor na quarentena, sem nenhum
        /// reparo por referência enxergá-lo. Só as peças
        /// referenciadas/legítimas (keep) ficam; o resto some já
        /// (inactive: nem desenha nem recebe toque neste frame) e é
        /// destruído no fim do frame.
        /// </summary>
        private static void DestroyStrayChildren(RectTransform parent,
            params Transform[] keep)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                bool kept = false;
                foreach (Transform k in keep)
                    if (k != null && child == k) { kept = true; break; }
                if (kept) continue;
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
        }

        /// <summary>
        /// CanvasGroup posto por fora numa peça nossa (overlay,
        /// alças, cluster, ícone ou host individual de botão/
        /// slider/alça) com alpha 0/blocksRaycasts false
        /// escondia/mata o toque do editor sem nenhum reparo olhar
        /// — o grupo legítimo é o da camada do painel, espelhado do
        /// raiz. Grupo estranho volta ao neutro. TODOS os grupos do
        /// host, não só o primeiro: CanvasGroup duplicado no mesmo
        /// objeto combina com o primeiro (alpha multiplica,
        /// blocksRaycasts/interactable é AND), então neutralizar só
        /// o do GetComponent deixava o segundo — alpha 0 no host do
        /// Salvar/ícone minimizado/slider/alça — escondendo e
        /// matando a peça para sempre, com todos os reparos por
        /// referência enxergando a peça "viva". (Na camada do
        /// painel a duplicata já era destruída; faltava o host
        /// individual.)
        /// </summary>
        private static void RestoreGroupOverride(GameObject host)
        {
            if (host == null) return;
            foreach (CanvasGroup group in
                     host.GetComponents<CanvasGroup>())
            {
                if (!Mathf.Approximately(group.alpha, 1f))
                    group.alpha = 1f;
                if (!group.interactable) group.interactable = true;
                if (!group.blocksRaycasts) group.blocksRaycasts = true;
                if (group.ignoreParentGroups)
                    group.ignoreParentGroups = false;
            }
        }

        /// <summary>
        /// Canvas posto por fora numa peça nossa (overlay, alças,
        /// cluster, ícone ou host individual — botão Restaurar/
        /// Cancelar/Salvar/minimizar, slider de tamanho/opacidade/
        /// volume e suas peças internas, alça/grip/rótulo de um
        /// controle, fundo DimFallback): os gráficos dela passam a
        /// pertencer a esse canvas aninhado, que não tem
        /// GraphicRaycaster próprio — o raycaster do raiz/painel não
        /// os atinge e a peça morre em silêncio (Salvar morto prende
        /// o editor na quarentena; slider morto torna tamanho/
        /// opacidade inalcançáveis; grip morto mata o
        /// redimensionar); com overrideSorting e ordem baixa, a
        /// peça ainda desenha ATRÁS das alças/gameplay. Antes o
        /// reparo só cobria as camadas/cluster/ícone e o host
        /// individual ficava quebrado p/ sempre. O único Canvas
        /// legítimo do overlay é o da camada do painel — o estranho
        /// morre (destruição no fim do frame; no frame seguinte a
        /// peça volta ao canvas do pai). O GraphicRaycaster que
        /// acompanha o Canvas estranho (RequireComponent: pôr um
        /// traz o outro) morre junto: sozinho ele ficaria órfão no
        /// host e, se um Canvas estranho voltasse depois, o par se
        /// reativaria com o blockingObjects/ordem que o estranho
        /// tivesse — toque do host bloqueado ou fora da prioridade
        /// da camada do painel. Nenhum host fora da camada do
        /// painel tem raycaster legítimo.
        /// </summary>
        private static void RemoveStrayCanvas(GameObject host)
        {
            if (host == null) return;
            if (host.GetComponent<GraphicRaycaster>() != null)
                foreach (GraphicRaycaster strayRaycaster in
                         host.GetComponents<GraphicRaycaster>())
                    Object.Destroy(strayRaycaster);
            // Idem Canvas duplicado no host: destruir só o primeiro
            // deixava o segundo dono dos gráficos da peça, fora do
            // raycaster do pai do mesmo jeito.
            foreach (Canvas stray in host.GetComponents<Canvas>())
                Object.Destroy(stray);
        }

        // Canvas/GraphicRaycaster + CanvasGroup estranhos num host
        // individual: matam a peça do mesmo jeito (toque fora do
        // raycaster do pai, ou alpha 0/blocksRaycasts false) e
        // nenhum é legítimo fora da camada do painel. Chamado nos
        // reparos que já visitam cada host a cada SyncHandles
        // (botões, hosts do cluster, peças do slider, peças da
        // alça, DimFallback), então host novo/reconstruído também
        // é varrido no frame seguinte à construção.
        private static void RepairStrayCanvasAndGroup(GameObject host)
        {
            RemoveStrayCanvas(host);
            RestoreGroupOverride(host);
        }

        // Geometria da construção restaurada no lugar (só escreve se
        // saiu do lugar): host de cluster/slider/alça movido,
        // encolhido ou rodado por fora ficava inalcançável do mesmo
        // jeito que destruído, mas nenhum reparo olhava a geometria
        // dos filhos — só a das camadas/painel/ícone.
        private static void RestoreRect(RectTransform rect,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rect == null) return;
            if (rect.anchorMin != anchorMin) rect.anchorMin = anchorMin;
            if (rect.anchorMax != anchorMax) rect.anchorMax = anchorMax;
            if (rect.offsetMin != offsetMin) rect.offsetMin = offsetMin;
            if (rect.offsetMax != offsetMax) rect.offsetMax = offsetMax;
            if (rect.localScale != Vector3.one)
                rect.localScale = Vector3.one;
            if (rect.localRotation != Quaternion.identity)
                rect.localRotation = Quaternion.identity;
        }

        private static void RestoreRectAt(RectTransform rect,
            Vector2 anchor, Vector2 pivot, Vector2 size,
            Vector2 position, bool restorePosition)
        {
            if (rect == null) return;
            if (rect.anchorMin != anchor) rect.anchorMin = anchor;
            if (rect.anchorMax != anchor) rect.anchorMax = anchor;
            if (rect.pivot != pivot) rect.pivot = pivot;
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            if (restorePosition && rect.anchoredPosition != position)
                rect.anchoredPosition = position;
            if (rect.localScale != Vector3.one)
                rect.localScale = Vector3.one;
            if (rect.localRotation != Quaternion.identity)
                rect.localRotation = Quaternion.identity;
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
            // Overlay inteiro destruído com o editor aberto e o
            // minimizar/reabrir chegando antes do próximo
            // SyncHandles: sem reconstruir aqui, o ícone de reabrir
            // nunca aparecia neste frame e o painel ficava preso
            // minimizado até o LateUpdate. Reconstrói tudo já
            // (mesmo caminho do SyncHandles), com o aviso vigente
            // reaplicado na peça nova. Fechado/pré-construção não
            // cria overlay: quem constrói é a Init/abertura.
            if (m_Overlay == null)
            {
                // Fechado (ou sem raiz) não reconstrói — mas órfão
                // desanexado que sobreviveu à destruição do overlay
                // não pode ficar tocável sobre o jogo até a próxima
                // abertura: limpa já neste caminho.
                if (!IsOpen || m_Root == null)
                {
                    DestroyPanelOrphans();
                    return;
                }
                DestroyPanelOrphans();
                string warning = m_LastWarning;
                BuildOverlay();
                if (!string.IsNullOrEmpty(warning))
                {
                    m_LastWarning = warning;
                    if (m_WarningText != null)
                    {
                        m_WarningText.text = warning;
                        m_WarningText.color = WarningColor;
                    }
                    if (m_MinimizedIconBg != null)
                        m_MinimizedIconBg.color =
                            MinimizedIconWarningColor;
                }
                UpdateCluster();
            }
            // Camada destruída por fora (overlay vivo): reconstrói
            // camada + painel + ícone já neste frame — sem isto o
            // editor ficava sem Salvar/Cancelar e, minimizado, sem
            // como reabrir.
            if (m_PanelLayer == null)
                BuildPanelLayer();
            RestoreFullStretch(m_PanelLayer);
            // Camada escondida ou desanexada do overlay por fora:
            // cluster/ícone somem junto (activeSelf deles não basta)
            // e minimizado não sobra como reabrir/salvar; desanexada,
            // o painel ainda sobreviveria ao fechar do overlay,
            // tocável sobre o jogo já fora da quarentena. Volta
            // para o overlay, ativa, a cada reafirmação.
            if (m_Overlay != null && m_PanelLayer.parent != m_Overlay)
                m_PanelLayer.SetParent(m_Overlay, false);
            if (!m_PanelLayer.gameObject.activeSelf)
                m_PanelLayer.gameObject.SetActive(true);
            // Painel ou ícone destruídos por fora, camada viva: idem,
            // só o que falta. Cluster vivo mas quebrado (host de
            // botão/slider/texto destruído inteiro, fundo destruído
            // ou slider com peça interna destruída — IsClusterBroken)
            // não tem reparo no lugar que preserve a geometria:
            // reconstrói o cluster — o velho some já e é destruído
            // no fim do frame, sem duplicar o painel na tela. Host
            // que sobreviveu reparentado p/ a camada (Find no cluster
            // não acha, mas ele segue tocável) morre junto, senão um
            // Salvar/slider órfão duplicaria o do painel novo. O
            // aviso vigente é reaplicado na peça nova (texto do
            // painel / fundo avermelhado do ícone) e o painel novo
            // nasce sincronizado com a seleção.
            bool clusterBroken = IsClusterBroken();
            if (clusterBroken || m_MinimizedIcon == null)
            {
                bool rebuiltCluster = clusterBroken;
                if (rebuiltCluster)
                {
                    foreach (string host in ClusterHosts)
                    {
                        // Órfão pode ter sido reparentado p/ qualquer
                        // camada nossa, não só a do painel: no overlay
                        // ele duplicava Salvar/slider por cima das
                        // alças. (Na raiz do HUD não dá p/ varrer por
                        // nome — "Title"/"Warning" colidem com outras
                        // frentes.)
                        string top = host.Split('/')[0];
                        foreach (RectTransform layer in new[]
                                 { m_PanelLayer, m_Overlay, m_HandlesLayer })
                        {
                            if (layer == null) continue;
                            Transform orphan = layer.Find(top);
                            if (orphan != null && orphan != m_Cluster &&
                                orphan != m_MinimizedIcon)
                            {
                                orphan.gameObject.SetActive(false);
                                Object.Destroy(orphan.gameObject);
                            }
                        }
                    }
                    if (m_Cluster != null)
                    {
                        m_Cluster.gameObject.SetActive(false);
                        Object.Destroy(m_Cluster.gameObject);
                        m_Cluster = null;
                    }
                    BuildCluster(m_PanelLayer);
                }
                if (m_MinimizedIcon == null)
                    BuildMinimizedIcon(m_PanelLayer);
                if (!string.IsNullOrEmpty(m_LastWarning))
                {
                    if (m_WarningText != null)
                    {
                        m_WarningText.text = m_LastWarning;
                        m_WarningText.color = WarningColor;
                    }
                    if (m_MinimizedIconBg != null)
                        m_MinimizedIconBg.color =
                            MinimizedIconWarningColor;
                }
                SyncPanelVisibility();
                if (rebuiltCluster) UpdateCluster();
            }
            // Cluster/ícone reparentados para fora da camada por
            // fora escapariam do canvas/grupo espelho (ordem de
            // toque e some/aparece do HUD) e do fechar do overlay:
            // voltam para a camada, que é o lugar deles.
            if (m_Cluster != null && m_Cluster.parent != m_PanelLayer)
                m_Cluster.SetParent(m_PanelLayer, false);
            if (m_MinimizedIcon != null &&
                m_MinimizedIcon.parent != m_PanelLayer)
                m_MinimizedIcon.SetParent(m_PanelLayer, false);
            // Geometria mexida por fora (painel/ícone fora da tela
            // ou encolhidos) prendia o editor do mesmo jeito que
            // destruídos: volta ao topo-centro da construção.
            RestoreTopCenter(m_Cluster, new Vector2(740f, 298f),
                restoreScale: false);
            RestoreTopCenter(m_MinimizedIcon, new Vector2(64f, 64f),
                restoreScale: true);
            // Na camada do painel só cluster e ícone vivem: duplicata
            // tocável (Salvar/slider/ícone) posta/reparentada p/ cá
            // escapava de todo reparo por referência.
            DestroyStrayChildren(m_PanelLayer, m_Cluster, m_MinimizedIcon);
            // Filho estranho DENTRO do cluster/ícone (não só na
            // camada): grande e com handler próprio, cobria
            // Salvar/slider ou o ícone de reabrir e interceptava o
            // toque antes do dono — editor preso minimizado ou sem
            // saída. No cluster só os hosts da construção ficam —
            // pela referência guardada quando ela ainda é filha do
            // cluster (duplicata estranha com o mesmo nome posta
            // ANTES do host legítimo não pode ser a mantida, com o
            // legítimo destruído e o clique caindo no listener do
            // estranho); sem referência, o primeiro do nome, que é
            // o que os reparos usam. O conteúdo de cada host é
            // varrido em RestoreClusterHost/RepairButton. No ícone,
            // só o glifo (destruído, é refeito em
            // RepairEssentialButtons logo depois, já sem o
            // estranho por cima).
            if (m_Cluster != null)
            {
                var keep = new Transform[ClusterHosts.Length];
                for (int i = 0; i < ClusterHosts.Length; i++)
                    keep[i] = ClusterHostToKeep(
                        ClusterHosts[i].Split('/')[0]);
                DestroyStrayChildren(m_Cluster, keep);
            }
            if (m_MinimizedIcon != null)
                DestroyStrayChildren(m_MinimizedIcon,
                    m_MinimizedIcon.Find("Glyph"));
            // Canvas/raycaster estranho no cluster/ícone tirava
            // painel/ícone do canvas da camada: sem raycaster
            // próprio o toque morria e, com sorting baixo,
            // desenhavam atrás das alças.
            if (m_Cluster != null)
                RepairStrayCanvasAndGroup(m_Cluster.gameObject);
            if (m_MinimizedIcon != null)
                RepairStrayCanvasAndGroup(m_MinimizedIcon.gameObject);
            // Fundo do painel desligado some com o painel (botões
            // flutuando) e com raycast ligado rouba o arrasto do
            // controle movido p/ trás dele — o contrato é fundo sem
            // toque, só botões/sliders. (Grupo estranho já voltou
            // ao neutro no RepairStrayCanvasAndGroup acima.)
            if (m_Cluster != null)
            {
                Image clusterBg = m_Cluster.GetComponent<Image>();
                if (clusterBg != null)
                {
                    if (!clusterBg.enabled) clusterBg.enabled = true;
                    if (clusterBg.raycastTarget)
                        clusterBg.raycastTarget = false;
                    if (clusterBg.color != ClusterColor)
                        clusterBg.color = ClusterColor;
                    if (clusterBg.sprite != HudTheme.RoundedPanel)
                        clusterBg.sprite = HudTheme.RoundedPanel;
                    if (clusterBg.type != Image.Type.Sliced)
                        clusterBg.type = Image.Type.Sliced;
                }
            }
            // Pai nulo (camada desanexada numa reconstrução do HUD)
            // não pode lançar aqui: isto roda a cada SyncHandles e a
            // exceção congelaria alças/aviso/ícone no frame.
            Transform panelParent = m_PanelLayer.parent;
            if (panelParent != null &&
                m_PanelLayer.GetSiblingIndex() != panelParent.childCount - 1)
                m_PanelLayer.SetAsLastSibling();
            // Idem canvas destruído: sem ele o painel cai na ordem de
            // irmãos do raiz e o sorting que põe o ícone acima das
            // alças some.
            if (m_PanelCanvas == null)
            {
                m_PanelCanvas = m_PanelLayer.GetComponent<Canvas>() ??
                    m_PanelLayer.gameObject.AddComponent<Canvas>();
                if (m_PanelCanvas != null)
                    m_PanelCanvas.overrideSorting = true;
            }
            SyncPanelCanvasSorting();
            // Canvas duplicado na própria camada escapava do
            // sorting acima (só o referenciado é sincronizado): o
            // segundo, desligado ou com ordem baixa, podia ficar
            // dono dos gráficos do painel/ícone e escondê-los ou
            // jogá-los atrás das alças. Desligado, não destruído —
            // o raycaster legítimo depende de um Canvas no host e
            // a destruição poderia ser recusada; quem manda é o
            // referenciado, religado no SyncPanelCanvasSorting.
            foreach (Canvas duplicate in
                     m_PanelLayer.GetComponents<Canvas>())
                if (duplicate != m_PanelCanvas && duplicate.enabled)
                    duplicate.enabled = false;
            // Raycaster/grupo destruídos por fora: sem raycaster os
            // gráficos do Canvas aninhado não recebem toque nenhum
            // (ícone/Salvar mortos, editor preso); sem grupo o painel
            // escapa da guarda do grupo raiz (tocável atrás do menu).
            // Recria os dois — a camada só existe depois da construção,
            // então null aqui é perda, nunca estado inicial.
            if (m_PanelRaycaster == null)
                m_PanelRaycaster =
                    m_PanelLayer.GetComponent<GraphicRaycaster>() ??
                    m_PanelLayer.gameObject.AddComponent<GraphicRaycaster>();
            if (m_PanelRaycaster != null && !m_PanelRaycaster.enabled)
                m_PanelRaycaster.enabled = true;
            // Raycaster legítimo com a configuração mexida, ou
            // duplicata estranha na própria camada: blockingObjects
            // ligado fazia objeto 3D/2D na frente bloquear o toque
            // do painel/ícone (Salvar/reabrir mortos com o raycaster
            // "ligado") e a duplicata raycastava a camada de novo
            // com a configuração dela. Volta ao da construção
            // (sem bloqueio físico, ignora gráfico invertido) e só
            // o referenciado fica.
            if (m_PanelRaycaster != null)
            {
                if (m_PanelRaycaster.blockingObjects !=
                    GraphicRaycaster.BlockingObjects.None)
                    m_PanelRaycaster.blockingObjects =
                        GraphicRaycaster.BlockingObjects.None;
                if (m_PanelRaycaster.blockingMask.value != -1)
                    m_PanelRaycaster.blockingMask = -1;
                if (!m_PanelRaycaster.ignoreReversedGraphics)
                    m_PanelRaycaster.ignoreReversedGraphics = true;
                foreach (GraphicRaycaster duplicate in
                         m_PanelLayer.GetComponents<GraphicRaycaster>())
                    if (duplicate != m_PanelRaycaster)
                        Object.Destroy(duplicate);
            }
            if (m_PanelGroup == null)
                m_PanelGroup =
                    m_PanelLayer.GetComponent<CanvasGroup>() ??
                    m_PanelLayer.gameObject.AddComponent<CanvasGroup>();
            if (m_PanelGroup == null) return;
            if (m_PanelGroup.ignoreParentGroups)
                m_PanelGroup.ignoreParentGroups = false;
            // Grupo duplicado na camada escapava do espelho abaixo:
            // alpha 0/blocksRaycasts false dele escondia/matava
            // painel e ícone com o grupo legítimo correto. Só o
            // referenciado fica (idem duplicata de raycaster).
            foreach (CanvasGroup duplicate in
                     m_PanelLayer.GetComponents<CanvasGroup>())
                if (duplicate != m_PanelGroup)
                    Object.Destroy(duplicate);
            // Re-resolve o grupo raiz a cada vez (não só quando o cache
            // está vazio): HUD reparentado ou grupo trocado deixaria o
            // espelho preso no grupo velho — painel visível/tocável
            // com o HUD novo escondido, ou morto com ele visível.
            // includeInactive pelo mesmo motivo do canvas acima.
            if (m_Root != null)
                m_RootGroup = m_Root.GetComponentInParent<CanvasGroup>(true);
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

        // Host do cluster a manter na varredura de filhos
        // estranhos: a referência guardada, se ainda for filha do
        // cluster; senão o primeiro filho com o nome (hosts sem
        // campo guardado — título/dica/rótulos — e componente
        // destruído com host vivo, refeito pelos reparos).
        private Transform ClusterHostToKeep(string hostName)
        {
            Transform referenced = null;
            switch (hostName)
            {
                case "MinimizeButton":
                    referenced = m_MinimizeButton != null
                        ? m_MinimizeButton.transform : null;
                    break;
                case "RestoreButton":
                    referenced = m_RestoreButton != null
                        ? m_RestoreButton.transform : null;
                    break;
                case "CancelButton":
                    referenced = m_CancelButton != null
                        ? m_CancelButton.transform : null;
                    break;
                case "SaveButton":
                    referenced = m_SaveButton != null
                        ? m_SaveButton.transform : null;
                    break;
                case "Warning":
                    referenced = m_WarningText != null
                        ? m_WarningText.transform : null;
                    break;
                case "Selected":
                    referenced = m_SelectedText != null
                        ? m_SelectedText.transform : null;
                    break;
                case "SizeSlider":
                    referenced = m_SizeSlider != null
                        ? m_SizeSlider.transform : null;
                    break;
                case "SizeValue":
                    referenced = m_SizeValueText != null
                        ? m_SizeValueText.transform : null;
                    break;
                case "AlphaSlider":
                    referenced = m_AlphaSlider != null
                        ? m_AlphaSlider.transform : null;
                    break;
                case "AlphaValue":
                    referenced = m_AlphaValueText != null
                        ? m_AlphaValueText.transform : null;
                    break;
                case "VolumeSlider":
                    referenced = m_VolumeSlider != null
                        ? m_VolumeSlider.transform : null;
                    break;
                case "VolumeValue":
                    referenced = m_VolumeValueText != null
                        ? m_VolumeValueText.transform : null;
                    break;
            }
            return referenced != null && referenced.parent == m_Cluster
                ? referenced
                : m_Cluster.Find(hostName);
        }

        /// <summary>
        /// Destrói a alça da entrada e qualquer peça dela que tenha
        /// sobrevivido desanexada (rótulo/grip/contorno reparentados
        /// p/ fora antes da destruição): peça órfã viva duplicaria a
        /// reconstruída ou, p/ um id de mira, seria a mira com
        /// moldura/handle no editor — o que nunca pode existir.
        /// </summary>
        private static void DestroyHandleParts(Entry entry)
        {
            if (entry == null) return;
            DestroyOrphanPart(entry.HandleLabel, entry.Handle);
            DestroyOrphanPart(entry.ResizeGrip, entry.Handle);
            if (entry.HandleOutline != null)
                DestroyOrphanPart(entry.HandleOutline.gameObject,
                    entry.Handle);
            if (entry.Handle != null)
            {
                entry.Handle.gameObject.SetActive(false);
                Object.Destroy(entry.Handle.gameObject);
            }
            entry.Handle = null;
            entry.HandleFill = null;
            entry.HandleOutline = null;
            entry.HandleLabel = null;
            entry.HandleLabelText = null;
            entry.ResizeGrip = null;
        }

        private static void DestroyOrphanPart(GameObject part,
            RectTransform handle)
        {
            if (part == null) return;
            if (handle != null && part.transform.IsChildOf(handle))
                return; // morre junto com a alça
            part.SetActive(false);
            Object.Destroy(part);
        }

        /// <summary>
        /// Alça individual destruída/quebrada por fora reconstruída
        /// no lugar: antes o SyncHandles pulava entrada sem alça
        /// para sempre (controle sem como mover/redimensionar até a
        /// camada inteira morrer) e peça interna destruída
        /// (contorno, rótulo, grip, área de toque do grip, fiação
        /// do arrasto/resize) virava zona morta ou moldura cega.
        /// Mira nunca é reconstruída: qualquer resíduo dela é
        /// destruído, sem alça nova.
        /// </summary>
        private void RepairHandleIfBroken(Entry entry)
        {
            if (entry == null || m_HandlesLayer == null) return;
            if (IsCrosshairHandleId(entry.Def.Id))
            {
                if (entry.Handle != null || entry.HandleLabel != null ||
                    entry.ResizeGrip != null ||
                    entry.HandleOutline != null)
                    DestroyHandleParts(entry);
                return;
            }
            if (!HandleIsBroken(entry))
            {
                RestoreHandleParts(entry);
                return;
            }
            DestroyHandleParts(entry);
            BuildHandle(m_HandlesLayer, entry);
        }

        // Só dano estrutural/identidade reconstrói a alça (peça
        // destruída, reparentada ou fiação trocada). Estado e
        // geometria (desligado, sem raycast, escondido, âncora/
        // pivô/escala mexidos, rótulo apagado) são restaurados no
        // lugar em RestoreHandleParts: reconstruir por um
        // enabled=false matava o gesto em curso à toa, e o estado
        // que ninguém olhava (contorno escondido, HitArea do grip
        // escondida/encolhida, pivô da alça trocado deslocando a
        // moldura do elemento) ficava quebrado p/ sempre.
        private bool HandleIsBroken(Entry entry)
        {
            RectTransform handle = entry.Handle;
            if (handle == null || handle.parent != m_HandlesLayer)
                return true;
            if (entry.HandleFill == null ||
                entry.HandleFill.transform != handle)
                return true;
            var drag = handle.GetComponent<HudDragHandle>();
            if (drag == null || drag.Controller != this ||
                drag.ElementId != entry.Def.Id)
                return true;
            if (entry.HandleOutline == null ||
                entry.HandleOutline.transform.parent != handle)
                return true;
            if (entry.HandleLabel == null ||
                entry.HandleLabel.transform.parent != handle ||
                entry.HandleLabel.GetComponent<Image>() == null ||
                entry.HandleLabelText == null ||
                entry.HandleLabelText.transform.parent !=
                    entry.HandleLabel.transform)
                return true;
            if (entry.ResizeGrip == null ||
                entry.ResizeGrip.transform.parent != handle)
                return true;
            if (entry.ResizeGrip.GetComponent<Image>() == null)
                return true;
            var resize = entry.ResizeGrip.GetComponent<HudResizeGrip>();
            if (resize == null || resize.Controller != this ||
                resize.ElementId != entry.Def.Id)
                return true;
            Transform gripHit = entry.ResizeGrip.transform.Find("HitArea");
            return gripHit == null ||
                   gripHit.GetComponent<Image>() == null;
        }

        private void RestoreHandleParts(Entry entry)
        {
            RectTransform handle = entry.Handle;
            // SyncHandles escreve anchoredPosition/sizeDelta supondo
            // âncora/pivô na origem: pivô trocado deslocava a
            // moldura metade do tamanho p/ fora do elemento.
            RestoreRectAt(handle, Vector2.zero, Vector2.zero,
                handle.sizeDelta, handle.anchoredPosition,
                restorePosition: false);
            // Canvas estranho na alça/grip/rótulo individual (não só
            // na camada): arrasto/redimensionar mortos e moldura
            // atrás das outras alças, sem nenhum reparo olhar.
            RepairStrayCanvasAndGroup(handle.gameObject);
            if (!entry.HandleFill.enabled) entry.HandleFill.enabled = true;
            if (!entry.HandleFill.raycastTarget)
                entry.HandleFill.raycastTarget = true;
            if (entry.HandleFill.sprite != HudTheme.RoundedPanel)
                entry.HandleFill.sprite = HudTheme.RoundedPanel;
            if (entry.HandleFill.type != Image.Type.Sliced)
                entry.HandleFill.type = Image.Type.Sliced;
            var drag = handle.GetComponent<HudDragHandle>();
            if (drag != null && !drag.enabled) drag.enabled = true;

            RectTransform outline =
                (RectTransform)entry.HandleOutline.transform;
            RepairStrayCanvasAndGroup(outline.gameObject);
            if (!outline.gameObject.activeSelf)
                outline.gameObject.SetActive(true);
            RestoreFullStretch(outline);
            if (!entry.HandleOutline.enabled)
                entry.HandleOutline.enabled = true;
            if (entry.HandleOutline.raycastTarget)
                entry.HandleOutline.raycastTarget = false;
            if (entry.HandleOutline.sprite != HudCustomizeSprites.Outline)
                entry.HandleOutline.sprite = HudCustomizeSprites.Outline;
            if (entry.HandleOutline.type != Image.Type.Sliced)
                entry.HandleOutline.type = Image.Type.Sliced;

            var label = (RectTransform)entry.HandleLabel.transform;
            RepairStrayCanvasAndGroup(label.gameObject);
            RestoreRectAt(label, new Vector2(0f, 1f), label.pivot,
                new Vector2(LabelWidth, LabelHeight),
                label.anchoredPosition, restorePosition: false);
            Image labelBg = entry.HandleLabel.GetComponent<Image>();
            if (labelBg != null)
            {
                if (!labelBg.enabled) labelBg.enabled = true;
                if (labelBg.raycastTarget) labelBg.raycastTarget = false;
                var labelColor = new Color(0.04f, 0.06f, 0.09f, 0.78f);
                if (labelBg.color != labelColor) labelBg.color = labelColor;
                if (labelBg.sprite != HudTheme.RoundedPanel)
                    labelBg.sprite = HudTheme.RoundedPanel;
            }
            var labelTextRect =
                (RectTransform)entry.HandleLabelText.transform;
            RepairStrayCanvasAndGroup(labelTextRect.gameObject);
            if (!labelTextRect.gameObject.activeSelf)
                labelTextRect.gameObject.SetActive(true);
            RestoreRect(labelTextRect, Vector2.zero, Vector2.one,
                new Vector2(12f, 0f), new Vector2(-12f, 0f));
            if (!entry.HandleLabelText.enabled)
                entry.HandleLabelText.enabled = true;
            if (entry.HandleLabelText.raycastTarget)
                entry.HandleLabelText.raycastTarget = false;
            if (entry.HandleLabelText.text != entry.Def.DisplayName)
                entry.HandleLabelText.text = entry.Def.DisplayName;

            var grip = (RectTransform)entry.ResizeGrip.transform;
            RepairStrayCanvasAndGroup(grip.gameObject);
            RestoreRectAt(grip, new Vector2(1f, 0f),
                new Vector2(0.5f, 0.5f),
                new Vector2(GripVisualSize, GripVisualSize),
                grip.anchoredPosition, restorePosition: false);
            Image gripImage = entry.ResizeGrip.GetComponent<Image>();
            if (gripImage != null)
            {
                if (!gripImage.enabled) gripImage.enabled = true;
                if (!gripImage.raycastTarget)
                    gripImage.raycastTarget = true;
                if (gripImage.sprite != HudCustomizeSprites.ResizeGrip)
                    gripImage.sprite = HudCustomizeSprites.ResizeGrip;
                if (gripImage.color != Color.white)
                    gripImage.color = Color.white;
            }
            var resize = entry.ResizeGrip.GetComponent<HudResizeGrip>();
            if (resize != null && !resize.enabled) resize.enabled = true;
            Transform gripHit = grip.Find("HitArea");
            if (gripHit != null)
            {
                RepairStrayCanvasAndGroup(gripHit.gameObject);
                if (!gripHit.gameObject.activeSelf)
                    gripHit.gameObject.SetActive(true);
                RestoreRectAt((RectTransform)gripHit,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(GripHitSize, GripHitSize), Vector2.zero,
                    restorePosition: true);
                Image gripHitImage = gripHit.GetComponent<Image>();
                if (gripHitImage != null)
                {
                    if (!gripHitImage.enabled)
                        gripHitImage.enabled = true;
                    if (!gripHitImage.raycastTarget)
                        gripHitImage.raycastTarget = true;
                    if (gripHitImage.color != Color.clear)
                        gripHitImage.color = Color.clear;
                    if (gripHitImage.sprite != null)
                        gripHitImage.sprite = null;
                }
            }
            // Filho estranho dentro da alça ou de uma peça dela:
            // na alça, por cima do contorno/rótulo/grip (a ordem
            // forçada abaixo não o rebaixava — ele ficava como
            // último irmão) e com handler próprio, interceptava
            // arrasto/redimensionar; no rótulo/grip, idem sobre a
            // peça; nas folhas (contorno/texto/HitArea), grande,
            // cobria a alça inteira. Só as peças da construção
            // ficam (mira nem alça tem: resíduo dela morre em
            // RepairHandleIfBroken, sem chegar aqui).
            DestroyStrayChildren(handle, outline, label, grip);
            DestroyStrayChildren(outline);
            DestroyStrayChildren(label, labelTextRect);
            DestroyStrayChildren(labelTextRect);
            DestroyStrayChildren(grip, grip.Find("HitArea"));
            DestroyStrayChildren(grip.Find("HitArea") as RectTransform);
            // Ordem de desenho/toque da construção: contorno atrás,
            // rótulo no meio, grip por cima.
            if (outline.GetSiblingIndex() != 0)
                outline.SetSiblingIndex(0);
            if (label.GetSiblingIndex() != 1) label.SetSiblingIndex(1);
            if (grip.GetSiblingIndex() != 2) grip.SetSiblingIndex(2);
        }

        private void BuildHandle(RectTransform parent, Entry entry)
        {
            // Defesa na própria construção (não só no chamador): mira
            // nunca ganha alça/moldura/rótulo/grip, mesmo se um chamador
            // futuro esquecer o filtro do BuildOverlay.
            if (entry == null || IsCrosshairHandleId(entry.Def.Id)) return;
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
            // Rótulo sem toque: nunca cobre o ícone de reabrir nem
            // bloqueia arrastar o controle selecionado sob ele.
            HudTheme.AddImage(label, HudTheme.RoundedPanel,
                new Color(0.04f, 0.06f, 0.09f, 0.78f), raycast: false);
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
            // raycast:false EXPLÍCITO (não depender do padrão do
            // HudTheme): o fundo do painel nunca rouba o toque de um
            // controle movido para a área dele — só botões/sliders
            // recebem toque, e minimizado sobra só o ícone de 64u.
            HudTheme.AddImage(cluster, HudTheme.RoundedPanel, ClusterColor,
                raycast: false);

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
            // Desenho de 44u, toque de 64u (mesma auditoria da alça de
            // canto): área invisível centrada no botão, o gesto borbulha
            // para o Button. Cabe no painel (x 674–738 de 740; y −66…−2,
            // sobre título/dica sem toque) sem alcançar Salvar/aviso.
            var minimizeHit = HudTheme.RectAt(minimize, "HitArea",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(64f, 64f), Vector2.zero);
            HudTheme.AddImage(minimizeHit, null, Color.clear, raycast: true);
            var minimizeLabel = HudTheme.Rect(minimize, "Label",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddText(minimizeLabel, "-", 30,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            var minimizeButton = minimize.gameObject.AddComponent<Button>();
            m_MinimizeButton = minimizeButton;
            minimizeButton.targetGraphic = minimizeBg;
            minimizeButton.navigation =
                new Navigation { mode = Navigation.Mode.None };
            minimizeButton.colors = ButtonColors();
            minimizeButton.onClick.AddListener(
                () => SetPanelMinimizedViaFacade(true));

            var warning = HudTheme.Rect(cluster, "Warning",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, -94f), new Vector2(-24f, -74f));
            m_WarningText = HudTheme.AddText(warning, "", 16,
                TextAnchor.MiddleCenter, WarningColor);

            // Restaurar/Salvar/Cancelar (e minimizar/reabrir) passam PELA
            // FACHADA HudCustomizeScreen: Salvar/Cancelar ganham a
            // quarentena de input da saída (trava anti-reentrância e
            // limpeza da ponte de gameplay DEPOIS de religar os
            // produtores — o dedo ainda abaixado sobre o botão não vira
            // tiro/movimento/look ao voltar ao jogo); Restaurar é só
            // prévia (persiste no Salvar, Cancelar desfaz) e
            // minimizar/reabrir preserva edição e seleção. O controlador
            // continua dono de persistir/descartar/restaurar; a fachada
            // só envolve a transição (ver helpers abaixo).
            m_RestoreButton = BuildButton(cluster, "RestoreButton",
                "Restaurar padrão", 24f, 230f, ButtonColor,
                HudTheme.TextWhite, RestoreDefaultsViaFacade);
            m_CancelButton = BuildButton(cluster, "CancelButton",
                "Cancelar", 266f, 200f, ButtonColor, HudTheme.TextWhite,
                () => CloseViaFacade(save: false));
            m_SaveButton = BuildButton(cluster, "SaveButton",
                "Salvar", 478f, 238f, SaveButtonColor, DarkText,
                () => CloseViaFacade(save: true));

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
                MinimizedIconColor, raycast: true);
            m_MinimizedIconBg = bg;

            var glyph = HudTheme.Rect(icon, "Glyph",
                Vector2.zero, Vector2.one,
                new Vector2(14f, 14f), new Vector2(-14f, -14f));
            // Glifo sem toque próprio: quem recebe o clique de reabrir
            // é o fundo/botão do ícone inteiro (64×64u).
            HudTheme.AddImage(glyph, HudCustomizeSprites.PanelIcon,
                Color.white, raycast: false);

            var button = icon.gameObject.AddComponent<Button>();
            m_MinimizedIconButton = button;
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ButtonColors();
            button.onClick.AddListener(
                () => SetPanelMinimizedViaFacade(false));
            icon.gameObject.SetActive(false);
        }

        // ---------- ações do painel pela fachada ----------

        // No caminho normal este controlador É o registrado na fachada e
        // toda ação passa por ela. O fallback direto só cobre um
        // controlador aberto fora da fachada (teste/integração): sem ele,
        // Salvar/Cancelar/Restaurar/minimizar agiriam sobre outro
        // controlador (ou nenhum) e este editor ficaria aberto/preso.
        // Guarda comum das ações do painel: só com o editor aberto e
        // fora de transição/quarentena da fachada. Clique atrasado ou
        // reentrante depois do Salvar/Cancelar (ou no meio de
        // abrir/fechar/minimizar) não age: no Restaurar isso é
        // destrutivo, porque RestoreDefaultsPreview com o editor
        // FECHADO reseta o layout salvo na hora — um toque enfileirado
        // apagaria o que o Salvar acabou de gravar (ou o que o
        // Cancelar preservou). A trava vale mesmo no fallback direto
        // (controlador fora da fachada): fechar/minimizar/restaurar
        // por fora no meio da quarentena de outro controlador
        // religaria produtores e mexeria no painel meio trocado.
        // m_Transitioning também: caminho direto (sem fachada)
        // abrindo/fechando não tem a trava da fachada, e assinante
        // síncrono do salvar/cancelar invocando o handler do painel
        // no meio agiria sobre a sessão meio trocada.
        private bool PanelActionAllowed =>
            IsOpen && !m_Transitioning &&
            !HudCustomizeScreen.IsTransitioning;

        private void CloseViaFacade(bool save)
        {
            if (!PanelActionAllowed) return;
            if (HudCustomizeScreen.Controller == this)
                HudCustomizeScreen.Close(save);
            else
                Close(save);
        }

        private void RestoreDefaultsViaFacade()
        {
            // A fachada não tem Restore próprio (prévia; só o Salvar
            // persiste), mas a trava de transição dela vale aqui
            // também: restaurar reentrante no meio de
            // abrir/fechar/minimizar pela fachada reaplicaria o
            // padrão sobre a prévia meio trocada e sincronizaria
            // alças/painel dentro da quarentena — o controlador só
            // se protege da própria transição, não da da fachada.
            if (!PanelActionAllowed) return;
            RestoreDefaultsPreview();
        }

        private void SetPanelMinimizedViaFacade(bool minimized)
        {
            if (!PanelActionAllowed) return;
            if (HudCustomizeScreen.Controller == this)
                HudCustomizeScreen.SetPanelMinimized(minimized);
            else
                SetPanelMinimized(minimized);
        }

        private static Button BuildButton(RectTransform cluster, string name,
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
            return button;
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
            // NaN/infinito não cai no <= 0: sem a guarda a escala
            // viraria NaN e o painel sumiria/inclicável ao reabrir.
            if (m_Cluster == null || rootRect.width <= 0f ||
                float.IsNaN(rootRect.width) ||
                float.IsInfinity(rootRect.width)) return;
            float half = rootRect.width * 0.5f;
            float scale = Mathf.Min(1f, Mathf.Min(
                (half - 394f) / 370f,               // respiro até o contador
                (0.2877f * rootRect.width - 72f) / 370f)); // até a engrenagem
            scale = Mathf.Clamp(scale, 0.80f, 1f);
            // X e Y: escala Y divergente (mexida por fora) esticaria o
            // painel e deslocaria botões/sliders sem o X denunciar.
            if (!Mathf.Approximately(m_Cluster.localScale.x, scale) ||
                !Mathf.Approximately(m_Cluster.localScale.y, scale))
                m_Cluster.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>
        /// Quarentena visual/de toque do overlay reafirmada a cada
        /// SyncHandles: overlay escondido/desanexado/reparentado ou
        /// atrás dos irmãos com o editor aberto (produtores
        /// desligados, sem Salvar alcançável — desanexado ele nem
        /// renderiza, pois sai do Canvas da raiz), overlay religado
        /// por fora com o editor FECHADO (fundo/bloqueador/painel
        /// mortos sobre o jogo, comendo o toque do gameplay),
        /// fundo escuro sem raycast ou bloqueador destruído/
        /// desligado (toque/scroll vazando p/ câmera/joystick/
        /// botões atrás) e camada de alças escondida/desanexada/
        /// destruída (editor sem alças, ou alças fora do overlay
        /// sobrevivendo ao fechar) voltam ao lugar. Camada destruída
        /// leva as alças junto: são reconstruídas aqui — mira
        /// continua sem alça (filtro + guarda do BuildHandle).
        /// Overlay inteiro destruído é reconstruído no SyncHandles.
        /// </summary>
        private void EnsureOverlayBlocker()
        {
            // O overlay em si é a única peça que faltava reafirmar:
            // todas as camadas filhas já voltavam ao pai, mas ele
            // desanexado/reparentado escapava da raiz segura (e do
            // Canvas) e atrás dos irmãos as alças/fundo ficavam
            // cobertos pelos controles do gameplay. Ativo só com o
            // editor aberto: religado por fora depois do
            // Salvar/Cancelar, o fundo bloqueador e o painel morto
            // (PanelActionAllowed falso) prendiam o toque do jogo.
            if (m_Overlay.parent != m_Root)
                m_Overlay.SetParent(m_Root, false);
            Transform overlayParent = m_Overlay.parent;
            if (overlayParent != null &&
                m_Overlay.GetSiblingIndex() != overlayParent.childCount - 1)
                m_Overlay.SetAsLastSibling();
            if (m_Overlay.gameObject.activeSelf != IsOpen)
                m_Overlay.gameObject.SetActive(IsOpen);
            // Geometria encolhida/rodada por fora = quarentena com
            // buraco nas bordas (toque vazando p/ o gameplay).
            RestoreFullStretch(m_Overlay);
            if (m_DimImage == null)
            {
                m_DimImage = HudTheme.AddImage(m_Overlay, null, DimColor,
                    raycast: true);
                if (m_DimImage == null)
                {
                    // Outro Graphic ocupou o host do overlay: o fundo
                    // bloqueador nasce como filho atrás das alças.
                    // Host DimFallback também ocupado por outro
                    // Graphic devolvia null p/ sempre e o editor
                    // ficava SEM fundo bloqueador (toque vazando p/
                    // câmera/joystick): tenta os próximos nomes.
                    for (int i = 0; i < 4 && m_DimImage == null; i++)
                    {
                        string name = i == 0
                            ? "DimFallback" : "DimFallback" + (i + 1);
                        var dim = m_Overlay.Find(name) as RectTransform;
                        if (dim == null)
                            dim = HudTheme.Rect(m_Overlay, name,
                                Vector2.zero, Vector2.one,
                                Vector2.zero, Vector2.zero);
                        dim.SetAsFirstSibling();
                        m_DimImage = HudTheme.AddImage(dim, null,
                            DimColor, raycast: true);
                    }
                }
            }
            if (m_DimImage != null)
            {
                if (!m_DimImage.enabled) m_DimImage.enabled = true;
                if (!m_DimImage.raycastTarget)
                    m_DimImage.raycastTarget = true;
                if (m_DimImage.color != DimColor)
                    m_DimImage.color = DimColor;
                // Sprite posto por fora cobria a tela por cima do
                // jogo (o fundo é cor pura, sem sprite).
                if (m_DimImage.sprite != null) m_DimImage.sprite = null;
                if (m_DimImage.type != Image.Type.Simple)
                    m_DimImage.type = Image.Type.Simple;
                // Fundo como filho (DimFallback) escondido,
                // reparentado ou encolhido: o bloqueador some e o
                // toque vaza p/ câmera/joystick atrás do editor,
                // mesmo com o componente ligado e com raycast.
                if (m_DimImage.transform != m_Overlay)
                {
                    var dimRect = m_DimImage.transform as RectTransform;
                    if (dimRect != null)
                    {
                        // Canvas estranho no DimFallback: fundo
                        // bloqueador fora do raycaster do raiz e o
                        // toque vaza p/ o gameplay atrás do editor.
                        RepairStrayCanvasAndGroup(dimRect.gameObject);
                        if (dimRect.parent != m_Overlay)
                            dimRect.SetParent(m_Overlay, false);
                        if (!dimRect.gameObject.activeSelf)
                            dimRect.gameObject.SetActive(true);
                        RestoreFullStretch(dimRect);
                        // Fundo é folha: filho estranho nele
                        // desenhava/recebia toque por cima das
                        // alças (irmão dele no overlay já era
                        // varrido; dentro dele, não).
                        DestroyStrayChildren(dimRect);
                    }
                }
            }
            // Bloqueador referenciado fora do host do overlay não
            // recebe o borbulhar das alças/fundo: troca pelo do host.
            if (m_TouchBlocker != null &&
                m_TouchBlocker.gameObject != m_Overlay.gameObject)
            {
                Object.Destroy(m_TouchBlocker);
                m_TouchBlocker = null;
            }
            if (m_TouchBlocker == null)
                m_TouchBlocker =
                    m_Overlay.GetComponent<HudCustomizeTouchBlocker>() ??
                    m_Overlay.gameObject
                        .AddComponent<HudCustomizeTouchBlocker>();
            if (m_TouchBlocker != null && !m_TouchBlocker.enabled)
                m_TouchBlocker.enabled = true;
            if (m_HandlesLayer == null)
            {
                m_HandlesLayer = HudTheme.Rect(m_Overlay, "Handles",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                foreach (Entry e in m_Entries)
                {
                    // Alça que sobreviveu desanexada da camada
                    // destruída não pode duplicar a reconstruída
                    // (mira: DestroyHandleParts limpa e o BuildHandle
                    // nem é chamado p/ ela).
                    DestroyHandleParts(e);
                    if (!IsCrosshairHandleId(e.Def.Id))
                        BuildHandle(m_HandlesLayer, e);
                }
            }
            if (m_HandlesLayer.parent != m_Overlay)
                m_HandlesLayer.SetParent(m_Overlay, false);
            if (!m_HandlesLayer.gameObject.activeSelf)
                m_HandlesLayer.gameObject.SetActive(true);
            RestoreFullStretch(m_HandlesLayer);
            // Alças logo acima do fundo e abaixo da camada do
            // painel. Com o DimFallback (fundo como filho, quando
            // outro Graphic ocupou o host), forçar as alças p/ o
            // índice 0 jogava o fundo bloqueador POR CIMA delas:
            // o raycast dele comia todo arrasto/redimensionar e só
            // o painel (canvas aninhado) seguia clicável.
            bool dimIsChild = m_DimImage != null &&
                              m_DimImage.transform.parent == m_Overlay;
            if (dimIsChild) m_DimImage.transform.SetAsFirstSibling();
            int handlesIndex = dimIsChild ? 1 : 0;
            if (m_HandlesLayer.GetSiblingIndex() != handlesIndex)
                m_HandlesLayer.SetSiblingIndex(handlesIndex);
            // Idem Canvas/raycaster/grupo estranho no overlay/
            // camada de alças: fundo bloqueador e alças saíam do
            // canvas do raiz e o toque vazava p/ o gameplay atrás
            // do editor.
            RepairStrayCanvasAndGroup(m_Overlay.gameObject);
            RepairStrayCanvasAndGroup(m_HandlesLayer.gameObject);
            // No overlay só fundo/alças/painel vivem (cluster/ícone
            // reparentados p/ cá são devolvidos pelo
            // EnsurePanelOnTop, por isso ficam): filho estranho
            // tocável por cima das alças — duplicata de Salvar,
            // DimFallback velho vazio que ganhou gráfico, resíduo
            // de mira — morre aqui.
            DestroyStrayChildren(m_Overlay, m_HandlesLayer, m_PanelLayer,
                m_Cluster, m_MinimizedIcon,
                dimIsChild ? m_DimImage.transform : null);
        }

        /// <summary>
        /// Sliders/textos do painel destruídos ou desligados por
        /// fora: sem isto tamanho/opacidade/volume morriam em
        /// silêncio (UpdateCluster só pula referência nula) e o
        /// aviso de sobreposição sumia do painel expandido. Host
        /// vivo sem o componente é refeito no lugar (filhos velhos
        /// do slider somem antes, sem duplicar trilha/alça); host
        /// destruído inteiro ou slider com peça interna destruída
        /// cai na reconstrução do cluster (IsClusterBroken), então
        /// tamanho/opacidade/volume também voltam, não só
        /// Salvar/Cancelar.
        /// </summary>
        private void RepairClusterControls()
        {
            if (m_Cluster == null) return;
            RestoreClusterGeometry();
            // Textos estáticos sem campo guardado: escondido/
            // desligado/apagado/com raycast ficava assim p/ sempre
            // (só a existência do componente disparava reconstrução).
            RepairStaticClusterText("Title", "Personalizar HUD", 27,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            RepairStaticClusterText("Hint",
                "Arraste um controle para mover; Tamanho e Opacidade ajustam o selecionado.",
                17, TextAnchor.MiddleCenter, HudTheme.TextDim,
                FontStyle.Normal);
            RepairStaticClusterText("SizeLabel", "Tamanho", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);
            RepairStaticClusterText("AlphaLabel", "Opacidade", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);
            RepairStaticClusterText("VolumeLabel", "Volume", 18,
                TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);
            bool repaired = false;
            repaired |= RepairClusterText("Selected", ref m_SelectedText,
                18, TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);
            repaired |= RepairClusterText("Warning", ref m_WarningText,
                16, TextAnchor.MiddleCenter, WarningColor, FontStyle.Normal);
            repaired |= RepairClusterText("SizeValue", ref m_SizeValueText,
                18, TextAnchor.MiddleRight, HudTheme.TextDim, FontStyle.Normal);
            repaired |= RepairClusterText("AlphaValue", ref m_AlphaValueText,
                18, TextAnchor.MiddleRight, HudTheme.TextDim, FontStyle.Normal);
            repaired |= RepairClusterText("VolumeValue", ref m_VolumeValueText,
                18, TextAnchor.MiddleRight, HudTheme.TextDim, FontStyle.Normal);
            // Texto dinâmico apagado por fora nunca é legítimo
            // (sempre nome/—/%): força a resincronização. Idem aviso
            // divergente do vigente, que só era reescrito na troca.
            if ((m_SelectedText != null &&
                 string.IsNullOrEmpty(m_SelectedText.text)) ||
                (m_SizeValueText != null &&
                 string.IsNullOrEmpty(m_SizeValueText.text)) ||
                (m_AlphaValueText != null &&
                 string.IsNullOrEmpty(m_AlphaValueText.text)) ||
                (m_VolumeValueText != null &&
                 string.IsNullOrEmpty(m_VolumeValueText.text)) ||
                (m_WarningText != null &&
                 m_WarningText.text != (m_LastWarning ?? "")))
                repaired = true;
            Slider size = RepairClusterSlider("SizeSlider", m_SizeSlider,
                HudLayoutStore.MinScale, HudLayoutStore.MaxScale, 1f,
                OnSizeSliderChanged);
            if (size != m_SizeSlider) { m_SizeSlider = size; repaired = true; }
            Slider alpha = RepairClusterSlider("AlphaSlider", m_AlphaSlider,
                HudLayoutStore.MinAlpha, HudLayoutStore.MaxAlpha, 1f,
                OnAlphaSliderChanged);
            if (alpha != m_AlphaSlider)
            {
                m_AlphaSlider = alpha;
                repaired = true;
            }
            Slider volume = RepairClusterSlider("VolumeSlider",
                m_VolumeSlider, 0f, 1f, PlayerPanelModule.Volume,
                OnVolumeSliderChanged);
            if (volume != m_VolumeSlider)
            {
                m_VolumeSlider = volume;
                repaired = true;
            }
            // Faixa/direção mexidas por fora quebravam tamanho/
            // opacidade em silêncio (slider vivo, valor clampado
            // noutra escala): volta à da construção, sob a trava p/
            // o clamp do valor não virar edição, e resincroniza.
            repaired |= RepairSliderConfig(m_SizeSlider,
                HudLayoutStore.MinScale, HudLayoutStore.MaxScale);
            repaired |= RepairSliderConfig(m_AlphaSlider,
                HudLayoutStore.MinAlpha, HudLayoutStore.MaxAlpha);
            repaired |= RepairSliderConfig(m_VolumeSlider, 0f, 1f);
            bool editable = IsSelectedEditable();
            EnsureSliderAlive(m_SizeSlider, editable);
            EnsureSliderAlive(m_AlphaSlider, editable);
            EnsureSliderAlive(m_VolumeSlider, interactable: true);
            if (!repaired) return;
            // Peça nova nasce com o estado vigente (selecionado, %,
            // volume) e o aviso reaplicado: UpdateCluster não escreve
            // o texto de aviso, então ele volta aqui.
            if (m_WarningText != null &&
                m_WarningText.text != (m_LastWarning ?? ""))
            {
                m_WarningText.text = m_LastWarning ?? "";
                m_WarningText.color = WarningColor;
            }
            UpdateCluster();
        }

        /// <summary>
        /// Estado de renderização ABAIXO do Graphic, que nenhum
        /// reparo enxergava: alpha/cor próprios do CanvasRenderer
        /// multiplicam por fora de Graphic.color — SetAlpha(0) ou
        /// SetColor(preto) no fundo do Salvar, no ícone minimizado
        /// ou numa alça deixava a peça invisível com enabled, cor,
        /// raycast, grupo e geometria "corretos" (minimizado, sem
        /// ícone visível p/ reabrir nem Salvar/Cancelar alcançáveis
        /// de olho; cull=true ainda mata o raycast do Graphic).
        /// Idem material custom no gráfico (shader transparente/
        /// clip apaga a peça; o contrato do AddImage/AddText é
        /// material nulo), maskable=false escapando de recorte e
        /// alphaHitTestMinimumThreshold alto (1 = nenhum ponto
        /// passa: fundo bloqueador, áreas de toque e botões sem
        /// raycast com raycastTarget ligado — toque vazando p/ o
        /// gameplay ou Salvar morto). E o bloco de cores/transição
        /// do Selectable: normal/disabled com alpha 0 ou
        /// colorMultiplier 0 tingia fundo do botão/alça do slider
        /// p/ invisível na próxima troca de estado, sem reparo
        /// olhar (só a criação escrevia o bloco). Gráfico-alvo de
        /// botão/slider tem dono do tint (o Selectable, via
        /// CrossFadeColor no CanvasRenderer): só volta se a cor do
        /// renderer sair do intervalo que o bloco legítimo produz
        /// — pressionado, desabilitado e a transição entre eles
        /// ficam dentro e não são pisados a cada frame. Os demais
        /// gráficos voltam ao padrão de criação: cor branca
        /// (alpha 1).
        /// </summary>
        private void RepairGraphicRenderState()
        {
            if (m_Overlay == null) return;
            m_GraphicScratch.Clear();
            m_Overlay.GetComponentsInChildren(true, m_GraphicScratch);
            foreach (Graphic graphic in m_GraphicScratch)
            {
                if (graphic == null) continue;
                if (graphic.material != null) graphic.material = null;
                if (graphic is MaskableGraphic maskable &&
                    !maskable.maskable)
                    maskable.maskable = true;
                if (graphic is Image image &&
                    image.alphaHitTestMinimumThreshold != 0f &&
                    (image.sprite == null || image.sprite.texture == null
                        || image.sprite.texture.isReadable))
                    image.alphaHitTestMinimumThreshold = 0f;
                CanvasRenderer renderer = graphic.canvasRenderer;
                if (renderer == null) continue;
                if (renderer.cull) renderer.cull = false;
                Selectable owner = TargetGraphicOwner(graphic);
                if (owner == null)
                {
                    if (renderer.GetColor() != Color.white)
                        renderer.SetColor(Color.white);
                    continue;
                }
                // Bloco legítimo da construção (slider: sem escurecer
                // ao pressionar, desabilitado a 0,45 — BuildSlider).
                ColorBlock legit = ButtonColors();
                if (owner is Slider)
                {
                    legit.pressedColor = Color.white;
                    legit.disabledColor =
                        new Color(1f, 1f, 1f, 0.45f);
                }
                if (owner.transition !=
                    Selectable.Transition.ColorTint)
                    owner.transition =
                        Selectable.Transition.ColorTint;
                if (!SameColorBlock(owner.colors, legit))
                    owner.colors = legit;
                Color current = renderer.GetColor();
                float minRgb = Mathf.Min(legit.pressedColor.r,
                    legit.disabledColor.r);
                float maxRgb = Mathf.Max(legit.normalColor.r,
                    legit.disabledColor.r);
                float minAlpha = Mathf.Min(legit.normalColor.a,
                    legit.disabledColor.a);
                float maxAlpha = Mathf.Max(legit.normalColor.a,
                    legit.disabledColor.a);
                bool outside =
                    float.IsNaN(current.r) || float.IsNaN(current.g) ||
                    float.IsNaN(current.b) || float.IsNaN(current.a) ||
                    current.r < minRgb - 0.001f ||
                    current.r > maxRgb + 0.001f ||
                    current.g < minRgb - 0.001f ||
                    current.g > maxRgb + 0.001f ||
                    current.b < minRgb - 0.001f ||
                    current.b > maxRgb + 0.001f ||
                    current.a < minAlpha - 0.001f ||
                    current.a > maxAlpha + 0.001f;
                if (outside)
                    renderer.SetColor(owner.interactable
                        ? legit.normalColor : legit.disabledColor);
            }
            m_GraphicScratch.Clear();
        }

        // Dono do tint de um gráfico-alvo (botões essenciais e
        // sliders do painel); null p/ os demais gráficos, cuja cor
        // de renderer legítima é só o branco de criação.
        private Selectable TargetGraphicOwner(Graphic graphic)
        {
            if (m_MinimizeButton != null &&
                m_MinimizeButton.targetGraphic == graphic)
                return m_MinimizeButton;
            if (m_RestoreButton != null &&
                m_RestoreButton.targetGraphic == graphic)
                return m_RestoreButton;
            if (m_CancelButton != null &&
                m_CancelButton.targetGraphic == graphic)
                return m_CancelButton;
            if (m_SaveButton != null &&
                m_SaveButton.targetGraphic == graphic)
                return m_SaveButton;
            if (m_MinimizedIconButton != null &&
                m_MinimizedIconButton.targetGraphic == graphic)
                return m_MinimizedIconButton;
            if (m_SizeSlider != null &&
                m_SizeSlider.targetGraphic == graphic)
                return m_SizeSlider;
            if (m_AlphaSlider != null &&
                m_AlphaSlider.targetGraphic == graphic)
                return m_AlphaSlider;
            if (m_VolumeSlider != null &&
                m_VolumeSlider.targetGraphic == graphic)
                return m_VolumeSlider;
            return null;
        }

        private static bool SameColorBlock(ColorBlock a, ColorBlock b)
        {
            return a.normalColor == b.normalColor &&
                   a.highlightedColor == b.highlightedColor &&
                   a.pressedColor == b.pressedColor &&
                   a.selectedColor == b.selectedColor &&
                   a.disabledColor == b.disabledColor &&
                   a.colorMultiplier == b.colorMultiplier &&
                   a.fadeDuration == b.fadeDuration;
        }

        // Geometria dos hosts do cluster (a do BuildCluster/
        // BuildButton): botão/slider/texto movido ou encolhido por
        // fora ficava fora do painel/inalcançável sem disparar
        // reconstrução nenhuma — só existência era conferida.
        private void RestoreClusterGeometry()
        {
            RestoreClusterHost("Title", 1f,
                new Vector2(24f, -46f), new Vector2(-24f, -10f));
            RestoreClusterHost("Hint", 1f,
                new Vector2(24f, -72f), new Vector2(-24f, -48f));
            RestoreClusterHost("MinimizeButton", 0f,
                new Vector2(684f, -56f), new Vector2(728f, -12f));
            RestoreClusterHost("Warning", 1f,
                new Vector2(24f, -94f), new Vector2(-24f, -74f));
            RestoreClusterHost("RestoreButton", 0f,
                new Vector2(24f, -154f), new Vector2(254f, -98f));
            RestoreClusterHost("CancelButton", 0f,
                new Vector2(266f, -154f), new Vector2(466f, -98f));
            RestoreClusterHost("SaveButton", 0f,
                new Vector2(478f, -154f), new Vector2(716f, -98f));
            RestoreClusterHost("Selected", 0f,
                new Vector2(24f, -196f), new Vector2(274f, -160f));
            RestoreClusterHost("SizeLabel", 0f,
                new Vector2(282f, -196f), new Vector2(368f, -160f));
            RestoreClusterHost("SizeSlider", 0f,
                new Vector2(372f, -196f), new Vector2(612f, -160f));
            RestoreClusterHost("SizeValue", 0f,
                new Vector2(620f, -196f), new Vector2(716f, -160f));
            RestoreClusterHost("AlphaLabel", 0f,
                new Vector2(24f, -238f), new Vector2(274f, -202f));
            RestoreClusterHost("AlphaSlider", 0f,
                new Vector2(372f, -238f), new Vector2(612f, -202f));
            RestoreClusterHost("AlphaValue", 0f,
                new Vector2(620f, -238f), new Vector2(716f, -202f));
            RestoreClusterHost("VolumeLabel", 0f,
                new Vector2(24f, -280f), new Vector2(144f, -244f));
            RestoreClusterHost("VolumeSlider", 0f,
                new Vector2(372f, -280f), new Vector2(612f, -244f));
            RestoreClusterHost("VolumeValue", 0f,
                new Vector2(620f, -280f), new Vector2(716f, -244f));
        }

        private void RestoreClusterHost(string hostName, float anchorMaxX,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var host = m_Cluster.Find(hostName) as RectTransform;
            if (host == null) return;
            // Todo host do cluster (botão/slider/texto) varrido:
            // Canvas/raycaster/grupo estranho num só deles matava
            // aquela peça sem disparar reconstrução nenhuma.
            RepairStrayCanvasAndGroup(host.gameObject);
            RestoreRect(host, new Vector2(0f, 1f),
                new Vector2(anchorMaxX, 1f), offsetMin, offsetMax);
            // Filho estranho dentro do host idem: por cima de
            // Salvar/slider e com handler próprio, interceptava o
            // toque antes do dono (o do slider ainda mudava
            // tamanho/opacidade/volume ao ser arrastado). Só os
            // filhos da construção ficam — botão: rótulo (e a área
            // de toque, no minimizar); slider: as quatro peças
            // (o interior delas é varrido em RestoreSliderParts);
            // texto: nenhum.
            if (hostName == "MinimizeButton")
                DestroyStrayChildren(host, host.Find("HitArea"),
                    host.Find("Label"));
            else if (hostName == "RestoreButton" ||
                     hostName == "CancelButton" ||
                     hostName == "SaveButton")
                DestroyStrayChildren(host, host.Find("Label"));
            else if (hostName == "SizeSlider" ||
                     hostName == "AlphaSlider" ||
                     hostName == "VolumeSlider")
                DestroyStrayChildren(host, host.Find("HitArea"),
                    host.Find("Background"), host.Find("Fill Area"),
                    host.Find("Handle Slide Area"));
            else
                DestroyStrayChildren(host);
        }

        private void RepairStaticClusterText(string hostName,
            string content, int fontSize, TextAnchor alignment,
            Color color, FontStyle style)
        {
            var host = m_Cluster.Find(hostName) as RectTransform;
            if (host == null) return;
            if (!host.gameObject.activeSelf)
                host.gameObject.SetActive(true);
            Text text = host.GetComponent<Text>();
            if (text == null) return; // reconstrução do cluster refaz
            if (!text.enabled) text.enabled = true;
            if (text.raycastTarget) text.raycastTarget = false;
            if (text.text != content) text.text = content;
            if (text.fontSize != fontSize) text.fontSize = fontSize;
            if (text.alignment != alignment) text.alignment = alignment;
            if (text.color != color) text.color = color;
            if (text.fontStyle != style) text.fontStyle = style;
        }

        private bool RepairSliderConfig(Slider slider, float min, float max)
        {
            if (slider == null) return false;
            if (slider.direction == Slider.Direction.LeftToRight &&
                !slider.wholeNumbers &&
                slider.minValue == min && slider.maxValue == max)
                return false;
            bool wasUpdating = m_UpdatingCluster;
            m_UpdatingCluster = true;
            try
            {
                slider.direction = Slider.Direction.LeftToRight;
                slider.wholeNumbers = false;
                slider.minValue = min;
                slider.maxValue = max;
            }
            finally
            {
                m_UpdatingCluster = wasUpdating;
            }
            return true;
        }

        private bool RepairClusterText(string hostName, ref Text field,
            int fontSize, TextAnchor alignment, Color color, FontStyle style)
        {
            if (field != null)
            {
                // Host escondido/componente desligado: aviso e %
                // somem do painel expandido do mesmo jeito. Raycast
                // ligado roubava o arrasto atrás do painel.
                if (!field.gameObject.activeSelf)
                    field.gameObject.SetActive(true);
                if (!field.enabled) field.enabled = true;
                if (field.raycastTarget) field.raycastTarget = false;
                return false;
            }
            var host = m_Cluster.Find(hostName) as RectTransform;
            if (host == null) return false;
            if (!host.gameObject.activeSelf)
                host.gameObject.SetActive(true);
            field = HudTheme.AddText(host, "", fontSize, alignment, color,
                style);
            return field != null;
        }

        private Slider RepairClusterSlider(string hostName, Slider current,
            float min, float max, float value,
            UnityEngine.Events.UnityAction<float> onChanged)
        {
            if (current != null) return current;
            var host = m_Cluster.Find(hostName) as RectTransform;
            if (host == null) return null;
            for (int i = host.childCount - 1; i >= 0; i--)
            {
                GameObject child = host.GetChild(i).gameObject;
                child.SetActive(false);
                Object.Destroy(child);
            }
            return BuildSlider(host, min, max, value, onChanged);
        }

        private static void EnsureSliderAlive(Slider slider,
            bool interactable)
        {
            if (slider == null) return;
            if (!slider.gameObject.activeSelf)
                slider.gameObject.SetActive(true);
            if (!slider.enabled) slider.enabled = true;
            // interactable desligado por fora só voltava numa ação
            // do painel (UpdateCluster): seekbar morta em silêncio.
            if (slider.interactable != interactable)
                slider.interactable = interactable;
            RepairStrayCanvasAndGroup(slider.gameObject);
            // Feedback desligado: slider arrasta sem a guarda de
            // multitoque (segundo dedo salta o valor) e sem o
            // estado de toque.
            var feedback = slider.GetComponent<HudSliderFeedback>();
            if (feedback != null && !feedback.enabled)
                feedback.enabled = true;
            RestoreSliderParts(slider);
        }

        // Peças internas da seekbar: estado/geometria no lugar
        // (destruída é reconstrução do cluster, SliderInternalsBroken).
        // Fill/Handle não têm geometria restaurada — quem manda
        // nelas é o próprio Slider conforme o valor; cor de
        // Fill/Track/Halo e escala do knob são do feedback.
        private static void RestoreSliderParts(Slider slider)
        {
            Transform host = slider.transform;
            RestoreSliderPart(host, "HitArea",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                null, Color.clear, raycast: true);
            RestoreSliderPart(host, "Background",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0f, -6f), new Vector2(0f, 6f),
                HudCustomizeSprites.SliderTrack, null, raycast: false);
            RestoreSliderPart(host, "Fill Area",
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, -5f), new Vector2(-11f, 5f),
                null, null, raycast: false);
            RestoreSliderPart(host, "Handle Slide Area",
                Vector2.zero, Vector2.one,
                new Vector2(10f, 0f), new Vector2(-10f, 0f),
                null, null, raycast: false);
            // Fill/Handle/Halo: só ativo/gráfico (geometria e cor
            // têm dono — Slider e feedback).
            RestoreSliderGraphic(host, "Fill Area/Fill",
                HudCustomizeSprites.SliderFill, raycast: false,
                Image.Type.Sliced);
            RestoreSliderGraphic(host, "Handle Slide Area/Handle",
                HudCustomizeSprites.SliderKnob, raycast: true,
                Image.Type.Simple);
            Transform halo = host.Find("Handle Slide Area/Handle/TouchHalo");
            if (halo != null)
            {
                RepairStrayCanvasAndGroup(halo.gameObject);
                if (!halo.gameObject.activeSelf)
                    halo.gameObject.SetActive(true);
                RestoreRectAt((RectTransform)halo,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(54f, 54f), new Vector2(0f, 1f),
                    restorePosition: true);
                Image haloImage = halo.GetComponent<Image>();
                if (haloImage != null)
                {
                    if (!haloImage.enabled) haloImage.enabled = true;
                    if (haloImage.raycastTarget)
                        haloImage.raycastTarget = false;
                    if (haloImage.sprite != HudCustomizeSprites.SliderHalo)
                        haloImage.sprite = HudCustomizeSprites.SliderHalo;
                }
            }
            // Filho estranho dentro de uma peça interna: nas áreas
            // (Fill/Handle) ele desenhava/recebia toque por cima da
            // seekbar fora de qualquer referência; nas folhas
            // (HitArea/trilha/Fill/halo), grande e com handler
            // próprio, interceptava o arrasto do slider. Só o
            // filho da construção fica em cada área.
            DestroyStrayChildren(host.Find("HitArea") as RectTransform);
            DestroyStrayChildren(
                host.Find("Background") as RectTransform);
            var fillArea = host.Find("Fill Area") as RectTransform;
            if (fillArea != null)
            {
                DestroyStrayChildren(fillArea, fillArea.Find("Fill"));
                DestroyStrayChildren(
                    fillArea.Find("Fill") as RectTransform);
            }
            var handleArea =
                host.Find("Handle Slide Area") as RectTransform;
            if (handleArea != null)
            {
                DestroyStrayChildren(handleArea,
                    handleArea.Find("Handle"));
                var handleRect =
                    handleArea.Find("Handle") as RectTransform;
                if (handleRect != null)
                {
                    DestroyStrayChildren(handleRect,
                        handleRect.Find("TouchHalo"));
                    DestroyStrayChildren(handleRect.Find("TouchHalo")
                        as RectTransform);
                }
            }
        }

        private static void RestoreSliderPart(Transform host, string path,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax,
            Sprite sprite, Color? color, bool raycast)
        {
            var part = host.Find(path) as RectTransform;
            if (part == null) return;
            // Canvas estranho numa peça interna (HitArea/trilha/
            // áreas): seekbar sem toque ou sem desenho mesmo com
            // o host do slider limpo.
            RepairStrayCanvasAndGroup(part.gameObject);
            if (!part.gameObject.activeSelf)
                part.gameObject.SetActive(true);
            RestoreRect(part, anchorMin, anchorMax, offsetMin, offsetMax);
            Image image = part.GetComponent<Image>();
            if (image == null) return;
            if (!image.enabled) image.enabled = true;
            if (image.raycastTarget != raycast)
                image.raycastTarget = raycast;
            if (image.sprite != sprite) image.sprite = sprite;
            if (color.HasValue && image.color != color.Value)
                image.color = color.Value;
            if (sprite != null && image.type != Image.Type.Sliced)
                image.type = Image.Type.Sliced;
        }

        private static void RestoreSliderGraphic(Transform host,
            string path, Sprite sprite, bool raycast, Image.Type type)
        {
            Transform part = host.Find(path);
            if (part == null) return;
            RepairStrayCanvasAndGroup(part.gameObject);
            if (!part.gameObject.activeSelf)
                part.gameObject.SetActive(true);
            Image image = part.GetComponent<Image>();
            if (image == null) return;
            if (!image.enabled) image.enabled = true;
            if (image.raycastTarget != raycast)
                image.raycastTarget = raycast;
            if (image.sprite != sprite) image.sprite = sprite;
            if (image.type != type) image.type = type;
        }

        private void SyncHandles()
        {
            if (m_Root == null) return;
            if (m_Overlay == null)
            {
                // Overlay inteiro destruído por fora: antes isto era
                // retorno seco e, com o editor aberto, prendia a
                // sessão (produtores em quarentena, sem painel/ícone
                // p/ Salvar/Cancelar/reabrir); fechado, a próxima
                // abertura lançava no SetActive do overlay morto.
                // Reconstrói tudo já neste frame — alças (mira segue
                // sem alça), painel/ícone conforme PanelMinimized e
                // botões pela mesma fachada/quarentena da construção.
                // Aviso vigente é reaplicado (m_LastWarning zerado
                // força a escrita no texto/ícone novos abaixo) e o
                // painel nasce sincronizado com a seleção; o
                // EnsureOverlayBlocker seguinte põe o overlay como
                // última irmã e ativo só se o editor estiver aberto.
                m_LastWarning = null;
                DestroyPanelOrphans();
                BuildOverlay();
                UpdateCluster();
            }
            // Fundo/bloqueador/alças da quarentena no lugar, painel/
            // ícone sempre acima das alças (desenho e toque) e
            // exatamente um dos dois visível (expandido ou o ícone
            // pequeno de reabrir).
            EnsureOverlayBlocker();
            EnsurePanelOnTop();
            SyncPanelVisibility();
            RepairClusterControls();
            // Estado de renderização abaixo do Graphic (alpha/cor do
            // CanvasRenderer, material, cull, hit-test, tint do
            // Selectable): peça invisível/inclicável com todos os
            // reparos acima enxergando-a "viva" volta ao padrão.
            RepairGraphicRenderState();
            // Na camada de alças só as alças referenciadas vivem:
            // resíduo de mira ou duplicata sem referência (handle
            // órfão de reconstrução anterior) desenhava moldura e
            // comia toque fora de qualquer entrada — a mira nunca
            // tem moldura neste editor, nem como resíduo.
            if (m_HandlesLayer != null)
            {
                for (int i = m_HandlesLayer.childCount - 1; i >= 0; i--)
                {
                    Transform child = m_HandlesLayer.GetChild(i);
                    bool referenced = false;
                    foreach (Entry e in m_Entries)
                        if (e.Handle != null && child == e.Handle)
                        {
                            referenced = true;
                            break;
                        }
                    if (referenced) continue;
                    child.gameObject.SetActive(false);
                    Object.Destroy(child.gameObject);
                }
            }
            Rect rootRect = m_Root.rect;
            FitClusterToRoot(rootRect);
            HashSet<string> overlapping = ComputeOverlappingButtons();
            bool buttonsOverlap = overlapping.Count > 0;
            bool weaponPairOverlap = AddWeaponCardRowOverlap(overlapping);

            foreach (Entry e in m_Entries)
            {
                // Alça destruída/quebrada por fora volta já neste
                // frame (antes a entrada era pulada para sempre);
                // resíduo de mira é destruído, nunca reconstruído.
                RepairHandleIfBroken(e);
                if (e.Handle == null) continue;
                // Só elemento encontrado E visível ganha alça: id ainda
                // não pousado pelas frentes (fase 3: fileira de armas,
                // botão da mochila) ou elemento oculto pela própria
                // frente não deixa moldura flutuando — e nunca há moldura
                // no centro, porque a mira central não é um item do
                // catálogo.
                bool show = IsOpen && e.Found &&
                            !IsCrosshairHandleId(e.Def.Id) &&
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
                // Parte da alça destruída por fora não pode lançar a
                // cada frame e congelar as alças seguintes nem o
                // aviso/ícone sincronizados depois do laço.
                if (e.HandleFill != null)
                    e.HandleFill.color = selected
                        ? HandleFillSelected : HandleFillNormal;
                if (e.HandleOutline != null)
                    e.HandleOutline.color = overlapping.Contains(e.Def.Id)
                        ? HandleOutlineWarning
                        : selected ? HandleOutlineSelected : HandleOutlineNormal;
                if (e.HandleLabel != null &&
                    e.HandleLabel.activeSelf != selected)
                    e.HandleLabel.SetActive(selected);
                if (e.ResizeGrip != null &&
                    e.ResizeGrip.activeSelf != selected)
                    e.ResizeGrip.SetActive(selected);
                if (selected)
                {
                    if (e.HandleLabel != null)
                        PositionLabel(e, min, max, rootRect);
                    if (e.ResizeGrip != null)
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
                // Minimizado, o texto de aviso some com o painel: o ícone
                // de reabrir avermelha enquanto houver sobreposição, para
                // o aviso não se perder justamente ao arrastar controles
                // para a área liberada. A cor persiste expandido/minimizado
                // (só o ícone a mostra) e volta ao normal sem sobreposição.
                if (m_MinimizedIconBg != null)
                    m_MinimizedIconBg.color = warning.Length > 0
                        ? MinimizedIconWarningColor : MinimizedIconColor;
            }

            // Selecionado sumiu/voltou (frente esconde o elemento,
            // ex.: card/fileira sem arma) com o editor aberto: a alça
            // já acompanhou acima, mas tamanho/opacidade só
            // resincronizavam numa ação do painel — slider seguia
            // editando às cegas o elemento invisível, ou morto depois
            // de ele voltar. Só na transição, sem custo por frame.
            if (IsSelectedEditable() != m_SelectedShownEditable)
                UpdateCluster();
        }

        /// <summary>
        /// Selecionado de verdade editável agora: existe, foi
        /// encontrado, está visível e não é a mira. Fora disso
        /// tamanho/opacidade ficam desabilitados (nome/% continuam no
        /// painel p/ a seleção não parecer perdida).
        /// </summary>
        private bool IsSelectedEditable()
        {
            return m_SelectedId != null &&
                   !IsCrosshairHandleId(m_SelectedId) &&
                   m_ById.TryGetValue(m_SelectedId, out Entry selected) &&
                   selected.Found &&
                   selected.Target.gameObject.activeInHierarchy;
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
            // Raiz mais estreita/baixa que o desenho: o clamp de um
            // lado só empurraria o centro para fora do outro — centra
            // na raiz, que é o máximo que cabe.
            // Os dois lados: elemento pequeno encostado na esquerda/
            // topo também deixava metade do desenho fora da área.
            float clampedX = rootRect.width >= GripVisualSize
                ? Mathf.Clamp(centerX,
                    rootRect.xMin + half, rootRect.xMax - half)
                : rootRect.center.x;
            float clampedY = rootRect.height >= GripVisualSize
                ? Mathf.Clamp(centerY,
                    rootRect.yMin + half, rootRect.yMax - half)
                : rootRect.center.y;
            grip.anchoredPosition =
                new Vector2(clampedX - centerX, clampedY - centerY);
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
            float labelLo = rootRect.xMin - handleLeft;
            float labelHi = rootRect.xMax - LabelWidth - handleLeft;
            // Raiz mais estreita que o rótulo: Clamp com min > max
            // devolve uma ponta e joga o rótulo quase todo para fora
            // de um lado só — centra o excesso dos dois lados.
            float labelX = labelHi >= labelLo
                ? Mathf.Clamp(0f, labelLo, labelHi)
                : (labelLo + labelHi) * 0.5f;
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
                // Mira nunca é item: nem entra no aviso de sobreposição,
                // mesmo se um alias dela um dia voltar a esta lista.
                if (IsCrosshairHandleId(id)) continue;
                if (!m_ById.TryGetValue(id, out Entry e) || !e.Found) continue;
                // Oculto pela própria frente não recebe toque: sem
                // isto ele gerava aviso/contorno vermelho/ícone
                // avermelhado por uma sobreposição que não existe na
                // tela (mesma regra do par card×fileira abaixo).
                if (!e.Target.gameObject.activeInHierarchy) continue;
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
            // Mesmo sem o texto do selecionado, registra o estado
            // mostrado p/ o SyncHandles não chamar isto a cada frame.
            m_SelectedShownEditable = IsSelectedEditable();
            if (m_SelectedText == null) return;
            // try/finally: uma exceção aqui não pode deixar a trava
            // ligada, senão tamanho/opacidade/volume morrem na sessão.
            m_UpdatingCluster = true;
            try
            {
                Entry selected = null;
                // Mira nunca é o selecionado: tamanho/opacidade dela
                // não são ajustáveis (sliders desabilitados, "—").
                if (m_SelectedId != null &&
                    !IsCrosshairHandleId(m_SelectedId))
                    m_ById.TryGetValue(m_SelectedId, out selected);
                // Nome/% do selecionado mesmo oculto/não encontrado
                // (seleção preservada), mas os sliders só operam com
                // ele visível: editar tamanho/opacidade às cegas
                // gravava no Salvar sem prévia nenhuma na tela.
                bool editable = m_SelectedShownEditable;
                // Só o nome: "Selecionado: Histórico de eliminações" não
                // caberia nos 250u da coluna sem invadir o rótulo Tamanho.
                m_SelectedText.text = selected != null
                    ? selected.Def.DisplayName : "—";
                if (m_SizeSlider != null)
                {
                    m_SizeSlider.interactable = editable;
                    if (selected != null) m_SizeSlider.value = selected.Current.Scale;
                }
                if (m_SizeValueText != null)
                    m_SizeValueText.text = selected != null
                        ? Mathf.RoundToInt(selected.Current.Scale * 100f) + "%" : "—";
                if (m_AlphaSlider != null)
                {
                    m_AlphaSlider.interactable = editable;
                    if (selected != null) m_AlphaSlider.value = selected.Current.Alpha;
                }
                if (m_AlphaValueText != null)
                    m_AlphaValueText.text = selected != null
                        ? Mathf.RoundToInt(selected.Current.Alpha * 100f) + "%" : "—";
                if (m_VolumeSlider != null)
                {
                    // Volume não depende de seleção: sempre operável
                    // (desligado por fora não pode ficar morto).
                    m_VolumeSlider.interactable = true;
                    m_VolumeSlider.value = PlayerPanelModule.Volume;
                }
                if (m_VolumeValueText != null)
                    m_VolumeValueText.text =
                        Mathf.RoundToInt(PlayerPanelModule.Volume * 100f) + "%";
            }
            finally
            {
                m_UpdatingCluster = false;
            }
        }

        private void OnSizeSliderChanged(float value)
        {
            // Mesmo guarda das ações: evento atrasado/reentrante com o
            // editor fechado ou em quarentena não edita a prévia fora
            // da sessão (SetElementScale não exige IsOpen).
            if (m_UpdatingCluster || !PanelActionAllowed ||
                m_SelectedId == null ||
                IsCrosshairHandleId(m_SelectedId)) return;
            // Selecionado sumiu no meio do gesto: não edita às cegas
            // e a seekbar volta ao valor real dele.
            if (!IsSelectedEditable()) { UpdateCluster(); return; }
            // Sucesso já resincroniza slider/% via UpdateCluster (com o
            // valor sanitizado 0,60–1,60); falha (id inválido) também,
            // para a seekbar nunca mostrar tamanho não aplicado.
            if (!SetElementScale(m_SelectedId, value)) UpdateCluster();
        }

        private void OnAlphaSliderChanged(float value)
        {
            if (m_UpdatingCluster || !PanelActionAllowed ||
                m_SelectedId == null ||
                IsCrosshairHandleId(m_SelectedId)) return;
            if (!IsSelectedEditable()) { UpdateCluster(); return; }
            // Idem tamanho: opacidade sanitizada 0,15–1,0 ou resync.
            if (!SetElementAlpha(m_SelectedId, value)) UpdateCluster();
        }

        private void OnVolumeSliderChanged(float value)
        {
            if (m_UpdatingCluster || !PanelActionAllowed) return;
            PlayerPanelModule.SetVolume(value);
            if (m_VolumeValueText != null)
                m_VolumeValueText.text =
                    Mathf.RoundToInt(PlayerPanelModule.Volume * 100f) + "%";
        }
    }
}
