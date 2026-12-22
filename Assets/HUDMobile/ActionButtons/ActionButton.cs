using System.Collections.Generic;
using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>Comportamento de um botão de ação do HUD mobile.</summary>
    public enum ActionButtonKind
    {
        /// <summary>Toque alterna HudInputBridge.SprintHeld (correr ligado/desligado).</summary>
        SprintToggle,
        /// <summary>Toque = HudInputBridge.RaiseJumpPressed().</summary>
        JumpTap,
        /// <summary>Toque alterna HudInputBridge.CrouchToggled.</summary>
        CrouchToggle,
        /// <summary>Segurar = HudInputBridge.FireHeld.</summary>
        FireHold,
    }

    /// <summary>
    /// Imagem invisível de área de toque circular: só aceita o toque dentro do
    /// círculo (maior que o visual), sem roubar os cantos do quadrado — assim a
    /// área de arrastar a câmera continua livre ao redor dos botões.
    /// </summary>
    public sealed class CircularHitImage : Image
    {
        public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            RectTransform rt = rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPoint, eventCamera, out Vector2 local))
                return false;
            float radius = rt.rect.width * 0.5f;
            return local.sqrMagnitude <= radius * radius;
        }
    }

    /// <summary>
    /// Botão circular de ação (correr/pular/agachar/atirar), multitoque:
    /// cada botão rastreia os pointerIds que o estão tocando, então segurar
    /// atirar funciona ao mesmo tempo que joystick, câmera e os demais
    /// botões. Escreve somente no HudInputBridge; quem injeta as ações no
    /// template é a integração (Frente 9).
    ///
    /// CORRER = ALTERNAR (Frente Correr, relato do Fabio no celular:
    /// "não consegue correr"). Antes era SEGURAR: exigia polegar direito
    /// preso no botão (o mesmo polegar da câmera e do atirar) + joystick
    /// em curso total, porque a velocidade-alvo do template é multiplicada
    /// pela magnitude do joystick (WalkAbility: sprintSpeed × magnitude;
    /// meio curso correndo = velocidade de andar cheio). Toque rápido —
    /// o gesto natural, estilo corrida automática — ligava o sprint só
    /// pela duração do toque e nem acelerava: parecia botão quebrado.
    /// Agora: um toque LIGA o correr (disco claro de estado ativo, igual
    /// ao agachar), outro toque DESLIGA. Ligado, a integração
    /// (CoreInputHandler.RaiseMergedMove) corre em magnitude cheia com o
    /// joystick já segurado em qualquer curso útil e, sem joystick, corre
    /// para a frente sozinho (corrida automática). Desliga também ao
    /// agachar, morrer, trocar de cena, abrir mochila/personalização/
    /// menu/pause e ao pausar o app — nunca fica correndo "fantasma" sem o disco ativo
    /// mostrando.
    ///
    /// EXAUSTO (Frente EXAUSTO VISUAL): stamina zerada com o toggle ligado
    /// entra no ciclo serra 0–5 do retry (corre um sopro ao regenerar 5,
    /// para ao zerar) e o disco ativo era idêntico correndo e esperando —
    /// parecia botão quebrado. Agora três estados legíveis: desligado =
    /// disco normal estático; correndo de fato = disco claro sólido;
    /// toggle ligado mas sem correr (HudInputBridge.SprintExhausted =
    /// SprintHeld &amp;&amp; !IsSprinting, publicado pela integração) =
    /// disco apagado PULSANTE (alfa/escala respirando, sempre abaixo do
    /// brilho dos outros dois estados). Só visual: limiar de retry e
    /// gameplay inalterados (decisão do Fabio).
    ///
    /// Auditoria de toque (ciclo pós-polimento 3) — semântica garantida aqui:
    /// - A ação dispara só na transição ocioso→pressionado (primeiro dedo):
    ///   pular não repete segurado, agachar não inverte duas vezes num toque
    ///   nem com dois dedos, e o hold só desliga quando o ÚLTIMO dedo sai.
    /// - Deslizar o dedo para fora (inclusive sobre outro botão) não dispara
    ///   nada no vizinho nem solta o hold: o InputSystemUIInputModule entrega
    ///   o PointerUp ao objeto que recebeu o PointerDown
    ///   (Execute(eventData.pointerPress, pointerUpHandler)), onde quer que o
    ///   dedo levante — inclusive em cancelamento do toque pelo sistema,
    ///   que solta a ação de press e cai no mesmo caminho. Ou seja, up fora
    ///   e pointer cancel não prendem o toque; o hold acompanha o dedo até
    ///   ele levantar (deslizar de volta não precisa re-pressionar).
    /// - Os caminhos em que o PointerUp pode NUNCA chegar (troca de cena
    ///   troca o EventSystem, HUD ocultado, app em segundo plano, reset do
    ///   bridge no despawn) são cobertos por ForceRelease/watchdogs abaixo:
    ///   nenhum hold (atirar) fica ligado sem dedo, e um dedo que continua fisicamente
    ///   pressionado depois disso não reativa nada até levantar e tocar de
    ///   novo (não há novo PointerDown para um dedo já abaixado).
    ///
    /// ARRASTO DO TIRO (só FireHold): segurar atira E arrastar o mesmo
    /// dedo gira a câmera, sem soltar o tiro — o EventSystem entrega o
    /// Drag ao objeto que recebeu o PointerDown, onde quer que o dedo
    /// esteja (sobre vizinhos, área livre, metade esquerda), e vizinho
    /// nenhum dispara. O dono do arrasto é o primeiro dedo que pousou;
    /// segundo dedo no botão sustenta o hold como sempre, nunca rouba o
    /// giro, e só assume o arrasto se o dono levantar com ele ainda
    /// abaixado (promoção com base na última posição conhecida dele,
    /// sem salto). O delta vai cru em px de tela para a arbitragem do
    /// bridge (LookSource.FireButton), igual ao da área livre: escala,
    /// sensibilidade e clamp de pitch acontecem uma única vez rio
    /// abaixo. Zona morta inicial de 14px de referência por posse do
    /// arrasto (tremida do polegar apertando não gira a mira), aplicando
    /// só o excedente ao cruzar — sem pulo e sem rearmar ao inverter a
    /// direção; teto anti-pico de 150px de referência por evento. Se o
    /// tiro for cancelado por fora (FireHeld zerado: morte, menu, troca
    /// de slot, mochila, personalização, despawn), o arrasto desse dedo
    /// também para: OnDrag recusa delta sem FireHeld e os watchdogs
    /// soltam tudo, exigindo toque novo. A posse do giro é liberada em
    /// todo fim de gesto (PointerUp/EndDrag do dono, ForceRelease e
    /// watchdogs), para nunca bloquear a câmera livre com dono
    /// fantasma. O disco NÃO segue o dedo: só um deslocamento visual de
    /// no máximo 8px de referência do filho Visual na direção do
    /// arrasto acumulado além da zona morta, sem mexer na área de toque
    /// nem na posição/escala salvas; volta a zero ao soltar. Correr,
    /// pular e agachar ignoram drag por completo (handlers retornam
    /// fora do FireHold) e ficam observavelmente idênticos.
    ///
    /// Interações correr × agachar × pular (Frente 5, fase 2 + Frente
    /// Correr — escolha documentada: a ÚLTIMA ação explícita vence):
    /// - Ligar o correr agachado LEVANTA e corre. Sem isto, correr
    ///   agachado não corria de verdade (a integração iguala
    ///   sprintSpeed à velocidade agachada) e parecia botão quebrado.
    /// - Pular agachado LEVANTA e pula (não bloqueia o pulo nem pula
    ///   agachado). Se houver teto, a integração segura a cápsula baixa
    ///   até sair debaixo dele (IsStandBlocked) e o botão já mostra em pé;
    ///   ao sair, levanta sozinho — comportamento padrão de FPS.
    /// - Agachar com o correr ligado DESLIGA o correr e agacha (o toque
    ///   de agachar foi o último explícito); levantar não religa o
    ///   correr sozinho — tocar correr de novo.
    /// - Alternar agachar no ar é permitido: pousa agachado/em pé conforme
    ///   o estado; ligar o correr no ar também levanta.
    /// - Morto/sem jogador local nenhum dos quatro dispara (o HUD continua
    ///   visível eliminado e o handler de pulo do template não checa vida);
    ///   o dedo é rastreado só para o visual e não ativa nada no respawn —
    ///   precisa levantar e tocar de novo. Ver ActionButtonsStateGuard.
    /// - Com menu/pause aberto (GameManager.IsGameplayInputAllowed falso)
    ///   idem: o HUD segue tocável atrás do menu e toque lá não alterna
    ///   correr/agachar, não pula nem atira. Abrir o menu também cancela
    ///   correr/atirar em curso (ActionButtonsStateGuard), mas preserva
    ///   o agachar — postura, só não alterna durante o menu.
    /// </summary>
    public sealed class ActionButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ActionButtonKind m_Kind;
        private RectTransform m_Visual;
        private Image m_Background;
        private Image m_Icon;

        private readonly List<int> m_ActivePointers = new List<int>();

        // Arrasto do tiro (só FireHold; os demais tipos nunca populam
        // este estado). Última posição conhecida de cada dedo sobre o
        // botão (gravada no PointerDown e em todo drag, inclusive de
        // não-donos) para promover o próximo dedo sem salto quando o
        // dono levanta. O dono é o primeiro dedo que pousou; a origem é
        // onde a posse dele começou (PointerDown ou promoção) e é dela
        // que a zona morta é medida. O acumulado (px de referência, só
        // o que passou da zona morta) alimenta o deslocamento visual.
        private readonly Dictionary<int, Vector2> m_PointerLastPositions =
            new Dictionary<int, Vector2>();
        private bool m_HasFireDragOwner;
        private int m_FireDragOwnerId;
        private Vector2 m_FireDragOriginPosition;
        private bool m_FireDragDeadZonePassed;
        private Vector2 m_FireDragAccumulatedRefPx;

        // Valores do arrasto do tiro, em px de referência (1672 de
        // largura, mesma referência do CanvasScaler): independentes da
        // resolução do aparelho, como o resto do HUD. Conversão:
        // pxRef = pxTela * 1672f / Screen.width.
        private const float ReferenceWidthPx = 1672f;
        private const float FireDragDeadZoneRefPx = 14f;
        private const float FireDragMaxDeltaRefPxPerEvent = 150f;
        private const float FireDragVisualMaxOffsetRefPx = 8f;

        private static float RefPxPerScreenPx =>
            Screen.width > 0 ? ReferenceWidthPx / Screen.width : 1f;

        private CanvasGroup m_CanvasGroup;
        private bool m_LastCrouchState;
        private bool m_LastSprintState;
        private bool m_LastSprintExhausted;

        // Pulso do exausto (ver cabeçalho): período e faixas sempre abaixo
        // do estado desligado (alfa 1/ícone 0,95) e do correndo (disco
        // claro, ícone 1) — apagado em qualquer fase do pulso, sem neon.
        private const float ExhaustedPulsePeriodSeconds = 1.1f;
        private const float ExhaustedBackgroundAlphaMin = 0.45f;
        private const float ExhaustedBackgroundAlphaMax = 0.85f;
        private const float ExhaustedIconAlphaMin = 0.45f;
        private const float ExhaustedIconAlphaMax = 0.80f;
        private const float ExhaustedScaleMin = 0.97f;

        // Fundos: disco cinza-azulado sólido semitransparente + contorno fino
        // discreto, e variante um passo mais clara para o agachar ativo (sem
        // brilho/neon). Polimento 3, calibrado por medição de pixel
        // (referência × captura 3), não pelo número nominal:
        // - Na referência o disco mede ~(80,106,132) sobre o céu
        //   (125,178,224), ~128 de cinza sobre a faixa branca do corrimão
        //   (agachar) e ~(52,58,74) sobre o trecho escuro dela. Resolvendo o
        //   blending em Linear (projeto m_ActiveColorSpace: 1) para esses
        //   três fundos, o disco da referência é preenchimento
        //   ~(0,23, 0,26, 0,33) com alfa ~0,78: o fundo ainda aparece
        //   através dele, mas atenuado — disco sempre legível.
        // - O valor anterior (0,11/0,14/0,18, alfa 0,64) era escuro e
        //   transparente demais: na captura 3 ele lavava para ~170–195 sobre
        //   o piso claro (pular) e virava marinho quase preto ~(42,61,85)
        //   sobre o piso escuro (agachar/atirar), com o contorno branco
        //   (alfa 0,50, 3px no sprite = ~2,2px no atirar) dominando.
        // - Agora: preenchimento mais claro e fechado (0,23/0,26/0,33,
        //   alfa 0,78) e contorno mais fino e discreto (branco alfa 0,36,
        //   2,2px no sprite de 192 = ~1,0px no agachar, ~1,2px em
        //   correr/pular, ~1,6px no atirar). Previsão pelo mesmo blending:
        //   sobre céu ~(79,105,132), sobre piso claro ~(119,122,129), sobre
        //   fundo escuro ~(57,63,78) — sólido como a referência em qualquer
        //   fundo, sem virar disco opaco.
        private static Sprite s_BackgroundNormal;
        private static Sprite s_BackgroundActive;

        private static Sprite BackgroundNormal
        {
            get
            {
                if (s_BackgroundNormal == null)
                    s_BackgroundNormal = HudTheme.MakeCircleSprite(192,
                        new Color(0.23f, 0.26f, 0.33f, 0.78f),
                        new Color(1f, 1f, 1f, 0.36f), 2.2f);
                return s_BackgroundNormal;
            }
        }

        private static Sprite BackgroundActive
        {
            get
            {
                if (s_BackgroundActive == null)
                    // Agachar ativo: disco claramente mais claro e fechado +
                    // contorno mais presente que o normal, mesma espessura
                    // fina, sem brilho/neon/amarelo. Fase 2 reforçou o passo
                    // (era 0,32/0,38/0,46 alfa 0,86, contorno 0,50): o estado
                    // agachado precisa ser legível de relance e na captura de
                    // prova, inclusive sobre fundo claro. A referência mostra
                    // o botão em pé, então só o estado ativo diverge dela.
                    s_BackgroundActive = HudTheme.MakeCircleSprite(192,
                        new Color(0.40f, 0.46f, 0.54f, 0.92f),
                        new Color(1f, 1f, 1f, 0.70f), 2.2f);
                return s_BackgroundActive;
            }
        }

        /// <summary>
        /// Monta o botão dentro de <paramref name="root"/> (área segura),
        /// ancorado no canto inferior direito dela (âncora 1,0):
        /// <paramref name="cornerOffset"/> é o deslocamento do centro em
        /// relação a esse canto, em px de referência (1672×941) — assim o
        /// conjunto de botões é rígido em qualquer proporção de tela/safe
        /// area (ver ActionButtonsModule). Diâmetros também em px de
        /// referência. A área de toque é circular e maior ou igual ao visual.
        /// </summary>
        public static ActionButton Create(RectTransform root, string name, ActionButtonKind kind,
            Vector2 cornerOffset, float visualDiameter, float touchDiameter, Sprite icon, float iconFraction)
        {
            RectTransform rt = HudTheme.RectAt(root, name, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(touchDiameter, touchDiameter), cornerOffset);

            var hit = rt.gameObject.AddComponent<CircularHitImage>();
            hit.color = Color.clear; // invisível; só recebe o toque
            hit.raycastTarget = true;

            RectTransform visual = HudTheme.RectAt(rt, "Visual", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(visualDiameter, visualDiameter), Vector2.zero);
            Image background = HudTheme.AddImage(visual, BackgroundNormal, Color.white);

            float iconSize = visualDiameter * iconFraction;
            RectTransform iconRt = HudTheme.RectAt(visual, "Icon", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(iconSize, iconSize), Vector2.zero);
            Image iconImage = HudTheme.AddImage(iconRt, icon, new Color(1f, 1f, 1f, 0.95f));
            iconImage.preserveAspect = true;

            var button = rt.gameObject.AddComponent<ActionButton>();
            button.m_Kind = kind;
            button.m_Visual = visual;
            button.m_Background = background;
            button.m_Icon = iconImage;
            button.m_LastCrouchState = HudInputBridge.CrouchToggled;
            button.m_LastSprintState = HudInputBridge.SprintHeld;
            button.m_LastSprintExhausted = HudInputBridge.SprintExhausted;
            button.RefreshVisual();
            return button;
        }

        private bool IsPressed => m_ActivePointers.Count > 0;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (m_ActivePointers.Contains(eventData.pointerId))
                return;
            bool wasIdle = m_ActivePointers.Count == 0;
            m_ActivePointers.Add(eventData.pointerId);

            // Arrasto do tiro: grava a posição de todo dedo (base de
            // uma futura promoção) e o primeiro dedo vira o dono do
            // arrasto já no PointerDown, antes do limiar de drag do
            // EventSystem — dedo que pousa depois nunca rouba o giro.
            // Down atrás de menu/morto também atribui o dono, mas o
            // OnDrag recusa delta sem FireHeld e o watchdog do Update
            // solta tudo no frame seguinte (mesma semântica do hold).
            if (m_Kind == ActionButtonKind.FireHold)
            {
                m_PointerLastPositions[eventData.pointerId] = eventData.position;
                if (wasIdle)
                    BeginFireDragOwnership(eventData.pointerId, eventData.position);
            }

            // Morto/sem jogador local ou menu/pause aberto: rastreia o
            // dedo (visual pressionado), mas não dispara ação nenhuma — e
            // como a transição ocioso→pressionado é consumida aqui,
            // continuar segurando através do respawn ou do fechamento do
            // menu também não ativa nada; exige toque novo. (Atrás do
            // menu o HUD segue tocável: sem esta guarda, toque lá
            // alternava correr/agachar e disparava pular/atirar.)
            if (wasIdle && !ActionButtonsStateGuard.LocalPlayerDeadOrAbsent
                && GameManager.IsGameplayInputAllowed)
            {
                switch (m_Kind)
                {
                    case ActionButtonKind.SprintToggle:
                        // Alternar: um toque liga, outro desliga. Ligar
                        // agachado levanta e corre de verdade (última ação
                        // explícita vence).
                        HudInputBridge.SprintHeld = !HudInputBridge.SprintHeld;
                        if (HudInputBridge.SprintHeld)
                            HudInputBridge.CrouchToggled = false;
                        break;
                    case ActionButtonKind.FireHold:
                        HudInputBridge.FireHeld = true;
                        break;
                    case ActionButtonKind.JumpTap:
                        // Pular levanta e pula (teto é tratado na integração,
                        // que segura a cápsula até haver espaço).
                        HudInputBridge.CrouchToggled = false;
                        HudInputBridge.RaiseJumpPressed();
                        break;
                    case ActionButtonKind.CrouchToggle:
                        HudInputBridge.CrouchToggled = !HudInputBridge.CrouchToggled;
                        // Agachar desliga o correr (última ação vence);
                        // levantar não religa sozinho.
                        if (HudInputBridge.CrouchToggled)
                            HudInputBridge.SprintHeld = false;
                        break;
                }
            }
            RefreshVisual();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            RemovePointer(eventData.pointerId);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            // Só o tiro arrasta; correr/pular/agachar ignoram drag.
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            // Nada a reivindicar aqui: a posse do arrasto já é do
            // PointerDown (antes do limiar de drag), igual à área livre
            // de câmera — e não resetar a zona morta, porque num dedo
            // promovido o BeginDrag dele já passou quando ele ainda não
            // era o dono. Só mantém a última posição conhecida fresca
            // para uma eventual promoção.
            if (m_ActivePointers.Contains(eventData.pointerId))
                m_PointerLastPositions[eventData.pointerId] = eventData.position;
        }

        public void OnDrag(PointerEventData eventData)
        {
            // Só o tiro arrasta; correr/pular/agachar ignoram drag.
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            if (!m_ActivePointers.Contains(eventData.pointerId))
                return;
            // Última posição de todo dedo (inclusive não-dono): é a
            // base sem salto se este dedo for promovido depois.
            m_PointerLastPositions[eventData.pointerId] = eventData.position;
            // Segundo dedo nunca gira enquanto o dono estiver abaixado.
            if (!m_HasFireDragOwner || eventData.pointerId != m_FireDragOwnerId)
                return;
            // Tiro cancelado por fora (morte/menu/slot/mochila/
            // personalização/despawn zeraram FireHeld) ou Down atrás de
            // menu/morto: este dedo não gira como se fosse câmera livre
            // nem reativa nada até levantar e tocar de novo. Rebasear a
            // origem evita salto se algo religar o hold com o dedo
            // ainda abaixado (o watchdog solta tudo no frame seguinte).
            if (!HudInputBridge.FireHeld)
            {
                m_FireDragOriginPosition = eventData.position;
                return;
            }

            float refPxPerScreenPx = RefPxPerScreenPx;
            Vector2 deltaScreenPx;
            if (!m_FireDragDeadZonePassed)
            {
                // Zona morta inicial, uma vez por posse do arrasto:
                // mede o deslocamento total desde a origem (recupera o
                // movimento pré-limiar do EventSystem) e, ao cruzar,
                // aplica só o excedente além dos 14px de referência —
                // sem pulo no primeiro giro. Depois de cruzada, nunca
                // rearma: voltar perto da origem ou inverter a direção
                // não cria ponto pegajoso no meio do rastreio.
                Vector2 totalScreenPx = eventData.position - m_FireDragOriginPosition;
                if (totalScreenPx.magnitude * refPxPerScreenPx <= FireDragDeadZoneRefPx)
                    return;
                m_FireDragDeadZonePassed = true;
                deltaScreenPx = totalScreenPx
                    - totalScreenPx.normalized * (FireDragDeadZoneRefPx / refPxPerScreenPx);
            }
            else
            {
                // Delta cru em px de tela desde o evento anterior, sem
                // escala própria, sem inversão, sem deltaTime e sem
                // clamp de ângulo — idêntico ao da área livre; a
                // conversão px→giro é uma só, rio abaixo.
                deltaScreenPx = eventData.delta;
            }
            if (deltaScreenPx.sqrMagnitude <= 0f)
                return;

            // Teto anti-pico por evento (glitch de sensor): clampa a
            // magnitude do delta aplicado a 150px de referência. O
            // excedente é descartado, não recuperado depois — flick
            // legítimo de polegar não precisa disso num evento só.
            float maxDeltaScreenPx = FireDragMaxDeltaRefPxPerEvent / refPxPerScreenPx;
            if (deltaScreenPx.magnitude > maxDeltaScreenPx)
                deltaScreenPx = deltaScreenPx.normalized * maxDeltaScreenPx;

            m_FireDragAccumulatedRefPx += deltaScreenPx * refPxPerScreenPx;
            ApplyFireVisualOffset();
            // Arbitragem do bridge: quem arrastar primeiro (área livre
            // ou botão de tiro) é dono do giro até levantar; segurar
            // atirando parado não reivindica posse (delta zero não
            // reivindica) e não bloqueia o outro dedo.
            HudInputBridge.TryAddLookDelta(
                HudInputBridge.LookSource.FireButton, eventData.pointerId, deltaScreenPx);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            // Rede de segurança do fim do arrasto (cancelamento pelo
            // sistema pode não trazer PointerUp): mesmo caminho de
            // remoção, idempotente — quem chegar primeiro remove, o
            // outro vira no-op. Só o tiro: nos demais botões o drag é
            // ignorado por completo, como antes.
            if (m_Kind != ActionButtonKind.FireHold)
                return;
            RemovePointer(eventData.pointerId);
        }

        /// <summary>
        /// Saída de um dedo (PointerUp de qualquer botão, EndDrag do
        /// tiro): remove do rastreio, libera/promove o arrasto do tiro
        /// e solta o hold só quando o último dedo sai — FireHeld com a
        /// mesma semântica de sempre.
        /// </summary>
        private void RemovePointer(int pointerId)
        {
            if (!m_ActivePointers.Remove(pointerId))
                return;
            m_PointerLastPositions.Remove(pointerId);

            if (m_Kind == ActionButtonKind.FireHold
                && m_HasFireDragOwner && pointerId == m_FireDragOwnerId)
            {
                // Libera a posse do giro e zera o deslocamento visual
                // antes de qualquer promoção: o dono soltou.
                ReleaseFireDragOwnership();
                // Promoção: outro dedo continua abaixado segurando o
                // tiro — ele assume o arrasto a partir da última
                // posição conhecida dele (sem salto; a zona morta vale
                // uma vez para a posse dele). Sem FireHeld (cancelado
                // por fora) ninguém assume: o watchdog solta o resto.
                if (m_ActivePointers.Count > 0 && HudInputBridge.FireHeld
                    && m_PointerLastPositions.TryGetValue(
                        m_ActivePointers[0], out Vector2 promotedBasePosition))
                {
                    BeginFireDragOwnership(m_ActivePointers[0], promotedBasePosition);
                }
            }

            if (m_ActivePointers.Count == 0)
                ReleaseHold();
            RefreshVisual();
        }

        /// <summary>Começa uma posse do arrasto do tiro (PointerDown do
        /// primeiro dedo ou promoção): origem na posição-base, zona
        /// morta armada e deslocamento visual zerado. A posse no bridge
        /// só é reivindicada no primeiro delta além da zona morta.</summary>
        private void BeginFireDragOwnership(int pointerId, Vector2 basePosition)
        {
            m_HasFireDragOwner = true;
            m_FireDragOwnerId = pointerId;
            m_FireDragOriginPosition = basePosition;
            m_FireDragDeadZonePassed = false;
            m_FireDragAccumulatedRefPx = Vector2.zero;
            ApplyFireVisualOffset();
        }

        /// <summary>Encerra a posse do arrasto do tiro liberando o giro
        /// no bridge (idempotente) e zerando o deslocamento visual.
        /// Chamado em todo fim de gesto: PointerUp/EndDrag do dono e
        /// ForceRelease (cena, disable, destroy, foco, pause e
        /// watchdogs) — posse vazada bloquearia a câmera livre.</summary>
        private void ReleaseFireDragOwnership()
        {
            if (m_HasFireDragOwner)
                HudInputBridge.ReleaseLook(
                    HudInputBridge.LookSource.FireButton, m_FireDragOwnerId);
            m_HasFireDragOwner = false;
            m_FireDragDeadZonePassed = false;
            m_FireDragAccumulatedRefPx = Vector2.zero;
            ApplyFireVisualOffset();
        }

        /// <summary>
        /// Feedback do arrasto: o disco não segue o dedo — só o filho
        /// Visual desloca no máximo 8px de referência na direção do
        /// arrasto acumulado além da zona morta (rampa 1:1 até o teto).
        /// A área de toque (este RectTransform) e a posição/escala
        /// salvas da personalização não mudam: o deslocamento é só o
        /// anchoredPosition do Visual, cuja base é zero, dividido pela
        /// escala do botão para o teto valer em px de referência mesmo
        /// com o botão ampliado na personalização.
        /// </summary>
        private void ApplyFireVisualOffset()
        {
            // Pode ser chamado do OnDestroy/ForceRelease com os filhos
            // já destruídos (ordem de destruição não é garantida).
            if (m_Visual == null)
                return;
            Vector2 offsetRefPx = Vector2.ClampMagnitude(
                m_FireDragAccumulatedRefPx, FireDragVisualMaxOffsetRefPx);
            float buttonScale = transform.localScale.x;
            if (buttonScale <= 0.0001f)
                buttonScale = 1f;
            m_Visual.anchoredPosition = offsetRefPx / buttonScale;
        }

        /// <summary>Solta o estado "segurar" deste botão (correr/agachar são
        /// alternados: soltar o dedo não desliga nenhum dos dois).</summary>
        private void ReleaseHold()
        {
            if (m_Kind == ActionButtonKind.FireHold)
                HudInputBridge.FireHeld = false;
        }

        /// <summary>
        /// Segurança: se o toque terminar sem PointerUp (HUD ocultado, app em
        /// segundo plano, botão desativado), não deixar atirar travado.
        /// </summary>
        private void ForceRelease()
        {
            // Arrasto do tiro: liberar a posse do giro (e zerar o
            // deslocamento visual) ANTES do retorno antecipado, para
            // nunca vazar dono fantasma no bridge — cobre cena,
            // OnDisable/OnDestroy, foco/pause e os watchdogs do Update
            // (CanvasGroup, EventSystem nulo, reset externo de
            // FireHeld), igual à liberação da área livre de câmera.
            if (m_Kind == ActionButtonKind.FireHold)
                ReleaseFireDragOwnership();
            m_PointerLastPositions.Clear();
            if (m_ActivePointers.Count == 0)
                return;
            m_ActivePointers.Clear();
            ReleaseHold();
            RefreshVisual();
        }

        private void OnEnable()
        {
            // Troca de cena: o EventSystem da cena antiga é destruído com o
            // estado dos ponteiros — o PointerUp de um dedo ainda abaixado
            // nunca chega, e o HUD (DontDestroyOnLoad) pode continuar
            // interativo na cena nova se já houver jogador local. Sem isto,
            // atirar ficava ligado para sempre. Soltar nos dois
            // eventos (unload da antiga e load da nova) é idempotente.
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ForceRelease();
        private void OnSceneUnloaded(Scene scene) => ForceRelease();

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            ForceRelease();
        }

        // Destruição com dedo abaixado (ex.: HUD reconstruído): o OnDisable
        // normalmente já soltou, mas não depender disso.
        private void OnDestroy() => ForceRelease();

        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) { ForceRelease(); CancelSprintOnPause(); } }
        private void OnApplicationPause(bool paused) { if (paused) { ForceRelease(); CancelSprintOnPause(); } }

        // App em segundo plano com o correr ligado: ao voltar, não retomar
        // corrida automática sem o jogador pedir de novo.
        private void CancelSprintOnPause()
        {
            if (m_Kind == ActionButtonKind.SprintToggle)
                HudInputBridge.SprintHeld = false;
        }

        private void Update()
        {
            if (IsPressed)
            {
                // O HudBootstrap oculta o HUD via CanvasGroup quando não há
                // jogador local; nesse caso um PointerUp pode nunca chegar.
                if (m_CanvasGroup == null)
                    m_CanvasGroup = GetComponentInParent<CanvasGroup>();
                if (m_CanvasGroup != null && !m_CanvasGroup.interactable)
                {
                    ForceRelease();
                    return;
                }

                // Sem EventSystem não há quem entregue o PointerUp (menu que
                // desativa o EventSystem com o HUD visível, transição de
                // cena): soltar em vez de prender o hold. Pressionado implica
                // que havia um EventSystem no PointerDown, então sumir é
                // sempre perda do toque, nunca estado normal.
                if (EventSystem.current == null)
                {
                    ForceRelease();
                    return;
                }

                // Reset externo do bridge (CoreInputHandler.OnNetworkDespawn
                // zera FireHeld na morte/despawn): o dedo continua rastreado
                // aqui, mas o hold já foi desligado lá. Sem sincronizar, o
                // botão ficava "pressionado" no visual e um segundo dedo não
                // reativava o hold (wasIdle falso). Soltar tudo: o próximo
                // toque fresco volta a funcionar. (O correr é alternado e
                // não entra aqui: reset externo só apaga o estado ativo,
                // sincronizado no visual abaixo.)
                if (m_Kind == ActionButtonKind.FireHold && !HudInputBridge.FireHeld)
                    ForceRelease();
            }

            // Reflete o estado agachado mesmo se ele mudar fora deste botão.
            if (m_Kind == ActionButtonKind.CrouchToggle &&
                m_LastCrouchState != HudInputBridge.CrouchToggled)
            {
                m_LastCrouchState = HudInputBridge.CrouchToggled;
                RefreshVisual();
            }

            // Idem correr: morte/cena/mochila/personalização/agachar podem
            // desligar SprintHeld fora daqui — o disco ativo tem que apagar
            // junto, senão mostra "correndo" parado.
            if (m_Kind == ActionButtonKind.SprintToggle &&
                m_LastSprintState != HudInputBridge.SprintHeld)
            {
                m_LastSprintState = HudInputBridge.SprintHeld;
                RefreshVisual();
            }

            // Idem exausto: stamina zerou/regenerou fora daqui (integração
            // publica SprintExhausted) — entrar/sair do pulso acompanha, e
            // enquanto exausto o pulso é reaplicado todo frame (único
            // botão, custo desprezível). unscaled: pulso de UI não congela
            // se o timeScale parar.
            if (m_Kind == ActionButtonKind.SprintToggle)
            {
                if (m_LastSprintExhausted != HudInputBridge.SprintExhausted)
                {
                    m_LastSprintExhausted = HudInputBridge.SprintExhausted;
                    RefreshVisual();
                }
                else if (HudInputBridge.SprintHeld && HudInputBridge.SprintExhausted
                    && !IsPressed)
                {
                    ApplyExhaustedPulse();
                }
            }
        }

        /// <summary>Respiração do disco exausto: alfa do fundo/ícone e
        /// escala oscilam juntos, sempre apagados vs. desligado/correndo.
        /// Só chamado exausto e sem dedo (pressionado tem feedback próprio
        /// e tocar o botão já desliga o toggle).</summary>
        private void ApplyExhaustedPulse()
        {
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            float phase = 0.5f + 0.5f * Mathf.Sin(
                Time.unscaledTime * (2f * Mathf.PI / ExhaustedPulsePeriodSeconds));
            m_Background.color = new Color(1f, 1f, 1f, Mathf.Lerp(
                ExhaustedBackgroundAlphaMin, ExhaustedBackgroundAlphaMax, phase));
            m_Icon.color = new Color(1f, 1f, 1f, Mathf.Lerp(
                ExhaustedIconAlphaMin, ExhaustedIconAlphaMax, phase));
            float scale = Mathf.Lerp(ExhaustedScaleMin, 1f, phase);
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>Feedback discreto: escurece e encolhe levemente ao pressionar, sem brilho.</summary>
        private void RefreshVisual()
        {
            // Pode ser chamado do OnDestroy/ForceRelease com os filhos já
            // destruídos (ordem de destruição não é garantida).
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            // Deslocamento visual do arrasto do tiro acompanha o estado
            // (zero fora do arrasto e nos demais botões).
            ApplyFireVisualOffset();
            bool pressed = IsPressed;
            bool crouchActive = m_Kind == ActionButtonKind.CrouchToggle && HudInputBridge.CrouchToggled;
            // Correr ligado E correndo de fato = mesmo disco claro do
            // agachar ativo: estado alternado legível de relance. Ligado
            // mas exausto (SprintExhausted) NÃO acende: disco normal
            // apagado pulsante (ApplyExhaustedPulse) — ver cabeçalho.
            // Exigir SprintHeld aqui também torna flag velha inofensiva
            // após resets que só desligam o toggle.
            bool sprintActive = m_Kind == ActionButtonKind.SprintToggle && HudInputBridge.SprintHeld;
            bool sprintExhausted = sprintActive && HudInputBridge.SprintExhausted;
            bool stateActive = crouchActive || (sprintActive && !sprintExhausted);

            m_Background.sprite = stateActive ? BackgroundActive : BackgroundNormal;
            if (sprintExhausted && !pressed)
            {
                // Valor inicial do pulso já neste frame (sem um frame
                // aceso na transição); o Update reaplica todo frame.
                ApplyExhaustedPulse();
                return;
            }
            m_Background.color = pressed
                ? new Color(0.72f, 0.72f, 0.72f, 1f)
                : Color.white;
            m_Icon.color = new Color(1f, 1f, 1f,
                pressed ? 0.85f : (stateActive ? 1f : 0.95f));
            float scale = pressed ? 0.94f : 1f;
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
