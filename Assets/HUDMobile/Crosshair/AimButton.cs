using System.Collections.Generic;
using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// Área de toque circular do botão de mira: só aceita o toque dentro do
    /// círculo (maior que o visual), sem roubar os cantos do quadrado — a
    /// área de arrastar a câmera continua livre ao redor do botão. Cópia
    /// local da mesma ideia do CircularHitImage da Frente 5
    /// (ActionButtons): cada frente é dona da sua pasta, sem dependência
    /// cruzada entre frentes.
    /// </summary>
    public sealed class AimCircularHitImage : Image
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
    /// FRENTE 4 — Botão de mira do HUD mobile (novo na fase 2; não existia).
    ///
    /// Visual: mesmo estilo dos botões de ação (Frente 5) — disco
    /// cinza-escuro semitransparente, contorno fino discreto, ícone branco
    /// de mira (anel + 4 traços + ponto, gerado por código), sem texto e sem
    /// neon. Ligado (mirando) usa a variante um passo mais clara do disco,
    /// a mesma leitura do agachar ativo; pressionado escurece e encolhe
    /// levemente, sem brilho.
    ///
    /// Posição/tamanho (px da referência 1672×941, y de cima): centro
    /// (1325, 700), disco visual Ø91 (igual ao pular; ~5,4% da largura,
    /// brief ~5%), área de toque circular Ø113 (visual + 22, como os demais
    /// botões). Fica no flanco esquerdo do conjunto de ações — à esquerda do
    /// atirar, acima do agachar, abaixo-esquerda do correr — alcançável pelo
    /// polegar direito sem tirar o esquerdo do joystick: toca para mirar e o
    /// mesmo polegar desliza para atirar/câmera. Conferido contra a
    /// geometria medida dos vizinhos (centros/toques da Frente 5): vãos
    /// entre círculos de TOQUE de ~27px (correr), ~14,5px (agachar, o
    /// menor), ~69px (atirar) e ~145px (pular) — nenhuma sobreposição,
    /// nenhum botão rouba toque do outro, e a faixa entre eles continua da
    /// câmera. Longe do inventário rápido (borda direita ~1077 na
    /// referência; vão horizontal de ~192px, e o toque do botão termina
    /// 184,5px acima da base contra 104px do topo do inventário — nem em
    /// x ele encosta) e do minimapa (topo-direita; o topo do toque fica a
    /// 297,5px da base).
    /// Ancorado no canto inferior direito da área segura (âncora 1,0,
    /// deslocamento em px de referência), igual aos botões de ação: o
    /// conjunto é rígido em qualquer proporção/notch, sem deformar.
    ///
    /// RESPONSIVIDADE auditada por cálculo (CanvasScaler do Core: ref
    /// 1672×941, match 0,5 ⇒ escala = sqrt((W/1672)·(H/941))): como mira e
    /// vizinhos são todos rígidos no mesmo canto da safe area, vãos e
    /// margens em px de canvas são os da referência em QUALQUER proporção
    /// — margem do toque à direita da safe area 290,5px, à base 184,5px
    /// (visual 301,5/195,5): o botão nunca sai da área segura, e notch/
    /// barra de gesto só deslocam o conjunto inteiro. O que muda é a
    /// escala e a posição relativa: 16:9 (1920×1080, canvas 1672×941)
    /// centro a 79,3%W/74,4%H, toque Ø130px de tela (6,8%W), visual Ø104
    /// (5,4%W); 19,5:9 (2340×1080, canvas 1846×852) 81,2%W/71,7%H, toque
    /// Ø143 (6,1%W), visual Ø115 (4,9%W); 20:9 (2400×1080, canvas
    /// 1870×841) 81,4%W/71,4%H, toque Ø145 (6,0%W), visual Ø117 (4,9%W);
    /// 4:3 (1600×1200, canvas 1448×1086) 76,0%W/77,8%H, toque Ø125
    /// (7,8%W), visual Ø101 (6,3%W) — no 4:3, o caso mais apertado, a
    /// borda esquerda do toque fica a 72,1%W, com ~87px de canvas até a
    /// borda direita do inventário (mais os 80,5px verticais acima dele).
    /// Toque físico nos celulares 19,5:9/20:9: Ø143–145px de tela ≈
    /// 9mm ≈ 57dp a ~405ppi, acima dos 48dp recomendados.
    ///
    /// PERSONALIZAÇÃO (Frente 7): o elemento tem nome/id estável
    /// <see cref="ElementId"/> = "AimButton", filho DIRETO do root do HUD,
    /// pivot central (0,5/0,5), tamanho = área de toque (Ø113) com os filhos
    /// "Visual" (Ø91) e "Icon" centrados — arrastar = mudar o
    /// anchoredPosition dele, redimensionar = mudar o localScale (ou o
    /// sizeDelta) dele, que escala toque+visual+ícone juntos. Este código
    /// NUNCA reaplica posição/tamanho em runtime, então o layout salvo pela
    /// Frente 7 não é sobrescrito. É o único elemento chamado "AimButton" na
    /// hierarquia do HUD.
    ///
    /// Lógica: toque ALTERNADO (toggle) — ver HudAimState para o porquê
    /// (polegar direito livre para atirar/câmera mirando). Só o primeiro
    /// dedo alterna; dedos extras sobre o botão não invertem de novo.
    /// Multitoque: cada pointerId é rastreado aqui e o EventSystem entrega
    /// os demais dedos a joystick/câmera/atirar normalmente — mirar +
    /// joystick + câmera + atirar ao mesmo tempo funciona, e o estado
    /// ligado não depende de dedo nenhum continuar pressionado (sem toque
    /// preso possível: soltar, cancelar, deslizar para fora ou perder o
    /// PointerUp só limpa o rastreio de dedos, nunca prende nem solta a
    /// mira por acidente).
    ///
    /// Desligamento automático honesto: trocar para slot sem arma
    /// (HudInputBridge.SelectedSlot != 3 — kit/energético/granada), ser
    /// eliminado/sem vida, ficar SEM jogador local (despawn/desconexão/
    /// fim de sessão sem descarregar a cena), abrir o menu/pause
    /// (GameManager.IsGameplayInputAllowed falso — mesma semântica de
    /// mochila/personalização) ou descarregar a cena desliga a mira;
    /// desativar este botão também (sem botão, o jogador não teria como
    /// desligar). Toque atrás do menu não alterna a mira (o HUD segue
    /// tocável atrás dele). Voltar para a arma ou fechar o menu NÃO
    /// religa sozinho: mirar é decisão do jogador, um toque.
    /// </summary>
    public sealed class AimButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>Nome/id estável do elemento na hierarquia (Frente 7: arrastar/redimensionar).</summary>
        public const string ElementId = "AimButton";

        // Geometria em px de referência (1672×941); o CanvasScaler escala.
        public const float ReferenceCenterX = 1325f;      // centro na referência, x da esquerda
        public const float ReferenceCenterYFromTop = 700f; // centro na referência, y de cima
        public const float VisualDiameter = 91f;           // disco visível (= pular)
        public const float TouchDiameter = 113f;           // toque circular (visual + 22)

        private const float IconFraction = 0.62f; // ícone em fração do disco

        private RectTransform m_Visual;
        private Image m_Background;
        private Image m_Icon;

        private readonly List<int> m_ActivePointers = new List<int>();
        private CanvasGroup m_CanvasGroup;

        // Mesmos discos dos botões de ação (valores calibrados por medição de
        // pixel pela Frente 5 — ver ActionButton): normal cinza-azulado
        // semitransparente com contorno fino; ativo um passo mais claro e
        // fechado, mesma espessura, sem brilho/neon.
        private static Sprite s_BackgroundNormal;
        private static Sprite s_BackgroundActive;
        private static Sprite s_IconSprite;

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
                    s_BackgroundActive = HudTheme.MakeCircleSprite(192,
                        new Color(0.32f, 0.38f, 0.46f, 0.86f),
                        new Color(1f, 1f, 1f, 0.50f), 2.2f);
                return s_BackgroundActive;
            }
        }

        /// <summary>
        /// Ícone branco de mira gerado por código (sem asset): anel fino +
        /// 4 traços radiais (cima/baixo/esquerda/direita) atravessando o anel
        /// + ponto central (só o ícone do botão; o HUD não desenha mira
        /// no centro da tela — lá fica só a mira do template).
        /// SDF com anti-aliasing de ~1px, coordenadas normalizadas.
        /// </summary>
        private static Sprite IconSprite
        {
            get
            {
                if (s_IconSprite != null) return s_IconSprite;
                const int size = 256;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Coordenadas centradas, -0,5..0,5.
                    float u = (x + 0.5f) / size - 0.5f;
                    float v = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v);

                    // Anel: raio 0,34, espessura 0,045.
                    float d = Mathf.Abs(r - 0.34f) - 0.0225f;
                    // Ponto central: raio 0,055.
                    d = Mathf.Min(d, r - 0.055f);
                    // 4 traços: cápsulas nos eixos, do raio 0,17 ao 0,46,
                    // meia-espessura 0,026 (atravessam o anel dos dois lados).
                    d = Mathf.Min(d, SegmentDistance(u, v, 0.17f, 0f, 0.46f, 0f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, -0.17f, 0f, -0.46f, 0f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, 0f, 0.17f, 0f, 0.46f) - 0.026f);
                    d = Mathf.Min(d, SegmentDistance(u, v, 0f, -0.17f, 0f, -0.46f) - 0.026f);

                    float alpha = Mathf.Clamp01(0.5f - d * size);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
                tex.SetPixels(px);
                tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                s_IconSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f), 100f);
                return s_IconSprite;
            }
        }

        private static float SegmentDistance(float px, float py,
            float ax, float ay, float bx, float by)
        {
            float abx = bx - ax, aby = by - ay;
            float t = Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby)
                / (abx * abx + aby * aby));
            float dx = px - (ax + abx * t), dy = py - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Monta o botão como filho direto do <paramref name="root"/> (área
        /// segura), ancorado no canto inferior direito dela. Só a área de
        /// toque circular é raycastTarget (fundo e ícone não), então o toque
        /// fora do círculo continua indo para a câmera.
        /// </summary>
        public static AimButton Create(RectTransform root)
        {
            var cornerOffset = new Vector2(
                ReferenceCenterX - 1672f, 941f - ReferenceCenterYFromTop);
            RectTransform rt = HudTheme.RectAt(root, ElementId,
                new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(TouchDiameter, TouchDiameter), cornerOffset);

            var hit = rt.gameObject.AddComponent<AimCircularHitImage>();
            hit.color = Color.clear; // invisível; só recebe o toque
            hit.raycastTarget = true;

            RectTransform visual = HudTheme.RectAt(rt, "Visual",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(VisualDiameter, VisualDiameter), Vector2.zero);
            Image background = HudTheme.AddImage(visual, BackgroundNormal, Color.white);

            float iconSize = VisualDiameter * IconFraction;
            RectTransform iconRt = HudTheme.RectAt(visual, "Icon",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(iconSize, iconSize), Vector2.zero);
            Image iconImage = HudTheme.AddImage(iconRt, IconSprite,
                new Color(1f, 1f, 1f, 0.95f));
            iconImage.preserveAspect = true;

            var button = rt.gameObject.AddComponent<AimButton>();
            button.m_Visual = visual;
            button.m_Background = background;
            button.m_Icon = iconImage;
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

            // Só o primeiro dedo alterna: um segundo dedo caindo sobre o
            // botão (ex.: apoiando para atirar) não desliga a mira, e
            // segurar não repete o toggle. Com menu/pause aberto o toque
            // é só rastreado (visual) e não alterna nada — o HUD continua
            // tocável atrás do menu; como a transição ocioso→pressionado
            // é consumida aqui, segurar o dedo através do fechamento do
            // menu também não alterna, exige toque novo.
            if (wasIdle && GameManager.IsGameplayInputAllowed)
                HudAimState.Toggle();
            RefreshVisual();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // Soltar NÃO desliga a mira (toggle): só limpa o rastreio do
            // dedo. Deslizar para fora e soltar longe, ou cancelamento do
            // toque pelo sistema, cai neste mesmo caminho (o
            // InputSystemUIInputModule entrega o PointerUp a quem recebeu o
            // PointerDown) — sem toque preso.
            m_ActivePointers.Remove(eventData.pointerId);
            RefreshVisual();
        }

        /// <summary>Esquece os dedos rastreados (não mexe no estado de mira).</summary>
        private void ForgetPointers()
        {
            if (m_ActivePointers.Count == 0) return;
            m_ActivePointers.Clear();
            RefreshVisual();
        }

        private void OnEnable()
        {
            HudAimState.AimingChanged += OnAimingChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            RefreshVisual();
        }

        private void OnDisable()
        {
            HudAimState.AimingChanged -= OnAimingChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            ForgetPointers();
            // Botão desativado/destruído não pode deixar a mira ligada: sem
            // ele o jogador não tem como desligar, o Update abaixo para de
            // vigiar slot/morte e o handler de sceneUnloaded acabou de ser
            // desassinado — o zoom da Frente 8 ficaria preso. Idempotente
            // com o Reset do OnSceneUnloaded (SetAiming sem mudança é
            // no-op). O HudBootstrap não desativa o botão (só CanvasGroup),
            // então isto não interfere no uso normal.
            HudAimState.Reset();
        }

        private void OnDestroy() => ForgetPointers();

        private void OnAimingChanged(bool aiming) => RefreshVisual();

        private void OnSceneUnloaded(Scene scene)
        {
            // Troca de cena (menu/lobby/outra partida): não carregar a mira
            // ligada para a cena seguinte — o zoom da Frente 8 ficaria preso
            // sem jogador. O toque que ligou já era da cena anterior.
            ForgetPointers();
            HudAimState.Reset();
        }

        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) ForgetPointers(); }
        private void OnApplicationPause(bool paused) { if (paused) ForgetPointers(); }

        private void Update()
        {
            // Desligamento automático: sem arma equipada, eliminado/sem
            // vida, SEM jogador local ou com menu/pause aberto, não há o
            // que mirar — desliga em vez de deixar o zoom preso (abrir o
            // menu mirando e voltar ainda mirando era o bug: o template
            // suprime o input, mas o estado de mira sobrevivia). (Não
            // religa ao voltar para a arma, ao renascer nem ao fechar o
            // menu; ver cabeçalho.)
            //
            // O caso "sem jogador local" é o que faltava (auditoria de
            // responsividade/estado): morte normal não despawna (só
            // IsActive cai, e isto desliga), mas despawn/desconexão/fim de
            // sessão SEM descarregar a cena deixava State nulo ⇒
            // "eliminated" falso e, com slot 3, a mira seguia ligada no
            // vazio. No respawn/nova partida o botão aparecia ativo e a
            // botão ativo, mas o template nascia sem mirar e o
            // HudAimIntegrator só age na borda do evento (janela de retry
            // de 2s já vencida): estado preso/dessincronizado até o
            // jogador alternar duas vezes. Mesma semântica do
            // ActionButtonsStateGuard da Frente 5 (ausente ou morto zera),
            // incluindo vida <= 0 com max > 0 (0/0 = stats ainda não
            // inicializados no spawn, não é morte).
            if (HudAimState.Aiming)
            {
                bool noPlayer = !HudLocalPlayer.Exists;
                var localState = HudLocalPlayer.State;
                bool eliminated = localState != null && !localState.IsActive;
                HudLocalPlayer.GetHealth(out float health, out float maxHealth);
                bool dead = maxHealth > 0f && health <= 0f;
                if (noPlayer || eliminated || dead
                    || !GameManager.IsGameplayInputAllowed
                    || HudInputBridge.SelectedSlot != 3)
                    HudAimState.SetAiming(false);
            }

            // Watchdogs do rastreio de dedos (o toggle já foi aplicado no
            // PointerDown; isto só evita o visual "pressionado" eterno se o
            // PointerUp nunca chegar): HUD ocultado pelo HudBootstrap via
            // CanvasGroup, ou EventSystem sumido no meio do toque.
            if (!IsPressed) return;
            if (m_CanvasGroup == null)
                m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            if ((m_CanvasGroup != null && !m_CanvasGroup.interactable)
                || EventSystem.current == null)
                ForgetPointers();
        }

        /// <summary>
        /// Feedback discreto, sem brilho: mirando = disco um passo mais
        /// claro (leitura do agachar ativo) e ícone em branco cheio;
        /// pressionado = escurece e encolhe levemente, como os demais botões.
        /// </summary>
        private void RefreshVisual()
        {
            // Pode ser chamado do OnEnable antes do Create preencher os
            // campos (AddComponent dispara OnEnable na hora), ou do
            // OnDestroy com os filhos já destruídos.
            if (m_Background == null || m_Icon == null || m_Visual == null)
                return;
            bool pressed = IsPressed;
            bool aiming = HudAimState.Aiming;

            m_Background.sprite = aiming ? BackgroundActive : BackgroundNormal;
            m_Background.color = pressed
                ? new Color(0.72f, 0.72f, 0.72f, 1f)
                : Color.white;
            m_Icon.color = new Color(1f, 1f, 1f, aiming ? 1f : 0.95f);
            float scale = pressed ? 0.94f : 1f;
            m_Visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
