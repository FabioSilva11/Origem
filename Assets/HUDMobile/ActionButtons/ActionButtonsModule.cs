using System;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>
    /// Frente 5 (fase 1: Frente 7) — Botões de ação do HUD mobile: exatamente
    /// 4 botões circulares
    /// na lateral inferior direita (correr, pular, agachar, atirar), fundo
    /// cinza-escuro semitransparente, contorno fino, ícones brancos gerados por
    /// código, sem texto e sem neon.
    ///
    /// Geometria MEDIDA na referência (1672×941, y de cima; micro-polimento
    /// pós-captura 4): ajuste de círculo aos pixels de preenchimento do disco
    /// (cor ~(80,106,132) sobre o céu; resíduo mediano ~0,2px nos quatro) +
    /// perfis pixel a pixel nas bordas (anel claro ~2px + antialias ~1px de
    /// cada lado ⇒ diâmetro externo ≈ preenchimento + 6px):
    ///   correr  centro (1451,634) preenchimento Ø88,5 → externo Ø≈94
    ///   pular   centro (1581,671) preenchimento Ø83,7 → externo Ø≈90
    ///   agachar centro (1368,819) preenchimento Ø81,9 → externo Ø≈88
    ///     (arcos superior/inferior sobre o céu; o meio está sobre o corrimão)
    ///   atirar  centro (1507,787) preenchimento Ø123,6 → externo Ø≈130
    /// Vãos visuais entre bordas na referência: correr×pular ~43px,
    /// pular×atirar ~28px, agachar×atirar ~34px, correr×atirar ~51px —
    /// respiro visível entre todos os discos. Os valores anteriores
    /// (correr (1465,660) Ø105, pular (1565,715) Ø105, agachar (1380,820)
    /// Ø90, atirar (1500,805) Ø140) estavam grandes e baixos demais:
    /// correr×pular com vão de só ~9px e pular×atirar SOBREPOSTOS por
    /// ~11,5px — era o aperto visto na captura 4, não ilusão de fundo.
    /// Os diâmetros nominais abaixo são externo/0,9896 (o sprite de 192px
    /// do HudTheme desenha o círculo com Ø190/192 do tamanho nominal),
    /// arredondados: 95/91/89/131 ⇒ externos ≈94/90/88/130, os medidos.
    /// Atirar continua o maior; proporções 5,7/5,4/5,3/7,8% da largura
    /// (brief: ~5%/~8%).
    ///
    /// Ancoragem (auditoria de proporções, ciclo pós-polimento 3): cada botão
    /// é ancorado no CANTO inferior direito da área segura (âncora 1,0) com
    /// deslocamento em px de referência (centro − canto), NÃO em fração de
    /// tela. Com âncora fracionária, as distâncias entre centros esticavam/
    /// encolhiam de forma anisotrópica fora do 16:9 (o CanvasScaler do Core
    /// usa match 0,5: em 20:9 o canvas mede ~1870×841, em 4:3 ~1448×1086),
    /// distorcendo a geometria medida e as margens. Ancorado no canto, o
    /// conjunto é rígido: distâncias, vãos e margens até a direita/base da
    /// área segura são EXATAMENTE os da referência em qualquer proporção
    /// (19,5:9, 20:9, 4:3) e com qualquer notch/canto arredondado — a safe
    /// area desloca o conjunto inteiro, sem deformar. Margens na referência:
    /// direita do pular 45,5px, base do atirar 88,5px, base do agachar
    /// 77,5px, topo do correr 586,5px — tudo dentro da área segura.
    /// Conferido por cálculo: em 4:3 a borda esquerda do conjunto
    /// (agachar, 348,5px do canto direito) fica a ~75,9% da largura do
    /// canvas (vão de ~143px até a borda direita do inventário rápido,
    /// mira no centro longe); em 20:9 a margem direita do pular é 45,5px
    /// de canvas ≈ 58px de tela em 2400×1080 e a inferior do atirar,
    /// 88,5px de canvas ≈ 114px de tela. Os tamanhos em % da largura
    /// variam com a proporção pelo match 0,5 do Core (atirar 7,8% em 16:9,
    /// 7,0% em 20:9, 9,0% em 4:3; correr 5,7/5,1/6,6%; pular 5,4/4,9/6,3%;
    /// agachar 5,3/4,8/6,1%), mas o tamanho físico é estável: a menor área
    /// de toque (pular, Ø109) e o menor disco (Ø89 ≈ 8,9mm ≈ 56dp em
    /// celulares 19,5:9/20:9) ficam acima dos 48dp recomendados.
    ///
    /// Áreas de TOQUE circulares = visual + padding de diâmetro, mesmos
    /// centros (válido em qualquer proporção, pela ancoragem rígida).
    /// Padding ASSIMÉTRICO aprovado (correção de toque): correr/agachar
    /// +22px (toque Ø117/Ø111), pular +18px (Ø109) e atirar +10px (Ø141)
    /// — o par pular×atirar era o aperto do conjunto (vão de toque de só
    /// ~4,6px com +22 nos dois); tirar 4px do pular e 12px do atirar (o
    /// maior disco, que menos precisa de folga) abre esse vão para
    /// ~12,6px sem mexer em centro, visual nem layout salvo. Com a
    /// geometria medida NÃO há lentes de sobreposição: os vãos entre
    /// círculos de toque são correr×pular ~22,2px, pular×atirar ~12,6px
    /// (o menor), agachar×atirar ~16,6px, correr×atirar ~33,9px — nenhum
    /// botão rouba toque do vizinho, e a faixa entre eles volta para a
    /// câmera.
    /// A ordem de criação (atirar, agachar, correr, pular) é mantida como
    /// salvaguarda determinística: irmãos posteriores ficam à frente no
    /// GraphicRaycaster, então se um dia o padding crescer e surgirem
    /// lentes, os vencedores serão pular &gt; correr &gt; agachar &gt;
    /// atirar (o menor/de alternar vence o maior), sem reordenação em
    /// runtime. Só a CircularHitImage é raycastTarget (fundo e ícone são
    /// AddImage com raycast=false), então a área é exatamente o círculo —
    /// sem cantos quadrados roubando toque. A área de câmera (Frente 8) é
    /// forçada para o fundo, atrás dos quatro. O multitoque (pointerIds
    /// por botão) não muda: dedos diferentes podem segurar botões vizinhos
    /// ao mesmo tempo (e joystick/câmera/mira, que rastreiam os próprios
    /// pointerIds nas suas frentes).
    ///
    /// Fase 2 (correr/agachar de verdade): semântica completa em
    /// ActionButton (correr ALTERNADO por toque desde a Frente Correr —
    /// era segurado e o Fabio não conseguia correr no celular; levanta
    /// se agachado ao ligar;
    /// agachar alterna CrouchToggled com estado visual próprio; pular
    /// levanta e pula; morto nada dispara) e ActionButtonsStateGuard
    /// (morte/sem jogador/troca de cena zera correr/atirar/agachar — sem
    /// estado preso nem renascer agachado). Só UM botão de correr
    /// (SprintButton) e só ele escreve SprintHeld. Só escreve no
    /// HudInputBridge; a injeção no template é da Frente 8 (fase 2).
    ///
    /// Fase 3 (reorganização pela referência nova, auditoria da Frente 4):
    /// NENHUMA posição mudou — o conjunto já segue a organização pedida
    /// (direita: atirar grande embaixo, pular acima à direita, correr acima
    /// à esquerda, agachar embaixo à esquerda, mirar da fase 2 no flanco
    /// esquerdo do conjunto) com o nosso visual, e o layout novo não cria
    /// conflito: arma/munição + fileira de slots vão para o topo direito e
    /// o minimapa para o topo esquerdo, longe deste canto inferior direito.
    /// Conferido por cálculo nas 4 proporções (CanvasScaler match 0,5,
    /// canvas 1672×941 em 16:9, 1846×852 em 19,5:9, 1870×841 em 20:9,
    /// 1448×1086 em 4:3). Como os cinco círculos (4 daqui + AimButton
    /// (1325,700) Ø91/toque Ø113) são rígidos no mesmo canto, os vãos em
    /// px de canvas são idênticos nas 4 proporções — visual/toque (toque
    /// já com o padding assimétrico pular +18/atirar +10):
    /// correr×pular 42,2/22,2; correr×atirar 49,9/33,9; correr×mirar
    /// 49,2/27,2; pular×atirar 26,6/12,6 (o menor, sem lente: nenhum
    /// botão rouba toque do vizinho); agachar×atirar 32,6/16,6;
    /// agachar×mirar 36,5/14,5; atirar×mirar 90,7/74,7; demais pares
    /// ≥88,8 de toque. Envelope do conjunto (toque): topo a 365,5px da
    /// base (correr) ⇒ distância até o topo da tela de 575,2px (16:9),
    /// 486,7 (19,5:9), 475,9 (20:9) e 720,8 (4:3) — mesmo se medidor +
    /// fileira de armas ocuparem generosos 260px de canvas a partir do
    /// topo direito, sobra vão vertical ≥215,9px (20:9, o pior caso).
    /// Borda esquerda extrema (mirar, toque) a 403,5px do canto direito:
    /// 75,9%W (16:9), 78,1%W (19,5:9), 78,4%W (20:9), 72,1%W (4:3) —
    /// minimapa no topo esquerdo (~14%W) fica a ≥818px horizontais
    /// (4:3, pior caso) e em outro canto vertical; HP centralizado embaixo
    /// só encostaria no agachar (borda esquerda do toque a 75,2%W em 4:3)
    /// se passasse de ~50% da largura. Joystick (esquerda, toque Ø290 por
    /// fração de tela): vão de toque até o botão mais próximo (mirar) de
    /// 909,8/1062,0/1082,6/713,8px nas 4 proporções. Mira central: centro
    /// mais próximo (mirar) a ≥483px. Margens do toque à área segura:
    /// direita 36,5px (pular), base 66,5px (agachar) — dentro em qualquer
    /// proporção/notch. Conclusão: sem sobreposição e sem respiro ruim no
    /// layout novo; mover qualquer botão só quebraria a geometria medida,
    /// os nomes estáveis e o layout salvo (offset sobre esta base).
    /// Comportamento intacto: guarda de estado + última ação vence
    /// (ActionButton/ActionButtonsStateGuard, sem edição na fase 3).
    ///
    /// Nomes estáveis para a personalização (Frente 7 localizar/arrastar/
    /// redimensionar sem editar esta pasta): container "ActionButtons" e
    /// botões "SprintButton", "JumpButton", "CrouchButton", "FireButton"
    /// (cada um com filhos "Visual"/"Icon"). O RectTransform de cada botão
    /// É a área de toque circular (visual + padding do botão — 22px
    /// correr/agachar, 18px pular, 10px atirar —, filho Visual centrado):
    /// mover/redimensionar o botão move/escala toque e visual juntos, e o
    /// teste circular usa a largura atual do rect, então escala uniforme
    /// do botão mantém o círculo exato. Escala NÃO uniforme deformaria o
    /// círculo de toque (o raio sai da largura) — redimensionar deve ser
    /// uniforme.
    /// </summary>
    [HudModule(70)]
    public sealed class ActionButtonsModule : IHudModule
    {
        // Área de toque circular um pouco maior que o visual (conforto do
        // polegar). Padding assimétrico aprovado: pular +18 e atirar +10
        // abrem o vão de toque pular×atirar de ~4,6 para ~12,6px (toque
        // Ø109/Ø141) sem mudar centro/visual; correr/agachar seguem +22.
        private const float TouchPadding = 22f;
        private const float JumpTouchPadding = 18f;
        private const float FireTouchPadding = 10f;

        private static readonly string[] ButtonNames =
            { "FireButton", "CrouchButton", "SprintButton", "JumpButton" };

        // Cópia viva conhecida (contrato IHudModule: exatamente UMA,
        // mesmo com root novo). Sem este cache, Build sob outro root
        // com a cópia antiga ainda viva fora dele empilhava um
        // segundo conjunto (dois FireButton/gates) e Build com root
        // DENTRO da própria cópia criava um conjunto aninhado nela.
        // Referência destruída volta a ser null do Unity e libera a
        // reconstrução; instância do módulo é descartada após o
        // Build, por isso estático.
        private static RectTransform s_BuiltContainer;
        // Build reentrante (OnDestroy de duplicata/componente
        // estranho destruído na cura chamando Build de volta): vira
        // pedido pendente em vez de enxergar o conjunto em cura
        // como parcial e destruí-lo; teto de passadas p/ OnDestroy
        // que reconstrói sem parar não prender o Build.
        private static bool s_BuildInProgress;
        private static RectTransform s_PendingRoot;

        public void Build(RectTransform root)
        {
            if (root == null)
                return;
            if (s_BuildInProgress)
            {
                s_PendingRoot = root;
                return;
            }
            s_BuildInProgress = true;
            try
            {
                for (int pass = 0; pass < 4; pass++)
                {
                    s_PendingRoot = null;
                    BuildCore(root);
                    RectTransform pending = s_PendingRoot;
                    if (pending == null || pending == root)
                        break;
                    root = pending;
                }
            }
            finally
            {
                s_BuildInProgress = false;
                s_PendingRoot = null;
            }
        }

        private static void BuildCore(RectTransform root)
        {
            // Contrato IHudModule: raiz nula/destruída é no-op e Build
            // repetido sobre a mesma raiz não duplica o conjunto —
            // dois containers = dois FireButton/gates disputando o
            // mesmo dedo e religando FireHeld um pelo outro (fantasma).
            // Cópia completa existente fica como está (layout salvo e
            // gesto em curso intactos). Completa = os 4 botões como
            // RectTransform com ActionButton, CircularHitImage e
            // Visual/Icon: só os NOMES não bastam — botão sem
            // ActionButton/hit é tiro-joystick morto e sem Icon o
            // FireOrFist nunca aparece, e o retorno antecipado
            // eternizava isso. Container parcial é destruído antes
            // da montagem normal: cair nela com o parcial vivo
            // criava um SEGUNDO ActionButtons (dois FireButton/
            // gates disputando o dedo, delta de arrasto dobrado).
            // Duplicatas de container/botão/componente idem: fica a
            // primeira cópia (a que Find/personalização enxergam) e
            // as demais são destruídas — duplicata de ActionButton
            // dobra o giro do tiro-joystick e a de gate/guarda
            // disputa o mesmo hold. Destruir duplicata no meio de um
            // gesto corta o hold (OnDisable/OnDestroy dela):
            // fail-closed, o próximo toque fresco funciona normal.
            // Exceção que NÃO mexe em layout/gesto: curar o conjunto
            // existente se o guarda de morte/menu, a trava do soco ou
            // o sync do ícone tiverem sumido (montagem de versão
            // antiga, componente removido por fora) — sem isto o
            // retorno antecipado eternizava o defeito: sem guarda,
            // morte/menu não zeravam correr/atirar/agachar em nível;
            // sem trava, punho socando repetido ao segurar/re-tocar;
            // sem sync, ícone projétil↔punho congelado, rebuild após
            // rebuild. Guarda curado aplica já no OnEnable a semântica
            // dele (bloqueado/pendência reseta; operável sem pendência
            // não escreve nada), como na montagem normal.
            // ActionButton/gate DESABILITADOS não são religados:
            // quem desliga é a personalização, e ela religa ao fechar.
            // Guarda/sync desabilitados SÃO religados: a
            // personalização não desliga nenhum dos dois (só
            // produtores de input), então desabilitado aqui é defeito
            // — sem guarda, morte/menu sem reset em nível; sem sync,
            // ícone congelado. Religar o sync já acerta o ícone no
            // OnEnable dele, sem esperar troca de slot.
            // Gate curado no meio de um gesto nasce em quarentena
            // (OnEnable dele: hold sem dedo rastreado não arma a
            // trava) e o sync curado já acerta o ícone no Awake;
            // ambos entram DEPOIS do ActionButton, como na montagem
            // normal, p/ a ordem de despacho PointerDown/Up/EndDrag
            // ser a mesma (ActionButton liga/solta, trava arma/re-liga
            // no mesmo despacho). Gate presente mas ANTES do
            // ActionButton (ordem mexida por fora) é o mesmo defeito
            // sem componente faltando: no Down fresco ele rodava antes
            // do hold ligar, não rastreava nem armava, e o punho
            // socava repetido — EnsureGateAfterActionButton recoloca
            // a trava no fim. Prewarm idem: cache hit, ou regenera
            // ícone destruído à força sem esperar o próximo uso.
            // Mesma cura, sem tocar layout/opacidade salva (CanvasGroup
            // é da personalização): container/botão/Visual/Icon
            // INATIVO, hit desabilitado/sem raycast/opaco e fundo/
            // ícone desabilitado ou com raycast são defeito, não
            // estado legítimo — ninguém desativa estas peças (o HUD
            // some pela raiz/grupo, morto continua desenhado) e o
            // retorno antecipado eternizava botão invisível/morto ou
            // cantos quadrados do Visual roubando a câmera fora do
            // círculo. Image extra no mesmo GameObject idem: a
            // segunda renderiza por cima (quadrado branco no botão,
            // sprite congelado no Icon). Ordem de irmãos mexida por
            // fora volta p/ atirar<agachar<correr<pular (vencedor
            // determinístico nas lentes, ver cabeçalho) só quando
            // está errada — rebuild normal não reordena nada.
            // Componente certo no lugar ERRADO também é duplicata:
            // gate/sync num botão vizinho rastreava o dedo dele/
            // desenhava punho no ícone dele, guarda fora do container
            // e ActionButton extra na subárvore disputavam hold/
            // giro — destruídos na cura (só o componente se o
            // GameObject é peça mantida ou ancestral dela; o objeto
            // inteiro se é cópia avulsa). Container ActionButtons
            // ANINHADO (dentro do conjunto ou de outro módulo) idem:
            // a varredura só dos filhos diretos da raiz não o via e
            // ele renderizava/disputava toque ao lado do conjunto
            // bom, rebuild após rebuild. Cópia RENOMEADA/clonada
            // ("ActionButtons (Clone)", nome trocado por fora)
            // escapava de toda varredura por nome pelo mesmo motivo:
            // dois conjuntos vivos, dois FireButton/gates disputando
            // o dedo e religando FireHeld um pelo outro. A cópia
            // conhecida tem o nome canônico restaurado pela
            // identidade do cache (layout/gesto preservados) e
            // qualquer outra cópia fora da mantida é reconhecida
            // pela ESTRUTURA (botões/produtores), não pelo nome, e
            // destruída — ver DestroyRenamedActionButtonCopies.
            // Cópia clonada FORA da raiz (irmã dela no canvas, sob
            // outro módulo, DontDestroyOnLoad) escapava até dessa
            // varredura, que só enxerga a subárvore da raiz: dois
            // conjuntos vivos disputando o dedo e religando
            // FireHeld um pelo outro, rebuild após rebuild — ver
            // DestroyActionButtonCopiesOutsideRoot.
            // Estado canônico das peças mantidas idem: sprite do
            // ícone trocado/nulo fora do FireButton nunca se curava
            // (só o FireOrFist tem sync por frame; correr/pular/
            // agachar ficavam com glifo errado/invisível p/ sempre),
            // tipo Filled/Sliced, material e preserveAspect idem
            // (disco/ícone invisível ou deformado com enabled certo),
            // e o rect do container mexido (âncora/escala/rotação)
            // deslocava o conjunto inteiro sem tocar layout salvo
            // nenhum — ninguém escreve nessas peças (personalização
            // é offset+escala+alpha do BOTÃO). E as referências
            // privadas do ActionButton (tipo/Visual/fundo/ícone) são
            // religadas nas peças mantidas: tipo trocado por fora
            // (FireButton virando SprintToggle matava tiro/soco e
            // alternava corrida) e referência apontando p/ a cópia
            // duplicada destruída acima (RefreshVisual morto p/
            // sempre, disco sem pressionado/ativo) eram o furo
            // documentado desta cura — ver RebindActionButton.
            // Duplicata em que a PRIMEIRA cópia é a quebrada e uma
            // posterior está completa idem: fica a primeira COMPLETA
            // (botão/Visual/Icon), não a primeira pelo nome — antes
            // o Find enxergava a quebrada, o conjunto inteiro era
            // dado como parcial e reconstruído, perdendo layout
            // salvo e gesto das peças boas. Gráfico estranho
            // (Text/RawImage/Image extra) e filho estranho com
            // gráfico/handler dentro do conjunto também saem:
            // renderizavam por cima do disco/ícone e roubavam o
            // toque quadrado da câmera fora do círculo. E a
            // geometria canônica das peças (âncora/pivô/tamanho/
            // rotação do botão/Visual/Icon, posição/escala do
            // botão saneadas nos limites da personalização) volta
            // sem tocar offset/escala/alpha salvos: tamanho zero/
            // NaN, escala não uniforme e âncora mexida deixavam o
            // botão invisível/morto ou deformado p/ sempre.
            if (root == null)
                return;
            // Cópia conhecida renomeada por fora: restaurar o nome
            // canônico pela identidade do cache, antes de qualquer
            // varredura por nome — sem isto ela não era adotada nem
            // destruída e o Build empilhava um segundo conjunto ao
            // lado dela (dois gates disputando o mesmo hold).
            if (s_BuiltContainer != null &&
                s_BuiltContainer.name != "ActionButtons")
                s_BuiltContainer.name = "ActionButtons";
            // Root dentro de um ActionButtons (a própria cópia, ou
            // cópia de montagem anterior ao cache): construir aqui
            // aninhava um segundo conjunto dentro do primeiro.
            // No-op fail-closed; Build com o root certo cura.
            // Conjunto completo RENOMEADO (cache perdido) idem:
            // reconhecido pela estrutura, não só pelo nome, e com
            // o nome canônico restaurado p/ o próximo Build.
            // Ancestral cópia parcial renomeada idem no no-op:
            // construir dentro dela aninhava o conjunto novo no
            // parcial; Build com o root certo varre os dois.
            for (Transform node = root; node != null; node = node.parent)
            {
                bool complete = IsCompleteActionButtons(node);
                if (node.name != "ActionButtons" && !complete &&
                    (node == root || !IsActionButtonCopy(node)))
                    continue;
                if (complete)
                {
                    node.name = "ActionButtons";
                    s_BuiltContainer = (RectTransform)node;
                }
                return;
            }
            // Cópia conhecida viva fora deste root (troca de
            // canvas/root sem destruir a antiga, wrapper da
            // personalização): completa e sem cópia completa
            // direta aqui, ela é ADOTADA (move p/ filho direto,
            // layout/gesto preservados) em vez de duplicada;
            // parcial ou duplicata de uma completa direta, sai —
            // uma cópia viva só, como manda o contrato. Aninhada
            // neste root, quem destrói é a varredura abaixo.
            if (s_BuiltContainer != null &&
                s_BuiltContainer.parent != root)
            {
                bool directComplete = false;
                for (int i = 0; i < root.childCount && !directComplete; i++)
                {
                    Transform child = root.GetChild(i);
                    directComplete = child.name == "ActionButtons" &&
                        IsCompleteActionButtons(child);
                }
                if (!directComplete &&
                    IsCompleteActionButtons(s_BuiltContainer))
                    s_BuiltContainer.SetParent(root, false);
                else if (!s_BuiltContainer.IsChildOf(root))
                    UnityEngine.Object.DestroyImmediate(
                        s_BuiltContainer.gameObject);
            }
            Transform existing = null;
            var containers = new List<Transform>();
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name != "ActionButtons")
                    continue;
                containers.Add(child);
                if (existing == null && IsCompleteActionButtons(child))
                    existing = child;
            }
            // Sem cópia completa, todo container existente é parcial:
            // destruir todos e montar do zero (abaixo), em vez de
            // empilhar um segundo conjunto sobre o parcial.
            foreach (Transform candidate in containers)
                if (candidate != existing)
                    UnityEngine.Object.DestroyImmediate(
                        candidate.gameObject);
            DestroyNestedActionButtons(root);
            DestroyRenamedActionButtonCopies(root, existing);
            DestroyActionButtonCopiesOutsideRoot(root, existing);
            if (existing != null)
            {
                ActionButtonIcons.Prewarm();
                HealContainerRect((RectTransform)existing);
                // Container inativo só religa no FIM da cura: ativar
                // antes acordava duplicata ainda não destruída
                // (OnEnable de gate/botão avulso disputando o hold).
                DestroyForeignGraphics(existing.gameObject, null);
                var buttons = new List<Transform>();
                var visuals = new List<Transform>();
                var icons = new List<Transform>();
                foreach (string buttonName in ButtonNames)
                {
                    Transform buttonTransform = KeepFirstCompleteChild(
                        existing, buttonName, IsCompleteButton);
                    buttons.Add(buttonTransform);
                    ActionButton actionButton =
                        KeepFirstComponent<ActionButton>(
                            buttonTransform.gameObject);
                    CircularHitImage hit =
                        KeepFirstComponent<CircularHitImage>(
                            buttonTransform.gameObject);
                    DestroyForeignGraphics(
                        buttonTransform.gameObject, hit);
                    hit.enabled = true;
                    hit.raycastTarget = true;
                    hit.color = Color.clear;
                    hit.sprite = null;
                    hit.type = Image.Type.Simple;
                    hit.material = null;
                    hit.preserveAspect = false;
                    // Visual/Icon duplicados idem: o sync do
                    // FireOrFist escreve no PRIMEIRO Visual/Icon (o
                    // que Find enxerga), mas um segundo Visual/Icon
                    // irmão renderiza DEPOIS (por cima) com o sprite
                    // congelado — punho desenhado sobre o projétil
                    // (ou o inverso) para sempre, rebuild após
                    // rebuild. Fica o primeiro, como container/
                    // botão/componente acima.
                    Transform visual = KeepFirstCompleteChild(
                        buttonTransform, "Visual", IsCompleteVisual);
                    visuals.Add(visual);
                    Image background =
                        KeepFirstComponent<Image>(visual.gameObject);
                    DestroyForeignGraphics(visual.gameObject, background);
                    background.enabled = true;
                    background.raycastTarget = false;
                    // Sprite do fundo é do RefreshVisual (normal ×
                    // ativo); tipo/material/preserveAspect são
                    // canônicos do Create e ninguém mais escreve.
                    background.type = Image.Type.Simple;
                    background.material = null;
                    background.preserveAspect = false;
                    Transform icon = KeepFirstCompleteChild(
                        visual, "Icon", IsCompleteIcon);
                    icons.Add(icon);
                    Image iconImage =
                        KeepFirstComponent<Image>(icon.gameObject);
                    DestroyForeignGraphics(icon.gameObject, iconImage);
                    iconImage.enabled = true;
                    iconImage.raycastTarget = false;
                    iconImage.sprite = ExpectedIcon(buttonName);
                    iconImage.type = Image.Type.Simple;
                    iconImage.material = null;
                    iconImage.preserveAspect = true;
                    // Geometria canônica das três peças (ver
                    // HealButtonRect) antes do RefreshVisual, p/
                    // ele já calcular sobre o rect certo.
                    HealButtonRect(buttonName,
                        (RectTransform)buttonTransform,
                        (RectTransform)visual, (RectTransform)icon);
                    // Tipo/refs privados religados nas peças
                    // mantidas + RefreshVisual: cura tipo trocado,
                    // referência p/ duplicata destruída e cor/
                    // sprite/escala do disco fora do canônico, sem
                    // tocar posição/escala salvas nem gesto em curso
                    // (pressionado/exausto entram no cálculo dele).
                    RebindActionButton(actionButton, buttonName,
                        (RectTransform)visual, background, iconImage);
                }
                RestoreButtonSiblingOrder(buttons);
                DestroyMisplacedComponents(existing, buttons);
                // Filho estranho com gráfico/handler (ver Build):
                // no container roubava a câmera nos vãos entre
                // botões; dentro do botão/Visual/Icon renderizava
                // por cima do disco/ícone e roubava o quadrado.
                DestroyForeignChildren(existing, buttons);
                for (int i = 0; i < buttons.Count; i++)
                {
                    DestroyForeignChildren(buttons[i],
                        new List<Transform> { visuals[i] });
                    DestroyForeignChildren(visuals[i],
                        new List<Transform> { icons[i] });
                    DestroyForeignChildren(icons[i],
                        new List<Transform>());
                }
                ActionButtonsStateGuard guard =
                    KeepFirstComponent<ActionButtonsStateGuard>(
                        existing.gameObject);
                if (guard == null)
                    existing.gameObject
                        .AddComponent<ActionButtonsStateGuard>();
                else if (!guard.enabled)
                    guard.enabled = true;
                GameObject fireObject = existing.Find("FireButton").gameObject;
                UnarmedPunchGate gate =
                    KeepFirstComponent<UnarmedPunchGate>(fireObject);
                if (gate == null)
                    fireObject.AddComponent<UnarmedPunchGate>();
                else
                    EnsureGateAfterActionButton(fireObject, gate);
                FireButtonIconSync sync =
                    KeepFirstComponent<FireButtonIconSync>(fireObject);
                if (sync == null)
                    fireObject.AddComponent<FireButtonIconSync>();
                else if (!sync.enabled)
                    sync.enabled = true;
                // Religar inativo só agora, com duplicata/fora-do-
                // lugar já destruídos: nenhum OnEnable avulso acorda
                // no meio da cura disputando hold/ícone.
                foreach (Transform buttonTransform in buttons)
                {
                    Transform visual = buttonTransform.Find("Visual");
                    Transform icon = visual.Find("Icon");
                    if (!icon.gameObject.activeSelf)
                        icon.gameObject.SetActive(true);
                    if (!visual.gameObject.activeSelf)
                        visual.gameObject.SetActive(true);
                    if (!buttonTransform.gameObject.activeSelf)
                        buttonTransform.gameObject.SetActive(true);
                }
                if (!existing.gameObject.activeSelf)
                    existing.gameObject.SetActive(true);
                s_BuiltContainer = (RectTransform)existing;
                return;
            }

            // Gera/cacheia os cinco ícones já na montagem: a primeira
            // troca punho↔arma (e o primeiro uso de cada botão) vira só
            // cache hit, sem rasterizar 256×256 no meio do jogo.
            ActionButtonIcons.Prewarm();

            RectTransform container = HudTheme.Rect(root, "ActionButtons",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Zera correr/atirar/agachar na morte, sem jogador local e na
            // troca de cena (ver ActionButtonsStateGuard).
            container.gameObject.AddComponent<ActionButtonsStateGuard>();

            // Ordem de criação = ordem de desenho/raycast: o atirar (maior) fica
            // embaixo. Hoje não há sobreposição de toque (ver cabeçalho); a
            // ordem garante o vencedor determinístico se um dia houver.
            // Ícone inicial já pelo estado atual: rebuild com o punho
            // selecionado (slot 4) nasce com punho, não com projétil
            // até o primeiro LateUpdate do FireButtonIconSync.
            ActionButton fireButton = ActionButton.Create(container, "FireButton", ActionButtonKind.FireHold,
                CornerOffset(1507f, 787f), 131f, 131f + FireTouchPadding,
                ActionButtonIcons.FireOrFist(FireButtonIconSync.Armed), 0.64f);

            // Trava do soco desarmado (ver UnarmedPunchGate). Adicionada
            // DEPOIS do ActionButton no mesmo GameObject de propósito: no
            // PointerUp/EndDrag o ActionButton solta o hold primeiro e a
            // trava re-liga FireHeld no mesmo despacho de evento, sem
            // nenhum frame com FireHeld falso p/ a integração amostrar
            // (era esse vão soltar→re-tocar que gerava a 2ª borda/soco).
            fireButton.gameObject.AddComponent<UnarmedPunchGate>();

            // Troca o ícone projétil↔punho conforme o slot (ver
            // FireButtonIconSync). Sem handlers de ponteiro: a ordem
            // em relação ao ActionButton/UnarmedPunchGate não importa
            // e nem o gate de soco nem o tiro-joystick são tocados.
            fireButton.gameObject.AddComponent<FireButtonIconSync>();

            // Fração do ícone 0,76: na referência o glifo do agachar mede
            // ~50px de altura num disco externo de Ø88; com o glifo
            // ocupando 0,73 da altura do sprite, 0,76 × 89 × 0,73 ≈ 49px.
            ActionButton.Create(container, "CrouchButton", ActionButtonKind.CrouchToggle,
                CornerOffset(1368f, 819f), 89f, 89f + TouchPadding,
                ActionButtonIcons.Crouch, 0.76f);

            ActionButton.Create(container, "SprintButton", ActionButtonKind.SprintToggle,
                CornerOffset(1451f, 634f), 95f, 95f + TouchPadding,
                ActionButtonIcons.Sprint, 0.60f);

            ActionButton.Create(container, "JumpButton", ActionButtonKind.JumpTap,
                CornerOffset(1581f, 671f), 91f, 91f + JumpTouchPadding,
                ActionButtonIcons.Jump, 0.58f);

            // Registra só no fim: se algo acima lançar, nada fica
            // marcado como construído e o retry varre o parcial
            // pelo nome antes de reconstruir.
            s_BuiltContainer = container;
        }

        /// <summary>
        /// Centro na referência (1672×941, y de cima) → deslocamento do centro
        /// em relação ao canto inferior direito da área segura, em px de
        /// referência (x negativo = para a esquerda do canto).
        /// </summary>
        private static Vector2 CornerOffset(float referenceX, float referenceYFromTop)
        {
            return new Vector2(referenceX - 1672f, 941f - referenceYFromTop);
        }

        /// <summary>Ícone canônico de cada botão (o mesmo do Create;
        /// no FireButton, o FireOrFist do slot atual, como na
        /// montagem — o sync por frame segue dono da troca).</summary>
        private static Sprite ExpectedIcon(string buttonName)
        {
            switch (buttonName)
            {
                case "CrouchButton": return ActionButtonIcons.Crouch;
                case "SprintButton": return ActionButtonIcons.Sprint;
                case "JumpButton": return ActionButtonIcons.Jump;
                default:
                    return ActionButtonIcons.FireOrFist(
                        FireButtonIconSync.Armed);
            }
        }

        /// <summary>Tipo canônico de cada botão (o mesmo do Create).</summary>
        private static ActionButtonKind ExpectedKind(string buttonName)
        {
            switch (buttonName)
            {
                case "CrouchButton":
                    return ActionButtonKind.CrouchToggle;
                case "SprintButton":
                    return ActionButtonKind.SprintToggle;
                case "JumpButton":
                    return ActionButtonKind.JumpTap;
                default:
                    return ActionButtonKind.FireHold;
            }
        }

        /// <summary>Rect do container de volta ao da montagem
        /// (preenche a área segura, sem escala/rotação): é em
        /// relação ao canto dele que os botões ancoram, então
        /// âncora/offset/escala/rotação mexidos por fora
        /// deslocavam/deformavam o conjunto inteiro sem tocar o
        /// layout salvo de botão nenhum — e ninguém escreve aqui
        /// (personalização mexe no botão, não no container).</summary>
        private static void HealContainerRect(RectTransform container)
        {
            container.pivot = new Vector2(0.5f, 0.5f);
            container.anchorMin = Vector2.zero;
            container.anchorMax = Vector2.one;
            container.offsetMin = Vector2.zero;
            container.offsetMax = Vector2.zero;
            container.localScale = Vector3.one;
            container.localRotation = Quaternion.identity;
            Vector3 position = container.anchoredPosition3D;
            container.anchoredPosition3D =
                new Vector3(position.x, position.y, 0f);
        }

        /// <summary>Diâmetros canônicos de cada botão (os mesmos do
        /// Create: visual, toque = visual + padding do botão e
        /// fração do ícone).</summary>
        private static void ExpectedDiameters(string buttonName,
            out float visual, out float touch, out float iconFraction)
        {
            switch (buttonName)
            {
                case "CrouchButton":
                    visual = 89f; iconFraction = 0.76f;
                    touch = visual + TouchPadding;
                    break;
                case "SprintButton":
                    visual = 95f; iconFraction = 0.60f;
                    touch = visual + TouchPadding;
                    break;
                case "JumpButton":
                    visual = 91f; iconFraction = 0.58f;
                    touch = visual + JumpTouchPadding;
                    break;
                default: // FireButton
                    visual = 131f; iconFraction = 0.64f;
                    touch = visual + FireTouchPadding;
                    break;
            }
        }

        /// <summary>Centro canônico de cada botão (o mesmo do
        /// Create), p/ saneamento da posição salva.</summary>
        private static Vector2 ExpectedCornerOffset(string buttonName)
        {
            switch (buttonName)
            {
                case "CrouchButton": return CornerOffset(1368f, 819f);
                case "SprintButton": return CornerOffset(1451f, 634f);
                case "JumpButton": return CornerOffset(1581f, 671f);
                default: return CornerOffset(1507f, 787f);
            }
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>Geometria canônica de botão/Visual/Icon sem
        /// tocar o layout salvo: a personalização só escreve
        /// anchoredPosition (base + offset saneado a ±1672/±941),
        /// localScale uniforme (0,60–1,60) e alpha do botão —
        /// espelho dos limites do HudLayoutStore.Sanitize. Todo o
        /// resto (âncora/pivô/tamanho/rotação das três peças,
        /// posição do Icon, escala do Visual/Icon) é do Create e
        /// ninguém mais escreve: mexido por fora, o botão ficava
        /// invisível/morto (tamanho/escala zero ou NaN), com o
        /// círculo de toque deformado (escala não uniforme: o
        /// raio sai da largura) ou deslocado p/ sempre, rebuild
        /// após rebuild. Posição/escala salvas VÁLIDAS não mudam
        /// um px; inválidas voltam ao canônico/limite. O
        /// deslocamento do Visual do atirar (feedback do
        /// tiro-joystick em curso) é preservado, só limitado ao
        /// teto dele (0,16 do toque, espelho do
        /// FireVisualDragFraction); nos demais botões ele é zero.
        /// A escala do Visual é só saneada aqui: o valor exato
        /// (pressionado/exausto/repouso) é do RefreshVisual.</summary>
        private static void HealButtonRect(string buttonName,
            RectTransform button, RectTransform visual,
            RectTransform icon)
        {
            ExpectedDiameters(buttonName, out float visualDiameter,
                out float touchDiameter, out float iconFraction);
            Vector2 baseOffset = ExpectedCornerOffset(buttonName);

            button.anchorMin = new Vector2(1f, 0f);
            button.anchorMax = new Vector2(1f, 0f);
            button.pivot = new Vector2(0.5f, 0.5f);
            button.sizeDelta =
                new Vector2(touchDiameter, touchDiameter);
            button.localRotation = Quaternion.identity;
            Vector2 position = button.anchoredPosition;
            if (!IsFinite(position.x))
                position.x = baseOffset.x;
            if (!IsFinite(position.y))
                position.y = baseOffset.y;
            position.x = Mathf.Clamp(position.x,
                baseOffset.x - 1672f, baseOffset.x + 1672f);
            position.y = Mathf.Clamp(position.y,
                baseOffset.y - 941f, baseOffset.y + 941f);
            button.anchoredPosition3D =
                new Vector3(position.x, position.y, 0f);
            Vector3 scale = button.localScale;
            float uniform = IsFinite(scale.x) && scale.x > 0f
                ? scale.x
                : IsFinite(scale.y) && scale.y > 0f ? scale.y : 1f;
            uniform = Mathf.Clamp(uniform, 0.60f, 1.60f);
            button.localScale = new Vector3(uniform, uniform, 1f);

            visual.anchorMin = new Vector2(0.5f, 0.5f);
            visual.anchorMax = new Vector2(0.5f, 0.5f);
            visual.pivot = new Vector2(0.5f, 0.5f);
            visual.sizeDelta =
                new Vector2(visualDiameter, visualDiameter);
            visual.localRotation = Quaternion.identity;
            Vector2 visualPosition = visual.anchoredPosition;
            if (!IsFinite(visualPosition.x) ||
                !IsFinite(visualPosition.y))
                visualPosition = Vector2.zero;
            visualPosition = buttonName == "FireButton"
                ? Vector2.ClampMagnitude(visualPosition,
                    touchDiameter * 0.16f)
                : Vector2.zero;
            visual.anchoredPosition3D = new Vector3(
                visualPosition.x, visualPosition.y, 0f);
            Vector3 visualScale = visual.localScale;
            if (!IsFinite(visualScale.x) || !IsFinite(visualScale.y) ||
                visualScale.x < 0.9f || visualScale.x > 1f ||
                visualScale.y < 0.9f || visualScale.y > 1f ||
                visualScale.x != visualScale.y)
                visual.localScale = Vector3.one;
            else
                visual.localScale = new Vector3(
                    visualScale.x, visualScale.y, 1f);

            float iconSize = visualDiameter * iconFraction;
            icon.anchorMin = new Vector2(0.5f, 0.5f);
            icon.anchorMax = new Vector2(0.5f, 0.5f);
            icon.pivot = new Vector2(0.5f, 0.5f);
            icon.sizeDelta = new Vector2(iconSize, iconSize);
            icon.localRotation = Quaternion.identity;
            icon.anchoredPosition3D = Vector3.zero;
            icon.localScale = Vector3.one;
        }

        // Reflexão sobre os campos privados do ActionButton (mesma
        // pasta/assembly): resolvida uma vez e cacheada. Se algum
        // membro não existir (strip/renomeação), a religação inteira
        // é pulada e vale o comportamento anterior — nunca meio
        // religado (tipo certo com referência morta, ou o inverso).
        private static bool s_RebindResolved;
        private static FieldInfo s_KindField;
        private static FieldInfo s_VisualField;
        private static FieldInfo s_BackgroundField;
        private static FieldInfo s_IconField;
        private static FieldInfo s_LastCrouchField;
        private static FieldInfo s_LastSprintField;
        private static FieldInfo s_LastSprintExhaustedField;
        private static MethodInfo s_RefreshVisualMethod;
        private static MethodInfo s_ForceReleaseMethod;

        /// <summary>Religa tipo/Visual/fundo/ícone privados do
        /// ActionButton nas peças mantidas pela cura e reaplica o
        /// RefreshVisual dele (sprite/cor/escala do disco pelo
        /// estado real: pressionado, agachado, correndo, exausto).
        /// Sem isto, tipo trocado por fora eternizava botão com
        /// função errada e referência p/ cópia duplicada destruída
        /// na cura matava o RefreshVisual (guarda de fake-null dele)
        /// — disco sem feedback p/ sempre, rebuild após rebuild.
        /// Não toca gesto/layout: posição do Visual (arrasto do
        /// tiro-joystick) e offset/escala salvos ficam como estão.
        /// Exceção de reflexão não aborta o Build: a cura anterior
        /// (peças/ícone/gate/guarda) já vale por si.</summary>
        private static void RebindActionButton(ActionButton button,
            string buttonName, RectTransform visual, Image background,
            Image icon)
        {
            if (button == null)
                return;
            try
            {
                if (!s_RebindResolved)
                {
                    s_RebindResolved = true;
                    const BindingFlags flags =
                        BindingFlags.NonPublic | BindingFlags.Instance;
                    Type type = typeof(ActionButton);
                    s_KindField = type.GetField("m_Kind", flags);
                    s_VisualField = type.GetField("m_Visual", flags);
                    s_BackgroundField =
                        type.GetField("m_Background", flags);
                    s_IconField = type.GetField("m_Icon", flags);
                    s_LastCrouchField =
                        type.GetField("m_LastCrouchState", flags);
                    s_LastSprintField =
                        type.GetField("m_LastSprintState", flags);
                    s_LastSprintExhaustedField = type.GetField(
                        "m_LastSprintExhausted", flags);
                    s_RefreshVisualMethod =
                        type.GetMethod("RefreshVisual", flags);
                    s_ForceReleaseMethod =
                        type.GetMethod("ForceRelease", flags);
                }
                if (s_KindField == null || s_VisualField == null ||
                    s_BackgroundField == null || s_IconField == null ||
                    s_LastCrouchField == null ||
                    s_LastSprintField == null ||
                    s_LastSprintExhaustedField == null ||
                    s_RefreshVisualMethod == null ||
                    s_ForceReleaseMethod == null)
                    return;
                ActionButtonKind expected = ExpectedKind(buttonName);
                if ((ActionButtonKind)s_KindField.GetValue(button) !=
                    expected)
                {
                    // Gesto em curso no tipo ERRADO encerra antes da
                    // troca, ainda sob o tipo velho (é ele que sabe
                    // soltar FireHeld/posse do giro/disco): trocar o
                    // tipo com o dedo abaixado prendia FireHeld sem
                    // dono — ReleaseHold/Update do tipo novo não
                    // limpam resíduo do velho. Tipo já certo (Build
                    // normal) não passa aqui: gesto intacto.
                    s_ForceReleaseMethod.Invoke(button, null);
                    s_KindField.SetValue(button, expected);
                }
                s_VisualField.SetValue(button, visual);
                s_BackgroundField.SetValue(button, background);
                s_IconField.SetValue(button, icon);
                s_LastCrouchField.SetValue(
                    button, HudInputBridge.CrouchToggled);
                s_LastSprintField.SetValue(
                    button, HudInputBridge.SprintHeld);
                s_LastSprintExhaustedField.SetValue(
                    button, HudInputBridge.SprintExhausted);
                s_RefreshVisualMethod.Invoke(button, null);
            }
            catch (Exception)
            {
                // Fail-soft: ver resumo. O próximo Build tenta de novo
                // (cache de membros já resolvido; SetValue que falhou
                // uma vez não é estado p/ guardar).
            }
        }

        /// <summary>Conjunto reaproveitável: container, botões e
        /// Visual/Icon como RectTransform, cada botão com o produtor
        /// (ActionButton), a área circular de toque, o fundo do
        /// Visual e o Icon que o sync do FireOrFist escreve — sem
        /// fundo o disco some e o RefreshVisual do ActionButton
        /// (referência privada morta) nunca mais mostra pressionado/
        /// ativo, e Visual/Icon sem RectTransform quebra a geometria
        /// que a personalização move/redimensiona. Componente
        /// desabilitado conta como
        /// presente (personalização aberta desliga ActionButton/
        /// gate e religa ao fechar; reconstruir aqui religaria o
        /// input atrás do editor e trocaria as referências dela).
        /// O tipo (FireHold etc.) e as referências privadas do
        /// ActionButton não entram aqui: são religados na cura do
        /// Build (RebindActionButton), sem reconstruir o conjunto.</summary>
        private static bool IsCompleteActionButtons(Transform container)
        {
            if (!(container is RectTransform))
                return false;
            foreach (string buttonName in ButtonNames)
                if (FirstCompleteChild(container, buttonName,
                        IsCompleteButton) == null)
                    return false;
            return true;
        }

        // Completude recursiva por QUALQUER filho direto homônimo,
        // não só o primeiro (o que Find enxerga): primeira cópia
        // quebrada com duplicata completa depois dela é conjunto
        // reaproveitável, não parcial p/ reconstruir do zero.
        private static bool IsCompleteButton(Transform button)
        {
            return button is RectTransform &&
                button.GetComponent<ActionButton>() != null &&
                button.GetComponent<CircularHitImage>() != null &&
                FirstCompleteChild(button, "Visual",
                    IsCompleteVisual) != null;
        }

        private static bool IsCompleteVisual(Transform visual)
        {
            return visual is RectTransform &&
                visual.GetComponent<Image>() != null &&
                FirstCompleteChild(visual, "Icon",
                    IsCompleteIcon) != null;
        }

        private static bool IsCompleteIcon(Transform icon)
        {
            return icon is RectTransform &&
                icon.GetComponent<Image>() != null;
        }

        private static Transform FirstCompleteChild(Transform parent,
            string childName, Func<Transform, bool> isComplete)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == childName && isComplete(child))
                    return child;
            }
            return null;
        }

        /// <summary>Primeira cópia COMPLETA com o nome (com a
        /// primeira íntegra, é a mesma que Find/personalização
        /// enxergam, como antes); as demais homônimas são
        /// destruídas p/ não disputarem o mesmo dedo/hold —
        /// inclusive uma primeira quebrada na frente da completa,
        /// que era o que condenava o conjunto à reconstrução.
        /// Chamar só com cópia completa garantida (conjunto
        /// completo); sem nenhuma, fica a primeira pelo nome.</summary>
        private static Transform KeepFirstCompleteChild(
            Transform parent, string childName,
            Func<Transform, bool> isComplete)
        {
            Transform keep = FirstCompleteChild(
                parent, childName, isComplete);
            var duplicates = new List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name != childName)
                    continue;
                if (keep == null)
                    keep = child;
                else if (child != keep)
                    duplicates.Add(child);
            }
            foreach (Transform duplicate in duplicates)
                UnityEngine.Object.DestroyImmediate(duplicate.gameObject);
            return keep;
        }

        /// <summary>Primeiro componente do tipo; duplicatas são
        /// destruídas (ver Build: ActionButton duplicado dobra o
        /// giro do tiro-joystick, gate/guarda duplicados disputam o
        /// hold/reset). Retorna null se não houver nenhum.</summary>
        private static T KeepFirstComponent<T>(GameObject gameObject)
            where T : Component
        {
            T[] components = gameObject.GetComponents<T>();
            for (int i = 1; i < components.Length; i++)
                UnityEngine.Object.DestroyImmediate(components[i]);
            return components.Length > 0 ? components[0] : null;
        }

        /// <summary>Graphic que não é o mantido no mesmo GameObject
        /// (ver Build): no botão, um Image/Text/RawImage ao lado do
        /// CircularHitImage renderiza quadrado e rouba toque nos
        /// cantos; no Visual/Icon, renderiza por cima do fundo/
        /// ícone congelado; no container (keep null), qualquer
        /// gráfico cobre os botões/vãos. Só Image era conferido:
        /// Text/RawImage passavam.</summary>
        private static void DestroyForeignGraphics(
            GameObject gameObject, Graphic keep)
        {
            foreach (Graphic graphic in
                     gameObject.GetComponents<Graphic>())
                if (graphic != keep)
                    UnityEngine.Object.DestroyImmediate(graphic);
        }

        /// <summary>Filho direto estranho (não é peça mantida) com
        /// gráfico, Canvas ou handler de ponteiro na subárvore
        /// (ver Build): renderiza por cima/rouba toque do conjunto.
        /// Filho vazio/inofensivo fica — só o que disputa desenho
        /// ou dedo sai, com o objeto inteiro.</summary>
        private static void DestroyForeignChildren(Transform parent,
            List<Transform> kept)
        {
            var foreign = new List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (kept.Contains(child))
                    continue;
                if (child.GetComponentInChildren<Graphic>(true) != null ||
                    child.GetComponentInChildren<Canvas>(true) != null ||
                    child.GetComponentInChildren<
                        IPointerDownHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IPointerUpHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IPointerClickHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IPointerEnterHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IPointerExitHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IBeginDragHandler>(true) != null ||
                    child.GetComponentInChildren<IDragHandler>(true) != null ||
                    child.GetComponentInChildren<
                        IEndDragHandler>(true) != null ||
                    child.GetComponentInChildren<IScrollHandler>(true) != null ||
                    child.GetComponentInChildren<IDropHandler>(true) != null ||
                    child.GetComponentInChildren<EventTrigger>(true) != null)
                    foreign.Add(child);
            }
            foreach (Transform child in foreign)
                if (child != null)
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
        }

        /// <summary>Container ActionButtons aninhado sob a raiz (ver
        /// Build): o conjunto legítimo é filho DIRETO da raiz; cópia
        /// dentro dele ou de outro módulo é duplicata que a varredura
        /// dos filhos diretos não via. Destruir de fora p/ dentro é
        /// seguro: cópia dentro de cópia já morreu com o pai
        /// (fake-null) quando a vez dela chega.</summary>
        private static void DestroyNestedActionButtons(Transform root)
        {
            var nested = new List<Transform>();
            foreach (Transform node in
                     root.GetComponentsInChildren<Transform>(true))
                if (node != root && node.parent != root &&
                    node.name == "ActionButtons")
                    nested.Add(node);
            foreach (Transform node in nested)
                if (node != null)
                    UnityEngine.Object.DestroyImmediate(node.gameObject);
        }

        /// <summary>Cópia renomeada/clonada do conjunto sob a raiz
        /// (ver Build): sem o nome canônico ela escapava da
        /// varredura de containers/aninhados e renderizava/
        /// disputava toque ao lado do conjunto bom, com gate
        /// próprio religando FireHeld — fantasma que nenhum
        /// rebuild removia. Reconhecimento pela estrutura, fora
        /// da cópia mantida: objeto com ActionButton (botão avulso
        /// clonado) ou container com 2+ filhos-botão (nome
        /// canônico ou produtor), ou com guarda + 1 filho-botão
        /// (parcial clonado). Só a cópia mais externa morre, com o
        /// objeto inteiro; ancestral da mantida e a própria raiz
        /// nunca são candidatos (wrapper de outro módulo com um
        /// botão avulso dentro perde só o botão, não o módulo).
        /// Guarda/trava/sync avulsos fora da mantida morrem como
        /// componente: trava avulsa recebia o toque por borbulha
        /// dos filhos e disputava o hold, guarda avulso resetava
        /// input por conta própria. Destruir cópia no meio de um
        /// gesto corta o hold (OnDisable dela): fail-closed,
        /// igual às demais duplicatas, e o cooldown retido da
        /// trava mantida segue barrando o soco duplicado.</summary>
        private static void DestroyRenamedActionButtonCopies(
            Transform root, Transform existing)
        {
            var copies = new List<Transform>();
            foreach (Transform node in
                     root.GetComponentsInChildren<Transform>(true))
            {
                if (node == root ||
                    (existing != null &&
                     (node.IsChildOf(existing) ||
                      existing.IsChildOf(node))))
                    continue;
                if (!IsActionButtonCopy(node))
                    continue;
                bool insideCopy = false;
                foreach (Transform copy in copies)
                    if (node.IsChildOf(copy))
                        insideCopy = true;
                if (!insideCopy)
                    copies.Add(node);
            }
            foreach (Transform copy in copies)
                if (copy != null)
                    UnityEngine.Object.DestroyImmediate(copy.gameObject);
            foreach (ActionButtonsStateGuard guard in
                     root.GetComponentsInChildren<
                         ActionButtonsStateGuard>(true))
                if (existing == null ||
                    !guard.transform.IsChildOf(existing))
                    UnityEngine.Object.DestroyImmediate(guard);
            foreach (UnarmedPunchGate gate in
                     root.GetComponentsInChildren<UnarmedPunchGate>(true))
                if (existing == null ||
                    !gate.transform.IsChildOf(existing))
                    UnityEngine.Object.DestroyImmediate(gate);
            foreach (FireButtonIconSync sync in
                     root.GetComponentsInChildren<
                         FireButtonIconSync>(true))
                if (existing == null ||
                    !sync.transform.IsChildOf(existing))
                    UnityEngine.Object.DestroyImmediate(sync);
        }

        private static bool IsActionButtonCopy(Transform node)
        {
            if (node.GetComponent<ActionButton>() != null)
                return true;
            int buttonChildren = 0;
            for (int i = 0; i < node.childCount; i++)
            {
                Transform child = node.GetChild(i);
                if (Array.IndexOf(ButtonNames, child.name) >= 0 ||
                    child.GetComponent<ActionButton>() != null)
                    buttonChildren++;
            }
            return buttonChildren >= 2 ||
                (buttonChildren == 1 &&
                 node.GetComponent<ActionButtonsStateGuard>() != null);
        }

        /// <summary>Cópia do conjunto FORA da raiz (ver Build): as
        /// varreduras acima só enxergam a subárvore da raiz, então
        /// um clone irmão dela no canvas (ou sob outro módulo, ou
        /// DontDestroyOnLoad) renderizava/disputava toque ao lado
        /// do conjunto bom, com gate próprio religando FireHeld —
        /// fantasma que nenhum rebuild removia. Só este módulo
        /// cria ActionButton/gate/guarda/sync (contrato: UMA
        /// cópia viva), então produtor fora da raiz e fora do
        /// conjunto mantido é cópia: sobe até o container dela
        /// (nome canônico ou estrutura) e destrói o objeto
        /// inteiro, inativo inclusive (ativar depois ressuscitaria
        /// o fantasma). Nunca sobe a ancestral da raiz nem do
        /// mantido: clone solto direto no canvas não leva o
        /// canvas (e o conjunto bom) junto. Gate/guarda/sync
        /// avulsos fora da raiz (clone já sem ActionButton) morrem
        /// como componente, idem DestroyRenamedActionButtonCopies.
        /// Destruir no meio de um gesto corta o hold (OnDisable da
        /// cópia): fail-closed, igual às demais duplicatas; o
        /// cooldown retido da trava mantida segue barrando o soco
        /// duplicado. Build reentrante vindo de OnDestroy da cópia
        /// vira pedido pendente (s_BuildInProgress), sem enxergar
        /// a varredura pela metade.</summary>
        private static void DestroyActionButtonCopiesOutsideRoot(
            Transform root, Transform existing)
        {
            var copies = new List<Transform>();
            foreach (ActionButton button in
                     UnityEngine.Object.FindObjectsByType<ActionButton>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (button == null)
                    continue;
                Transform node = button.transform;
                if (node.IsChildOf(root) ||
                    (existing != null && node.IsChildOf(existing)))
                    continue;
                Transform copy = node;
                while (copy.parent != null &&
                       copy.parent != root &&
                       !root.IsChildOf(copy.parent) &&
                       (existing == null ||
                        !existing.IsChildOf(copy.parent)) &&
                       (copy.parent.name == "ActionButtons" ||
                        IsActionButtonCopy(copy.parent)))
                    copy = copy.parent;
                bool insideCopy = false;
                foreach (Transform kept in copies)
                    if (copy.IsChildOf(kept))
                        insideCopy = true;
                if (!insideCopy)
                    copies.Add(copy);
            }
            foreach (Transform copy in copies)
                if (copy != null)
                    UnityEngine.Object.DestroyImmediate(copy.gameObject);
            foreach (ActionButtonsStateGuard guard in
                     UnityEngine.Object.FindObjectsByType<
                         ActionButtonsStateGuard>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (guard != null && !guard.transform.IsChildOf(root))
                    UnityEngine.Object.DestroyImmediate(guard);
            foreach (UnarmedPunchGate gate in
                     UnityEngine.Object.FindObjectsByType<
                         UnarmedPunchGate>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (gate != null && !gate.transform.IsChildOf(root))
                    UnityEngine.Object.DestroyImmediate(gate);
            foreach (FireButtonIconSync sync in
                     UnityEngine.Object.FindObjectsByType<
                         FireButtonIconSync>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (sync != null && !sync.transform.IsChildOf(root))
                    UnityEngine.Object.DestroyImmediate(sync);
        }

        /// <summary>Ordem de irmãos atirar&lt;agachar&lt;correr&lt;
        /// pular (ButtonNames, ver cabeçalho) só se estiver errada:
        /// rebuild normal não reordena nada nem mexe em gesto/layout.
        /// SetAsLastSibling na ordem deixa os quatro no fim do
        /// container, na sequência certa; filho estranho que houver
        /// fica atrás do conjunto, como na montagem original (o
        /// container só tinha os quatro).</summary>
        private static void RestoreButtonSiblingOrder(
            List<Transform> buttons)
        {
            for (int i = 1; i < buttons.Count; i++)
                if (buttons[i].GetSiblingIndex() <
                    buttons[i - 1].GetSiblingIndex())
                {
                    foreach (Transform button in buttons)
                        button.SetAsLastSibling();
                    return;
                }
        }

        /// <summary>Componente certo no GameObject errado dentro do
        /// conjunto (ver Build): guarda só no container, trava/sync
        /// só no FireButton, ActionButton só nos quatro botões.
        /// Gate/sync/guarda avulsos morrem como componente (não têm
        /// gráfico); ActionButton avulso morre com o objeto (a cópia
        /// renderiza disco/ícone próprios), exceto se o objeto é
        /// peça mantida ou ancestral dela — aí só o componente, p/
        /// não levar o conjunto junto. As cópias certas já foram
        /// deduplicadas pelo Build antes daqui; isto só pega as de
        /// fora do lugar.</summary>
        private static void DestroyMisplacedComponents(
            Transform container, List<Transform> buttons)
        {
            Transform fire = buttons[0]; // ButtonNames[0] = FireButton
            foreach (ActionButtonsStateGuard guard in
                     container.GetComponentsInChildren<
                         ActionButtonsStateGuard>(true))
                if (guard.transform != container)
                    UnityEngine.Object.DestroyImmediate(guard);
            foreach (UnarmedPunchGate gate in
                     container.GetComponentsInChildren<
                         UnarmedPunchGate>(true))
                if (gate.transform != fire)
                    UnityEngine.Object.DestroyImmediate(gate);
            foreach (FireButtonIconSync sync in
                     container.GetComponentsInChildren<
                         FireButtonIconSync>(true))
                if (sync.transform != fire)
                    UnityEngine.Object.DestroyImmediate(sync);
            var misplaced = new List<ActionButton>();
            foreach (ActionButton button in
                     container.GetComponentsInChildren<ActionButton>(true))
                if (!buttons.Contains(button.transform))
                    misplaced.Add(button);
            foreach (ActionButton button in misplaced)
            {
                if (button == null)
                    continue; // já morreu com uma cópia ancestral
                Transform host = button.transform;
                // Protegido: container, botão mantido, Visual/Icon
                // dele e ancestral de botão mantido (wrapper) — nesses
                // só o componente morre. Cópia avulsa (inclusive filho
                // estranho de um botão) morre com o objeto.
                bool keptOrAncestor = host == container ||
                    buttons.Contains(host) ||
                    (host.name == "Visual" &&
                     buttons.Contains(host.parent)) ||
                    (host.name == "Icon" && host.parent != null &&
                     host.parent.name == "Visual" &&
                     buttons.Contains(host.parent.parent));
                foreach (Transform kept in buttons)
                    for (Transform node = kept; node != null && !keptOrAncestor;
                         node = node.parent)
                        keptOrAncestor = node == host;
                if (keptOrAncestor)
                    UnityEngine.Object.DestroyImmediate(button);
                else
                    UnityEngine.Object.DestroyImmediate(host.gameObject);
            }
        }

        /// <summary>Trava do soco DEPOIS do ActionButton no mesmo
        /// GameObject: a ordem dos componentes é a ordem de despacho
        /// dos handlers de ponteiro, e a trava depende dela nos dois
        /// sentidos (no Down, só arma vendo o hold que o ActionButton
        /// acabou de ligar; no Up/EndDrag, re-liga depois de ele
        /// soltar, sem vão amostrável). Gate antes do botão não
        /// rastreava o toque fresco nem re-ligava no soltar: 1 soco
        /// por toque virava soco repetido ao re-tocar. Recolocar =
        /// destruir e readicionar no fim (o AddComponent entra depois
        /// de todos, como na montagem normal); o gate novo nasce em
        /// quarentena se houver hold sem dedo rastreado (OnEnable
        /// dele) e o OnDisable do velho só corta o hold se ele tinha
        /// gesto/trava — estado já quebrado pela ordem errada, corte
        /// fail-closed e o próximo toque fresco soca normal. Gate
        /// DESABILITADO não é mexido: quem desliga é a personalização
        /// (ela guarda a referência p/ religar ao fechar; destruir
        /// trocaria a referência e o gate novo nasceria ligado com o
        /// editor aberto) — um Build depois do fechar, já habilitado,
        /// cura a ordem. Duplicatas (gate ou botão) já foram
        /// removidas pelo Build (KeepFirstComponent) antes daqui;
        /// as checagens de contagem abaixo são só a rede p/ quem
        /// chamar fora desse caminho.</summary>
        private static void EnsureGateAfterActionButton(
            GameObject fireObject, UnarmedPunchGate gate)
        {
            if (!gate.enabled)
                return;
            if (fireObject.GetComponents<UnarmedPunchGate>().Length != 1)
                return;
            ActionButton[] buttons =
                fireObject.GetComponents<ActionButton>();
            if (buttons.Length != 1)
                return;
            Component[] components = fireObject.GetComponents<Component>();
            int gateIndex = Array.IndexOf(components, gate);
            int buttonIndex = Array.IndexOf(components, buttons[0]);
            if (buttonIndex < 0 || gateIndex > buttonIndex)
                return;
            UnityEngine.Object.DestroyImmediate(gate);
            fireObject.AddComponent<UnarmedPunchGate>();
        }
    }

    /// <summary>
    /// Ícone do FireButton segue o slot: desarmado/punho
    /// (SelectedSlot == 4, sentinela SlotUnarmed) mostra o punho —
    /// o botão soca, não atira — e qualquer outro slot mostra o
    /// projétil (slot 3 = arma; slots de item 0–2 mantêm o projétil
    /// de antes, pois neles o botão nem soca nem dispara item).
    /// Só visual: lê SelectedSlot e escreve m_Icon.sprite na troca
    /// armado↔punho; não toca FireHeld, no gate de soco (0,65s) nem
    /// no tiro-joystick. Sem evento de troca de slot no bridge, o
    /// LateUpdate confere por frame o estado armado e a identidade
    /// do sprite exibido contra o FireOrFist (cache hit do Prewarm
    /// do Build: sem alocação nem rasterização) e só atribui quando
    /// algo diverge — troca de slot, sprite trocado por fora ou
    /// cache destruído se autocorrige em vez de esperar a próxima
    /// troca punho↔arma. LateUpdate (e não Update): o toque no slot
    /// é despachado no Update do EventSystem, sem ordem garantida
    /// contra um Update daqui — no Update o ícone podia ficar um
    /// frame atrasado atrás do slot já trocado (punho selecionado,
    /// projétil ainda desenhado); no LateUpdate toda troca do
    /// quadro já aconteceu e o ícone certo entra no mesmo render.
    /// O m_Icon é o Image do
    /// filho estável "Visual/Icon" criado pelo ActionButton.Create
    /// (o campo homônimo lá é privado; é o mesmo componente).
    /// </summary>
    internal sealed class FireButtonIconSync : MonoBehaviour
    {
        // Sentinela desarmado do HudInputBridge.SelectedSlot (mesmo
        // valor do UnarmedPunchGate abaixo).
        private const int SlotUnarmed = 4;

        private Image m_Icon;
        private bool m_LastArmed;
        // Buffer reutilizado p/ conferir Graphic duplicado no Icon
        // sem alocar por frame (GetComponents com lista pré-alocada).
        private readonly List<Graphic> m_IconGraphics =
            new List<Graphic>();

        /// <summary>Armado p/ fins de ícone: tudo menos o punho (4).</summary>
        internal static bool Armed =>
            HudInputBridge.SelectedSlot != SlotUnarmed;

        private void Awake()
        {
            m_LastArmed = Armed;
            SyncIcon(m_LastArmed);
        }

        private void OnEnable()
        {
            // HUD reativado após troca de slot com ele oculto: o
            // ícone já volta certo, sem esperar o próximo LateUpdate.
            // Atualizar m_LastArmed junto: sem isto o LateUpdate
            // seguinte refazia a sincronização à toa.
            m_LastArmed = Armed;
            SyncIcon(m_LastArmed);
        }

        private void LateUpdate()
        {
            bool armed = Armed;
            // Estado igual E sprite exibido já é o do FireOrFist:
            // nada a fazer. Conferir a identidade (e não só o
            // estado) autocorrige sprite trocado por fora ou cache
            // destruído sem depender de nova troca de slot; o
            // FireOrFist aqui é cache hit do Prewarm, sem alocação.
            // Idem ícone em cache reparenteado p/ fora do Visual/
            // Icon (escrever nele deixava o ícone de verdade
            // congelado), desabilitado, com raycast (canto quadrado
            // roubando a câmera), com Graphic duplicado por cima
            // (sprite congelado sobre o certo), Visual/Icon
            // desativado (ícone invisível com enabled certo) ou
            // tipo/material/preserveAspect fora do canônico do
            // Create (invisível/deformado idem): qualquer um cai
            // no SyncIcon, que religa/limpa/re-busca no mesmo
            // quadro — sem esperar o próximo Build curar.
            if (m_Icon != null && armed == m_LastArmed &&
                m_Icon.sprite == ActionButtonIcons.FireOrFist(armed) &&
                m_Icon.enabled && !m_Icon.raycastTarget &&
                m_Icon.type == Image.Type.Simple &&
                m_Icon.material == null && m_Icon.preserveAspect &&
                m_Icon.gameObject.activeSelf &&
                IsCachedIconInPlace() &&
                m_Icon.transform.parent.gameObject.activeSelf &&
                HasSingleIconGraphic())
                return;
            m_LastArmed = armed;
            SyncIcon(armed);
        }

        /// <summary>Ícone em cache ainda é o Visual/Icon deste botão
        /// (não foi reparenteado/trocado por fora).</summary>
        private bool IsCachedIconInPlace()
        {
            Transform parent = m_Icon.transform.parent;
            return parent != null && parent.name == "Visual" &&
                parent.parent == transform;
        }

        private bool HasSingleIconGraphic()
        {
            m_Icon.gameObject.GetComponents(m_IconGraphics);
            return m_IconGraphics.Count == 1 &&
                m_IconGraphics[0] == m_Icon;
        }

        private void SyncIcon(bool armed)
        {
            if (m_Icon != null && !IsCachedIconInPlace())
                m_Icon = null; // reparenteado: re-buscar o de verdade
            if (m_Icon == null)
            {
                Transform icon = transform.Find("Visual/Icon");
                if (icon != null)
                    m_Icon = icon.GetComponent<Image>();
                if (m_Icon == null)
                    return; // sem ícone montado: LateUpdate tenta de novo
            }

            // Graphic duplicado no Icon renderiza depois (por cima)
            // com o sprite congelado: fica só o mantido, o que este
            // sync e o ActionButton escrevem. Desabilitado/raycast/
            // inativo/tipo/material/preserveAspect idem Build:
            // defeito, não estado da personalização.
            m_Icon.gameObject.GetComponents(m_IconGraphics);
            foreach (Graphic graphic in m_IconGraphics)
                if (graphic != m_Icon)
                    UnityEngine.Object.DestroyImmediate(graphic);
            m_Icon.enabled = true;
            m_Icon.raycastTarget = false;
            m_Icon.type = Image.Type.Simple;
            m_Icon.material = null;
            m_Icon.preserveAspect = true;
            if (!m_Icon.gameObject.activeSelf)
                m_Icon.gameObject.SetActive(true);
            Transform visual = m_Icon.transform.parent;
            if (visual != null && !visual.gameObject.activeSelf)
                visual.gameObject.SetActive(true);

            Sprite sprite = ActionButtonIcons.FireOrFist(armed);
            if (m_Icon.sprite != sprite)
                m_Icon.sprite = sprite;
        }
    }

    /// <summary>
    /// Frente SOCO sem disparo duplo: desarmado (SelectedSlot == 4, o
    /// sentinela SlotUnarmed), 1 soco por toque com cooldown alinhado à
    /// duração do golpe (~0,65s), sem quebrar o segurar/arrastar p/
    /// girar a câmera e sem tocar no tiro armado.
    ///
    /// Por que uma TRAVA (latch) e não pulsar FireHeld: a integração só
    /// dispara na borda de subida de FireHeld, mas o mesmo bool sustenta
    /// o arrastar-câmera do botão (ActionButton.OnDrag/Update tratam
    /// FireHeld falso com dedo abaixado como corte externo e soltam o
    /// giro). Pulsar falso logo após o soco matava o giro; deixar o
    /// bool seguir o dedo permitia soltar e re-tocar aos ~0,5s
    /// (cooldown antigo do WeaponController) e reiniciar o golpe no
    /// meio da animação — o disparo duplo. A trava mantém FireHeld
    /// ligado por PunchCooldownSeconds a partir do toque que socou,
    /// mesmo se o dedo levantar: sem borda de descida não há borda de
    /// subida nova, então re-toque dentro da janela (ou segurar além
    /// dela) não gera 2º soco — só soltar e tocar de novo depois da
    /// janela soca outra vez. O re-ligar no PointerUp/EndDrag é
    /// síncrono no mesmo despacho (componente adicionado depois do
    /// ActionButton), logo nenhum Update amostra o vão.
    ///
    /// Armado/item a trava nem arma, mas o dedo É rastreado (com
    /// FireHeld ligado): sem isto, segurar armado, trocar p/ punho e
    /// encostar um segundo dedo parecia toque fresco e armava a
    /// trava sem borda nova nenhuma. Se o slot sair do desarmado com
    /// a trava segurando FireHeld sem dedo, o Update (ordem -10000,
    /// antes da integração) solta o bool e encerra a trava; com dedo
    /// abaixado não mexe — combinado segue ligado e nenhuma borda
    /// nova nasce na troca punho↔arma. Reset externo (morte/menu/
    /// perda do toque zera FireHeld) também encerra a trava, p/ o
    /// próximo toque fresco funcionar.
    ///
    /// Transição item→punho com o dedo já segurado: a borda
    /// combinada da integração (slot 3/4 + FireHeld) NASCE na troca
    /// — em slot de item (0–2, ou fora de 3/4) o combined era falso
    /// e o soco dispara sem toque novo nenhum. Sem armar a trava
    /// aí, soltar e re-tocar dentro dos 0,65s gerava a 2ª borda e
    /// reiniciava o golpe, igual ao re-toque que a trava existe
    /// p/ barrar. O Update (-10000, antes da integração amostrar)
    /// detecta a transição p/ o punho vindo de fora de 3/4 com
    /// dedo rastreado e arma a trava ancorada neste quadro, o
    /// mesmo do soco. Armado→punho NÃO arma: o combined já era
    /// verdadeiro, soco nenhum nasceu na troca e armar só comeria
    /// o primeiro soco legítimo ao soltar/re-tocar. Hold em
    /// quarentena (sem dedo rastreado ao habilitar) também não
    /// arma: o vencimento da trava soltaria FireHeld com o dedo
    /// alheio ainda abaixado. Soltar no mesmo lote de eventos da
    /// troca, antes deste Update, não soca nem arma (a integração
    /// amostra slot punho já sem hold) — coerente.
    ///
    /// Corrida: socar cancela o correr no toque e a trava mantém
    /// SprintHeld desligado durante a janela (mesma regra de nível da
    /// integração p/ FireHeld no slot desarmado, agora cobrindo
    /// também o trecho sem dedo). Time.time (não unscaled) p/ alinhar
    /// com o cooldown/clipe do WeaponController; o prazo é ancorado
    /// no primeiro Update após o toque (o quadro em que a integração
    /// amostra a borda e o soco dispara), não no PointerDown — num
    /// hitch entre o despacho do toque e essa amostragem, ancorar no
    /// Down vencia a trava antes dos 0,65s do golpe de verdade.
    ///
    /// Sem pointer preso nem fresh fantasma: só entra dedo esquerdo
    /// com FireHeld ligado (toque bloqueado não rastreia) e só
    /// Up/EndDrag de dedo rastreado re-liga o hold (avulso/tardio é
    /// inerte). O fim da trava (vencimento/troca de slot) NÃO limpa
    /// m_Pointers: dedo que segue abaixado continua contado, senão
    /// um segundo dedo encostando depois do vencimento (primeiro
    /// ainda segurando, FireHeld nunca caiu, soco nenhum novo)
    /// parecia fresco e rearmava a trava, estendendo o cooldown e
    /// segurando FireHeld fantasma ao soltar os dois. Resíduo sem
    /// gesto é limpo quando o Update vê FireHeld falso (todos os
    /// dedos levantaram ou reset externo; Up perdido é removido
    /// pelo aviso sintético do poll do ActionButton) e no disable.
    /// A identidade rastreada é a
    /// mesma do ActionButton (pointerId + botão esquerdo +
    /// dispositivo + natureza/touchId do evento estendido, com
    /// touchId 0 sem armar HasTouchId): Up/EndDrag direito/meio ou
    /// de outro dispositivo/touchId com o mesmo pointerId (mouse =
    /// -1) é inerte aqui igual lá — antes ele removia o dedo da
    /// trava e re-ligava/encerrava o hold com o dedo legítimo ainda
    /// abaixado. Evento sintético sem estendido (aviso do poll do
    /// ActionButton p/ Up perdido) só passa pelo pointerId+esquerdo,
    /// espelho do IsFirePointerEvent sem watch.
    ///
    /// Disable/enable sem fantasma: desabilitar a trava com gesto em
    /// curso (dedo rastreado ou latch ativo) encerra o hold junto —
    /// antes, com dedo abaixado, o OnDisable esquecia dedos/latch mas
    /// deixava FireHeld ligado; ao reabilitar, um segundo dedo (após
    /// troca p/ punho) parecia fresco e armava a trava sem borda de
    /// subida nenhuma, segurando FireHeld fantasma ao soltar. E
    /// habilitar já com FireHeld ligado sem dedo rastreado (hold de
    /// gesto que a trava não viu nascer) põe esse hold em quarentena:
    /// o próximo toque é rastreado, mas não arma a trava — sem borda
    /// nova observada, armar só estenderia o hold além do soltar. A
    /// quarentena cai quando FireHeld é visto desligado (Update, ou
    /// soltar do último dedo rastreado já sem hold); toque fresco
    /// depois disso soca e arma normal. No caminho normal (Build/
    /// rebuild/personalização) o hold já nasce desligado ou é zerado
    /// pelo reset, então nada muda p/ tiro-joystick nem p/ o soco.
    ///
    /// Bloqueio no despacho (morto/menu/HUD inoperável, espelho do
    /// IsFireGestureBlocked do ActionButton): a trava não arma em
    /// toque bloqueado nem re-liga FireHeld num Up/EndDrag tardio
    /// dentro da janela — sem isto, socar, morrer/abrir menu com o
    /// dedo abaixado (ForceRelease zera o hold e esquece o dedo lá,
    /// mas o id segue rastreado aqui até o próximo Update -10000) e
    /// levantar o dedo no mesmo quadro re-ligava o hold morto/no
    /// menu, borda de subida fantasma que a integração podia
    /// amostrar ainda neste quadro, antes do LateUpdate de limpeza
    /// do ActionButton. Bloqueado no soltar encerra a trava sem
    /// re-ligar (o reset de morte/menu já faria isso no quadro
    /// seguinte; aqui só antecipa p/ o próprio despacho). Predicado
    /// que lançar lê como bloqueado (fail-closed, como o
    /// CurrentBlockKind do ActionButtonsStateGuard): exceção no
    /// despacho de ponteiro não pode vazar nem deixar latch p/ trás.
    /// Bloqueio em NÍVEL também corta aqui, no Update (ordem
    /// -10000, antes do guarda -1000 e da integração): gesto
    /// rastreado ou trava ativa com morte/menu/HUD inoperável
    /// encerra dedo/trava/hold já neste quadro, armado/item/punho
    /// igual — sem depender de guarda/ActionButton estarem vivos
    /// p/ zerar a ponte. Sem isto, com os dois fora, a trava
    /// segurava FireHeld atrás do menu e fechar o menu dentro da
    /// janela religava a borda combinada da integração (soco/tiro
    /// fantasma sem toque novo); com eles vivos é só antecipação
    /// redundante, mesma semântica de gesto encerrado que exige
    /// levantar e tocar de novo. Hold sem dedo rastreado e sem
    /// trava (alheio/teste) não é tocado.
    ///
    /// Toque fresco BLOQUEADO com hold já ligado por fora que
    /// desbloqueia antes do próximo Update: a borda combinada
    /// nasce no desbloqueio (a integração amostra punho+hold+
    /// permitido pela primeira vez) e o soco dispara — mas a
    /// trava não tinha armado no Down (bloqueado) nem arma por
    /// transição de slot (slot não mudou), então soltar e
    /// re-tocar dentro dos 0,65s gerava a 2ª borda. O Down
    /// bloqueado fica pendente (m_BlockedDownPending) e o
    /// primeiro Update já desbloqueado arma a trava ancorada
    /// nele, o quadro do soco, se o slot for o punho; slot
    /// armado/item nesse Update consome a pendência sem armar
    /// (a borda que nasceu foi a do tiro/item, e armado→punho
    /// depois não soca). Bloqueio que dura até um Update não
    /// passa por aqui: o corte em nível acima encerra o gesto.
    ///
    /// Cancelar a trava NÃO apaga o cooldown: equipar arma/item
    /// sem dedo solta o hold artificial (p/ não atirar sozinho) e
    /// soltar o último dedo já fora do punho encerra a trava sem
    /// re-ligar (trava ativa sem dedo pressupõe hold sustentado;
    /// ativa com hold caído deixava o re-toque no mesmo lote criar
    /// a borda nova fora da supressão), mas voltar ao punho e
    /// re-tocar dentro dos 0,65s criava
    /// borda nova e reiniciava o golpe — o mesmo soco duplicado,
    /// via troca de slot. O prazo fica retido
    /// (s_PunchCooldownUntil) e toque fresco no punho, transição
    /// item→punho com dedo segurado ou desbloqueio com pendência
    /// antes dele têm o hold derrubado no próprio despacho/
    /// Update -10000, antes de a integração amostrar a borda
    /// (gesto encerrado, exige re-toque após o prazo — sem hold
    /// não há como arrastar sem socar, pois é o mesmo bool).
    /// Armado/item dentro do prazo seguem normais: só o soco
    /// espera. Morte limpa o prazo retido (vida nova, animação
    /// nova); menu/HUD inoperável não, o golpe segue o relógio
    /// do jogo.
    ///
    /// O prazo retido é ESTÁTICO, não da instância (mesmo motivo
    /// da pendência estática do ActionButtonsStateGuard):
    /// destruir/recriar a trava dentro dos 0,65s — rebuild do
    /// conjunto, cura de ordem do Build (destrói e readiciona o
    /// gate), cópia clonada que socou e foi destruída na
    /// varredura — nascia com prazo zerado e o re-toque imediato
    /// criava a 2ª borda e reiniciava o golpe, exatamente o soco
    /// duplicado que o prazo existe p/ barrar; o corte externo
    /// do hold no OnDestroy da instância velha não deixava
    /// resíduo nenhum p/ a nova barrar. Com o prazo estático, a
    /// instância sucessora suprime o re-toque até ele vencer.
    /// Morte observada no Update ou já no OnEnable (religar
    /// morto/sem jogador) limpa o prazo; morte+respawn sem
    /// nenhuma trava viva no meio deixa no máximo o resto da
    /// janela suprimindo o 1º soco (fail-closed, ≤0,65s).
    /// Resíduo de sessão anterior sem domain reload (Time.time
    /// reinicia e o prazo velho ficaria no futuro distante) é
    /// descartado pelo teto de PunchCooldownActive: prazo
    /// legítimo nunca está a mais de 0,65s no futuro.
    ///
    /// Corte externo APÓS o re-ligar da trava: soco, dedo levanta,
    /// a trava re-liga FireHeld (latch sem dedo) e um corte externo
    /// derruba o hold — pelo NÍVEL, o re-toque fresco que re-liga
    /// no mesmo lote de eventos (antes do Update -10000 limpar a
    /// trava) parecia o mesmo hold contínuo do latch, não caía na
    /// supressão do Down (que exigia trava inativa) e a borda de
    /// subida nova gerava o 2º soco dentro dos 0,65s. O carimbo
    /// HudInputBridge.FireHeldTransitionSequence fecha isso: a
    /// trava guarda a sequência da época contabilizada do hold
    /// (m_AccountedFireSequence, atualizado em todo Down/Up/Update
    /// que ela testemunha ou escreve, inclusive o próprio
    /// re-ligar) e sequência diferente com FireHeld ligado, slot
    /// punho e cooldown ativo prova corte-e-religar entre as
    /// amostras — época nova, derrubada no próprio Down ou no
    /// Update -10000, antes de a integração amostrar a borda,
    /// mantido só o prazo retido. Hold contínuo de verdade não
    /// muda a sequência: 1º soco, segurar/arrastar p/ girar a
    /// câmera e re-toque sobre o latch vivo seguem intactos;
    /// armado/item idem (época nova fora do punho é só adotada
    /// como contabilizada, nunca derrubada, e a troca armado→punho
    /// com o dedo segurado continua sem borda nem corte). O
    /// carimbo da época do soco também é ESTÁTICO
    /// (s_PunchHoldSequence, mesmo motivo do prazo): instância
    /// sucessora que nasce já com o hold religado por fora dentro
    /// do cooldown reconhece a época estranha no OnEnable e
    /// derruba; época igual é o hold contínuo do 1º soco e fica.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    internal sealed class UnarmedPunchGate : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IEndDragHandler
    {
        // Sentinela desarmado do HudInputBridge.SelectedSlot (mesmo
        // valor de WeaponHudUpdater/HealthInventoryUpdater.SlotUnarmed
        // e do k_SlotUnarmed da integração).
        private const int SlotUnarmed = 4;
        // Slot da arma (k_SlotWeapon da integração): junto com o
        // punho, é um dos dois slots em que a borda combinada
        // (slot + FireHeld) pode estar ligada.
        private const int SlotWeapon = 3;

        // Duração do golpe do clipe de soco: re-toque antes disto não
        // reinicia a animação no meio.
        private const float PunchCooldownSeconds = 0.65f;

        // Identidade real de cada dedo rastreado (espelho do
        // FirePointerWatch do ActionButton): pointerId sozinho não
        // identifica o gesto — o do mouse é -1 p/ todo botão e pode
        // colidir entre dispositivos. touchId 0 nunca arma
        // HasTouchId (0 não é touch ID válido; mesmo critério lá).
        private struct PointerIdentity
        {
            public bool IsTouch; // natureza do ponteiro
            public bool HasTouchId;
            public int TouchId;
            public InputDevice Device; // Touchscreen/Mouse/Pen do dedo
        }

        private readonly Dictionary<int, PointerIdentity> m_Pointers =
            new Dictionary<int, PointerIdentity>();
        private bool m_LatchActive;
        private float m_LatchUntil;
        // Prazo do cooldown do último soco, retido mesmo se a
        // trava for cancelada (troca de slot/menu/disable): é ele
        // que barra o re-toque no punho antes dos 0,65s quando o
        // hold já caiu e a trava não segura mais a borda (ver
        // cabeçalho). Provisório no Down, ancorado junto com
        // m_LatchUntil no primeiro Update. ESTÁTICO p/ sobreviver
        // à troca de instância (rebuild/cura de ordem/cópia
        // destruída) dentro da janela — ver cabeçalho.
        private static float s_PunchCooldownUntil =
            float.NegativeInfinity;

        // Cooldown ainda barrando soco novo. O teto descarta
        // resíduo de sessão anterior sem domain reload: prazo
        // legítimo é no máximo PunchCooldownSeconds no futuro
        // (a folga de 1ms cobre o arredondamento de
        // Time.time + 0,65f no mesmo quadro em que foi armado).
        private static bool PunchCooldownActive =>
            Time.time < s_PunchCooldownUntil &&
            s_PunchCooldownUntil - Time.time <=
                PunchCooldownSeconds + 0.001f;

        // Hold ligado sem dedo rastreado ao habilitar (ver cabeçalho):
        // enquanto durar, toque novo não arma a trava.
        private bool m_HoldUntracked;
        // Slot visto no Update anterior, p/ detectar a transição
        // item→punho com dedo segurado (ver cabeçalho). Atualizado
        // em todo caminho do Update e zerado p/ o slot atual no
        // OnEnable: troca de slot com a trava desabilitada não é
        // transição observada e não arma nada ao reabilitar.
        private int m_LastSelectedSlot;
        // Toque fresco bloqueado com hold ligado, aguardando o
        // primeiro Update desbloqueado p/ armar a trava no quadro
        // em que a borda combinada nasce (ver cabeçalho).
        private bool m_BlockedDownPending;
        // Sequência de transições do FireHeld na época que esta
        // trava já contabilizou (ver cabeçalho): toda escrita que
        // ela testemunha no despacho (Down/Up do ActionButton,
        // que roda antes) ou faz ela mesma (re-ligar do latch,
        // cortes) atualiza o carimbo; sequência diferente numa
        // amostra com o hold ligado = corte-e-religar por fora
        // entre as amostras, época nova que o nível sozinho lia
        // como hold contínuo.
        private long m_AccountedFireSequence;
        private bool m_AccountedFireSequenceValid;
        // Carimbo da época do hold do soco (armar/re-ligar da
        // trava), ESTÁTICO p/ a instância sucessora distinguir no
        // OnEnable hold contínuo do 1º soco de hold religado por
        // fora dentro do cooldown (ver cabeçalho). Limpo quando a
        // época termina sem resíduo a barrar (vencimento, troca
        // de slot com a trava ativa, morte); corte externo/
        // bloqueio/disable mantêm, é aí que o religar aparece.
        private static long s_PunchHoldSequence;
        private static bool s_PunchHoldSequenceValid;

        private bool FireSequenceChanged =>
            m_AccountedFireSequenceValid &&
            HudInputBridge.FireHeldTransitionSequence !=
                m_AccountedFireSequence;

        private void AccountFireSequence()
        {
            m_AccountedFireSequence =
                HudInputBridge.FireHeldTransitionSequence;
            m_AccountedFireSequenceValid = true;
        }

        // Época nova do hold dentro do cooldown do soco: derrubar
        // antes de a integração amostrar a borda de subida dela
        // (2º soco), encerrando dedo/trava e mantendo só o prazo
        // retido — mesmo fim do re-toque suprimido no Down.
        private void SuppressRelitPunchEpoch()
        {
            m_LatchActive = false;
            m_Pointers.Clear();
            m_HoldUntracked = false;
            m_BlockedDownPending = false;
            m_LastSelectedSlot = HudInputBridge.SelectedSlot;
            HudInputBridge.FireHeld = false;
            AccountFireSequence();
        }

        private void OnEnable()
        {
            // Religar já morto/sem jogador: o prazo estático é da
            // vida anterior e não espera o 1º soco do respawn
            // (mesma limpeza do Update; predicado que lançar não
            // limpa nem aborta o OnEnable). Antes de qualquer
            // leitura do cooldown/carimbo abaixo, p/ o respawn não
            // ter o 1º soco derrubado como época religada.
            try
            {
                if (ActionButtonsStateGuard.LocalPlayerDeadOrAbsent)
                {
                    s_PunchCooldownUntil = float.NegativeInfinity;
                    s_PunchHoldSequenceValid = false;
                }
            }
            catch (Exception)
            {
            }
            // Instância sucessora nascendo já com hold religado por
            // fora dentro do cooldown (corte externo após o
            // re-ligar da trava anterior + re-toque/religar antes
            // desta instância existir): época diferente da do soco
            // no punho é a borda do 2º soco ainda não amostrada —
            // derrubar já, mantendo o prazo retido. Época igual é
            // o hold contínuo do 1º soco (rebuild no meio dele) e
            // carimbo inválido é hold desconhecido: os dois ficam
            // na quarentena abaixo, sem corte.
            if (HudInputBridge.FireHeld &&
                m_Pointers.Count == 0 &&
                HudInputBridge.SelectedSlot == SlotUnarmed &&
                PunchCooldownActive &&
                s_PunchHoldSequenceValid &&
                HudInputBridge.FireHeldTransitionSequence !=
                    s_PunchHoldSequence)
            {
                HudInputBridge.FireHeld = false;
                m_HoldUntracked = false;
                m_BlockedDownPending = false;
                m_LastSelectedSlot = HudInputBridge.SelectedSlot;
                AccountFireSequence();
                return;
            }
            // FireHeld já ligado sem dedo rastreado = gesto que esta
            // trava não viu nascer (disable/enable no meio do gesto,
            // hold externo): quarentena até o hold ser visto
            // desligado. Com dedo rastreado ou hold desligado, nada.
            m_HoldUntracked = HudInputBridge.FireHeld &&
                m_Pointers.Count == 0;
            m_BlockedDownPending = false;
            m_LastSelectedSlot = HudInputBridge.SelectedSlot;
            AccountFireSequence();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Espelho do ActionButton: só o botão esquerdo/toque conta.
            // Direito/meio registrado aqui (sem hold lá) poluía
            // m_Pointers e o toque legítimo seguinte não era "fresh",
            // deixando a trava sem armar (2 socos dentro do cooldown).
            // Idem toque que não ligou hold nenhum (morto/menu/HUD
            // inoperável): não rastrear, p/ ele não roubar o fresh do
            // próximo toque de verdade nem prender o pointer (sem
            // watch/poll lá, o Up podia nunca chegar) e re-ligar
            // FireHeld fantasma ao soltar. O ActionButton roda antes
            // neste despacho e, em toque bloqueado, ele ForceRelease
            // e NÃO religa o hold; toque legítimo sempre vê FireHeld
            // ligado (ele acabou de ligar, ou já havia dedo/trava).
            // Armado/item com hold ligado também rastreia (sem armar
            // a trava): é o que impede um segundo dedo, após troca
            // p/ punho com o primeiro ainda segurando, de parecer
            // fresco e armar a trava sem borda nova (ver cabeçalho).
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            if (!HudInputBridge.FireHeld)
            {
                // Hold desligado testemunhado (corte externo ou
                // ForceRelease do ActionButton neste despacho):
                // contabilizar a época desligada — o religar que
                // vier depois difere dela e é detectado como época
                // nova, sem perder o corte já visto.
                AccountFireSequence();
                return;
            }

            // Hold em quarentena (ver OnEnable) não é fresco p/ armar:
            // o dedo é rastreado igual, mas sem borda nova observada
            // a trava não nasce dele.
            bool freshTouch = m_Pointers.Count == 0 && !m_HoldUntracked;
            // Toque fresco já bloqueado (hold ligado por fora):
            // pendente p/ o Update armar a trava se desbloquear
            // antes dele e o soco nascer no desbloqueio (ver
            // cabeçalho). Trava já ativa dispensa: ela já protege
            // a janela e a pendência só reancoraria o cooldown.
            bool blockedNow = freshTouch && !m_LatchActive &&
                IsPunchGestureBlocked();
            if (blockedNow)
                m_BlockedDownPending = true;
            // Down repetido com pointerId já rastreado (colisão de
            // outro dispositivo ou id reusado após Up perdido, com a
            // trava ainda ativa) NÃO sobrescreve a identidade: o
            // ActionButton também ignora esse Down (Contains) e o
            // dedo dono continua sendo o primeiro — sobrescrever
            // faria o Up legítimo dele cair no filtro de identidade
            // e prender o pointer até a trava vencer.
            if (!m_Pointers.ContainsKey(eventData.pointerId))
            {
                var identity = new PointerIdentity();
                if (eventData is ExtendedPointerEventData extended)
                {
                    identity.Device = extended.device;
                    identity.IsTouch =
                        extended.pointerType == UIPointerType.Touch;
                    if (identity.IsTouch && extended.touchId != 0)
                    {
                        identity.HasTouchId = true;
                        identity.TouchId = extended.touchId;
                    }
                }
                m_Pointers.Add(eventData.pointerId, identity);
            }

            // Re-toque fresco no punho dentro do cooldown retido
            // (trava cancelada pela troca de slot/menu/disable, hold
            // já caído): derrubar o hold que o ActionButton acabou
            // de ligar, neste despacho e antes de a integração
            // amostrar, p/ a borda nova não nascer e o golpe não
            // reiniciar (ver cabeçalho). O dedo fica rastreado e o
            // Update/ActionButton encerram o gesto sem hold; após
            // o prazo, toque fresco soca normal. Bloqueado não
            // entra: o hold é alheio e a pendência decide no Update.
            // Época nova pelo carimbo idem, mesmo com a trava ainda
            // ativa e mesmo sem toque fresco: corte externo após o
            // re-ligar do latch + este Down religando (ou religar
            // externo testemunhado neste Down) é a borda do 2º
            // soco que o nível lia como hold contínuo — derrubar
            // igual, mantendo o prazo retido. Re-toque sobre o
            // latch vivo sem corte não muda a sequência (escrita
            // true→true do ActionButton) e segue intacto, assim
            // como toque armado/item dentro do cooldown.
            bool epochChanged = FireSequenceChanged;
            if (!blockedNow &&
                HudInputBridge.SelectedSlot == SlotUnarmed &&
                PunchCooldownActive &&
                (epochChanged || (freshTouch && !m_LatchActive)))
            {
                HudInputBridge.FireHeld = false;
                m_LatchActive = false;
                AccountFireSequence();
                return;
            }
            // Época testemunhada e aceita (toque armado/item, 1º
            // soco fora do cooldown, pendência bloqueada): adotar
            // o carimbo p/ a troca p/ o punho com o dedo segurado
            // não ler este hold como época nova depois.
            if (epochChanged)
                AccountFireSequence();

            // Só o toque fresco que de fato ligou o hold desarmado arma
            // a trava: segundo dedo, re-toque dentro da janela (trava
            // já ativa), armado e toque morto/menu (FireHeld nunca
            // ligou) não reiniciam o cooldown nem socam.
            if (!freshTouch || m_LatchActive)
                return;
            if (HudInputBridge.SelectedSlot != SlotUnarmed ||
                !HudInputBridge.FireHeld)
                return;
            // Toque bloqueado (morto/menu/HUD inoperável) com hold
            // ligado por fora (trava anterior/dispositivo, ou
            // ActionButton ausente/desabilitado sem ForceRelease
            // prévio neste despacho): rastreia o dedo, mas não arma
            // a trava agora — soco nenhum nasce de toque proibido;
            // se desbloquear antes do Update, a pendência arma lá.
            if (blockedNow)
                return;

            m_LatchActive = true;
            s_PunchHoldSequence =
                HudInputBridge.FireHeldTransitionSequence;
            s_PunchHoldSequenceValid = true;
            // Prazo ancorado no primeiro Update após o toque (ver
            // cabeçalho): até lá, infinito = ainda não venceu, então
            // soltar/re-tocar antes desse Update re-liga o hold como
            // dentro da janela. O Update troca pelo prazo real antes
            // de a integração amostrar a borda neste quadro.
            m_LatchUntil = float.PositiveInfinity;
            // Cooldown retido provisório (ver campo): se a trava
            // for cancelada antes do Update ancorar, o prazo já
            // cobre a janela a partir do toque.
            s_PunchCooldownUntil = Time.time + PunchCooldownSeconds;
            HudInputBridge.SprintHeld = false; // socar cancela a corrida
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            ReleasePointer(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            ReleasePointer(eventData);
        }

        /// <summary>Identidade completa do dedo rastreado num evento
        /// de fim (Up/EndDrag): botão esquerdo e, havendo evento
        /// estendido, mesmo dispositivo e mesma natureza/touchId do
        /// Down — espelho exato do IsFirePointerEvent do ActionButton,
        /// exceto que aqui dedo NÃO rastreado é inerte (lá o caminho
        /// sem watch limpa resíduo; aqui quem limpa é o fim da
        /// trava). Evento sintético sem estendido (aviso do poll do
        /// ActionButton p/ Up perdido, pointerId + botão esquerdo
        /// padrão) passa só pelo pointerId, como lá.</summary>
        private bool IsTrackedPointerEvent(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return false;
            if (!m_Pointers.TryGetValue(eventData.pointerId,
                    out PointerIdentity identity))
                return false;
            if (eventData is ExtendedPointerEventData extended)
            {
                if (identity.Device != null && extended.device != null &&
                    extended.device != identity.Device)
                    return false;
                if (identity.IsTouch &&
                    extended.pointerType != UIPointerType.Touch)
                    return false;
                if (identity.HasTouchId &&
                    extended.touchId != identity.TouchId)
                    return false;
                if (!identity.IsTouch && identity.Device != null &&
                    extended.pointerType == UIPointerType.Touch)
                    return false;
            }
            return true;
        }

        private void ReleasePointer(PointerEventData eventData)
        {
            // Só dedo RASTREADO e com a identidade do Down
            // solta/re-liga: Up/EndDrag avulso (botão direito nunca
            // rastreado, Up tardio após a trava encerrar e limpar os
            // pointers, aviso duplicado) é inerte — antes ele
            // re-ligava FireHeld mesmo sem dedo válido, ressuscitando
            // o hold após reset externo no mesmo quadro. Idem
            // Up/EndDrag direito/meio ou de outro dispositivo/touchId
            // com o mesmo pointerId (mouse = -1): o ActionButton não
            // soltou o dedo legítimo, então a trava também não pode
            // removê-lo nem re-ligar/encerrar o hold por ele. EndDrag
            // + PointerUp do mesmo soltar: o primeiro remove e
            // re-liga, o segundo vira este no-op.
            if (!IsTrackedPointerEvent(eventData))
                return;
            m_Pointers.Remove(eventData.pointerId);
            // Último dedo rastreado soltou já sem hold (o ActionButton
            // soltou antes neste despacho): a quarentena do hold não
            // rastreado acabou — o próximo toque é fresco de verdade.
            // Com FireHeld ainda ligado (dedo não rastreado segurando
            // ou latch), a quarentena segue até o Update vê-lo cair.
            if (m_Pointers.Count == 0 && !HudInputBridge.FireHeld)
                m_HoldUntracked = false;
            // Soltou antes do Update desbloquear/armar: soco
            // nenhum nasceu deste toque, pendência encerrada.
            if (m_Pointers.Count == 0)
                m_BlockedDownPending = false;
            if (m_Pointers.Count != 0 || !m_LatchActive)
            {
                // Soltar testemunhado (último dedo sem trava: o
                // ActionButton derrubou o hold neste despacho;
                // dedo restante: hold contínuo): contabilizar a
                // época resultante p/ o próximo religar ser lido
                // como época nova, não como resíduo deste gesto.
                AccountFireSequence();
                return;
            }
            if (Time.time >= m_LatchUntil)
            {
                // Soltou já vencido o cooldown (antes do Update
                // processar o vencimento): encerrar sem re-ligar —
                // o ActionButton já soltou o hold e o próximo toque
                // soca normal. (Era o último dedo: m_Pointers já
                // está vazio e o próximo toque é fresco de verdade.)
                m_LatchActive = false;
                s_PunchHoldSequenceValid = false;
                AccountFireSequence();
                return;
            }
            // Último dedo levantou dentro da janela: manter o hold
            // ligado até o cooldown vencer (ver cabeçalho). Bloqueado
            // agora (morreu/menu abriu/HUD inoperável com o dedo
            // abaixado): NÃO re-ligar — era a borda fantasma do
            // Up tardio pós-ForceRelease — e encerrar a trava já,
            // como o reset faria no próximo Update. Slot fora do
            // punho idem: NÃO re-ligar (hold artificial não atira/
            // usa item sozinho) e encerrar a trava já, mantendo só
            // o cooldown retido — deixar a trava ativa com o hold
            // caído quebrava o invariante de que trava ativa sem
            // dedo = hold sustentado por ela, e o re-toque fresco
            // no punho antes do próximo Update (voltar ao slot 4 e
            // tocar no mesmo lote de eventos) criava a borda nova
            // sem cair na supressão do Down, que exige trava
            // inativa: 2º soco dentro dos 0,65s. Com a trava
            // encerrada aqui, esse re-toque é suprimido pelo prazo
            // retido, igual ao caminho em que o Update cancela a
            // trava na troca de slot com o dedo ainda abaixado.
            if (HudInputBridge.SelectedSlot == SlotUnarmed &&
                !IsPunchGestureBlocked())
            {
                HudInputBridge.FireHeld = true;
                // Re-ligar da própria trava: a época do soco
                // continua neste carimbo novo — é contra ele que
                // um corte externo + religar depois é detectado.
                s_PunchHoldSequence =
                    HudInputBridge.FireHeldTransitionSequence;
                s_PunchHoldSequenceValid = true;
            }
            else
            {
                m_LatchActive = false;
                // Fora do punho a época do soco terminou com o
                // gesto (hold armado/item que vier é outra época,
                // adotada no Down/Update); bloqueado mantém o
                // carimbo, p/ religar atrás do menu ser barrado.
                if (HudInputBridge.SelectedSlot != SlotUnarmed)
                    s_PunchHoldSequenceValid = false;
            }
            AccountFireSequence();
        }

        /// <summary>Gesto proibido AGORA, espelho exato do
        /// IsFireGestureBlocked/IsHudOperable do ActionButton: menu/
        /// pause, morto/sem jogador local ou qualquer CanvasGroup
        /// ancestral inoperável (respeitando ignoreParentGroups).
        /// Fail-closed: predicado que lançar lê como bloqueado, sem
        /// propagar exceção pelo despacho de ponteiro.</summary>
        private bool IsPunchGestureBlocked()
        {
            try
            {
                if (!GameManager.IsGameplayInputAllowed ||
                    ActionButtonsStateGuard.LocalPlayerDeadOrAbsent)
                    return true;
                for (Transform node = transform; node != null;
                     node = node.parent)
                {
                    CanvasGroup group = node.GetComponent<CanvasGroup>();
                    if (group == null)
                        continue;
                    if (!group.interactable || !group.blocksRaycasts)
                        return true;
                    if (group.ignoreParentGroups)
                        break;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        private void Update()
        {
            // Morte/sem jogador limpa o cooldown retido: respawn é
            // vida/animação nova, o primeiro soco não espera o
            // prazo do golpe anterior (ver cabeçalho). Predicado
            // que lançar não limpa nem aborta o Update: o corte em
            // nível abaixo já lê o bloqueio como fail-closed.
            try
            {
                if (ActionButtonsStateGuard.LocalPlayerDeadOrAbsent)
                {
                    s_PunchCooldownUntil = float.NegativeInfinity;
                    s_PunchHoldSequenceValid = false;
                }
            }
            catch (Exception)
            {
            }
            if (!HudInputBridge.FireHeld)
            {
                // Sem hold não há gesto nem trava: todos os dedos
                // levantaram (o Up de cada um já removeu o seu; o que
                // restar é resíduo de Up perdido) ou reset externo
                // (morte/menu/perda do toque) cortou o bool. Encerrar
                // sem re-ligar nada e esquecer os ids — é esta limpeza
                // (e não o fim da trava) que impede pointer preso de
                // roubar o fresh dos próximos socos: dedo esquecido
                // aqui só volta a contar num PointerDown novo, que é
                // exatamente o toque fresco que deve socar. Roda
                // mesmo sem trava ativa (dedo armado/item rastreado
                // cujo hold foi cortado por fora).
                m_LatchActive = false;
                m_Pointers.Clear();
                m_HoldUntracked = false; // hold visto desligado
                m_BlockedDownPending = false;
                m_LastSelectedSlot = HudInputBridge.SelectedSlot;
                // Época desligada contabilizada: religar depois
                // difere dela. Carimbo estático do soco fica
                // enquanto o cooldown barrar (sucessora no
                // OnEnable); vencido, não há época a proteger.
                AccountFireSequence();
                if (!PunchCooldownActive)
                    s_PunchHoldSequenceValid = false;
                return;
            }

            // Corte-e-religar por fora entre amostras (corte
            // externo após o re-ligar do latch + religar sem Down
            // desta trava, ou Down em lote que ela não viu):
            // sequência diferente com o hold ligado, no punho e
            // dentro do cooldown, é época nova — derrubar neste
            // Update -10000, antes de a integração amostrar a
            // borda do 2º soco, mantendo o prazo retido. Fora do
            // punho ou fora do cooldown a época nova é legítima
            // (tiro armado, item, soco novo): só adotar o carimbo,
            // sem tocar hold/dedo/arrastar-câmera.
            if (FireSequenceChanged)
            {
                if (HudInputBridge.SelectedSlot == SlotUnarmed &&
                    PunchCooldownActive)
                {
                    SuppressRelitPunchEpoch();
                    return;
                }
                AccountFireSequence();
            }

            // Morte/menu/HUD inoperável com gesto rastreado ou trava
            // ativa: encerrar dedo/trava/hold já, antes do guarda
            // (-1000) e da integração amostrar (ver cabeçalho).
            // Armado/item rastreado idem: o dedo é deste botão e o
            // gesto bloqueado não retoma ao voltar — exige toque
            // novo, como no ForceRelease do ActionButton. Hold
            // alheio sem dedo/trava não entra (condição acima).
            if ((m_LatchActive || m_Pointers.Count != 0) &&
                IsPunchGestureBlocked())
            {
                m_LatchActive = false;
                m_Pointers.Clear();
                m_HoldUntracked = false;
                m_BlockedDownPending = false;
                m_LastSelectedSlot = HudInputBridge.SelectedSlot;
                HudInputBridge.FireHeld = false;
                AccountFireSequence();
                return;
            }

            // Transição item→punho com dedo segurado (ver cabeçalho):
            // a borda combinada nasce nesta troca e o soco dispara
            // neste quadro, então a trava arma já ancorada nele —
            // soltar/re-tocar dentro da janela não gera 2ª borda.
            // Vindo de armado (3) não arma (combined já era
            // verdadeiro, soco nenhum nasceu); sem dedo rastreado
            // ou em quarentena também não (o vencimento soltaria
            // hold alheio). Trava já ativa (toque fresco no punho)
            // segue o caminho normal abaixo, sem reancorar.
            // Toque fresco bloqueado que desbloqueou antes deste
            // Update idem, sem exigir transição de slot: a borda
            // nasceu no desbloqueio. A pendência é consumida neste
            // primeiro Update desbloqueado de qualquer forma —
            // slot armado/item aqui significa que a borda que
            // nasceu foi a do tiro/item, não a do soco.
            int selectedSlot = HudInputBridge.SelectedSlot;
            bool blockedDownArms = m_BlockedDownPending;
            m_BlockedDownPending = false;
            if (!m_LatchActive &&
                selectedSlot == SlotUnarmed &&
                (blockedDownArms ||
                 (m_LastSelectedSlot != SlotUnarmed &&
                  m_LastSelectedSlot != SlotWeapon)) &&
                m_Pointers.Count != 0 && !m_HoldUntracked)
            {
                if (PunchCooldownActive)
                {
                    // Borda que nasceria neste quadro (transição/
                    // desbloqueio) ainda dentro do cooldown retido:
                    // derrubar o hold antes de a integração
                    // amostrar e encerrar o gesto, igual ao re-toque
                    // suprimido no Down (ver cabeçalho).
                    m_Pointers.Clear();
                    m_LastSelectedSlot = selectedSlot;
                    HudInputBridge.FireHeld = false;
                    AccountFireSequence();
                    return;
                }
                m_LatchActive = true;
                s_PunchHoldSequence =
                    HudInputBridge.FireHeldTransitionSequence;
                s_PunchHoldSequenceValid = true;
                m_LatchUntil = Time.time + PunchCooldownSeconds;
                s_PunchCooldownUntil = m_LatchUntil;
                HudInputBridge.SprintHeld = false; // socar cancela a corrida
            }
            m_LastSelectedSlot = selectedSlot;

            if (!m_LatchActive)
                return;

            if (selectedSlot != SlotUnarmed)
            {
                // Equipou/item no meio da janela: sem dedo, soltar o
                // hold artificial já (antes da integração amostrar);
                // com dedo, o hold é do gesto e segue normal
                // (tiro-joystick intacto; o Up dele solta o hold lá
                // e remove o id aqui). NÃO limpar m_Pointers: dedo
                // ainda abaixado tem que continuar contando, senão
                // voltar p/ punho e encostar outro dedo pareceria
                // fresco e armaria a trava sem borda nova.
                if (m_Pointers.Count == 0)
                    HudInputBridge.FireHeld = false;
                m_LatchActive = false;
                // Época do soco encerrada pela troca de slot: o
                // hold que segue (dedo abaixado, tiro-joystick) ou
                // vier é armado/item, adotado pelo carimbo da
                // instância — sem carimbo estático p/ sucessora
                // derrubar hold carregado da arma p/ o punho.
                s_PunchHoldSequenceValid = false;
                AccountFireSequence();
                return;
            }

            // Primeiro Update após o toque que socou: ancorar o prazo
            // neste quadro, o mesmo em que a integração (ordem 0,
            // depois deste -10000) amostra a borda e dispara o golpe
            // (ver cabeçalho). Só chega aqui desarmado e com hold
            // ligado; troca de slot/reset acima já encerraram a
            // trava sem ancorar prazo nenhum.
            if (float.IsPositiveInfinity(m_LatchUntil))
            {
                m_LatchUntil = Time.time + PunchCooldownSeconds;
                s_PunchCooldownUntil = m_LatchUntil;
            }

            HudInputBridge.SprintHeld = false;

            if (Time.time >= m_LatchUntil)
            {
                m_LatchActive = false;
                // Sem dedo: soltar o hold artificial (borda de descida
                // inofensiva). Com dedo ainda abaixado: deixar ligado
                // — segurar não re-dispara e o arrastar continua.
                // NÃO limpar m_Pointers (idem troca de slot): o dedo
                // restante continua contado p/ um segundo dedo não
                // parecer fresco e rearmar a trava sem soco novo; o
                // Up dele (ou o poll/ForceRelease do ActionButton
                // zerando FireHeld, limpo no topo deste Update)
                // remove o id.
                if (m_Pointers.Count == 0)
                    HudInputBridge.FireHeld = false;
                s_PunchHoldSequenceValid = false;
                AccountFireSequence();
            }
        }

        private void OnDisable()
        {
            // Gesto em curso (dedo rastreado ou latch segurando sem
            // dedo): encerrar o hold junto, armado ou punho — deixar
            // FireHeld ligado com dedos/latch esquecidos era o que
            // fazia o próximo dedo, ao reabilitar, parecer fresco e
            // armar a trava sem borda (ver cabeçalho). Sem gesto,
            // nada é tocado: hold alheio não é desta trava. No
            // disable do GameObject/personalização o ActionButton já
            // soltou antes; aqui é só a rede fail-closed.
            if (m_LatchActive || m_Pointers.Count != 0)
                HudInputBridge.FireHeld = false;
            AccountFireSequence();
            m_LatchActive = false;
            m_Pointers.Clear();
            m_HoldUntracked = false;
            m_BlockedDownPending = false;
        }
    }
}
