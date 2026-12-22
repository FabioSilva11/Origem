using Origem.HudMobile.PlayerPanel;
using UnityEngine;

namespace Origem.HudMobile.KillFeed
{
    /// <summary>
    /// Frente 3 (fase 3) — Histórico de eliminações (kill feed / abate) na
    /// coluna esquerda, logo abaixo do painel do jogador, que por sua vez
    /// fica abaixo do bloco minimapa+contador (Frente 2, canto superior
    /// esquerdo) — pilha: minimapa → contador → painel → histórico, sem
    /// sobreposição. Até 3 notificações de 30 px de altura e 340 px de
    /// largura, fundo escuro semitransparente com fade gradual na
    /// extremidade direita, ícone de mira no início, nomes em branco e a
    /// palavra "eliminou" em vermelho (nomes longos truncam com reticências
    /// numa linha só, sem empurrar a vítima para fora). Cada notificação
    /// some sozinha após ~4 s (fade-out); uma nova eliminação entra no topo
    /// e empurra as antigas. Exceção só para captura/verificação visual:
    /// lançado com <c>-hudDemo</c>, o feed mostra fixas (sem fade-out) as 3
    /// notificações da referência — ver KillFeedView. Sem esse argumento, o
    /// comportamento é exatamente o real.
    ///
    /// Geometria (px de canvas a partir do topo-esquerdo da área segura,
    /// coluna fixa como minimapa/contador/painel — nada distorce com a
    /// proporção): x 26–366 (alinhado em x=26 com o bloco da Frente 2 e
    /// com o painel; 21,9% da largura em 16:9, 19,6% em 20:9, 25,3% em
    /// 4:3), topo a 372 px = fim do painel do jogador (362) + 10 de
    /// respiro, altura 3×30 + 2×8 = 106, fundo a 478 px. O topo é
    /// DERIVADO de <see cref="PlayerPanelModule.PanelBottomPx"/>: se o
    /// bloco da Frente 2 mudar de altura, painel e feed descem juntos.
    /// Vão até o círculo de toque do joystick: ~122 px em 16:9, ~52 em
    /// 19,5:9, ~43 em 20:9 (o menor) e ~237 em 4:3 — sem sobreposição
    /// em nenhuma proporção (e o feed nem é raycastTarget).
    ///
    /// Nome estável para a personalização: "KillFeed" na raiz da área
    /// segura (id "kill-feed" no catálogo); este código nunca reaplica
    /// posição/tamanho em runtime.
    /// </summary>
    [HudModule(20)]
    public sealed class KillFeedModule : IHudModule
    {
        // Largura das linhas: 340 px (o bloco do minimapa tem 227, estreito
        // demais p/ "nome eliminou nome" sem truncar; a esquerda alinha).
        internal const float FeedWidthPx = 340f;
        private const float GapBelowPanelPx = 10f;

        public void Build(RectTransform root)
        {
            float feedTop = PlayerPanelModule.PanelBottomPx + GapBelowPanelPx;
            float feedHeight = 3f * KillFeedView.RowHeight + 2f * KillFeedView.RowGap;
            var container = HudTheme.RectAt(root, "KillFeed",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(FeedWidthPx, feedHeight),
                new Vector2(PlayerPanelModule.ColumnLeftPx, -feedTop));

            var view = container.gameObject.AddComponent<KillFeedView>();
            view.Init(container);
        }
    }
}
