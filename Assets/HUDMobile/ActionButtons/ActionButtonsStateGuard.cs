using System;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Crosshair;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>
    /// Frente 5 (fase 2) — guarda de estado dos botões de ação.
    ///
    /// Problema auditado: o reset do HudInputBridge no template só acontece no
    /// OnNetworkDespawn do CoreInputHandler. Morrer NÃO despawna o jogador
    /// (CorePlayerManager só desativa input/movimento/câmera e o
    /// CharacterController), e o HUD continua visível/interativo enquanto o
    /// objeto do jogador local existe (HudBootstrap só olha existência).
    /// Resultado da fase 1: agachar persistia morte → respawn (renascia
    /// agachado, cápsula/câmera/velocidade baixas), dava para alternar
    /// agachar e disparar o evento de pular já eliminado, e um dedo segurando
    /// correr/atirar através da morte retomava a ação no respawn sem novo
    /// toque. O agachar também sobrevivia à troca de cena (o ForceRelease
    /// dos botões só solta os holds, de propósito).
    ///
    /// Regra aqui, sem tocar template/esqueleto/animações/arma — sempre
    /// pelo ponto único da ponte (nada de zerar latch à mão: o subconjunto
    /// manual anterior esquecia Move preso andando sozinho no respawn,
    /// delta de look acumulado girando a câmera no 1º frame vivo, posse
    /// do giro vazada bloqueando a outra fonte e o flag de exausto):
    /// - Sem jogador local ou jogador local eliminado/sem vida:
    ///   HudInputBridge.ResetAllInput() todo frame (não só na transição —
    ///   assim nem alternar agachar morto funciona): tiro, mira
    ///   (espelho), corrida (+exausto/âncora), Move, delta/posse do giro
    ///   e agachar desligados. Zerar SprintHeld/FireHeld faz o watchdog
    ///   de cada ActionButton limpar os pointerIds rastreados: dedo que
    ///   continua abaixado não reativa nada, é preciso levantar e tocar
    ///   de novo, igual aos demais resets.
    /// - Troca de cena (load/unload): ResetAllInput(), idempotente com o
    ///   ForceRelease dos botões.
    /// - Menu/pause aberto (GameManager.IsGameplayInputAllowed falso): o
    ///   template suprime o input mesclado, mas os latches SprintHeld/
    ///   FireHeld, a mira, o Move e o giro sobreviviam — ao voltar, o
    ///   personagem saía correndo/andando sozinho, retomava atirando ou
    ///   voltava mirando (zoom preso) sem novo toque. Aqui
    ///   HudInputBridge.ResetActionInput() todo frame com o menu aberto,
    ///   mesma semântica de abrir mochila/personalização e de pausar o
    ///   app. Agachar é PRESERVADO (postura, não ação em curso — é a
    ///   única diferença p/ o ResetAllInput): volta do menu agachado se
    ///   entrou agachado; só não dá para alternar atrás do menu (guarda
    ///   de toque no ActionButton).
    /// - Mira zera SEMPRE via HudAimState.Reset() junto do reset da
    ///   ponte (a ponte só tem o espelho AimingHeld — a assembly dela
    ///   não enxerga HudAimState): é o único caminho que zera a fonte E
    ///   dispara AimingChanged p/ o integrador sair do ADS — só o
    ///   espelho zerado com HudAimState.Aiming ainda true divergiria
    ///   (zoom preso e correr liberado mirando). Ordem em sanduíche,
    ///   igual à mochila (BackpackModule.CancelGameplayInput): reset da
    ///   ponte, HudAimState.Reset(), reset da ponte de novo — assinante
    ///   de AimingChanged já vê os latches limpos e qualquer latch que
    ///   ele religue de forma síncrona morre no segundo reset (o guarda
    ///   tem a última palavra, inclusive na troca de cena, que é
    ///   evento único sem próximo frame p/ corrigir). O segundo reset
    ///   vai em finally e uma eventual exceção do Reset é registrada,
    ///   não propagada (mesmo padrão do HudBootstrap): propagar no
    ///   sceneLoaded abortaria os handlers seguintes dos produtores
    ///   (ForceRelease) e vazaria pointerId. Ambos os resets são
    ///   idempotentes (sem evento se a mira já estava desligada), então
    ///   chamar todo frame morto/com menu aberto é barato e não pisca
    ///   nada. Isto é defesa em profundidade coerente com o watchdog do
    ///   AimButton (mesmo predicado morte/menu): o guarda não depende de
    ///   o botão de mira existir/estar habilitado. Mochila/
    ///   personalização/slot sem arma seguem só no AimButton — fora do
    ///   escopo deste guarda.
    /// - Nada aqui religa sozinho: os resets da ponte só desligam (e
    ///   desligar nunca religa nada nela: sair da mira/soltar o tiro/
    ///   levantar não volta o correr) e não tocam SelectedSlot. Renascer
    ///   ou fechar o menu exige toque novo em correr/atirar/mirar e no
    ///   joystick. Punho (slot 4) e armado (slot 3) são o mesmo
    ///   FireHeld p/ a ponte: o reset apaga os dois igual, sem soco nem
    ///   tiro fantasma no respawn/fechar menu, e quem sincroniza
    ///   armado/punho com o card/template continua sendo
    ///   DeathHud/WeaponHud — este guarda não força slot nenhum (slot
    ///   de item 0..2 idem, intocado).
    /// - BORDA de retorno (morto/ausente ou menu → vivo jogando): um
    ///   reset final no primeiro frame operável, do mesmo tipo do
    ///   bloqueio (morte = total, só menu = ação, preservando o
    ///   agachar). O nível sozinho tinha um vão: escritor em fase de
    ///   evento DEPOIS do último Update bloqueado e ANTES do retorno
    ///   religava latch que ninguém zerava — o caso real é o
    ///   UnarmedPunchGate, cujo PointerUp re-liga FireHeld=true dentro
    ///   da janela do soco mesmo morto/com menu aberto. E a borda no
    ///   Update sozinha também não bastava: fechar o menu (clique) ou
    ///   renascer (callback de rede) em fase de evento, DEPOIS do
    ///   Update deste guarda e ANTES do Update do CoreInputHandler
    ///   (ordem 0, indefinida vs. EventSystem), fazia o handler
    ///   amostrar o latch religado no MESMO frame — soco/tiro
    ///   fantasma sem toque novo, antes de qualquer borda. Por isso
    ///   três redes a mais, todas neste arquivo:
    ///   (a) transição SÍNCRONA: MenuStateChanged e
    ///   OnLifeStateChanged do jogador local resetam no ato da troca
    ///   (entrar no menu/morrer e também voltar a Playing/renascer),
    ///   antes de qualquer amostragem posterior do handler;
    ///   (b) QUARENTENA do frame de retorno: o tipo do bloqueio fica
    ///   armado até o LateUpdate do frame operável e PointerUp/
    ///   EndDrag que borbulham dos botões até este container resetam
    ///   de novo DEPOIS do UnarmedPunchGate (alvo do evento) — o
    ///   re-ligar do gate no mesmo lote que fechou o menu/renasceu
    ///   morre no mesmo despacho, sem esperar frame nenhum. Idem
    ///   soltar o dedo já morto/com menu aberto: o borbulhar zera o
    ///   latch do punho e o hold armado no ato. Preço: PointerUp de
    ///   toque fresco começado e solto no frame exato do retorno
    ///   também reseta (o soco desse toque já disparou na borda de
    ///   subida; só a trava de cooldown dele é cortada) — no máximo
    ///   um toque fresco no MESMO frame do retorno, mesma semântica
    ///   da borda de respawn do DeathHudStateGuard. Toque fresco
    ///   segurado através do frame de retorno NÃO é cortado: a
    ///   quarentena desarma no LateUpdate sem resetar;
    ///   (c) nível também no LateUpdate enquanto bloqueado: latch
    ///   religado na fase de eventos/Update do frame bloqueado
    ///   morre antes do frame seguinte, mesmo se o retorno cair
    ///   antes do próximo Update deste guarda por caminho sem
    ///   evento (vida restaurada, spawn aparecendo, GameManager
    ///   sumindo). Retorno sem evento detectado só no LateUpdate
    ///   reseta ali (handler já amostrou aquele frame bloqueado —
    ///   menu suprime a mescla e morto tem o handler desabilitado —
    ///   e nada atravessa p/ o frame seguinte).
    /// - Habilitar já bloqueado reseta no ato (não só amostra) e
    ///   reabilitar operável com bloqueio pendente faz a borda no
    ///   OnEnable; desabilitar bloqueado reseta antes de sair e
    ///   mantém a borda armada p/ a reabilitação. Habilitar/
    ///   desabilitar operável sem bloqueio pendente não escreve
    ///   nada (rebuild/personalização não corta tiro/corrida).
    /// - A pendência de retorno (tipo do bloqueio + quarentena) é
    ///   ESTÁTICA, não da instância: destruir o container bloqueado
    ///   ou em quarentena (rebuild do HUD) e recriá-lo já operável
    ///   (renasceu/fechou o menu entre o destroy e o rebuild) não
    ///   pode perder a borda — uma pendência por instância nasceria
    ///   zerada na nova e o latch religado nesse vão (soco
    ///   do gate/armado segurado) atravessaria sem reset nenhum.
    ///   Com o estado estático, o OnEnable da instância nova faz a
    ///   borda pendente; sem sucessor, a pendência só faz o próximo
    ///   OnEnable operável resetar uma vez (fail-closed, igual à
    ///   ponte, cujo estado também é estático e sobrevive junto).
    ///   Duas instâncias vivas ao mesmo tempo compartilham a mesma
    ///   pendência de propósito: os resets são idempotentes e o
    ///   desarme no LateUpdate vale p/ as duas no mesmo frame.
    /// - Fail-closed em exceção: predicado de bloqueio que lança
    ///   (Resolve/vida/GameManager) lê como morto/ausente (tipo 2,
    ///   reset total em nível + borda armada) em vez de abortar o
    ///   Update/OnEnable/despacho e deixar o latch p/ o handler
    ///   amostrar; e ResetBridgeAndAim nunca propaga (nem o reset
    ///   da ponte), p/ não abortar sceneLoaded/MenuStateChanged/
    ///   OnLifeStateChanged/EventSystem nem pular o segundo reset
    ///   do sanduíche. Logs de episódio único, sem spam em nível.
    /// - Ordem -1000: depois do UnarmedPunchGate (-10000, que solta o
    ///   hold artificial na troca de slot) e antes dos consumidores de
    ///   ordem padrão (CoreInputHandler amostra a ponte, watchdog do
    ///   ActionButton esquece pointerId) — nenhum frame de latch
    ///   velho é amostrado na transição, sem depender da ordem
    ///   indefinida entre Updates de ordem 0.
    /// - Vivo, em cena e fora do menu (passada a borda): não escreve
    ///   nada; quem manda é o toque.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class ActionButtonsStateGuard : MonoBehaviour,
        IPointerUpHandler, IEndDragHandler
    {
        // Bloqueio vigente ou pendente de retorno: 0 = operável sem
        // quarentena, 1 = só menu (volta com ResetActionInput),
        // 2 = morto/ausente ou troca de cena (volta com
        // ResetAllInput). Morte domina: morto → menu aberto →
        // jogando continua 2 até operar, p/ a borda levantar também,
        // nunca rebaixar p/ 1 no caminho. ESTÁTICO de propósito
        // (ver cabeçalho): destroy/rebuild do container não pode
        // perder a borda pendente — a instância nova a cumpre no
        // OnEnable. Sem OnDestroy limpando: limpar na destruição
        // reabriria exatamente esse vão.
        private static int s_LastBlockKind;

        // Frame de retorno em quarentena (ver cabeçalho): o reset da
        // borda/transição já rodou, mas s_LastBlockKind fica armado
        // até o LateUpdate p/ o PointerUp/EndDrag borbulhado matar
        // re-ligar do gate do soco no mesmo lote de eventos. Sem
        // reset no desarme — toque fresco segurado sobrevive.
        // Estático pelo mesmo motivo do tipo acima.
        private static bool s_ReturnQuarantine;

        // Logs de episódio único dos fail-closed (predicado/reset
        // que lança): nível roda todo frame, logar sempre viraria
        // spam; o flag limpa no primeiro sucesso seguinte.
        private static bool s_BlockKindErrorLogged;
        private static bool s_ResetErrorLogged;

        // Fontes das transições síncronas, reconciliadas por
        // identidade (instância pode nascer/trocar com a cena/sessão;
        // o poll em nível continua valendo se a assinatura falhar).
        private GameManager m_SubscribedGameManager;
        private CorePlayerState m_SubscribedState;
        private bool m_SubscriptionErrorLogged;

        /// <summary>
        /// True se não há jogador local ou ele está eliminado/sem vida.
        /// Vida usa GetHealth com max &gt; 0 para não tratar "stats ainda não
        /// inicializados no spawn" (0/0) como morte. Sem CorePlayerState e
        /// sem vida legível, falha aberta (considera vivo) para nunca travar
        /// os botões num prefab variante.
        /// </summary>
        public static bool LocalPlayerDeadOrAbsent
        {
            get
            {
                if (!HudLocalPlayer.Exists)
                    return true;
                var state = HudLocalPlayer.State;
                if (state != null && !state.IsActive)
                    return true;
                HudLocalPlayer.GetHealth(out float current, out float max);
                return max > 0f && current <= 0f;
            }
        }

        // Tipo do bloqueio AGORA: 0 operável, 1 só menu, 2
        // morto/ausente (morte domina o menu). Fail-closed: se o
        // predicado lançar, lê como 2 (reset total em nível +
        // borda armada) em vez de propagar e abortar o Update/
        // OnEnable/OnDisable/despacho deixando latch de punho/
        // armado p/ o handler amostrar neste frame. Quando o
        // predicado voltar a responder operável, a borda pendente
        // (2) ainda reseta uma vez antes de liberar — nenhum
        // latch atravessa o episódio de exceção. O predicado
        // público LocalPlayerDeadOrAbsent NÃO muda (outros
        // consumidores têm a semântica fail-open documentada lá);
        // o fail-closed é só deste guarda.
        private static int CurrentBlockKind()
        {
            try
            {
                int kind = LocalPlayerDeadOrAbsent ? 2
                    : !GameManager.IsGameplayInputAllowed ? 1 : 0;
                s_BlockKindErrorLogged = false;
                return kind;
            }
            catch (Exception e)
            {
                if (!s_BlockKindErrorLogged)
                {
                    s_BlockKindErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Predicado de bloqueio do guarda lançou; tratando como morto/ausente: {e}");
                }
                return 2;
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            EnsureTransitionSubscriptions();
            int current = CurrentBlockKind();
            if (current != 0)
            {
                // Habilitar bloqueado reseta no ato: latch religado
                // enquanto o guarda estava fora (gate do soco no
                // PointerUp, dedo segurado armado) não espera o
                // próximo Update — habilitar pode cair em fase de
                // evento, depois do Update deste frame e antes da
                // amostragem do handler.
                if (current > s_LastBlockKind) s_LastBlockKind = current; // morte (2) nunca rebaixa p/ menu (1)
                s_ReturnQuarantine = false;
                ResetBridgeAndAim(all: current == 2);
            }
            else if (s_LastBlockKind != 0)
            {
                // Reabilitar operável com bloqueio pendente de antes
                // do desligamento: borda já aqui, com quarentena
                // p/ o lote de eventos deste frame.
                ResetBridgeAndAim(all: s_LastBlockKind == 2);
                s_ReturnQuarantine = true;
            }
            // Habilitar operável sem pendência não escreve nada:
            // rebuild/personalização não come toque legítimo em
            // curso (quem zerou latch velho foi o nível do
            // HudBootstrap/sceneLoaded enquanto o guarda estava
            // fora).
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            UnsubscribeTransitions();
            int current = CurrentBlockKind();
            if (current != 0)
            {
                // Sair bloqueado reseta antes e mantém a borda
                // armada: sem o guarda, o nível para aqui — o que
                // religar depois (PointerUp do gate) morre na
                // borda da reabilitação/retorno, e o latch de agora
                // não atravessa o desligamento. Operável sem
                // pendência segue sem reset de propósito: desligar
                // o container em jogo (personalização/rebuild) não
                // pode cancelar correr/tiro/agachar do jogador vivo.
                // Se o desligamento é o unload da cena, o
                // sceneLoaded da próxima também zera.
                if (current > s_LastBlockKind) s_LastBlockKind = current; // morte (2) nunca rebaixa p/ menu (1)
                s_ReturnQuarantine = false;
                ResetBridgeAndAim(all: current == 2);
            }
        }

        private void OnSceneChanged(Scene scene, LoadSceneMode mode) =>
            ResetForSceneChange();

        private void OnSceneUnloaded(Scene scene) => ResetForSceneChange();

        private void ResetForSceneChange()
        {
            // Arma a borda ANTES do reset: latch escrito entre este
            // evento e o primeiro Update (produtor soltando gesto,
            // gate do soco) morre no reset do primeiro frame operável.
            s_LastBlockKind = 2;
            s_ReturnQuarantine = false;
            ResetActionState();
        }

        // ---- Transições síncronas (ver cabeçalho) ----
        // Assinatura é rede de latência zero; o nível Update/
        // LateUpdate continua sendo a fonte que não depende dela.
        // Reconcilia por identidade todo Update: GameManager e
        // CorePlayerState nascem/trocam com cena/sessão/spawn.
        // ReferenceEquals de propósito: destruído compara == null no
        // Unity, mas o -= no objeto gerenciado continua válido.
        private void EnsureTransitionSubscriptions()
        {
            try
            {
                GameManager manager = GameManager.Instance;
                if (!ReferenceEquals(m_SubscribedGameManager, manager))
                {
                    if (!ReferenceEquals(m_SubscribedGameManager, null))
                        m_SubscribedGameManager.MenuStateChanged
                            -= OnMenuStateChanged;
                    m_SubscribedGameManager = manager;
                    if (!ReferenceEquals(manager, null))
                        manager.MenuStateChanged += OnMenuStateChanged;
                }
                CorePlayerState state = HudLocalPlayer.State;
                if (!ReferenceEquals(m_SubscribedState, state))
                {
                    if (!ReferenceEquals(m_SubscribedState, null))
                        m_SubscribedState.OnLifeStateChanged
                            -= OnLifeStateChanged;
                    m_SubscribedState = state;
                    if (!ReferenceEquals(state, null))
                        state.OnLifeStateChanged += OnLifeStateChanged;
                }
                m_SubscriptionErrorLogged = false;
            }
            catch (Exception e)
            {
                // Assinar nunca pode abortar o Update/OnEnable: o
                // nível cobre o frame e a reconciliação tenta de
                // novo no próximo. Log uma vez por episódio — isto
                // roda todo Update.
                if (!m_SubscriptionErrorLogged)
                {
                    m_SubscriptionErrorLogged = true;
                    Debug.LogError(
                        $"[HudMobile] Assinatura de transição do guarda lançou: {e}");
                }
            }
        }

        private void UnsubscribeTransitions()
        {
            if (!ReferenceEquals(m_SubscribedGameManager, null))
                m_SubscribedGameManager.MenuStateChanged
                    -= OnMenuStateChanged;
            m_SubscribedGameManager = null;
            if (!ReferenceEquals(m_SubscribedState, null))
                m_SubscribedState.OnLifeStateChanged
                    -= OnLifeStateChanged;
            m_SubscribedState = null;
        }

        private void OnMenuStateChanged(GameManager.MenuStates state)
        {
            try
            {
                if (CurrentBlockKind() == 2)
                {
                    // Menu mexendo com jogador morto/ausente (ou
                    // predicado lançando — fail-closed, ver
                    // CurrentBlockKind): morte domina, reset total
                    // e borda continua total. Sem isto, exceção no
                    // predicado caía no catch abaixo sem reset
                    // nenhum e fechar o menu amostraria o latch
                    // religado já neste frame.
                    s_LastBlockKind = 2;
                    s_ReturnQuarantine = false;
                    ResetActionState();
                }
                else if (state != GameManager.MenuStates.Playing)
                {
                    // Abrir o menu corta tiro/soco/corrida/mira no
                    // ato, sem esperar o próximo Update amostrar
                    // atrás do menu (agachar preservado).
                    if (s_LastBlockKind == 0)
                        s_LastBlockKind = 1;
                    s_ReturnQuarantine = false;
                    CancelActionInputForMenu();
                }
                else
                {
                    // Fechar o menu: reset de retorno síncrono +
                    // quarentena até o LateUpdate (PointerUp do
                    // gate no mesmo lote morre no borbulhar).
                    if (s_LastBlockKind == 0)
                        s_LastBlockKind = 1;
                    ResetBridgeAndAim(all: s_LastBlockKind == 2);
                    s_ReturnQuarantine = true;
                }
            }
            catch (Exception e)
            {
                // Não propagar p/ dentro do SetMenuState: abortaria
                // os assinantes seguintes (input do template,
                // guarda do HudBootstrap). Armar a pendência total
                // (fail-closed) e resetar já aqui: se a troca era
                // fechar o menu, esperar o próximo Update deixaria
                // o handler amostar o latch religado neste frame;
                // nível/borda/LateUpdate repetem depois.
                Debug.LogError(
                    $"[HudMobile] Reset na troca de menu lançou: {e}");
                s_LastBlockKind = 2;
                s_ReturnQuarantine = true;
                ResetBridgeAndAim(all: true);
            }
        }

        private void OnLifeStateChanged(PlayerLifeState state)
        {
            try
            {
                if (state == PlayerLifeState.Eliminated
                    || !GameManager.IsGameplayInputAllowed)
                {
                    // Morrer corta tudo no ato; renascer atrás do
                    // menu idem, com a borda total armada p/ quando
                    // o menu fechar (morte domina o menu).
                    s_LastBlockKind = 2;
                    s_ReturnQuarantine = false;
                    ResetActionState();
                }
                else
                {
                    // Renascer jogando: reset total síncrono +
                    // quarentena — latch do punho/armado da vida
                    // anterior não é amostrado neste frame nem
                    // religado pelo PointerUp no mesmo lote.
                    s_LastBlockKind = 2;
                    ResetActionState();
                    s_ReturnQuarantine = true;
                }
            }
            catch (Exception e)
            {
                // Não propagar p/ dentro do dispatch do
                // NetworkVariable: abortaria os assinantes
                // seguintes do template. Armar a pendência total
                // (fail-closed) p/ nível/borda/LateUpdate repetir
                // o reset; e tentar o reset total já aqui, pois
                // renascer amostaria o latch ainda neste frame.
                Debug.LogError(
                    $"[HudMobile] Reset na troca de vida lançou: {e}");
                s_LastBlockKind = 2;
                s_ReturnQuarantine = true;
                ResetBridgeAndAim(all: true);
            }
        }

        // PointerUp/EndDrag borbulham dos botões até este container
        // DEPOIS dos handlers do alvo (ActionButton solta o hold,
        // UnarmedPunchGate re-liga FireHeld na janela do soco).
        // Bloqueado ou em quarentena de retorno, resetar aqui mata
        // esse re-ligar no mesmo despacho — punho e armado igual,
        // os dois são o mesmo FireHeld. Operável sem quarentena é
        // no-op: soltar legítimo não é tocado.
        public void OnPointerUp(PointerEventData eventData) =>
            ResetOnBubbledRelease(eventData);

        public void OnEndDrag(PointerEventData eventData) =>
            ResetOnBubbledRelease(eventData);

        private void ResetOnBubbledRelease(PointerEventData eventData)
        {
            // Só esquerdo/toque: é o único que liga hold/trava no
            // ActionButton/gate; direito/meio não reseta nada.
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            try
            {
                int current = CurrentBlockKind();
                int effective = s_LastBlockKind > current
                    ? s_LastBlockKind : current;
                if (effective == 0)
                    return;
                if (current != 0)
                {
                    if (current > s_LastBlockKind) s_LastBlockKind = current; // morte (2) nunca rebaixa p/ menu (1)
                    s_ReturnQuarantine = false;
                }
                ResetBridgeAndAim(all: effective == 2);
            }
            catch (Exception e)
            {
                // Não propagar p/ dentro do despacho do EventSystem
                // e falhar fechado: sem estado confiável, nenhum
                // latch de punho/armado sobrevive ao soltar. O
                // ResetBridgeAndAim em si nunca lança (ver lá), e a
                // pendência total fica armada p/ a borda/LateUpdate
                // repetir o reset mesmo se este falhar.
                Debug.LogError(
                    $"[HudMobile] Reset no soltar borbulhado lançou: {e}");
                s_LastBlockKind = 2;
                ResetBridgeAndAim(all: true);
            }
        }

        private void Update()
        {
            EnsureTransitionSubscriptions();
            int current = CurrentBlockKind();
            if (current != 0)
            {
                if (current > s_LastBlockKind) s_LastBlockKind = current; // morte (2) nunca rebaixa p/ menu (1)
                s_ReturnQuarantine = false;
                ResetBridgeAndAim(all: current == 2);
            }
            else if (s_LastBlockKind != 0 && !s_ReturnQuarantine)
            {
                // Borda de retorno (ver cabeçalho): apaga o que a
                // fase de eventos religou depois do último nível.
                // O tipo fica armado em quarentena até o LateUpdate
                // p/ o borbulhar do PointerUp/EndDrag deste frame.
                ResetBridgeAndAim(all: s_LastBlockKind == 2);
                s_ReturnQuarantine = true;
            }
        }

        private void LateUpdate()
        {
            int current = CurrentBlockKind();
            if (current != 0)
            {
                // Nível também aqui: latch religado na fase de
                // eventos/Update do frame bloqueado (PointerUp do
                // gate, dedo segurado) morre antes do frame
                // seguinte, mesmo se o retorno cair antes do
                // próximo Update deste guarda.
                if (current > s_LastBlockKind) s_LastBlockKind = current; // morte (2) nunca rebaixa p/ menu (1)
                s_ReturnQuarantine = false;
                ResetBridgeAndAim(all: current == 2);
            }
            else if (s_LastBlockKind != 0)
            {
                // Fim da quarentena do frame de retorno: desarma
                // SEM resetar (toque fresco segurado sobrevive).
                // Retorno sem evento detectado só agora ainda
                // reseta aqui, p/ nada atravessar p/ o próximo
                // frame.
                if (!s_ReturnQuarantine)
                    ResetBridgeAndAim(all: s_LastBlockKind == 2);
                s_LastBlockKind = 0;
                s_ReturnQuarantine = false;
            }
        }

        /// <summary>Morte/sem jogador local e troca de cena: reset total
        /// da ponte (inclui levantar) + mira. Ver cabeçalho.</summary>
        private static void ResetActionState() => ResetBridgeAndAim(all: true);

        /// <summary>
        /// Menu/pause aberto: cancela a ação em curso em nível (todo
        /// frame, não só na abertura — toque atrás do menu também não
        /// religa nada; ver guardas no ActionButton/AimButton/
        /// VirtualJoystick). Zerar FireHeld faz o watchdog do botão de
        /// atirar limpar os pointerIds: dedo que continua abaixado
        /// através do menu não retoma o tiro ao voltar, é preciso
        /// levantar e tocar de novo — idem joystick/giro, cujos
        /// produtores esquecem o gesto com o menu aberto. CrouchToggled
        /// fica intacto de propósito (postura preservada, ver
        /// cabeçalho): é o ResetActionInput, não o ResetAllInput.
        /// </summary>
        private static void CancelActionInputForMenu() =>
            ResetBridgeAndAim(all: false);

        /// <summary>
        /// Sanduíche ponte → mira → ponte (ver cabeçalho): o primeiro
        /// reset limpa tiro/espelho da mira/corrida/Move/giro (e o
        /// agachar, se <paramref name="all"/>) antes do evento; o
        /// segundo, em finally, apaga qualquer latch religado por
        /// assinante de AimingChanged e roda mesmo se um assinante
        /// lançar — nenhum input atravessa morte/menu/cena preso.
        /// </summary>
        private static void ResetBridgeAndAim(bool all)
        {
            // Nunca propaga, nem se o reset da ponte lançar: isto
            // roda dentro de sceneLoaded/MenuStateChanged/
            // OnLifeStateChanged/despacho do EventSystem/Update, e
            // propagar abortaria os handlers seguintes (ForceRelease
            // dos botões, input do template) e pularia o segundo
            // reset do sanduíche, deixando latch de punho/armado
            // vivo. Cada perna é tentada mesmo se a anterior
            // lançar; log de episódio único (nível roda todo frame
            // bloqueado). Hoje ponte e mira não lançam — é defesa
            // p/ o latch não depender disso.
            bool ok = true;
            try
            {
                ResetBridge(all);
            }
            catch (Exception e)
            {
                ok = false;
                LogResetError("reset da ponte (antes da mira)", e);
            }
            try
            {
                HudAimState.Reset();
            }
            catch (Exception e)
            {
                ok = false;
                LogResetError("HudAimState.Reset", e);
            }
            try
            {
                ResetBridge(all);
            }
            catch (Exception e)
            {
                ok = false;
                LogResetError("reset da ponte (depois da mira)", e);
            }
            // Só limpa o episódio se as três pernas passaram:
            // limpar com a mira lançando todo frame logaria de novo
            // a cada reset em nível.
            if (ok)
                s_ResetErrorLogged = false;
        }

        private static void LogResetError(string leg, Exception e)
        {
            if (s_ResetErrorLogged)
                return;
            s_ResetErrorLogged = true;
            Debug.LogError(
                $"[HudMobile] {leg} lançou no reset morte/menu: {e}");
        }

        private static void ResetBridge(bool all)
        {
            if (all)
                HudInputBridge.ResetAllInput();
            else
                HudInputBridge.ResetActionInput();
        }
    }
}
