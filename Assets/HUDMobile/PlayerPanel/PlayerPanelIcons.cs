using UnityEngine;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Ícones procedurais da Frente 1 (sem assets externos), no estilo da referência:
    /// silhueta de perfil clara sobre círculo escuro e engrenagem sólida branca
    /// sobre quadrado arredondado escuro.
    /// Gerados uma vez e cacheados; tingir via Image.color se necessário.
    /// </summary>
    internal static class PlayerPanelIcons
    {
        private static Sprite s_Avatar;
        private static Sprite s_Gear;
        private static Sprite s_GearButton;

        /// <summary>Círculo de perfil com silhueta (cabeça + ombros), como na referência.</summary>
        public static Sprite Avatar
        {
            get
            {
                if (s_Avatar == null) s_Avatar = MakeAvatar(128);
                return s_Avatar;
            }
        }

        /// <summary>
        /// Engrenagem de 8 dentes (polimento 4), exibida numa caixa de 33 px
        /// dentro do botão de 48 px, branca pura sobre o quadrado escuro.
        /// Na captura 4 ela lia como flor/rosquinha: a causa era
        /// Mathf.SmoothStep(0,55, 0,85, t), que no Unity INTERPOLA de 0,55 a
        /// 0,85 (não é o smoothstep de bordas do GLSL) — o raio externo real
        /// variava só de 0,87 (vale, ~14,4 px) a 0,94 (ponta, ~15,6 px), ou
        /// seja, dente de ~1,2 px, e não os ~4 px da simulação anterior
        /// (soma de alfa simulada com a semântica real: ~665 px, contra 656 px
        /// claros medidos na captura hud-real-4). Agora o dente é um trapézio
        /// angular explícito (ver MakeGear): ponta a ~16,2 px, vale a ~11,2 px
        /// (dente sobressai ~5 px), furo de ~16,5 px de diâmetro com o ponto
        /// central de ~5 px da referência. Simulação a 33 px sobre o quadrado
        /// escuro (alfa 0,60) composto sobre fundo claro da captura, quase
        /// branco, céu da referência e fundo escuro: lê "engrenagem" nos
        /// quatro, lado a lado com a forma anterior e com a referência.
        /// </summary>
        public static Sprite Gear
        {
            get
            {
                if (s_Gear == null) s_Gear = MakeGear(192);
                return s_Gear;
            }
        }

        /// <summary>
        /// Fundo do botão da engrenagem: quadrado arredondado (raio ~13 px na caixa
        /// de 48 px, medido na referência x356–403/y35–83) com o mesmo padrão dos
        /// painéis — preenchimento branco alfa 1 + borda fina alfa 0,55, para tingir
        /// com HudTheme.Panel. NÃO usar HudTheme.RoundedPanel aqui: o 9-slice dele
        /// tem fatias de 30 px e, comprimido numa caixa de 48 px, o raio de canto
        /// (26 px) vira um disco circular (captura hud-integracao-2). Este sprite é
        /// simples (sem fatias), então a forma se mantém em qualquer tamanho.
        /// O preenchimento alfa 1 faz o alfa efetivo ser o da tinta aplicada
        /// (PlayerPanelModule.GearButtonColor, alfa 0,60 — mais forte que os
        /// 0,38 do painel porque, no espaço Linear, 0,38 sobre o fundo claro da
        /// captura 3 deixava o quadrado quase invisível e a engrenagem branca
        /// sem contraste; ver o comentário da constante).
        /// </summary>
        public static Sprite GearButton
        {
            get
            {
                if (s_GearButton == null) s_GearButton = MakeGearButton(192);
                return s_GearButton;
            }
        }

        private static Sprite MakeAvatar(int size)
        {
            var bg = new Color(0.13f, 0.17f, 0.23f, 0.92f);       // círculo escuro azul-acinzentado
            var rim = new Color(1f, 1f, 1f, 0.30f);               // contorno fino discreto
            var silhouette = new Color(0.80f, 0.84f, 0.90f, 1f);  // silhueta cinza-clara

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size / 2f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Coordenadas normalizadas -1..1 (y para cima)
                float nx = (x + 0.5f - half) / half;
                float ny = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);

                // Círculo externo (raio 0.98) com suavização de ~1px
                float outerAlpha = Mathf.Clamp01(0.5f + (0.98f - dist) * half);
                if (outerAlpha <= 0f)
                {
                    px[y * size + x] = Color.clear;
                    continue;
                }

                Color c = bg;
                // Anel fino na borda
                float rimT = Mathf.Clamp01((dist - 0.93f) / 0.05f);
                c = Color.Lerp(c, rim, rimT * 0.8f);

                // Cabeça: círculo centrado em (0, 0.22), raio 0.30
                float headDist = Mathf.Sqrt(nx * nx + (ny - 0.22f) * (ny - 0.22f));
                float headAlpha = Mathf.Clamp01(0.5f + (0.30f - headDist) * half);

                // Ombros: elipse centrada em (0, -0.58), raios (0.54, 0.44)
                float ex = nx / 0.54f;
                float ey = (ny + 0.58f) / 0.44f;
                float ellipse = Mathf.Sqrt(ex * ex + ey * ey);
                float shoulderAlpha = Mathf.Clamp01(0.5f + (1f - ellipse) * 0.44f * half);

                float silAlpha = Mathf.Max(headAlpha, shoulderAlpha);
                c = Color.Lerp(c, silhouette, silAlpha);
                c.a = outerAlpha * Mathf.Max(bg.a, silAlpha);
                px[y * size + x] = c;
            }

            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeGear(int size)
        {
            // Com mipmaps: a textura de 192 px é exibida a 33 px (redução de
            // ~5,8×); sem mip, a amostragem bilinear pontual deixa as bordas
            // dos dentes serrilhadas/dependentes da fase de subpixel. Com mip
            // + trilinear a redução ganha o antialiasing da simulação.
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color[size * size];
            float half = size / 2f;

            // Geometria (raios normalizados, 1 = metade da caixa de 33 px):
            // ponta 0,98 (~16,2 px), vale 0,68 (~11,2 px) — dente sobressai
            // ~5 px, contra ~1,2 px reais da versão da captura 4 (ver Gear).
            // Furo 0,50 (diâmetro ~16,5 px): na referência o furo mede
            // ~15,5 px num desenho de ~26 px (razão 0,60 do diâmetro externo;
            // escalado para esta caixa seriam ~19 px), mas com o vale fundo o
            // anel entre furo e vale ficaria com ~1,6 px e quebraria a 33 px;
            // 0,50 mantém o anel com ~3 px (vale − furo) e o furo bem aberto.
            // Ponto central 0,15 (diâmetro ~5 px), como na referência
            // (~4 px em 26 px, mesma razão). Dente trapezoidal: topo plano
            // até ±7,5° do centro do dente (arco de ~4,2 px na ponta),
            // flanco até ±12,5° (base de ~4,9 px no vale), vale plano no
            // restante do período de 45°.
            const float tipRadius = 0.98f;
            const float valleyRadius = 0.68f;
            const float holeRadius = 0.50f;
            const float dotRadius = 0.15f;
            float toothTopHalfAngle = 7.5f * Mathf.Deg2Rad;
            float toothBaseHalfAngle = 12.5f * Mathf.Deg2Rad;
            float toothPeriod = Mathf.PI / 4f; // 8 dentes: eixos e diagonais

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f - half) / half;
                float ny = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float angle = Mathf.Atan2(ny, nx);

                // Distância angular ao centro do dente mais próximo (0..22,5°).
                float inPeriod = Mathf.Repeat(angle, toothPeriod);
                float toTooth = Mathf.Min(inPeriod, toothPeriod - inPeriod);
                float tooth = 1f - SmoothStep01(
                    toothTopHalfAngle, toothBaseHalfAngle, toTooth);
                float rOut = Mathf.Lerp(valleyRadius, tipRadius, tooth);
                float outerAlpha = Mathf.Clamp01(0.5f + (rOut - dist) * half);

                // Furo central + ponto no meio (ver geometria acima): o furo
                // mostra o quadrado escuro atrás e separa os dentes do centro,
                // que é o que faz a silhueta ler como engrenagem a 33 px.
                float holeAlpha = Mathf.Clamp01(0.5f + (dist - holeRadius) * half);
                float dotAlpha = Mathf.Clamp01(0.5f + (dotRadius - dist) * half);

                float a = Mathf.Max(outerAlpha * holeAlpha, dotAlpha);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }

            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Smoothstep de bordas (semântica GLSL): 0 abaixo de
        /// <paramref name="edge0"/>, 1 acima de <paramref name="edge1"/>,
        /// transição suave entre elas. NÃO usar Mathf.SmoothStep para isto:
        /// no Unity ele interpola entre os dois primeiros argumentos pelo
        /// terceiro (SmoothStep(0,55, 0,85, t) devolve 0,55..0,85, nunca
        /// 0..1) — foi essa troca que achatou os dentes na captura 4.
        /// </summary>
        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Quadrado arredondado tingível (preenchimento branco alfa 1, borda fina
        /// alfa 0,55 — mesmo padrão de HudTheme.RoundedPanel, sem 9-slice).
        /// Raio de canto de 27% do lado (~13 px na caixa de 48 px da referência)
        /// e borda de ~1,5 px nessa caixa.
        /// </summary>
        private static Sprite MakeGearButton(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size / 2f;
            float radius = size * 0.27f;
            float border = size * 0.031f; // ~1,5 px quando exibido a 48 px

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // SDF do retângulo arredondado (negativo dentro, em px da textura)
                float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
                float d = Mathf.Sqrt(ax * ax + ay * ay)
                          + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                // Borda fina na faixa externa, preenchimento cheio no resto —
                // o alfa 1 do preenchimento faz o alfa efetivo ser o da tinta
                // aplicada (ver GearButton).
                Color c = d > -border
                    ? new Color(1f, 1f, 1f, 0.55f)
                    : Color.white;
                c.a *= Mathf.Clamp01(0.5f - d); // suavização de ~1 px da textura
                px[y * size + x] = c;
            }

            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
