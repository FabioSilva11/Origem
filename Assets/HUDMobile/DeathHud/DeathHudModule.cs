using UnityEngine;

namespace Origem.HudMobile.DeathHud
{
    /// <summary>
    /// Overlay de morte/respawn do HUD mobile.
    ///
    /// Contexto: a contagem de respawn do template era desenhada pelo CoreHUD
    /// (UI Toolkit), que foi desligado no jogador local quando o HUD mobile o
    /// substituiu (k_ReplacedByMobileHud) — a contagem continuou sendo
    /// levantada pelo GameManager, mas ninguém mais a escutava, e o HUD
    /// mobile não tinha overlay de morte. Este módulo fecha esse buraco sem
    /// tocar no template: escuta o mesmo evento/estado que o CoreHUD escutava
    /// (ver DeathHudView) e desenha um card mínimo no visual do HUD mobile.
    ///
    /// Ordem 85: acima dos módulos de gameplay (10–80, inclusive a área de
    /// câmera forçada para o fundo) e abaixo da personalização (90), para o
    /// card não tampar a tela de editar o HUD. O overlay NÃO é um elemento
    /// editável (não entra no catálogo da personalização): é um aviso
    /// transitório centrado, sem raycast — não bloqueia toque nenhum.
    ///
    /// Geometria (px de referência 1672×941, centrado na área segura):
    /// card 560×250, título "Você foi eliminado", linha "Renascendo em" e o
    /// número da contagem grande embaixo. Sem contagem (ex.: autoRespawn
    /// desligado no template) o card mostra só o título.
    /// </summary>
    [HudModule(85)]
    public sealed class DeathHudModule : IHudModule
    {
        public void Build(RectTransform root)
        {
            // Raiz em tela cheia (área segura) só como âncora do card
            // centrado; nome estável "DeathHud".
            var container = HudTheme.Rect(root, "DeathHud",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var view = container.gameObject.AddComponent<DeathHudView>();
            view.Init(container);
        }
    }
}
