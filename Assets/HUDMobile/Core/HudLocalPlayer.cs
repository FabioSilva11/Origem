using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>Acesso rápido ao jogador local e seus sistemas do template (somente leitura/uso normal).</summary>
    public static class HudLocalPlayer
    {
        public static GameObject Object
        {
            get
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null)
                    return nm.LocalClient.PlayerObject.gameObject;
                return null;
            }
        }

        public static bool Exists => Object != null;

        // PERFORMANCE: Stats/State eram GetComponent a cada acesso, e são
        // lidos todo frame por vários módulos (StateGuard, AimButton,
        // minimapa, kill feed...). Cache por objeto de jogador: re-resolve
        // só quando o jogador local troca ou o componente some. Se o
        // componente ainda não existe no spawn, NÃO cacheia o nulo como
        // definitivo — tenta de novo no próximo acesso (m_CachedFor só é
        // marcado quando os dois foram encontrados ou o objeto trocou...
        // na prática: enquanto faltar algum, o GetComponent repete, igual
        // ao comportamento anterior).
        private static GameObject s_CachedFor;
        private static CoreStatsHandler s_Stats;
        private static CorePlayerState s_State;

        private static void RefreshCache(GameObject o)
        {
            if (o == s_CachedFor && s_Stats != null && s_State != null) return;
            if (o != s_CachedFor)
            {
                s_CachedFor = o;
                s_Stats = null;
                s_State = null;
            }
            if (o == null) return;
            if (s_Stats == null) s_Stats = o.GetComponent<CoreStatsHandler>();
            if (s_State == null) s_State = o.GetComponent<CorePlayerState>();
        }

        public static CoreStatsHandler Stats
        {
            get { RefreshCache(Object); return s_Stats; }
        }

        public static CorePlayerState State
        {
            get { RefreshCache(Object); return s_State; }
        }

        /// <summary>Vida atual/máxima do jogador local (0/0 se indisponível).</summary>
        public static void GetHealth(out float current, out float max)
        {
            var stats = Stats;
            if (stats == null) { current = 0f; max = 0f; return; }
            current = stats.GetCurrentValue(StatKeys.Health);
            max = stats.GetMaxValue(StatKeys.Health);
        }
    }
}
