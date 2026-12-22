using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile
{
    /// <summary>
    /// Identidade visual compartilhada do HUD (brief do Fabio + imagem de referência):
    /// fundos escuros semitransparentes (25–40%), ícones brancos, bordas finas discretas,
    /// cantos levemente arredondados, sem neon/brilho. Sprites gerados por código (sem assets externos).
    /// Resolução de referência do Canvas: 1672×941 (a da imagem). Use âncoras em fração de tela.
    /// </summary>
    public static class HudTheme
    {
        public static readonly Color Panel = new Color(0.04f, 0.06f, 0.09f, 0.38f);
        public static readonly Color PanelSoft = new Color(0.04f, 0.06f, 0.09f, 0.28f);
        public static readonly Color Border = new Color(1f, 1f, 1f, 0.28f);
        public static readonly Color TextWhite = Color.white;
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.75f);
        public static readonly Color Red = new Color(0.92f, 0.25f, 0.25f, 1f);
        public static readonly Color Green = new Color(0.25f, 0.85f, 0.35f, 1f);
        public static readonly Color Yellow = new Color(0.95f, 0.80f, 0.25f, 1f);
        public static readonly Color SelectedBorder = new Color(0.98f, 0.78f, 0.15f, 1f);

        private static Font s_Font;
        public static Font Font
        {
            get
            {
                if (s_Font == null)
                    s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return s_Font;
            }
        }

        private static Sprite s_RoundedPanel;
        /// <summary>Painel arredondado com borda fina (9-slice). Tingir via Image.color.</summary>
        public static Sprite RoundedPanel
        {
            get
            {
                if (s_RoundedPanel == null)
                    s_RoundedPanel = MakeRoundedSprite(128, 26, 2, Color.white, new Color(1, 1, 1, 0.55f));
                return s_RoundedPanel;
            }
        }

        private static Sprite s_Circle;
        public static Sprite Circle
        {
            get
            {
                if (s_Circle == null) s_Circle = MakeCircleSprite(128, Color.white, Color.clear, 0f);
                return s_Circle;
            }
        }

        private static Sprite s_RingButton;
        /// <summary>Botão circular semitransparente com contorno fino (tingir via Image.color).</summary>
        public static Sprite RingButton
        {
            get
            {
                if (s_RingButton == null)
                    s_RingButton = MakeCircleSprite(160, new Color(1, 1, 1, 0.85f), new Color(1, 1, 1, 0.9f), 3f);
                return s_RingButton;
            }
        }

        /// <summary>Cria um RectTransform filho com âncoras em fração de tela (0..1) e offsets em px de referência.</summary>
        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        /// <summary>Retângulo ancorado num ponto, com tamanho fixo em px de referência (1672×941).</summary>
        public static RectTransform RectAt(Transform parent, string name,
            Vector2 anchor, Vector2 pivot, Vector2 size, Vector2 anchoredPos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            return rt;
        }

        public static Image AddImage(RectTransform rt, Sprite sprite, Color color, bool raycast = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite == RoundedPanel) img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>
        /// PERFORMANCE (sub-canvases dinâmicos; fase 1: minimapa) — põe um
        /// Canvas aninhado SÓ VISUAL no próprio elemento, isolando o batch
        /// dele do Canvas raiz do HUD. Sem isto, um gráfico que muda por
        /// frame (seta/contornos do minimapa andando/olhando; nas fases
        /// seguintes, knob do joystick e barras) suja o batch raiz inteiro
        /// (&gt;100 gráficos) e força Canvas.BuildBatch de tudo a cada frame
        /// de movimento/arrasto. Com o sub-canvas, só o batch pequeno do
        /// elemento é reconstruído; o resto do HUD nem percebe.
        ///
        /// Contrato (não afrouxar sem medir):
        /// - Só visual: NENHUM gráfico do elemento pode ter
        ///   raycastTarget=true, nenhum Selectable descendente e NÃO há
        ///   GraphicRaycaster aqui — quem recebe toque continua no Canvas
        ///   raiz (botões, joystick, área de câmera). Gráfico com
        ///   raycastTarget dentro de um sub-canvas sem raycaster próprio
        ///   nunca é atingido: seria toque morto silencioso.
        /// - overrideSorting=false: a ordem de desenho continua sendo a
        ///   da hierarquia (ordem de irmãos no raiz), sem sortingOrder
        ///   próprio — o elemento não pula para cima/baixo dos vizinhos
        ///   nem do overlay de personalização.
        /// - Sem CanvasScaler: a escala continua vindo do scaler do raiz
        ///   (1672×941); sub-canvas não reescala nada.
        /// - additionalShaderChannels copiado do Canvas raiz e
        ///   pixelPerfect desligado, para o desenho sair idêntico ao de
        ///   antes (mesmos canais de vértice, sem snap de pixel novo).
        /// - Chamar DEPOIS de construir todos os filhos do elemento (as
        ///   guardas só enxergam quem já existe) e no elemento em si —
        ///   nunca num filho entre um Mask e os filhos dele (o stencil
        ///   do Mask precisa ficar no mesmo batch que os recortados;
        ///   no minimapa o Canvas vai no "Minimap", acima do MapClip).
        /// - Não muda âncoras/pivôs/tamanho/ordem de irmãos/nome: a
        ///   personalização (arrastar/escala/layout salvo por
        ///   id/caminho) não percebe o Canvas.
        /// - ALPHA — o ponto que quase vazou nos menus: o alpha de um
        ///   CanvasGroup ANCESTRAL não atravessa o Canvas aninhado.
        ///   Quem vale é o CanvasGroup no PRÓPRIO elemento. O grupo
        ///   raiz do bootstrap (alpha 0 nos menus, 1 em jogo) NÃO
        ///   esconde o elemento sozinho: sem espelho, moldura/fundo/
        ///   véu/"N" do minimapa ficariam desenhados sobre o menu (o
        ///   SetMapShown da view só desliga RawImage/contornos/seta).
        ///   Por isso o helper instala junto, no mesmo GameObject, um
        ///   CanvasGroup interno + <see cref="HudDynamicCanvas"/>: o
        ///   componente mantém group.alpha = opacidade do elemento
        ///   (ElementAlpha, delegada pela personalização) × produto
        ///   dos alphas de TODOS os CanvasGroups ancestrais (raiz e
        ///   intermediários, respeitando ignoreParentGroups), aplicado
        ///   já na instalação (sem piscar no primeiro frame) e a cada
        ///   LateUpdate, escrevendo só na transição. Elemento SEM
        ///   sub-canvas não entra nisso: ele já herda o alpha ancestral
        ///   e multiplicar de novo daria alpha ao quadrado.
        /// Guardas — TODAS validadas ANTES de qualquer mutação; qualquer
        /// uma recusa com LogError, devolve null e não toca em nada
        /// (nada é destruído nem reconfigurado silenciosamente):
        /// - sem Canvas ancestral: o elemento é/seria um Canvas raiz
        ///   (reconfigurá-lo mudaria sorting/escala do HUD inteiro) ou
        ///   ainda não está na hierarquia do HUD;
        /// - mais de um Canvas ancestral (Canvas intermediário entre o
        ///   raiz e o elemento): o produto de alpha/ordem passaria a
        ///   depender de um batch que este helper não controla;
        /// - Canvas já presente no elemento com overrideSorting (ex.:
        ///   camada do painel de personalização): não é um sub-canvas
        ///   dinâmico e a ordem de desenho dele não pode ser achatada;
        /// - CanvasScaler/GraphicRaycaster no elemento OU em qualquer
        ///   descendente: scaler quebraria a escala do raiz, raycaster
        ///   roubaria toque dele — quem os pôs decide, não se destrói;
        /// - Canvas descendente: escaparia do grupo interno igual ao
        ///   vazamento que este helper corrige;
        /// - gráfico com raycastTarget=true ou Selectable descendente:
        ///   o elemento não é só visual;
        /// - Mask/RectMask2D em ancestral: o recorte (stencil/clip)
        ///   vive no batch do Canvas pai e não recortaria os gráficos
        ///   deste sub-canvas — o elemento vazaria para fora da área
        ///   recortada. Mask DESCENDENTE (MapClip do minimapa) é o
        ///   caso normal e continua valendo;
        /// - CanvasGroup pré-existente no elemento com
        ///   ignoreParentGroups: ele declara escapar dos ancestrais,
        ///   o oposto do espelho — quem o pôs decide;
        /// - CanvasGroup DESCENDENTE (inclusive inativo) com
        ///   ignoreParentGroups: ele ignoraria também o grupo
        ///   interno do elemento e vazaria nos menus igual ao
        ///   vazamento que o espelho corrige. Descendente sem
        ///   ignoreParentGroups multiplica normalmente dentro do
        ///   sub-canvas e continua valendo.
        /// Idempotente: se o elemento já tiver o Canvas dinâmico +
        /// HudDynamicCanvas, revalida, reconfigura o existente e
        /// preserva o ElementAlpha vigente (nunca o produto já aplicado
        /// no grupo, que multiplicaria de novo).
        /// </summary>
        public static Canvas AddDynamicCanvas(RectTransform element)
        {
            if (element == null) return null;

            // ---- Validação (antes de mutar qualquer coisa) ----
            // Ancestrais: exatamente um Canvas (o raiz), sem recorte.
            // Busca a partir do pai também cobre o caso idempotente
            // (Canvas já presente no elemento não conta como ancestral).
            Canvas rootCanvas = null;
            for (Transform ancestor = element.parent; ancestor != null;
                 ancestor = ancestor.parent)
            {
                if (ancestor.GetComponent<Mask>() != null ||
                    ancestor.GetComponent<RectMask2D>() != null)
                    return Refuse(element, "Mask/RectMask2D no ancestral '" +
                        ancestor.name + "' (o recorte não atravessa o " +
                        "sub-canvas e o elemento vazaria para fora da área " +
                        "recortada). Ponha o Canvas no elemento recortador " +
                        "ou acima dele");
                Canvas ancestorCanvas = ancestor.GetComponent<Canvas>();
                if (ancestorCanvas == null) continue;
                if (rootCanvas != null)
                    return Refuse(element, "Canvas intermediário '" +
                        ancestorCanvas.name + "' entre o raiz e o elemento " +
                        "(sub-canvas dinâmico só aninha direto sob o Canvas " +
                        "raiz do HUD)");
                rootCanvas = ancestorCanvas;
            }
            if (rootCanvas == null)
                return Refuse(element, "sem Canvas ancestral (elemento " +
                    "é/seria Canvas raiz ou ainda não está na hierarquia " +
                    "do HUD; sub-canvas dinâmico só existe aninhado)");

            Canvas canvas = element.GetComponent<Canvas>();
            if (canvas != null && canvas.overrideSorting)
                return Refuse(element, "Canvas existente com " +
                    "overrideSorting (não é sub-canvas dinâmico; a ordem " +
                    "de desenho dele não será achatada)");

            // Só visual, no elemento e em todos os descendentes
            // (inclusive inativos: um filho desligado hoje pode ligar
            // amanhã já dentro do sub-canvas).
            if (element.GetComponentInChildren<CanvasScaler>(true) != null ||
                element.GetComponentInChildren<GraphicRaycaster>(true) != null)
                return Refuse(element, "CanvasScaler/GraphicRaycaster no " +
                    "elemento ou em descendente (a escala e o toque são do " +
                    "Canvas raiz). Nada foi removido; retire o componente " +
                    "ou não use AddDynamicCanvas neste elemento");
            foreach (Canvas descendant in
                     element.GetComponentsInChildren<Canvas>(true))
                if (descendant != null && descendant.gameObject != element.gameObject)
                    return Refuse(element, "Canvas descendente '" +
                        descendant.name + "' (ele escaparia do grupo " +
                        "interno de alpha igual ao vazamento nos menus)");
            foreach (Graphic graphic in
                     element.GetComponentsInChildren<Graphic>(true))
                if (graphic != null && graphic.raycastTarget)
                    return Refuse(element, "gráfico '" + graphic.name +
                        "' com raycastTarget=true dentro de sub-canvas só " +
                        "visual — ele nunca receberia toque. Corrija para " +
                        "false ou não use AddDynamicCanvas neste elemento");
            Selectable selectable =
                element.GetComponentInChildren<Selectable>(true);
            if (selectable != null)
                return Refuse(element, "Selectable descendente '" +
                    selectable.name + "' (elemento interativo não é só " +
                    "visual; o toque fica no Canvas raiz)");

            CanvasGroup group = element.GetComponent<CanvasGroup>();
            if (group != null && group.ignoreParentGroups)
                return Refuse(element, "CanvasGroup pré-existente com " +
                    "ignoreParentGroups (ele declara escapar dos " +
                    "ancestrais, o oposto do espelho de alpha)");
            foreach (CanvasGroup descendant in
                     element.GetComponentsInChildren<CanvasGroup>(true))
                if (descendant != null &&
                    descendant.gameObject != element.gameObject &&
                    descendant.ignoreParentGroups)
                    return Refuse(element, "CanvasGroup descendente '" +
                        descendant.name + "' com ignoreParentGroups " +
                        "(ele ignoraria o grupo interno do elemento e " +
                        "vazaria nos menus igual ao vazamento que o " +
                        "espelho corrige). Nada foi removido; retire o " +
                        "ignoreParentGroups ou não use AddDynamicCanvas " +
                        "neste elemento");

            // ---- Mutação (só depois de validar tudo) ----
            // Opacidade do elemento a preservar: a já delegada ao
            // componente (re-chamada idempotente), senão o alpha de um
            // grupo pré-existente (ex.: personalização já aplicou a
            // opacidade salva antes de o sub-canvas existir), senão 1.
            // Nunca ler o alpha do grupo quando o componente já existe:
            // ali já está o PRODUTO, e adotá-lo multiplicaria de novo.
            var dynamic = element.GetComponent<HudDynamicCanvas>();
            float elementAlpha = dynamic != null
                ? dynamic.ElementAlpha
                : group != null ? group.alpha : 1f;

            if (canvas == null)
                canvas = element.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = false;
            canvas.pixelPerfect = false;
            canvas.additionalShaderChannels =
                rootCanvas.additionalShaderChannels;

            if (group == null)
                group = element.gameObject.AddComponent<CanvasGroup>();
            if (dynamic == null)
                dynamic = element.gameObject.AddComponent<HudDynamicCanvas>();
            // Aplica o produto já agora (raiz × ancestrais × elemento):
            // nenhum frame com o elemento visível sobre o menu.
            dynamic.Init(group, elementAlpha);
            return canvas;
        }

        private static Canvas Refuse(RectTransform element, string reason)
        {
            Debug.LogError("[HudMobile] AddDynamicCanvas em '" +
                element.name + "': recusado — " + reason +
                ". Nada foi alterado.", element);
            return null;
        }

        public static Text AddText(RectTransform rt, string content, int fontSize,
            TextAnchor alignment = TextAnchor.MiddleLeft, Color? color = null, FontStyle style = FontStyle.Normal)
        {
            var txt = rt.gameObject.AddComponent<Text>();
            txt.font = Font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = alignment;
            txt.color = color ?? TextWhite;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }

        /// <summary>Sprite arredondado 9-slice: preenchimento branco (tingível) + borda.</summary>
        public static Sprite MakeRoundedSprite(int size, int radius, int border, Color fill, Color borderColor)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectSdf(x + 0.5f, y + 0.5f, size, radius);
                Color c;
                if (d > 0.5f) c = Color.clear;
                else if (d > -border) c = borderColor;
                else c = fill;
                // suavização de 1px na borda externa
                float a = Mathf.Clamp01(0.5f - d);
                c.a *= a;
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            int b = radius + border + 2;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>Círculo tingível; se ringWidth &gt; 0, desenha contorno na cor ringColor.</summary>
        public static Sprite MakeCircleSprite(int size, Color fill, Color ringColor, float ringWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float c = size / 2f, r = size / 2f - 1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c)) - r;
                Color col = (ringWidth > 0f && d > -ringWidth) ? ringColor : fill;
                col.a *= Mathf.Clamp01(0.5f - d);
                px[y * size + x] = col;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float RoundedRectSdf(float x, float y, int size, int radius)
        {
            float hx = size / 2f - radius, hy = size / 2f - radius;
            float qx = Mathf.Abs(x - size / 2f) - hx;
            float qy = Mathf.Abs(y - size / 2f) - hy;
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }
    }

    /// <summary>
    /// Espelho de alpha de um sub-canvas dinâmico (instalado por
    /// <see cref="HudTheme.AddDynamicCanvas"/> no mesmo GameObject do
    /// Canvas e do CanvasGroup interno do elemento).
    ///
    /// Por que existe: o alpha de CanvasGroup ancestral NÃO atravessa
    /// um Canvas aninhado — sem espelho, o elemento ignora o grupo
    /// raiz do bootstrap (alpha 0 nos menus) e vaza sobre o menu
    /// (minimapa: moldura/fundo/véu/"N"). Este componente mantém
    /// group.alpha = ElementAlpha × produto dos alphas de todos os
    /// CanvasGroups ancestrais (raiz × intermediários, parando num
    /// grupo com ignoreParentGroups, como a herança nativa faria).
    ///
    /// Delegação: quem define a opacidade do elemento é a
    /// personalização, escrevendo <see cref="ElementAlpha"/> (nunca o
    /// group.alpha direto, que é o produto). O setter aplica na hora;
    /// o LateUpdate (ordem 1000, depois dos fades comuns) reaplica
    /// quando um ancestral muda — sempre escrevendo só na transição,
    /// porque escrever alpha suja o batch do elemento. A varredura de
    /// ancestrais é curta (profundidade do HUD) e sem alocação.
    /// interactable/blocksRaycasts do grupo não são tocados aqui: a
    /// personalização já os espelha do grupo raiz.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class HudDynamicCanvas : MonoBehaviour
    {
        private CanvasGroup m_Group;
        private float m_ElementAlpha = 1f;

        /// <summary>
        /// Opacidade própria do elemento (a salva na personalização),
        /// antes do produto com os ancestrais. Escrever aplica o
        /// produto imediatamente — sem um frame vazando em menu.
        /// Rede de segurança (a personalização já limita o salvo a
        /// 0,15–1 antes de delegar; aqui 0 continua válido): fora de
        /// [0,1] satura, e NaN/infinito viram 1 — Mathf.Clamp01(NaN)
        /// devolve NaN, que envenenaria o produto e faria o
        /// ApplyAlpha escrever alpha todo LateUpdate
        /// (Approximately com NaN é sempre falso), sujando o batch
        /// do elemento a cada frame.
        /// </summary>
        public float ElementAlpha
        {
            get => m_ElementAlpha;
            set
            {
                m_ElementAlpha = SanitizeAlpha(value);
                ApplyAlpha();
            }
        }

        internal void Init(CanvasGroup group, float elementAlpha)
        {
            m_Group = group;
            // Mesma rede do setter: o valor pode vir do alpha de um
            // grupo pré-existente, que ninguém saneou.
            m_ElementAlpha = SanitizeAlpha(elementAlpha);
            ApplyAlpha();
        }

        private static float SanitizeAlpha(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 1f;
            return Mathf.Clamp01(value);
        }

        private void OnEnable() => ApplyAlpha();

        private void LateUpdate() => ApplyAlpha();

        private void ApplyAlpha()
        {
            if (m_Group == null) m_Group = GetComponent<CanvasGroup>();
            if (m_Group == null) return;
            float alpha = m_ElementAlpha;
            for (Transform ancestor = transform.parent; ancestor != null;
                 ancestor = ancestor.parent)
            {
                CanvasGroup group = ancestor.GetComponent<CanvasGroup>();
                if (group == null) continue;
                alpha *= group.alpha;
                // Como na herança nativa: grupo que ignora os pais
                // corta o produto acima dele.
                if (group.ignoreParentGroups) break;
            }
            if (!Mathf.Approximately(m_Group.alpha, alpha))
                m_Group.alpha = alpha;
        }
    }
}
