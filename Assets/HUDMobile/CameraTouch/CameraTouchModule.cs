using System;
using System.Collections.Generic;
using Blocks.Gameplay.Core;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Customize;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.CameraTouch
{
    /// <summary>
    /// Frente 8 — Controle de câmera por arrastar (metade direita da tela) + multitoque.
    ///
    /// Cria UMA área invisível cobrindo a metade direita da área segura
    /// (âncoras x 0.5..1, y 0..1). Arrastar o dedo sobre ela acumula o delta
    /// (pixels de tela, bruto — sem multiplicador) via
    /// HudInputBridge.TryAddLookDelta (arbitrado com o botão de
    /// tiro-joystick: primeiro dedo que arrastar é dono do giro até
    /// levantar, o outro não soma — sem giro dobrado); quem gira a
    /// câmera do template com esse delta é a Frente 9 (integração).
    ///
    /// Por que os botões/joystick/inventário NÃO são bloqueados:
    /// 1. Ordem no Canvas: embora este módulo seja [HudModule(80)] (construído
    ///    quase por último), a área é forçada para o FUNDO com
    ///    SetAsFirstSibling() — e isso é INVARIANTE, não só estado inicial:
    ///    CameraTouchAreaGuard (abaixo, neste arquivo) reimpõe primeiro-irmão
    ///    + geometria (âncoras 0.5..1 × 0..1, offsets zero) todo frame, só
    ///    escrevendo se algo derivou. Sem isso, qualquer reordenação posterior
    ///    de irmãos (mochila abre com SetAsLastSibling e fecha restaurando o
    ///    índice salvo, overlay da personalização vai p/ o fim, módulo futuro
    ///    construído depois) poderia deixar esta área POR CIMA de um botão e
    ///    ela passaria a vencer o raycast dele. No uGUI, o GraphicRaycaster
    ///    entrega o toque ao elemento mais à frente (irmão posterior) — logo
    ///    correr/pular/agachar/atirar (inclusive o tiro-joystick), inventário,
    ///    card de armas, minimapa, contador, engrenagem e o botão/painel da
    ///    mochila recebem o toque primeiro e a câmera só recebe toques que
    ///    começam em área livre da metade direita. O joystick fica na metade
    ///    esquerda, fora desta área (e, se a personalização o mover p/ a
    ///    direita, ele continua por cima e vence igual).
    /// 2. Defesa extra em CameraDragArea.OnPointerDown: se o primeiro resultado
    ///    do raycast não for esta área, o toque é ignorado (não captura toque que
    ///    começou sobre botão/painel, mesmo se a ordem de irmãos mudar).
    /// 3. Multitoque: cada pointerId é rastreado separadamente pelo EventSystem;
    ///    esta área reivindica apenas o PRIMEIRO dedo que começar nela e ignora
    ///    os demais. Dedos que começam sobre botões/joystick nunca chegam aqui,
    ///    então joystick + câmera + correr/pular/agachar/atirar/itens funcionam
    ///    ao mesmo tempo. Um segundo dedo na área livre não rouba nem duplica o
    ///    delta da câmera.
    /// 4. Morte/menu/mochila/personalização: o guarda deste arquivo
    ///    (CameraTouchAreaGuard) é dono do estado operável da área —
    ///    raycast só com jogador local vivo, gameplay liberado
    ///    (GameManager.IsGameplayInputAllowed), nenhum painel aberto e
    ///    grupo raiz operável; fora disso ele desliga o CameraDragArea
    ///    (o OnDisable dele esquece o dedo e libera a posse do giro na
    ///    ponte, então dedo segurado através da morte/menu/painel não
    ///    retoma nem bloqueia o giro pelo tiro) e zera o raycast da
    ///    área, que assim nem engole toque atrás do painel/menu. A
    ///    posse do desligamento é rastreada: o guarda só religa o que
    ///    ele mesmo desligou — mochila/personalização continuam donas
    ///    do desligamento que fizeram por nome de tipo (inclusive se
    ///    abriram enquanto o guarda já tinha desligado por morte: o
    ///    scan delas só registra quem estava ligado, e quem religa ao
    ///    fechar+reviver é o guarda). O nome do guarda não está nas
    ///    listas de desligamento dos painéis, então ele segue
    ///    impondo ordem/geometria/estado com painel aberto.
    ///    Bind (chamado em todo Build/reparo) revalida raiz e caches
    ///    (grupo raiz, grupo próprio, mochila — buscada SOB a raiz,
    ///    nunca a de outro HUD) e força a invariante no ato: área
    ///    reparada com mochila/menu aberto já nasce inerte, sem
    ///    janela do throttle de busca. Cópia da área aninhada num
    ///    painel (reparentada p/ fora da raiz) é neutralizada no
    ///    Build — sem isso o guarda dela a traria de volta p/ a
    ///    raiz e duas áreas disputariam o dedo. Componente
    ///    gráfico/handler adicionado depois do Bind também entra:
    ///    o guarda recacheia os componentes todo Enforce.
    /// 5. Duplicata não é só nome igual: clone do Unity nasce
    ///    "CameraTouchArea (Clone)", cópia renomeada/aninhada pode
    ///    nem ter o nome, e handler/guarda avulso sobre botão ou
    ///    painel capturaria o dedo fora da área canônica. O Build
    ///    neutraliza por IDENTIDADE DE COMPONENTE (qualquer
    ///    CameraDragArea/CameraTouchAreaGuard sob a raiz que não
    ///    seja o da área canônica, mais área nomeada/clone sem
    ///    componentes), e o guarda repete a varredura com throttle
    ///    p/ duplicata criada depois do Build — poupando área
    ///    nomeada filha direta da raiz, p/ um clone com guarda
    ///    copiado não neutralizar a canônica antes do próximo
    ///    Build decidir (as duas ficam atrás dos botões e inertes
    ///    em mochila/menu até lá). Canvas próprio/filho com
    ///    overrideSorting também é achatado: sorting próprio
    ///    escaparia da ordem de irmãos e poria a área invisível
    ///    por cima de botões/mochila/menu no raycast.
    ///
    /// Sem nenhum elemento visual: o Graphic da área não gera malha (ver
    /// InvisibleGraphic em CameraDragArea.cs) — nada é desenhado, a mira não é
    /// tampada e a tela não escurece.
    ///
    /// SEM sensibilidade ajustável: o Fabio proibiu a opção na interface
    /// (2026-12-11) e a maquinaria interna que a lia (propriedade pública,
    /// busca por reflexão de um membro do painel e PlayerPrefs legadas) foi
    /// removida na fase 3 — o delta sai sempre bruto (1x), na velocidade
    /// padrão de sempre. Não reintroduzir slider, PlayerPrefs nem reflexão
    /// para isso; quem converte px em giro é só o fator fixo da integração
    /// (auditoria abaixo) somado à sensibilidade interna do template.
    ///
    /// =====================================================================
    /// AUDITORIA DA SEMÂNTICA DE LOOK DO TEMPLATE (Frente 8, fase 2) — leia
    /// antes de consumir HudInputBridge.ConsumeLookDelta() (Frente 9).
    /// =====================================================================
    /// Cadeia do template:
    ///   CoreInputHandler.HandleLook (CoreInputHandler.cs:230) levanta o
    ///   Vector2 CRU do InputSystem em onLookInput, sem escala nem inversão.
    ///   Binding de Look (GameplayInputSystem_Actions.inputactions):
    ///   &lt;Pointer&gt;/delta SEM processadores = delta de ponteiro em PIXELS
    ///   por evento (+x direita, +y para cima); &lt;Gamepad&gt;/rightStick
    ///   (-1..1) cai no mesmo evento sem normalização — ou seja, a unidade
    ///   esperada é "delta de ponteiro em px", NÃO graus nem radianos.
    ///   Quem consome é CoreCameraController.SetLookInput
    ///   (CoreCameraController.cs:147-155), registrado uma única vez
    ///   (GameEvent&lt;T&gt;.RegisterListener deduplica; CorePlayerManager.cs:341
    ///   registra o mesmo método e não duplica):
    ///       yaw   += lookInput.x * sensibilidade;
    ///       pitch  = Clamp(pitch - lookInput.y * sensibilidade, -limite, +limite);
    ///   aplicado em LateUpdate como Euler(0, yaw, 0) * Euler(pitch, 0, 0)
    ///   (CoreCameraController.cs:131-137). Yaw livre (sem clamp, 360°);
    ///   pitch clampado no template — não clampar de novo na integração.
    ///
    /// SINAIS (conferidos — o delta desta frente já está no sinal certo,
    /// NÃO inverter nada na Frente 9):
    ///   - PointerEventData.delta do uGUI usa coordenadas de tela com origem
    ///     no canto inferior esquerdo: arrastar p/ direita = +x, p/ cima = +y.
    ///     É a MESMA convenção do &lt;Pointer&gt;/delta do template.
    ///   - +x => yaw aumenta => câmera gira para a DIREITA.
    ///   - +y (arrastar p/ cima) => pitch diminui => Euler.x negativo =>
    ///     câmera olha para CIMA. Arrastar p/ baixo olha p/ baixo.
    ///   Comportamento não-invertido, igual ao mouse. (Erro comum a evitar:
    ///   inverter o Y achando que UI é "origem no topo" — aqui não é.)
    ///
    /// SENSIBILIDADE JÁ APLICADA PELO TEMPLATE (graus por unidade do evento):
    ///   SwitchCameraMode aplica o override do modo (CoreCameraController.cs:
    ///   195-204): FreeLook = 0,5°/unid., pitch ±70° ([BB] FreeLook.prefab:
    ///   144-146); Aim = 0,2°/unid., pitch ±25° ([BB] Aim.prefab:166-168);
    ///   sem override vale defaultLookSensitivity = 1,0, ±70°.
    ///   ATENÇÃO — inconsistência do template no Shooter: ShooterAddon
    ///   sobrescreve a sensibilidade DEPOIS de trocar de modo
    ///   (ShooterAddon.cs:177 e 219-220, valores do [BB] ShooterPlayer.prefab:
    ///   748-749): mirando = 0,5°/unid. (não 0,2) e, ao voltar p/ FreeLook,
    ///   = 1,0°/unid. (não 0,5). Resultado: no spawn FreeLook rende 0,5°/unid.,
    ///   mas depois do primeiro ciclo de mira rende 1,0°/unid. — o dobro,
    ///   para mouse e touch igualmente. O limite de pitch NÃO é sobrescrito
    ///   (±70° FreeLook / ±25° Aim valem sempre). Dimensionar a conversão
    ///   pelo estado estável (1,0), não pelo spawn.
    ///
    /// CONVERSÃO RECOMENDADA px-de-arrastar -> unidade do evento (Frente 9):
    ///   O delta acumulado já vem em px de tela reais e BRUTO (1x): não há
    ///   sensibilidade ajustável no HUD (ver acima), então nada foi
    ///   multiplicado aqui na Frente 8. Falta só um fator fixo, porque 1 px
    ///   de dedo "vale" menos que 1 px de mouse (arrasto de dedo é mais
    ///   amplo) e porque px puro gira mais rápido em tela de maior resolução
    ///   pelo mesmo gesto proporcional.
    ///   Recomendado:
    ///       onLookInput.Raise(HudInputBridge.ConsumeLookDelta()
    ///                         * 0.2f * (1672f / Screen.width));
    ///   (1672 = largura de referência do HUD; o termo normaliza o gesto
    ///   por fração de tela — mesma fração arrastada = mesmos graus em
    ///   qualquer celular.) Com o delta bruto (1x) isso dá, em qualquer
    ///   resolução:
    ///     - FreeLook estável (1,0°/unid.): 0,20°/px de referência;
    ///       arrastar meia largura da tela ≈ 167°, 180° em ~54% da largura,
    ///       400 px (ref.) = 80°.
    ///     - Spawn FreeLook e Aim (0,5°/unid.): metade disso, 0,10°/px —
    ///       mira mais lenta que o giro livre, como deve ser.
    ///   Faixa sensata do fator: 0,15–0,20. NÃO converter para graus antes
    ///   do evento: quem converte unidade->graus é o template (acima).
    ///   Estado atual da integração: a fórmula acima JÁ está aplicada
    ///   (CoreInputHandler: k_TouchLookScale = 0,2, k_ReferenceWidth = 1672).
    ///
    ///   CAUSA RAIZ da "aceleração muito alta" no celular (Frente CÂMERA,
    ///   2026-12-11): o binding &lt;Pointer&gt;/delta também casa com a
    ///   Touchscreen (que herda de Pointer; delta = primaryTouch/delta em
    ///   px crus). O mesmo dedo alimentava a câmera duas vezes — cru e sem
    ///   escala via HandleLook (1 unid./px ≈ 1,0°/px no FreeLook estável,
    ///   ~8x o pretendido; meia largura de 2400 px ≈ 1367°) e escalado por
    ///   esta ponte. Se o dedo primário fosse o do joystick, arrastar o
    ///   joystick girava a câmera. No Editor não aparecia: mouse é o caminho
    ///   pretendido e o driver de teste suprime o look de dispositivo.
    ///   Correção: HandleLook ignora look vindo de Touchscreen; o toque só
    ///   gira a câmera por esta ponte (linear, normalizada por largura,
    ///   independente de resolução/DPI). NÃO remover esse filtro.
    /// </summary>
    [HudModule(80)]
    public sealed class CameraTouchModule : IHudModule
    {
        public void Build(RectTransform root)
        {
            if (root == null) return;

            // Idempotente e reparador: se a área já existe (Build
            // repetido, HUD reconstruído sobre a mesma raiz), reusar
            // UMA cópia canônica e neutralizar as demais. Duas áreas
            // empilhadas disputariam o mesmo dedo — a de cima poderia
            // ficar sobre botões/mochila e vencer o raycast deles, e
            // a arbitragem por pointerId passaria a depender de qual
            // cópia capturou. Área nomeada sem handler/gráfico NÃO é
            // ignorada (criar outra deixaria a órfã raycastando por
            // cima): ela vira a canônica e ganha os componentes que
            // faltam. Preferência por ativa e nome exato (score
            // abaixo): cópia inativa/clone não aposenta a em uso.
            RectTransform canonical = null;
            int canonicalScore = -1;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i) as RectTransform;
                if (child == null || !IsAreaName(child.name)) continue;
                // Ativa vale mais que inativa; nome exato vale mais
                // que sufixo de clone/duplicata (" (Clone)", " (1)"):
                // entre a original e um clone ativo, a original fica.
                int score = (child.gameObject.activeSelf ? 2 : 0) +
                    (child.name == "CameraTouchArea" ? 1 : 0);
                if (score > canonicalScore)
                {
                    canonical = child;
                    canonicalScore = score;
                }
            }
            if (canonical != null)
            {
                NeutralizeStrayDuplicates(root, canonical,
                    spareDirectNamedAreas: false,
                    new List<CameraTouchAreaGuard>(),
                    new List<CameraDragArea>(),
                    new List<RectTransform>());
                RepairArea(canonical, root);
                return;
            }

            // Metade direita da área segura, altura inteira. Inventário (centro-
            // inferior), botões de ação, minimapa e contador ficam POR CIMA desta
            // área (ver RepairArea/SetAsFirstSibling) e recebem o toque antes dela.
            var area = HudTheme.Rect(root, "CameraTouchArea",
                CameraTouchAreaGuard.AnchorMin, CameraTouchAreaGuard.AnchorMax,
                Vector2.zero, Vector2.zero);
            // Antes do reparo: cópia aninhada/renomeada com guarda
            // ativo reparentaria de volta p/ a raiz no próximo
            // Enforce dela e viraria uma segunda área viva ao lado
            // da nova.
            NeutralizeStrayDuplicates(root, area,
                spareDirectNamedAreas: false,
                new List<CameraTouchAreaGuard>(),
                new List<CameraDragArea>(),
                new List<RectTransform>());
            RepairArea(area, root);
        }

        // Nome da área, incluindo sufixo de clone/duplicata do
        // Unity ("CameraTouchArea (Clone)", "CameraTouchArea (1)").
        // Sufixo restrito a " (" p/ não casar elemento legítimo
        // cujo nome só começa igual (ex.: um botão futuro).
        internal static bool IsAreaName(string name) =>
            name == "CameraTouchArea" ||
            (name != null && name.StartsWith(
                "CameraTouchArea (", StringComparison.Ordinal));

        // Duplicatas sob a raiz, por identidade de componente e
        // não só por nome: guarda/handler avulso em qualquer objeto
        // (cópia renomeada, aninhada em painel/botão, filha da
        // própria canônica) e área nomeada/clone mesmo sem
        // componentes (gráfico órfão raycastando sobre botão).
        // A varredura de filhos diretos não via nada disso, mas o
        // guarda da cópia conhece a raiz pelo Bind antigo e a
        // traria de volta no Enforce — duas áreas empilhadas, a de
        // cima disputando o dedo com botões/mochila e a posse do
        // giro dependendo de qual cópia capturou.
        // spareDirectNamedAreas: na varredura periódica do guarda
        // (não no Build), área nomeada filha direta da raiz é
        // poupada — um clone com guarda copiado (Bind inclusive)
        // varreria a canônica e as duas se neutralizariam; quem
        // decide entre filhas diretas nomeadas é o Build. Até lá
        // ambas se impõem primeiro-irmão e inertes em mochila/
        // menu, então nenhuma fica sobre botão/painel.
        // Buffers do chamador (reusados no guarda; alocados no
        // Build, que é reparo) e limpos ao sair, sem reter
        // referência a objeto destruído entre varreduras.
        internal static void NeutralizeStrayDuplicates(
            RectTransform root, RectTransform canonical,
            bool spareDirectNamedAreas,
            List<CameraTouchAreaGuard> guardBuffer,
            List<CameraDragArea> handlerBuffer,
            List<RectTransform> rectBuffer)
        {
            if (root == null || canonical == null) return;
            try
            {
                // Guardas primeiro: desligar o guarda antes impede
                // o Enforce dele de reimpor raycast/geometria ou
                // reparentar a cópia de volta p/ a raiz.
                root.GetComponentsInChildren(true, guardBuffer);
                foreach (var guard in guardBuffer)
                {
                    if (guard == null) continue;
                    var rect = guard.transform as RectTransform;
                    if (rect == null || rect == canonical) continue;
                    if (spareDirectNamedAreas && rect.parent == root &&
                        IsAreaName(rect.name)) continue;
                    NeutralizeDuplicate(rect, root, canonical);
                }
                // Handler sem guarda: captura dedo igual, fora da
                // arbitragem da área canônica.
                root.GetComponentsInChildren(true, handlerBuffer);
                foreach (var handler in handlerBuffer)
                {
                    if (handler == null) continue;
                    var rect = handler.transform as RectTransform;
                    if (rect == null || rect == canonical) continue;
                    if (spareDirectNamedAreas && rect.parent == root &&
                        IsAreaName(rect.name)) continue;
                    NeutralizeDuplicate(rect, root, canonical);
                }
                // Área nomeada/clone sem guarda nem handler: o
                // gráfico órfão ainda engole toque sobre botão.
                root.GetComponentsInChildren(true, rectBuffer);
                foreach (var rect in rectBuffer)
                {
                    if (rect == null || rect == root ||
                        rect == canonical || !IsAreaName(rect.name))
                        continue;
                    if (spareDirectNamedAreas && rect.parent == root)
                        continue;
                    NeutralizeDuplicate(rect, root, canonical);
                }
            }
            finally
            {
                guardBuffer.Clear();
                handlerBuffer.Clear();
                rectBuffer.Clear();
            }
        }

        // Cópia excedente: guarda desligado primeiro (p/ ele não
        // reimpor raycast/geometria), depois handler e gráfico da
        // área sem raycast. Objeto DEDICADO (nome de área/clone)
        // também fica inativo: se um painel tinha o handler dela
        // na lista de desligados e religar ao fechar, continua
        // inativa — sem capturar dedo nem bloquear botão. Avulso
        // sobre objeto alheio (botão, painel, a própria raiz) NÃO
        // desativa o objeto nem toca no gráfico dele: só os
        // componentes de câmera e o InvisibleGraphic morrem, o
        // botão/mochila continua vivo e clicável. Ancestral da
        // canônica também não desativa (esconderia a canônica
        // junto); o reparo/Enforce reparenta a canônica p/ a raiz.
        private static void NeutralizeDuplicate(
            RectTransform duplicate, RectTransform root,
            RectTransform canonical)
        {
            foreach (var guard in
                     duplicate.GetComponents<CameraTouchAreaGuard>())
                guard.enabled = false;
            foreach (var handler in
                     duplicate.GetComponents<CameraDragArea>())
                handler.enabled = false;
            bool dedicated = IsAreaName(duplicate.name);
            foreach (var graphic in duplicate.GetComponents<Graphic>())
            {
                if (!dedicated && !(graphic is InvisibleGraphic))
                    continue;
                graphic.raycastTarget = false;
                if (dedicated) graphic.enabled = false;
            }
            if (dedicated && duplicate != root &&
                duplicate != canonical &&
                !canonical.IsChildOf(duplicate))
                duplicate.gameObject.SetActive(false);
        }

        // Deixa a área canônica completa e atrás de tudo: exatamente
        // um InvisibleGraphic (gráfico estranho ou excedente desenha/
        // raycasta por fora do estado do guarda — desligado), um
        // CameraDragArea (dois handlers no mesmo objeto capturariam
        // pointerIds distintos e brigariam pela posse do giro) e um
        // guarda (dois guardas brigariam pela posse do desligamento).
        // O estado final (raycast/handler ligado ou não) quem decide
        // é o Enforce do guarda pelo predicado de operabilidade —
        // reconstruir o HUD com mochila/menu aberto ou jogador morto
        // já nasce inerte, sem janela de um frame.
        private static void RepairArea(RectTransform area, RectTransform root)
        {
            // Inativo não é estado de nenhum sistema p/ a canônica
            // (morte/menu/painel desligam handler+raycast, não o
            // objeto): resíduo inativo volta ativo e o guarda decide
            // a operabilidade. Se a raiz estiver inativa, ativar o
            // filho não o torna visível/tocável.
            if (!area.gameObject.activeSelf)
                area.gameObject.SetActive(true);
            area.SetAsFirstSibling();

            InvisibleGraphic canonicalGraphic = null;
            foreach (var graphic in area.GetComponents<Graphic>())
            {
                if (canonicalGraphic == null &&
                    graphic is InvisibleGraphic invisible)
                {
                    canonicalGraphic = invisible;
                    continue;
                }
                graphic.raycastTarget = false;
                graphic.enabled = false;
            }
            if (canonicalGraphic == null)
            {
                canonicalGraphic =
                    area.gameObject.AddComponent<InvisibleGraphic>();
                canonicalGraphic.color = Color.clear;
            }

            if (area.GetComponent<CameraDragArea>() == null)
                area.gameObject.AddComponent<CameraDragArea>();

            var guards = area.GetComponents<CameraTouchAreaGuard>();
            CameraTouchAreaGuard guard;
            if (guards.Length == 0)
            {
                // Por último: o Awake do guarda já enxerga área pronta.
                guard = area.gameObject.AddComponent<CameraTouchAreaGuard>();
            }
            else
            {
                // Preferência pelo guarda LIGADO (mesma regra da área
                // canônica ativa): é ele quem vem impondo a
                // invariante e pode ser o dono do desligamento do
                // handler (morte/menu). Escolher um desligado e
                // aposentar o dono perderia essa posse — handler
                // nunca religaria ao reviver/fechar o menu e a
                // câmera morreria em silêncio. A posse de qualquer
                // guarda aposentado é transferida p/ o canônico
                // ANTES de desligar/religar quem quer que seja.
                guard = guards[0];
                foreach (var candidate in guards)
                    if (candidate.enabled) { guard = candidate; break; }
                foreach (var other in guards)
                {
                    if (other == guard) continue;
                    if (other.HandlerDisabledByGuard)
                        guard.HandlerDisabledByGuard = true;
                    other.enabled = false;
                }
                if (!guard.enabled) guard.enabled = true;
            }
            guard.Bind(root);
        }
    }

    /// <summary>
    /// Invariante da área de câmera: filha direta da raiz segura,
    /// primeiro irmão, geometria fixa (metade direita, altura
    /// inteira, sem rotação/escala) e entrada operável SÓ em jogo
    /// vivo sem painel/menu.
    ///
    /// Por que existir: a arbitragem de dedos inteira (área livre ×
    /// botão de tiro-joystick, botões/mochila/menu vencendo o toque)
    /// pressupõe área atrás de todo o resto, cobrindo só a metade
    /// direita e inerte fora do gameplay. Isso era garantido só no
    /// Build; reordenação/reparentação posterior, escrita de layout
    /// sobre a área ou morte com o dedo abaixado quebravam a
    /// pressuposição em silêncio — a área roubava toque de botão,
    /// cobria o joystick, engolia toque atrás da mochila ou seguia
    /// girando/segurando a posse do giro com o jogador morto (o
    /// grupo raiz do HUD continua operável morto: ele só olha
    /// presença do jogador e menu). Este guarda reimpõe a
    /// invariante em Update e LateUpdate, escrevendo SOMENTE o que
    /// derivou — sem deriva, são só comparações. Ordem -900: depois
    /// da guarda de morte (-1000) e antes dos Updates padrão
    /// (EventSystem/HudBootstrap), p/ morte/menu já estarem
    /// aplicados antes do processamento de toque do frame; o
    /// LateUpdate fecha a janela de quem mudou estado durante o
    /// frame (painel abrindo, grupo raiz reconciliando).
    ///
    /// Operável = jogador local presente e vivo (mesma leitura das
    /// outras guardas: State inativo ou vida &lt;= 0 com max &gt; 0;
    /// 0/0 do spawn não é morte) + gameplay liberado
    /// (GameManager.IsGameplayInputAllowed: menu/pause/sessão fora)
    /// + mochila e personalização fechadas + grupo raiz com
    /// blocksRaycasts/interactable. Fora disso: raycast da área
    /// desligado (não engole toque atrás de painel/menu nem disputa
    /// com botão) e CameraDragArea desligado SE estava ligado —
    /// o OnDisable dele esquece o pointerId dono e libera a posse
    /// do giro na ponte (HudInputBridge.ReleaseLook), então dedo
    /// segurado através de morte/menu/painel não retoma ao voltar
    /// nem bloqueia o giro pelo botão de tiro; exige levantar e
    /// tocar de novo. Ao voltar a operável, religa SÓ o que este
    /// guarda desligou (m_HandlerDisabledByGuard): handler desligado
    /// pela mochila/personalização continua dono delas e só religa
    /// no fechamento do painel; e se o painel abriu enquanto o
    /// guarda já tinha desligado (morte/menu), o scan do painel não
    /// registrou o handler — quem religa ao fechar+reviver é aqui.
    /// Nunca alimenta delta nem reivindica posse: dono do giro é o
    /// primeiro dedo que arrastar (área livre ou tiro), arbitrado
    /// por fonte+pointerId na ponte.
    ///
    /// Custo colateral conhecido: handler desligado não roda o
    /// EnforceCanonicalLookSensitivity dele durante morte/menu/
    /// painel (mochila/personalização já o desligavam). Sem look
    /// sendo consumido nesses estados não há giro errado; ao
    /// religar no LateUpdate do guarda (-900), o LateUpdate do
    /// handler (ordem padrão) ainda roda no mesmo frame e impõe a
    /// sensibilidade do modo antes do próximo toque.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    internal sealed class CameraTouchAreaGuard : MonoBehaviour
    {
        // Geometria canônica da área (fonte única: o Build usa daqui).
        internal static readonly Vector2 AnchorMin = new Vector2(0.5f, 0f);
        internal static readonly Vector2 AnchorMax = new Vector2(1f, 1f);
        private static readonly Vector2 CenterPivot = new Vector2(0.5f, 0.5f);

        private RectTransform m_Area;
        private RectTransform m_Root;
        private InvisibleGraphic m_Graphic;
        private CameraDragArea m_Handler;
        // Excedentes recacheados todo Enforce (listas reusadas, sem
        // alocação por frame depois do aquecimento): componente
        // adicionado/removido depois do Bind entra/sai da lista no
        // frame seguinte, sem esperar um reparo do Build.
        private readonly List<Graphic> m_GraphicScratch =
            new List<Graphic>();
        private readonly List<CameraDragArea> m_HandlerScratch =
            new List<CameraDragArea>();
        private readonly List<Graphic> m_ExtraGraphics =
            new List<Graphic>();
        private readonly List<CameraDragArea> m_ExtraHandlers =
            new List<CameraDragArea>();
        private CanvasGroup m_OwnGroup;
        private Canvas m_OwnCanvas;
        private GraphicRaycaster m_OwnRaycaster;
        private CanvasGroup m_RootGroup;
        // Varredura periódica de duplicatas (ver
        // NeutralizeStrayDuplicates): só depois do Bind — guarda
        // recém-criado/clonado ainda não sabe se é o canônico, e
        // varrer no Awake poderia neutralizar a área legítima.
        // Buffers reusados, sem alocação por varredura.
        private bool m_Bound;
        private float m_NextDuplicateSweepAt;
        private readonly List<CameraTouchAreaGuard> m_SweepGuards =
            new List<CameraTouchAreaGuard>();
        private readonly List<CameraDragArea> m_SweepHandlers =
            new List<CameraDragArea>();
        private readonly List<RectTransform> m_SweepRects =
            new List<RectTransform>();
        private readonly List<Canvas> m_SweepCanvases =
            new List<Canvas>();
        private BackpackController m_Backpack;
        private float m_NextBackpackSearchAt;
        // True só enquanto o desligamento do handler é deste guarda
        // (ver cabeçalho: posse do desligamento).
        private bool m_HandlerDisabledByGuard;

        // Acesso do reparo (CameraTouchModule.RepairArea): ao
        // aposentar guardas duplicados, a posse do desligamento do
        // handler é transferida p/ o guarda canônico — sem isso o
        // handler desligado por morte/menu nunca religaria.
        internal bool HandlerDisabledByGuard
        {
            get => m_HandlerDisabledByGuard;
            set => m_HandlerDisabledByGuard = value;
        }

        private void Awake()
        {
            m_Area = transform as RectTransform;
            if (m_Root == null && m_Area != null)
                m_Root = m_Area.parent as RectTransform;
            RefreshComponents();
            Enforce();
        }

        private void OnEnable() => Enforce();
        private void Update() => Enforce();
        private void LateUpdate() => Enforce();

        // Build (novo ou reparo) informa a raiz canônica e força a
        // invariante já neste frame, sem esperar o próximo Update.
        // Bind é ponto de REVALIDAÇÃO, não só de troca de raiz:
        // grupo raiz, grupo próprio e mochila são caches da
        // instância do HUD/raiz — reaproveitar cache de raiz antiga
        // (HUD reconstruído, componente substituído) faria o
        // guarda ler o menu/mochila de outro HUD. Zerar aqui força
        // a releitura já no Enforce abaixo, inclusive furando o
        // throttle da busca da mochila: área reparada com a
        // mochila aberta nasce inerte, sem janela operável atrás
        // do painel. A posse do desligamento NÃO zera: o handler
        // é o mesmo objeto e quem desligou continua dono.
        internal void Bind(RectTransform root)
        {
            if (m_Area == null) m_Area = transform as RectTransform;
            // Raiz inválida não substitui a conhecida: nula/
            // destruída, a própria área, ou descendente dela
            // (reparentar p/ dentro de si mesmo criaria ciclo e o
            // SetParent do Enforce falharia todo frame).
            if (root != null && root != m_Area &&
                (m_Area == null || !root.IsChildOf(m_Area)))
                m_Root = root;
            if (m_Root == null && m_Area != null)
                m_Root = m_Area.parent as RectTransform;
            m_RootGroup = null;
            m_OwnGroup = null;
            m_OwnCanvas = null;
            m_OwnRaycaster = null;
            m_Backpack = null;
            m_NextBackpackSearchAt = 0f;
            // O Build já varreu duplicatas neste ato; a próxima
            // varredura periódica só daqui a 0,5 s (duplicata
            // criada depois do Build morre em até 0,5 s, e até lá
            // o guarda dela a mantém atrás dos botões/inerte em
            // mochila/menu — ver spareDirectNamedAreas).
            m_Bound = true;
            m_NextDuplicateSweepAt = Time.unscaledTime + 0.5f;
            RefreshComponents();
            Enforce();
        }

        // Recacheia os componentes do objeto (todo Enforce, listas
        // reusadas). Excedentes (2º gráfico/handler, estranhos)
        // ficam listados p/ o Enforce mantê-los inertes se algo os
        // religar — inclusive os adicionados depois do Bind, que
        // antes só entrariam no próximo reparo do Build e até lá
        // raycastavam/capturavam dedo por cima de botão/mochila.
        private void RefreshComponents()
        {
            m_Graphic = null;
            m_ExtraGraphics.Clear();
            GetComponents(m_GraphicScratch);
            foreach (var graphic in m_GraphicScratch)
            {
                if (m_Graphic == null &&
                    graphic is InvisibleGraphic invisible)
                    m_Graphic = invisible;
                else
                    m_ExtraGraphics.Add(graphic);
            }

            var previousHandler = m_Handler;
            m_Handler = null;
            m_ExtraHandlers.Clear();
            GetComponents(m_HandlerScratch);
            foreach (var handler in m_HandlerScratch)
            {
                if (m_Handler == null)
                    m_Handler = handler;
                else
                    m_ExtraHandlers.Add(handler);
            }
            // Handler canônico trocou (o antigo foi removido/
            // destruído e um excedente — desligado por este guarda
            // como excedente — virou o canônico): adotar a posse do
            // desligamento, senão ninguém religa o novo handler ao
            // voltar a operável e a câmera morre. Se quem desligou
            // foi um painel, ele também o registrou e religa ao
            // fechar; a adoção aqui só cobre o fechamento sem
            // registro, e com painel aberto o operável continua
            // falso — nada religa atrás da mochila/menu.
            if (previousHandler != null && m_Handler != null &&
                m_Handler != previousHandler && !m_Handler.enabled)
                m_HandlerDisabledByGuard = true;
        }

        private void Enforce()
        {
            if (m_Area == null) m_Area = transform as RectTransform;
            if (m_Area == null) return;
            // Componentes do objeto relidos todo Enforce: gráfico/
            // handler tardio, removido ou substituído depois do
            // Bind é visto já neste frame (ver RefreshComponents).
            RefreshComponents();

            // Filha direta da raiz segura: reparentada p/ dentro de
            // um painel/botão, a geometria viraria relativa a ele e
            // o primeiro-irmão deixaria de significar fundo do HUD.
            if (m_Root != null && m_Area.parent != m_Root)
                m_Area.SetParent(m_Root, false);

            // Fundo do Canvas: atrás de botões, mochila, painéis e
            // menu. Nada legítimo precisa ficar atrás da área
            // invisível — um elemento que deve bloquear a câmera só
            // bloqueia se estiver POR CIMA dela, então forçar o
            // fundo nunca quebra um bloqueio.
            if (m_Area.GetSiblingIndex() != 0)
                m_Area.SetAsFirstSibling();

            // Geometria: metade direita da área segura, altura
            // inteira, sem rotação. Deriva p/ a esquerda cobriria
            // joystick/botão da mochila com área de giro; encolher
            // mataria o arrastar livre; rotacionar inclinaria a área
            // sobre botões. Só escreve o campo que derivou
            // (escrever RectTransform suja o Canvas). Pivô/âncoras
            // antes dos offsets: mexer neles recalcula os offsets,
            // então esta ordem converge num passe só.
            if (m_Area.pivot != CenterPivot) m_Area.pivot = CenterPivot;
            if (m_Area.anchorMin != AnchorMin) m_Area.anchorMin = AnchorMin;
            if (m_Area.anchorMax != AnchorMax) m_Area.anchorMax = AnchorMax;
            if (m_Area.offsetMin != Vector2.zero) m_Area.offsetMin = Vector2.zero;
            if (m_Area.offsetMax != Vector2.zero) m_Area.offsetMax = Vector2.zero;
            if (m_Area.localScale != Vector3.one) m_Area.localScale = Vector3.one;
            if (m_Area.localRotation != Quaternion.identity)
                m_Area.localRotation = Quaternion.identity;

            // Grupo próprio com ignoreParentGroups escaparia da
            // guarda de menu/morte do grupo raiz.
            if (m_OwnGroup == null) m_OwnGroup = GetComponent<CanvasGroup>();
            if (m_OwnGroup != null && m_OwnGroup.ignoreParentGroups)
                m_OwnGroup.ignoreParentGroups = false;

            // Canvas próprio com overrideSorting escaparia da
            // ordem de irmãos: sorting alto poria a área invisível
            // POR CIMA de botões/mochila/menu no raycast mesmo
            // sendo primeiro irmão, e sorting baixo a poria atrás
            // de fundo que bloqueia. Achatado, quem manda é a
            // hierarquia. Raycaster próprio idem: a área nunca
            // precisa de um (quem serve é o do Canvas raiz) e um
            // segundo raycaster só duplicaria a entrega do toque.
            if (m_OwnCanvas == null) m_OwnCanvas = GetComponent<Canvas>();
            if (m_OwnCanvas != null && m_OwnCanvas.overrideSorting)
                m_OwnCanvas.overrideSorting = false;
            if (m_OwnRaycaster == null)
                m_OwnRaycaster = GetComponent<GraphicRaycaster>();
            if (m_OwnRaycaster != null && m_OwnRaycaster.enabled)
                m_OwnRaycaster.enabled = false;

            // Excedentes nunca raycastam nem capturam dedo: um 2º
            // gráfico/handler religado por fora furaria o estado
            // operável e a arbitragem por pointerId.
            foreach (var extra in m_ExtraGraphics)
            {
                if (extra == null) continue;
                if (extra.raycastTarget) extra.raycastTarget = false;
                if (extra.enabled) extra.enabled = false;
            }
            foreach (var extra in m_ExtraHandlers)
                if (extra != null && extra.enabled)
                    extra.enabled = false;

            // Duplicata criada DEPOIS do Build (clone, cópia
            // renomeada/aninhada, handler avulso sobre botão/
            // painel): varredura com throttle, poupando filha
            // direta nomeada (decisão do Build — ver
            // NeutralizeStrayDuplicates). Filho da própria área
            // com Canvas overrideSorting também achata aqui: ele
            // pularia p/ cima de botões/mochila/menu apesar de a
            // área ser primeiro irmão.
            if (m_Bound && m_Root != null &&
                Time.unscaledTime >= m_NextDuplicateSweepAt)
            {
                m_NextDuplicateSweepAt = Time.unscaledTime + 0.5f;
                CameraTouchModule.NeutralizeStrayDuplicates(
                    m_Root, m_Area, spareDirectNamedAreas: true,
                    m_SweepGuards, m_SweepHandlers, m_SweepRects);
                m_Area.GetComponentsInChildren(true, m_SweepCanvases);
                foreach (var canvas in m_SweepCanvases)
                    if (canvas != null && canvas.overrideSorting)
                        canvas.overrideSorting = false;
                m_SweepCanvases.Clear();
            }

            bool operable = IsCameraInputOperable();
            if (!operable)
            {
                // Morte/menu/painel/sem jogador: soltar o gesto já
                // (OnDisable do handler esquece o dedo e libera a
                // posse do giro). Só reivindica a posse do
                // desligamento se foi este guarda que desligou —
                // handler já desligado pela mochila/personalização
                // continua sendo religado por elas.
                if (m_Handler != null && m_Handler.enabled)
                {
                    m_Handler.enabled = false;
                    m_HandlerDisabledByGuard = true;
                }
            }
            else if (m_HandlerDisabledByGuard)
            {
                // Voltou a operável e o desligamento era nosso
                // (inclusive painel que abriu/fechou enquanto morto/
                // em menu e nunca registrou o handler): religar.
                // Dedo ainda abaixado não retoma — o handler esqueceu
                // o pointerId no OnDisable e exige toque novo.
                if (m_Handler != null && !m_Handler.enabled)
                    m_Handler.enabled = true;
                m_HandlerDisabledByGuard = false;
            }

            if (m_Graphic != null)
            {
                // Componente desligado mataria a área livre em jogo;
                // religar o componente não desenha nada (malha vazia)
                // e o raycast abaixo continua gated pelo operável.
                if (!m_Graphic.enabled) m_Graphic.enabled = true;
                // Raycast só operável E com handler ligado: fora de
                // jogo a área não engole toque atrás de painel/menu;
                // com handler desligado por fora (painel), idem —
                // toque em área livre cai p/ o que estiver atrás em
                // vez de morrer na área invisível.
                bool raycast = operable &&
                    m_Handler != null && m_Handler.enabled;
                if (m_Graphic.raycastTarget != raycast)
                    m_Graphic.raycastTarget = raycast;
            }
        }

        // Único predicado de operabilidade da área (ver cabeçalho).
        private bool IsCameraInputOperable()
        {
            // Menu/pause/sessão: o HUD segue desenhado atrás, mas
            // nenhum arrastar gira a câmera nem segura posse.
            if (!GameManager.IsGameplayInputAllowed) return false;
            // Painéis em Playing (o predicado acima não os cobre):
            // arrastar fora do painel não gira atrás da mochila/
            // personalização, mesmo se o handler tiver escapado do
            // scan de desligamento delas (HUD reconstruído aberto).
            if (HudCustomizeScreen.IsOpen) return false;
            if (IsBackpackOpen()) return false;
            // Sem jogador local (despawn/desconexão/menu de sessão)
            // ou morto: sem giro e sem posse presa p/ o respawn.
            if (!HudLocalPlayer.Exists) return false;
            var state = HudLocalPlayer.State;
            if (state != null && !state.IsActive) return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            if (maxHealth > 0f && health <= 0f) return false;
            // Grupo raiz (HudBootstrap) é a guarda central de
            // menu/sem-jogador; respeitar também quando ele divergir
            // dos predicados acima (transição de frame). O
            // LateUpdate reconcilia no mesmo frame em que ele volta.
            // Resolver a partir da raiz, não da área: um CanvasGroup
            // próprio na área seria o primeiro pai encontrado e
            // esconderia o grupo raiz de verdade. Cache que não é
            // mais ancestral da raiz (raiz reparentada p/ outro
            // canvas, grupo substituído) é descartado e relido —
            // grupo velho operável esconderia o menu do grupo novo.
            if (m_RootGroup != null && m_Root != null &&
                !m_Root.IsChildOf(m_RootGroup.transform))
                m_RootGroup = null;
            if (m_RootGroup == null && m_Root != null)
                m_RootGroup = m_Root.GetComponentInParent<CanvasGroup>();
            if (m_RootGroup != null &&
                (!m_RootGroup.blocksRaycasts || !m_RootGroup.interactable))
                return false;
            return true;
        }

        // Mochila aberta? Cache + busca com throttle enquanto não
        // existir (mesmo padrão do AimButton): o controlador nasce
        // na construção do HUD, antes de poder abrir, então o
        // throttle não deixa janela com mochila aberta indetectada
        // — e o Bind zera cache+throttle, então reparo com a
        // mochila já aberta detecta no ato. A busca é SOB a raiz
        // do Bind: FindFirstObjectByType global poderia casar com
        // a mochila de um HUD antigo ainda vivo (reconstrução) e
        // o guarda leria o aberto/fechado do HUD errado — câmera
        // morta com a mochila certa fechada, ou operável atrás da
        // mochila certa aberta. Cache fora da raiz é descartado
        // pelo mesmo motivo. Sem raiz conhecida, volta p/ a busca
        // global (melhor que nunca detectar painel aberto).
        private bool IsBackpackOpen()
        {
            if (m_Backpack != null && m_Root != null &&
                !m_Backpack.transform.IsChildOf(m_Root))
            {
                m_Backpack = null;
                m_NextBackpackSearchAt = 0f;
            }
            if (m_Backpack == null &&
                Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                m_NextBackpackSearchAt = Time.unscaledTime + 0.5f;
                m_Backpack = m_Root != null
                    ? m_Root.GetComponentInChildren<BackpackController>(true)
                    : FindFirstObjectByType<BackpackController>(
                        FindObjectsInactive.Include);
            }
            return m_Backpack != null && m_Backpack.IsOpen;
        }
    }
}
