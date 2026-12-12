using System;
using System.Collections.Generic;
using UnityEngine;

namespace Origem.HudMobile.HealthInventory
{
    /// <summary>
    /// Ícones e sprites procedurais da Frente 6 (barra de vida + inventário rápido),
    /// desenhados por código com funções de distância (SDF) — sem assets externos,
    /// no estilo do brief: formas simples, cores chapadas, sem brilho/neon.
    /// Coordenadas dos ícones: x/y em 0..1, y para cima.
    ///
    /// Cache de vida útil do app: cada sprite é rasterizado uma única vez, na
    /// primeira leitura, e textura + sprite levam HideAndDontSave (que inclui
    /// DontUnloadUnusedAsset). Rebuild do HUD (Images destruídas, sprite
    /// momentaneamente só no campo estático), troca de cena e
    /// UnloadUnusedAssets não destroem o cache: rebuild nunca re-rasteriza
    /// nem aloca — a leitura em cache é só a checagem de nulo e o retorno.
    /// Custo fixo intencional: ~1,5 MB de textura na GPU, uma vez; a cópia
    /// de CPU é liberada após o upload (makeNoLongerReadable).
    ///
    /// O cache guarda o PAR (sprite + textura): validar só o sprite
    /// devolveria para sempre um sprite cuja textura foi destruída, e
    /// regenerar só o sprite vazaria a textura sobrevivente — ela é
    /// HideAndDontSave (UnloadUnusedAssets nunca a reclama) e nada mais a
    /// referenciaria. Par quebrado (fake-null em qualquer um dos dois):
    /// destrói o sobrevivente e regenera os dois (ver DestroyStale).
    /// </summary>
    public static class HealthInventoryIcons
    {
        // Um campo de textura por sprite: é a referência que permite
        // validar/destruir o par (sprite.texture seria chamada nativa a
        // cada leitura e, com o sprite destruído, nem é acessível).
        private static Sprite s_Heart;
        private static Texture2D s_HeartTexture;
        private static Sprite s_Medkit;
        private static Texture2D s_MedkitTexture;
        private static Sprite s_EnergyDrink;
        private static Texture2D s_EnergyDrinkTexture;
        private static Sprite s_Grenade;
        private static Texture2D s_GrenadeTexture;
        private static Sprite s_Rifle;
        private static Texture2D s_RifleTexture;
        private static Sprite s_Panel;
        private static Texture2D s_PanelTexture;
        private static Sprite s_BorderThin;
        private static Texture2D s_BorderThinTexture;
        private static Sprite s_BorderSelected;
        private static Texture2D s_BorderSelectedTexture;
        private static Sprite s_BarRoundedRect;
        private static Texture2D s_BarRoundedRectTexture;

        // Destruições de limpeza que lançaram (ex.: DestroyImmediate em
        // contexto proibido no editor): sem retenção, o objeto
        // HideAndDontSave viraria órfão inalcançável para sempre — quando
        // DestroyQuietly roda, os campos já foram limpos/trocados e
        // UnloadUnusedAssets nunca o reclama. Retido aqui, ele é
        // retentado no próximo miss (DestroyStale). A lista só
        // nasce/aloca nesse caminho de falha; o hit não a toca.
        private static List<UnityEngine.Object> s_PendingDestroys;
        private static bool s_RetryingPendingDestroys;

        // Cache preguiçoso por sprite: o != sobrecarregado do Unity
        // enxerga o "fake null" de um Object destruído (o ??=, que compara
        // referência de C#, não enxergaria) e só então regenera. O par só
        // é válido com sprite E textura vivos. Sem helper com
        // Func/delegate de propósito: rebuild do HUD lê a propriedade e
        // paga só as duas checagens de nulo + retorno, sem alocar e sem
        // tocar sprite.texture (chamada nativa por leitura).
        //
        // Fora do caminho quente, cada getter se protege de reentrada
        // (destruir/criar Object no editor pode rodar código que lê a
        // mesma propriedade): recheca o par depois de DestroyStale — sem
        // isto reconstruiria por cima do par que a reentrada instalou e
        // ele vazaria HideAndDontSave —, constrói em LOCAIS (o out direto
        // no campo escreveria a textura antes do sprite e a reentrada
        // durante o Build seria sobrescrita do mesmo jeito), se o Build
        // lançar mas a reentrada tiver instalado um par válido devolve
        // esse par em vez de propagar, e AdoptBuilt só instala o par
        // construído se os campos continuarem vazios. O while só repete
        // se o par adotado quebrar durante a limpeza do duplicado.
        /// <summary>Coração vermelho da barra de vida.</summary>
        public static Sprite Heart
        {
            get
            {
                while (true)
                {
                    if (s_Heart != null && s_HeartTexture != null) return s_Heart;
                    DestroyStale(ref s_Heart, ref s_HeartTexture);
                    if (s_Heart != null && s_HeartTexture != null) return s_Heart;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildHeart(out builtTexture); }
                    catch
                    {
                        if (s_Heart != null && s_HeartTexture != null) return s_Heart;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_Heart, ref s_HeartTexture, built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>Maleta branca com cruz vermelha (slot 1).</summary>
        public static Sprite Medkit
        {
            get
            {
                while (true)
                {
                    if (s_Medkit != null && s_MedkitTexture != null) return s_Medkit;
                    DestroyStale(ref s_Medkit, ref s_MedkitTexture);
                    if (s_Medkit != null && s_MedkitTexture != null) return s_Medkit;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildMedkit(out builtTexture); }
                    catch
                    {
                        if (s_Medkit != null && s_MedkitTexture != null) return s_Medkit;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_Medkit, ref s_MedkitTexture, built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>Lata azul de energético com raio (slot 2).</summary>
        public static Sprite EnergyDrink
        {
            get
            {
                while (true)
                {
                    if (s_EnergyDrink != null && s_EnergyDrinkTexture != null)
                        return s_EnergyDrink;
                    DestroyStale(ref s_EnergyDrink, ref s_EnergyDrinkTexture);
                    if (s_EnergyDrink != null && s_EnergyDrinkTexture != null)
                        return s_EnergyDrink;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildEnergyDrink(out builtTexture); }
                    catch
                    {
                        if (s_EnergyDrink != null && s_EnergyDrinkTexture != null)
                            return s_EnergyDrink;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_EnergyDrink, ref s_EnergyDrinkTexture,
                        built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>Granada verde-oliva com pino/argola (slot 3).</summary>
        public static Sprite Grenade
        {
            get
            {
                while (true)
                {
                    if (s_Grenade != null && s_GrenadeTexture != null) return s_Grenade;
                    DestroyStale(ref s_Grenade, ref s_GrenadeTexture);
                    if (s_Grenade != null && s_GrenadeTexture != null) return s_Grenade;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildGrenade(out builtTexture); }
                    catch
                    {
                        if (s_Grenade != null && s_GrenadeTexture != null) return s_Grenade;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_Grenade, ref s_GrenadeTexture, built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>Silhueta branca de rifle (slot 4, arma equipada).</summary>
        public static Sprite Rifle
        {
            get
            {
                while (true)
                {
                    if (s_Rifle != null && s_RifleTexture != null) return s_Rifle;
                    DestroyStale(ref s_Rifle, ref s_RifleTexture);
                    if (s_Rifle != null && s_RifleTexture != null) return s_Rifle;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildRifle(out builtTexture); }
                    catch
                    {
                        if (s_Rifle != null && s_RifleTexture != null) return s_Rifle;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_Rifle, ref s_RifleTexture, built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>
        /// Painel arredondado 9-slice (raio ~14px na referência, como na imagem),
        /// preenchimento branco tingível via Image.color
        /// (use HealthInventoryModule.PanelBackground, calibrado em Linear).
        /// </summary>
        public static Sprite Panel
        {
            get
            {
                while (true)
                {
                    if (s_Panel != null && s_PanelTexture != null) return s_Panel;
                    DestroyStale(ref s_Panel, ref s_PanelTexture);
                    if (s_Panel != null && s_PanelTexture != null) return s_Panel;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildPanel(out builtTexture); }
                    catch
                    {
                        if (s_Panel != null && s_PanelTexture != null) return s_Panel;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_Panel, ref s_PanelTexture, built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>
        /// Borda fina arredondada 9-slice, branca tingível (borda discreta dos
        /// painéis/slots). Traço ~1,8px no sprite: na referência a borda tem
        /// 1–2px e mede só ~(72,80,91); o traço anterior (0,020 ≈ 2,6px) com
        /// branco α0,28 media (145,145,148) na captura de integração 2.
        /// </summary>
        public static Sprite BorderThin
        {
            get
            {
                while (true)
                {
                    if (s_BorderThin != null && s_BorderThinTexture != null)
                        return s_BorderThin;
                    DestroyStale(ref s_BorderThin, ref s_BorderThinTexture);
                    if (s_BorderThin != null && s_BorderThinTexture != null)
                        return s_BorderThin;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildBorder(
                            "HealthInventoryBorderThin", 0.014f, out builtTexture); }
                    catch
                    {
                        if (s_BorderThin != null && s_BorderThinTexture != null)
                            return s_BorderThin;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_BorderThin, ref s_BorderThinTexture,
                        built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>
        /// Borda arredondada 9-slice um pouco mais grossa, branca tingível
        /// (slot selecionado, tingir de HudTheme.SelectedBorder). Na
        /// referência o traço amarelo tem ~3px; o anterior (0,032) media
        /// ~5px na captura 2.
        /// </summary>
        public static Sprite BorderSelected
        {
            get
            {
                while (true)
                {
                    if (s_BorderSelected != null && s_BorderSelectedTexture != null)
                        return s_BorderSelected;
                    DestroyStale(ref s_BorderSelected, ref s_BorderSelectedTexture);
                    if (s_BorderSelected != null && s_BorderSelectedTexture != null)
                        return s_BorderSelected;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildBorder(
                            "HealthInventoryBorderSelected", 0.024f,
                            out builtTexture); }
                    catch
                    {
                        if (s_BorderSelected != null && s_BorderSelectedTexture != null)
                            return s_BorderSelected;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_BorderSelected, ref s_BorderSelectedTexture,
                        built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>
        /// Retângulo arredondado branco tingível para a trilha/preenchimento da
        /// barra de vida (cantos ~4px na referência, pontas NÃO afiladas).
        /// </summary>
        public static Sprite BarRoundedRect
        {
            get
            {
                while (true)
                {
                    if (s_BarRoundedRect != null && s_BarRoundedRectTexture != null)
                        return s_BarRoundedRect;
                    DestroyStale(ref s_BarRoundedRect, ref s_BarRoundedRectTexture);
                    if (s_BarRoundedRect != null && s_BarRoundedRectTexture != null)
                        return s_BarRoundedRect;
                    Sprite built;
                    Texture2D builtTexture;
                    try { built = BuildBarRoundedRect(out builtTexture); }
                    catch
                    {
                        if (s_BarRoundedRect != null && s_BarRoundedRectTexture != null)
                            return s_BarRoundedRect;
                        throw;
                    }
                    Sprite adopted = AdoptBuilt(
                        ref s_BarRoundedRect, ref s_BarRoundedRectTexture,
                        built, builtTexture);
                    if (adopted != null) return adopted;
                }
            }
        }

        /// <summary>
        /// Par quebrado (um dos dois em fake-null, ex.: Destroy externo de
        /// um só ou saída do play mode sem domain reload): destrói o
        /// sobrevivente antes de regenerar — sem isto ele vazaria para
        /// sempre, pois HideAndDontSave inclui DontUnloadUnusedAsset e
        /// nada mais o referencia depois da troca dos campos; e, com a
        /// textura morta, o sprite sobrevivente é inutilizável (a textura
        /// de um Sprite é somente-leitura, não dá para reanexar outra).
        /// Os campos são anulados aqui, antes da geração: se Build*
        /// lançar, o cache fica (null, null) e a próxima leitura tenta de
        /// novo do zero, sem reapontar para o sobrevivente já destruído
        /// (Destroy em play é diferido) nem para um par cruzado. Fora do
        /// caminho quente: com o par vivo o getter nem chama isto.
        /// </summary>
        private static void DestroyStale(ref Sprite sprite, ref Texture2D texture)
        {
            // Captura e anula ANTES de destruir, sem tocar nos campos
            // depois: destruir pode reentrar no getter (DestroyImmediate
            // no editor) e uma leitura reentrante regeneraria o par e
            // trocaria os campos — destruir/anular via ref depois disso
            // mataria o par novo recém-entregue. Com os campos já
            // (null, null), a reentrada constrói um par válido, este
            // método só destrói os locais capturados e o getter recheca
            // os campos ao voltar em vez de reconstruir por cima.
            Sprite staleSprite = sprite;
            Texture2D staleTexture = texture;
            sprite = null;
            texture = null;
            // Retry dos pendentes ANTES de destruir o stale capturado: o
            // snapshot não inclui o stale (ainda não tentado, não é
            // retentado no mesmo passe) e uma reentrada durante o retry
            // só pode instalar um par novo nos campos já nulos — os
            // locais stale seguem sendo os únicos destruídos aqui, e o
            // getter/AdoptBuilt reavaliam os campos ao voltar.
            RetryPendingDestroys();
            DestroyPairQuietly(staleSprite, staleTexture);
        }

        /// <summary>
        /// Instala o par recém-construído nos campos, a menos que uma
        /// reentrada durante o Build já tenha instalado outro: nesse caso
        /// o construído é duplicado e é destruído (os campos já apontam
        /// para o par reentrante; sobrescrevê-lo o vazaria
        /// HideAndDontSave). Se a reentrada deixou um par quebrado (um
        /// vivo, um fake-null), destrói o sobrevivente e reavalia — a
        /// destruição pode reentrar de novo e instalar um par válido.
        /// Retorna null só se o par adotado quebrou durante a limpeza do
        /// duplicado; o getter então volta ao topo e reconstrói.
        /// </summary>
        private static Sprite AdoptBuilt(
            ref Sprite sprite, ref Texture2D texture,
            Sprite built, Texture2D builtTexture)
        {
            while (true)
            {
                if (sprite != null && texture != null)
                {
                    DestroyPairQuietly(built, builtTexture);
                    return sprite != null && texture != null ? sprite : null;
                }
                if (sprite == null && texture == null)
                {
                    // Ambos nulos ou fake-null: nenhum sobrevivente vivo
                    // para vazar ao sobrescrever.
                    sprite = built;
                    texture = builtTexture;
                    return built;
                }
                DestroyStale(ref sprite, ref texture);
            }
        }

        // Destruir na limpeza nunca lança para o chamador: os dois são
        // tentados mesmo se o primeiro falhar (ex.: DestroyImmediate em
        // contexto proibido no editor) — propagar não salvaria o
        // sobrevivente (os campos já foram limpos/trocados), só
        // derrubaria uma leitura que a próxima chamada satisfaria
        // reconstruindo (ou mascararia a exceção original do Build, no
        // uso em Finish/MakeTexture). Mas a falha também não é só
        // engolida: o objeto é retido em s_PendingDestroys e retentado
        // no próximo miss, senão vazaria HideAndDontSave para sempre.
        private static void DestroyPairQuietly(Sprite sprite, Texture2D texture)
        {
            DestroyQuietly(sprite);
            DestroyQuietly(texture);
        }

        private static void DestroyQuietly(UnityEngine.Object obj)
        {
            try
            {
                // Fake-null dentro do try: se até a comparação lançar, o
                // objeto é retido para retry em vez de propagar e
                // impedir a destruição do outro membro do par.
                if (obj == null) return;
                DestroyObject(obj);
            }
            catch { RetainPendingDestroy(obj); }
        }

        private static void RetainPendingDestroy(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return;
            try
            {
                if (s_PendingDestroys == null)
                    s_PendingDestroys = new List<UnityEngine.Object>();
                for (int i = 0; i < s_PendingDestroys.Count; i++)
                    if (ReferenceEquals(s_PendingDestroys[i], obj)) return;
                s_PendingDestroys.Add(obj);
            }
            catch
            {
                // OOM ao reter: órfão inevitável nesse extremo; não
                // mascarar a falha original nem derrubar a leitura.
            }
        }

        private static void RetryPendingDestroys()
        {
            // Guarda anti-reentrada: destruir pode reentrar num getter em
            // miss -> DestroyStale -> retry de novo; sem a guarda, um
            // destroy que lança + callback que lê um ícone recursaria
            // até estourar a pilha. O miss aninhado pula o retry (os
            // pendentes ficam para o próximo miss) e segue seu caminho.
            if (s_RetryingPendingDestroys) return;
            List<UnityEngine.Object> pending = s_PendingDestroys;
            if (pending == null || pending.Count == 0) return;
            // Snapshot e limpa antes de destruir: falhas novas durante o
            // retry vão para uma lista nova e não são retentadas no
            // mesmo passe; quem virou fake-null (morreu por fora ou por
            // Destroy diferido) é descartado por DestroyQuietly.
            s_PendingDestroys = null;
            s_RetryingPendingDestroys = true;
            try
            {
                for (int i = 0; i < pending.Count; i++)
                    DestroyQuietly(pending[i]);
            }
            finally { s_RetryingPendingDestroys = false; }
        }

        /// <summary>
        /// Destroy adiado em play (um Image do rebuild anterior pode ainda
        /// referenciar o sprite velho até ser reassinalado no mesmo
        /// rebuild) e DestroyImmediate fora de play, onde Destroy só loga
        /// erro e não destrói — mesma convenção de PlayerPanelIcons.
        /// </summary>
        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        // ------------------------------------------------------------------ ícones

        private static Sprite BuildHeart(out Texture2D texture)
        {
            texture = null;
            var c = new Canvas(192, 192);
            var red = new Color(0.90f, 0.16f, 0.18f, 1f);
            // Dois lóbulos + triângulo inferior = coração clássico.
            c.Fill((x, y) => Mathf.Min(
                Mathf.Min(Circle(x, y, 0.345f, 0.665f, 0.195f),
                          Circle(x, y, 0.655f, 0.665f, 0.195f)),
                Polygon(x, y, HeartTriangle)), red);
            return c.ToSprite("HealthInventoryHeart", mipmaps: true, out texture);
        }

        private static readonly Vector2[] HeartTriangle =
        {
            new Vector2(0.165f, 0.66f), new Vector2(0.835f, 0.66f), new Vector2(0.5f, 0.13f)
        };

        private static Sprite BuildMedkit(out Texture2D texture)
        {
            texture = null;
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
            return c.ToSprite("HealthInventoryMedkit", mipmaps: true, out texture);
        }

        private static Sprite BuildEnergyDrink(out Texture2D texture)
        {
            texture = null;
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
            return c.ToSprite("HealthInventoryEnergyDrink", mipmaps: true, out texture);
        }

        private static readonly Vector2[] BoltPolygon =
        {
            new Vector2(0.575f, 0.695f), new Vector2(0.405f, 0.445f),
            new Vector2(0.505f, 0.445f), new Vector2(0.435f, 0.235f),
            new Vector2(0.655f, 0.505f), new Vector2(0.540f, 0.505f)
        };

        private static Sprite BuildGrenade(out Texture2D texture)
        {
            texture = null;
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
            return c.ToSprite("HealthInventoryGrenade", mipmaps: true, out texture);
        }

        private static Sprite BuildRifle(out Texture2D texture)
        {
            texture = null;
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
            return c.ToSprite("HealthInventoryRifle", mipmaps: true, out texture);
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

        private static Sprite BuildPanel(out Texture2D texture)
        {
            texture = null;
            var c = new Canvas(128, 128);
            c.Fill((x, y) => RoundedRect(x, y, 0.5f, 0.5f, 0.495f, 0.495f, 0.11f), Color.white);
            return c.ToSlicedSprite("HealthInventoryPanel", 18, out texture);
        }

        private static Sprite BuildBorder(
            string name, float thickness, out Texture2D texture)
        {
            texture = null;
            var c = new Canvas(128, 128);
            c.Fill((x, y) => Stroke(RoundedRect(x, y, 0.5f, 0.5f, 0.485f, 0.485f, 0.11f), thickness),
                Color.white);
            return c.ToSlicedSprite(name, 18, out texture);
        }

        private static Sprite BuildBarRoundedRect(out Texture2D texture)
        {
            texture = null;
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
            return c.ToSprite("HealthInventoryBar", mipmaps: false, out texture);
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

            public Sprite ToSprite(string name, bool mipmaps, out Texture2D texture)
            {
                return Finish(name, mipmaps, borderPx: -1, out texture);
            }

            public Sprite ToSlicedSprite(
                string name, int borderPx, out Texture2D texture)
            {
                // Sem mipmaps: 9-slice exibido perto do tamanho do sprite e
                // com traço/cor calibrados em captura; mip misturaria o
                // interior transparente na borda fina e a desbotaria.
                return Finish(name, mipmaps: false, borderPx, out texture);
            }

            // Único ponto que entrega o par construído (em locais do
            // getter, que AdoptBuilt instala nos campos): sprite e textura
            // levam HideAndDontSave (inclui DontUnloadUnusedAsset) — os
            // dois precisam da marca, senão o sprite sobrevive apontando
            // para uma textura destruída, ou a textura órfã vaza. Falha
            // aqui (Sprite.Create nulo/lançando, setter) destrói o que já
            // nasceu: sem o catch, a textura HideAndDontSave vazava e cada
            // retry do getter vazava outra. texture só é atribuída no
            // sucesso; em falha segue null e nada é instalado.
            // Sem delegate de criação: ele alocaria DEPOIS de a textura
            // nascer (argumento avaliado após MakeTexture) e um OOM ali
            // vazaria a textura fora de qualquer try. borderPx < 0 =
            // sprite simples; >= 0 = 9-slice com essa borda.
            private Sprite Finish(string name, bool mipmaps, int borderPx,
                out Texture2D texture)
            {
                texture = null;
                Texture2D tex = null;
                Sprite sprite = null;
                try
                {
                    // Se MakeTexture lançar, ela já destruiu a própria
                    // textura e tex segue null (atribuição não completa):
                    // o catch não destrói de novo.
                    tex = MakeTexture(name, mipmaps);
                    sprite = borderPx < 0
                        ? Sprite.Create(tex, new Rect(0, 0, m_Width, m_Height),
                            new Vector2(0.5f, 0.5f), 100f)
                        : Sprite.Create(tex, new Rect(0, 0, m_Width, m_Height),
                            new Vector2(0.5f, 0.5f), 100f, 0,
                            SpriteMeshType.FullRect,
                            new Vector4(borderPx, borderPx, borderPx, borderPx));
                    if (sprite == null)
                        throw new InvalidOperationException(
                            "Sprite.Create retornou null para " + name);
                    // hideFlags antes de name: a marca que protege do
                    // UnloadUnusedAssets é a primeira coisa após nascer.
                    sprite.hideFlags = HideFlags.HideAndDontSave;
                    sprite.name = name;
                    texture = tex;
                    return sprite;
                }
                catch
                {
                    // Os dois são tentados e destruir na limpeza não
                    // mascara a falha original (DestroyPairQuietly) —
                    // sem isto a textura vazaria HideAndDontSave a cada
                    // retry. Os campos do cache seguem como estavam
                    // (o par é construído em locais), então a próxima
                    // leitura regenera do zero.
                    DestroyPairQuietly(sprite, tex);
                    throw;
                }
            }

            private Texture2D MakeTexture(string name, bool mipmaps)
            {
                DilateColors();
                // linear: false = sRGB, como antes (cores calibradas em Linear).
                // Mipmaps nos ícones: rasterizados a 192px e exibidos a
                // ~40–70px, sem mip a redução de 3–5× aliasa e os detalhes
                // finos (sulcos da granada, raio, tampa da maleta) somem/
                // cintilam; com mip eles viram média estável e legível.
                // Sem object initializer: se um setter/SetPixels/Apply
                // lançar, a referência local já existe e o catch destrói a
                // textura — com initializer ela só seria atribuída no fim
                // e vazaria HideAndDontSave a cada retry. Entre o
                // construtor e o hideFlags nada roda (mesma thread,
                // síncrono), então nenhum UnloadUnusedAssets pode
                // recolhê-la nesse intervalo.
                var tex = new Texture2D(m_Width, m_Height, TextureFormat.RGBA32,
                    mipmaps, false);
                try
                {
                    // hideFlags primeiro: marca de proteção antes de
                    // qualquer outro setter.
                    tex.hideFlags = HideFlags.HideAndDontSave;
                    tex.name = name;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = mipmaps
                        ? FilterMode.Trilinear : FilterMode.Bilinear;
                    tex.SetPixels(m_Pixels);
                    // makeNoLongerReadable: libera a cópia de CPU após o
                    // upload; ninguém relê esses pixels (textura privada e
                    // imutável).
                    tex.Apply(mipmaps, true);
                    return tex;
                }
                catch
                {
                    // Destruir aqui não pode mascarar a falha original
                    // (ex.: DestroyImmediate em contexto proibido no
                    // editor lançando por cima do erro de SetPixels/Apply).
                    DestroyQuietly(tex);
                    throw;
                }
            }

            /// <summary>
            /// Espalha o RGB dos pixels visíveis para os transparentes (alfa
            /// intacto). Sem isso o transparente é preto (0,0,0,0) e o
            /// bilinear/mipmap mistura preto na borda da forma: halo escuro
            /// em volta do ícone, pior quanto menor a exibição. Duas
            /// varreduras (ida/volta) propagam a cor vizinha mais próxima
            /// para a textura inteira. Roda só na geração única do cache.
            /// </summary>
            private void DilateColors()
            {
                var hasColor = new bool[m_Pixels.Length];
                for (int i = 0; i < m_Pixels.Length; i++)
                    hasColor[i] = m_Pixels[i].a > 0.004f;

                for (int y = 0; y < m_Height; y++)
                for (int x = 0; x < m_Width; x++)
                {
                    int i = y * m_Width + x;
                    if (hasColor[i]) continue;
                    if (x > 0 && hasColor[i - 1]) CopyRgb(i - 1, i, hasColor);
                    else if (y > 0 && hasColor[i - m_Width]) CopyRgb(i - m_Width, i, hasColor);
                }
                for (int y = m_Height - 1; y >= 0; y--)
                for (int x = m_Width - 1; x >= 0; x--)
                {
                    int i = y * m_Width + x;
                    if (hasColor[i]) continue;
                    if (x < m_Width - 1 && hasColor[i + 1]) CopyRgb(i + 1, i, hasColor);
                    else if (y < m_Height - 1 && hasColor[i + m_Width]) CopyRgb(i + m_Width, i, hasColor);
                }
            }

            private void CopyRgb(int from, int to, bool[] hasColor)
            {
                Color src = m_Pixels[from];
                m_Pixels[to] = new Color(src.r, src.g, src.b, m_Pixels[to].a);
                hasColor[to] = true;
            }
        }
    }
}
