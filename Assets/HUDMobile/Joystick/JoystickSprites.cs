using UnityEngine;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Sprites procedurais do joystick (sem assets externos), no estilo do
    /// HudTheme: fundos escuros semitransparentes, contorno fino cinza-claro,
    /// ícones brancos, sem neon/brilho. As cores vão "assadas" no sprite
    /// porque preenchimento e contorno têm cores/opacidades diferentes
    /// (o Image.color só multiplica); o tingimento continua disponível para
    /// o feedback de pressionado.
    /// </summary>
    public static class JoystickSprites
    {
        private static Sprite s_Base;
        /// <summary>
        /// Base: disco cinza-escuro translúcido PREENCHIDO + contorno fino —
        /// o mesmo material dos botões de ação (Frente 7), como na referência.
        ///
        /// Calibração (ciclo de polimento 2, pixels medidos):
        /// - Referência: o disco dos 4 botões sobre o céu (~123,176,223) mede
        ///   ~(80,106,133) nos quatro; o disco do joystick (centro ~182,755)
        ///   sobre o piso escuro (~50,59,78) mede ~(44,50,63), com as linhas
        ///   do piso bem atenuadas dentro do disco — ou seja, base preenchida,
        ///   não só o anel.
        /// - Captura 2 (antes): preenchimento (0,05;0,07;0,10; α0,38) com o
        ///   tint idle de 0,92 do VirtualJoystick = α efetivo 0,35. Sobre o
        ///   piso da captura (fora do disco ~88,110,138) o interior media
        ///   ~(72,90,114): alfa efetivo em sRGB de só ~0,21, porque o projeto
        ///   é Linear (m_ActiveColorSpace: 1) e o blending em Linear rende
        ///   bem menos que o alfa nominal — o cenário atravessava a base.
        ///   (A simulação do blending em Linear reproduz a captura ao pixel:
        ///   previsto (72,91,114) × medido (72,90,114).)
        /// - Correção: mesmo preenchimento calibrado dos botões
        ///   (0,11;0,14;0,18), com α assado de 0,70 para compensar o tint
        ///   idle de 0,92 → α efetivo idle 0,644 ≈ os 0,64 da Frente 7;
        ///   pressionado (tint branco) α 0,70, disco um pouco mais firme.
        ///   Previsto em Linear: sobre o piso da captura 2 ~(58,73,92)
        ///   (disco escuro definido, cenário ainda visível através dele);
        ///   sobre céu como o da referência ~(79,113,144), igual ao disco
        ///   dos botões na mesma tela.
        /// </summary>
        public static Sprite Base
        {
            get
            {
                if (s_Base == null)
                    s_Base = MakeCircleSprite("JoystickBase", 256,
                        fillCenter: new Color(0.11f, 0.14f, 0.18f, 0.70f),
                        fillEdge: new Color(0.11f, 0.14f, 0.18f, 0.70f),
                        ringColor: new Color(1f, 1f, 1f, 0.50f),
                        ringWidth: 3f);
                return s_Base;
            }
        }

        private static Sprite s_Knob;
        /// <summary>Controle interno: cinza claro (como na referência), contorno
        /// branco fino e sombreamento radial bem discreto (sem brilho).</summary>
        public static Sprite Knob
        {
            get
            {
                if (s_Knob == null)
                    s_Knob = MakeCircleSprite("JoystickKnob", 160,
                        fillCenter: new Color(0.82f, 0.83f, 0.85f, 0.96f),
                        fillEdge: new Color(0.70f, 0.72f, 0.74f, 0.96f),
                        ringColor: new Color(1f, 1f, 1f, 0.90f),
                        ringWidth: 4f);
                return s_Knob;
            }
        }

        private static Sprite s_Chevron;
        /// <summary>Setinha de direção (chevron apontando para cima; girar o
        /// RectTransform para as outras direções). Branca — tingir via Image.</summary>
        public static Sprite Chevron
        {
            get
            {
                if (s_Chevron == null) s_Chevron = MakeChevronSprite("JoystickChevron", 72);
                return s_Chevron;
            }
        }

        /// <summary>Círculo com preenchimento (gradiente radial centro→borda),
        /// contorno fino e antialiasing de ~1 px nas transições.</summary>
        private static Sprite MakeCircleSprite(string name, int size,
            Color fillCenter, Color fillEdge, Color ringColor, float ringWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color[size * size];
            float c = size / 2f;
            float r = size / 2f - 1.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - c;
                float dy = y + 0.5f - c;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float d = dist - r; // < 0 dentro do círculo

                Color fill = Color.Lerp(fillCenter, fillEdge, Mathf.Clamp01(dist / r));
                // Transição suave preenchimento → contorno.
                float ringT = Mathf.Clamp01(d + ringWidth + 0.5f);
                Color col = Color.Lerp(fill, ringColor, ringT);
                col.a *= Mathf.Clamp01(0.5f - d); // suaviza a borda externa
                px[y * size + x] = col;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        /// <summary>Chevron "^" desenhado como distância a dois segmentos de
        /// reta, com pontas arredondadas e antialiasing.</summary>
        private static Sprite MakeChevronSprite(string name, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            // Coordenadas de textura: y para cima. Vértice no topo.
            var apex = new Vector2(size * 0.50f, size * 0.72f);
            var left = new Vector2(size * 0.20f, size * 0.32f);
            var right = new Vector2(size * 0.80f, size * 0.32f);
            const float halfThickness = 4.5f;

            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(
                    DistancePointSegment(p, left, apex),
                    DistancePointSegment(p, apex, right));
                float a = Mathf.Clamp01(halfThickness + 0.5f - d);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
