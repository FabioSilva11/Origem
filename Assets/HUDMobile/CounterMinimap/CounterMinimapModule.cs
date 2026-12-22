using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.CounterMinimap
{
    /// <summary>
    /// Frente 2 (fase 3) — Minimapa + contador de jogadores restantes
    /// (canto superior ESQUERDO, como na referência nova ref-hud-ff.jpg).
    ///
    /// Layout novo (px de referência, Canvas 1672×941, raiz = área segura
    /// do Core; x da esquerda, y do topo):
    ///   Minimap               x 26..253,  y 22..232  (227×210)
    ///   PlayersRemainingPanel x 26..253,  y 240..290 (227×50, faixa logo
    ///                         abaixo do mapa, mesma largura, sem cobri-lo)
    ///   >>> BLOCO TERMINA em y=290 (x até 253). Frente 3 (painel do
    ///       jogador/histórico): começar em y&gt;=302 (respiro de 12 px),
    ///       alinhado em x=26 — ex.: âncora/pivot (0,1),
    ///       anchoredPosition (26,-302). Com painel de 60 + respiro 10 +
    ///       histórico de 106 (3×30+2×8), o histórico termina em y=478.
    /// O mapa encolheu de 265×245 (fase 2, topo-direita, onde só havia
    /// contador+mapa) para 227×210 (~13,6% da largura; a referência nova
    /// tem o mapa em ~11–12% e o brief pedia ~14%): na coluna esquerda
    /// ele divide o espaço com contador, painel do jogador, histórico e
    /// joystick. Mantida a proporção ~1,08 da RenderTexture 256×237 da
    /// view, para a planta não deformar. O contador virou faixa da largura
    /// do mapa com o rótulo em duas linhas ("Jogadores / restantes"):
    /// em uma linha, na largura do mapa, a fonte cairia para ~15 px.
    ///
    /// Minimapa: cantos arredondados, fundo escuro semitransparente,
    /// borda fina cinza, geometria do cenário em contornos/linhas
    /// (MinimapOutlineGraphic) sobre preenchimento fosco, seta na posição
    /// real do jogador girando conforme a direção da CÂMERA e "N" no
    /// canto superior direito interno (norte fixo para cima). Sem zona
    /// segura/perigo, círculos, temporizador ou legendas. Contador:
    /// número real de vivos em destaque + separador fino + rótulo branco,
    /// sem ícone. Visual próprio do nosso HUD (azul-marinho translúcido,
    /// sem neon), não cópia do Free Fire. A lógica viva (contagem +
    /// câmera ortográfica) fica em <see cref="CounterMinimapView"/>.
    ///
    /// Responsividade/safe-area (auditoria por cálculo, fase 3): o
    /// CanvasScaler do Core é ScaleWithScreenSize 1672×941 com match 0,5,
    /// então o canvas mede 1672×941 em 16:9, ~1846×852 em 19,5:9,
    /// ~1870×841 em 20:9 e ~1448×1086 em 4:3 (largura×altura = 1672×941
    /// sempre). Mapa e contador são ancorados no CANTO superior esquerdo
    /// da área segura (âncora/pivot 0,1) com tamanho/margens fixos em px
    /// de referência: nada distorce, notch/canto arredondado desloca o
    /// bloco inteiro (a raiz já é a SafeArea do Core). Largura do bloco:
    /// 13,6% da largura do canvas em 16:9, 12,3% em 19,5:9, 12,1% em
    /// 20:9 e 15,7% em 4:3. Sem invasão: à direita o bloco termina em
    /// x=253, longe da mira central (x&gt;=724 mesmo em 4:3) e do bloco
    /// arma/munição do topo-direita; embaixo, com a Frente 3 encaixada
    /// como acima (histórico até y=478), o toque do joystick (centro em
    /// 20,83% da altura a partir da base, raio de toque 145) começa em
    /// y=600 (16:9), 530 (19,5:9), 521 (20:9, o menor vão: 43 px até a
    /// área de toque invisível, 83 até a base visual) e 715 (4:3).
    /// Nenhum gráfico dos dois elementos é raycastTarget (painéis,
    /// textos, RawImage, contornos e seta são todos false), então nunca
    /// roubam toque da câmera/botões. O "Minimap" tem ainda um Canvas
    /// aninhado só visual (HudTheme.AddDynamicCanvas, fase 1 dos
    /// sub-canvases dinâmicos) para a seta/contornos por frame não
    /// sujarem o batch raiz; o contador fica fora dele.
    /// Nomes estáveis para a personalização: "PlayersRemainingPanel" e
    /// "Minimap", filhos de "CounterMinimap" (caminhos do catálogo
    /// inalterados); este código nunca reaplica posição/tamanho em
    /// runtime, então arrastar/redimensionar salvo não é sobrescrito —
    /// layout salvo da fase 2 é offset sobre esta nova base, e
    /// "Restaurar padrão" volta para este layout.
    /// </summary>
    [HudModule(30)]
    public sealed class CounterMinimapModule : IHudModule
    {
        // Medidas em px de referência (Canvas 1672×941), canto superior
        // esquerdo da área segura. Geometria final do bloco (x da
        // esquerda, y do topo): Minimap 26..253 × 22..232; contador
        // 26..253 × 240..290. Bloco termina em y=290 — Frente 3 começa
        // em y>=302 (ver o resumo da classe).
        private const float MarginLeft = 26f;
        private const float MarginTop = 22f;
        private const float MapWidth = 227f;       // ~13,6% da largura
        private const float MapHeight = 210f;      // proporção ~1,08 da RT 256×237
        private const float GapBelowMap = 8f;
        private const float CounterWidth = MapWidth; // faixa alinhada ao mapa
        private const float CounterHeight = 50f;

        private static readonly Color ArrowCyan = new Color(0.30f, 0.85f, 0.95f, 1f);
        private static readonly Color MapBorder = new Color(0.78f, 0.83f, 0.88f, 0.45f);

        // Polimento 2 (captura hud-integracao-2.png × referência): com
        // HudTheme.Panel (alfa 0,38) o contador/minimapa ficavam uma pílula
        // cinza clara sobre o teto claro do cenário — medido (131,146,155) no
        // contador e (72,84,93) no vazio do mapa. Na referência o interior do
        // contador é (26,42,68) sobre céu (47,85,150), o que implica painel
        // azul-marinho com alfa ~0,6 (o mesmo padrão escuro dos demais
        // painéis quando sobre fundo claro). Alfa 0,62 mantém translucidez
        // (o cenário ainda aparece) sem lavar o painel.
        private static readonly Color PanelDark = new Color(0.03f, 0.06f, 0.11f, 0.62f);

        // Polimento 4 — só o contador, recalibrado por medição de pixels
        // (referência × captura 4). O polimento 3 errou o modelo de cor:
        // tratou os componentes do Color como valores lineares, mas eles
        // rendem como sRGB (a mistura com o fundo é em linear e a saída é
        // sRGB). Prova nas três capturas, sobre o teto claro (112,148,169):
        // o modelo sRGB prevê (90,119,137)/(71,95,111)/(38,54,66) e o
        // medido foi (91,120,138)/(73,96,112)/(39,54,67) — erro de 1–2
        // níveis. Ou seja, (0,005/0,02/0,09) era rgb ~(1,5,23), quase
        // preto: na captura 4 o painel lia (39,54,67) sobre o teto e
        // (15,24,39) sobre a viga escura atrás da metade superior, um
        // bloco preto/opaco, enquanto a referência é azul-marinho
        // translúcido ~(41,64,102) sobre o céu ~(43,80,140).
        // Novo valor: marinho rgb ~(28,48,89) com alfa 0,78. Previsão pelo
        // mesmo modelo: sobre o céu da referência ~(32,57,103) (azul igual
        // ao da referência, um pouco mais fundo); sobre o teto claro
        // ~(60,84,113) e sobre a viga escura ~(35,54,89) — a estrutura
        // atrás continua perceptível (translúcido, sem virar bloco preto)
        // e o texto branco mantém contraste ~7,8:1 sobre o teto claro
        // (~5,1:1 mesmo sobre fundo quase branco (190,205,220)).
        private static readonly Color CounterPanel = new Color(0.11f, 0.19f, 0.35f, 0.78f);

        // Tingimento da RenderTexture: a geometria renderizava branco vivo
        // (183,192,205) e cinza-escuro neutro (74,77,82); a referência é
        // planta em linhas claras sobre preenchimento azul-acinzentado fosco
        // (preenchimento ~(55,80,110), linhas ~(170,190,205)).
        // Fase 2: com os contornos em linhas (MinimapOutlineGraphic) por
        // cima, o preenchimento recua — tingimento mais escuro
        // (0,30/0,42/0,56 leva o branco a ~(55,80,107)) e véu um pouco mais
        // forte — para o desenho ler como planta, não como blocos sólidos
        // (a maior divergência visual da fase 1). Sem neon.
        private static readonly Color MapTint = new Color(0.30f, 0.42f, 0.56f, 1f);
        private static readonly Color MapVeil = new Color(0.04f, 0.10f, 0.20f, 0.28f);

        // Linha da planta: cinza-azulado claro translúcido. Alfa 0,55 para
        // arestas compartilhadas (pisos vizinhos desenham a mesma linha duas
        // vezes) somarem até ~0,8 sem estourar para branco/neon.
        private static readonly Color MapOutline = new Color(0.72f, 0.80f, 0.88f, 0.55f);

        public void Build(RectTransform root)
        {
            var container = HudTheme.Rect(root, "CounterMinimap",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            RectTransform arrow;
            RawImage mapImage;
            MinimapOutlineGraphic outline;
            BuildMinimap(container, out arrow, out mapImage, out outline);
            Text numberText = BuildCounter(container);

            var view = container.gameObject.AddComponent<CounterMinimapView>();
            view.Init(numberText, arrow, mapImage, outline);
        }

        /// <summary>
        /// Faixa "N | Jogadores restantes" logo abaixo do minimapa (mesma
        /// largura dele, sem cobri-lo): número em destaque, separador fino,
        /// rótulo branco em duas linhas, sem ícone.
        /// </summary>
        private static Text BuildCounter(RectTransform parent)
        {
            var panel = HudTheme.RectAt(parent, "PlayersRemainingPanel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(CounterWidth, CounterHeight),
                new Vector2(MarginLeft, -(MarginTop + MapHeight + GapBelowMap)));
            HudTheme.AddImage(panel, HudTheme.RoundedPanel, CounterPanel);

            // Número em destaque (zona esquerda da faixa). Fonte 30
            // (glifo ~21 px; 2 dígitos ~34 px cabem na zona de ~44 px) +
            // inset de 10 px à esquerda e 5 px em cima/embaixo + Truncate
            // contêm o número sempre dentro da área pintada do painel,
            // fora da curva do canto arredondado (lição do polimento 2 da
            // fase 1, quando fonte 40 vazava sobre o cenário claro).
            var numberRect = HudTheme.Rect(panel, "Count",
                new Vector2(0f, 0f), new Vector2(0.25f, 1f),
                new Vector2(10f, 5f), new Vector2(-2f, -5f));
            Text numberText = HudTheme.AddText(numberRect, "0", 30,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            numberText.horizontalOverflow = HorizontalWrapMode.Wrap;
            numberText.verticalOverflow = VerticalWrapMode.Truncate;

            // Separador vertical fino.
            var separator = HudTheme.Rect(panel, "Separator",
                new Vector2(0.27f, 0.20f), new Vector2(0.27f, 0.80f),
                new Vector2(-1f, 0f), new Vector2(1f, 0f));
            var separatorImage = separator.gameObject.AddComponent<Image>();
            separatorImage.color = HudTheme.Border;
            separatorImage.raycastTarget = false;

            // Rótulo em duas linhas: na largura do mapa (227 px) a frase
            // em uma linha só caberia em fonte ~15 px (em fonte 22 ela
            // mede ~221 px, medido na fase 1). "Jogadores / restantes"
            // em fonte 17 (linha maior ~85 px, zona de ~145 px; duas
            // linhas de ~20 px cabem nos 50 px da faixa) mantém o texto
            // inteiro e legível. Inset direito de 12 px + Wrap/Truncate
            // garantem o texto sempre dentro do painel, mesmo se a
            // personalização encolher a faixa.
            var labelRect = HudTheme.Rect(panel, "Label",
                new Vector2(0.315f, 0f), new Vector2(1f, 1f),
                Vector2.zero, new Vector2(-12f, 0f));
            Text labelText = HudTheme.AddText(labelRect, "Jogadores\nrestantes", 17,
                TextAnchor.MiddleLeft, HudTheme.TextWhite);
            labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
            labelText.verticalOverflow = VerticalWrapMode.Truncate;
            labelText.lineSpacing = 0.95f;

            return numberText;
        }

        /// <summary>
        /// Minimapa: moldura de borda fina cinza + recorte arredondado (Mask) com a
        /// RenderTexture da câmera superior, seta ciano central e "N" interno.
        /// </summary>
        private static void BuildMinimap(RectTransform parent,
            out RectTransform arrow, out RawImage mapImage,
            out MinimapOutlineGraphic outline)
        {
            var mapRoot = HudTheme.RectAt(parent, "Minimap",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(MapWidth, MapHeight),
                new Vector2(MarginLeft, -MarginTop));

            // Moldura: o sprite arredondado tingido de cinza claro; o recorte interno
            // (inset de 2 px) cobre o centro e sobra só a borda fina, como na referência.
            HudTheme.AddImage(mapRoot, HudTheme.RoundedPanel, MapBorder);

            var clip = HudTheme.Rect(mapRoot, "MapClip",
                Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            HudTheme.AddImage(clip, HudTheme.RoundedPanel, Color.white);
            var mask = clip.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            // Fundo escuro translúcido atrás da RenderTexture (que também é
            // semitransparente nas áreas vazias): PanelDark, o mesmo padrão
            // escuro do contador — na captura 2 o fundo era cinza opaco e na
            // referência é azul-marinho translúcido.
            var background = HudTheme.Rect(clip, "MapBackground",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddImage(background, HudTheme.RoundedPanel, PanelDark);

            // Inset de só 3 px (polimento 2): o objetivo agora é o mapa
            // PREENCHER o painel como na referência, sem faixa vazia grande;
            // o respiro de 6 px do polimento 1 só aumentava a faixa cinza.
            // A seta fica na posição real do jogador dentro desta área
            // (centro, salvo deslocamento pequeno perto das bordas — ver
            // CounterMinimapView).
            var rawRect = HudTheme.Rect(clip, "MapImage",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            mapImage = rawRect.gameObject.AddComponent<RawImage>();
            mapImage.color = MapTint; // esmaece/tinge a geometria (ver MapTint)
            mapImage.raycastTarget = false;

            // Véu azul-marinho translúcido sobre a RT (abaixo da seta e do
            // "N"): uniformiza o desenho fosco e dessatura cores residuais.
            var veil = HudTheme.Rect(clip, "MapVeil",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            HudTheme.AddImage(veil, HudTheme.RoundedPanel, MapVeil);

            // Contornos em linhas da geometria (planta), sobre o véu e sob a
            // seta/"N". Mesmo inset da RawImage para a projeção mundo->painel
            // coincidir exatamente com a RenderTexture.
            var outlineRect = HudTheme.Rect(clip, "MapOutline",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            outline = outlineRect.gameObject.AddComponent<MinimapOutlineGraphic>();
            outline.color = MapOutline;
            outline.raycastTarget = false;

            // Seta ciano na posição real do jogador (centro, salvo perto das
            // bordas da arena; gira conforme o heading — ver a view).
            arrow = HudTheme.RectAt(clip, "PlayerArrow",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(32f, 32f), Vector2.zero);
            HudTheme.AddImage(arrow, GetArrowSprite(), Color.white);

            // "N" de norte no canto superior direito interno (mapa fixo, norte para cima).
            var northRect = HudTheme.RectAt(clip, "North",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(28f, 28f), new Vector2(-7f, -4f));
            HudTheme.AddText(northRect, "N", 20,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            // PERFORMANCE (sub-canvases dinâmicos, fase 1): Canvas só
            // visual no PRÓPRIO "Minimap" (moldura, MapClip+Mask, fundo,
            // RawImage, véu, contornos, seta e "N" dentro; o contador
            // PlayersRemainingPanel fica FORA, no batch raiz — ele só
            // muda quando o número muda). A seta gira/anda por frame e
            // os contornos reconstróem a cada Render do mapa (20 fps):
            // sem o sub-canvas isso sujava o batch raiz inteiro
            // (>100 gráficos) durante movimento/arrasto de câmera; com
            // ele, só os ~8 gráficos do minimapa são reconstruídos.
            // NÃO pôr Canvas no MapClip nem entre o Mask e os filhos
            // dele: o stencil dos cantos arredondados precisa ficar no
            // mesmo batch que os gráficos recortados — aqui Mask e
            // recortados estão todos dentro deste sub-canvas.
            // Nenhum gráfico do minimapa recebe toque (verificado um a
            // um nesta fase: moldura/fundo/véu/seta via AddImage com
            // raycast=false, MapClip idem, RawImage e contornos com
            // raycastTarget=false explícito, "N" via AddText false) —
            // nada precisou ser corrigido, e a guarda de
            // desenvolvimento do helper loga erro se isso regredir.
            // Nome/caminho (CounterMinimap/Minimap), âncoras, pivô,
            // tamanho e ordem de irmãos intactos: a personalização
            // continua achando o elemento pelo catálogo, arrastar/
            // escala/layout salvo antigo valem sem migração. Alpha:
            // o do grupo raiz (0 nos menus) NÃO atravessa o Canvas
            // aninhado, e o SetMapShown da view só desliga RawImage/
            // contornos/seta — moldura/fundo/véu/"N" vazariam sobre o
            // menu. O helper instala CanvasGroup interno +
            // HudDynamicCanvas no mesmo GameObject mantendo
            // group.alpha = opacidade salva (delegada pela
            // personalização via ElementAlpha) × raiz × ancestrais,
            // aplicado já na instalação e só escrito na transição.
            HudTheme.AddDynamicCanvas(mapRoot);
        }

        // Sprite da seta em cache: um Build repetido (bootstrap reconstruído)
        // reusava vazando textura+sprite novos a cada vez. O teste == null
        // cobre o fake-null se um UnloadUnusedAssets destruir o cacheado.
        private static Sprite s_ArrowSprite;

        private static Sprite GetArrowSprite()
        {
            if (s_ArrowSprite == null) s_ArrowSprite = MakeArrowSprite();
            return s_ArrowSprite;
        }

        /// <summary>
        /// Seta procedural apontando para cima (norte): ponta de flecha ciano com
        /// contorno escuro fino, como na referência. Sem neon/brilho.
        /// </summary>
        private static Sprite MakeArrowSprite()
        {
            const int size = 72;
            // Polígono da seta em coordenadas da textura (y para cima).
            Vector2[] poly =
            {
                new Vector2(36f, 66f),  // ponta
                new Vector2(58f, 12f),  // asa direita
                new Vector2(36f, 26f),  // entalhe central
                new Vector2(14f, 12f),  // asa esquerda
            };
            var outline = new Color(0.05f, 0.12f, 0.18f, 0.9f);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                Color c = Color.clear;
                if (PointInPolygon(p, poly))
                {
                    float edge = DistanceToPolygon(p, poly);
                    c = edge < 2.2f ? outline : ArrowCyan;
                    c.a *= Mathf.Clamp01(edge + 0.5f); // suavização de ~1 px
                }
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) &&
                    p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static float DistanceToPolygon(Vector2 p, Vector2[] poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                best = Mathf.Min(best, DistanceToSegment(p, poly[j], poly[i]));
            return best;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)
                : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
