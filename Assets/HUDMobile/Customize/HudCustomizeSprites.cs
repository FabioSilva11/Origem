using UnityEngine;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Sprites procedurais da tela "Personalizar HUD", na mesma identidade do
    /// HUD (branco discreto sobre fundo escuro semitransparente, sem neon e
    /// sem amarelo/preto de outro jogo): contorno arredondado vazado para as
    /// alças de arrastar, círculo com seta diagonal para a alça de tamanho,
    /// símbolo de ajustes (três linhas com botões) para o ícone do painel
    /// minimizado e o acabamento dos seekbars do painel (trilha escura com
    /// borda fina, preenchimento branco em degradê suave, alça circular com
    /// contorno/sombra discretos e halo de toque).
    /// </summary>
    internal static class HudCustomizeSprites
    {
        private static Sprite s_Outline;

        /// <summary>Contorno arredondado 9-slice, centro transparente. Tingir via Image.color.</summary>
        public static Sprite Outline
        {
            get
            {
                if (s_Outline == null) s_Outline = MakeOutlineSprite(128, 22, 3);
                return s_Outline;
            }
        }

        private static Sprite s_ResizeGrip;

        /// <summary>Alça de redimensionar: disco branco, borda escura e seta diagonal escura.</summary>
        public static Sprite ResizeGrip
        {
            get
            {
                if (s_ResizeGrip == null) s_ResizeGrip = MakeResizeGripSprite(96);
                return s_ResizeGrip;
            }
        }

        private static Sprite s_PanelIcon;

        /// <summary>
        /// Símbolo de ajustes do ícone minimizado: três linhas horizontais
        /// brancas, cada uma com um botão circular (como sliders), fundo
        /// transparente. Tingir via Image.color.
        /// </summary>
        public static Sprite PanelIcon
        {
            get
            {
                if (s_PanelIcon == null) s_PanelIcon = MakePanelIconSprite(96);
                return s_PanelIcon;
            }
        }

        // ---------- seekbars (Tamanho / Opacidade / Volume) ----------
        //
        // Trilha e preenchimento são pílulas 9-slice desenhadas em 4×
        // (256×48 px para 12u de altura) com pixelsPerUnit 400: assim a
        // borda do 9-slice (28×14 px) vale 7×3,5u no canvas e a curva da
        // ponta é uma meia-circunferência de verdade (raio = metade da
        // altura), sem esticar ao longo dos 240u do slider.

        private static Sprite s_SliderTrack;

        /// <summary>
        /// Trilha vazia do seekbar: sulco escuro semitransparente com borda
        /// fina branca discreta (cores já no sprite; tingir só para
        /// esmaecer no estado desabilitado).
        /// </summary>
        public static Sprite SliderTrack
        {
            get
            {
                if (s_SliderTrack == null) s_SliderTrack = MakeSliderPillSprite(
                    new Color(0.03f, 0.045f, 0.07f, 0.60f),
                    new Color(0.03f, 0.045f, 0.07f, 0.60f),
                    new Color(1f, 1f, 1f, 0.32f));
                return s_SliderTrack;
            }
        }

        private static Sprite s_SliderFill;

        /// <summary>
        /// Parte preenchida do seekbar: branco com degradê vertical suave
        /// (topo mais claro), bem distinta do sulco escuro da trilha vazia.
        /// A opacidade final vem do Image.color (feedback de toque).
        /// </summary>
        public static Sprite SliderFill
        {
            get
            {
                if (s_SliderFill == null) s_SliderFill = MakeSliderPillSprite(
                    new Color(0.84f, 0.88f, 0.93f, 1f),
                    new Color(1f, 1f, 1f, 1f),
                    Color.clear);
                return s_SliderFill;
            }
        }

        private static Sprite s_SliderKnob;

        /// <summary>
        /// Alça circular do seekbar: disco branco em degradê suave, contorno
        /// fino escuro translúcido (define a alça sobre o preenchimento
        /// branco e sobre o fundo claro do jogo), anel interno discreto e
        /// sombra suave deslocada para baixo, já no sprite. O disco ocupa
        /// 124 dos 160 px da textura (a margem é a sombra) e o centro dele
        /// fica 4 px acima do centro da textura.
        /// </summary>
        public static Sprite SliderKnob
        {
            get
            {
                if (s_SliderKnob == null) s_SliderKnob = MakeSliderKnobSprite(160);
                return s_SliderKnob;
            }
        }

        private static Sprite s_SliderHalo;

        /// <summary>
        /// Halo de toque do seekbar: anel branco suave e difuso ao redor da
        /// alça, centro transparente. Quem controla a opacidade é o
        /// feedback de toque (aparece ao pressionar/arrastar).
        /// </summary>
        public static Sprite SliderHalo
        {
            get
            {
                if (s_SliderHalo == null) s_SliderHalo = MakeSliderHaloSprite(160);
                return s_SliderHalo;
            }
        }

        private static Sprite MakeSliderPillSprite(Color bottom, Color top,
            Color borderColor)
        {
            const int w = 256, h = 48;
            const float radius = h / 2f;
            const float border = 4f; // 1u no canvas (textura em 4×)
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = PillSdf(x + 0.5f, y + 0.5f, w, h, radius);
                Color c = Color.Lerp(bottom, top, (y + 0.5f) / h);
                if (borderColor.a > 0f && d > -border)
                {
                    // Borda fina com transição suave para o preenchimento.
                    float t = Mathf.Clamp01((d + border) / border);
                    c = Color.Lerp(c, borderColor, t);
                }
                c.a *= Mathf.Clamp01(0.5f - d);
                px[y * w + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, w, h),
                new Vector2(0.5f, 0.5f), 400f, 0, SpriteMeshType.FullRect,
                new Vector4(28f, 14f, 28f, 14f));
        }

        private static Sprite MakeSliderKnobSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float cx = size / 2f;
            float cy = size / 2f + 4f;   // disco acima do centro: sombra embaixo
            const float r = 62f;
            var shadowColor = new Color(0.02f, 0.03f, 0.05f, 1f);
            var faceBottom = new Color(0.87f, 0.90f, 0.94f, 1f);
            var faceTop = new Color(1f, 1f, 1f, 1f);
            var ringColor = new Color(0.09f, 0.12f, 0.17f, 1f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                // Sombra suave: elipse difusa abaixo do disco.
                float ex = dx / 58f;
                float ey = (y + 0.5f - (cy - 20f)) / 52f;
                float e = Mathf.Sqrt(ex * ex + ey * ey);
                float shadowA = Mathf.Clamp01((1f - e) * 2.5f) * 0.32f;
                Color col = shadowColor;
                col.a = shadowA;

                if (dist < r + 1f)
                {
                    Color face = Color.Lerp(faceBottom, faceTop,
                        Mathf.Clamp01(dy / r * 0.5f + 0.5f));
                    // Anel interno discreto (acabamento, sem virar desenho).
                    float inner = Mathf.Clamp01(1f - Mathf.Abs(dist - 34f) / 2.5f);
                    face = Color.Lerp(face, ringColor, inner * 0.10f);
                    // Contorno fino escuro translúcido na borda do disco.
                    float ring = Mathf.Clamp01((dist - (r - 5f)) / 5f);
                    face = Color.Lerp(face, ringColor, ring * 0.55f);
                    float faceA = Mathf.Clamp01(r - dist + 0.5f);
                    // Disco sobre a sombra (composição "over").
                    float outA = faceA + col.a * (1f - faceA);
                    if (outA > 0.001f)
                    {
                        col.r = (face.r * faceA + col.r * col.a * (1f - faceA)) / outA;
                        col.g = (face.g * faceA + col.g * col.a * (1f - faceA)) / outA;
                        col.b = (face.b * faceA + col.b * col.a * (1f - faceA)) / outA;
                        col.a = outA;
                    }
                }
                px[y * size + x] = col;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeSliderHaloSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float c = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - c;
                float dy = y + 0.5f - c;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                // Anel difuso: pico em 66 px, some para dentro e para fora.
                float a = Mathf.Clamp01(1f - Mathf.Abs(dist - 66f) / 16f);
                a = a * a * (3f - 2f * a); // suaviza as bordas do anel
                px[y * size + x] = new Color(1f, 1f, 1f, a * 0.85f);
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Distância sinalizada a um retângulo arredondado w×h (negativa dentro).</summary>
        private static float PillSdf(float x, float y, int w, int h, float radius)
        {
            float qx = Mathf.Abs(x - w / 2f) - (w / 2f - radius);
            float qy = Mathf.Abs(y - h / 2f) - (h / 2f - radius);
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) +
                   Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static Sprite MakePanelIconSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            // Linhas (y em fração da altura, textura y cresce para cima) e
            // posição x do botão de cada uma — desencontro proposital para
            // ler como "ajustes", não como menu de hambúrguer.
            float[] lineY = { 0.76f, 0.50f, 0.24f };
            float[] knobX = { 0.34f, 0.66f, 0.46f };
            const float x0 = 0.10f, x1 = 0.90f;
            const float halfThick = 0.035f;  // meia-espessura da linha
            const float knobR = 0.105f;      // raio do botão
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float v = (y + 0.5f) / size;
                float a = 0f;
                for (int i = 0; i < 3; i++)
                {
                    // Linha: distância ao segmento horizontal.
                    float dLine = SegmentDistance(u, v, x0, lineY[i], x1, lineY[i]);
                    a = Mathf.Max(a, Mathf.Clamp01(
                        (halfThick - dLine) * size + 0.5f));
                    // Botão: disco cheio sobre a linha.
                    float dx = u - knobX[i], dy = v - lineY[i];
                    float dKnob = Mathf.Sqrt(dx * dx + dy * dy);
                    a = Mathf.Max(a, Mathf.Clamp01(
                        (knobR - dKnob) * size + 0.5f));
                }
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeOutlineSprite(int size, int radius, int thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectSdf(x + 0.5f, y + 0.5f, size, radius);
                // Faixa entre a borda externa (d=0) e thickness para dentro.
                float a = Mathf.Clamp01(0.5f - d) *
                          Mathf.Clamp01(d + thickness + 0.5f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            int b = radius + thickness + 2;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(b, b, b, b));
        }

        private static Sprite MakeResizeGripSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float c = size / 2f;
            float r = size / 2f - 2f;
            var dark = new Color(0.08f, 0.10f, 0.14f, 1f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - c;
                float dy = y + 0.5f - c;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                Color col = Color.white;
                if (dist > r - 4f) col = dark;                 // borda
                // Seta diagonal (↘) desenhada por distância a segmentos:
                // haste do centro-superior-esquerdo ao canto inferior-direito
                // (em coordenadas de textura y cresce para cima; o desenho
                // final na tela aponta para o canto inferior direito).
                float u = dx / r;   // -1..1
                float v = dy / r;
                float shaft = SegmentDistance(u, v, -0.42f, 0.42f, 0.30f, -0.30f);
                float headH = SegmentDistance(u, v, 0.02f, -0.34f, 0.34f, -0.34f);
                float headV = SegmentDistance(u, v, 0.34f, -0.34f, 0.34f, -0.02f);
                if (Mathf.Min(shaft, Mathf.Min(headH, headV)) < 0.11f) col = dark;
                col.a = Mathf.Clamp01(r - dist + 0.5f);
                px[y * size + x] = col;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SegmentDistance(float px, float py,
            float ax, float ay, float bx, float by)
        {
            float abx = bx - ax, aby = by - ay;
            float t = Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby) /
                                    (abx * abx + aby * aby));
            float dx = px - (ax + abx * t);
            float dy = py - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static float RoundedRectSdf(float x, float y, int size, int radius)
        {
            float hx = size / 2f - radius, hy = size / 2f - radius;
            float qx = Mathf.Abs(x - size / 2f) - hx;
            float qy = Mathf.Abs(y - size / 2f) - hy;
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) +
                   Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }
    }
}
