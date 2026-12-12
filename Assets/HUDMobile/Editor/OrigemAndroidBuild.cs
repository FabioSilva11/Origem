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
//
// GUARDAS DE RELEASE (opt-in): sem -hudReleaseBuild nada muda — é o
// build de teste/debug atual (keystore de debug, versão/code como
// estiverem). Com -hudReleaseBuild [true|false] o build é RECUSADO
// antes de tocar em PlayerSettings/saída se:
//   * bundleVersion vazio ou bundleVersionCode <= 0;
//   * versão OU code iguais aos de QUALQUER release já registrado (ou
//     code menor/igual ao maior já usado) — histórico em
//     ProjectSettings/OrigemAndroidReleaseLedger.txt (sobrescrevível com
//     -hudReleaseLedger <arquivo>), gravado só após build com sucesso;
//     ledger existente mas ilegível/corrompido também recusa
//     (fail-closed: não dá p/ provar que a versão não é repetida);
//   * keystore customizado ausente: useCustomKeystore desligado,
//     keystoreName vazio/arquivo inexistente ou keyaliasName vazio.
// Senhas NÃO são exigidas aqui (não persistem no ProjectSettings e a
// fase Gradle pode recebê-las fora daqui); só geram aviso se vazias.
// Nenhuma senha é logada. Recusa em batchmode sai com código 1.
// Master (-O3+LTO) NÃO é padrão: ganho pequeno sobre Release e custo de
// build/memória muito maior nesta VM.
//
// AUDITORIA 2026-12-11 (sem executar build): preflight fail-closed ANTES
// de criar saída/mexer em PlayerSettings — cenas existem/sem duplicata,
// target ativo Android, scripting backend IL2CPP, argumentos explícitos
// inválidos RECUSAM (antes caíam no padrão em silêncio: um typo em
// -hudIl2CppConfig Debug voltava p/ Release/OOM e "opengl" virava
// Vulkan+GLES3), release recusa IL2CPP Debug, saída fora de Assets/ e
// exceção do BuildPlayer vira falha controlada (Exit só em batchmode;
// antes uma falha no Editor GUI chamava EditorApplication.Exit).
// RISCO CONHECIDO (não corrigido aqui): o ledger é gravado quando a
// EXPORTAÇÃO Gradle sucede, não quando o APK/AAB assinado da fase 2
// sucede — se a fase 2 falhar, versão/code ficam "queimados" no ledger.
//
// AUDITORIA 2 (2026-12-11, sem executar build/cena): fail-closed também
// p/ argumento -hud* DESCONHECIDO (typo caía no padrão em silêncio) e
// presente-mas-sem-valor/vazio; saída recusada em QUALQUER ponto dentro
// do projeto ou ancestral dele (antes só Assets//raiz: ProjectSettings/
// ou Library/ passavam), se for arquivo existente ou raiz do disco;
// ledger recusado se for diretório, ficar dentro da saída ou apontar
// p/ o próprio keystore (append corromperia a chave); keystore de
// 0 bytes recusa; preflight confere módulo Android instalado, cena não
// vazia, applicationIdentifier (release) e avisa Vulkan com minSdk<24;
// Graphics Jobs só liga com Vulkan na lista (só-GLES3 não usa e a
// config ficava enganosa); TODOS os PlayerSettings anteriores são
// capturados antes de qualquer mutação e restaurados em finally mesmo
// se a mutação/BuildPlayer lançar (antes mutação parcial vazava).
//
// AUDITORIA 3 (2026-12-12, sem executar build/cena/APK): furos de
// preflight/restauração fechados sem mudar versão/keystore/cenas:
//   * crash/OOM/kill durante o BuildPlayer nunca roda o finally e os
//     settings mutados vazavam p/ o ProjectSettings: agora um sentinel
//     (ProjectSettings/OrigemAndroidBuildRestore.txt) com o snapshot
//     anterior é gravado ANTES de mutar e só apagado após restauração
//     completa+verificada; se ele existir na entrada, o snapshot é
//     restaurado antes de qualquer guarda/build (ilegível = recusa).
//   * restauração era uma cadeia única: um setter lançando no finally
//     impedia restaurar o resto e mascarava o resultado. Agora cada
//     setter/SaveAssets é isolado, falhas são coletadas, a restauração
//     é VERIFICADA relendo os settings, e qualquer falha sai com
//     código 1, mantém o sentinel e NÃO grava o ledger de release.
//   * captura dos settings anteriores ficava fora de try e depois de
//     criar a saída: getter lançando propagava sem ExitBatch e com
//     resíduo. Agora captura+sentinel vêm antes de criar a saída.
//   * argumento -hud* duplicado: o primeiro vencia em silêncio
//     (-hudReleaseBuild false ... -hudReleaseBuild desligava as
//     guardas); variante de caixa (-HudReleaseBuild) nem era vista.
//     Ambos recusam. Valor separado vazio/só espaços também recusa.
//   * saída/ledger via symlink podiam apontar p/ dentro do projeto ou
//     p/ o keystore (GetFullPath não resolve link): componente symlink
//     abaixo do ancestral comum com o projeto recusa. Saída contendo o
//     keystore recusa em qualquer modo; release com saída não vazia
//     recusa (Gradle velho publicável por engano; debug só avisa).
//   * ledger dentro de Assets/Library/Packages/Temp ou sem extensão
//     .txt recusa (append viraria asset/corromperia arquivo do Unity).
//   * preflight: compilando/atualizando, androidBuildSystem != Gradle,
//     cena carregada com alterações não salvas (release recusa; o build
//     usa o arquivo em disco), applicationIdentifier malformado
//     (release recusa), targetSdk < minSdk, GUID de cena duplicado,
//     APIs gráficas anteriores vazias/inválidas sem "automatic" (não
//     restauráveis), keystore customizado quebrado também no debug
//     (falhava tarde, após mutar settings), split/per-CPU só avisam.
//
// AUDITORIA 4 (2026-12-12, sem executar build/cena/APK): symlink
// QUEBRADO era invisível (File/Directory.Exists=false) — ledger
// quebrado p/ dentro de Assets/keystore era criado pelo append e
// saída/ledger passavam na guarda de symlink; agora componente
// presente na listagem do pai mas inexistente recusa. Tmp do sentinel
// via WriteAllText seguia symlink e truncava o alvo (ex.:
// ProjectSettings.asset): agora delete+CreateNew+fsync, e tmp órfão
// de crash na escrita é limpo na entrada. Ledger == sentinel recusado
// (recovery apagaria o histórico; append corromperia o parse).
// Enum.TryParse aceitava "Low, Medium" (=High) e numérico: só nome
// exato. applicationIdentifier com segmento começando "_" recusado
// (aapt/AGP exige letra; o comentário já dizia isso). APIs gráficas
// anteriores inválidas/duplicadas recusam mesmo com "automatic"
// (Restore tentava reaplicá-las e o sentinel ficava preso). Keystore
// via symlink recusa (ledger/saída aliasariam o alvo real sem o
// caminho mostrar). Exceção não tratada em qualquer fase (getter do
// preflight, GetFullPath de argumento, enumerar saída) agora vira
// log+ExitBatch(1) em vez de propagar com código de saída incerto;
// se for após a mutação, o sentinel permanece p/ recovery. Ledger/
// sentinel com cap de tamanho e append com fsync.
//
// AUDITORIA 5 (2026-12-12, sem executar build/cena/APK): "--hud*"
// (dois ou mais hífens, convenção comum fora do Unity) não começa
// com "-hud", então passava despercebido: "--hudReleaseBuild"
// virava build debug SEM guardas de keystore/ledger e com exit 0,
// e "--hudIl2CppConfig=Debug" caía no padrão Release. Agora
// qualquer "-...-hud*" que não seja a forma exata "-hud*" recusa.
//
// AUDITORIA 6 (2026-12-12, sem executar build/cena/APK): ledger sem
// '\n' final (edição manual) fundia o append na última linha e a
// versão/code novos sumiam do histórico (repetição liberada em
// silêncio) — append agora separa a linha e o parse exige exatamente
// 'versão|code|utc' (linha fundida antiga recusa, não mascara). O
// ledger é relido/revalidado logo antes do append (build longo:
// registro concorrente no mesmo ledger não vira duplicata silenciosa)
// e sucesso sem build.gradle/settings.gradle na saída não grava
// ledger nem sai 0. Saída contendo o ledger recusava só em release e
// contendo o keystore só com custom ligado: um build debug podia
// apagar ledger/chave — agora recusa em qualquer modo. Keystore
// relativo resolvia pelo CWD antes da raiz do projeto (validava o
// arquivo errado se os dois existissem). Sentinel symlink quebrado
// era invisível (Exists=false): recovery seguia, WriteSentinel
// travava no Move e TryDeleteSentinel dizia sucesso sem apagar nada.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            try
            {
                ExportGradleInternal();
            }
            catch (Exception e)
            {
                // Getter do preflight/guardas, GetFullPath de argumento
                // inválido, enumerar a saída etc. lançando fora dos
                // try locais propagava p/ fora do executeMethod com
                // código de saída a critério do Unity. Se a exceção
                // foi após a mutação, o finally já restaurou ou o
                // sentinel ficou p/ a próxima execução recuperar.
                // (Se EditorApplication.Exit lançar p/ desenrolar, o
                // segundo ExitBatch abaixo relança com o mesmo código.)
                Debug.LogError("[OrigemAndroidBuild] exceção não tratada: "
                               + e);
                ExitBatch(1);
            }
        }

        private static void ExportGradleInternal()
        {
            string projectDir =
                Directory.GetParent(Application.dataPath)?.FullName;
            if (string.IsNullOrEmpty(projectDir))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: não " +
                    $"foi possível resolver a raiz do projeto a partir de " +
                    $"Application.dataPath='{Application.dataPath}'.");
                ExitBatch(1);
                return;
            }
            // Sentinel de um build anterior que morreu no meio (crash/
            // OOM/kill: o finally nunca rodou e os settings mutados
            // vazaram). Restaurar ANTES de ler PlayerSettings p/ as
            // guardas; se não der p/ restaurar com certeza, recusar.
            if (!TryRecoverPreviousSettings(projectDir))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "settings de um build anterior interrompido não " +
                    "puderam ser restaurados (ver acima). Nenhum build " +
                    "foi gerado.");
                ExitBatch(1);
                return;
            }
            // Typo em -hud* (ex.: -hudIl2CppConfg Debug) era ignorado e o
            // build caía no padrão Release/Vulkan+GLES3: recusar qualquer
            // argumento -hud* fora da lista conhecida, antes de tudo.
            if (!ValidateKnownHudArgs())
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "argumento -hud* desconhecido (ver acima). " +
                    "Nenhuma saída/PlayerSettings foi tocada.");
                ExitBatch(1);
                return;
            }
            bool releaseBuild = IsReleaseBuildRequested();
            string releaseVersion = (PlayerSettings.bundleVersion ?? string.Empty).Trim();
            int releaseCode = PlayerSettings.Android.bundleVersionCode;
            string releaseLedger = ResolveLedgerPath(projectDir);
            if (releaseLedger == null)
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "-hudReleaseLedger sem valor/vazio. " +
                    "Nenhuma saída/PlayerSettings foi tocada.");
                ExitBatch(1);
                return;
            }
            if (releaseBuild)
            {
                // Guardas ANTES de criar saída ou mexer em PlayerSettings:
                // build recusado não deixa resíduo nem altera o projeto.
                if (!ValidateReleaseGuards(projectDir, releaseLedger,
                        releaseVersion, releaseCode))
                {
                    Debug.LogError("[OrigemAndroidBuild] BUILD RELEASE RECUSADO " +
                        $"(version='{releaseVersion}' code={releaseCode}). " +
                        "Corrija os itens acima e rode de novo; nenhum build foi gerado.");
                    ExitBatch(1);
                    return;
                }
                Debug.Log("[OrigemAndroidBuild] guardas de release OK: " +
                          $"version='{releaseVersion}' code={releaseCode} " +
                          $"keystore='{Path.GetFileName(PlayerSettings.Android.keystoreName)}' " +
                          $"ledger='{releaseLedger}'.");
            }
            else
            {
                Debug.Log("[OrigemAndroidBuild] modo teste/debug (sem " +
                          "-hudReleaseBuild): guardas de release ignoradas, " +
                          $"version='{releaseVersion}' code={releaseCode}, " +
                          "assinatura conforme PlayerSettings (comportamento atual).");
            }

            // Configuração de performance (ver cabeçalho), com fallback por
            // argumento se a memória da VM não aguentar. Argumento explícito
            // inválido RECUSA o build (fail-closed) em vez de cair no
            // padrão: typo não pode trocar Debug->Release nem GLES3->Vulkan.
            if (!TryGetArg("-hudIl2CppConfig", out string il2CppConfigArg)
                || !TryParseEnum(il2CppConfigArg,
                    Il2CppCompilerConfiguration.Release, out var il2CppConfig)
                || !TryGetArg("-hudIl2CppCodeGen", out string il2CppCodeGenArg)
                || !TryParseEnum(il2CppCodeGenArg,
                    Il2CppCodeGeneration.OptimizeSize, out var il2CppCodeGen)
                || !TryGetArg("-hudManagedStripping", out string strippingArg)
                || !TryParseEnum(strippingArg,
                    ManagedStrippingLevel.Low, out var stripping)
                || !TryGetArg("-hudGraphicsApis", out string graphicsApisArg)
                || !TryParseGraphicsApis(graphicsApisArg,
                    out GraphicsDeviceType[] apis))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "argumento de configuração inválido (ver acima). " +
                    "Nenhuma saída/PlayerSettings foi tocada.");
                ExitBatch(1);
                return;
            }
            if (releaseBuild
                && il2CppConfig == Il2CppCompilerConfiguration.Debug)
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RELEASE RECUSADO: " +
                    "-hudIl2CppConfig Debug (-O0) não é release. Use " +
                    "Release/Master, ou tire -hudReleaseBuild p/ build de teste.");
                ExitBatch(1);
                return;
            }
            if (releaseBuild && stripping == ManagedStrippingLevel.Disabled)
                Debug.LogWarning("[OrigemAndroidBuild] release com managed " +
                    "stripping Disabled: APK maior/startup mais lento.");
            if (stripping == ManagedStrippingLevel.Medium
                || stripping == ManagedStrippingLevel.High)
                Debug.LogWarning($"[OrigemAndroidBuild] managed stripping " +
                    $"{stripping} pode remover código usado só via " +
                    "reflexão (Netcode/serialização); teste o APK no " +
                    "aparelho antes de publicar.");
            // Graphics Jobs só atua em Vulkan/Metal/D3D12: ligar num
            // build só-GLES3 não ajuda e o log/config mentiria.
            bool useGraphicsJobs = apis.Contains(GraphicsDeviceType.Vulkan);
            Debug.Log("[OrigemAndroidBuild] config: " +
                      $"il2cpp={il2CppConfig}/{il2CppCodeGen} " +
                      $"stripping={stripping} apis={string.Join("+", apis)} " +
                      $"graphicsJobs={(useGraphicsJobs ? "on" : "off (sem Vulkan)")} " +
                      "framePacing=on");

            // Preflight (cenas/target/backend) antes de criar saída ou
            // mexer em PlayerSettings: recusa não deixa resíduo.
            if (!ValidatePreflight(projectDir, apis, releaseBuild))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO no " +
                    "preflight (ver acima). Nenhum build foi gerado.");
                ExitBatch(1);
                return;
            }

            if (!TryGetArg("-hudBuildOutput", out string outputArg))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "-hudBuildOutput sem valor/vazio. " +
                    "Nenhuma saída/PlayerSettings foi tocada.");
                ExitBatch(1);
                return;
            }
            string output = outputArg == null
                ? Path.GetFullPath(Path.Combine(projectDir, "..", "..",
                    "builds-android", "gradle-hud"))
                : Path.GetFullPath(Path.IsPathRooted(outputArg)
                    ? outputArg
                    : Path.Combine(projectDir, outputArg));
            string projectRoot = Path.GetFullPath(projectDir);
            // Dentro do projeto (Assets/ importa o Gradle como asset;
            // ProjectSettings/Library/Packages corrompem o projeto) ou
            // ancestral dele (dump do Gradle por cima da árvore) recusa.
            // GetFullPath não resolve symlink: componente link abaixo do
            // ancestral comum com o projeto também recusa (pode apontar
            // p/ dentro do projeto/keystore sem aparecer no caminho).
            if (string.Equals(output, Path.GetPathRoot(output),
                    StringComparison.OrdinalIgnoreCase)
                || IsSameOrInside(output, projectRoot)
                || IsSameOrInside(projectRoot, output)
                || HasSymlinkComponent(output, projectRoot))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    $"-hudBuildOutput '{output}' é a raiz do disco, fica " +
                    "dentro do projeto, é ancestral dele ou passa por " +
                    "symlink. Escolha uma pasta real fora do projeto.");
                ExitBatch(1);
                return;
            }
            if (File.Exists(output))
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    $"-hudBuildOutput '{output}' é um arquivo existente, " +
                    "não uma pasta.");
                ExitBatch(1);
                return;
            }
            if (IsSameOrInside(releaseLedger, output))
            {
                // Ledger dentro da saída: o export/Gradle pode apagá-lo
                // ou empacotá-lo, e a guarda de versão repetida some.
                // Vale também no debug: ele é o build frequente e
                // apagaria o histórico sem nem usar o ledger.
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    $"ledger '{releaseLedger}' fica dentro da pasta de " +
                    $"saída '{output}'.");
                ExitBatch(1);
                return;
            }
            // Export por cima da pasta que contém o keystore pode
            // apagar/sobrescrever a chave de assinatura (qualquer modo,
            // mesmo com custom desligado: a chave continua no disco).
            {
                string keystoreName =
                    (PlayerSettings.Android.keystoreName ?? string.Empty)
                        .Trim();
                string keystoreFile = string.IsNullOrEmpty(keystoreName)
                    ? null
                    : ResolveExistingFile(projectDir, keystoreName);
                if (keystoreFile != null
                    && IsSameOrInside(keystoreFile, output))
                {
                    Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                        $"a pasta de saída '{output}' contém o keystore " +
                        $"'{keystoreFile}'; o export poderia apagá-lo.");
                    ExitBatch(1);
                    return;
                }
            }
            if (Directory.Exists(output)
                && Directory.EnumerateFileSystemEntries(output).Any())
            {
                if (releaseBuild)
                {
                    // Gradle velho na saída de um release pode ser
                    // publicado por engano achando que é o novo.
                    Debug.LogError("[OrigemAndroidBuild] BUILD RELEASE " +
                        $"RECUSADO: pasta de saída não vazia: '{output}'. " +
                        "Limpe-a ou escolha outra pasta.");
                    ExitBatch(1);
                    return;
                }
                Debug.LogWarning("[OrigemAndroidBuild] pasta de saída já " +
                    $"existe e não está vazia: '{output}'. Arquivos de um " +
                    "export anterior podem sobrar no Gradle/APK; limpe-a " +
                    "antes se as cenas/assets mudaram.");
            }
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(output));
                if (drive.IsReady
                    && drive.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                    Debug.LogWarning("[OrigemAndroidBuild] pouco espaço " +
                        $"livre no disco da saída: " +
                        $"{drive.AvailableFreeSpace / (1024 * 1024)} MB; " +
                        "IL2CPP+Gradle precisam de vários GB.");
            }
            catch (Exception)
            {
                // DriveInfo é só aviso; nunca bloquear por ele.
            }

            // Capturar TUDO antes de criar a saída/mutar qualquer coisa,
            // com falha controlada: getter lançando aqui não pode
            // propagar sem ExitBatch nem deixar resíduo.
            SettingsSnapshot prev;
            try
            {
                prev = SettingsSnapshot.Capture();
            }
            catch (Exception e)
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: " +
                    "falha capturando os settings atuais p/ restauração: " +
                    e.Message);
                ExitBatch(1);
                return;
            }
            if (prev.Arch == AndroidArchitecture.None)
                Debug.LogWarning("[OrigemAndroidBuild] targetArchitectures " +
                    "estava None; ao restaurar ficará ARM64 (None não é " +
                    "restaurável sem quebrar o próximo build).");
            // Sentinel ANTES de mutar: se o processo morrer no meio
            // (OOM/kill — o finally nunca roda), a próxima execução
            // restaura este snapshot antes de qualquer guarda/build.
            // Sem sentinel gravado, não mutar (fail-closed).
            string sentinelPath = SentinelPath(projectDir);
            try
            {
                WriteSentinel(sentinelPath, prev);
            }
            catch (Exception e)
            {
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: não " +
                    $"foi possível gravar o sentinel de restauração " +
                    $"'{sentinelPath}': {e.Message}");
                ExitBatch(1);
                return;
            }
            try
            {
                Directory.CreateDirectory(output);
            }
            catch (Exception e)
            {
                // Settings ainda não foram mutados: sentinel não é
                // mais necessário.
                if (!TryDeleteSentinel(sentinelPath))
                    Debug.LogWarning("[OrigemAndroidBuild] não foi " +
                        $"possível apagar o sentinel '{sentinelPath}'; a " +
                        "próxima execução restaurará este snapshot.");
                Debug.LogError("[OrigemAndroidBuild] BUILD RECUSADO: não " +
                    $"foi possível criar a pasta de saída '{output}': " +
                    e.Message);
                ExitBatch(1);
                return;
            }

            BuildReport report = null;
            var restoreFailures = new List<string>();
            try
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android,
                    il2CppConfig);
                PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android,
                    il2CppCodeGen);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android,
                    stripping);
                // IL2CPP (ARM64). Mono não suporta ARM64 no Unity 6.
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, apis);
                // Graphics Jobs (só Vulkan aqui) e frame pacing
                // otimizado do Android (Swappy): menos jitter de
                // apresentação, sem custo visual.
                PlayerSettings.graphicsJobs = useGraphicsJobs;
                PlayerSettings.Android.optimizedFramePacing = true;
                // Paisagem travada (jogo mobile), restaurando ao final.
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
                EditorUserBuildSettings.buildAppBundle = false;

                var options = new BuildPlayerOptions
                {
                    scenes = k_Scenes,
                    locationPathName = output,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                };
                report = BuildPipeline.BuildPlayer(options);
            }
            catch (Exception e)
            {
                // Sem isto a exceção propagava p/ fora do executeMethod e o
                // código de saída em batchmode ficava a critério do Unity.
                Debug.LogError("[OrigemAndroidBuild] exceção aplicando " +
                               "configuração ou no BuildPlayer: " + e);
            }
            finally
            {
                // Cada setter isolado: um lançando não pode impedir
                // restaurar o resto nem mascarar o resultado do build.
                restoreFailures.AddRange(prev.Restore());
                try
                {
                    AssetDatabase.SaveAssets();
                }
                catch (Exception e)
                {
                    restoreFailures.Add("AssetDatabase.SaveAssets: "
                                        + e.Message);
                }
                if (restoreFailures.Count == 0)
                    restoreFailures.AddRange(prev.VerifyRestored());
            }
            if (restoreFailures.Count > 0)
            {
                foreach (string failure in restoreFailures)
                    Debug.LogError("[OrigemAndroidBuild] falha restaurando " +
                                   "settings: " + failure);
                Debug.LogError("[OrigemAndroidBuild] settings NÃO foram " +
                    "restaurados por completo; sentinel mantido em " +
                    $"'{sentinelPath}' p/ a próxima execução restaurar. " +
                    (releaseBuild
                        ? "Ledger de release NÃO gravado: se este build " +
                          "for publicado, registre " +
                          $"version='{releaseVersion}' code={releaseCode} " +
                          "manualmente no ledger."
                        : "Confira os PlayerSettings antes do próximo build."));
                ExitBatch(1);
                return;
            }
            bool sentinelDeleted = TryDeleteSentinel(sentinelPath);
            if (!sentinelDeleted)
                Debug.LogError("[OrigemAndroidBuild] settings restaurados, " +
                    $"mas não foi possível apagar o sentinel " +
                    $"'{sentinelPath}'; a próxima execução vai restaurar " +
                    "este snapshot de novo (apague-o manualmente se os " +
                    "settings atuais já estiverem corretos).");
            if (report == null)
            {
                Debug.LogError("[OrigemAndroidBuild] result=Exception " +
                               $"output={output}");
                ExitBatch(1);
                return;
            }
            BuildSummary summary = report.summary;
            Debug.Log($"[OrigemAndroidBuild] result={summary.result} size={summary.totalSize} " +
                      $"errors={summary.totalErrors} warnings={summary.totalWarnings} output={output}");
            if (summary.result != BuildResult.Succeeded
                || summary.totalErrors > 0)
                ExitBatch(1);
            else if (!File.Exists(Path.Combine(output, "build.gradle"))
                     || !File.Exists(Path.Combine(output,
                         "settings.gradle")))
            {
                // Sucesso reportado sem projeto Gradle na saída (ex.:
                // buildScriptsOnly/export parcial): sair 0 e gravar o
                // ledger queimaria versão/code sem nada publicável.
                Debug.LogError("[OrigemAndroidBuild] BuildPlayer " +
                    "reportou sucesso, mas a saída não contém " +
                    $"build.gradle/settings.gradle: '{output}'. Ledger " +
                    "NÃO gravado; confira o export antes de publicar.");
                ExitBatch(1);
            }
            else if (releaseBuild
                     && !TryWriteReleaseLedger(projectDir, releaseLedger,
                         releaseVersion, releaseCode))
            {
                // Build gerado mas sem registro: o próximo release poderia
                // repetir versão/code. Sinalizar falha p/ não publicar
                // antes de registrar manualmente version/code no ledger.
                Debug.LogError("[OrigemAndroidBuild] build release gerado, mas " +
                    $"NÃO foi possível gravar o ledger '{releaseLedger}'. " +
                    $"Registre version='{releaseVersion}' code={releaseCode} " +
                    "manualmente antes de publicar/repetir o build.");
                ExitBatch(1);
            }
            else if (!sentinelDeleted)
                // Ledger já gravado acima; só sinalizar o sentinel preso.
                ExitBatch(1);
        }

        // -hudReleaseBuild | -hudReleaseBuild true|false|1|0 |
        // -hudReleaseBuild=true. Ausente = teste/debug (padrão atual).
        private static bool IsReleaseBuildRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-hudReleaseBuild")
                {
                    if (i + 1 < args.Length && IsBoolToken(args[i + 1], out bool value))
                        return value;
                    if (i + 1 < args.Length
                        && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                        Debug.LogWarning("[OrigemAndroidBuild] " +
                            $"-hudReleaseBuild com valor inválido " +
                            $"'{args[i + 1]}'; tratando como release " +
                            "(fail-closed).");
                    return true;
                }
                const string prefix = "-hudReleaseBuild=";
                if (args[i].StartsWith(prefix, StringComparison.Ordinal))
                {
                    if (IsBoolToken(args[i].Substring(prefix.Length), out bool value))
                        return value;
                    Debug.LogWarning("[OrigemAndroidBuild] -hudReleaseBuild com " +
                        $"valor inválido '{args[i].Substring(prefix.Length)}'; " +
                        "tratando como release (fail-closed).");
                    return true;
                }
            }
            return false;
        }

        private static bool IsBoolToken(string token, out bool value)
        {
            switch ((token ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "true":
                case "1":
                    value = true;
                    return true;
                case "false":
                case "0":
                    value = false;
                    return true;
                default:
                    value = false;
                    return false;
            }
        }

        // null = -hudReleaseLedger presente mas sem valor/vazio (recusar;
        // antes caía no ledger padrão em silêncio).
        private static string ResolveLedgerPath(string projectDir)
        {
            if (!TryGetArg("-hudReleaseLedger", out string custom))
                return null;
            if (custom == null)
                return Path.Combine(projectDir, "ProjectSettings",
                    "OrigemAndroidReleaseLedger.txt");
            return Path.IsPathRooted(custom)
                ? Path.GetFullPath(custom)
                : Path.GetFullPath(Path.Combine(projectDir, custom));
        }

        private static bool IsSameOrInside(string path, string dir)
        {
            string fullPath = Path.GetFullPath(path);
            string fullDir = Path.GetFullPath(dir)
                .TrimEnd(Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            return string.Equals(fullPath, fullDir,
                       StringComparison.OrdinalIgnoreCase)
                   || fullPath.StartsWith(
                       fullDir + Path.DirectorySeparatorChar,
                       StringComparison.OrdinalIgnoreCase);
        }

        // true = pode gerar. Loga TODOS os problemas de uma vez.
        private static bool ValidateReleaseGuards(string projectDir,
            string ledgerPath, string version, int code)
        {
            var problems = new List<string>();

            if (string.IsNullOrEmpty(version))
                problems.Add("bundleVersion vazio (PlayerSettings > Version).");
            else if (version.IndexOfAny(new[] { '|', '=', '\r', '\n' }) >= 0)
                problems.Add($"bundleVersion '{version}' contém caractere inválido (|, =, quebra de linha).");
            if (code <= 0)
                problems.Add($"bundleVersionCode={code} inválido (deve ser >= 1).");
            if (!string.IsNullOrEmpty(version)
                && !version.All(c => char.IsDigit(c) || c == '.'))
                Debug.LogWarning($"[OrigemAndroidBuild] bundleVersion " +
                    $"'{version}' fora do formato numérico x.y.z; a loja " +
                    "aceita, mas confira se não é erro de digitação.");

            // Ledger dentro de Assets/ viraria asset importado (e o
            // append dispararia reimport no meio do build); em
            // Library/Packages/Temp ele some ou corrompe o Unity.
            foreach (string forbidden in new[]
                         { "Assets", "Library", "Packages", "Temp" })
                if (IsSameOrInside(ledgerPath,
                        Path.Combine(projectDir, forbidden)))
                    problems.Add($"ledger de releases '{ledgerPath}' fica " +
                        $"dentro de {forbidden}/ do projeto; use " +
                        "ProjectSettings/ ou uma pasta fora do projeto.");
            if (!string.Equals(Path.GetExtension(ledgerPath), ".txt",
                    StringComparison.OrdinalIgnoreCase))
                problems.Add($"ledger de releases '{ledgerPath}' sem " +
                    "extensão .txt; append num arquivo do Unity/projeto " +
                    "poderia corrompê-lo.");
            if (HasSymlinkComponent(ledgerPath, projectDir))
                problems.Add($"ledger de releases '{ledgerPath}' passa " +
                    "por symlink; o append poderia cair em outro arquivo " +
                    "(ex.: o keystore). Use o caminho real.");
            if (string.Equals(Path.GetFullPath(ledgerPath),
                    SentinelPath(projectDir),
                    StringComparison.OrdinalIgnoreCase))
                // Recovery de crash apagaria o histórico do ledger, e
                // o append do release corromperia o parse do sentinel.
                problems.Add("ledger de releases aponta p/ o sentinel " +
                    $"de restauração '{ledgerPath}'; escolha outro arquivo.");
            if (Directory.Exists(ledgerPath))
                problems.Add($"ledger de releases '{ledgerPath}' é um " +
                    "diretório, não um arquivo.");
            else if (File.Exists(ledgerPath))
            {
                if (!TryReadReleaseLedger(ledgerPath, out List<string> pastVersions,
                        out List<int> pastCodes))
                {
                    problems.Add($"ledger de releases ilegível/corrompido: " +
                        $"'{ledgerPath}'. Corrija-o (uma linha " +
                        "'versão|code|utc' por release) ou apague-o " +
                        "conscientemente; sem ele não dá para provar que " +
                        "versão/code não são repetidos.");
                }
                else
                {
                    if (pastVersions.Exists(v => string.Equals(v, version,
                            StringComparison.OrdinalIgnoreCase)))
                        problems.Add($"versão repetida: bundleVersion '{version}' " +
                            "já foi usada em release registrado. Aumente a versão.");
                    if (pastCodes.Contains(code))
                        problems.Add($"code repetido: bundleVersionCode {code} " +
                            "já foi usado em release registrado. Aumente o code.");
                    else if (code > 0 && pastCodes.Count > 0
                             && code < pastCodes.Max())
                        problems.Add($"bundleVersionCode {code} menor que o maior " +
                            $"já usado ({pastCodes.Max()}); code deve só subir.");
                }
            }
            else
            {
                Debug.Log("[OrigemAndroidBuild] nenhum release anterior " +
                          $"registrado ('{ledgerPath}'); este será o primeiro " +
                          "do ledger se o build tiver sucesso.");
            }

            if (!PlayerSettings.Android.useCustomKeystore)
                problems.Add("keystore customizado desligado " +
                    "(PlayerSettings > Publishing Settings > Custom Keystore): " +
                    "release sairia assinado com a chave de debug.");
            string keystoreName = (PlayerSettings.Android.keystoreName ?? string.Empty).Trim();
            string keystoreFile = string.IsNullOrEmpty(keystoreName)
                ? null
                : ResolveExistingFile(projectDir, keystoreName);
            if (string.IsNullOrEmpty(keystoreName))
                problems.Add("keystore ausente: keystoreName vazio.");
            else if (keystoreFile == null)
                problems.Add($"keystore ausente: arquivo '{keystoreName}' " +
                    "não encontrado (nem como caminho absoluto, nem " +
                    "relativo à raiz do projeto).");
            else if (new FileInfo(keystoreFile).Length == 0)
                problems.Add($"keystore vazio (0 bytes): '{keystoreFile}'.");
            else if (string.Equals(keystoreFile, Path.GetFullPath(ledgerPath),
                         StringComparison.OrdinalIgnoreCase))
                // Append do ledger corromperia a chave de assinatura.
                problems.Add("ledger de releases aponta p/ o próprio " +
                    $"keystore '{keystoreFile}'; escolha outro arquivo.");
            if (string.IsNullOrEmpty(
                    (PlayerSettings.Android.keyaliasName ?? string.Empty).Trim()))
                problems.Add("keyaliasName vazio (alias da chave de release).");

            if (problems.Count == 0
                && (string.IsNullOrEmpty(PlayerSettings.Android.keystorePass)
                    || string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass)))
                Debug.LogWarning("[OrigemAndroidBuild] senhas do keystore/alias " +
                    "não informadas nesta sessão do Editor; a assinatura pode " +
                    "falhar ou depender da fase Gradle. (Senhas não são logadas.)");

            foreach (string problem in problems)
                Debug.LogError("[OrigemAndroidBuild] guarda de release: " + problem);
            return problems.Count == 0;
        }

        private static string ResolveExistingFile(string projectDir, string path)
        {
            if (Path.IsPathRooted(path))
                return File.Exists(path) ? Path.GetFullPath(path) : null;
            // Relativo é relativo à raiz do projeto (como o Unity
            // resolve o keystoreName): tentar o CWD primeiro validava
            // outro arquivo quando os dois existiam (tamanho/symlink/
            // ledger==keystore conferidos no arquivo errado). CWD só
            // como reserva, se não houver o arquivo no projeto.
            string relative = Path.GetFullPath(Path.Combine(projectDir, path));
            if (File.Exists(relative))
                return relative;
            return File.Exists(path) ? Path.GetFullPath(path) : null;
        }

        // Ledger: uma linha "versão|code|utc" por release (histórico,
        // não só o último — repetir versão antiga também é recusado).
        private static bool TryReadReleaseLedger(string ledgerPath,
            out List<string> versions, out List<int> codes)
        {
            versions = new List<string>();
            codes = new List<int>();
            try
            {
                // Ledger é uma linha por release: arquivo gigante é
                // caminho errado/corrompido, não histórico (ReadAllLines
                // sem cap estouraria a memória da VM).
                if (new FileInfo(ledgerPath).Length > 10 * 1024 * 1024)
                {
                    Debug.LogError("[OrigemAndroidBuild] ledger " +
                        $"'{ledgerPath}' maior que 10 MB; recusando.");
                    return false;
                }
                foreach (string rawLine in File.ReadAllLines(ledgerPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                        continue;
                    string[] parts = line.Split('|');
                    // Exatamente 'versão|code|utc': campo a mais é
                    // linha fundida (append sem '\n' anterior) cujo
                    // segundo registro ficaria invisível e a repetição
                    // seria liberada — recusar p/ correção manual.
                    if (parts.Length != 3
                        || string.IsNullOrEmpty(parts[0].Trim())
                        || !int.TryParse(parts[1].Trim(), out int pastCode)
                        || pastCode <= 0
                        || string.IsNullOrEmpty(parts[2].Trim()))
                        return false;
                    versions.Add(parts[0].Trim());
                    codes.Add(pastCode);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[OrigemAndroidBuild] erro lendo ledger " +
                               $"'{ledgerPath}': {e.Message}");
                return false;
            }
            // Arquivo existe mas sem nenhum registro válido = corrompido
            // (fail-closed), não "primeiro release".
            return versions.Count > 0;
        }

        private static bool TryWriteReleaseLedger(string projectDir,
            string ledgerPath, string version, int code)
        {
            try
            {
                // Revalidar logo antes do append: o build leva minutos
                // e outro release pode ter registrado versão/code (ou
                // trocado o ledger por symlink/diretório) nesse meio
                // tempo. Duplicata aqui = não anexar e sair com erro
                // p/ este build não ser publicado.
                if (Directory.Exists(ledgerPath)
                    || HasSymlinkComponent(ledgerPath, projectDir))
                {
                    Debug.LogError("[OrigemAndroidBuild] ledger " +
                        $"'{ledgerPath}' virou diretório ou passou a " +
                        "passar por symlink durante o build; não gravado.");
                    return false;
                }
                bool needsNewline = false;
                if (File.Exists(ledgerPath))
                {
                    if (!TryReadReleaseLedger(ledgerPath,
                            out List<string> pastVersions,
                            out List<int> pastCodes)
                        || pastVersions.Exists(v => string.Equals(v,
                            version, StringComparison.OrdinalIgnoreCase))
                        || pastCodes.Contains(code)
                        || (pastCodes.Count > 0 && code < pastCodes.Max()))
                    {
                        Debug.LogError("[OrigemAndroidBuild] ledger " +
                            $"'{ledgerPath}' mudou durante o build e já " +
                            $"contém version='{version}'/code={code} (ou " +
                            "ficou ilegível); registro NÃO anexado.");
                        return false;
                    }
                    // Sem '\n' final (edição manual), o append fundiria
                    // na última linha e este registro sumiria do parse.
                    using (var reader = new FileStream(ledgerPath,
                               FileMode.Open, FileAccess.Read,
                               FileShare.Read))
                    {
                        if (reader.Length > 0)
                        {
                            reader.Seek(-1, SeekOrigin.End);
                            needsNewline = reader.ReadByte() != '\n';
                        }
                    }
                }
                string dir = Path.GetDirectoryName(ledgerPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                // CreateNew (não WriteAllText): se um symlink quebrado
                // surgiu após as guardas, criar pelo link gravaria no
                // alvo; CreateNew falha e o build sai com erro.
                // Append com Flush(true): crash após o sucesso não pode
                // perder a linha e liberar repetir versão/code.
                using (var stream = new FileStream(ledgerPath,
                           File.Exists(ledgerPath)
                               ? FileMode.Append
                               : FileMode.CreateNew,
                           FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream))
                {
                    if (stream.Length == 0)
                        writer.Write(
                            "# Releases Android gerados por " +
                            "OrigemAndroidBuild (-hudReleaseBuild).\n" +
                            "# Formato: versão|code|utc — guarda contra " +
                            "repetir versão/code.\n");
                    else if (needsNewline)
                        writer.Write("\n");
                    writer.Write(
                        $"{version}|{code}|{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}\n");
                    writer.Flush();
                    stream.Flush(true);
                }
                Debug.Log("[OrigemAndroidBuild] ledger de release atualizado: " +
                          $"version='{version}' code={code} arquivo='{ledgerPath}'.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[OrigemAndroidBuild] erro gravando ledger " +
                               $"'{ledgerPath}': {e.Message}");
                return false;
            }
        }

        // Só sai do processo em batchmode: no Editor GUI uma recusa/falha
        // não pode fechar o Editor do usuário.
        private static void ExitBatch(int code)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
        }

        // Preflight sem efeitos colaterais: cenas, target e backend.
        // BuildPlayerOptions.scenes ignora o EditorBuildSettings, então
        // divergência com ele é só aviso; cena ausente/duplicada recusa.
        private static bool ValidatePreflight(string projectDir,
            GraphicsDeviceType[] apis, bool releaseBuild)
        {
            var problems = new List<string>();

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                problems.Add("Editor compilando/atualizando assets; " +
                    "BuildPlayer agora falharia ou usaria assemblies " +
                    "velhas. Espere terminar e rode de novo.");
            // exportAsGoogleAndroidProject pressupõe o sistema Gradle;
            // outro sistema exportaria outra coisa (ou nada) na saída.
            if (EditorUserBuildSettings.androidBuildSystem
                != AndroidBuildSystem.Gradle)
                problems.Add("androidBuildSystem é " +
                    $"{EditorUserBuildSettings.androidBuildSystem}, não " +
                    "Gradle; a exportação p/ a fase 2 pressupõe Gradle.");
            // O build usa as cenas EM DISCO: alteração não salva numa
            // cena carregada ficaria fora do APK em silêncio.
            for (int i = 0;
                 i < UnityEngine.SceneManagement.SceneManager.loadedSceneCount;
                 i++)
            {
                var loaded =
                    UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!loaded.isDirty)
                    continue;
                string dirty = "cena carregada com alterações não " +
                    $"salvas: '{(string.IsNullOrEmpty(loaded.path) ? loaded.name : loaded.path)}' " +
                    "(o build usa o arquivo em disco).";
                if (releaseBuild)
                    problems.Add(dirty + " Salve antes do release.");
                else
                    Debug.LogWarning("[OrigemAndroidBuild] " + dirty);
            }
            if (EditorUserBuildSettings.buildScriptsOnly)
                Debug.LogWarning("[OrigemAndroidBuild] " +
                    "buildScriptsOnly ligado no Editor; se ele afetar " +
                    "este BuildPlayer, a saída não terá o projeto " +
                    "Gradle e o build sairá com erro sem gravar ledger.");
            if (PlayerSettings.Android.splitApplicationBinary
                || PlayerSettings.Android.buildApkPerCpuArchitecture)
                Debug.LogWarning("[OrigemAndroidBuild] " +
                    "splitApplicationBinary/buildApkPerCpuArchitecture " +
                    "ligado(s): o Gradle exportado gera pacotes " +
                    "divididos/APK por CPU; confira a fase 2 (este script " +
                    "não muda essas opções).");
            // APIs anteriores não restauráveis: sem "automatic" e com
            // lista vazia, o finally não conseguiria voltar ao estado
            // atual (a mutação vazaria). Inválida/duplicada recusa
            // mesmo COM "automatic": o Restore reaplica a lista
            // capturada (SetGraphicsAPIs pode lançar/deduplicar) e o
            // sentinel com valor inválido nem parseia no recovery —
            // o build seguinte ficaria preso até edição manual.
            {
                var currentApis =
                    PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
                bool useDefaultApis = PlayerSettings
                    .GetUseDefaultGraphicsAPIs(BuildTarget.Android);
                if (!useDefaultApis
                    && (currentApis == null || currentApis.Length == 0))
                    problems.Add("APIs gráficas Android atuais vazias " +
                        "sem 'automatic' ligado; não seria possível " +
                        "restaurá-las após o build.");
                else if (currentApis != null && currentApis.Any(a =>
                             !Enum.IsDefined(typeof(GraphicsDeviceType), a)))
                    problems.Add("APIs gráficas Android atuais contêm " +
                        "valor inválido; não seria possível restaurá-las " +
                        "após o build.");
                else if (currentApis != null
                         && currentApis.Distinct().Count()
                             != currentApis.Length)
                    problems.Add("APIs gráficas Android atuais têm " +
                        "duplicata; a restauração deduplicaria e o " +
                        "estado anterior não voltaria exato.");
            }
            // Keystore via symlink: as guardas de ledger/saída comparam
            // caminhos lexicais, então ledger == alvo real ou saída
            // contendo o alvo passariam e o append/export atingiria a
            // chave. Exigir o caminho real (qualquer modo).
            if (PlayerSettings.Android.useCustomKeystore)
            {
                string anyKeystoreName =
                    (PlayerSettings.Android.keystoreName ?? string.Empty)
                        .Trim();
                string anyKeystoreFile =
                    string.IsNullOrEmpty(anyKeystoreName)
                        ? null
                        : ResolveExistingFile(projectDir, anyKeystoreName);
                if (anyKeystoreFile != null
                    && HasSymlinkComponent(anyKeystoreFile, projectDir))
                    problems.Add("keystore customizado passa por " +
                        $"symlink: '{anyKeystoreFile}'; aponte " +
                        "keystoreName p/ o caminho real da chave.");
            }
            // Keystore customizado quebrado no debug só falhava na
            // assinatura, depois de mutar settings/criar saída.
            if (!releaseBuild && PlayerSettings.Android.useCustomKeystore)
            {
                string debugKeystoreName =
                    (PlayerSettings.Android.keystoreName ?? string.Empty)
                        .Trim();
                string debugKeystoreFile =
                    string.IsNullOrEmpty(debugKeystoreName)
                        ? null
                        : ResolveExistingFile(projectDir, debugKeystoreName);
                if (debugKeystoreFile == null
                    || new FileInfo(debugKeystoreFile).Length == 0
                    || string.IsNullOrEmpty(
                        (PlayerSettings.Android.keyaliasName ?? string.Empty)
                            .Trim()))
                    problems.Add("keystore customizado ligado mas " +
                        "ausente/vazio ou keyaliasName vazio; a " +
                        "assinatura falharia no fim do build. Corrija ou " +
                        "desligue Custom Keystore p/ build de teste.");
            }
            var minSdk = PlayerSettings.Android.minSdkVersion;
            var targetSdk = PlayerSettings.Android.targetSdkVersion;
            if (minSdk != AndroidSdkVersions.AndroidApiLevelAuto
                && targetSdk != AndroidSdkVersions.AndroidApiLevelAuto
                && (int)targetSdk < (int)minSdk)
                problems.Add($"targetSdkVersion={targetSdk} menor que " +
                    $"minSdkVersion={minSdk}; o Android/Gradle recusa.");
            else if (targetSdk == AndroidSdkVersions.AndroidApiLevelAuto)
                Debug.LogWarning("[OrigemAndroidBuild] targetSdkVersion=" +
                    "Auto: o alvo depende do SDK instalado nesta máquina " +
                    "(build não reproduzível entre máquinas).");

            if (!BuildPipeline.IsBuildTargetSupported(
                    BuildTargetGroup.Android, BuildTarget.Android))
                problems.Add("módulo Android não instalado neste Editor " +
                    "(BuildPipeline.IsBuildTargetSupported=false); " +
                    "instale via Unity Hub antes de buildar.");
            if (apis == null || apis.Length == 0)
                problems.Add("lista de APIs gráficas vazia.");
            else if (apis.Contains(GraphicsDeviceType.Vulkan)
                     && PlayerSettings.Android.minSdkVersion
                         != AndroidSdkVersions.AndroidApiLevelAuto
                     // Literal 24: AndroidApiLevel24 está obsoleto no
                     // Unity 6 (mínimo suportado é 25).
                     && (int)PlayerSettings.Android.minSdkVersion < 24)
                // Vulkan só existe do Android 7.0 (API 24) p/ cima; abaixo
                // disso o aparelho cai p/ GLES3 ou nem instala direito.
                Debug.LogWarning("[OrigemAndroidBuild] Vulkan na lista " +
                    $"com minSdkVersion={PlayerSettings.Android.minSdkVersion} " +
                    "(< API 24): aparelhos antigos usarão o fallback GLES3.");
            string appId = (PlayerSettings.GetApplicationIdentifier(
                NamedBuildTarget.Android) ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(appId))
            {
                if (releaseBuild)
                    problems.Add("applicationIdentifier Android vazio; " +
                        "release sairia com ID padrão/gerado.");
                else
                    Debug.LogWarning("[OrigemAndroidBuild] " +
                        "applicationIdentifier Android vazio (build de teste).");
            }
            else if (!IsValidApplicationId(appId))
            {
                // ID malformado só estoura no Gradle/aapt, depois de
                // mutar settings e compilar IL2CPP por minutos.
                string malformed = $"applicationIdentifier Android " +
                    $"'{appId}' malformado (esperado com.exemplo.jogo: " +
                    "segmentos de letras/dígitos/_ começando por letra).";
                if (releaseBuild)
                    problems.Add(malformed);
                else
                    Debug.LogWarning("[OrigemAndroidBuild] " + malformed);
            }

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                problems.Add("target ativo não é Android " +
                    $"({EditorUserBuildSettings.activeBuildTarget}); rode com " +
                    "-buildTarget Android (trocar de target aqui dispararia " +
                    "reimport no meio do build).");
            // As configurações IL2CPP/ARM64 abaixo são no-op ou inválidas
            // com Mono (que nem suporta ARM64 no Unity 6); não trocar o
            // backend em silêncio — isso é decisão do projeto.
            var backend = PlayerSettings.GetScriptingBackend(
                NamedBuildTarget.Android);
            if (backend != ScriptingImplementation.IL2CPP)
                problems.Add($"scripting backend Android é {backend}, não " +
                    "IL2CPP; ajuste em PlayerSettings > Other Settings " +
                    "antes de buildar (este script não troca o backend).");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sceneGuids = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (string scene in k_Scenes)
            {
                if (!seen.Add(scene))
                    problems.Add($"cena duplicada na lista de build: '{scene}'.");
                else if (!File.Exists(Path.Combine(projectDir, scene)))
                    problems.Add($"cena não encontrada no disco: '{scene}'.");
                else if (new FileInfo(Path.Combine(projectDir, scene)).Length == 0)
                    problems.Add($"cena vazia (0 bytes, corrompida?): '{scene}'.");
                else if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(scene)))
                    problems.Add($"cena fora do AssetDatabase (sem .meta/" +
                        $"GUID): '{scene}'.");
                else
                {
                    // GUID repetido entre cenas (.meta copiado) faz o
                    // Unity resolver referências p/ a cena errada.
                    string guid = AssetDatabase.AssetPathToGUID(scene);
                    if (sceneGuids.TryGetValue(guid, out string other))
                        problems.Add($"GUID de cena duplicado: '{scene}' " +
                            $"e '{other}' têm o mesmo GUID ({guid}).");
                    else
                        sceneGuids[guid] = scene;
                }
            }
            if (k_Scenes.Length == 0)
                problems.Add("lista de cenas do build vazia.");

            var enabledInSettings = new HashSet<string>(
                EditorBuildSettings.scenes
                    .Where(s => s.enabled)
                    .Select(s => s.path),
                StringComparer.OrdinalIgnoreCase);
            foreach (string scene in k_Scenes)
                if (!enabledInSettings.Contains(scene))
                    Debug.LogWarning("[OrigemAndroidBuild] cena do build não " +
                        $"está habilitada no EditorBuildSettings: '{scene}' " +
                        "(entra mesmo assim via BuildPlayerOptions.scenes).");
            foreach (string scene in enabledInSettings)
                if (!seen.Contains(scene))
                    Debug.LogWarning("[OrigemAndroidBuild] cena habilitada no " +
                        $"EditorBuildSettings fora deste build: '{scene}'.");

            foreach (string problem in problems)
                Debug.LogError("[OrigemAndroidBuild] preflight: " + problem);
            return problems.Count == 0;
        }

        // Ausente = fallback. Presente mas inválido (incl. número fora do
        // enum, que Enum.TryParse aceita) = false, p/ recusar o build.
        private static bool TryParseEnum<T>(string value, T fallback,
            out T result) where T : struct
        {
            result = fallback;
            if (value == null)
                return true;
            if (value.Trim().Length == 0)
            {
                // Presente mas vazio ("-hudIl2CppConfig=") não é "ausente":
                // cair no padrão esconderia o erro de quem chamou.
                Debug.LogError($"[OrigemAndroidBuild] valor vazio para " +
                               $"{typeof(T).Name} (válidos: " +
                               $"{string.Join("|", Enum.GetNames(typeof(T)))}).");
                return false;
            }
            // Só nome exato: Enum.TryParse aceita numérico ("1") e
            // combinação com vírgula mesmo sem [Flags] — "Low, Medium"
            // viraria High (1|2=3) e "Debug, Release" viraria Release.
            string trimmed = value.Trim();
            foreach (string name in Enum.GetNames(typeof(T)))
                if (string.Equals(name, trimmed,
                        StringComparison.OrdinalIgnoreCase))
                {
                    result = (T)Enum.Parse(typeof(T), name);
                    return true;
                }
            Debug.LogError($"[OrigemAndroidBuild] valor inválido '{value}' " +
                           $"para {typeof(T).Name} (válidos: " +
                           $"{string.Join("|", Enum.GetNames(typeof(T)))}).");
            return false;
        }

        // Padrão: Vulkan primeiro, OpenGLES3 de reserva (aparelho sem
        // Vulkan). "opengl"/"gles" são apelidos de gles3 — antes caíam no
        // padrão Vulkan+GLES3 e dobravam as variantes de shader.
        private static bool TryParseGraphicsApis(string value,
            out GraphicsDeviceType[] apis)
        {
            // null = ausente (padrão); "" = presente mas vazio (recusa no
            // default abaixo, p/ não virar Vulkan+GLES3 em silêncio).
            switch (value == null
                        ? string.Empty
                        : value.Trim().ToLowerInvariant())
            {
                case "" when value == null:
                case "vulkan+gles3":
                case "vulkan+opengl":
                case "vulkan+opengles3":
                    apis = new[]
                    {
                        GraphicsDeviceType.Vulkan,
                        GraphicsDeviceType.OpenGLES3,
                    };
                    return true;
                case "gles3+vulkan":
                case "opengl+vulkan":
                    apis = new[]
                    {
                        GraphicsDeviceType.OpenGLES3,
                        GraphicsDeviceType.Vulkan,
                    };
                    return true;
                case "vulkan":
                    apis = new[] { GraphicsDeviceType.Vulkan };
                    return true;
                case "gles3":
                case "gles":
                case "opengl":
                case "opengl3":
                case "opengles3":
                    apis = new[] { GraphicsDeviceType.OpenGLES3 };
                    return true;
                default:
                    apis = null;
                    Debug.LogError("[OrigemAndroidBuild] -hudGraphicsApis " +
                        $"inválido '{value}' (válidos: vulkan+gles3, " +
                        "gles3+vulkan, vulkan, gles3/opengl).");
                    return false;
            }
        }

        private static readonly string[] k_KnownHudArgs =
        {
            "-hudBuildOutput", "-hudIl2CppConfig", "-hudIl2CppCodeGen",
            "-hudManagedStripping", "-hudGraphicsApis",
            "-hudReleaseBuild", "-hudReleaseLedger",
        };

        private static bool ValidateKnownHudArgs()
        {
            bool ok = true;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                // "--hudReleaseBuild" (dois ou mais hífens, convenção
                // comum fora do Unity) não começa com "-hud": passava
                // despercebido e o release virava build debug sem
                // guardas de keystore/ledger, com exit 0. Recusar
                // qualquer "-...-hud*" fora da forma exata "-hud*".
                if (arg.StartsWith("-", StringComparison.Ordinal)
                    && arg.TrimStart('-').StartsWith("hud",
                        StringComparison.OrdinalIgnoreCase)
                    && !arg.StartsWith("-hud",
                        StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogError("[OrigemAndroidBuild] argumento " +
                        $"'{arg.Split('=')[0]}' com hífens demais; use " +
                        "um hífen só (ex.: -hudReleaseBuild).");
                    ok = false;
                    continue;
                }
                // Caixa diferente (-HudReleaseBuild) também é tentativa
                // de usar um -hud*: não pode passar despercebida e
                // desligar as guardas em silêncio.
                if (!arg.StartsWith("-hud", StringComparison.OrdinalIgnoreCase))
                    continue;
                string name = arg.Split('=')[0];
                if (!k_KnownHudArgs.Contains(name))
                {
                    Debug.LogError("[OrigemAndroidBuild] argumento " +
                        $"desconhecido '{name}' (conhecidos: " +
                        $"{string.Join(", ", k_KnownHudArgs)}).");
                    ok = false;
                }
                else if (!seen.Add(name))
                {
                    // Duplicado: o primeiro vencia em silêncio — um
                    // "-hudReleaseBuild false" antes do verdadeiro
                    // desligava as guardas de release.
                    Debug.LogError("[OrigemAndroidBuild] argumento " +
                        $"duplicado '{name}'; informe uma vez só.");
                    ok = false;
                }
            }
            return ok;
        }

        // "-nome valor" ou "-nome=valor". Ausente = true com value null.
        // Presente sem valor (fim da linha, próxima flag ou "=vazio") =
        // false p/ recusar: antes "-hudBuildOutput -logFile" criava uma
        // pasta chamada "-logFile" e "-hudIl2CppConfig" sozinho caía no
        // padrão Release em silêncio. Valor começando com "-" só via
        // forma "-nome=-valor".
        private static bool TryGetArg(string name, out string value)
        {
            value = null;
            string[] args = Environment.GetCommandLineArgs();
            string prefix = name + "=";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(prefix, StringComparison.Ordinal))
                {
                    value = args[i].Substring(prefix.Length);
                    if (value.Trim().Length == 0)
                    {
                        Debug.LogError($"[OrigemAndroidBuild] {name}= " +
                                       "com valor vazio.");
                        return false;
                    }
                    return true;
                }
                if (args[i] == name)
                {
                    if (i + 1 < args.Length
                        && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                    {
                        if (args[i + 1].Trim().Length == 0)
                        {
                            Debug.LogError("[OrigemAndroidBuild] " +
                                           $"{name} com valor vazio.");
                            return false;
                        }
                        value = args[i + 1];
                        return true;
                    }
                    Debug.LogError($"[OrigemAndroidBuild] {name} sem valor.");
                    return false;
                }
            }
            return true;
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        private static bool IsValidApplicationId(string appId)
        {
            string[] segments = appId.Split('.');
            if (segments.Length < 2)
                return false;
            foreach (string segment in segments)
            {
                // ASCII apenas: letra Unicode passa no char.IsLetter
                // mas o aapt/Gradle recusa no package name. Segmento
                // começando com "_" também é recusado pelo AGP
                // (regex exige letra), apesar de ser identificador
                // Java válido.
                if (segment.Length == 0 || !IsAsciiLetter(segment[0]))
                    return false;
                if (!segment.All(c => IsAsciiLetter(c)
                                      || (c >= '0' && c <= '9')
                                      || c == '_'))
                    return false;
            }
            return true;
        }

        // GetFullPath não resolve symlink: um componente link abaixo do
        // ancestral comum com a referência pode redirecionar o caminho
        // p/ dentro do projeto/keystore sem aparecer no texto. Link
        // no ancestral comum ou acima dele afeta os dois lados igual
        // (ex.: home linkada) e não invalida a comparação lexical.
        // Sem API de LinkTarget no perfil do Unity; ReparsePoint é o
        // sinal disponível (verificado no Mono do Editor/Unix).
        private static bool HasSymlinkComponent(string path,
            string referenceDir)
        {
            string full = Path.GetFullPath(path);
            string common = CommonAncestor(full,
                Path.GetFullPath(referenceDir));
            string current = full;
            while (current != null
                   && !string.Equals(current, common,
                       StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(current) || Directory.Exists(current))
                {
                    try
                    {
                        if ((File.GetAttributes(current)
                             & FileAttributes.ReparsePoint) != 0)
                            return true;
                    }
                    catch (Exception)
                    {
                        return true; // não deu p/ provar: fail-closed
                    }
                }
                else if (EntryExistsInParent(current))
                {
                    // Presente na listagem do pai mas Exists=false =
                    // symlink quebrado (ou arquivo especial): o alvo
                    // pode ser dentro do projeto/keystore e uma
                    // criação/append pelo caminho gravaria lá.
                    return true;
                }
                current = Path.GetDirectoryName(current);
            }
            return false;
        }

        private static bool EntryExistsInParent(string path,
            bool exact = false)
        {
            string parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent)
                || !Directory.Exists(parent))
                return false;
            try
            {
                // OrdinalIgnoreCase também pega arquivo existente só
                // com caixa diferente (ledger "duplicado" em FS
                // case-sensitive): recusar é o lado seguro. exact é
                // p/ confirmar remoção do próprio sentinel/tmp, onde
                // um vizinho com caixa diferente não é o nosso arquivo.
                return Directory.GetFileSystemEntries(parent)
                    .Any(entry => string.Equals(
                        Path.GetFullPath(entry), path,
                        exact
                            ? StringComparison.Ordinal
                            : StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception)
            {
                return true; // não deu p/ provar: fail-closed
            }
        }

        private static string CommonAncestor(string a, string b)
        {
            string[] aParts = a.Split(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            string[] bParts = b.Split(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            var common = new List<string>();
            for (int i = 0; i < Math.Min(aParts.Length, bParts.Length); i++)
            {
                if (!string.Equals(aParts[i], bParts[i],
                        StringComparison.OrdinalIgnoreCase))
                    break;
                common.Add(aParts[i]);
            }
            string joined = string.Join(
                Path.DirectorySeparatorChar.ToString(), common);
            // Caminho absoluto Unix: primeiro componente é "" (raiz).
            if (a.StartsWith(Path.DirectorySeparatorChar.ToString(),
                    StringComparison.Ordinal)
                && !joined.StartsWith(
                    Path.DirectorySeparatorChar.ToString(),
                    StringComparison.Ordinal))
                joined = Path.DirectorySeparatorChar + joined;
            return joined.Length == 0
                ? Path.GetPathRoot(a)
                : joined;
        }

        // ---- Sentinel de restauração (crash/OOM no meio do build) ----
        // ProjectSettings/ não é importado como asset; o arquivo só
        // existe entre a captura e a restauração verificada.
        private static string SentinelPath(string projectDir)
        {
            return Path.Combine(projectDir, "ProjectSettings",
                "OrigemAndroidBuildRestore.txt");
        }

        private static void WriteSentinel(string sentinelPath,
            SettingsSnapshot snapshot)
        {
            // Escrita via temporário + rename: crash no meio da escrita
            // não deixa sentinel truncado (settings ainda não mutados).
            // Delete + CreateNew (não WriteAllText): tmp pré-existente
            // como symlink faria a escrita truncar o ALVO do link
            // (ex.: ProjectSettings.asset/keystore). Flush(true) p/ o
            // snapshot estar no disco antes de qualquer mutação.
            string tmp = sentinelPath + ".tmp";
            if (Directory.Exists(tmp))
                throw new IOException(
                    $"temporário do sentinel é um diretório: '{tmp}'");
            // EntryExistsInParent(exact) pega symlink quebrado, que
            // File.Exists não vê e faria o CreateNew falhar sem
            // explicação. Delete num link apaga o link, nunca o alvo.
            if (EntryExistsInParent(tmp, exact: true))
                File.Delete(tmp);
            using (var stream = new FileStream(tmp, FileMode.CreateNew,
                       FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(snapshot.Serialize());
                writer.Flush();
                stream.Flush(true);
            }
            if (File.Exists(sentinelPath))
                File.Delete(sentinelPath);
            File.Move(tmp, sentinelPath);
        }

        private static bool TryDeleteSentinel(string sentinelPath)
        {
            try
            {
                // EntryExistsInParent(exact) também pega symlink
                // quebrado: File.Exists=false fazia isto retornar
                // sucesso sem apagar nada, e o próximo WriteSentinel
                // travava no Move p/ cima do link.
                if (EntryExistsInParent(sentinelPath, exact: true))
                    File.Delete(sentinelPath);
                // Tmp órfão (crash na escrita do sentinel): limpar p/
                // não acumular nem confundir o próximo build. Delete
                // num symlink apaga o link, nunca o alvo.
                string tmp = sentinelPath + ".tmp";
                if (EntryExistsInParent(tmp, exact: true)
                    && !Directory.Exists(tmp))
                    File.Delete(tmp);
                return !EntryExistsInParent(sentinelPath, exact: true);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // true = pode prosseguir (sem sentinel, ou snapshot anterior
        // restaurado+verificado e sentinel apagado).
        private static bool TryRecoverPreviousSettings(string projectDir)
        {
            string sentinelPath = SentinelPath(projectDir);
            if (Directory.Exists(sentinelPath))
            {
                // File.Exists(diretório)=false: sem isto o build
                // seguia e só falhava no Move do WriteSentinel, com
                // mensagem enganosa.
                Debug.LogError("[OrigemAndroidBuild] sentinel de " +
                    $"restauração é um diretório: '{sentinelPath}'. " +
                    "Confira os PlayerSettings manualmente e remova-o.");
                return false;
            }
            if (!File.Exists(sentinelPath))
            {
                if (EntryExistsInParent(sentinelPath))
                {
                    // Presente na listagem mas Exists=false: symlink
                    // quebrado/arquivo especial/caixa diferente. O
                    // snapshot (se houve) está inacessível e os
                    // settings podem estar mutados: recusar em vez de
                    // seguir e travar depois no Move do WriteSentinel.
                    Debug.LogError("[OrigemAndroidBuild] sentinel de " +
                        $"restauração inacessível (symlink quebrado?): " +
                        $"'{sentinelPath}'. Confira os PlayerSettings " +
                        "manualmente e remova-o p/ destravar.");
                    return false;
                }
                // Sem sentinel, settings não foram mutados por build
                // anterior; tmp sozinho = crash durante a escrita do
                // sentinel. Limpar (best-effort; se for diretório,
                // WriteSentinel recusa depois com erro claro).
                string tmp = sentinelPath + ".tmp";
                try
                {
                    if (EntryExistsInParent(tmp, exact: true)
                        && !Directory.Exists(tmp))
                        File.Delete(tmp);
                }
                catch (Exception)
                {
                    // WriteSentinel trata/recusa na hora de gravar.
                }
                return true;
            }
            // graphicsJobs do snapshot é do target Android (ativo na
            // captura); restaurar com outro target ativo gravaria o
            // valor na plataforma errada e apagaria o sentinel.
            if (EditorUserBuildSettings.activeBuildTarget
                != BuildTarget.Android)
            {
                Debug.LogError("[OrigemAndroidBuild] sentinel de build " +
                    "interrompido presente, mas o target ativo é " +
                    $"{EditorUserBuildSettings.activeBuildTarget}, não " +
                    "Android. Rode com -buildTarget Android (ou troque o " +
                    "target no Editor) p/ restaurar os settings.");
                return false;
            }
            Debug.LogWarning("[OrigemAndroidBuild] sentinel de um build " +
                $"anterior interrompido encontrado: '{sentinelPath}'. " +
                "Restaurando os settings anteriores a ele antes de " +
                "continuar (alterações manuais feitas depois do crash " +
                "nesses settings serão sobrescritas).");
            SettingsSnapshot snapshot;
            try
            {
                // Snapshot tem ~400 bytes; arquivo gigante não é
                // sentinel nosso (ReadAllText sem cap = OOM na VM).
                if (new FileInfo(sentinelPath).Length > 64 * 1024)
                {
                    Debug.LogError("[OrigemAndroidBuild] sentinel " +
                        "maior que 64 KB; confira os PlayerSettings " +
                        "manualmente e apague o sentinel p/ destravar.");
                    return false;
                }
                if (!SettingsSnapshot.TryParse(
                        File.ReadAllText(sentinelPath), out snapshot))
                {
                    Debug.LogError("[OrigemAndroidBuild] sentinel " +
                        "ilegível/corrompido; confira os PlayerSettings " +
                        "manualmente e apague o sentinel p/ destravar.");
                    return false;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[OrigemAndroidBuild] erro lendo o " +
                               $"sentinel: {e.Message}");
                return false;
            }
            var failures = new List<string>(snapshot.Restore());
            try
            {
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                failures.Add("AssetDatabase.SaveAssets: " + e.Message);
            }
            if (failures.Count == 0)
                failures.AddRange(snapshot.VerifyRestored());
            if (failures.Count > 0)
            {
                foreach (string failure in failures)
                    Debug.LogError("[OrigemAndroidBuild] falha " +
                                   "restaurando settings do sentinel: "
                                   + failure);
                return false;
            }
            if (!TryDeleteSentinel(sentinelPath))
            {
                Debug.LogError("[OrigemAndroidBuild] settings do " +
                    "sentinel restaurados, mas não foi possível apagá-lo.");
                return false;
            }
            Debug.Log("[OrigemAndroidBuild] settings do build " +
                      "interrompido restaurados e verificados.");
            return true;
        }

        // Snapshot de TODOS os settings que este script muta. Restore
        // isola cada setter (um lançando não impede os demais) e
        // VerifyRestored relê os valores p/ provar a restauração.
        private sealed class SettingsSnapshot
        {
            public UIOrientation Orientation;
            public bool AutorotatePortrait;
            public bool AutorotatePortraitUpsideDown;
            public bool AutorotateLandscapeLeft;
            public bool AutorotateLandscapeRight;
            public bool ExportGradle;
            public bool BuildAppBundle;
            public Il2CppCompilerConfiguration Il2CppConfig;
            public Il2CppCodeGeneration Il2CppCodeGen;
            public ManagedStrippingLevel Stripping;
            public AndroidArchitecture Arch;
            public bool UseDefaultApis;
            public GraphicsDeviceType[] Apis;
            public bool GraphicsJobs;
            public bool FramePacing;

            public static SettingsSnapshot Capture()
            {
                return new SettingsSnapshot
                {
                    Orientation =
                        PlayerSettings.defaultInterfaceOrientation,
                    AutorotatePortrait =
                        PlayerSettings.allowedAutorotateToPortrait,
                    AutorotatePortraitUpsideDown = PlayerSettings
                        .allowedAutorotateToPortraitUpsideDown,
                    AutorotateLandscapeLeft =
                        PlayerSettings.allowedAutorotateToLandscapeLeft,
                    AutorotateLandscapeRight =
                        PlayerSettings.allowedAutorotateToLandscapeRight,
                    ExportGradle = EditorUserBuildSettings
                        .exportAsGoogleAndroidProject,
                    BuildAppBundle =
                        EditorUserBuildSettings.buildAppBundle,
                    Il2CppConfig = PlayerSettings
                        .GetIl2CppCompilerConfiguration(
                            NamedBuildTarget.Android),
                    Il2CppCodeGen = PlayerSettings
                        .GetIl2CppCodeGeneration(NamedBuildTarget.Android),
                    Stripping = PlayerSettings.GetManagedStrippingLevel(
                        NamedBuildTarget.Android),
                    Arch = PlayerSettings.Android.targetArchitectures,
                    UseDefaultApis = PlayerSettings
                        .GetUseDefaultGraphicsAPIs(BuildTarget.Android),
                    Apis = PlayerSettings.GetGraphicsAPIs(
                               BuildTarget.Android)
                           ?? Array.Empty<GraphicsDeviceType>(),
                    // graphicsJobs é do target ativo; o preflight já
                    // garantiu que ele é Android antes da captura.
                    GraphicsJobs = PlayerSettings.graphicsJobs,
                    FramePacing =
                        PlayerSettings.Android.optimizedFramePacing,
                };
            }

            public List<string> Restore()
            {
                var failures = new List<string>();
                TryRestore(failures, "il2cppCompilerConfiguration", () =>
                    PlayerSettings.SetIl2CppCompilerConfiguration(
                        NamedBuildTarget.Android, Il2CppConfig));
                TryRestore(failures, "il2cppCodeGeneration", () =>
                    PlayerSettings.SetIl2CppCodeGeneration(
                        NamedBuildTarget.Android, Il2CppCodeGen));
                TryRestore(failures, "managedStrippingLevel", () =>
                    PlayerSettings.SetManagedStrippingLevel(
                        NamedBuildTarget.Android, Stripping));
                TryRestore(failures, "targetArchitectures", () =>
                    PlayerSettings.Android.targetArchitectures =
                        Arch == AndroidArchitecture.None
                            ? AndroidArchitecture.ARM64
                            : Arch);
                if (Apis.Length == 0 && !UseDefaultApis)
                    failures.Add("graphicsAPIs anteriores vazias sem " +
                                 "'automatic': impossível restaurar");
                else if (Apis.Length > 0)
                    TryRestore(failures, "graphicsAPIs", () =>
                        PlayerSettings.SetGraphicsAPIs(
                            BuildTarget.Android,
                            Apis.Distinct().ToArray()));
                TryRestore(failures, "useDefaultGraphicsAPIs", () =>
                    PlayerSettings.SetUseDefaultGraphicsAPIs(
                        BuildTarget.Android, UseDefaultApis));
                TryRestore(failures, "graphicsJobs", () =>
                    PlayerSettings.graphicsJobs = GraphicsJobs);
                TryRestore(failures, "optimizedFramePacing", () =>
                    PlayerSettings.Android.optimizedFramePacing =
                        FramePacing);
                TryRestore(failures, "defaultInterfaceOrientation", () =>
                    PlayerSettings.defaultInterfaceOrientation =
                        Orientation);
                TryRestore(failures, "allowedAutorotateToPortrait", () =>
                    PlayerSettings.allowedAutorotateToPortrait =
                        AutorotatePortrait);
                TryRestore(failures,
                    "allowedAutorotateToPortraitUpsideDown", () =>
                        PlayerSettings
                            .allowedAutorotateToPortraitUpsideDown =
                            AutorotatePortraitUpsideDown);
                TryRestore(failures, "allowedAutorotateToLandscapeLeft",
                    () => PlayerSettings.allowedAutorotateToLandscapeLeft =
                        AutorotateLandscapeLeft);
                TryRestore(failures, "allowedAutorotateToLandscapeRight",
                    () => PlayerSettings
                        .allowedAutorotateToLandscapeRight =
                        AutorotateLandscapeRight);
                TryRestore(failures, "exportAsGoogleAndroidProject",
                    () => EditorUserBuildSettings
                        .exportAsGoogleAndroidProject = ExportGradle);
                TryRestore(failures, "buildAppBundle", () =>
                    EditorUserBuildSettings.buildAppBundle =
                        BuildAppBundle);
                return failures;
            }

            private static void TryRestore(List<string> failures,
                string name, Action apply)
            {
                try
                {
                    apply();
                }
                catch (Exception e)
                {
                    failures.Add($"{name}: {e.Message}");
                }
            }

            // Orientação/autorotate ficam fora da verificação: o Unity
            // pode normalizar essas flags conforme a orientação, e um
            // falso positivo travaria todos os builds seguintes.
            public List<string> VerifyRestored()
            {
                var failures = new List<string>();
                Check(failures, "il2cppCompilerConfiguration", () =>
                    PlayerSettings.GetIl2CppCompilerConfiguration(
                        NamedBuildTarget.Android) == Il2CppConfig);
                Check(failures, "il2cppCodeGeneration", () =>
                    PlayerSettings.GetIl2CppCodeGeneration(
                        NamedBuildTarget.Android) == Il2CppCodeGen);
                Check(failures, "managedStrippingLevel", () =>
                    PlayerSettings.GetManagedStrippingLevel(
                        NamedBuildTarget.Android) == Stripping);
                Check(failures, "targetArchitectures", () =>
                    PlayerSettings.Android.targetArchitectures
                    == (Arch == AndroidArchitecture.None
                        ? AndroidArchitecture.ARM64
                        : Arch));
                Check(failures, "useDefaultGraphicsAPIs", () =>
                    PlayerSettings.GetUseDefaultGraphicsAPIs(
                        BuildTarget.Android) == UseDefaultApis);
                if (!UseDefaultApis)
                    Check(failures, "graphicsAPIs", () =>
                        (PlayerSettings.GetGraphicsAPIs(
                             BuildTarget.Android)
                         ?? Array.Empty<GraphicsDeviceType>())
                        .SequenceEqual(Apis.Distinct()));
                Check(failures, "graphicsJobs", () =>
                    PlayerSettings.graphicsJobs == GraphicsJobs);
                Check(failures, "optimizedFramePacing", () =>
                    PlayerSettings.Android.optimizedFramePacing
                    == FramePacing);
                Check(failures, "exportAsGoogleAndroidProject", () =>
                    EditorUserBuildSettings
                        .exportAsGoogleAndroidProject == ExportGradle);
                Check(failures, "buildAppBundle", () =>
                    EditorUserBuildSettings.buildAppBundle
                    == BuildAppBundle);
                return failures;
            }

            private static void Check(List<string> failures, string name,
                Func<bool> matches)
            {
                try
                {
                    if (!matches())
                        failures.Add($"{name}: valor após restauração " +
                                     "difere do anterior ao build");
                }
                catch (Exception e)
                {
                    failures.Add($"{name}: erro verificando: {e.Message}");
                }
            }

            public string Serialize()
            {
                var lines = new List<string>
                {
                    "# Snapshot p/ restaurar settings se o build morrer " +
                    "no meio. Apagado após restauração verificada.",
                    "version=1",
                    $"orientation={(int)Orientation}",
                    $"autorotatePortrait={(AutorotatePortrait ? 1 : 0)}",
                    "autorotatePortraitUpsideDown=" +
                        (AutorotatePortraitUpsideDown ? 1 : 0),
                    "autorotateLandscapeLeft=" +
                        (AutorotateLandscapeLeft ? 1 : 0),
                    "autorotateLandscapeRight=" +
                        (AutorotateLandscapeRight ? 1 : 0),
                    $"exportGradle={(ExportGradle ? 1 : 0)}",
                    $"buildAppBundle={(BuildAppBundle ? 1 : 0)}",
                    $"il2cppConfig={(int)Il2CppConfig}",
                    $"il2cppCodeGen={(int)Il2CppCodeGen}",
                    $"stripping={(int)Stripping}",
                    $"arch={(int)Arch}",
                    $"useDefaultApis={(UseDefaultApis ? 1 : 0)}",
                    "apis=" + string.Join(",",
                        Apis.Select(a => ((int)a).ToString())),
                    $"graphicsJobs={(GraphicsJobs ? 1 : 0)}",
                    $"framePacing={(FramePacing ? 1 : 0)}",
                };
                return string.Join("\n", lines) + "\n";
            }

            public static bool TryParse(string text,
                out SettingsSnapshot snapshot)
            {
                snapshot = null;
                var values = new Dictionary<string, string>(
                    StringComparer.Ordinal);
                foreach (string rawLine in text.Split('\n'))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0
                        || line.StartsWith("#", StringComparison.Ordinal))
                        continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0
                        || values.ContainsKey(line.Substring(0, eq)))
                        return false;
                    values[line.Substring(0, eq)] =
                        line.Substring(eq + 1).Trim();
                }
                if (!values.TryGetValue("version", out string version)
                    || version != "1")
                    return false;
                var parsed = new SettingsSnapshot();
                if (!TryParseEnum(values, "orientation",
                        out parsed.Orientation)
                    || !TryParseBool(values, "autorotatePortrait",
                        out parsed.AutorotatePortrait)
                    || !TryParseBool(values,
                        "autorotatePortraitUpsideDown",
                        out parsed.AutorotatePortraitUpsideDown)
                    || !TryParseBool(values, "autorotateLandscapeLeft",
                        out parsed.AutorotateLandscapeLeft)
                    || !TryParseBool(values, "autorotateLandscapeRight",
                        out parsed.AutorotateLandscapeRight)
                    || !TryParseBool(values, "exportGradle",
                        out parsed.ExportGradle)
                    || !TryParseBool(values, "buildAppBundle",
                        out parsed.BuildAppBundle)
                    || !TryParseEnum(values, "il2cppConfig",
                        out parsed.Il2CppConfig)
                    || !TryParseEnum(values, "il2cppCodeGen",
                        out parsed.Il2CppCodeGen)
                    || !TryParseEnum(values, "stripping",
                        out parsed.Stripping)
                    || !TryParseBool(values, "useDefaultApis",
                        out parsed.UseDefaultApis)
                    || !TryParseBool(values, "graphicsJobs",
                        out parsed.GraphicsJobs)
                    || !TryParseBool(values, "framePacing",
                        out parsed.FramePacing))
                    return false;
                // AndroidArchitecture é flags (None/ARMv7/ARM64/X86/
                // X86_64 = bits 0-3); combinação não é IsDefined.
                if (!values.TryGetValue("arch", out string archText)
                    || !int.TryParse(archText, out int arch)
                    || arch < 0 || arch > 15)
                    return false;
                parsed.Arch = (AndroidArchitecture)arch;
                if (!values.TryGetValue("apis", out string apisText))
                    return false;
                var apis = new List<GraphicsDeviceType>();
                if (apisText.Length > 0)
                    foreach (string part in apisText.Split(','))
                    {
                        if (!int.TryParse(part.Trim(), out int api)
                            || !Enum.IsDefined(
                                typeof(GraphicsDeviceType), api))
                            return false;
                        apis.Add((GraphicsDeviceType)api);
                    }
                parsed.Apis = apis.ToArray();
                // Chave desconhecida = arquivo de outra versão/corrompido
                // (16 chaves: version + 15 campos do snapshot).
                if (values.Count != 16)
                    return false;
                snapshot = parsed;
                return true;
            }

            private static bool TryParseBool(
                Dictionary<string, string> values, string key,
                out bool result)
            {
                result = false;
                if (!values.TryGetValue(key, out string text))
                    return false;
                if (text == "1") { result = true; return true; }
                return text == "0";
            }

            private static bool TryParseEnum<T>(
                Dictionary<string, string> values, string key,
                out T result) where T : struct
            {
                result = default;
                return values.TryGetValue(key, out string text)
                       && int.TryParse(text, out int raw)
                       && Enum.IsDefined(typeof(T), raw)
                       && Enum.TryParse(raw.ToString(), out result);
            }
        }
    }
}
