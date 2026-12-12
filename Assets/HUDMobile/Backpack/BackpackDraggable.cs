using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.Backpack
{
    /// <summary>
    /// Arrastar-e-soltar de um cartão da mochila (item da grade ou arma do
    /// equipamento): o cartão segue o dedo por cima do painel e, ao soltar,
    /// o <see cref="BackpackController"/> decide a troca de lugar (soltar
    /// sobre outra célula/slot troca os dois de posição; soltar fora volta
    /// para o lugar). Toque sem arrastar = selecionar, via OnCardTapped.
    ///
    /// Posse do dedo (mesmo padrão de CameraDragArea/VirtualJoystick): o
    /// toque é reivindicado no PointerDown por pointerId e só esse dedo
    /// arrasta/solta/clica neste cartão; um segundo dedo não rouba o
    /// arrasto nem dispara toque, e a posse é única na mochila inteira
    /// desde o Down (não só a partir do BeginDrag): enquanto um dedo é
    /// dono de um cartão, outro dedo não reivindica outro cartão, nem
    /// p/ toque. Um Down que não reivindica (outro dono, menu/morte)
    /// também apaga qualquer clique armado velho deste cartão, p/ o
    /// Up/Click desse dedo nunca reaproveitar um toque anterior com o
    /// mesmo pointerId reciclado; e um Down esquerdo com o mesmo
    /// pointerId do dono atual prova que o toque dono terminou sem
    /// Up (id reciclado p/ um toque novo): o gesto velho cancela
    /// antes, p/ o dedo novo não herdar o arrasto pelo id nem a
    /// posse presa travar a mochila. Fechar a
    /// mochila, abrir o menu/pause, morrer/desconectar, perder o foco ou
    /// o cartão esvaziar no meio do gesto CANCELA o arrasto: o cartão
    /// volta p/ a célula/slot sem trocar nada, o dedo é esquecido
    /// (levantar/soltar depois não
    /// clica, não retoma ao reabrir e não vaza p/ o gameplay atrás — o
    /// alvo do toque continua sendo este cartão) e é preciso levantar e
    /// tocar de novo. O gesto também é amarrado à geração do jogador
    /// local (HudLocalPlayer.Generation): morrer e renascer rápido —
    /// inclusive reusando o mesmo GameObject — ou sair p/ o menu e
    /// voltar troca a geração e cancela, nunca continua o gesto do
    /// spawn anterior sobre o loadout novo. Se um RefreshAll externo
    /// recolocar o cartão na célula/slot no meio do arrasto (estado do
    /// card mudou sob o gesto), o arrasto cancela em vez de seguir com
    /// o conteúdo já trocado; e ao soltar/cancelar, se o controlador
    /// não recolocar o cartão, ele volta sozinho p/ o lugar original —
    /// nunca fica flutuando como fantasma sobre o painel. Durante o
    /// arrasto os Graphics do cartão param de receber raycast, p/ o
    /// cartão sob o dedo não bloquear o painel.
    /// </summary>
    public sealed class BackpackDraggable : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerUpHandler, IPointerClickHandler
    {
        /// <summary>true = cartão de arma (slot de equipamento); false = item da grade.</summary>
        public bool IsWeapon;

        /// <summary>Índice do slot de arma (0..3) ou da célula da grade (0..11).</summary>
        public int Index;

        /// <summary>Desligado pelo controlador quando a célula/slot está vazio.</summary>
        public bool DragEnabled = true;

        // Um arrasto por vez na mochila inteira: sem isto, um segundo dedo
        // levantaria outro cartão e o drop do primeiro (LayoutCards)
        // recolocaria os dois, deixando o segundo "arrastando" de dentro
        // da célula. Limpo em todo fim/cancelamento/disable/destroy.
        private static BackpackDraggable s_ActiveDrag;

        // Um GESTO por vez na mochila inteira, desde o Down: sem isto,
        // dois dedos reivindicavam dois cartões antes de qualquer
        // BeginDrag e o segundo toque disparava seleção depois do drop
        // do primeiro (ou os dois toques se atropelavam). Reivindicado
        // junto com m_HasOwner e liberado em todo caminho que esquece o
        // dono (ForgetOwner, Up do toque, OnDestroy); o Down seguinte
        // ainda se autocura se o dono estático já não tiver dedo
        // (destroy sem OnDestroy, estado mexido por fora), p/ a posse
        // nunca travar a mochila inteira.
        private static BackpackDraggable s_GestureOwner;

        private BackpackController m_Controller;
        private RectTransform m_Card;
        private RectTransform m_DragLayer;

        // Dono do gesto atual (reivindicado no Down, antes do limiar de
        // drag do EventSystem). Sem dono, Drag/EndDrag/Up/Click de
        // qualquer pointerId são ignorados — é o que impede retomar um
        // gesto cancelado com o dedo ainda abaixado.
        private bool m_HasOwner;
        private int m_OwnerPointerId;
        // Geração do jogador local no Down: respawn/menu/reconexão no
        // meio do gesto troca a geração e o gesto cancela, mesmo que o
        // jogador novo já esteja vivo/aberto quando o próximo evento
        // chegar (Exists/vida sozinhos não veriam a troca).
        private int m_OwnerGeneration;
        private bool m_Dragging;
        // true enquanto OnCardDropped (soltar/cancelar) está no
        // controlador: um CancelDrag reentrante vindo de lá (ex.:
        // CancelAllDrags dentro do RefreshAll do drop) só esquece o
        // dedo — quem recoloca o cartão é o finally da chamada externa,
        // sem um segundo OnCardDropped aninhado no meio do drop.
        private bool m_NotifyingController;

        // O Click chega DEPOIS do Up: o Up de um toque sem arrasto guarda
        // o pointerId p/ o Click seguinte valer como toque. Arrasto ou
        // cancelamento guardam o id p/ suprimir esse Click. Um Down novo
        // limpa os dois (pointerId é reutilizado: mouse é sempre -1).
        private bool m_HasClickPointer;
        private int m_ClickPointerId;
        private int m_ClickGeneration;
        private bool m_HasSuppressedClick;
        private int m_SuppressedClickPointerId;

        private Vector2 m_GrabOffset;
        private Vector2 m_AnchorLocal;

        // Lugar original do cartão, p/ recolocar sem depender do
        // controlador se ele já tiver sido destruído no cancelamento.
        private Transform m_OriginalParent;
        private Vector2 m_OriginalAnchorMin;
        private Vector2 m_OriginalAnchorMax;
        private Vector2 m_OriginalPivot;
        private Vector2 m_OriginalOffsetMin;
        private Vector2 m_OriginalOffsetMax;
        private int m_OriginalSiblingIndex;

        // Raycast original dos Graphics do cartão (restaurado ao soltar).
        private Graphic[] m_CardGraphics;
        private bool[] m_CardRaycastTargets;

        public void Init(BackpackController controller, RectTransform card,
            RectTransform dragLayer)
        {
            // Re-init (view reconstruída) com gesto em curso: cancela com
            // o controlador/cartão ANTIGOS antes de trocar as referências,
            // senão o cartão antigo ficaria flutuando com raycast desligado
            // e o dedo/arrasto vazaria p/ a view nova. Na primeira Init
            // não há gesto: tudo aqui é no-op.
            if (m_HasOwner || m_Dragging || s_ActiveDrag == this ||
                IsGhostCard())
                CancelDrag();
            if (s_GestureOwner == this) s_GestureOwner = null;
            SetCardRaycasts(true);
            m_HasClickPointer = false;
            m_HasSuppressedClick = false;
            m_Controller = controller;
            m_Card = card;
            m_DragLayer = dragLayer;
        }

        // ---------------------------------------------------------- posse do dedo

        public void OnPointerDown(PointerEventData eventData)
        {
            // Dono atual com o MESMO pointerId deste Down esquerdo =
            // dedo reciclado: dois ponteiros ativos nunca dividem o
            // id, então o toque dono terminou sem o Up/EndDrag chegar
            // (EventSystem desligado/trocado no meio do gesto, soltar
            // fora da janela) e este Down é um toque NOVO reusando o
            // id. Sem cancelar o gesto velho aqui, este dedo era
            // rejeitado como "segundo dedo" mas herdava a posse pelo
            // id: arrastava/soltava o cartão que nunca pegou e o drop
            // equipava/trocava pelo gesto anterior — ou, tocando
            // outro cartão, a posse presa travava a mochila inteira
            // até fechar/morrer. Cancelar recoloca o cartão sem
            // trocar nada e este Down segue como toque novo (reivindica
            // se válido; se não reivindicar, a supressão do
            // cancelamento barra o Click dele).
            if (eventData.button == PointerEventData.InputButton.Left &&
                s_GestureOwner != null && s_GestureOwner.m_HasOwner &&
                s_GestureOwner.m_OwnerPointerId == eventData.pointerId)
                s_GestureOwner.CancelDrag();
            // Posse estática órfã (dono destruído ou já sem dedo) não
            // pode travar a mochila: limpa antes de decidir. Dono vivo
            // com dedo continua dono até soltar/cancelar.
            if (s_GestureOwner != null && !s_GestureOwner.m_HasOwner)
                s_GestureOwner = null;
            if (m_HasOwner)
            {
                // Segundo dedo neste cartão: não rouba a posse nem
                // apaga o estado do dono (clique armado não existe com
                // dono ativo; a supressão é de um dedo anterior ainda
                // abaixado e o Click dele cai no gate de pointerId).
                return;
            }
            // Down que não reivindica apaga o clique armado velho: sem
            // isto, um toque anterior cujo Click nunca chegou deixaria
            // m_HasClickPointer armado e o Up/Click DESTE dedo (mesmo
            // pointerId reciclado; mouse é sempre -1) dispararia um
            // toque que começou com outro cartão arrastando, no menu ou
            // morto — inclusive se o menu fechar/o jogador renascer
            // entre este Down e o Click.
            m_HasClickPointer = false;
            // Outro cartão com gesto/arrasto de outro dedo: nem
            // reivindica — sem posse, este dedo não arrasta, não vira
            // toque ao soltar (nem se o outro gesto terminar entre o
            // Up e o Click) e precisa levantar e tocar de novo depois
            // que o outro soltar.
            if (s_GestureOwner != null && s_GestureOwner != this) return;
            if (s_ActiveDrag != null && s_ActiveDrag != this) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            // Cartão vazio (slot de arma sem arma: o cartão continua
            // ativo e recebendo raycast, só DragEnabled=false) não
            // reivindica: sem isto, segurar um slot vazio travava a
            // posse única da mochila inteira (outro dedo não tocava nem
            // arrastava nada) e, se uma arma entrasse no slot com o
            // dedo abaixado, o toque/arrasto agia sobre a arma nova,
            // que o usuário nunca pegou. Mesmo gate do BeginDrag/Click,
            // agora já no Down.
            if (!DragEnabled) return;
            // Fechado/menu/morto já no toque: não reivindica. O alvo do
            // toque continua sendo este cartão (nada vaza p/ trás) e
            // segurar o dedo através de uma reabertura/fechar o menu/
            // respawn não retoma o gesto.
            if (!IsPanelUsable()) return;

            m_HasOwner = true;
            s_GestureOwner = this;
            m_OwnerPointerId = eventData.pointerId;
            m_OwnerGeneration = HudLocalPlayer.Generation;
            m_Dragging = false;
            m_HasSuppressedClick = false;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!IsOwner(eventData)) return;
            // Soltou arrastando: quem encerra é o EndDrag (chega antes do
            // Up no EventSystem); aqui só o toque sem arrasto se resolve.
            if (m_Dragging) return;
            // Fechou/morreu/renasceu entre o Down e o Up: não arma o
            // clique — cancela e suprime, p/ o toque não cair no painel
            // reaberto nem no spawn novo. Esvaziou entre o Down e o Up
            // (mesmo frame, antes do poll do Update) idem: o conteúdo
            // que o dedo pegou já não está no cartão.
            if (!DragEnabled || !IsPanelUsable())
            {
                CancelDrag();
                return;
            }
            // Toque resolvido: libera a posse única já no Up (o Click
            // seguinte é validado pelo pointerId/generation guardados,
            // não pela posse) p/ outro dedo poder tocar outro cartão
            // sem esperar este Click.
            ReleaseGestureOwner();
            m_HasClickPointer = true;
            m_ClickPointerId = eventData.pointerId;
            m_ClickGeneration = m_OwnerGeneration;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (m_HasSuppressedClick &&
                eventData.pointerId == m_SuppressedClickPointerId)
            {
                m_HasSuppressedClick = false;
                // Só apaga o clique armado se ele for DESTE dedo: o
                // Click tardio de um dedo cancelado não pode comer o
                // toque já armado por outro dedo neste cartão.
                if (m_HasClickPointer &&
                    m_ClickPointerId == eventData.pointerId)
                    m_HasClickPointer = false;
                return; // clique de um arrasto/cancelamento: não é toque
            }
            if (!m_HasClickPointer ||
                eventData.pointerId != m_ClickPointerId)
                return; // sem Down+Up deste dedo neste cartão: ignora
            // Consome o clique em qualquer desfecho: pointerId reutilizado
            // (mouse é sempre -1) nunca reaproveita um clique velho.
            m_HasClickPointer = false;
            if (m_ClickGeneration != HudLocalPlayer.Generation) return;
            if (!DragEnabled || !IsPanelUsable()) return;
            if (s_ActiveDrag != null) return; // outro cartão arrastando
            if (m_Controller != null) m_Controller.OnCardTapped(this);
        }

        // ---------------------------------------------------------- arrasto

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!IsOwner(eventData) || m_Dragging) return;
            if (s_ActiveDrag != null && s_ActiveDrag != this)
            {
                // Outro cartão já arrastando com outro dedo: este gesto é
                // esquecido (nem arrasta, nem vira toque ao soltar).
                ForgetOwner(suppressClick: true);
                return;
            }
            if (!DragEnabled || m_Card == null || m_DragLayer == null ||
                !IsPanelUsable())
            {
                CancelDrag();
                return;
            }

            // Centro atual do cartão em coordenadas locais do painel, p/
            // o cartão NÃO saltar p/ debaixo do dedo: ele mantém a
            // distância que tinha do ponto onde o dedo pegou.
            Vector2 size = m_Card.rect.size;
            Vector3 centerWorld =
                m_Card.TransformPoint(m_Card.rect.center);
            Vector2 centerLocal =
                m_DragLayer.InverseTransformPoint(centerWorld);
            m_AnchorLocal = m_DragLayer.rect.center;
            m_GrabOffset = Vector2.zero;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_DragLayer, eventData.position,
                    eventData.pressEventCamera, out Vector2 pointerLocal))
            {
                m_GrabOffset = pointerLocal - centerLocal;
            }

            m_OriginalParent = m_Card.parent;
            m_OriginalAnchorMin = m_Card.anchorMin;
            m_OriginalAnchorMax = m_Card.anchorMax;
            m_OriginalPivot = m_Card.pivot;
            m_OriginalOffsetMin = m_Card.offsetMin;
            m_OriginalOffsetMax = m_Card.offsetMax;
            m_OriginalSiblingIndex = m_Card.GetSiblingIndex();

            // Estado de arrasto ANTES de mexer na hierarquia: se algo
            // lançar no meio (reparent/raycast/controlador), dono,
            // m_Dragging e s_ActiveDrag já estão consistentes e o
            // watchdog do Update/CancelDrag recoloca o cartão — nunca
            // sobra cartão flutuando com m_Dragging falso (fantasma que
            // ainda armaria clique no Up).
            m_Dragging = true;
            s_ActiveDrag = this;

            // O cartão sai da célula/slot e passa a flutuar sobre o painel,
            // mantendo o tamanho que tinha (px de referência do canvas).
            m_Card.SetParent(m_DragLayer, false);
            m_Card.anchorMin = new Vector2(0.5f, 0.5f);
            m_Card.anchorMax = new Vector2(0.5f, 0.5f);
            m_Card.pivot = new Vector2(0.5f, 0.5f);
            m_Card.sizeDelta = size;
            m_Card.anchoredPosition = centerLocal - m_AnchorLocal;
            m_Card.SetAsLastSibling();

            SetCardRaycasts(false);
            if (m_Controller != null) m_Controller.OnCardDragStarted(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsOwner(eventData) || !m_Dragging) return;
            if (!DragEnabled || !IsPanelUsable() ||
                CardWasRehomedExternally())
            {
                // Fechou/morreu/esvaziou, ou um RefreshAll externo já
                // recolocou o cartão na célula/slot (conteúdo trocou sob
                // o gesto): cancela em vez de arrastar o cartão novo ou
                // deixar um fantasma esticado na célula.
                CancelDrag();
                return;
            }
            if (m_Card != null && m_DragLayer != null &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_DragLayer, eventData.position,
                    eventData.pressEventCamera, out Vector2 local))
            {
                // Centro preso dentro do painel: o cartão nunca some da
                // tela nem fica inalcançável atrás da borda.
                Rect bounds = m_DragLayer.rect;
                Vector2 center = local - m_GrabOffset;
                center.x = Mathf.Clamp(center.x, bounds.xMin, bounds.xMax);
                center.y = Mathf.Clamp(center.y, bounds.yMin, bounds.yMax);
                m_Card.anchoredPosition = center - m_AnchorLocal;
            }
            if (m_Controller != null)
                m_Controller.OnCardDragMoved(this, eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!IsOwner(eventData) || !m_Dragging) return;
            if (!DragEnabled || !IsPanelUsable() ||
                CardWasRehomedExternally())
            {
                // Soltou já fechado/morto, ou o cartão já foi recolocado
                // por um RefreshAll externo (conteúdo trocou sob o
                // gesto): cancela em vez de trocar de lugar com o painel
                // fechado, o jogador morto ou o item/arma errado.
                CancelDrag();
                return;
            }
            // Estado limpo ANTES de avisar o controlador (ele recoloca
            // todos os cartões e pode mexer em DragEnabled): se algo
            // falhar lá, nenhum dedo/arrasto fica preso aqui.
            ForgetOwner(suppressClick: true);
            m_Dragging = false;
            if (s_ActiveDrag == this) s_ActiveDrag = null;
            SetCardRaycasts(true);
            // O controlador troca de lugar (ou não) e recoloca todos os
            // cartões nas células/slots — inclusive este. Se ele não
            // recolocar (exceção, view trocada), o finally devolve o
            // cartão ao lugar original: nunca sobra fantasma flutuando.
            m_NotifyingController = true;
            try
            {
                if (m_Controller != null)
                    m_Controller.OnCardDropped(this, eventData.position);
            }
            finally
            {
                m_NotifyingController = false;
                EnsureCardRehomed();
            }
        }

        // ---------------------------------------------------------- cancelamento

        /// <summary>
        /// Cancela o gesto atual sem trocar nada de lugar: cartão de volta
        /// à célula/slot, destaque de destino limpo, dedo esquecido e
        /// clique seguinte suprimido. Idempotente; seguro chamar com a
        /// mochila fechada, o jogador morto ou sem gesto em curso.
        /// </summary>
        public void CancelDrag()
        {
            // Fantasma desincronizado também cancela de verdade: cartão
            // ainda na camada de arrasto ou com raycast capturado mesmo
            // sem m_Dragging (exceção no BeginDrag, estado mexido por
            // fora) é recolocado e o destaque limpo, em vez de o retorno
            // cedo deixá-lo flutuando sobre o painel. Cartão normal sem
            // gesto continua no-op (CancelAllDrags roda p/ todos a cada
            // fechamento/poll de morte, sem repintar nada).
            bool ghost = m_Dragging || s_ActiveDrag == this ||
                IsGhostCard();
            ForgetOwner(suppressClick: true);
            m_Dragging = false;
            if (s_ActiveDrag == this) s_ActiveDrag = null;
            if (!ghost) return;
            // Reentrante de dentro do OnCardDropped externo (drop ou
            // outro cancelamento): o finally de lá recoloca o cartão;
            // um segundo OnCardDropped aninhado aqui só duplicaria o
            // RefreshAll no meio do drop.
            if (m_NotifyingController) return;

            SetCardRaycasts(true);
            m_NotifyingController = true;
            try
            {
                if (m_Controller != null)
                {
                    // Soltar bem fora da tela = "soltou fora" p/ o
                    // controlador: limpa o destaque e recoloca os cartões
                    // (LayoutCards) sem trocar nenhum de lugar — inclusive
                    // com o painel já fechado, pois OnCardDropped não exige
                    // IsOpen e RefreshAll só rearruma a hierarquia oculta.
                    m_Controller.OnCardDropped(
                        this, new Vector2(-10000f, -10000f));
                }
            }
            finally
            {
                m_NotifyingController = false;
                // Controlador ausente ou que não recolocou o cartão:
                // volta ao lugar original, sem fantasma sobre o painel.
                EnsureCardRehomed();
            }
        }

        private void Update()
        {
            // Só o cartão com dedo/gesto em curso vigia (os demais saem
            // aqui): fechar/menu/morrer com o dedo PARADO não gera evento
            // de drag, então é este poll que cancela nesses casos. O
            // fantasma desincronizado (sem dono nem m_Dragging, mas
            // cartão na camada de arrasto/raycast capturado) também é
            // recolocado aqui, sem esperar o próximo toque.
            if (!m_HasOwner && !m_Dragging)
            {
                if (s_ActiveDrag == this || IsGhostCard()) CancelDrag();
                return;
            }
            // !DragEnabled cancela também o toque ainda sem arrasto:
            // esvaziar e reencher o cartão com o dedo abaixado trocava
            // o conteúdo sob o gesto e o Up/Click selecionava/equipava
            // o item/arma novo; cancelando no esvaziamento, é preciso
            // levantar e tocar de novo no conteúdo atual.
            if (!IsPanelUsable() || !DragEnabled ||
                (m_Dragging && CardWasRehomedExternally()))
                CancelDrag();
        }

        private void OnDisable()
        {
            // Painel fechado (SetActive false) ou cartão desligado no meio
            // do gesto: cancela já, sem esperar reabrir. O controlador
            // recoloca o cartão na hierarquia oculta; ao reabrir ele já
            // está na célula/slot, sem destaque nem dedo preso.
            CancelDrag();
        }

        private void OnDestroy()
        {
            if (s_ActiveDrag == this) s_ActiveDrag = null;
            ReleaseGestureOwner();
            m_Dragging = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) CancelDrag();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) CancelDrag();
        }

        // ---------------------------------------------------------- apoio

        /// <summary>
        /// Mochila aberta, fora do menu/pause e jogador local vivo — e,
        /// com gesto em curso, o MESMO spawn que reivindicou o dedo:
        /// geração trocada (respawn, reconexão) invalida o gesto mesmo
        /// com o jogador novo já vivo. Menu/pause (MenuState != Playing)
        /// entra aqui porque a guarda central do HudBootstrap só desliga
        /// o raycast do HUD: um arrasto já em curso continua recebendo
        /// Drag/EndDrag do EventSystem atrás do menu, e sem este gate o
        /// cartão se moveria/trocaria de lugar escondido atrás dele e
        /// voltaria "arrastando" ao fechar o menu. Morto = sem jogador,
        /// estado inativo ou vida zerada (mesma leitura do
        /// DeathHudModule); vida indisponível (max 0, ex.: spawnando)
        /// não conta como morte. Sem GameManager na cena,
        /// IsGameplayInputAllowed é verdadeiro e nada muda.
        /// </summary>
        private bool IsPanelUsable()
        {
            if (m_Controller == null || !m_Controller.IsOpen) return false;
            if (!GameManager.IsGameplayInputAllowed) return false;
            if (!HudLocalPlayer.Exists) return false;
            if (m_HasOwner &&
                HudLocalPlayer.Generation != m_OwnerGeneration)
                return false;
            var state = HudLocalPlayer.State;
            if (state != null && !state.IsActive) return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return !(maxHealth > 0f && health <= 0f);
        }

        private bool IsOwner(PointerEventData eventData)
        {
            return m_HasOwner &&
                eventData.pointerId == m_OwnerPointerId;
        }

        private void ForgetOwner(bool suppressClick)
        {
            if (suppressClick && m_HasOwner)
            {
                m_HasSuppressedClick = true;
                m_SuppressedClickPointerId = m_OwnerPointerId;
            }
            ReleaseGestureOwner();
            m_HasClickPointer = false;
        }

        /// <summary>
        /// Esquece o dedo dono e libera a posse única da mochila se ela
        /// for deste cartão. Todo caminho que encerra o gesto (soltar,
        /// cancelar, toque resolvido, destroy) passa por aqui — posse
        /// estática esquecida travaria todos os cartões, e o Down
        /// seguinte ainda se autocura se algo escapar.
        /// </summary>
        private void ReleaseGestureOwner()
        {
            m_HasOwner = false;
            if (s_GestureOwner == this) s_GestureOwner = null;
        }

        private void SetCardRaycasts(bool restore)
        {
            if (m_Card == null) return;
            if (!restore)
            {
                m_CardGraphics =
                    m_Card.GetComponentsInChildren<Graphic>(true);
                m_CardRaycastTargets =
                    new bool[m_CardGraphics.Length];
                for (int i = 0; i < m_CardGraphics.Length; i++)
                {
                    m_CardRaycastTargets[i] =
                        m_CardGraphics[i].raycastTarget;
                    m_CardGraphics[i].raycastTarget = false;
                }
                return;
            }
            if (m_CardGraphics == null) return;
            for (int i = 0; i < m_CardGraphics.Length; i++)
            {
                if (m_CardGraphics[i] != null)
                    m_CardGraphics[i].raycastTarget =
                        m_CardRaycastTargets[i];
            }
            m_CardGraphics = null;
            m_CardRaycastTargets = null;
        }

        /// <summary>
        /// true se, arrastando, o cartão já não está na camada de arrasto:
        /// um RefreshAll externo (LayoutCards) o recolocou na célula/slot,
        /// ou seja, o conteúdo da célula/slot mudou sob o gesto e seguir
        /// arrastando trocaria o item/arma errado (ou duplicaria a
        /// impressão visual: cartão na célula + gesto vivo).
        /// </summary>
        private bool CardWasRehomedExternally()
        {
            return m_Card != null && m_DragLayer != null &&
                m_Card.parent != m_DragLayer;
        }

        /// <summary>
        /// Resíduo visual de arrasto sem gesto correspondente: cartão
        /// ainda flutuando na camada de arrasto ou Graphics com raycast
        /// capturado/desligado. Fora de um arrasto legítimo o cartão
        /// mora na célula/slot (LayoutCards nunca o põe na camada de
        /// arrasto), então isto só é verdade p/ fantasma desincronizado.
        /// </summary>
        private bool IsGhostCard()
        {
            if (m_CardGraphics != null) return true;
            return m_Card != null && m_DragLayer != null &&
                m_Card.parent == m_DragLayer;
        }

        /// <summary>
        /// Depois de soltar/cancelar, o cartão tem de estar numa
        /// célula/slot — nunca ainda flutuando na camada de arrasto. O
        /// controlador recoloca via LayoutCards; se não recolocou
        /// (ausente, exceção, view trocada), devolve ao lugar original
        /// capturado no BeginDrag.
        /// </summary>
        private void EnsureCardRehomed()
        {
            if (m_Card == null || m_DragLayer == null) return;
            if (m_Card.parent == m_DragLayer)
                RestoreCardToOriginalPlace();
        }

        private void RestoreCardToOriginalPlace()
        {
            if (m_Card == null || m_OriginalParent == null) return;
            m_Card.SetParent(m_OriginalParent, false);
            m_Card.anchorMin = m_OriginalAnchorMin;
            m_Card.anchorMax = m_OriginalAnchorMax;
            m_Card.pivot = m_OriginalPivot;
            m_Card.offsetMin = m_OriginalOffsetMin;
            m_Card.offsetMax = m_OriginalOffsetMax;
            m_Card.SetSiblingIndex(m_OriginalSiblingIndex);
        }
    }
}
