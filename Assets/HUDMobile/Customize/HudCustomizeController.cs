using System.Collections.Generic;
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
            public CanvasGroup AlphaGroup;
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
        private float m_NextRediscover;
        private float m_NextLocalPlayerCheck;

        // Estado do gesto de redimensionar pela alça de canto.
        private string m_ResizeId;
        private float m_ResizeStartDistance;
        private float m_ResizeStartScale;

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

        internal void Init(RectTransform root)
        {
            // A mira central não é personalizável (correção do Fabio):
            // apaga qualquer offset/escala/alpha "crosshair" gravado por
            // uma versão anterior antes de ler layout algum, para ele
            // nunca ser aplicado — mira sempre no centro, tamanho e
            // opacidade padrão do HUD.
            HudLayoutStore.PurgeLegacyCrosshairLayout();
            // Id removido na fase 3 (SlotArma do inventário rápido não
            // existe mais; a fileira de armas assumiu a troca).
            HudLayoutStore.PurgeLegacyLayout("slot-weapon");
            m_Root = root;
            m_RootGroup = root != null
                ? root.GetComponentInParent<CanvasGroup>() : null;
            foreach (HudElementDefinition def in HudElementCatalog.All)
            {
                var entry = new Entry
                {
                    Def = def,
                    Current = HudLayoutStore.Get(def.Id),
                };
                entry.Snapshot = entry.Current;
                m_Entries.Add(entry);
                m_ById[def.Id] = entry;
            }
            BuildOverlay();
            // Sem clamp aqui: na construção o layout do canvas ainda não
            // assentou e os limites calculados poderiam deslocar um layout
            // salvo válido. O clamp vale na abertura do editor e em toda
            // edição (canvas já estável).
            RefreshElements(clamp: false);
            foreach (Entry e in m_Entries) ApplyEntry(e, clamp: false);
            SelectElement("joystick");
            m_Overlay.gameObject.SetActive(false);
        }

        // ---------- abertura/fechamento ----------

        public void Open()
        {
            if (IsOpen || m_Root == null) return;
            RefreshElements();
            // Canvas já estável: garante tudo dentro da área segura antes
            // do snapshot (layout salvo em tela maior, por exemplo).
            foreach (Entry e in m_Entries) ApplyEntry(e, clamp: true);
            foreach (Entry e in m_Entries) e.Snapshot = e.Current;
            IsOpen = true;
            m_Overlay.gameObject.SetActive(true);
            m_Overlay.SetAsLastSibling();
            SetPanelMinimized(false);
            // Sai da mira e solta entradas em curso antes de desativar os
            // componentes (o botão de mira atualiza o visual pelo evento).
            HudAimState.SetAiming(false);
            ClearBridgeInput();
            SetGameplayInputEnabled(false);
            if (m_SelectedId == null || !m_ById.ContainsKey(m_SelectedId))
                SelectElement("joystick");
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
            if (!IsOpen) return;
            if (save)
            {
                foreach (Entry e in m_Entries)
                    HudLayoutStore.Set(e.Def.Id, e.Current);
                HudLayoutStore.Save();
            }
            else
            {
                foreach (Entry e in m_Entries)
                {
                    e.Current = e.Snapshot;
                    ApplyEntry(e, clamp: false);
                }
            }
            // Salva também no Cancelar: o volume mexido na tela já foi
            // aplicado e não faz parte do layout descartado.
            PlayerPrefs.Save();
            IsOpen = false;
            PanelMinimized = false;
            m_Overlay.gameObject.SetActive(false);
            SetGameplayInputEnabled(true);
            ClearBridgeInput();
            Debug.Log("[HudMobile] Personalizar HUD fechado (" +
                      (save ? "layout salvo" : "edições descartadas") + ").");
        }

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
            PanelMinimized = minimized && IsOpen;
            if (m_Cluster != null)
                m_Cluster.gameObject.SetActive(!PanelMinimized);
            if (m_MinimizedIcon != null)
                m_MinimizedIcon.gameObject.SetActive(PanelMinimized);
            // Ícone/painel acima das alças já neste frame (sem esperar o
            // próximo SyncHandles): minimizar com um controle na área do
            // painel mostra o ícone inteiro e clicável.
            EnsurePanelOnTop();
            if (!PanelMinimized) UpdateCluster();
        }

        /// <summary>
        /// Botão "Restaurar padrão": volta todos os elementos ao lugar e
        /// tamanho originais na prévia; só persiste ao tocar em Salvar
        /// (Cancelar desfaz também a restauração).
        /// </summary>
        public void RestoreDefaultsPreview()
        {
            if (!IsOpen) { ResetSavedLayout(); return; }
            foreach (Entry e in m_Entries)
            {
                e.Current = HudElementLayout.Default;
                ApplyEntry(e, clamp: false);
            }
            SyncHandles();
            UpdateCluster();
        }

        /// <summary>Restaura o padrão já persistindo (uso programático/testes).</summary>
        public void ResetSavedLayout()
        {
            HudLayoutStore.ResetAll(HudElementCatalog.Ids);
            HudLayoutStore.Save();
            foreach (Entry e in m_Entries)
            {
                e.Current = HudElementLayout.Default;
                e.Snapshot = e.Current;
                ApplyEntry(e, clamp: false);
            }
            SyncHandles();
            UpdateCluster();
        }

        /// <summary>
        /// Recarrega e reaplica o layout salvo (fora do editor; com ele
        /// aberto, só reaplica a prévia atual com clamp).
        /// </summary>
        public void ApplySavedLayout()
        {
            RefreshElements();
            foreach (Entry e in m_Entries)
            {
                if (!IsOpen) e.Current = HudLayoutStore.Get(e.Def.Id);
                ApplyEntry(e, clamp: true);
            }
            SyncHandles();
        }

        // ---------- edição (UI e uso programático da Frente 8) ----------

        public void SelectElement(string elementId)
        {
            if (elementId == null || !m_ById.ContainsKey(elementId)) return;
            m_SelectedId = elementId;
            SyncHandles();
            UpdateCluster();
        }

        public bool TryGetLayout(string elementId, out HudElementLayout layout)
        {
            layout = HudElementLayout.Default;
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e))
                return false;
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
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            e.Current = HudLayoutStore.Sanitize(
                new HudElementLayout(offset, scale, alpha));
            ApplyEntry(e, clamp: true);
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
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e) ||
                !e.Found)
                return false;
            e.Current.Offset += canvasDelta / ParentScaleRelativeToRoot(e.Target);
            ApplyEntry(e, clamp: true);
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
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            e.Current.Scale = HudLayoutStore.Sanitize(
                new HudElementLayout(e.Current.Offset, scale)).Scale;
            ApplyEntry(e, clamp: true);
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
            if (elementId == null || !m_ById.TryGetValue(elementId, out Entry e))
                return false;
            e.Current.Alpha = HudLayoutStore.Sanitize(
                new HudElementLayout(e.Current.Offset, e.Current.Scale, alpha)).Alpha;
            ApplyEntry(e, clamp: false);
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
            return elementId != null &&
                   m_ById.TryGetValue(elementId, out Entry e)
                ? e.Current.Alpha : 1f;
        }

        internal void DragElementByScreenDelta(string elementId, Vector2 screenDelta)
        {
            Canvas canvas = m_Root != null
                ? m_Root.GetComponentInParent<Canvas>() : null;
            float scaleFactor = canvas != null && canvas.scaleFactor > 0f
                ? canvas.scaleFactor : 1f;
            DragElementBy(elementId, screenDelta / scaleFactor);
        }

        internal void BeginResize(string elementId, PointerEventData eventData)
        {
            SelectElement(elementId);
            if (!m_ById.TryGetValue(elementId, out Entry e) || !e.Found) return;
            m_ResizeId = elementId;
            m_ResizeStartScale = e.Current.Scale;
            m_ResizeStartDistance = Mathf.Max(1f,
                Vector2.Distance(PointerInRoot(eventData), ElementCenterInRoot(e)));
        }

        internal void ResizeToPointer(string elementId, PointerEventData eventData)
        {
            if (m_ResizeId != elementId ||
                !m_ById.TryGetValue(elementId, out Entry e) || !e.Found)
                return;
            float distance = Vector2.Distance(
                PointerInRoot(eventData), ElementCenterInRoot(e));
            SetElementScale(elementId,
                m_ResizeStartScale * distance / m_ResizeStartDistance);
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
            if (m_Root == null) return;
            foreach (Entry e in m_Entries)
            {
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
                if (!IsOpen) e.Current = HudLayoutStore.Get(e.Def.Id);
                ApplyEntry(e, clamp);
                if (e.Handle != null) e.Handle.gameObject.SetActive(IsOpen);
            }
        }

        private RectTransform FindElement(HudElementDefinition def)
        {
            foreach (string path in def.Paths)
            {
                Transform t = m_Root.Find(path);
                if (t is RectTransform rt && !IsUnderOverlay(rt)) return rt;
            }
            if (def.FallbackNames.Length == 0) return null;
            RectTransform[] all = m_Root.GetComponentsInChildren<RectTransform>(true);
            foreach (string name in def.FallbackNames)
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name && !IsUnderOverlay(all[i]))
                    return all[i];
            }
            return null;
        }

        private bool IsUnderOverlay(Transform t)
        {
            return m_Overlay != null &&
                   (t == m_Overlay || t.IsChildOf(m_Overlay));
        }

        private void ApplyEntry(Entry e, bool clamp)
        {
            if (!e.Found) return;
            e.Current = HudLayoutStore.Sanitize(e.Current);
            e.Target.anchoredPosition = e.BaseAnchoredPos + e.Current.Offset;
            e.Target.localScale = new Vector3(
                e.BaseScale.x * e.Current.Scale,
                e.BaseScale.y * e.Current.Scale,
                e.BaseScale.z);
            ApplyAlpha(e);
            if (clamp) ClampEntryInsideRoot(e);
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
        /// produto, não a opacidade salva.
        /// </summary>
        private void ApplyAlpha(Entry e)
        {
            if (e.AlphaGroup == null || e.AlphaGroup.gameObject != e.Target.gameObject)
            {
                e.AlphaGroup = e.Target.GetComponent<CanvasGroup>();
                if (e.AlphaGroup == null)
                    e.AlphaGroup = e.Target.gameObject.AddComponent<CanvasGroup>();
            }
            HudDynamicCanvas dynamic = DynamicCanvasOf(e);
            if (dynamic != null)
            {
                dynamic.ElementAlpha = e.Current.Alpha;
            }
            else
            {
                float alpha = EffectiveAlpha(e);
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
        /// Current.Alpha nunca é tocado aqui.
        /// </summary>
        private float EffectiveAlpha(Entry e)
        {
            return OwnCanvasOf(e) != null
                ? e.Current.Alpha * RootAlpha
                : e.Current.Alpha;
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
            foreach (Entry e in m_Entries)
            {
                if (e.AlphaGroup == null) continue;
                MirrorRootGroup(e.AlphaGroup);
                // Sub-canvas dinâmico (minimapa): quem mantém o
                // produto opacidade × raiz × ancestrais é o
                // HudDynamicCanvas no LateUpdate dele — escrever aqui
                // também sobrescreveria o produto completo pelo
                // parcial (só raiz). Só o Canvas estrangeiro sem o
                // componente cai no espelho de reserva abaixo: produto
                // opacidade salva × alpha raiz, escrita só na
                // transição, sem tocar na opacidade salva. Sem Canvas
                // próprio, nada: o alpha raiz já é herdado e
                // multiplicar daria alpha ao quadrado.
                if (DynamicCanvasOf(e) != null) continue;
                if (OwnCanvasOf(e) == null) continue;
                float alpha = e.Current.Alpha * RootAlpha;
                if (!Mathf.Approximately(e.AlphaGroup.alpha, alpha))
                    e.AlphaGroup.alpha = alpha;
            }
        }

        /// <summary>
        /// Limite são de posição: o retângulo do elemento (já escalado) fica
        /// inteiro dentro da área segura, com 2u de margem. Elemento maior
        /// que a tela é centralizado no eixo que não cabe.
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
            e.Current.Offset += shift / ParentScaleRelativeToRoot(e.Target);
            e.Target.anchoredPosition = e.BaseAnchoredPos + e.Current.Offset;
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

        private void SetGameplayInputEnabled(bool enabled)
        {
            if (!enabled)
            {
                m_DisabledWhileOpen.Clear();
                Behaviour[] behaviours =
                    m_Root.GetComponentsInChildren<Behaviour>(true);
                foreach (Behaviour b in behaviours)
                {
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
                    b.enabled = false;
                    m_DisabledWhileOpen.Add(b);
                }
            }
            else
            {
                foreach (Behaviour b in m_DisabledWhileOpen)
                    if (b != null) b.enabled = true;
                m_DisabledWhileOpen.Clear();
            }
        }

        private static void ClearBridgeInput()
        {
            HudInputBridge.Move = Vector2.zero;
            HudInputBridge.SprintHeld = false;
            HudInputBridge.FireHeld = false;
            HudInputBridge.ConsumeLookDelta();
            // CrouchToggled é estado, não toque em curso: não levanta o
            // jogador só porque ele abriu a personalização agachado.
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
                if (MissingElementIds.Count > 0) RefreshElements();
            }
            // Desconexão/menu com o editor aberto: fecha descartando, para
            // ele não reaparecer aberto na próxima partida.
            if (IsOpen && Time.unscaledTime >= m_NextLocalPlayerCheck)
            {
                m_NextLocalPlayerCheck = Time.unscaledTime + 0.25f;
                if (!HudLocalPlayer.Exists) Close(save: false);
            }
        }

        private void LateUpdate()
        {
            // Grupos de opacidade espelham o grupo raiz (HUD aparece/some
            // nos menus) mesmo com o editor fechado.
            SyncAlphaGroups();
            // Alças acompanham os elementos mesmo se a safe area/resolução
            // mudar com o editor aberto.
            if (IsOpen) SyncHandles();
        }

        private void OnDisable()
        {
            // HUD desligado com o editor aberto: devolve a entrada do jogo e
            // descarta a edição, sem deixar componente desligado para trás.
            if (IsOpen)
            {
                IsOpen = false;
                PanelMinimized = false;
                if (m_Overlay != null) m_Overlay.gameObject.SetActive(false);
                SetGameplayInputEnabled(true);
                ClearBridgeInput();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && IsOpen) HudLayoutStore.Save();
        }
    }
}
