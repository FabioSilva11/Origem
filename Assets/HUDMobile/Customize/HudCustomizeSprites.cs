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
    ///
    /// Cache de vida útil do app: cada sprite é gerado uma única vez, na
    /// primeira leitura, e textura + sprite levam HideAndDontSave (que
    /// inclui DontUnloadUnusedAsset). Assim, rebuild do HUD (Images
    /// destruídas, sprite momentaneamente sem referência de cena),
    /// troca de cena e Resources.UnloadUnusedAssets não destroem o
    /// cache nem forçam re-rasterização na próxima abertura da tela.
    /// Sprite e textura ficam em campos estáticos separados: o hit é
    /// só dois testes fake-null (nunca ??=, que não enxerga objeto
    /// destruído) — sem tocar em sprite.texture (chamada nativa), sem
    /// delegate, sem string. Destruição parcial não vaza nem quebra:
    /// sprite morto com textura viva reusa os pixels (só recria o
    /// wrapper); textura morta com sprite vivo destrói o sprite órfão
    /// antes de rasterizar de novo. Falha ao rasterizar/criar também
    /// não deixa textura HideAndDontSave órfã.
    /// Custo fixo intencional: ~0,42 MiB de textura sem mipmaps, uma
    /// vez; a cópia de CPU é liberada no upload (ninguém relê os
    /// pixels: a textura é privada e imutável depois de gerada).
    /// </summary>
    internal static class HudCustomizeSprites
    {
        private static Sprite s_Outline;
        private static Texture2D s_OutlineTexture;

        /// <summary>Contorno arredondado 9-slice, centro transparente. Tingir via Image.color.</summary>
        public static Sprite Outline =>
            Get(Kind.Outline, ref s_Outline, ref s_OutlineTexture);

        private static Sprite s_ResizeGrip;
        private static Texture2D s_ResizeGripTexture;

        /// <summary>Alça de redimensionar: disco branco, borda escura e seta diagonal escura.</summary>
        public static Sprite ResizeGrip =>
            Get(Kind.ResizeGrip, ref s_ResizeGrip, ref s_ResizeGripTexture);

        private static Sprite s_PanelIcon;
        private static Texture2D s_PanelIconTexture;

        /// <summary>
        /// Símbolo de ajustes do ícone minimizado: três linhas horizontais
        /// brancas, cada uma com um botão circular (como sliders), fundo
        /// transparente. Tingir via Image.color.
        /// </summary>
        public static Sprite PanelIcon =>
            Get(Kind.PanelIcon, ref s_PanelIcon, ref s_PanelIconTexture);

        // ---------- seekbars (Tamanho / Opacidade / Volume) ----------
        //
        // Trilha e preenchimento são pílulas 9-slice desenhadas em 4×
        // (256×48 px para 12u de altura) com pixelsPerUnit 400: assim a
        // borda do 9-slice (28×14 px) vale 7×3,5u no canvas e a curva da
        // ponta é uma meia-circunferência de verdade (raio = metade da
        // altura), sem esticar ao longo dos 240u do slider.

        private static Sprite s_SliderTrack;
        private static Texture2D s_SliderTrackTexture;

        /// <summary>
        /// Trilha vazia do seekbar: sulco escuro semitransparente com borda
        /// fina branca discreta (cores já no sprite; tingir só para
        /// esmaecer no estado desabilitado).
        /// </summary>
        public static Sprite SliderTrack =>
            Get(Kind.SliderTrack, ref s_SliderTrack, ref s_SliderTrackTexture);

        private static Sprite s_SliderFill;
        private static Texture2D s_SliderFillTexture;

        /// <summary>
        /// Parte preenchida do seekbar: branco com degradê vertical suave
        /// (topo mais claro), bem distinta do sulco escuro da trilha vazia.
        /// A opacidade final vem do Image.color (feedback de toque).
        /// </summary>
        public static Sprite SliderFill =>
            Get(Kind.SliderFill, ref s_SliderFill, ref s_SliderFillTexture);

        private static Sprite s_SliderKnob;
        private static Texture2D s_SliderKnobTexture;

        /// <summary>
        /// Alça circular do seekbar: disco branco em degradê suave, contorno
        /// fino escuro translúcido (define a alça sobre o preenchimento
        /// branco e sobre o fundo claro do jogo), anel interno discreto e
        /// sombra suave deslocada para baixo, já no sprite. O disco ocupa
        /// 124 dos 160 px da textura (a margem é a sombra) e o centro dele
        /// fica 4 px acima do centro da textura.
        /// </summary>
        public static Sprite SliderKnob =>
            Get(Kind.SliderKnob, ref s_SliderKnob, ref s_SliderKnobTexture);

        private static Sprite s_SliderHalo;
        private static Texture2D s_SliderHaloTexture;

        /// <summary>
        /// Halo de toque do seekbar: anel branco suave e difuso ao redor da
        /// alça, centro transparente. Quem controla a opacidade é o
        /// feedback de toque (aparece ao pressionar/arrastar).
        /// </summary>
        public static Sprite SliderHalo =>
            Get(Kind.SliderHalo, ref s_SliderHalo, ref s_SliderHaloTexture);

        private static void RasterizeSliderPill(Texture2D tex, Color bottom,
            Color top, Color borderColor)
        {
            int w = tex.width, h = tex.height;
            float radius = h / 2f;
            const float border = 4f; // 1u no canvas (textura em 4×)
            var px = tex.GetRawTextureData<Color32>();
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
                px[y * w + x] = ToColor32(c);
            }
        }

        private static void RasterizeSliderKnob(Texture2D tex)
        {
            int size = tex.width;
            var px = tex.GetRawTextureData<Color32>();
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
                px[y * size + x] = ToColor32(col);
            }
        }

        private static void RasterizeSliderHalo(Texture2D tex)
        {
            int size = tex.width;
            var px = tex.GetRawTextureData<Color32>();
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
                px[y * size + x] = ToColor32(new Color(1f, 1f, 1f, a * 0.85f));
            }
        }

        // ---------- geração/cache (uma vez, sem alocação grande) ----------
        //
        // Os pixels são escritos direto no buffer nativo da textura
        // (GetRawTextureData<Color32> é uma vista sobre a memória dela,
        // sem array gerenciado): antes cada geração alocava um Color[]
        // de até 160²×16 B = 400 KiB transitórios (knob/halo), 256 KiB
        // no contorno e assim por diante. Agora a única alocação por
        // sprite é o par textura+sprite nativo, uma vez na vida do app.

        private static Texture2D NewTexture(string name, int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                // DontUnloadUnusedAsset: sobrevive a rebuild do HUD,
                // troca de cena e UnloadUnusedAssets (ver doc da classe).
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        private enum Kind
        {
            Outline, ResizeGrip, PanelIcon,
            SliderTrack, SliderFill, SliderKnob, SliderHalo,
        }

        // Especificação de cada sprite numa fonte só (nome, tamanho da
        // textura, pixelsPerUnit e borda 9-slice): antes esses dados
        // viviam em switches separados em BuildTexture/CreateSprite e
        // podiam divergir ao adicionar um Kind. Struct retornada por
        // valor, só no caminho frio — nenhuma alocação nova.
        private readonly struct Spec
        {
            public readonly string Name;
            public readonly int Width;
            public readonly int Height;
            public readonly float PixelsPerUnit;
            public readonly Vector4 Border;

            public Spec(string name, int width, int height,
                float pixelsPerUnit, Vector4 border)
            {
                Name = name;
                Width = width;
                Height = height;
                PixelsPerUnit = pixelsPerUnit;
                Border = border;
            }
        }

        private static Spec Describe(Kind kind)
        {
            switch (kind)
            {
                case Kind.Outline:
                    // Raio 22 + espessura 3 + 2 de folga (ver
                    // RasterizeOutline): a curva fica na borda do
                    // 9-slice e o centro estica sem deformar.
                    return new Spec("HudCustomizeOutline", 128, 128, 100f,
                        new Vector4(27f, 27f, 27f, 27f));
                case Kind.ResizeGrip:
                    return new Spec("HudCustomizeResizeGrip", 96, 96, 100f,
                        Vector4.zero);
                case Kind.PanelIcon:
                    return new Spec("HudCustomizePanelIcon", 96, 96, 100f,
                        Vector4.zero);
                case Kind.SliderTrack:
                    return new Spec("HudCustomizeSliderTrack", 256, 48, 400f,
                        new Vector4(28f, 14f, 28f, 14f));
                case Kind.SliderFill:
                    return new Spec("HudCustomizeSliderFill", 256, 48, 400f,
                        new Vector4(28f, 14f, 28f, 14f));
                case Kind.SliderKnob:
                    return new Spec("HudCustomizeSliderKnob", 160, 160, 100f,
                        Vector4.zero);
                case Kind.SliderHalo:
                    return new Spec("HudCustomizeSliderHalo", 160, 160, 100f,
                        Vector4.zero);
                default:
                    // Sem fallback silencioso: um Kind novo sem spec
                    // falha alto aqui em vez de virar outro sprite.
                    throw new System.ArgumentOutOfRangeException(
                        nameof(kind), kind, "Kind sem spec de sprite.");
            }
        }

        // Caminho quente (toda abertura/rebuild da tela): só os dois
        // testes fake-null nos campos. Enum + ref de propósito —
        // passar um Func<Sprite> alocaria um delegate a cada acesso,
        // e testar sprite.texture seria chamada nativa.
        private static Sprite Get(Kind kind, ref Sprite sprite,
            ref Texture2D texture)
        {
            if (sprite != null && texture != null)
                return sprite;
            return Rebuild(kind, ref sprite, ref texture);
        }

        // Caminho frio: primeira vez ou destruição forçada de um dos
        // dois. Nunca deixa órfão HideAndDontSave para trás.
        private static Sprite Rebuild(Kind kind, ref Sprite sprite,
            ref Texture2D texture)
        {
            // Sprite vivo sem textura desenharia vazio: destrói o
            // órfão em vez de só sobrescrever o campo (vazaria).
            if (sprite != null)
            {
                DestroyCached(sprite);
                sprite = null;
            }
            if (texture == null)
            {
                texture = BuildTexture(kind);
            }
            else
            {
                // Textura viva, só o wrapper morreu: reusa os pixels
                // já rasterizados e reafirma o flag do cache.
                texture.hideFlags = HideFlags.HideAndDontSave;
            }
            // Se criar o wrapper falhar, a textura continua cacheada
            // no campo e o próximo acesso tenta só o wrapper.
            sprite = CreateSprite(kind, texture);
            return sprite;
        }

        private static void DestroyCached(Object obj)
        {
            // Destroy é proibido em edit mode; DestroyImmediate é
            // desnecessário (e mais brusco) durante o play.
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }

        private static Texture2D BuildTexture(Kind kind)
        {
            Texture2D tex = null;
            try
            {
                Spec spec = Describe(kind);
                tex = NewTexture(spec.Name, spec.Width, spec.Height);
                Rasterize(kind, tex);
                // Sem mipmaps (textura criada sem mip chain) e libera
                // a cópia de CPU: ninguém lê os pixels depois, só
                // desenha. (Sprite.Create sobre textura não-legível
                // é normal; a rasterização já acabou aqui.)
                tex.Apply(false, true);
                return tex;
            }
            catch
            {
                // Sem textura órfã HideAndDontSave se rasterizar ou
                // aplicar falhar; o campo continua null e o próximo
                // acesso tenta de novo do zero.
                if (tex != null)
                    DestroyCached(tex);
                throw;
            }
        }

        private static void Rasterize(Kind kind, Texture2D tex)
        {
            switch (kind)
            {
                case Kind.Outline: RasterizeOutline(tex); break;
                case Kind.ResizeGrip: RasterizeResizeGrip(tex); break;
                case Kind.PanelIcon: RasterizePanelIcon(tex); break;
                case Kind.SliderTrack:
                    RasterizeSliderPill(tex,
                        new Color(0.03f, 0.045f, 0.07f, 0.60f),
                        new Color(0.03f, 0.045f, 0.07f, 0.60f),
                        new Color(1f, 1f, 1f, 0.32f));
                    break;
                case Kind.SliderFill:
                    RasterizeSliderPill(tex,
                        new Color(0.84f, 0.88f, 0.93f, 1f),
                        new Color(1f, 1f, 1f, 1f),
                        Color.clear);
                    break;
                case Kind.SliderKnob: RasterizeSliderKnob(tex); break;
                case Kind.SliderHalo: RasterizeSliderHalo(tex); break;
                default:
                    throw new System.ArgumentOutOfRangeException(
                        nameof(kind), kind, "Kind sem rasterizador.");
            }
        }

        private static Sprite CreateSprite(Kind kind, Texture2D tex)
        {
            Spec spec = Describe(kind);
            // FullRect (não o Tight padrão): sem análise de alfa nem
            // alocações transitórias de geração de malha na primeira
            // leitura, e sem risco de a malha aparar as bordas de
            // alfa baixo (sombra da alça, halo). O quad é o
            // retângulo exato da textura; os cantos transparentes só
            // custam overdraw de poucos sprites pequenos da tela de
            // personalização. Borda zero = sem 9-slice, como antes.
            Sprite sprite = Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f), spec.PixelsPerUnit, 0,
                SpriteMeshType.FullRect, spec.Border);
            if (sprite == null)
                return null;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            // spec.Name (literal) em vez de tex.name: o getter
            // alocaria uma string nova a cada recriação do wrapper.
            sprite.name = spec.Name;
            return sprite;
        }

        // Color (float) -> byte RGBA32 com arredondamento; o cast
        // implícito Color->Color32 truncaria e escureceria cada canal
        // em até 1/255 em relação ao valor calculado.
        private static Color32 ToColor32(Color c)
        {
            return new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b),
                ToByte(c.a));
        }

        private static byte ToByte(float v)
        {
            return (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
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

        private static void RasterizePanelIcon(Texture2D tex)
        {
            int size = tex.width;
            var px = tex.GetRawTextureData<Color32>();
            // Linhas (y em fração da altura, textura y cresce para cima) e
            // posição x do botão de cada uma — desencontro proposital para
            // ler como "ajustes", não como menu de hambúrguer.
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
                    float lineY = i == 0 ? 0.76f : i == 1 ? 0.50f : 0.24f;
                    float knobX = i == 0 ? 0.34f : i == 1 ? 0.66f : 0.46f;
                    // Linha: distância ao segmento horizontal.
                    float dLine = SegmentDistance(u, v, x0, lineY, x1, lineY);
                    a = Mathf.Max(a, Mathf.Clamp01(
                        (halfThick - dLine) * size + 0.5f));
                    // Botão: disco cheio sobre a linha.
                    float dx = u - knobX, dy = v - lineY;
                    float dKnob = Mathf.Sqrt(dx * dx + dy * dy);
                    a = Mathf.Max(a, Mathf.Clamp01(
                        (knobR - dKnob) * size + 0.5f));
                }
                px[y * size + x] = ToColor32(new Color(1f, 1f, 1f, a));
            }
        }

        private static void RasterizeOutline(Texture2D tex)
        {
            int size = tex.width;
            const int radius = 22, thickness = 3;
            var px = tex.GetRawTextureData<Color32>();
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectSdf(x + 0.5f, y + 0.5f, size, radius);
                // Faixa entre a borda externa (d=0) e thickness para dentro.
                float a = Mathf.Clamp01(0.5f - d) *
                          Mathf.Clamp01(d + thickness + 0.5f);
                px[y * size + x] = ToColor32(new Color(1f, 1f, 1f, a));
            }
        }

        private static void RasterizeResizeGrip(Texture2D tex)
        {
            int size = tex.width;
            var px = tex.GetRawTextureData<Color32>();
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
                px[y * size + x] = ToColor32(col);
            }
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
