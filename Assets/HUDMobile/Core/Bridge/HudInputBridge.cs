using System;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// Ponte de entrada touch do HUD mobile.
    /// Os controles na tela (joystick, botões, arrastar câmera) ESCREVEM aqui;
    /// a integração (Frente 9) LÊ daqui e injeta nos sistemas do template
    /// (CoreInputHandler / câmera / arma), sem configurar servidor novo.
    /// NOTA (Frente 9): este arquivo vive em Core/Bridge/ com asmdef próprio
    /// (Origem.HudMobile.Bridge, sem dependências) porque o CoreInputHandler está
    /// no asmdef Blocks.Gameplay.Core, que não enxerga o Assembly-CSharp, e um
    /// asmdef único do HUDMobile referenciando o Core seria circular
    /// (HudLocalPlayer -> Core). Namespace e API não mudaram.
    /// </summary>
    public static class HudInputBridge
    {
        /// <summary>Vetor do joystick virtual, magnitude 0..1 (x = direita, y = frente).</summary>
        public static Vector2 Move;

        /// <summary>Correr ligado (ALTERNADO pelo botão de correr: um toque
        /// liga, outro desliga — Frente Correr; nome mantido por compat).
        /// Ligado, a integração corre em magnitude cheia e, sem joystick,
        /// para a frente (corrida automática).</summary>
        public static bool SprintHeld;

        /// <summary>Correr pedido mas NÃO correndo de fato (Frente EXAUSTO
        /// VISUAL): exatamente SprintHeld &amp;&amp; !CoreMovement.IsSprinting,
        /// publicado todo frame pela integração (CoreInputHandler, único
        /// escritor — o HUD não enxerga o CoreMovement, asmdefs). Caso
        /// típico: stamina zerou, o template desligou o sprint e o toggle
        /// continua ligado esperando o retry (limiar 5, decisão do Fabio,
        /// INALTERADO — isto é só visual); também cobre ligar o correr já
        /// sem stamina (recusado no &lt;1). Sem isto o disco ativo era
        /// idêntico correndo e exausto, e o ciclo serra 0–5 (corre um
        /// sopro, para, regenera, corre) parecia botão quebrado. Quem lê é
        /// só o visual do botão de correr (disco apagado pulsante); nenhum
        /// sistema de gameplay lê esta flag. Resets que desligam SprintHeld
        /// não precisam limpar aqui: o leitor exige SprintHeld &amp;&amp;
        /// SprintExhausted e o escritor recalcula no frame seguinte.</summary>
        public static bool SprintExhausted;

        /// <summary>Botão de atirar pressionado (segurar).</summary>
        public static bool FireHeld;

        /// <summary>Estado agachado (alternado pelo botão de agachar).</summary>
        public static bool CrouchToggled;

        private static Vector2 s_LookDelta;

        /// <summary>
        /// Acumula delta de arrastar a câmera (pixels de tela) SEM
        /// arbitragem. Só para injeção de teste (HudTestDriver, script
        /// look=dx,dy — não é um dedo). Os dedos que giram (área livre
        /// e botão de atirar) usam TryAddLookDelta.
        /// </summary>
        public static void AddLookDelta(Vector2 delta) { s_LookDelta += delta; }

        // Posse do giro: o primeiro dedo que arrastar (área livre ou
        // botão de atirar) é dono até levantar; outro dedo não soma
        // delta enquanto isso. Quem reivindica libera em todo fim de
        // gesto via ReleaseLook.

        /// <summary>Fonte de um dedo que gira a câmera (arbitragem).</summary>
        public enum LookSource
        {
            /// <summary>Sem dono: nenhum dedo arrastando.</summary>
            None,
            /// <summary>Dedo na área livre (CameraDragArea).</summary>
            FreeArea,
            /// <summary>Dedo segurando o botão de atirar e arrastando
            /// (ActionButton FireHold).</summary>
            FireButton,
        }

        private static LookSource s_LookOwnerSource;
        private static int s_LookOwnerPointerId;

        /// <summary>
        /// Tenta somar o delta de um dedo ao giro, arbitrando entre as
        /// fontes: sem dono (ou já dono), reivindica/mantém a posse e
        /// soma; se o outro dedo é o dono, descarta o delta e retorna
        /// false. Delta zero não reivindica posse (dedo parado não
        /// bloqueia o outro). Retorna true se o delta foi somado.
        /// </summary>
        public static bool TryAddLookDelta(LookSource source, int pointerId, Vector2 delta)
        {
            if (source == LookSource.None || delta.sqrMagnitude <= 0f)
                return false;
            if (s_LookOwnerSource != LookSource.None &&
                (s_LookOwnerSource != source || s_LookOwnerPointerId != pointerId))
                return false; // outro dedo é o dono do giro: não somar
            s_LookOwnerSource = source;
            s_LookOwnerPointerId = pointerId;
            s_LookDelta += delta;
            return true;
        }

        /// <summary>
        /// Libera a posse do giro se ela for dessa fonte+pointerId.
        /// Idempotente e seguro chamar sem posse ou com posse do outro
        /// (não faz nada) — os produtores chamam em todos os caminhos de
        /// fim de gesto sem precisar saber se chegaram a reivindicar.
        /// </summary>
        public static void ReleaseLook(LookSource source, int pointerId)
        {
            if (s_LookOwnerSource == source && s_LookOwnerPointerId == pointerId)
                s_LookOwnerSource = LookSource.None;
        }

        /// <summary>Lê e zera o delta de câmera acumulado.</summary>
        public static Vector2 ConsumeLookDelta()
        {
            Vector2 d = s_LookDelta;
            s_LookDelta = Vector2.zero;
            return d;
        }

        public static event Action JumpPressed;
        public static void RaiseJumpPressed() { JumpPressed?.Invoke(); }

        /// <summary>Slot do inventário rápido tocado (0=kit médico, 1=energético, 2=granada, 3=arma).</summary>
        public static event Action<int> ItemSlotTapped;
        public static void RaiseItemSlotTapped(int slot) { ItemSlotTapped?.Invoke(slot); }

        /// <summary>Slot atualmente selecionado no inventário rápido (3 = arma, como na referência).</summary>
        public static int SelectedSlot = 3;

        /// <summary>
        /// Só para captura/teste (Frente 8): ignora o look de dispositivo
        /// (mouse) para o ponteiro do XTest não girar a câmera ao clicar
        /// nos controles. No jogo real fica sempre false.
        /// </summary>
        public static bool SuppressDeviceLook;

        public static bool AnyTouchActive =>
            Move.sqrMagnitude > 0.0001f || SprintHeld || FireHeld;
    }
}
