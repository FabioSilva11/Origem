using UnityEngine;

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

        public void Build(RectTransform root)
        {
            RectTransform container = HudTheme.Rect(root, "ActionButtons",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Zera correr/atirar/agachar na morte, sem jogador local e na
            // troca de cena (ver ActionButtonsStateGuard).
            container.gameObject.AddComponent<ActionButtonsStateGuard>();

            // Ordem de criação = ordem de desenho/raycast: o atirar (maior) fica
            // embaixo. Hoje não há sobreposição de toque (ver cabeçalho); a
            // ordem garante o vencedor determinístico se um dia houver.
            ActionButton.Create(container, "FireButton", ActionButtonKind.FireHold,
                CornerOffset(1507f, 787f), 131f, 131f + FireTouchPadding,
                ActionButtonIcons.Fire, 0.64f);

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
    }
}
