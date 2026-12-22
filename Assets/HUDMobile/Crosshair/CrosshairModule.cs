using UnityEngine;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// FRENTE 4 — Botão de mira do HUD mobile. MIRA CENTRAL ÚNICA
    /// (ordem do Fabio, 2026-12-11): no centro da tela fica SÓ a mira do
    /// template; a mira que este módulo desenhava por cima (contêiner
    /// "Crosshair" com 4 traços + ponto, CrosshairBehaviour com dispersão/
    /// cor de alvo/fechamento ao mirar) foi REMOVIDA de vez — o HUD não
    /// desenha nada no centro da tela.
    ///
    /// A mira que fica é a do template, intocada: WeaponHUD (UI Toolkit)
    /// exibe o elemento "player-reticle" dentro de "reticle-container"
    /// (WeaponHUD.uxml; WeaponHUD.uss centra com justify/align center),
    /// com a imagem/tamanho de dispersão do WeaponData da arma equipada
    /// (reticleImage/reticleBaseSize/reticleSpreadMultiplier) e visível
    /// armado e mirando (quem dirige a visibilidade é o
    /// TemplateReticleReviver).
    ///
    /// O que este módulo monta hoje é só o AimButton (id estável
    /// "AimButton", filho direto do root, para a personalização arrastar/
    /// redimensionar — geometria e vãos em AimButton). O toque alterna
    /// HudAimState.Aiming (contrato preservado); quem injeta o estado no
    /// template é o HudAimIntegrator (Core), que dispara o onAimToggled
    /// do ShooterAddon — câmera em modo Aim (zoom/FOV do template) e a
    /// mira do template aparecendo no centro. Ou seja: o botão continua
    /// ligando a mira, só que a mira ligada é a do template, única.
    ///
    /// Personalização: a mira central já estava fora do catálogo
    /// (HudElementCatalog: sem item "crosshair", layout legado apagado
    /// por HudLayoutStore.PurgeLegacyCrosshairLayout) e agora nem existe
    /// elemento central do HUD para catalogar. O AimButton segue no
    /// catálogo como "aim-button", sem mudança.
    ///
    /// Nome/namespace/ordem do módulo preservados para a descoberta por
    /// reflexão do HudBootstrap ([HudModule(40)]) não mudar.
    /// </summary>
    [HudModule(40)]
    public sealed class CrosshairModule : IHudModule
    {
        public void Build(RectTransform root)
        {
            // Só o botão de mira: filho direto do root (área segura),
            // nome/id "AimButton" estável para a personalização
            // localizar, arrastar e redimensionar. Nada é criado no
            // centro da tela — lá quem desenha é só o template.
            AimButton.Create(root);
        }
    }
}
