using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.CounterMinimap
{
    /// <summary>
    /// Lógica viva do minimapa + contador (Frente 2 da fase 3; bloco no
    /// canto superior esquerdo, geometria em CounterMinimapModule):
    ///
    /// 1) Jogadores restantes — número REAL de jogadores vivos: percorre os objetos
    ///    spawnados do Netcode (<see cref="NetworkSpawnManager.SpawnedObjectsList"/>,
    ///    que existe em todos os clientes, ao contrário de ConnectedClientsList),
    ///    pega o <see cref="CorePlayerState"/> de cada jogador (deduplicado por
    ///    OwnerClientId) e conta os vivos: LifeState != Eliminated (IsActive) e,
    ///    havendo <see cref="CoreStatsHandler"/> com o stat de vida já replicado,
    ///    IsAlive (vida &gt; 0, atualizado em todos os clientes via NetworkList).
    ///    Sem o stat de vida ainda (jogador recém-entrado: o dono ainda não
    ///    populou a NetworkList, ou ela ainda não chegou neste cliente), o
    ///    IsAlive do template lê false — UpdateAliveState roda no
    ///    OnNetworkSpawn com a lista vazia e GetCurrentValue devolve 0 para
    ///    stat ausente — então "sem stat ainda" conta como vivo quando
    ///    IsActive (ver CountIfAlive). Eliminação real não é mascarada: ela
    ///    exige o stat presente e zerado (e o LifeState Eliminated, que
    ///    sozinho já zera a contagem). Atualiza na hora pelo evento
    ///    OnLifeStateChanged e por uma recontagem leve a cada 0,25 s (cobre
    ///    spawn/despawn e mudança de vida). Sem Netcode ativo, cai para
    ///    FindObjectsByType&lt;CorePlayerState&gt;. Mesmo que a sessão do template
    ///    limite a 4 jogadores, mostra o número real presente — por ordem do
    ///    Fabio, nada de falsear para 45 em demo: na captura solo mostra 1.
    ///
    /// 2) Minimapa — câmera ortográfica com norte para cima (+Z) seguindo o
    ///    jogador local, renderizando a geometria do cenário de cima para uma
    ///    RenderTexture pequena (256×237, mesma proporção ~1,08 do painel
    ///    227×210 da fase 3, sem MSAA/HDR) exibida num RawImage
    ///    tingido de azul-acinzentado fosco (ver CounterMinimapModule.MapTint).
    ///    Perto das bordas da arena o centro da câmera é limitado (clamp) para
    ///    não sobrar faixa vazia grande no painel; a seta então sai pouco do
    ///    centro, sempre na posição REAL do jogador dentro do mapa (nunca
    ///    falseada) e girando conforme a direção da câmera (no FreeLook o
    ///    personagem é desacoplado e só gira ao andar; no Aim os dois
    ///    apontam juntos). Fase 2: sobre o preenchimento escurecido, os
    ///    contornos das peças do cenário são desenhados em linhas claras
    ///    (MinimapOutlineGraphic, planta como na referência) no mesmo tique
    ///    e com a mesma vista do Render. Renderers que não são malha
    ///    do cenário (corpo skinned, partículas, trails) são ocultados só
    ///    durante o Render() do minimapa; MeshRenderers pequenos coloridos
    ///    (pads, blocos glowing, pickups) têm o material trocado por um fosco
    ///    azul-acinzentado só durante esse Render() — a cor some de vez, a
    ///    forma fica como geometria fosca (sem buraco no mapa) — e tudo é
    ///    restaurado em seguida (finally), sem editar a cena, sem mudar
    ///    layers do template e sem afetar a câmera principal.
    ///    Custo: uma segunda renderização da geometria próxima a no máximo 20 fps,
    ///    com culling Default+Water; a câmera fica desligada (enabled = false)
    ///    e só renderiza via Render() manual quando há jogador local.
    ///    Sem zona segura/perigo, círculos, temporizador ou legendas.
    /// </summary>
    // Depois do Cinemachine (que atualiza a câmera no LateUpdate): a seta e
    // o centro do mapa leem posição/rotação já finais do frame, sem atraso
    // de um frame em relação ao que está na tela.
    [DefaultExecutionOrder(1000)]
    public sealed class CounterMinimapView : MonoBehaviour
    {
        // --- Contador ---
        private const float RecountInterval = 0.25f;

        // --- Minimapa ---
        private const int MapTextureWidth = 256;    // resolução modesta (desempenho Android)
        private const int MapTextureHeight = 237;   // proporção ~1,08, como o painel 227×210
        // Enquadramento — histórico: orthographicSize=24 (arena inteira)
        // deixava metade do painel vazia no spawn NW; 10,5 (polimento 1)
        // preencheu altura e ~2/3 da largura, mas na captura 2 ainda sobrava
        // o terço esquerdo vazio cinza (geometria só a partir de x≈1455 de
        // 1383–1636 da RT, ~28% de faixa vazia a oeste do jogador, que nasce
        // perto da borda oeste da arena).
        //
        // Polimento 2 — zoom + clamp combinados:
        //  * orthographicSize=8,5 mostra 17 m em Z e ~18,4 m em X. No spawn a
        //    geometria se estende ~4,9 m a oeste e ~7,9 m ao norte do jogador
        //    (medido na captura 2), então mesmo sem clamp as faixas vazias
        //    cairiam para ~23% (oeste) e ~4% (norte).
        //  * O centro da câmera é limitado aos limites da arena conhecida
        //    (~50×41 m: centros das peças X -21,0..+25,4, Z -32,0..+4,9 no
        //    YAML da cena "[BB] Shooter.unity", mais a meia-peça de margem),
        //    recuado de meia-vista para a vista nunca passar muito da arena.
        //  * O deslocamento câmera×jogador é LIMITADO (MaxCameraOffset):
        //    a seta sai no máximo ~12% da largura/altura do centro, e só
        //    perto das bordas; ela é desenhada na posição real do jogador
        //    dentro da vista (offset proporcional), nunca falseada. No spawn
        //    NW o clamp pede +3,1 m em X, o teto aplica +2,2 m: a faixa vazia
        //    oeste cai para ~11% e a seta fica ~30 px à esquerda do centro.
        //    No meio da arena o clamp não atua e a seta volta ao centro.
        //  * Fora da arena conhecida (outra cena/modo), o clamp é desligado
        //    e a câmera centra no jogador como antes.
        // Trade-off assumido: vê-se ~18×17 m ao redor (minimapa local que
        // rola), não a arena inteira — é o que permite mapa cheio + seta
        // (quase) central como na referência.
        private const float MapOrthoSize = 8.5f;
        private const float MapCameraHeight = 120f; // acima do cenário, olhando para baixo
        // PERFORMANCE: 20 fps (era 30). Cada Render() é uma segunda
        // renderização URP da geometria + rebuild da malha de contornos no
        // Canvas; a 20 fps o mapa continua rolando suave (a seta, que é o
        // elemento rápido, segue todo frame) e corta 1/3 desse custo.
        private const float MapRenderInterval = 1f / 20f; // teto de 20 fps para a RT
        // Parado (mirando/arrastando câmera sem andar), a vista norte-p/
        // cima não muda: pular o Render() nesses tiques corta quase todo o
        // custo do minimapa. O forçado periódico cobre geometria dinâmica
        // do cenário (porta/plataforma/pickup) que se move sem o jogador.
        private const float MapStationaryForceInterval = 0.5f;
        private const float MapViewMoveEpsilon = 0.01f; // m (~0,1 px do painel)

        // Limites aproximados da arena Shooter (ver acima). Só servem ao
        // clamp da vista; errar por 1–2 m não quebra nada porque o teto de
        // deslocamento da seta protege o outro lado.
        private const float ArenaMinX = -22.5f;
        private const float ArenaMaxX = 27.5f;
        private const float ArenaMinZ = -34.5f;
        private const float ArenaMaxZ = 7.0f;
        private const float ArenaOutsideMargin = 12f; // além disso: sem clamp
        private const float MaxCameraOffsetX = 2.2f;  // ~12% da vista em X
        private const float MaxCameraOffsetZ = 2.0f;  // ~12% da vista em Z

        // Fundo da RT (áreas sem geometria): azul-marinho translúcido.
        // A cor é escolhida JÁ contando o tingimento do RawImage
        // (0,40/0,52/0,66) e o véu do módulo: (0,22/0,42/0,62) × tint ≈
        // (22,56,107) com alfa 0,78 sobre o painel escuro — escuro e
        // translúcido como na referência, em vez do cinza opaco (72,84,93)
        // da captura 2. A geometria opaca sai tingida para o fosco
        // azul-acinzentado da referência (ver CounterMinimapModule).
        private static readonly Color MapClearColor = new Color(0.22f, 0.42f, 0.62f, 0.78f);

        // Não-geometria / cor fora do minimapa, só durante o Render():
        // renderers que não são MeshRenderer (corpo skinned do personagem,
        // partículas, trails, linhas, sprites) são ocultados; MeshRenderers
        // PEQUENOS com material colorido/saturado têm o material substituído
        // por um fosco azul-acinzentado (transparente colorido é ocultado,
        // para não virar bloco opaco). A lista é refeita a cada poucos
        // segundos (pickups que surgem) e na troca de cena; aplicar/restaurar
        // é síncrono ao redor do Render(), com restauração em finally, então
        // a câmera principal nunca vê o efeito.
        //
        // Polimento 3 — causa raiz dos objetos que sobraram na captura 3
        // (bloco azul + quadrado amarelo/oliva, atenuados pelo véu): a
        // detecção do polimento 2 só lia _BaseColor/_Color/_EmissionColor,
        // e nos dois materiais essas cores são neutras:
        //  * JumpPad (amarelo): Mat_jumpPad tem _BaseColor=_Color=
        //    _EmissionColor=branco; o amarelo vem SÓ das texturas
        //    Tex_jumpPad_BaseColor/Emission (~21% de pixels saturados).
        //  * Bloco glowing azul: Mat_BlockKit_Glowing_Blue é ShaderGraph;
        //    _BaseColor é propriedade de TEXTURA (albedo cinza), _Color é
        //    branco, _EmissionColor é preto e o azul vive em _Emission_Tint
        //    (0,07/0,68/1,0), que a detecção antiga não lia (a textura
        //    _Emission_Tex referenciada nem existe no projeto).
        // Correção em duas frentes, calibrada nos assets reais:
        //  1) TODA propriedade do tipo Color do shader é testada (pega
        //     _Emission_Tint e afins). Arquitetura pequena também tem
        //     _Emission_Tint ciano (só risquinhos de luz, via máscara), por
        //     isso o destino é SUBSTITUIR por fosco, não ocultar: peça de
        //     escada/parede pequena vira geometria fosca, sem buraco.
        //  2) Texturas de albedo/emissão são amostradas (Blit 16×16 sRGB +
        //     ReadPixels, com cache por textura): fração de pixels saturados
        //     >= 4% marca o material. Calibração offline nas texturas do
        //     cenário: arquitetura = 0,0% saturado; JumpPad = ~21%,
        //     Teleporter ~42%, Collectible ~52% — margem larga dos dois lados.
        // Custo: amostragem só no refresh (3 s) e só de texturas ainda não
        // vistas (cache); por Render (<= 20 fps) só trocas de sharedMaterials
        // dos renderers suspeitos (dezenas, arrays pequenos capturados para
        // restaurar o material vigente — sem reverter troca de material que
        // o jogo faça entre refreshes, ex.: bloco que muda de cor ao levar
        // tiro). Desprezível perto da segunda renderização da geometria.
        // PERFORMANCE: refresh completo (FindObjectsByType<Renderer> varre a
        // cena e aloca o array) a cada 5 s (era 3 s); troca de cena e
        // entrada/saída de jogador forçam refresh imediato pelos outros
        // caminhos, então o intervalo só cobre prop/pickup que surge no
        // meio da partida — no pior caso ele aparece colorido no mapa por
        // até 5 s. A amostragem de textura (ReadPixels = stall de GPU) tem
        // orçamento por refresh para não travar o spawn de uma vez.
        private const float HiddenRefreshInterval = 5f;
        private const int MaxTextureSamplesPerRefresh = 6;
        private const float PropMaxFootprint = 3.2f; // m em X e em Z
        private const float PropMaxHeight = 2.2f;    // m em Y
        private const float PropMinSaturation = 0.45f;
        private const float PropMinValue = 0.20f;
        private const float PropTextureSaturatedFraction = 0.04f;
        private const int TextureSampleSize = 16;

        // Texturas que carregam a cor visível (albedo/emissão) nos shaders do
        // template (URP Lit e ShaderGraphs do cenário). _BaseColor entra
        // porque nos ShaderGraphs ele é textura, não cor.
        private static readonly int[] ColorTexturePropertyIds =
        {
            Shader.PropertyToID("_BaseMap"), Shader.PropertyToID("_MainTex"),
            Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_EmissionMap"),
            Shader.PropertyToID("_Emission_Tex"), Shader.PropertyToID("_EmissionTex"),
        };
        private static readonly int SpecColorId = Shader.PropertyToID("_SpecColor");

        // Material fosco de substituição: azul-acinzentado próximo do albedo
        // da arquitetura (~0,40/0,51/0,61 linear), para depois do tingimento
        // do RawImage cair no mesmo tom fosco da geometria vizinha.
        private static readonly Color MatteColor = new Color(0.40f, 0.50f, 0.60f, 1f);

        private Text m_NumberText;
        private RectTransform m_Arrow;
        private RawImage m_MapImage;
        private MinimapOutlineGraphic m_Outline;
        // Peças do cenário cujos contornos viram linhas da planta
        // (MinimapOutlineGraphic filtra tamanho/fora-da-vista ao desenhar).
        private readonly List<Renderer> m_OutlineRenderers = new List<Renderer>();
        // Centro/tamanho da vista do frame atual, para os contornos usarem
        // exatamente a vista do Render() que gerou o preenchimento.
        private float m_ViewCenterX;
        private float m_ViewCenterZ;
        private float m_ViewWidth;
        private float m_ViewHeight;

        private Camera m_MapCamera;
        private RenderTexture m_MapTexture;

        private float m_NextRecount;
        private float m_NextMapRender;
        private float m_NextHiddenRefresh;
        private int m_CullingMask;
        private readonly List<Renderer> m_HiddenDuringRender = new List<Renderer>();
        private readonly List<bool> m_HiddenWasEnabled = new List<bool>();
        private readonly List<Renderer> m_ReplacedDuringRender = new List<Renderer>();
        // Pools de listas de materiais (Get/SetSharedMaterials): o getter
        // sharedMaterials alocava um Material[] por renderer a cada Render
        // (20 fps); com listas reaproveitadas o caminho quente não aloca.
        private readonly List<List<Material>> m_ReplacementMaterials =
            new List<List<Material>>();
        private readonly List<List<Material>> m_OriginalMaterials =
            new List<List<Material>>();
        private readonly List<Material> m_ScratchMaterials = new List<Material>();
        private readonly List<Transform> m_PlayerRoots = new List<Transform>();
        private readonly Dictionary<int, bool> m_TextureSaturatedCache =
            new Dictionary<int, bool>();
        private Material m_MatteMaterial;
        private RenderTexture m_SampleTexture;
        private Texture2D m_SamplePixels;
        private int m_LastCount = -1;
        private int m_LastFound = -1;
        private bool m_HadLocalPlayer;
        private Vector3 m_LastPlayerPos;
        private bool m_HasLastPlayerPos;
        private bool m_Recounting;
        private bool m_SceneEventsHooked;
        private bool m_MapShown = true;
        private int m_TextureSamplesThisRefresh;
        private bool m_TextureSampleDeferred;
        // Cache da seta: parado, não reescreve transform (suja o Canvas).
        private float m_LastArrowPx = float.NaN;
        private float m_LastArrowPy = float.NaN;
        private float m_LastHeadingDeg = float.NaN;
        // Centro da vista do último Render() de fato (NaN = nenhum ainda /
        // textura limpa): base do skip de render parado.
        private float m_LastRenderedCenterX = float.NaN;
        private float m_LastRenderedCenterZ = float.NaN;
        private float m_LastMapRenderTime = float.NegativeInfinity;
        private readonly List<bool> m_ReplacedWasEnabled = new List<bool>();
        // Camera.main em cache: o getter procura pela tag (busca na cena
        // que aloca o array de resultados), então ele só roda quando o
        // cache invalida. A revalidação é todo frame e sem alocação:
        // câmera viva, ativa/habilitada e ainda com a tag MainCamera
        // (CompareTag não aloca; a propriedade tag alocaria). Desativar,
        // destruir ou destagar a antiga troca na hora; busca que volta
        // null (nenhuma principal habilitada) só repete a cada 0,25 s,
        // para não varrer a cena todo frame enquanto ela não existe.
        private Camera m_MainCamera;
        private float m_NextMainCameraRefresh;
        // Última posição aplicada à câmera do mapa (NaN = nenhuma): parado,
        // não reescreve o transform todo frame (suja hierarquia/culling).
        private Vector3 m_LastMapCamPos = new Vector3(float.NaN, float.NaN, float.NaN);
        private bool m_RenderErrorLogged;
        private bool m_RecountErrorLogged;
        // Material de UI quebrado (shader ausente/de erro = magenta) ou RT
        // morta: o elemento some (fundo escuro + linhas + seta seguem) em
        // vez de pintar magenta, e volta sozinho quando o material/RT
        // se recupera — revalidado todo frame no LateUpdate.
        private Image m_ArrowImage;
        // Init já rodou: só então o LateUpdate pode recriar câmera/RT
        // destruídas por fora (antes do Init, câmera ausente é o normal).
        private bool m_Initialized;
        private bool m_MapImageSuppressed;
        private bool m_OutlineSuppressed;
        private bool m_ArrowImageSuppressed;
        private bool m_NumberTextSuppressed;
        // Último shader já conferido por elemento (+ veredito do nome):
        // shader.name aloca uma string, e a validação roda todo frame —
        // sem o cache eram 3 strings/frame em regime. O nome só é relido
        // quando o shader do elemento troca; null/não-suportado são
        // conferidos todo frame sem alocar.
        private Shader m_MapShaderChecked;
        private bool m_MapShaderNameBroken;
        private Shader m_OutlineShaderChecked;
        private bool m_OutlineShaderNameBroken;
        private Shader m_ArrowShaderChecked;
        private bool m_ArrowShaderNameBroken;
        private Shader m_NumberShaderChecked;
        private bool m_NumberShaderNameBroken;
        private Shader m_MatteShaderChecked;
        private bool m_MatteShaderNameBroken;

        private readonly HashSet<CorePlayerState> m_Subscribed = new HashSet<CorePlayerState>();
        // Dono -> vivo já contado (0/1) nesta recontagem, reaproveitado
        // entre recontagens (Clear, sem alocar a 4×/s). Não é só um
        // "já vi este dono": duplicado do mesmo dono (ex.: objeto
        // eliminado ainda spawnado ao lado do objeto vivo do respawn/
        // reconexão) tem de ceder para o vivo, não para quem aparece
        // primeiro na lista — ver CountForOwner.
        private readonly Dictionary<ulong, int> m_AliveByOwner =
            new Dictionary<ulong, int>();

        public void Init(Text numberText, RectTransform arrow, RawImage mapImage,
            MinimapOutlineGraphic outline)
        {
            m_Initialized = true;
            m_NumberText = numberText;
            m_Arrow = arrow;
            m_MapImage = mapImage;
            m_Outline = outline;
            // Referências novas (módulo reconstruído): os caches da seta e
            // do render parado valiam para os objetos antigos — sem zerar,
            // uma seta nova em (0,0) herdaria posição/rotação "já aplicadas"
            // e nunca seria posicionada se o valor coincidisse com o cache.
            m_LastArrowPx = float.NaN;
            m_LastArrowPy = float.NaN;
            m_LastHeadingDeg = float.NaN;
            m_LastRenderedCenterX = float.NaN;
            m_LastRenderedCenterZ = float.NaN;
            // m_LastMapRenderTime NÃO zera aqui: ele é o relógio do teto
            // ABSOLUTO de 20 fps, não um cache das referências antigas.
            // Zerá-lo no Init (e no ClearMapTexture) fazia forçados
            // repetidos — Init de módulo reconstruído, troca de cena,
            // jogador aparecendo/sumindo em jitter — renderizarem todo
            // frame, furando o teto que o gate do LateUpdate promete.
            // O primeiro Init já nasce com -infinito (campo), então o
            // primeiro render não atrasa; um re-Init a menos de um
            // intervalo do último render atrasa no máximo esse resto.
            m_MainCamera = null;
            m_NextMainCameraRefresh = 0f;
            m_LastMapCamPos = new Vector3(float.NaN, float.NaN, float.NaN);
            m_RenderErrorLogged = false;
            m_RecountErrorLogged = false;
            m_ArrowImage = m_Arrow != null
                ? m_Arrow.GetComponent<Image>() : null;
            m_MapImageSuppressed = false;
            m_OutlineSuppressed = false;
            m_ArrowImageSuppressed = false;
            m_NumberTextSuppressed = false;
            m_MapShaderChecked = null;
            m_OutlineShaderChecked = null;
            m_ArrowShaderChecked = null;
            m_NumberShaderChecked = null;
            // Contador/overrides também são das referências antigas: sem
            // zerar, um segundo Init com UI nova (o número nasce "0" no
            // módulo) e a mesma contagem de antes nunca reescrevia o
            // texto — o Recount abaixo e os de 0,25 s viam
            // alive == m_LastCount e o contador ficava preso em 0 até a
            // contagem mudar. As listas de ocultação/substituição e os
            // contornos da cena/sessão anterior sobreviviam do mesmo
            // jeito (refresh só no intervalo cheio), e m_HadLocalPlayer
            // herdado pulava o OnLocalPlayerAppeared do próximo
            // LateUpdate. ClearRenderOverrides zera listas, cache de
            // textura, m_LastFound e força o refresh; as assinaturas de
            // LifeState ficam (os estados continuam válidos).
            m_LastCount = -1;
            m_HadLocalPlayer = false;
            m_HasLastPlayerPos = false;
            m_NextRecount = 0f;
            m_NextMapRender = 0f;
            ClearRenderOverrides();
            if (m_Outline != null) m_Outline.SetRenderers(m_OutlineRenderers);
            // Idempotente: um segundo Init (ex.: módulo reconstruído) destrói a
            // câmera/RT anteriores em vez de vazar ou duplicar o minimapa.
            CreateMinimapCamera();
            m_MapShown = true;
            SetMapShown(false); // só aparece quando houver jogador local
            // Contador já nasce validado: material/fonte quebrado não
            // pinta magenta nem no primeiro frame (o mapa oculto não
            // cobre o número, que fica visível fora do SetMapShown).
            ValidateUiMaterials();
            if (!m_SceneEventsHooked)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                SceneManager.sceneUnloaded += HandleSceneUnloaded;
                m_SceneEventsHooked = true;
            }
            Recount();
        }

        private void Update()
        {
            // Anti-magenta também sem jogador local: o LateUpdate sai
            // cedo nos menus, mas o contador pode estar visível — sem
            // isto um material que quebra ali pintava magenta até o
            // próximo jogador aparecer. Getters baratos, nome do shader
            // em cache (ver ValidateUiMaterials).
            ValidateUiMaterials();
            if (Time.unscaledTime >= m_NextRecount)
            {
                m_NextRecount = Time.unscaledTime + RecountInterval;
                Recount();
            }
        }

        private void LateUpdate()
        {
            GameObject player = HudLocalPlayer.Object;
            bool hasPlayer = player != null;
            if (hasPlayer && !m_HadLocalPlayer) OnLocalPlayerAppeared();
            m_HadLocalPlayer = hasPlayer;
            if (!hasPlayer)
            {
                // Sem jogador local: nada renderiza e nem o mapa/seta velhos
                // aparecem (o Bootstrap também oculta o HUD inteiro nos menus).
                SetMapShown(false);
                m_HasLastPlayerPos = false;
                return;
            }
            if (m_MapCamera == null)
            {
                // Câmera destruída por fora (a RT sozinha é recriada no
                // RenderMinimap): sem recriar, o mapa sumia para sempre,
                // porque CreateMinimapCamera só rodava no Init. Tentativa
                // no máximo a cada MapStationaryForceInterval — se algo
                // destruir a câmera todo frame, não vira fábrica de
                // GameObject/RT a 60 fps; falha loga uma vez só.
                if (!m_Initialized || Time.unscaledTime < m_NextMapRender)
                {
                    SetMapShown(false);
                    return;
                }
                m_NextMapRender = Time.unscaledTime + MapStationaryForceInterval;
                try
                {
                    CreateMinimapCamera();
                }
                catch (System.Exception e)
                {
                    LogRenderErrorOnce("recriar a câmera do minimapa", e);
                }
                if (m_MapCamera == null)
                {
                    SetMapShown(false);
                    return;
                }
                m_NextMapRender = 0f; // renderiza já neste frame
            }
            SetMapShown(true);
            // Anti-magenta todo frame (não só no tique de 20 fps): material
            // que quebra com o mapa já visível pinta no máximo um frame.
            // Getters baratos e sem alocação em regime (nome do shader em
            // cache por elemento, ver ValidateUiMaterials).
            ValidateUiMaterials();

            Vector3 pos = player.transform.position;
            // Posição não-finita (glitch de física/teleporte): mantém o
            // último mapa/seta em vez de envenenar câmera, vista dos
            // contornos e anchoredPosition da seta com NaN.
            if (!IsFinite(pos.x) || !IsFinite(pos.y) || !IsFinite(pos.z))
                return;

            // Teleporte (respawn/troca de spawn): renderiza já neste frame,
            // senão a seta nova apareceria um frame sobre a geometria antiga.
            if (m_HasLastPlayerPos &&
                (pos - m_LastPlayerPos).sqrMagnitude > MapOrthoSize * MapOrthoSize)
                m_NextMapRender = 0f;
            m_LastPlayerPos = pos;
            m_HasLastPlayerPos = true;

            // Centro da vista: jogador, limitado à arena conhecida (clamp)
            // com teto de deslocamento — ver constantes. A seta é posicionada
            // na posição real do jogador dentro da vista resultante.
            float viewHeight = MapOrthoSize * 2f;
            float viewWidth = viewHeight * m_MapCamera.aspect;
            // Aspect inválido (zerado/NaN por fora): volta à proporção da
            // RT em vez de envenenar clamp, seta e vista dos contornos.
            if (!(viewWidth > 0f) || float.IsInfinity(viewWidth))
                viewWidth = viewHeight * MapTextureWidth / MapTextureHeight;
            float camX = ClampCameraAxis(pos.x, ArenaMinX, ArenaMaxX,
                viewWidth * 0.5f, MaxCameraOffsetX);
            float camZ = ClampCameraAxis(pos.z, ArenaMinZ, ArenaMaxZ,
                viewHeight * 0.5f, MaxCameraOffsetZ);
            var mapCamPos = new Vector3(camX, pos.y + MapCameraHeight, camZ);
            // IsNaN explícito: comparações com NaN são false e a primeira
            // posição nunca seria aplicada. Epsilon de 1 mm: abaixo disso
            // nem o pixel do painel muda.
            if (float.IsNaN(m_LastMapCamPos.x) ||
                (mapCamPos - m_LastMapCamPos).sqrMagnitude > 1e-6f)
            {
                m_LastMapCamPos = mapCamPos;
                m_MapCamera.transform.position = mapCamPos;
            }
            m_ViewCenterX = camX;
            m_ViewCenterZ = camZ;
            m_ViewWidth = viewWidth;
            m_ViewHeight = viewHeight;
            PositionArrow(pos.x - camX, pos.z - camZ, viewWidth, viewHeight);

            // Seta gira conforme a direção da CÂMERA (mapa fixo, norte p/
            // cima): no modo FreeLook do template o personagem é desacoplado
            // (playerRotationMode Decoupled) e só gira ao andar — com o
            // heading do personagem, arrastar a câmera parado não girava a
            // seta, e a direção de mira/visão é a da câmera. No modo Aim
            // (Coupled) personagem e câmera apontam juntos, então a câmera
            // serve aos dois. Sem câmera principal, cai para o personagem.
            Vector3 forward = Vector3.zero;
            // Revalidação sem alocação todo frame (ver campo): só a
            // invalidação do cache dispara a busca do Camera.main.
            bool mainCameraValid = m_MainCamera != null &&
                m_MainCamera.isActiveAndEnabled &&
                m_MainCamera.CompareTag("MainCamera");
            if (!mainCameraValid &&
                Time.unscaledTime >= m_NextMainCameraRefresh)
            {
                m_MainCamera = Camera.main;
                // Achou: próxima invalidação busca na hora. Não achou:
                // repete no máximo a cada RecountInterval (a busca aloca).
                m_NextMainCameraRefresh = m_MainCamera != null
                    ? 0f : Time.unscaledTime + RecountInterval;
            }
            if (m_MainCamera != null)
            {
                forward = m_MainCamera.transform.forward;
                forward.y = 0f;
                // Forward não-finito (transform envenenado): sqrMagnitude
                // NaN não é < 0,001, então sem sanear ele NÃO caía para o
                // personagem e o heading congelava/ia para NaN.
                if (!IsFinite(forward.x) || !IsFinite(forward.z))
                    forward = Vector3.zero;
            }
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
                if (!IsFinite(forward.x) || !IsFinite(forward.z))
                    forward = Vector3.zero;
            }
            if (forward.sqrMagnitude > 0.001f && m_Arrow != null)
            {
                float headingDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                // IsNaN explícito: DeltaAngle(x, NaN) é NaN e NaN > 0,05 é
                // false — sem isto o cache inicial em NaN nunca era
                // preenchido e a seta ficava para sempre apontando p/ norte.
                // Heading não-finito nunca é aplicado (quaternion NaN
                // some com a seta até o próximo heading são).
                if (IsFinite(headingDeg) &&
                    (float.IsNaN(m_LastHeadingDeg) ||
                    Mathf.Abs(Mathf.DeltaAngle(headingDeg, m_LastHeadingDeg)) > 0.05f))
                {
                    m_LastHeadingDeg = headingDeg;
                    m_Arrow.localRotation = Quaternion.Euler(0f, 0f, -headingDeg);
                }
            }

            if (Time.unscaledTime >= m_NextMapRender)
            {
                // Agenda acumulada com fase preservada (não "agora +
                // intervalo"): avança em passos do intervalo até passar de
                // agora, então jitter de um frame não empurra a fase e o
                // teto fica em 20 fps médios estáveis a 60/90 Hz; atraso
                // grande (hitch) não gera rajada — no máximo um Render()
                // por frame, só o próximo tique fica no futuro. Atraso de
                // mais de um intervalo (m_NextMapRender zerado no teleporte/
                // troca de cena/reconexão com unscaledTime já alto) NÃO
                // avança em passos: seriam dezenas de milhares de voltas
                // num frame só para recuperar a fase — reancora direto.
                float now = Time.unscaledTime;
                // Teto ABSOLUTO de 20 fps: os forçados (teleporte,
                // troca de cena, jogador apareceu) zeram o agendamento
                // e, repetidos (teleporte em loop, jitter de respawn),
                // renderizariam todo frame. Se o último Render() foi há
                // menos de um intervalo, este tique espera SEM avançar
                // a fase — o forçado atrasa só até completar o
                // intervalo desde o último render e o teto se mantém.
                // Tolerância de
                // 1 ms: num aparelho a exatos 20 fps o erro de float de
                // now-last não pode pular um frame inteiro (viraria 10).
                if (now - m_LastMapRenderTime < MapRenderInterval - 0.001f)
                    return;
                if (m_NextMapRender <= now - MapRenderInterval)
                    m_NextMapRender = now + MapRenderInterval;
                else
                    do { m_NextMapRender += MapRenderInterval; }
                    while (m_NextMapRender <= now);
                // Skip parado: vista idêntica à do último Render(), sem
                // refresh de overrides vencido e dentro do forçado
                // periódico — a RT e os contornos já mostram exatamente
                // isto (a seta, elemento rápido, segue todo frame acima).
                // O deslocamento é medido contra o último centro
                // RENDERIZADO, então andar devagar acumula e cruza o
                // epsilon em vez de congelar o mapa.
                bool viewMoved = float.IsNaN(m_LastRenderedCenterX) ||
                    Mathf.Abs(camX - m_LastRenderedCenterX) > MapViewMoveEpsilon ||
                    Mathf.Abs(camZ - m_LastRenderedCenterZ) > MapViewMoveEpsilon;
                if (viewMoved || now >= m_NextHiddenRefresh ||
                    now - m_LastMapRenderTime >= MapStationaryForceInterval)
                {
                    // Relógio do teto marcado ANTES de renderizar: se o
                    // RenderMinimap lançar fora dos catches internos
                    // (ValidateUiMaterials/SetView), o teto absoluto
                    // continua valendo — marcar depois deixava a
                    // exceção repetida renderizar todo frame.
                    m_LastMapRenderTime = now;
                    RenderMinimap();
                    m_LastRenderedCenterX = camX;
                    m_LastRenderedCenterZ = camZ;
                }
            }
        }

        private void OnDestroy()
        {
            if (m_SceneEventsHooked)
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded;
                SceneManager.sceneUnloaded -= HandleSceneUnloaded;
                m_SceneEventsHooked = false;
            }
            UnsubscribeAllStates();
            DestroyMinimapCamera();
            if (m_MatteMaterial != null) Destroy(m_MatteMaterial);
            if (m_SampleTexture != null)
            {
                m_SampleTexture.Release();
                Destroy(m_SampleTexture);
            }
            if (m_SamplePixels != null) Destroy(m_SamplePixels);
        }

        private void ClearRenderOverrides()
        {
            m_HiddenDuringRender.Clear();
            m_ReplacedDuringRender.Clear();
            m_OutlineRenderers.Clear();
            if (m_Outline != null) m_Outline.SetRenderers(m_OutlineRenderers);
            // Os pools de listas de materiais ficam (capacidade reaproveitada);
            // só os índices até o tamanho das listas de renderers são usados.
            m_TextureSaturatedCache.Clear(); // ids de textura podem ser reusados
            m_NextHiddenRefresh = 0f;
            m_LastFound = -1;
        }

        /// <summary>
        /// Jogador local apareceu (entrou na sessão ou reconectou, com ou sem
        /// troca de cena): sem isto, reconectar na mesma cena mostraria por
        /// até 0,25 s o contador da sessão anterior, por um frame a
        /// geometria antiga da RT e por até 3 s os corpos novos sem
        /// ocultação (listas de overrides da sessão velha). Roda no
        /// LateUpdate, antes do desenho do frame em que o HUD aparece.
        /// </summary>
        private void OnLocalPlayerAppeared()
        {
            ClearRenderOverrides();
            ClearMapTexture();
            m_NextMapRender = 0f;
            m_LastCount = -1; // força reescrever o número, mesmo se igual
            Recount();
        }

        // Troca de cena: os CorePlayerState da cena antiga são destruídos e a RT
        // (que sobrevive com o HUD DontDestroyOnLoad) guardaria o mapa velho.
        // Solta todas as assinaturas, limpa a textura e força recontagem/render
        // imediatos na cena nova. A câmera/RT em si são reutilizadas (uma só,
        // sem duplicar nem vazar a cada cena).
        private void HandleSceneUnloaded(Scene _)
        {
            ClearRenderOverrides();
            UnsubscribeAllStates();
            m_LastCount = -1;
            ClearMapTexture();
            SetMapShown(false);
        }

        private void HandleSceneLoaded(Scene _, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive)
            {
                // Cena aditiva (ex.: UI/ambiente) não invalida mapa nem
                // contador: só reclassifica os renderers no próximo Render,
                // para props novos da cena aditiva entrarem nas listas.
                m_NextHiddenRefresh = 0f;
                return;
            }
            ClearRenderOverrides();
            UnsubscribeAllStates();
            m_LastCount = -1;
            m_NextRecount = 0f;
            m_NextMapRender = 0f;
            ClearMapTexture();
            m_HasLastPlayerPos = false;
            Recount();
        }

        private void UnsubscribeAllStates()
        {
            foreach (CorePlayerState state in m_Subscribed)
            {
                // state destruído (fake-null) já levou o evento junto; só
                // desassina quem ainda existe.
                if (state != null) state.OnLifeStateChanged -= HandleLifeStateChanged;
            }
            m_Subscribed.Clear();
        }

        private void SetMapShown(bool shown)
        {
            if (m_MapShown == shown) return;
            // Valida ANTES de mostrar: material quebrado não pinta nem um
            // frame magenta entre o SetMapShown e o próximo tique.
            if (shown) ValidateUiMaterials();
            m_MapShown = shown;
            ApplyShownStates();
        }

        private void ApplyShownStates()
        {
            if (m_MapImage != null)
                m_MapImage.enabled = m_MapShown && !m_MapImageSuppressed;
            if (m_Outline != null)
                m_Outline.enabled = m_MapShown && !m_OutlineSuppressed;
            if (m_Arrow != null) m_Arrow.gameObject.SetActive(m_MapShown);
            if (m_ArrowImage != null)
                m_ArrowImage.enabled = !m_ArrowImageSuppressed;
            // O contador não segue o m_MapShown (número é do bloco
            // inteiro, visível também sem mapa); só a supressão
            // anti-magenta o desliga, e ela o religa sozinha.
            if (m_NumberText != null)
                m_NumberText.enabled = !m_NumberTextSuppressed;
        }

        /// <summary>
        /// Sem magenta na UI do mapa: RawImage/contornos/seta usam o
        /// material padrão do Canvas (o módulo não atribui nenhum); se o
        /// shader dele sair do build, os três pintariam magenta. Elemento
        /// com material ausente/de erro é suprimido (o resto segue: linhas
        /// sólidas sobre o fundo escuro mesmo sem o preenchimento, seta
        /// girando mesmo sem as linhas) e reabilitado quando o material
        /// voltar a ser são. RT não criada também suprime só a RawImage
        /// (textura morta), nunca as linhas/seta. Chamado ao mostrar,
        /// todo frame no LateUpdate e a cada tique de render (20 fps).
        /// </summary>
        private void ValidateUiMaterials()
        {
            bool mapSuppressed = IsUiMaterialBroken(m_MapImage,
                    ref m_MapShaderChecked, ref m_MapShaderNameBroken) ||
                m_MapTexture == null || !m_MapTexture.IsCreated();
            bool outlineSuppressed = IsUiMaterialBroken(m_Outline,
                ref m_OutlineShaderChecked, ref m_OutlineShaderNameBroken);
            bool arrowSuppressed = IsUiMaterialBroken(m_ArrowImage,
                ref m_ArrowShaderChecked, ref m_ArrowShaderNameBroken);
            // O número também: é o único elemento do bloco fora do
            // mapa, e material de fonte quebrado pintava os dígitos
            // de magenta com mapa/linhas/seta já suprimidos.
            bool numberSuppressed = IsUiMaterialBroken(m_NumberText,
                ref m_NumberShaderChecked, ref m_NumberShaderNameBroken);
            if (mapSuppressed == m_MapImageSuppressed &&
                outlineSuppressed == m_OutlineSuppressed &&
                arrowSuppressed == m_ArrowImageSuppressed &&
                numberSuppressed == m_NumberTextSuppressed)
                return;
            m_MapImageSuppressed = mapSuppressed;
            m_OutlineSuppressed = outlineSuppressed;
            m_ArrowImageSuppressed = arrowSuppressed;
            m_NumberTextSuppressed = numberSuppressed;
            ApplyShownStates();
        }

        private bool IsUiMaterialBroken(Graphic graphic,
            ref Shader shaderChecked, ref bool shaderNameBroken)
        {
            if (graphic == null) return true;
            try
            {
                // O getter já cai para o material padrão do Canvas quando
                // nenhum foi atribuído; null aqui = nem o padrão existe.
                Material mat = graphic.material;
                if (mat == null) return true;
                return IsErrorShaderCached(mat.shader,
                    ref shaderChecked, ref shaderNameBroken);
            }
            catch (System.Exception)
            {
                return true; // getter que lança: suprime, nunca NRE/spam
            }
        }

        // IsErrorShader sem alocar em regime: null/não-suportado todo
        // frame (barato); o nome (string alocada) só quando o shader
        // troca em relação ao último conferido deste elemento/material.
        private static bool IsErrorShaderCached(Shader shader,
            ref Shader shaderChecked, ref bool shaderNameBroken)
        {
            if (shader == null || !shader.isSupported) return true;
            if (shader != shaderChecked)
            {
                shaderChecked = shader;
                shaderNameBroken =
                    shader.name == "Hidden/InternalErrorShader";
            }
            return shaderNameBroken;
        }

        private void ClearMapTexture()
        {
            // RT limpa não é mais a vista renderizada: o próximo tique
            // renderiza mesmo parado (skip de render parado não vale —
            // centro NaN força viewMoved). Mas m_LastMapRenderTime fica:
            // limpar a RT (troca de cena, jogador apareceu, câmera/RT
            // recriada) não pode furar o teto absoluto de 20 fps; sem
            // isto, esses forçados repetidos renderizavam todo frame
            // apesar do gate. O render forçado sai no primeiro tique
            // após o intervalo, com a RT limpa (fundo) até lá.
            m_LastRenderedCenterX = float.NaN;
            m_LastRenderedCenterZ = float.NaN;
            // RT não criada (perda de contexto gráfico no Android ou
            // Create() que falhou): atribuir ao active tentaria criar e,
            // falhando, o active cai para null e o GL.Clear limparia o
            // framebuffer padrão — flash azul-marinho sobre a tela
            // principal — ou lançaria para Init/callback de cena/
            // LateUpdate. Sem clear aqui não sobra lixo: o próximo
            // RenderMinimap recria a RT e limpa já criada, e o
            // anti-magenta suprime a RawImage enquanto ela não existe.
            if (m_MapTexture == null || !m_MapTexture.IsCreated()) return;
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = m_MapTexture;
                GL.Clear(true, true, MapClearColor);
            }
            catch (System.Exception e)
            {
                LogRenderErrorOnce("limpar a RT do minimapa", e);
            }
            finally
            {
                // Mesmo se o clear lançar: active vazado envenenaria a
                // próxima renderização de quem chamou (cena/Init).
                RenderTexture.active = previous;
            }
        }

        // ------------------------------------------------------------------
        // Contador de jogadores vivos
        // ------------------------------------------------------------------

        private void HandleLifeStateChanged(PlayerLifeState _) => Recount();

        private void Recount()
        {
            if (m_Recounting || m_NumberText == null) return;
            m_Recounting = true;
            try
            {
                m_Subscribed.RemoveWhere(s => s == null);
                m_AliveByOwner.Clear();

                int alive = 0;
                int found = 0;
                // Estado local lido uma vez (getter cacheado) para saber se
                // ele foi enumerado nesta recontagem: ver o acréscimo do
                // jogador local não enumerado abaixo.
                CorePlayerState localState = HudLocalPlayer.State;
                bool localSeen = false;

                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null && nm.SpawnManager != null &&
                    nm.SpawnManager.SpawnedObjectsList != null)
                {
                    foreach (NetworkObject netObj in nm.SpawnManager.SpawnedObjectsList)
                    {
                        if (netObj == null) continue;
                        var state = netObj.GetComponent<CorePlayerState>();
                        if (state == null) continue;
                        CountForOwner(state, localState, ref found, ref alive,
                            ref localSeen);
                    }
                }

                if (found == 0 && HudLocalPlayer.Object != null)
                {
                    // Jogador local existe mas nada spawnado ainda (join em
                    // andamento) ou estado fora da raiz: conta o que há na
                    // cena. Sem jogador local o HUD está oculto, então não
                    // varre a cena (FindObjectsByType aloca) 4×/s nos menus.
                    foreach (CorePlayerState state in
                             FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None))
                    {
                        if (state == null) continue;
                        // Mesmo dedupe por dono do caminho principal, mas só
                        // para quem já spawnou: OwnerClientId de objeto não
                        // spawnado é 0 para todos e colapsaria a contagem.
                        if (state.IsSpawned)
                        {
                            CountForOwner(state, localState, ref found,
                                ref alive, ref localSeen);
                        }
                        else
                        {
                            if (state == localState) localSeen = true;
                            found++;
                            alive += CountIfAlive(state);
                        }
                    }
                }

                // Jogador local vivo mas NÃO enumerado nesta recontagem
                // (ainda não entrou na SpawnedObjectsList no join, ou o
                // estado dele não está na raiz do NetworkObject): ele é
                // um vivo real a mais, mesmo já havendo remotos contados.
                // A guarda antiga era só "alive == 0 vira 1": com 2
                // remotos vivos e o local fora da lista, mostrava 2 em
                // vez de 3 até o spawn dele replicar aqui. Não é número
                // inventado — é o próprio jogador local. Se um duplicado
                // do mesmo dono já contou vivo (objeto velho do
                // respawn/reconexão enumerado, objeto local novo ainda
                // não), não soma de novo: é o mesmo jogador, e o
                // CountForOwner já preferiu o vivo. Duplicado contado
                // morto, ao contrário, cede para o local vivo. Local
                // não spawnado não tem OwnerClientId confiável (0 para
                // todos, colidiria com o dono servidor), então para ele
                // vale só a identidade não enumerada acima.
                if (!localSeen && localState != null && localState.IsActive)
                {
                    // Mesma regra do CountIfAlive: sem o stat de vida
                    // replicado ainda, o IsAlive false é "não chegou",
                    // não morte — o jogador local continua vivo.
                    CoreStatsHandler localStats = HudLocalPlayer.Stats;
                    if (localStats == null || localStats.IsAlive ||
                        !HasReplicatedHealth(localStats))
                    {
                        int counted = 0;
                        bool ownerCounted = localState.IsSpawned &&
                            m_AliveByOwner.TryGetValue(
                                localState.OwnerClientId, out counted);
                        if (!ownerCounted || counted == 0)
                        {
                            alive++;
                            // found só sobe se o dono ainda não estava
                            // na contagem (duplicado morto já contou o
                            // dono): mantém o gatilho de refresh por
                            // found estável entre recontagens iguais.
                            if (!ownerCounted) found++;
                        }
                    }
                }

                // Entrou/saiu jogador: reclassifica os renderers do minimapa
                // no próximo Render (corpo/arma do novo jogador ocultos em
                // ~0,25 s, não só no refresh de 5 s). Troca de composição
                // com a mesma contagem é coberta pela assinatura nova no
                // CountIfAlive.
                if (found != m_LastFound)
                {
                    m_LastFound = found;
                    m_NextHiddenRefresh = 0f;
                }

                if (alive != m_LastCount)
                {
                    m_LastCount = alive;
                    m_NumberText.text = alive.ToString();
                }
            }
            catch (System.Exception e)
            {
                // Estado despawnando no meio da varredura (IsActive/
                // OwnerClientId/GetComponent do template) não pode derrubar
                // Update/cena a 4×/s: mantém o último número e tenta de
                // novo na próxima recontagem. Log uma vez só.
                if (!m_RecountErrorLogged)
                {
                    m_RecountErrorLogged = true;
                    Debug.LogWarning("[CounterMinimap] recontagem falhou, " +
                        "mantém o último número: " + e.Message);
                }
            }
            finally
            {
                m_Recounting = false;
            }
        }

        /// <summary>
        /// Dedupe por dono preferindo o vivo. O dedupe antigo era
        /// "primeiro ganha": se um duplicado eliminado do mesmo dono
        /// (objeto velho ainda spawnado no respawn/reconexão) aparecia
        /// antes do objeto vivo na SpawnedObjectsList, o vivo era pulado
        /// e o contador subcontava um jogador vivo — o mínimo de 1 do
        /// Recount só salvava o jogador local, remoto ficava errado até
        /// o duplicado despawnar. Agora todo estado do dono é avaliado
        /// (e assinado) e o dono conta uma vez, vivo se qualquer um dos
        /// objetos dele estiver vivo.
        /// </summary>
        private void CountForOwner(CorePlayerState state,
            CorePlayerState localState, ref int found, ref int alive,
            ref bool localSeen)
        {
            if (state == localState) localSeen = true;
            int aliveHere = CountIfAlive(state);
            ulong owner = state.OwnerClientId;
            if (!m_AliveByOwner.TryGetValue(owner, out int counted))
            {
                m_AliveByOwner[owner] = aliveHere;
                found++;
                alive += aliveHere;
            }
            else if (aliveHere > counted)
            {
                m_AliveByOwner[owner] = aliveHere;
                alive += aliveHere - counted;
            }
        }

        private int CountIfAlive(CorePlayerState state)
        {
            if (m_Subscribed.Add(state))
            {
                state.OnLifeStateChanged += HandleLifeStateChanged;
                // Estado nunca visto = composição mudou, mesmo com a
                // contagem igual (saiu um e entrou outro entre duas
                // recontagens, ou o objeto do jogador foi substituído
                // sem passar por "sem jogador local"): o gatilho por
                // found != m_LastFound não dispara nesses casos e o
                // corpo/arma do novo jogador ficava fora das listas de
                // ocultação por até o refresh cheio (5 s) — borrão no
                // minimapa revelando a posição dele. Força a
                // reclassificação no próximo Render, como na entrada
                // comum. (Reassinatura após troca de cena também cai
                // aqui, mas lá o refresh já estava forçado.)
                m_NextHiddenRefresh = 0f;
            }

            if (!state.IsActive) return 0; // LifeState == Eliminated
            var stats = state.GetComponent<CoreStatsHandler>();
            // Vida zerada (antes do Eliminated) só conta como morte se o
            // stat de vida JÁ replicou. Jogador recém-entrado: o dono ainda
            // não populou a NetworkList (ou ela não chegou aqui), o
            // OnNetworkSpawn do template rodou UpdateAliveState com a lista
            // vazia e IsAlive ficou false — sem esta guarda ele contava 0
            // por um instante (defeito achado pela Frente 6; a recontagem de
            // 0,25 s corrigia quando a lista chegava). Eliminação real não
            // é mascarada: morrer exige o stat presente e zerado neste
            // cliente, e o LifeState Eliminated (acima) independe do stat.
            // O único caso ambíguo é o late-join vendo alguém já eliminado
            // com LifeState E stats ainda em trânsito: indistinguível de
            // "recém-entrado" com os dados disponíveis, conta como vivo até
            // o primeiro dos dois chegar (o evento de LifeState dispara
            // recontagem imediata).
            if (stats != null && !stats.IsAlive && HasReplicatedHealth(stats))
                return 0;
            return 1;
        }

        /// <summary>
        /// O stat de vida (primário, "Health" nos StatsConfig do template —
        /// o mesmo que CoreHUD/HudLocalPlayer leem via StatKeys.Health) já
        /// está na NetworkList replicada deste jogador? GetAllStats enumera
        /// só os stats presentes na lista; GetCurrentValue não serve aqui
        /// porque devolve 0 (com warning) tanto para "ausente" quanto para
        /// "zerado". Só é chamado quando IsAlive é false (recém-entrado ou
        /// morto, poucos por recontagem), então o iterador do GetAllStats
        /// não pesa no caminho quente.
        /// </summary>
        private static bool HasReplicatedHealth(CoreStatsHandler stats)
        {
            try
            {
                foreach (var stat in stats.GetAllStats())
                    if (stat.name == "Health") return true;
            }
            catch (System.NullReferenceException)
            {
                // GetAllStats enumera a NetworkList/dicionário internos do
                // template sem guarda: antes do Awake/spawn eles podem não
                // existir. "Não replicou ainda" é a leitura segura (conta
                // como vivo) — nunca NRE derrubando a recontagem.
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Minimapa
        // ------------------------------------------------------------------

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>
        /// Limita o centro da vista num eixo aos limites da arena recuados de
        /// meia-vista, sem afastar a câmera do jogador além do teto (a seta
        /// sai pouco do centro, só perto das bordas). Jogador fora da arena
        /// conhecida (outra cena) ou arena menor que a vista: sem clamp /
        /// centro da arena, respectivamente.
        /// </summary>
        private static float ClampCameraAxis(float player, float arenaMin,
            float arenaMax, float halfView, float maxOffset)
        {
            if (player < arenaMin - ArenaOutsideMargin ||
                player > arenaMax + ArenaOutsideMargin)
                return player;
            float lo = arenaMin + halfView;
            float hi = arenaMax - halfView;
            float clamped = lo <= hi
                ? Mathf.Clamp(player, lo, hi)
                : (arenaMin + arenaMax) * 0.5f;
            return player + Mathf.Clamp(clamped - player, -maxOffset, maxOffset);
        }

        /// <summary>
        /// Seta na posição real do jogador dentro da vista: offset em metros
        /// (jogador − centro da câmera) convertido para px de referência da
        /// área do mapa. O centro da RawImage coincide com o centro do pai da
        /// seta (insets simétricos no módulo), então o offset é direto.
        /// </summary>
        private void PositionArrow(float offsetX, float offsetZ,
            float viewWidth, float viewHeight)
        {
            if (m_Arrow == null || m_MapImage == null) return;
            RectTransform mapRect = m_MapImage.rectTransform;
            if (mapRect == null) return; // sem RectTransform: sem NRE/frame
            Vector2 mapSize = mapRect.rect.size;
            // Forma negada: NaN em tamanho/vista também cai fora (com
            // <= 0 o NaN passava e a seta recebia anchoredPosition NaN).
            if (!(mapSize.x > 0f) || !(mapSize.y > 0f) ||
                !(viewWidth > 0f) || !(viewHeight > 0f))
                return;
            float px = offsetX / viewWidth * mapSize.x;
            float py = offsetZ / viewHeight * mapSize.y; // +Z (norte) = para cima
            // Offset não-finito: Clamp(NaN) devolve NaN e ele iria direto
            // para o anchoredPosition (seta some até o próximo frame são).
            if (!IsFinite(px) || !IsFinite(py)) return;
            // Nunca fora do painel, mesmo se o jogador sair da arena.
            px = Mathf.Clamp(px, -mapSize.x * 0.5f + 16f, mapSize.x * 0.5f - 16f);
            py = Mathf.Clamp(py, -mapSize.y * 0.5f + 16f, mapSize.y * 0.5f - 16f);
            if (Mathf.Abs(px - m_LastArrowPx) < 0.05f
                && Mathf.Abs(py - m_LastArrowPy) < 0.05f)
                return;
            m_LastArrowPx = px;
            m_LastArrowPy = py;
            m_Arrow.anchoredPosition = new Vector2(px, py);
        }

        // Falha do caminho de render (20 fps): log uma vez só, nunca spam
        // nem exceção subindo para o LateUpdate.
        private void LogRenderErrorOnce(string what, System.Exception e)
        {
            if (m_RenderErrorLogged) return;
            m_RenderErrorLogged = true;
            Debug.LogWarning("[CounterMinimap] " + what + " falhou, " +
                "minimapa segue no próximo tique" +
                (e != null ? ": " + e.Message : "."));
        }

        /// <summary>
        /// Render manual do minimapa sem a não-geometria e sem cor de prop
        /// (ver constantes): oculta os renderers da lista de ocultação,
        /// troca o material dos pequenos coloridos pelo fosco, renderiza e
        /// restaura tudo — mesmo se o Render lançar. Os materiais originais
        /// são capturados na hora (não no refresh) para nunca reverter uma
        /// troca de material feita pelo jogo entre refreshes.
        /// </summary>
        private void RenderMinimap()
        {
            // Sem câmera (Init ainda não rodou ou câmera destruída por
            // fora — o LateUpdate recria): nada a renderizar, nunca NRE.
            if (m_MapCamera == null) return;
            // RT destruída (fake-null), liberada por fora ou perda de
            // contexto gráfico (Android): recria e religa câmera e
            // RawImage neste tique (<= 20 fps), senão o painel mostraria
            // textura morta (branca/magenta) e as linhas congelariam —
            // antes, RT null retornava daqui sem nem validar a UI.
            // Só a RT é recriada (a câmera mantém posição/rotação, então
            // o Render deste tique já sai na vista certa). Fora de try,
            // uma falha aqui escapava do LateUpdate a 20 fps.
            try
            {
                bool recreated = false;
                if (m_MapTexture == null)
                {
                    CreateMapTexture();
                    recreated = true;
                }
                else if (!m_MapTexture.IsCreated())
                {
                    m_MapTexture.Create();
                    recreated = m_MapTexture.IsCreated();
                }
                if (m_MapCamera.targetTexture != m_MapTexture)
                    m_MapCamera.targetTexture = m_MapTexture;
                if (m_MapImage != null && m_MapImage.texture != m_MapTexture)
                    m_MapImage.texture = m_MapTexture;
                // RT nova nasce com lixo: limpa já, para o caso de o
                // Render abaixo lançar e o lixo ir para o painel.
                if (recreated) ClearMapTexture();
            }
            catch (System.Exception e)
            {
                LogRenderErrorOnce("recriar/religar a RT do minimapa", e);
            }
            // Revalida o anti-magenta já com a RT (re)criada: elemento
            // suprimido volta neste mesmo tique, sem esperar o próximo.
            ValidateUiMaterials();
            // Null também: se o new RenderTexture lançou, a atribuição
            // nem aconteceu e m_MapTexture segue null — sem o teste de
            // null isto era NRE fora do try, a 20 fps, e as linhas nem
            // chegavam ao SetView abaixo.
            if (m_MapTexture == null || !m_MapTexture.IsCreated())
            {
                // Sem RT viva não há preenchimento, mas as linhas sólidas
                // seguem a vista neste tique (20 fps) sobre o fundo escuro
                // e a seta segue todo frame — nada congela nem pinta
                // textura morta. Overrides não são tocados sem Render().
                if (m_Outline != null)
                    m_Outline.SetView(m_ViewCenterX, m_ViewCenterZ,
                        m_ViewWidth, m_ViewHeight);
                LogRenderErrorOnce("RT do minimapa não criada", null);
                return;
            }
            if (Time.unscaledTime >= m_NextHiddenRefresh)
            {
                bool refreshFailed = false;
                try
                {
                    RefreshRenderOverrides();
                }
                catch (System.Exception e)
                {
                    // Refresh que lança não pode congelar o mapa, apagar as
                    // linhas por 5 s nem repetir a exceção a 20 fps: as
                    // listas PARCIAIS são seguras de usar (subconjunto do
                    // cenário já classificado; jogador nunca entra nos
                    // contornos) e o próximo refresh limpa tudo no início.
                    // Sem isto, um erro transitório zerava contornos e
                    // ocultações até o intervalo cheio seguinte.
                    refreshFailed = true;
                    if (m_Outline != null) m_Outline.SetRenderers(m_OutlineRenderers);
                    if (!m_RenderErrorLogged)
                    {
                        m_RenderErrorLogged = true;
                        Debug.LogWarning("[CounterMinimap] refresh de overrides " +
                            "falhou, minimapa segue com listas parciais: " + e.Message);
                    }
                }
                // Textura adiada pelo orçamento de amostragem ou refresh
                // falho: reclassifica logo (0,4 s) em vez de esperar o
                // intervalo cheio, para o prop colorido/magenta não ficar
                // visível no mapa por segundos.
                m_NextHiddenRefresh = Time.unscaledTime
                    + (refreshFailed || m_TextureSampleDeferred
                        ? 0.4f : HiddenRefreshInterval);
            }
            // Matte indisponível (shader removido do build): os substituídos
            // são OCULTADOS neste Render em vez de receber material null
            // (slots null renderizam magenta/erro, não geometria fosca).
            // Criação do matte e dos pools DENTRO do try: fora dele, uma
            // falha de Shader.Find/new Material escapava do LateUpdate.
            Material matte = null;
            int hiddenTouched = 0;
            int replacedTouched = 0;
            try
            {
                matte = m_ReplacedDuringRender.Count > 0
                    ? EnsureMatteMaterial() : null;
                EnsureMaterialPool(m_OriginalMaterials,
                    m_ReplacedDuringRender.Count);
                EnsureMaterialPool(m_ReplacementMaterials,
                    m_ReplacedDuringRender.Count);
                m_HiddenWasEnabled.Clear();
                foreach (Renderer r in m_HiddenDuringRender)
                {
                    bool was = r != null && r.enabled;
                    m_HiddenWasEnabled.Add(was);
                    hiddenTouched++;
                    if (was) r.enabled = false;
                }
                m_ReplacedWasEnabled.Clear();
                while (m_ReplacedWasEnabled.Count < m_ReplacedDuringRender.Count)
                    m_ReplacedWasEnabled.Add(false);
                for (int i = 0; i < m_ReplacedDuringRender.Count; i++)
                {
                    Renderer r = m_ReplacedDuringRender[i];
                    List<Material> original = m_OriginalMaterials[i];
                    original.Clear();
                    if (r == null) continue;
                    if (matte == null)
                    {
                        m_ReplacedWasEnabled[i] = r.enabled;
                        replacedTouched = i + 1;
                        if (r.enabled) r.enabled = false;
                        continue;
                    }
                    // GetSharedMaterials reaproveita a lista: sem o
                    // Material[] que o getter sharedMaterials alocava por
                    // renderer a cada Render. Capturado na hora (não no
                    // refresh) para nunca reverter troca de material que o
                    // jogo faça entre refreshes.
                    r.GetSharedMaterials(original);
                    List<Material> replacement = m_ReplacementMaterials[i];
                    // No mínimo 1 slot: renderer sem material nenhum
                    // (lista vazia, classificado quebrado) com reposição
                    // vazia continuaria magenta no Render.
                    int replacementCount = Mathf.Max(original.Count, 1);
                    while (replacement.Count < replacementCount)
                        replacement.Add(matte);
                    while (replacement.Count > replacementCount)
                        replacement.RemoveAt(replacement.Count - 1);
                    for (int j = 0; j < replacement.Count; j++)
                        replacement[j] = matte;
                    replacedTouched = i + 1;
                    r.SetSharedMaterials(replacement);
                }
                m_MapCamera.Render();
            }
            catch (System.Exception e)
            {
                // Render/troca que lança: a restauração roda no finally e a
                // exceção NÃO sobe para o LateUpdate (seria spam a 20 fps e
                // pularia o resto do HUD neste frame). Log uma vez só.
                if (!m_RenderErrorLogged)
                {
                    m_RenderErrorLogged = true;
                    Debug.LogWarning("[CounterMinimap] render do minimapa " +
                        "falhou, segue no próximo tique: " + e.Message);
                }
            }
            finally
            {
                // Restaura só o que foi tocado, mesmo se a troca ou o Render
                // lançarem no meio — a câmera principal nunca vê o efeito.
                // Cada restauração é isolada: uma que lança não pode pular
                // as seguintes (material fosco/ocultação vazariam para a
                // câmera principal) nem o SetView dos contornos abaixo.
                for (int i = 0; i < replacedTouched; i++)
                {
                    try
                    {
                        Renderer r = m_ReplacedDuringRender[i];
                        if (r == null) continue;
                        if (matte == null)
                        {
                            if (m_ReplacedWasEnabled[i]) r.enabled = true;
                        }
                        else
                        {
                            // Sempre, mesmo com original vazio: é o que
                            // tira o slot fosco posto num renderer que
                            // não tinha material nenhum.
                            r.SetSharedMaterials(m_OriginalMaterials[i]);
                        }
                    }
                    catch (System.Exception e)
                    {
                        LogRenderErrorOnce(
                            "restaurar material do minimapa", e);
                    }
                }
                for (int i = 0; i < hiddenTouched; i++)
                {
                    try
                    {
                        Renderer r = m_HiddenDuringRender[i];
                        if (r != null && m_HiddenWasEnabled[i])
                            r.enabled = true;
                    }
                    catch (System.Exception e)
                    {
                        LogRenderErrorOnce(
                            "restaurar renderer oculto do minimapa", e);
                    }
                }
                // Contornos em linhas com a MESMA vista deste tique: no
                // caminho normal, alinhados ao preenchimento recém-
                // renderizado; se a troca/Render lançou, as linhas ainda
                // seguem a vista atual (sólidas, a 20 fps) em vez de
                // congelarem junto com o preenchimento velho.
                if (m_Outline != null)
                    m_Outline.SetView(m_ViewCenterX, m_ViewCenterZ,
                        m_ViewWidth, m_ViewHeight);
            }
        }

        private static void EnsureMaterialPool(List<List<Material>> pool, int count)
        {
            while (pool.Count < count) pool.Add(new List<Material>(4));
        }

        /// <summary>
        /// Refeitas as listas do minimapa: tudo que não é MeshRenderer nas
        /// layers do culling (corpo skinned, partículas, trails...) é
        /// ocultado; MeshRenderer pequeno de material colorido (cor de
        /// propriedade ou de textura — ver constantes) entra na substituição
        /// fosca, ou na ocultação se for transparente (vidro/escudo não pode
        /// virar bloco opaco). Arquitetura grande fica como está.
        /// </summary>
        private void RefreshRenderOverrides()
        {
            m_TextureSamplesThisRefresh = 0;
            m_TextureSampleDeferred = false;
            m_HiddenDuringRender.Clear();
            m_ReplacedDuringRender.Clear();
            m_OutlineRenderers.Clear();
            // Raízes dos jogadores conhecidos: geometria presa a jogador
            // (arma e acessórios são MeshRenderer, às vezes em Default e com
            // material neutro, que escapava da substituição fosca e aparecia
            // como borrão junto à seta) é ocultada como o corpo skinned —
            // o minimapa mostra só geometria do cenário.
            m_PlayerRoots.Clear();
            foreach (CorePlayerState state in m_Subscribed)
                if (state != null) m_PlayerRoots.Add(state.transform);
            GameObject localPlayer = HudLocalPlayer.Object;
            if (localPlayer != null) m_PlayerRoots.Add(localPlayer.transform);
            // Include inativos: prop/corpo em pool, desligado no refresh
            // e ativado depois, escapava das listas por até 5 s —
            // colorido, quebrado (magenta) ou corpo junto à seta no
            // mapa. Classificado já inativo, a ativação cai direto na
            // ocultação/substituição do próximo Render(); os contornos
            // filtram ativo/habilitado ao desenhar, e ligar/desligar
            // renderer de GO inativo ao redor do Render() é inócuo
            // (restaurado no finally). Bounds de inativo podem vir
            // zerados/desatualizados: no pior caso uma peça grande é
            // tratada como pequena e vira fosca — nunca magenta.
            foreach (Renderer r in FindObjectsByType<Renderer>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r == null) continue;
                if ((m_CullingMask & (1 << r.gameObject.layer)) == 0) continue;
                if (!(r is MeshRenderer) || IsPlayerAttached(r))
                {
                    m_HiddenDuringRender.Add(r);
                    continue;
                }
                // Geometria do cenário: contorno em linha na planta
                // (o gráfico filtra tamanho e fora-da-vista ao desenhar).
                m_OutlineRenderers.Add(r);
                Vector3 size = r.bounds.size;
                bool small = size.x <= PropMaxFootprint &&
                    size.z <= PropMaxFootprint && size.y <= PropMaxHeight;
                // Cor só é testada em peça pequena (arquitetura grande
                // mantém a cor fosca dela), mas material QUEBRADO (slot
                // null ou shader de erro = magenta) é testado em qualquer
                // tamanho: parede grande magenta no minimapa é pior que
                // parede fosca, e a troca vale só durante o Render().
                ClassifyMaterials(r, small, out bool transparent,
                    out bool broken, out bool colored);
                if (!broken && !colored) continue;
                if (transparent || EnsureMatteMaterial() == null)
                {
                    m_HiddenDuringRender.Add(r);
                }
                else
                {
                    // A lista de substituição do pool é dimensionada na hora
                    // do Render, a partir dos materiais vigentes.
                    m_ReplacedDuringRender.Add(r);
                }
            }
            // Conteúdo da lista mudou (mesma referência): redesenha a planta.
            if (m_Outline != null) m_Outline.SetRenderers(m_OutlineRenderers);
        }

        private bool IsPlayerAttached(Renderer r)
        {
            Transform t = r.transform;
            foreach (Transform root in m_PlayerRoots)
                if (root != null && t.IsChildOf(root)) return true;
            return false;
        }

        /// <summary>
        /// Material fosco azul-acinzentado criado uma vez (URP Lit, que o
        /// cenário já usa, logo o shader está no build; Unlit de reserva).
        /// Null se nenhum shader existir — aí o chamador oculta o renderer.
        /// </summary>
        private Material EnsureMatteMaterial()
        {
            // Cache só vale com shader são: se o shader do material em
            // cache sumiu/virou o de erro, ele renderizaria magenta em
            // todos os substituídos — descarta e tenta criar de novo.
            // Conferência com nome em cache: isto roda por renderer
            // colorido a cada refresh e shader.name aloca.
            if (m_MatteMaterial != null &&
                !IsErrorShaderCached(m_MatteMaterial.shader,
                    ref m_MatteShaderChecked, ref m_MatteShaderNameBroken))
                return m_MatteMaterial;
            if (m_MatteMaterial != null)
            {
                Destroy(m_MatteMaterial);
                m_MatteMaterial = null;
                m_MatteShaderChecked = null;
            }
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (IsErrorShader(shader))
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (IsErrorShader(shader))
                shader = Shader.Find("Unlit/Color");
            if (IsErrorShader(shader)) return null;
            m_MatteMaterial = new Material(shader)
            {
                name = "HudMinimapMatte",
                hideFlags = HideFlags.DontSave,
            };
            if (m_MatteMaterial.HasProperty("_BaseColor"))
                m_MatteMaterial.SetColor("_BaseColor", MatteColor);
            if (m_MatteMaterial.HasProperty("_Color"))
                m_MatteMaterial.SetColor("_Color", MatteColor);
            if (m_MatteMaterial.HasProperty("_Smoothness"))
                m_MatteMaterial.SetFloat("_Smoothness", 0f);
            if (m_MatteMaterial.HasProperty("_Metallic"))
                m_MatteMaterial.SetFloat("_Metallic", 0f);
            if (m_MatteMaterial.HasProperty("_EmissionColor"))
                m_MatteMaterial.SetColor("_EmissionColor", Color.black);
            return m_MatteMaterial;
        }

        /// <summary>
        /// Classifica os materiais do renderer numa passada só (lista
        /// scratch reaproveitada, sem alocação): transparente (fila
        /// Transparent+), quebrado (slot null ou shader ausente/de erro —
        /// os dois renderizam magenta) e, se <paramref name="checkColor"/>,
        /// colorido (cor saturada em qualquer propriedade Color do shader,
        /// ex.: _Emission_Tint dos ShaderGraphs, ou nas texturas de
        /// albedo/emissão, ex.: JumpPad, cujas cores são todas brancas).
        /// </summary>
        private void ClassifyMaterials(Renderer r, bool checkColor,
            out bool transparent, out bool broken, out bool colored)
        {
            transparent = false;
            broken = false;
            colored = false;
            r.GetSharedMaterials(m_ScratchMaterials);
            // Nenhum material: cada submesh renderiza com o material de
            // erro (magenta), igual a slot null — sem isto ele escapava
            // da substituição fosca por não ter slot para testar.
            if (m_ScratchMaterials.Count == 0)
            {
                broken = true;
                return;
            }
            foreach (Material mat in m_ScratchMaterials)
            {
                if (mat == null)
                {
                    broken = true;
                    continue;
                }
                // Fila lida mesmo de material quebrado: vidro com shader
                // de erro é ocultado, não vira bloco fosco opaco.
                if (mat.renderQueue >= (int)RenderQueue.Transparent)
                    transparent = true;
                if (IsErrorShader(mat.shader))
                {
                    broken = true;
                    continue;
                }
                if (checkColor && !colored && IsColoredMaterial(mat))
                    colored = true;
            }
        }

        // Shader que renderiza magenta: ausente, o de erro interno
        // (material cujo shader saiu do build vira InternalErrorShader)
        // ou presente mas não suportado na plataforma/variante — este
        // último mantém o nome original, então o teste de nome sozinho
        // não o pegava (o MinimapOutlineGraphic já tratava; a view não:
        // valia para UI do mapa, material fosco e material do cenário).
        private static bool IsErrorShader(Shader shader) =>
            shader == null || !shader.isSupported ||
            shader.name == "Hidden/InternalErrorShader";

        private bool IsColoredMaterial(Material mat)
        {
            Shader shader = mat.shader;
            if (shader == null) return false;
            int count = shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Color)
                    continue;
                // Por id, sem alocar a string do nome a cada refresh.
                int id = shader.GetPropertyNameId(i);
                // _SpecColor é o brilho especular, não a cor do objeto.
                if (id == SpecColorId) continue;
                if (IsSaturated(mat.GetColor(id))) return true;
            }
            foreach (int id in ColorTexturePropertyIds)
            {
                if (!mat.HasProperty(id)) continue;
                Texture tex = mat.GetTexture(id);
                if (tex != null && IsSaturatedTexture(tex)) return true;
            }
            return false;
        }

        /// <summary>
        /// Amostra a textura em 16×16 (Blit para RT sRGB + ReadPixels, com
        /// cache por textura): saturada se >= 4% dos pixels opacos forem
        /// saturados. RT em sRGB para a leitura voltar no espaço da textura
        /// — em linear a saturação de um cinza-azulado inflaria e a
        /// arquitetura (0% saturada em sRGB) seria marcada por engano.
        /// Só roda no refresh, para texturas ainda não vistas.
        /// </summary>
        private bool IsSaturatedTexture(Texture tex)
        {
            int id = tex.GetInstanceID();
            if (m_TextureSaturatedCache.TryGetValue(id, out bool cached))
                return cached;
            bool saturated = false;
            if (tex.dimension == TextureDimension.Tex2D)
            {
                // Orçamento: ReadPixels sincroniza CPU×GPU (stall). Sem
                // orçamento, o primeiro refresh amostava TODAS as texturas
                // novas num frame só = travada visível no spawn. Adiada =
                // trata como não saturada agora e reclassifica em 0,4 s
                // (sem cachear o resultado provisório).
                if (m_TextureSamplesThisRefresh >= MaxTextureSamplesPerRefresh)
                {
                    m_TextureSampleDeferred = true;
                    return false;
                }
                m_TextureSamplesThisRefresh++;
                if (m_SampleTexture == null)
                {
                    m_SampleTexture = new RenderTexture(TextureSampleSize,
                        TextureSampleSize, 0, RenderTextureFormat.ARGB32,
                        RenderTextureReadWrite.sRGB)
                    {
                        name = "HudMinimapTextureSample",
                        hideFlags = HideFlags.DontSave,
                    };
                    m_SampleTexture.Create();
                    m_SamplePixels = new Texture2D(TextureSampleSize,
                        TextureSampleSize, TextureFormat.RGBA32, false)
                    {
                        hideFlags = HideFlags.DontSave,
                    };
                }
                RenderTexture previous = RenderTexture.active;
                try
                {
                    Graphics.Blit(tex, m_SampleTexture);
                    RenderTexture.active = m_SampleTexture;
                    m_SamplePixels.ReadPixels(new Rect(0, 0, TextureSampleSize,
                        TextureSampleSize), 0, 0);
                    // Sem Apply (ninguém exibe esta textura; era upload à
                    // toa) e sem GetPixels (alocava Color[256] por textura):
                    // leitura direta do buffer RGBA32 já atualizado pelo
                    // ReadPixels.
                    var pixels = m_SamplePixels.GetRawTextureData<Color32>();
                    int opaque = 0;
                    int colored = 0;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        Color32 pixel = pixels[i];
                        if (pixel.a < 128) continue;
                        opaque++;
                        if (IsSaturated(pixel)) colored++;
                    }
                    saturated = opaque > 0 &&
                        colored >= opaque * PropTextureSaturatedFraction;
                }
                catch (System.Exception)
                {
                    // Textura exótica que não amostra (formato/dimensão):
                    // trata como não saturada e cacheia — nunca derruba o
                    // LateUpdate nem repete a falha a cada refresh.
                    saturated = false;
                }
                finally
                {
                    RenderTexture.active = previous;
                }
            }
            m_TextureSaturatedCache[id] = saturated;
            return saturated;
        }

        private static bool IsSaturated(Color c)
        {
            // Emissão pode vir com intensidade > 1; normaliza pelo maior canal.
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (max < PropMinValue) return false;
            Color.RGBToHSV(new Color(c.r / max, c.g / max, c.b / max),
                out _, out float saturation, out _);
            return saturation >= PropMinSaturation;
        }

        private void DestroyMinimapCamera()
        {
            // Câmera nova nasce em (0,120,0): o cache de posição da antiga
            // não pode fazer o LateUpdate pular a primeira aplicação.
            m_LastMapCamPos = new Vector3(float.NaN, float.NaN, float.NaN);
            if (m_MapImage != null && m_MapImage.texture == m_MapTexture)
                m_MapImage.texture = null;
            if (m_MapCamera != null)
            {
                m_MapCamera.targetTexture = null;
                Destroy(m_MapCamera.gameObject);
                m_MapCamera = null;
            }
            if (m_MapTexture != null)
            {
                m_MapTexture.Release();
                Destroy(m_MapTexture);
                m_MapTexture = null;
            }
        }

        // RT do mapa (criação inicial e recuperação de RT destruída no
        // RenderMinimap, sem tocar na câmera): 256×237 sem MSAA/HDR,
        // já ligada à RawImage; a ligação com a câmera é do chamador.
        private void CreateMapTexture()
        {
            m_MapTexture = new RenderTexture(MapTextureWidth, MapTextureHeight, 16,
                RenderTextureFormat.Default)
            {
                name = "HudMinimapRT",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            m_MapTexture.Create();
            if (m_MapImage != null) m_MapImage.texture = m_MapTexture;
        }

        /// <summary>
        /// Seleciona o renderer dedicado do minimapa ("Minimap_Renderer"
        /// no índice 1 do pipeline ativo, garantido pelo
        /// MinimapRendererSetup sem DecalRendererFeature nem SSAO) já
        /// na criação da câmera, em vez de depender só do guard do
        /// CounterMinimapModule no beginCameraRendering — câmera
        /// recriada pela view nasce certa, e o guard continua cobrindo
        /// troca de pipeline e o clone runtime de quando o asset
        /// dedicado ainda não existe. Só seleciona com prova: nome e
        /// índice exatos, UniversalRendererData e nenhuma feature
        /// bloqueada (ativa ou não — o ScriptableRenderer chama
        /// Create() em todas) nem slot nulo. Sem prova, não chama
        /// SetRenderer: índice inválido faria o URP logar warning e
        /// cair para o padrão COM decal/SSAO a cada Render().
        /// </summary>
        private static void TrySelectDedicatedMinimapRenderer(
            UniversalAdditionalCameraData urpData)
        {
            var pipeline = GraphicsSettings.currentRenderPipeline
                as UniversalRenderPipelineAsset;
            if (pipeline == null) return;
            System.ReadOnlySpan<ScriptableRendererData> list =
                pipeline.rendererDataList;
            if (list.Length <= 1) return;
            ScriptableRendererData data = list[1];
            if (!(data is UniversalRendererData) ||
                !string.Equals(data.name, "Minimap_Renderer",
                    System.StringComparison.OrdinalIgnoreCase))
                return;
            var features = data.rendererFeatures;
            if (features == null) return;
            foreach (ScriptableRendererFeature feature in features)
            {
                if (feature == null ||
                    feature is DecalRendererFeature ||
                    feature is ScreenSpaceAmbientOcclusion)
                    return;
            }
            urpData.SetRenderer(1);
        }

        private void CreateMinimapCamera()
        {
            DestroyMinimapCamera(); // nunca duas câmeras/RTs vivas
            CreateMapTexture();

            var camGo = new GameObject("HudMinimapCamera");
            DontDestroyOnLoad(camGo); // acompanha o HUD entre cenas; destruída no OnDestroy da view
            m_MapCamera = camGo.AddComponent<Camera>();
            m_MapCamera.enabled = false; // só Render() manual, com teto de 20 fps
            m_MapCamera.orthographic = true;
            m_MapCamera.orthographicSize = MapOrthoSize;
            m_MapCamera.aspect = (float)MapTextureWidth / MapTextureHeight;
            m_MapCamera.nearClipPlane = 1f;
            m_MapCamera.farClipPlane = MapCameraHeight + 200f;
            m_MapCamera.clearFlags = CameraClearFlags.SolidColor;
            m_MapCamera.backgroundColor = MapClearColor;
            m_MapCamera.targetTexture = m_MapTexture;
            m_MapCamera.allowHDR = false;
            m_MapCamera.allowMSAA = false;
            m_MapCamera.depthTextureMode = DepthTextureMode.None;
            // Unity 6: a propriedade é useOcclusionCulling (occlusionCulling não
            // existe mais — erro CS1061 no compile-check contra as DLLs reais).
            m_MapCamera.useOcclusionCulling = false;
            m_MapCamera.depth = -10f;
            // PERFORMANCE: sem isto a câmera do minimapa herda o pipeline
            // inteiro do asset (PC_RPAsset/Mobile_RPAsset): sombras da luz
            // principal renderizadas DE NOVO para esta câmera, cópias de
            // depth/opaque texture em tela cheia da RT, post-processing e
            // volume. O minimapa é geometria fosca tingida — nada disso é
            // visível nele. Desligar tudo na câmera corta a maior parte do
            // custo do segundo Render().
            try
            {
                var urpData = m_MapCamera.GetUniversalAdditionalCameraData();
                if (urpData != null)
                {
                    urpData.renderShadows = false;
                    urpData.renderPostProcessing = false;
                    urpData.requiresDepthTexture = false;
                    urpData.requiresColorTexture = false;
                    urpData.antialiasing = AntialiasingMode.None;
                    urpData.dithering = false;
                    urpData.stopNaN = false;
                    urpData.volumeLayerMask = 0;
                    // Decal e SSAO NÃO são post-processing: são renderer
                    // features do renderer padrão (PC_Renderer tem os
                    // dois, Mobile_Renderer o decal) e nenhum dos
                    // desligamentos acima os alcança — o SSAO ainda
                    // pediria depth/normals por conta própria. Quem os
                    // tira do minimapa é usar um renderer sem essas
                    // features: o asset dedicado do setup, selecionado
                    // aqui já no nascimento da câmera.
                    TrySelectDedicatedMinimapRenderer(urpData);
                }
            }
            catch (System.Exception e)
            {
                // Sem os desligamentos a câmera só fica mais cara; o Init
                // (e o HUD inteiro) não pode cair por isto.
                LogRenderErrorOnce("configurar o URP da câmera do minimapa", e);
            }
            // Norte para cima: olha para baixo (-Y) com o "up" da câmera em +Z.
            m_MapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            m_MapCamera.transform.position = new Vector3(0f, MapCameraHeight, 0f);

            // Só geometria do cenário, por LISTA DE INCLUSÃO com as layers reais
            // do projeto (ProjectSettings/TagManager.asset, conferido 2026-12-11):
            //   0 Default, 1 TransparentFX, 2 Ignore Raycast, 3 Player, 4 Water,
            //   5 UI, 6 PlayerHitBox, 7 Projectile, 8–31 sem nome.
            // Todo o cenário da cena Shooter está em Default (157 GOs da cena e
            // todos os prefabs de Assets/Shooter/Art/Environment em layer 0, sem
            // overrides de layer nas instâncias), então incluir só Default+Water
            // deixa fora, de uma vez: raiz do jogador (3), Canvas/StatusCanvas e
            // parte dos VFX (5), Spine/Hip_Attach (6), projéteis (7) e até as
            // layers sem nome em uso no template — 8 (AimTarget/Test Visual do
            // ShooterPlayer) e 19 (FireFlies de exemplo) — que uma lista de
            // exclusão por nome não alcançaria. Hoje nenhum objeto usa Water;
            // ela fica incluída por ser cenário, caso um dia exista.
            // O corpo do personagem (Armature_Shooter, SkinnedMeshRenderer em
            // Default) não aparece: renderers que não são MeshRenderer são
            // ocultados só durante o Render() do minimapa (RenderMinimap),
            // sem mudar layer do template nem editar a cena.
            int mask = 0;
            foreach (string layerName in new[] { "Default", "Water" })
            {
                int layer = LayerMask.NameToLayer(layerName);
                if (layer >= 0) mask |= 1 << layer;
            }
            m_MapCamera.cullingMask = mask;
            m_CullingMask = mask;

            ClearMapTexture(); // começa limpa, sem lixo de RT recém-criada
        }
    }
}
