using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Origem.HudMobile.ActionButtons
{
    /// <summary>
    /// Frente 5 (fase 2) — guarda de estado dos botões de ação.
    ///
    /// Problema auditado: o reset do HudInputBridge no template só acontece no
    /// OnNetworkDespawn do CoreInputHandler. Morrer NÃO despawna o jogador
    /// (CorePlayerManager só desativa input/movimento/câmera e o
    /// CharacterController), e o HUD continua visível/interativo enquanto o
    /// objeto do jogador local existe (HudBootstrap só olha existência).
    /// Resultado da fase 1: agachar persistia morte → respawn (renascia
    /// agachado, cápsula/câmera/velocidade baixas), dava para alternar
    /// agachar e disparar o evento de pular já eliminado, e um dedo segurando
    /// correr/atirar através da morte retomava a ação no respawn sem novo
    /// toque. O agachar também sobrevivia à troca de cena (o ForceRelease
    /// dos botões só solta os holds, de propósito).
    ///
    /// Regra aqui, sem tocar template/esqueleto/animações/arma:
    /// - Sem jogador local ou jogador local eliminado/sem vida: correr,
    ///   atirar e agachar são forçados a desligado todo frame (não só na
    ///   transição — assim nem alternar agachar morto funciona). Zerar
    ///   SprintHeld/FireHeld faz o watchdog de cada ActionButton limpar os
    ///   pointerIds rastreados: dedo que continua abaixado não reativa nada,
    ///   é preciso levantar e tocar de novo, igual aos demais resets.
    /// - Troca de cena (load/unload): zera os três estados, idempotente com
    ///   o ForceRelease dos botões.
    /// - Menu/pause aberto (GameManager.IsGameplayInputAllowed falso): o
    ///   template suprime o input mesclado, mas os latches SprintHeld/
    ///   FireHeld sobreviviam — ao voltar, o personagem saía correndo
    ///   sozinho (corrida automática) ou retomava atirando sem novo toque.
    ///   Aqui correr e atirar são zerados todo frame com o menu aberto,
    ///   mesma semântica de abrir mochila/personalização e de pausar o
    ///   app. Agachar é PRESERVADO (postura, não ação em curso): volta do
    ///   menu agachado se entrou agachado; só não dá para alternar atrás
    ///   do menu (guarda de toque no ActionButton).
    /// - Vivo, em cena e fora do menu: não escreve nada; quem manda é o
    ///   toque.
    /// </summary>
    public sealed class ActionButtonsStateGuard : MonoBehaviour
    {
        /// <summary>
        /// True se não há jogador local ou ele está eliminado/sem vida.
        /// Vida usa GetHealth com max &gt; 0 para não tratar "stats ainda não
        /// inicializados no spawn" (0/0) como morte. Sem CorePlayerState e
        /// sem vida legível, falha aberta (considera vivo) para nunca travar
        /// os botões num prefab variante.
        /// </summary>
        public static bool LocalPlayerDeadOrAbsent
        {
            get
            {
                if (!HudLocalPlayer.Exists)
                    return true;
                var state = HudLocalPlayer.State;
                if (state != null && !state.IsActive)
                    return true;
                HudLocalPlayer.GetHealth(out float current, out float max);
                return max > 0f && current <= 0f;
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
        }

        private void OnSceneChanged(Scene scene, LoadSceneMode mode) => ResetActionState();
        private void OnSceneUnloaded(Scene scene) => ResetActionState();

        private void Update()
        {
            if (LocalPlayerDeadOrAbsent)
                ResetActionState();
            else if (!GameManager.IsGameplayInputAllowed)
                CancelSprintAndFireForMenu();
        }

        private static void ResetActionState()
        {
            HudInputBridge.SprintHeld = false;
            HudInputBridge.FireHeld = false;
            HudInputBridge.CrouchToggled = false;
        }

        /// <summary>
        /// Menu/pause aberto: cancela correr e atirar em nível (todo
        /// frame, não só na abertura — toque atrás do menu também não
        /// religa nada; ver guarda no ActionButton). Zerar FireHeld faz o
        /// watchdog do botão de atirar limpar os pointerIds: dedo que
        /// continua abaixado através do menu não retoma o tiro ao voltar,
        /// é preciso levantar e tocar de novo. CrouchToggled fica intacto
        /// de propósito (postura preservada, ver cabeçalho).
        /// </summary>
        private static void CancelSprintAndFireForMenu()
        {
            HudInputBridge.SprintHeld = false;
            HudInputBridge.FireHeld = false;
        }
    }
}
