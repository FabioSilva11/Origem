// HUD MOBILE (Frente 9 — Integração e Testes).
// Script de Editor PERMANENTE do projeto (documentado): gera o player Linux
// só com a cena Shooter, para capturar o HUD sobre o cenário 3D sem editar
// cenas/prefabs do template nem mexer no EditorBuildSettings.
// Uso batchmode:
//   Unity -batchmode -nographics -quit -projectPath <origem> \
//     -executeMethod Origem.HudMobile.Editor.HudMobileBuild.BuildLinux \
//     -hudBuildOutput <caminho/origem> -logFile <log>
// Ver ~/workspace/unity/hud-mobile/tools/ para os scripts que chamam isto.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Origem.HudMobile.Editor
{
    public static class HudMobileBuild
    {
        private const string k_ShooterScene = "Assets/Shooter/TestScenes/[BB] Shooter.unity";

        public static void BuildLinux()
        {
            string output = GetArg("-hudBuildOutput");
            if (string.IsNullOrEmpty(output))
            {
                string projectDir = Directory.GetParent(Application.dataPath).FullName;
                output = Path.GetFullPath(Path.Combine(projectDir, "..", "..", "builds-hud", "origem"));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            var options = new BuildPlayerOptions
            {
                scenes = new[] { k_ShooterScene },
                locationPathName = output,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None,
            };

            // Só OpenGLCore neste player de captura (roda sob Xvfb/llvmpipe):
            // compilar também as variantes Vulkan dobrava o tempo de build
            // (dezenas de minutos nesta VM) sem uso na captura. Restaura as
            // APIs originais ao final — ProjectSettings não fica alterado.
            bool useDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64);
            GraphicsDeviceType[] originalApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,
                new[] { GraphicsDeviceType.OpenGLCore });
            BuildSummary summary;
            try
            {
                BuildReport report = BuildPipeline.BuildPlayer(options);
                summary = report.summary;
            }
            finally
            {
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, originalApis);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, useDefaultApis);
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"[HudMobileBuild] result={summary.result} size={summary.totalSize} " +
                      $"errors={summary.totalErrors} warnings={summary.totalWarnings} output={output}");
            if (summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        private static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
