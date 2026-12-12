using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using Origem.HudMobile.Crosshair;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Tela "Personalizar HUD" (Frente 7, fase 2): a engrenagem abre um editor
    /// em tela cheia sobre o próprio HUD — cada controle aparece na posição
    /// real, com uma alça de contorno para arrastar e, no elemento
    /// selecionado, uma alça de canto + sliders de tamanho e de opacidade.
    /// Todos os controles visíveis personalizáveis são movíveis,
    /// redimensionáveis e têm opacidade própria. A mira central fica FORA
    /// do sistema (correção do Fabio, 2026-12-11): sem alça, sem seleção,
    /// sem sliders — sempre no centro exato da tela, com tamanho e
    /// opacidade padrão do HUD. O painel de opções pode
    /// ser minimizado num ícone pequeno para liberar a área atrás dele, sem
    /// perder a edição. Salvar persiste via <see cref="HudLayoutStore"/> e o
    /// layout vale no jogo; Cancelar desfaz; Restaurar padrão volta todos
    /// aos lugares/tamanhos originais e a 100% de opacidade (confirmado no
    /// Salvar).
    ///
    /// Sem editar os módulos das outras frentes: os elementos são localizados
    /// por nome/caminho (<see cref="HudElementCatalog"/>), a posição/tamanho
    /// originais são capturados na primeira descoberta e o layout é aplicado
    /// como offset em anchoredPosition + escala em localScale. As âncoras
    /// originais não mudam, então resolução/proporção/safe area continuam
    /// sendo tratadas como cada frente desenhou.
    ///
    /// FASE 3 (layout novo): como a base é capturada na descoberta de cada
    /// sessão e os ids são estáveis, o layout salvo antigo vira offset
    /// sobre a nova posição de cada elemento (minimapa superior esquerdo,
    /// HP centralizado etc.) sem migração nenhuma, e "Restaurar padrão"
    /// (offset zero) devolve exatamente o layout novo. Elementos novos
    /// (fileira de armas, botão da mochila) são adotados pela redescoberta
    /// periódica quando as frentes pousarem; id que deixar de existir fica
    /// inerte (sem alça, layout salvo ignorado) até sair do catálogo.
    ///
    /// A partida NÃO pausa (é multiplayer; pausar o relógio local
    /// dessincronizaria o cliente). Enquanto o editor está aberto, um fundo
    /// que reivindica os toques + a desativação temporária dos componentes
    /// de entrada do HUD (joystick/botões/câmera/slots, restaurados ao
    /// fechar) garantem que arrastar um controle não anda/atira/gira a
    /// câmera, e um toque já em curso é solto ao abrir. O CanvasGroup do HUD
    /// (raiz, do HudBootstrap) não é tocado.
    ///
    /// OPACIDADE por elemento: um CanvasGroup PRÓPRIO em cada elemento
    /// (criado por esta frente; nenhum módulo põe CanvasGroup no elemento em
    /// si — só o bootstrap na raiz e o KillFeed nas linhas filhas, que
    /// multiplicam normalmente). CanvasGroup em vez de tingir Graphics
    /// porque os módulos animam a cor/alpha dos próprios gráficos (mira,
    /// linhas do histórico, botões pressionados) e o grupo multiplica sem
    /// brigar. Cuidado: joystick/botões/mira/câmera leem
    /// GetComponentInParent&lt;CanvasGroup&gt;() esperando o grupo RAIZ
    /// (interactable/blocksRaycasts = HUD visível ou não); com um grupo no
    /// próprio elemento eles acham o nosso primeiro, então espelhamos
    /// interactable/blocksRaycasts do grupo raiz nos nossos a cada frame
    /// (SyncAlphaGroups) — o comportamento que eles enxergam não muda, e a
    /// área de toque continua a mesma qualquer que seja a opacidade.
    ///
    /// ALPHA × SUB-CANVAS (minimapa, sub-canvases dinâmicos): o alpha
    /// do grupo raiz NÃO atravessa um Canvas aninhado — só vale o
    /// grupo no próprio elemento. Sem espelho, o minimapa (Canvas
    /// próprio via HudTheme.AddDynamicCanvas) vazaria nos menus:
    /// moldura/fundo/véu/"N" desenhados sobre o menu, pois o
    /// SetMapShown da view só desliga RawImage/contornos/seta. A
    /// correção é delegada: alvo com HudDynamicCanvas recebe a
    /// opacidade salva em ElementAlpha e o componente mantém
    /// group.alpha = opacidade × raiz × ancestrais (LateUpdate dele,
    /// escrita só na transição; setter aplica na hora). Alvo com
    /// Canvas próprio mas SEM o componente (Canvas estrangeiro) cai
    /// no espelho daqui: opacidade salva × alpha raiz em ApplyAlpha/
    /// SyncAlphaGroups. Alvo sem Canvas próprio não é multiplicado
    /// em nenhum caminho: ele já herda o alpha raiz pela hierarquia
    /// e multiplicar de novo daria alpha ao quadrado. A opacidade
    /// salva (Current.Alpha, slider) nunca é alterada pelo espelho —
    /// menu/jogo só muda o produto aplicado.
    ///
    /// RE-CLAMP NÃO DESTRUTIVO (tela menor/safe area menor que a do
    /// layout salvo): o clamp de abertura/resize só desloca o elemento
    /// VISUALMENTE para dentro da área segura (DisplayClampShift, em
    /// unidades de anchoredPosition); Current.Offset — o layout lógico
    /// que Salvar persiste — não é tocado. Abrir o editor numa tela
    /// menor e tocar Salvar/Cancelar sem mover nada devolve exatamente
    /// o layout salvo, e voltar à tela maior restaura as posições
    /// originais. O deslocamento visual só vira layout do usuário
    /// quando ele de fato move o elemento (arrasto adota o clamp como
    /// ponto de partida, sem salto) ou define a posição
    /// programaticamente (SetElementLayout/reflow da fileira);
    /// mexer só em tamanho/opacidade NÃO adota a posição clampada.
    /// A mira ("crosshair") nem entra nas entradas: mesmo se um dia
    /// voltar ao catálogo, Init a ignora e toda API pública a rejeita.
    ///
    /// PISO EFETIVO NA PRÉVIA (grupo×slot): escala/opacidade do grupo
    /// (inventário rápido) multiplicam as de cada slot aninhado, então
    /// baixar o grupo na edição não pode deixar o produto abaixo do
    /// piso efetivo do HudLayoutStore. Quem é aplicado na tela é uma
    /// cópia de prévia (PreviewLayout: SanitizeEffective com
    /// alpha/escala ATUAIS, ainda não salvos, do grupo); o Current do
    /// slot NÃO é elevado/mutado por isso — slider e layout lógico
    /// seguem com o valor do jogador, subir o grupo de volta devolve
    /// o slot exatamente ao valor dele e Cancelar não tem o que
    /// desfazer no slot. Reaplicar o grupo reaplica os slots em
    /// cascata (ApplyEntry), p/ a prévia acompanhar o grupo na hora.
    /// P/ isso valer de ponta a ponta, Current/snapshot nascem SEMPRE
    /// do layout LÓGICO salvo (HudLayoutStore.GetSaved), nunca do
    /// efetivo (Get): carregar o slot já elevado e depois Salvar
    /// regravaria a elevação como se fosse escolha do jogador,
    /// destruindo o valor dele mesmo sem tocar no slot.
    ///
    /// SALVAR/CANCELAR SEM VAZAR INPUT: fechar (qualquer caminho
    /// DIRETO neste controlador, sem depender da fachada — Salvar,
    /// Cancelar, Toggle, auto-fechar por desconexão no Update,
    /// OnDisable) encerra o gesto de redimensionar em curso e adota
    /// o par canônico HudAimState.Reset() (fonte da mira + evento,
    /// sai do ADS) + HudInputBridge.ResetActionInput (reset atômico
    /// da ponte: tiro/mira/corrida/Move/look+posse do giro; agachar,
    /// que é postura, fica) ANTES e DEPOIS de religar os produtores
    /// — dedo ainda abaixado sobre Salvar/Cancelar, ou escrita de
    /// OnEnable na religação, não vira tiro/movimento/look no jogo.
    /// Arrastar/
    /// redimensionar pela alça com o editor já fechado é no-op, p/
    /// um gesto capturado não editar depois do Cancelar. Produtor
    /// de input que nasce com o editor aberto é desligado na
    /// redescoberta periódica (Update), sem perder a lista dos já
    /// desligados que o fechar religa. Open/Close diretos têm trava
    /// de transição própria (m_Transitioning): chamada reentrante
    /// de assinante de AimingChanged durante o reset não inverte a
    /// borda nem religa produtor com o editor aberto.
    /// </summary>
    public sealed partial class HudCustomizeController : MonoBehaviour
    {
        private sealed class Entry
        {
            public HudElementDefinition Def;
            public RectTransform Target;
            public Vector2 BaseAnchoredPos;
            public Vector3 BaseScale = Vector3.one;
            public HudElementLayout Current;
            public HudElementLayout Snapshot;
            // Deslocamento SÓ visual do re-clamp (tela/safe area menor):
            // somado ao anchoredPosition na aplicação, nunca gravado em
            // Current nem persistido. Zero = elemento já cabia na área.
            public Vector2 DisplayClampShift;
            // Usuário moveu este elemento nesta sessão (arrasto, posição
            // programática ou reflow): aí o clamp pode materializar em
            // Current.Offset, pois a posição já é escolha dele. Limpo ao
            // abrir/fechar o editor e ao recarregar o layout salvo.
            public bool PositionEdited;
            public CanvasGroup AlphaGroup;
            // Estado do CanvasGroup/HudDynamicCanvas ANTES da
            // primeira escrita desta frente neste alvo: se o alvo
            // virar mira (renomeado/reparentado) e for desadotado,
            // DetachTarget devolve exatamente isto — grupo criado
            // por nós é removido, grupo pré-existente volta ao
            // alpha/interactable/blocksRaycasts originais e o
            // ElementAlpha dinâmico idem. Sem capturar, o detach
            // forçava alpha 1/interactable/blocks true e deixava
            // na mira um grupo nosso bloqueando raycast p/ sempre.
            public CanvasGroup AlphaGroupCapturedFor;
            public bool AlphaGroupOwned;
            public float BaseAlphaGroupAlpha = 1f;
            public bool BaseAlphaGroupInteractable = true;
            public bool BaseAlphaGroupBlocksRaycasts = true;
            public HudDynamicCanvas DynamicCanvasCapturedFor;
            public float BaseDynamicElementAlpha = 1f;
            // Canvas próprio do alvo (ex.: minimapa), resolvido
            // preguiçosamente em OwnCanvasOf: com ele, o alpha raiz não
            // é herdado e precisa ser espelhado. DynamicCanvas é o
            // espelho oficial (produto com todos os ancestrais); sem
            // ele, vale o espelho de reserva opacidade × raiz daqui.
            public Canvas OwnCanvas;
            public HudDynamicCanvas DynamicCanvas;
            public RectTransform Handle;
            public Image HandleFill;
            public Image HandleOutline;
            public GameObject HandleLabel;
            public Text HandleLabelText;
            public GameObject ResizeGrip;
            public bool Found => Target != null;
        }

        // Botões circulares cuja área de toque pode se sobrepor ao ampliar
        // (vão pular×atirar é de só ~4,6u na referência): o editor avisa.
        private static readonly string[] CircularButtonIds =
        {
            "fire-button", "jump-button", "crouch-button", "sprint-button",
            "aim-button",
        };

        // Card da arma principal × fileira de secundárias/punho, empilhados
        // no canto superior direito (pivô 1,1 nos dois; padrão auditado:
        // card 360×113 com topo a 20u e base a 133u do topo, fileira
        // 360×115 com topo a 143u — vão de 10u). Escalar o card cresce
        // para baixo a partir do pivô, então acima de ~109% a base dele
        // invade o topo da fileira (que desenha e recebe toque por cima):
        // sobreposição involuntária, corrigida pelo reflow de
        // SetElementScale. Sobreposição intencional por arrasto continua
        // permitida — só é avisada pelo detector do overlay.
        private const string AmmoMeterId = "ammo-meter";
        private const string WeaponRowId = "weapon-row";
        private const float WeaponCardRowGap = 10f;

        // Único aninhamento grupo×slot do catálogo (espelha o
        // ParentIdOf/ChildIdsOf privados do HudLayoutStore — manter em
        // sincronia se outro surgir): a escala/opacidade do inventário
        // rápido multiplicam as dos 3 slots, então a prévia deles é
        // limitada pelo piso efetivo em PreviewLayout.
        private const string QuickInventoryId = "quick-inventory";
        private static readonly string[] QuickInventorySlotIds =
        {
            "slot-medkit", "slot-energy", "slot-grenade",
        };

        // Componentes de entrada do HUD desligados só enquanto o editor está
        // aberto (por nome de tipo, sem depender das outras frentes). O
        // OnDisable de cada um solta toques em curso e zera o bridge.
        // Fase 3: botão da mochila e slots da fileira de armas entram aqui
        // pelos nomes de tipo prováveis, caso as frentes 1/5 usem handler
        // de ponteiro próprio em vez de Button (se usarem Button, a regra
        // geral de SetGameplayInputEnabled já desliga; nome que não
        // existir é inofensivo).
        private static readonly string[] GameplayInputTypeNames =
        {
            "VirtualJoystick", "ActionButton", "AimButton", "CameraDragArea",
            "BackpackButton", "BotaoMochila", "WeaponRowButton",
            "WeaponSlotButton", "BackpackDragItem",
            // Produtores reais sem Button: toque do slot rápido (usa o
            // item no PointerDown), trava do soco desarmado (religa
            // FireHeld no soltar/Update) e arrasto de item da mochila
            // (handoff mochila -> personalização com gesto em curso).
            // Desligar roda o OnDisable de cada um (esquece dedos,
            // encerra a trava, cancela o arrasto); o fechar religa.
            // Guardas/canceladores (JoystickTouchGuard,
            // BackpackPointerDownInputCanceller) ficam FORA: eles só
            // cancelam input, desligá-los abriria o vazamento.
            "QuickSlotTap", "UnarmedPunchGate", "BackpackDraggable",
        };

        private RectTransform m_Root;
        private CanvasGroup m_RootGroup;
        private readonly List<Entry> m_Entries = new List<Entry>();
        private readonly Dictionary<string, Entry> m_ById =
            new Dictionary<string, Entry>();
        private readonly List<Behaviour> m_DisabledWhileOpen =
            new List<Behaviour>();
        private readonly Vector3[] m_Corners = new Vector3[4];

        private string m_SelectedId;
        // Tamanho da raiz segura já re-clampado / visto no frame
        // anterior: mudança estável (rotação, safe area, janela menor)
        // dispara um re-clamp visual de todos os elementos.
        private Vector2 m_ClampedRootSize;
        private Vector2 m_SeenRootSize;
        private float m_NextRediscover;
        private float m_NextLocalPlayerCheck;

        // Estado do gesto de redimensionar pela alça de canto.
        private string m_ResizeId;
        private float m_ResizeStartDistance;
        private float m_ResizeStartScale;

        // Transição de abertura/fechamento em curso neste controlador
        // (caminho direto, sem a trava s_Transitioning da fachada):
        // assinante de AimingChanged que chame Open/Close/Toggle de
        // forma síncrona durante o reset de entrada/saída não inverte
        // a transição — sem isto, um Open reentrante no reset do
        // Close abriria o editor e o finally do Close religaria os
        // produtores com o editor aberto (e vice-versa).
        private bool m_Transitioning;
        // Transição em curso é de ABERTURA (distingue da de fechar
        // p/ a adoção da mochila e p/ o OnDisable: entrega durante
        // a abertura, ainda com IsOpen falso, é adoção com editor
        // abrindo — não entrega tardia p/ religar; entrega durante
        // o fechar, já com IsOpen falso, é tardia e religa em
        // quarentena). DisabledWhileOpening: HUD desligado de
        // forma síncrona durante a abertura (inclusive ANTES de
        // IsOpen subir, quando o OnDisable não tinha sessão p/
        // descartar) — a abertura aborta no fim da quarentena em
        // vez de deixar editor aberto em componente desligado,
        // com produtor preso e sem Update p/ auto-fechar.
        private bool m_Opening;
        private bool m_DisabledWhileOpening;
        // Abertura abortando (HUD desligado no meio dela): a
        // quarentena de saída já está religando os produtores,
        // então entrega da mochila que chegue de forma síncrona
        // durante ela é entrega TARDIA (religa em quarentena),
        // não adoção p/ um editor que não vai abrir — adotar
        // aqui desligava o item depois da religação e ele
        // ficava sem dono com o editor fechado.
        private bool m_AbortingOpen;

        public bool IsOpen { get; private set; }
        public string SelectedId => m_SelectedId;

        /// <summary>
        /// Painel de opções minimizado num ícone pequeno (só com o editor
        /// aberto; cada abertura começa com o painel expandido). Minimizar
        /// não perde edição nem seleção: as alças continuam utilizáveis e
        /// reabrir o painel mostra tamanho/opacidade do selecionado como
        /// estavam.
        /// </summary>
        public bool PanelMinimized { get; private set; }

        /// <summary>Ids do catálogo ainda não encontrados na hierarquia.</summary>
        public List<string> MissingElementIds
        {
            get
            {
                var missing = new List<string>();
                foreach (Entry e in m_Entries)
                    if (!e.Found) missing.Add(e.Def.Id);
                return missing;
            }
        }

        /// <summary>
        /// Apaga o layout salvo sob todos os aliases conhecidos da
        /// mira (mesma família que <see cref="IsCrosshairId"/>
        /// rejeita: crosshair/reticle/reticulo/mira/mirinha/
        /// aimpoint/cross-hair/sight/scope/optic/red-dot, com
        /// separador e diminutivo).
        /// Lista ÚNICA p/ Init e ResetSavedLayout: antes o reset só
        /// purgava mirinha/aim-point/mi-ra e um resíduo
        /// "aimpoint"/"cross-hair"/"mira" sobrevivia ao restaurar,
        /// contra o que o próprio comentário prometia. O botão de
        /// mirar ("aim-button") não entra em purga nenhuma.
        /// </summary>
        private static void PurgeLegacyCrosshairAliases()
        {
            HudLayoutStore.PurgeLegacyCrosshairLayout();
            foreach (string alias in new[]
            {
                // Mesma lista nominal da loja (CrosshairIds do
                // HudLayoutStore, que PurgeLegacyCrosshairLayout já
                // apaga com variantes de caixa): repetir aqui mantém
                // as duas listas alinhadas alias a alias — antes
                // faltavam reticule(s)/aimpoints e os
                // player-/container de crosshair/mira/sight, e só a
                // purga da loja os alcançava.
                "crosshair", "player-crosshair", "crosshair-container",
                "reticle", "player-reticle", "reticle-container",
                "reticles", "reticulo", "reticulos",
                "reticula", "reticulas", "retícula", "retículas",
                "player-reticula", "reticula-container",
                "reticule", "reticules", "player-reticule",
                "reticule-container",
                "mira", "miras", "player-mira", "mira-container",
                "mirinha", "mirinhas", "mi-ra",
                "player-mirinha", "mirinha-container",
                "mira-central", "central-mira",
                "crosshairs", "cross-hair", "cross-hairs",
                "xhair", "xhairs", "x-hair", "x-hairs",
                "player-xhair", "xhair-container",
                // Sinônimos da lista nominal da loja (idem
                // FlatHasCrosshairTerm): resíduo salvo sob eles
                // também sai nominalmente no restaurar.
                "aimdot", "aimdots", "aim-dot", "aim-dots",
                "centerdot", "centerdots", "center-dot",
                "centredot", "centredots", "centre-dot",
                "graticule", "graticules", "graticula", "graticulas",
                "crosswire", "crosswires", "cross-wire", "cross-wires",
                "sightline", "sightlines", "sight-line", "sight-lines",
                "mirilla", "mirillas", "mirino", "mirinos",
                "aimpoint", "aimpoints", "aim-point",
                "sight", "sights", "player-sight", "sight-container",
                "gunsight", "gunsights", "gun-sight", "gun-sights",
                "player-gunsight", "gunsight-container",
                "iron-sight", "iron-sights",
                "ironsight", "ironsights",
                "player-ironsight", "ironsight-container",
                // Mira/acessório de arma (mesma lista nominal da
                // loja): resíduo salvo sob scope/optic/red-dot
                // também sai nominalmente. "escopeta"/"telescope"/
                // "microscope"/"optical" não entram: não são a mira.
                "scope", "scopes", "scoped", "optic", "optics",
                "reddot", "reddots", "red-dot",
                // Leet/símbolo/partida: resíduo sob a grafia
                // disfarçada também sai nominalmente (nunca é lido
                // — IsCrosshairId rejeita —, mas não fica p/ trás).
                "m1ra", "mir@", "mir1nha", "cr0sshair",
                "retic1e", "@impoint", "s1ght", "si-ght",
                "guns1ght", "$ight", "s!ght", "s|ght",
                "si+ght", "sig#t", "sigh+",
            })
                HudLayoutStore.PurgeLegacyLayout(alias);
        }

        internal void Init(RectTransform root)
        {
            // Init reentrante (assinante síncrono de uma transição)
            // ou duplicada no mesmo controlador duplicaria entradas/
            // overlay e partiria o dono do bloqueio de input em
            // dois; a construção legítima é uma só, em controlador
            // novo (a fachada destrói o órfão e cria outro).
            if (m_Transitioning || m_Entries.Count > 0) return;
            // A mira central não é personalizável (correção do Fabio):
            // apaga resíduo salvo sob qualquer alias dela antes de ler
            // layout algum, p/ nunca ser aplicado — mira sempre no
            // centro, tamanho e opacidade padrão do HUD.
            PurgeLegacyCrosshairAliases();
            // Id removido na fase 3 (SlotArma do inventário rápido não
            // existe mais; a fileira de armas assumiu a troca).
            HudLayoutStore.PurgeLegacyLayout("slot-weapon");
            m_Root = root;
            m_RootGroup = root != null
                ? root.GetComponentInParent<CanvasGroup>() : null;
            foreach (HudElementDefinition def in HudElementCatalog.All)
            {
                // Mira nunca movível: nem vira entrada (sem alça, sem
                // seleção, sem clamp), mesmo se voltar ao catálogo.
                if (IsCrosshairId(def.Id)) continue;
                var entry = new Entry
                {
                    Def = def,
                    // LÓGICO salvo, não o efetivo: a elevação do piso
                    // grupo×slot é só da cópia de prévia (PreviewLayout);
                    // nascer do Get faria o próximo Salvar materializar
                    // a elevação no slot (ver resumo da classe).
                    Current = HudLayoutStore.GetSaved(def.Id),
                };
                entry.Snapshot = entry.Current;
                m_Entries.Add(entry);
                m_ById[def.Id] = entry;
            }
            BuildOverlay();
            // Sem clamp aqui: na construção o layout do canvas ainda não
            // assentou e os limites calculados poderiam deslocar
            // visualmente um elemento válido. O re-clamp (visual, não
            // destrutivo) vale na abertura do editor, em toda edição e
            // quando o tamanho da raiz assenta/muda (LateUpdate).
            RefreshElements(clamp: false);
            foreach (Entry e in m_Entries) ApplyEntry(e, clamp: false);
            SelectElement("joystick");
            // Overlay destruído já na construção (callback da
            // seleção): não lança aqui — o OpenCore reconstrói
            // pelo SyncHandles antes de ativar.
            if (m_Overlay != null)
                m_Overlay.gameObject.SetActive(false);
        }

        // ---------- abertura/fechamento ----------

        public void Open()
        {
            // Componente desligado/HUD inativo: abrir aqui
            // desligaria os produtores sem Update/LateUpdate p/
            // auto-fechar/sincronizar e sem OnDisable posterior
            // (já estava desligado) — editor preso atrás de um
            // overlay inativo. Quem abre de verdade (engrenagem,
            // handoff da mochila) está ativo.
            if (IsOpen || m_Root == null || m_Transitioning ||
                !isActiveAndEnabled) return;
            m_Transitioning = true;
            m_Opening = true;
            m_DisabledWhileOpening = false;
            try
            {
                OpenCore();
            }
            catch
            {
                // Abertura quebrou depois de IsOpen/overlay (ex.:
                // SetPanelMinimized/SyncHandles lançando antes da
                // quarentena): editor aberto nunca fica com produtor
                // de gameplay vivo atrás do overlay nem latch de
                // tiro/mira/Move/look — desliga + zera antes de a
                // exceção seguir. Quebrou antes de abrir (IsOpen
                // falso) sem nada adotado: nada é tocado, o toque
                // do jogo continua. Mas entrega da mochila adotada
                // de forma síncrona durante a abertura (antes de
                // IsOpen subir) já desligou produtores e pôs na
                // lista: com o editor fechado eles voltam em
                // quarentena, senão ficam desligados sem dono.
                if (IsOpen || m_DisabledWhileOpen.Count > 0)
                {
                    try
                    {
                        QuarantineProducerToggle(enabled: !IsOpen);
                    }
                    catch (Exception quarantineEx)
                    {
                        // A falha da quarentena não mascara a da
                        // abertura (quem chamou precisa da causa
                        // original); ela fica registrada à parte.
                        Debug.LogError("[HudMobile] Quarentena da " +
                            "abertura que falhou também falhou: " +
                            quarantineEx);
                    }
                }
                throw;
            }
            finally
            {
                m_Transitioning = false;
                m_Opening = false;
                m_DisabledWhileOpening = false;
                m_AbortingOpen = false;
            }
        }

        private void OpenCore()
        {
            // Sessão nova: nenhum gesto de redimensionar sobrevive de
            // uma sessão anterior e nenhum elemento foi movido ainda,
            // então o re-clamp abaixo é só visual para todos.
            m_ResizeId = null;
            foreach (Entry e in m_Entries) e.PositionEdited = false;
            RefreshElementsCore();
            // Canvas já estável: garante tudo VISUALMENTE dentro da área
            // segura (layout salvo em tela maior, por exemplo) sem tocar
            // em Current — o snapshot é o layout lógico salvo, e
            // Salvar/Cancelar sem mover nada o preserva intacto.
            foreach (Entry e in m_Entries) ApplyEntry(e, clamp: true);
            foreach (Entry e in m_Entries) e.Snapshot = e.Current;
            IsOpen = true;
            // Overlay destruído com o editor fechado (ou por
            // callback síncrono da redescoberta/aplicação acima):
            // o SetActive direto lançava com IsOpen já true e a
            // abertura morria no catch com produtor desligado e
            // sem painel até o próximo LateUpdate. Reconstrói
            // pelo SyncHandles (que já põe o overlay ativo, por
            // último e com alças/painel) em vez de dereferenciar
            // o morto.
            if (m_Overlay == null)
            {
                SyncHandles();
            }
            else
            {
                m_Overlay.gameObject.SetActive(true);
                m_Overlay.SetAsLastSibling();
            }
            SetPanelMinimizedCore(false);
            // Sai da mira e solta entradas em curso antes de desativar
            // os componentes e de novo depois (QuarantineProducerToggle:
            // reset, desliga, reset — cada passo tentado mesmo se o
            // anterior lançar, p/ editor aberto nunca ficar com
            // produtor de gameplay vivo atrás do overlay nem latch).
            QuarantineProducerToggle(enabled: false);
            // HUD desligado de forma síncrona durante o reset (assinante
            // de AimingChanged): o OnDisable já descartou a sessão e
            // religou os produtores. Com IsOpen falso, um Close
            // posterior seria no-op, então devolve qualquer entrada
            // restante em quarentena e aborta a abertura; a próxima
            // abertura começa do zero.
            if (!IsOpen || m_DisabledWhileOpening)
            {
                // Desligado antes de IsOpen subir: o OnDisable não
                // descartou sessão nenhuma e a abertura seguiu —
                // desfaz aqui (overlay fora, produtores religados
                // em quarentena) p/ não sobrar editor aberto em
                // componente desligado. m_AbortingOpen antes de
                // qualquer callback síncrono daqui: entrega da
                // mochila durante a religação é tardia e religa
                // em quarentena, não adota p/ editor que abortou.
                m_AbortingOpen = true;
                IsOpen = false;
                PanelMinimized = false;
                if (m_Overlay != null)
                    m_Overlay.gameObject.SetActive(false);
                QuarantineProducerToggle(enabled: true);
                return;
            }
            if (m_SelectedId == null || !m_ById.ContainsKey(m_SelectedId))
                SelectElementCore("joystick");
            SyncHandles();
            UpdateCluster();
            Debug.Log("[HudMobile] Personalizar HUD aberto. Elementos: " +
                      (m_Entries.Count - MissingElementIds.Count) + "/" +
                      m_Entries.Count +
                      (MissingElementIds.Count > 0
                          ? " (faltando: " + string.Join(", ", MissingElementIds) + ")"
                          : ""));
        }

        /// <summary>Fecha o editor. save=true persiste; false desfaz as edições.</summary>
        public void Close(bool save)
        {
            if (!IsOpen || m_Transitioning) return;
            m_Transitioning = true;
            try
            {
                CloseCore(save);
            }
            finally
            {
                m_Transitioning = false;
            }
        }

        private void CloseCore(bool save)
        {
            // Gesto de redimensionar morre com a sessão: dedo capturado
            // pela alça não continua editando depois do Salvar/Cancelar
            // (ResizeToPointer também exige IsOpen, defesa em dobro).
            m_ResizeId = null;
            // Fim da sessão ANTES de reaplicar: no Cancelar, o re-clamp
            // da restauração tem de ser visual — com PositionEdited
            // ainda ligado ele materializaria no offset do snapshot.
            foreach (Entry e in m_Entries) e.PositionEdited = false;
            // Salvar/Cancelar que lança no meio (PlayerPrefs, aplicar
            // o snapshot, assinante de Changed) NÃO pode pular a
            // quarentena: o finally fecha o editor, religa os
            // produtores e zera a ponte mesmo assim — sem isto o
            // editor ficava "aberto" com produtor desligado e latch
            // de tiro/mira vivo, e nenhum Close posterior o alcançava
            // se IsOpen já tivesse caído. A exceção segue p/ quem
            // chamou depois da quarentena.
            Exception first = null;
            try
            {
                if (save)
                {
                    // Current é o layout lógico: elemento só re-clampado
                    // visualmente (tela menor, sem o usuário mover) grava o
                    // offset original, não o encolhido para esta tela; e
                    // slot elevado só na prévia pelo piso grupo×slot grava
                    // o valor do jogador, não o elevado. Snapshot acompanha
                    // o salvo p/ nenhum caminho posterior (OnDisable,
                    // reabertura) tratar o layout novo como descartável.
                    // Item que lança (assinante de Changed) não abandona
                    // os demais: salvar metade e deixar a outra metade
                    // como edição viva p/ a próxima abertura fotografar
                    // como baseline seria pior que a exceção em si.
                    foreach (Entry e in m_Entries)
                    {
                        try
                        {
                            HudLayoutStore.Set(e.Def.Id, e.Current);
                            e.Snapshot = e.Current;
                        }
                        catch (Exception ex)
                        {
                            if (first == null) first = ex;
                        }
                    }
                    try { HudLayoutStore.Save(); }
                    catch (Exception ex) { if (first == null) first = ex; }
                }
                else
                {
                    foreach (Entry e in m_Entries)
                    {
                        e.Current = e.Snapshot;
                        try
                        {
                            // clamp visual: no jogo o elemento continua
                            // dentro da área segura desta tela, sem
                            // gravar o shift. Um que lança não deixa os
                            // seguintes com a edição descartada aplicada.
                            ApplyEntry(e, clamp: true);
                        }
                        catch (Exception ex)
                        {
                            if (first == null) first = ex;
                        }
                    }
                }
                // Salva também no Cancelar: o volume mexido na tela já foi
                // aplicado e não faz parte do layout descartado.
                try { PlayerPrefs.Save(); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            finally
            {
                IsOpen = false;
                PanelMinimized = false;
                // Esconder o overlay lançando não pula a quarentena
                // abaixo (produtor desligado/latch p/ trás, sem Close
                // posterior p/ alcançar: IsOpen já caiu).
                Exception overlayEx = null;
                try
                {
                    if (m_Overlay != null)
                        m_Overlay.gameObject.SetActive(false);
                }
                catch (Exception ex) { overlayEx = ex; }
                // Quarentena da saída (caminho direto: Salvar/Cancelar,
                // Toggle e auto-fechar do Update caem aqui, sem depender
                // da fachada): HudAimState.Reset() + ResetActionInput
                // ANTES de religar os produtores (watchdog deles vê o
                // latch zerado e esquece o dedo que tocou
                // Salvar/Cancelar) e DEPOIS também (escrita de OnEnable
                // na religação não sobrevive). O finally garante religar
                // + reset final mesmo se um assinante de AimingChanged
                // lançar no primeiro reset — fechar nunca deixa produtor
                // desligado para trás. O dedo ainda abaixado sobre o HUD
                // não atira, anda, mira nem gira a câmera até um toque
                // novo de verdade.
                try { QuarantineProducerToggle(enabled: true); }
                catch (Exception ex)
                {
                    if (overlayEx == null) overlayEx = ex;
                }
                // A exceção do salvar/cancelar vem primeiro: a do
                // finally (overlay/quarentena) não a mascara.
                if (first == null) first = overlayEx;
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
            Debug.Log("[HudMobile] Personalizar HUD fechado (" +
                      (save ? "layout salvo" : "edições descartadas") + ").");
        }

        /// <summary>
        /// Alterna direto no controlador (sem a fachada): abrir e
        /// fechar descartando passam pela mesma quarentena de
        /// Open/Close — HudAimState.Reset() + ResetActionInput antes
        /// e depois de desligar/religar os produtores.
        /// </summary>
        public void Toggle()
        {
            if (IsOpen) Close(save: false);
            else Open();
        }

        /// <summary>
        /// Minimiza o painel de opções num ícone pequeno no topo-centro (ou
        /// reabre o painel), para mover controles para a área que o painel
        /// ocupava. Só visual: edição, seleção e alças não mudam. Uso
        /// programático (Frente 8): Open(); SetPanelMinimized(true/false).
        /// </summary>
        public void SetPanelMinimized(bool minimized)
        {
            // Assinante síncrono da transição não minimiza/reabre o
            // painel no meio do abrir/fechar (a abertura começa
            // expandida e o fechar já zera o estado).
            if (m_Transitioning) return;
            SetPanelMinimizedCore(minimized);
        }

        private void SetPanelMinimizedCore(bool minimized)
        {
            PanelMinimized = minimized && IsOpen;
            // Cada passo tentado mesmo se o anterior lançar: painel
            // escondido sem o ícone de reabrir aparecer (ou o
            // inverso) deixaria o editor sem Salvar/Cancelar
            // alcançável até o próximo SyncHandles. A primeira
            // exceção segue p/ quem chamou no fim.
            Exception first = null;
            try
            {
                if (m_Cluster != null)
                    m_Cluster.gameObject.SetActive(!PanelMinimized);
            }
            catch (Exception ex) { first = ex; }
            try
            {
                if (m_MinimizedIcon != null)
                    m_MinimizedIcon.gameObject.SetActive(PanelMinimized);
            }
            catch (Exception ex) { if (first == null) first = ex; }
            try
            {
                // Ícone/painel acima das alças já neste frame (sem
                // esperar o próximo SyncHandles): minimizar com um
                // controle na área do painel mostra o ícone inteiro
                // e clicável.
                EnsurePanelOnTop();
                if (!PanelMinimized) UpdateCluster();
            }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Botão "Restaurar padrão": volta todos os elementos ao lugar e
        /// tamanho originais na prévia; só persiste ao tocar em Salvar
        /// (Cancelar desfaz também a restauração).
        /// </summary>
        public void RestoreDefaultsPreview()
        {
            // Reset no meio de uma transição (assinante síncrono do
            // reset de mira/Changed durante Open/Close) corromperia
            // o salvar/cancelar em curso: ignorado, como Open/Close
            // reentrantes. Fora de transição, comportamento igual.
            if (m_Transitioning) return;
            if (!IsOpen) { ResetSavedLayout(); return; }
            // Gesto de redimensionar em curso morre no restaurar:
            // dedo ainda na alça de canto não reaplica a escala
            // antiga (m_ResizeStartScale) por cima do padrão recém
            // restaurado no próximo movimento.
            m_ResizeId = null;
            // Primeiro o estado de TODOS, depois aplicar todos: um
            // ApplyEntry que lança no meio não deixa metade no
            // padrão e metade na edição (e o Salvar gravaria essa
            // mistura como se fosse o restaurar).
            foreach (Entry e in m_Entries)
            {
                e.Current = HudElementLayout.Default;
                // Restaurar não é mover: numa tela menor o padrão é só
                // re-clampado visualmente e o Salvar grava o padrão
                // exato (chaves apagadas), não o padrão deslocado.
                e.PositionEdited = false;
            }
            ApplyAllCollectingFirst();
        }

        /// <summary>
        /// Aplica todas as entradas tentando cada uma mesmo se uma
        /// lançar, ressincroniza alças/painel no fim de qualquer
        /// jeito e relança a primeira exceção. É o fecho comum dos
        /// resets/recarregamentos: estado lógico já trocado p/
        /// todos antes, então a falha de um não vira mistura.
        /// </summary>
        private void ApplyAllCollectingFirst()
        {
            Exception first = null;
            foreach (Entry e in m_Entries)
            {
                try { ApplyEntry(e, clamp: true); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            try { SyncHandles(); }
            catch (Exception ex) { if (first == null) first = ex; }
            try { UpdateCluster(); }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>Restaura o padrão já persistindo (uso programático/testes).</summary>
        public void ResetSavedLayout()
        {
            if (m_Transitioning) return;
            // Mesmo fim de gesto do restaurar na prévia: reset com
            // dedo na alça não é desfeito pelo arrasto em curso.
            m_ResizeId = null;
            HudLayoutStore.ResetAll(HudElementCatalog.Ids);
            // Reset também apaga resíduo da mira (nunca item: nem
            // "mirinha"/"aimpoint"/"cross-hair" sobrevivem a um
            // restaurar) e do id aposentado — sem tocar no botão de
            // mirar, que o ResetAll acima já voltou ao padrão como
            // controle comum.
            PurgeLegacyCrosshairAliases();
            HudLayoutStore.PurgeLegacyLayout("slot-weapon");
            HudLayoutStore.Save();
            // Estado de todos antes de aplicar (ver
            // RestoreDefaultsPreview): a loja já foi resetada, um
            // ApplyEntry que lança não pode deixar entrada com o
            // Current antigo p/ o próximo Salvar regravar por cima
            // do reset.
            foreach (Entry e in m_Entries)
            {
                e.Current = HudElementLayout.Default;
                e.Snapshot = e.Current;
                e.PositionEdited = false;
            }
            ApplyAllCollectingFirst();
        }

        /// <summary>
        /// Recarrega e reaplica o layout salvo (fora do editor; com ele
        /// aberto, só reaplica a prévia atual com clamp).
        /// </summary>
        public void ApplySavedLayout()
        {
            if (m_Transitioning) return;
            RefreshElements();
            if (!IsOpen)
            {
                // Lógico salvo (GetSaved) de todos antes de aplicar:
                // quem aplica o piso efetivo na tela é a prévia do
                // ApplyEntry; o efetivo (Get) aqui materializaria
                // no Salvar. Com o editor aberto, só reaplica a
                // prévia atual (re-clamp visual: recarregar numa
                // tela menor não encolhe o layout gravado).
                foreach (Entry e in m_Entries)
                {
                    e.Current = HudLayoutStore.GetSaved(e.Def.Id);
                    e.PositionEdited = false;
                }
            }
            ApplyAllCollectingFirst();
        }

        // ---------- edição (UI e uso programático da Frente 8) ----------

        public void SelectElement(string elementId)
        {
            // Seleção no meio da transição (assinante síncrono)
            // ressincronizaria alças/painel sobre estado pela
            // metade; a abertura seleciona pelo núcleo interno.
            if (m_Transitioning) return;
            SelectElementCore(elementId);
        }

        private void SelectElementCore(string elementId)
        {
            if (IsCrosshairId(elementId) || elementId == null ||
                !m_ById.ContainsKey(elementId)) return;
            m_SelectedId = elementId;
            SyncHandles();
            UpdateCluster();
        }

        public bool TryGetLayout(string elementId, out HudElementLayout layout)
        {
            layout = HudElementLayout.Default;
            if (IsCrosshairId(elementId) || elementId == null ||
                !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            // Layout lógico (o que Salvar grava), sem o shift visual do
            // re-clamp desta tela.
            layout = e.Current;
            return true;
        }

        /// <summary>
        /// Define offset+escala de um elemento e aplica na hora, preservando
        /// a opacidade atual dele. Com persist=true (padrão) também grava no
        /// <see cref="HudLayoutStore"/>. Id fora do catálogo (ex.:
        /// "crosshair", a mira central não personalizável) devolve false e
        /// nada é aplicado.
        /// </summary>
        public bool SetElementLayout(string elementId, Vector2 offset, float scale,
            bool persist = true)
        {
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            return SetElementLayout(elementId, offset, scale,
                e.Current.Alpha, persist);
        }

        /// <summary>Define offset+escala+opacidade de um elemento e aplica na hora.</summary>
        public bool SetElementLayout(string elementId, Vector2 offset, float scale,
            float alpha, bool persist = true)
        {
            // Edição no meio da transição (assinante síncrono)
            // entraria no salvar/cancelar em curso ou viraria
            // baseline da abertura: recusada, como Open/Close
            // reentrantes.
            if (m_Transitioning || IsCrosshairId(elementId) ||
                elementId == null ||
                !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            e.Current = HudLayoutStore.Sanitize(
                new HudElementLayout(offset, scale, alpha));
            // Posição definida explicitamente: o clamp dela é do
            // chamador e pode materializar, como antes.
            e.PositionEdited = true;
            bool openBefore = IsOpen;
            ApplyEntry(e, clamp: true);
            // Fechou/abriu de forma síncrona durante a aplicação
            // (assinante): persistir/sincronizar agora gravaria
            // sobre a sessão já encerrada (snapshot restaurado).
            if (IsOpen != openBefore) return true;
            if (persist)
            {
                HudLayoutStore.Set(elementId, e.Current);
                HudLayoutStore.Save();
                e.Snapshot = e.Current;
            }
            SyncHandles();
            UpdateCluster();
            return true;
        }

        /// <summary>
        /// Move um elemento por um delta em px de canvas de referência.
        /// Devolve false para id fora do catálogo (a mira central, por
        /// exemplo, não é personalizável e nunca sai do centro da tela).
        /// </summary>
        public bool DragElementBy(string elementId, Vector2 canvasDelta)
        {
            if (m_Transitioning || IsCrosshairId(elementId) ||
                elementId == null ||
                !m_ById.TryGetValue(elementId, out Entry e) || !e.Found)
                return false;
            // Primeiro arrasto numa tela menor: adota o shift visual
            // como ponto de partida (sem salto a partir da posição
            // fora da tela) — a partir daqui a posição é do usuário e
            // o clamp pode materializar nela.
            AdoptDisplayClamp(e);
            e.Current.Offset += canvasDelta / ParentScaleRelativeToRoot(e.Target);
            bool openBefore = IsOpen;
            ApplyEntry(e, clamp: true);
            if (IsOpen != openBefore) return true;
            SyncHandles();
            UpdateCluster();
            return true;
        }

        /// <summary>
        /// Define a escala (0,60–1,60) de um elemento, com clamp de tela.
        /// Escalar o card da arma principal ("ammo-meter") dispara o
        /// reflow condicional da fileira ("weapon-row") logo abaixo dele
        /// (<see cref="ReflowWeaponRowBelowCard"/>): é o caminho do slider
        /// de tamanho e da alça de canto, então a correção aparece como
        /// prévia no editor e o Cancelar a desfaz junto com a escala
        /// (snapshot da abertura restaurado em Close — o reflow só mexe no
        /// Current da fileira, nunca no snapshot). Arrastar continua sem
        /// reflow: sobreposição intencional por arrasto é permitida e só
        /// avisada pelo detector do overlay.
        /// </summary>
        public bool SetElementScale(string elementId, float scale)
        {
            if (m_Transitioning || IsCrosshairId(elementId) ||
                elementId == null ||
                !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            // Só tamanho: NÃO adota o shift visual do re-clamp — quem
            // só redimensiona numa tela menor não grava a posição
            // encolhida; o clamp recalcula o shift para o novo tamanho.
            e.Current.Scale = HudLayoutStore.Sanitize(
                new HudElementLayout(e.Current.Offset, scale)).Scale;
            bool openBefore = IsOpen;
            ApplyEntry(e, clamp: true);
            // Cancelar síncrono durante a aplicação restaurou o
            // snapshot: o reflow depois dele moveria a fileira por
            // fora do cancelar e a próxima abertura o fotografaria
            // como baseline.
            if (IsOpen != openBefore) return true;
            if (elementId == AmmoMeterId) ReflowWeaponRowBelowCard(e);
            SyncHandles();
            UpdateCluster();
            return true;
        }

        /// <summary>
        /// Reflow condicional absoluto card×fileira ao escalar o card:
        /// se os retângulos (já escalados e com clamp, em coordenadas da
        /// raiz) se cruzam na horizontal e o topo da fileira está a menos
        /// do vão padrão (10u) da base do card, empurra a fileira para
        /// baixo exatamente o necessário para o topo dela ficar em
        /// baseDoCard + 10u. O alvo é ABSOLUTO (calculado da base atual
        /// do card a cada chamada), nunca um incremento acumulado:
        /// repetir a mesma escala não empurra de novo (o topo já está no
        /// alvo e a condição não dispara) e arrastar o slider de 100%
        /// até 160% termina no mesmo lugar que saltar direto a 160%.
        /// Só empurra, nunca puxa de volta: encolher o card depois não
        /// sobe a fileira (quem desfaz é o Cancelar; quem volta ao
        /// empilhado padrão é o Restaurar padrão). Fileira arrastada
        /// para cima do card (topo acima do topo do card) ou sem cruzar
        /// na horizontal não é tocada — aí a sobreposição é escolha do
        /// jogador e o detector do overlay avisa. Se o empurrão passar
        /// da área segura, o clamp da fileira a segura dentro da tela e
        /// uma sobreposição residual também cai no aviso do detector.
        /// </summary>
        private void ReflowWeaponRowBelowCard(Entry card)
        {
            if (!card.Found || m_Root == null) return;
            if (!m_ById.TryGetValue(WeaponRowId, out Entry row) || !row.Found)
                return;
            BoundsInRoot(card, out Vector2 cardMin, out Vector2 cardMax);
            BoundsInRoot(row, out Vector2 rowMin, out Vector2 rowMax);
            // Cruzamento horizontal de verdade (encostar na borda não é
            // sobreposição e não precisa de vão vertical).
            if (cardMin.x >= rowMax.x || rowMin.x >= cardMax.x) return;
            // Fileira (quase) toda acima do card: arrasto intencional,
            // não é o empilhado padrão — não puxa para baixo através
            // do card. (Coordenadas da raiz: y cresce para cima, então
            // topo = max.y e base = min.y.)
            if (rowMax.y > cardMax.y) return;
            float desiredRowTopY = cardMin.y - WeaponCardRowGap;
            // Já há vão suficiente (inclui o caso de já ter sido
            // empurrada para o alvo): nada a fazer — em particular,
            // encolher o card nunca sobe a fileira de volta.
            if (rowMax.y <= desiredRowTopY + 0.01f) return;
            float shiftY = desiredRowTopY - rowMax.y; // negativo: desce
            // O empurrão é posição nova da fileira (persiste no Salvar,
            // como antes): adota antes o shift visual dela, senão o
            // delta calculado sobre o retângulo visual cairia sobre o
            // offset lógico fora da tela e a fileira saltaria.
            AdoptDisplayClamp(row);
            row.Current.Offset += new Vector2(0f,
                shiftY / ParentScaleRelativeToRoot(row.Target));
            ApplyEntry(row, clamp: true);
        }

        /// <summary>
        /// Define a opacidade (0,15–1,0) de um elemento e aplica na hora —
        /// é o que o slider "Opacidade" faz no elemento selecionado. Como o
        /// tamanho, é prévia enquanto o editor está aberto: persiste no
        /// Salvar e o Cancelar desfaz. Com persist=true grava já no
        /// <see cref="HudLayoutStore"/> (uso programático da Frente 8).
        /// </summary>
        public bool SetElementAlpha(string elementId, float alpha,
            bool persist = false)
        {
            if (m_Transitioning || IsCrosshairId(elementId) ||
                elementId == null ||
                !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            e.Current.Alpha = HudLayoutStore.Sanitize(
                new HudElementLayout(e.Current.Offset, e.Current.Scale, alpha)).Alpha;
            // Só opacidade: reaplica com o re-clamp visual recalculado,
            // sem adotar a posição clampada (ver SetElementScale).
            bool openBefore = IsOpen;
            ApplyEntry(e, clamp: true);
            if (IsOpen != openBefore) return true;
            if (persist)
            {
                HudLayoutStore.Set(elementId, e.Current);
                HudLayoutStore.Save();
                e.Snapshot = e.Current;
            }
            SyncHandles();
            UpdateCluster();
            return true;
        }

        /// <summary>Opacidade atual (prévia ou salva) do elemento; 1 se desconhecido.</summary>
        public float GetElementAlpha(string elementId)
        {
            return !IsCrosshairId(elementId) && elementId != null &&
                   m_ById.TryGetValue(elementId, out Entry e)
                ? e.Current.Alpha : 1f;
        }

        internal void DragElementByScreenDelta(string elementId, Vector2 screenDelta)
        {
            // Arrasto de alça só com o editor aberto: gesto capturado
            // que sobreviva ao Salvar/Cancelar não edita por trás.
            // (DragElementBy público segue programático, p/ testes.)
            if (!IsOpen || m_Transitioning) return;
            Canvas canvas = m_Root != null
                ? m_Root.GetComponentInParent<Canvas>() : null;
            float scaleFactor = canvas != null && canvas.scaleFactor > 0f
                ? canvas.scaleFactor : 1f;
            DragElementBy(elementId, screenDelta / scaleFactor);
        }

        internal void BeginResize(string elementId, PointerEventData eventData)
        {
            if (!IsOpen || m_Transitioning || IsCrosshairId(elementId))
                return;
            SelectElement(elementId);
            if (!IsOpen || m_Transitioning) return;
            if (!m_ById.TryGetValue(elementId, out Entry e) || !e.Found) return;
            m_ResizeId = elementId;
            m_ResizeStartScale = e.Current.Scale;
            m_ResizeStartDistance = Mathf.Max(1f,
                Vector2.Distance(PointerInRoot(eventData), ElementCenterInRoot(e)));
        }

        internal void ResizeToPointer(string elementId, PointerEventData eventData)
        {
            if (!IsOpen || m_Transitioning || IsCrosshairId(elementId) ||
                m_ResizeId != elementId ||
                !m_ById.TryGetValue(elementId, out Entry e) || !e.Found)
                return;
            float distance = Vector2.Distance(
                PointerInRoot(eventData), ElementCenterInRoot(e));
            SetElementScale(elementId,
                m_ResizeStartScale * distance / m_ResizeStartDistance);
        }

        // Únicas palavras com "mira" permitidas: o BOTÃO de mirar e
        // derivados (mesma whitelist do catálogo/loja/alças/fachada).
        private static readonly string[] MiraAllowedWords =
        {
            "mirar", "mirando", "mirada", "miradas",
            "mirante", "mirantes", "mirador", "miradores",
        };

        /// <summary>
        /// A mira central nunca é personalizável/movível (correção do
        /// Fabio): id rejeitado em toda a API, mesmo se um dia voltar
        /// ao catálogo — sempre no centro, tamanho/opacidade padrão.
        /// Mesma regra de token do catálogo (HudElementCatalog), não
        /// só os aliases históricos: termo inequívoco colado entre
        /// separadores ou num token maior ("cross-hair", "CrossHair",
        /// "crosshaircontainer", "myreticle", "reticulocentral",
        /// "aim-point": comparados no texto só-alfanumérico), "mira"/
        /// "mirinh" em qualquer trecho do texto plano fora da
        /// whitelist do botão ("mi-ra", "mirinha", "miracentral"),
        /// "reddot" colado e token inteiro "sight(s)"/"scope(s)"/
        /// "scoped"/"optic(s)" — inclusive partido entre tokens
        /// vizinhos ("si-ght", "sigh-t") e com dígito-disfarce
        /// ("s1ght", "51ght", "5ight"), que antes escapavam daqui
        /// (o plano colado não procura "sight"/"scope"/"optic"
        /// soltos p/ "insight"/"oversight"/"ins-ight"/"escopeta"/
        /// "telescope"/"microscope"/"optical" passarem — scope/
        /// optic colados só nos compostos de HUD do catálogo/loja
        /// (scope-button, optic-slot...) — e o token guardava o
        /// dígito cru). Dígito/símbolo disfarçado de letra conta
        /// como a letra (0=o, 1=i/l, 3=e, 4=a, 5=s, 6/9=g, 7=t/l,
        /// @=a, $=s, !=i/l, +=t, €=e, |=i/l, (=c, #=h: "m1ra",
        /// "mir@", "cr0sshair", "retic1e" — o 1 é i E l conforme a
        /// posição, então "r3t1c1e" também é reticle —, "@impoint",
        /// "6unsight"); símbolo também pode ser só separador
        /// ("cross+hair" continua crosshair). Grafia disfarçada não
        /// quebra o token: largura cheia, zero-width, acento
        /// combinante/pré-composto, homóglifo cirílico/grego/
        /// armênio/copta/cherokee, small caps/IPA/modificador,
        /// letra matemática/cercada do plano suplementar e letra
        /// ambígua que imita duas latinas (μ=m/u em "μira" e
        /// "gμnsight", υ/у=u/y, р/ρ=p/r, с/ς=c/s, х/χ=x/h, н=h/n,
        /// ν=v/n) — ver NormalizeIdText/CharMatchesAlias. Sem isto
        /// um alias disfarçado que furasse o catálogo viraria
        /// entrada aqui (e alvo sob ancestral disfarçado seria
        /// adotado em FindElement) e o clamp/alpha moveria a mira,
        /// ainda que a alça dela nascesse inerte. O botão de mirar
        /// ("aim-button", "mirar", "BotaoMirar", "mirada") NÃO
        /// entra: é controle comum personalizável, em qualquer
        /// grafia ("m1rar" idem).
        /// </summary>
        private static bool IsCrosshairId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return false;
            elementId = NormalizeIdText(elementId);
            // Termos colados: separador/camelCase não disfarça.
            var flatBuilder = new StringBuilder(elementId.Length);
            for (int i = 0; i < elementId.Length; i++)
                if (char.IsLetterOrDigit(elementId[i]) ||
                    IsLeetSymbol(elementId[i]))
                    flatBuilder.Append(NormalizeGluedChar(elementId[i]));
            string flat = flatBuilder.ToString();
            if (FlatHasCrosshairTerm(flat)) return true;
            // Dígito/símbolo INSERIDO no meio do termo
            // ("cross2hair", "mi2ra", "mi1ra", "cro0sshair"): na
            // forma cheia ele vira letra a mais ou quebra o termo;
            // só-letras o termo volta (mesma segunda leitura da
            // loja). "mirar1"/"aim-button" seguem passando:
            // só-letras é "mirar" (whitelist) e "aimbutton".
            var lettersBuilder = new StringBuilder(flat.Length);
            foreach (char c in flat)
                if (char.IsLetter(c)) lettersBuilder.Append(c);
            string lettersOnly = lettersBuilder.ToString();
            if (lettersOnly.Length != flat.Length &&
                FlatHasCrosshairTerm(lettersOnly))
                return true;
            // Tokens (separador, camelCase e letra↔dígito): só o
            // "sight(s)"/"scope(s)"/"scoped"/"optic(s)" inteiro/
            // partido precisa deles — os outros termos (reddot
            // incluído) já caem no texto plano acima.
            var tokens = new List<string>();
            var token = new StringBuilder();
            for (int i = 0; i <= elementId.Length; i++)
            {
                char c = i < elementId.Length ? elementId[i] : '\0';
                // Símbolo-leet é caractere de token (como na
                // loja): sem isto "§ight"/"$ight" virava token
                // "ight" e o sight disfarçado escapava — o termo
                // sight só é procurado nos tokens, não no plano.
                bool tokenChar = i < elementId.Length &&
                    (char.IsLetterOrDigit(c) || IsLeetSymbol(c));
                bool boundary = !tokenChar ||
                    (token.Length > 0 &&
                     (char.IsDigit(c) != char.IsDigit(elementId[i - 1]) ||
                      (char.IsUpper(c) &&
                       (char.IsLower(elementId[i - 1]) ||
                        (char.IsUpper(elementId[i - 1]) &&
                         i + 1 < elementId.Length &&
                         char.IsLower(elementId[i + 1]))))));
                if (boundary && token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Length = 0;
                }
                if (tokenChar)
                    token.Append(NormalizeGluedChar(c));
            }
            if (TokensMatchSightScopeOptic(tokens)) return true;
            // Token começando por "mira"/"mirinh" fora da whitelist
            // do botão: no texto plano a whitelist cobria
            // "mira-r"/"mira-da"/"mirad-a"/"MiraR"/"mir@ar"/
            // "mira@r"/"miradæ" (o plano vira mirar/mirada), mas o
            // token explícito é a mira — mesma regra da loja/
            // alças (IsCrosshairWord por token), que já barravam
            // todos estes e daqui escapavam p/ adoção/clamp/alpha.
            // Whitelist em qualquer grafia ("Mirar", "BotaoMirar",
            // "mir@r", "m1rar", "mirar1") continua passando.
            foreach (string t in tokens)
                if (TokenIsUncoveredMira(t)) return true;
            // Símbolo-leet também pode ser só separador/inserido
            // ("si+ght", "s+ight", "si!ght", "sco+pe", "op!tic"):
            // com o símbolo como
            // caractere de token (leitura acima, p/ "$ight") o
            // token inteiro não casa "sight" e a junção de
            // vizinhos nunca acontece — segunda leitura partindo
            // os tokens nos símbolos. "ins+ight" continua
            // passando: a junção é "insight", nunca "sight".
            var splitTokens = new List<string>();
            foreach (string t in tokens)
            {
                var piece = new StringBuilder();
                foreach (char c in t)
                {
                    if (IsLeetSymbol(c))
                    {
                        if (piece.Length > 0)
                        {
                            splitTokens.Add(piece.ToString());
                            piece.Length = 0;
                        }
                    }
                    else piece.Append(c);
                }
                if (piece.Length > 0)
                    splitTokens.Add(piece.ToString());
            }
            // Incondicional: símbolo na PONTA ("!sight",
            // "@sights", "!scope") não muda a contagem de tokens
            // (um token vira um token "sight"/"scope") e exigir
            // contagem diferente deixava justamente esse escapar,
            // com
            // loja/alças/módulo barrando.
            if (TokensMatchSightScopeOptic(splitTokens)) return true;
            // Token só de dígitos entre os pedaços não separa os
            // vizinhos ("si-2-ght", "si2ght", "sco-2-pe" — mesma
            // regra da loja): segunda leitura sem eles. A primeira fica,
            // pois dígito-disfarce também é letra ("s-1-ght" só
            // casa com o 1 valendo i). "ins-2-ight" continua
            // passando: a junção é "insight", nunca "sight".
            // Vale p/ as duas leituras de símbolo acima
            // ("si+2+ght" só junta sem o token de dígito).
            return TokensMatchSightScopeOpticWithoutDigitTokens(tokens) ||
                   TokensMatchSightScopeOpticWithoutDigitTokens(splitTokens);
        }

        // Termo inequívoco colado no texto plano (inclui
        // "reticule", que a loja já barrava e daqui escapava:
        // não contém "reticle") ou "mira"/"mirinh" fora da
        // whitelist do botão.
        private static bool FlatHasCrosshairTerm(string flat)
        {
            // "xhair": abreviação da mira que a fachada já barrava
            // e daqui escapava ("xhair", "crossxhair" com x
            // inserido); nenhum id legítimo contém o termo.
            return ContainsAlias(flat, "crosshair") ||
                   ContainsAlias(flat, "xhair") ||
                   ContainsAlias(flat, "reticle") ||
                   ContainsAlias(flat, "reticulo") ||
                   ContainsAlias(flat, "reticula") ||
                   ContainsAlias(flat, "reticule") ||
                   ContainsAlias(flat, "aimpoint") ||
                   ContainsAlias(flat, "gunsight") ||
                   ContainsAlias(flat, "ironsight") ||
                   // Sinônimos que a loja já barrava/purgava e
                   // daqui escapavam ("CenterDot"/"Mirino" virava
                   // alvo adotável e o clamp/alpha movia a mira,
                   // com a prévia divergindo do salvo que a loja
                   // recusava gravar): ponto central, retículo
                   // (graticule/graticula), fios (crosswire),
                   // sightline e mirilla (ES)/mirino (IT) — este
                   // último não contém "mira", então a regra da
                   // whitelist não o alcançava.
                   ContainsAlias(flat, "aimdot") ||
                   ContainsAlias(flat, "centerdot") ||
                   ContainsAlias(flat, "centredot") ||
                   ContainsAlias(flat, "graticule") ||
                   ContainsAlias(flat, "graticula") ||
                   ContainsAlias(flat, "crosswire") ||
                   ContainsAlias(flat, "sightline") ||
                   ContainsAlias(flat, "mirilla") ||
                   ContainsAlias(flat, "mirino") ||
                   // Mira/acessório que catálogo/loja já barravam e
                   // daqui escapava ("RedDot"/"ScopeButton" virava
                   // entrada/alvo adotável): "reddot" colado é
                   // inequívoco ("red-dot"/"RedDot" caem no plano);
                   // "scope"/"optic" colados só nos compostos de
                   // HUD inequívocos (mesma lista do catálogo/loja)
                   // — o termo solto no plano pegaria "escopeta"/
                   // "telescope"/"microscope"/"optical", legítimos.
                   // Token inteiro/partido cai em
                   // TokensMatchSightScopeOptic.
                   ContainsAlias(flat, "reddot") ||
                   ContainsAlias(flat, "scopebar") ||
                   ContainsAlias(flat, "scopebutton") ||
                   ContainsAlias(flat, "scopeicon") ||
                   ContainsAlias(flat, "scopeslot") ||
                   ContainsAlias(flat, "scopepanel") ||
                   ContainsAlias(flat, "scopemenu") ||
                   ContainsAlias(flat, "scopecard") ||
                   ContainsAlias(flat, "opticbar") ||
                   ContainsAlias(flat, "opticbutton") ||
                   ContainsAlias(flat, "opticicon") ||
                   ContainsAlias(flat, "opticslot") ||
                   ContainsAlias(flat, "opticpanel") ||
                   ContainsAlias(flat, "opticmenu") ||
                   ContainsAlias(flat, "opticcard") ||
                   ContainsUncoveredMira(flat);
        }

        // Termos que só valem como token inteiro (mesma lista do
        // catálogo/loja): soltos no texto plano pegariam palavra
        // legítima maior ("insight"/"escopeta"/"telescope"/
        // "microscope"/"optical").
        private static readonly string[] SightScopeOpticTerms =
        {
            "sight", "sights", "scope", "scopes", "scoped",
            "optic", "optics",
        };

        // Termo inteiro ou partido ("si-ght", "s1-ght", "siGht",
        // "sco-pe", "op-tic", "sc0-pe"): concatenação de tokens
        // vizinhos formando o termo é a mira; começar num token e
        // terminar noutro separa isto de "insight"/"escopeta"/
        // "optical" (termo dentro de um token só) e de
        // "ins-ight"/"teles-cope"/"opti-cal" (a junção é a
        // palavra legítima, nunca o termo).
        private static bool TokensMatchSightScopeOptic(
            List<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                if (TokenMatchesSightScopeOptic(tokens[i]))
                    return true;
                string joined = tokens[i];
                for (int j = i + 1;
                     j < tokens.Count && joined.Length < 7; j++)
                {
                    joined += tokens[j];
                    if (TokenMatchesSightScopeOptic(joined))
                        return true;
                }
            }
            return false;
        }

        // Leitura sem os tokens só de dígitos (ver IsCrosshairId):
        // só conta se algum token saiu, senão é a leitura já feita.
        private static bool
            TokensMatchSightScopeOpticWithoutDigitTokens(
            List<string> tokens)
        {
            var letterTokens = new List<string>();
            foreach (string t in tokens)
            {
                bool hasLetter = false;
                foreach (char c in t)
                    if (char.IsLetter(c)) hasLetter = true;
                if (hasLetter) letterTokens.Add(t);
            }
            return letterTokens.Count != tokens.Count &&
                   TokensMatchSightScopeOptic(letterTokens);
        }

        // Token (ou junção de tokens vizinhos) é um dos termos
        // inteiros acima, com dígito-disfarce desfeito e sufixo
        // numérico ignorado ("sight2"/"si-ght2"/"scope2"/
        // "optics2" são a mira; "sight5" idem, pelo 5=s do
        // sights). Exato, não contém: "escopeta"/"optical"/
        // "scopee" não casam.
        private static bool TokenMatchesSightScopeOptic(string word)
        {
            foreach (string term in SightScopeOpticTerms)
                if (ExactAliasMatch(word, term)) return true;
            int end = word.Length;
            // Sufixo dígito/símbolo não muda o nome ("sight!",
            // "scope@" são a mira, como "sight2").
            while (end > 0 && (char.IsDigit(word[end - 1]) ||
                   IsLeetSymbol(word[end - 1]))) end--;
            if (end == word.Length) return false;
            string stripped = word.Substring(0, end);
            foreach (string term in SightScopeOpticTerms)
                if (ExactAliasMatch(stripped, term)) return true;
            return false;
        }

        private static bool ExactAliasMatch(string word, string term)
        {
            if (word.Length != term.Length) return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(word[i], term[i])) return false;
            return true;
        }

        private static bool ContainsAlias(string flat, string term)
        {
            for (int start = 0; start < flat.Length; start++)
                if (MatchAliasAt(flat, start, term)) return true;
            return false;
        }

        // Termo casa a partir de start no texto plano, com
        // dígito/símbolo/letra ambígua valendo pelas letras que
        // imitam (CharMatchesAlias) e símbolo-leet podendo ser
        // também só separador pulado ("cross+hair"/"mir@": no
        // primeiro o + separa, no segundo o @ é o a). Conjunto de
        // posições, sem recursão exponencial em id cheio de
        // símbolos.
        private static bool MatchAliasAt(string flat, int start,
            string term)
        {
            var positions = new HashSet<int> { start };
            foreach (char termChar in term)
            {
                var next = new HashSet<int>();
                foreach (int pos in positions)
                {
                    for (int p = pos; p < flat.Length; p++)
                    {
                        if (CharMatchesAlias(flat[p], termChar))
                            next.Add(p + 1);
                        if (!IsLeetSymbol(flat[p])) break;
                    }
                }
                if (next.Count == 0) return false;
                positions = next;
            }
            return positions.Count > 0;
        }

        // "mira"/"mirinh" no texto plano fora da whitelist do
        // botão: ocorrência de "mira" coberta por palavra
        // permitida começando no mesmo ponto ("mirar", também
        // "admirar"/"m1rar") é o botão; qualquer outra
        // ("miracentral", "mirar-mira" na segunda) é a mira.
        private static bool ContainsUncoveredMira(string flat)
        {
            for (int start = 0; start < flat.Length; start++)
            {
                if (MatchAliasAt(flat, start, "mirinh")) return true;
                if (!MatchAliasAt(flat, start, "mira")) continue;
                bool covered = false;
                foreach (string allowed in MiraAllowedWords)
                    if (MatchAliasAt(flat, start, allowed))
                    {
                        covered = true;
                        break;
                    }
                if (!covered) return true;
            }
            return false;
        }

        // Token começando por "mira"/"mirinh" sem ser exatamente
        // palavra da whitelist do botão (alias por caractere):
        // "mira" em "mira-r"/"MiraR", "mir@ar", "mira@r",
        // "m|irar" (símbolo inserido — a fachada já barra e id
        // real do botão é "aim-button"/"BotaoMirar", sem
        // símbolo), "miradae" (miradæ) são a mira;
        // "mirar"/"mir@r"/"m1rar"/"mirada" são o botão.
        // Símbolo/dígito nas pontas é só enfeite ("|mirar",
        // "mirar!" passam; "|mira" não). Placeholder ambíguo
        // que completa a whitelist ("miraг", г=r) vale a
        // leitura do botão, como na loja/módulo.
        private static bool TokenIsUncoveredMira(string token)
        {
            int start = 0;
            int end = token.Length;
            while (start < end && IsLeetSymbol(token[start])) start++;
            while (end > start &&
                   (char.IsDigit(token[end - 1]) ||
                    IsLeetSymbol(token[end - 1]))) end--;
            if (end <= start) return false;
            string word = token.Substring(start, end - start);
            if (!MatchAliasAt(word, 0, "mira") &&
                !MatchAliasAt(word, 0, "mirinh"))
                return false;
            foreach (string allowed in MiraAllowedWords)
                if (ExactAliasMatch(word, allowed)) return false;
            return true;
        }

        private static bool IsLeetSymbol(char c)
        {
            switch (c)
            {
                case '@': case '$': case '!': case '+':
                case '\u20AC': case '|': case '(': case '<':
                case '#': case '\u00A3': case '\u00A2':
                case '\u00A5': case '\u00A7':
                // Símbolo com desenho de letra (©/®, letterlike
                // ℗/ℛ/℡/ℼ e moeda ₡/₥/₦/₧/₨/₪/₮/₱/₲/₳/₵/₷/₹/₺/
                // ₼/₽/₾/₿): o FormKD do Mono não desfaz nenhum e,
                // fora da tabela, ele era descartado do texto
                // plano e o termo quebrava ("©rosshair"/"mi®a"/
                // "₥ira"/"aim₧oint" nasciam como zona morta).
                // Como símbolo leet ele vale a letra no alias E
                // pode ser só separador na leitura partida do
                // "sight" — mapear p/ letra no normalizador
                // perderia a segunda leitura.
                case '\u00A9': case '\u00AE':
                case '\u2117': case '\u211B': case '\u211C':
                case '\u211D': case '\u2121': case '\u213C':
                case '\u20A1': case '\u20A2': case '\u20A3':
                case '\u20A4': case '\u20A5': case '\u20A6':
                case '\u20A7': case '\u20A8': case '\u20A9':
                case '\u20AA': case '\u20AB': case '\u20AD':
                case '\u20AE': case '\u20B1': case '\u20B2':
                case '\u20B3': case '\u20B5': case '\u20B7':
                case '\u20B8': case '\u20B9': case '\u20BA':
                case '\u20BC': case '\u20BD': case '\u20BE':
                case '\u20BF': case '\u20AF': case '\u20B4':
                case '\u20B6': case '\u00B0': case '\u00D7':
                case '\u2715': case '\u2716': case '\u2573':
                case '\u2717': case '\u2718': case '\u212E':
                case '\u2139': case '\uE000': case '\uE001':
                case '\uE002':
                // Adaga/cruz de multiplicação e ^/~ (loja/alças:
                // "sigh†"/"⨯hair"/"mir^"/"~ight"): símbolo-leet
                // p/ valer a letra e poder ser só separador.
                case '\u2020': case '\u2021': case '\u2A2F':
                case '^': case '~':
                    return true;
                default:
                    return false;
            }
        }

        private static char NormalizeGluedChar(char c)
        {
            // Placeholder ambíguo maiúsculo fica como está:
            // baixar a caixa o transformaria na minúscula de
            // leitura única (Ϻ->ϻ, Ւ->ւ, Λ->λ) e
            // CharMatchesAlias não o reconheceria.
            if (c == '\u03FA' || c == '\u0552' || c == '\u039B')
                return c;
            return IsLeetSymbol(c) ? c : NormalizeIdChar(c);
        }

        // O caractere (já normalizado) pode ser a letra do termo:
        // ele mesmo, dígito/símbolo disfarçado dela, ou letra
        // ambígua que imita duas latinas (o placeholder que
        // AppendNormalizedChar preserva em vez de escolher uma:
        // μ é o m de "μira" e o u de "gμnsight" — escolher uma só
        // deixava a outra grafia escapar, como acontecia entre
        // controlador (μ=m), loja (μ=u) e alças (μ=u)).
        private static bool CharMatchesAlias(char c, char termChar)
        {
            if (c == termChar) return true;
            switch (c)
            {
                case '0': return termChar == 'o';
                case '1': case '!': case '|':
                    return termChar == 'i' || termChar == 'l';
                case '2': return termChar == 'z';
                case '3': case '\u20AC': return termChar == 'e';
                case '4': case '@': return termChar == 'a';
                case '5': case '$': case '\u00A7':
                    return termChar == 's';
                case '6': return termChar == 'g';
                case '7': return termChar == 't' || termChar == 'l';
                case '8': return termChar == 'b';
                case '9': return termChar == 'g' || termChar == 'q';
                case '+': return termChar == 't';
                case '(': case '<': case '\u00A2':
                    return termChar == 'c';
                case '#': return termChar == 'h';
                case '\u00A3': case '\u20A4': case '\u20BE':
                    return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                case '\u00A9': case '\u20A1': case '\u20A2':
                case '\u20B5':
                    return termChar == 'c';
                case '\u00AE': case '\u211B': case '\u211C':
                case '\u211D': case '\u20A8': case '\u20B9':
                    return termChar == 'r';
                case '\u2117': case '\u20A7': case '\u20B1':
                    return termChar == 'p';
                case '\u213C': // ℼ pi: p de aimpoint, o de crosshair
                case '\u03C0': // π/Π placeholder: p/o/n (controlador)
                    return termChar == 'p' || termChar == 'o' ||
                           termChar == 'n';
                case '\u039B': // Λ placeholder: a/l (controlador)
                    return termChar == 'a' || termChar == 'l';
                case '\u20BD': // ₽: p e r
                    return termChar == 'p' || termChar == 'r';
                case '\u2121': case '\u20AE': case '\u20B8':
                case '\u20BA':
                    return termChar == 't';
                case '\u20A3': return termChar == 'f';
                case '\u20A5': case '\u20BC':
                    return termChar == 'm';
                case '\u20A6': return termChar == 'n';
                case '\u20A9': return termChar == 'w';
                case '\u20AA': case '\u20B7':
                    return termChar == 's';
                case '\u20AB': case '\u20AF':
                    return termChar == 'd';
                case '\u20B4': return termChar == 'h';
                case '\u20B6': return termChar == 'l';
                case '\u20AD': return termChar == 'k';
                case '\u20B2': return termChar == 'g';
                case '\u20B3': return termChar == 'a';
                case '\u20BF': return termChar == 'b';
                case '^': return termChar == 'a';
                case '~': return termChar == 's';
                case '\u2020': case '\u2021':
                    return termChar == 't';
                case '\u2A2F': return termChar == 'x';
                case '\u00B0': return termChar == 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    return termChar == 'x';
                case '\u212E': return termChar == 'e';
                case '\u2139': return termChar == 'i' || termChar == 'l';
                case '\uE000': return termChar == 'x';
                // ℼ: p/o das alças e n do π que o FormKD gera
                // nas outras frentes ("miriℼha"/"aimpoiℼt").
                case '\uE001':
                    return termChar == 'p' || termChar == 'o' ||
                           termChar == 'n';
                // ꓦ Lisu: glifo V, som HA — vale v E h
                // ("ꓦibracao"/"crossꓦair" não escapam).
                case '\uE002':
                    return termChar == 'v' || termChar == 'h';
                case '\u03C6': // φ/ф sentinela: o e p
                    return termChar == 'o' || termChar == 'p';
                case '\u03BC': // μ
                    return termChar == 'm' || termChar == 'u';
                case '\u03C5': case '\u0443': // υ / у
                    return termChar == 'u' || termChar == 'y';
                case '\u0440': case '\u03C1': // р / ρ
                    return termChar == 'p' || termChar == 'r';
                case '\u0441': // с / ς / ϲ
                    return termChar == 'c' || termChar == 's';
                case '\u0445': case '\u03C7': // х / χ
                    return termChar == 'x' || termChar == 'h';
                case '\u043D': // н
                    return termChar == 'h' || termChar == 'n';
                case '\u0397': case '\u03B7': // Η/η = h/n
                    return termChar == 'h' || termChar == 'n';
                case '\u03FA': // Ϻ san = c/s (alças) e m (loja)
                    return termChar == 'c' || termChar == 's' ||
                           termChar == 'm';
                case '\u0552': // Ւ = v (catálogo/alças) e w (loja)
                    return termChar == 'v' || termChar == 'w';
                case '\u03BD': // ν
                    return termChar == 'v' || termChar == 'n';
                case '\u0438': // и = i/n/u (loja: itálico imita u)
                    return termChar == 'i' || termChar == 'n' ||
                           termChar == 'u';
                case '\u0433': // г
                    return termChar == 'r' || termChar == 'g';
                case '\u043B': // л
                    return termChar == 'l' || termChar == 'n';
                case '\u03B3': // γ
                    return termChar == 'r' || termChar == 'y';
                case '\u03C3': // σ
                    return termChar == 'o' || termChar == 's';
                case '\u03C9': // ω
                    return termChar == 'w' || termChar == 'o';
                case '\u0578': // ո = n/u/o (loja)
                    return termChar == 'n' || termChar == 'u' ||
                           termChar == 'o';
                case '\u057D': // ս
                    return termChar == 'u' || termChar == 's';
                case '\u0574': // մ
                    return termChar == 'm' || termChar == 'u';
                case '\u0263': // ɣ = r/g (loja)
                    return termChar == 'r' || termChar == 'g';
                default: return false;
            }
        }

        private static char NormalizeIdChar(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case 'á': case 'à': case 'â': case 'ã': case 'ä':
                    return 'a';
                case 'é': case 'è': case 'ê': case 'ë': return 'e';
                case 'í': case 'ì': case 'î': case 'ï': return 'i';
                case 'ó': case 'ò': case 'ô': case 'õ': case 'ö':
                    return 'o';
                case 'ú': case 'ù': case 'û': case 'ü': return 'u';
                case 'ç': return 'c';
                case 'ñ': return 'n';
                default: return char.ToLowerInvariant(c);
            }
        }

        /// <summary>
        /// Tira os disfarces de grafia antes de tokenizar (união do
        /// critério da loja/alças/fachada, sem ficar atrás de
        /// nenhum): largura cheia, zero-width/soft-hyphen, acento
        /// combinante, letras sem decomposição (ı, ø, æ, ſ, ɑ,
        /// ɡ...), small caps/IPA/modificador/subscrito (ᴍɪʀᴀ,
        /// ᵐⁱʳᵃ, ₘᵢᵣₐ — sem decomposição no FormKD), homóglifos
        /// cirílicos/gregos/armênios/coptas/cherokee e letra
        /// matemática/cercada/regional do plano suplementar (𝐦𝐢𝐫𝐚,
        /// 🄼🄸🅁🄰, 🇲🇮🇷🇦 — o FormKD do Mono não decompõe fora do
        /// BMP, então os blocos são mapeados à mão pelo par de
        /// surrogates). FormKD desfaz compatibilidade do BMP
        /// (cercadas, ligaduras) e decompõe o acento composto,
        /// removido em seguida; o mapa de homóglifos roda DE NOVO
        /// sobre o decomposto, p/ o pré-composto acentuado
        /// ("mїra" -> "mіra", "άimpoint" -> "αimpoint") não
        /// escapar. Letra ambígua (μ, υ, р...) sai como placeholder
        /// p/ CharMatchesAlias decidir pelas duas latinas que ela
        /// imita. Id legítimo do catálogo é ASCII simples, então
        /// mapear a mais nunca alcança um controle de verdade — e o
        /// botão de mirar continua passando porque "mirar"
        /// normalizado cai na whitelist, venha em qualquer grafia.
        /// </summary>
        private static string NormalizeIdText(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char raw = text[i];
                if (char.IsHighSurrogate(raw) &&
                    i + 1 < text.Length &&
                    char.IsLowSurrogate(text[i + 1]))
                {
                    int codePoint = char.ConvertToUtf32(raw, text[i + 1]);
                    // Tag ASCII (U+E0020–U+E007E, loja): é o
                    // próprio ASCII disfarçado ("mi"+tag-r+"a"
                    // escapava daqui, barrado na loja).
                    if (codePoint >= 0xE0020 && codePoint <= 0xE007E)
                    {
                        sb.Append((char)(codePoint - 0xE0000));
                        i++;
                        continue;
                    }
                    char astral = AstralLetter(codePoint);
                    if (astral != '\0')
                    {
                        sb.Append(astral);
                        i++;
                        continue;
                    }
                    // Formato/marca astral (seletor de variação
                    // U+E0100+, language/cancel tag): some como o
                    // zero-width do BMP — o par cru quebrava o
                    // token em pedaços inocentes (loja idem).
                    UnicodeCategory astralCategory =
                        CharUnicodeInfo.GetUnicodeCategory(text, i);
                    if (astralCategory == UnicodeCategory.Format ||
                        astralCategory ==
                            UnicodeCategory.NonSpacingMark ||
                        astralCategory ==
                            UnicodeCategory.EnclosingMark)
                    {
                        i++;
                        continue;
                    }
                }
                AppendNormalizedChar(sb, raw);
            }
            string decomposed = sb.ToString()
                .Normalize(NormalizationForm.FormKD);
            var clean = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                UnicodeCategory category =
                    CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark ||
                    category == UnicodeCategory.EnclosingMark)
                    continue;
                AppendNormalizedChar(clean, c);
            }
            return clean.ToString();
        }

        /// <summary>
        /// Um caractere sem disfarce: largura cheia vira ASCII,
        /// formato (zero-width/soft-hyphen) some e homóglifo visual
        /// vira a letra latina que ele imita — ou o placeholder
        /// ambíguo (μ/υ/р/с/х/н/ν/и/г/л/γ/σ/ω/ո/ս/մ) que
        /// CharMatchesAlias lê pelas duas. Roda antes E depois do
        /// FormKD (ver NormalizeIdText).
        /// Tabela união catálogo/alças/loja (auditoria: o
        /// controlador era o elo fraco — ~370 homóglifos que os
        /// vizinhos já barravam escapavam daqui e o alvo disfarçado
        /// virava item adotável, com clamp/alpha movendo a mira:
        /// Lisu "ꓟꓲꓣꓮ", cercada/parentesada "ⓜⓘⓡⓐ"/"⒨⒤⒭⒜",
        /// símbolo-letra "©rosshair"/"mi®a"/"₥ira", "×hair",
        /// "reticℹe", "mi°ra", latino estendido/IPA/letterlike/
        /// matemático e Cherokee minúsculo). Sentinelas E000/E002
        /// (×=x, ꓦ=v/h) são símbolo-leet p/ o alias decidir e o
        /// MatchAliasAt poder pular como separador. Placeholders
        /// ambíguos do controlador (Λ=a/l, π=p/o/n, Ւ/ւ=v/w,
        /// Ϻ=c/s/m) ficam acima da leitura única do catálogo.
        /// Id legítimo é ASCII: "aim-button"/"mirar"/"insight"/
        /// "escopeta" não são alcançados.
        /// </summary>
        private static void AppendNormalizedChar(StringBuilder sb, char c)
        {
            // Filler invisível de categoria LETRA (Hangul filler
            // U+115F/U+1160/U+3164/U+FFA0, braille em branco
            // U+2800): entrava no texto plano e quebrava o termo
            // ("miㅤra" nascia como item; loja/alças já descartam).
            if (c == '\u115F' || c == '\u1160' || c == '\u3164' ||
                c == '\uFFA0' || c == '\u2800')
                return;
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            // Dígito decimal de outro sistema (١٢٣, १२३...): o
            // valor é o mesmo dígito ASCII p/ leet/sufixo.
            if (category == UnicodeCategory.DecimalDigitNumber)
            {
                int digit = CharUnicodeInfo.GetDigitValue(c);
                if (digit >= 0 && digit <= 9)
                {
                    sb.Append((char)('0' + digit));
                    return;
                }
            }
            // Dígito cercado do BMP (①-⑨, ⓪, ❶-❾...): o FormKD
            // decompõe em alguns runtimes e não em outros (Mono);
            // mapear à mão p/ "m①ra" não depender do runtime.
            if (c >= '\u2460' && c <= '\u2468')
            {
                sb.Append((char)('1' + (c - '\u2460')));
                return;
            }
            if (c == '\u24EA')
            {
                sb.Append('0');
                return;
            }
            if (c >= '\u2776' && c <= '\u277E')
            {
                sb.Append((char)('1' + (c - '\u2776')));
                return;
            }
            if (c >= '\u2780' && c <= '\u2788')
            {
                sb.Append((char)('1' + (c - '\u2780')));
                return;
            }
            if (c >= '\u278A' && c <= '\u2792')
            {
                sb.Append((char)('1' + (c - '\u278A')));
                return;
            }
            // Letra cercada/parentesada do BMP (ⓜⓘⓡⓐ, ⒨⒤⒭⒜,
            // Ⓐ-Ⓩ): idem dígito cercado — loja/alças já mapeavam à
            // mão e a fachada dependia do FormKD do runtime.
            if (c >= '\u24B6' && c <= '\u24CF')
            {
                sb.Append((char)('A' + (c - '\u24B6')));
                return;
            }
            if (c >= '\u24D0' && c <= '\u24E9')
            {
                sb.Append((char)('a' + (c - '\u24D0')));
                return;
            }
            if (c >= '\u249C' && c <= '\u24B5')
            {
                sb.Append((char)('a' + (c - '\u249C')));
                return;
            }
            // Dígito sobrescrito/subscrito/parentesado/com ponto/
            // duplamente cercado (¹₁⑴⒈⓵⓿ e os de dois dígitos
            // ⑽-⒇/⒑-⒛/⓾): o FormKD do Mono decompõe uns e não
            // outros ("m⑴ra"/"mir⓸"/"sigh⓻" escapavam; loja/
            // alças já mapeiam à mão).
            if (c == '\u2070' || c == '\u2080' || c == '\u24FF')
            {
                sb.Append('0');
                return;
            }
            if (c == '\u00B9')
            {
                sb.Append('1');
                return;
            }
            if (c == '\u00B2' || c == '\u00B3')
            {
                sb.Append((char)('0' + (c - '\u00B0')));
                return;
            }
            if (c >= '\u2074' && c <= '\u2079')
            {
                sb.Append((char)('4' + (c - '\u2074')));
                return;
            }
            if (c >= '\u2081' && c <= '\u2089')
            {
                sb.Append((char)('1' + (c - '\u2081')));
                return;
            }
            if (c >= '\u2474' && c <= '\u247C')
            {
                sb.Append((char)('1' + (c - '\u2474')));
                return;
            }
            if (c >= '\u2488' && c <= '\u2490')
            {
                sb.Append((char)('1' + (c - '\u2488')));
                return;
            }
            if (c >= '\u24F5' && c <= '\u24FD')
            {
                sb.Append((char)('1' + (c - '\u24F5')));
                return;
            }
            if (c >= '\u247D' && c <= '\u2487')
            {
                sb.Append(10 + (c - '\u247D'));
                return;
            }
            if (c >= '\u2491' && c <= '\u249B')
            {
                sb.Append(10 + (c - '\u2491'));
                return;
            }
            if (c == '\u24FE')
            {
                sb.Append("10");
                return;
            }
            // Símbolo de letra (ℯ=e, ℴ=o, ℊ=g): idem, sem
            // depender do FormKD ("ℊunsight" é a mira).
            if (c == '\u212F')
            {
                sb.Append('e');
                return;
            }
            if (c == '\u2134')
            {
                sb.Append('o');
                return;
            }
            if (c == '\u210A')
            {
                sb.Append('g');
                return;
            }
            // Cherokee minúsculo (ꭰ-ꮿ) é a forma pequena da
            // maiúscula (Ꭰ-Ᏼ): converte p/ a maiúscula e o mapa
            // abaixo decide a latina que ela imita (alças).
            if (c >= '\uAB70' && c <= '\uABBF')
                c = (char)(c - 0xAB70 + 0x13A0);
            // Rúnico, braille e glagolítico (loja: alfabetos
            // inteiros sem decomposição — "ᛗᛁᚱᚨ"/"⠍⠊⠗⠁"/
            // "ⰿⰻⱃⰰ" mira e "ᛋᛁᚷᚺᛏ" sight escapavam daqui,
            // barrados na loja) + moeda fora do bloco leet
            // (₠/₿-vizinhos 20A0/20B0/20C0) e ˆ/∧/˜ como ^/~.
            switch (c)
            {
                case '\u20A0': case '\u20C0':
                    sb.Append('c'); return;
                case '\u20B0': sb.Append('p'); return;
                case '\u02C6': case '\u2227':
                    sb.Append('^'); return;
                case '\u02DC': sb.Append('~'); return;
                case '\u16A8': case '\u16A9': case '\u16AA':
                    sb.Append('a'); return;
                case '\u16D2': sb.Append('b'); return;
                case '\u16B2': sb.Append('c'); return;
                case '\u16DE': sb.Append('d'); return;
                case '\u16D6': sb.Append('e'); return;
                case '\u16A0': case '\u16A1':
                    sb.Append('f'); return;
                case '\u16B7': sb.Append('g'); return;
                case '\u16BA': case '\u16BB':
                    sb.Append('h'); return;
                case '\u16C1': sb.Append('i'); return;
                case '\u16C3': sb.Append('j'); return;
                case '\u16DA': sb.Append('l'); return;
                case '\u16D7': sb.Append('m'); return;
                case '\u16BE': case '\u16BF':
                    sb.Append('n'); return;
                case '\u16DF': sb.Append('o'); return;
                case '\u16C8': sb.Append('p'); return;
                case '\u16B1': sb.Append('r'); return;
                case '\u16CB': case '\u16CA': case '\u16CC':
                    sb.Append('s'); return;
                case '\u16CF': case '\u16D0':
                    sb.Append('t'); return;
                case '\u16A2': case '\u16A3':
                    sb.Append('u'); return;
                case '\u16B9': sb.Append('w'); return;
                case '\u16C9': sb.Append('z'); return;
                case '\u2801': sb.Append('a'); return;
                case '\u2803': sb.Append('b'); return;
                case '\u2809': sb.Append('c'); return;
                case '\u2819': sb.Append('d'); return;
                case '\u2811': sb.Append('e'); return;
                case '\u280B': sb.Append('f'); return;
                case '\u281B': sb.Append('g'); return;
                case '\u2813': sb.Append('h'); return;
                case '\u280A': sb.Append('i'); return;
                case '\u281A': sb.Append('j'); return;
                case '\u2805': sb.Append('k'); return;
                case '\u2807': sb.Append('l'); return;
                case '\u280D': sb.Append('m'); return;
                case '\u281D': sb.Append('n'); return;
                case '\u2815': sb.Append('o'); return;
                case '\u280F': sb.Append('p'); return;
                case '\u281F': sb.Append('q'); return;
                case '\u2817': sb.Append('r'); return;
                case '\u280E': sb.Append('s'); return;
                case '\u281E': sb.Append('t'); return;
                case '\u2825': sb.Append('u'); return;
                case '\u2827': sb.Append('v'); return;
                case '\u283A': sb.Append('w'); return;
                case '\u282D': sb.Append('x'); return;
                case '\u283D': sb.Append('y'); return;
                case '\u2835': sb.Append('z'); return;
            }
            // Glagolítico (maiúsculas 2C00+, minúsculas 2C30+,
            // mesma ordem): só as letras com leitura latina.
            if ((c >= '\u2C00' && c <= '\u2C2F') ||
                (c >= '\u2C30' && c <= '\u2C5F'))
            {
                const string glagolitic =
                    "abvgde\0\0ziii\0klmnoprstufh";
                int offset = c >= '\u2C30'
                    ? c - '\u2C30' : c - '\u2C00';
                if (offset < glagolitic.Length &&
                    glagolitic[offset] != '\0')
                {
                    sb.Append(glagolitic[offset]);
                    return;
                }
            }
            switch (c)
            {
                case '\u0430': case '\u0410':
                case '\u03B1': case '\u0391':
                case '\u0251': case '\u0250': case '\u1D00':
                case '\u1D2C': case '\u1D43': case '\u2090':
                case '\u2C6D': case '\u2C6F': case '\u2C70':
                case '\u2C80': case '\u2C81':
                case '\u0561': case '\u0531': case '\u13AA':
                // Lisu ꓮ (glifo A): sem ele "ꓟꓲꓣꓮ" (MIRA visual)
                // e crosshair/skill/pet em Lisu escapavam — o mapa
                // tinha M/I/C/S/O/P/T/L/N/G de Lisu, mas não os
                // glifos A/B/D/E/F/H/K/R/U/X/Y que os termos
                // proibidos usam (ꓐ/ꓓ/ꓰ/ꓝ/ꓧ/ꓗ/ꓣ/ꓴ/ꓫ/ꓬ
                // nos grupos abaixo; glifos conferidos na fonte).
                case '\u0252': case '\u00AA': case '\uA4EE':
                    sb.Append('a'); break;
                case '\u00E6': case '\u00C6': case '\u1D01':
                    sb.Append("ae"); break;
                case '\u0432': case '\u0412':
                case '\u03B2': case '\u0392':
                case '\u0299': case '\u1D03': case '\u1D47':
                case '\u13CF': case '\uA4D0':
                    sb.Append('b'); break;
                case '\u1D04': case '\u1D9C':
                case '\u2CA4': case '\u2CA5': case '\u13DF':
                case '\u0186': case '\u0188': case '\u0187':
                case '\u2183': case '\u2184': case '\uA4DA':
                case '\u216D': case '\u217D':
                    sb.Append('c'); break;
                // с/ς/ϲ: placeholder ambíguo c/s.
                case '\u0441': case '\u0421':
                case '\u03C2': case '\u03F2': case '\u03F9':
                    sb.Append('\u0441'); break;
                case '\u0111': case '\u0110':
                case '\u0434': case '\u0414':
                case '\u03B4': case '\u0394':
                case '\u00F0': case '\u00D0':
                case '\u1D05': case '\u1D06': case '\u1D30':
                case '\u1D48': case '\u13A0':
                case '\u216E': case '\u217E': case '\uA4D3':
                    sb.Append('d'); break;
                case '\u0435': case '\u0415':
                case '\u0454': case '\u0404':
                case '\u044D': case '\u042D':
                case '\u03B5': case '\u0395': case '\u03F5':
                case '\u0258': case '\u0259': case '\u025A':
                case '\u025B': case '\u025C': case '\u01DD':
                case '\u1D07': case '\u1D08': case '\u1D31':
                case '\u1D49': case '\u2091':
                case '\u2C88': case '\u2C89': case '\u2C7B':
                case '\u0565': case '\u0567': case '\u13AC':
                case '\u0190': case '\u029A': case '\uA4F0':
                    sb.Append('e'); break;
                case '\u0192': case '\uA730': case '\u1D4A':
                case '\uA4DD':
                    sb.Append('f'); break;
                case '\u0261': case '\u0262': case '\u0581':
                case '\u1D33': case '\u1D4D': case '\u13A6':
                case '\u0193': case '\u0260': case '\uA4D6':
                    sb.Append('g'); break;
                // г: placeholder ambíguo r/g.
                case '\u0433': case '\u0413':
                    sb.Append('\u0433'); break;
                // γ: placeholder ambíguo r/y.
                case '\u03B3': case '\u0393':
                    sb.Append('\u03B3'); break;
                case '\u04BB': case '\u04BA':
                case '\u0570': case '\u0540': case '\u029C':
                case '\u0126': case '\u0127': case '\u02B0':
                case '\u2095': case '\u13BB': case '\u0266':
                case '\uA4E7':
                    sb.Append('h'); break;
                // ꓦ: sentinela ambígua v/h (ver CharMatchesAlias).
                case '\uA4E6':
                    sb.Append('\uE002'); break;
                // Η/η: placeholder ambíguo h/n ("sigηt" com η=h
                // escapava com a leitura única η=n; alças idem).
                case '\u0397': case '\u03B7':
                    sb.Append('\u03B7'); break;
                // н: placeholder ambíguo h/n.
                case '\u043D': case '\u041D':
                    sb.Append('\u043D'); break;
                case '\u0131':
                case '\u0456': case '\u0406':
                case '\u0457': case '\u0407':
                case '\u03B9': case '\u0399':
                case '\u0268': case '\u0269': case '\u026A':
                case '\u0196': case '\u0197':
                case '\u1D09': case '\u1D7B': case '\u1D35':
                case '\u2071': case '\u1D62':
                case '\u2C92': case '\u2C93':
                case '\u056B': case '\u13A5':
                case '\u04C0': case '\u04CF': case '\uA4F2':
                case '\u2160': case '\u2170':
                    sb.Append('i'); break;
                // и: placeholder ambíguo i/n.
                case '\u0438': case '\u0418':
                    sb.Append('\u0438'); break;
                case '\u0133': case '\u0132':
                    sb.Append("ij"); break;
                case '\u0458': case '\u0408':
                case '\u03F3': case '\u1D0A': case '\u1D7C':
                case '\u1D36': case '\u02B2': case '\u2C7C':
                case '\u13D9':
                    sb.Append('j'); break;
                case '\u03BA': case '\u039A':
                case '\u043A': case '\u041A':
                case '\u1D0B': case '\u1D37': case '\u1D4F':
                case '\u2096': case '\u2C94': case '\u2C95':
                case '\u056F': case '\u13E6': case '\uA4D7':
                    sb.Append('k'); break;
                case '\u0142': case '\u0141':
                case '\u0285': case '\u2113':
                case '\u029F': case '\u1D0C': case '\u1D38':
                case '\u02E1': case '\u2097':
                case '\u056C': case '\u13DE':
                case '\u019A': case '\u026D': case '\uA4E1':
                case '\u03BB': case '\u216C': case '\u217C':
                    sb.Append('l'); break;
                // л: placeholder ambíguo l/n.
                case '\u043B': case '\u041B':
                    sb.Append('\u043B'); break;
                case '\u043C': case '\u041C':
                case '\u039C': case '\u0271': case '\u026F':
                case '\u1D0D': case '\u1D39': case '\u1D50':
                case '\u2098': case '\u2C6E':
                case '\u2C98': case '\u2C99': case '\u13B7':
                case '\uA4DF': case '\u0270':
                case '\u216F': case '\u217F':
                    sb.Append('m'); break;
                // μ/µ: placeholder ambíguo m/u.
                case '\u03BC': case '\u00B5':
                    sb.Append('\u03BC'); break;
                // մ: placeholder ambíguo m/u.
                case '\u0574': case '\u0544':
                    sb.Append('\u0574'); break;
                case '\u043F': case '\u041F':
                case '\u0274': case '\u1D0E': case '\u1D28':
                case '\u1D2B': case '\u1D3A': case '\u207F':
                case '\u2099': case '\u0576':
                case '\u2C9A': case '\u2C9B': case '\u13C1':
                case '\u014A': case '\u014B':
                case '\u019D': case '\u019E':
                case '\u0272': case '\u0273': case '\uA4E0':
                    sb.Append('n'); break;
                // ν: placeholder ambíguo v/n.
                case '\u03BD': case '\u039D':
                    sb.Append('\u03BD'); break;
                // ո: placeholder ambíguo n/u.
                case '\u0578': case '\u0548':
                    sb.Append('\u0578'); break;
                case '\u00F8': case '\u00D8':
                case '\u00BA': case '\u0264':
                case '\u043E': case '\u041E':
                case '\u03BF': case '\u039F':
                case '\u03B8': case '\u0398':
                case '\u0275': case '\u0254': case '\u1D0F':
                case '\u1D10': case '\u1D3C': case '\u1D52':
                case '\u2092': case '\u0585': case '\u0555':
                case '\u2C9E': case '\u2C9F': case '\u13A3':
                case '\u019F': case '\u2126': case '\uA4F3':
                    sb.Append('o'); break;
                // σ/Σ: placeholder ambíguo o/s.
                case '\u03C3': case '\u03A3':
                    sb.Append('\u03C3'); break;
                // ω/Ω: placeholder ambíguo w/o.
                case '\u03C9': case '\u03A9':
                    sb.Append('\u03C9'); break;
                case '\u0153': case '\u0152': case '\u0276':
                    sb.Append("oe"); break;
                case '\u1D18': case '\u1D29': case '\u1D7D':
                case '\u1D3E': case '\u1D56': case '\u209A':
                case '\u0584': case '\u057A':
                case '\u2CA2': case '\u2CA3':
                case '\u00FE': case '\u00DE': case '\u13E2':
                case '\uA4D1':
                    sb.Append('p'); break;
                // р/ρ: placeholder ambíguo p/r.
                case '\u0440': case '\u0420':
                case '\u03C1': case '\u03A1': case '\u03F1':
                    sb.Append('\u0440'); break;
                case '\u044F': case '\u042F':
                case '\u0279': case '\u0280': case '\u0281':
                case '\u1D19': case '\u1D1A':
                case '\u1D26': case '\u1D3F': case '\u02B3':
                case '\u1D63': case '\u0580': case '\u13A1':
                case '\u01A6':
                case '\u027C': case '\u027D': case '\u027E':
                case '\uA4E3':
                    sb.Append('r'); break;
                case '\u0455': case '\u0405':
                case '\u017F': case '\u0282': case '\u0283':
                case '\uA731': case '\u02E2': case '\u209B':
                case '\u13CD':
                case '\u01A7': case '\u01A8': case '\u01A9':
                case '\uA4E2':
                    sb.Append('s'); break;
                case '\u00DF':
                    sb.Append("ss"); break;
                case '\u0442': case '\u0422':
                case '\u03C4': case '\u03A4':
                case '\u0288': case '\u0287': case '\u1D1B':
                case '\u1D40': case '\u1D57': case '\u209C':
                case '\u0166': case '\u0167':
                case '\u057F': case '\u2CA6': case '\u2CA7':
                case '\u01AC': case '\u01AD': case '\u01AE':
                case '\uA4D4': case '\u13A2':
                    sb.Append('t'); break;
                case '\u0289': case '\u028A':
                case '\u1D1C': case '\u1D7E': case '\u1D1D':
                case '\u1D41': case '\u1D58': case '\u1D64':
                case '\u13ED': case '\u01B1': case '\uA4F4':
                    sb.Append('u'); break;
                // υ/у: placeholder ambíguo u/y.
                case '\u03C5': case '\u03A5': case '\u03D2':
                case '\u0443': case '\u0423':
                    sb.Append('\u03C5'); break;
                // ս: placeholder ambíguo u/s.
                case '\u057D': case '\u054D':
                    sb.Append('\u057D'); break;
                case '\u028B': case '\u028C': case '\u1D20':
                case '\u1D65': case '\u057E': case '\u13E4':
                case '\u2164': case '\u2174':
                    sb.Append('v'); break;
                case '\u0448': case '\u0428':
                case '\u0449': case '\u0429':
                case '\u1D21': case '\u1D42': case '\u02B7':
                case '\u13B3':
                    sb.Append('w'); break;
                case '\u2CAC': case '\u2CAD':
                case '\u02E3': case '\u2093':
                case '\u2169': case '\u2179': case '\uA4EB':
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    // Sentinela x das alças, não a letra x: como
                    // símbolo-leet ele também pode ser só separador
                    // inserido ("mi×ra" -> só-letras "mira"), leitura
                    // que mapear p/ 'x' perdia.
                    sb.Append('\uE000'); break;
                // х/χ: placeholder ambíguo x/h.
                case '\u0445': case '\u0425':
                case '\u03C7': case '\u03A7':
                    sb.Append('\u0445'); break;
                case '\u028F': case '\u1D7F': case '\u02B8':
                case '\u0575': case '\u2CA8': case '\u2CA9':
                case '\u13EF': case '\uA4EC':
                    sb.Append('y'); break;
                case '\u03B6': case '\u0396': case '\u1D22':
                case '\u0292': case '\u1DBB': case '\u13C3':
                    sb.Append('z'); break;
                // Símbolo vertical disfarçado de i/l ("m¡ra",
                // "m│ra", "retic│e"): sem mapear, ele era descartado
                // do texto plano e o termo quebrava — o controlador
                // já barrava e a fachada não. Vira o '|' leet, que
                // CharMatchesAlias lê como i E l e o MatchAliasAt
                // também pode pular como separador.
                case '\u00A1': case '\u00A6': case '\u2502':
                case '\u01C0': case '\u01C1': case '\u2223':
                case '\u2758':
                    sb.Append('|'); break;
                // União com as alças: armênio/copta que a fachada
                // não tinha e sentinelas de símbolo-letra
                // (ℛ/ℜ/ℝ/₨ -> ®=r, ℡ -> +=t, ℼ -> p/o,
                // φ/ф -> o/p) p/ o CharMatchesAlias decidir.
                case '\u0535': case '\u0537':
                    sb.Append('e'); break;
                case '\u053B': sb.Append('i'); break;
                case '\u053F': sb.Append('k'); break;
                case '\u053C': case '\u2C96': case '\u2C97':
                    sb.Append('l'); break;
                case '\u0546': sb.Append('n'); break;
                case '\u2CB0': case '\u2CB1':
                    sb.Append('o'); break;
                case '\u054A': case '\u2CA0': case '\u2CA1':
                    sb.Append('p'); break;
                case '\u054C': case '\u0550':
                    sb.Append('r'); break;
                case '\u054F': sb.Append('t'); break;
                case '\u054E': sb.Append('v'); break;
                // Ւ: placeholder ambíguo v/w (loja lê w).
                case '\u0552': case '\u0582':
                    sb.Append('\u0552'); break;
                // Λ/π placeholders do controlador (a/l e
                // p/o/n): o catálogo lia Λ=a e π=n, leitura
                // única que perdia "reticΛe"/"aimπoint".
                case '\u039B': sb.Append('\u039B'); break;
                case '\u03C0': case '\u03A0':
                    sb.Append('\u03C0'); break;
                // Ϻ/ϻ san: placeholder ambíguo c/s/m; ϼ: ρ p/r.
                case '\u03FA': case '\u03FB':
                    sb.Append('\u03FA'); break;
                case '\u03FC': sb.Append('\u0440'); break;
                case '\u0545': sb.Append('y'); break;
                case '\u211B': case '\u211C': case '\u211D':
                case '\u20A8':
                    sb.Append('\u00AE'); break;
                case '\u2121': sb.Append('+'); break;
                // ℹ vale i E l (alças): sentinela '|' p/ o
                // CharMatchesAlias testar as duas ("reticℹe").
                case '\u2139': sb.Append('|'); break;
                // °=o e ℮=e como dígito (0/3, alças): a leitura
                // substituição vale pelo alias e a inserida some
                // no só-letras ("mi°ra"/"r℮ticle" não escapam).
                case '\u00B0': sb.Append('0'); break;
                case '\u212E': sb.Append('3'); break;
                // ɣ placeholder ambíguo r/g (loja), não só r.
                case '\u0263': sb.Append('\u0263'); break;
                case '\u213C': sb.Append('\u03C0'); break;
                case '\u03C6': case '\u03A6':
                case '\u0444': case '\u0424':
                    sb.Append('\u03C6'); break;
                // União com loja/alças (auditoria: o catálogo era
                // o elo fraco — estes homóglifos já barravam nas
                // outras frentes e aqui nasciam como item): letra
                // latina estendida/IPA/modificadora/combinante,
                // small caps, letterlike, símbolo matemático,
                // grego/cirílico/armênio restantes e numeral
                // romano composto (ⅱ=ii em "skⅱl"). Agrupado pela
                // letra imitada; placeholder ambíguo idem acima.
                case '\u0417': case '\u0437':
                    sb.Append('3'); break;
                case '\u0427': case '\u0447':
                    sb.Append('4'); break;
                case '\u023A': case '\u0363': case '\u1D8F':
                case '\u1DF2': case '\u212B': case '\u2200': case '\u2C65':
                case '\uAB31':
                    sb.Append('a'); break;
                case '\u042C': case '\u044C': case '\u1D2E': case '\u1D5D':
                case '\u1D66': case '\u212C':
                    sb.Append('b'); break;
                case '\u023B': case '\u023C': case '\u0255': case '\u0368':
                case '\u03F6': case '\u03FD': case '\u03FE': case '\u03FF':
                case '\u0551': case '\u1DD7': case '\u2102': case '\u212D':
                case '\u2282': case '\uA792': case '\uA793': case '\uA794':
                case '\uA7C4': case '\uA7F2':
                    sb.Append('c'); break;
                case '\u018A': case '\u018B': case '\u018C': case '\u0221':
                case '\u0256': case '\u0257': case '\u0369': case '\u1D5F':
                case '\u1D6D': case '\u1D81': case '\u1D91': case '\u20AF':
                case '\u2145': case '\u2146': case '\u2202': case '\uA7C7':
                case '\uA7C8':
                    sb.Append('d'); break;
                case '\u0246': case '\u0247': case '\u0364': case '\u039E':
                case '\u03BE': case '\u1D92': case '\u2107': case '\u2130':
                case '\u2147': case '\u2203': case '\u2208': case '\u2C78':
                case '\uAB32': case '\uAB34':
                    sb.Append('e'); break;
                case '\u0556': case '\u0586': case '\u1DA0': case '\u2131':
                case '\u214E': case '\uA7F3':
                    sb.Append('f'); break;
                case '\u01E4': case '\u01E5': case '\u029B': case '\u1D83':
                case '\u1DDA': case '\u1DDB': case '\u2141': case '\uA7A0':
                case '\uA7A1':
                    sb.Append('g'); break;
                case '\u036A': case '\u1D34': case '\u210B':
                case '\u210C': case '\u210D': case '\u210E': case '\u2C67':
                case '\u2C68': case '\u2C8E': case '\u2C8F': case '\uA795':
                case '\uA7AA':
                    sb.Append('h'); break;
                case '\u0365': case '\u1D96': case '\u2110': case '\u2111':
                case '\u2129': case '\u2148': case '\uA7AE': case '\uA7FE':
                    sb.Append('i'); break;
                case '\u2161': case '\u2171':
                    sb.Append("ii"); break;
                case '\u2162': case '\u2172':
                    sb.Append("iii"); break;
                case '\u2163': case '\u2173':
                    sb.Append("iv"); break;
                case '\u2168': case '\u2178':
                    sb.Append("ix"); break;
                case '\u2149':
                    sb.Append('j'); break;
                case '\u0198': case '\u0199': case '\u1D84': case '\u1DDC':
                case '\u212A': case '\u2C69': case '\u2C6A': case '\uA740':
                case '\uA741': case '\uA742': case '\uA743': case '\uA744':
                case '\uA745': case '\uA7A2': case '\uA7A3':
                    sb.Append('k'); break;
                case '\u0234': case '\u023D': case '\u026B': case '\u026C':
                case '\u1D85': case '\u1DDD': case '\u1DDE': case '\u1DEC':
                case '\u2112': case '\u2142': case '\u2143':
                case '\u2C60': case '\u2C61': case '\u2C62': case '\uA748':
                case '\uA749': case '\uA78E': case '\uA7AD': case '\uAB37':
                case '\uAB38': case '\uAB39':
                    sb.Append('l'); break;
                case '\u036B': case '\u1D6F': case '\u1D86': case '\u1DDF':
                case '\u2133': case '\uAB3A':
                    sb.Append('m'); break;
                case '\u0149': case '\u0220': case '\u0235': case '\u1D70':
                case '\u1D87': case '\u1DE0': case '\u1DE1': case '\u2115':
                case '\u220F': case '\u2229': case '\uA790': case '\uA791':
                case '\uA7A4': case '\uA7A5': case '\uAB3B':
                    sb.Append('n'); break;
                case '\u0366': case '\u03F4': case '\u1DED': case '\u1DF3':
                case '\u2C7A': case '\uA74A': case '\uA74B': case '\uA74C':
                case '\uA74D': case '\uAB3D': case '\uAB3E':
                    sb.Append('o'); break;
                case '\u01A4': case '\u01A5': case '\u0553': case '\u0583':
                case '\u1D71': case '\u1D88': case '\u1DEE': case '\u2118':
                case '\u2119': case '\u2C63': case '\uA750': case '\uA751':
                case '\uA752': case '\uA753': case '\uA754': case '\uA755':
                    sb.Append('p'); break;
                case '\u024A': case '\u024B': case '\u02A0': case '\u03D8':
                case '\u03D9': case '\u211A': case '\u213A': case '\uA756':
                case '\uA757': case '\uA758': case '\uA759': case '\uA7AF':
                case '\uA7F4':
                    sb.Append('q'); break;
                case '\u024C': case '\u024D': case '\u036C': case '\u057C':
                case '\u1D72': case '\u1D73': case '\u1D89': case '\u1DCA':
                case '\u1DE2': case '\u1DE3': case '\u211E': case '\u211F':
                case '\u2C64': case '\uA75A': case '\uA75B': case '\uA7A6':
                case '\uA7A7': case '\uAB46': case '\uAB47': case '\uAB49':
                    sb.Append('r'); break;
                case '\u023F': case '\u1D74': case '\u1D8A': case '\u1DE4':
                case '\u2C7E': case '\uA7A8': case '\uA7A9': case '\uA7C5':
                case '\uA7C9': case '\uA7CA':
                    sb.Append('s'); break;
                case '\u01AB': case '\u0236': case '\u023E': case '\u036D':
                case '\u1D75': case '\u22A4': case '\u22A5': case '\u2C66':
                    sb.Append('t'); break;
                case '\u0244': case '\u0367': case '\u1D99': case '\u1DF0':
                case '\u1DF4': case '\u222A': case '\uA7B8': case '\uA7B9':
                case '\uAB4E': case '\uAB4F': case '\uAB52':
                    sb.Append('u'); break;
                case '\u01B2': case '\u036E': case '\u1D5B': case '\u1D8C':
                case '\u2123': case '\u2228': case '\u2C71': case '\u2C74':
                case '\u2C7D': case '\uA75E': case '\uA75F':
                    sb.Append('v'); break;
                case '\u2165': case '\u2175':
                    sb.Append("vi"); break;
                case '\u2166': case '\u2176':
                    sb.Append("vii"); break;
                case '\u2167': case '\u2177':
                    sb.Append("viii"); break;
                case '\u216A': case '\u217A':
                    sb.Append("xi"); break;
                case '\u216B': case '\u217B':
                    sb.Append("xii"); break;
                case '\u01B3': case '\u01B4': case '\u024E': case '\u024F':
                case '\u03A8': case '\u03C8': case '\u1EFE': case '\u1EFF':
                case '\u2144': case '\uAB5A':
                    sb.Append('y'); break;
                case '\u0536': case '\u2124': case '\u2128':
                    sb.Append('z'); break;
                case '\u0194': case '\u02E0': case '\u1D5E': case '\u1D67':
                    sb.Append('\u0263'); break;
                case '\u2211':
                    sb.Append('\u03C3'); break;
                case '\u1D60': case '\u1D69':
                    sb.Append('\u03C6'); break;
                case '\u1D68':
                    sb.Append('\u0440'); break;
                case '\u1D61': case '\u1D6A':
                    sb.Append('\u0445'); break;
                default: sb.Append(c); break;
            }
        }

        private static char AstralLetter(int codePoint)
        {
            if (codePoint >= 0x1D400 && codePoint <= 0x1D6A3)
            {
                int idx = (codePoint - 0x1D400) % 52;
                return (char)(idx < 26 ? 'A' + idx : 'a' + idx - 26);
            }
            if (codePoint >= 0x1D7CE && codePoint <= 0x1D7FF)
                return (char)('0' + (codePoint - 0x1D7CE) % 10);
            // Dotless i/j matemático e grego matemático (𝛼/𝜇/𝜌/
            // 𝜒/𝜂...): sem isto o par de surrogates era descartado
            // do texto plano e "𝜇ira" passava. Blocos de estilo
            // de 58 (maiúsculas, minúsculas, símbolos) a partir de
            // 1D6A8; a letra devolvida é a mesma imitação latina/
            // placeholder do mapa BMP (μ/γ/η/ν/р/с/σ/υ/φ/х/ω).
            if (codePoint == 0x1D6A4) return 'i';
            if (codePoint == 0x1D6A5) return 'j';
            if (codePoint >= 0x1D6A8 && codePoint <= 0x1D7C9)
            {
                const string greek =
                    "ab\u03B3de" + "z\u03B7oikl" + "\u03BC\u03BD" +
                    "eo" + "n\u0440o\u03C3t" + "\u03C5\u03C6" +
                    "\u0445y\u03C9" + "\0" +
                    "ab\u03B3de" + "z\u03B7oikl" + "\u03BC\u03BD" +
                    "eo" + "n\u0440\u0441\u03C3t" + "\u03C5\u03C6" +
                    "\u0445y\u03C9" + "deok\u03C6\u0440\u03C9";
                return greek[(codePoint - 0x1D6A8) % 58];
            }
            // Letra parentesada astral (🄐-🄩) e dígito com
            // ponto/vírgula/cercado astral: idem cercada do BMP,
            // "🄼ira" não pode depender do FormKD do runtime.
            if (codePoint >= 0x1F110 && codePoint <= 0x1F129)
                return (char)('A' + codePoint - 0x1F110);
            if (codePoint == 0x1F12A) return 'S';
            if (codePoint == 0x1F12B) return 'C';
            if (codePoint == 0x1F12C) return 'R';
            if (codePoint >= 0x1F100 && codePoint <= 0x1F10A)
                return (char)('0' + Math.Max(0,
                    codePoint - 0x1F101));
            if (codePoint >= 0x1F10B && codePoint <= 0x1F10D)
                return '0';
            // Cercadas/quadradas/regionais astrais: sem isto o par
            // de surrogates quebrava o token e "🄼ira"/"🇲ira"
            // passavam com o resto ASCII inocente.
            if ((codePoint >= 0x1F130 && codePoint <= 0x1F149) ||
                (codePoint >= 0x1F150 && codePoint <= 0x1F169) ||
                (codePoint >= 0x1F170 && codePoint <= 0x1F189) ||
                (codePoint >= 0x1F1E6 && codePoint <= 0x1F1FF))
            {
                int start = codePoint >= 0x1F1E6 ? 0x1F1E6 :
                    codePoint >= 0x1F170 ? 0x1F170 :
                    codePoint >= 0x1F150 ? 0x1F150 : 0x1F130;
                return (char)('A' + codePoint - start);
            }
            return '\0';
        }
        /// <summary>
        /// O usuário vai mover o elemento: o shift visual do re-clamp
        /// vira o offset lógico de partida e a posição passa a ser
        /// dele (PositionEdited), então clamps seguintes materializam
        /// em Current como antes desta frente.
        /// </summary>
        private static void AdoptDisplayClamp(Entry e)
        {
            e.Current.Offset += e.DisplayClampShift;
            e.DisplayClampShift = Vector2.zero;
            e.PositionEdited = true;
        }

        // ---------- descoberta e aplicação ----------

        /// <summary>
        /// Procura elementos ainda não encontrados (ex.: botão de mira criado
        /// depois) e captura a posição/tamanho originais deles antes de
        /// aplicar o layout salvo. Elementos destruídos e recriados são
        /// redescobertos com a nova base.
        /// </summary>
        public void RefreshElements(bool clamp = true)
        {
            // Redescoberta no meio da transição (assinante
            // síncrono) adotaria/aplicaria sobre o salvar/cancelar
            // em curso; a abertura usa o núcleo interno.
            if (m_Transitioning) return;
            Exception first = null;
            try { RefreshElementsCore(clamp); }
            catch (Exception ex) { first = ex; }
            // Alvo/produtor que nasceu com o editor aberto e foi
            // adotado por esta chamada externa entra na quarentena
            // já, sem esperar o ciclo do Update (que também
            // quarentena; idempotente) — inclusive se a
            // redescoberta lançou no meio depois de adotar:
            // produtor novo vivo atrás do overlay com latch não
            // espera o próximo ciclo só porque um ApplyEntry
            // falhou. A exceção da redescoberta vem primeiro.
            if (IsOpen)
            {
                try { QuarantineProducerToggle(enabled: false); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        private void RefreshElementsCore(bool clamp = true)
        {
            if (m_Root == null) return;
            foreach (Entry e in m_Entries)
            {
                // Alvo adotado que virou mira depois da descoberta
                // (renomeado p/ "Mirinha" ou reparentado p/ dentro
                // do contêiner dela, ou p/ dentro do overlay):
                // desadota antes de qualquer aplicação e a
                // redescoberta abaixo procura o elemento legítimo.
                // Sem isto a guarda do FindElement só valia no dia
                // da adoção e o clamp/alpha passava a mover a mira.
                if (e.Found && (IsCrosshairTarget(e.Target) ||
                                IsUnderOverlay(e.Target)))
                    DetachTarget(e);
                if (e.Found) continue;
                RectTransform found = FindElement(e.Def);
                if (found == null)
                {
                    if (e.Handle != null) e.Handle.gameObject.SetActive(false);
                    continue;
                }
                e.Target = found;
                e.BaseAnchoredPos = found.anchoredPosition;
                e.BaseScale = found.localScale;
                e.DisplayClampShift = Vector2.zero;
                if (!IsOpen)
                {
                    // Lógico salvo (GetSaved), como na Init: a prévia
                    // do ApplyEntry impõe o piso grupo×slot na tela
                    // sem elevar o Current que um Salvar regravaria.
                    e.Current = HudLayoutStore.GetSaved(e.Def.Id);
                    e.PositionEdited = false;
                }
                ApplyEntry(e, clamp);
                if (e.Handle != null) e.Handle.gameObject.SetActive(IsOpen);
            }
        }

        private RectTransform FindElement(HudElementDefinition def)
        {
            foreach (string path in def.Paths)
            {
                Transform t = m_Root.Find(path);
                if (t is RectTransform rt && !IsUnderOverlay(rt) &&
                    !IsCrosshairTarget(rt)) return rt;
            }
            if (def.FallbackNames.Length == 0) return null;
            RectTransform[] all = m_Root.GetComponentsInChildren<RectTransform>(true);
            foreach (string name in def.FallbackNames)
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name && !IsUnderOverlay(all[i]) &&
                    !IsCrosshairTarget(all[i]))
                    return all[i];
            }
            return null;
        }

        /// <summary>
        /// Alvo é a mira central ou mora dentro do contêiner dela
        /// (nome do alvo ou de um ancestral até a raiz bate na regra
        /// de token de <see cref="IsCrosshairId"/>): nunca é adotado
        /// como elemento personalizável, mesmo se um caminho/nome de
        /// reserva do catálogo um dia apontar p/ lá (ex.: o legado
        /// "Crosshair/AimButton"). O botão de mirar atual é filho
        /// direto da raiz ("AimButton") e nenhum ancestral legítimo
        /// tem token de mira, então nada do catálogo atual é barrado.
        /// </summary>
        private bool IsCrosshairTarget(RectTransform target)
        {
            for (Transform t = target; t != null && t != m_Root;
                 t = t.parent)
                if (IsCrosshairId(t.name)) return true;
            return false;
        }

        /// <summary>
        /// Solta o alvo adotado sem tocar no objeto: entrada volta
        /// a "não encontrada" (sem alça, sem clamp/alpha) e os
        /// caches por alvo são limpos p/ a redescoberta não
        /// reaproveitar CanvasGroup/Canvas da mira.
        /// </summary>
        private void DetachTarget(Entry e)
        {
            // Desfazer o que já foi aplicado: só soltar a referência
            // deixava a mira (renomeada/reparentada depois da
            // adoção) com offset/escala/alpha do elemento p/ sempre
            // — mira nunca é item, nem por resíduo. Volta à base
            // capturada na adoção e ao estado de alpha anterior à
            // primeira escrita (grupo dinâmico idem); grupo que
            // esta frente criou é removido, não deixado na mira
            // com blocksRaycasts ligado. Cada passo tentado mesmo
            // se um lançar.
            if (m_ResizeId == e.Def.Id) m_ResizeId = null;
            if (e.Target != null)
            {
                try { e.Target.anchoredPosition = e.BaseAnchoredPos; }
                catch { }
                try { e.Target.localScale = e.BaseScale; }
                catch { }
                try
                {
                    if (e.DynamicCanvas != null)
                        e.DynamicCanvas.ElementAlpha =
                            e.DynamicCanvasCapturedFor == e.DynamicCanvas
                                ? e.BaseDynamicElementAlpha : 1f;
                }
                catch { }
                try
                {
                    if (e.AlphaGroup != null &&
                        e.AlphaGroupCapturedFor == e.AlphaGroup)
                    {
                        if (e.AlphaGroupOwned)
                        {
                            // Neutro até a remoção valer (Destroy
                            // é adiado p/ o fim do frame): alpha
                            // cheio sem bloquear raycast nem
                            // interação que não existia antes.
                            e.AlphaGroup.alpha = 1f;
                            e.AlphaGroup.interactable = false;
                            e.AlphaGroup.blocksRaycasts = false;
                            Destroy(e.AlphaGroup);
                        }
                        else
                        {
                            e.AlphaGroup.alpha = e.BaseAlphaGroupAlpha;
                            e.AlphaGroup.interactable =
                                e.BaseAlphaGroupInteractable;
                            e.AlphaGroup.blocksRaycasts =
                                e.BaseAlphaGroupBlocksRaycasts;
                        }
                    }
                    else if (e.AlphaGroup != null)
                    {
                        e.AlphaGroup.alpha = 1f;
                        e.AlphaGroup.interactable = true;
                        e.AlphaGroup.blocksRaycasts = true;
                    }
                }
                catch { }
            }
            e.Target = null;
            e.AlphaGroup = null;
            e.AlphaGroupCapturedFor = null;
            e.AlphaGroupOwned = false;
            e.DynamicCanvasCapturedFor = null;
            e.OwnCanvas = null;
            e.DynamicCanvas = null;
            e.DisplayClampShift = Vector2.zero;
            if (e.Handle != null) e.Handle.gameObject.SetActive(false);
        }

        private bool IsUnderOverlay(Transform t)
        {
            return m_Overlay != null &&
                   (t == m_Overlay || t.IsChildOf(m_Overlay));
        }

        /// <summary>
        /// Layout que a PRÉVIA aplica na tela: o Current saneado e, p/
        /// slot do inventário rápido, elevado por SanitizeEffective até
        /// o produto grupo×slot respeitar o piso efetivo — com
        /// alpha/escala ATUAIS do grupo (a prévia em edição, não o
        /// salvo; é p/ isso que o SanitizeEffective existe). Cópia:
        /// o Current do slot nunca é mutado aqui, então baixar o grupo
        /// não apaga o valor do jogador e subir o grupo devolve o slot
        /// ao valor dele sem reajuste. Elemento sem grupo (inclusive o
        /// próprio grupo) volta só com o piso individual. O ancestral
        /// que entra no piso é o produto CUMULATIVO renderizado
        /// (prévia do grupo × ancestrais dele), não só o Current do
        /// grupo: com aninhamento além de um nível, grupo já elevado
        /// pelo piso dele ainda renderiza multiplicado pelo pai, e
        /// usar só o Current subestimaria o denominador e deixaria o
        /// produto final abaixo do piso. No catálogo atual (1 nível:
        /// inventário×slots) o cumulativo é a prévia saneada do
        /// próprio grupo — mesmo resultado de antes.
        /// </summary>
        private HudElementLayout PreviewLayout(Entry e)
        {
            Entry group = ParentEntryOf(e);
            if (group == null)
            {
                // Pai declarado sem entrada (catálogo só com os
                // filhos, ou grupo filtrado): o piso ainda vale
                // contra o pai SALVO — antes caía na sobrecarga
                // com id, que só conhece o par fixo
                // inventário×slots e deixava filho de grupo
                // declarado sem piso nenhum. Pai que é a mira
                // nunca entra como denominador (mira não é item).
                string parentId = e.Def.ParentId;
                if (SavedAncestorProduct(e.Def.Id, parentId, null,
                        out float savedAlpha, out float savedScale))
                {
                    return EffectivePreview(
                        e.Current, savedAlpha, savedScale);
                }
                // Sem grupo: sobrecarga com id (piso do par fixo
                // com o grupo salvo, se for slot; senão só o
                // saneamento individual).
                return HudLayoutStore.Sanitize(e.Def.Id, e.Current);
            }
            // Cadeia de ancestrais grupo -> ... -> topo, dobrada de
            // cima p/ baixo: o topo entra com a prévia individual
            // dele, cada nível abaixo é elevado contra o produto
            // cumulativo acima dele e multiplica esse produto —
            // o denominador final é exatamente o que o grupo
            // renderiza. Equivale à recursão anterior (conferido
            // por simulação), mas sem teto de profundidade que
            // perdia o piso em aninhamento fundo e sem o custo
            // exponencial da recursão que revisita ancestrais;
            // ParentId cíclico/auto-referente para no visitado e
            // o topo do ciclo entra individual. Só leitura:
            // nenhum Current é mutado aqui.
            var chain = new List<Entry>();
            var seen = new HashSet<Entry> { e };
            Entry cursor = group;
            while (cursor != null && seen.Add(cursor))
            {
                chain.Add(cursor);
                cursor = ParentEntryOf(cursor);
            }
            Entry top = chain[chain.Count - 1];
            float cumulativeAlpha;
            float cumulativeScale;
            string topParentId = top.Def.ParentId;
            // Sem exigir cursor == null: em ParentId cíclico o
            // cursor é a entrada já visitada que fechou o ciclo,
            // mas o ancestral SALVO acima do topo (pai declarado
            // ausente e/ou o inventário do par fixo, quando o topo
            // é slot) continua multiplicando a renderização —
            // SavedAncestorProduct já não conta pai com entrada
            // nem o que está na cadeia, então não duplica fator.
            if (SavedAncestorProduct(top.Def.Id, topParentId, seen,
                    out float savedAboveAlpha,
                    out float savedAboveScale))
            {
                // Acima do topo há ancestral sem entrada (pai
                // declarado filtrado/ausente e/ou o inventário
                // rápido do par fixo, quando o topo é um slot e
                // o grupo não virou entrada): o produto
                // renderizado inclui o alpha/escala salvos dele,
                // então ele entra no cumulativo (e o topo é
                // elevado contra ele) em vez de o piso do filho
                // ser calculado como se ele não existisse. Antes,
                // slot no topo sem entrada do inventário entrava
                // só com a prévia já elevada contra o inventário
                // salvo, sem multiplicar o inventário no
                // cumulativo — o filho abaixo ficava sem piso
                // (produto final grupo×slot×filho abaixo do
                // mínimo com todos no piso individual).
                HudElementLayout topPreview =
                    EffectivePreview(top.Current,
                        savedAboveAlpha, savedAboveScale);
                cumulativeAlpha = savedAboveAlpha * topPreview.Alpha;
                cumulativeScale = savedAboveScale * topPreview.Scale;
            }
            else
            {
                HudElementLayout topPreview =
                    HudLayoutStore.Sanitize(top.Def.Id, top.Current);
                cumulativeAlpha = topPreview.Alpha;
                cumulativeScale = topPreview.Scale;
            }
            for (int i = chain.Count - 2; i >= 0; i--)
            {
                HudElementLayout preview =
                    EffectivePreview(chain[i].Current,
                        cumulativeAlpha, cumulativeScale);
                cumulativeAlpha *= preview.Alpha;
                cumulativeScale *= preview.Scale;
            }
            return EffectivePreview(
                e.Current, cumulativeAlpha, cumulativeScale);
        }

        /// <summary>
        /// SanitizeEffective da loja + compensação do cumulativo:
        /// o produto cumulativo de ancestrais pode ficar abaixo
        /// do piso individual — dois grupos a 60% renderizam
        /// 36%, e elevar o filho só até 60/60=100% deixava o
        /// produto final em 36%, abaixo do piso efetivo, mesmo
        /// havendo teto p/ compensar (filho a 160% renderiza
        /// 57,6%, o mais perto do piso que o teto individual
        /// permite; idem alpha). Aqui a elevação usa o
        /// cumulativo real, limitada aos tetos individuais; a
        /// loja hoje faz a mesma conta sem clamp do ancestral,
        /// então a compensação é salvaguarda idempotente (Max
        /// do mesmo valor), não elevação dupla. Só a cópia de
        /// prévia é elevada — Current nunca é mutado.
        /// </summary>
        private static HudElementLayout EffectivePreview(
            HudElementLayout layout, float ancestorAlpha,
            float ancestorScale)
        {
            HudElementLayout preview = HudLayoutStore.SanitizeEffective(
                layout, ancestorAlpha, ancestorScale);
            if (ancestorAlpha > 0f &&
                !float.IsNaN(ancestorAlpha) &&
                !float.IsInfinity(ancestorAlpha))
                preview.Alpha = Mathf.Max(preview.Alpha, Mathf.Clamp(
                    HudLayoutStore.MinEffectiveAlpha / ancestorAlpha,
                    HudLayoutStore.MinAlpha, HudLayoutStore.MaxAlpha));
            if (ancestorScale > 0f &&
                !float.IsNaN(ancestorScale) &&
                !float.IsInfinity(ancestorScale))
                preview.Scale = Mathf.Max(preview.Scale, Mathf.Clamp(
                    HudLayoutStore.MinEffectiveScale / ancestorScale,
                    HudLayoutStore.MinScale, HudLayoutStore.MaxScale));
            return preview;
        }

        /// <summary>
        /// Produto alpha/escala SALVO dos ancestrais sem entrada
        /// acima de um elemento: pai declarado ausente/filtrado
        /// e, p/ slot do inventário rápido, o próprio inventário
        /// quando ele não virou entrada (e não está na cadeia já
        /// visitada). Pai que é a mira nunca entra (mira não é
        /// item nem denominador do piso) e ancestral com entrada
        /// entra pela cadeia do PreviewLayout, não por aqui —
        /// contar os dois duplicaria o fator. False = nenhum
        /// ancestral salvo acima.
        /// </summary>
        private bool SavedAncestorProduct(string elementId,
            string declaredParentId, HashSet<Entry> seen,
            out float alpha, out float scale)
        {
            alpha = 1f;
            scale = 1f;
            bool any = false;
            string counted = null;
            if (declaredParentId != null &&
                declaredParentId != elementId &&
                !IsCrosshairId(declaredParentId) &&
                !m_ById.ContainsKey(declaredParentId))
            {
                HudElementLayout saved =
                    HudLayoutStore.GetSaved(declaredParentId);
                alpha *= saved.Alpha;
                scale *= saved.Scale;
                counted = declaredParentId;
                any = true;
            }
            if (IsQuickInventorySlot(elementId) &&
                counted != QuickInventoryId &&
                !m_ById.ContainsKey(QuickInventoryId) &&
                (seen == null ||
                 !SeenContainsId(seen, QuickInventoryId)))
            {
                HudElementLayout saved =
                    HudLayoutStore.GetSaved(QuickInventoryId);
                alpha *= saved.Alpha;
                scale *= saved.Scale;
                any = true;
            }
            return any;
        }

        private static bool SeenContainsId(HashSet<Entry> seen,
            string elementId)
        {
            foreach (Entry entry in seen)
                if (entry.Def.Id == elementId) return true;
            return false;
        }

        /// <summary>
        /// Entrada do grupo pai: pelo ParentId DECLARADO no
        /// catálogo (se o aninhamento mudar, a prévia acompanha a
        /// declaração) e, sem ela, pelo par fixo
        /// inventário×slots (declaração ausente não perde o
        /// piso). Pai = a própria entrada é declaração inválida
        /// e não conta; pai que é a mira nunca tem entrada
        /// (filtrada na Init), então nunca vira denominador.
        /// </summary>
        private Entry ParentEntryOf(Entry e)
        {
            string parentId = e.Def.ParentId;
            if (parentId != null && parentId != e.Def.Id &&
                m_ById.TryGetValue(parentId, out Entry group))
                return group;
            if (IsQuickInventorySlot(e.Def.Id) &&
                e.Def.Id != QuickInventoryId &&
                m_ById.TryGetValue(QuickInventoryId, out Entry fixedGroup))
                return fixedGroup;
            return null;
        }

        private static bool IsQuickInventorySlot(string elementId)
        {
            foreach (string slotId in QuickInventorySlotIds)
                if (elementId == slotId) return true;
            return false;
        }

        private void ApplyEntry(Entry e, bool clamp) =>
            ApplyEntry(e, clamp, new HashSet<Entry>());

        private void ApplyEntry(Entry e, bool clamp,
            HashSet<Entry> visited)
        {
            // Visitado em vez de teto de profundidade: cascata
            // fundo/cíclica termina sem perder filho além de um
            // limite arbitrário (filho não reaplicado ficava com
            // a prévia velha, abaixo do piso, ao baixar o grupo).
            if (!visited.Add(e)) return;
            Exception first = null;
            try
            {
                // Alvo que virou mira/overlay depois da adoção nunca
                // é aplicado (ver RefreshElements): desadota e só a
                // cascata dos filhos continua.
                if (e.Found && (IsCrosshairTarget(e.Target) ||
                                IsUnderOverlay(e.Target)))
                    DetachTarget(e);
                if (e.Found)
                {
                    // Saneamento só INDIVIDUAL no Current (como antes); o
                    // piso efetivo grupo×slot vale apenas na cópia de
                    // prévia abaixo, sem mutar o Current do slot.
                    e.Current = HudLayoutStore.Sanitize(e.Current);
                    HudElementLayout preview = PreviewLayout(e);
                    // Parte sempre do offset lógico: shift visual antigo
                    // nunca sobrevive a uma reaplicação (tela maior = shift
                    // zero e o elemento volta sozinho ao lugar salvo).
                    e.DisplayClampShift = Vector2.zero;
                    e.Target.anchoredPosition =
                        e.BaseAnchoredPos + preview.Offset;
                    e.Target.localScale = new Vector3(
                        e.BaseScale.x * preview.Scale,
                        e.BaseScale.y * preview.Scale,
                        e.BaseScale.z);
                    ApplyAlpha(e, preview.Alpha);
                    if (clamp) ClampEntryInsideRoot(e);
                }
            }
            catch (Exception ex) { first = ex; }
            // Grupo reaplicado (slider/alça de tamanho ou opacidade,
            // restaurar, cancelar, re-clamp): a prévia dos slots
            // depende do alpha/escala atuais dele, então eles são
            // reaplicados em cascata já com o grupo no lugar — mesmo
            // se o alvo do grupo ainda não foi descoberto (o Current
            // dele já manda no piso). Filhos pelo ParentId declarado
            // E pelo par fixo inventário×slots (declaração ausente
            // não perde a cascata); o conjunto de visitados limita
            // a recursão p/ um ParentId cíclico/auto-referente de
            // catálogo futuro não travar a aplicação, sem teto de
            // profundidade. Reaplicar é idempotente (os laços que
            // aplicam todas as entradas passam pelos slots de novo
            // sem mudar nada, pois o Current deles não muda).
            // A cascata roda mesmo se aplicar o grupo lançou
            // (alpha/clamp): filho com prévia velha abaixo do
            // piso é pior que a exceção, e um filho que lança
            // não abandona os irmãos. A primeira exceção (a do
            // grupo, se houve) segue no fim.
            foreach (Entry child in m_Entries)
                if (child != e && child.Def.ParentId == e.Def.Id)
                {
                    try { ApplyEntry(child, clamp, visited); }
                    catch (Exception ex)
                    {
                        if (first == null) first = ex;
                    }
                }
            if (e.Def.Id == QuickInventoryId)
                foreach (string slotId in QuickInventorySlotIds)
                    if (m_ById.TryGetValue(slotId, out Entry slot) &&
                        slot.Def.ParentId != e.Def.Id)
                    {
                        try { ApplyEntry(slot, clamp, visited); }
                        catch (Exception ex)
                        {
                            if (first == null) first = ex;
                        }
                    }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Opacidade do elemento via CanvasGroup próprio (ver o resumo da
        /// classe). Criado na primeira aplicação; se o elemento for destruído
        /// e recriado, o grupo novo nasce aqui de novo. Grupo aninhado
        /// multiplica: opacidade do inventário × a de cada slot, por exemplo.
        /// Alvo com sub-canvas dinâmico (minimapa): delega a opacidade
        /// salva ao HudDynamicCanvas (ElementAlpha), que aplica na hora
        /// o produto com raiz/ancestrais — escrita em menu (slider
        /// programático, restaurar padrão) não vaza um frame, e o
        /// LateUpdate do componente mantém o produto nas transições.
        /// Nunca escrever group.alpha direto nesse caso: ali mora o
        /// produto, não a opacidade salva. O alpha recebido é o da
        /// PRÉVIA (PreviewLayout, já com o piso efetivo grupo×slot p/
        /// slot do inventário); Current.Alpha fica intacto.
        /// </summary>
        private void ApplyAlpha(Entry e, float previewAlpha)
        {
            if (e.AlphaGroup == null || e.AlphaGroup.gameObject != e.Target.gameObject)
            {
                e.AlphaGroup = e.Target.GetComponent<CanvasGroup>();
                e.AlphaGroupOwned = e.AlphaGroup == null;
                if (e.AlphaGroup == null)
                    e.AlphaGroup = e.Target.gameObject.AddComponent<CanvasGroup>();
            }
            // Captura o estado anterior à primeira escrita neste
            // grupo/alvo dinâmico (DetachTarget devolve exatamente
            // isto se o alvo virar mira); grupo trocado (alvo
            // recriado) recaptura, grupo nosso nasce neutro.
            if (e.AlphaGroupCapturedFor != e.AlphaGroup)
            {
                e.AlphaGroupCapturedFor = e.AlphaGroup;
                e.BaseAlphaGroupAlpha = e.AlphaGroup.alpha;
                e.BaseAlphaGroupInteractable = e.AlphaGroup.interactable;
                e.BaseAlphaGroupBlocksRaycasts =
                    e.AlphaGroup.blocksRaycasts;
            }
            HudDynamicCanvas dynamic = DynamicCanvasOf(e);
            if (dynamic != null)
            {
                if (e.DynamicCanvasCapturedFor != dynamic)
                {
                    e.DynamicCanvasCapturedFor = dynamic;
                    e.BaseDynamicElementAlpha = dynamic.ElementAlpha;
                }
                dynamic.ElementAlpha = previewAlpha;
            }
            else
            {
                float alpha = EffectiveAlpha(e, previewAlpha);
                if (!Mathf.Approximately(e.AlphaGroup.alpha, alpha))
                    e.AlphaGroup.alpha = alpha;
            }
            MirrorRootGroup(e.AlphaGroup);
        }

        /// <summary>
        /// Canvas próprio do alvo, se houver (cache na entrada; alvo
        /// destruído/recriado volta a procurar pelo fake-null). Null =
        /// elemento comum, que herda o alpha raiz pela hierarquia.
        /// </summary>
        private Canvas OwnCanvasOf(Entry e)
        {
            if (e.OwnCanvas == null && e.Target != null)
                e.OwnCanvas = e.Target.GetComponent<Canvas>();
            return e.OwnCanvas;
        }

        /// <summary>
        /// Espelho oficial de alpha do alvo, se houver (cache na
        /// entrada, mesma regra do OwnCanvasOf).
        /// </summary>
        private HudDynamicCanvas DynamicCanvasOf(Entry e)
        {
            if (e.DynamicCanvas == null && e.Target != null)
                e.DynamicCanvas = e.Target.GetComponent<HudDynamicCanvas>();
            return e.DynamicCanvas;
        }

        private float RootAlpha
        {
            get
            {
                if (m_RootGroup == null && m_Root != null)
                    m_RootGroup = m_Root.GetComponentInParent<CanvasGroup>();
                return m_RootGroup != null ? m_RootGroup.alpha : 1f;
            }
        }

        /// <summary>
        /// Alpha a aplicar direto no grupo (reserva, sem
        /// HudDynamicCanvas): a opacidade salva, multiplicada pelo
        /// alpha raiz SÓ se o alvo tem Canvas próprio estrangeiro (o
        /// alpha ancestral não atravessa o Canvas aninhado; sem Canvas
        /// próprio ele já é herdado e multiplicar daria o quadrado).
        /// Recebe o alpha da prévia (piso efetivo já aplicado);
        /// Current.Alpha nunca é tocado aqui.
        /// </summary>
        private float EffectiveAlpha(Entry e, float previewAlpha)
        {
            return OwnCanvasOf(e) != null
                ? previewAlpha * RootAlpha
                : previewAlpha;
        }

        /// <summary>
        /// Espelha interactable/blocksRaycasts do grupo raiz do HUD nos
        /// grupos por elemento: quem lê GetComponentInParent&lt;CanvasGroup&gt;
        /// (joystick/botões/mira/câmera) continua enxergando exatamente o
        /// estado que o HudBootstrap pôs na raiz.
        /// </summary>
        private void MirrorRootGroup(CanvasGroup group)
        {
            if (group == null) return;
            bool interactable = m_RootGroup == null || m_RootGroup.interactable;
            bool blocks = m_RootGroup == null || m_RootGroup.blocksRaycasts;
            if (group.interactable != interactable)
                group.interactable = interactable;
            if (group.blocksRaycasts != blocks)
                group.blocksRaycasts = blocks;
        }

        private void SyncAlphaGroups()
        {
            if (m_RootGroup == null && m_Root != null)
                m_RootGroup = m_Root.GetComponentInParent<CanvasGroup>();
            // Um elemento que lança não deixa os seguintes sem
            // espelho (alpha de menu vazando / piso desfeito no
            // frame seguinte): cada um é tentado e a primeira
            // exceção segue no fim.
            Exception first = null;
            foreach (Entry e in m_Entries)
            {
              try
              {
                // Alvo que virou mira/overlay depois da adoção
                // (renomeado/reparentado): desadota aqui também —
                // este LateUpdate roda todo frame mesmo sem
                // redescoberta (Update só redescobre se falta
                // elemento) e sem isto o espelho abaixo seguia
                // escrevendo alpha/interactable/blocksRaycasts na
                // mira p/ sempre. DetachTarget devolve a base e
                // apaga a alça; a redescoberta acha o legítimo.
                if (e.Found && (IsCrosshairTarget(e.Target) ||
                                IsUnderOverlay(e.Target)))
                {
                    DetachTarget(e);
                    continue;
                }
                if (e.AlphaGroup == null) continue;
                MirrorRootGroup(e.AlphaGroup);
                // Sub-canvas dinâmico (minimapa): quem mantém o
                // produto opacidade × raiz × ancestrais é o
                // HudDynamicCanvas no LateUpdate dele — escrever aqui
                // também sobrescreveria o produto completo pelo
                // parcial (só raiz). Só o Canvas estrangeiro sem o
                // componente cai no espelho de reserva abaixo: produto
                // opacidade da prévia (piso efetivo grupo×slot já
                // aplicado, p/ este espelho não desfazer a elevação do
                // ApplyAlpha no frame seguinte) × alpha raiz, escrita
                // só na transição, sem tocar na opacidade salva. Sem
                // Canvas próprio, nada: o alpha raiz já é herdado e
                // multiplicar daria alpha ao quadrado.
                if (DynamicCanvasOf(e) != null) continue;
                if (OwnCanvasOf(e) == null) continue;
                float alpha = PreviewLayout(e).Alpha * RootAlpha;
                if (!Mathf.Approximately(e.AlphaGroup.alpha, alpha))
                    e.AlphaGroup.alpha = alpha;
              }
              catch (Exception ex)
              {
                  if (first == null) first = ex;
              }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Limite são de posição: o retângulo do elemento (já escalado) fica
        /// inteiro dentro da área segura, com 2u de margem. Elemento maior
        /// que a tela é centralizado no eixo que não cabe (a escala salva
        /// nunca é encolhida). NÃO DESTRUTIVO para quem o usuário não
        /// moveu nesta sessão: o deslocamento vai para DisplayClampShift
        /// (só anchoredPosition) e Current.Offset fica intacto, então
        /// Salvar não grava o layout encolhido para esta tela. Para
        /// elemento já movido pelo usuário (PositionEdited), materializa
        /// em Current como antes.
        /// </summary>
        private void ClampEntryInsideRoot(Entry e)
        {
            if (!e.Found || m_Root == null) return;
            Rect rootRect = m_Root.rect;
            if (rootRect.width <= 0f || rootRect.height <= 0f) return;
            BoundsInRoot(e, out Vector2 min, out Vector2 max);
            const float margin = 2f;
            Vector2 shift = Vector2.zero;
            shift.x = AxisShift(min.x, max.x,
                rootRect.xMin + margin, rootRect.xMax - margin);
            shift.y = AxisShift(min.y, max.y,
                rootRect.yMin + margin, rootRect.yMax - margin);
            if (shift.sqrMagnitude < 0.0001f) return;
            Vector2 shiftAnchored =
                shift / ParentScaleRelativeToRoot(e.Target);
            if (e.PositionEdited)
            {
                e.Current.Offset += shiftAnchored;
                e.DisplayClampShift = Vector2.zero;
            }
            else
            {
                e.DisplayClampShift = shiftAnchored;
            }
            e.Target.anchoredPosition = e.BaseAnchoredPos +
                e.Current.Offset + e.DisplayClampShift;
        }

        private static float AxisShift(float min, float max, float lo, float hi)
        {
            if (max - min >= hi - lo) return (lo + hi - min - max) * 0.5f;
            if (min < lo) return lo - min;
            if (max > hi) return hi - max;
            return 0f;
        }

        /// <summary>Retângulo do elemento em coordenadas locais da raiz segura.</summary>
        private void BoundsInRoot(Entry e, out Vector2 min, out Vector2 max)
        {
            e.Target.GetWorldCorners(m_Corners);
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = m_Root.InverseTransformPoint(m_Corners[i]);
                min = Vector2.Min(min, new Vector2(local.x, local.y));
                max = Vector2.Max(max, new Vector2(local.x, local.y));
            }
        }

        private Vector2 ElementCenterInRoot(Entry e)
        {
            BoundsInRoot(e, out Vector2 min, out Vector2 max);
            return (min + max) * 0.5f;
        }

        private Vector2 PointerInRoot(PointerEventData eventData)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Root, eventData.position, eventData.pressEventCamera,
                    out Vector2 local))
                return local;
            return Vector2.zero;
        }

        /// <summary>
        /// Escala acumulada dos pais do elemento em relação à raiz (1 para
        /// quase todos; slots dentro do inventário escalado, por exemplo,
        /// têm a escala do grupo). Converte delta de tela/canvas para as
        /// unidades de anchoredPosition do elemento.
        /// </summary>
        private float ParentScaleRelativeToRoot(RectTransform target)
        {
            Transform parent = target != null ? target.parent : null;
            if (parent == null || m_Root == null) return 1f;
            float rootScale = Mathf.Abs(m_Root.lossyScale.x);
            float parentScale = Mathf.Abs(parent.lossyScale.x);
            if (rootScale < 0.0001f || parentScale < 0.0001f) return 1f;
            return parentScale / rootScale;
        }

        // ---------- entrada do jogo enquanto edita ----------

        /// <summary>
        /// Desligar é idempotente e acumulativo: pode ser chamado de
        /// novo com o editor aberto (redescoberta no Update) p/
        /// adotar produtor de input que nasceu depois da abertura,
        /// sem perder quem já estava desligado — limpar a lista aqui
        /// esqueceria os primeiros e o Salvar/Cancelar nunca os
        /// religaria. Quem já está desligado é pulado (não entra na
        /// lista, então o fechar não religa o que outro sistema
        /// desligou); religar esvazia a lista, como antes.
        ///
        /// EXCEÇÃO de um produtor não interrompe os demais: o
        /// OnDisable/OnEnable de um que lança não pode deixar os
        /// seguintes vivos atrás do overlay (desligar) nem
        /// desligados p/ sempre (religar, com a lista já limpa e
        /// nenhum Close posterior p/ alcançá-los). Cada item é
        /// tentado, a PRIMEIRA exceção é relançada no fim. Ao
        /// desligar, o item entra na lista ANTES de desligar: se o
        /// OnDisable dele lançar (ou fechar o editor de forma
        /// síncrona), o fechar ainda sabe religá-lo. Bordas
        /// reentrantes: desligar com o editor já fechado no meio do
        /// laço (Close síncrono de um OnDisable na redescoberta do
        /// Update, fora da trava de transição) para na hora — o
        /// Close já religou a lista e seguir desligando prenderia
        /// produtor com o editor fechado; religar com o editor
        /// reaberto no meio do laço (Open síncrono de um OnEnable
        /// fora da trava, ex.: OnDisable/entrega tardia) guarda os
        /// restantes ainda desligados na lista p/ o fechar religar,
        /// em vez de ligá-los atrás do overlay.
        /// </summary>
        private void SetGameplayInputEnabled(bool enabled)
        {
            Exception first = null;
            if (!enabled)
            {
                if (m_Root == null || !IsOpen) return;
                Behaviour[] behaviours =
                    m_Root.GetComponentsInChildren<Behaviour>(true);
                foreach (Behaviour b in behaviours)
                {
                    if (!IsOpen) break;
                    if (b == null || !b.enabled || IsUnderOverlay(b.transform))
                        continue;
                    string typeName = b.GetType().Name;
                    bool isGameplayInput = false;
                    foreach (string name in GameplayInputTypeNames)
                        if (typeName == name) { isGameplayInput = true; break; }
                    // Botões dos slots do inventário (a engrenagem fica de
                    // fora: o fundo do editor já bloqueia toques novos nela
                    // e o visual dela não deve apagar).
                    if (!isGameplayInput && b is Button &&
                        b.gameObject.name != "SettingsGearButton")
                        isGameplayInput = true;
                    if (!isGameplayInput) continue;
                    if (!m_DisabledWhileOpen.Contains(b))
                        m_DisabledWhileOpen.Add(b);
                    try { b.enabled = false; }
                    catch (Exception ex) { if (first == null) first = ex; }
                }
            }
            else
            {
                // Fotografa e limpa antes: OnEnable reentrante que
                // abra o editor e desligue de novo repovoa a lista
                // sem este laço apagá-la no fim.
                Behaviour[] relight = m_DisabledWhileOpen.ToArray();
                m_DisabledWhileOpen.Clear();
                for (int i = 0; i < relight.Length; i++)
                {
                    if (IsOpen)
                    {
                        // Editor reabriu no meio da religação: os
                        // restantes seguem desligados e voltam p/ a
                        // lista (o Open já pode ter adotado alguns).
                        for (int j = i; j < relight.Length; j++)
                            if (relight[j] != null &&
                                !m_DisabledWhileOpen.Contains(relight[j]))
                                m_DisabledWhileOpen.Add(relight[j]);
                        break;
                    }
                    if (relight[i] == null) continue;
                    try { relight[i].enabled = true; }
                    catch (Exception ex)
                    {
                        if (first == null) first = ex;
                        // Religação que falhou não abandona o
                        // produtor: volta p/ a lista e o próximo
                        // fechar/OnDisable retenta — antes a lista
                        // já limpa o deixava desligado p/ sempre,
                        // sem dono. (Se o editor reabrir, ele já
                        // está na lista p/ o fechar religar.)
                        if (!m_DisabledWhileOpen.Contains(relight[i]))
                            m_DisabledWhileOpen.Add(relight[i]);
                    }
                }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// B4 (handoff mochila -> personalização): adota componentes que
        /// outro painel (a mochila) já desligou, para o bloqueio de
        /// entrada ter um dono só enquanto o editor está aberto. Quem
        /// entrega limpa a lista dele SEM reabilitar nada; fechar o
        /// editor (salvar ou cancelar) reabilita a união uma vez, via
        /// SetGameplayInputEnabled(true). Deduplica contra o que o editor
        /// já desligou e ignora nulos/destruídos. Itens do próprio
        /// overlay e a engrenagem nunca ficam desligados pelo editor
        /// (mesma regra de SetGameplayInputEnabled): se vierem na lista
        /// entregue — a mochila desliga os Buttons do overlay ainda
        /// oculto — são reabilitados na hora, senão Salvar/Cancelar
        /// nasceriam mortos no handoff. Com o editor já fechado não
        /// restaria dono para reabilitar depois, então tudo é devolvido
        /// habilitado em vez de adotado. Exceção de um item não
        /// abandona os demais (quem entregou já limpou a lista dele:
        /// item não adotado nem religado ficaria sem dono) e borda
        /// reentrante no meio da entrega (Close/Open síncrono de um
        /// OnDisable/OnEnable) troca o destino dos restantes em vez
        /// de desligar com o editor fechado ou religar atrás do
        /// overlay; a primeira exceção segue p/ quem chamou no fim.
        /// </summary>
        public void AdoptDisabledWhileOpen(IEnumerable<Behaviour> disabled)
        {
            if (disabled == null) return;
            var items = new List<Behaviour>();
            Exception enumerationFirst = null;
            try
            {
                foreach (Behaviour b in disabled)
                    if (b != null) items.Add(b);
            }
            catch (Exception ex) { enumerationFirst = ex; }
            // Enumerador que lança no meio não abandona os itens
            // já coletados (quem entregou já limpou a lista dele):
            // eles seguem o destino normal abaixo e a exceção da
            // enumeração só segue no fim, se nada mais lançou.
            if (items.Count == 0)
            {
                if (enumerationFirst != null)
                    ExceptionDispatchInfo.Capture(
                        enumerationFirst).Throw();
                return;
            }
            if (!IsOpen && (!m_Opening || m_AbortingOpen))
            {
                // Entrega tardia com o editor já fechado: religar é
                // uma saída como outra qualquer — mesma quarentena
                // do Close (reset antes e depois de religar), senão
                // dedo ainda abaixado/latch da mochila vira
                // tiro/movimento/look no instante da religação. Pela
                // lista + SetGameplayInputEnabled(true), um Open
                // reentrante no meio guarda os restantes desligados.
                foreach (Behaviour b in items)
                    if (!m_DisabledWhileOpen.Contains(b))
                        m_DisabledWhileOpen.Add(b);
                try { QuarantineProducerToggle(enabled: true); }
                catch (Exception ex)
                {
                    if (enumerationFirst == null)
                        enumerationFirst = ex;
                }
                if (enumerationFirst != null)
                    ExceptionDispatchInfo.Capture(
                        enumerationFirst).Throw();
                return;
            }
            Exception first = enumerationFirst;
            for (int i = 0; i < items.Count; i++)
            {
                Behaviour b = items[i];
                if (b == null) continue; // destruído no meio da entrega
                if (!IsOpen && (!m_Opening || m_AbortingOpen))
                {
                    // Fechou/abortou de forma síncrona no meio da
                    // adoção: o
                    // Close religou a lista; os restantes são
                    // entrega tardia, devolvidos em quarentena.
                    var rest = new List<Behaviour>();
                    for (int j = i; j < items.Count; j++)
                        if (items[j] != null) rest.Add(items[j]);
                    try { AdoptDisabledWhileOpen(rest); }
                    catch (Exception ex) { if (first == null) first = ex; }
                    break;
                }
                try
                {
                    if (IsUnderOverlay(b.transform) ||
                        b.gameObject.name == "SettingsGearButton")
                    {
                        try { b.enabled = true; }
                        catch
                        {
                            // Reabilitar o overlay/engrenagem
                            // falhou: entra na lista p/ o fechar
                            // retentar, em vez de Salvar/Cancelar
                            // morto p/ sempre (quem entregou já
                            // limpou a lista dele).
                            if (!m_DisabledWhileOpen.Contains(b))
                                m_DisabledWhileOpen.Add(b);
                            throw;
                        }
                        continue;
                    }
                    // Lista antes de desligar (como em
                    // SetGameplayInputEnabled): OnDisable que lança
                    // ou fecha o editor não perde o item.
                    if (!m_DisabledWhileOpen.Contains(b))
                        m_DisabledWhileOpen.Add(b);
                    // Garante o bloqueio mesmo se algo reabilitou o
                    // item entre a abertura e a entrega (poll da
                    // mochila); já desligado, é no-op.
                    b.enabled = false;
                }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            // Handoff é borda de quarentena também com o editor já
            // aberto: latch escrito pelo produtor antes de a
            // mochila desligá-lo (ou religado entre a abertura e a
            // entrega) não atravessa a adoção — editor aberto não
            // tem tiro/mira/Move/look legítimo p/ preservar.
            if (IsOpen || (m_Opening && !m_AbortingOpen))
            {
                try { ResetActionAndAimInput(); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Quarentena de uma borda do editor: reset, liga/desliga os
        /// produtores, reset de novo — CADA passo tentado mesmo se o
        /// anterior lançar, e a primeira exceção relançada no fim.
        /// O sanduíche try/finally antigo pulava o reset final se o
        /// liga/desliga lançasse no meio (OnDisable/OnEnable de
        /// produtor), deixando latch de tiro/mira/Move/look vivo
        /// justamente no caminho de exceção. Vale p/ abrir, Salvar,
        /// Cancelar, Toggle, auto-fechar, OnDisable e entrega
        /// tardia da mochila.
        /// </summary>
        private void QuarantineProducerToggle(bool enabled)
        {
            Exception first = null;
            try { ResetActionAndAimInput(); }
            catch (Exception ex) { first = ex; }
            try { SetGameplayInputEnabled(enabled); }
            catch (Exception ex) { if (first == null) first = ex; }
            try { ResetActionAndAimInput(); }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Zera ação em curso + mira numa borda do editor (abrir,
        /// Salvar, Cancelar, Toggle, auto-fechar, OnDisable) pelo
        /// par canônico, não por subconjunto manual: a lista à mão
        /// esquecia o espelho da mira (AimingHeld), a posse do giro
        /// (look owner preso bloqueia a câmera ou deixa o dedo
        /// antigo retomar o giro) e o estado da âncora do
        /// joystick×correr. HudInputBridge.ResetActionInput é
        /// exatamente a semântica de menu/personalização da ponte:
        /// tiro, mira (espelho), corrida, Move e look+posse zerados;
        /// CrouchToggled é postura, não toque em curso, e fica — não
        /// levanta o jogador só porque ele abriu a personalização
        /// agachado. A ponte só tem o ESPELHO da mira, então
        /// HudAimState.Reset() no meio do sanduíche desliga a fonte,
        /// dispara AimingChanged (sair do ADS/sensibilidade) e o
        /// segundo ResetActionInput apaga qualquer latch que um
        /// assinante religue de forma síncrona. Cada um dos três
        /// passos é tentado mesmo se o anterior lançar: antes, o
        /// primeiro ResetActionInput lançando impedia o
        /// HudAimState.Reset() e a mira (fonte) atravessava a
        /// borda; a primeira exceção segue p/ quem chamou no fim.
        /// Idempotente: já sem mira, Reset é no-op silencioso, sem
        /// evento.
        /// </summary>
        private static void ResetActionAndAimInput()
        {
            Exception first = null;
            try { HudInputBridge.ResetActionInput(); }
            catch (Exception ex) { first = ex; }
            try { HudAimState.Reset(); }
            catch (Exception ex) { if (first == null) first = ex; }
            try { HudInputBridge.ResetActionInput(); }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        // ---------- ciclo ----------

        private void Update()
        {
            // Redescoberta periódica só do que falta (botão de mira criado
            // depois, elemento recriado): barato e sem custo quando está
            // tudo encontrado.
            if (Time.unscaledTime >= m_NextRediscover)
            {
                m_NextRediscover = Time.unscaledTime + 1f;
                try
                {
                    if (MissingElementIds.Count > 0) RefreshElements();
                }
                finally
                {
                    // Produtor de input nascido com o editor aberto
                    // (botão/slot criado depois da abertura) entra no
                    // bloqueio aqui; sem isto ele ficaria vivo atrás
                    // do overlay até o fechar. Quarentena inteira
                    // (reset, desliga, reset), não só desligar:
                    // produtor novo pode ter escrito latch de
                    // tiro/mira/Move/look antes da redescoberta — ou
                    // morrido deixando o latch — e desligar sozinho
                    // não o apaga. Com o editor aberto não há
                    // entrada legítima p/ preservar (agachar fica).
                    // No finally: redescoberta que lança não adia o
                    // bloqueio p/ o próximo ciclo. Idempotente:
                    // quem já estava desligado continua na lista
                    // p/ o fechar religar.
                    if (IsOpen) QuarantineProducerToggle(enabled: false);
                }
            }
            // Desconexão/menu com o editor aberto: auto-fecha
            // descartando via Close (mesma quarentena
            // HudAimState.Reset() + ResetActionInput dos caminhos
            // diretos), para ele não reaparecer aberto na próxima
            // partida nem deixar latch de tiro/mira/Move/look.
            if (IsOpen && Time.unscaledTime >= m_NextLocalPlayerCheck)
            {
                m_NextLocalPlayerCheck = Time.unscaledTime + 0.25f;
                if (!HudLocalPlayer.Exists) Close(save: false);
            }
        }

        private void LateUpdate()
        {
            // Cada fase tentada mesmo se a anterior lançar: alpha
            // que falha não pula o re-clamp (piso/posição) nem as
            // alças, e vice-versa. A primeira exceção segue no
            // fim, como nos outros fechamentos coletados.
            Exception first = null;
            // Grupos de opacidade espelham o grupo raiz (HUD aparece/some
            // nos menus) mesmo com o editor fechado.
            try { SyncAlphaGroups(); }
            catch (Exception ex) { first = ex; }
            try { ReclampOnRootSizeChange(); }
            catch (Exception ex) { if (first == null) first = ex; }
            // Alças acompanham os elementos mesmo se a safe area/resolução
            // mudar com o editor aberto.
            if (IsOpen)
            {
                try { SyncHandles(); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            else if (m_Overlay != null &&
                     (m_Overlay.gameObject.activeSelf ||
                      (m_PanelLayer != null &&
                       m_PanelLayer.parent != m_Overlay &&
                       m_PanelLayer.gameObject.activeInHierarchy) ||
                      (m_HandlesLayer != null &&
                       m_HandlesLayer.parent != m_Overlay &&
                       m_HandlesLayer.gameObject.activeInHierarchy)))
            {
                // Overlay religado por fora com o editor FECHADO
                // (ou camada do painel/alças órfã ativa fora dele):
                // fundo bloqueador/painel morto comendo o toque do
                // gameplay sem dono p/ fechar. O SyncHandles só
                // rodava aberto, então a quarentena visual do
                // EnsureOverlayBlocker nunca alcançava este caso;
                // sincroniza uma vez p/ esconder/reparentar — no
                // frame seguinte a anomalia já não existe e o
                // custo some. Overlay destruído fechado não entra
                // aqui (nada bloqueia; o OpenCore reconstrói).
                try { SyncHandles(); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Raiz segura mudou de tamanho e assentou (rotação, safe area,
        /// janela/tela menor — ou o primeiro tamanho válido depois da
        /// construção): re-clampa todos os elementos. Visual para quem
        /// o usuário não moveu (Current intacto, nada é gravado);
        /// elemento em edição nesta sessão materializa, pois a posição
        /// já é dele. Um frame de espera evita clamp sobre tamanho
        /// transitório do canvas. Tamanho inválido (zero) não dispara.
        /// </summary>
        private void ReclampOnRootSizeChange()
        {
            if (m_Root == null) return;
            Vector2 size = m_Root.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            if (size != m_SeenRootSize)
            {
                m_SeenRootSize = size;
                return;
            }
            if (size == m_ClampedRootSize) return;
            // Todos tentados (um que lança não deixa os demais
            // fora da área segura/abaixo do piso) e o tamanho só
            // é marcado como clampado se todos passaram: com
            // falha, o próximo LateUpdate retenta neste tamanho
            // em vez de dar o re-clamp por feito.
            Exception first = null;
            foreach (Entry e in m_Entries)
            {
                try { ApplyEntry(e, clamp: true); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            if (first == null) m_ClampedRootSize = size;
            else ExceptionDispatchInfo.Capture(first).Throw();
        }

        private void OnDisable()
        {
            // Desligado durante a abertura (antes ou depois de
            // IsOpen subir): a abertura aborta ao fim da
            // quarentena (ver OpenCore), mesmo quando aqui ainda
            // não havia sessão p/ descartar.
            if (m_Opening) m_DisabledWhileOpening = true;
            // Desligado de forma síncrona no meio do FECHAR
            // (assinante de Changed/AimingChanged chamando
            // SetActive(false) durante Salvar/Cancelar): o
            // CloseCore em curso já garante overlay fora,
            // religação e resets no finally dele — descartar o
            // snapshot aqui converteria Salvar em Cancelar no
            // meio da gravação. Idem no abort da abertura, cuja
            // quarentena de saída já está religando tudo.
            if (m_AbortingOpen ||
                (m_Transitioning && !m_Opening)) return;
            // HUD desligado com o editor aberto: devolve a entrada do jogo e
            // descarta a edição, sem deixar componente desligado para trás.
            if (!IsOpen)
            {
                // Editor já fechado mas religação anterior falhou e
                // deixou produtor na lista: retenta aqui, senão
                // ninguém mais alcança a lista (Close é no-op com
                // IsOpen falso) e o produtor fica desligado p/
                // sempre. Lista vazia: nada a fazer, como antes.
                if (m_DisabledWhileOpen.Count > 0)
                    QuarantineProducerToggle(enabled: true);
                return;
            }
            IsOpen = false;
            PanelMinimized = false;
            m_ResizeId = null;
            // Quarentena garantida (como no CloseCore): aplicar o
            // snapshot descartado que lança no meio não pode pular
            // religar os produtores + zerar a ponte — com IsOpen já
            // falso, nenhum Close posterior alcançaria a lista de
            // desligados e o latch atravessaria p/ o jogo. Cada
            // entrada é tentada e a primeira exceção só segue
            // depois da quarentena, sem mascará-la nem ser
            // mascarada por ela.
            Exception first = null;
            // Descarta a prévia de verdade (como o Cancelar): sem
            // isto, a próxima abertura fotografaria a edição
            // descartada como snapshot e um Salvar a gravaria.
            // Estado de todos antes de aplicar: um ApplyEntry que
            // lança não deixa os seguintes com a edição viva.
            foreach (Entry e in m_Entries)
            {
                e.PositionEdited = false;
                e.Current = e.Snapshot;
            }
            foreach (Entry e in m_Entries)
            {
                try { ApplyEntry(e, clamp: true); }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            try
            {
                if (m_Overlay != null)
                    m_Overlay.gameObject.SetActive(false);
            }
            catch (Exception ex) { if (first == null) first = ex; }
            // Mesma quarentena do Salvar/Cancelar (caminho
            // direto, sem fachada): HudAimState.Reset() +
            // ResetActionInput antes e depois de religar os
            // produtores, tentada mesmo se o descarte lançou.
            try { QuarantineProducerToggle(enabled: true); }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused || !IsOpen) return;
            // Segundo plano com o editor aberto: o toque em curso é
            // cancelado pelo sistema e o PointerUp pode nunca
            // chegar — zera ação/mira já no pause p/ nenhum latch
            // atravessar a volta (produtores seguem desligados e o
            // editor segue aberto; fechar continua quarentenando) e
            // encerra o gesto de redimensionar, p/ um arrasto
            // retomado sem BeginResize novo não reaplicar a escala
            // de antes do pause. Reset e Save são tentados os dois
            // mesmo se um lançar (antes, Save lançando no finally
            // mascarava a exceção do reset); a primeira segue.
            m_ResizeId = null;
            Exception first = null;
            try { ResetActionAndAimInput(); }
            catch (Exception ex) { first = ex; }
            try { HudLayoutStore.Save(); }
            catch (Exception ex) { if (first == null) first = ex; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }
    }
}
