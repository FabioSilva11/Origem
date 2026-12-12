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
    ///
    /// CACHE: cada ícone é rasterizado UMA vez; sprite E textura ficam
    /// em campos estáticos separados, ambos HideAndDontSave, então
    /// rebuild do HUD, troca de cena e UnloadUnusedAssets NÃO os
    /// destroem. O hit é só dois testes != null (fake-null do Unity,
    /// nunca ??=, que não enxerga objeto destruído) sobre os campos:
    /// sem tocar em sprite.texture (chamada nativa), sem delegate,
    /// sem string — rebuild não rasteriza nem aloca nada aqui.
    /// Destruição parcial também não vaza objeto HideAndDontSave:
    /// sprite morto com textura viva reusa a textura (só recria o
    /// wrapper Sprite, após validar que ela continua sendo a nossa:
    /// tamanho/formato/sRGB/mips/não-legível — textura mutada via
    /// sprite.texture não volta como cache obsoleto; getter/setter
    /// nativo lançando no reuso também conta como obsoleta e
    /// re-rasteriza, em vez de envenenar todo acesso seguinte);
    /// textura morta com sprite vivo destrói o sprite órfão antes
    /// de rasterizar de novo. Falha no meio da (re)construção não
    /// vaza objeto sem
    /// referência nem deixa campo apontando p/ objeto pendente de
    /// destruição: o campo do sprite é zerado ANTES de destruir/
    /// reconstruir, então o próximo acesso é um miss limpo (retry),
    /// nunca um hit falso no sprite condenado. Destroy da limpeza é
    /// best-effort (não lança): propagar mascararia a exceção
    /// original nos catch de construção e abortaria a reconstrução,
    /// com o órfão inalcançável do mesmo jeito no retry. No editor,
    /// domain reload zera os campos mas não destrói os
    /// HideAndDontSave da sessão anterior: a entrada do play E todo
    /// rebuild frio varrem e destroem os homônimos órfãos (reload
    /// fora da entrada do play — recompilar durante o play ou no
    /// edit mode — não espera a próxima sessão p/ limpar),
    /// preservando o cache vigente por identidade. A varredura é
    /// best-effort (não lança, nem por objeto): é limpeza de
    /// editor, e uma exceção dela não pode bloquear a construção
    /// do ícone nem envenenar todo acesso seguinte — órfão que
    /// escapar é retentado no próximo rebuild frio/entrada do play.
    /// Só main thread, como todo Texture2D/Sprite. Residuais sem
    /// API p/ detectar no hit: Destroy externo ainda pendente (só
    /// efetiva no fim do frame) mantém o objeto != null até lá — o
    /// cache se cura no acesso seguinte à destruição, mas uma
    /// referência já entregue nesse frame morre com ele; e mutação
    /// externa com sprite E textura vivos (validar no hit custaria
    /// chamada nativa por rebuild). Ninguém no HUD destrói nem muta
    /// estes sprites/texturas.
    ///
    /// LEITURA PEQUENA: os usos reais são ~40px (aba Fechar), ~46px
    /// (botão Mochila) e ~68px esmaecido a 0,38 (rail vazio). Por isso
    /// a textura é 256 com mipmaps + trilinear (redução usa a média da
    /// área; sem mips o bilinear amostra poucos texels e os detalhes
    /// somem/cintilam), o contorno tem 0,035 (≈1,4px a 40px, contra
    /// 0,025 ≈ 1px antes), nenhum detalhe é mais fino que ~0,07 de
    /// largura e o cinza de detalhe é escuro o bastante p/ contrastar
    /// com o branco mesmo esmaecido. O RGB do transparente é o cinza
    /// do contorno (não preto): a média dos mips não cria franja
    /// escura nem apaga a silhueta na redução.
    /// </summary>
    public static class BackpackIcons
    {
        private const int Size = 256;

        // Espessura do contorno/detalhe mínimo, em unidades 0..1.
        private const float Outline = 0.035f;

        private static readonly Color White = new Color(0.96f, 0.97f, 0.98f, 1f);
        // Cinza de detalhe/contorno: contraste com o branco a 40px e
        // ainda bem acima do fundo escuro dos slots (~0,13–0,22).
        private static readonly Color Shade = new Color(0.48f, 0.52f, 0.58f, 1f);
        private static readonly Color Dark = new Color(0.22f, 0.25f, 0.30f, 1f);

        private enum Icon { Backpack, Vest, Helmet }

        // Sprite e textura em campos separados: o hit testa os dois
        // sem acessar sprite.texture, e a destruição de um só não
        // obriga a rasterizar nem vaza o outro (ver Rebuild).
        private static Sprite s_Backpack;
        private static Texture2D s_BackpackTexture;
        private static Sprite s_Vest;
        private static Texture2D s_VestTexture;
        private static Sprite s_Helmet;
        private static Texture2D s_HelmetTexture;

        /// <summary>Mochila branca (botão de abrir e slot de mochila vazio).</summary>
        public static Sprite Backpack =>
            Get(Icon.Backpack, ref s_Backpack, ref s_BackpackTexture);

        /// <summary>Colete (slot vazio — o template não tem armadura).</summary>
        public static Sprite Vest =>
            Get(Icon.Vest, ref s_Vest, ref s_VestTexture);

        /// <summary>Capacete (slot vazio — o template não tem armadura).</summary>
        public static Sprite Helmet =>
            Get(Icon.Helmet, ref s_Helmet, ref s_HelmetTexture);

        // Caminho quente (todo rebuild do HUD): só os dois testes
        // fake-null nos campos. Enum + ref de propósito — passar um
        // Func<Sprite> alocaria um delegate a cada acesso.
        private static Sprite Get(Icon icon, ref Sprite sprite, ref Texture2D texture)
        {
            if (sprite != null && texture != null)
                return sprite;
            return Rebuild(icon, ref sprite, ref texture);
        }

        // Caminho frio: primeira vez ou destruição forçada de um dos
        // dois. Nunca deixa órfão HideAndDontSave para trás.
        private static Sprite Rebuild(Icon icon, ref Sprite sprite, ref Texture2D texture)
        {
            // Editor: varre órfãos de domain reload também aqui, não
            // só na entrada do play — recompilar durante o play (ou
            // acessar no edit mode após recompilar) zera os campos
            // sem passar pelo SubsystemRegistration, e sem esta
            // varredura o par antigo vazaria até a próxima sessão.
            // Antes de zerar qualquer campo: a varredura preserva
            // por identidade tudo que os campos ainda apontam
            // (inclusive a textura a reusar e os outros ícones); o
            // sprite órfão deste ícone ela preserva aqui e o código
            // abaixo destrói. Player: só o teste isEditor, caminho
            // frio — o hit não paga nada.
            SweepEditorOrphans();
            // Sprite vivo sem textura desenharia vazio: destrói o
            // órfão em vez de só sobrescrever o campo (vazaria).
            // Zera o campo ANTES: Destroy em jogo é diferido (o objeto
            // segue != null até o fim do frame), então, se a construção
            // abaixo falhar com a textura nova já atribuída, um campo
            // não zerado viraria hit falso no sprite condenado no
            // próximo acesso do mesmo frame. Zerado, é miss limpo e o
            // retry reusa a textura viva sem destruir nada de novo.
            Sprite orphan = sprite;
            sprite = null;
            if (orphan != null)
                DestroyCached(orphan);
            if (texture != null && !TryReuseTexture(icon, texture))
            {
                // Viva, mas não é mais a nossa (mutada via
                // sprite.texture antes de o sprite morrer, ex.:
                // Reinitialize), ou getter/setter nativo lançou ao
                // validar/reafirmar: reusar devolveria ícone em
                // branco/errado p/ sempre, ou a mesma exceção em todo
                // acesso. Destrói e rasteriza de novo.
                Texture2D stale = texture;
                texture = null;
                DestroyCached(stale);
            }
            if (texture == null)
                texture = BuildTexture(icon);
            sprite = CreateSprite(texture);
            return sprite;
        }

        // Textura viva e íntegra, só o wrapper morreu: reusa os
        // pixels já rasterizados e reafirma nome/flag/amostragem do
        // cache (mutação externa de nome/filter/wrap/aniso/bias/
        // mipmap-limit não sobrevive ao reuso; nome mutado também
        // envenenaria o sprite.name do CreateSprite p/ sempre).
        // Caminho frio: getters/setters nativos aqui não custam nada
        // no hit. Qualquer exceção nativa no bloco principal =
        // textura suspeita: false e o chamador re-rasteriza (fora
        // da main thread a rasterização nova lança igual — sem
        // piora). Exceção: requestedMipmapLevel/minimumMipmapLevel/
        // alphaIsTransparency são reafirmados best-effort isolado
        // (abaixo): são inertes neste cache — requested/minimum só
        // valem p/ texture streaming (esta textura não é streaming)
        // e alphaIsTransparency só afeta geração de mips em
        // Apply/import, que nunca re-roda numa textura não-legível
        // já aplicada — então um setter deles lançando não invalida
        // pixels/amostragem já validados nem força re-rasterizar;
        // no máximo a mutação inerte sobrevive até a próxima morte
        // do sprite, quando o reuso tenta de novo.
        private static bool TryReuseTexture(Icon icon, Texture2D texture)
        {
            try
            {
                if (!IsReusable(texture))
                    return false;
                texture.hideFlags = HideFlags.HideAndDontSave;
                texture.name = IconName(icon);
                texture.wrapModeU = TextureWrapMode.Clamp;
                texture.wrapModeV = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 1;
                texture.mipMapBias = 0f;
                texture.ignoreMipmapLimit = false;
            }
            catch
            {
                return false;
            }
            // Best-effort, um try por propriedade: a falha de uma
            // não impede reafirmar as outras nem derruba o reuso
            // (ver acima). Clear* em vez de atribuir 0: restaura o
            // estado "não pedido/sem mínimo" da textura recém-criada;
            // requestedMipmapLevel = 0 / minimumMipmapLevel = 0
            // fixariam um pedido/mínimo explícito em full-res,
            // diferente do default. alphaIsTransparency volta ao
            // default false do construtor.
            try { texture.ClearRequestedMipmapLevel(); } catch { }
            try { texture.ClearMinimumMipmapLevel(); } catch { }
#if UNITY_EDITOR
            // alphaIsTransparency só existe no Editor (build do
            // player reprova com CS1061); no player o default
            // false do construtor já vale.
            try { texture.alphaIsTransparency = false; } catch { }
#endif
            return true;
        }

        // A textura cacheada continua sendo exatamente a que
        // ToTexture produziu? Só caminho frio (reuso após morte do
        // sprite): getters nativos aqui não afetam o hit. Legível =
        // não passou pelo Apply(true, true) final (ou foi
        // reinicializada com os mesmos parâmetros e pixels novos).
        // isDataSRGB: Reinitialize com GraphicsFormat UNorm manteria
        // format == RGBA32, mas lavaria as cores na amostragem.
        private static bool IsReusable(Texture2D texture)
        {
            return texture.width == Size
                && texture.height == Size
                && texture.format == TextureFormat.RGBA32
                && texture.isDataSRGB
                && texture.mipmapCount > 1
                && !texture.isReadable;
        }

        // Best-effort, nunca lança: quem chama já zerou o campo (ou
        // está num catch preservando a exceção original). Se o
        // Destroy lançasse, mascararia a falha real / abortaria a
        // reconstrução — e o objeto viraria órfão inalcançável do
        // mesmo jeito no retry, sem ganho nenhum.
        private static void DestroyCached(UnityEngine.Object obj)
        {
            try
            {
                // Destroy é proibido em edit mode; DestroyImmediate é
                // desnecessário (e mais brusco) durante o play.
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(obj);
                else
                    UnityEngine.Object.DestroyImmediate(obj);
            }
            catch
            {
                // Limpeza falhou: campo já zerado, próximo acesso é
                // miss limpo e reconstrói; nada mais a fazer aqui.
            }
        }

        // Editor: domain reload (entrar/sair do play, recompilar)
        // zera os campos estáticos mas NÃO destrói objetos
        // HideAndDontSave da sessão anterior — sem varredura, cada
        // sessão vazaria 3 sprites + 3 texturas inalcançáveis até
        // fechar o editor. Varre na entrada do play
        // (SubsystemRegistration) e em todo Rebuild frio: reload
        // durante o play ou no edit mode não passa pela entrada do
        // play, mas o próximo acesso é um miss que cai no Rebuild.
        // Destrói os homônimos que nenhum campo aponta; o cache
        // vigente (sessão sem domain reload, ou criado cedo por
        // outro SubsystemRegistration) é preservado por identidade.
        // Player: processo novo, sem órfãos — nem varre, sem
        // custo/alocação no boot nem no rebuild.
        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void SweepEditorOrphans()
        {
            try
            {
                if (!Application.isEditor)
                    return;
            }
            catch
            {
                // Nem o teste de editor pode bloquear o rebuild/boot
                // (ver SweepOrphans): sem varredura desta vez.
                return;
            }
            SweepOrphans(s_Backpack, s_Vest, s_Helmet);
            SweepOrphans(s_BackpackTexture, s_VestTexture, s_HelmetTexture);
        }

        // Best-effort, nunca lança (mesmo contrato do DestroyCached):
        // quem chama é o Rebuild (antes de zerar qualquer campo) e o
        // SubsystemRegistration da entrada do play. Se
        // FindObjectsOfTypeAll ou o getter de um objeto varrido
        // lançasse, a exceção abortaria a construção do ícone e —
        // como a varredura é o primeiro passo de todo rebuild frio —
        // se repetiria em todo acesso seguinte, derrubando o HUD no
        // editor por uma limpeza que é só de órfãos. Falhar aqui só
        // adia a limpeza p/ o próximo rebuild frio/entrada do play.
        private static void SweepOrphans<T>(T keepA, T keepB, T keepC)
            where T : UnityEngine.Object
        {
            T[] found;
            try
            {
                found = Resources.FindObjectsOfTypeAll<T>();
            }
            catch
            {
                return;
            }
            string backpack = IconName(Icon.Backpack);
            string vest = IconName(Icon.Vest);
            string helmet = IconName(Icon.Helmet);
            for (int i = 0; i < found.Length; i++)
            {
                T obj = found[i];
                // Identidade por referência: o == do Unity iguala
                // dois fake-null e poderia preservar/destruir o
                // objeto errado.
                if (object.ReferenceEquals(obj, keepA)
                    || object.ReferenceEquals(obj, keepB)
                    || object.ReferenceEquals(obj, keepC))
                    continue;
                try
                {
                    if (obj.hideFlags != HideFlags.HideAndDontSave)
                        continue;
                    string name = obj.name;
                    if (name == backpack || name == vest || name == helmet)
                        DestroyCached(obj);
                }
                catch
                {
                    // Objeto problemático não aborta a varredura dos
                    // demais nem o rebuild que a disparou.
                    continue;
                }
            }
        }

        // Nome único do sprite E da textura de cada ícone: é a
        // identidade que o reuso reafirma e a varredura do editor
        // usa p/ reconhecer órfãos — uma fonte só, sem drift.
        private static string IconName(Icon icon)
        {
            switch (icon)
            {
                case Icon.Backpack: return "BackpackIcon";
                case Icon.Vest: return "VestIcon";
                case Icon.Helmet: return "HelmetIcon";
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(icon), icon, "Ícone de mochila desconhecido.");
            }
        }

        private static Texture2D BuildTexture(Icon icon)
        {
            switch (icon)
            {
                case Icon.Backpack: return BuildBackpack();
                case Icon.Vest: return BuildVest();
                case Icon.Helmet: return BuildHelmet();
                // Sem default silencioso: rasterizar o ícone errado
                // dentro do campo de outro envenenaria o cache.
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(icon), icon, "Ícone de mochila desconhecido.");
            }
        }

        private static Sprite CreateSprite(Texture2D texture)
        {
            // FullRect (não o Tight padrão): a malha Tight recorta o
            // quad pelo contorno alfa e pode cortar a franja AA que
            // os mips usam na redução a 40–68px; o quad cheio amostra
            // a textura inteira, com o mesmo enquadramento. Sem
            // physics shape de fallback: ícone de UI nunca colide, e
            // gerá-la só custaria trabalho/alocação no caminho frio.
            // (extrude, meshType, border, generateFallbackPhysicsShape)
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    Vector4.zero, false);
                // Create só devolve null sem textura, mas sem esta
                // guarda o null viraria NRE repetido a cada acesso
                // (a textura já está cacheada no campo do chamador).
                if (sprite == null)
                    throw new InvalidOperationException(
                        "Sprite.Create devolveu null p/ textura de ícone da mochila.");
                // hideFlags antes do nome: se nomear falhar e o
                // Destroy do catch também falhar, o vazado ao menos
                // fica HideAndDontSave (não salva na cena nem aparece
                // na hierarquia).
                sprite.hideFlags = HideFlags.HideAndDontSave;
                sprite.name = texture.name;
                return sprite;
            }
            catch
            {
                // Sem sprite HideAndDontSave órfão se nomear/marcar
                // falhar; a textura fica no cache p/ o retry reusar.
                if (sprite != null)
                    DestroyCached(sprite);
                throw;
            }
        }

        // ------------------------------------------------------------------ ícones

        private static Texture2D BuildBackpack()
        {
            var c = new Canvas();

            // Alça superior.
            c.Fill((x, y) => Stroke(RoundedRect(x, y, 0.5f, 0.845f, 0.13f, 0.075f, 0.05f), 0.042f), Shade);
            // Corpo: contorno cinza + preenchimento branco.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.46f, 0.31f, 0.37f, 0.13f), Shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.46f,
                0.31f - Outline, 0.37f - Outline, 0.10f), White);
            // Tampa superior (faixa) recortada pelo corpo.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.72f, 0.31f - Outline, 0.10f, 0.06f),
                RoundedRect(x, y, 0.5f, 0.46f, 0.31f - Outline, 0.37f - Outline, 0.10f)), Shade);
            // Bolso frontal.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.33f, 0.185f, 0.165f, 0.05f), Shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.33f,
                0.185f - Outline, 0.165f - Outline, 0.035f), White);
            // Fecho do bolso.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.435f, 0.055f, 0.042f, 0.015f), Dark);
            // Alças laterais (tiras verticais).
            c.Fill((x, y) => RoundedRect(x, y, 0.265f, 0.55f, 0.034f, 0.20f, 0.017f), Dark);
            c.Fill((x, y) => RoundedRect(x, y, 0.735f, 0.55f, 0.034f, 0.20f, 0.017f), Dark);
            return c.ToTexture(IconName(Icon.Backpack));
        }

        private static Texture2D BuildVest()
        {
            var c = new Canvas();

            // Silhueta do colete: corpo com recortes de braço e gola.
            c.Fill((x, y) => VestShape(x, y, 0f), Shade);
            c.Fill((x, y) => VestShape(x, y, Outline), White);
            // Placa frontal.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.42f, 0.20f, 0.24f, 0.04f), Shade);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.42f,
                0.20f - Outline, 0.24f - Outline, 0.03f), White);
            // Faixa da cintura.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.20f, 0.26f, 0.045f, 0.02f),
                VestShape(x, y, Outline)), Shade);
            return c.ToTexture(IconName(Icon.Vest));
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

        private static Texture2D BuildHelmet()
        {
            var c = new Canvas();

            // Cúpula do capacete.
            c.Fill((x, y) => HelmetShape(x, y, 0f), Shade);
            c.Fill((x, y) => HelmetShape(x, y, Outline), White);
            // Viseira.
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.47f, 0.24f, 0.085f, 0.04f), Dark);
            // Faixa inferior / proteção do queixo.
            c.Fill((x, y) => Mathf.Max(
                RoundedRect(x, y, 0.5f, 0.24f, 0.27f, 0.055f, 0.025f),
                HelmetShape(x, y, Outline)), Shade);
            return c.ToTexture(IconName(Icon.Helmet));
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
            private readonly Color[] m_Pixels = new Color[Size * Size];

            public Canvas()
            {
                // Transparente com RGB do contorno (alfa 0): o primeiro
                // Fill ignora esse RGB (dst.a = 0), mas a média dos
                // mipmaps usa o RGB de toda a área — preto criaria
                // franja escura e apagaria o ícone reduzido.
                var clear = new Color(Shade.r, Shade.g, Shade.b, 0f);
                for (int i = 0; i < m_Pixels.Length; i++)
                    m_Pixels[i] = clear;
            }

            public void Fill(Func<float, float, float> sdf, Color color)
            {
                for (int py = 0; py < Size; py++)
                for (int px = 0; px < Size; px++)
                {
                    float x = (px + 0.5f) / Size;
                    float y = (py + 0.5f) / Size;
                    float d = sdf(x, y) * Size; // distância em px
                    float a = Mathf.Clamp01(0.5f - d);
                    if (a <= 0f) continue;
                    int i = py * Size + px;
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

            public Texture2D ToTexture(string name)
            {
                // mipChain: true + trilinear p/ a redução a 40–68px
                // usar a média da área (detalhes estáveis, sem
                // cintilar). HideAndDontSave: o cache estático
                // sobrevive a rebuild/troca de cena/unload. O Sprite
                // é criado à parte (CreateSprite) p/ poder ser
                // recriado sobre esta mesma textura se só ele morrer.
                Texture2D tex = null;
                try
                {
                    // Atribuição ANTES dos setters, sem object
                    // initializer: initializer só atribui depois de
                    // TODOS os setters — um setter lançando deixaria
                    // tex null no catch e a textura já
                    // HideAndDontSave vazaria sem referência nenhuma.
                    // hideFlags primeiro: se outro setter falhar e o
                    // Destroy do catch também, o vazado ao menos não
                    // salva na cena nem aparece na hierarquia.
                    // Amostragem explícita inteira (sem depender de
                    // default): é o estado que TryReuseTexture
                    // reafirma no reuso. requested/minimum mipmap
                    // level e alphaIsTransparency ficam no default
                    // do construtor (não-pedido/sem mínimo/false) e
                    // o reuso os reafirma best-effort.
                    tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
                    tex.hideFlags = HideFlags.HideAndDontSave;
                    tex.name = name;
                    tex.wrapModeU = TextureWrapMode.Clamp;
                    tex.wrapModeV = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.anisoLevel = 1;
                    tex.mipMapBias = 0f;
                    tex.ignoreMipmapLimit = false;
                    tex.SetPixels(m_Pixels);
                    // Gera os mips e libera a cópia em CPU: ninguém lê os
                    // pixels depois, só o sprite desenha.
                    tex.Apply(true, true);
                    return tex;
                }
                catch
                {
                    // Sem textura HideAndDontSave órfã (sem referência
                    // nenhuma p/ destruí-la depois) se criar/marcar/
                    // subir falhar; o campo do chamador segue null e o
                    // próximo acesso tenta rasterizar de novo.
                    if (tex != null)
                        DestroyCached(tex);
                    throw;
                }
            }
        }
    }
}
