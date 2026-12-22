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
        // vistas (cache); por Render (<= 30 fps) só trocas de sharedMaterials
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
        // (30 fps); com listas reaproveitadas o caminho quente não aloca.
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

        private readonly HashSet<CorePlayerState> m_Subscribed = new HashSet<CorePlayerState>();
        private readonly HashSet<ulong> m_SeenOwners = new HashSet<ulong>();

        public void Init(Text numberText, RectTransform arrow, RawImage mapImage,
            MinimapOutlineGraphic outline)
        {
            m_NumberText = numberText;
            m_Arrow = arrow;
            m_MapImage = mapImage;
            m_Outline = outline;
            if (m_Outline != null) m_Outline.SetRenderers(m_OutlineRenderers);
            // Idempotente: um segundo Init (ex.: módulo reconstruído) destrói a
            // câmera/RT anteriores em vez de vazar ou duplicar o minimapa.
            CreateMinimapCamera();
            m_MapShown = true;
            SetMapShown(false); // só aparece quando houver jogador local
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
            if (!hasPlayer || m_MapCamera == null)
            {
                // Sem jogador local: nada renderiza e nem o mapa/seta velhos
                // aparecem (o Bootstrap também oculta o HUD inteiro nos menus).
                SetMapShown(false);
                m_HasLastPlayerPos = false;
                return;
            }
            SetMapShown(true);

            Vector3 pos = player.transform.position;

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
            float camX = ClampCameraAxis(pos.x, ArenaMinX, ArenaMaxX,
                viewWidth * 0.5f, MaxCameraOffsetX);
            float camZ = ClampCameraAxis(pos.z, ArenaMinZ, ArenaMaxZ,
                viewHeight * 0.5f, MaxCameraOffsetZ);
            m_MapCamera.transform.position =
                new Vector3(camX, pos.y + MapCameraHeight, camZ);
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
            if (Camera.main != null)
            {
                forward = Camera.main.transform.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude > 0.001f && m_Arrow != null)
            {
                float headingDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(headingDeg, m_LastHeadingDeg)) > 0.05f)
                {
                    m_LastHeadingDeg = headingDeg;
                    m_Arrow.localRotation = Quaternion.Euler(0f, 0f, -headingDeg);
                }
            }

            if (Time.unscaledTime >= m_NextMapRender)
            {
                // Agenda acumulada (não "agora + intervalo"): a 60/90 Hz o
                // teto fica em 30 fps estáveis, sem cair para 20 por jitter
                // de um frame; atraso grande (hitch) não gera rajada de
                // renders para compensar — no máximo um por frame.
                m_NextMapRender += MapRenderInterval;
                if (m_NextMapRender <= Time.unscaledTime)
                    m_NextMapRender = Time.unscaledTime + MapRenderInterval;
                RenderMinimap();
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
            m_MapShown = shown;
            if (m_MapImage != null) m_MapImage.enabled = shown;
            if (m_Outline != null) m_Outline.enabled = shown;
            if (m_Arrow != null) m_Arrow.gameObject.SetActive(shown);
        }

        private void ClearMapTexture()
        {
            if (m_MapTexture == null) return;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = m_MapTexture;
            GL.Clear(true, true, MapClearColor);
            RenderTexture.active = previous;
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
                m_SeenOwners.Clear();

                int alive = 0;
                int found = 0;

                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null && nm.SpawnManager != null)
                {
                    foreach (NetworkObject netObj in nm.SpawnManager.SpawnedObjectsList)
                    {
                        if (netObj == null) continue;
                        var state = netObj.GetComponent<CorePlayerState>();
                        if (state == null) continue;
                        if (!m_SeenOwners.Add(state.OwnerClientId)) continue;
                        found++;
                        alive += CountIfAlive(state);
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
                        if (state.IsSpawned && !m_SeenOwners.Add(state.OwnerClientId))
                            continue;
                        found++;
                        alive += CountIfAlive(state);
                    }
                }

                // Nunca 0 com o jogador local vivo: se ele está ativo e com
                // vida mas ainda não entrou na lista de spawnados (join) ou
                // um duplicado eliminado do mesmo dono foi contado no lugar,
                // o mínimo real é 1. Não é número inventado — é o próprio
                // jogador local, ainda não replicado na lista.
                if (alive == 0)
                {
                    CorePlayerState localState = HudLocalPlayer.State;
                    if (localState != null && localState.IsActive)
                    {
                        // Mesma regra do CountIfAlive: sem o stat de vida
                        // replicado ainda, o IsAlive false é "não chegou",
                        // não morte — o mínimo real continua sendo 1.
                        CoreStatsHandler localStats = HudLocalPlayer.Stats;
                        if (localStats == null || localStats.IsAlive ||
                            !HasReplicatedHealth(localStats))
                            alive = 1;
                    }
                }

                // Entrou/saiu jogador: reclassifica os renderers do minimapa
                // no próximo Render (corpo/arma do novo jogador ocultos em
                // ~0,25 s, não só no refresh de 3 s).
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
            finally
            {
                m_Recounting = false;
            }
        }

        private int CountIfAlive(CorePlayerState state)
        {
            if (m_Subscribed.Add(state))
                state.OnLifeStateChanged += HandleLifeStateChanged;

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
            foreach (var stat in stats.GetAllStats())
                if (stat.name == "Health") return true;
            return false;
        }

        // ------------------------------------------------------------------
        // Minimapa
        // ------------------------------------------------------------------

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
            Vector2 mapSize = m_MapImage.rectTransform.rect.size;
            if (mapSize.x <= 0f || mapSize.y <= 0f || viewWidth <= 0f || viewHeight <= 0f)
                return;
            float px = offsetX / viewWidth * mapSize.x;
            float py = offsetZ / viewHeight * mapSize.y; // +Z (norte) = para cima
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
            if (Time.unscaledTime >= m_NextHiddenRefresh)
            {
                RefreshRenderOverrides();
                // Textura adiada pelo orçamento de amostragem: reclassifica
                // logo (0,4 s) em vez de esperar o intervalo cheio, para o
                // prop colorido não ficar visível no mapa por segundos.
                m_NextHiddenRefresh = Time.unscaledTime
                    + (m_TextureSampleDeferred ? 0.4f : HiddenRefreshInterval);
            }
            if (m_ReplacedDuringRender.Count > 0) EnsureMatteMaterial();
            EnsureMaterialPool(m_OriginalMaterials, m_ReplacedDuringRender.Count);
            EnsureMaterialPool(m_ReplacementMaterials, m_ReplacedDuringRender.Count);
            int hiddenTouched = 0;
            int replacedTouched = 0;
            try
            {
                m_HiddenWasEnabled.Clear();
                foreach (Renderer r in m_HiddenDuringRender)
                {
                    bool was = r != null && r.enabled;
                    m_HiddenWasEnabled.Add(was);
                    hiddenTouched++;
                    if (was) r.enabled = false;
                }
                for (int i = 0; i < m_ReplacedDuringRender.Count; i++)
                {
                    Renderer r = m_ReplacedDuringRender[i];
                    List<Material> original = m_OriginalMaterials[i];
                    original.Clear();
                    if (r == null) continue;
                    // GetSharedMaterials reaproveita a lista: sem o
                    // Material[] que o getter sharedMaterials alocava por
                    // renderer a cada Render. Capturado na hora (não no
                    // refresh) para nunca reverter troca de material que o
                    // jogo faça entre refreshes.
                    r.GetSharedMaterials(original);
                    List<Material> replacement = m_ReplacementMaterials[i];
                    while (replacement.Count < original.Count)
                        replacement.Add(m_MatteMaterial);
                    while (replacement.Count > original.Count)
                        replacement.RemoveAt(replacement.Count - 1);
                    for (int j = 0; j < replacement.Count; j++)
                        replacement[j] = m_MatteMaterial;
                    replacedTouched = i + 1;
                    r.SetSharedMaterials(replacement);
                }
                m_MapCamera.Render();
                // Contornos em linhas com a MESMA vista deste Render: linhas
                // e preenchimento sempre alinhados, mesmo andando.
                if (m_Outline != null)
                    m_Outline.SetView(m_ViewCenterX, m_ViewCenterZ,
                        m_ViewWidth, m_ViewHeight);
            }
            finally
            {
                // Restaura só o que foi tocado, mesmo se a troca ou o Render
                // lançarem no meio — a câmera principal nunca vê o efeito.
                for (int i = 0; i < replacedTouched; i++)
                {
                    Renderer r = m_ReplacedDuringRender[i];
                    if (r != null && m_OriginalMaterials[i].Count > 0)
                        r.SetSharedMaterials(m_OriginalMaterials[i]);
                }
                for (int i = 0; i < hiddenTouched; i++)
                {
                    Renderer r = m_HiddenDuringRender[i];
                    if (r != null && m_HiddenWasEnabled[i]) r.enabled = true;
                }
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
            foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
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
                if (size.x > PropMaxFootprint || size.z > PropMaxFootprint ||
                    size.y > PropMaxHeight)
                    continue;
                if (!HasColoredMaterial(r, out bool transparent)) continue;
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
                if (t.IsChildOf(root)) return true;
            return false;
        }

        /// <summary>
        /// Material fosco azul-acinzentado criado uma vez (URP Lit, que o
        /// cenário já usa, logo o shader está no build; Unlit de reserva).
        /// Null se nenhum shader existir — aí o chamador oculta o renderer.
        /// </summary>
        private Material EnsureMatteMaterial()
        {
            if (m_MatteMaterial != null) return m_MatteMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ??
                            Shader.Find("Universal Render Pipeline/Unlit") ??
                            Shader.Find("Unlit/Color");
            if (shader == null) return null;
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
        /// Verdadeiro se algum material do renderer carrega cor saturada —
        /// em qualquer propriedade do tipo Color do shader (ex.:
        /// _Emission_Tint dos ShaderGraphs) ou nas texturas de
        /// albedo/emissão (ex.: JumpPad, cujas cores são todas brancas).
        /// </summary>
        private bool HasColoredMaterial(Renderer r, out bool transparent)
        {
            transparent = false;
            bool colored = false;
            r.GetSharedMaterials(m_ScratchMaterials);
            foreach (Material mat in m_ScratchMaterials)
            {
                if (mat == null) continue;
                if (mat.renderQueue >= (int)RenderQueue.Transparent)
                    transparent = true;
                if (!colored && IsColoredMaterial(mat)) colored = true;
            }
            return colored;
        }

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

        private void CreateMinimapCamera()
        {
            DestroyMinimapCamera(); // nunca duas câmeras/RTs vivas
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

            var camGo = new GameObject("HudMinimapCamera");
            DontDestroyOnLoad(camGo); // acompanha o HUD entre cenas; destruída no OnDestroy da view
            m_MapCamera = camGo.AddComponent<Camera>();
            m_MapCamera.enabled = false; // só Render() manual, com teto de 30 fps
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
