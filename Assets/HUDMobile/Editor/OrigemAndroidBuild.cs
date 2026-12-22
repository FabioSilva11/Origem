// Build Android (APK com HUD) — script de Editor temporário de build.
// Exporta o projeto Gradle (fase 1); a fase 2 roda o Gradle offline.
// Uso batchmode:
//   Unity -batchmode -nographics -quit -projectPath <origem> \
//     -buildTarget Android \
//     -executeMethod Origem.HudMobile.Editor.OrigemAndroidBuild.ExportGradle \
//     -hudBuildOutput <pasta-gradle> -logFile <log>
//
// PERFORMANCE (frente performance, 2026-12-11) — o APK anterior travava
// até em celular top de linha. Causas de configuração corrigidas aqui:
//   * IL2CPP Debug (-O0 no C++ gerado): TODO o código gerenciado (jogo +
//     uGUI + Netcode) rodava sem otimização. Agora Release por padrão.
//   * Só OpenGLES3: agora Vulkan primeiro (menos overhead de CPU/driver,
//     melhor multithread) com GLES3 de reserva p/ aparelho sem Vulkan.
//   * Managed stripping desligado: agora Low (padrão Unity p/ IL2CPP),
//     APK/metadados menores e startup mais rápido.
//   * Graphics Jobs + Optimized Frame Pacing ligados.
// Qualidade gráfica Android: nível "Mobile" do QualitySettings aponta
// para Assets/Core/Settings/Mobile_RPAsset.asset (HDR off, renderScale
// 0,85, sombras 1024/2 cascatas, sem SSAO — ver Mobile_Renderer); o nível
// PC/Editor continua no PC_RPAsset original.
//
// TRADE-OFFS DE MEMÓRIA DE BUILD (VM tem ~7,8 GB): Release compila o C++
// com otimização (clang -O2, vários jobs em paralelo) e Vulkan+GLES3
// dobra as variantes de shader — tempo e RAM de build sobem bastante em
// relação ao Debug/GLES3 anterior, que foi escolhido justamente por OOM.
// Mitigações, nesta ordem, se o build estourar memória:
//   1. Rodar com a VM livre (sem outros agentes/Unity em paralelo).
//   2. -hudGraphicsApis gles3        (metade das variantes de shader;
//      mantém o ganho maior, que é o IL2CPP Release)
//   3. -hudIl2CppCodeGen OptimizeSize (já é o padrão; OptimizeSpeed gera
//      muito mais código genérico, mais RAM/tempo/APK — não usar aqui)
//   4. -hudIl2CppConfig Debug        (último recurso = comportamento
//      antigo; volta o travamento, só p/ destravar um build)
// Argumentos opcionais: -hudIl2CppConfig Debug|Release|Master,
// -hudIl2CppCodeGen OptimizeSize|OptimizeSpeed,
// -hudGraphicsApis vulkan+gles3|vulkan|gles3,
// -hudManagedStripping Disabled|Low|Medium|High.
// Master (-O3+LTO) NÃO é padrão: ganho pequeno sobre Release e custo de
// build/memória muito maior nesta VM.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Origem.HudMobile.Editor
{
    public static class OrigemAndroidBuild
    {
        // Mesma ordem do APK anterior: abre na cena de tiro.
        private static readonly string[] k_Scenes =
        {
            "Assets/Shooter/TestScenes/[BB] Shooter.unity",
            "Assets/Platformer/TestScenes/[BB] Platformer.unity",
            "Assets/Core/TestScenes/[BB] Core.unity",
            "Assets/Shooter/TestScenes/[BB] Shooter MultiplayerSession.unity",
            "Assets/Platformer/TestScenes/[BB] Platformer MultiplayerSession.unity",
            "Assets/Core/TestScenes/[BB] Core MultiplayerSession.unity",
        };

        public static void ExportGradle()
        {
            string output = GetArg("-hudBuildOutput");
            if (string.IsNullOrEmpty(output))
            {
                string projectDir = Directory.GetParent(Application.dataPath).FullName;
                output = Path.GetFullPath(Path.Combine(projectDir, "..", "..",
                    "builds-android", "gradle-hud"));
            }
            Directory.CreateDirectory(output);

            // Configuração de performance (ver cabeçalho), com fallback por
            // argumento se a memória da VM não aguentar.
            var il2CppConfig = ParseEnum(GetArg("-hudIl2CppConfig"),
                Il2CppCompilerConfiguration.Release);
            var il2CppCodeGen = ParseEnum(GetArg("-hudIl2CppCodeGen"),
                Il2CppCodeGeneration.OptimizeSize);
            var stripping = ParseEnum(GetArg("-hudManagedStripping"),
                ManagedStrippingLevel.Low);
            GraphicsDeviceType[] apis = ParseGraphicsApis(
                GetArg("-hudGraphicsApis"));
            Debug.Log("[OrigemAndroidBuild] config: " +
                      $"il2cpp={il2CppConfig}/{il2CppCodeGen} " +
                      $"stripping={stripping} apis={string.Join("+", apis)} " +
                      "graphicsJobs=on framePacing=on");

            // Paisagem travada (jogo mobile), restaurando ao final.
            var prevOrientation = PlayerSettings.defaultInterfaceOrientation;
            bool prevPortrait = PlayerSettings.allowedAutorotateToPortrait;
            bool prevPortraitUpside = PlayerSettings.allowedAutorotateToPortraitUpsideDown;
            bool prevLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeLeft;
            bool prevLandscapeRight = PlayerSettings.allowedAutorotateToLandscapeRight;
            bool prevExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool prevAppBundle = EditorUserBuildSettings.buildAppBundle;
            var prevIl2CppConfig = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android);
            var prevIl2CppCodeGen = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.Android);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android,
                il2CppConfig);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android,
                il2CppCodeGen);
            var prevStripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android,
                stripping);
            // IL2CPP (ARM64). Mono não suporta ARM64 no Unity 6.
            var prevArch = PlayerSettings.Android.targetArchitectures;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            bool prevUseDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
            var prevApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, apis);
            // Graphics Jobs (só atua em Vulkan/Metal/D3D12; ignorado no
            // GLES3) e frame pacing otimizado do Android (Swappy): menos
            // jitter de apresentação, sem custo visual.
            bool prevGraphicsJobs = PlayerSettings.graphicsJobs;
            PlayerSettings.graphicsJobs = true;
            bool prevFramePacing = PlayerSettings.Android.optimizedFramePacing;
            PlayerSettings.Android.optimizedFramePacing = true;

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            EditorUserBuildSettings.buildAppBundle = false;

            BuildSummary summary;
            try
            {
                var options = new BuildPlayerOptions
                {
                    scenes = k_Scenes,
                    locationPathName = output,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                summary = report.summary;
            }
            finally
            {
                PlayerSettings.defaultInterfaceOrientation = prevOrientation;
                PlayerSettings.allowedAutorotateToPortrait = prevPortrait;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = prevPortraitUpside;
                PlayerSettings.allowedAutorotateToLandscapeLeft = prevLandscapeLeft;
                PlayerSettings.allowedAutorotateToLandscapeRight = prevLandscapeRight;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = prevExport;
                EditorUserBuildSettings.buildAppBundle = prevAppBundle;
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, prevIl2CppConfig);
                PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, prevIl2CppCodeGen);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, prevStripping);
                PlayerSettings.Android.targetArchitectures =
                    prevArch == AndroidArchitecture.None ? AndroidArchitecture.ARM64 : prevArch;
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, prevApis);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, prevUseDefaultApis);
                PlayerSettings.graphicsJobs = prevGraphicsJobs;
                PlayerSettings.Android.optimizedFramePacing = prevFramePacing;
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"[OrigemAndroidBuild] result={summary.result} size={summary.totalSize} " +
                      $"errors={summary.totalErrors} warnings={summary.totalWarnings} output={output}");
            if (summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        private static T ParseEnum<T>(string value, T fallback) where T : struct
        {
            if (!string.IsNullOrEmpty(value)
                && Enum.TryParse(value, ignoreCase: true, out T parsed))
                return parsed;
            if (!string.IsNullOrEmpty(value))
                Debug.LogWarning($"[OrigemAndroidBuild] valor inválido '{value}' " +
                                 $"para {typeof(T).Name}; usando {fallback}.");
            return fallback;
        }

        private static GraphicsDeviceType[] ParseGraphicsApis(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "":
                case "vulkan+gles3":
                    return new[]
                    {
                        GraphicsDeviceType.Vulkan,
                        GraphicsDeviceType.OpenGLES3,
                    };
                case "vulkan":
                    return new[] { GraphicsDeviceType.Vulkan };
                case "gles3":
                    return new[] { GraphicsDeviceType.OpenGLES3 };
                default:
                    Debug.LogWarning("[OrigemAndroidBuild] -hudGraphicsApis " +
                                     $"inválido '{value}'; usando vulkan+gles3.");
                    return new[]
                    {
                        GraphicsDeviceType.Vulkan,
                        GraphicsDeviceType.OpenGLES3,
                    };
            }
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
