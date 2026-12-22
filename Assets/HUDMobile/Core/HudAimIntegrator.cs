using System;
using System.Collections.Generic;
using System.Reflection;
using Origem.HudMobile.Crosshair;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// FRENTE 8 (integração, fase 2): consome o estado de mira da Frente 4
    /// (<see cref="HudAimState"/>: toggle por toque no AimButton) e injeta
    /// no template pelo caminho que ele já tem: o GameEvent
    /// <c>onAimToggled</c> do <c>ShooterAddon</c> do jogador local — o mesmo
    /// evento que o clique direito (SecondaryAction) dispara via
    /// ShooterInputHandler. Resultado: câmera troca para o modo "Aim"
    /// (zoom/enquadramento de mira do template), sensibilidade de mira e
    /// estado de mira do AimController, SEM tocar arma, esqueleto ou
    /// animações (só usamos o sistema de mira existente, nada é editado).
    ///
    /// Por que reflexão no addon: o ShooterAddon está no asmdef
    /// Blocks.Gameplay.Shooter e o HudAimState no Assembly-CSharp
    /// (invisível de dentro dos asmdefs do template). Este integrador mora
    /// em Assets/HUDMobile/Core/ (Assembly-CSharp, enxerga os dois lados) e
    /// acessa os campos privados do addon por reflexão, evitando patch no
    /// template.
    ///
    /// Sincronização: só age nas bordas do HudAimState, comparando com o
    /// m_IsAiming real do addon; assim a mira pelo mouse/teclado não é
    /// combatida. Se o toggle for recusado (ex.: recarregando), tenta de
    /// novo por até 2 s.
    /// </summary>
    public class HudAimIntegrator : MonoBehaviour
    {
        // PERFORMANCE: o Update lia o ShooterAddon TODO frame com
        // GetComponentsInChildren<Component>(true) (array novo com TODOS os
        // componentes do personagem + GetType().Name em cada um) e dois
        // GetField de reflexão por frame — alocação e GC contínuos, piores
        // ainda no IL2CPP Debug do APK atual. Agora addon, campos e método
        // Raise são resolvidos UMA vez por objeto de jogador e cacheados;
        // por frame resta só o GetValue do bool (boxing pequeno).
        private GameObject m_CachedPlayer;
        private Component m_CachedAddon;
        private FieldInfo m_AimingField;
        private FieldInfo m_EventField;
        private object m_CachedAimEvent;
        private MethodInfo m_RaiseMethod;
        private readonly List<Component> m_ComponentScratch = new List<Component>();

        private float m_RetryUntil = -1f;
        private float m_NextRaiseAt;
        private bool m_LoggedGiveUp;

        /// <summary>Estado real de mira do ShooterAddon (para testes/logs).</summary>
        public static bool TemplateAiming { get; private set; }

        private void OnEnable()
        {
            HudAimState.AimingChanged += OnHudAimingChanged;
        }

        private void OnDisable()
        {
            HudAimState.AimingChanged -= OnHudAimingChanged;
        }

        private void OnHudAimingChanged(bool aiming)
        {
            m_RetryUntil = Time.unscaledTime + 5f;
            m_NextRaiseAt = 0f;
            m_LoggedGiveUp = false;
            Debug.Log($"[HudMobile][Mira] HudAimState.Aiming = {aiming}");
        }

        private void Update()
        {
            bool hudAiming = HudAimState.Aiming;
            if (!TryGetAddon(out bool templateAiming, out object aimEvent))
            {
                TemplateAiming = false;
                if (Time.unscaledTime <= m_RetryUntil && !m_LoggedGiveUp)
                {
                    m_LoggedGiveUp = true;
                    Debug.LogWarning("[HudMobile][Mira] ShooterAddon/onAimToggled não " +
                                     "encontrado no jogador local; mira não injetada.");
                }
                return;
            }
            TemplateAiming = templateAiming;
            if (templateAiming != hudAiming && Time.unscaledTime > m_RetryUntil
                && m_RetryUntil > 0f && !m_LoggedGiveUp)
            {
                m_LoggedGiveUp = true;
                Debug.LogWarning($"[HudMobile][Mira] template não sincronizou " +
                                 $"(hud={hudAiming} template={templateAiming}) após 5 s.");
            }

            if (templateAiming != hudAiming && Time.unscaledTime <= m_RetryUntil
                && Time.unscaledTime >= m_NextRaiseAt)
            {
                // Dispara o toggle do template (mesmo caminho do clique direito).
                if (m_RaiseMethod != null)
                {
                    m_RaiseMethod.Invoke(aimEvent, null);
                    Debug.Log($"[HudMobile][Mira] onAimToggled disparado -> mirar={hudAiming} " +
                              "(câmera Aim/FreeLook do template)");
                    // Se o template recusar (recarga), tenta de novo em
                    // 0,25 s, só até o prazo de 2 s aberto na borda.
                    m_NextRaiseAt = Time.unscaledTime + 0.25f;
                }
            }
        }

        private bool TryGetAddon(out bool isAiming, out object aimEvent)
        {
            isAiming = false;
            aimEvent = null;
            var player = HudLocalPlayer.Object;
            if (player == null)
            {
                m_CachedPlayer = null;
                m_CachedAddon = null;
                m_CachedAimEvent = null;
                return false;
            }
            // Re-resolve só quando o objeto do jogador troca (spawn/respawn/
            // reconexão) ou o addon cacheado foi destruído. Se a resolução
            // falhar (addon ainda não montado), tenta de novo no próximo
            // frame — mesmo comportamento de antes, sem custo no caminho bom.
            if (player != m_CachedPlayer || m_CachedAddon == null
                || m_CachedAimEvent == null)
            {
                m_CachedPlayer = player;
                m_CachedAddon = null;
                m_CachedAimEvent = null;
                m_RaiseMethod = null;
                m_ComponentScratch.Clear();
                player.GetComponentsInChildren(true, m_ComponentScratch);
                foreach (var c in m_ComponentScratch)
                {
                    if (c != null && c.GetType().Name == "ShooterAddon")
                    {
                        m_CachedAddon = c;
                        break;
                    }
                }
                m_ComponentScratch.Clear();
                if (m_CachedAddon == null) return false;
                var t = m_CachedAddon.GetType();
                m_AimingField = t.GetField("m_IsAiming",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                m_EventField = t.GetField("onAimToggled",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (m_AimingField == null || m_EventField == null)
                {
                    m_CachedAddon = null;
                    return false;
                }
                m_CachedAimEvent = m_EventField.GetValue(m_CachedAddon);
                if (m_CachedAimEvent == null)
                {
                    m_CachedAddon = null;
                    return false;
                }
                m_RaiseMethod = m_CachedAimEvent.GetType()
                    .GetMethod("Raise", Type.EmptyTypes);
            }
            isAiming = m_AimingField.GetValue(m_CachedAddon) is bool b && b;
            aimEvent = m_CachedAimEvent;
            return true;
        }
    }
}
