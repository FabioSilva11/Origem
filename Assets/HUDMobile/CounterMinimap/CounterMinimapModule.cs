using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Origem.HudMobile.CounterMinimap
{
    /// <summary>
    /// Frente 2 (fase 3) — Minimapa + contador de jogadores restantes
    /// (canto superior ESQUERDO, como na referência nova ref-hud-ff.jpg).
    ///
    /// Layout novo (px de referência, Canvas 1672×941, raiz = área segura
    /// do Core; x da esquerda, y do topo):
    ///   Minimap               x 26..253,  y 22..232  (227×210)
    ///   PlayersRemainingPanel x 26..253,  y 240..290 (227×50, faixa logo
    ///                         abaixo do mapa, mesma largura, sem cobri-lo)
    ///   >>> BLOCO TERMINA em y=290 (x até 253). Frente 3 (painel do
    ///       jogador/histórico): começar em y&gt;=302 (respiro de 12 px),
    ///       alinhado em x=26 — ex.: âncora/pivot (0,1),
    ///       anchoredPosition (26,-302). Com painel de 60 + respiro 10 +
    ///       histórico de 106 (3×30+2×8), o histórico termina em y=478.
    /// O mapa encolheu de 265×245 (fase 2, topo-direita, onde só havia
    /// contador+mapa) para 227×210 (~13,6% da largura; a referência nova
    /// tem o mapa em ~11–12% e o brief pedia ~14%): na coluna esquerda
    /// ele divide o espaço com contador, painel do jogador, histórico e
    /// joystick. Mantida a proporção ~1,08 da RenderTexture 256×237 da
    /// view, para a planta não deformar. O contador virou faixa da largura
    /// do mapa com o rótulo em duas linhas ("Jogadores / restantes"):
    /// em uma linha, na largura do mapa, a fonte cairia para ~15 px.
    ///
    /// Minimapa: cantos arredondados, fundo escuro semitransparente,
    /// borda fina cinza, geometria do cenário em contornos/linhas
    /// (MinimapOutlineGraphic) sobre preenchimento fosco, seta na posição
    /// real do jogador girando conforme a direção da CÂMERA e "N" no
    /// canto superior direito interno (norte fixo para cima). Sem zona
    /// segura/perigo, círculos, temporizador ou legendas. Contador:
    /// número real de vivos em destaque + separador fino + rótulo branco,
    /// sem ícone. Visual próprio do nosso HUD (azul-marinho translúcido,
    /// sem neon), não cópia do Free Fire. A lógica viva (contagem +
    /// câmera ortográfica) fica em <see cref="CounterMinimapView"/>.
    ///
    /// Responsividade/safe-area (auditoria por cálculo, fase 3): o
    /// CanvasScaler do Core é ScaleWithScreenSize 1672×941 com match 0,5,
    /// então o canvas mede 1672×941 em 16:9, ~1846×852 em 19,5:9,
    /// ~1870×841 em 20:9 e ~1448×1086 em 4:3 (largura×altura = 1672×941
    /// sempre). Mapa e contador são ancorados no CANTO superior esquerdo
    /// da área segura (âncora/pivot 0,1) com tamanho/margens fixos em px
    /// de referência: nada distorce, notch/canto arredondado desloca o
    /// bloco inteiro (a raiz já é a SafeArea do Core). Largura do bloco:
    /// 13,6% da largura do canvas em 16:9, 12,3% em 19,5:9, 12,1% em
    /// 20:9 e 15,7% em 4:3. Sem invasão: à direita o bloco termina em
    /// x=253, longe da mira central (x&gt;=724 mesmo em 4:3) e do bloco
    /// arma/munição do topo-direita; embaixo, com a Frente 3 encaixada
    /// como acima (histórico até y=478), o toque do joystick (centro em
    /// 20,83% da altura a partir da base, raio de toque 145) começa em
    /// y=600 (16:9), 530 (19,5:9), 521 (20:9, o menor vão: 43 px até a
    /// área de toque invisível, 83 até a base visual) e 715 (4:3).
    /// Nenhum gráfico dos dois elementos é raycastTarget (painéis,
    /// textos, RawImage, contornos e seta são todos false), então nunca
    /// roubam toque da câmera/botões. O "Minimap" tem ainda um Canvas
    /// aninhado só visual (HudTheme.AddDynamicCanvas, fase 1 dos
    /// sub-canvases dinâmicos) para a seta/contornos por frame não
    /// sujarem o batch raiz; o contador fica fora dele.
    /// Nomes estáveis para a personalização: "PlayersRemainingPanel" e
    /// "Minimap", filhos de "CounterMinimap" (caminhos do catálogo
    /// inalterados); este código nunca reaplica posição/tamanho em
    /// runtime, então arrastar/redimensionar salvo não é sobrescrito —
    /// layout salvo da fase 2 é offset sobre esta nova base, e
    /// "Restaurar padrão" volta para este layout.
    /// </summary>
    [HudModule(30)]
    public sealed class CounterMinimapModule : IHudModule
    {
        // Medidas em px de referência (Canvas 1672×941), canto superior
        // esquerdo da área segura. Geometria final do bloco (x da
        // esquerda, y do topo): Minimap 26..253 × 22..232; contador
        // 26..253 × 240..290. Bloco termina em y=290 — Frente 3 começa
        // em y>=302 (ver o resumo da classe).
        private const float MarginLeft = 26f;
        private const float MarginTop = 22f;
        private const float MapWidth = 227f;       // ~13,6% da largura
        private const float MapHeight = 210f;      // proporção ~1,08 da RT 256×237
        private const float GapBelowMap = 8f;
        private const float CounterWidth = MapWidth; // faixa alinhada ao mapa
        private const float CounterHeight = 50f;

        private static readonly Color ArrowCyan = new Color(0.30f, 0.85f, 0.95f, 1f);
        private static readonly Color MapBorder = new Color(0.78f, 0.83f, 0.88f, 0.45f);

        // Polimento 2 (captura hud-integracao-2.png × referência): com
        // HudTheme.Panel (alfa 0,38) o contador/minimapa ficavam uma pílula
        // cinza clara sobre o teto claro do cenário — medido (131,146,155) no
        // contador e (72,84,93) no vazio do mapa. Na referência o interior do
        // contador é (26,42,68) sobre céu (47,85,150), o que implica painel
        // azul-marinho com alfa ~0,6 (o mesmo padrão escuro dos demais
        // painéis quando sobre fundo claro). Alfa 0,62 mantém translucidez
        // (o cenário ainda aparece) sem lavar o painel.
        private static readonly Color PanelDark = new Color(0.03f, 0.06f, 0.11f, 0.62f);

        // Polimento 4 — só o contador, recalibrado por medição de pixels
        // (referência × captura 4). O polimento 3 errou o modelo de cor:
        // tratou os componentes do Color como valores lineares, mas eles
        // rendem como sRGB (a mistura com o fundo é em linear e a saída é
        // sRGB). Prova nas três capturas, sobre o teto claro (112,148,169):
        // o modelo sRGB prevê (90,119,137)/(71,95,111)/(38,54,66) e o
        // medido foi (91,120,138)/(73,96,112)/(39,54,67) — erro de 1–2
        // níveis. Ou seja, (0,005/0,02/0,09) era rgb ~(1,5,23), quase
        // preto: na captura 4 o painel lia (39,54,67) sobre o teto e
        // (15,24,39) sobre a viga escura atrás da metade superior, um
        // bloco preto/opaco, enquanto a referência é azul-marinho
        // translúcido ~(41,64,102) sobre o céu ~(43,80,140).
        // Novo valor: marinho rgb ~(28,48,89) com alfa 0,78. Previsão pelo
        // mesmo modelo: sobre o céu da referência ~(32,57,103) (azul igual
        // ao da referência, um pouco mais fundo); sobre o teto claro
        // ~(60,84,113) e sobre a viga escura ~(35,54,89) — a estrutura
        // atrás continua perceptível (translúcido, sem virar bloco preto)
        // e o texto branco mantém contraste ~7,8:1 sobre o teto claro
        // (~5,1:1 mesmo sobre fundo quase branco (190,205,220)).
        private static readonly Color CounterPanel = new Color(0.11f, 0.19f, 0.35f, 0.78f);

        // Tingimento da RenderTexture: a geometria renderizava branco vivo
        // (183,192,205) e cinza-escuro neutro (74,77,82); a referência é
        // planta em linhas claras sobre preenchimento azul-acinzentado fosco
        // (preenchimento ~(55,80,110), linhas ~(170,190,205)).
        // Fase 2: com os contornos em linhas (MinimapOutlineGraphic) por
        // cima, o preenchimento recua — tingimento mais escuro
        // (0,30/0,42/0,56 leva o branco a ~(55,80,107)) e véu um pouco mais
        // forte — para o desenho ler como planta, não como blocos sólidos
        // (a maior divergência visual da fase 1). Sem neon.
        private static readonly Color MapTint = new Color(0.30f, 0.42f, 0.56f, 1f);
        private static readonly Color MapVeil = new Color(0.04f, 0.10f, 0.20f, 0.28f);

        // Linha da planta SÓLIDA: cinza-azulado claro com alfa 1. Com o
        // alfa 0,55 anterior a linha lia translúcida/desbotada sobre o
        // preenchimento e arestas compartilhadas (pisos vizinhos desenham
        // a mesma linha duas vezes) somavam até ~0,8, ou seja, a mesma
        // planta tinha dois brilhos de linha conforme a vizinhança. Alfa
        // 1 torna a linha uniforme em todo o mapa (a segunda passada
        // pinta exatamente a mesma cor) e o RGB recua um pouco
        // (0,72/0,80/0,88 -> 0,66/0,74/0,82) para o resultado sólido
        // ficar entre o simples e o dobrado de antes, sem estourar para
        // branco/neon. A opacidade do elemento continua valendo por fora
        // (CanvasGroup da personalização multiplica o alfa final).
        private static readonly Color MapOutline = new Color(0.66f, 0.74f, 0.82f, 1f);

        public void Build(RectTransform root)
        {
            var container = HudTheme.Rect(root, "CounterMinimap",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            RectTransform arrow;
            RawImage mapImage;
            MinimapOutlineGraphic outline;
            BuildMinimap(container, out arrow, out mapImage, out outline);
            Text numberText = BuildCounter(container);

            // Snapshot ANTES do Init: a câmera do minimapa nasce dentro
            // dele (síncrono, DontDestroyOnLoad, fora da hierarquia do
            // HUD) e pode coexistir com a de um Build anterior ainda
            // viva — o snapshot permite reconhecer a câmera NOVA por
            // identidade, em vez de pegar a primeira "HudMinimapCamera"
            // que a busca global devolver.
            Camera[] preExistingCameras = SnapshotMinimapCameras();

            var view = container.gameObject.AddComponent<CounterMinimapView>();
            view.Init(numberText, arrow, mapImage, outline);

            // O guard fica armado ANTES da primeira aplicação: se a view
            // recriar a câmera (câmera destruída por fora — caminho de
            // recuperação do LateUpdate dela) ou o pipeline trocar
            // (PC<->Mobile, qualidade), a câmera nova/pipeline novo nasce
            // no renderer padrão COM decal/SSAO e só o Build não a
            // alcançaria mais. O guard reaplica no beginCameraRendering,
            // antes de o URP resolver o renderer daquela renderização.
            EnsureBeginCameraGuard();
            ApplyNoDecalRendererToMinimapCamera(preExistingCameras, mapImage,
                null);
        }

        // Estado do guard de beginCameraRendering, POR câmera+pipeline:
        // índice confirmado sem decal/SSAO e/ou respiro da última falha
        // daquele par, para não tentar/logar a cada Render() (20 fps).
        // Um slot único não basta: dois Builds vivos (duas câmeras de
        // minimapa renderizando alternadas) se expulsavam do cache a
        // cada Render() — cada uma reaplicava e logava a 20 fps, e o
        // sucesso de uma ainda apagava o respiro de falha da outra
        // (falha+sucesso alternados também viravam log a 20 fps).
        // Chave por identidade dos dois objetos: a mesma câmera em
        // PC e Mobile guarda um estado para cada pipeline, então a
        // volta ao pipeline anterior continua no-op se o índice dela
        // ainda for o preferido lá — e a migração PC<->Mobile segue
        // reaplicando na hora no pipeline novo, sem o estado confirmado
        // de um pipeline valer no outro. O respiro de falha é a única
        // exceção escopada à câmera: sucesso/falha dela no pipeline
        // novo apaga o respiro dela no anterior, para a volta dentro
        // dos 2 s reaplicar na hora (o índice pode ter mudado lá) em
        // vez de renderizar bloqueada no índice do outro pipeline —
        // sem tocar no respiro de nenhuma outra câmera.
        // Confirmado e falha coexistem no mesmo registro: se a câmera
        // está num clone seguro e a migração para o dedicado recém-
        // surgido falha (reversão mantém o clone), o respiro segura a
        // nova tentativa; se o dedicado some de novo antes do respiro
        // acabar, o confirmado volta a ser o preferido e o guard volta
        // a no-op sem reaplicar/logar.
        private sealed class GuardCacheEntry
        {
            public Camera Camera;
            public UniversalRenderPipelineAsset Pipeline;
            public bool HasEnsuredIndex;
            public int EnsuredRendererIndex;
            public bool HasFailure;
            public float NextRetryTime;
        }

        // Teto do registro: câmeras destruídas são podadas no acesso
        // (ver PruneGuardCache), mas um teto duro impede crescimento
        // sem fim se muitas câmeras vivas forem criadas sem destruição.
        // 16 pares cobrem com folga o caso real (2 câmeras × PC/Mobile
        // = 4); acima disso o registro mais antigo sai e aquela câmera
        // só reaplica uma vez para voltar ao cache.
        private const int GuardCacheCapacity = 16;

        private static bool s_BeginCameraGuardHooked;
        private static readonly List<GuardCacheEntry> s_GuardCache =
            new List<GuardCacheEntry>();
        private static FieldInfo s_RendererIndexField;
        private static bool s_RendererIndexFieldSearched;

        private static void EnsureBeginCameraGuard()
        {
            if (s_BeginCameraGuardHooked) return;
            s_BeginCameraGuardHooked = true;
            // Assinatura única e permanente: o handler é estático, não
            // captura objetos da cena/HUD (só compara identidade) e o
            // custo por câmera é o filtro barato de IsMinimapCamera
            // (câmera principal, ligada, sai no primeiro teste). Sem
            // desinscrição: desarmar no OnDestroy de um Build deixaria o
            // próximo sem guard se o Build seguinte falhasse antes daqui.
            RenderPipelineManager.beginCameraRendering +=
                OnBeginCameraRendering;
        }

        /// <summary>
        /// Garante, no instante anterior a cada renderização da câmera do
        /// minimapa, que ela continua no renderer sem decal/SSAO. O URP
        /// dispara beginCameraRendering ANTES de CreateCameraData resolver
        /// o scriptableRenderer da câmera (UniversalRenderPipeline.cs,
        /// CameraRenderingScope em volta de RenderSingleCameraInternal),
        /// então um SetRenderer aqui vale para ESTA renderização — é o
        /// que cobre a câmera recriada pela view (que renderiza no mesmo
        /// LateUpdate em que nasce, sem passar por Build nenhum) e a
        /// troca de pipeline (o índice antigo apontaria para a lista do
        /// pipeline novo: fora do alcance = fallback silencioso para o
        /// padrão COM decal, ou pior, outro renderer). Estado confirmado
        /// (mesma câmera, mesmo pipeline, mesmo índice lido da câmera E
        /// o índice ainda apontando para o renderer sem decal preferido
        /// — dedicado válido no índice 1 vence clone/-1) é no-op;
        /// qualquer divergência reaplica pelo mesmo caminho defensivo do
        /// Build. Nunca lança: exceção
        /// aqui quebraria a renderização de todas as câmeras.
        /// </summary>
        private static void OnBeginCameraRendering(
            ScriptableRenderContext context, Camera camera)
        {
            try
            {
                if (!IsMinimapCamera(camera)) return;
                var pipeline = GraphicsSettings.currentRenderPipeline
                    as UniversalRenderPipelineAsset;
                if (pipeline == null) return;

                // Estado DESTA câmera neste pipeline (outra câmera viva
                // tem o registro dela e não expulsa este): câmera+
                // pipeline+índice iguais NÃO bastam, porque a lista do
                // pipeline pode ter mudado sob o mesmo índice (asset
                // dedicado removido/trocado, decal/SSAO acrescentado ao
                // renderer em uso, ou o dedicado válido surgindo no
                // índice 1 enquanto a câmera segue num clone/-1 — a
                // preferência é o Minimap_Renderer no índice 1). Só é
                // no-op se o índice confirmado continua sendo, AGORA, o
                // renderer sem decal preferido; senão reaplica (com o
                // respiro de falha abaixo, sem repetir a cada Render).
                GuardCacheEntry entry = FindGuardCacheEntry(camera, pipeline);
                if (entry != null && entry.HasEnsuredIndex
                    && ReadRendererIndex(camera, entry.EnsuredRendererIndex)
                        == entry.EnsuredRendererIndex
                    && IsSafeNoDecalIndex(pipeline,
                        entry.EnsuredRendererIndex,
                        requirePreferred: true))
                    return;

                // Falha recente da MESMA câmera+pipeline: espera o
                // respiro em vez de repetir clone/log a 20 fps. Outra
                // câmera (mesmo com falha/sucesso próprios) ou outro
                // pipeline não encurtam nem estendem este respiro;
                // câmera/pipeline sem registro tentam na hora.
                if (entry != null && entry.HasFailure
                    && Time.realtimeSinceStartup < entry.NextRetryTime)
                    return;

                if (!ApplyNoDecalRendererToMinimapCamera(null, null, camera))
                    RecordGuardFailure(camera, pipeline);
            }
            catch
            {
                // Guard nunca pode derrubar o Render() do minimapa nem o
                // da câmera principal; a próxima renderização tenta de
                // novo (o estado confirmado não foi tocado).
            }
        }

        /// <summary>
        /// Índice de renderer atualmente gravado na câmera (campo interno
        /// m_RendererIndex, sem getter público). Sem o campo (URP mudou),
        /// devolve o índice confirmado DESTA câmera+pipeline: o guard
        /// passa a confiar só em câmera+pipeline, em vez de reaplicar a
        /// cada renderização.
        /// </summary>
        private static int ReadRendererIndex(Camera camera,
            int ensuredRendererIndex)
        {
            // Sem o campo, devolve o confirmado do registro consultado:
            // só o guard usa este atalho, e lá o registro já é o da
            // câmera+pipeline que estão renderizando. Quem precisa do
            // valor REAL da câmera (reversão/sanitização no Apply) usa
            // TryReadRendererIndex.
            return TryReadRendererIndex(camera, out int index)
                ? index
                : ensuredRendererIndex;
        }

        private static bool TryReadRendererIndex(Camera camera, out int index)
        {
            index = int.MinValue;
            try
            {
                if (!s_RendererIndexFieldSearched)
                {
                    s_RendererIndexFieldSearched = true;
                    s_RendererIndexField =
                        typeof(UniversalAdditionalCameraData).GetField(
                            "m_RendererIndex",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (s_RendererIndexField == null) return false;
                UniversalAdditionalCameraData urpData =
                    camera.GetUniversalAdditionalCameraData();
                if (urpData == null) return false;
                object value = s_RendererIndexField.GetValue(urpData);
                if (!(value is int read)) return false;
                index = read;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Registro do par câmera+pipeline, ou null. Identidade pura
        /// (ReferenceEquals) nos dois: outra câmera viva, ou a mesma
        /// câmera no outro pipeline (PC&lt;-&gt;Mobile), é outro registro.
        /// A poda roda antes da busca para referência de câmera/pipeline
        /// destruído não segurar vaga nem casar com objeto novo.
        /// </summary>
        private static GuardCacheEntry FindGuardCacheEntry(Camera camera,
            UniversalRenderPipelineAsset pipeline)
        {
            PruneGuardCache();
            foreach (GuardCacheEntry entry in s_GuardCache)
            {
                if (ReferenceEquals(entry.Camera, camera)
                    && ReferenceEquals(entry.Pipeline, pipeline))
                    return entry;
            }
            return null;
        }

        private static GuardCacheEntry GetOrCreateGuardCacheEntry(
            Camera camera, UniversalRenderPipelineAsset pipeline)
        {
            GuardCacheEntry entry = FindGuardCacheEntry(camera, pipeline);
            if (entry != null)
            {
                // Registro atualizado volta para o fim: a evicção por
                // teto tira o par sem atualização há mais tempo.
                s_GuardCache.Remove(entry);
                s_GuardCache.Add(entry);
                return entry;
            }
            entry = new GuardCacheEntry
            {
                Camera = camera,
                Pipeline = pipeline,
            };
            s_GuardCache.Add(entry);
            while (s_GuardCache.Count > GuardCacheCapacity)
                s_GuardCache.RemoveAt(0);
            return entry;
        }

        /// <summary>
        /// Tira registros de câmera/pipeline destruídos (fake-null no
        /// == do Unity; a referência gerenciada continua não-nula).
        /// Sem isto, cada câmera recriada pela view vazaria um registro
        /// segurando o objeto destruído para sempre. Custo: varrer no
        /// máximo GuardCacheCapacity registros, só no caminho do
        /// minimapa (Build/guard), nunca para a câmera principal.
        /// </summary>
        private static void PruneGuardCache()
        {
            for (int i = s_GuardCache.Count - 1; i >= 0; i--)
            {
                GuardCacheEntry entry = s_GuardCache[i];
                if (entry.Camera == null || entry.Pipeline == null)
                    s_GuardCache.RemoveAt(i);
            }
        }

        /// <summary>
        /// Apaga o respiro de falha DESTA câmera nos outros pipelines
        /// (o confirmado deles fica): ela acabou de renderizar/aplicar
        /// num pipeline novo, então voltar ao anterior é migração e
        /// reaplica na hora, sem o respiro velho segurar a câmera num
        /// índice gravado para a lista do outro pipeline. Outra câmera
        /// viva não é tocada — é o que separa isto do slot único antigo,
        /// em que qualquer sucesso apagava o respiro de todo mundo.
        /// </summary>
        private static void ClearGuardFailuresOnOtherPipelines(
            Camera camera, UniversalRenderPipelineAsset pipeline)
        {
            foreach (GuardCacheEntry entry in s_GuardCache)
            {
                if (ReferenceEquals(entry.Camera, camera)
                    && !ReferenceEquals(entry.Pipeline, pipeline))
                {
                    entry.HasFailure = false;
                    entry.NextRetryTime = 0f;
                }
            }
        }

        /// <summary>
        /// Apaga só o índice confirmado deste par câmera+pipeline (o
        /// respiro de falha fica): usado quando a reversão do Apply
        /// mexeu no índice da câmera sem poder ler o anterior, caso em
        /// que o confirmado velho já não descreve a câmera e o guard
        /// precisa reaplicar em vez de confiar nele.
        /// </summary>
        private static void InvalidateEnsuredRenderer(Camera camera,
            UniversalRenderPipelineAsset pipeline)
        {
            GuardCacheEntry entry = FindGuardCacheEntry(camera, pipeline);
            if (entry != null) entry.HasEnsuredIndex = false;
        }

        private static void CacheEnsuredRenderer(Camera camera,
            UniversalRenderPipelineAsset pipeline, int rendererIndex)
        {
            // Confirmar esta câmera não apaga o confirmado nem o
            // respiro de falha de outra câmera viva, nem o confirmado
            // desta câmera no outro pipeline.
            GuardCacheEntry entry =
                GetOrCreateGuardCacheEntry(camera, pipeline);
            entry.HasEnsuredIndex = true;
            entry.EnsuredRendererIndex = rendererIndex;
            entry.HasFailure = false;
            entry.NextRetryTime = 0f;
            ClearGuardFailuresOnOtherPipelines(camera, pipeline);
        }

        private static void RecordGuardFailure(Camera camera,
            UniversalRenderPipelineAsset pipeline)
        {
            // Respiro só deste par, e sem apagar um índice confirmado
            // anterior dele (ver GuardCacheEntry): a falha pode ter
            // sido só a migração clone->dedicado, com a reversão
            // mantendo a câmera no clone seguro já confirmado.
            GuardCacheEntry entry =
                GetOrCreateGuardCacheEntry(camera, pipeline);
            entry.HasFailure = true;
            entry.NextRetryTime = Time.realtimeSinceStartup + 2f;
            ClearGuardFailuresOnOtherPipelines(camera, pipeline);
        }

        // Clone runtime do renderer padrão sem DecalRendererFeature/SSAO,
        // criado só quando o pipeline não tem renderer dedicado válido
        // (hoje PC_Renderer tem decal+SSAO ativos, Mobile_Renderer só
        // decal ativo, e cada um é o único item, índice 0, do seu
        // RPAsset). A referência estática
        // mantém o clone vivo, permite reconhecê-lo num Build repetido e
        // reutilizá-lo se a lista do pipeline tiver sido restaurada (ex.:
        // reversão de uma falha anterior) em vez de vazar um clone novo
        // HideAndDontSave a cada tentativa. A origem é guardada junto:
        // clone de outro renderer (troca PC<->Mobile) não é reutilizado.
        private static ScriptableRendererData s_RuntimeNoDecalClone;
        private static ScriptableRendererData s_RuntimeCloneSource;

        // Registro de TODOS os clones runtime já anexados, por
        // pipeline+origem. Só a referência "último clone" acima não
        // basta na troca PC<->Mobile: ao voltar ao pipeline anterior, o
        // clone dele continuava na lista mas já não era o último, então
        // um clone NOVO era anexado a cada troca (lista crescendo sem
        // fim, clones órfãos vivos e, no Editor, restauração ao sair do
        // Play que não reconhecia mais a lista estendida). Com o
        // registro, o clone de cada pipeline/origem é reencontrado por
        // identidade e reutilizado; clone de origem diferente nunca é
        // aproveitado para o pipeline atual.
        private sealed class RuntimeCloneRecord
        {
            public UniversalRenderPipelineAsset Pipeline;
            public ScriptableRendererData Source;
            public ScriptableRendererData Clone;
        }

        private static readonly List<RuntimeCloneRecord> s_RuntimeClones =
            new List<RuntimeCloneRecord>();

        private static void RegisterRuntimeClone(
            UniversalRenderPipelineAsset pipeline,
            ScriptableRendererData source, ScriptableRendererData clone)
        {
            foreach (RuntimeCloneRecord record in s_RuntimeClones)
            {
                if (record.Pipeline == pipeline
                    && ReferenceEquals(record.Clone, clone))
                {
                    record.Source = source;
                    return;
                }
            }
            s_RuntimeClones.Add(new RuntimeCloneRecord
            {
                Pipeline = pipeline,
                Source = source,
                Clone = clone,
            });
        }

        private static void UnregisterRuntimeClone(
            UniversalRenderPipelineAsset pipeline,
            ScriptableRendererData clone)
        {
            for (int i = s_RuntimeClones.Count - 1; i >= 0; i--)
            {
                if (s_RuntimeClones[i].Pipeline == pipeline
                    && ReferenceEquals(s_RuntimeClones[i].Clone, clone))
                    s_RuntimeClones.RemoveAt(i);
            }
        }

        /// <summary>
        /// O dado é um clone runtime desta frente para ESTE pipeline e
        /// para a origem (renderer padrão) atual dele — identidade pura,
        /// nunca nome parecido. Origem conferida: se o padrão do
        /// pipeline mudou, o clone do padrão antigo não é reaproveitado.
        /// </summary>
        private static bool IsRegisteredRuntimeClone(
            UniversalRenderPipelineAsset pipeline,
            ScriptableRendererData source, ScriptableRendererData data)
        {
            if (data == null) return false;
            for (int i = s_RuntimeClones.Count - 1; i >= 0; i--)
            {
                RuntimeCloneRecord record = s_RuntimeClones[i];
                if (record.Pipeline == pipeline && record.Source == source
                    && ReferenceEquals(record.Clone, data))
                    return true;
            }
            return ReferenceEquals(s_RuntimeNoDecalClone, data)
                && s_RuntimeCloneSource == source;
        }

#if UNITY_EDITOR
        // No Editor, anexar o clone à lista do RPAsset mexe num asset em
        // memória: se ele for marcado dirty por outro motivo e salvo
        // durante o Play, a referência HideAndDontSave serializaria como
        // entrada nula no asset. Por isso (a) fora do Play o clone nunca
        // é anexado (só o asset Minimap_Renderer já existente é usado) e
        // (b) ao sair do Play a lista original é restaurada e o clone é
        // destruído, antes de qualquer salvamento em edit mode.
        private sealed class EditorPipelineRestore
        {
            public UniversalRenderPipelineAsset Pipeline;
            public FieldInfo ListField;
            public ScriptableRendererData[] OriginalList;
            public ScriptableRendererData Clone;
        }

        private static readonly List<EditorPipelineRestore> s_EditorRestores =
            new List<EditorPipelineRestore>();
        private static bool s_EditorRestoreHooked;
#endif

        /// <summary>
        /// Aponta a câmera do minimapa para um renderer URP sem
        /// DecalRendererFeature (nem SSAO) — ativa ou não. Motivo: o
        /// passe de decal no RenderGraph é a fonte conhecida de
        /// NullReferenceException ao renderizar esta câmera ortográfica
        /// manual para RenderTexture pequena (sem depth/opaque texture,
        /// pós desligado — ver CounterMinimapView.CreateMinimapCamera);
        /// decal de cenário também não faz falta numa planta fosca
        /// tingida. Feature inativa não é inofensiva: o construtor do
        /// ScriptableRenderer (URP 17.3) chama Create() em TODAS as
        /// features da lista, sem olhar isActive — só o AddRenderPasses
        /// pula as inativas. Um decal/SSAO "desligado" no Inspector
        /// ainda criaria materiais/shaders (NRE/magenta se o shader sair
        /// do build) no renderer do minimapa; por isso qualquer
        /// presença das duas desqualifica o renderer (ver
        /// HasBlockedFeature). O SSAO entra na mesma regra porque é o
        /// desenho do asset dedicado (MinimapRendererSetup cria o
        /// Minimap_Renderer sem decal e sem SSAO) e porque ele exige
        /// depth/normais de uma RT ortográfica pequena só para escurecer
        /// uma planta fosca — custo e risco sem benefício visual. Antes
        /// de mexer no renderer, os desligamentos seguros da câmera são
        /// reaplicados (HardenMinimapCamera), valendo mesmo se o caminho
        /// do renderer falhar e ela ficar no padrão.
        ///
        /// Defensivo em todas as etapas, para nunca quebrar o minimapa:
        /// sem câmera/URP/dados válidos, ou qualquer exceção, a câmera
        /// fica no renderer padrão (-1) exatamente como antes — índice
        /// anterior só é mantido se ainda for um renderer sem decal
        /// seguro NESTE pipeline; índice velho de outro pipeline, fora
        /// da lista ou que ganhou decal/SSAO é derrubado para -1 também
        /// nos retornos de falha sem exceção (clone indisponível, fonte
        /// inválida etc.), senão a câmera renderizaria no fallback com
        /// decal + warning do URP a cada Render() até uma tentativa
        /// futura dar certo. A reversão
        /// desfaz cada etapa em try próprio (câmera, lista do pipeline,
        /// clone), para a falha de uma não impedir as outras, e só
        /// desfaz o que esta chamada realmente fez — um índice válido de
        /// um Build anterior não é apagado por uma falha posterior.
        /// Ordem de preferência (estrita — nenhum outro renderer da
        /// lista é aproveitado só por não ter decal: um renderer de
        /// outra finalidade/qualidade poderia ser pesado ou renderizar
        /// diferente do padrão, e o clone abaixo já cobre o caso):
        ///   1) asset "Minimap_Renderer" exatamente no índice 1 da lista
        ///      do pipeline e sem decal/SSAO (ou, num Build repetido, o
        ///      clone runtime desta frente já anexado à lista,
        ///      reconhecido por identidade) — nenhum asset é tocado e
        ///      nenhum clone novo é criado;
        ///   2) clone runtime do renderer padrão com as features
        ///      clonadas e as de decal/SSAO removidas, anexado ao fim da lista
        ///      do pipeline (a API pública só expõe a lista como
        ///      ReadOnlySpan e SetRenderer recebe índice, daí a reflexão
        ///      no campo interno m_RendererDataList). O renderer padrão
        ///      e a câmera principal não mudam de índice nem de dados.
        ///      No Editor isso só acontece em Play e é desfeito ao sair
        ///      dele (ver EditorPipelineRestore); em player nada é salvo.
        /// Nos dois caminhos o renderer é criado já aqui (GetRenderer):
        /// se a criação falhar, a exceção cai na reversão durante o
        /// Build, em vez de estourar no primeiro Render() do minimapa.
        /// </summary>
        // Retorna true só quando a câmera ficou confirmada sem decal/SSAO
        // (asset dedicado, clone, ou padrão já limpo em -1) — é o que o
        // guard usa para cachear o estado e não repetir a cada Render().
        // explicitCamera (guard) dispensa a busca por identidade: é a
        // câmera que está prestes a renderizar.
        private static bool ApplyNoDecalRendererToMinimapCamera(
            Camera[] preExistingCameras, RawImage mapImage,
            Camera explicitCamera)
        {
            Camera mapCamera = null;
            UniversalAdditionalCameraData urpData = null;
            UniversalRenderPipelineAsset pipeline = null;
            FieldInfo listField = null;
            ScriptableRendererData[] originalList = null;
            ScriptableRendererData clone = null;
            bool createdClone = false;
            bool listExtended = false;
            bool cameraChanged = false;
            // Índice real da câmera antes desta chamada, para a reversão
            // restaurar um índice válido anterior (ex.: clone já em uso)
            // em vez de derrubar a câmera para o padrão com decal quando
            // só a migração para o dedicado falhou.
            int previousIndex = int.MinValue;
            bool hasPreviousIndex = false;
            try
            {
                mapCamera = explicitCamera != null
                    ? explicitCamera
                    : FindMinimapCamera(preExistingCameras, mapImage);
                if (mapCamera == null)
                {
                    Debug.LogWarning("[CounterMinimap] câmera do minimapa " +
                                     "não encontrada após o Init; renderer " +
                                     "sem decal não aplicado.");
                    return false;
                }
                urpData = mapCamera.GetUniversalAdditionalCameraData();
                if (urpData == null)
                {
                    Debug.LogWarning("[CounterMinimap] câmera do minimapa " +
                                     "sem UniversalAdditionalCameraData; " +
                                     "renderer sem decal não aplicado.");
                    return false;
                }
                HardenMinimapCamera(mapCamera, urpData);
                hasPreviousIndex =
                    TryReadRendererIndex(mapCamera, out previousIndex);

                // É exatamente o asset que UniversalRenderPipeline.asset
                // devolve e contra cuja lista o SetRenderer resolve o
                // índice — modificar outra lista apontaria o índice
                // para o renderer errado.
                pipeline = GraphicsSettings.currentRenderPipeline
                    as UniversalRenderPipelineAsset;
                if (pipeline == null)
                {
                    Debug.LogWarning("[CounterMinimap] pipeline atual não " +
                                     "é URP; renderer sem decal não " +
                                     "aplicado.");
                    return false;
                }

                // 1) "Minimap_Renderer" no índice 1 sem decal (ou o clone
                // runtime já anexado, por identidade — ver
                // FindNoDecalRendererIndex): nenhum clone é criado nem a
                // lista do pipeline é tocada.
                int existing = FindNoDecalRendererIndex(pipeline);
                if (existing >= 0)
                {
                    // Nome só para o log, resolvido antes de mexer na
                    // câmera e com guardas: log nunca pode derrubar a
                    // aplicação do renderer nem cair na reversão.
                    string existingName = "?";
                    ReadOnlySpan<ScriptableRendererData> list =
                        pipeline.rendererDataList;
                    if (existing < list.Length && list[existing] != null)
                        existingName = list[existing].name ?? "?";
                    cameraChanged = true;
                    urpData.SetRenderer(existing);
                    if (pipeline.GetRenderer(existing) == null)
                        throw new InvalidOperationException(
                            "GetRenderer(" + existing + ") retornou null");
                    Debug.Log("[CounterMinimap] câmera do minimapa no " +
                              "renderer sem decal existente '" +
                              existingName + "' (índice " + existing +
                              "); nenhum clone criado.");
                    CacheEnsuredRenderer(mapCamera, pipeline, existing);
                    return true;
                }

                // 2) Sem asset: clona o renderer padrão sem o decal.
                // No Editor fora do Play, anexar à lista mexeria num
                // asset salvo — proibido; o caminho 1 (asset
                // Minimap_Renderer) continua valendo em edit mode.
                if (Application.isEditor && !Application.isPlaying)
                {
                    Debug.LogWarning("[CounterMinimap] sem renderer sem " +
                                     "decal na lista do pipeline e fora " +
                                     "do Play no Editor: clone runtime " +
                                     "não anexado a asset; minimapa " +
                                     "segue no renderer padrão.");
                    SanitizeRendererIndexOnFailure(urpData, pipeline,
                        previousIndex, hasPreviousIndex);
                    return false;
                }

                listField = typeof(UniversalRenderPipelineAsset).GetField(
                    "m_RendererDataList",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                originalList = listField?.GetValue(pipeline)
                    as ScriptableRendererData[];
                if (originalList == null || originalList.Length == 0)
                {
                    Debug.LogWarning("[CounterMinimap] lista de renderers " +
                                     "do pipeline inacessível/vazia; " +
                                     "minimapa segue no renderer padrão.");
                    SanitizeRendererIndexOnFailure(urpData, pipeline,
                        previousIndex, hasPreviousIndex);
                    return false;
                }

                int sourceIndex = GetDefaultRendererIndex(pipeline,
                    originalList.Length);
                ScriptableRendererData source = originalList[sourceIndex];
                // Só clona UniversalRendererData (um Renderer2DData, por
                // exemplo, não renderizaria a geometria 3D do mapa) e só
                // se ele realmente tiver decal/SSAO para remover. O
                // teste == null usa a igualdade do Unity: um objeto
                // destruído (fake-null) passa no "is", mas não serve.
                if (source == null || !(source is UniversalRendererData)
                    || source.rendererFeatures == null)
                {
                    Debug.LogWarning("[CounterMinimap] renderer padrão " +
                                     "(índice " + sourceIndex + ") ausente, " +
                                     "não-Universal ou sem lista de " +
                                     "features; clone sem decal " +
                                     "não criado, minimapa segue no " +
                                     "renderer padrão.");
                    SanitizeRendererIndexOnFailure(urpData, pipeline,
                        previousIndex, hasPreviousIndex);
                    return false;
                }
                if (!HasBlockedFeature(source))
                {
                    // O padrão já não tem decal nem SSAO (nem inativos):
                    // a câmera em -1 já está fora dos dois passes e do
                    // Create() das features, nada a clonar. Força -1:
                    // câmera recriada ou pipeline trocado pode trazer um
                    // índice velho apontando para outro renderer daqui.
                    cameraChanged = true;
                    urpData.SetRenderer(-1);
                    Debug.Log("[CounterMinimap] renderer padrão '" +
                              source.name + "' já não tem decal/SSAO; " +
                              "minimapa fica nele (índice -1).");
                    CacheEnsuredRenderer(mapCamera, pipeline, -1);
                    return true;
                }

                clone = ReusableRuntimeClone(source);
                if (clone == null)
                {
                    clone = CloneWithoutDecal(source);
                    createdClone = clone != null;
                }
                if (clone == null)
                {
                    Debug.LogWarning("[CounterMinimap] clone sem decal " +
                                     "indisponível; minimapa segue no " +
                                     "renderer padrão (com decal).");
                    SanitizeRendererIndexOnFailure(urpData, pipeline,
                        previousIndex, hasPreviousIndex);
                    return false;
                }

                var extended = new ScriptableRendererData[originalList.Length + 1];
                Array.Copy(originalList, extended, originalList.Length);
                extended[originalList.Length] = clone;
                listField.SetValue(pipeline, extended);
                listExtended = true;
                s_RuntimeNoDecalClone = clone;
                s_RuntimeCloneSource = source;
                RegisterRuntimeClone(pipeline, source, clone);
                RegisterEditorRestore(pipeline, listField, originalList, clone);

                int cloneIndex = originalList.Length;
                cameraChanged = true;
                urpData.SetRenderer(cloneIndex);
                // Força a criação do renderer do clone já no Build: o
                // GetRenderer percebe a lista maior e recria os renderers
                // (o padrão volta idêntico, mesmo índice/dados) — melhor
                // aqui, na construção do HUD, do que no meio do primeiro
                // Render() manual do minimapa. Se algo falhar, a reversão
                // abaixo desfaz câmera, lista e clone.
                if (pipeline.GetRenderer(cloneIndex) == null)
                    throw new InvalidOperationException(
                        "GetRenderer(" + cloneIndex + ") retornou null");
                Debug.Log("[CounterMinimap] câmera do minimapa no renderer " +
                          "sem decal '" + clone.name + "' (índice " +
                          cloneIndex + ", clone runtime de '" + source.name +
                          "'); renderer padrão intacto.");
                CacheEnsuredRenderer(mapCamera, pipeline, cloneIndex);
                return true;
            }
            catch (Exception e)
            {
                // Volta tudo ao estado anterior: minimapa no renderer
                // padrão, como era antes desta frente. Cada etapa em try
                // próprio: se restaurar a lista falhar, a câmera ainda
                // volta ao padrão (e vice-versa).
                bool listRestored = !listExtended;
                if (urpData != null && (cameraChanged || pipeline != null))
                {
                    // Mesmo sem esta chamada ter tocado na câmera
                    // (!cameraChanged: exceção na busca do renderer, na
                    // reflexão da lista etc.), um índice anterior velho
                    // de outro pipeline não pode ficar: ele cairia no
                    // fallback com decal + warning a cada Render(), igual
                    // aos retornos de falha sem exceção. Nesse caso só
                    // mexe se o índice anterior é comprovadamente
                    // inseguro; índice anterior seguro (ou ilegível)
                    // fica exatamente como estava.
                    // Restaura o índice anterior só se ele AINDA é um
                    // renderer sem decal seguro neste pipeline (clone
                    // anterior vale, mesmo havendo dedicado preferido —
                    // segurança antes de preferência na reversão);
                    // índice velho de outro pipeline, fora da lista ou
                    // que ganhou decal volta para o padrão (-1).
                    // A validação roda com a lista AINDA estendida por
                    // esta chamada, então o slot recém-anexado
                    // (previousIndex == originalList.Length, ex.: câmera
                    // vinda do clone índice 1 do PC ao migrar para o
                    // Mobile de lista tamanho 1, onde o clone novo entra
                    // exatamente no índice 1) pareceria "seguro" — é o
                    // clone que acabou de falhar — e, restaurada a lista
                    // original logo abaixo, a câmera ficaria num índice
                    // fora da lista: fallback do URP para o padrão COM
                    // decal + warning a cada Render() até o guard
                    // reaplicar. Índice anterior só vale se já existia
                    // na lista original (-1 sempre existe).
                    int restoreIndex = -1;
                    bool shouldRestore = cameraChanged;
                    try
                    {
                        bool previousExistedBeforeExtension =
                            !listExtended || originalList == null
                            || previousIndex < originalList.Length;
                        if (hasPreviousIndex && pipeline != null
                            && previousExistedBeforeExtension
                            && IsSafeNoDecalIndex(pipeline, previousIndex,
                                requirePreferred: false))
                            restoreIndex = previousIndex;
                        else if (hasPreviousIndex && pipeline != null)
                            shouldRestore = true;
                    }
                    catch { /* restaura o padrão abaixo */ }
                    if (shouldRestore)
                    {
                        try { urpData.SetRenderer(restoreIndex); }
                        catch { /* nem a reversão pode quebrar o Build */ }
                    }
                    // Índice anterior ilegível + câmera mexida nesta
                    // chamada: a reversão derrubou a câmera para -1 sem
                    // saber onde ela estava, mas o guard, sem o campo
                    // m_RendererIndex, lê o índice confirmado do cache
                    // como se fosse o real (ReadRendererIndex) — com o
                    // confirmado velho (clone/dedicado) ele ficaria
                    // no-op para sempre e a câmera renderizaria no
                    // padrão COM decal, sem nova tentativa nem log.
                    // Invalidar o confirmado força o guard a reaplicar
                    // (respeitado o respiro de falha dele).
                    if (cameraChanged && !hasPreviousIndex
                        && mapCamera != null && pipeline != null)
                        InvalidateEnsuredRenderer(mapCamera, pipeline);
                }
                if (listExtended && pipeline != null && listField != null
                    && originalList != null)
                {
                    try
                    {
                        listField.SetValue(pipeline, originalList);
                        listRestored = true;
                    }
                    catch { /* clone continua na lista: mantido vivo abaixo */ }
                }
                // O GetRenderer do clone pode ter destruído/recriado os
                // renderers do pipeline no meio do caminho; garante o
                // renderer padrão válido já aqui, não no próximo frame
                // da câmera principal.
                if (pipeline != null)
                {
                    try { pipeline.GetRenderer(-1); }
                    catch { /* o getter do pipeline recria sob demanda */ }
                }
                if (clone != null && listRestored)
                {
                    // O registro de restauração do Editor NÃO sai aqui:
                    // a lista restaurada é a original desta chamada, que
                    // pode ainda conter um clone ANTERIOR desta frente
                    // (ex.: clone A anexado num Build, rejeitado depois
                    // por troca de origem/feature nula, clone B anexado
                    // na migração e GetRenderer(B) falhando — a reversão
                    // volta para a lista com A). Apagar o registro
                    // deixaria A sem remoção ao sair do Play e a fase 2
                    // o destruiria ainda listado no asset (entrada
                    // fake-null serializável como null ao salvar).
                    // Manter o registro é inofensivo quando a lista
                    // restaurada está limpa: a fase 1 filtra só clones
                    // registrados e a fase 2 destrói os não listados,
                    // que é o destino certo ao sair do Play de qualquer
                    // forma; um sucesso posterior só atualiza o Clone.
                    // Clone reutilizado fica guardado para a próxima
                    // tentativa; clone criado nesta chamada é destruído
                    // para não vazar HideAndDontSave a cada falha. Se a
                    // lista NÃO foi restaurada, o clone continua nela e
                    // precisa seguir vivo (referência estática mantida).
                    if (createdClone)
                    {
                        UnregisterRuntimeClone(pipeline, clone);
                        if (s_RuntimeNoDecalClone == clone)
                        {
                            s_RuntimeNoDecalClone = null;
                            s_RuntimeCloneSource = null;
                        }
                        DestroyRuntimeClone(clone);
                    }
                }
                Debug.LogWarning("[CounterMinimap] renderer sem decal não " +
                                 "aplicado (" + e.GetType().Name + ": " +
                                 e.Message + "); minimapa segue no " +
                                 "renderer padrão.");
                return false;
            }
        }

        /// <summary>
        /// Retorno de falha sem exceção do Apply: derruba para o padrão
        /// (-1) um índice anterior que não é renderer sem decal seguro
        /// neste pipeline (velho de outro pipeline após troca
        /// PC&lt;-&gt;Mobile/qualidade, fora da lista, ou que ganhou
        /// decal/SSAO). Sem isto esses retornos — clone indisponível,
        /// fonte não-Universal, lista inacessível, Editor fora do Play —
        /// deixavam o índice velho na câmera: fallback do URP para o
        /// padrão COM decal + warning a cada Render() (20 fps), e o
        /// guard só tentaria de novo após o respiro, falhando igual.
        /// Índice anterior seguro fica (segurança antes de preferência,
        /// como na reversão) e índice ilegível também: sem prova de que
        /// ele é inseguro, derrubar um índice possivelmente certo (ex.:
        /// dedicado posto pela view) para o padrão com decal seria pior.
        /// Nunca lança.
        /// </summary>
        private static void SanitizeRendererIndexOnFailure(
            UniversalAdditionalCameraData urpData,
            UniversalRenderPipelineAsset pipeline, int previousIndex,
            bool hasPreviousIndex)
        {
            try
            {
                if (urpData == null || pipeline == null
                    || !hasPreviousIndex)
                    return;
                if (IsSafeNoDecalIndex(pipeline, previousIndex,
                        requirePreferred: false))
                    return;
                urpData.SetRenderer(-1);
            }
            catch { /* sanitizar nunca pode quebrar o Build/guard */ }
        }

        /// <summary>
        /// Clone de uma tentativa anterior ainda válido para esta origem
        /// (mesmo renderer padrão, não destruído, sem decal/SSAO), ou
        /// null para criar um novo.
        /// </summary>
        private static ScriptableRendererData ReusableRuntimeClone(
            ScriptableRendererData source)
        {
            // Registro inteiro (não só o último clone): na volta a um
            // pipeline anterior cujo clone saiu da lista (restauração de
            // uma falha), o clone daquela origem ainda serve, em vez de
            // vazar um novo a cada troca PC<->Mobile. Compartilhar o
            // mesmo dado entre RPAssets é o desenho normal do asset
            // dedicado; só um pipeline está ativo por vez.
            for (int i = s_RuntimeClones.Count - 1; i >= 0; i--)
            {
                RuntimeCloneRecord record = s_RuntimeClones[i];
                if (record.Source == source
                    && IsReusableClone(record.Clone))
                    return record.Clone;
            }
            if (s_RuntimeCloneSource == source
                && IsReusableClone(s_RuntimeNoDecalClone))
                return s_RuntimeNoDecalClone;
            return null;
        }

        /// <summary>
        /// O objeto tem HideAndDontSave COMPLETO. HideAndDontSave é
        /// flag composta (HideInHierarchy|HideInInspector|
        /// DontSaveInEditor|DontSaveInBuild|DontUnloadUnusedAsset):
        /// testar "&amp; HideAndDontSave != 0" casa com qualquer bit
        /// isolado — ex.: uma feature original só com HideInHierarchy
        /// (comum em sub-assets) passaria por clone nosso e seria
        /// destruída na limpeza de um clone parcial, derrubando a
        /// feature compartilhada do renderer padrão; e um clone só
        /// com HideInHierarchy passaria por não-serializável. Os
        /// clones desta frente recebem a flag inteira
        /// (CloneWithoutDecal), então a máscara completa é o teste.
        /// </summary>
        private static bool HasHideAndDontSave(UnityEngine.Object obj)
        {
            return obj != null
                && (obj.hideFlags & HideFlags.HideAndDontSave)
                    == HideFlags.HideAndDontSave;
        }

        private static bool IsReusableClone(ScriptableRendererData clone)
        {
            if (clone == null || !IsUsableNoDecalRenderer(clone))
                return false;
            // Sem HideAndDontSave o clone poderia ser serializado se o
            // RPAsset fosse salvo com ele anexado no Editor: nesse caso
            // não reutiliza (um clone novo, já marcado, é criado).
            return HasHideAndDontSave(clone);
        }

        /// <summary>
        /// Destrói um clone runtime e as features clonadas dele. Só
        /// destrói feature com HideAndDontSave: se a clonagem falhou no
        /// meio, a lista do clone ainda referencia features originais
        /// compartilhadas com o renderer padrão, que nunca podem ser
        /// destruídas daqui. Um ScriptableRenderer órfão que ainda
        /// referencie as features destruídas as ignora no Dispose
        /// (teste == null + try/catch no URP).
        /// </summary>
        private static void DestroyRuntimeClone(ScriptableRendererData clone)
        {
            if (clone == null) return;
            try
            {
                var features = clone.rendererFeatures;
                if (features != null)
                {
                    foreach (ScriptableRendererFeature feature in features)
                    {
                        if (HasHideAndDontSave(feature))
                            DestroyRuntimeObject(feature);
                    }
                }
            }
            catch { /* limpeza nunca pode quebrar o Build */ }
            try { DestroyRuntimeObject(clone); }
            catch { /* idem */ }
        }

        private static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
#if UNITY_EDITOR
            // Destroy é adiado para o fim do frame e, na saída do Play,
            // o objeto HideAndDontSave sobreviveria para o edit mode.
            UnityEngine.Object.DestroyImmediate(obj);
#else
            UnityEngine.Object.Destroy(obj);
#endif
        }

        private static void RegisterEditorRestore(
            UniversalRenderPipelineAsset pipeline, FieldInfo listField,
            ScriptableRendererData[] originalList, ScriptableRendererData clone)
        {
#if UNITY_EDITOR
            if (!Application.isEditor || !Application.isPlaying) return;
            foreach (EditorPipelineRestore record in s_EditorRestores)
            {
                if (record.Pipeline == pipeline)
                {
                    // Mantém a lista original mais antiga (a verdadeira);
                    // só o clone a destruir pode ter mudado.
                    record.Clone = clone;
                    return;
                }
            }
            s_EditorRestores.Add(new EditorPipelineRestore
            {
                Pipeline = pipeline,
                ListField = listField,
                OriginalList = originalList,
                Clone = clone,
            });
            if (!s_EditorRestoreHooked)
            {
                s_EditorRestoreHooked = true;
                UnityEditor.EditorApplication.playModeStateChanged +=
                    OnEditorPlayModeStateChanged;
            }
#endif
        }

#if UNITY_EDITOR
        private static bool IsRegisteredCloneOf(
            UniversalRenderPipelineAsset pipeline,
            ScriptableRendererData data)
        {
            // ReferenceEquals, não ==: entrada com clone já destruído é
            // fake-null no == do Unity, mas continua sendo a nossa
            // entrada e precisa sair da lista do asset.
            if (ReferenceEquals(data, null)) return false;
            foreach (RuntimeCloneRecord record in s_RuntimeClones)
            {
                if (record.Pipeline == pipeline
                    && ReferenceEquals(record.Clone, data))
                    return true;
            }
            return false;
        }

        private static void OnEditorPlayModeStateChanged(
            UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode)
                return;
            UnityEditor.EditorApplication.playModeStateChanged -=
                OnEditorPlayModeStateChanged;
            s_EditorRestoreHooked = false;

            // Fase 1: tira TODOS os clones registrados de cada pipeline
            // tocado, filtrando a lista atual — não só "original+1 com o
            // clone no fim": trocas PC<->Mobile podem ter anexado mais de
            // um clone ao mesmo pipeline, e mudanças alheias durante o
            // Play são preservadas (só entradas idênticas aos nossos
            // clones saem; ReferenceEquals não confunde entrada nula
            // alheia com clone destruído/fake-null).
            foreach (EditorPipelineRestore record in s_EditorRestores)
            {
                try
                {
                    if (record.Pipeline == null || record.ListField == null)
                        continue;
                    var current = record.ListField.GetValue(record.Pipeline)
                        as ScriptableRendererData[];
                    if (current == null) continue;
                    var kept = new List<ScriptableRendererData>(current.Length);
                    foreach (ScriptableRendererData data in current)
                    {
                        if (!IsRegisteredCloneOf(record.Pipeline, data))
                            kept.Add(data);
                    }
                    if (kept.Count != current.Length)
                        record.ListField.SetValue(record.Pipeline,
                            kept.ToArray());
                }
                catch { /* sair do Play nunca pode travar por isto */ }
            }

            // Fase 2: só destrói clone que não ficou listado em nenhum
            // pipeline tocado (um clone compartilhado entre PC/Mobile só
            // pode morrer depois de sair das duas listas; se algo o
            // moveu para uma lista que não controlamos, ele segue vivo).
            var clones = new List<ScriptableRendererData>();
            foreach (RuntimeCloneRecord record in s_RuntimeClones)
            {
                if (record.Clone != null
                    && !clones.Contains(record.Clone))
                    clones.Add(record.Clone);
            }
            foreach (ScriptableRendererData clone in clones)
            {
                bool stillListed = false;
                foreach (EditorPipelineRestore record in s_EditorRestores)
                {
                    try
                    {
                        if (record.Pipeline == null
                            || record.ListField == null)
                            continue;
                        var current = record.ListField
                            .GetValue(record.Pipeline)
                            as ScriptableRendererData[];
                        if (current == null) continue;
                        foreach (ScriptableRendererData data in current)
                        {
                            if (ReferenceEquals(data, clone))
                                stillListed = true;
                        }
                    }
                    catch { /* idem: não trava a saída do Play */ }
                }
                if (!stillListed) DestroyRuntimeClone(clone);
            }
            s_EditorRestores.Clear();
            s_RuntimeClones.Clear();
            s_RuntimeNoDecalClone = null;
            s_RuntimeCloneSource = null;
            // Câmeras/pipelines do Play morrem aqui; sem limpar, o guard
            // do próximo Play compararia contra objetos destruídos (a
            // poda no acesso os tiraria, mas referência morta não fica —
            // e o respiro de falha do Play anterior não pode segurar a
            // primeira aplicação do próximo).
            s_GuardCache.Clear();
        }
#endif

        /// <summary>
        /// Candidatas a câmera do minimapa agora: nome fixo, desligada
        /// (só Render() manual), ortográfica e com RenderTexture. O
        /// filtro pela RT exclui a câmera antiga de um Init repetido,
        /// cuja destruição é adiada para o fim do frame mas já teve o
        /// targetTexture zerado (CounterMinimapView.DestroyMinimapCamera).
        /// Nunca lança: snapshot vazio só degrada a identificação da
        /// câmera nova para "candidata única" em FindMinimapCamera.
        /// </summary>
        private static Camera[] SnapshotMinimapCameras()
        {
            try
            {
                var cameras = new List<Camera>();
                foreach (Camera cam in
                         UnityEngine.Object.FindObjectsByType<Camera>(
                             FindObjectsInactive.Include,
                             FindObjectsSortMode.None))
                {
                    if (IsMinimapCamera(cam)) cameras.Add(cam);
                }
                return cameras.ToArray();
            }
            catch { /* snapshot é só identificação; Build segue */ }
            return Array.Empty<Camera>();
        }

        private static bool IsMinimapCamera(Camera cam)
        {
            // Ordem barata primeiro: o guard chama isto para TODA câmera
            // a cada frame — a principal (ligada) sai sem ler o nome
            // (getter que aloca string) nem a targetTexture.
            return cam != null && !cam.enabled && cam.orthographic
                && cam.targetTexture != null
                && cam.name == "HudMinimapCamera";
        }

        /// <summary>
        /// A câmera do minimapa DESTE Build, por identidade — nunca pela
        /// ordem da busca global (com dois Builds vivos, a primeira da
        /// busca poderia ser a câmera antiga, e a nova ficaria no
        /// renderer com decal). Critérios, nesta ordem:
        ///   1) a candidata cuja RenderTexture é exatamente a textura
        ///      da RawImage deste Build (o Init liga as duas na mesma
        ///      RT): é a ligação real câmera->painel, resolve até o
        ///      caso de várias câmeras antigas e nenhuma nova, que
        ///      antes retornava null e deixava a câmera viva no
        ///      renderer padrão com decal;
        ///   2) a candidata que não estava no snapshot pré-Init
        ///      (nasceu neste Build; cobre RawImage ainda sem textura);
        ///   3) candidata única (Init que reutilizou a existente).
        /// Várias candidatas sem nenhum dos critérios é ambíguo e
        /// retorna null, em vez de mexer na câmera errada.
        /// </summary>
        private static Camera FindMinimapCamera(
            Camera[] preExistingCameras, RawImage mapImage)
        {
            // Textura da RawImage lida uma vez e com guarda: getter que
            // lança ou imagem destruída só perde o critério 1.
            Texture mapTexture = null;
            try
            {
                if (mapImage != null) mapTexture = mapImage.texture;
            }
            catch { /* segue pelos critérios 2/3 */ }

            Camera newCamera = null;
            Camera onlyCandidate = null;
            int candidateCount = 0;
            foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!IsMinimapCamera(cam)) continue;
                // Critério 1: mesma RT da RawImage. ReferenceEquals,
                // não o == do Unity: identidade pura, sem
                // fake-null/hash de objeto destruído no caminho.
                if (mapTexture != null
                    && ReferenceEquals(cam.targetTexture, mapTexture))
                    return cam;
                bool preExisting = false;
                if (preExistingCameras != null)
                {
                    foreach (Camera old in preExistingCameras)
                    {
                        if (ReferenceEquals(old, cam))
                        {
                            preExisting = true;
                            break;
                        }
                    }
                }
                if (!preExisting && newCamera == null) newCamera = cam;
                onlyCandidate = cam;
                candidateCount++;
            }
            if (newCamera != null) return newCamera;
            return candidateCount == 1 ? onlyCandidate : null;
        }

        /// <summary>
        /// Desligamentos seguros da câmera do minimapa, reaplicados aqui
        /// (idempotentes, só no Build) mesmo já existindo no
        /// CreateMinimapCamera da view: se lá o GetUniversalAdditional-
        /// CameraData falhou ou um caminho futuro criar a câmera sem
        /// eles, esta câmera ortográfica manual para RT pequena não
        /// pode herdar pós-processamento/volume (material de pós sem
        /// postProcessData no renderer dedicado = NRE/magenta), cópias
        /// de depth/opaque texture, sombras, AA/HDR/MSAA — nada disso é
        /// visível numa planta fosca tingida e tudo isso é superfície
        /// de NRE/magenta/custo num Render() manual. Try próprio: se
        /// algum setter lançar, o caminho do renderer sem decal segue
        /// (e vice-versa — falha do renderer não desfaz isto, porque
        /// os desligamentos também protegem no renderer padrão).
        /// </summary>
        private static void HardenMinimapCamera(Camera mapCamera,
            UniversalAdditionalCameraData urpData)
        {
            try
            {
                urpData.renderShadows = false;
                urpData.renderPostProcessing = false;
                urpData.requiresDepthTexture = false;
                urpData.requiresColorTexture = false;
                urpData.antialiasing = AntialiasingMode.None;
                urpData.dithering = false;
                urpData.stopNaN = false;
                urpData.volumeLayerMask = 0;
                mapCamera.allowHDR = false;
                mapCamera.allowMSAA = false;
                mapCamera.depthTextureMode = DepthTextureMode.None;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CounterMinimap] desligamentos seguros " +
                                 "da câmera do minimapa falharam (" +
                                 e.GetType().Name + ": " + e.Message +
                                 "); seguindo para o renderer sem decal.");
            }
        }

        // Nome/índice do asset dedicado criado pelo setup do Editor
        // (MinimapRendererSetup): é o renderer que o minimapa deve usar
        // quando ele já existe na lista do pipeline.
        private const string MinimapRendererName = "Minimap_Renderer";
        private const int MinimapRendererIndex = 1;

        /// <summary>
        /// Um candidato só serve se for UniversalRendererData vivo, com
        /// lista de features e sem DecalRendererFeature nem SSAO (nem
        /// inativos — ver HasBlockedFeature). Exigir
        /// UniversalRendererData evita cair num renderer 2D ou afim que
        /// por acaso também não tenha decal. Entrada destruída
        /// (fake-null, pega pelo == null do Unity antes de qualquer
        /// acesso a membro) ou sem lista de features é rejeitada: o
        /// construtor do ScriptableRenderer itera rendererFeatures sem
        /// testar null e estouraria NRE no GetRenderer.
        /// </summary>
        private static bool IsUsableNoDecalRenderer(
            ScriptableRendererData data)
        {
            if (data == null || !(data is UniversalRendererData)
                || data.rendererFeatures == null)
                return false;
            foreach (ScriptableRendererFeature feature
                     in data.rendererFeatures)
            {
                // Feature nula/destruída (script faltando no asset)
                // desqualifica: o dedicado/clone não é o renderer já
                // provado da câmera principal, e cair no clone runtime
                // (que remove as nulas) é o caminho seguro.
                if (feature == null || IsBlockedFeature(feature))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// O índice aponta, AGORA, para um renderer sem decal/SSAO
        /// aceitável neste pipeline? Com requirePreferred, só o
        /// "Minimap_Renderer" válido no índice 1 serve quando ele existe
        /// (é a preferência: câmera num clone/-1 migra para ele); sem
        /// ele, clone registrado desta frente ou -1 com padrão já limpo
        /// servem. Sem requirePreferred (reversão de falha), qualquer
        /// um desses serve, mesmo havendo dedicado — voltar ao clone
        /// anterior é melhor que cair no padrão com decal. Qualquer
        /// outro índice/renderer (inclusive dedicado fora do índice 1
        /// ou com decal) não serve. Nunca lança.
        /// </summary>
        private static bool IsSafeNoDecalIndex(
            UniversalRenderPipelineAsset pipeline, int index,
            bool requirePreferred)
        {
            try
            {
                if (pipeline == null) return false;
                ReadOnlySpan<ScriptableRendererData> list =
                    pipeline.rendererDataList;
                if (list.Length == 0) return false;

                bool dedicatedValid = MinimapRendererIndex < list.Length
                    && IsUsableNoDecalRenderer(list[MinimapRendererIndex])
                    && string.Equals(list[MinimapRendererIndex].name,
                        MinimapRendererName,
                        StringComparison.OrdinalIgnoreCase);
                if (dedicatedValid && requirePreferred)
                    return index == MinimapRendererIndex;
                if (index == MinimapRendererIndex && dedicatedValid)
                    return true;

                ScriptableRendererData source =
                    list[GetDefaultRendererIndex(pipeline, list.Length)];
                if (index == -1)
                {
                    // Mesmo critério do Apply para ficar no padrão:
                    // Universal, com lista e sem decal/SSAO. Feature
                    // nula aqui não desqualifica — é o renderer que a
                    // câmera principal já usa, e exigir mais faria o
                    // guard reaplicar (e logar) a cada Render.
                    return source != null
                        && source is UniversalRendererData
                        && source.rendererFeatures != null
                        && !HasBlockedFeature(source);
                }
                if (index < 0 || index >= list.Length) return false;
                ScriptableRendererData data = list[index];
                return IsUsableNoDecalRenderer(data)
                    && IsRegisteredRuntimeClone(pipeline, source, data);
            }
            catch { return false; }
        }

        /// <summary>
        /// Índice do renderer sem decal já existente a usar; -1 para
        /// cair no clone runtime. Aceitação ESTRITA, só dois casos:
        ///   1) "Minimap_Renderer" exatamente no índice 1 e sem
        ///      decal/SSAO — o asset dedicado do setup, na posição
        ///      combinada dos RPAssets;
        ///   2) o clone runtime desta frente já anexado à lista num
        ///      Build anterior, reconhecido por IDENTIDADE no registro
        ///      de clones deste pipeline/origem (nunca por nome).
        /// Qualquer outro renderer — inclusive um "Minimap_Renderer"
        /// fora do índice 1, com decal/SSAO (mesmo inativo), ou outro
        /// renderer sem decal de outra finalidade/qualidade — é
        /// ignorado e o clone runtime cobre o caso com os mesmos dados
        /// do padrão. O caso 1 vence o 2: se o asset dedicado apareceu depois de um
        /// clone já anexado, o asset é o preferido. Pipeline
        /// nulo/destruído retorna -1 sem tocar em membro algum.
        /// </summary>
        private static int FindNoDecalRendererIndex(
            UniversalRenderPipelineAsset pipeline)
        {
            if (pipeline == null) return -1;
            ReadOnlySpan<ScriptableRendererData> list = pipeline.rendererDataList;

            if (MinimapRendererIndex < list.Length)
            {
                ScriptableRendererData dedicated = list[MinimapRendererIndex];
                if (IsUsableNoDecalRenderer(dedicated)
                    && string.Equals(dedicated.name, MinimapRendererName,
                        StringComparison.OrdinalIgnoreCase))
                    return MinimapRendererIndex;
            }

            // Clone já anexado a ESTE pipeline a partir do padrão atual
            // dele (registro inteiro, não só o último clone: voltar de
            // Mobile para PC reencontra o clone do PC em vez de anexar
            // outro). Clone de origem/pipeline diferente não serve.
            if (list.Length == 0) return -1;
            ScriptableRendererData source =
                list[GetDefaultRendererIndex(pipeline, list.Length)];
            for (int i = 0; i < list.Length; i++)
            {
                if (IsUsableNoDecalRenderer(list[i])
                    && IsRegisteredRuntimeClone(pipeline, source, list[i]))
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// O renderer tem DecalRendererFeature ou SSAO na lista, ATIVOS
        /// OU NÃO. Inativo não é inofensivo: o construtor do
        /// ScriptableRenderer (URP 17.3, ScriptableRenderer.cs) chama
        /// feature.Create() em todas as features sem olhar isActive —
        /// só o AddRenderPasses pula as inativas. Ou seja, um decal
        /// "desligado" no Inspector ainda cria os materiais/shaders do
        /// passe (NRE/magenta se o shader sair do build) e um SSAO
        /// inativo idem; o renderer do minimapa não pode conter
        /// nenhum dos dois, igual ao asset dedicado do setup
        /// (Minimap_Renderer nasce sem decal e sem SSAO).
        /// </summary>
        private static bool HasBlockedFeature(ScriptableRendererData data)
        {
            if (data == null || data.rendererFeatures == null) return false;
            foreach (ScriptableRendererFeature feature in data.rendererFeatures)
            {
                if (feature != null && IsBlockedFeature(feature))
                    return true;
            }
            return false;
        }

        private static bool IsBlockedFeature(ScriptableRendererFeature feature)
        {
            return feature is DecalRendererFeature
                || feature is ScreenSpaceAmbientOcclusion;
        }

        /// <summary>
        /// Índice do renderer padrão (campo interno, sem getter público);
        /// qualquer falha ou valor fora da lista cai para 0 — é o valor
        /// dos dois RPAssets do projeto e o fallback plausível do URP.
        /// (Clampar um índice inválido para o ÚLTIMO renderer clonaria
        /// um renderer arbitrário, não o padrão.)
        /// </summary>
        // Campo em cache: o guard chama isto a cada Render() do
        // minimapa (20 fps) ao validar o índice confirmado.
        private static FieldInfo s_DefaultRendererIndexField;
        private static bool s_DefaultRendererIndexFieldSearched;

        private static int GetDefaultRendererIndex(
            UniversalRenderPipelineAsset pipeline, int listLength)
        {
            try
            {
                if (!s_DefaultRendererIndexFieldSearched)
                {
                    s_DefaultRendererIndexFieldSearched = true;
                    s_DefaultRendererIndexField =
                        typeof(UniversalRenderPipelineAsset).GetField(
                            "m_DefaultRendererIndex",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (s_DefaultRendererIndexField?.GetValue(pipeline)
                        is int index
                    && index >= 0 && index < listLength)
                    return index;
            }
            catch { /* usa o 0 abaixo */ }
            return 0;
        }

        /// <summary>
        /// Clone do renderer de origem sem nenhuma DecalRendererFeature
        /// nem SSAO (ativos ou não — o PC_Renderer tem os dois ativos, o
        /// Mobile_Renderer só o decal; o clone fica igual ao asset
        /// dedicado Minimap_Renderer, que nasce sem nenhum dos dois).
        /// As demais features também são clonadas (em vez de compartilhadas
        /// com o renderer padrão): uma mesma instância em dois
        /// ScriptableRenderers receberia Create()/Dispose() em dobro e o
        /// Dispose de um renderer derrubaria a feature do outro.
        /// HideAndDontSave: o clone é só runtime, nunca vira asset.
        /// Qualquer falha destrói o clone parcial (só as features já
        /// clonadas — ver DestroyRuntimeClone) e retorna null, para a
        /// tentativa não vazar objetos nem tocar nas features originais.
        /// </summary>
        private static ScriptableRendererData CloneWithoutDecal(
            ScriptableRendererData source)
        {
            ScriptableRendererData clone = null;
            try
            {
                if (source == null || source.rendererFeatures == null)
                    return null;
                clone = UnityEngine.Object.Instantiate(source);
                if (clone == null) return null;
                clone.name = source.name + "_MinimapNoDecal";
                clone.hideFlags = HideFlags.HideAndDontSave;
                // Sem native render pass no clone (PC/Mobile_Renderer têm
                // m_UseNativeRenderPass: 1; o asset dedicado nasce com 0):
                // é estrutura de passes, não variante de shader, então
                // desligar não arrisca variante removida do build — e
                // tira a RT ortográfica pequena do caminho de RenderPass
                // nativo, superfície extra de NRE sem ganho numa planta
                // fosca. O renderingMode, ao contrário, fica EXATAMENTE o
                // da origem (Forward+ nos dois): trocá-lo no clone
                // runtime pediria variantes que o stripping pode ter
                // removido por nenhum asset da lista usá-las (magenta).
                clone.useNativeRenderPass = false;

                var features = clone.rendererFeatures;
                if (features == null)
                {
                    DestroyRuntimeClone(clone);
                    return null;
                }
                for (int i = features.Count - 1; i >= 0; i--)
                {
                    ScriptableRendererFeature feature = features[i];
                    if (feature == null || IsBlockedFeature(feature))
                    {
                        features.RemoveAt(i);
                        continue;
                    }
                    ScriptableRendererFeature featureClone =
                        UnityEngine.Object.Instantiate(feature);
                    if (featureClone == null)
                    {
                        // Sem a feature o mapa ainda renderiza; com uma
                        // entrada nula o URP só a pula. Melhor remover.
                        features.RemoveAt(i);
                        continue;
                    }
                    featureClone.name = feature.name;
                    featureClone.hideFlags = HideFlags.HideAndDontSave;
                    features[i] = featureClone;
                }
                if (HasBlockedFeature(clone))
                {
                    DestroyRuntimeClone(clone);
                    return null; // não deveria acontecer
                }
                SyncRendererFeatureMap(clone);
                // ScriptableRendererData.SetDirty só marca isInvalidated
                // (renderer nasce dos dados já sem decal); não é o
                // EditorUtility.SetDirty e não torna clone/pipeline
                // salvável — nada aqui persiste o clone em asset.
                clone.SetDirty();
                return clone;
            }
            catch (Exception e)
            {
                DestroyRuntimeClone(clone);
                Debug.LogWarning("[CounterMinimap] clone sem decal falhou (" +
                                 e.GetType().Name + ": " + e.Message +
                                 "); minimapa segue no renderer padrão.");
                return null;
            }
        }

        /// <summary>
        /// Mantém m_RendererFeatureMap (ids dos sub-assets das features,
        /// só usado pela validação no Editor) do mesmo tamanho da lista
        /// de features do clone: remover decal/SSAO sem tocar no mapa
        /// deixaria os dois dessincronizados. Best-effort via reflexão —
        /// em runtime o mapa não é lido.
        /// </summary>
        private static void SyncRendererFeatureMap(ScriptableRendererData clone)
        {
            try
            {
                FieldInfo mapField = typeof(ScriptableRendererData).GetField(
                    "m_RendererFeatureMap",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                mapField?.SetValue(clone,
                    new List<long>(new long[clone.rendererFeatures.Count]));
            }
            catch { /* mapa é só validação de Editor; segue sem sincronizar */ }
        }

        /// <summary>
        /// Faixa "N | Jogadores restantes" logo abaixo do minimapa (mesma
        /// largura dele, sem cobri-lo): número em destaque, separador fino,
        /// rótulo branco em duas linhas, sem ícone.
        /// </summary>
        private static Text BuildCounter(RectTransform parent)
        {
            var panel = HudTheme.RectAt(parent, "PlayersRemainingPanel",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(CounterWidth, CounterHeight),
                new Vector2(MarginLeft, -(MarginTop + MapHeight + GapBelowMap)));
            HudTheme.AddImage(panel, HudTheme.RoundedPanel, CounterPanel);

            // Número em destaque (zona esquerda da faixa). Fonte 30
            // (glifo ~21 px; 2 dígitos ~34 px cabem na zona de ~44 px) +
            // inset de 10 px à esquerda e 5 px em cima/embaixo + Truncate
            // contêm o número sempre dentro da área pintada do painel,
            // fora da curva do canto arredondado (lição do polimento 2 da
            // fase 1, quando fonte 40 vazava sobre o cenário claro).
            var numberRect = HudTheme.Rect(panel, "Count",
                new Vector2(0f, 0f), new Vector2(0.25f, 1f),
                new Vector2(10f, 5f), new Vector2(-2f, -5f));
            Text numberText = HudTheme.AddText(numberRect, "0", 30,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);
            numberText.horizontalOverflow = HorizontalWrapMode.Wrap;
            numberText.verticalOverflow = VerticalWrapMode.Truncate;

            // Separador vertical fino.
            var separator = HudTheme.Rect(panel, "Separator",
                new Vector2(0.27f, 0.20f), new Vector2(0.27f, 0.80f),
                new Vector2(-1f, 0f), new Vector2(1f, 0f));
            var separatorImage = separator.gameObject.AddComponent<Image>();
            separatorImage.color = HudTheme.Border;
            separatorImage.raycastTarget = false;

            // Rótulo em duas linhas: na largura do mapa (227 px) a frase
            // em uma linha só caberia em fonte ~15 px (em fonte 22 ela
            // mede ~221 px, medido na fase 1). "Jogadores / restantes"
            // em fonte 17 (linha maior ~85 px, zona de ~145 px; duas
            // linhas de ~20 px cabem nos 50 px da faixa) mantém o texto
            // inteiro e legível. Inset direito de 12 px + Wrap/Truncate
            // garantem o texto sempre dentro do painel, mesmo se a
            // personalização encolher a faixa.
            var labelRect = HudTheme.Rect(panel, "Label",
                new Vector2(0.315f, 0f), new Vector2(1f, 1f),
                Vector2.zero, new Vector2(-12f, 0f));
            Text labelText = HudTheme.AddText(labelRect, "Jogadores\nrestantes", 17,
                TextAnchor.MiddleLeft, HudTheme.TextWhite);
            labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
            labelText.verticalOverflow = VerticalWrapMode.Truncate;
            labelText.lineSpacing = 0.95f;

            return numberText;
        }

        /// <summary>
        /// Minimapa: moldura de borda fina cinza + recorte arredondado (Mask) com a
        /// RenderTexture da câmera superior, seta ciano central e "N" interno.
        /// </summary>
        private static void BuildMinimap(RectTransform parent,
            out RectTransform arrow, out RawImage mapImage,
            out MinimapOutlineGraphic outline)
        {
            var mapRoot = HudTheme.RectAt(parent, "Minimap",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(MapWidth, MapHeight),
                new Vector2(MarginLeft, -MarginTop));

            // Moldura: o sprite arredondado tingido de cinza claro; o recorte interno
            // (inset de 2 px) cobre o centro e sobra só a borda fina, como na referência.
            HudTheme.AddImage(mapRoot, HudTheme.RoundedPanel, MapBorder);

            var clip = HudTheme.Rect(mapRoot, "MapClip",
                Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            HudTheme.AddImage(clip, HudTheme.RoundedPanel, Color.white);
            var mask = clip.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            // Fundo escuro translúcido atrás da RenderTexture (que também é
            // semitransparente nas áreas vazias): PanelDark, o mesmo padrão
            // escuro do contador — na captura 2 o fundo era cinza opaco e na
            // referência é azul-marinho translúcido.
            var background = HudTheme.Rect(clip, "MapBackground",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddImage(background, HudTheme.RoundedPanel, PanelDark);

            // Inset de só 3 px (polimento 2): o objetivo agora é o mapa
            // PREENCHER o painel como na referência, sem faixa vazia grande;
            // o respiro de 6 px do polimento 1 só aumentava a faixa cinza.
            // A seta fica na posição real do jogador dentro desta área
            // (centro, salvo deslocamento pequeno perto das bordas — ver
            // CounterMinimapView).
            var rawRect = HudTheme.Rect(clip, "MapImage",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            mapImage = rawRect.gameObject.AddComponent<RawImage>();
            mapImage.color = MapTint; // esmaece/tinge a geometria (ver MapTint)
            mapImage.raycastTarget = false;

            // Véu azul-marinho translúcido sobre a RT (abaixo da seta e do
            // "N"): uniformiza o desenho fosco e dessatura cores residuais.
            var veil = HudTheme.Rect(clip, "MapVeil",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            HudTheme.AddImage(veil, HudTheme.RoundedPanel, MapVeil);

            // Contornos em linhas da geometria (planta), sobre o véu e sob a
            // seta/"N". Mesmo inset da RawImage para a projeção mundo->painel
            // coincidir exatamente com a RenderTexture.
            var outlineRect = HudTheme.Rect(clip, "MapOutline",
                Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            outline = outlineRect.gameObject.AddComponent<MinimapOutlineGraphic>();
            // Linha SÓLIDA, explícita nos três multiplicadores de alfa:
            // cor com alfa 1 (MapOutline), CanvasRenderer em 1 e material
            // nulo = material UI padrão (sem material customizado que
            // possa vir quebrado/magenta ou translúcido). O único alfa
            // que continua valendo é o CanvasGroup da personalização
            // (opacidade do elemento escolhida pelo jogador).
            Color solidOutline = MapOutline;
            solidOutline.a = 1f;
            outline.color = solidOutline;
            outline.material = null;
            outline.canvasRenderer.SetAlpha(1f);
            outline.raycastTarget = false;

            // Seta ciano na posição real do jogador (centro, salvo perto das
            // bordas da arena; gira conforme o heading — ver a view).
            arrow = HudTheme.RectAt(clip, "PlayerArrow",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(32f, 32f), Vector2.zero);
            HudTheme.AddImage(arrow, GetArrowSprite(), Color.white);

            // "N" de norte no canto superior direito interno (mapa fixo, norte para cima).
            var northRect = HudTheme.RectAt(clip, "North",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(28f, 28f), new Vector2(-7f, -4f));
            HudTheme.AddText(northRect, "N", 20,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            // PERFORMANCE (sub-canvases dinâmicos, fase 1): Canvas só
            // visual no PRÓPRIO "Minimap" (moldura, MapClip+Mask, fundo,
            // RawImage, véu, contornos, seta e "N" dentro; o contador
            // PlayersRemainingPanel fica FORA, no batch raiz — ele só
            // muda quando o número muda). A seta gira/anda por frame e
            // os contornos reconstróem a cada Render do mapa (20 fps):
            // sem o sub-canvas isso sujava o batch raiz inteiro
            // (>100 gráficos) durante movimento/arrasto de câmera; com
            // ele, só os ~8 gráficos do minimapa são reconstruídos.
            // NÃO pôr Canvas no MapClip nem entre o Mask e os filhos
            // dele: o stencil dos cantos arredondados precisa ficar no
            // mesmo batch que os gráficos recortados — aqui Mask e
            // recortados estão todos dentro deste sub-canvas.
            // Nenhum gráfico do minimapa recebe toque (verificado um a
            // um nesta fase: moldura/fundo/véu/seta via AddImage com
            // raycast=false, MapClip idem, RawImage e contornos com
            // raycastTarget=false explícito, "N" via AddText false) —
            // nada precisou ser corrigido, e a guarda de
            // desenvolvimento do helper loga erro se isso regredir.
            // Nome/caminho (CounterMinimap/Minimap), âncoras, pivô,
            // tamanho e ordem de irmãos intactos: a personalização
            // continua achando o elemento pelo catálogo, arrastar/
            // escala/layout salvo antigo valem sem migração. Alpha:
            // o do grupo raiz (0 nos menus) NÃO atravessa o Canvas
            // aninhado, e o SetMapShown da view só desliga RawImage/
            // contornos/seta — moldura/fundo/véu/"N" vazariam sobre o
            // menu. O helper instala CanvasGroup interno +
            // HudDynamicCanvas no mesmo GameObject mantendo
            // group.alpha = opacidade salva (delegada pela
            // personalização via ElementAlpha) × raiz × ancestrais,
            // aplicado já na instalação e só escrito na transição.
            HudTheme.AddDynamicCanvas(mapRoot);
        }

        // Sprite da seta em cache: um Build repetido (bootstrap reconstruído)
        // reusava vazando textura+sprite novos a cada vez. O teste == null
        // cobre o fake-null se um UnloadUnusedAssets destruir o cacheado.
        private static Sprite s_ArrowSprite;

        private static Sprite GetArrowSprite()
        {
            if (s_ArrowSprite == null) s_ArrowSprite = MakeArrowSprite();
            return s_ArrowSprite;
        }

        /// <summary>
        /// Seta procedural apontando para cima (norte): ponta de flecha ciano com
        /// contorno escuro fino, como na referência. Sem neon/brilho.
        /// </summary>
        private static Sprite MakeArrowSprite()
        {
            const int size = 72;
            // Polígono da seta em coordenadas da textura (y para cima).
            Vector2[] poly =
            {
                new Vector2(36f, 66f),  // ponta
                new Vector2(58f, 12f),  // asa direita
                new Vector2(36f, 26f),  // entalhe central
                new Vector2(14f, 12f),  // asa esquerda
            };
            var outline = new Color(0.05f, 0.12f, 0.18f, 0.9f);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                Color c = Color.clear;
                if (PointInPolygon(p, poly))
                {
                    float edge = DistanceToPolygon(p, poly);
                    c = edge < 2.2f ? outline : ArrowCyan;
                    c.a *= Mathf.Clamp01(edge + 0.5f); // suavização de ~1 px
                }
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) &&
                    p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static float DistanceToPolygon(Vector2 p, Vector2[] poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                best = Mathf.Min(best, DistanceToSegment(p, poly[j], poly[i]));
            return best;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)
                : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
