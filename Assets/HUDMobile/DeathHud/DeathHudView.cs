using System;
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.DeathHud
{
    /// <summary>
    /// Overlay "Você foi eliminado" + contagem real de respawn, ligado ao
    /// template sem editar nada dele. Duas fontes, as mesmas que o CoreHUD
    /// (desligado pelo HUD mobile) usava:
    ///
    /// 1. <see cref="RespawnStatusEvent"/> — o GameManager levanta esse
    ///    evento a cada segundo da contagem (message "RESPAWNING IN",
    ///    subtext = segundos restantes, showSubtext = true) e levanta de
    ///    novo com message/subtext vazios ao limpar (respawn feito ou fim
    ///    de sessão). É daqui que vem o número exibido: contagem real do
    ///    template, não um timer nosso. O asset do evento
    ///    (Assets/Core/GameEvents/Player/RespawnStatusEvent.asset) não é
    ///    referenciado por nenhum módulo do HUD mobile, então é descoberto
    ///    em runtime entre os assets já carregados (ele é referenciado pelo
    ///    GameManager/CoreHUD das cenas de gameplay, logo está carregado
    ///    quando há partida) e assinado uma única vez; a busca se repete em
    ///    poll leve até encontrar.
    /// 2. <see cref="CorePlayerState"/> do jogador local
    ///    (OnLifeStateChanged + poll do LifeState) — garante que o overlay
    ///    aparece no instante da eliminação mesmo se o primeiro tick do
    ///    evento atrasar/não existir (autoRespawn desligado: sem contagem,
    ///    só o título) e que some no respawn mesmo se o payload de limpeza
    ///    se perder. Só o jogador LOCAL: eliminação de outro jogador nunca
    ///    mostra este overlay.
    ///
    /// Visual: card centrado no tema do HUD (painel escuro semitransparente,
    /// borda fina, sem neon), título em branco com filete vermelho, número
    /// da contagem grande. Fade curto só de entrada, em tempo não
    /// escalado; a saída é imediata (alpha 0 + objeto inativo no mesmo
    /// frame do respawn/limpeza/perda do jogador), para nenhum dim ficar
    /// sobre o gameplay já vivo. O overlay nasce inativo (antes de
    /// qualquer filho visual existir) e só ativa já com alpha/estado
    /// certos: nenhum frame de card opaco na construção. Nada é
    /// raycastTarget (forçado na construção e reafirmado, sobre o array
    /// cacheado de gráficos, a cada frame e a cada mudança de
    /// visibilidade) e o
    /// CanvasGroup não bloqueia raycast, não é interagível e não ignora
    /// os grupos ancestrais (reafirmado idem): o overlay
    /// não bloqueia nem vaza toque (a área de câmera e os botões
    /// continuam recebendo o que receberiam) e nunca participa do
    /// respawn — só exibe. Conhecido vivo (LifeState legível e não
    /// eliminado), nunca desenha: tick atrasado da contagem não
    /// ressuscita o card depois do respawn, e se a próxima morte vier
    /// depois da janela curta de ordenação
    /// (<see cref="PreEliminationTickWindowSeconds"/>) esse tick velho é
    /// descartado na transição para eliminado — o card nasce só com o
    /// título até o primeiro tick da contagem nova, nunca com o número
    /// da morte anterior. Contagem sem tick por
    /// <see cref="CountdownStaleSeconds"/> (tempo ESCALADO, o mesmo relógio
    /// do WaitForSeconds(1) do template: pausa/timeScale baixo não faz o
    /// número sumir e voltar) expira sozinha, para número velho não ficar
    /// preso se a limpeza do template se perder. Tick sem sessão ou sem
    /// jogador local (corrotina órfã após desconexão/despawn) é ignorado:
    /// contagem legítima só existe com o jogador local spawnado, e tick
    /// órfão ressuscitava o card no menu. Tick recebido com o jogador
    /// conhecido vivo só vale se a eliminação vier no mesmo frame
    /// (ordem de handlers do mesmo dispatch); depois disso é resto da
    /// morte anterior e é descartado na eliminação, mesmo dentro da
    /// janela de ordenação. Objeto local presente sem
    /// CorePlayerState legível (variante/troca transitória) não
    /// apaga a contagem no poll — apagar piscava o card 1×/s na
    /// variante — e o título por eliminação sobrevive só à graça de
    /// <see cref="StateMissingGraceSeconds"/>; troca de objeto do
    /// jogador descarta as flags do anterior mesmo sem state novo, e
    /// state que aparece vivo depois do tick limpa a contagem e
    /// esconde já, sem card preso sobre o gameplay. Filho adicionado
    /// ao overlay por fora dispara re-varredura dos gráficos no
    /// ReaffirmPassive, para gráfico fora do cache não roubar toque.
    /// Cada exibição é um episódio: religar o
    /// módulo na MESMA morte restaura o alpha sem re-fade, mas morte
    /// nova ocorrida com o módulo desativado (os eventos continuam
    /// chegando; só o visual fica desligado) nasce com fade do zero,
    /// nunca com o alpha opaco da morte anterior.
    ///
    /// Exceção só para captura/verificação visual: lançado com
    /// <c>-hudDemo</c> (mesmo argumento do kill feed), o overlay fica
    /// visível fixo com contagem "3". Sem esse argumento, o comportamento
    /// é exatamente o real.
    /// </summary>
    public sealed class DeathHudView : MonoBehaviour
    {
        private const string DemoArgument = "-hudDemo";
        private const float PollInterval = 0.25f;
        private const float FadeSpeed = 6f; // alpha/segundo (tempo não escalado)
        // O template levanta um tick por segundo ESCALADO
        // (WaitForSeconds(1) na RespawnRoutine), então a expiração usa o
        // mesmo relógio (Time.time): com o relógio não escalado, pausa ou
        // timeScale baixo fazia o número expirar e sumir no meio da
        // contagem viva, voltando no tick seguinte (flash). Se o payload
        // de limpeza se perder (rotina abortada, troca de cena), a
        // contagem não pode ficar presa no último número: sem tick por
        // este tempo escalado ela some e resta só o título enquanto o
        // jogador seguir eliminado. Folga >3 ticks para hitch não
        // esconder contagem viva (o próximo tick a mostraria de novo).
        private const float CountdownStaleSeconds = 3.5f;
        // Janela de ordenação tick × eliminação (tempo NÃO escalado: é
        // ordem de eventos, não duração de jogo). No fluxo real o
        // SetLifeState(Eliminated) e o primeiro tick são síncronos no
        // mesmo frame; se o LifeState só é observado no poll seguinte
        // (assinatura ainda não feita), o tick legítimo tem no máximo
        // PollInterval + 1 frame. Tick guardado há mais que isto ao
        // entrar em eliminado é resto da morte anterior (tick atrasado
        // pós-respawn) e é descartado: mostrar esse número seria
        // contagem errada até o tick novo chegar (até 1 s).
        private const float PreEliminationTickWindowSeconds = 0.5f;
        // Teto do backoff da busca do asset do evento (ver
        // PollRespawnEventAsset): fora de partida não vale varrer os
        // assets carregados 4×/s.
        private const float AssetSearchMaxInterval = 1f;
        // Buscas sem sucesso com o jogador VIVO antes de a busca passar a
        // rodar só eliminado (ver PollRespawnEventAsset): asset ausente
        // da cena não vira alocação estacionária de 1 array/s para
        // sempre; morto, a busca retoma (o tick se repete a cada
        // segundo, então achar o asset já morto ainda mostra a contagem
        // a partir do tick seguinte).
        private const int AssetSearchAliveFailures = 8;
        // Objeto local presente mas sem CorePlayerState legível
        // (componente removido/trocado, retry do HudLocalPlayer de
        // 30 frames, prefab variante): a contagem NÃO é apagada pelo
        // poll nesse estado — apagar fazia o card piscar 1×/s na
        // variante (tick mostrava, poll escondia em ≤0,25 s) e
        // sumir/reaparecer com re-fade na troca transitória do
        // componente. Quem governa a contagem aí é o próprio tick
        // (limpeza/expiração). Já o título por eliminação só é
        // mantido por esta graça (tempo não escalado, > retry de
        // 30 frames mesmo a 15 fps): componente que nunca volta não
        // deixa "Você foi eliminado" preso para sempre; se a
        // contagem estiver ativa ela mantém o card sozinha e o fim
        // dela esconde mesmo sem state.
        private const float StateMissingGraceSeconds = 2f;

        private CanvasGroup m_Group;
        private GameObject m_Overlay;
        private GameObject m_CountdownBlock;
        private Text m_CountdownText;
        // Gráficos do overlay, cacheados na construção: reafirmar
        // raycastTarget=false em RefreshVisibility sem varrer a
        // hierarquia nem alocar array a cada mudança de estado.
        private Graphic[] m_Graphics;
        // Nº de nós da hierarquia do overlay na última varredura de
        // gráficos: filho adicionado/removido por fora muda a conta
        // e dispara re-varredura no ReaffirmPassive (gráfico novo
        // fora do cache não rouba toque). Componente Graphic novo
        // num nó existente não muda a conta — esse continua coberto
        // pelo blocksRaycasts=false do grupo.
        private int m_OverlayNodeCount;
        // Delegates cacheados (criados uma vez no Init): assinar/
        // desassinar na troca de jogador/asset não aloca delegate novo.
        private Action<RespawnStatusPayload> m_RespawnHandler;
        private Action<PlayerLifeState> m_LifeStateHandler;

        private RespawnStatusEvent m_RespawnEvent;
        private CorePlayerState m_LocalState;
        // Objeto do jogador local ao qual as flags abaixo pertencem:
        // troca direta de objeto (reconexão/pool sem passar por null
        // observado) descarta eliminação/contagem do anterior mesmo
        // se o novo ainda não tem CorePlayerState legível — sem
        // isto, manter a contagem com state ausente (graça acima)
        // vazaria o card do jogador velho para o novo spawn.
        private GameObject m_PlayerObject;
        // Desde quando o objeto existe sem state legível
        // (NegativeInfinity = state presente ou sem objeto).
        private float m_StateMissingSince = float.NegativeInfinity;
        private bool m_DemoMode;

        // Estado desejado do overlay (fontes 1 e 2 escrevem aqui; o fade
        // persegue m_TargetAlpha em Update).
        private bool m_Eliminated;       // jogador local eliminado (fonte 2)
        private bool m_CountdownActive;  // contagem do template ativa (fonte 1)
        private float m_TargetAlpha;
        // Alpha guardado no OnDisable p/ religar morto sem re-fade (o
        // grupo em si é zerado ao desativar: overlay religado por fora
        // com o módulo desligado nunca desenha card velho). Só vale se
        // o episódio de exibição for o mesmo: morte nova com o módulo
        // desativado avança o episódio e o religar nasce do zero.
        private float m_AlphaBeforeDisable;
        private bool m_Showing;      // último show computado
        private int m_ShowEpisode;   // avança a cada borda escondido->visível
        private int m_EpisodeBeforeDisable;
        // Último tick nos dois relógios: escalado p/ expiração (mesmo
        // relógio do WaitForSeconds do template) e não escalado p/ a
        // janela de ordenação tick × eliminação.
        private float m_LastCountdownTickAt = float.NegativeInfinity;
        private float m_LastCountdownTickUnscaledAt =
            float.NegativeInfinity;
        // Tick recebido com o jogador conhecido vivo: só é legítimo se
        // a eliminação for aplicada no mesmo frame (handler do
        // GameManager antes do CorePlayerManager no mesmo dispatch);
        // frame registrado p/ essa checagem em ApplyLifeState.
        private bool m_TickWhileAlive;
        private int m_LastTickFrame;

        public void Init(RectTransform container)
        {
            // Idempotente: um segundo Init duplicaria o overlay visual.
            if (m_Overlay != null) return;
            m_DemoMode = HasDemoArgument();
            m_RespawnHandler = HandleRespawnStatus;
            m_LifeStateHandler = HandleLifeStateChanged;

            // Filho "Overlay" com tudo que é visual: é ele que liga/desliga.
            // O container (onde este componente vive) fica sempre ativo,
            // senão o Update/poll morreria junto com o overlay escondido.
            var overlay = HudTheme.Rect(container, "Overlay",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            m_Overlay = overlay.gameObject;
            // Inativo ANTES de construir qualquer filho visual: mesmo se
            // o Init um dia for chamado colado no render, nenhum frame
            // desenha o card (alpha default 1) antes do alpha/estado
            // certos abaixo. Construir filho sob pai inativo é normal.
            m_Overlay.SetActive(false);

            // Escurecimento leve de tela cheia atrás do card: sinaliza a
            // morte sem esconder o jogo. Sem raycast.
            var dim = HudTheme.Rect(overlay, "DeathDim",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddImage(dim, null, new Color(0.02f, 0.03f, 0.05f, 0.45f));

            // Card centrado 560×250 (px de referência).
            var card = HudTheme.RectAt(overlay, "DeathCard",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(560f, 250f), Vector2.zero);
            HudTheme.AddImage(card, HudTheme.RoundedPanel,
                new Color(0.04f, 0.06f, 0.09f, 0.72f));

            // Filete vermelho no topo do card (acento, sem neon).
            var stripe = HudTheme.RectAt(card, "Stripe",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(120f, 5f), new Vector2(0f, -26f));
            HudTheme.AddImage(stripe, HudTheme.RoundedPanel, HudTheme.Red);

            var title = HudTheme.RectAt(card, "Title",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(520f, 64f), new Vector2(0f, -44f));
            HudTheme.AddText(title, "Você foi eliminado", 46,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            // Bloco da contagem: some inteiro quando não há contagem ativa
            // (autoRespawn desligado / payload sem subtext).
            var block = HudTheme.RectAt(card, "Countdown",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(520f, 128f), new Vector2(0f, 14f));
            m_CountdownBlock = block.gameObject;

            var label = HudTheme.RectAt(block, "CountdownLabel",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(520f, 34f), Vector2.zero);
            HudTheme.AddText(label, "Renascendo em", 28,
                TextAnchor.MiddleCenter, HudTheme.TextDim);

            var number = HudTheme.RectAt(block, "CountdownNumber",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(520f, 92f), Vector2.zero);
            m_CountdownText = HudTheme.AddText(number, "", 84,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            m_Group = overlay.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;
            // Sem escapar dos CanvasGroups ancestrais: o alpha do
            // bootstrap (0 nos menus) tem de continuar escondendo o card.
            m_Group.ignoreParentGroups = false;
            // Defesa em profundidade contra vazar/bloquear toque: mesmo se
            // um default do HudTheme mudar, nenhum gráfico deste overlay
            // vira alvo de raycast. Array cacheado p/ reafirmar depois
            // sem alocar (RefreshVisibility); custo único, na construção.
            m_Graphics = overlay.GetComponentsInChildren<Graphic>(true);
            m_OverlayNodeCount = CountNodes(overlay);
            foreach (var graphic in m_Graphics)
                graphic.raycastTarget = false;

            if (m_DemoMode)
            {
                // Só captura (-hudDemo): overlay fixo com contagem de exemplo.
                m_CountdownText.text = "3";
                m_CountdownBlock.SetActive(true);
                m_TargetAlpha = 1f;
                m_Group.alpha = 1f;
                m_Overlay.SetActive(true);
                Debug.Log("[DeathHud] Modo demo (-hudDemo): overlay de morte " +
                          "fixo para captura.");
            }
        }

        private float m_NextPoll;

        private void OnEnable()
        {
            // OnEnable dispara no AddComponent, antes do Init: sem overlay
            // construído não há o que sincronizar.
            if (m_Group == null) return;
            if (m_DemoMode)
            {
                m_Group.alpha = 1f;
                m_Overlay.SetActive(true);
                return;
            }
            // Objeto trocou/sumiu enquanto desativado: flags do
            // anterior caem já, sem restaurar alpha de episódio
            // velho sobre o spawn novo até o primeiro poll.
            AdoptPlayerObject(HudLocalPlayer.Object);
            // Reativado morto (ex.: bootstrap religou o módulo): volta a
            // mostrar a partir do estado guardado, sem esperar novo tick;
            // o poll seguinte reconcilia com a vida real. Contagem que
            // envelheceu enquanto desativado já nasce expirada.
            if (m_CountdownActive &&
                Time.time - m_LastCountdownTickAt >
                    CountdownStaleSeconds)
                m_CountdownActive = false;
            // Restaura o ponto do fade de antes do OnDisable SÓ na
            // mesma morte (mesmo episódio ainda visível): se o jogador
            // renasceu e morreu de novo com o módulo desativado, o
            // alpha guardado é da morte anterior e religar com ele
            // seria card opaco instantâneo (flash) — nasce do zero e
            // o fade de entrada roda. Se o estado real for escondido,
            // o RefreshVisibility zera já.
            m_Group.alpha = m_Showing &&
                m_EpisodeBeforeDisable == m_ShowEpisode
                ? m_AlphaBeforeDisable
                : 0f;
            RefreshVisibility();
        }

        private void OnDisable()
        {
            // Desativar o componente não desativa o filho visual: sem isto
            // o card ficava desenhado (e o fade congelado) com o módulo
            // desligado. Esconde já; o OnEnable restaura se ainda morto.
            // O alpha vai para m_AlphaBeforeDisable e o grupo zera:
            // religar ainda morto volta no mesmo ponto do fade, sem
            // re-fade (flicker) a cada toggle do módulo, mas overlay
            // religado por fora com o módulo desligado não desenha nada.
            if (m_Group == null) return;
            m_AlphaBeforeDisable = m_Group.alpha;
            m_EpisodeBeforeDisable = m_ShowEpisode;
            m_Group.alpha = 0f;
            if (m_Overlay.activeSelf) m_Overlay.SetActive(false);
        }

        private void Update()
        {
            if (m_Group == null) return;
            // Passivo reafirmado por frame (inclusive demo): entre um
            // tick e outro passa 1 s, e um sistema externo que religue
            // raycast/blocksRaycasts nesse intervalo roubaria toque
            // até o próximo RefreshVisibility. Só comparações sobre o
            // array cacheado, escrita só em divergência, sem alocação.
            ReaffirmPassive();
            if (m_DemoMode) return;

            if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollInterval;
                // Estado antes do asset: a busca do asset usa
                // m_Eliminated já reconciliado neste poll.
                PollLocalPlayerState();
                PollRespawnEventAsset();
            }

            // Contagem órfã (limpeza perdida): expira sozinha, no relógio
            // escalado do tick (pausa não expira contagem viva). Não mexe
            // no respawn — só para de exibir número velho; se o jogador
            // segue eliminado, o título continua.
            if (m_CountdownActive &&
                Time.time - m_LastCountdownTickAt >
                    CountdownStaleSeconds)
            {
                m_CountdownActive = false;
                RefreshVisibility();
            }

            if (m_TargetAlpha <= 0f)
            {
                // Escondido é imediato, sem fade de saída — inclusive se
                // algo externo religou alpha/objeto por fora do
                // RefreshVisibility: nada de dim desvanecendo sobre o
                // gameplay vivo. Assentado, não escreve nada.
                if (m_Group.alpha != 0f) m_Group.alpha = 0f;
                if (m_Overlay.activeSelf) m_Overlay.SetActive(false);
                return;
            }

            // Visível: objeto ativo (restaura se algo externo o desligou
            // morto) e fade só de entrada, em tempo não escalado (pausa
            // não congela o card semi-transparente). Opaco e ativo:
            // assentado, nada a fazer até o próximo poll/tick — não suja
            // Canvas nem SetActive, sem alocação por frame.
            if (!m_Overlay.activeSelf)
                m_Overlay.SetActive(true);
            if (Mathf.Approximately(m_Group.alpha, m_TargetAlpha))
                return;
            m_Group.alpha = Mathf.MoveTowards(m_Group.alpha,
                m_TargetAlpha, FadeSpeed * Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            // ReferenceEquals, não ==: asset/componente destruído
            // (fake-null) ainda tem a lista/evento no lado gerenciado;
            // desassinar evita handler órfão se o objeto for reusado.
            if (!ReferenceEquals(m_RespawnEvent, null) &&
                m_RespawnHandler != null)
                m_RespawnEvent.UnregisterListener(m_RespawnHandler);
            if (!ReferenceEquals(m_LocalState, null) &&
                m_LifeStateHandler != null)
                m_LocalState.OnLifeStateChanged -= m_LifeStateHandler;
        }

        // ---- Fonte 1: evento de contagem do template --------------------

        private float m_NextAssetSearch;
        private float m_AssetSearchInterval = PollInterval;
        private int m_AssetSearchFailures;

        private void PollRespawnEventAsset()
        {
            if (m_RespawnEvent != null) return;
            // Sem jogador local (menu/despawn) o asset nem está carregado
            // — ele só entra com a cena de gameplay que o referencia via
            // GameManager/CoreHUD — e FindObjectsOfTypeAll aloca um array
            // por chamada: buscar no menu era alocação estacionária de
            // 1 array/s para sempre. Não busca, e zera o backoff/orçamento
            // para a primeira busca ao entrar em partida ser imediata
            // (próximo poll), antes de qualquer morte. Object (não State):
            // prefab variante sem CorePlayerState ainda descobre o asset
            // e a contagem sozinha mostra o card.
            if (HudLocalPlayer.Object == null)
            {
                m_AssetSearchFailures = 0;
                m_AssetSearchInterval = PollInterval;
                m_NextAssetSearch = 0f;
                return;
            }
            // Asset ausente da cena (variante sem GameManager/CoreHUD
            // referenciando): depois de AssetSearchAliveFailures buscas
            // vivo, só busca eliminado — vivo em regime, zero alocação;
            // morto, retoma e o tick repetido a cada segundo ainda
            // entrega a contagem se o asset carregar tarde (aditivo).
            if (!m_Eliminated &&
                m_AssetSearchFailures >= AssetSearchAliveFailures)
                return;
            if (Time.unscaledTime < m_NextAssetSearch) return;
            // Busca com backoff (0,25s → 1s): a fonte 2 mostra o título
            // na morte e o tick da contagem se repete a cada segundo, sem
            // pressa. FindObjectsOfTypeAll enxerga assets carregados mesmo
            // sem estarem na cena.
            m_NextAssetSearch = Time.unscaledTime + m_AssetSearchInterval;
            m_AssetSearchInterval = Mathf.Min(m_AssetSearchInterval * 2f,
                AssetSearchMaxInterval);
            var found = Resources.FindObjectsOfTypeAll<RespawnStatusEvent>();
            if (found == null || found.Length == 0)
            {
                m_AssetSearchFailures++;
                return;
            }
            m_AssetSearchFailures = 0;
            m_RespawnEvent = found[0];
            m_RespawnEvent.RegisterListener(m_RespawnHandler);
        }

        private void HandleRespawnStatus(RespawnStatusPayload payload)
        {
            // O GameManager só levanta para o jogador local, mas filtra pelo
            // id mesmo assim (mesma guarda que o CoreHUD fazia).
            var nm = NetworkManager.Singleton;
            if (nm != null && payload.playerId != nm.LocalClientId) return;

            if (string.IsNullOrEmpty(payload.message) &&
                string.IsNullOrEmpty(payload.subtext))
            {
                // Limpeza do template: contagem acabou (respawn/fim de
                // sessão). Aceita mesmo sem sessão (nm null no
                // shutdown): limpar nunca mostra nada.
                m_CountdownActive = false;
                m_TickWhileAlive = false;
                RefreshVisibility();
                return;
            }

            // Tick de contagem sem sessão ou sem jogador local é órfão
            // (corrotina do GameManager sobrevivendo à
            // desconexão/despawn): a contagem legítima nasce do
            // PlayerObject local e só ticka com ele spawnado. Sem esta
            // guarda o tick ressuscitava o card no menu a cada segundo
            // (poll limpava as flags, o tick seguinte religava), pois
            // sem state legível o KnownAlive não barra.
            var playerObject = HudLocalPlayer.Object;
            if (nm == null || playerObject == null) return;
            // Tick já é do jogador atual: se o objeto trocou desde as
            // flags guardadas, elas eram do anterior e caem antes de
            // este tick ser aplicado (sem esperar o poll).
            AdoptPlayerObject(playerObject);

            m_CountdownActive = true;
            m_TickWhileAlive = KnownAlive;
            m_LastTickFrame = Time.frameCount;
            m_LastCountdownTickAt = Time.time;
            m_LastCountdownTickUnscaledAt = Time.unscaledTime;
            if (payload.showSubtext && !string.IsNullOrEmpty(payload.subtext))
            {
                // Só escreve em mudança: reatribuir o mesmo texto suja o
                // Canvas à toa.
                if (m_CountdownText.text != payload.subtext)
                    m_CountdownText.text = payload.subtext;
                if (!m_CountdownBlock.activeSelf)
                    m_CountdownBlock.SetActive(true);
            }
            else if (m_CountdownBlock.activeSelf)
            {
                m_CountdownBlock.SetActive(false);
            }
            RefreshVisibility();
        }

        // ---- Fonte 2: estado de vida do jogador local -------------------

        // Vincula as flags ao objeto atual. Primeira adoção (de null)
        // não limpa nada: tick que chegou antes do primeiro poll já
        // adotou o objeto dele, e intervalo de menu não observado
        // mantém o objeto velho guardado — é a troca objeto->objeto
        // (ou objeto->null) que descarta eliminação/contagem do
        // anterior, com RefreshVisibility imediato (card velho não
        // espera o próximo tick para sumir do spawn novo).
        private void AdoptPlayerObject(GameObject playerObject)
        {
            if (ReferenceEquals(playerObject, m_PlayerObject)) return;
            bool hadObject = !ReferenceEquals(m_PlayerObject, null);
            m_PlayerObject = playerObject;
            m_StateMissingSince = float.NegativeInfinity;
            if (!hadObject) return;
            m_Eliminated = false;
            m_CountdownActive = false;
            m_TickWhileAlive = false;
            RefreshVisibility();
        }

        private void PollLocalPlayerState()
        {
            var playerObject = HudLocalPlayer.Object;
            AdoptPlayerObject(playerObject);
            var state = HudLocalPlayer.State;
            if (state == null)
            {
                // Tratado antes da comparação de identidade de
                // propósito: se o CorePlayerState guardado foi
                // DESTRUÍDO, ele compara == null no Unity e um
                // "state != m_LocalState" daria falso (null != null),
                // deixando m_Eliminated preso e o card desenhado sem
                // jogador. ReferenceEquals enxerga a referência velha e
                // permite o -= no objeto gerenciado já destruído.
                if (!ReferenceEquals(m_LocalState, null))
                {
                    m_LocalState.OnLifeStateChanged -= m_LifeStateHandler;
                    m_LocalState = null;
                }
                if (playerObject == null)
                {
                    // Sem jogador local (menu/despawn): nada de
                    // overlay (o AdoptPlayerObject já limpou na troca;
                    // isto cobre flags ligadas depois dela).
                    m_StateMissingSince = float.NegativeInfinity;
                    if (m_Eliminated || m_CountdownActive)
                    {
                        m_Eliminated = false;
                        m_CountdownActive = false;
                        RefreshVisibility();
                    }
                    return;
                }
                // Objeto presente, state ausente (variante sem o
                // componente ou troca transitória): NÃO apagar a
                // contagem — era o piscar de 1×/s (tick mostrava,
                // poll escondia) e o some/reaparece com re-fade no
                // meio da morte. Tick/limpeza/expiração governam a
                // contagem; o título por eliminação só sobrevive à
                // graça, para componente que nunca volta não prender
                // o card (com contagem ativa, ela mantém o card e o
                // fim dela esconde mesmo sem state).
                if (float.IsNegativeInfinity(m_StateMissingSince))
                {
                    m_StateMissingSince = Time.unscaledTime;
                }
                else if (m_Eliminated &&
                    Time.unscaledTime - m_StateMissingSince >
                        StateMissingGraceSeconds)
                {
                    m_Eliminated = false;
                    RefreshVisibility();
                }
                return;
            }
            m_StateMissingSince = float.NegativeInfinity;
            if (state != m_LocalState)
            {
                bool hadPrevious = !ReferenceEquals(m_LocalState, null);
                if (hadPrevious)
                    m_LocalState.OnLifeStateChanged -= m_LifeStateHandler;
                m_LocalState = state;
                m_LocalState.OnLifeStateChanged += m_LifeStateHandler;
                if (hadPrevious)
                {
                    // Troca direta de jogador/componente sem passar por
                    // null (reconexão, objeto poolado, componente
                    // substituído): a contagem do anterior não atravessa
                    // — número velho no card do novo jogador até o tick
                    // dele (ou para sempre, sem autoRespawn). Aplica o
                    // estado novo forçado: eliminado->eliminado não é
                    // transição p/ o ApplyLifeState comum e manteria as
                    // flags velhas; o alpha em curso é preservado pelo
                    // RefreshVisibility (mesmo episódio, sem re-fade).
                    m_CountdownActive = false;
                    m_TickWhileAlive = false;
                    ApplyLifeState(m_LocalState.LifeState, force: true);
                    return;
                }
            }
            ApplyLifeState(m_LocalState.LifeState);
        }

        private void HandleLifeStateChanged(PlayerLifeState newState)
        {
            // Só o state do jogador local ATUAL manda: evento tardio do
            // componente anterior (troca ainda não vista pelo poll) não
            // mostra/esconde o card do jogador novo. O poll reconcilia
            // a troca em até PollInterval.
            if (HudLocalPlayer.State != m_LocalState) return;
            ApplyLifeState(newState);
        }

        private void ApplyLifeState(PlayerLifeState state,
            bool force = false)
        {
            bool eliminated = state == PlayerLifeState.Eliminated;
            // Vivo com contagem guardada NÃO é no-op mesmo sem
            // transição de m_Eliminated: state que só aparece depois
            // do tick (aquisição tardia/retry) encontra
            // m_Eliminated=false e o early-return antigo deixava o
            // card desenhado sobre o gameplay vivo até o próximo
            // tick (ou a expiração). Cair no corpo limpa a contagem
            // e o RefreshVisibility esconde já. Tick legítimo de
            // antes do flip para Eliminated perde só o número até o
            // tick seguinte — título na eliminação, sem número velho.
            if (!force && eliminated == m_Eliminated &&
                (eliminated || !m_CountdownActive))
                return;
            m_Eliminated = eliminated;
            if (eliminated && m_CountdownActive &&
                (Time.unscaledTime - m_LastCountdownTickUnscaledAt >
                    PreEliminationTickWindowSeconds ||
                 (m_TickWhileAlive &&
                  Time.frameCount - m_LastTickFrame > 1)))
            {
                // Tick guardado de antes desta morte: descartar, senão o
                // card nasce com o número velho até o primeiro tick
                // novo (ou preso, sem autoRespawn). Tick legítimo chega
                // no mesmo frame da eliminação ou até um poll antes de
                // ela ser OBSERVADA — nesse caso o LifeState já é
                // Eliminated quando o tick chega (KnownAlive falso).
                // Tick recebido com o jogador conhecido VIVO só é
                // legítimo no mesmo frame (handler do GameManager antes
                // do CorePlayerManager no mesmo dispatch); um frame
                // depois já é resto da morte anterior, mesmo dentro da
                // janela de ordenação.
                m_CountdownActive = false;
                m_TickWhileAlive = false;
            }
            if (!eliminated)
            {
                // Respawnou (ou spawn inicial): some já, mesmo que o payload
                // de limpeza do evento ainda não tenha chegado.
                m_CountdownActive = false;
                m_TickWhileAlive = false;
            }
            RefreshVisibility();
        }

        // Jogador local conhecido VIVO: LifeState legível e não eliminado.
        // Sem state legível (componente ausente/não resolvido ainda) é
        // "desconhecido", não vivo — a contagem sozinha ainda pode mostrar
        // o card nesse caso (fallback de prefab variante).
        private bool KnownAlive =>
            m_LocalState != null &&
            m_LocalState.LifeState != PlayerLifeState.Eliminated;

        // Contagem recursiva de nós sem alocação (hierarquia do
        // overlay tem ~10 nós): só para detectar filho
        // adicionado/removido por fora entre varreduras.
        private static int CountNodes(Transform root)
        {
            int count = 1;
            for (int i = 0; i < root.childCount; i++)
                count += CountNodes(root.GetChild(i));
            return count;
        }

        // Passivo sempre: mesmo se outro sistema religar o grupo ou um
        // gráfico, este overlay nunca bloqueia nem recebe toque, nem
        // escapa do alpha ancestral (menu). Reafirmado por frame
        // (Update) e a cada mudança de visibilidade; só escreve em
        // divergência para não sujar o Canvas à toa e iterar o array
        // cacheado não aloca.
        private void ReaffirmPassive()
        {
            if (m_Group.blocksRaycasts) m_Group.blocksRaycasts = false;
            if (m_Group.interactable) m_Group.interactable = false;
            if (m_Group.ignoreParentGroups)
                m_Group.ignoreParentGroups = false;
            // Filho novo sob o overlay (gráfico fora do cache da
            // construção) não pode nascer roubando toque: conta de
            // nós mudou, re-varre e o laço abaixo desliga o raycast
            // de todos, inclusive o novo. Aloca só na mudança.
            if (m_Overlay != null)
            {
                int nodes = CountNodes(m_Overlay.transform);
                if (nodes != m_OverlayNodeCount)
                {
                    m_OverlayNodeCount = nodes;
                    m_Graphics = m_Overlay
                        .GetComponentsInChildren<Graphic>(true);
                }
            }
            for (int i = 0; m_Graphics != null && i < m_Graphics.Length;
                 i++)
                // != null: gráfico filho destruído por fora (fake-null)
                // não lança MissingReferenceException a cada frame.
                if (m_Graphics[i] != null && m_Graphics[i].raycastTarget)
                    m_Graphics[i].raycastTarget = false;
        }

        private void RefreshVisibility()
        {
            // Demo (-hudDemo) é fixo para captura: nenhuma fonte real
            // esconde nem mexe no overlay.
            if (m_DemoMode || m_Group == null) return;

            ReaffirmPassive();

            // Conhecido vivo nunca desenha, mesmo com flag velha: tick
            // atrasado/duplicado da contagem depois do respawn fica
            // guardado (e expira) sem ressuscitar o card; o primeiro tick
            // que chega um instante antes do LifeState virar Eliminated
            // aparece assim que a eliminação é aplicada.
            bool show = (m_Eliminated || m_CountdownActive) && !KnownAlive;
            bool wasShowing = m_Showing;
            if (show && !wasShowing) m_ShowEpisode++;
            m_Showing = show;
            // Sem contagem ativa o card encolhe para só o título (morte sem
            // autoRespawn não mostra "Renascendo em" pendurado).
            if (!m_CountdownActive && m_CountdownBlock.activeSelf)
                m_CountdownBlock.SetActive(false);
            m_TargetAlpha = show ? 1f : 0f;

            if (!isActiveAndEnabled)
            {
                // Módulo desativado (ou container inativo): os eventos
                // continuam chegando e o estado/episódio acima já foi
                // registrado, mas o visual NÃO religa por evento — só o
                // OnEnable mostra, com o alpha certo do episódio.
                if (m_Group.alpha != 0f) m_Group.alpha = 0f;
                if (m_Overlay.activeSelf) m_Overlay.SetActive(false);
                return;
            }

            if (show)
            {
                // Borda de exibição nasce transparente: alpha residual
                // (mexido por fora enquanto escondido) não vira card
                // opaco instantâneo; o fade de entrada é do Update.
                // Religar na mesma morte não é borda (m_Showing já era
                // true) e preserva o alpha restaurado no OnEnable.
                if (!wasShowing && m_Group.alpha != 0f)
                    m_Group.alpha = 0f;
                if (!m_Overlay.activeSelf)
                    m_Overlay.SetActive(true);
            }
            else
            {
                // Saída imediata, sem fade: respawn/limpeza/perda do
                // jogador some no mesmo frame, sem dim residual sobre o
                // gameplay vivo. O fade é só de entrada (Update).
                if (m_Group.alpha != 0f) m_Group.alpha = 0f;
                if (m_Overlay.activeSelf) m_Overlay.SetActive(false);
            }
        }

        private static bool HasDemoArgument()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == DemoArgument) return true;
            return false;
        }
    }
}
