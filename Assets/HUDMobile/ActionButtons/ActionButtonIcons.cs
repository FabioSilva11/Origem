using UnityEngine;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>
    /// Ícones brancos dos botões de ação, gerados por código (sem assets externos).
    /// Pictogramas PREENCHIDOS no estilo da imagem de referência (não boneco de
    /// traço): membros grossos afilados (cápsulas com raio inicial/final), tronco
    /// como polígono arredondado, cabeça em disco, caixas arredondadas para as
    /// linhas de velocidade e os pés, e corte subtrativo para o sulco do projétil.
    /// Tudo por distância assinada (SDF) com anti-aliasing de ~1px.
    /// Coordenadas normalizadas 0..1, y para cima. Poses conferidas offline
    /// renderizando as mesmas primitivas e comparando com a referência:
    /// correr inclinado com linhas de velocidade, pular de braços em V com uma
    /// perna estendida e a outra dobrada, agachar de perfil com costas arqueadas
    /// (sem linha de chão) e projétil diagonal com sulco e explosão em zigue-zague.
    /// O botão de ação usa <see cref="FireOrFist"/>: armado = projétil
    /// (<see cref="Fire"/>), desarmado/punho = <see cref="Fist"/>.
    ///
    /// CACHE: cada sprite é gerado uma vez, guardado em campo estático
    /// (junto da sua textura, em campo próprio) e marcado HideAndDontSave
    /// (textura e sprite), então rebuild do HUD, troca de cena e
    /// UnloadUnusedAssets NÃO os destroem — rebuild é só cache hit, sem
    /// rasterizar nem alocar. As definições de forma são arrays estáticos
    /// readonly (agrupados em IconShape) criados uma vez e o buffer de
    /// pixels é reutilizado, logo
    /// nem um rebuild forçado (sprite/textura destruído à força) aloca
    /// arrays; só recria Texture2D/Sprite nativos — e destrói o
    /// sobrevivente do par, p/ não vazar textura órfã nem devolver sprite
    /// sem textura. O teste de cache usa == null (fake-null do Unity) nos
    /// DOIS campos, nunca ??=, que não enxerga objeto destruído, nem
    /// sprite.texture, cuja leitura pode alocar wrapper. <see cref="Prewarm"/>
    /// gera os cinco de uma vez (ex.: no Build do módulo) p/ a primeira
    /// troca punho↔arma não rasterizar no meio do jogo.
    /// </summary>
    public static class ActionButtonIcons
    {
        private const int Size = 256;

        // Buffer de rasterização reutilizado por todos os Build: nenhum
        // rebuild aloca Color[Size*Size] novo.
        private static readonly Color32[] s_Pixels = new Color32[Size * Size];

        // Sprite + textura em campos próprios: validar os dois sem ler
        // sprite.texture (wrapper) e poder destruir o sobrevivente se um
        // dos dois for destruído à força.
        private static Sprite s_Sprint;
        private static Texture2D s_SprintTexture;
        private static Sprite s_Jump;
        private static Texture2D s_JumpTexture;
        private static Sprite s_Crouch;
        private static Texture2D s_CrouchTexture;
        private static Sprite s_Fire;
        private static Texture2D s_FireTexture;
        private static Sprite s_Fist;
        private static Texture2D s_FistTexture;

        // Definições das formas criadas UMA vez (inicialização do tipo):
        // nenhum getter/rebuild aloca arrays de primitivas.

        private static readonly Capsule[] SprintCapsules =
            new[]
            {
                // braço da frente dobrado para a frente
                Cap(0.660f, 0.690f, 0.800f, 0.550f, 0.052f, 0.045f),
                Cap(0.800f, 0.550f, 0.920f, 0.650f, 0.045f, 0.037f),
                // braço de trás dobrado atrás do tronco
                Cap(0.580f, 0.690f, 0.300f, 0.580f, 0.044f, 0.038f),
                Cap(0.300f, 0.580f, 0.380f, 0.440f, 0.038f, 0.032f),
                // perna da frente dobrada
                Cap(0.520f, 0.460f, 0.720f, 0.340f, 0.063f, 0.052f),
                Cap(0.720f, 0.340f, 0.620f, 0.140f, 0.050f, 0.040f),
                Cap(0.620f, 0.140f, 0.740f, 0.100f, 0.039f, 0.031f),
                // perna de trás estendida (impulso)
                Cap(0.460f, 0.460f, 0.300f, 0.300f, 0.063f, 0.050f),
                Cap(0.300f, 0.300f, 0.150f, 0.130f, 0.048f, 0.038f),
                Cap(0.150f, 0.130f, 0.100f, 0.070f, 0.035f, 0.028f),
            };

        private static readonly Vector3[] SprintDiscs =
            new[] { new Vector3(0.690f, 0.855f, 0.098f) };

        private static readonly Polygon[] SprintPolygons =
            new[]
            {
                // tronco inclinado para a frente
                Poly(0.026f,
                    new Vector2(0.550f, 0.760f), new Vector2(0.700f, 0.680f),
                    new Vector2(0.620f, 0.520f), new Vector2(0.560f, 0.420f),
                    new Vector2(0.470f, 0.470f), new Vector2(0.500f, 0.620f)),
            };

        private static readonly BoxShape[] SprintBoxes =
            new[]
            {
                // linhas de velocidade (traços horizontais desencontrados)
                Box(0.195f, 0.760f, 0.055f, 0.011f, 0.005f),
                Box(0.140f, 0.680f, 0.080f, 0.011f, 0.005f),
                Box(0.195f, 0.600f, 0.065f, 0.011f, 0.005f),
                Box(0.125f, 0.520f, 0.075f, 0.011f, 0.005f),
                Box(0.180f, 0.440f, 0.060f, 0.011f, 0.005f),
            };

        private static readonly Capsule[] JumpCapsules =
            new[]
            {
                // braços retos levantados em V
                Cap(0.444f, 0.688f, 0.171f, 0.923f, 0.052f, 0.039f),
                Cap(0.556f, 0.688f, 0.829f, 0.923f, 0.052f, 0.039f),
                // perna esquerda estendida para baixo
                Cap(0.462f, 0.481f, 0.406f, 0.293f, 0.060f, 0.049f),
                Cap(0.406f, 0.293f, 0.368f, 0.124f, 0.045f, 0.036f),
                Cap(0.368f, 0.124f, 0.303f, 0.068f, 0.034f, 0.027f),
                // perna direita dobrada, canela quase horizontal
                Cap(0.538f, 0.481f, 0.650f, 0.331f, 0.060f, 0.049f),
                Cap(0.650f, 0.331f, 0.782f, 0.368f, 0.045f, 0.036f),
                Cap(0.782f, 0.368f, 0.838f, 0.303f, 0.034f, 0.027f),
            };

        private static readonly Vector3[] JumpDiscs =
            new[] { new Vector3(0.500f, 0.820f, 0.090f) };

        private static readonly Polygon[] JumpPolygons =
            new[]
            {
                // tronco afilando dos ombros para o quadril
                Poly(0.033f,
                    new Vector2(0.406f, 0.707f), new Vector2(0.594f, 0.707f),
                    new Vector2(0.556f, 0.472f), new Vector2(0.444f, 0.472f)),
            };

        private static readonly Capsule[] CrouchCapsules =
            new[]
            {
                // costas em arco convexo: ombro -> meio -> bumbum -> quadril baixo
                Cap(0.520f, 0.640f, 0.400f, 0.620f, 0.075f, 0.082f),
                Cap(0.400f, 0.620f, 0.335f, 0.475f, 0.082f, 0.082f),
                Cap(0.335f, 0.475f, 0.390f, 0.335f, 0.082f, 0.070f),
                // peito inclinado (sobra o vão triangular escuro
                // entre tronco, braço e coxa, como na referência)
                Cap(0.530f, 0.600f, 0.520f, 0.450f, 0.060f, 0.052f),
                // braço dobrado curto: ombro -> cotovelo -> mão sobre o joelho
                Cap(0.525f, 0.575f, 0.605f, 0.460f, 0.042f, 0.038f),
                Cap(0.605f, 0.460f, 0.760f, 0.460f, 0.038f, 0.035f),
                // perna da frente: coxa do quadril baixo SUBINDO ao
                // joelho dobrado, canela vertical (agachamento, não cadeira)
                Cap(0.390f, 0.335f, 0.650f, 0.380f, 0.060f, 0.052f),
                Cap(0.650f, 0.380f, 0.645f, 0.185f, 0.050f, 0.042f),
                // canela de trás vertical sob o quadril, paralela à da frente
                Cap(0.370f, 0.325f, 0.360f, 0.185f, 0.048f, 0.041f),
            };

        private static readonly Vector3[] CrouchDiscs =
            // cabeça baixa, maior, encostada no arco das costas
            new[] { new Vector3(0.615f, 0.735f, 0.092f) };

        private static readonly BoxShape[] CrouchBoxes =
            new[]
            {
                // pés planos lado a lado (sem linha de chão, como na referência)
                Box(0.695f, 0.140f, 0.075f, 0.028f, 0.014f),
                Box(0.380f, 0.140f, 0.072f, 0.028f, 0.014f),
            };

        private static readonly Capsule[] FireCapsules =
            new[]
            {
                // corpo cilíndrico do projétil, base arredondada
                Cap(0.400f, 0.640f, 0.620f, 0.420f, 0.108f, 0.108f),
                // explosão: polilinha em zigue-zague ao redor da base
                Cap(0.832f, 0.542f, 0.779f, 0.463f, 0.013f, 0.013f),
                Cap(0.779f, 0.463f, 0.865f, 0.420f, 0.013f, 0.013f),
                Cap(0.865f, 0.420f, 0.779f, 0.377f, 0.013f, 0.013f),
                Cap(0.779f, 0.377f, 0.832f, 0.297f, 0.013f, 0.013f),
                Cap(0.832f, 0.297f, 0.737f, 0.303f, 0.013f, 0.013f),
                Cap(0.737f, 0.303f, 0.743f, 0.208f, 0.013f, 0.013f),
                Cap(0.743f, 0.208f, 0.663f, 0.261f, 0.013f, 0.013f),
                Cap(0.663f, 0.261f, 0.620f, 0.175f, 0.013f, 0.013f),
                Cap(0.620f, 0.175f, 0.577f, 0.261f, 0.013f, 0.013f),
                Cap(0.577f, 0.261f, 0.498f, 0.208f, 0.013f, 0.013f),
            };

        private static readonly Polygon[] FirePolygons =
            new[]
            {
                // ponta em ogiva
                Poly(0.012f,
                    new Vector2(0.165f, 0.875f), new Vector2(0.345f, 0.825f),
                    new Vector2(0.465f, 0.705f), new Vector2(0.335f, 0.575f),
                    new Vector2(0.225f, 0.660f)),
            };

        private static readonly Capsule[] FireCuts =
            new[]
            {
                // sulco que separa a ponta do corpo
                Cap(0.450f, 0.760f, 0.280f, 0.590f, 0.009f, 0.009f),
            };

        // Punho: mesma silhueta larga do FistIcon do card de armas
        // (WeaponHud), mas em alfa cheio como os demais botões de ação
        // (no card o alfa é 0,55 p/ igualar o peso dos ícones de arma).
        // Meia-largura dos sulcos ≈8px na textura de 256.
        private const float FistGroove = 0.0155f;

        private static readonly Vector3[] FistDiscs =
            new[]
            {
                // nós dos dedos (médio mais alto, mindinho menor e mais baixo)
                new Vector3(0.205f, 0.765f, 0.128f),
                new Vector3(0.405f, 0.795f, 0.135f),
                new Vector3(0.600f, 0.785f, 0.132f),
                new Vector3(0.785f, 0.745f, 0.118f),
            };

        private static readonly BoxShape[] FistBoxes =
            new[]
            {
                // dorso da mão (retângulo arredondado largo)
                Box(0.500f, 0.440f, 0.275f, 0.185f, 0.150f),
            };

        private static readonly Capsule[] FistCuts =
            new[]
            {
                // separações entre os dedos, do topo até a dobra
                Cap(0.305f, 0.875f, 0.305f, 0.635f, FistGroove, FistGroove),
                Cap(0.502f, 0.900f, 0.502f, 0.625f, FistGroove, FistGroove),
                Cap(0.695f, 0.880f, 0.695f, 0.635f, FistGroove, FistGroove),
                // arco da dobra dos dedos
                Cap(0.115f, 0.625f, 0.308f, 0.576f, FistGroove, FistGroove),
                Cap(0.308f, 0.576f, 0.500f, 0.560f, FistGroove, FistGroove),
                Cap(0.500f, 0.560f, 0.693f, 0.576f, FistGroove, FistGroove),
                Cap(0.693f, 0.576f, 0.885f, 0.625f, FistGroove, FistGroove),
                // polegar atravessado na frente: sulcos das duas bordas
                // e da ponta arredondada (faixa cheia entre eles)
                Cap(-0.011f, 0.415f, 0.534f, 0.585f, FistGroove, FistGroove),
                Cap(0.051f, 0.215f, 0.596f, 0.385f, FistGroove, FistGroove),
                Cap(0.534f, 0.585f, 0.660f, 0.520f, FistGroove, FistGroove),
                Cap(0.660f, 0.520f, 0.596f, 0.385f, FistGroove, FistGroove),
                // afina a base/pulso dos dois lados (cápsula ~ponto = disco)
                Cap(-0.060f, 0.070f, -0.059f, 0.070f, 0.200f, 0.200f),
                Cap(1.060f, 0.070f, 1.059f, 0.070f, 0.200f, 0.200f),
            };

        // Forma completa de cada ícone, montada uma vez a partir dos arrays
        // acima (a ordem textual importa: estes inicializadores rodam depois
        // dos arrays). Argumentos nomeados: camada ausente é simplesmente
        // omitida, sem null posicional p/ trocar de lugar por engano.
        private static readonly IconShape SprintShape = new IconShape(
            "ActionButtonIcon_Sprint",
            capsules: SprintCapsules, discs: SprintDiscs,
            polygons: SprintPolygons, boxes: SprintBoxes);

        private static readonly IconShape JumpShape = new IconShape(
            "ActionButtonIcon_Jump",
            capsules: JumpCapsules, discs: JumpDiscs, polygons: JumpPolygons);

        private static readonly IconShape CrouchShape = new IconShape(
            "ActionButtonIcon_Crouch",
            capsules: CrouchCapsules, discs: CrouchDiscs, boxes: CrouchBoxes);

        private static readonly IconShape FireShape = new IconShape(
            "ActionButtonIcon_Fire",
            capsules: FireCapsules, polygons: FirePolygons, cuts: FireCuts);

        private static readonly IconShape FistShape = new IconShape(
            "ActionButtonIcon_Fist",
            discs: FistDiscs, boxes: FistBoxes, cuts: FistCuts);

        /// <summary>Pessoa correndo para a direita, tronco inclinado, com linhas de velocidade.</summary>
        public static Sprite Sprint => Ensure(ref s_Sprint, ref s_SprintTexture, SprintShape);

        /// <summary>Pessoa saltando de frente, braços levantados em V, uma perna estendida e a outra dobrada.</summary>
        public static Sprite Jump => Ensure(ref s_Jump, ref s_JumpTexture, JumpShape);

        /// <summary>
        /// Pessoa AGACHADA de verdade, de perfil (voltada para a direita),
        /// como na referência — polimento 2. A versão anterior lia como
        /// "curvado em pé": quadril alto (y≈0,38, na altura do joelho), tronco
        /// quase vertical e glifo pequeno (32×43px no disco de Ø90; referência
        /// ≈37×50px). Agora: quadril BAIXO (y=0,335, ABAIXO do joelho y=0,38),
        /// coxa subindo do quadril ao joelho dobrado, canelas verticais,
        /// tronco inclinado para a frente com costas em arco convexo sólido,
        /// cabeça baixa e maior, perto das costas. O braço é curto e dobrado
        /// (ombro → cotovelo em diagonal → antebraço horizontal curto, mão
        /// sobre o joelho): nada de braço longo reto, que lia como arma.
        /// Glifo ocupa 0,54×0,73 do sprite; com a fração 0,76 do módulo ele
        /// rende ~37×50px no botão, a fração da referência (0,56 do disco).
        /// Conferido em render offline (mesmas primitivas SDF) lado a lado
        /// com o recorte da referência e o da captura de integração 2.
        /// </summary>
        public static Sprite Crouch => Ensure(ref s_Crouch, ref s_CrouchTexture, CrouchShape);

        /// <summary>Projétil diagonal (ponta para cima-esquerda) com sulco e explosão em zigue-zague na base.</summary>
        public static Sprite Fire => Ensure(ref s_Fire, ref s_FireTexture, FireShape);

        /// <summary>
        /// Punho sólido de frente (dedos dobrados, polegar atravessado),
        /// p/ o botão de ação desarmado — soco, não tiro. Mesma silhueta
        /// do punho do card de armas, em branco de alfa cheio como os
        /// demais ícones de ação. Conferido em render offline das mesmas
        /// primitivas a 256/84/44px (84 ≈ glifo no botão de atirar).
        /// </summary>
        public static Sprite Fist => Ensure(ref s_Fist, ref s_FistTexture, FistShape);

        /// <summary>
        /// Ícone correto do botão de ação: armado = projétil
        /// (<see cref="Fire"/>), desarmado/punho = <see cref="Fist"/>.
        /// Depois da primeira geração de cada um (ou de
        /// <see cref="Prewarm"/>), trocar é só devolver o sprite
        /// cacheado — sem alocação nem rasterização.
        /// </summary>
        public static Sprite FireOrFist(bool armed) => armed ? Fire : Fist;

        /// <summary>
        /// Gera e cacheia os cinco ícones de uma vez. Chamar na montagem
        /// do HUD evita rasterizar (256×256 SDF) na primeira troca
        /// punho↔arma ou no primeiro uso de cada botão. Idempotente:
        /// com tudo cacheado, cada getter é cache hit — não aloca nem
        /// rasteriza nada, então pode ser chamado a cada rebuild.
        /// </summary>
        public static void Prewarm()
        {
            _ = Sprint;
            _ = Jump;
            _ = Crouch;
            _ = Fire;
            _ = Fist;
        }

        /// <summary>
        /// Cache hit (par sprite+textura vivo): devolve o sprite sem
        /// alocar nem rasterizar — é o caminho de todo rebuild do HUD e
        /// de <see cref="Prewarm"/> repetido. Miss (primeira vez, ou um
        /// dos dois destruído à força): destrói o sobrevivente do par
        /// (sem vazar textura órfã nem devolver sprite sem textura) e
        /// gera o par novo reutilizando formas e buffer estáticos.
        /// Só main thread, como todo Texture2D/Sprite.
        /// </summary>
        private static Sprite Ensure(ref Sprite sprite, ref Texture2D texture, IconShape shape)
        {
            if (sprite != null && texture != null)
                return sprite;
            if (sprite != null)
                DestroyCached(sprite);
            if (texture != null)
                DestroyCached(texture);
            // Zera antes de reconstruir: Destroy em jogo é diferido, então
            // sem isto os campos seguiriam apontando p/ objeto pendente de
            // destruição — e, se Build falhar, o próximo acesso (retry do
            // Prewarm/getter) tentaria destruir o mesmo objeto de novo em
            // vez de partir de um miss limpo.
            sprite = null;
            texture = null;
            sprite = Build(shape, out texture);
            return sprite;
        }

        /// <summary>Destroy diferido em jogo; imediato em edit mode, onde Destroy é erro.</summary>
        private static void DestroyCached(Object obj)
        {
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }

        // ------------------------------------------------------------------
        // Primitivas e rasterização por SDF
        // ------------------------------------------------------------------

        /// <summary>
        /// Forma completa de um ícone: nome + camadas de primitivas.
        /// Camada ausente = null (omitida no construtor via argumento
        /// nomeado) e é pulada na rasterização.
        /// </summary>
        private readonly struct IconShape
        {
            public readonly string Name;
            public readonly Capsule[] Capsules;
            public readonly Vector3[] Discs;
            public readonly Polygon[] Polygons;
            public readonly BoxShape[] Boxes;
            public readonly Capsule[] Cuts;

            public IconShape(string name, Capsule[] capsules = null, Vector3[] discs = null,
                Polygon[] polygons = null, BoxShape[] boxes = null, Capsule[] cuts = null)
            {
                Name = name;
                Capsules = capsules;
                Discs = discs;
                Polygons = polygons;
                Boxes = boxes;
                Cuts = cuts;
            }
        }

        /// <summary>Cápsula afilada: segmento grosso com raio em cada ponta.</summary>
        private struct Capsule
        {
            public Vector2 A;
            public Vector2 B;
            public float RadiusA;
            public float RadiusB;
        }

        /// <summary>Polígono preenchido, expandido pelo arredondamento.</summary>
        private struct Polygon
        {
            public Vector2[] Points;
            public float Rounding;
        }

        /// <summary>Caixa arredondada alinhada aos eixos (linhas de velocidade, pés).</summary>
        private struct BoxShape
        {
            public Vector2 Center;
            public Vector2 HalfSize;
            public float Rounding;
        }

        private static Capsule Cap(float ax, float ay, float bx, float by, float radiusA, float radiusB)
        {
            return new Capsule
            {
                A = new Vector2(ax, ay),
                B = new Vector2(bx, by),
                RadiusA = radiusA,
                RadiusB = radiusB,
            };
        }

        private static Polygon Poly(float rounding, params Vector2[] points)
        {
            return new Polygon { Points = points, Rounding = rounding };
        }

        private static BoxShape Box(float cx, float cy, float halfX, float halfY, float rounding)
        {
            return new BoxShape
            {
                Center = new Vector2(cx, cy),
                HalfSize = new Vector2(halfX, halfY),
                Rounding = rounding,
            };
        }

        /// <param name="shape">Nome e camadas do ícone (cápsulas, discos
        /// (centro.x, centro.y, raio), polígonos, caixas e cortes
        /// subtrativos; camada null é pulada).</param>
        /// <param name="texture">Textura gerada, p/ o chamador cachear junto do sprite.</param>
        private static Sprite Build(IconShape shape, out Texture2D texture)
        {
            Capsule[] capsules = shape.Capsules;
            Vector3[] discs = shape.Discs;
            Polygon[] polygons = shape.Polygons;
            BoxShape[] boxes = shape.Boxes;
            Capsule[] cuts = shape.Cuts;
            // HideAndDontSave nos dois: o cache estático sobrevive a
            // rebuild do HUD, troca de cena e UnloadUnusedAssets, então
            // rebuild nunca re-rasteriza. (Sem isso, um sprite só
            // referenciado pelo campo estático podia ser destruído e o
            // próximo acesso pagava a rasterização de novo.)
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = shape.Name,
                hideFlags = HideFlags.HideAndDontSave,
            };
            try
            {
                Color32[] px = s_Pixels;
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size);
                    float d = float.MaxValue;
                    if (capsules != null)
                        for (int i = 0; i < capsules.Length; i++)
                            d = Mathf.Min(d, CapsuleSdf(p, capsules[i]));
                    if (discs != null)
                        for (int i = 0; i < discs.Length; i++)
                            d = Mathf.Min(d, Vector2.Distance(p, new Vector2(discs[i].x, discs[i].y)) - discs[i].z);
                    if (polygons != null)
                        for (int i = 0; i < polygons.Length; i++)
                            d = Mathf.Min(d, PolygonSdf(p, polygons[i].Points) - polygons[i].Rounding);
                    if (boxes != null)
                        for (int i = 0; i < boxes.Length; i++)
                            d = Mathf.Min(d, BoxSdf(p, boxes[i]));
                    if (cuts != null)
                        for (int i = 0; i < cuts.Length; i++)
                            d = Mathf.Max(d, -CapsuleSdf(p, cuts[i]));

                    float alpha = Mathf.Clamp01(0.5f - d * Size); // AA de ~1px
                    px[y * Size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f + 0.5f));
                }
                tex.SetPixels32(px);
                // Sem mipmaps (textura criada sem mip chain) e libera a cópia
                // em CPU: ninguém lê os pixels depois, só o sprite desenha.
                tex.Apply(false, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = shape.Name;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                texture = tex;
                return sprite;
            }
            catch
            {
                // Sem textura órfã HideAndDontSave se rasterizar/criar falhar.
                DestroyCached(tex);
                throw;
            }
        }

        /// <summary>
        /// Distância à cápsula afilada (união de discos de raio interpolado ao
        /// longo do segmento): o nível zero é exatamente a silhueta do membro.
        /// </summary>
        private static float CapsuleSdf(Vector2 p, Capsule c)
        {
            Vector2 pa = p - c.A;
            Vector2 ba = c.B - c.A;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
            float radius = c.RadiusA + (c.RadiusB - c.RadiusA) * h;
            return (pa - ba * h).magnitude - radius;
        }

        private static float BoxSdf(Vector2 p, BoxShape b)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - b.Center.x), Mathf.Abs(p.y - b.Center.y)) - b.HalfSize;
            float outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(q.x, q.y), 0f);
            return outside + inside - b.Rounding;
        }

        /// <summary>Distância assinada a um polígono (negativa dentro).</summary>
        private static float PolygonSdf(Vector2 p, Vector2[] points)
        {
            float d = (p - points[0]).sqrMagnitude;
            float sign = 1f;
            int n = points.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 e = points[j] - points[i];
                Vector2 w = p - points[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude);
                d = Mathf.Min(d, b.sqrMagnitude);
                bool crosses = (p.y >= points[i].y) != (p.y >= points[j].y);
                if (crosses && p.x < e.x * w.y / e.y + points[i].x)
                    sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }
    }
}
