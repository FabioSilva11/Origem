using System.Collections.Generic;
using UnityEngine;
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
    /// Custo: só vértices (16 por retângulo, poucas centenas de peças),
    /// reconstruídos no mesmo tique de 30 fps da RenderTexture e com o
    /// mesmo centro de vista, então linhas e preenchimento nunca desalinham.
    /// Sem textura, sem upload, sem alocação no caminho quente (a lista de
    /// renderers é a mesma reaproveitada pela view).
    /// </summary>
    public sealed class MinimapOutlineGraphic : Graphic
    {
        // Espessura da linha em px de referência (Canvas 1672×941): fina
        // como a da referência, mas visível sobre o preenchimento.
        private const float LineWidth = 1.4f;
        // Props minúsculos (pickups, detalhes) viram pontinhos de ruído na
        // planta: só entra peça com pelo menos um lado >= 0,4 m.
        private const float MinFootprintSide = 0.4f;
        // Chão/água gigantes cobririam o painel inteiro com um retângulo
        // colado na borda (moldura duplicada): fora da planta. Plataformas
        // e pisos reais do cenário são bem menores que isso.
        private const float MaxFootprintSide = 60f;

        private List<Renderer> m_Renderers;
        private float m_CenterX;
        private float m_CenterZ;
        private float m_ViewWidth;
        private float m_ViewHeight;
        private bool m_HasView;

        /// <summary>Lista de peças do cenário (dona: a view; aqui só leitura).</summary>
        public void SetRenderers(List<Renderer> renderers)
        {
            m_Renderers = renderers;
            SetVerticesDirty();
        }

        /// <summary>
        /// Centro e tamanho (em metros) da vista ortográfica que gerou o
        /// preenchimento exibido agora — chamar junto do Render() do mapa.
        /// </summary>
        public void SetView(float centerX, float centerZ, float viewWidth, float viewHeight)
        {
            if (m_HasView && centerX == m_CenterX && centerZ == m_CenterZ &&
                viewWidth == m_ViewWidth && viewHeight == m_ViewHeight)
                return; // parado: não reconstrói a malha à toa
            m_CenterX = centerX;
            m_CenterZ = centerZ;
            m_ViewWidth = viewWidth;
            m_ViewHeight = viewHeight;
            m_HasView = viewWidth > 0f && viewHeight > 0f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!m_HasView || m_Renderers == null || m_Renderers.Count == 0)
                return;

            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;
            Color32 lineColor = color;
            float half = LineWidth * 0.5f;

            foreach (Renderer r in m_Renderers)
            {
                if (r == null || !r.gameObject.activeInHierarchy || !r.enabled)
                    continue;
                Bounds b = r.bounds;
                float sizeX = b.size.x;
                float sizeZ = b.size.z;
                if (sizeX < MinFootprintSide && sizeZ < MinFootprintSide) continue;
                if (sizeX > MaxFootprintSide && sizeZ > MaxFootprintSide) continue;

                // Mundo -> fração da vista (0..1), +Z (norte) para cima,
                // igual à câmera ortográfica e à seta.
                float uMin = (b.min.x - m_CenterX) / m_ViewWidth + 0.5f;
                float uMax = (b.max.x - m_CenterX) / m_ViewWidth + 0.5f;
                float vMin = (b.min.z - m_CenterZ) / m_ViewHeight + 0.5f;
                float vMax = (b.max.z - m_CenterZ) / m_ViewHeight + 0.5f;
                if (uMax <= 0f || uMin >= 1f || vMax <= 0f || vMin >= 1f)
                    continue; // fora da vista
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

                AddLine(vh, x0 - half, y0 - half, x1 + half, y0 + half, lineColor);
                AddLine(vh, x0 - half, y1 - half, x1 + half, y1 + half, lineColor);
                AddLine(vh, x0 - half, y0 - half, x0 + half, y1 + half, lineColor);
                AddLine(vh, x1 - half, y0 - half, x1 + half, y1 + half, lineColor);
            }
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
