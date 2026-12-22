using Blocks.Gameplay.Core;
using Origem.HudMobile.Customize;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Atualiza o painel do jogador (Frente 3, fase 3) com dados reais:
    /// nome via <see cref="HudLocalPlayer.State"/> (evento OnNameChanged + poll de segurança,
    /// pois o objeto do jogador pode ser recriado) e latência via transporte do Netcode
    /// (<c>NetworkTransport.GetCurrentRtt</c>), ~2×/s. Host local = 0 ms.
    /// A engrenagem abre a tela "Personalizar HUD" (Frente 7); aqui só o
    /// fundo dela escurece enquanto a tela está aberta.
    /// </summary>
    internal sealed class PlayerPanelView : MonoBehaviour
    {
        private const string FallbackName = "JogadorBR";
        private const float PollInterval = 0.5f; // nome + latência, ~2×/s

        // Referências ligadas pelo PlayerPanelModule.Build
        internal Text NameText;
        internal Text LatencyText;
        internal Image[] SignalBars;          // 4 barras, da menor para a maior
        internal Image GearBackground;

        // Fonte do nome: 23 px em peso normal (tipografia leve da referência —
        // caixa-alta de 16 px em "JogadorBR"; ver PlayerPanelModule); encolhe
        // até 12 para nomes longos caberem sem invadir a zona de conexão.
        private const int NameFontSize = 23;
        private const int NameMinFontSize = 12;

        private CorePlayerState m_State;
        private float m_NextPoll;
        private string m_LastRawName;
        private string m_LastShownName;
        private string m_LastFitName;
        private float m_LastFitWidth = -1f;
        private int m_LastShownMs = int.MinValue;
        private bool m_LastLatencyKnown;

        private void Start()
        {
            RefreshAll();
        }

        private void Update()
        {
            if (Time.unscaledTime < m_NextPoll) return;
            m_NextPoll = Time.unscaledTime + PollInterval;
            RefreshAll();
        }

        private void OnApplicationPause(bool paused)
        {
            // Android: mexer no volume e sair/matar o app não pode perder
            // a preferência (SetFloat sem Save só grava depois).
            if (paused) PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            UnbindState();
            PlayerPrefs.Save();
        }

        private void RefreshAll()
        {
            BindStateIfChanged();
            // Engrenagem mais escura enquanto a personalização está aberta.
            if (GearBackground != null)
            {
                GearBackground.color = HudCustomizeScreen.IsOpen
                    ? PlayerPanelModule.GearButtonOpenColor
                    : PlayerPanelModule.GearButtonColor;
            }
            // Poll do nome também cobre o caso de o evento ter sido perdido
            // (ex.: nome definido antes de assinarmos OnNameChanged).
            ApplyName(m_State != null ? m_State.PlayerName : null);
            // Reajusta a fonte se a largura mudou (rotação/resolução/safe area).
            FitNameText();
            ApplyLatency();
        }

        // ---------- Nome ----------

        private void BindStateIfChanged()
        {
            CorePlayerState state = HudLocalPlayer.State;
            if (state == m_State) return;
            UnbindState();
            m_State = state;
            if (m_State != null)
            {
                m_State.OnNameChanged += OnNameChanged;
                ApplyName(m_State.PlayerName);
            }
        }

        private void UnbindState()
        {
            if (m_State != null) m_State.OnNameChanged -= OnNameChanged;
            m_State = null;
        }

        private void OnNameChanged(string newName)
        {
            ApplyName(newName);
        }

        private void ApplyName(string rawName)
        {
            // Poll de 2×/s: mesmo nome bruto = nada a fazer (evita Trim/
            // Substring alocando à toa; o ToString do template já ocorreu).
            if (rawName == m_LastRawName) return;
            m_LastRawName = rawName;
            string shown = string.IsNullOrWhiteSpace(rawName) ? FallbackName : rawName.Trim();
            if (shown.Length > 15) shown = shown.Substring(0, 14) + "…";
            if (shown == m_LastShownName) return;
            m_LastShownName = shown;
            FitNameText();
        }

        /// <summary>
        /// Garante que o nome caiba no retângulo dele (174 px fixos entre o
        /// avatar e a zona de conexão — painel de largura fixa na fase 3, o
        /// retângulo não aperta mais em 4:3) sem sobrepor as barras/ms — o
        /// Text do HudTheme usa Overflow, então sem isto um nome de 15
        /// caracteres (~190 px a 23 pt normal) invadiria a zona de conexão.
        /// Encolhe a fonte proporcionalmente (mín. 12) e, só
        /// no caso extremo (ex.: 15×"W"), trunca com "…" até caber.
        /// </summary>
        private void FitNameText()
        {
            if (NameText == null || m_LastShownName == null) return;
            float available = ((RectTransform)NameText.transform).rect.width;
            if (available <= 10f) return; // layout ainda não pronto; próximo poll ajusta
            if (m_LastShownName == m_LastFitName &&
                Mathf.Abs(available - m_LastFitWidth) < 0.5f) return;
            m_LastFitName = m_LastShownName;
            m_LastFitWidth = available;

            string text = m_LastShownName;
            NameText.fontSize = NameFontSize;
            NameText.text = text;
            float preferred = NameText.preferredWidth;
            if (preferred <= available) return;

            int size = Mathf.Clamp(
                Mathf.FloorToInt(NameFontSize * available / preferred),
                NameMinFontSize, NameFontSize);
            NameText.fontSize = size;
            preferred = NameText.preferredWidth;

            while (preferred > available && text.Length > 4)
            {
                string core = text.EndsWith("…")
                    ? text.Substring(0, text.Length - 1)
                    : text;
                text = core.Substring(0, core.Length - 1) + "…";
                NameText.text = text;
                preferred = NameText.preferredWidth;
            }
        }

        // ---------- Latência / sinal ----------

        private void ApplyLatency()
        {
            bool known = TryGetLatencyMs(out int ms);
            if (known == m_LastLatencyKnown && (!known || ms == m_LastShownMs)) return;
            m_LastLatencyKnown = known;
            m_LastShownMs = ms;

            if (LatencyText != null)
                // Teto de exibição: "999 ms" (~45 px a 14 pt) cabe na zona de
                // 60 px; "1000 ms" (~53 px) apertaria contra o nome.
                LatencyText.text = known ? Mathf.Min(ms, 999) + " ms" : "-- ms";

            // Cor: verde < 80 ms, amarelo 80–180 ms, vermelho > 180 ms.
            Color color;
            int activeBars;
            if (!known)
            {
                color = HudTheme.TextDim;
                activeBars = 0;
            }
            else if (ms < 80)
            {
                color = HudTheme.Green;
                activeBars = 4;
            }
            else if (ms <= 180)
            {
                color = HudTheme.Yellow;
                activeBars = ms <= 130 ? 3 : 2;
            }
            else
            {
                color = HudTheme.Red;
                activeBars = 1;
            }

            if (SignalBars == null) return;
            var inactive = new Color(1f, 1f, 1f, 0.22f);
            for (int i = 0; i < SignalBars.Length; i++)
            {
                if (SignalBars[i] != null)
                    SignalBars[i].color = i < activeBars ? color : inactive;
            }
        }

        /// <summary>
        /// Latência real até o servidor pelo transporte do Netcode.
        /// Host (servidor + cliente local) = 0 ms. Retorna false sem conexão ativa.
        /// </summary>
        private static bool TryGetLatencyMs(out int ms)
        {
            ms = 0;
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return false;
            if (nm.IsServer) return true; // host local: RTT 0
            // Cliente ainda conectando (ou conexão perdida com o transporte
            // ainda "listening"): GetCurrentRtt retorna 0 para conexão
            // inválida, o que mostraria "0 ms" verde falso. Sem conexão
            // estabelecida, o correto é "-- ms".
            if (!nm.IsConnectedClient) return false;

            NetworkTransport transport =
                nm.NetworkConfig != null ? nm.NetworkConfig.NetworkTransport : null;
            if (transport == null) return false;

            // No cliente, o RTT é medido contra o servidor (ServerClientId).
            ms = (int)transport.GetCurrentRtt(NetworkManager.ServerClientId);
            return true;
        }
    }
}
