using UnityEngine;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Fachada pública da tela "Personalizar HUD" para a engrenagem
    /// (PlayerPanel) e para a integração/testes (Frente 8), sem expor a
    /// hierarquia interna. O controlador é registrado pelo
    /// <see cref="HudCustomizeModule"/> ao construir o HUD.
    /// </summary>
    public static class HudCustomizeScreen
    {
        private static HudCustomizeController s_Controller;

        public static bool IsOpen => s_Controller != null && s_Controller.IsOpen;

        internal static void Register(HudCustomizeController controller)
        {
            s_Controller = controller;
        }

        public static void Open()
        {
            if (s_Controller != null) s_Controller.Open();
            else Debug.LogWarning(
                "[HudMobile] Personalizar HUD ainda não foi construído.");
        }

        /// <summary>Fecha salvando (save=true) ou descartando (save=false).</summary>
        public static void Close(bool save)
        {
            if (s_Controller != null) s_Controller.Close(save);
        }

        public static void Toggle()
        {
            if (s_Controller != null) s_Controller.Toggle();
            else Debug.LogWarning(
                "[HudMobile] Personalizar HUD ainda não foi construído.");
        }

        /// <summary>Painel de opções minimizado num ícone (editor aberto).</summary>
        public static bool PanelMinimized =>
            s_Controller != null && s_Controller.PanelMinimized;

        /// <summary>Minimiza/reabre o painel de opções sem perder a edição.</summary>
        public static void SetPanelMinimized(bool minimized)
        {
            if (s_Controller != null) s_Controller.SetPanelMinimized(minimized);
        }

        /// <summary>Opacidade (0,15–1,0) de um elemento, aplicada na hora.</summary>
        public static bool SetElementAlpha(string elementId, float alpha,
            bool persist = false)
        {
            return s_Controller != null &&
                   s_Controller.SetElementAlpha(elementId, alpha, persist);
        }

        /// <summary>Acesso ao controlador (testes da Frente 8), ou null.</summary>
        public static HudCustomizeController Controller => s_Controller;
    }

    /// <summary>
    /// Módulo da personalização do HUD (Frente 7, fase 2). Ordem 90: constrói
    /// depois de todos os outros módulos para já encontrar os elementos na
    /// hierarquia, capturar as posições originais e aplicar o layout salvo
    /// assim que o HUD abre. A tela em si fica oculta até a engrenagem abrir.
    /// </summary>
    [HudModule(90)]
    public sealed class HudCustomizeModule : IHudModule
    {
        public void Build(RectTransform root)
        {
            var go = new GameObject("HudCustomizeController",
                typeof(RectTransform));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;

            var controller = go.AddComponent<HudCustomizeController>();
            controller.Init(root);
            HudCustomizeScreen.Register(controller);
            Debug.Log("[HudMobile] Personalizar HUD pronto. Faltando: " +
                      (controller.MissingElementIds.Count == 0
                          ? "nenhum elemento"
                          : string.Join(", ", controller.MissingElementIds)));
        }
    }
}
