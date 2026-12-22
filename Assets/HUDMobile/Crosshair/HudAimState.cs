using System;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// FRENTE 4 — Contrato do estado de mira (fase 2, COORDENACAO2.md).
    ///
    /// Quem ESCREVE: o botão de mira do HUD (<see cref="AimButton"/>, toque
    /// alterna liga/desliga) e, se precisar, a integração para forçar o
    /// desligamento (ex.: morte/despawn) via <see cref="SetAiming"/>/<see cref="Reset"/>.
    /// Quem LÊ: a Frente 8 (integração), que injeta o estado no template —
    /// zoom/FOV da câmera ou modo de mira equivalente — SEM tocar em arma,
    /// esqueleto ou animações. Esta classe não conhece câmera nem template:
    /// é só o estado + o evento de mudança.
    ///
    /// Semântica: mirar é ALTERNADO (toggle), não segurar. No celular o
    /// polegar direito precisa ficar livre para atirar e arrastar a câmera
    /// enquanto mira (multitoque: joystick + câmera + atirar + mira ao mesmo
    /// tempo); segurar-para-mirar ocuparia esse polegar e quebraria o
    /// conjunto. Um toque liga, outro toque desliga. O botão também desliga
    /// sozinho ao trocar para um slot sem arma (SelectedSlot != 3) ou ao ser
    /// eliminado — ver AimButton.
    ///
    /// ATENÇÃO ASSEMBLY (para a Frente 8): esta classe vive em
    /// Assets/HUDMobile/Crosshair/, ou seja, no Assembly-CSharp — o mesmo do
    /// restante do HUD (HudTheme, HudLocalPlayer, Core/). Ela NÃO é visível
    /// de dentro dos asmdefs do template (Blocks.Gameplay.Core), pelo mesmo
    /// motivo que o HudInputBridge precisou da assembly própria
    /// Origem.HudMobile.Bridge. Portanto a Frente 8 deve consumir este
    /// contrato a partir de código do HUD (Assets/HUDMobile/Core/, que é
    /// Assembly-CSharp e enxerga o template) chamando a API pública do
    /// template/câmera, OU espelhar o estado para o HudInputBridge na pasta
    /// dela se o patch precisar morar dentro do CoreInputHandler. Não
    /// referenciar HudAimState de dentro de Blocks.Gameplay.Core: não compila.
    ///
    /// Uso esperado pela Frente 8:
    ///   HudAimState.AimingChanged += aiming => { /* zoom/FOV/modo mira */ };
    ///   bool mirandoAgora = HudAimState.Aiming; // estado corrente, a qualquer momento
    /// O evento só dispara em MUDANÇA real (SetAiming com o mesmo valor é
    /// no-op silencioso), sempre na thread principal (quem escreve é o toque
    /// na UI / Update). Quem assina deve desassinar ao ser destruído
    /// (HudAimState.AimingChanged -= handler) para não vazar assinatura
    /// entre cenas/sessões.
    /// </summary>
    public static class HudAimState
    {
        /// <summary>True enquanto o jogador está mirando (botão de mira ligado).</summary>
        public static bool Aiming { get; private set; }

        /// <summary>
        /// Dispara só quando <see cref="Aiming"/> muda de fato, com o novo
        /// valor. Não dispara na assinatura (leia <see cref="Aiming"/> para o
        /// estado inicial) nem em SetAiming repetido com o mesmo valor.
        /// </summary>
        public static event Action<bool> AimingChanged;

        /// <summary>Liga/desliga a mira; no-op (sem evento) se já estiver nesse estado.</summary>
        public static void SetAiming(bool aiming)
        {
            if (Aiming == aiming) return;
            Aiming = aiming;
            AimingChanged?.Invoke(aiming);
        }

        /// <summary>Alterna a mira e devolve o novo estado. É o que o toque no botão faz.</summary>
        public static bool Toggle()
        {
            SetAiming(!Aiming);
            return Aiming;
        }

        /// <summary>
        /// Desliga a mira (morte, despawn, troca de cena, fim de sessão).
        /// Equivale a SetAiming(false): dispara o evento só se estava mirando.
        /// </summary>
        public static void Reset() => SetAiming(false);
    }
}
