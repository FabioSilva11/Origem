using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile
{
    /// <summary>
    /// Identidade visual compartilhada do HUD (brief do Fabio + imagem de referência):
    /// fundos escuros semitransparentes (25–40%), ícones brancos, bordas finas discretas,
    /// cantos levemente arredondados, sem neon/brilho. Sprites gerados por código (sem assets externos).
    /// Resolução de referência do Canvas: 1672×941 (a da imagem). Use âncoras em fração de tela.
    /// </summary>
    public static class HudTheme
    {
        public static readonly Color Panel = new Color(0.04f, 0.06f, 0.09f, 0.38f);
        public static readonly Color PanelSoft = new Color(0.04f, 0.06f, 0.09f, 0.28f);
        public static readonly Color Border = new Color(1f, 1f, 1f, 0.28f);
        public static readonly Color TextWhite = Color.white;
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.75f);
        public static readonly Color Red = new Color(0.92f, 0.25f, 0.25f, 1f);
        public static readonly Color Green = new Color(0.25f, 0.85f, 0.35f, 1f);
        public static readonly Color Yellow = new Color(0.95f, 0.80f, 0.25f, 1f);
        public static readonly Color SelectedBorder = new Color(0.98f, 0.78f, 0.15f, 1f);

        // Reutilizado em toda criação de elemento: sem isto, o `params`
        // de GameObject(name, typeof(RectTransform)) aloca um Type[1]
        // novo por elemento do HUD. O construtor só lê o array.
        private static readonly System.Type[] s_RectTransformOnly =
            { typeof(RectTransform) };

        // Buffer reutilizável da validação de AddDynamicCanvas (uma
        // varredura só, sem arrays por chamada). Capacidade folgada
        // p/ elemento grande das fases seguintes (fileira de armas,
        // slots) não fazer a lista crescer — crescer aloca array novo
        // e copia, no meio da criação do HUD. Limpo logo após a
        // coleta — nunca retém referências entre chamadas.
        private static readonly List<Component> s_ValidationBuffer =
            new List<Component>(512);

        private static Font s_Font;
        private static bool s_FontLookupDone;
        public static Font Font
        {
            get
            {
                if (s_Font != null) return s_Font;
                // Builtin ausente (strip): sem cache da falha, cada
                // AddText repetia o lookup nativo. Fonte destruída é
                // fake-null com referência não-nula: tenta de novo.
                if (s_FontLookupDone && ReferenceEquals(s_Font, null))
                    return null;
                s_FontLookupDone = true;
                s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return s_Font;
            }
        }

        private static Sprite s_RoundedPanel;
        /// <summary>Painel arredondado com borda fina (9-slice). Tingir via Image.color.</summary>
        public static Sprite RoundedPanel
        {
            get
            {
                if (s_RoundedPanel == null)
                    s_RoundedPanel = MakeRoundedSprite(128, 26, 2, Color.white, new Color(1, 1, 1, 0.55f));
                return s_RoundedPanel;
            }
        }

        private static Sprite s_Circle;
        public static Sprite Circle
        {
            get
            {
                if (s_Circle == null) s_Circle = MakeCircleSprite(128, Color.white, Color.clear, 0f);
                return s_Circle;
            }
        }

        private static Sprite s_RingButton;
        /// <summary>Botão circular semitransparente com contorno fino (tingir via Image.color).</summary>
        public static Sprite RingButton
        {
            get
            {
                if (s_RingButton == null)
                    s_RingButton = MakeCircleSprite(160, new Color(1, 1, 1, 0.85f), new Color(1, 1, 1, 0.9f), 3f);
                return s_RingButton;
            }
        }

        /// <summary>Cria um RectTransform filho com âncoras em fração de tela (0..1) e offsets em px de referência.</summary>
        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name ?? string.Empty, s_RectTransformOnly);
            // Um fetch só de transform (antes eram dois por elemento).
            var rt = (RectTransform)go.transform;
            // Pai destruído (fake-null) vira null de verdade: passar a
            // referência morta ao SetParent lançaria e abortaria a
            // criação do HUD inteiro por um elemento órfão.
            rt.SetParent(parent == null ? null : parent, false);
            rt.anchorMin = Finite(anchorMin);
            rt.anchorMax = Finite(anchorMax);
            rt.offsetMin = Finite(offsetMin);
            rt.offsetMax = Finite(offsetMax);
            return rt;
        }

        /// <summary>Retângulo ancorado num ponto, com tamanho fixo em px de referência (1672×941).</summary>
        public static RectTransform RectAt(Transform parent, string name,
            Vector2 anchor, Vector2 pivot, Vector2 size, Vector2 anchoredPos)
        {
            var go = new GameObject(name ?? string.Empty, s_RectTransformOnly);
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent == null ? null : parent, false);
            Vector2 finiteAnchor = Finite(anchor);
            rt.anchorMin = finiteAnchor;
            rt.anchorMax = finiteAnchor;
            rt.pivot = Finite(pivot);
            rt.sizeDelta = Finite(size);
            rt.anchoredPosition = Finite(anchoredPos);
            return rt;
        }

        // Componente não-finita (NaN/∞ vindo de layout salvo ou conta
        // de módulo) num RectTransform envenena o layout e o batch
        // do Canvas inteiro, não só o elemento. Satura só ela p/ 0
        // (tamanho não-finito vira elemento invisível, fail-closed);
        // valor finito passa intacto — âncora fora de 0..1 e tamanho
        // negativo continuam válidos. Struct, sem alocação. internal
        // p/ o espelho (HudDynamicCanvas) sanear RectTransform/
        // Transform descendente posto depois da instalação com a
        // MESMA regra, sem duplicar a lógica.
        internal static Vector2 Finite(Vector2 value) =>
            new Vector2(Finite(value.x), Finite(value.y));

        internal static float Finite(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        // Idem p/ cor: alpha NaN no shader é comportamento indefinido
        // (pode desenhar cheio sobre o menu) e hit-area raycast com
        // cor NaN bloqueia toque invisível. RGB: NaN/−∞ viram 0, +∞
        // vira 1, finito passa intacto (inclusive > 1, HDR). Alpha
        // satura em [0,1] (NaN vira 0, fail-closed): alpha finito
        // fora da faixa multiplicaria por fora do produto do grupo
        // — color.a=2 com o fade de menu/loading em 0,4 desenha a
        // 0,8 enquanto os irmãos estão a 0,4, e negativo é blending
        // indefinido. Struct, sem alocação. internal p/ o espelho
        // (HudDynamicCanvas) sanear cor posta depois da instalação
        // com a MESMA regra, sem duplicar a lógica.
        internal static Color SanitizeColor(Color color) => new Color(
            FiniteChannel(color.r), FiniteChannel(color.g),
            FiniteChannel(color.b),
            float.IsNaN(color.a) ? 0f : Mathf.Clamp01(color.a));

        private static float FiniteChannel(float value) =>
            float.IsNaN(value) || float.IsNegativeInfinity(value) ? 0f
            : float.IsPositiveInfinity(value) ? 1f
            : value;

        // Visual não-uGUI sem tipo referenciável aqui: Terrain,
        // VideoPlayer, VisualEffect (VFX), UIDocument (UI Toolkit),
        // Halo (tipo interno do CoreModule)
        // e Volume/PostProcessVolume (pós-processamento URP/legado,
        // que tinge a tela inteira por cima do menu) desenham fora
        // do batch do Canvas — o alpha do grupo interno não os
        // alcança e vazariam sobre menu/loading igual a um
        // Renderer — mas vivem em módulos/pacotes
        // (Terrain/Video/VFX/UIElements/RenderPipelines) que o
        // asmdef do HUD pode não referenciar; referenciar o tipo
        // quebraria a compilação do player. Comparar o nome
        // completo dispensa a referência e o desligamento é via
        // Behaviour (todos são Behaviour/MonoBehaviour). Só é
        // chamado p/ componente que caiu fora de todas as guardas
        // tipadas. internal p/ o espelho neutralizar o posto
        // depois da instalação com a MESMA lista, sem duplicar.
        // Cache por tipo: a varredura do espelho chama isto todo
        // LateUpdate/willRenderCanvases p/ componente fora das
        // guardas tipadas, e Type.FullName pode alocar a string a
        // cada chamada (IL2CPP) — com cache, estacionário é só o
        // lookup. Cresce no máximo um item por tipo encontrado.
        // Material de renderização que respeita a cor do vértice
        // (e portanto o alpha do grupo interno): o padrão do uGUI
        // ou cópia dele (stencil do Mask, ETC1 do Image, material
        // da fonte do Text) — shader UI/Default* conhecido e
        // _Color branco exato. _Color com alpha ≠ 1 multiplicaria
        // por fora do produto igual a color.a fora de [0,1], e
        // shader fora da lista pode ignorar a cor do vértice.
        // shader.name/color só são lidos fora do caminho comum
        // (material padrão). internal p/ validação e espelho
        // usarem a MESMA regra.
        internal static bool IsAllowedRenderingMaterial(
            Material material)
        {
            if (material == null) return false;
            // Sem atalho p/ o material padrão: ele é asset
            // compartilhado e um _Color mutado nele (alpha ≠ 1)
            // inflaria todo gráfico por fora do produto.
            Shader shader = material.shader;
            if (shader == null) return false;
            string shaderName = shader.name;
            if (shaderName != "UI/Default" &&
                shaderName != "UI/Default ETC1" &&
                shaderName != "UI/Default Font" &&
                shaderName != "GUI/Text Shader")
                return false;
            return material.color == Color.white;
        }

        // Gráfico com material custom de verdade: o getter de
        // Graphic.material NÃO devolve null quando nenhum foi
        // atribuído — cai p/ o material padrão do Canvas
        // (defaultGraphicMaterial), então `material != null`
        // marcaria TODO gráfico do HUD como custom e o
        // AddDynamicCanvas recusaria qualquer elemento. Custom é
        // o que difere do padrão; a exceção é o material ETC1 que
        // o getter do Image devolve p/ sprite com alpha split.
        // Só o material atribuído não bastava: sem material
        // atribuído o Text renderiza com o material da FONTE e um
        // Graphic custom pode trocar o materialForRendering sem
        // tocar no material — os dois desenhavam com shader/_Color
        // fora do contrato mesmo com graphic.material padrão.
        // Image/Text/RawImage exatos também têm esse caminho: o
        // getter de materialForRendering da base aplica TODOS os
        // IMaterialModifier do GameObject, então um modifier
        // customizado ao lado de um Image comum devolvia shader
        // que ignora a cor do vértice (alpha do grupo interno
        // junto) sem tocar no material atribuído. Conferir o
        // material devolvido NÃO fecha isso (TOCTOU): modifier
        // com estado devolve material do contrato na chamada da
        // conferência (validação/varredura em willRenderCanvases)
        // e shader que ignora o alpha na chamada seguinte, a do
        // rebuild (UpdateMaterial, depois da varredura e sem nova
        // conferência antes do batch) — ou envenena slot/pop do
        // CanvasRenderer como efeito colateral nessa chamada —
        // desenhando cheio sobre o menu com o produto em 0 todo
        // frame. Só o próprio gráfico (MaskableGraphic, stencil)
        // e o Mask exato são modifiers legítimos; havendo outro,
        // a PRESENÇA já é custom, sem invocar código dele: a
        // validação recusa e a varredura desabilita o gráfico
        // (material nulo não desliga modifier). Sem modifier
        // estranho, o gráfico exato não paga o getter na
        // varredura, como antes.
        // Buffer reutilizável da busca de modifiers (sem array por
        // gráfico varrido); limpo após cada uso. A guarda de
        // reentrada é só cinto de segurança do buffer: chamada
        // interna durante a busca conta como custom em vez de
        // tocar o buffer.
        // Os getters material/materialForRendering são virtuais e
        // o GetModifiedMaterial do gráfico custom/subclasse (o
        // próprio gráfico é o modifier dele) é código de fora: o
        // callback pode destruir o gráfico (ou o espelho/elemento
        // inteiro) no meio da conferência. Gráfico destruído aqui
        // conta como custom (fail-closed): quem chama revalida o
        // fake-null antes de tocar o gráfico de novo — sem isso a
        // varredura lançava MissingReferenceException no
        // graphic.material/color seguinte, abortava a passada
        // inteira (alpha nem era escrito, escape depois dele no
        // buffer não era neutralizado) e repetia todo frame.
        // Subclasse/custom tinha ainda o passe livre da mesma
        // referência: modifier que mutava o material atribuído
        // (ou o padrão compartilhado) no lugar — shader que ignora
        // a cor do vértice, _Color com alpha ≠ 1 — e devolvia a
        // mesma referência escapava, porque a conferência do
        // atribuído era de antes do getter. Snapshot de
        // shader/_Color (referência + struct, sem shader.name:
        // sem alocação na varredura) comparado depois fecha isso,
        // e rendering null conta como custom igual ao exato.
        private static readonly List<IMaterialModifier>
            s_MaterialModifierBuffer = new List<IMaterialModifier>(4);
        private static bool s_CheckingMaterialModifiers;

        internal static bool HasCustomMaterial(Graphic graphic)
        {
            Material material = graphic.material;
            // Callback do getter virtual destruiu o gráfico:
            // fail-closed sem tocar fake-null (ver acima).
            if (graphic == null) return true;
            // Snapshot p/ a mutação no lugar durante o getter de
            // materialForRendering (subclasse/custom, ver acima).
            Shader materialShader = null;
            Color materialColor = Color.white;
            if (material != null &&
                material != Graphic.defaultGraphicMaterial)
            {
                Shader shader = material.shader;
                materialShader = shader;
                materialColor = material.color;
                if (shader == null ||
                    shader.name != "UI/Default ETC1" ||
                    materialColor != Color.white)
                    return true;
            }
            else if (material != null)
            {
                materialShader = material.shader;
                materialColor = material.color;
                if (materialShader == null ||
                    materialShader.name != "UI/Default" ||
                    materialColor != Color.white)
                    // Shader/_Color mutado no material padrão
                    // compartilhado: shader que ignora a cor do
                    // vértice desenharia todo gráfico exato cheio
                    // sobre o menu, e só o _Color era conferido.
                    return true;
            }
            System.Type type = graphic.GetType();
            bool exactBuiltin = type == typeof(Image) ||
                type == typeof(RawImage) || type == typeof(Text);
            // Material atribuído (ETC1) vence o da fonte no Text:
            // fonte só entra no desenho sem material atribuído.
            // Fonte fora do contrato já é custom; fonte ok ainda
            // passa pela conferência de modifier abaixo.
            if (type == typeof(Text) &&
                (material == null ||
                 material == Graphic.defaultGraphicMaterial))
            {
                Font font = ((Text)graphic).font;
                Material fontMaterial =
                    font != null ? font.material : null;
                if (fontMaterial != null &&
                    !IsAllowedRenderingMaterial(fontMaterial))
                    return true;
            }
            // Modifier estranho: presença basta (TOCTOU, ver
            // acima) e o código dele nem é invocado aqui. Vale
            // p/ subclasse/custom também, não só p/ o exato: o
            // materialForRendering dela aplica a cadeia inteira.
            if (HasForeignMaterialModifier(graphic))
                return true;
            if (exactBuiltin)
                return false;
            Material rendering = graphic.materialForRendering;
            // Callback do próprio gráfico destruiu ele (ou o
            // espelho/elemento com ele): fail-closed, sem ler
            // material/rendering fake-null além da comparação.
            if (graphic == null) return true;
            if (rendering == null) return true;
            if (rendering != material)
                return !IsAllowedRenderingMaterial(rendering);
            // Mesma referência: só vale se o getter/modifier não
            // mutou shader/_Color no lugar depois do snapshot.
            // Comparação de referência/struct, sem shader.name —
            // subclasse/custom paga isto toda varredura.
            return material.shader != materialShader ||
                material.color != materialColor;
        }

        // IMaterialModifier no GameObject além do próprio gráfico
        // exato (MaskableGraphic: só o stencil dele) e do Mask
        // EXATO (subclasse pode sobrescrever o
        // GetModifiedMaterial virtual e devolver shader fora do
        // contrato com cara de Mask). Qualquer outro pode trocar
        // o materialForRendering sem tocar no material atribuído.
        private static bool HasForeignMaterialModifier(Graphic graphic)
        {
            if (s_CheckingMaterialModifiers) return true;
            s_CheckingMaterialModifiers = true;
            try
            {
                graphic.GetComponents(s_MaterialModifierBuffer);
                for (int i = 0;
                     i < s_MaterialModifierBuffer.Count; i++)
                {
                    IMaterialModifier modifier =
                        s_MaterialModifierBuffer[i];
                    if (modifier == null ||
                        ReferenceEquals(modifier, graphic))
                        continue;
                    if (modifier.GetType() != typeof(Mask))
                        return true;
                }
                return false;
            }
            finally
            {
                s_MaterialModifierBuffer.Clear();
                s_CheckingMaterialModifiers = false;
            }
        }

        // CanvasRenderer com material em qualquer slot (não só o
        // 0: mesh com submeshes desenha o slot 1 mesmo com o 0
        // nulo) e com material fora do contrato acima (SetMaterial
        // manual por fora do gráfico: o batch usa ele, não o
        // materialForRendering do gráfico, até um rebuild que
        // talvez nunca venha se o gráfico não sujar).
        internal static bool HasAnyCanvasRendererMaterial(
            CanvasRenderer canvasRenderer)
        {
            for (int i = 0; i < canvasRenderer.materialCount; i++)
                if (canvasRenderer.GetMaterial(i) != null)
                    return true;
            return false;
        }

        internal static bool HasDisallowedCanvasRendererMaterial(
            CanvasRenderer canvasRenderer)
        {
            for (int i = 0; i < canvasRenderer.materialCount; i++)
            {
                Material material = canvasRenderer.GetMaterial(i);
                if (material != null &&
                    !IsAllowedRenderingMaterial(material))
                    return true;
            }
            return false;
        }

        // Material de pop (unmask do Mask) legítimo: cópia stencil
        // do material do gráfico com _ColorMask=0 — ele só desfaz
        // o stencil, nunca pinta. Slot de pop fora disso (shader
        // custom que ignora a cor do vértice, ou cópia UI/Default
        // com _ColorMask cheio posta via SetPopMaterial) desenha a
        // mesh do Mask como quad visível por fora do alpha do
        // grupo interno, e nem a validação nem o sweep olhavam
        // popMaterialCount — só materialCount/hasPopInstruction,
        // e com Mask ligado o pop é "legítimo" e ficava. ID em
        // cache: HasProperty/GetFloat por string hasheiam a cada
        // varredura; só o gráfico do Mask tem slot de pop.
        private static readonly int s_ColorMaskPropertyId =
            Shader.PropertyToID("_ColorMask");

        internal static bool IsAllowedPopMaterial(Material material) =>
            IsAllowedRenderingMaterial(material) &&
            material.HasProperty(s_ColorMaskPropertyId) &&
            material.GetFloat(s_ColorMaskPropertyId) == 0f;

        internal static bool HasDisallowedCanvasRendererPopMaterial(
            CanvasRenderer canvasRenderer)
        {
            for (int i = 0; i < canvasRenderer.popMaterialCount; i++)
            {
                Material material = canvasRenderer.GetPopMaterial(i);
                if (material != null &&
                    !IsAllowedPopMaterial(material))
                    return true;
            }
            return false;
        }

        private static readonly Dictionary<System.Type, bool>
            s_NonUiVisualByNameCache =
                new Dictionary<System.Type, bool>();

        internal static bool IsNonUiVisualByName(Component component)
        {
            System.Type type = component.GetType();
            if (s_NonUiVisualByNameCache.TryGetValue(type, out bool cached))
                return cached;
            string fullName = type.FullName;
            bool result = fullName == "UnityEngine.Terrain" ||
                   fullName == "UnityEngine.Video.VideoPlayer" ||
                   fullName == "UnityEngine.VFX.VisualEffect" ||
                   fullName == "UnityEngine.UIElements.UIDocument" ||
                   fullName == "UnityEngine.Halo" ||
                   // Light2D ilumina a cena como a Light e o
                   // DecalProjector projeta na cena como o
                   // Projector, sem Renderer/Light tipado aqui.
                   fullName ==
                       "UnityEngine.Rendering.Universal.Light2D" ||
                   fullName ==
                       "UnityEngine.Rendering.Universal." +
                       "DecalProjector" ||
                   fullName ==
                       "UnityEngine.Rendering.HighDefinition." +
                       "DecalProjector" ||
                   fullName == "UnityEngine.Rendering.Volume" ||
                   fullName ==
                       "UnityEngine.Rendering.PostProcessing." +
                       "PostProcessVolume";
            s_NonUiVisualByNameCache[type] = result;
            return result;
        }

        public static Image AddImage(RectTransform rt, Sprite sprite, Color color, bool raycast = false)
        {
            if (rt == null) return null;
            // Idempotente e sem alocação extra: Graphic é
            // DisallowMultipleComponent — um segundo AddComponent<Image>
            // (rebuild, elemento reaproveitado) loga conflito e devolve
            // null, e o img.sprite seguinte viraria NRE abortando a
            // criação do HUD. Reusar o existente e reconfigurar tudo
            // que um Image novo traria por padrão (type/preserveAspect/
            // enabled incluídos, senão um Filled/Sliced antigo vazaria
            // para o elemento novo). Se o rt já tem OUTRO Graphic
            // (Text/RawImage), AddComponent devolve null: devolve null
            // em vez de lançar — quem chamou decide.
            if (!rt.TryGetComponent<Image>(out Image img))
                img = rt.gameObject.AddComponent<Image>();
            if (img == null) return null;
            img.enabled = true;
            img.sprite = sprite;
            img.color = SanitizeColor(color);
            img.raycastTarget = raycast;
            img.preserveAspect = false;
            // Estado velho de Image reusado que vazaria p/ o elemento
            // novo: material custom (tinta/alpha fora do contrato),
            // maskable=false (escapa do recorte do Mask — ex.: fora
            // do MapClip do minimapa) e defaults de fill/mesh/hit-test
            // que um caller ligando Filled depois herdaria sem saber.
            img.material = null;
            // Alpha/cor próprios do CanvasRenderer multiplicam por
            // fora da cor do gráfico (SetAlpha(2) fura o fade,
            // NaN é blending indefinido sobre o menu): volta ao
            // padrão de um Image novo, como o resto do estado.
            img.canvasRenderer.SetAlpha(1f);
            img.canvasRenderer.SetColor(Color.white);
            img.maskable = true;
            img.useSpriteMesh = false;
            img.pixelsPerUnitMultiplier = 1f;
            // Setter lança InvalidOperationException se a textura
            // do sprite não é legível (ícones gerados em runtime
            // com Apply(makeNoLongerReadable) — no player isso
            // derrubava a construção de Joystick/ActionButtons/
            // PlayerPanel/Minimapa inteiros). Default já é 0.
            if (sprite == null || sprite.texture == null
                || sprite.texture.isReadable)
                img.alphaHitTestMinimumThreshold = 0f;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = 0;
            img.fillAmount = 1f;
            img.fillClockwise = true;
            // Comparar com o campo, NÃO com a propriedade RoundedPanel:
            // a propriedade criaria o sprite (textura 128×128) mesmo
            // para imagem com outro sprite ou null. Se o sprite É o
            // RoundedPanel, o campo já existe e a igualdade vale.
            img.type = sprite != null && sprite == s_RoundedPanel
                ? Image.Type.Sliced
                : Image.Type.Simple;
            return img;
        }

        /// <summary>
        /// PERFORMANCE (sub-canvases dinâmicos; fase 1: minimapa) — põe um
        /// Canvas aninhado SÓ VISUAL no próprio elemento, isolando o batch
        /// dele do Canvas raiz do HUD. Sem isto, um gráfico que muda por
        /// frame (seta/contornos do minimapa andando/olhando; nas fases
        /// seguintes, knob do joystick e barras) suja o batch raiz inteiro
        /// (&gt;100 gráficos) e força Canvas.BuildBatch de tudo a cada frame
        /// de movimento/arrasto. Com o sub-canvas, só o batch pequeno do
        /// elemento é reconstruído; o resto do HUD nem percebe.
        ///
        /// Contrato (não afrouxar sem medir):
        /// - Só visual: NENHUM gráfico do elemento pode ter
        ///   raycastTarget=true, nenhum Selectable descendente e NÃO há
        ///   GraphicRaycaster aqui — quem recebe toque continua no Canvas
        ///   raiz (botões, joystick, área de câmera). Gráfico com
        ///   raycastTarget dentro de um sub-canvas sem raycaster próprio
        ///   nunca é atingido: seria toque morto silencioso.
        /// - overrideSorting=false: a ordem de desenho continua sendo a
        ///   da hierarquia (ordem de irmãos no raiz), sem sortingOrder
        ///   próprio — o elemento não pula para cima/baixo dos vizinhos
        ///   nem do overlay de personalização.
        /// - Sem CanvasScaler: a escala continua vindo do scaler do raiz
        ///   (1672×941); sub-canvas não reescala nada.
        /// - additionalShaderChannels copiado do Canvas raiz e
        ///   overridePixelPerfect desligado (herda o pixelPerfect do
        ///   raiz), para o desenho sair idêntico ao de antes (mesmos
        ///   canais de vértice, sem snap de pixel novo). Só
        ///   pixelPerfect=false não bastava: num Canvas pré-existente
        ///   com overridePixelPerfect=true ele continuaria vencendo o
        ///   raiz, e num Canvas novo o pixelPerfect é ignorado sem o
        ///   override — quem decide é o override.
        /// - Chamar DEPOIS de construir todos os filhos do elemento (as
        ///   guardas só enxergam quem já existe) e no elemento em si —
        ///   nunca num filho entre um Mask e os filhos dele (o stencil
        ///   do Mask precisa ficar no mesmo batch que os recortados;
        ///   no minimapa o Canvas vai no "Minimap", acima do MapClip).
        /// - Não muda âncoras/pivôs/tamanho/ordem de irmãos/nome: a
        ///   personalização (arrastar/escala/layout salvo por
        ///   id/caminho) não percebe o Canvas.
        /// - ALPHA — o ponto que quase vazou nos menus: o alpha de um
        ///   CanvasGroup ANCESTRAL não atravessa o Canvas aninhado.
        ///   Quem vale é o CanvasGroup no PRÓPRIO elemento. O grupo
        ///   raiz do bootstrap (alpha 0 nos menus, 1 em jogo) NÃO
        ///   esconde o elemento sozinho: sem espelho, moldura/fundo/
        ///   véu/"N" do minimapa ficariam desenhados sobre o menu (o
        ///   SetMapShown da view só desliga RawImage/contornos/seta).
        ///   Por isso o helper instala junto, no mesmo GameObject, um
        ///   CanvasGroup interno + <see cref="HudDynamicCanvas"/>: o
        ///   componente mantém group.alpha = opacidade do elemento
        ///   (ElementAlpha, delegada pela personalização) × produto
        ///   dos alphas de TODOS os CanvasGroups ancestrais (raiz e
        ///   intermediários, respeitando ignoreParentGroups), aplicado
        ///   já na instalação (sem piscar no primeiro frame), a cada
        ///   LateUpdate, em Application.onBeforeRender (antes de
        ///   qualquer câmera: escape Renderer/Camera/Light posto
        ///   depois do LateUpdate do espelho renderizava um frame
        ///   cheio) e de novo em Canvas.willRenderCanvases (alpha
        ///   ancestral escrito DEPOIS do LateUpdate — evento de menu,
        ///   corrotina, fade de loading — vazaria um frame com o
        ///   produto velho), escrevendo só na transição. Elemento SEM
        ///   sub-canvas não entra nisso: ele já herda o alpha ancestral
        ///   e multiplicar de novo daria alpha ao quadrado.
        /// Guardas — TODAS validadas ANTES de qualquer mutação; qualquer
        /// uma recusa com LogError, devolve null e não toca em nada
        /// (nada é destruído nem reconfigurado silenciosamente):
        /// - sem Canvas ancestral: o elemento é/seria um Canvas raiz
        ///   (reconfigurá-lo mudaria sorting/escala do HUD inteiro) ou
        ///   ainda não está na hierarquia do HUD;
        /// - mais de um Canvas ancestral (Canvas intermediário entre o
        ///   raiz e o elemento): o produto de alpha/ordem passaria a
        ///   depender de um batch que este helper não controla;
        /// - Canvas já presente no elemento com overrideSorting (ex.:
        ///   camada do painel de personalização): não é um sub-canvas
        ///   dinâmico e a ordem de desenho dele não pode ser achatada;
        /// - CanvasScaler/raycaster (Graphic/Physics/Physics2D) ou
        ///   EventSystem/input module no elemento OU em qualquer
        ///   descendente: scaler quebraria a escala do raiz, raycaster
        ///   roubaria toque dele — quem os pôs decide, não se destrói;
        /// - Canvas descendente: escaparia do grupo interno igual ao
        ///   vazamento que este helper corrige;
        /// - gráfico com raycastTarget=true ou Selectable descendente:
        ///   o elemento não é só visual;
        /// - Renderer (Mesh/Sprite/Particle/Line/Trail…), Camera,
        ///   Light, LensFlare, Projector, LODGroup, ReflectionProbe,
        ///   Skybox, Halo, FlareLayer, LightProbeProxyVolume,
        ///   Terrain, VideoPlayer, VisualEffect, UIDocument,
        ///   Light2D, DecalProjector ou
        ///   Volume/PostProcessVolume no elemento/descendente: não
        ///   são uGUI, o alpha do CanvasGroup não os alcança e
        ///   desenhariam (a Light via flare/iluminação da cena, o
        ///   LODGroup religando um Renderer no culling, depois da
        ///   varredura do espelho, o Volume tingindo a tela inteira)
        ///   sobre menu/loading com o produto interno em 0;
        /// - gráfico com material custom (atribuído, da fonte do
        ///   Text, de materialForRendering custom, presença de
        ///   IMaterialModifier estranho — mesmo devolvendo
        ///   material do contrato na conferência, no rebuild ele
        ///   pode devolver outro — ou shader/_Color mutado no
        ///   padrão/ETC1),
        ///   CanvasRenderer sem Graphic irmão
        ///   ligado mas com mesh/material ou slot de material/de
        ///   pop (unmask com _ColorMask≠0 ou shader fora do
        ///   contrato) posto direto no CanvasRenderer: shader que
        ///   ignora a cor do vértice ignora junto o alpha do grupo
        ///   interno e desenha cheio sobre o menu com o produto em
        ///   0 — o contrato do HUD é material nulo (AddImage/AddText
        ///   já o limpam na criação);
        /// - Mask/RectMask2D em ancestral: o recorte (stencil/clip)
        ///   vive no batch do Canvas pai e não recortaria os gráficos
        ///   deste sub-canvas — o elemento vazaria para fora da área
        ///   recortada. Mask DESCENDENTE (MapClip do minimapa) é o
        ///   caso normal e continua valendo;
        /// - CanvasGroup pré-existente no elemento com
        ///   ignoreParentGroups: ele declara escapar dos ancestrais,
        ///   o oposto do espelho — quem o pôs decide;
        /// - CanvasGroup DESCENDENTE (inclusive inativo) com
        ///   ignoreParentGroups: ele ignoraria também o grupo
        ///   interno do elemento e vazaria nos menus igual ao
        ///   vazamento que o espelho corrige. Descendente sem
        ///   ignoreParentGroups multiplica normalmente dentro do
        ///   sub-canvas e continua valendo;
        /// - mais de um CanvasGroup no próprio elemento ou mais de um
        ///   HudDynamicCanvas: qual grupo é o interno (e qual
        ///   ElementAlpha manda) ficaria ambíguo — a personalização
        ///   pega o primeiro grupo, o espelho escreveria num deles e
        ///   o outro multiplicaria por fora do produto.
        /// Na instalação o grupo interno e o espelho nascem/são
        /// religados (enabled=true, ignoreParentGroups=false): grupo
        /// desabilitado tem o alpha IGNORADO pelo uGUI e espelho
        /// desabilitado não roda LateUpdate — os dois vazariam o
        /// elemento sobre o menu com alpha cheio.
        /// Idempotente: se o elemento já tiver o Canvas dinâmico +
        /// HudDynamicCanvas, revalida, reconfigura o existente e
        /// preserva o ElementAlpha vigente (nunca o produto já aplicado
        /// no grupo, que multiplicaria de novo). Escape posto DEPOIS
        /// da instalação (Canvas/raycaster/scaler/Selectable/
        /// Renderer/Camera/Light/LensFlare/Projector/LODGroup/
        /// ReflectionProbe/Skybox/Halo/FlareLayer/
        /// LightProbeProxyVolume/Terrain/VideoPlayer/VisualEffect/
        /// UIDocument/Volume descendente, grupo com
        /// ignoreParentGroups ou alpha NaN/fora de [0,1], gráfico
        /// com raycastTarget/maskable=false/isMaskingGraphic sem
        /// Mask irmã ligada/material custom ou cor
        /// NaN/alpha fora de [0,1], CanvasRenderer sem Graphic com
        /// material, scaleFactor NaN/∞ do Canvas próprio,
        /// CanvasRenderer com alpha/cor NaN ou alpha fora de [0,1],
        /// RectTransform/Transform com NaN/∞ (âncora/pivô/tamanho/
        /// posição inclusive o z/escala/rotação), Shadow/Image/
        /// RawImage/Text/RectMask2D/layout com NaN/∞ (effectColor/
        /// effectDistance/fillAmount/pixelsPerUnitMultiplier/
        /// uvRect/lineSpacing/padding/min-preferred-flexible/
        /// aspectRatio/spacing/cellSize), overrideSorting religado,
        /// Canvas ancestral desabilitado/ausente/intermediário,
        /// recorte ou transform/scaler ancestral NaN) é
        /// neutralizado/zerado pelo espelho a cada LateUpdate, em
        /// onBeforeRender e em willRenderCanvases — inclusive com o
        /// espelho desabilitado, cujos ganchos só caem na destruição
        /// dele.
        /// Ver HudDynamicCanvas.
        /// </summary>
        public static Canvas AddDynamicCanvas(RectTransform element)
        {
            if (element == null) return null;

            // ---- Validação (antes de mutar qualquer coisa) ----
            // Ancestrais: exatamente um Canvas (o raiz), sem recorte.
            // Busca a partir do pai também cobre o caso idempotente
            // (Canvas já presente no elemento não conta como ancestral).
            Canvas rootCanvas = null;
            for (Transform ancestor = element.parent; ancestor != null;
                 ancestor = ancestor.parent)
            {
                // TryGetComponent: sem alocação e sem o custo da
                // comparação fake-null de GetComponent devolvendo
                // null em cada nível sem o componente.
                if (ancestor.TryGetComponent<Mask>(out _) ||
                    ancestor.TryGetComponent<RectMask2D>(out _))
                    return Refuse(element, "Mask/RectMask2D no ancestral '" +
                        ancestor.name + "' (o recorte não atravessa o " +
                        "sub-canvas e o elemento vazaria para fora da área " +
                        "recortada). Ponha o Canvas no elemento recortador " +
                        "ou acima dele");
                if (!ancestor.TryGetComponent<Canvas>(
                        out Canvas ancestorCanvas))
                    continue;
                if (rootCanvas != null)
                    return Refuse(element, "Canvas intermediário '" +
                        ancestorCanvas.name + "' entre o raiz e o elemento " +
                        "(sub-canvas dinâmico só aninha direto sob o Canvas " +
                        "raiz do HUD)");
                rootCanvas = ancestorCanvas;
            }
            if (rootCanvas == null)
                return Refuse(element, "sem Canvas ancestral (elemento " +
                    "é/seria Canvas raiz ou ainda não está na hierarquia " +
                    "do HUD; sub-canvas dinâmico só existe aninhado)");

            element.TryGetComponent<Canvas>(out Canvas canvas);
            if (canvas != null && canvas.overrideSorting)
                return Refuse(element, "Canvas existente com " +
                    "overrideSorting (não é sub-canvas dinâmico; a ordem " +
                    "de desenho dele não será achatada)");

            // Só visual, no elemento e em todos os descendentes
            // (inclusive inativos: um filho desligado hoje pode ligar
            // amanhã já dentro do sub-canvas). UMA varredura com buffer
            // reutilizável coleta todos os infratores (antes eram 6
            // buscas, 3 delas alocando array); as recusas abaixo saem
            // na MESMA ordem de prioridade de antes, e o buffer é
            // limpo antes de qualquer LogError/mutação, para nunca
            // reter referências nem vazar para uma chamada reentrante.
            // Um fetch só: a varredura e a mutação comparam/adicionam
            // neste GameObject várias vezes.
            GameObject elementGo = element.gameObject;
            bool hasScalerOrRaycaster = false;
            Canvas descendantCanvas = null;
            Graphic raycastGraphic = null;
            Graphic materialGraphic = null;
            Component bareCanvasRenderer = null;
            Component rendererMaterialEscape = null;
            Selectable selectable = null;
            Component nonUiVisual = null;
            CanvasGroup group = null;
            int ownGroupCount = 0;
            HudDynamicCanvas dynamic = null;
            int ownDynamicCount = 0;
            CanvasGroup descendantIgnoreGroup = null;
            try
            {
                element.GetComponentsInChildren<Component>(
                    true, s_ValidationBuffer);
                for (int i = 0; i < s_ValidationBuffer.Count; i++)
                {
                    Component component = s_ValidationBuffer[i];
                    if (component == null) continue;
                    // O mais numeroso da subárvore e irrelevante p/
                    // as guardas: sai antes da cadeia de tipos.
                    if (component is Transform)
                        continue;
                    if (component is CanvasRenderer canvasRenderer)
                    {
                        // CanvasRenderer sem Graphic irmão (ou com
                        // Graphic DESABILITADO, que não reconstrói
                        // nem limpa nada) mas com mesh/material
                        // desenha mesh própria no batch por fora do
                        // contrato de cor/alpha do gráfico: shader
                        // que ignora a cor do vértice ignora o alpha
                        // do grupo interno igual a um material
                        // custom. Qualquer slot conta, não só o 0.
                        // Com Graphic ligado, o material do renderer
                        // tem de ser o do contrato (padrão/stencil/
                        // ETC1/fonte): SetMaterial manual fica no
                        // batch até um rebuild que talvez nunca
                        // venha se o gráfico não sujar.
                        bool hasGraphic =
                            component.TryGetComponent<Graphic>(
                                out Graphic siblingGraphic);
                        if (!hasGraphic || !siblingGraphic.enabled)
                        {
                            if (bareCanvasRenderer == null &&
                                (canvasRenderer.GetMesh() != null ||
                                 HasAnyCanvasRendererMaterial(
                                     canvasRenderer)))
                                bareCanvasRenderer = component;
                        }
                        else if (rendererMaterialEscape == null &&
                                 (HasDisallowedCanvasRendererMaterial(
                                      canvasRenderer) ||
                                  HasDisallowedCanvasRendererPopMaterial(
                                      canvasRenderer)))
                            rendererMaterialEscape = component;
                        continue;
                    }
                    // BaseRaycaster cobre Graphic/Physics/
                    // Physics2D: raycaster físico descendente
                    // roubaria toque da cena atrás do menu igual
                    // ao GraphicRaycaster.
                    if (component is CanvasScaler ||
                        component is BaseRaycaster)
                        hasScalerOrRaycaster = true;
                    else if (component is Canvas nestedCanvas)
                    {
                        // gameObject só é buscado onde a guarda precisa
                        // distinguir próprio × descendente (Canvas e
                        // CanvasGroup); antes era um fetch nativo por
                        // componente da subárvore, inclusive gráficos.
                        if (descendantCanvas == null &&
                            component.gameObject != elementGo)
                            descendantCanvas = nestedCanvas;
                    }
                    else if (component is Graphic graphic)
                    {
                        if (graphic.raycastTarget && raycastGraphic == null)
                            raycastGraphic = graphic;
                        // Material custom: shader que ignora a cor do
                        // vértice ignora o alpha do grupo interno e
                        // desenha cheio sobre o menu (ver a guarda
                        // no resumo do método).
                        if (HasCustomMaterial(graphic) &&
                            materialGraphic == null)
                            materialGraphic = graphic;
                    }
                    else if (component is Selectable foundSelectable)
                    {
                        if (selectable == null)
                            selectable = foundSelectable;
                    }
                    else if (component is Renderer ||
                             component is Camera ||
                             component is Light ||
                             component is LensFlare ||
                             component is Projector ||
                             component is LODGroup ||
                             component is ReflectionProbe ||
                             component is Skybox ||
                             component is FlareLayer ||
                             component is LightProbeProxyVolume)
                    {
                        // CanvasRenderer NÃO é Renderer: gráfico uGUI
                        // normal não cai aqui. LensFlare/Projector/
                        // Skybox/Halo/FlareLayer desenham sem
                        // Renderer próprio, LODGroup religa Renderer
                        // no culling (depois da varredura do espelho)
                        // e ReflectionProbe/LightProbeProxyVolume
                        // afetam a iluminação da cena como a Light.
                        if (nonUiVisual == null)
                            nonUiVisual = component;
                    }
                    else if (component is CanvasGroup foundGroup)
                    {
                        if (component.gameObject == elementGo)
                        {
                            ownGroupCount++;
                            if (group == null) group = foundGroup;
                        }
                        else if (foundGroup.ignoreParentGroups &&
                                 descendantIgnoreGroup == null)
                            descendantIgnoreGroup = foundGroup;
                    }
                    else if (component is HudDynamicCanvas foundDynamic)
                    {
                        // Só o do próprio elemento é o espelho; um
                        // descendente sem Canvas descendente (recusado
                        // acima) é inofensivo e não entra na conta.
                        if (component.gameObject == elementGo)
                        {
                            ownDynamicCount++;
                            if (dynamic == null) dynamic = foundDynamic;
                        }
                    }
                    else if (component is EventSystem ||
                             component is BaseInputModule)
                    {
                        // EventSystem/input module descendente
                        // viraria o sistema de toque vigente e
                        // roubaria a entrada atrás do menu, igual
                        // a um raycaster próprio.
                        if (nonUiVisual == null)
                            nonUiVisual = component;
                    }
                    else if (nonUiVisual == null &&
                             IsNonUiVisualByName(component))
                    {
                        // Terrain/VideoPlayer/VisualEffect/UIDocument/
                        // Light2D/DecalProjector/Volume: visual fora
                        // do batch, sem referência de módulo aqui
                        // (ver IsNonUiVisualByName).
                        nonUiVisual = component;
                    }
                }
            }
            finally
            {
                s_ValidationBuffer.Clear();
            }

            // A validação executa código de fora: o getter de
            // materialForRendering (HasCustomMaterial, gráfico
            // custom/subclasse) roda o GetModifiedMaterial do
            // próprio gráfico, e esse callback pode destruir o
            // elemento ou o Canvas raiz no meio da varredura. Sem
            // esta guarda, a recusa seguinte lia element.name de
            // um fake-null (ou a mutação lia
            // rootCanvas.additionalShaderChannels) e
            // lançava MissingReferenceException abortando a
            // criação do HUD — com o Canvas pré-existente ligado e
            // sem espelho, ainda por cima desenhando sem gate.
            // Elemento destruído: nada a instalar nem a recusar.
            // Raiz destruído: desliga o Canvas próprio (ele viraria
            // raiz órfão) e recusa sem tocar em nada mais.
            if (element == null) return null;
            if (rootCanvas == null)
            {
                if (element.TryGetComponent<Canvas>(
                        out Canvas orphanCanvas) &&
                    orphanCanvas.enabled)
                    orphanCanvas.enabled = false;
                return Refuse(element, "Canvas raiz destruído " +
                    "durante a validação (callback de material " +
                    "do gráfico); sub-canvas dinâmico só " +
                    "existe aninhado sob o Canvas raiz do HUD");
            }
            if (hasScalerOrRaycaster)
                return Refuse(element, "CanvasScaler/raycaster " +
                    "(Graphic/Physics/Physics2D) no elemento ou em " +
                    "descendente (a escala e o toque são do Canvas " +
                    "raiz). Nada foi removido; retire o componente " +
                    "ou não use AddDynamicCanvas neste elemento");
            if (descendantCanvas != null)
                return Refuse(element, "Canvas descendente '" +
                    descendantCanvas.name + "' (ele escaparia do grupo " +
                    "interno de alpha igual ao vazamento nos menus)");
            if (raycastGraphic != null)
                return Refuse(element, "gráfico '" + raycastGraphic.name +
                    "' com raycastTarget=true dentro de sub-canvas só " +
                    "visual — ele nunca receberia toque. Corrija para " +
                    "false ou não use AddDynamicCanvas neste elemento");
            if (selectable != null)
                return Refuse(element, "Selectable descendente '" +
                    selectable.name + "' (elemento interativo não é só " +
                    "visual; o toque fica no Canvas raiz)");
            if (nonUiVisual != null)
                return Refuse(element, "Renderer/Camera/Light/" +
                    "LensFlare/Projector/LODGroup/ReflectionProbe/" +
                    "Skybox/Halo/FlareLayer/LightProbeProxyVolume/" +
                    "Terrain/VideoPlayer/VisualEffect/UIDocument/" +
                    "Light2D/DecalProjector/Volume/EventSystem/" +
                    "input module '" +
                    nonUiVisual.name + "' no elemento ou em descendente " +
                    "(não é uGUI: o alpha do grupo interno não o alcança " +
                    "e ele desenharia — a Light via flare/iluminação, o " +
                    "LODGroup religando um Renderer no culling, o " +
                    "Volume tingindo a tela inteira — sobre " +
                    "menu/loading com o produto em 0). Nada foi " +
                    "removido; retire-o ou não use AddDynamicCanvas " +
                    "neste elemento");
            if (materialGraphic != null)
                return Refuse(element, "gráfico '" +
                    materialGraphic.name + "' com material custom " +
                    "(shader que ignora a cor do vértice ignora o " +
                    "alpha do grupo interno e desenharia cheio sobre " +
                    "o menu com o produto em 0). Nada foi removido; " +
                    "zere o material ou não use AddDynamicCanvas " +
                    "neste elemento");
            if (bareCanvasRenderer != null)
                return Refuse(element, "CanvasRenderer '" +
                    bareCanvasRenderer.name + "' sem Graphic irmão " +
                    "ligado mas com mesh/material (mesh própria " +
                    "desenhando por fora do contrato de cor/alpha " +
                    "do gráfico, igual a um material custom). Nada " +
                    "foi removido; retire-o ou não use " +
                    "AddDynamicCanvas neste elemento");
            if (rendererMaterialEscape != null)
                return Refuse(element, "CanvasRenderer '" +
                    rendererMaterialEscape.name + "' com material " +
                    "fora do contrato posto direto nele (SetMaterial " +
                    "manual fica no batch até um rebuild que talvez " +
                    "nunca venha, desenhando por fora do alpha do " +
                    "grupo interno igual a um material custom). " +
                    "Nada foi removido; retire-o ou não use " +
                    "AddDynamicCanvas neste elemento");
            if (ownGroupCount > 1)
                return Refuse(element, "mais de um CanvasGroup no " +
                    "próprio elemento (qual deles é o grupo interno do " +
                    "espelho ficaria ambíguo e o outro multiplicaria " +
                    "por fora do produto de alpha). Nada foi removido; " +
                    "deixe um só ou não use AddDynamicCanvas neste " +
                    "elemento");
            if (ownDynamicCount > 1)
                return Refuse(element, "mais de um HudDynamicCanvas no " +
                    "próprio elemento (dois espelhos com ElementAlpha " +
                    "próprios brigariam pelo alpha do grupo a cada " +
                    "LateUpdate). Nada foi removido; deixe um só");
            if (group != null && group.ignoreParentGroups)
                return Refuse(element, "CanvasGroup pré-existente com " +
                    "ignoreParentGroups (ele declara escapar dos " +
                    "ancestrais, o oposto do espelho de alpha)");
            if (descendantIgnoreGroup != null)
                return Refuse(element, "CanvasGroup descendente '" +
                    descendantIgnoreGroup.name + "' com ignoreParentGroups " +
                    "(ele ignoraria o grupo interno do elemento e " +
                    "vazaria nos menus igual ao vazamento que o " +
                    "espelho corrige). Nada foi removido; retire o " +
                    "ignoreParentGroups ou não use AddDynamicCanvas " +
                    "neste elemento");

            // ---- Mutação (só depois de validar tudo) ----
            // Opacidade do elemento a preservar: a já delegada ao
            // componente (re-chamada idempotente), senão o alpha de um
            // grupo pré-existente (ex.: personalização já aplicou a
            // opacidade salva antes de o sub-canvas existir), senão 1.
            // Nunca ler o alpha do grupo quando o componente já existe:
            // ali já está o PRODUTO, e adotá-lo multiplicaria de novo.
            float elementAlpha = dynamic != null
                ? dynamic.ElementAlpha
                : group != null ? group.alpha : 1f;

            if (canvas == null)
                canvas = elementGo.AddComponent<Canvas>();
            canvas.enabled = true;
            canvas.overrideSorting = false;
            canvas.overridePixelPerfect = false;
            canvas.pixelPerfect = false;
            canvas.additionalShaderChannels =
                rootCanvas.additionalShaderChannels;
            // referencePixelsPerUnit próprio NaN/∞ (desserializado
            // ou posto num Canvas pré-existente) envenena o cálculo
            // de pixels-por-unidade dos sprites do batch: copia o
            // do raiz, saneado (raiz NaN vira o padrão 100 e o
            // espelho zera o alpha pelo ancestral envenenado).
            float rootPpu = rootCanvas.referencePixelsPerUnit;
            canvas.referencePixelsPerUnit =
                float.IsNaN(rootPpu) || float.IsInfinity(rootPpu)
                    ? 100f : rootPpu;

            if (group == null)
                group = elementGo.AddComponent<CanvasGroup>();
            // Grupo desabilitado tem o alpha ignorado pelo uGUI: o
            // elemento desenharia com alpha cheio sobre o menu mesmo
            // com o produto certo escrito. ignoreParentGroups já foi
            // recusado na validação se pré-existente; aqui só o grupo
            // novo (false) ou o validado passam — escrever false de
            // novo é o invariante, não uma reconfiguração silenciosa.
            group.enabled = true;
            group.ignoreParentGroups = false;
            if (dynamic == null)
                dynamic = elementGo.AddComponent<HudDynamicCanvas>();
            // AddComponent em hierarquia ativa roda Awake/OnEnable
            // síncrono, e o OnEnable varre a subárvore: o OnDisable
            // de um escape neutralizado (ou o GetModifiedMaterial
            // de um modifier) pode destruir o espelho recém-nascido
            // — ou o elemento inteiro — antes de o AddComponent
            // devolver. Escrever dynamic.enabled/Init num fake-null
            // lançava MissingReferenceException e abortava a
            // criação do HUD. O OnDestroy do espelho já devolveu o
            // elemento à herança nativa (Canvas próprio desligado,
            // grupo no ElementAlpha): fail-closed, só devolver
            // null como qualquer recusa. Comparação fake-null, sem
            // alocação.
            if (dynamic == null) return null;
            // Espelho desabilitado não roda LateUpdate: religar antes
            // do Init para o produto continuar sendo mantido (o
            // OnEnable dele reaplica o ElementAlpha vigente e o Init
            // logo abaixo escreve o produto final, tudo síncrono).
            dynamic.enabled = true;
            // Idem no religar: o OnEnable varre e o callback pode
            // destruir espelho/elemento/Canvas próprio. Sem Canvas
            // não há sub-canvas instalado p/ devolver (o espelho
            // vivo segue varrendo e gateando pela herança nativa;
            // quem chamou pode tentar de novo).
            if (dynamic == null || canvas == null) return null;
            // Aplica o produto já agora (raiz × ancestrais × elemento):
            // nenhum frame com o elemento visível sobre o menu.
            dynamic.Init(group, elementAlpha);
            // E idem na varredura do Init: devolver o Canvas com o
            // espelho destruído no callback mentiria a instalação
            // (Canvas desligado pelo OnDestroy, sem produto).
            if (dynamic == null || canvas == null) return null;
            return canvas;
        }

        private static Canvas Refuse(RectTransform element, string reason)
        {
            Debug.LogError("[HudMobile] AddDynamicCanvas em '" +
                element.name + "': recusado — " + reason +
                ". Nada foi alterado.", element);
            return null;
        }

        public static Text AddText(RectTransform rt, string content, int fontSize,
            TextAnchor alignment = TextAnchor.MiddleLeft, Color? color = null, FontStyle style = FontStyle.Normal)
        {
            if (rt == null) return null;
            // Mesmo contrato do AddImage: reusa o Text existente
            // (segundo AddComponent conflita e devolve null) e
            // reconfigura os padrões de um Text novo; outro Graphic
            // no rt devolve null em vez de NRE.
            if (!rt.TryGetComponent<Text>(out Text txt))
                txt = rt.gameObject.AddComponent<Text>();
            if (txt == null) return null;
            txt.enabled = true;
            // Fonte builtin ausente (strip) não pode apagar a fonte
            // que um Text reusado já tinha: null aqui deixaria o
            // texto invisível/quebrado em vez de só sem a builtin.
            Font font = Font;
            if (font != null) txt.font = font;
            txt.text = content ?? string.Empty;
            txt.fontSize = fontSize > 0 ? fontSize : 1;
            txt.fontStyle = style;
            txt.alignment = alignment;
            txt.color = SanitizeColor(color ?? TextWhite);
            txt.raycastTarget = false;
            // Mesmo vazamento de estado velho do AddImage.
            txt.material = null;
            txt.canvasRenderer.SetAlpha(1f);
            txt.canvasRenderer.SetColor(Color.white);
            txt.maskable = true;
            txt.alignByGeometry = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.lineSpacing = 1f;
            txt.supportRichText = true;
            txt.resizeTextForBestFit = false;
            return txt;
        }

        /// <summary>
        /// Sprite arredondado 9-slice: preenchimento branco (tingível) + borda.
        /// Escreve direto nos dados crus da textura (sem array Color[]
        /// intermediário — eram 256 KB por sprite 128×128) e libera a
        /// cópia CPU no Apply: a textura fica não-legível, o que é o
        /// contrato destes sprites gerados (só desenho via Image).
        /// A matemática por pixel é a mesma de antes.
        /// </summary>
        public static Sprite MakeRoundedSprite(int size, int radius, int border, Color fill, Color borderColor)
        {
            // Parâmetro fora do domínio não pode lançar no meio da
            // criação do HUD (Texture2D com size<=0 lança) nem gerar
            // SDF invertido (radius>size/2): satura no válido.
            if (size <= 0) return null;
            // Teto de sanidade: size gigante (conta errada de módulo)
            // lançaria/OOM na Texture2D e abortaria a criação do HUD;
            // os sprites do HUD têm ≤192px.
            if (size > 2048) size = 2048;
            radius = Mathf.Clamp(radius, 0, size / 2);
            border = Mathf.Clamp(border, 0, size / 2);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            NativeArray<byte> px = tex.GetRawTextureData<byte>();
            float half = size / 2f;
            float hx = half - radius, hy = half - radius;
            // RGB das duas cores é constante no sprite inteiro — só o
            // alpha varia (cobertura da borda). Bytes pré-computados:
            // por pixel sobra 1 clamp/arredondamento (o do alpha) em
            // vez de 4 + cópia de Color. Saída idêntica à de antes,
            // inclusive o clear (0,0,0,0) fora do retângulo.
            byte fillR = ToByte(fill.r), fillG = ToByte(fill.g),
                 fillB = ToByte(fill.b);
            byte borderR = ToByte(borderColor.r),
                 borderG = ToByte(borderColor.g),
                 borderB = ToByte(borderColor.b);
            int offset = 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++, offset += 4)
            {
                // SDF do retângulo arredondado (antes: RoundedRectSdf).
                float qx = Mathf.Abs(x + 0.5f - half) - hx;
                float qy = Mathf.Abs(y + 0.5f - half) - hy;
                float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
                float d = Mathf.Sqrt(ax * ax + ay * ay) +
                          Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                // suavização de 1px na borda externa
                float coverage = Mathf.Clamp01(0.5f - d);
                if (d > 0.5f)
                    WritePixel(px, offset, 0, 0, 0, 0);
                else if (d > -border)
                    WritePixel(px, offset, borderR, borderG, borderB,
                        ToByte(borderColor.a * coverage));
                else
                    WritePixel(px, offset, fillR, fillG, fillB,
                        ToByte(fill.a * coverage));
            }
            tex.Apply(false, true);
            // Borda 9-slice maior que metade da textura é inválida
            // (radius/border saturados em size/2 somariam size+2).
            int b = Mathf.Min(radius + border + 2, size / 2);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>
        /// Círculo tingível; se ringWidth &gt; 0, desenha contorno na cor
        /// ringColor. Mesmo contrato de alocação/leitura de
        /// <see cref="MakeRoundedSprite"/>.
        /// </summary>
        public static Sprite MakeCircleSprite(int size, Color fill, Color ringColor, float ringWidth)
        {
            if (size <= 0) return null;
            if (size > 2048) size = 2048;
            if (float.IsNaN(ringWidth) || ringWidth < 0f) ringWidth = 0f;
            else if (ringWidth > size / 2f) ringWidth = size / 2f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            NativeArray<byte> px = tex.GetRawTextureData<byte>();
            float c = size / 2f, r = size / 2f - 1f;
            // Mesmo pré-cômputo de RGB do sprite arredondado. Fora do
            // círculo o RGB continua o da cor escolhida com alpha 0
            // (era assim: só o alpha era multiplicado pela cobertura).
            byte fillR = ToByte(fill.r), fillG = ToByte(fill.g),
                 fillB = ToByte(fill.b);
            byte ringR = ToByte(ringColor.r), ringG = ToByte(ringColor.g),
                 ringB = ToByte(ringColor.b);
            int offset = 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++, offset += 4)
            {
                float dx = x + 0.5f - c, dy = y + 0.5f - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float coverage = Mathf.Clamp01(0.5f - d);
                if (ringWidth > 0f && d > -ringWidth)
                    WritePixel(px, offset, ringR, ringG, ringB,
                        ToByte(ringColor.a * coverage));
                else
                    WritePixel(px, offset, fillR, fillG, fillB,
                        ToByte(fill.a * coverage));
            }
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // RGBA32 cru, na ordem R,G,B,A. Arredonda como a conversão
        // Color→byte do SetPixels fazia (diferença máxima de 1/255
        // num canal, só se o nativo truncasse — visual idêntico).
        private static void WritePixel(NativeArray<byte> px, int offset,
            byte r, byte g, byte b, byte a)
        {
            px[offset] = r;
            px[offset + 1] = g;
            px[offset + 2] = b;
            px[offset + 3] = a;
        }

        private static byte ToByte(float value) =>
            float.IsNaN(value)
                ? (byte)0
                : (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
    }

    /// <summary>
    /// Espelho de alpha de um sub-canvas dinâmico (instalado por
    /// <see cref="HudTheme.AddDynamicCanvas"/> no mesmo GameObject do
    /// Canvas e do CanvasGroup interno do elemento).
    ///
    /// Por que existe: o alpha de CanvasGroup ancestral NÃO atravessa
    /// um Canvas aninhado — sem espelho, o elemento ignora o grupo
    /// raiz do bootstrap (alpha 0 nos menus) e vaza sobre o menu
    /// (minimapa: moldura/fundo/véu/"N"). Este componente mantém
    /// group.alpha = ElementAlpha × produto dos alphas de todos os
    /// CanvasGroups ancestrais (raiz × intermediários, parando num
    /// grupo com ignoreParentGroups, como a herança nativa faria).
    ///
    /// Delegação: quem define a opacidade do elemento é a
    /// personalização, escrevendo <see cref="ElementAlpha"/> (nunca o
    /// group.alpha direto, que é o produto). O setter aplica na hora;
    /// o LateUpdate (ordem 1000, depois dos fades comuns) reaplica
    /// quando um ancestral muda, Application.onBeforeRender
    /// reaplica antes de qualquer câmera renderizar (escape
    /// Renderer/Camera/Light posto num LateUpdate de ordem maior
    /// renderizava um frame cheio: willRenderCanvases já roda
    /// depois de as câmeras da cena desenharem) e
    /// Canvas.willRenderCanvases reaplica uma última vez antes do
    /// batch — alpha ancestral escrito depois do LateUpdate
    /// (evento de troca de menu, corrotina/fade de loading,
    /// LateUpdate de ordem maior) renderizaria um frame com o
    /// produto velho sobre o menu. Sempre escrevendo só na
    /// transição, porque escrever alpha suja o batch do elemento. As
    /// varreduras (ancestrais e subárvore) são curtas, com buffers
    /// reutilizáveis e delegate em cache: sem alocação estacionária.
    /// interactable/blocksRaycasts do grupo não são tocados aqui: a
    /// personalização já os espelha do grupo raiz.
    ///
    /// Fail-closed: antes do Init do helper, com o componente
    /// desabilitado ou com a hierarquia inativa, o alpha escrito é
    /// 0 — nunca o produto parcial nem alpha cheio. Espelho que não
    /// está rodando não pode deixar o elemento vazando sobre o menu;
    /// ao religar/reativar, o OnEnable reaplica o produto vigente.
    /// Os ganchos de render (onBeforeRender/willRenderCanvases)
    /// vivem do Awake ao OnDestroy
    /// (não caem no OnDisable): escape posto com o espelho
    /// desabilitado/nascido desabilitado é neutralizado e o grupo
    /// mantido em 0 a cada render, em vez de vazar permanente sem
    /// LateUpdate nem varredura.
    /// Grupo interno destruído/removido depois da instalação é
    /// recriado (sem ele o sub-canvas desenharia com alpha cheio);
    /// Canvas removido/desabilitado devolve o elemento à herança
    /// nativa, e aí o grupo volta a ser só o ElementAlpha — manter
    /// o produto daria alpha ao quadrado. Todos os CanvasGroups de
    /// cada ancestral entram no produto (duplicado com alpha 0 num
    /// ancestral não pode ser pulado), via buffer reutilizável.
    /// Canvas ANCESTRAL desabilitado (ou nenhum: elemento
    /// reparentado p/ fora do HUD viraria Canvas raiz) também zera
    /// o alpha: o Canvas aninhado desenha mesmo com o pai
    /// desabilitado — igual ao alpha de grupo, o enabled do pai não
    /// atravessa a fronteira — e os irmãos no Canvas raiz somem,
    /// então o elemento tem de sumir junto. overrideSorting
    /// religado depois da instalação é achatado de volta (senão o
    /// elemento pularia p/ cima do menu de pause, onde o alpha do
    /// HUD segue 1 de propósito). Escape descendente posto DEPOIS
    /// da instalação (a validação do helper só enxerga quem já
    /// existia) é neutralizado na varredura da subárvore: Canvas/
    /// raycaster/CanvasScaler/Selectable/Renderer/Camera/
    /// Light/LensFlare/Projector/LODGroup/ReflectionProbe/Skybox/
    /// Halo/FlareLayer/LightProbeProxyVolume/Terrain/VideoPlayer/
    /// VisualEffect/UIDocument/Light2D/DecalProjector/Volume/
    /// EventSystem/input module descendente
    /// desabilitado (não são uGUI e o alpha do grupo não os
    /// alcança; o LODGroup ainda religaria um Renderer no
    /// culling, depois da varredura), ignoreParentGroups
    /// descendente desligado, raycastTarget/maskable=false/
    /// isMaskingGraphic sem Mask irmã ligada/material custom de
    /// gráfico corrigido (maskable=false e isMaskingGraphic
    /// escapam do recorte do Mask; shader que ignora a cor do vértice
    /// ignora o alpha do grupo), CanvasRenderer sem Graphic ligado
    /// com mesh/material limpo, slot de material fora do contrato
    /// removido com rebuild forçado, pop/clip manual sem
    /// Mask/RectMask2D desligado, sprite com ppu/rect NaN removido,
    /// scaleFactor NaN/∞ do Canvas próprio
    /// zerando o alpha, alpha NaN/fora de [0,1] de grupo
    /// descendente/duplicado (desserializado fura o setter que
    /// saturaria), cor NaN ou alpha fora de [0,1] de gráfico e de
    /// CanvasRenderer (alpha/cor próprios multiplicam por fora do
    /// produto), NaN/∞ em RectTransform/Transform descendente
    /// (âncora/pivô/tamanho/posição inclusive o z/escala/rotação
    /// envenenam o batch inteiro) e em Shadow/Image/RawImage/
    /// Text/RectMask2D/layout (effectColor/effectDistance/
    /// fillAmount/pixelsPerUnitMultiplier/uvRect/lineSpacing/
    /// padding/min-preferred-flexible/aspectRatio/spacing/
    /// cellSize — layout NaN repoisonaria o RectTransform no
    /// rebuild, depois da varredura) zerado/saneado
    /// — sem isto, um filho
    /// novo com Canvas próprio ou grupo que ignora os pais escaparia
    /// do grupo interno e vazaria sobre o menu igual ao vazamento
    /// original, um raycaster próprio roubaria toque atrás do menu
    /// (blocksRaycasts ancestral também não atravessa o Canvas
    /// aninhado) e um alpha NaN descendente multiplicaria
    /// nativamente dentro do sub-canvas (0 × NaN = NaN no shader:
    /// desenho indefinido, podendo sair cheio sobre menu/loading
    /// mesmo com o produto interno em 0). A varredura roda mesmo com
    /// o Canvas próprio desligado/removido ou o espelho inativo/
    /// desabilitando — são justamente os estados em que um Canvas
    /// descendente escaparia sem ninguém olhar. Mask/RectMask2D ou
    /// Canvas intermediário posto num ANCESTRAL depois da instalação
    /// também zera o alpha (o recorte/ordem não atravessa o
    /// sub-canvas; espelhar só o produto desenharia fora da área
    /// recortada ou na ordem errada), idem transform/RectTransform/
    /// CanvasScaler/Canvas ancestral NaN/∞ (envenena a matriz/
    /// escala do elemento por fora da subárvore saneada). Espelho
    /// DESTRUÍDO com o elemento vivo neutraliza os escapes uma
    /// última vez (posto depois do OnDisable, nenhum outro
    /// varreria), desliga o Canvas próprio e devolve o grupo ao
    /// ElementAlpha sem ignoreParentGroups: sem isso, destruir
    /// espelho + grupo deixava um Canvas órfão desenhando com
    /// alpha cheio sobre o menu, e só o espelho deixava o produto
    /// congelado.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class HudDynamicCanvas : MonoBehaviour
    {
        // Buffer da varredura de grupos (próprios e por ancestral):
        // GetComponents com lista não aloca; limpo após cada uso p/
        // não reter referências. ApplyAlpha nunca reentra (escrever
        // alpha/flags não dispara callback p/ cá), então um buffer
        // estático serve todos os espelhos em sequência.
        private static readonly List<CanvasGroup> s_GroupBuffer =
            new List<CanvasGroup>(4);

        // Buffer da conferência de Mask irmã do isMaskingGraphic
        // (ver varredura): só gráfico com a flag ligada paga a
        // busca, e GetComponents com lista não aloca. Limpo antes
        // de qualquer escrita que possa disparar callback, então
        // varredura de outro espelho reentrante não o corrompe.
        private static readonly List<Mask> s_MaskBuffer =
            new List<Mask>(2);

        // Buffer da varredura da subárvore (escapes descendentes
        // postos depois da instalação). Capacidade folgada p/ o
        // elemento dinâmico típico (minimapa: ~10 GameObjects) não
        // fazer a lista crescer no meio do jogo; se um elemento
        // futuro passar disso, cresce uma vez e fica estacionária.
        // Por instância, NÃO estático: desabilitar um escape dispara
        // o OnDisable dele, e um OnDisable customizado que desabilite
        // OUTRO espelho (ou escreva o ElementAlpha dele) precisa
        // varrer a subárvore daquele espelho na hora — com buffer/
        // guarda estáticos a varredura dele era pulada e, se ele
        // tinha acabado de ser desabilitado, ninguém varria mais:
        // Renderer/Camera/Canvas descendente dele vazava permanente.
        // Custo: uma lista por elemento dinâmico, alocada na
        // instalação; estacionário continua sem alocação. Limpo
        // após cada uso p/ não reter referências.
        private readonly List<Component> m_SubtreeBuffer =
            new List<Component>(128);

        // Guarda de reentrada da varredura deste espelho: um
        // OnDisable customizado de escape desabilitado que escreva
        // ElementAlpha (ou desabilite este espelho) reentraria aqui
        // e corromperia o buffer no meio da varredura externa. A
        // chamada reentrante não varre, mas marca m_NeutralizeAgain:
        // o snapshot da varredura externa é de antes do callback, e
        // um escape posto pelo próprio callback (Renderer/Camera
        // novo) não está nele — sem a segunda passada ele renderia
        // este frame se a varredura veio do willRenderCanvases.
        private bool m_Neutralizing;
        private bool m_NeutralizeAgain;

        // Log da neutralização de escape descendente: uma vez por
        // episódio (a varredura roda todo LateUpdate; logar sempre
        // inundaria o console se o dono do filho religar o escape
        // todo frame). Limpa quando a subárvore volta a estar limpa.
        private bool m_DescendantEscapeLogged;

        // Delegates dos ganchos de render em cache + flag de
        // assinatura: method group direto no += alocaria um delegate
        // novo a cada religar e um += repetido sem -= dobraria a
        // varredura por frame. Assina no Awake (componente nascido
        // desabilitado — prefab/cena — nunca recebe OnEnable) e só
        // desassina no OnDestroy: desassinar no OnDisable parava
        // LateUpdate E ganchos juntos, e escape posto DEPOIS de
        // desabilitar o espelho (Renderer/Camera/Canvas
        // descendente, alpha do grupo religado por fora) vazava
        // permanente sobre o menu, sem varredura nenhuma até um
        // OnEnable que talvez nunca viesse. Com os ganchos vivos, o
        // ApplyAlpha parado só neutraliza e zera (isActiveAndEnabled
        // falso nunca reaplica o produto); hierarquia inativa é
        // pulada nos ganchos (não desenha e o OnEnable/ativação
        // reaplica antes do frame).
        // DOIS ganchos porque um só não fecha o frame inteiro:
        // willRenderCanvases roda já dentro do render, depois de as
        // câmeras da cena terem desenhado — Renderer/Camera/Light
        // descendente posto num LateUpdate de ordem > 1000 (depois
        // do LateUpdate deste espelho) renderizava um frame cheio
        // sobre o menu antes de a varredura do willRenderCanvases
        // desligá-lo. Application.onBeforeRender roda antes de
        // qualquer câmera renderizar (e com BeforeRenderOrder
        // máximo, depois dos outros receivers dele), então o escape
        // é desligado ainda antes do culling/desenho; o
        // willRenderCanvases continua como última passada p/ o
        // alpha ancestral escrito depois do onBeforeRender, antes
        // do batch do Canvas.
        private Canvas.WillRenderCanvases m_WillRenderCanvases;
        private UnityEngine.Events.UnityAction m_BeforeRender;
        private bool m_RenderHooked;

        private CanvasGroup m_Group;
        // Canvas próprio desligado pelo OnDisable porque o grupo
        // interno tinha sumido (sem grupo, o sub-canvas desenharia
        // com alpha cheio e o espelho parado não zeraria nada): o
        // OnEnable religa antes de reaplicar o produto. Se o Canvas
        // sumiu no meio-tempo, nada a religar.
        private bool m_CanvasDisabledByMirror;
        // 0 até o Init: o OnEnable disparado pelo AddComponent do
        // helper roda ANTES do Init e escreveria o produto com a
        // opacidade errada (1) se o padrão fosse 1; e um componente
        // posto à mão sem Init esconde o elemento em vez de vazá-lo.
        private float m_ElementAlpha;

        /// <summary>
        /// Opacidade própria do elemento (a salva na personalização),
        /// antes do produto com os ancestrais. Escrever aplica o
        /// produto imediatamente — sem um frame vazando em menu.
        /// Rede de segurança (a personalização já limita o salvo a
        /// 0,15–1 antes de delegar; aqui 0 continua válido): fora de
        /// [0,1] satura como a herança nativa (+∞→1, −∞→0) e NaN
        /// vira 0, fail-closed igual ao ancestral — NaN aqui só vem
        /// de valor corrompido (salvo quebrado, alpha de grupo
        /// pré-existente envenenado) e esconder o elemento é o lado
        /// seguro; virar 1 o desenharia cheio. Mathf.Clamp01(NaN)
        /// devolveria NaN, que envenenaria o produto e faria o
        /// ApplyAlpha escrever alpha todo LateUpdate
        /// (Approximately com NaN é sempre falso), sujando o batch
        /// do elemento a cada frame.
        /// </summary>
        public float ElementAlpha
        {
            get => m_ElementAlpha;
            set
            {
                m_ElementAlpha = SanitizeAlpha(value);
                ApplyAlpha();
            }
        }

        internal void Init(CanvasGroup group, float elementAlpha)
        {
            m_Group = group;
            // Mesma rede do setter: o valor pode vir do alpha de um
            // grupo pré-existente, que ninguém saneou.
            m_ElementAlpha = SanitizeAlpha(elementAlpha);
            ApplyAlpha();
        }

        private static float SanitizeAlpha(float value) =>
            float.IsNaN(value) ? 0f : Mathf.Clamp01(value);

        // Alpha de CanvasGroup ancestral p/ o produto: NaN esconde
        // (0, fail-closed — o vazamento sobre o menu é o que o
        // espelho impede; Mathf.Clamp01(NaN) devolveria NaN) e o
        // resto satura em [0,1] como a herança nativa (+∞→1,
        // −∞/negativo→0). Sem alocação, caminho do LateUpdate.
        private static float SanitizeGroupAlpha(float value) =>
            float.IsNaN(value) ? 0f : Mathf.Clamp01(value);

        private void Awake() => HookRender();

        // Só assina, sem ApplyAlpha: no AddComponent do helper o
        // Awake roda antes do Init (grupo/ElementAlpha ainda não
        // delegados) e criar/zerar grupo aqui seria trabalho
        // refeito pelo Init síncrono logo depois. Componente
        // nascido desabilitado/sem Init cai no gancho do primeiro
        // onBeforeRender/willRenderCanvases: neutraliza e zera,
        // fail-closed.
        private void HookRender()
        {
            if (m_RenderHooked) return;
            m_WillRenderCanvases ??= OnWillRenderCanvases;
            Canvas.willRenderCanvases += m_WillRenderCanvases;
            m_BeforeRender ??= OnBeforeRender;
            Application.onBeforeRender += m_BeforeRender;
            m_RenderHooked = true;
        }

        private void OnWillRenderCanvases()
        {
            // Destruído no meio da invocação do evento (outro
            // espelho destruiu este num callback): a lista de
            // invocação é snapshot e o delegate removido ainda é
            // chamado nesta passada — tocar gameObject num
            // fake-null lançaria dentro do render.
            if (this == null || !gameObject.activeInHierarchy)
                return;
            ApplyAlpha();
        }

        // Ordem máxima: roda depois dos outros receivers do
        // onBeforeRender, p/ escape posto por um deles ainda cair
        // nesta passada, antes de qualquer câmera renderizar.
        [BeforeRenderOrder(int.MaxValue)]
        private void OnBeforeRender()
        {
            // Mesmo guarda do willRenderCanvases: destruído no meio
            // da invocação não toca gameObject fake-null.
            if (this == null || !gameObject.activeInHierarchy)
                return;
            ApplyAlpha();
        }

        private void OnEnable()
        {
            // Religa o Canvas que o OnDisable desligou por falta do
            // grupo interno, ANTES do ApplyAlpha: com ele desligado
            // o ApplyAlpha tomaria o caminho da herança nativa e o
            // elemento perderia o sub-canvas até um AddDynamicCanvas
            // novo. Flag limpa mesmo se o Canvas sumiu.
            if (m_CanvasDisabledByMirror)
            {
                m_CanvasDisabledByMirror = false;
                if (TryGetComponent<Canvas>(out Canvas ownCanvas))
                    ownCanvas.enabled = true;
            }
            HookRender();
            ApplyAlpha();
        }

        private void OnDisable()
        {
            // O gancho do willRenderCanvases NÃO desassina aqui
            // (ver m_RenderHooked): parado, ele só neutraliza escape
            // posto depois e mantém o grupo em 0 — nunca reaplica o
            // produto, porque o ApplyAlpha zera e retorna com
            // isActiveAndEnabled falso.
            // Desabilitar o espelho (ou desativar a hierarquia) para
            // o LateUpdate: sem zerar aqui, o último produto ficaria
            // congelado e abrir o menu depois vazaria o elemento.
            // Zera ANTES de neutralizar: dentro de um mesmo callback
            // não há frame entre as duas coisas, e se um OnDisable
            // de escape desabilitado na varredura religar este
            // espelho (OnEnable reaplica o produto), o zero não pode
            // vir depois e apagar o produto recém-aplicado.
            // Grupo trocado depois da instalação (o velho destruído,
            // um novo posto no lugar): adota o que está no elemento
            // — zerar só o fake-null deixaria o grupo novo com o
            // alpha dele congelado e o elemento vazando no menu.
            if (m_Group == null)
                TryGetComponent<CanvasGroup>(out m_Group);
            if (m_Group != null)
            {
                // Grupo desabilitado tem o alpha ignorado pelo uGUI:
                // zerar sem religar não esconderia nada.
                if (!m_Group.enabled) m_Group.enabled = true;
                // ignoreParentGroups ligado com o espelho parado
                // sobreviveria ao zero abaixo se alguém religasse o
                // alpha do grupo por fora: limpa junto (o ApplyAlpha
                // já limpa com o espelho rodando; aqui é a última
                // chance antes de ele parar).
                if (m_Group.ignoreParentGroups)
                    m_Group.ignoreParentGroups = false;
                if (!Mathf.Approximately(m_Group.alpha, 0f))
                    m_Group.alpha = 0f;
            }
            else if (TryGetComponent<Canvas>(out Canvas ownCanvas) &&
                     ownCanvas.enabled)
            {
                // Sem grupo nenhum não há o que zerar e recriar um
                // aqui é inseguro (OnDisable também precede a
                // destruição): desliga o Canvas próprio e devolve o
                // elemento à herança nativa — o grupo raiz volta a
                // escondê-lo no menu. O OnEnable religa o Canvas e
                // o ApplyAlpha recria o grupo com o produto.
                ownCanvas.enabled = false;
                m_CanvasDisabledByMirror = true;
            }
            // Neutraliza os escapes descendentes antes de parar: um
            // Canvas descendente já posto escaparia do grupo zerado
            // e ninguém mais varreria a subárvore até o OnEnable.
            NeutralizeDescendantEscapes();
            // Callback de OnDisable de escape pode ter religado o
            // alpha/ignore do grupo, desligado o grupo ou destruído
            // o grupo depois do zero acima — e se este OnDisable
            // veio de um willRenderCanvases tardio, o batch deste
            // frame ainda vai ser montado com esse estado. Re-zera
            // se o espelho continua parado; se o callback religou
            // o espelho, o produto do OnEnable prevalece, e se
            // destruiu o espelho, quem restaura é o OnDestroy.
            if (this == null || isActiveAndEnabled) return;
            if (m_Group == null)
                TryGetComponent<CanvasGroup>(out m_Group);
            if (m_Group != null)
            {
                if (!m_Group.enabled) m_Group.enabled = true;
                if (m_Group.ignoreParentGroups)
                    m_Group.ignoreParentGroups = false;
                if (!Mathf.Approximately(m_Group.alpha, 0f))
                    m_Group.alpha = 0f;
            }
            else if (TryGetComponent<Canvas>(out Canvas canvasAfter) &&
                     canvasAfter.enabled)
            {
                canvasAfter.enabled = false;
                m_CanvasDisabledByMirror = true;
            }
        }

        private void OnDestroy()
        {
            // Único desassina dos ganchos (ver m_RenderHooked):
            // antes de neutralizar/restaurar, p/ nenhum
            // onBeforeRender/willRenderCanvases futuro chamar um
            // espelho destruído.
            if (m_RenderHooked)
            {
                Canvas.willRenderCanvases -= m_WillRenderCanvases;
                Application.onBeforeRender -= m_BeforeRender;
                m_RenderHooked = false;
            }
            // Espelho destruído com o elemento vivo (desmontagem do
            // sub-canvas dinâmico): devolve o elemento à herança
            // nativa em vez de deixar o último estado congelado.
            // Sem isto, destruir espelho + grupo interno deixava um
            // Canvas órfão sem grupo nenhum desenhando com alpha
            // cheio sobre o menu, e destruir só o espelho deixava o
            // produto (ou o 0 do OnDisable) congelado no grupo.
            // Canvas desligado + grupo no ElementAlpha é o estado
            // nativo exato: o alpha ancestral volta a gatear o
            // elemento sozinho, sem vazamento e sem alpha ao
            // quadrado. Na destruição da hierarquia/cena as
            // escritas são inócuas (componentes já destruídos são
            // fake-null e pulados).
            // Neutraliza ANTES de devolver à herança nativa: escape
            // posto com a hierarquia inativa (gancho pulado) ou
            // depois do último willRenderCanvases não teria mais
            // varredura nenhuma depois da destruição —
            // Renderer/Camera/Canvas descendente
            // vazaria permanente sobre o menu, e grupo substituto
            // com ignoreParentGroups escaparia do grupo raiz mesmo
            // com o Canvas próprio desligado abaixo. Um callback
            // da varredura que escreva ElementAlpha cai no
            // ApplyAlpha com o espelho morrendo e zera o grupo; a
            // restauração logo abaixo vem depois e prevalece.
            // ownGo capturado antes: callback da varredura que
            // destrua o elemento inteiro deixava o TryGetComponent
            // abaixo num componente sem GameObject, lançando
            // MissingReferenceException dentro do OnDestroy.
            // Elemento destruído não tem estado p/ restaurar.
            GameObject ownGo = gameObject;
            NeutralizeDescendantEscapes(0, ownGo);
            if (ownGo == null) return;
            // Grupo trocado depois da instalação (o velho destruído,
            // um novo no lugar): adota o que está no elemento, como
            // o OnDisable — restaurar só o fake-null deixava o grupo
            // novo com o alpha/ignore dele por fora do estado
            // nativo. A varredura acima já limpou o ignore dele
            // (era != m_Group); o do próprio grupo, ligado com o
            // espelho parado, só cai aqui.
            if (m_Group == null)
                TryGetComponent<CanvasGroup>(out m_Group);
            if (m_Group != null)
            {
                if (!m_Group.enabled) m_Group.enabled = true;
                if (m_Group.ignoreParentGroups)
                    m_Group.ignoreParentGroups = false;
                if (!Mathf.Approximately(m_Group.alpha, m_ElementAlpha))
                    m_Group.alpha = m_ElementAlpha;
            }
            if (TryGetComponent<Canvas>(out Canvas ownCanvas) &&
                ownCanvas.enabled)
                ownCanvas.enabled = false;
        }

        private void LateUpdate() => ApplyAlpha();

        private void ApplyAlpha()
        {
            // TryGetComponent no caminho quente (LateUpdate + setter):
            // sem alocação e sem o custo da comparação fake-null de
            // um GetComponent que devolve null a cada nível sem grupo.
            // Sem cache de ancestrais de propósito: grupo criado
            // depois da instalação (personalização põe CanvasGroup no
            // contêiner do elemento) ou reparent tem de entrar no
            // produto já no frame seguinte.
            // Grupo interno destruído/removido: recria em vez de
            // desistir — desistir deixava o sub-canvas sem grupo
            // nenhum, desenhando com alpha cheio sobre o menu. A
            // alocação é só neste caminho de recuperação; o alpha
            // certo é escrito ainda nesta chamada, sem frame vazando.
            if (m_Group == null &&
                !TryGetComponent<CanvasGroup>(out m_Group))
                m_Group = gameObject.AddComponent<CanvasGroup>();
            // Auto-cura do grupo interno: desabilitado, o uGUI ignora
            // o alpha dele e o elemento vaza com alpha cheio;
            // ignoreParentGroups ligado depois da instalação faz a
            // varredura do bootstrap (grupos que escapam da raiz)
            // sobrescrever o produto pelo alpha raiz na transição.
            // Só escreve na transição, como o alpha.
            if (!m_Group.enabled) m_Group.enabled = true;
            if (m_Group.ignoreParentGroups)
                m_Group.ignoreParentGroups = false;
            // Varredura INCONDICIONAL, antes de qualquer retorno:
            // com o Canvas próprio desligado/removido um Canvas
            // descendente vira o sub-canvas que escapa do grupo
            // interno, e com o espelho inativo o setter é a última
            // chance de neutralizar antes de o elemento voltar a
            // desenhar. Só desabilita/sanea escape — nunca escreve
            // alpha —, então não interfere no produto abaixo.
            NeutralizeDescendantEscapes();
            // Desabilitar escape dispara OnDisable customizado:
            // ele pode destruir este espelho (o OnDestroy já
            // neutralizou de novo e devolveu o elemento à herança
            // nativa — escrever produto/zero aqui por cima
            // congelaria alpha ao quadrado ou elemento escondido
            // sem espelho p/ corrigir), destruir/trocar o grupo
            // interno (escrever no fake-null lançaria dentro do
            // render e o sub-canvas sem grupo desenharia cheio)
            // ou desligar o grupo/ligar ignoreParentGroups depois
            // da auto-cura acima (alpha escrito seria ignorado).
            // Revalida tudo antes de escrever.
            if (this == null) return;
            if (m_Group == null &&
                !TryGetComponent<CanvasGroup>(out m_Group))
                m_Group = gameObject.AddComponent<CanvasGroup>();
            if (!m_Group.enabled) m_Group.enabled = true;
            if (m_Group.ignoreParentGroups)
                m_Group.ignoreParentGroups = false;
            // Fail-closed fora de operação: setter chamado com o
            // componente desabilitado/hierarquia inativa guarda a
            // opacidade mas não mostra nada — quem reaplica o
            // produto é o OnEnable ao religar/reativar.
            if (!isActiveAndEnabled)
            {
                if (!Mathf.Approximately(m_Group.alpha, 0f))
                    m_Group.alpha = 0f;
                return;
            }
            float alpha = m_ElementAlpha;
            // Sem Canvas próprio ligado não há fronteira de batch:
            // a herança nativa já multiplica os ancestrais, então o
            // grupo é só o ElementAlpha (produto aqui = alpha ao
            // quadrado). Canvas removido/desabilitado depois da
            // instalação cai neste caminho sozinho.
            if (TryGetComponent<Canvas>(out Canvas ownCanvas) &&
                ownCanvas.enabled)
            {
                // overrideSorting religado depois da instalação
                // tiraria o elemento da ordem da hierarquia: com o
                // menu de pause aberto o alpha do HUD segue 1 (HUD
                // desenhado atrás do menu de propósito) e o elemento
                // pularia p/ cima dele. Achata de volta, só na
                // transição, como as outras auto-curas.
                if (ownCanvas.overrideSorting)
                    ownCanvas.overrideSorting = false;
                try
                {
                    bool foundAncestorCanvas = false;
                    bool disabledAncestorCanvas = false;
                    int ancestorCanvasCount = 0;
                    bool maskedAncestor = false;
                    bool poisonedAncestor = false;
                    // O produto para no ignoreParentGroups, mas a
                    // conferência de Canvas ancestral NÃO: Canvas
                    // desabilitado acima do grupo que ignora os pais
                    // continua escondendo os irmãos, e o elemento
                    // tem de sumir junto.
                    bool productDone = false;
                    for (Transform ancestor = transform.parent;
                         ancestor != null; ancestor = ancestor.parent)
                    {
                        if (ancestor.TryGetComponent<Canvas>(
                                out Canvas ancestorCanvas))
                        {
                            foundAncestorCanvas = true;
                            ancestorCanvasCount++;
                            if (!ancestorCanvas.enabled)
                                disabledAncestorCanvas = true;
                            else if (NonFinite(
                                         ancestorCanvas
                                             .referencePixelsPerUnit) ||
                                     NonFinite(
                                         ancestorCanvas.scaleFactor))
                                poisonedAncestor = true;
                        }
                        // Transform/scaler ancestral NaN/∞ envenena a
                        // matriz/escala do elemento por fora da
                        // subárvore que a varredura sanea: vértice
                        // NaN é desenho indefinido, não invisível.
                        // Não se sanea o ancestral (não é do elemento
                        // e os irmãos têm o mesmo problema); zera-se
                        // o alpha até a hierarquia voltar ao normal.
                        // Scaler desabilitado não escala nada: só o
                        // ligado envenena. RectTransform ancestral
                        // entra além do localPosition: âncora/pivô/
                        // tamanho NaN nem sempre aparece no
                        // localPosition dele, mas a posição do
                        // elemento deriva da fração do retângulo do
                        // pai — NaN ali é vértice NaN aqui. Do scaler,
                        // matchWidthOrHeight/referencePixelsPerUnit
                        // NaN envenena a escala calculada mesmo com
                        // o scaleFactor de entrada finito (modo
                        // ScaleWithScreenSize nem lê o scaleFactor).
                        if (!poisonedAncestor)
                        {
                            Quaternion ancestorRotation =
                                ancestor.localRotation;
                            if (NonFinite(ancestor.localPosition) ||
                                NonFinite(ancestor.localScale) ||
                                NonFinite(ancestorRotation.x) ||
                                NonFinite(ancestorRotation.y) ||
                                NonFinite(ancestorRotation.z) ||
                                NonFinite(ancestorRotation.w) ||
                                (ancestor is RectTransform ancestorRect &&
                                 (NonFinite(ancestorRect.anchorMin) ||
                                  NonFinite(ancestorRect.anchorMax) ||
                                  NonFinite(ancestorRect.pivot) ||
                                  NonFinite(ancestorRect.sizeDelta) ||
                                  NonFinite(
                                      ancestorRect.anchoredPosition) ||
                                  NonFinite(ancestorRect
                                      .anchoredPosition3D.z))) ||
                                (ancestor.TryGetComponent<CanvasScaler>(
                                     out CanvasScaler ancestorScaler) &&
                                 ancestorScaler.enabled &&
                                 (NonFinite(
                                      ancestorScaler.scaleFactor) ||
                                  NonFinite(
                                      ancestorScaler
                                          .referenceResolution) ||
                                  NonFinite(
                                      ancestorScaler
                                          .dynamicPixelsPerUnit) ||
                                  NonFinite(
                                      ancestorScaler
                                          .matchWidthOrHeight) ||
                                  NonFinite(
                                      ancestorScaler
                                          .referencePixelsPerUnit))))
                                poisonedAncestor = true;
                        }
                        // Recorte posto depois da instalação: o
                        // stencil/clip vive no batch do Canvas pai e
                        // não recorta este sub-canvas — espelhar só
                        // o alpha desenharia fora da área recortada.
                        // Mask desligada não recorta nem os irmãos,
                        // então só a ligada zera (fail-closed até
                        // removerem o recorte ou o sub-canvas).
                        if (!maskedAncestor &&
                            ((ancestor.TryGetComponent<Mask>(
                                  out Mask mask) && mask.enabled) ||
                             (ancestor.TryGetComponent<RectMask2D>(
                                  out RectMask2D rectMask) &&
                              rectMask.enabled)))
                            maskedAncestor = true;
                        if (productDone) continue;
                        // TODOS os grupos do ancestral, não só o
                        // primeiro: duplicado com alpha 0 (ou o que
                        // esconde nos menus) pulado pelo
                        // TryGetComponent vazaria o elemento enquanto
                        // os irmãos somem. GetComponents com buffer
                        // reutilizável: sem alocação por frame.
                        ancestor.GetComponents(s_GroupBuffer);
                        bool ignoreAbove = false;
                        for (int i = 0; i < s_GroupBuffer.Count; i++)
                        {
                            CanvasGroup group = s_GroupBuffer[i];
                            // Grupo ancestral desabilitado não entra
                            // na herança nativa (alpha/ignore dele
                            // são ignorados): contar o alpha dele
                            // esconderia o elemento enquanto os
                            // irmãos no Canvas raiz continuam visíveis.
                            if (group == null || !group.enabled)
                                continue;
                            // Sanea CADA ancestral antes de multiplicar,
                            // não só o produto final: fora de [0,1] o
                            // produto cru infla (ancestral 2 × elemento
                            // 0,4 = 0,8, quando a herança nativa satura
                            // o ancestral em 1 e o certo é 0,4; +∞ idem)
                            // e dois ancestrais negativos se cancelam
                            // ((-1)×(-1) = 1: elemento visível sobre o
                            // menu, quando cada um satura em 0). NaN
                            // vira 0 (fail-closed, como no produto).
                            alpha *= SanitizeGroupAlpha(group.alpha);
                            // Como na herança nativa: grupo que ignora
                            // os pais corta o produto acima dele (os
                            // demais grupos deste nível já entraram).
                            if (group.ignoreParentGroups)
                                ignoreAbove = true;
                        }
                        if (ignoreAbove) productDone = true;
                    }
                    // Sem Canvas ancestral o elemento virou Canvas
                    // raiz (reparentado p/ fora do HUD): desenharia
                    // sozinho, sem scaler e sobre qualquer menu.
                    // Canvas ancestral desabilitado: os irmãos no
                    // batch dele somem, mas este sub-canvas
                    // desenharia mesmo assim (o enabled do pai não
                    // atravessa a fronteira, igual ao alpha). Canvas
                    // INTERMEDIÁRIO (mais de um ancestral) posto
                    // depois da instalação: a ordem de desenho passa
                    // a depender de um batch que o helper recusou na
                    // validação — com overrideSorting ele pularia
                    // p/ cima do menu de pause (alpha do HUD em 1 de
                    // propósito) mesmo com o produto certo. Recorte
                    // ancestral ligado idem (ver maskedAncestor) e
                    // transform/scaler/PPU ancestral NaN/∞ idem (ver
                    // poisonedAncestor). scaleFactor NaN/∞ do Canvas
                    // PRÓPRIO idem: o ancestral já era conferido,
                    // mas o próprio (desserializado ou posto depois
                    // da instalação) envenenava a matriz do batch
                    // inteiro igual — vértice NaN é desenho
                    // indefinido, não invisível. Não se escreve o
                    // scaleFactor (quem manda nele é o scaler do
                    // raiz); zera-se o alpha até voltar ao normal.
                    // Em todos, fail-closed: alpha 0 até a
                    // hierarquia voltar ao contrato.
                    if (!foundAncestorCanvas || disabledAncestorCanvas ||
                        ancestorCanvasCount > 1 || maskedAncestor ||
                        poisonedAncestor ||
                        NonFinite(ownCanvas.scaleFactor))
                        alpha = 0f;
                }
                finally
                {
                    s_GroupBuffer.Clear();
                }
            }
            // Com cada ancestral já saneado e o ElementAlpha em
            // [0,1], o produto já nasce em [0,1] e o Approximately
            // abaixo fecha: escrever só na transição, sem sujar o
            // batch todo LateUpdate (produto cru fora da faixa nunca
            // fecharia contra o valor saturado que o setter do
            // CanvasGroup guarda). Clamp final é só cinto de
            // segurança p/ caminho futuro que monte alpha sem sanear.
            alpha = float.IsNaN(alpha) ? 0f : Mathf.Clamp01(alpha);
            if (!Mathf.Approximately(m_Group.alpha, alpha))
                m_Group.alpha = alpha;
        }

        // Escape posto DEPOIS da instalação (filho novo, componente
        // religado): a validação do AddDynamicCanvas só enxerga
        // quem já existia na hora, então sem esta varredura um
        // Canvas descendente, um grupo descendente/duplicado com
        // ignoreParentGroups ou um GraphicRaycaster próprio
        // escaparia do grupo interno e vazaria desenho/toque sobre
        // o menu. Idem alpha NaN/fora de [0,1] de grupo/cor/
        // CanvasRenderer descendente: ele multiplica nativamente
        // DENTRO do sub-canvas, e 0 (produto interno no menu/
        // loading) × NaN = NaN no shader — desenho indefinido
        // podendo sair cheio; e alpha finito fora de [0,1] fura o
        // fade pela metade (color.a=2 com o produto em 0,4 desenha
        // a 0,8). NaN/∞ em transform/Shadow/Image/RawImage/Text/
        // RectMask2D/layout descendente idem: vértice/UV/clip NaN
        // no batch é desenho indefinido (clip NaN ainda deixa o
        // fragmento passar p/ fora do recorte), não invisível, e
        // layout NaN repoisona o RectTransform no rebuild, depois
        // desta varredura. Gráfico com raycastTarget/maskable=false
        // ou Selectable descendente quebra o "só visual"/recorte
        // (toque/navegação atrás do menu se um raycaster aparecer),
        // e visual não-uGUI sem Renderer (LensFlare/Projector/
        // Terrain/VideoPlayer/VisualEffect/UIDocument/Volume,
        // Skybox/Halo/FlareLayer/LightProbeProxyVolume, LODGroup
        // religando Renderer no culling) desenharia por fora do
        // alpha do grupo igual a um Renderer/Camera/Light.
        // Neutraliza no ato (antes da escrita do alpha, nenhum frame
        // vazando) e loga uma vez por episódio — quem pôs o escape
        // decide corrigir a origem; aqui é só o fail-closed. Grupo
        // duplicado/descendente desabilitado também perde a flag:
        // religar depois vazaria igual. Desabilitar o Canvas
        // descendente devolve os gráficos dele a este batch (alpha
        // do grupo interno volta a valer e um Mask entre eles volta
        // a recortar no mesmo batch).
        // Buffer reutilizável, sem alocação estacionária (cor é
        // struct lida por valor; só escreve no canal NaN/∞); a
        // subárvore de um elemento dinâmico é pequena por contrato.
        private void NeutralizeDescendantEscapes() =>
            NeutralizeDescendantEscapes(0, gameObject);

        // pass limita as repetições (callback de OnDisable de
        // escape que posta/religa escape a cada passada não pode
        // travar o frame num loop de varreduras; 4 passadas cobrem
        // o callback que posta uma vez, e o que sobrar cai na
        // próxima varredura do LateUpdate/willRenderCanvases).
        // Repete também quando ESTA passada neutralizou algo, não
        // só na reentrada: o snapshot é de antes dos callbacks, e
        // um OnDisable que religa um Renderer já varrido ou posta
        // um Canvas novo escapava desta varredura sem marcar
        // reentrada nenhuma — no willRenderCanvases isso era um
        // frame vazando, e no OnDestroy do espelho era permanente.
        // ownGo vem por parâmetro p/ a repetição continuar mesmo
        // se um callback destruir o espelho no meio da passada
        // (gameObject/GetComponentsInChildren num fake-null
        // lançaria e abortaria a neutralização).
        private void NeutralizeDescendantEscapes(int pass,
            GameObject ownGo)
        {
            if (m_Neutralizing)
            {
                m_NeutralizeAgain = true;
                return;
            }
            m_Neutralizing = true;
            bool escaped = false;
            try
            {
                ownGo.GetComponentsInChildren<Component>(
                    true, m_SubtreeBuffer);
                for (int i = 0; i < m_SubtreeBuffer.Count; i++)
                {
                    Component component = m_SubtreeBuffer[i];
                    if (component == null) continue;
                    if (component is Transform transform)
                    {
                        // NaN/∞ em qualquer transform da subárvore
                        // (inclusive pai comum de gráfico, sem
                        // RectTransform) envenena a matriz do filho
                        // e o batch inteiro: vértice NaN é desenho
                        // indefinido, não elemento invisível. Sanea
                        // só o campo não-finito, com a regra do
                        // HudTheme.Rect (componente ruim vira 0,
                        // finito intacto); rotação não-finita vira
                        // identidade. Âncoras antes de tamanho/
                        // posição: os dois últimos derivam delas.
                        if (component is RectTransform rect)
                        {
                            if (NonFinite(rect.anchorMin))
                            {
                                rect.anchorMin =
                                    HudTheme.Finite(rect.anchorMin);
                                escaped = true;
                            }
                            if (NonFinite(rect.anchorMax))
                            {
                                rect.anchorMax =
                                    HudTheme.Finite(rect.anchorMax);
                                escaped = true;
                            }
                            if (NonFinite(rect.pivot))
                            {
                                rect.pivot =
                                    HudTheme.Finite(rect.pivot);
                                escaped = true;
                            }
                            if (NonFinite(rect.sizeDelta))
                            {
                                rect.sizeDelta =
                                    HudTheme.Finite(rect.sizeDelta);
                                escaped = true;
                            }
                            if (NonFinite(rect.anchoredPosition))
                            {
                                rect.anchoredPosition = HudTheme.Finite(
                                    rect.anchoredPosition);
                                escaped = true;
                            }
                            // O z não passa pelo anchoredPosition
                            // (Vector2) nem pelo localPosition abaixo
                            // (RectTransform cai neste ramo): z NaN/∞
                            // envenenava a matriz igual ao x/y.
                            float anchoredZ =
                                rect.anchoredPosition3D.z;
                            if (NonFinite(anchoredZ))
                            {
                                Vector3 anchored3D =
                                    rect.anchoredPosition3D;
                                anchored3D.z = 0f;
                                rect.anchoredPosition3D = anchored3D;
                                escaped = true;
                            }
                        }
                        else if (NonFinite(transform.localPosition))
                        {
                            Vector3 position = transform.localPosition;
                            transform.localPosition = new Vector3(
                                HudTheme.Finite(position.x),
                                HudTheme.Finite(position.y),
                                HudTheme.Finite(position.z));
                            escaped = true;
                        }
                        if (NonFinite(transform.localScale))
                        {
                            Vector3 scale = transform.localScale;
                            transform.localScale = new Vector3(
                                HudTheme.Finite(scale.x),
                                HudTheme.Finite(scale.y),
                                HudTheme.Finite(scale.z));
                            escaped = true;
                        }
                        Quaternion rotation = transform.localRotation;
                        if (NonFinite(rotation.x) ||
                            NonFinite(rotation.y) ||
                            NonFinite(rotation.z) ||
                            NonFinite(rotation.w))
                        {
                            transform.localRotation =
                                Quaternion.identity;
                            escaped = true;
                        }
                    }
                    else if (component is Canvas nestedCanvas)
                    {
                        if (nestedCanvas.gameObject != ownGo)
                        {
                            if (nestedCanvas.enabled)
                            {
                                nestedCanvas.enabled = false;
                                escaped = true;
                            }
                        }
                        else if (NonFinite(
                                     nestedCanvas
                                         .referencePixelsPerUnit))
                        {
                            // PPU próprio NaN/∞ posto depois da
                            // instalação envenena o cálculo de
                            // pixels-por-unidade dos sprites do
                            // batch: volta ao padrão 100.
                            nestedCanvas.referencePixelsPerUnit =
                                100f;
                            escaped = true;
                        }
                    }
                    else if (component is BaseRaycaster raycaster)
                    {
                        // Graphic/Physics/Physics2D: toque é do
                        // Canvas raiz/cena, nunca do elemento só
                        // visual (raycaster físico roubaria toque
                        // da cena atrás do menu).
                        if (raycaster.enabled)
                        {
                            raycaster.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is EventSystem ||
                             component is BaseInputModule)
                    {
                        var inputBehaviour = (Behaviour)component;
                        if (inputBehaviour.enabled)
                        {
                            inputBehaviour.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is CanvasScaler scaler)
                    {
                        if (scaler.enabled)
                        {
                            scaler.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is CanvasGroup group)
                    {
                        // Grupo duplicado no próprio elemento entra
                        // igual ao descendente: ele também multiplica
                        // dentro do sub-canvas por fora do produto.
                        // O setter do CanvasGroup satura finito/∞ em
                        // [0,1] e NaN passa (Clamp01(NaN) = NaN), mas
                        // alpha desserializado (prefab/cena) entra
                        // direto no campo sem passar pelo setter:
                        // alpha=2 fura o fade pela metade igual a
                        // color.a=2, e negativo/∞ é blending
                        // indefinido. Satura igual ao ancestral
                        // (NaN→0 fail-closed, resto Clamp01).
                        float groupAlpha = group.alpha;
                        bool badGroupAlpha = float.IsNaN(groupAlpha) ||
                            groupAlpha < 0f || groupAlpha > 1f;
                        if (group != m_Group &&
                            (group.ignoreParentGroups || badGroupAlpha))
                        {
                            group.ignoreParentGroups = false;
                            if (badGroupAlpha)
                                group.alpha =
                                    SanitizeAlpha(groupAlpha);
                            escaped = true;
                        }
                    }
                    else if (component is Graphic graphic)
                    {
                        if (graphic.raycastTarget)
                        {
                            graphic.raycastTarget = false;
                            escaped = true;
                        }
                        // maskable=false escapa do recorte do Mask
                        // ancestral dentro do elemento (ex.: fora do
                        // MapClip do minimapa) mesmo com o produto
                        // certo — mesmo vazamento que o AddImage já
                        // corrige na criação. Sem Mask ancestral,
                        // maskable=true não muda o desenho.
                        if (graphic is MaskableGraphic maskableGraphic &&
                            !maskableGraphic.maskable)
                        {
                            maskableGraphic.maskable = true;
                            escaped = true;
                        }
                        // isMaskingGraphic ligado sem Mask irmã
                        // ligada é o outro desvio do stencil: o
                        // GetModifiedMaterial do MaskableGraphic
                        // devolve o material cru (sem clone
                        // recortado) p/ quem se declara gráfico da
                        // própria Mask, então o gráfico desenhava
                        // fora do recorte do Mask ancestral (ex.:
                        // fora do MapClip) com maskable=true e
                        // material do contrato — nenhum dos dois
                        // testes acima pegava. Legítimo só com Mask
                        // irmã LIGADA (é ela quem liga a flag no
                        // OnEnable e desliga no OnDisable; religar a
                        // Mask religa a flag sozinha). Todas as
                        // Masks irmãs entram (duplicada desligada na
                        // frente de uma ligada não pode derrubar o
                        // gráfico do MapClip). Só quem tem a flag
                        // paga a busca; buffer reutilizável, sem
                        // alocação quente.
                        if (graphic is MaskableGraphic maskingGraphic &&
                            maskingGraphic.isMaskingGraphic)
                        {
                            bool legitMasking = false;
                            component.GetComponents(s_MaskBuffer);
                            for (int maskIndex = 0;
                                 maskIndex < s_MaskBuffer.Count;
                                 maskIndex++)
                            {
                                Mask siblingMask =
                                    s_MaskBuffer[maskIndex];
                                if (siblingMask != null &&
                                    siblingMask.enabled)
                                    legitMasking = true;
                            }
                            s_MaskBuffer.Clear();
                            if (!legitMasking)
                            {
                                maskingGraphic.isMaskingGraphic =
                                    false;
                                escaped = true;
                            }
                        }
                        // Material custom posto depois da instalação:
                        // shader que ignora a cor do vértice ignora o
                        // alpha do grupo interno e desenha cheio
                        // sobre o menu com o produto em 0 — mesmo
                        // vazamento que a validação recusa na
                        // instalação e o AddImage/AddText limpam na
                        // criação. Volta ao material padrão do uGUI;
                        // se o custom vem da fonte do Text, troca a
                        // fonte pela builtin; se ainda assim não
                        // sara (materialForRendering de Graphic
                        // custom ou de IMaterialModifier estranho,
                        // que material nulo não desliga), desabilita
                        // o gráfico — fail-closed
                        // em vez de logar e deixar vazando. Gráfico já
                        // desabilitado não desenha e não entra (senão
                        // o escape incurável marcaria toda passada).
                        // O callback do modifier/getter virtual pode
                        // destruir o gráfico (ou o espelho/elemento)
                        // no meio da conferência: revalidar o
                        // fake-null antes de cada toque seguinte —
                        // sem isso o graphic.material/color lançava,
                        // a passada abortava inteira e o escape
                        // repetia todo frame. escaped=true força a
                        // passada seguinte p/ o que o callback postou
                        // (e p/ a neutralização deferida do OnDestroy
                        // do espelho, se foi ele o destruído).
                        if (graphic.enabled &&
                            HudTheme.HasCustomMaterial(graphic))
                        {
                            if (graphic == null)
                            {
                                escaped = true;
                                continue;
                            }
                            graphic.material = null;
                            if (graphic != null &&
                                HudTheme.HasCustomMaterial(graphic) &&
                                graphic != null &&
                                graphic is Text textGraphic &&
                                graphic.GetType() == typeof(Text))
                                textGraphic.font = HudTheme.Font;
                            if (graphic != null &&
                                HudTheme.HasCustomMaterial(graphic) &&
                                graphic != null)
                                // OnDisable do gráfico pode destruir
                                // gráfico/espelho/elemento: a guarda
                                // logo abaixo cobre o toque seguinte.
                                graphic.enabled = false;
                            escaped = true;
                        }
                        if (graphic == null)
                        {
                            escaped = true;
                            continue;
                        }
                        // O mesmo callback pode ter envenenado o
                        // que esta passada já varreu neste gráfico:
                        // raycastTarget/maskable religados e
                        // alpha/cor do CanvasRenderer fora de [0,1]
                        // (o ramo dele pode ter rodado antes deste,
                        // conforme a ordem dos componentes) — com o
                        // material do contrato o HasCustomMaterial
                        // volta falso, nada marcava escaped e o
                        // batch deste frame desenhava a 2× o produto
                        // (e de novo no frame seguinte, porque o
                        // modifier roda em toda varredura). Rechecar
                        // depois do callback fecha o frame; bool/
                        // struct, sem alocação quente.
                        if (graphic.enabled)
                        {
                            if (graphic.raycastTarget)
                            {
                                graphic.raycastTarget = false;
                                escaped = true;
                            }
                            if (graphic is MaskableGraphic
                                    recheckMaskable &&
                                !recheckMaskable.maskable)
                            {
                                recheckMaskable.maskable = true;
                                escaped = true;
                            }
                            if (graphic == null)
                            {
                                escaped = true;
                                continue;
                            }
                            CanvasRenderer graphicRenderer =
                                graphic.canvasRenderer;
                            if (graphicRenderer != null)
                            {
                                float graphicAlpha =
                                    graphicRenderer.GetAlpha();
                                if (float.IsNaN(graphicAlpha) ||
                                    graphicAlpha < 0f ||
                                    graphicAlpha > 1f)
                                {
                                    graphicRenderer.SetAlpha(
                                        SanitizeAlpha(graphicAlpha));
                                    escaped = true;
                                }
                                Color graphicColor =
                                    graphicRenderer.GetColor();
                                if (NeedsSanitize(graphicColor))
                                {
                                    graphicRenderer.SetColor(
                                        HudTheme.SanitizeColor(
                                            graphicColor));
                                    escaped = true;
                                }
                            }
                        }
                        Color color = graphic.color;
                        if (graphic == null)
                        {
                            escaped = true;
                            continue;
                        }
                        // Alpha fora de [0,1] entra igual ao NaN/∞:
                        // ele multiplica por fora do produto do
                        // grupo interno (color.a=2 fura o fade de
                        // menu/loading pela metade). RGB finito
                        // > 1 continua valendo (HDR, ver
                        // SanitizeColor) e não dispara a escrita.
                        if (NeedsSanitize(color))
                        {
                            graphic.color =
                                HudTheme.SanitizeColor(color);
                            escaped = true;
                            // Setter virtual pode ter destruído o
                            // gráfico: o ramo Image/RawImage/Text
                            // abaixo não toca fake-null.
                            if (graphic == null) continue;
                        }
                        // NaN/∞ próprio de cada gráfico também gera
                        // vértice/UV NaN dentro do batch: fillAmount
                        // NaN passa pelo setter (Clamp01(NaN)=NaN),
                        // uvRect, lineSpacing e
                        // pixelsPerUnitMultiplier nem setter
                        // saneador têm. Fail-closed sem esconder o
                        // que o grupo já gateia: fill satura (NaN→0),
                        // uvRect zera o canal ruim e lineSpacing/
                        // pixelsPerUnitMultiplier voltam ao padrão 1.
                        if (graphic is Image image)
                        {
                            // Sprite com pixelsPerUnit/rect NaN/∞
                            // (Sprite.Create com conta quebrada)
                            // gera dimensão de desenho NaN mesmo com
                            // fill/multiplier saneados: vértice NaN
                            // no batch. Sem sprite, invisível.
                            Sprite sprite = image.sprite;
                            if (sprite != null &&
                                (NonFinite(sprite.pixelsPerUnit) ||
                                 sprite.pixelsPerUnit <= 0f ||
                                 NonFinite(sprite.rect.width) ||
                                 NonFinite(sprite.rect.height)))
                            {
                                image.sprite = null;
                                escaped = true;
                            }
                            float fill = image.fillAmount;
                            if (float.IsNaN(fill) || fill < 0f ||
                                fill > 1f)
                            {
                                image.fillAmount =
                                    SanitizeAlpha(fill);
                                escaped = true;
                            }
                            // ≤ 0 idem: entra no denominador das
                            // dimensões de desenho (0 = ∞).
                            if (NonFinite(
                                    image.pixelsPerUnitMultiplier) ||
                                image.pixelsPerUnitMultiplier <= 0f)
                            {
                                image.pixelsPerUnitMultiplier = 1f;
                                escaped = true;
                            }
                        }
                        else if (graphic is RawImage rawImage)
                        {
                            Rect uv = rawImage.uvRect;
                            if (NonFinite(uv.x) || NonFinite(uv.y) ||
                                NonFinite(uv.width) ||
                                NonFinite(uv.height))
                            {
                                rawImage.uvRect = new Rect(
                                    HudTheme.Finite(uv.x),
                                    HudTheme.Finite(uv.y),
                                    HudTheme.Finite(uv.width),
                                    HudTheme.Finite(uv.height));
                                escaped = true;
                            }
                        }
                        else if (graphic is Text text &&
                                 NonFinite(text.lineSpacing))
                        {
                            text.lineSpacing = 1f;
                            escaped = true;
                        }
                    }
                    else if (component is Selectable selectable)
                    {
                        if (selectable.enabled)
                        {
                            selectable.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is Renderer renderer)
                    {
                        // Mesh/Sprite/Particle/Line/Trail: desenho
                        // fora do uGUI, o alpha do grupo interno não
                        // multiplica nada aqui — sobre menu/loading
                        // sairia cheio com o produto em 0.
                        // CanvasRenderer não é Renderer e não cai aqui.
                        if (renderer.enabled)
                        {
                            renderer.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is LODGroup lodGroup)
                    {
                        // LODGroup NÃO é Behaviour (herda direto de
                        // Component, com enabled próprio): o cast
                        // p/ Behaviour que este ramo fazia lançava
                        // InvalidCastException, abortava a varredura
                        // no meio — Renderer/Camera/Light depois dele
                        // no buffer não eram desligados e o
                        // ApplyAlpha nem chegava a escrever o alpha
                        // — e vazava tudo sobre o menu. Ramo próprio,
                        // sem cast: religaria um Renderer descendente
                        // no culling, depois desta varredura.
                        if (lodGroup.enabled)
                        {
                            lodGroup.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is Camera ||
                             component is Light ||
                             component is LensFlare ||
                             component is Projector ||
                             component is ReflectionProbe ||
                             component is Skybox ||
                             component is FlareLayer ||
                             component is LightProbeProxyVolume)
                    {
                        // Desenho/iluminação fora do uGUI não passa
                        // pelo alpha do grupo: Camera renderiza a
                        // cena, Light/LensFlare/Halo/FlareLayer/
                        // ReflectionProbe/LightProbeProxyVolume vazam
                        // flare/iluminação, Projector projeta
                        // material na cena e Skybox desenha o fundo
                        // — tudo sobre menu/loading igual a um
                        // Renderer. Estes são Behaviour: um
                        // desligamento só (LODGroup não é, ver o
                        // ramo acima).
                        var nonUiBehaviour = (Behaviour)component;
                        if (nonUiBehaviour.enabled)
                        {
                            nonUiBehaviour.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is CanvasRenderer canvasRenderer)
                    {
                        // Alpha/cor próprios do CanvasRenderer
                        // multiplicam por fora do produto do grupo
                        // interno igual a color.a: SetAlpha(2) fura
                        // o fade pela metade e NaN é blending
                        // indefinido (0 do grupo × NaN = NaN).
                        // Valor em [0,1] (fade legítimo) e RGB
                        // finito > 1 (HDR) não disparam escrita.
                        float rendererAlpha = canvasRenderer.GetAlpha();
                        if (float.IsNaN(rendererAlpha) ||
                            rendererAlpha < 0f || rendererAlpha > 1f)
                        {
                            canvasRenderer.SetAlpha(
                                SanitizeAlpha(rendererAlpha));
                            escaped = true;
                        }
                        Color rendererColor = canvasRenderer.GetColor();
                        if (NeedsSanitize(rendererColor))
                        {
                            canvasRenderer.SetColor(
                                HudTheme.SanitizeColor(rendererColor));
                            escaped = true;
                        }
                        // CanvasRenderer sem Graphic irmão ligado
                        // mas com mesh/material: mesh própria
                        // (SetMesh) desenhando no batch por fora do
                        // contrato de cor/alpha do gráfico — shader
                        // que ignora a cor do vértice ignora o alpha
                        // do grupo interno, igual ao material custom
                        // do gráfico. Graphic desabilitado não
                        // reconstrói nem limpa o renderer, então
                        // mesh manual nele desenha igual ao sem
                        // gráfico. Qualquer slot conta, não só o 0
                        // (submesh desenha o slot 1 com o 0 nulo).
                        // Limpa a mesh e os materiais; alpha/cor já
                        // foram saneados acima p/ o que restar.
                        bool hasGraphic =
                            component.TryGetComponent<Graphic>(
                                out Graphic siblingGraphic);
                        if (!hasGraphic || !siblingGraphic.enabled)
                        {
                            if (canvasRenderer.GetMesh() != null ||
                                HudTheme.HasAnyCanvasRendererMaterial(
                                    canvasRenderer) ||
                                HudTheme
                                    .HasDisallowedCanvasRendererPopMaterial(
                                        canvasRenderer))
                            {
                                canvasRenderer.Clear();
                                canvasRenderer.materialCount = 0;
                                canvasRenderer.popMaterialCount = 0;
                                escaped = true;
                            }
                        }
                        else
                        {
                            // Material posto direto no renderer
                            // (SetMaterial manual) fica no batch até
                            // um rebuild que talvez nunca venha se o
                            // gráfico não sujar: slot fora do
                            // contrato sai e o gráfico suja p/ o
                            // rebuild deste frame repor o material
                            // certo (padrão/stencil/ETC1/fonte).
                            bool badSlot = false;
                            for (int slot = 0;
                                 slot < canvasRenderer.materialCount;
                                 slot++)
                            {
                                Material slotMaterial =
                                    canvasRenderer.GetMaterial(slot);
                                if (slotMaterial != null &&
                                    !HudTheme
                                        .IsAllowedRenderingMaterial(
                                            slotMaterial))
                                {
                                    canvasRenderer.SetMaterial(
                                        null, slot);
                                    badSlot = true;
                                }
                            }
                            // Slot de pop idem: com Mask ligado o
                            // hasPopInstruction é legítimo e não
                            // cai abaixo, então um SetPopMaterial
                            // manual (shader que ignora o alpha,
                            // ou _ColorMask cheio) desenharia a
                            // mesh do Mask como quad visível sobre
                            // o menu com o produto em 0. Sai o slot
                            // e o SetAllDirty abaixo faz o Mask
                            // repor o unmask legítimo (_ColorMask=0)
                            // no rebuild deste frame.
                            for (int slot = 0;
                                 slot < canvasRenderer.popMaterialCount;
                                 slot++)
                            {
                                Material popMaterial =
                                    canvasRenderer.GetPopMaterial(slot);
                                if (popMaterial != null &&
                                    !HudTheme.IsAllowedPopMaterial(
                                        popMaterial))
                                {
                                    canvasRenderer.SetPopMaterial(
                                        null, slot);
                                    badSlot = true;
                                }
                            }
                            if (badSlot)
                            {
                                siblingGraphic.SetAllDirty();
                                escaped = true;
                            }
                        }
                        // Softness de clip NaN/∞ manual: o shader
                        // de recorte com NaN deixa o fragmento
                        // passar/alfa NaN, vazando p/ fora da área
                        // recortada igual ao padding NaN do
                        // RectMask2D. Finito é o softness legítimo.
                        Vector2 softness =
                            canvasRenderer.clippingSoftness;
                        if (NonFinite(softness.x) ||
                            NonFinite(softness.y))
                        {
                            canvasRenderer.clippingSoftness =
                                Vector2.zero;
                            escaped = true;
                        }
                        // Pop manual sem Mask ligado no mesmo
                        // GameObject desmonta a pilha de stencil do
                        // batch: gráfico seguinte escapa do recorte
                        // do Mask. Com Mask ligado e gráfico ligado
                        // é o caminho normal dele.
                        bool legitMask = hasGraphic &&
                            siblingGraphic.enabled &&
                            component.TryGetComponent<Mask>(
                                out Mask siblingMask) &&
                            siblingMask.enabled;
                        if (!legitMask &&
                            canvasRenderer.hasPopInstruction)
                        {
                            canvasRenderer.hasPopInstruction = false;
                            escaped = true;
                        }
                        // Rect clipping manual sem RectMask2D ligado
                        // em ancestral dentro do elemento: retângulo
                        // NaN posto via EnableRectClipping não tem
                        // getter p/ sanear — desliga o clip. Com
                        // RectMask2D ancestral é o clip legítimo
                        // (padding dele já saneado no ramo próprio).
                        if (canvasRenderer.hasRectClipping &&
                            !HasEnabledRectMaskAncestor(
                                component.transform, ownGo))
                        {
                            canvasRenderer.DisableRectClipping();
                            escaped = true;
                        }
                    }
                    else if (component is Shadow shadow)
                    {
                        // Outline herda daqui. effectColor NaN/∞ ou
                        // alpha fora de [0,1] entra nos vértices da
                        // sombra/contorno sem passar pela cor do
                        // gráfico saneada acima; effectDistance
                        // NaN/∞ idem, deslocando os vértices p/ NaN.
                        Color effectColor = shadow.effectColor;
                        if (NeedsSanitize(effectColor))
                        {
                            shadow.effectColor =
                                HudTheme.SanitizeColor(effectColor);
                            escaped = true;
                        }
                        if (NonFinite(shadow.effectDistance))
                        {
                            shadow.effectDistance = HudTheme.Finite(
                                shadow.effectDistance);
                            escaped = true;
                        }
                    }
                    else if (component is RectMask2D rectMask)
                    {
                        // padding NaN/∞ gera retângulo de recorte
                        // NaN: a comparação de clip no shader com
                        // NaN é falsa e o fragmento passa — o
                        // gráfico vaza p/ fora da área recortada
                        // mesmo com o produto certo. Finito (inclusive
                        // negativo, que expande) passa intacto.
                        Vector4 padding = rectMask.padding;
                        if (NonFinite(padding.x) ||
                            NonFinite(padding.y) ||
                            NonFinite(padding.z) ||
                            NonFinite(padding.w))
                        {
                            rectMask.padding = new Vector4(
                                HudTheme.Finite(padding.x),
                                HudTheme.Finite(padding.y),
                                HudTheme.Finite(padding.z),
                                HudTheme.Finite(padding.w));
                            escaped = true;
                        }
                    }
                    else if (component is LayoutElement layoutElement)
                    {
                        // NaN/∞ de layout repoisona o RectTransform
                        // no rebuild de layout, que roda DEPOIS
                        // desta varredura (willRenderCanvases):
                        // sanear só o sizeDelta não fechava. Canal
                        // ruim volta ao sentinela -1 (ignorado).
                        if (NonFinite(layoutElement.minWidth))
                        {
                            layoutElement.minWidth = -1f;
                            escaped = true;
                        }
                        if (NonFinite(layoutElement.minHeight))
                        {
                            layoutElement.minHeight = -1f;
                            escaped = true;
                        }
                        if (NonFinite(layoutElement.preferredWidth))
                        {
                            layoutElement.preferredWidth = -1f;
                            escaped = true;
                        }
                        if (NonFinite(layoutElement.preferredHeight))
                        {
                            layoutElement.preferredHeight = -1f;
                            escaped = true;
                        }
                        if (NonFinite(layoutElement.flexibleWidth))
                        {
                            layoutElement.flexibleWidth = -1f;
                            escaped = true;
                        }
                        if (NonFinite(layoutElement.flexibleHeight))
                        {
                            layoutElement.flexibleHeight = -1f;
                            escaped = true;
                        }
                    }
                    else if (component is AspectRatioFitter fitter)
                    {
                        // aspectRatio NaN/∞/≤0 idem: o fitter escreve
                        // tamanho NaN no rebuild. Desabilita (o
                        // tamanho atual, já saneado, fica) em vez de
                        // inventar uma razão.
                        float aspect = fitter.aspectRatio;
                        if ((NonFinite(aspect) || aspect <= 0f) &&
                            fitter.enabled)
                        {
                            fitter.enabled = false;
                            escaped = true;
                        }
                    }
                    else if (component is
                             HorizontalOrVerticalLayoutGroup layoutGroup)
                    {
                        if (NonFinite(layoutGroup.spacing))
                        {
                            layoutGroup.spacing = 0f;
                            escaped = true;
                        }
                    }
                    else if (component is GridLayoutGroup gridGroup)
                    {
                        if (NonFinite(gridGroup.cellSize))
                        {
                            gridGroup.cellSize = HudTheme.Finite(
                                gridGroup.cellSize);
                            escaped = true;
                        }
                        if (NonFinite(gridGroup.spacing))
                        {
                            gridGroup.spacing = HudTheme.Finite(
                                gridGroup.spacing);
                            escaped = true;
                        }
                    }
                    else if (component is Mask ||
                             component is ContentSizeFitter)
                    {
                        // Componente uGUI comum da subárvore (Mask do
                        // MapClip) fora das guardas acima: não é
                        // visual não-uGUI da lista por nome, e pular
                        // aqui evita o lookup por nome a cada
                        // varredura.
                    }
                    else if (component is Behaviour behaviour &&
                             HudTheme.IsNonUiVisualByName(component))
                    {
                        // Terrain/VideoPlayer/VisualEffect/UIDocument/
                        // Volume posto depois da instalação: visual fora do
                        // batch, sem referência de módulo aqui (ver
                        // HudTheme.IsNonUiVisualByName).
                        if (behaviour.enabled)
                        {
                            behaviour.enabled = false;
                            escaped = true;
                        }
                    }
                }
            }
            finally
            {
                m_SubtreeBuffer.Clear();
                m_Neutralizing = false;
            }
            // Log uma vez por episódio: a passada de repetição
            // limpa não rearma o log (senão dono que religa o
            // escape todo frame inundaria o console); só uma
            // varredura nova (pass 0) limpa rearma. Elemento
            // destruído no meio da passada não loga (name/contexto
            // fake-null lançaria) — a neutralização já aconteceu.
            if (!escaped && pass == 0)
            {
                m_DescendantEscapeLogged = false;
            }
            else if (escaped && !m_DescendantEscapeLogged &&
                     ownGo != null)
            {
                m_DescendantEscapeLogged = true;
                Debug.LogError("[HudMobile] HudDynamicCanvas em '" +
                    ownGo.name + "': escape descendente posto depois " +
                    "da instalação neutralizado (Canvas/raycaster/" +
                    "CanvasScaler/Selectable/Renderer/Camera/Light/" +
                    "LensFlare/Projector/LODGroup/ReflectionProbe/" +
                    "Skybox/Halo/FlareLayer/LightProbeProxyVolume/" +
                    "Terrain/VideoPlayer/VisualEffect/UIDocument/" +
                    "Light2D/DecalProjector/Volume/EventSystem/" +
                    "input module desabilitado, ignoreParentGroups/" +
                    "raycastTarget/maskable=false/isMaskingGraphic " +
                    "sem Mask irmã ligada/material custom " +
                    "(gráfico, fonte, materialForRendering, slot " +
                    "ou material de pop do CanvasRenderer)/mesh " +
                    "manual/pop/clip " +
                    "manual corrigido ou alpha/cor NaN ou " +
                    "fora de [0,1] de grupo, gráfico ou " +
                    "CanvasRenderer, ou NaN/∞ em transform/Shadow/" +
                    "Image/RawImage/Text/RectMask2D/layout/sprite, " +
                    "zerado/saturado) p/ não vazar sobre o menu. " +
                    "Corrija a origem: sub-canvas dinâmico é só " +
                    "visual, sem Canvas/raycaster/scaler/Selectable/" +
                    "Renderer/Camera/Light e afins descendente, sem " +
                    "grupo que ignore os pais e sem alpha/cor/" +
                    "transform/layout NaN ou fora de [0,1].",
                    ownGo);
            }
            // Reentrada ou escape neutralizado nesta passada: o
            // snapshot era de antes dos callbacks de OnDisable,
            // então varre de novo já com o escape que um callback
            // religou/postou — ainda antes de qualquer frame
            // renderizar (e, no OnDestroy, antes de o espelho
            // sumir de vez). Elemento destruído não varre mais.
            bool again = m_NeutralizeAgain || escaped;
            m_NeutralizeAgain = false;
            if (again && pass < 3 && ownGo != null)
                NeutralizeDescendantEscapes(pass + 1, ownGo);
        }

        // RectMask2D ligado em ancestral estrito dentro do
        // elemento (o clip dele vale p/ descendentes, não p/ o
        // gráfico do próprio GameObject dele). Sobe só até o
        // elemento: recorte acima dele não atravessa o sub-canvas
        // e o alpha já zera nesse caso.
        private static bool HasEnabledRectMaskAncestor(
            Transform transform, GameObject ownGo)
        {
            for (Transform ancestor = transform.parent;
                 ancestor != null; ancestor = ancestor.parent)
            {
                if (ancestor.TryGetComponent<RectMask2D>(
                        out RectMask2D rectMask) &&
                    rectMask.enabled)
                    return true;
                if (ancestor.gameObject == ownGo)
                    return false;
            }
            return false;
        }

        // NaN ou ±∞: o domínio que o Finite do HudTheme zera e que
        // envenena matriz/vértice/UV. Struct, sem alocação, caminho
        // da varredura (LateUpdate + willRenderCanvases).
        private static bool NonFinite(float value) =>
            float.IsNaN(value) || float.IsInfinity(value);

        private static bool NonFinite(Vector2 value) =>
            NonFinite(value.x) || NonFinite(value.y);

        private static bool NonFinite(Vector3 value) =>
            NonFinite(value.x) || NonFinite(value.y) ||
            NonFinite(value.z);

        // Cor que o SanitizeColor mudaria: RGB NaN/∞ ou alpha
        // NaN/fora de [0,1] (alpha ±∞ cai no fora de [0,1]). RGB
        // finito > 1 (HDR) não dispara — ver SanitizeColor.
        private static bool NeedsSanitize(Color color) =>
            float.IsNaN(color.r) || float.IsNaN(color.g) ||
            float.IsNaN(color.b) || float.IsNaN(color.a) ||
            float.IsInfinity(color.r) ||
            float.IsInfinity(color.g) ||
            float.IsInfinity(color.b) ||
            color.a < 0f || color.a > 1f;
    }
}
