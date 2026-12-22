using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// ÍCONE DO PUNHO (slot mão/punho do card de armas; clicar desarma).
    /// Desenhado 100% por código, sem asset externo, no mesmo padrão SDF
    /// dos outros ícones do HUD (BackpackIcons, ActionButtonIcons):
    /// funções de distância assinada com anti-aliasing de ~1px,
    /// coordenadas normalizadas 0..1, y p/ cima.
    ///
    /// VISUAL (polimento): punho SÓLIDO e LARGO, como a referência —
    /// silhueta cheia ocupando quase toda a textura (x≈0,08–0,93,
    /// y≈0,11–0,93), em vez do contorno estreito anterior, que sumia
    /// no slot ao lado das armas largas. Os detalhes (separações entre
    /// os dedos, dobra dos dedos, polegar atravessado) são SULCOS
    /// transparentes recortados na silhueta, grossos o bastante
    /// (≈8px na textura de 256, ≈2px num slot de 64) p/ o punho ler
    /// em tamanho de slot — conferido offline renderizando as mesmas
    /// primitivas a 144/72/44px.
    ///
    /// PESO VISUAL: branco puro, sem neon, mas com alfa de
    /// preenchimento <see cref="FillAlpha"/> (0,55 ≈ 140/255) — o
    /// mesmo alfa dos ícones reais das armas do template
    /// (Assets/Shooter/Art/Textures/icon_*.png). Um punho sólido em
    /// alfa cheio brilhava muito mais que a fileira (luminância 255
    /// contra ~150 das armas); a 0,55 ele iguala o peso das vizinhas
    /// sem perder a leitura, porque a silhueta larga e os sulcos
    /// carregam o desenho. O estado do slot continua se controlando
    /// pelo Image.color (ex.: esmaecer quando não selecionado), que
    /// multiplica este alfa igual ao das armas. ApplyTo não mexe em
    /// cor nem em raycastTarget — isso continua sendo do card.
    ///
    /// COMO O PUNHO É DESENHADO (punho de frente, dedos dobrados):
    /// - Silhueta = união de: dorso da mão largo (retângulo
    ///   arredondado), 4 nós dos dedos no topo (círculos; médio mais
    ///   alto, mindinho menor e mais baixo), com recortes circulares
    ///   nos cantos inferiores afinando a base/pulso.
    /// - Sulcos (transparentes): separações verticais entre os dedos,
    ///   arco suave da dobra dos dedos e o contorno do polegar
    ///   atravessado na frente (cápsula diagonal que nasce na lateral
    ///   esquerda e termina em ponta arredondada no centro).
    ///
    /// API P/ O CARD:
    ///   slotIcon.sprite = FistIcon.Sprite;      // ou:
    ///   FistIcon.ApplyTo(slotIcon);             // sprite + preserveAspect
    /// Sprite quadrado 256×256, pivô no centro, gerado uma vez e
    /// cacheado. Como o desenho agora é quase quadrado e ocupa a
    /// textura toda, com preserveAspect ele preenche o slot pela
    /// menor dimensão sem parecer pequeno ao lado das armas.
    /// </summary>
    public static class FistIcon
    {
        /// <summary>Lado da textura gerada, em px.</summary>
        public const int TextureSize = 256;

        // Alfa do preenchimento sólido: iguala o alfa (~140/255) dos
        // ícones das armas p/ o punho não brilhar mais que a fileira.
        private const float FillAlpha = 0.55f;

        // Meia-largura dos sulcos transparentes, em unidades
        // normalizadas (0..1): ≈8px de largura na textura de 256.
        private const float GrooveHalfWidth = 0.0155f;

        private static Sprite s_Sprite;

        /// <summary>
        /// Sprite do punho (sólido branco esmaecido, sulcos e fundo
        /// transparentes), gerado na primeira chamada e cacheado.
        /// </summary>
        public static Sprite Sprite => s_Sprite ??= Build();

        /// <summary>
        /// Aplica o ícone num <see cref="Image"/> do slot: define o
        /// sprite e liga preserveAspect (sem deformar). Não altera cor
        /// nem raycastTarget.
        /// </summary>
        public static void ApplyTo(Image image)
        {
            if (image == null)
                return;
            image.sprite = Sprite;
            image.preserveAspect = true;
        }

        // ------------------------------------------------------------------ desenho

        private static Sprite Build()
        {
            var pixels = new Color[TextureSize * TextureSize];
            for (int py = 0; py < TextureSize; py++)
            for (int px = 0; px < TextureSize; px++)
            {
                float x = (px + 0.5f) / TextureSize;
                float y = (py + 0.5f) / TextureSize;

                // Silhueta sólida menos os sulcos: dentro do punho e
                // fora dos sulcos => alfa cheio (× FillAlpha).
                float d = Mathf.Max(Silhouette(x, y), -Grooves(x, y));
                float alpha = Mathf.Clamp01(0.5f - d * TextureSize) * FillAlpha;
                pixels[py * TextureSize + px] = new Color(1f, 1f, 1f, alpha);
            }

            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.name = "FistIcon";
            return Sprite.Create(tex, new Rect(0f, 0f, TextureSize, TextureSize),
                new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Silhueta larga do punho de frente: dorso da mão + 4 nós dos
        /// dedos (indicador, médio mais alto, anelar, mindinho
        /// menor/mais baixo), base afinada nos cantos inferiores.
        /// </summary>
        private static float Silhouette(float x, float y)
        {
            float hand = RoundedRect(x, y, 0.50f, 0.44f, 0.425f, 0.335f, 0.15f);
            float knuckles = Mathf.Min(
                Mathf.Min(Circle(x, y, 0.205f, 0.765f, 0.128f),
                          Circle(x, y, 0.405f, 0.795f, 0.135f)),
                Mathf.Min(Circle(x, y, 0.600f, 0.785f, 0.132f),
                          Circle(x, y, 0.785f, 0.745f, 0.118f)));

            float d = Mathf.Min(hand, knuckles);
            // Afina a base (pulso) dos dois lados.
            d = Mathf.Max(d, -Circle(x, y, -0.06f, 0.07f, 0.20f));
            d = Mathf.Max(d, -Circle(x, y, 1.06f, 0.07f, 0.20f));
            return d;
        }

        /// <summary>
        /// Sulcos transparentes recortados na silhueta (faixas de
        /// meia-largura <see cref="GrooveHalfWidth"/> em volta de cada
        /// traço; negativo = dentro do sulco).
        /// </summary>
        private static float Grooves(float x, float y)
        {
            // Separações entre os dedos, do topo até a dobra.
            float separations = Mathf.Min(
                Segment(x, y, 0.305f, 0.875f, 0.305f, 0.635f),
                Mathf.Min(Segment(x, y, 0.502f, 0.900f, 0.502f, 0.625f),
                          Segment(x, y, 0.695f, 0.880f, 0.695f, 0.635f)));

            // Arco da dobra dos dedos.
            float curl = Arc(x, y, 0.115f, 0.885f, 0.625f, 0.560f);

            // Polegar atravessado na frente: contorno da cápsula
            // diagonal (começa fora da silhueta, à esquerda, e a ponta
            // arredondada fica no centro da mão).
            float thumb = Mathf.Abs(Capsule(x, y, 0.02f, 0.315f, 0.565f, 0.485f, 0.105f));

            float d = Mathf.Min(separations, Mathf.Min(curl, thumb));
            return d - GrooveHalfWidth;
        }

        // ------------------------------------------------------------------ SDF

        private static float Circle(float x, float y, float cx, float cy, float r)
        {
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float RoundedRect(float x, float y, float cx, float cy,
            float halfW, float halfH, float radius)
        {
            float qx = Mathf.Abs(x - cx) - (halfW - radius);
            float qy = Mathf.Abs(y - cy) - (halfH - radius);
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay)
                   + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        /// <summary>Distância ao segmento (linha de centro, sem espessura).</summary>
        private static float Segment(float x, float y,
            float ax, float ay, float bx, float by)
        {
            float px = x - ax, py = y - ay;
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            float ex = px - dx * t, ey = py - dy * t;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        private static float Capsule(float x, float y,
            float ax, float ay, float bx, float by, float r)
        {
            return Segment(x, y, ax, ay, bx, by) - r;
        }

        /// <summary>
        /// Arco raso (parábola) de (x0, yEnd) a (x1, yEnd) passando por
        /// yMid no centro, aproximado por 10 segmentos — distância à
        /// linha de centro.
        /// </summary>
        private static float Arc(float x, float y,
            float x0, float x1, float yEnd, float yMid)
        {
            const int steps = 10;
            float d = float.MaxValue;
            float prevX = x0, prevY = yEnd;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                float px = x0 + (x1 - x0) * t;
                float u = 2f * t - 1f;
                float py = yMid + (yEnd - yMid) * u * u;
                d = Mathf.Min(d, Segment(x, y, prevX, prevY, px, py));
                prevX = px;
                prevY = py;
            }
            return d;
        }
    }
}
