using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile
{
    /// <summary>
    /// Cria o Canvas do HUD mobile automaticamente nas cenas de gameplay do template
    /// (sem editar nenhuma cena) e instancia todos os módulos marcados com [HudModule].
    /// O HUD só aparece quando existe um jogador local na cena (some nos menus de sessão).
    /// </summary>
    public class HudBootstrap : MonoBehaviour
    {
        private static HudBootstrap s_Instance;
        private RectTransform m_SafeRoot;
        private CanvasGroup m_Group;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (s_Instance != null) return;
            var go = new GameObject("HudMobileBootstrap");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<HudBootstrap>();
            // Fase 2 (Frente 8): mira do HUD -> sistema de mira do template.
            go.AddComponent<HudAimIntegrator>();
            // Fase 2 (Frente 8): driver de testes só com argumento de linha
            // de comando (-hudTestState/-hudTestDumpUi/-hudTestDamage).
            if (HudTestDriver.Requested) go.AddComponent<HudTestDriver>();
            s_Instance.BuildCanvas();
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                s_Instance.EnsureEventSystem();
                s_Instance.RefreshVisibility();
            };
            s_Instance.RefreshVisibility();
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("HudMobileCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1672f, 941f); // proporção da referência
            scaler.matchWidthOrHeight = 0.5f;

            EnsureEventSystem();

            // Raiz dentro da área segura (notch/bordas arredondadas)
            m_SafeRoot = HudTheme.Rect(canvasGo.transform, "SafeArea",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            m_Group = canvasGo.AddComponent<CanvasGroup>();

            var moduleTypes = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
                .Where(t => typeof(IHudModule).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                .Select(t => new { Type = t, Attr = (HudModuleAttribute)Attribute.GetCustomAttribute(t, typeof(HudModuleAttribute)) })
                .Where(x => x.Attr != null)
                .OrderBy(x => x.Attr.Order)
                .ToList();

            foreach (var m in moduleTypes)
            {
                try
                {
                    var module = (IHudModule)Activator.CreateInstance(m.Type);
                    module.Build(m_SafeRoot);
                    Debug.Log($"[HudMobile] Módulo carregado: {m.Type.Name}");
                }
                catch (Exception e)
                {
                    Debug.LogError($"[HudMobile] Falha ao construir {m.Type.Name}: {e}");
                }
            }
        }

        /// <summary>
        /// Garante um EventSystem que leia TOQUE. O projeto é InputSystem-only
        /// (activeInputHandler: 1), então StandaloneInputModule não recebe toque;
        /// é preciso InputSystemUIInputModule (que assume as ações padrão no
        /// OnEnable quando criado por código). As cenas de gameplay do template
        /// (Shooter/Core/Platformer) já têm EventSystem + InputSystemUIInputModule;
        /// este método cobre cenas sem EventSystem e corrige um eventual
        /// StandaloneInputModule herdado, sem editar cena nenhuma.
        /// </summary>
        private void EnsureEventSystem()
        {
            var eventSystem = FindFirstObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                var es = new GameObject("HudMobileEventSystem",
                    typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(transform, false);
                return;
            }
            if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
            {
                var standalone = eventSystem.GetComponent<StandaloneInputModule>();
                if (standalone != null) standalone.enabled = false;
                eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
                Debug.Log("[HudMobile] EventSystem sem InputSystemUIInputModule: módulo de toque adicionado.");
            }
        }

        private void Update()
        {
            ApplySafeArea();
            RefreshVisibility();
        }

        // PERFORMANCE: escrever anchorMin/anchorMax/offset da RAIZ do HUD
        // todo frame suja o RectTransform pai de todos os módulos e força
        // rebuild do Canvas inteiro (malha de todos os gráficos) a cada
        // frame, mesmo parado. Só escreve quando a safe area/resolução
        // realmente muda (rotação, dobra, split-screen).
        private Rect m_LastSafeArea;
        private int m_LastScreenWidth;
        private int m_LastScreenHeight;
        private bool m_SafeAreaApplied;

        private void ApplySafeArea()
        {
            if (m_SafeRoot == null || Screen.width == 0 || Screen.height == 0) return;
            Rect sa = Screen.safeArea;
            if (m_SafeAreaApplied && sa == m_LastSafeArea
                && Screen.width == m_LastScreenWidth
                && Screen.height == m_LastScreenHeight)
                return;
            m_SafeAreaApplied = true;
            m_LastSafeArea = sa;
            m_LastScreenWidth = Screen.width;
            m_LastScreenHeight = Screen.height;
            m_SafeRoot.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            m_SafeRoot.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            m_SafeRoot.offsetMin = Vector2.zero;
            m_SafeRoot.offsetMax = Vector2.zero;
        }

        private float m_NextCheck;
        private void RefreshVisibility()
        {
            if (m_Group == null || Time.unscaledTime < m_NextCheck) return;
            m_NextCheck = Time.unscaledTime + 0.25f;
            bool hasLocalPlayer = HudLocalPlayer.Exists;
            // Só escreve na transição (alpha de CanvasGroup suja o canvas).
            if (m_Group.blocksRaycasts == hasLocalPlayer
                && m_Group.interactable == hasLocalPlayer
                && Mathf.Approximately(m_Group.alpha, hasLocalPlayer ? 1f : 0f))
                return;
            m_Group.alpha = hasLocalPlayer ? 1f : 0f;
            m_Group.blocksRaycasts = hasLocalPlayer;
            m_Group.interactable = hasLocalPlayer;
        }
    }
}
