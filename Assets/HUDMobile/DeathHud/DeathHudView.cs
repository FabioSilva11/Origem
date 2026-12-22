using System;
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.DeathHud
{
    /// <summary>
    /// Overlay "Você foi eliminado" + contagem real de respawn, ligado ao
    /// template sem editar nada dele. Duas fontes, as mesmas que o CoreHUD
    /// (desligado pelo HUD mobile) usava:
    ///
    /// 1. <see cref="RespawnStatusEvent"/> — o GameManager levanta esse
    ///    evento a cada segundo da contagem (message "RESPAWNING IN",
    ///    subtext = segundos restantes, showSubtext = true) e levanta de
    ///    novo com message/subtext vazios ao limpar (respawn feito ou fim
    ///    de sessão). É daqui que vem o número exibido: contagem real do
    ///    template, não um timer nosso. O asset do evento
    ///    (Assets/Core/GameEvents/Player/RespawnStatusEvent.asset) não é
    ///    referenciado por nenhum módulo do HUD mobile, então é descoberto
    ///    em runtime entre os assets já carregados (ele é referenciado pelo
    ///    GameManager/CoreHUD das cenas de gameplay, logo está carregado
    ///    quando há partida) e assinado uma única vez; a busca se repete em
    ///    poll leve até encontrar.
    /// 2. <see cref="CorePlayerState"/> do jogador local
    ///    (OnLifeStateChanged + poll do LifeState) — garante que o overlay
    ///    aparece no instante da eliminação mesmo se o primeiro tick do
    ///    evento atrasar/não existir (autoRespawn desligado: sem contagem,
    ///    só o título) e que some no respawn mesmo se o payload de limpeza
    ///    se perder. Só o jogador LOCAL: eliminação de outro jogador nunca
    ///    mostra este overlay.
    ///
    /// Visual: card centrado no tema do HUD (painel escuro semitransparente,
    /// borda fina, sem neon), título em branco com filete vermelho, número
    /// da contagem grande. Fade curto de entrada/saída em tempo não
    /// escalado. Nada é raycastTarget: o overlay não bloqueia toque (a área
    /// de câmera e os botões continuam recebendo o que receberiam).
    ///
    /// Exceção só para captura/verificação visual: lançado com
    /// <c>-hudDemo</c> (mesmo argumento do kill feed), o overlay fica
    /// visível fixo com contagem "3". Sem esse argumento, o comportamento
    /// é exatamente o real.
    /// </summary>
    public sealed class DeathHudView : MonoBehaviour
    {
        private const string DemoArgument = "-hudDemo";
        private const float PollInterval = 0.25f;
        private const float FadeSpeed = 6f; // alpha/segundo (tempo não escalado)

        private CanvasGroup m_Group;
        private GameObject m_Overlay;
        private GameObject m_CountdownBlock;
        private Text m_CountdownText;

        private RespawnStatusEvent m_RespawnEvent;
        private CorePlayerState m_LocalState;
        private bool m_DemoMode;

        // Estado desejado do overlay (fontes 1 e 2 escrevem aqui; o fade
        // persegue m_TargetAlpha em Update).
        private bool m_Eliminated;       // jogador local eliminado (fonte 2)
        private bool m_CountdownActive;  // contagem do template ativa (fonte 1)
        private float m_TargetAlpha;

        public void Init(RectTransform container)
        {
            m_DemoMode = HasDemoArgument();

            // Filho "Overlay" com tudo que é visual: é ele que liga/desliga.
            // O container (onde este componente vive) fica sempre ativo,
            // senão o Update/poll morreria junto com o overlay escondido.
            var overlay = HudTheme.Rect(container, "Overlay",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            m_Overlay = overlay.gameObject;

            // Escurecimento leve de tela cheia atrás do card: sinaliza a
            // morte sem esconder o jogo. Sem raycast.
            var dim = HudTheme.Rect(overlay, "DeathDim",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HudTheme.AddImage(dim, null, new Color(0.02f, 0.03f, 0.05f, 0.45f));

            // Card centrado 560×250 (px de referência).
            var card = HudTheme.RectAt(overlay, "DeathCard",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(560f, 250f), Vector2.zero);
            HudTheme.AddImage(card, HudTheme.RoundedPanel,
                new Color(0.04f, 0.06f, 0.09f, 0.72f));

            // Filete vermelho no topo do card (acento, sem neon).
            var stripe = HudTheme.RectAt(card, "Stripe",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(120f, 5f), new Vector2(0f, -26f));
            HudTheme.AddImage(stripe, HudTheme.RoundedPanel, HudTheme.Red);

            var title = HudTheme.RectAt(card, "Title",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(520f, 64f), new Vector2(0f, -44f));
            HudTheme.AddText(title, "Você foi eliminado", 46,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            // Bloco da contagem: some inteiro quando não há contagem ativa
            // (autoRespawn desligado / payload sem subtext).
            var block = HudTheme.RectAt(card, "Countdown",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(520f, 128f), new Vector2(0f, 14f));
            m_CountdownBlock = block.gameObject;

            var label = HudTheme.RectAt(block, "CountdownLabel",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(520f, 34f), Vector2.zero);
            HudTheme.AddText(label, "Renascendo em", 28,
                TextAnchor.MiddleCenter, HudTheme.TextDim);

            var number = HudTheme.RectAt(block, "CountdownNumber",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(520f, 92f), Vector2.zero);
            m_CountdownText = HudTheme.AddText(number, "", 84,
                TextAnchor.MiddleCenter, HudTheme.TextWhite, FontStyle.Bold);

            m_Group = overlay.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;
            m_Overlay.SetActive(false);

            if (m_DemoMode)
            {
                // Só captura (-hudDemo): overlay fixo com contagem de exemplo.
                m_CountdownText.text = "3";
                m_CountdownBlock.SetActive(true);
                m_TargetAlpha = 1f;
                m_Group.alpha = 1f;
                m_Overlay.SetActive(true);
                Debug.Log("[DeathHud] Modo demo (-hudDemo): overlay de morte " +
                          "fixo para captura.");
            }
        }

        private float m_NextPoll;

        private void Update()
        {
            if (m_DemoMode) return;

            if (Time.unscaledTime >= m_NextPoll)
            {
                m_NextPoll = Time.unscaledTime + PollInterval;
                PollRespawnEventAsset();
                PollLocalPlayerState();
            }

            // Fade persegue o alvo; objeto só fica ativo enquanto visível
            // ou clareando (não desenha nada fora da morte).
            float alpha = Mathf.MoveTowards(m_Group.alpha, m_TargetAlpha,
                FadeSpeed * Time.unscaledDeltaTime);
            // PERFORMANCE: escrever alpha todo frame (mesmo assentado em
            // 0/1) sujava o Canvas; só escreve durante o fade.
            if (!Mathf.Approximately(m_Group.alpha, alpha))
                m_Group.alpha = alpha;
            bool shouldBeActive = m_TargetAlpha > 0f || alpha > 0.001f;
            if (m_Overlay.activeSelf != shouldBeActive)
                m_Overlay.SetActive(shouldBeActive);
        }

        private void OnDestroy()
        {
            if (m_RespawnEvent != null)
                m_RespawnEvent.UnregisterListener(HandleRespawnStatus);
            if (m_LocalState != null)
                m_LocalState.OnLifeStateChanged -= HandleLifeStateChanged;
        }

        // ---- Fonte 1: evento de contagem do template --------------------

        private void PollRespawnEventAsset()
        {
            if (m_RespawnEvent != null) return;
            // O asset só está carregado quando uma cena de gameplay (que o
            // referencia via GameManager/CoreHUD) já carregou; até lá, o
            // poll repete. FindObjectsOfTypeAll enxerga assets carregados
            // mesmo sem estarem na cena.
            var found = Resources.FindObjectsOfTypeAll<RespawnStatusEvent>();
            if (found == null || found.Length == 0) return;
            m_RespawnEvent = found[0];
            m_RespawnEvent.RegisterListener(HandleRespawnStatus);
        }

        private void HandleRespawnStatus(RespawnStatusPayload payload)
        {
            // O GameManager só levanta para o jogador local, mas filtra pelo
            // id mesmo assim (mesma guarda que o CoreHUD fazia).
            var nm = NetworkManager.Singleton;
            if (nm != null && payload.playerId != nm.LocalClientId) return;

            if (string.IsNullOrEmpty(payload.message) &&
                string.IsNullOrEmpty(payload.subtext))
            {
                // Limpeza do template: contagem acabou (respawn/fim de sessão).
                m_CountdownActive = false;
                RefreshVisibility();
                return;
            }

            m_CountdownActive = true;
            if (payload.showSubtext && !string.IsNullOrEmpty(payload.subtext))
            {
                m_CountdownText.text = payload.subtext;
                m_CountdownBlock.SetActive(true);
            }
            else
            {
                m_CountdownBlock.SetActive(false);
            }
            RefreshVisibility();
        }

        // ---- Fonte 2: estado de vida do jogador local -------------------

        private void PollLocalPlayerState()
        {
            var state = HudLocalPlayer.State;
            if (state != m_LocalState)
            {
                if (m_LocalState != null)
                    m_LocalState.OnLifeStateChanged -= HandleLifeStateChanged;
                m_LocalState = state;
                if (m_LocalState != null)
                    m_LocalState.OnLifeStateChanged += HandleLifeStateChanged;
                if (m_LocalState == null)
                {
                    // Sem jogador local (menu/despawn): nada de overlay.
                    m_Eliminated = false;
                    m_CountdownActive = false;
                    RefreshVisibility();
                    return;
                }
            }
            if (m_LocalState != null)
                ApplyLifeState(m_LocalState.LifeState);
        }

        private void HandleLifeStateChanged(PlayerLifeState newState)
        {
            ApplyLifeState(newState);
        }

        private void ApplyLifeState(PlayerLifeState state)
        {
            bool eliminated = state == PlayerLifeState.Eliminated;
            if (eliminated == m_Eliminated) return;
            m_Eliminated = eliminated;
            if (!eliminated)
            {
                // Respawnou (ou spawn inicial): some já, mesmo que o payload
                // de limpeza do evento ainda não tenha chegado.
                m_CountdownActive = false;
            }
            RefreshVisibility();
        }

        private void RefreshVisibility()
        {
            bool show = m_Eliminated || m_CountdownActive;
            // Sem contagem ativa o card encolhe para só o título (morte sem
            // autoRespawn não mostra "Renascendo em" pendurado).
            if (!m_CountdownActive) m_CountdownBlock.SetActive(false);
            m_TargetAlpha = show ? 1f : 0f;
            if (show && !m_Overlay.activeSelf)
                m_Overlay.SetActive(true);
        }

        private static bool HasDemoArgument()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == DemoArgument) return true;
            return false;
        }
    }
}
