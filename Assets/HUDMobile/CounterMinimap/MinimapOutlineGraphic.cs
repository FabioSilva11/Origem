using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Origem.HudMobile.CounterMinimap
{
    /// <summary>
    /// Contornos em linhas da geometria do cenário sobre o preenchimento do
    /// minimapa (fase 2): a referência é uma planta em linhas claras sobre
    /// fundo azul-marinho translúcido, e a fase 1 entregava blocos sólidos
    /// (a maior divergência visual). Em vez de um shader de detecção de
    /// bordas (não dá para validar sem o Editor e um erro de UV/compilação
    /// só apareceria na captura), os contornos são desenhados como malha de
    /// UI: para cada MeshRenderer do cenário, o retângulo da sua caixa
    /// envolvente (bounds) vista de cima vira 4 linhas finas. Peças
    /// axis-aligned (paredes, plataformas, pisos, escadas do cenário) dão
    /// exatamente a planta em linhas da referência, inclusive linhas
    /// internas (peças sob o teto aparecem como cômodos). Peças giradas na
    /// diagonal têm a caixa um pouco maior que a silhueta — limitação
    /// assumida, sem falsear posição: a caixa é a real do objeto.
    ///
    /// Custo/alocação: só vértices (16 por retângulo, poucas centenas de
    /// peças), reconstruídos no mesmo tique da RenderTexture e com o
    /// mesmo centro de vista, então linhas e preenchimento nunca
    /// desalinham. UpdateGeometry é próprio: um VertexHelper e uma Mesh
    /// da instância são criados uma vez e reutilizados em todos os
    /// rebuilds, e a capacidade das listas do helper é pré-aquecida para
    /// o teto de retângulos da lista (no SetRenderers, refresh de cena,
    /// fora do caminho quente; e conferida por um compare de int no
    /// OnPopulateMesh, para lista que cresceu no lugar sem SetRenderers
    /// também não realocar no meio do rebuild) — no rebuild em si nada
    /// aloca no heap gerenciado: laço por índice sobre a lista da view,
    /// structs e listas com capacidade já retida (Clear não encolhe).
    /// UpdateMaterial roda só quando o material suja (enable/hierarquia/
    /// troca de material), nunca por frame nem no tique de geometria, e
    /// usa materialForRendering: a lista de IMaterialModifier vem do
    /// ListPool da uGUI e o material de stencil fica em cache no
    /// StencilMaterial, então também não aloca em regime.
    ///
    /// Recorte/magenta: herda de MaskableGraphic (não de Graphic) e o
    /// UpdateMaterial passa pelo materialForRendering, que é quem aplica
    /// o stencil da Mask de cantos arredondados do painel — com Graphic
    /// puro as linhas vazavam quadradas para fora do recorte. O maskable
    /// é forçado ligado e o isMaskingGraphic forçado desligado (este é
    /// o outro desvio do stencil: gráfico "da própria Mask" não recebe
    /// clone recortado), em OnEnable, UpdateMaterial e no próprio
    /// GetModifiedMaterial; os quads ainda são contidos geometricamente
    /// no rect do elemento, então nem Mask ausente/quebrada deixa linha
    /// vazar do painel. Material sem as propriedades de stencil que o
    /// StencilMaterial exige também não passa: sem elas o Add devolve o
    /// material cru (linha vazando dos cantos) e ainda loga warning com
    /// concatenação de string a cada atualização. E o material FINAL é
    /// conferido valor a valor quando há Mask acima (um IMaterialModifier
    /// depois deste na cadeia poderia devolver material sem stencil, ou
    /// com writeMask sujando o stencil dos irmãos): divergiu, não
    /// desenha. Linha sólida: alfa de vértice 255 sempre e espessura
    /// mínima de tela por eixo, com teto de dobro da de referência
    /// (escala minúscula não vira painel sólido). Material ausente,
    /// textura ausente ou
    /// shader quebrado/de erro/não suportado (o magenta clássico) não é
    /// entregue ao CanvasRenderer: materialCount 0 e a planta some, com
    /// preenchimento e seta intactos.
    ///
    /// Robustez: sem câmera do mapa a view não chama SetView (ou chama com
    /// vista inválida — zero/NaN/Infinity): a planta fica vazia, sem sujar
    /// vértices todo frame e sem vértice NaN na malha; rect com
    /// origem/extremo não-finito (pivô NaN/Infinity, tamanho válido)
    /// idem. Renderer destruído
    /// entre refreshes é pulado pelo teste de null do Unity, e chamar
    /// SetRenderers/SetView numa instância já destruída é no-op em vez de
    /// MissingReferenceException.
    /// </summary>
    public sealed class MinimapOutlineGraphic : MaskableGraphic
    {
        // Espessura da linha em px de referência (Canvas 1672×941): fina
        // como a da referência, mas visível sobre o preenchimento.
        private const float LineWidth = 1.4f;
        // Espessura mínima em px de tela (ver OnPopulateMesh).
        private const float MinLineScreenPx = 1.15f;
        // Teto da meia-espessura vinda do mínimo de tela: o dobro da
        // espessura de referência. Sem teto, escala minúscula num eixo
        // só (painel espremido na personalização) fazia a meia-espessura
        // explodir (0,575/escala; subnormal vira Infinity) e cada linha
        // virava o painel inteiro sólido no clip, apagando
        // preenchimento e planta. Abaixo de escala ~0,41 a linha volta
        // a ficar sub-pixel naquele eixo — planta proporcional vale
        // mais que linha sólida garantida num painel já ilegível.
        private const float MaxHalfLineWidth = LineWidth;
        // Props minúsculos (pickups, detalhes) viram pontinhos de ruído na
        // planta: só entra peça com pelo menos um lado >= 0,4 m.
        private const float MinFootprintSide = 0.4f;
        // Chão/água gigantes cobririam o painel inteiro com um retângulo
        // colado na borda (moldura duplicada): fora da planta. Plataformas
        // e pisos reais do cenário são bem menores que isso.
        private const float MaxFootprintSide = 60f;
        // 4 linhas × 4 vértices por retângulo; teto abaixo do limite de
        // 65.000 vértices do VertexHelper.FillMesh (que lança exceção):
        // cena absurda trunca a planta em vez de quebrar o rebuild.
        private const int VertsPerRect = 16;
        private const int MaxVerts = 64992; // 4.062 retângulos

        private List<Renderer> m_Renderers;
        private float m_CenterX;
        private float m_CenterZ;
        private float m_ViewWidth;
        private float m_ViewHeight;
        private bool m_HasView;

        // Buffers reutilizados entre rebuilds (criados uma vez, liberados
        // só no OnDestroy; OnDisable mantém para reativação sem realocar).
        private VertexHelper m_VertexHelper;
        private Mesh m_Mesh;
        private int m_WarmedVerts;

        // IDs das propriedades que o StencilMaterial exige e grava no
        // clone (mesma lista do Add da uGUI), resolvidos uma vez: os
        // testes HasProperty/GetFloat por ID não alocam string.
        private static readonly int StencilProp =
            Shader.PropertyToID("_Stencil");
        private static readonly int StencilOpProp =
            Shader.PropertyToID("_StencilOp");
        private static readonly int StencilCompProp =
            Shader.PropertyToID("_StencilComp");
        private static readonly int StencilReadMaskProp =
            Shader.PropertyToID("_StencilReadMask");
        private static readonly int StencilWriteMaskProp =
            Shader.PropertyToID("_StencilWriteMask");
        private static readonly int ColorMaskProp =
            Shader.PropertyToID("_ColorMask");

        // Cache do teste anti-magenta por identidade do shader: ler
        // shader.name aloca uma string gerenciada, e o UpdateMaterial
        // confere material + material final — sem o cache eram duas
        // strings por atualização de material. DOIS lugares, não um:
        // com um só, base e final com shaders diferentes (modifier que
        // troca o material) se expulsavam mutuamente e o nome era relido
        // (alocado) nos dois testes de toda atualização. Troca de shader
        // (referência diferente) reavalia; isSupported é relido sempre
        // (bool nativo, sem alocação). Shader que vira erro no lugar
        // (reimport no Editor, mesma referência) só é pego pela
        // revalidação periódica da view, que desliga o elemento.
        private Shader m_CheckedShaderA;
        private bool m_CheckedNameOkA;
        private bool m_HasCheckedShaderA;
        private Shader m_CheckedShaderB;
        private bool m_CheckedNameOkB;
        private bool m_HasCheckedShaderB;
        private bool m_ReplaceCheckedB;

        /// <summary>Lista de peças do cenário (dona: a view; aqui só leitura).</summary>
        public void SetRenderers(List<Renderer> renderers)
        {
            if (this == null) return; // destruído: sem MissingReference
            // Mesma referência também redesenha: a view muta a lista no
            // lugar e chama de novo para sinalizar conteúdo novo.
            m_Renderers = renderers;
            WarmCapacity(renderers != null ? renderers.Count : 0);
            SetVerticesDirty();
        }

        /// <summary>
        /// Centro e tamanho (em metros) da vista ortográfica que gerou o
        /// preenchimento exibido agora — chamar junto do Render() do mapa.
        /// Vista inválida (câmera ausente/destruída: tamanho zero ou valor
        /// não-finito) apaga a planta uma vez e não suja mais nada até uma
        /// vista válida voltar.
        /// </summary>
        public void SetView(float centerX, float centerZ, float viewWidth, float viewHeight)
        {
            if (this == null) return; // destruído: sem MissingReference
            bool valid = IsFinite(centerX) && IsFinite(centerZ) &&
                         IsFinite(viewWidth) && IsFinite(viewHeight) &&
                         viewWidth > 0f && viewHeight > 0f;
            if (!valid)
            {
                if (!m_HasView) return; // já sem vista: nada a apagar
                m_HasView = false;
                SetVerticesDirty();
                return;
            }
            if (m_HasView && centerX == m_CenterX && centerZ == m_CenterZ &&
                viewWidth == m_ViewWidth && viewHeight == m_ViewHeight)
                return; // parado: não reconstrói a malha à toa
            m_CenterX = centerX;
            m_CenterZ = centerZ;
            m_ViewWidth = viewWidth;
            m_ViewHeight = viewHeight;
            m_HasView = true;
            SetVerticesDirty();
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>
        /// Rebuild sem alocação: helper e mesh da instância reutilizados,
        /// sem o GetComponents(IMeshModifier) da Graphic base. Consequência
        /// assumida: um IMeshModifier (Shadow/Outline) neste GameObject
        /// seria ignorado — o módulo não põe nenhum aqui.
        /// </summary>
        protected override void UpdateGeometry()
        {
            CanvasRenderer renderer = canvasRenderer;
            if (renderer == null) return; // destruído: nada a desenhar

            if (m_VertexHelper == null)
            {
                m_VertexHelper = new VertexHelper();
                m_WarmedVerts = 0; // helper novo: capacidade a pré-aquecer
            }
            if (m_Mesh == null)
            {
                m_Mesh = new Mesh
                {
                    name = "MinimapOutline",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                m_Mesh.MarkDynamic(); // reescrita a cada tique do mapa
            }

            m_VertexHelper.Clear();
            RectTransform rt = rectTransform;
            if (rt != null)
            {
                Rect rect = rt.rect;
                if (rect.width >= 0f && rect.height >= 0f)
                    OnPopulateMesh(m_VertexHelper);
            }
            // Sem RectTransform/vista/renderers: mesh vazia (planta some,
            // preenchimento e seta continuam) em vez de NRE ou resíduo.
            m_VertexHelper.FillMesh(m_Mesh);
            renderer.SetMesh(m_Mesh);
        }

        protected override void OnEnable()
        {
            // Clip é requisito, não preferência: se algo desligou o
            // maskable (serializado/personalização), religa ANTES do
            // base registrar/recálculo de stencil, senão as linhas
            // vazam quadradas para fora dos cantos arredondados. Idem o
            // isMaskingGraphic: ligado (ex.: Mask posta neste mesmo
            // GameObject, que marca o gráfico dela assim), o
            // GetModifiedMaterial pula o clone de stencil por completo
            // e a planta vaza dos cantos mesmo com maskable ligado —
            // este elemento nunca é o gráfico de uma Mask.
            if (!maskable) maskable = true;
            if (isMaskingGraphic) isMaskingGraphic = false;
            base.OnEnable();
        }

        /// <summary>
        /// Mesmo reparo no ponto exato em que o stencil é (ou não)
        /// aplicado: maskable desligado / isMaskingGraphic ligado entre
        /// um UpdateMaterial e outro não podem produzir material sem
        /// recorte por nenhum caminho de materialForRendering, nem por
        /// chamada externa a este método. O setter do maskable marca o
        /// recálculo de stencil, então a base já aplica o clone certo
        /// nesta mesma chamada; o do isMaskingGraphic não suja nada,
        /// mas o material entregue ao CanvasRenderer continua sendo o
        /// clone anterior até o próximo UpdateMaterial reparar de novo.
        /// </summary>
        public override Material GetModifiedMaterial(Material baseMaterial)
        {
            if (!maskable) maskable = true;
            if (isMaskingGraphic) isMaskingGraphic = false;
            return base.GetModifiedMaterial(baseMaterial);
        }

        /// <summary>
        /// Material com stencil, sem magenta e sem NRE. Precisa ser o
        /// materialForRendering (não o material cru): é ele que passa
        /// pelos IMaterialModifier, inclusive o GetModifiedMaterial da
        /// própria MaskableGraphic, que devolve o clone com o stencil da
        /// Mask de cantos arredondados — com o material cru as linhas
        /// vazavam para fora do recorte. Roda só com material sujo
        /// (enable/hierarquia/troca), nunca por frame: a lista de
        /// modifiers é do ListPool e o clone de stencil fica em cache.
        /// Antes e depois confere material/shader: ausente ou shader de
        /// erro (magenta) vira materialCount 0 = não desenha, em vez de
        /// entregar null/magenta ao CanvasRenderer. O nome do shader
        /// é lido uma vez por shader (cache por identidade, dois
        /// lugares para base e final não se expulsarem). A conferência
        /// da base roda ANTES do materialForRendering de propósito:
        /// material sem as propriedades de stencil faria o
        /// StencilMaterial.Add devolver o material cru sem recorte e
        /// logar warning (string concatenada) a cada atualização —
        /// barrado aqui, nem o vazamento nem o log acontecem. A do
        /// final pega modifier posterior que troque o material, e o
        /// IsStencilApplied confere os valores gravados no clone.
        /// </summary>
        protected override void UpdateMaterial()
        {
            CanvasRenderer renderer = canvasRenderer;
            if (renderer == null || !IsActive()) return;
            // Idem se desligarem com o elemento já ativo: o setter marca
            // recálculo de stencil, então o materialForRendering abaixo
            // já sai com o stencil desta mesma atualização (o
            // SetMaterialDirty do setter agenda só uma repetição).
            if (!maskable) maskable = true;
            if (isMaskingGraphic) isMaskingGraphic = false;

            if (!IsDrawableMaterial(material))
            {
                renderer.materialCount = 0;
                return;
            }
            Material mat = materialForRendering;
            if (!IsDrawableMaterial(mat) || !IsStencilApplied(mat))
            {
                renderer.materialCount = 0;
                return;
            }
            Texture texture = mainTexture;
            if (texture == null)
            {
                // Sem a textura branca da Graphic o shader amostaria o
                // _MainTex do material (ou nada): planta some em vez de
                // pintar com textura morta/magenta.
                renderer.materialCount = 0;
                return;
            }
            renderer.materialCount = 1;
            renderer.SetMaterial(mat, 0);
            renderer.SetTexture(texture);
        }

        private bool IsDrawableMaterial(Material mat)
        {
            if (mat == null) return false;
            Shader shader = mat.shader;
            if (shader == null) return false;
            // Shader presente mas não suportado na plataforma/variante
            // também renderiza magenta, com o nome original intacto —
            // o teste de nome sozinho não pegava esse caso.
            if (!shader.isSupported) return false;
            if (!IsShaderNameOk(shader)) return false;
            // Sem TODAS as propriedades que o StencilMaterial grava, o
            // clone de stencil não existe: o Add devolve o material cru
            // (sem recorte dos cantos) e loga warning alocando string.
            // Material de UI sem stencil não serve para este elemento —
            // some a planta, preenchimento e seta intactos. Por ID,
            // sem alocar.
            return mat.HasProperty(StencilProp) &&
                   mat.HasProperty(StencilOpProp) &&
                   mat.HasProperty(StencilCompProp) &&
                   mat.HasProperty(StencilReadMaskProp) &&
                   mat.HasProperty(StencilWriteMaskProp) &&
                   mat.HasProperty(ColorMaskProp);
        }

        private bool IsShaderNameOk(Shader shader)
        {
            if (m_HasCheckedShaderA &&
                ReferenceEquals(shader, m_CheckedShaderA))
                return m_CheckedNameOkA;
            if (m_HasCheckedShaderB &&
                ReferenceEquals(shader, m_CheckedShaderB))
                return m_CheckedNameOkB;
            // Shader removido do build / material quebrado cai no
            // InternalErrorShader, que renderiza magenta sólido.
            bool ok = shader.name != "Hidden/InternalErrorShader";
            if (!m_HasCheckedShaderA)
            {
                m_CheckedShaderA = shader;
                m_CheckedNameOkA = ok;
                m_HasCheckedShaderA = true;
            }
            else if (!m_HasCheckedShaderB)
            {
                m_CheckedShaderB = shader;
                m_CheckedNameOkB = ok;
                m_HasCheckedShaderB = true;
            }
            else if (m_ReplaceCheckedB)
            {
                // Terceiro shader em rotação: alterna a vítima para os
                // dois mais recentes (base e final) ficarem em cache.
                m_CheckedShaderB = shader;
                m_CheckedNameOkB = ok;
                m_ReplaceCheckedB = false;
            }
            else
            {
                m_CheckedShaderA = shader;
                m_CheckedNameOkA = ok;
                m_ReplaceCheckedB = true;
            }
            return ok;
        }

        /// <summary>
        /// O stencil esperado está de fato gravado no material final?
        /// Sem Mask acima (profundidade 0) não há o que aplicar e vale
        /// o clip geométrico ao rect. Com Mask, os valores têm de ser
        /// exatamente os que o GetModifiedMaterial da MaskableGraphic
        /// grava no clone — modifier posterior devolvendo o material
        /// cru (valores zerados do material base) ou clone adulterado
        /// (writeMask escrevendo no stencil dos irmãos, comp Always
        /// vazando dos cantos) vira materialCount 0. Profundidade acima
        /// de 8 não cabe no stencil buffer de 8 bits: o ID truncaria e
        /// o recorte seria o de outra Mask, então também não desenha.
        /// GetFloat por ID, sem alocar; as propriedades já foram
        /// conferidas pelo IsDrawableMaterial, então nada de log de
        /// propriedade ausente aqui.
        /// </summary>
        private bool IsStencilApplied(Material mat)
        {
            int depth = m_StencilValue;
            if (depth == 0) return true;
            if (depth < 0 || depth > 8) return false;
            float stencilId = (1 << depth) - 1;
            return mat.GetFloat(StencilProp) == stencilId &&
                   mat.GetFloat(StencilOpProp) ==
                       (float)StencilOp.Keep &&
                   mat.GetFloat(StencilCompProp) ==
                       (float)CompareFunction.Equal &&
                   mat.GetFloat(StencilReadMaskProp) == stencilId &&
                   mat.GetFloat(StencilWriteMaskProp) == 0f &&
                   mat.GetFloat(ColorMaskProp) ==
                       (float)ColorWriteMask.All;
        }

        protected override void OnDestroy()
        {
            // Solta mesh/material do CanvasRenderer ANTES de destruir o
            // mesh: removido só o componente (GameObject vivo), o
            // renderer ficaria referenciando o mesh destruído.
            // GetComponent direto, NÃO a propriedade canvasRenderer: o
            // getter da Graphic faz AddComponent<CanvasRenderer> quando
            // nunca cacheou um (componente destruído antes do primeiro
            // enable, com o renderer já removido) — adicionar componente
            // dentro do OnDestroy é erro e deixaria um renderer órfão
            // num GameObject em destruição.
            CanvasRenderer renderer = GetComponent<CanvasRenderer>();
            if (renderer != null) renderer.Clear();
            base.OnDestroy();
            if (m_VertexHelper != null)
            {
                m_VertexHelper.Dispose(); // devolve as listas ao pool
                m_VertexHelper = null;
            }
            m_WarmedVerts = 0;
            if (m_Mesh != null)
            {
                Destroy(m_Mesh);
                m_Mesh = null;
            }
        }

        /// <summary>
        /// Pré-aquece a capacidade das listas do helper para o teto de
        /// vértices/índices desta lista de renderers, para o crescimento
        /// das listas acontecer aqui (refresh) e nunca num rebuild. Só
        /// cresce: cena menor depois mantém a capacidade já paga.
        /// </summary>
        private void WarmCapacity(int rendererCount)
        {
            int rects = rendererCount;
            int maxRects = MaxVerts / VertsPerRect;
            if (rects > maxRects) rects = maxRects;
            int neededVerts = rects * VertsPerRect;
            if (neededVerts <= m_WarmedVerts) return;

            if (m_VertexHelper == null)
            {
                m_VertexHelper = new VertexHelper();
                m_WarmedVerts = 0;
            }
            VertexHelper vh = m_VertexHelper;
            vh.Clear();
            for (int i = 0; i < neededVerts; i++)
                vh.AddVert(Vector3.zero, default(Color32), Vector2.zero);
            // 24 índices por retângulo = 8 triângulos.
            int triangles = rects * 8;
            for (int i = 0; i < triangles; i++)
                vh.AddTriangle(0, 0, 0);
            vh.Clear(); // capacidade fica; conteúdo dummy sai
            m_WarmedVerts = neededVerts;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (vh == null) return;
            vh.Clear();
            List<Renderer> renderers = m_Renderers;
            if (!m_HasView || renderers == null || renderers.Count == 0)
                return;

            RectTransform rt = rectTransform;
            if (rt == null) return;
            Rect rect = rt.rect;
            // Origem/extremos não-finitos também barram: pivô NaN ou
            // Infinity (personalização corrompida) mantém width/height
            // finitos e positivos — o teste de tamanho sozinho passava —
            // mas xMin/yMin viram NaN/Infinity e TODOS os vértices
            // saíam não-finitos, envenenando a malha (planta some e, em
            // alguns drivers, o batch do canvas inteiro pisca/some).
            // xMax/yMax conferidos à parte pegam a soma origem+tamanho
            // que transborda para Infinity mesmo com os dois finitos.
            // !(x > 0) também barra NaN de tamanho degenerado. Uma vez
            // por rebuild, fora do laço: nada aloca.
            if (!IsFinite(rect.xMin) || !IsFinite(rect.yMin) ||
                !IsFinite(rect.xMax) || !IsFinite(rect.yMax) ||
                !(rect.width > 0f) || !(rect.height > 0f)) return;
            // Lista que cresceu no lugar sem SetRenderers: pré-aquece aqui
            // (um compare de int quando já está quente) em vez de as
            // listas do helper realocarem no meio do laço.
            WarmCapacity(renderers.Count);
            vh.Clear(); // WarmCapacity pode ter mexido no mesmo helper
            Color32 lineColor = color;
            // Linha SÓLIDA: alfa do vértice sempre 255, mesmo se o
            // color vier translúcido — com alfa < 1 a linha lia
            // desbotada e arestas compartilhadas (desenhadas duas
            // vezes) brilhavam mais que as simples. A opacidade do
            // elemento continua valendo por fora (CanvasGroup).
            lineColor.a = 255;
            float halfX = LineWidth * 0.5f;
            float halfY = halfX;
            // Linha sólida em qualquer escala: pelo menos ~1,15 px de
            // tela POR EIXO. Abaixo disso a linha de 1,4 unidade vira
            // hairline sub-pixel e quebra/apaga conforme a posição
            // (tracejado fantasma); 1 px exato ainda reparte o alfa
            // entre duas fileiras conforme o offset sub-pixel, daí a
            // folga. lossyScale já inclui o scaleFactor do Canvas;
            // escala não-uniforme (personalização) pede mínimo por
            // eixo — só o X deixava a linha horizontal hairline com
            // scaleY pequeno. Escala degenerada/NaN mantém a de
            // referência naquele eixo. O módulo importa, não o sinal:
            // painel espelhado (lossy negativo, flip de personalização)
            // tem o mesmo tamanho de tela e caía no mínimo de referência,
            // voltando a hairline justamente no eixo espelhado.
            Vector3 lossy = rt.lossyScale;
            float scaleX = Mathf.Abs(lossy.x);
            if (scaleX > 0f && IsFinite(scaleX))
            {
                // Min também barra o Infinity da divisão por escala
                // subnormal: Min(Infinity, teto) = teto.
                float minHalfX = MinLineScreenPx * 0.5f / scaleX;
                if (halfX < minHalfX)
                    halfX = Mathf.Min(minHalfX, MaxHalfLineWidth);
            }
            float scaleY = Mathf.Abs(lossy.y);
            if (scaleY > 0f && IsFinite(scaleY))
            {
                float minHalfY = MinLineScreenPx * 0.5f / scaleY;
                if (halfY < minHalfY)
                    halfY = Mathf.Min(minHalfY, MaxHalfLineWidth);
            }
            float invViewWidth = 1f / m_ViewWidth;
            float invViewHeight = 1f / m_ViewHeight;

            int count = renderers.Count;
            for (int i = 0; i < count; i++)
            {
                if (vh.currentVertCount > MaxVerts - VertsPerRect) break;
                Renderer r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Bounds b = r.bounds;
                float sizeX = b.size.x;
                float sizeZ = b.size.z;
                // Bounds não-finito (peça degenerada): fora, sem NaN na
                // malha. IsFinite, não só ">= 0": Infinity passava no
                // teste negado e, num eixo só, virava linha atravessando
                // o painel inteiro a partir de uma peça degenerada.
                if (!IsFinite(sizeX) || !IsFinite(sizeZ) ||
                    sizeX < 0f || sizeZ < 0f) continue;
                if (sizeX < MinFootprintSide && sizeZ < MinFootprintSide) continue;
                if (sizeX > MaxFootprintSide && sizeZ > MaxFootprintSide) continue;

                // Mundo -> fração da vista (0..1), +Z (norte) para cima,
                // igual à câmera ortográfica e à seta.
                float uMin = (b.min.x - m_CenterX) * invViewWidth + 0.5f;
                float uMax = (b.max.x - m_CenterX) * invViewWidth + 0.5f;
                float vMin = (b.min.z - m_CenterZ) * invViewHeight + 0.5f;
                float vMax = (b.max.z - m_CenterZ) * invViewHeight + 0.5f;
                // Forma negada: NaN em qualquer fração também cai fora.
                if (!(uMax > 0f) || !(uMin < 1f) || !(vMax > 0f) || !(vMin < 1f))
                    continue; // fora da vista
                // Peça que cobre a vista inteira: as 4 arestas estão fora
                // da vista e o clamp abaixo desenharia uma moldura falsa
                // colada na borda do painel, sem informação nenhuma da
                // planta. O teto de 60 m não pega esse caso — a vista tem
                // ~18×17 m, então piso/plataforma de 19–60 m passava e
                // virava moldura duplicada permanente. Fora, igual ao
                // chão gigante; quem cobre um eixo só fica, porque as
                // arestas do outro eixo são verdadeiras e estão na vista.
                if (uMin <= 0f && uMax >= 1f && vMin <= 0f && vMax >= 1f)
                    continue;
                // Quem cobre UM eixo só (plataforma/piso de 30×10 m numa
                // vista de ~18×17 m) fica pelas arestas verdadeiras do
                // outro eixo, mas as duas arestas do eixo coberto estão
                // fora da vista: desenhá-las após o clamp punha linhas de
                // fechamento coladas nas DUAS bordas opostas do painel —
                // meia moldura falsa duplicada, permanente enquanto a
                // peça atravessa a vista. Suprime só esse par; peça
                // cortada num lado só mantém o fechamento daquele lado.
                bool spansWidth = uMin <= 0f && uMax >= 1f;
                bool spansHeight = vMin <= 0f && vMax >= 1f;
                // Peça cortada pela borda da vista: a linha fecha na borda
                // do painel, como construção cortada na planta da referência.
                uMin = Mathf.Clamp01(uMin);
                uMax = Mathf.Clamp01(uMax);
                vMin = Mathf.Clamp01(vMin);
                vMax = Mathf.Clamp01(vMax);

                float x0 = rect.xMin + uMin * rect.width;
                float x1 = rect.xMin + uMax * rect.width;
                float y0 = rect.yMin + vMin * rect.height;
                float y1 = rect.yMin + vMax * rect.height;
                if (x1 - x0 < 1f && y1 - y0 < 1f) continue; // sub-pixel

                // Horizontais são as arestas de vMin/vMax: fora quando a
                // peça cobre a altura toda; verticais idem para a largura.
                if (!spansHeight)
                {
                    AddLineClipped(vh, rect,
                        x0 - halfX, y0 - halfY, x1 + halfX, y0 + halfY, lineColor);
                    AddLineClipped(vh, rect,
                        x0 - halfX, y1 - halfY, x1 + halfX, y1 + halfY, lineColor);
                }
                if (!spansWidth)
                {
                    AddLineClipped(vh, rect,
                        x0 - halfX, y0 - halfY, x0 + halfX, y1 + halfY, lineColor);
                    AddLineClipped(vh, rect,
                        x1 - halfX, y0 - halfY, x1 + halfX, y1 + halfY, lineColor);
                }
            }
        }

        /// <summary>
        /// Clip geométrico ao rect do elemento, além do stencil da
        /// Mask (que cuida dos cantos arredondados): peça cortada pela
        /// borda da vista gerava quad meia-espessura para fora do
        /// painel, e sem Mask válida (ausente/quebrada) a linha vazava.
        /// O quad que cruza a borda é DESLOCADO para dentro mantendo a
        /// espessura/comprimento (desvio de no máximo meia espessura,
        /// só nas linhas de borda) em vez de cortado ao meio — cortar
        /// deixaria a linha de fechamento com metade da espessura,
        /// hairline justamente onde a construção é cortada na planta.
        /// Quad maior que o rect (peça cobrindo a vista inteira) é
        /// limitado ao rect. Sem alocação: só floats.
        /// </summary>
        private static void AddLineClipped(VertexHelper vh, Rect rect,
            float x0, float y0, float x1, float y1, Color32 color)
        {
            if (x1 - x0 >= rect.width)
            {
                x0 = rect.xMin;
                x1 = rect.xMax;
            }
            else
            {
                if (x0 < rect.xMin) { x1 += rect.xMin - x0; x0 = rect.xMin; }
                if (x1 > rect.xMax) { x0 -= x1 - rect.xMax; x1 = rect.xMax; }
            }
            if (y1 - y0 >= rect.height)
            {
                y0 = rect.yMin;
                y1 = rect.yMax;
            }
            else
            {
                if (y0 < rect.yMin) { y1 += rect.yMin - y0; y0 = rect.yMin; }
                if (y1 > rect.yMax) { y0 -= y1 - rect.yMax; y1 = rect.yMax; }
            }
            AddLine(vh, x0, y0, x1, y1, color);
        }

        private static void AddLine(VertexHelper vh,
            float x0, float y0, float x1, float y1, Color32 color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0, 0f), color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
