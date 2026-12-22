using System;
using UnityEngine;

namespace Origem.HudMobile.Backpack
{
    /// <summary>
    /// Ícones procedurais da mochila (Frente 5, fase 3), desenhados por
    /// código com funções de distância (SDF) — sem assets externos, no
    /// visual do nosso HUD: silhueta branca simples, sem neon/brilho.
    /// Coordenadas dos ícones: x/y em 0..1, y para cima. Mesmo padrão de
    /// HealthInventoryIcons (frente de inventário).
    /// </summary>
    public static class BackpackIcons
    {
        private static Sprite s_Backpack;
        private static Sprite s_Vest;
        private static Sprite s_Helmet;

        /// <summary>Mochila branca (botão de abrir e slot de mochila vazio).</summary>
        public static Sprite Backpack => s_Backpack ??= BuildBackpack();

        /// <summary>Colete (slot vazio — o template não tem armadura).</summary>
        public static Sprite Vest => s_Vest ??= BuildVest();

        /// <summary>Capacete (slot vazio — o template não tem armadura).</summary>
        public static Sprite Helmet => s_Helmet ??= BuildHelmet();

        // ------------------------------------------------------------------ ícones

        private static Sprite BuildBackpack()
        {
            var c = new Canvas(192, 192);
            var white = new Color(0.96f, 0.97f, 0.98f, 1f);
            var shade = new Color(0.62f, 0.66f, 0.72f, 1f);
            var dark = new Color(0.30f, 0.34f, 0.40f, 1f);

            // Alça superior.
            c.Fill((x, y) => Stroke(RoundedRect(x, y, 0.5f, 0.845f, 0.13f, 0.075f, 0.05f), 0.035f), shade);
            // Corpo: contorno cinza + preenchimento branco.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.46f, 0.31f, 0.37f, 0.13f), shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.46f, 0.285f, 0.345f, 0.115f), white);
            // Tampa superior (faixa) recortada pelo corpo.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.72f, 0.285f, 0.10f, 0.06f),
                RoundedRect(x, y, 0.5f, 0.46f, 0.285f, 0.345f, 0.115f)), shade);
            // Bolso frontal.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.33f, 0.185f, 0.165f, 0.05f), shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.33f, 0.16f, 0.14f, 0.04f), white);
            // Fecho do bolso.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.435f, 0.045f, 0.035f, 0.012f), dark);
            // Alças laterais (tiras verticais).
            c.Fill((x, y) => RoundedRect(x, y, 0.265f, 0.55f, 0.028f, 0.20f, 0.014f), dark);
            c.Fill((x, y) => RoundedRect(x, y, 0.735f, 0.55f, 0.028f, 0.20f, 0.014f), dark);
            return c.ToSprite();
        }

        private static Sprite BuildVest()
        {
            var c = new Canvas(192, 192);
            var white = new Color(0.96f, 0.97f, 0.98f, 1f);
            var shade = new Color(0.62f, 0.66f, 0.72f, 1f);

            // Silhueta do colete: corpo com recortes de braço e gola.
            c.Fill((x, y) => VestShape(x, y, 0f), shade);
            c.Fill((x, y) => VestShape(x, y, 0.025f), white);
            // Placa frontal.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.42f, 0.20f, 0.24f, 0.04f), shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.42f, 0.175f, 0.215f, 0.035f), white);
            // Faixa da cintura.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.20f, 0.26f, 0.035f, 0.015f),
                VestShape(x, y, 0.025f)), shade);
            return c.ToSprite();
        }

        private static float VestShape(float x, float y, float inset)
        {
            float body = RoundedRect(x, y, 0.5f, 0.48f, 0.30f - inset, 0.38f - inset, 0.06f);
            // Recorte da gola (círculo no topo-centro).
            float neck = -Circle(x, y, 0.5f, 0.94f, 0.17f - inset * 0.5f);
            // Recortes dos braços (círculos nas laterais superiores).
            float armL = -Circle(x, y, 0.13f, 0.78f, 0.16f - inset * 0.5f);
            float armR = -Circle(x, y, 0.87f, 0.78f, 0.16f - inset * 0.5f);
            return Mathf.Max(body, Mathf.Max(neck, Mathf.Max(armL, armR)));
        }

        private static Sprite BuildHelmet()
        {
            var c = new Canvas(192, 192);
            var white = new Color(0.96f, 0.97f, 0.98f, 1f);
            var shade = new Color(0.62f, 0.66f, 0.72f, 1f);
            var dark = new Color(0.30f, 0.34f, 0.40f, 1f);

            // Cúpula do capacete.
            c.Fill((x, y) => HelmetShape(x, y, 0f), shade);
            c.Fill((x, y) => HelmetShape(x, y, 0.025f), white);
            // Viseira.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.47f, 0.24f, 0.075f, 0.035f), dark);
            // Faixa inferior / proteção do queixo.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.24f, 0.27f, 0.045f, 0.02f),
                HelmetShape(x, y, 0.025f)), shade);
            return c.ToSprite();
        }

        private static float HelmetShape(float x, float y, float inset)
        {
            float dome = Circle(x, y, 0.5f, 0.52f, 0.34f - inset);
            float bottom = 0.16f + inset - y; // corta abaixo de y≈0,16
            return Mathf.Max(dome, bottom);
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
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static float Stroke(float sdf, float halfWidth) => Mathf.Abs(sdf) - halfWidth;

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

            public void Fill(Func<float, float, float> sdf, Color color)
            {
                for (int py = 0; py < m_Height; py++)
                for (int px = 0; px < m_Width; px++)
                {
                    float x = (px + 0.5f) / m_Width;
                    float y = (py + 0.5f) / m_Height;
                    float d = sdf(x, y) * m_Width; // distância em px
                    float a = Mathf.Clamp01(0.5f - d);
                    if (a <= 0f) continue;
                    int i = py * m_Width + px;
                    Color dst = m_Pixels[i];
                    float outA = a + dst.a * (1f - a);
                    if (outA <= 0f) continue;
                    m_Pixels[i] = new Color(
                        (color.r * a + dst.r * dst.a * (1f - a)) / outA,
                        (color.g * a + dst.g * dst.a * (1f - a)) / outA,
                        (color.b * a + dst.b * dst.a * (1f - a)) / outA,
                        outA);
                }
            }

            public Sprite ToSprite()
            {
                var tex = new Texture2D(m_Width, m_Height, TextureFormat.RGBA32, false);
                tex.SetPixels(m_Pixels);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                return Sprite.Create(tex, new Rect(0, 0, m_Width, m_Height),
                    new Vector2(0.5f, 0.5f), 100f);
            }
        }
    }
}
