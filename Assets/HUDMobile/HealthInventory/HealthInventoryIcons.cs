using System;
using UnityEngine;

namespace Origem.HudMobile.HealthInventory
{
    /// <summary>
    /// Ícones e sprites procedurais da Frente 6 (barra de vida + inventário rápido),
    /// desenhados por código com funções de distância (SDF) — sem assets externos,
    /// no estilo do brief: formas simples, cores chapadas, sem brilho/neon.
    /// Coordenadas dos ícones: x/y em 0..1, y para cima.
    /// </summary>
    public static class HealthInventoryIcons
    {
        private static Sprite s_Heart;
        private static Sprite s_Medkit;
        private static Sprite s_EnergyDrink;
        private static Sprite s_Grenade;
        private static Sprite s_Rifle;
        private static Sprite s_Panel;
        private static Sprite s_BorderThin;
        private static Sprite s_BorderSelected;
        private static Sprite s_BarRoundedRect;

        /// <summary>Coração vermelho da barra de vida.</summary>
        public static Sprite Heart => s_Heart ??= BuildHeart();

        /// <summary>Maleta branca com cruz vermelha (slot 1).</summary>
        public static Sprite Medkit => s_Medkit ??= BuildMedkit();

        /// <summary>Lata azul de energético com raio (slot 2).</summary>
        public static Sprite EnergyDrink => s_EnergyDrink ??= BuildEnergyDrink();

        /// <summary>Granada verde-oliva com pino/argola (slot 3).</summary>
        public static Sprite Grenade => s_Grenade ??= BuildGrenade();

        /// <summary>Silhueta branca de rifle (slot 4, arma equipada).</summary>
        public static Sprite Rifle => s_Rifle ??= BuildRifle();

        /// <summary>
        /// Painel arredondado 9-slice (raio ~14px na referência, como na imagem),
        /// preenchimento branco tingível via Image.color
        /// (use HealthInventoryModule.PanelBackground, calibrado em Linear).
        /// </summary>
        public static Sprite Panel => s_Panel ??= BuildPanel();

        /// <summary>
        /// Borda fina arredondada 9-slice, branca tingível (borda discreta dos
        /// painéis/slots). Traço ~1,8px no sprite: na referência a borda tem
        /// 1–2px e mede só ~(72,80,91); o traço anterior (0,020 ≈ 2,6px) com
        /// branco α0,28 media (145,145,148) na captura de integração 2.
        /// </summary>
        public static Sprite BorderThin => s_BorderThin ??= BuildBorder(0.014f);

        /// <summary>
        /// Borda arredondada 9-slice um pouco mais grossa, branca tingível
        /// (slot selecionado, tingir de HudTheme.SelectedBorder). Na
        /// referência o traço amarelo tem ~3px; o anterior (0,032) media
        /// ~5px na captura 2.
        /// </summary>
        public static Sprite BorderSelected => s_BorderSelected ??= BuildBorder(0.024f);

        /// <summary>
        /// Retângulo arredondado branco tingível para a trilha/preenchimento da
        /// barra de vida (cantos ~4px na referência, pontas NÃO afiladas).
        /// </summary>
        public static Sprite BarRoundedRect => s_BarRoundedRect ??= BuildBarRoundedRect();

        // ------------------------------------------------------------------ ícones

        private static Sprite BuildHeart()
        {
            var c = new Canvas(192, 192);
            var red = new Color(0.90f, 0.16f, 0.18f, 1f);
            // Dois lóbulos + triângulo inferior = coração clássico.
            c.Fill((x, y) => Mathf.Min(
                Mathf.Min(Circle(x, y, 0.345f, 0.665f, 0.195f),
                          Circle(x, y, 0.655f, 0.665f, 0.195f)),
                Polygon(x, y, HeartTriangle)), red);
            return c.ToSprite();
        }

        private static readonly Vector2[] HeartTriangle =
        {
            new Vector2(0.165f, 0.66f), new Vector2(0.835f, 0.66f), new Vector2(0.5f, 0.13f)
        };

        private static Sprite BuildMedkit()
        {
            var c = new Canvas(192, 192);
            var outline = new Color(0.62f, 0.66f, 0.72f, 1f);
            var white = new Color(0.96f, 0.97f, 0.98f, 1f);
            var handle = new Color(0.55f, 0.25f, 0.20f, 1f);
            var red = new Color(0.88f, 0.15f, 0.15f, 1f);

            // Alça (atrás do corpo da maleta).
            c.Fill((x, y) => Stroke(RoundedRect(x, y, 0.5f, 0.76f, 0.155f, 0.115f, 0.05f), 0.042f), handle);
            // Corpo: contorno cinza + preenchimento branco.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.43f, 0.375f, 0.275f, 0.07f), outline);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.43f, 0.355f, 0.255f, 0.06f), white);
            // Linha da tampa, recortada pelo corpo.
            c.Fill((x, y) => Mathf.Max(
                Segment(x, y, 0.16f, 0.585f, 0.84f, 0.585f, 0.011f),
                RoundedRect(x, y, 0.5f, 0.43f, 0.355f, 0.255f, 0.06f)),
                new Color(0.78f, 0.81f, 0.86f, 1f));
            // Fechos da tampa.
            c.Fill((x, y) => RoundedRect(x, y, 0.30f, 0.585f, 0.034f, 0.030f, 0.010f), outline);
            c.Fill((x, y) => RoundedRect(x, y, 0.70f, 0.585f, 0.034f, 0.030f, 0.010f), outline);
            // Cruz vermelha central.
            c.Fill((x, y) => Mathf.Min(
                RoundedRect(x, y, 0.5f, 0.415f, 0.056f, 0.155f, 0.018f),
                RoundedRect(x, y, 0.5f, 0.415f, 0.155f, 0.056f, 0.018f)), red);
            return c.ToSprite();
        }

        private static Sprite BuildEnergyDrink()
        {
            var c = new Canvas(192, 192);
            var blue = new Color(0.08f, 0.42f, 0.95f, 1f);
            var blueLight = new Color(0.35f, 0.66f, 1.00f, 1f);
            var blueDark = new Color(0.05f, 0.26f, 0.68f, 1f);
            var silver = new Color(0.82f, 0.85f, 0.89f, 1f);
            var bolt = new Color(1.00f, 0.84f, 0.22f, 1f);

            // Lata levemente inclinada (topo para a direita, como na referência):
            // cada forma é avaliada nas coordenadas locais rotacionadas da lata.
            const float tilt = 0.32f; // radianos (~18°, topo para a direita)
            float cos = Mathf.Cos(tilt), sin = Mathf.Sin(tilt);
            void Local(float x, float y, out float lx, out float ly)
            {
                float dx = x - 0.5f, dy = y - 0.5f;
                lx = 0.5f + dx * cos - dy * sin;
                ly = 0.5f + dx * sin + dy * cos;
            }

            // Corpo da lata.
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return RoundedRect(lx, ly, 0.5f, 0.455f, 0.205f, 0.345f, 0.055f); }, blue);
            // Brilho lateral esquerdo e sombra direita, recortados pelo corpo.
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Mathf.Max(RoundedRect(lx, ly, 0.395f, 0.455f, 0.052f, 0.33f, 0.04f),
                                 RoundedRect(lx, ly, 0.5f, 0.455f, 0.205f, 0.345f, 0.055f)); }, blueLight);
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Mathf.Max(RoundedRect(lx, ly, 0.645f, 0.455f, 0.055f, 0.33f, 0.04f),
                                 RoundedRect(lx, ly, 0.5f, 0.455f, 0.205f, 0.345f, 0.055f)); }, blueDark);
            // Faixa inferior.
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Mathf.Max(RoundedRect(lx, ly, 0.5f, 0.155f, 0.205f, 0.045f, 0.03f),
                                 RoundedRect(lx, ly, 0.5f, 0.455f, 0.205f, 0.345f, 0.055f)); }, blueDark);
            // Tampa metálica + boca da lata.
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return RoundedRect(lx, ly, 0.5f, 0.795f, 0.20f, 0.048f, 0.035f); }, silver);
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Ellipse(lx, ly, 0.5f, 0.832f, 0.165f, 0.034f); },
                new Color(0.92f, 0.94f, 0.96f, 1f));
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Circle(lx, ly, 0.5f, 0.832f, 0.030f); },
                new Color(0.62f, 0.66f, 0.72f, 1f));
            // Raio amarelo central.
            c.Fill((x, y) => { Local(x, y, out float lx, out float ly);
                return Polygon(lx, ly, BoltPolygon); }, bolt);
            return c.ToSprite();
        }

        private static readonly Vector2[] BoltPolygon =
        {
            new Vector2(0.575f, 0.695f), new Vector2(0.405f, 0.445f),
            new Vector2(0.505f, 0.445f), new Vector2(0.435f, 0.235f),
            new Vector2(0.655f, 0.505f), new Vector2(0.540f, 0.505f)
        };

        private static Sprite BuildGrenade()
        {
            var c = new Canvas(192, 192);
            var olive = new Color(0.36f, 0.46f, 0.18f, 1f);
            var oliveDark = new Color(0.22f, 0.30f, 0.11f, 1f);
            var oliveLight = new Color(0.52f, 0.62f, 0.30f, 1f);
            var metal = new Color(0.55f, 0.58f, 0.62f, 1f);
            var metalDark = new Color(0.34f, 0.36f, 0.40f, 1f);

            // Alavanca e argola do pino (atrás do corpo, saindo pelo topo direito).
            c.Fill((x, y) => Segment(x, y, 0.53f, 0.79f, 0.75f, 0.925f, 0.027f), metalDark);
            c.Fill((x, y) => Stroke(Circle(x, y, 0.79f, 0.895f, 0.082f), 0.027f), metal);
            // Corpo oval: contorno escuro + preenchimento oliva.
            c.Fill((x, y) => Ellipse(x, y, 0.5f, 0.415f, 0.315f, 0.355f), oliveDark);
            c.Fill((x, y) => Ellipse(x, y, 0.5f, 0.415f, 0.295f, 0.335f), olive);
            // Sulcos de segmentação, recortados pelo corpo.
            c.Fill((x, y) => Mathf.Max(
                Stroke(Ellipse(x, y, 0.5f, 0.415f, 0.295f, 0.185f), 0.016f),
                Ellipse(x, y, 0.5f, 0.415f, 0.295f, 0.335f)), oliveDark);
            c.Fill((x, y) => Mathf.Max(
                Stroke(Ellipse(x, y, 0.5f, 0.415f, 0.155f, 0.335f), 0.016f),
                Ellipse(x, y, 0.5f, 0.415f, 0.295f, 0.335f)), oliveDark);
            // Luz suave no ombro esquerdo.
            c.Fill((x, y) => Mathf.Max(
                Ellipse(x, y, 0.375f, 0.575f, 0.070f, 0.115f),
                Ellipse(x, y, 0.5f, 0.415f, 0.295f, 0.335f)),
                new Color(oliveLight.r, oliveLight.g, oliveLight.b, 0.75f));
            // Pescoço e tampa do detonador.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.775f, 0.115f, 0.075f, 0.022f), metalDark);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.852f, 0.135f, 0.036f, 0.016f), metal);
            return c.ToSprite();
        }

        private static Sprite BuildRifle()
        {
            // Sprite mais largo que alto: o slot exibe ~68×40px.
            var c = new Canvas(256, 144);
            var white = new Color(0.95f, 0.96f, 0.97f, 1f);
            var detail = new Color(0.16f, 0.20f, 0.26f, 0.55f);

            // Corpo principal: coronha, receptor, guarda-mão, cano, carregador e empunhadura
            // num único polígono de silhueta, apontando para a direita levemente para cima.
            c.Fill((x, y) => Polygon(x, y, RiflePolygon), white);
            // Luneta sobre o receptor + suportes.
            c.Fill((x, y) => Segment(x, y, 0.355f, 0.755f, 0.525f, 0.785f, 0.052f), white);
            c.Fill((x, y) => RoundedRect(x, y, 0.395f, 0.685f, 0.016f, 0.045f, 0.008f), white);
            c.Fill((x, y) => RoundedRect(x, y, 0.490f, 0.700f, 0.016f, 0.045f, 0.008f), white);
            // Massa de mira dianteira.
            c.Fill((x, y) => Polygon(x, y, FrontSightPolygon), white);
            // Detalhes escuros discretos: respiros do guarda-mão e freio de boca.
            c.Fill((x, y) => Segment(x, y, 0.640f, 0.585f, 0.665f, 0.590f, 0.016f), detail);
            c.Fill((x, y) => Segment(x, y, 0.700f, 0.595f, 0.725f, 0.600f, 0.016f), detail);
            c.Fill((x, y) => Segment(x, y, 0.760f, 0.605f, 0.785f, 0.610f, 0.016f), detail);
            c.Fill((x, y) => Segment(x, y, 0.945f, 0.600f, 0.945f, 0.700f, 0.012f), detail);
            return c.ToSprite();
        }

        private static readonly Vector2[] RiflePolygon =
        {
            new Vector2(0.020f, 0.665f), // topo da coronha
            new Vector2(0.145f, 0.600f),
            new Vector2(0.300f, 0.630f), // receptor
            new Vector2(0.580f, 0.650f), // guarda-mão
            new Vector2(0.865f, 0.680f), // cano
            new Vector2(0.985f, 0.705f), // boca
            new Vector2(0.985f, 0.600f),
            new Vector2(0.840f, 0.565f),
            new Vector2(0.620f, 0.520f),
            new Vector2(0.555f, 0.520f),
            new Vector2(0.565f, 0.240f), // carregador (frente)
            new Vector2(0.460f, 0.215f), // carregador (base)
            new Vector2(0.420f, 0.500f), // carregador (trás)
            new Vector2(0.380f, 0.500f),
            new Vector2(0.405f, 0.255f), // empunhadura (frente)
            new Vector2(0.320f, 0.275f), // empunhadura (base)
            new Vector2(0.295f, 0.480f),
            new Vector2(0.155f, 0.415f), // parte inferior da coronha
            new Vector2(0.040f, 0.355f)  // base da coronha
        };

        private static readonly Vector2[] FrontSightPolygon =
        {
            new Vector2(0.795f, 0.675f), new Vector2(0.830f, 0.790f), new Vector2(0.855f, 0.680f)
        };

        // ------------------------------------------------------------------ painéis

        private static Sprite BuildPanel()
        {
            var c = new Canvas(128, 128);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.5f, 0.495f, 0.495f, 0.11f), Color.white);
            return c.ToSlicedSprite(18);
        }

        private static Sprite BuildBorder(float thickness)
        {
            var c = new Canvas(128, 128);
            c.Fill((x, y) => Stroke(RoundedRect(x, y, 0.5f, 0.5f, 0.485f, 0.485f, 0.11f), thickness),
                Color.white);
            return c.ToSlicedSprite(18);
        }

        private static Sprite BuildBarRoundedRect()
        {
            // Polimento (captura de integração 1): a versão anterior era uma
            // "cápsula" em coordenadas normalizadas (raio 0,42 num sprite
            // 128×32 esticado para ~303×15px) — o raio horizontal gigante
            // afilava as pontas em formato de lente. A referência mostra uma
            // barra retangular arredondada (altura ~14px, cantos ~4–5px).
            // Aqui a forma é desenhada em ESPAÇO DE PIXEL do sprite, já na
            // proporção de exibição (~303×15, aqui em 2×), com raio de canto
            // pequeno e igual nos dois eixos: esticar para a trilha não
            // deforma os cantos, e o preenchimento (Image Filled horizontal)
            // revela a fração proporcional sem afilar a ponta esquerda.
            const int w = 640, h = 32;
            var c = new Canvas(w, h);
            // Distância em px dividida por w: o Canvas calcula a cobertura
            // como d * max(w,h) / 1,5, então isto devolve o AA a ~1,5px.
            c.Fill((x, y) => RoundedRect(x * w, y * h, w * 0.5f, h * 0.5f,
                w * 0.5f - 2f, h * 0.5f - 1f, 10f) / w, Color.white);
            return c.ToSprite();
        }

        // ------------------------------------------------------------------ SDFs

        private static float Circle(float x, float y, float cx, float cy, float r)
        {
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return (Mathf.Sqrt(dx * dx + dy * dy) - 1f) * Mathf.Min(rx, ry);
        }

        private static float RoundedRect(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(x - cx) - (hw - r);
            float qy = Mathf.Abs(y - cy) - (hh - r);
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Segment(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay;
            float bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float Stroke(float sdf, float thickness) => Mathf.Abs(sdf) - thickness * 0.5f;

        /// <summary>SDF de polígono (negativo dentro): distância à borda com sinal por paridade.</summary>
        private static float Polygon(float x, float y, Vector2[] pts)
        {
            float minDistSq = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                Vector2 a = pts[j], b = pts[i];
                // distância ponto-segmento
                float bax = b.x - a.x, bay = b.y - a.y;
                float h = Mathf.Clamp01(((x - a.x) * bax + (y - a.y) * bay) / (bax * bax + bay * bay));
                float dx = x - (a.x + bax * h), dy = y - (a.y + bay * h);
                float dSq = dx * dx + dy * dy;
                if (dSq < minDistSq) minDistSq = dSq;
                // cruzamento de raio horizontal (paridade dentro/fora)
                if ((a.y > y) != (b.y > y) &&
                    x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            float d = Mathf.Sqrt(minDistSq);
            return inside ? -d : d;
        }

        // ------------------------------------------------------------------ raster

        /// <summary>Tela procedural pequena: compõe formas SDF com antialiasing de ~1,5px.</summary>
        private sealed class Canvas
        {
            private readonly int m_Width;
            private readonly int m_Height;
            private readonly Color[] m_Pixels;

            public Canvas(int width, int height)
            {
                m_Width = width;
                m_Height = height;
                m_Pixels = new Color[width * height];
            }

            /// <summary>Preenche a forma (SDF &lt; 0 dentro) compondo sobre o que já foi desenhado.</summary>
            public void Fill(Func<float, float, float> sdf, Color color)
            {
                float scale = Mathf.Max(m_Width, m_Height);
                for (int py = 0; py < m_Height; py++)
                {
                    float v = (py + 0.5f) / m_Height;
                    for (int px = 0; px < m_Width; px++)
                    {
                        float u = (px + 0.5f) / m_Width;
                        float d = sdf(u, v);
                        float coverage = Mathf.Clamp01(0.5f - d * scale / 1.5f);
                        if (coverage <= 0f) continue;

                        float srcA = color.a * coverage;
                        int i = py * m_Width + px;
                        Color dst = m_Pixels[i];
                        float outA = srcA + dst.a * (1f - srcA);
                        if (outA <= 0f) continue;
                        float dstW = dst.a * (1f - srcA) / outA;
                        float srcW = srcA / outA;
                        m_Pixels[i] = new Color(
                            color.r * srcW + dst.r * dstW,
                            color.g * srcW + dst.g * dstW,
                            color.b * srcW + dst.b * dstW,
                            outA);
                    }
                }
            }

            public Sprite ToSprite()
            {
                var tex = MakeTexture();
                return Sprite.Create(tex, new Rect(0, 0, m_Width, m_Height),
                    new Vector2(0.5f, 0.5f), 100f);
            }

            public Sprite ToSlicedSprite(int borderPx)
            {
                var tex = MakeTexture();
                return Sprite.Create(tex, new Rect(0, 0, m_Width, m_Height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(borderPx, borderPx, borderPx, borderPx));
            }

            private Texture2D MakeTexture()
            {
                var tex = new Texture2D(m_Width, m_Height, TextureFormat.RGBA32, false);
                tex.SetPixels(m_Pixels);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                return tex;
            }
        }
    }
}
