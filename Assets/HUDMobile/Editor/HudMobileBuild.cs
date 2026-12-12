// HUD MOBILE (Frente 9 — Integração e Testes).
// Script de Editor PERMANENTE do projeto (documentado): gera o player Linux
// só com a cena Shooter, para capturar o HUD sobre o cenário 3D sem editar
// cenas/prefabs do template nem mexer no EditorBuildSettings.
// Uso batchmode:
//   Unity -batchmode -nographics -quit -projectPath <origem> \
//     -executeMethod Origem.HudMobile.Editor.HudMobileBuild.BuildLinux \
//     -hudBuildOutput <caminho/origem> -logFile <log>
// Ver ~/workspace/unity/hud-mobile/tools/ para os scripts que chamam isto.
//
// BUILD ENXUTO (Frente 13 — pico de RAM/OOM de 2,0-2,3 GiB nesta VM):
// este player é só para captura, não é distribuição. Por isso, só durante
// o build (tudo restaurado no finally, ProjectSettings não fica alterado):
//   * CompressWithLz4 explícito: sem flag cai na compressão default do
//     player e CompressWithLz4HC é a variante pesada; LZ4 simples é a
//     leve em RAM/tempo (player um pouco maior, irrelevante p/ captura).
//   * Backend Mono forçado se Standalone estiver em IL2CPP: evita a
//     compilação C++ (maior pico isolado) num player descartável.
//   * ManagedStrippingLevel.Disabled: sem passada do UnityLinker.
//   * stripEngineCode desligado: idem — com ele ligado (valor atual do
//     projeto) o linker pode rodar p/ podar assemblies do engine mesmo
//     com stripping Disabled. Player vira superconjunto, mesmo caminho
//     de código em runtime.
//   * stripUnusedMeshComponents desligado: sem analisar/copiar cada mesh
//     p/ remover canais não usados na serialização. Player carrega os
//     canais extras (superconjunto, render idêntico, um pouco mais RAM
//     na captura).
//   * bakeCollisionMeshes desligado: sem pré-bake no build (o runtime
//     cozinha ao carregar; só custa um pouco de startup da captura).
//   * Só OpenGLCore (já era assim): sem compilar variantes Vulkan.
//     Se a lista EFETIVA já é exatamente [OpenGLCore] — explícita ou
//     via automático — nada é mutado (build já enxuto, restore exato
//     trivial). Depois do set, o read-back geral (abaixo) confirma
//     [OpenGLCore] exato e aborta antes do BuildPlayer se não ficou.
//     Com automático ligado, GetGraphicsAPIs devolve a lista DEFAULT
//     da plataforma, não a explícita guardada no ProjectSettings:
//     capturamos a explícita desligando o automático por um instante
//     (já dentro do try, flag marcada) p/ o restore ser exato — sem
//     isto, desligar o automático depois mostraria a lista default
//     gravada por nós, não a que estava lá. Se a captura falhar (ou
//     devolver null), ABORTA antes de sobrescrever a lista: seguir
//     destruiria uma explícita desconhecida e o restore gravaria a
//     default por cima fingindo exatidão; abortando, só o automático
//     foi tocado e o finally o religa. Lista explícita vazia também
//     é restaurada de verdade (SetGraphicsAPIs vazio + verify): se o
//     Unity recusar/normalizar, conta como falha de restore, não
//     como warn com exit 0 e explícita mutada.
//   * Static batching desligado p/ StandaloneLinux64: sem combinar
//     meshes estáticas no build (cópia combinada em RAM + serializada).
//     Visual idêntico; captura pode ter mais draw calls (llvmpipe).
//     Dynamic batching não é tocado: é runtime, não custa pico de build.
//   * JobWorkerCount limitado a 2 (se estiver acima): menos jobs em
//     paralelo disputando alocações durante o build, ao custo de tempo.
//     Falha ao limitar/restaurar é só warn — otimização, não requisito,
//     e não conta como restoreFailure (não é ProjectSettings).
//   * GCLatencyMode.Batch durante o build (restaurado depois): GC
//     coleta em vez de adiar gen2 p/ proteger latência — em batchmode
//     pausa não importa, pico importa. No Mono do Editor pode ser
//     no-op; guardado em try/catch e warn-only, como JobWorkerCount.
//     Os dois limites runtime só são restaurados DEPOIS do
//     restore+verify+SaveAssets do finally: religar workers/GC
//     preguiçoso antes dessa fase pesada (SaveAssets salva todos
//     os dirty) reabria o pico justamente no restore pós-build,
//     quando a RAM já está no limite — OOM aí derruba o restore.
//     Idem o BuildReport: destruído (DestroyImmediate, não só
//     report=null — o lado nativo do ScriptableObject não sai no
//     GC.Collect) antes do finally, inclusive no caminho de
//     exceção da conferência pós-build, senão steps/mensagens de
//     todo o build ficam retidos durante restore+SaveAssets.
//   * Read-back dos settings efetivos após aplicar: set que não
//     "pegou" (clamp/no-op silencioso) ABORTA antes do BuildPlayer
//     (finally restaura, exit 1) — seguir com Vulkan/IL2CPP/linker
//     é exatamente o pico que este build existe p/ evitar, e OOM
//     aqui derruba as outras frentes da VM. Só JobWorkerCount/GC
//     (runtime, no-op conhecido no Mono) ficam warn-only.
//   * Sem Development/DetailedBuildReport/CleanBuildCache: nada de
//     profiler, relatório detalhado em memória nem rebuild total.
//   * activeBuildTarget != StandaloneLinux64 ABORTA antes de apagar
//     o player anterior e de mutar settings (exit 1): deixar o
//     BuildPlayer trocar de target reimporta os assets p/ a
//     plataforma — pico provável maior que o do build enxuto — e
//     ainda deixa o Editor no target trocado. A correção é o
//     launcher abrir o Editor já com -buildTarget StandaloneLinux64,
//     não apostar a RAM da VM numa troca implícita.
// Burst AOT e asyncShaderCompilation são só LOGADOS (config), não
// alterados: não há [BurstCompile] em Assets (ganho incerto) e
// desligar Burst daqui exigiria escrever/remover o JSON interno
// ProjectSettings/BurstAotSettings_StandaloneLinux64.json (formato
// interno do pacote, frágil entre versões). O caminho oficial sem
// restore é o launcher passar --burst-disable-compilation ou
// UNITY_BURST_DISABLE_COMPILATION=1 ao Editor; o log mostra se veio.
// Idem asyncShader: afeta import/preview do Editor, não há evidência
// de que serialize a compilação de shaders do player.
// NÃO mexemos em overrideTextureCompression/overrideMaxTextureSize:
// mudar o override invalida o cache de importação e força reimportar
// as texturas (pico MAIOR na primeira vez) e/ou degrada a captura.
// Também não mexemos em mipStripping/qualidade/defines: mudaria o que
// o player renderiza/executa, e este build não pode mudar comportamento.
//
// RESTAURAÇÃO: cada setting só é alterado se diferir do enxuto (set
// no-op suja o ProjectSettings e pode invalidar cache de shader), a
// flag de "alterado" é marcada ANTES do set (set que lança no meio
// também é restaurado) e cada restore roda isolado em try/catch — um
// restore que falha não impede os demais nem mascara o resultado do
// build; falha de restore conta no log final e força exit 1. Depois
// dos restores, cada setting alterado é RELIDO e comparado com o
// original (verify): restore que "não pegou" sem lançar exceção
// também conta como falha, em vez de restoreFailures=0 falso.
// Os delegates/strings do restore+verify são PRÉ-ALOCADOS antes de
// mutar/buildar e o finally só os invoca: sob OOM, alocar delegate/
// closure ou interpolar string na avaliação de argumento (fora do
// TryRestore/TryVerify) lançaria escapando do finally e pularia os
// restores restantes + SaveAssets, deixando em disco os valores
// enxutos que o build salvou. Idem a construção das mensagens de
// erro dentro dos helpers: sempre sob try/catch, nunca escapa.
// SAÍDA: "~/" inicial é expandido p/ a home (quotado no launcher não
// expande no shell e viraria pasta "~" no CWD) e barra final no
// argumento é erro de diretório ANTES do GetFullPath (que a remove e
// transformaria "pasta/" em executável chamado "pasta"). BuildLinux
// é só p/ batchmode (fora dele recusa sem tocar em nada — Exit
// mataria o Editor interativo; mas com -quit na linha de comando é
// invocação scriptada e a recusa sai com Exit(1), senão o -quit
// fecharia com 0 sem player e o stale passaria por sucesso) e
// sempre termina em
// EditorApplication.Exit(0|1) explícito — sem depender do -quit do
// launcher p/ sucesso, e exceção fora do try principal (leitura dos
// settings originais, criar diretório de saída) vira exit 1 em vez
// de exceção não tratada que o -quit pode mascarar como exit 0.
// Argumento de saída inválido (flag sem valor, diretório existente,
// dentro de Assets/Library/ProjectSettings/Packages/Temp/Logs/
// UserSettings/obj/.git (conferidos tambem pelo caminho canonico
// de cada reservado: Assets symlink p/ fora nao fura a guarda, e
// reservado symlink DANGLING tem o alvo resolvido via readlink —
// output no alvo ainda inexistente criaria a pasta e o link
// passaria a apontar p/ o player, importado pelo Editor) —
// importação do player gerado, corrupção do
// projeto ou Temp apagado pelo Editor) e cena ausente falham ANTES
// de mutar qualquer setting, e o caminho de saída é normalizado p/
// absoluto: CreateDirectory resolve relativo ao CWD e o BuildPlayer
// pode resolver relativo ao projeto. -hudBuildOutput aceita as
// formas "flag valor" e "flag=valor" (última ocorrência vence);
// qualquer outro argumento -hud* desconhecido falha em vez de cair
// silenciosamente no output default. Output dentro do projeto (fora
// dos reservados) só gera warn. Player anterior no caminho de saída
// é apagado antes do build — executável, UnityPlayer.so, pasta
// <nome>_Data e as companheiras <nome>_BurstDebugInformation_
// DoNotShip/<nome>_BackUpThisFolder_ButDontShipItWithYourGame (é o
// destino declarado, o BuildPlayer os sobrescreveria): build que
// falha não deixa executável velho p/ a captura usar como se fosse
// novo, a conferência de player completo não pode passar com
// .so/_Data do build anterior e debug/backup de build IL2CPP
// antigo não fica ao lado do player Mono fresco. _Data/companheira
// symlink OU mountpoint (bind mount aninhado, inclusive alias por
// inode) — no topo OU aninhado em qualquer profundidade — aborta
// antes de apagar qualquer peça e de mutar settings (delete
// recursivo não pode atravessar p/ fora do destino declarado, e
// runtime que segue link aninhado apagaria o alvo); subpasta
// nao-vazia sem escrita e pasta de saida sem w+x idem (delete
// parcial do player anterior nao pode acontecer). Alias fisico de
// reservado (bind mount/case-insensitive, inode igual via statx)
// tambem aborta: realpath/texto nao veem esse alias. executável/.so
// symlink (inclusive dangling: no LinuxEditor a deteccao e via
// readlink(2), nao GetAttributes/ReparsePoint, que o Mono pode
// nao expor p/ link sem alvo) é apagado como
// link, senão o BuildPlayer escreveria através dele p/ fora do
// destino e a conferência seguiria o link p/ peça stale. Output
// chamado UnityPlayer.so (ou libdecor-*.so/GameAssembly.so/
// UnityCrashHandler64, ou igual a pasta companheira do produto
// Origem_BurstDebugInformation_DoNotShip/Origem_BackUpThisFolder_
// ButDontShipItWithYourGame) é recusado: colide com o companheiro
// que o próprio build gera ao lado. Mount de saida noexec/ro
// (via statvfs e /proc/mounts, reconferido pos-build contra
// remount durante o build) tambem aborta antes de apagar/buildar:
// player completo num FS noexec nao roda na captura (access X_OK
// nao ve o noexec) e descobrir isso depois gastaria o pico a toa. As companheiras tambem sao apagadas
// na variante com o productName como base: a pasta do Burst e
// nomeada pelo produto (Origem_...), nao pelo executavel (origem),
// e num FS case-sensitive apagar so a base do output deixava a
// stale ao lado do player fresco; idem os arquivos gerados ao lado
// do executavel (libdecor-0.so.0/libdecor-cairo.so, o
// GameAssembly.so de um build IL2CPP anterior — o player Mono
// fresco nao o gera nem o carrega, mas stale ao lado confunde a
// captura — e o UnityCrashHandler64).
// buildScriptsOnly ligado é
// desligado durante o build (e restaurado/verificado): com ele o
// BuildPlayer gera só scripts e o "player completo" nunca existe.
// Idem EditorUserBuildSettings.development: options sem Development
// ja pede release, mas desligar a flag do Editor remove a
// ambiguidade (dev player = profiler/debug, pico maior).
// Symlink na pasta-pai do output e resolvido (realpath do ancestral
// existente) ANTES da guarda de reservados - sem isto, um link p/
// Assets furava a guarda e o player era importado - e ancestral
// symlink dangling/ilegivel aborta sem mutar nada.
// Sucesso exige BuildResult.Succeeded com totalErrors=0 E player
// completo e fresco no caminho de saida: executavel nao-vazio e
// ELF64 x86-64 de verdade (magic+classe+tipo+maquina, tabelas/
// segmentos PT_LOAD dentro do arquivo e PT_INTERP apontando p/
// loader existente nesta maquina, nao so os 4 bytes ELF;
// no LinuxEditor, tambem com bit +x via access(2) -
// arquivo sem +x nao roda na captura), UnityPlayer.so idem ao lado
// (companheira presente idem; ausente nao reprova; idem pecas
// Mono presentes — mscorlib/UnityEngine.dll PE, libmono*.so ELF,
// app.info/*.assets nao-vazios), totalSize > 0
// e pasta <nome>_Data com globalgamemanagers (ou data.unity3d com
// magic UnityFS) nao-vazia, cena level0 + sharedassets0.assets (ou
// data.unity3d) nao-vazios, boot.config com build-guid= e valor
// ancorado no inicio da linha, e
// Managed/UnityEngine.CoreModule.dll + Assembly-CSharp.dll (os
// scripts do projeto/HUD; sem ela o player abre sem o jogo) PE
// gerenciado de verdade (MZ + assinatura PE no e_lfanew + secoes
// dentro do arquivo + diretorio CLR mapeado numa secao, nao so
// MZ/PE nativo) -
// tamanho > 0 sozinho
// aceitaria peca truncada/lixo com o nome certo, e nenhuma peca
// pode ser symlink (link p/ peca stale fora do destino nao e player
// fresco); o executavel Linux e so um stub de
// poucos KB; sem .so/_Data ele não abre, e _Data só com lixo parcial
// também não. Report
// nulo ou qualquer peça ausente é falha, não sucesso mascarado.
// Identidade/mount/frescor (revisão posterior): identidade cai p/
// stat(2) se statx falhar (fail-open só se os dois falharem);
// mountpoint ARQUIVO (bind mount de arquivo, no topo ou aninhado)
// também aborta antes do delete (unlink de mountpoint é EBUSY e o
// delete seria parcial); subpasta em device diferente do _Data/
// companheira (mount sem /proc legível, subvolume) idem; opção de
// mount vale a última (exec/rw posteriores limpam noexec/ro) e o
// mount é reconferido também no _Data e nos arquivos do player
// (bind mount noexec de arquivo não aparece no mount da pasta).
// Frescor/identidade do player: summary.outputPath tem que ser o
// output pedido e totalSize cobrir executável+.so; executável (e
// crash handler) ELF com e_entry dentro de PT_LOAD executável;
// DLL gerenciada com header CLR de 72 bytes + metadados BSJB com
// streams #~/ #- e #Strings dentro do arquivo e o nome do assembly
// presente (CoreModule/Assembly-CSharp não são outra DLL renomeada);
// data.unity3d só substitui managers/level0 com header UnityFS
// coerente e tamanho declarado == tamanho do arquivo; mscorlib e
// libmonobdwgc são obrigatórios (backend Mono forçado, layout desta
// versão) e libmono-native/lib_burst_generated presentes são ELF;
// peça que virou diretório reprova. Exceção na conferência também
// reprova: succeeded é marcado antes dela, então o catch do build
// limpa succeeded antes de logar — OOM no pós-build não vira exit 0
// com player não verificado. Timestamp NÃO é prova de
// frescor: o Unity preserva o mtime das peças copiadas do template.
// SaveAssets só roda se algo foi alterado: ele salva TODOS os assets
// dirty (não só ProjectSettings), então pular quando nada mudou evita
// pico/efeito colateral à toa. LIMITE: se o processo morrer por OOM
// (SIGKILL) durante o BuildPlayer, o finally não roda e o
// ProjectSettings.asset em disco pode ficar com os valores temporários
// que o próprio build salvou — isso só o launcher consegue conferir/
// reverter depois de uma falha; aqui dentro não há como.
using System;
using System.IO;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Origem.HudMobile.Editor
{
    public static class HudMobileBuild
    {
        private const string k_ShooterScene = "Assets/Shooter/TestScenes/[BB] Shooter.unity";

        // Entry point batchmode. O wrapper existe p/ exceção ANTES do
        // try principal (args, diretório de saída, leitura dos settings
        // originais) virar exit 1 explícito: exceção não tratada em
        // -executeMethod + -quit pode sair com código 0 e o launcher
        // achar que o player foi gerado.
        public static void BuildLinux()
        {
            // Fora de batchmode, Exit(0|1) fecharia o Editor interativo
            // (com trabalho não salvo) e os settings temporários nem
            // fariam sentido: recusa sem tocar em nada. Exceção: com
            // -quit nos argumentos a invocação é scriptada (launcher
            // esqueceu o -batchmode) e retornar deixaria o -quit
            // fechar com exit 0 sem player — stale mascarado de
            // sucesso. Aí a recusa é Exit(1) explícito.
            if (!Application.isBatchMode)
            {
                Debug.LogError("[HudMobileBuild] BuildLinux e so p/ batchmode " +
                               "(-batchmode -executeMethod ...); nada foi feito.");
                foreach (string arg in Environment.GetCommandLineArgs())
                    if (arg == "-quit")
                        EditorApplication.Exit(1);
                return;
            }
            try
            {
                BuildLinuxInner();
            }
            catch (Exception e)
            {
                Debug.LogError($"[HudMobileBuild] exception fora do build " +
                               $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                EditorApplication.Exit(1);
            }
        }

        private static void BuildLinuxInner()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            // Canonico (realpath) p/ a guarda de reservados comparar
            // o mesmo caminho que o output canonico abaixo: projeto
            // acessado via symlink nao pode furar a guarda.
            string projectDir = CanonicalizeExistingDir(
                Directory.GetParent(Application.dataPath).FullName);
            // Typo em -hud* não pode cair no output default em silêncio.
            ValidateHudArgs();
            string output = GetArg("-hudBuildOutput");
            if (output != null && output.Length == 0)
                throw new InvalidOperationException(
                    "-hudBuildOutput sem valor (proximo argumento e outra flag ou falta).");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(projectDir, "..", "..", "builds-hud", "origem");
            // Barra final = intenção de diretório; conferir no valor
            // CRU, porque GetFullPath a remove ("pasta/" viraria o
            // executável "pasta" sem o launcher perceber o typo).
            if (output.EndsWith(Path.DirectorySeparatorChar.ToString()) ||
                output.EndsWith(Path.AltDirectorySeparatorChar.ToString()) ||
                output.EndsWith(Path.DirectorySeparatorChar + ".",
                                  StringComparison.Ordinal) ||
                output.EndsWith(Path.AltDirectorySeparatorChar + ".",
                                  StringComparison.Ordinal) ||
                output.EndsWith(Path.DirectorySeparatorChar + "..",
                                  StringComparison.Ordinal) ||
                output.EndsWith(Path.AltDirectorySeparatorChar + "..",
                                  StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "output e um diretorio, nao o caminho do executavel: " + output);
            // "~/" quotado no launcher não expande no shell: sem isto
            // o player iria p/ uma pasta literal "~" sob o CWD e a
            // captura procuraria na home.
            if (output == "~" ||
                output.StartsWith("~" + Path.DirectorySeparatorChar,
                                  StringComparison.Ordinal) ||
                output.StartsWith("~" + Path.AltDirectorySeparatorChar,
                                  StringComparison.Ordinal))
            {
                string home = Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home))
                    output = output.Length == 1
                        ? home
                        : Path.Combine(home, output.Substring(2));
            }
            // "~user/..." (ou "~/" sem home legivel) nao expande aqui:
            // seguir criaria uma pasta literal "~..." sob o CWD e a
            // captura procuraria o player em outro lugar.
            if (output.StartsWith("~", StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "output com ~ nao suportado (so ~/...): " + output);
            // Absoluto uma vez: CreateDirectory (relativo ao CWD) e
            // BuildPlayer (pode ser relativo ao projeto) têm que
            // concordar sobre onde o player vai parar.
            output = Path.GetFullPath(output);
            // Resolve symlink da pasta-pai (o nome do arquivo fica):
            // sem isto "link->Assets/origem" furava a guarda de
            // reservados abaixo e o player era importado pelo Editor.
            // Ancestral dangling aborta aqui, sem mutar nada.
            output = CanonicalizeOutput(output);
            if (Directory.Exists(output))
                throw new InvalidOperationException(
                    "output e um diretorio, nao o caminho do executavel: " + output);
            // Player dentro de Assets/ seria importado pelo Editor
            // (pico de RAM/tempo + .meta no projeto); dentro de
            // Library/ProjectSettings/Packages/.git corromperia o
            // projeto; Temp/ o Editor apaga; Logs/UserSettings/obj
            // sao estado do Editor/build. A guarda roda sobre o
            // caminho canonico (symlink da pasta-pai resolvido
            // acima), nao sobre o texto que o launcher passou.
            string[] reservedNames =
            {
                "Assets", "Library", "ProjectSettings", "Packages",
                "Temp", "Logs", "UserSettings", "obj", ".git",
            };
            foreach (string reserved in reservedNames)
            {
                string reservedPath = Path.Combine(projectDir, reserved);
                // Reservado que e symlink p/ fora (Assets -> /outro):
                // o output canonico cai no alvo, nao no caminho
                // textual, e so conferir o textual furava a guarda.
                // Dangling idem: o alvo ainda nao existe, mas o
                // output nele criaria a pasta e o reservado passaria
                // a apontar p/ o player (ver ReservedCanonicalPath).
                string reservedCanonical = ReservedCanonicalPath(reservedPath);
                if (output == reservedPath ||
                    output.StartsWith(reservedPath + Path.DirectorySeparatorChar,
                                      StringComparison.Ordinal) ||
                    output == reservedCanonical ||
                    output.StartsWith(reservedCanonical + Path.DirectorySeparatorChar,
                                      StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        "output dentro de " + reserved + "/ do projeto: " + output);
            }
            // Alias que nao e symlink (bind mount da pasta reservada
            // noutro caminho, FS case-insensitive: "assets/" == Assets)
            // nao aparece no realpath nem no texto: compara a
            // identidade (dev+inode, statx) de cada ancestral
            // existente do output com a dos reservados existentes.
            ThrowIfOutputInsideReservedAlias(output, projectDir, reservedNames);
            if (output.StartsWith(projectDir + Path.DirectorySeparatorChar,
                                  StringComparison.Ordinal))
                Debug.LogWarning("[HudMobileBuild] output dentro da pasta do " +
                                 "projeto (fora dos reservados): player e _Data " +
                                 "vão poluir o projeto: " + output);
            // Cena ausente falha aqui, antes de mutar settings, em vez
            // de dentro do BuildPlayer já com tudo temporário aplicado.
            string scenePath = Path.Combine(projectDir, k_ShooterScene);
            if (!File.Exists(scenePath))
                throw new FileNotFoundException("cena do build nao existe", scenePath);
            // Target ativo errado ABORTA sem mutar nada - nem settings,
            // nem o player anterior, nem criar a pasta de saida: se o
            // BuildPlayer trocasse de target, reimportaria os assets
            // p/ a plataforma (pico de RAM provavel maior que o build
            // enxuto inteiro) e o Editor ficaria no target trocado
            // (restore nao desfaz troca de plataforma sem outro
            // reimport). A correcao e o launcher abrir o Editor ja
            // com -buildTarget StandaloneLinux64.
            BuildTarget activeTarget = EditorUserBuildSettings.activeBuildTarget;
            if (activeTarget != BuildTarget.StandaloneLinux64)
                throw new InvalidOperationException(
                    $"activeBuildTarget={activeTarget} != StandaloneLinux64: " +
                    "BuildPlayer trocaria de target e reimportaria os assets " +
                    "(pico de RAM). Launcher deve usar " +
                    "-buildTarget StandaloneLinux64; nada foi buildado, " +
                    "apagado ou mutado.");
            string outputDir = Path.GetDirectoryName(output);
            // Mount noexec/ro aborta aqui, antes de apagar o player
            // anterior e de gastar o pico do build: noexec gera
            // player completo que a captura nao executa (o access
            // X_OK da conferencia nao enxerga noexec), ro nem gera.
            ThrowIfOutputMountBlocked(outputDir);
            // Pasta de saida existente sem w+x: deletes e BuildPlayer
            // falhariam de qualquer forma; abortar aqui deixa o
            // player anterior intacto em vez de delete parcial
            // (ex.: so o _Data presente, conteudo apagado e a pasta
            // raiz sem poder ser removida). access indisponivel
            // (null) nao aborta.
            if (Directory.Exists(outputDir) &&
                AccessOk(outputDir, 2 /* W_OK */ | 1 /* X_OK */) == false)
                throw new InvalidOperationException(
                    "pasta de saida sem permissao de escrita: " + outputDir +
                    "; nada foi apagado ou mutado.");
            // Apaga o player anterior inteiro no destino declarado
            // (executável + UnityPlayer.so + <nome>_Data; o BuildPlayer
            // os sobrescreveria de qualquer forma): se este build
            // falhar, não sobra executável velho p/ a captura confundir
            // com novo, e a conferência de player completo não passa
            // com .so/_Data stale de um build que não os gerou.
            // Falha ao apagar aborta ANTES de mutar settings.
            string unityPlayerSoPath = Path.Combine(outputDir, "UnityPlayer.so");
            string dataDirPath = DataDirFor(output);
            // Executável com o nome do .so companheiro: o build
            // sobrescreveria um com o outro e a conferência de
            // player completo compararia o arquivo consigo mesmo.
            if (output == unityPlayerSoPath)
                throw new InvalidOperationException(
                    "output nao pode se chamar UnityPlayer.so (colide " +
                    "com o .so companheiro do player): " + output);
            // Idem os arquivos que o player Linux gera ao lado do
            // executavel (libdecor, crash handler) e o GameAssembly.so
            // que um build IL2CPP anterior deixaria ali: output com
            // esse nome seria sobrescrito pela companheira (ou
            // vice-versa) durante o build, e a stale nao pode ficar
            // ao lado do player Mono fresco.
            string[] sidecarPaths =
            {
                Path.Combine(outputDir, "libdecor-0.so.0"),
                Path.Combine(outputDir, "libdecor-cairo.so"),
                Path.Combine(outputDir, "GameAssembly.so"),
                Path.Combine(outputDir, "UnityCrashHandler64"),
            };
            foreach (string sidecar in sidecarPaths)
            {
                if (output == sidecar)
                    throw new InvalidOperationException(
                        "output nao pode se chamar " +
                        Path.GetFileName(sidecar) + " (colide com a " +
                        "companheira do player): " + output);
                if (Directory.Exists(sidecar) && !PathIsSymlink(sidecar))
                    throw new InvalidOperationException(
                        Path.GetFileName(sidecar) + " ao lado do output " +
                        "e um diretorio: " + sidecar);
            }
            if (Directory.Exists(unityPlayerSoPath) && !PathIsSymlink(unityPlayerSoPath))
                throw new InvalidOperationException(
                    "UnityPlayer.so ao lado do output e um diretorio: " +
                    unityPlayerSoPath);
            if (PathIsSymlink(dataDirPath) && !File.Exists(dataDirPath))
                throw new InvalidOperationException(
                    "_Data do output e um symlink; delete recursivo nao " +
                    "atravessa p/ fora do destino declarado: " + dataDirPath);
            // Companheiras do player (debug do Burst/backup IL2CPP):
            // stale de build anterior não pode ficar ao lado do
            // player fresco. A base do Burst e o productName, nao o
            // nome do executavel (Origem_... ao lado de "origem"):
            // apagar so a base do _Data deixava a companheira stale
            // num FS case-sensitive. As duas bases, sem duplicar.
            string dataBase = dataDirPath.Substring(
                0, dataDirPath.Length - "_Data".Length);
            var companionList = new System.Collections.Generic.List<string>();
            foreach (string companionBase in new[]
                     { dataBase, CompanionBaseForProduct(outputDir) })
            {
                if (string.IsNullOrEmpty(companionBase))
                    continue;
                foreach (string suffix in new[]
                         {
                             "_BurstDebugInformation_DoNotShip",
                             "_BackUpThisFolder_ButDontShipItWithYourGame",
                         })
                {
                    string companion = companionBase + suffix;
                    if (!companionList.Contains(companion))
                        companionList.Add(companion);
                }
            }
            string[] companionDirs = companionList.ToArray();
            foreach (string companion in companionDirs)
            {
                // Output com o nome da companheira do produto
                // (Origem_BurstDebugInformation_DoNotShip): o delete
                // abaixo apagaria o executavel stale como se fosse a
                // pasta e o build tentaria criar arquivo e pasta com
                // o mesmo nome. Recusa antes de apagar qualquer peca.
                if (companion == output)
                    throw new InvalidOperationException(
                        "output colide com a pasta companheira do player: " +
                        output);
                if (PathIsSymlink(companion) && !File.Exists(companion))
                    throw new InvalidOperationException(
                        "pasta companheira do output e um symlink; delete " +
                        "recursivo nao atravessa p/ fora do destino " +
                        "declarado: " + companion);
            }
            // Symlink ANINHADO dentro do _Data/companheira: o topo
            // limpo não basta — Directory.Delete(recursive) de
            // runtime que segue link de subpasta apagaria o conteúdo
            // do alvo fora do destino declarado. Idem MOUNTPOINT
            // aninhado (bind mount de outra pasta dentro do _Data):
            // o delete recursivo atravessa e esvazia o FS montado, e
            // um bind de ancestral faria a propria varredura girar
            // ate o PATH_MAX. Subpasta nao-vazia sem escrita tambem
            // aborta aqui: senao o delete apaga metade do player
            // anterior antes de falhar. Varre (só nomes, preguiçoso,
            // sem materializar a árvore em RAM) antes de apagar
            // qualquer peça: abortar aqui deixa tudo intacto.
            var mountPoints = ReadMountPoints();
            var mountIds = MountPointIdentities(mountPoints);
            // Peca a apagar que E mountpoint (bind mount de arquivo
            // sobre o executavel/.so/companheira, ou da pasta
            // _Data/companheira): unlink/rmdir de mountpoint falha
            // EBUSY no meio da sequencia e o player anterior ficaria
            // apagado so parcialmente. Symlink nao entra: apagar o
            // link e seguro mesmo se o alvo for mountpoint.
            var piecesToDelete = new System.Collections.Generic.List<string>
            {
                output, unityPlayerSoPath, dataDirPath,
            };
            piecesToDelete.AddRange(sidecarPaths);
            piecesToDelete.AddRange(companionDirs);
            foreach (string piece in piecesToDelete)
            {
                if (PathIsSymlink(piece) ||
                    (!File.Exists(piece) && !Directory.Exists(piece)))
                    continue;
                string pieceId = DirIdentityOrNull(piece);
                if (pieceId != null && mountIds.Contains(pieceId))
                    throw new InvalidOperationException(
                        "peca do player anterior e um mountpoint: " +
                        piece + "; delete nao atravessa p/ fora do " +
                        "destino declarado e nada foi apagado ou mutado.");
            }
            if (Directory.Exists(dataDirPath))
            {
                ThrowIfMountPointInside(dataDirPath, mountPoints);
                ThrowIfNestedSymlinkOrMount(dataDirPath, mountIds, outputDir);
            }
            foreach (string companion in companionDirs)
                if (Directory.Exists(companion))
                {
                    ThrowIfMountPointInside(companion, mountPoints);
                    ThrowIfNestedSymlinkOrMount(companion, mountIds, outputDir);
                }
            // So agora, com todo o preflight que aborta sem mutar ja
            // passado (target, reservados, colisoes, symlinks), a
            // pasta de saida e criada e o player anterior apagado.
            if (!string.IsNullOrEmpty(outputDir))
                Directory.CreateDirectory(outputDir);
            if (File.Exists(output) || PathIsSymlink(output))
            {
                long staleBytes = -1;
                try { staleBytes = new FileInfo(output).Length; }
                catch (Exception) { /* só p/ o log */ }
                File.Delete(output);
                Debug.Log($"[HudMobileBuild] player anterior apagado " +
                          $"(staleBytes={staleBytes}): {output}");
            }
            if (File.Exists(unityPlayerSoPath) || PathIsSymlink(unityPlayerSoPath))
            {
                // File.Delete apaga o link, não o alvo: sem isto um
                // symlink (dangling inclusive) faria o BuildPlayer
                // escrever o .so fora do destino declarado.
                File.Delete(unityPlayerSoPath);
                Debug.Log("[HudMobileBuild] UnityPlayer.so anterior apagado: " +
                          unityPlayerSoPath);
            }
            foreach (string sidecar in sidecarPaths)
            {
                if (File.Exists(sidecar) || PathIsSymlink(sidecar))
                {
                    // Como o UnityPlayer.so: apaga o link, nao o
                    // alvo, senao o BuildPlayer escreveria a
                    // companheira fora do destino declarado e o
                    // player carregaria biblioteca stale na captura.
                    File.Delete(sidecar);
                    Debug.Log("[HudMobileBuild] companheira anterior apagada: " +
                              sidecar);
                }
            }
            if (Directory.Exists(dataDirPath))
            {
                Directory.Delete(dataDirPath, true);
                Debug.Log("[HudMobileBuild] _Data anterior apagado: " + dataDirPath);
            }
            else if (File.Exists(dataDirPath))
            {
                // Arquivo onde o BuildPlayer criaria a pasta _Data.
                File.Delete(dataDirPath);
                Debug.Log("[HudMobileBuild] arquivo no lugar do _Data apagado: " +
                          dataDirPath);
            }
            foreach (string companion in companionDirs)
            {
                if (Directory.Exists(companion))
                {
                    Directory.Delete(companion, true);
                    Debug.Log("[HudMobileBuild] pasta companheira anterior " +
                              "apagada: " + companion);
                }
                else if (File.Exists(companion))
                {
                    File.Delete(companion);
                    Debug.Log("[HudMobileBuild] arquivo no lugar da pasta " +
                              "companheira apagado: " + companion);
                }
            }
            LogStage("start output=" + output, stopwatch);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { k_ShooterScene },
                locationPathName = output,
                target = BuildTarget.StandaloneLinux64,
                targetGroup = BuildTargetGroup.Standalone,
                // Player normal, nunca Server (headless sem gráficos
                // quebraria a captura), independente do que estiver
                // selecionado em EditorUserBuildSettings.
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = BuildOptions.CompressWithLz4,
            };


            // Valores originais p/ restaurar; só alteramos o que difere
            // do enxuto, p/ não sujar ProjectSettings à toa.
            var prevBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
            var prevStripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone);
            bool prevStripEngineCode = PlayerSettings.stripEngineCode;
            bool prevStripUnusedMesh = PlayerSettings.stripUnusedMeshComponents;
            bool prevBakeCollision = PlayerSettings.bakeCollisionMeshes;
            bool prevStaticBatching =
                PlayerSettings.GetStaticBatchingForPlatform(BuildTarget.StandaloneLinux64);
            // Scripts-only geraria player sem executável/_Data: a
            // conferência reprovaria, mas só depois de gastar o build.
            bool prevBuildScriptsOnly = EditorUserBuildSettings.buildScriptsOnly;
            // Development do Editor: options sem Development ja pede
            // release, mas flag ligada e ambiguidade que nao vale o
            // pico (profiler/debug) num player de captura.
            bool prevDevelopment = EditorUserBuildSettings.development;
            // -1 = não deu p/ ler; aí não limitamos nada.
            int prevJobWorkers = -1;
            try { prevJobWorkers = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount; }
            catch (Exception) { /* sem leitura, sem limite */ }
            int leanJobWorkers = prevJobWorkers > 2 ? 2 : prevJobWorkers;
            // Latência de GC original p/ restaurar; leitura que falha
            // vira null e aí não mexemos (mesma regra do JobWorkerCount).
            GCLatencyMode? prevGcLatency = null;
            try { prevGcLatency = GCSettings.LatencyMode; }
            catch (Exception) { /* sem leitura, sem mexer */ }
            // Só OpenGLCore neste player de captura (roda sob Xvfb/llvmpipe):
            // compilar também as variantes Vulkan dobrava o tempo de build
            // (dezenas de minutos nesta VM) sem uso na captura. Restaura as
            // APIs originais ao final — ProjectSettings não fica alterado.
            bool useDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64);
            // Efetiva: com automático ligado é a lista default da
            // plataforma, NÃO a explícita guardada. A explícita
            // (storedApis) só dá p/ ler desligando o automático, o
            // que já é mutação — capturada dentro do try, com a flag
            // marcada, junto do set p/ OpenGLCore.
            GraphicsDeviceType[] originalApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
            // Clone: não compartilhar o array com o Unity (ele pode
            // reter/mutar a referência e o restore gravaria outra lista).
            GraphicsDeviceType[] storedApis = originalApis == null
                ? null
                : (GraphicsDeviceType[])originalApis.Clone();
            bool storedApisKnown = !useDefaultApis;
            // Efetiva já [OpenGLCore] (explícita OU via automático) =
            // build já enxuto: mutar só criaria risco de restore.
            bool apisAlreadyLean = originalApis != null &&
                                   originalApis.Length == 1 &&
                                   originalApis[0] == GraphicsDeviceType.OpenGLCore;
            long freeDiskMB = FreeDiskMB(output);
            if (freeDiskMB >= 0 && freeDiskMB < 2048)
                Debug.LogWarning($"[HudMobileBuild] pouco disco livre p/ o player " +
                                 $"sem stripping (freeDiskMB={freeDiskMB}); " +
                                 "build pode falhar por espaço, não por RAM.");
            string burstAot = DescribeBurstAot(projectDir);
            if (burstAot.StartsWith("on", StringComparison.Ordinal) ||
                burstAot.StartsWith("default-on", StringComparison.Ordinal))
                Debug.LogWarning($"[HudMobileBuild] Burst AOT ligado ({burstAot}): " +
                                 "compilação Burst soma ao pico de RAM; launcher " +
                                 "deveria passar --burst-disable-compilation ou " +
                                 "UNITY_BURST_DISABLE_COMPILATION=1 (ver cabeçalho).");
            Debug.Log($"[HudMobileBuild] config activeTarget={activeTarget} " +
                      $"backend={prevBackend}->Mono2x " +
                      $"stripping={prevStripping}->Disabled " +
                      $"stripEngineCode={prevStripEngineCode}->False " +
                      $"stripUnusedMesh={prevStripUnusedMesh}->False " +
                      $"bakeCollision={prevBakeCollision}->False " +
                      $"staticBatching={prevStaticBatching}->False " +
                      $"buildScriptsOnly={prevBuildScriptsOnly}->False " +
                      $"development={prevDevelopment}->False " +
                      $"jobWorkers={prevJobWorkers}->{leanJobWorkers} " +
                      $"gcLatency={(prevGcLatency.HasValue ? prevGcLatency.Value.ToString() : "?")}->Batch " +
                      $"apis={(apisAlreadyLean ? "OpenGLCore(ja)" : "OpenGLCore")} " +
                      $"apisOrig=[{(originalApis == null ? "null" : string.Join(",", originalApis))}] " +
                      $"useDefaultApis={useDefaultApis} " +
                      "compression=Lz4 scenes=1 " +
                      $"processors={Environment.ProcessorCount} " +
                      $"burstAot={burstAot} " +
                      $"asyncShader={DescribeAsyncShader()} " +
                      $"freeDiskMB={freeDiskMB}");

            // Flags marcadas ANTES de cada set: se o set lançar exceção
            // no meio, o finally ainda tenta restaurar aquele setting.
            bool backendChanged = false, strippingChanged = false;
            bool stripEngineChanged = false, stripMeshChanged = false;
            bool bakeChanged = false, apisChanged = false;
            // apisChanged = automático e/ou lista tocados;
            // apisListChanged = lista explícita sobrescrita (só aí o
            // restore/verify da lista roda — captura que abortou não
            // pode "restaurar" por cima da explícita intacta).
            bool apisListChanged = false;
            bool staticBatchingChanged = false, jobWorkersChanged = false;
            bool scriptsOnlyChanged = false, developmentChanged = false;
            bool gcLatencyChanged = false;
            int restoreFailures = 0;
            // Restore que já lançou não soma de novo no verify do mesmo
            // setting (a divergência continua logada): restoreFailures
            // conta settings não restaurados, não sintomas.
            bool backendRestoreFailed = false, strippingRestoreFailed = false;
            bool stripEngineRestoreFailed = false, stripMeshRestoreFailed = false;
            bool bakeRestoreFailed = false, staticBatchingRestoreFailed = false;
            bool apisRestoreFailed = false, useDefaultApisRestoreFailed = false;
            bool scriptsOnlyRestoreFailed = false, developmentRestoreFailed = false;
            // Delegates/strings do restore+verify pre-alocados ANTES de
            // mutar/buildar (ver cabecalho): no finally pos-OOM so
            // invocamos o que ja existe, sem alocar na avaliacao de
            // argumento. As closures capturam as variaveis locais, entao
            // storedApis capturado dentro do try e o valor visto aqui.
            string prevBackendText = prevBackend.ToString();
            string prevStrippingText = prevStripping.ToString();
            string prevStripEngineText = prevStripEngineCode.ToString();
            string prevStripMeshText = prevStripUnusedMesh.ToString();
            string prevBakeText = prevBakeCollision.ToString();
            string prevStaticBatchingText = prevStaticBatching.ToString();
            string prevScriptsOnlyText = prevBuildScriptsOnly.ToString();
            string prevDevelopmentText = prevDevelopment.ToString();
            string useDefaultApisText = useDefaultApis.ToString();
            string jobWorkersVerifyMsg =
                "[HudMobileBuild] verify JobWorkerCount divergiu: esperado=" +
                prevJobWorkers + " (atual divergiu).";
            string gcLatencyVerifyMsg =
                "[HudMobileBuild] verify GCLatencyMode divergiu: esperado=" +
                (prevGcLatency.HasValue ? prevGcLatency.Value.ToString() : "?") +
                " (atual divergiu).";
            Action restoreGraphicsApis = () =>
                PlayerSettings.SetGraphicsAPIs(
                    BuildTarget.StandaloneLinux64,
                    (GraphicsDeviceType[])storedApis.Clone());
            Action restoreUseDefaultApis = () =>
                PlayerSettings.SetUseDefaultGraphicsAPIs(
                    BuildTarget.StandaloneLinux64, useDefaultApis);
            Action restoreScriptsOnly = () =>
                EditorUserBuildSettings.buildScriptsOnly = prevBuildScriptsOnly;
            Action restoreDevelopment = () =>
                EditorUserBuildSettings.development = prevDevelopment;
            Action restoreStaticBatching = () =>
                PlayerSettings.SetStaticBatchingForPlatform(
                    BuildTarget.StandaloneLinux64, prevStaticBatching);
            Action restoreBake = () =>
                PlayerSettings.bakeCollisionMeshes = prevBakeCollision;
            Action restoreStripMesh = () =>
                PlayerSettings.stripUnusedMeshComponents = prevStripUnusedMesh;
            Action restoreStripEngine = () =>
                PlayerSettings.stripEngineCode = prevStripEngineCode;
            Action restoreStripping = () =>
                PlayerSettings.SetManagedStrippingLevel(
                    NamedBuildTarget.Standalone, prevStripping);
            Action restoreBackend = () =>
                PlayerSettings.SetScriptingBackend(
                    NamedBuildTarget.Standalone, prevBackend);
            Action saveAssets = () => AssetDatabase.SaveAssets();
            Func<bool> verifyBackend = () =>
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) == prevBackend;
            Func<string> actualBackend = () =>
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone).ToString();
            Func<string> expectedBackend = () => prevBackendText;
            Func<bool> verifyStripping = () =>
                PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone) == prevStripping;
            Func<string> actualStripping = () =>
                PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone).ToString();
            Func<string> expectedStripping = () => prevStrippingText;
            Func<bool> verifyStripEngine = () =>
                PlayerSettings.stripEngineCode == prevStripEngineCode;
            Func<string> actualStripEngine = () =>
                PlayerSettings.stripEngineCode.ToString();
            Func<string> expectedStripEngine = () => prevStripEngineText;
            Func<bool> verifyStripMesh = () =>
                PlayerSettings.stripUnusedMeshComponents == prevStripUnusedMesh;
            Func<string> actualStripMesh = () =>
                PlayerSettings.stripUnusedMeshComponents.ToString();
            Func<string> expectedStripMesh = () => prevStripMeshText;
            Func<bool> verifyBake = () =>
                PlayerSettings.bakeCollisionMeshes == prevBakeCollision;
            Func<string> actualBake = () =>
                PlayerSettings.bakeCollisionMeshes.ToString();
            Func<string> expectedBake = () => prevBakeText;
            Func<bool> verifyStaticBatching = () =>
                PlayerSettings.GetStaticBatchingForPlatform(
                    BuildTarget.StandaloneLinux64) == prevStaticBatching;
            Func<string> actualStaticBatching = () =>
                PlayerSettings.GetStaticBatchingForPlatform(
                    BuildTarget.StandaloneLinux64).ToString();
            Func<string> expectedStaticBatching = () => prevStaticBatchingText;
            Func<bool> verifyScriptsOnly = () =>
                EditorUserBuildSettings.buildScriptsOnly == prevBuildScriptsOnly;
            Func<string> actualScriptsOnly = () =>
                EditorUserBuildSettings.buildScriptsOnly.ToString();
            Func<string> expectedScriptsOnly = () => prevScriptsOnlyText;
            Func<bool> verifyDevelopment = () =>
                EditorUserBuildSettings.development == prevDevelopment;
            Func<string> actualDevelopment = () =>
                EditorUserBuildSettings.development.ToString();
            Func<string> expectedDevelopment = () => prevDevelopmentText;
            Func<bool> verifyUseDefaultApis = () =>
                PlayerSettings.GetUseDefaultGraphicsAPIs(
                    BuildTarget.StandaloneLinux64) == useDefaultApis;
            Func<string> actualUseDefaultApis = () =>
                PlayerSettings.GetUseDefaultGraphicsAPIs(
                    BuildTarget.StandaloneLinux64).ToString();
            Func<string> expectedUseDefaultApis = () => useDefaultApisText;
            Func<bool> verifyGraphicsApis = () => ApisEqual(
                PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64),
                storedApis);
            Func<string> actualGraphicsApis = () =>
            {
                GraphicsDeviceType[] now =
                    PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
                return "[" + (now == null ? "null" : string.Join(",", now)) + "]";
            };
            Func<string> expectedGraphicsApis = () =>
                "[" + string.Join(",", storedApis) + "]";
            BuildSummary summary = default;
            // Fora do try p/ o catch poder destruir o report antes
            // do finally (ver cabecalho): declarado dentro do try,
            // ele ficava retido durante restore+SaveAssets no
            // caminho de excecao pos-build (OOM na conferencia).
            BuildReport report = null;
            bool succeeded = false;
            // BuildPlayer que lança deixa summary default (result=
            // Unknown): sem esta flag o log final não distingue
            // "build falhou" de "build nem retornou".
            bool buildReturned = false;
            try
            {
                LogStage("settings-apply-start", stopwatch);
                if (prevBackend != ScriptingImplementation.Mono2x)
                {
                    backendChanged = true;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,
                        ScriptingImplementation.Mono2x);
                }
                if (prevStripping != ManagedStrippingLevel.Disabled)
                {
                    strippingChanged = true;
                    PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone,
                        ManagedStrippingLevel.Disabled);
                }
                if (prevStripEngineCode)
                {
                    stripEngineChanged = true;
                    PlayerSettings.stripEngineCode = false;
                }
                if (prevStripUnusedMesh)
                {
                    stripMeshChanged = true;
                    PlayerSettings.stripUnusedMeshComponents = false;
                }
                if (prevBakeCollision)
                {
                    bakeChanged = true;
                    PlayerSettings.bakeCollisionMeshes = false;
                }
                if (prevStaticBatching)
                {
                    staticBatchingChanged = true;
                    PlayerSettings.SetStaticBatchingForPlatform(
                        BuildTarget.StandaloneLinux64, false);
                }
                if (prevBuildScriptsOnly)
                {
                    scriptsOnlyChanged = true;
                    EditorUserBuildSettings.buildScriptsOnly = false;
                }
                if (prevDevelopment)
                {
                    developmentChanged = true;
                    EditorUserBuildSettings.development = false;
                }
                if (!apisAlreadyLean)
                {
                    apisChanged = true;
                    if (useDefaultApis)
                    {
                        // Captura a lista explícita guardada antes de
                        // sobrescrevê-la (ver storedApis acima). Falha
                        // aqui ABORTA (finally religa o automático, a
                        // explícita segue intacta): seguir sobrescreveria
                        // uma lista desconhecida e o restore gravaria a
                        // default por cima fingindo restore exato.
                        try
                        {
                            PlayerSettings.SetUseDefaultGraphicsAPIs(
                                BuildTarget.StandaloneLinux64, false);
                            // Set no-op silencioso faria GetGraphicsAPIs
                            // devolver a default e a capturaríamos como
                            // "explícita guardada" (restore gravaria a
                            // default por cima da explícita real e o
                            // verify passaria): só confia na captura se
                            // o automático desligou de fato.
                            if (PlayerSettings.GetUseDefaultGraphicsAPIs(
                                    BuildTarget.StandaloneLinux64))
                                throw new InvalidOperationException(
                                    "useDefaultGraphicsApis nao desligou; " +
                                    "lista explicita nao capturavel.");
                            GraphicsDeviceType[] captured =
                                PlayerSettings.GetGraphicsAPIs(
                                    BuildTarget.StandaloneLinux64);
                            if (captured == null)
                                throw new InvalidOperationException(
                                    "GetGraphicsAPIs devolveu null; lista " +
                                    "explicita nao capturavel.");
                            storedApis = (GraphicsDeviceType[])captured.Clone();
                            storedApisKnown = true;
                            Debug.Log("[HudMobileBuild] storedApis=[" +
                                      string.Join(",", storedApis) +
                                      "] (explicita guardada, automatico estava ligado)");
                        }
                        catch (Exception e)
                        {
                            storedApisKnown = false;
                            throw new InvalidOperationException(
                                "capturar APIs explicitas falhou (" +
                                e.GetType().Name + ": " + e.Message +
                                "); abortando antes de sobrescrever a " +
                                "lista p/ o restore continuar exato.", e);
                        }
                    }
                    else if (originalApis == null)
                    {
                        // Sem automático e sem lista legível: sobrescrever
                        // destruiria uma explícita desconhecida.
                        throw new InvalidOperationException(
                            "GetGraphicsAPIs devolveu null com automatico " +
                            "desligado; abortando antes de sobrescrever " +
                            "a lista explicita desconhecida.");
                    }
                    // Automático já desligado aqui nos dois caminhos
                    // (captura acima desligou e conferiu, ou já estava
                    // desligado): set redundante só sujaria o
                    // ProjectSettings à toa.
                    // Flag ANTES do set da lista: set que aplica e
                    // depois lança ainda é restaurado no finally.
                    apisListChanged = true;
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,
                        new[] { GraphicsDeviceType.OpenGLCore });
                }
                // Limite de workers é otimização: falha aqui não aborta.
                // A flag fica marcada mesmo se o set lançar (setter pode
                // ter aplicado antes de lançar) — o finally restaura.
                if (leanJobWorkers >= 0 && leanJobWorkers != prevJobWorkers)
                {
                    jobWorkersChanged = true;
                    try
                    {
                        Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = leanJobWorkers;
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[HudMobileBuild] limitar JobWorkerCount falhou " +
                                         $"({e.GetType().Name}: {e.Message}); seguindo sem limite.");
                    }
                }
                // Idem GC em modo Batch: otimização warn-only.
                if (prevGcLatency.HasValue && prevGcLatency.Value != GCLatencyMode.Batch)
                {
                    gcLatencyChanged = true;
                    try { GCSettings.LatencyMode = GCLatencyMode.Batch; }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[HudMobileBuild] GCLatencyMode.Batch falhou " +
                                         $"({e.GetType().Name}: {e.Message}); seguindo.");
                    }
                }
                // Confere o que ficou valendo (read-back de TODOS os
                // settings enxutos, não só APIs): set que não pegou —
                // Vulkan sobrevivendo, backend ainda IL2CPP, stripping
                // ligado — traz o pico de volta. ABORTA antes do
                // BuildPlayer (finally restaura, exit 1): seguir seria
                // apostar a RAM da VM num build fora do enxuto, e o
                // OOM derruba as outras frentes, não só este build.
                // JobWorkerCount/GC seguem warn-only (runtime).
                bool leanVerified = false;
                try
                {
                    GraphicsDeviceType[] effectiveApis =
                        PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
                    bool openGlOnly = effectiveApis != null &&
                                      effectiveApis.Length == 1 &&
                                      effectiveApis[0] == GraphicsDeviceType.OpenGLCore;
                    var effBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
                    var effStripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone);
                    bool effStripEngine = PlayerSettings.stripEngineCode;
                    bool effStripMesh = PlayerSettings.stripUnusedMeshComponents;
                    bool effBake = PlayerSettings.bakeCollisionMeshes;
                    bool effStaticBatching =
                        PlayerSettings.GetStaticBatchingForPlatform(BuildTarget.StandaloneLinux64);
                    bool effUseDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(
                        BuildTarget.StandaloneLinux64);
                    bool effBuildScriptsOnly = EditorUserBuildSettings.buildScriptsOnly;
                    bool effDevelopment = EditorUserBuildSettings.development;
                    // Runtime (não-ProjectSettings) também relido: limite
                    // de workers/GC que não pegou é pico sem explicação.
                    // Leitura que falha (-1/"?") não vira warn falso.
                    int effJobWorkers = -1;
                    try { effJobWorkers = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount; }
                    catch (Exception) { /* sem leitura, sem warn */ }
                    string effGcLatency = "?";
                    try { effGcLatency = GCSettings.LatencyMode.ToString(); }
                    catch (Exception) { /* idem */ }
                    // GC fora do leanRuntime: no Mono do Editor o set
                    // p/ Batch é no-op conhecido (ver cabeçalho), então
                    // mismatch aqui seria warn falso em todo build; o
                    // valor só é logado. JobWorkerCount sim é cobrado.
                    bool leanRuntime =
                        leanJobWorkers < 0 || effJobWorkers < 0 ||
                        effJobWorkers == leanJobWorkers;
                    // Se mutamos as APIs, o automático tem que estar
                    // desligado de fato: [OpenGLCore] efetivo via
                    // default coincidente não prova que a explícita
                    // enxuta está valendo. Já-lean via automático
                    // (apisChanged=false) segue válido sem mutar.
                    bool allLean = openGlOnly &&
                                   (!apisChanged || !effUseDefaultApis) &&
                                   effBackend == ScriptingImplementation.Mono2x &&
                                   effStripping == ManagedStrippingLevel.Disabled &&
                                   !effStripEngine && !effStripMesh && !effBake &&
                                   !effStaticBatching && !effBuildScriptsOnly &&
                                   !effDevelopment;
                    Debug.Log($"[HudMobileBuild] effective backend={effBackend} " +
                              $"stripping={effStripping} stripEngineCode={effStripEngine} " +
                              $"stripUnusedMesh={effStripMesh} bakeCollision={effBake} " +
                              $"staticBatching={effStaticBatching} " +
                              $"useDefaultApis={effUseDefaultApis} " +
                              $"buildScriptsOnly={effBuildScriptsOnly} " +
                              $"development={effDevelopment} " +
                              $"jobWorkers={effJobWorkers} gcLatency={effGcLatency} " +
                              $"graphicsApis=[{(effectiveApis == null ? "null" : string.Join(",", effectiveApis))}] " +
                              $"openGlCoreOnly={openGlOnly} allLean={allLean} leanRuntime={leanRuntime}");
                    leanVerified = allLean;
                    if (!leanRuntime)
                        Debug.LogWarning("[HudMobileBuild] JobWorkerCount efetivo " +
                                         "nao e o limite enxuto (ver linha effective " +
                                         "acima): pico de RAM pode voltar.");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[HudMobileBuild] reler settings efetivos falhou " +
                                     $"({e.GetType().Name}: {e.Message}).");
                }
                if (!leanVerified)
                    throw new InvalidOperationException(
                        "settings efetivos nao estao enxutos (ver linha " +
                        "effective acima) ou nao deu p/ reler: abortando " +
                        "antes do BuildPlayer p/ nao arriscar o pico de " +
                        "RAM (Vulkan/IL2CPP/linker). Settings serao " +
                        "restaurados no finally.");
                // Quais settings foram de fato alterados (e serão
                // restaurados/verificados): sem isto, o log de restore
                // não diz o que esperar.
                Debug.Log("[HudMobileBuild] changed=" +
                          $"backend:{backendChanged} stripping:{strippingChanged} " +
                          $"stripEngine:{stripEngineChanged} stripMesh:{stripMeshChanged} " +
                          $"bake:{bakeChanged} staticBatching:{staticBatchingChanged} " +
                          $"scriptsOnly:{scriptsOnlyChanged} " +
                          $"development:{developmentChanged} " +
                          $"apis:{apisChanged} apisList:{apisListChanged} " +
                          $"jobWorkers:{jobWorkersChanged} " +
                          $"gcLatency:{gcLatencyChanged}");
                LogStage("settings-applied", stopwatch);

                // Solta o que o Editor segura antes do pico do BuildPlayer.
                // Guardado: limpeza que falha nunca pode impedir o build.
                LogStage("pre-build-cleanup-start", stopwatch);
                GCLargeObjectHeapCompactionMode prevLohMode =
                    GCLargeObjectHeapCompactionMode.Default;
                bool lohModeCaptured = false;
                try
                {
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    // Compacta a LOH uma vez: devolve páginas de objetos
                    // grandes (buffers de importação) antes do pico.
                    prevLohMode = GCSettings.LargeObjectHeapCompactionMode;
                    lohModeCaptured = true;
                    GCSettings.LargeObjectHeapCompactionMode =
                        GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }
                catch (OutOfMemoryException)
                {
                    // Cleanup que estoura a RAM nao e warn-only:
                    // seguir p/ o BuildPlayer ja sem memoria e o
                    // OOM que derruba as outras frentes. Aborta
                    // (finally restaura os settings, exit 1).
                    throw;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[HudMobileBuild] pre-build-cleanup falhou " +
                                     $"({e.GetType().Name}: {e.Message}); seguindo p/ o build.");
                }
                finally
                {
                    // CompactOnce se auto-reseta após compactar, mas se
                    // o Collect lançou antes, o modo vazaria p/ os GCs
                    // do BuildPlayer (compactação no meio do pico).
                    if (lohModeCaptured)
                    {
                        try { GCSettings.LargeObjectHeapCompactionMode = prevLohMode; }
                        catch (Exception) { /* otimização, não requisito */ }
                    }
                }
                LogStage("pre-build-cleanup-done", stopwatch);

                LogStage("build-player-start", stopwatch);
                report = BuildPipeline.BuildPlayer(options);
                buildReturned = report != null;
                if (report == null)
                {
                    // Sem report não há summary: antes isto era NRE
                    // mascarado como "exception" genérica no catch.
                    Debug.LogError("[HudMobileBuild] BuildPlayer retornou null; " +
                                   "build tratado como falha.");
                }
                else
                {
                    summary = report.summary;
                    // Succeeded com erros contados nao e sucesso limpo:
                    // sem StrictMode o BuildPlayer pode concluir com
                    // erro de pos-processo e o launcher so veria exit 0.
                    succeeded = summary.result == BuildResult.Succeeded &&
                                summary.totalErrors == 0;
                    if (summary.result == BuildResult.Succeeded &&
                        summary.totalErrors != 0)
                        Debug.LogError("[HudMobileBuild] BuildResult.Succeeded mas " +
                                       $"totalErrors={summary.totalErrors}; " +
                                       "tratado como falha.");
                    if (succeeded)
                    {
                        // Succeeded sem player completo (disco cheio,
                        // caminho trocado) só apareceria na captura:
                        // confere as peças agora, ainda com restore/
                        // exit certos. O executável Linux é um stub de
                        // poucos KB — quem roda é o UnityPlayer.so ao
                        // lado + a pasta <nome>_Data; stub sozinho (ou
                        // sem bit +x) não abre, então não é sucesso.
                        long playerBytes = FileBytesOrMinusOne(output);
                        string unityPlayerSo = Path.Combine(
                            Path.GetDirectoryName(output), "UnityPlayer.so");
                        long unityPlayerBytes = FileBytesOrMinusOne(unityPlayerSo);
                        string dataDir = DataDirFor(output);
                        // _Data não-vazio não basta (parcial/lixo):
                        // exige o índice do player (globalgamemanagers
                        // ou, em layout compacto, data.unity3d), a cena
                        // (level0 ou o mesmo data.unity3d), boot.config
                        // e, com Mono forçado, Managed/ com DLL
                        // não-vazia (DLL de 0 byte é peça parcial).
                        // Tudo foi apagado antes do build, então peça
                        // presente aqui é fresca deste build.
                        string dataUnity3dPath = Path.Combine(dataDir, "data.unity3d");
                        long dataUnity3dBytes = FileBytesOrMinusOne(dataUnity3dPath);
                        // data.unity3d so substitui managers/level0 se
                        // for um bundle UnityFS de verdade (header
                        // coerente, tamanho declarado == arquivo);
                        // arquivo qualquer com esse nome nao conta.
                        if (dataUnity3dBytes > 0 &&
                            !FileIsUnityFsBundle(dataUnity3dPath))
                            dataUnity3dBytes = -1;
                        long managersBytes = Math.Max(
                            FileBytesOrMinusOne(Path.Combine(dataDir, "globalgamemanagers")),
                            dataUnity3dBytes);
                        long levelBytes = Math.Max(
                            FileBytesOrMinusOne(Path.Combine(dataDir, "level0")),
                            dataUnity3dBytes);
                        // level0 sem sharedassets0 e cena sem os
                        // assets compartilhados dela: player abre e
                        // quebra na captura, nao aqui.
                        long sharedAssetsBytes = Math.Max(
                            FileBytesOrMinusOne(Path.Combine(dataDir,
                                "sharedassets0.assets")),
                            dataUnity3dBytes);
                        string bootConfigPath =
                            Path.Combine(dataDir, "boot.config");
                        long bootConfigBytes = FileBytesOrMinusOne(bootConfigPath);
                        // boot.config de verdade carrega o build-guid
                        // deste build, com valor; arquivo qualquer
                        // com o nome certo (lixo parcial, ou
                        // "build-guid=" vazio) nao tem.
                        bool bootConfigOk = bootConfigBytes > 0 &&
                            FileContainsKeyWithValue(bootConfigPath,
                                                     "build-guid=");
                        // Managed/ com qualquer DLL nao basta: sem o
                        // CoreModule o player Mono nao sobe, e sem a
                        // Assembly-CSharp (scripts soltos do projeto,
                        // HUD inclusive — nao ha asmdef cobrindo-os)
                        // ele sobe sem o jogo. PE gerenciado de
                        // verdade e nao symlink, direto no caminho
                        // (sem enumerar a pasta no pico).
                        string managedDir = Path.Combine(dataDir, "Managed");
                        string coreModuleDll = Path.Combine(managedDir,
                            "UnityEngine.CoreModule.dll");
                        string gameDll = Path.Combine(managedDir,
                            "Assembly-CSharp.dll");
                        bool managedOk = Directory.Exists(managedDir) &&
                                         !PathIsSymlink(managedDir) &&
                                         !PathIsSymlink(coreModuleDll) &&
                                         FileIsPeImage(coreModuleDll) &&
                                         FileContainsUtf8(coreModuleDll,
                                             "UnityEngine.CoreModule") &&
                                         !PathIsSymlink(gameDll) &&
                                         FileIsPeImage(gameDll) &&
                                         FileContainsUtf8(gameDll,
                                             "Assembly-CSharp");
                        // Nenhuma peca pode ser symlink: tudo foi
                        // apagado antes do build, entao link presente
                        // agora aponta p/ fora do destino (peca stale
                        // disfarcada de fresca), nao p/ este build.
                        bool noSymlinkPieces =
                            !PathIsSymlink(output) &&
                            !PathIsSymlink(unityPlayerSo) &&
                            !PathIsSymlink(dataDir) &&
                            !PathIsSymlink(dataUnity3dPath) &&
                            !PathIsSymlink(Path.Combine(dataDir, "globalgamemanagers")) &&
                            !PathIsSymlink(Path.Combine(dataDir, "level0")) &&
                            !PathIsSymlink(Path.Combine(dataDir, "sharedassets0.assets")) &&
                            !PathIsSymlink(Path.Combine(dataDir, "boot.config"));
                        // Pecas que o layout Mono gera mas cuja
                        // ausencia nao reprova sozinha (layout pode
                        // variar entre versoes): PRESENTES, tem que
                        // ser de verdade e nao symlink — libmono
                        // truncada ou mscorlib lixo derruba o player
                        // na captura do mesmo jeito que peca faltando.
                        bool extraPiecesOk = true;
                        // Diretorio intermediario symlink: a peca em si
                        // nao e link, mas o caminho atravessa p/ fora
                        // do destino (libmono stale de outro player).
                        foreach (string relDir in new[]
                                 {
                                     "MonoBleedingEdge",
                                     "MonoBleedingEdge/x86_64",
                                     "Plugins",
                                 })
                            if (PathIsSymlink(Path.Combine(dataDir, relDir)))
                                extraPiecesOk = false;
                        // mscorlib/libmonobdwgc sao obrigatorios: o
                        // backend e Mono forcado e sem eles o player
                        // nao sobe (layout conferido nesta versao);
                        // as demais, presentes, tem que ser de
                        // verdade. Peca que virou diretorio reprova
                        // igual a peca truncada.
                        foreach (string rel in new[]
                                 {
                                     "Managed/mscorlib.dll",
                                     "Managed/UnityEngine.dll",
                                 })
                        {
                            string piece = Path.Combine(dataDir, rel);
                            bool required = rel == "Managed/mscorlib.dll";
                            bool present = File.Exists(piece) ||
                                           PathIsSymlink(piece) ||
                                           Directory.Exists(piece);
                            if ((required || present) &&
                                (PathIsSymlink(piece) ||
                                 Directory.Exists(piece) ||
                                 !FileIsPeImage(piece)))
                                extraPiecesOk = false;
                        }
                        foreach (string rel in new[]
                                 {
                                     "MonoBleedingEdge/x86_64/libmonobdwgc-2.0.so",
                                     "MonoBleedingEdge/x86_64/libMonoPosixHelper.so",
                                     "MonoBleedingEdge/x86_64/libmono-native.so",
                                     "Plugins/lib_burst_generated.so",
                                 })
                        {
                            string piece = Path.Combine(dataDir, rel);
                            bool required =
                                rel.EndsWith("libmonobdwgc-2.0.so",
                                             StringComparison.Ordinal);
                            bool present = File.Exists(piece) ||
                                           PathIsSymlink(piece) ||
                                           Directory.Exists(piece);
                            if ((required || present) &&
                                (PathIsSymlink(piece) ||
                                 Directory.Exists(piece) ||
                                 !FileIsElf64X64(piece)))
                                extraPiecesOk = false;
                        }
                        foreach (string rel in new[]
                                 {
                                     "app.info",
                                     "globalgamemanagers.assets",
                                     "resources.assets",
                                 })
                        {
                            string piece = Path.Combine(dataDir, rel);
                            if ((File.Exists(piece) || PathIsSymlink(piece) ||
                                 Directory.Exists(piece)) &&
                                (PathIsSymlink(piece) ||
                                 Directory.Exists(piece) ||
                                 FileBytesOrMinusOne(piece) <= 0))
                                extraPiecesOk = false;
                        }
                        // app.info presente tem que ser deste produto
                        // (empresa/produto), nao de outro player.
                        string appInfoPath = Path.Combine(dataDir, "app.info");
                        string productName = null;
                        try { productName = PlayerSettings.productName; }
                        catch (Exception) { /* sem nome, sem conferir */ }
                        if (!string.IsNullOrEmpty(productName) &&
                            File.Exists(appInfoPath) &&
                            !PathIsSymlink(appInfoPath) &&
                            !FileContainsUtf8(appInfoPath, productName))
                            extraPiecesOk = false;
                        bool dataDirOk = managersBytes > 0 && levelBytes > 0 &&
                                         sharedAssetsBytes > 0 &&
                                         bootConfigOk && managedOk &&
                                         extraPiecesOk &&
                                         noSymlinkPieces;
                        // Companheiras ao lado do executavel
                        // (libdecor, crash handler, GameAssembly):
                        // apagadas antes do build, entao presente
                        // agora e fresca; ausente nao reprova (o
                        // player Mono nao gera GameAssembly.so e a
                        // config pode nao gerar as demais), mas
                        // presente tem que ser ELF e nao symlink.
                        bool sidecarsOk = true;
                        long sidecarBytes = 0;
                        foreach (string sidecarName in new[]
                                 {
                                     "libdecor-0.so.0", "libdecor-cairo.so",
                                     "GameAssembly.so", "UnityCrashHandler64",
                                 })
                        {
                            string sidecarPath = Path.Combine(
                                Path.GetDirectoryName(output), sidecarName);
                            long bytes = FileBytesOrMinusOne(sidecarPath);
                            if (bytes < 0 && !PathIsSymlink(sidecarPath) &&
                                !Directory.Exists(sidecarPath))
                                continue;
                            sidecarBytes += Math.Max(bytes, 0);
                            if (bytes <= 0 || PathIsSymlink(sidecarPath) ||
                                Directory.Exists(sidecarPath) ||
                                !FileIsElf64X64(sidecarPath,
                                    sidecarName == "UnityCrashHandler64"))
                                sidecarsOk = false;
                        }
                        // +x só é exigível rodando no LinuxEditor (em
                        // outro Editor o bit nem existe no FS de origem);
                        // access indisponível = desconhecido, não falha.
                        bool? executableBit = IsExecutableFile(output);
                        // ELF64 x86-64 nos dois binarios nativos:
                        // tamanho > 0 (ou so o magic ELF) aceitaria
                        // lixo/truncado/arquitetura errada com o nome
                        // certo, e stub/.so assim nao abrem na captura.
                        bool elfOk = FileIsElf64X64(output, true) &&
                                     FileIsElf64X64(unityPlayerSo);
                        // Mount conferido de novo pos-build: remount
                        // noexec/ro durante o build (outra frente,
                        // automount) deixaria player completo que a
                        // captura nao executa, com o preflight ja
                        // passado e o access(X_OK) cego p/ noexec.
                        // _Data e os arquivos tambem: bind mount
                        // noexec sobre o _Data (libmono nao carrega)
                        // ou sobre UnityPlayer.so/executavel nao
                        // aparece no mount da pasta de saida.
                        bool mountOk =
                            BlockedMountOptionForOutput(outputDir) == null &&
                            BlockedMountOptionForOutput(dataDir) == null &&
                            BlockedMountOptionForOutput(unityPlayerSo) == null &&
                            BlockedMountOptionForOutput(output) == null;
                        // O report tem que ser deste output: Succeeded
                        // apontando p/ outro caminho (build trocado)
                        // nao prova que as pecas aqui sao o player, e
                        // totalSize menor que executavel+.so e report
                        // incoerente com as pecas conferidas.
                        bool summaryOutputOk = false;
                        try
                        {
                            if (!string.IsNullOrEmpty(summary.outputPath))
                                summaryOutputOk =
                                    CanonicalizeOutput(
                                        Path.GetFullPath(summary.outputPath)) ==
                                    output;
                        }
                        catch (Exception) { summaryOutputOk = false; }
                        bool totalSizeOk = playerBytes > 0 &&
                                           unityPlayerBytes > 0 &&
                                           summary.totalSize >=
                                               (ulong)(playerBytes +
                                                       unityPlayerBytes);
                        bool playerComplete = playerBytes > 0 &&
                                              unityPlayerBytes > 0 &&
                                              summary.totalSize > 0 &&
                                              elfOk && sidecarsOk &&
                                              dataDirOk && mountOk &&
                                              summaryOutputOk && totalSizeOk &&
                                              executableBit != false;
                        Debug.Log($"[HudMobileBuild] playerBytes={playerBytes} " +
                                  $"playerMB={playerBytes / 1048576} " +
                                  $"unityPlayerBytes={unityPlayerBytes} " +
                                  $"dataDir={dataDir} dataDirOk={dataDirOk} " +
                                  $"managersBytes={managersBytes} levelBytes={levelBytes} " +
                                  $"sharedAssetsBytes={sharedAssetsBytes} " +
                                  $"bootConfigBytes={bootConfigBytes} bootConfigOk={bootConfigOk} " +
                                  $"managedOk={managedOk} extraPiecesOk={extraPiecesOk} " +
                                  $"elfOk={elfOk} mountOk={mountOk} " +
                                  $"summaryOutputOk={summaryOutputOk} " +
                                  $"totalSizeOk={totalSizeOk} " +
                                  $"sidecarBytes={sidecarBytes} sidecarsOk={sidecarsOk} " +
                                  $"totalSize={summary.totalSize} " +
                                  $"noSymlinkPieces={noSymlinkPieces} " +
                                  $"executableBit={(executableBit.HasValue ? executableBit.Value.ToString() : "?")} " +
                                  $"summaryOutputPath={summary.outputPath}");
                        if (!playerComplete)
                        {
                            succeeded = false;
                            Debug.LogError("[HudMobileBuild] BuildResult.Succeeded mas " +
                                           "player incompleto (ver linha playerBytes " +
                                           "acima); tratado como falha.");
                        }
                    }
                    // Etapas internas do build (nome+duração) p/ achar onde
                    // o tempo/RAM foram, sem DetailedBuildReport. Não tocamos
                    // em step.messages (pode ser enorme). Diagnóstico: falha
                    // aqui não pode virar "exception" de um build que passou.
                    try
                    {
                        if (report.steps != null)
                            foreach (BuildStep step in report.steps)
                                Debug.Log($"[HudMobileBuild] step depth={step.depth} " +
                                          $"name={step.name} duration={step.duration.TotalSeconds:F1}s");
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[HudMobileBuild] logar steps falhou " +
                                         $"({e.GetType().Name}: {e.Message}); resultado do build nao muda.");
                    }
                }
                LogStage("build-player-done", stopwatch);
                // Solta o relatório antes do restore/SaveAssets do finally:
                // ele segura steps/mensagens de todo o build em memória.
                // report=null+GC.Collect nao basta: BuildReport e
                // ScriptableObject e o lado nativo so sai no
                // DestroyImmediate (summary ja e copia, steps ja
                // logados). Guardado: liberar nunca quebra o build.
                try
                {
                    if (report != null)
                        UnityEngine.Object.DestroyImmediate(report);
                }
                catch (Exception) { /* idem */ }
                report = null;
                try { GC.Collect(); }
                catch (Exception) { /* liberar é otimização, não requisito */ }
                LogStage("report-released", stopwatch);
            }
            catch (Exception e)
            {
                // succeeded ja pode estar true (marcado antes da
                // conferencia do player completo): excecao nela
                // (OOM alocando no pos-build, o cenario desta VM)
                // nao pode sair exit 0 com player nao verificado.
                // Primeira linha: nem a interpolacao do log abaixo
                // pode lancar antes de limpar o sucesso.
                succeeded = false;
                // Destroi o report ANTES do finally: excecao na
                // conferencia pos-build (OOM, o cenario desta VM)
                // deixava steps/mensagens retidos durante
                // restore+SaveAssets, somando ao pico do restore.
                // Sem alocacao nova aqui alem do guardado.
                try
                {
                    if (report != null)
                        UnityEngine.Object.DestroyImmediate(report);
                }
                catch (Exception) { /* liberar nao pode mascarar */ }
                report = null;
                try { GC.Collect(); }
                catch (Exception) { /* idem */ }
                SafeLogError($"[HudMobileBuild] exception {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }
            finally
            {
                LogStage("settings-restore-start", stopwatch);
                // Cada restore isolado: um que falha não bloqueia os
                // demais, e o finally nunca lança (não mascara o build).
                // JobWorkerCount/GCLatencyMode NAO restauram aqui:
                // religar workers/GC preguicoso antes do
                // restore+verify+SaveAssets reabria o pico na fase
                // pesada do restore (ver cabecalho). Eles voltam no
                // fim deste finally, depois do SaveAssets.
                if (apisChanged)
                {
                    // Ordem importa: lista primeiro, automático depois —
                    // SetGraphicsAPIs desliga o automático, então inverter
                    // deixaria useDefault=false mesmo restaurando true.
                    // Restaura a lista EXPLÍCITA guardada (storedApis),
                    // não a efetiva: com automático ligado a efetiva é a
                    // default da plataforma e gravá-la como explícita
                    // mudaria o ProjectSettings. Só restaura a lista se
                    // ela foi sobrescrita (apisListChanged): captura que
                    // abortou deixou a explícita intacta e "restaurar"
                    // por cima a destruiria. Lista vazia é restaurada
                    // de verdade (SetGraphicsAPIs vazio): se o Unity
                    // recusar, TryRestore conta a falha — nada de warn
                    // com exit 0 e explícita mutada. Lista nula com
                    // sobrescrita não deveria acontecer (captura aborta
                    // antes); se acontecer, é falha, não sucesso falso.
                    if (apisListChanged && storedApis != null)
                    {
                        // Clone DENTRO do delegate pre-alocado (so
                        // roda dentro do TryRestore): alocacao que
                        // lanca (OOM) fora dele escaparia do finally.
                        // Clone na entrega p/ o Unity nao ficar com a
                        // nossa referencia (verify usa storedApis).
                        int f = TryRestore("graphicsApis", restoreGraphicsApis);
                        restoreFailures += f;
                        apisRestoreFailed = f > 0;
                    }
                    else if (apisListChanged)
                    {
                        restoreFailures++;
                        apisRestoreFailed = true;
                        SafeLogError("[HudMobileBuild] restore graphicsApis impossivel: " +
                                     "lista original nula apos sobrescrita; " +
                                     "ProjectSettings pode ter ficado so com OpenGLCore.");
                    }
                    int uf = TryRestore("useDefaultGraphicsApis", restoreUseDefaultApis);
                    restoreFailures += uf;
                    useDefaultApisRestoreFailed = uf > 0;
                }
                if (scriptsOnlyChanged)
                {
                    int f = TryRestore("buildScriptsOnly", restoreScriptsOnly);
                    restoreFailures += f;
                    scriptsOnlyRestoreFailed = f > 0;
                }
                if (developmentChanged)
                {
                    int f = TryRestore("development", restoreDevelopment);
                    restoreFailures += f;
                    developmentRestoreFailed = f > 0;
                }
                if (staticBatchingChanged)
                {
                    int f = TryRestore("staticBatching", restoreStaticBatching);
                    restoreFailures += f;
                    staticBatchingRestoreFailed = f > 0;
                }
                if (bakeChanged)
                {
                    int f = TryRestore("bakeCollisionMeshes", restoreBake);
                    restoreFailures += f;
                    bakeRestoreFailed = f > 0;
                }
                if (stripMeshChanged)
                {
                    int f = TryRestore("stripUnusedMeshComponents", restoreStripMesh);
                    restoreFailures += f;
                    stripMeshRestoreFailed = f > 0;
                }
                if (stripEngineChanged)
                {
                    int f = TryRestore("stripEngineCode", restoreStripEngine);
                    restoreFailures += f;
                    stripEngineRestoreFailed = f > 0;
                }
                if (strippingChanged)
                {
                    int f = TryRestore("managedStrippingLevel", restoreStripping);
                    restoreFailures += f;
                    strippingRestoreFailed = f > 0;
                }
                if (backendChanged)
                {
                    int f = TryRestore("scriptingBackend", restoreBackend);
                    restoreFailures += f;
                    backendRestoreFailed = f > 0;
                }

                // Verify por read-back: restore que não lançou mas não
                // pegou (no-op/clamp silencioso) também é falha. Só
                // verifica o que foi alterado; mismatch conta igual a
                // restore que lançou. Roda ANTES do SaveAssets p/ o log
                // final e o exit refletirem o estado real em disco.
                LogStage("settings-verify-start", stopwatch);
                if (backendChanged)
                    restoreFailures += TryVerify("scriptingBackend",
                        verifyBackend, actualBackend, expectedBackend,
                        backendRestoreFailed);
                if (strippingChanged)
                    restoreFailures += TryVerify("managedStrippingLevel",
                        verifyStripping, actualStripping, expectedStripping,
                        strippingRestoreFailed);
                if (stripEngineChanged)
                    restoreFailures += TryVerify("stripEngineCode",
                        verifyStripEngine, actualStripEngine,
                        expectedStripEngine, stripEngineRestoreFailed);
                if (stripMeshChanged)
                    restoreFailures += TryVerify("stripUnusedMeshComponents",
                        verifyStripMesh, actualStripMesh, expectedStripMesh,
                        stripMeshRestoreFailed);
                if (bakeChanged)
                    restoreFailures += TryVerify("bakeCollisionMeshes",
                        verifyBake, actualBake, expectedBake,
                        bakeRestoreFailed);
                if (staticBatchingChanged)
                    restoreFailures += TryVerify("staticBatching",
                        verifyStaticBatching, actualStaticBatching,
                        expectedStaticBatching, staticBatchingRestoreFailed);
                if (scriptsOnlyChanged)
                    restoreFailures += TryVerify("buildScriptsOnly",
                        verifyScriptsOnly, actualScriptsOnly,
                        expectedScriptsOnly, scriptsOnlyRestoreFailed);
                if (developmentChanged)
                    restoreFailures += TryVerify("development",
                        verifyDevelopment, actualDevelopment,
                        expectedDevelopment, developmentRestoreFailed);
                if (apisChanged)
                {
                    restoreFailures += TryVerify("useDefaultGraphicsApis",
                        verifyUseDefaultApis, actualUseDefaultApis,
                        expectedUseDefaultApis, useDefaultApisRestoreFailed);
                    // Lista só é verificada se foi sobrescrita; captura
                    // que abortou não tocou a explícita (nada a conferir,
                    // e conferir via toggle só criaria risco novo).
                    // Vazia também verifica: restore vazio normalizado
                    // pelo Unity p/ outra lista é divergência, não sucesso.
                    if (apisListChanged && storedApis != null && !useDefaultApis)
                    {
                        // Sem automático, GetGraphicsAPIs é a explícita.
                        restoreFailures += TryVerify("graphicsApis",
                            verifyGraphicsApis, actualGraphicsApis,
                            expectedGraphicsApis, apisRestoreFailed);
                    }
                    else if (apisListChanged && storedApisKnown && storedApis != null)
                    {
                        // Com automático ligado, reler direto devolveria
                        // a default e o verify passaria mesmo com a
                        // explícita errada: desliga, relê a explícita,
                        // religa (falha ao religar conta como falha).
                        restoreFailures += TryVerifyStoredApis(storedApis, apisRestoreFailed);
                    }
                }
                LogStage("settings-verified", stopwatch);

                bool anyChanged = backendChanged || strippingChanged ||
                                  stripEngineChanged || stripMeshChanged ||
                                  bakeChanged || apisChanged ||
                                  staticBatchingChanged || scriptsOnlyChanged ||
                                  developmentChanged;
                if (anyChanged)
                {
                    // Persiste os valores restaurados (o BuildPlayer pode
                    // ter salvo os temporários em disco durante o build).
                    LogStage("save-assets-start", stopwatch);
                    restoreFailures += TryRestore("saveAssets", saveAssets);
                    LogStage("save-assets-done", stopwatch);
                }
                // Limites runtime por ultimo (ver inicio do finally):
                // so agora, com restore+verify+SaveAssets feitos,
                // workers/GC voltam ao original. Nao sao
                // ProjectSettings: falha e warn, nao restoreFailure
                // (o processo batchmode vai sair). Read-back igual
                // aos settings: restore que nao pegou sem lancar
                // tambem aparece no log. Mensagens pre-alocadas.
                if (jobWorkersChanged)
                {
                    try
                    {
                        Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = prevJobWorkers;
                        int nowWorkers =
                            Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
                        if (nowWorkers != prevJobWorkers)
                            SafeLogWarning(jobWorkersVerifyMsg);
                    }
                    catch (Exception)
                    {
                        SafeLogWarning("[HudMobileBuild] restaurar JobWorkerCount falhou.");
                    }
                }
                if (gcLatencyChanged && prevGcLatency.HasValue)
                {
                    try
                    {
                        GCSettings.LatencyMode = prevGcLatency.Value;
                        if (GCSettings.LatencyMode != prevGcLatency.Value)
                            SafeLogWarning(gcLatencyVerifyMsg);
                    }
                    catch (Exception)
                    {
                        SafeLogWarning("[HudMobileBuild] restaurar GCLatencyMode falhou.");
                    }
                }
                LogStage("settings-restored", stopwatch);
            }
            // Player gerado mas ProjectSettings não restaurado também é
            // falha: quem chama precisa saber (restoreFailures no log
            // distingue de falha do build em si). Exit SEMPRE explícito
            // (0 ou 1): este entry point é só batchmode, e sucesso não
            // pode depender de o launcher ter passado -quit. O código é
            // decidido ANTES do log final e o log é blindado: exceção
            // logando não pode transformar sucesso em exit 1 via wrapper.
            int exitCode = succeeded && restoreFailures == 0 ? 0 : 1;
            try
            {
                // -1 = sem executável no destino (build falhou e o
                // anterior foi apagado); >0 com exit 1 = parcial/novo
                // com restore falho — launcher decide pelo exit, não
                // pela existência do arquivo.
                long finalOutputBytes = -1;
                try
                {
                    if (File.Exists(output))
                        finalOutputBytes = new FileInfo(output).Length;
                }
                catch (Exception) { finalOutputBytes = -1; }
                Debug.Log($"[HudMobileBuild] result={summary.result} buildReturned={buildReturned} " +
                          $"size={summary.totalSize} " +
                          $"errors={summary.totalErrors} warnings={summary.totalWarnings} " +
                          $"restoreFailures={restoreFailures} " +
                          $"finalOutputBytes={finalOutputBytes} " +
                          $"totalTime={summary.totalTime.TotalSeconds:F1}s output={output}");
                LogStage("done", stopwatch);
            }
            catch (Exception)
            {
                // Exit abaixo é o que importa; log final é diagnóstico.
            }
            EditorApplication.Exit(exitCode);
        }

        // Retorna 1 se o restore falhou (p/ somar em restoreFailures).
        // Nunca lança — nem pelo log: exceção escapando do finally
        // pularia os restores restantes.
        private static int TryRestore(string name, Action restore)
        {
            try
            {
                restore();
                return 0;
            }
            catch (Exception e)
            {
                // Construir a mensagem tambem aloca: sob OOM, interpolar
                // aqui fora de try escaparia do finally do chamador e
                // pularia os restores seguintes. Log e diagnostico; a
                // contagem da falha nao depende dele.
                try
                {
                    SafeLogError($"[HudMobileBuild] restore {name} falhou " +
                                 $"({e.GetType().Name}: {e.Message}); " +
                                 "ProjectSettings pode ter ficado com valor temporario.");
                }
                catch (Exception) { /* idem */ }
                return 1;
            }
        }

        // Retorna 1 se o valor relido difere do original (ou a releitura
        // falhou): restore silenciosamente não aplicado é falha igual a
        // restore que lançou. alreadyCounted = o restore deste setting
        // já lançou e já somou: a divergência é logada mas não soma de
        // novo. Nunca lança (roda dentro do finally).
        // expected tambem e Func pre-alocado: montar a string esperada
        // na avaliacao de argumento (fora daqui) alocaria no finally
        // pos-OOM e escaparia dele; aqui dentro, falha vira contagem.
        private static int TryVerify(string name, Func<bool> matches,
                                     Func<string> actual,
                                     Func<string> expected,
                                     bool alreadyCounted)
        {
            try
            {
                if (matches())
                    return 0;
                try
                {
                    SafeLogError($"[HudMobileBuild] verify {name} divergiu: " +
                                 $"esperado={expected()} atual={actual()}; " +
                                 "ProjectSettings pode ter ficado com valor temporario.");
                }
                catch (Exception) { /* log nao pode escapar do finally */ }
                return alreadyCounted ? 0 : 1;
            }
            catch (Exception e)
            {
                try
                {
                    SafeLogError($"[HudMobileBuild] verify {name} falhou ao reler " +
                                 $"({e.GetType().Name}: {e.Message}); " +
                                 "restore nao confirmado.");
                }
                catch (Exception) { /* idem */ }
                return alreadyCounted ? 0 : 1;
            }
        }

        // Verify da lista explícita com automático ligado: desliga o
        // automático, relê a explícita e religa — mesmo se a releitura
        // falhar. Não religar é falha nova (estado final errado) e
        // soma mesmo se o restore da lista já tinha falhado. Nunca lança.
        private static int TryVerifyStoredApis(GraphicsDeviceType[] expected,
                                               bool alreadyCounted)
        {
            int failures = 0;
            bool toggledOff = false;
            try
            {
                // Flag ANTES do set (mesma regra dos demais settings):
                // set que aplica e depois lança ainda religa no finally.
                toggledOff = true;
                PlayerSettings.SetUseDefaultGraphicsAPIs(
                    BuildTarget.StandaloneLinux64, false);
                // Set no-op silencioso: GetGraphicsAPIs devolveria a
                // default e o verify compararia a lista errada
                // (podendo passar com a explícita divergente).
                if (PlayerSettings.GetUseDefaultGraphicsAPIs(
                        BuildTarget.StandaloneLinux64))
                    throw new InvalidOperationException(
                        "useDefaultGraphicsApis nao desligou; explicita " +
                        "nao verificavel.");
                GraphicsDeviceType[] now =
                    PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
                if (!ApisEqual(now, expected))
                {
                    try
                    {
                        SafeLogError("[HudMobileBuild] verify graphicsApis divergiu: " +
                                     $"esperado=[{string.Join(",", expected)}] " +
                                     $"atual=[{(now == null ? "null" : string.Join(",", now))}]; " +
                                     "ProjectSettings pode ter ficado com valor temporario.");
                    }
                    catch (Exception) { /* log nao escapa do finally */ }
                    if (!alreadyCounted)
                        failures++;
                }
            }
            catch (Exception e)
            {
                try
                {
                    SafeLogError($"[HudMobileBuild] verify graphicsApis falhou ao reler " +
                                 $"({e.GetType().Name}: {e.Message}); restore nao confirmado.");
                }
                catch (Exception) { /* idem */ }
                if (!alreadyCounted)
                    failures++;
            }
            finally
            {
                if (toggledOff)
                {
                    try
                    {
                        PlayerSettings.SetUseDefaultGraphicsAPIs(
                            BuildTarget.StandaloneLinux64, true);
                        // Read-back igual aos demais restores: religar
                        // que não pegou sem lançar também é falha
                        // (estado final errado com exit 0 seria falso).
                        if (!PlayerSettings.GetUseDefaultGraphicsAPIs(
                                BuildTarget.StandaloneLinux64))
                        {
                            SafeLogError("[HudMobileBuild] verify graphicsApis nao religou " +
                                         "o automatico (read-back False); " +
                                         "useDefaultGraphicsApis ficou False.");
                            failures++;
                        }
                    }
                    catch (Exception e)
                    {
                        try
                        {
                            SafeLogError($"[HudMobileBuild] verify graphicsApis nao religou " +
                                         $"o automatico ({e.GetType().Name}: {e.Message}); " +
                                         "useDefaultGraphicsApis ficou False.");
                        }
                        catch (Exception) { /* idem */ }
                        failures++;
                    }
                }
            }
            return failures;
        }

        private static void SafeLogError(string message)
        {
            try { Debug.LogError(message); }
            catch (Exception) { /* log nunca pode quebrar o finally */ }
        }

        private static void SafeLogWarning(string message)
        {
            try { Debug.LogWarning(message); }
            catch (Exception) { /* idem */ }
        }

        private static bool ApisEqual(GraphicsDeviceType[] a, GraphicsDeviceType[] b)
        {
            if (a == null || b == null)
                return a == b;
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        private static void LogStage(string stage, System.Diagnostics.Stopwatch stopwatch)
        {
            // Nunca lança: log é diagnóstico, não pode quebrar build nem
            // finally. managedMB é só o heap gerenciado; rssMB/hwmMB vêm
            // de /proc/self/status (Linux) — hwm é o pico de RSS até
            // aqui, então o último stage antes de um OOM + o hwm contam
            // onde o pico aconteceu; swapMB > 0 mostra que o processo
            // já estourou a RAM física antes de morrer. availMB é o
            // MemAvailable da VM (/proc/meminfo): separa pressão de
            // outras frentes do consumo deste processo. cgMB/cgPeakMB/
            // cgMaxMB são o cgroup (current/peak/max): availMB é do
            // host e engana se o limite do container for menor — quem
            // mata por OOM é o cgMaxMB, e cgPeakMB é o pico real do
            // container (inclui filhos: shader/Burst workers). -1 =
            // indisponível nesta plataforma/sem limite.
            try
            {
                long rssMB = -1, hwmMB = -1, swapMB = -1;
                ReadProcMemoryMB(out rssMB, out hwmMB, out swapMB);
                long cgMB, cgPeakMB, cgMaxMB;
                ReadCgroupMemoryMB(out cgMB, out cgPeakMB, out cgMaxMB);
                Debug.Log($"[HudMobileBuild] stage={stage} " +
                          $"elapsed={stopwatch.Elapsed.TotalSeconds:F1}s " +
                          $"managedMB={GC.GetTotalMemory(false) / 1048576} " +
                          $"rssMB={rssMB} hwmMB={hwmMB} swapMB={swapMB} " +
                          $"availMB={ReadMemAvailableMB()} " +
                          $"cgMB={cgMB} cgPeakMB={cgPeakMB} cgMaxMB={cgMaxMB}");
            }
            catch (Exception)
            {
                // Silêncio: se nem logar dá, não há o que fazer aqui.
            }
        }

        private static void ReadProcMemoryMB(out long rssMB, out long hwmMB,
                                             out long swapMB)
        {
            rssMB = -1;
            hwmMB = -1;
            swapMB = -1;
            try
            {
                using (var reader = new StreamReader("/proc/self/status"))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith("VmRSS:"))
                            rssMB = ParseProcKB(line) / 1024;
                        else if (line.StartsWith("VmHWM:"))
                            hwmMB = ParseProcKB(line) / 1024;
                        else if (line.StartsWith("VmSwap:"))
                            swapMB = ParseProcKB(line) / 1024;
                        if (rssMB >= 0 && hwmMB >= 0 && swapMB >= 0)
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // Sem /proc (não-Linux): mantém -1.
            }
        }

        private static long ReadMemAvailableMB()
        {
            try
            {
                using (var reader = new StreamReader("/proc/meminfo"))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (line.StartsWith("MemAvailable:"))
                            return ParseProcKB(line) / 1024;
                }
            }
            catch (Exception)
            {
                // Sem /proc (não-Linux): -1.
            }
            return -1;
        }

        // "VmRSS:\t 123456 kB" -> 123456. -1 se não parsear.
        private static long ParseProcKB(string line)
        {
            long value = 0;
            bool anyDigit = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c >= '0' && c <= '9')
                {
                    value = value * 10 + (c - '0');
                    anyDigit = true;
                }
                else if (anyDigit)
                {
                    break;
                }
            }
            return anyDigit ? value : -1024;
        }

        // Memória do cgroup (v2, com fallback v1). Qualquer falha =
        // -1 naquele campo; nunca lança (roda dentro do LogStage).
        // O diretório é o do PROCESSO (/proc/self/cgroup), não a raiz
        // de /sys/fs/cgroup: em sub-cgroup a raiz agregaria outros
        // processos e o cgPeak/cgMax logados não seriam os deste
        // build (quem mata por OOM é o limite do cgroup do processo).
        private static void ReadCgroupMemoryMB(out long currentMB,
                                               out long peakMB,
                                               out long maxMB)
        {
            string v2Dir, v1Dir;
            ResolveCgroupDirs(out v2Dir, out v1Dir);
            currentMB = ReadCgroupFileMB(v2Dir + "/memory.current",
                                         v1Dir + "/memory.usage_in_bytes");
            peakMB = ReadCgroupFileMB(v2Dir + "/memory.peak",
                                      v1Dir + "/memory.max_usage_in_bytes");
            maxMB = ReadCgroupFileMB(v2Dir + "/memory.max",
                                     v1Dir + "/memory.limit_in_bytes");
        }

        private static void ResolveCgroupDirs(out string v2Dir, out string v1Dir)
        {
            v2Dir = "/sys/fs/cgroup";
            v1Dir = "/sys/fs/cgroup/memory";
            try
            {
                foreach (string line in File.ReadAllLines("/proc/self/cgroup"))
                {
                    // v2: "0::/sub/dir"; v1: "N:cpu,memory:/sub/dir".
                    string[] parts = line.Split(new[] { ':' }, 3);
                    if (parts.Length != 3)
                        continue;
                    string sub = parts[2].Trim();
                    // Caminho vem do kernel, mas ".." nunca é legítimo
                    // aqui: sem ele, o join fica sob /sys/fs/cgroup.
                    if (sub.Length == 0 || sub.Contains(".."))
                        continue;
                    if (parts[1].Length == 0)
                        v2Dir = "/sys/fs/cgroup" + (sub == "/" ? "" : sub);
                    else if (("," + parts[1] + ",").Contains(",memory,"))
                        v1Dir = "/sys/fs/cgroup/memory" + (sub == "/" ? "" : sub);
                }
            }
            catch (Exception)
            {
                // Sem /proc: fica a raiz (comportamento anterior).
            }
        }

        private static long ReadCgroupFileMB(string v2Path, string v1Path)
        {
            foreach (string path in new[] { v2Path, v1Path })
            {
                try
                {
                    string text = File.ReadAllText(path).Trim();
                    // v2 sem limite grava "max"; v1 grava um número
                    // astronômico (perto de long.MaxValue arredondado).
                    long bytes;
                    if (long.TryParse(text, out bytes) &&
                        bytes >= 0 && bytes < (1L << 62))
                        return bytes / 1048576;
                    if (text == "max")
                        return -1;
                }
                catch (Exception)
                {
                    // Tenta o próximo caminho; sem cgroup = -1.
                }
            }
            return -1;
        }

        // Estado do Burst AOT p/ o log (só leitura, ver cabeçalho):
        // force-off = launcher passou o flag/env oficial; sem arquivo
        // de settings o default do pacote é ligado.
        private static string DescribeBurstAot(string projectDir)
        {
            try
            {
                string env = Environment.GetEnvironmentVariable(
                    "UNITY_BURST_DISABLE_COMPILATION");
                if (!string.IsNullOrEmpty(env) && env != "0" &&
                    !string.Equals(env, "false", StringComparison.OrdinalIgnoreCase))
                    return "force-off(env)";
                foreach (string arg in Environment.GetCommandLineArgs())
                    if (arg == "--burst-disable-compilation")
                        return "force-off(arg)";
                string path = Path.Combine(projectDir, "ProjectSettings",
                    "BurstAotSettings_StandaloneLinux64.json");
                if (!File.Exists(path))
                    return "default-on(no-file)";
                // Leitura limitada: diagnostico nao pode virar pico
                // de RAM se o JSON estiver gigante/corrompido (o
                // campo fica no comeco do arquivo real; alem do teto
                // vira "unknown", so perde o warn).
                string json;
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read,
                                                   FileShare.Read))
                {
                    var buffer = new byte[(int)Math.Min(stream.Length, 262144)];
                    if (!ReadExact(stream, buffer))
                        return "?";
                    json = System.Text.Encoding.UTF8.GetString(buffer);
                }
                Match m = Regex.Match(json,
                    "\"EnableBurstCompilation\"\\s*:\\s*(true|false)");
                if (!m.Success)
                    return "unknown(file-sem-campo)";
                return m.Groups[1].Value == "true" ? "on(file)" : "off(file)";
            }
            catch (Exception)
            {
                return "?";
            }
        }

        private static string DescribeAsyncShader()
        {
            try { return EditorSettings.asyncShaderCompilation.ToString(); }
            catch (Exception) { return "?"; }
        }

        // Base das pastas companheiras nomeadas pelo produto
        // (Burst): productName sanitizado ao lado do output, ou
        // null se nao sobrar nome utilizavel. Separador no
        // productName nao pode virar subpasta fora do destino.
        private static string CompanionBaseForProduct(string outputDir)
        {
            try
            {
                string product = PlayerSettings.productName;
                if (string.IsNullOrEmpty(product))
                    return null;
                char[] chars = product.ToCharArray();
                char[] invalid = Path.GetInvalidFileNameChars();
                for (int i = 0; i < chars.Length; i++)
                    if (chars[i] == Path.DirectorySeparatorChar ||
                        chars[i] == Path.AltDirectorySeparatorChar ||
                        Array.IndexOf(invalid, chars[i]) >= 0)
                        chars[i] = '_';
                string sanitized = new string(chars).Trim();
                if (sanitized.Length == 0 ||
                    sanitized.Trim('.').Length == 0)
                    return null;
                return string.IsNullOrEmpty(outputDir)
                    ? sanitized
                    : Path.Combine(outputDir, sanitized);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Pasta de dados do player Linux: <nome sem extensão>_Data ao
        // lado do executável (origem -> origem_Data,
        // origem.x86_64 -> origem_Data). GetFileNameWithoutExtension
        // sozinho quebra p/ dotfile (".origem" viraria "" e o _Data
        // seria da pasta, não do player): base vazia/pontos cai p/ o
        // nome inteiro. Único cálculo p/ delete stale e verify
        // concordarem sobre qual pasta é a do player.
        private static string DataDirFor(string output)
        {
            string fileName = Path.GetFileName(output);
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            if (string.IsNullOrEmpty(baseName) ||
                baseName.Trim('.').Length == 0)
                baseName = fileName;
            string dir = Path.GetDirectoryName(output);
            return string.IsNullOrEmpty(dir)
                ? baseName + "_Data"
                : Path.Combine(dir, baseName + "_Data");
        }

        // realpath(3)/free da libc p/ canonicalizar caminhos no
        // LinuxEditor (mesmo padrao do access(2) abaixo). Fora do
        // Linux devolve null e os chamadores mantem o caminho direto.
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern IntPtr realpath(string path, IntPtr resolved);

        [DllImport("libc.so.6")]
        private static extern void free(IntPtr ptr);

        private static string RealPathOrNull(string path)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return null;
            IntPtr ptr = IntPtr.Zero;
            try
            {
                ptr = realpath(path, IntPtr.Zero);
                return ptr == IntPtr.Zero
                    ? null
                    : Marshal.PtrToStringAnsi(ptr);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    try { free(ptr); }
                    catch (Exception) { /* vazamento de 1 string, nao falha */ }
                }
            }
        }

        // Diretorio existente canonico. No Linux, realpath que falha
        // ABORTA (antes de mutar): seguir com o caminho nao-canonico
        // reabriria o furo de symlink na guarda de reservados.
        private static string CanonicalizeExistingDir(string dir)
        {
            string real = RealPathOrNull(dir);
            if (real != null)
                return real;
            if (Application.platform == RuntimePlatform.LinuxEditor)
                throw new InvalidOperationException(
                    "realpath falhou p/ " + dir + "; abortando sem mutar " +
                    "nada em vez de furar a guarda de reservados.");
            return dir;
        }

        // Output canonico: resolve symlink de todos os ancestrais
        // existentes da pasta-pai (realpath do ancestral existente
        // mais proximo + cauda ainda inexistente, que nao pode ser
        // symlink). O nome do arquivo NAO e resolvido: executavel
        // symlink continua sendo apagado como link, nao como alvo.
        // Ancestral symlink dangling (ou p/ arquivo) aborta sem
        // mutar: CreateDirectory atraves dele criaria a pasta no
        // alvo - possivelmente dentro de Assets/ - furando a guarda.
        private static string CanonicalizeOutput(string output)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return output;
            string dir = Path.GetDirectoryName(output);
            string file = Path.GetFileName(output);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file))
                return output;
            string ancestor = dir;
            while (!string.IsNullOrEmpty(ancestor))
            {
                if (PathIsSymlink(ancestor) && !Directory.Exists(ancestor))
                    throw new InvalidOperationException(
                        "output atravessa symlink dangling/ilegivel: " +
                        ancestor + "; abortando sem mutar nada.");
                if (Directory.Exists(ancestor))
                    break;
                string parent = Path.GetDirectoryName(ancestor);
                if (parent == ancestor)
                {
                    ancestor = null;
                    break;
                }
                ancestor = parent;
            }
            if (string.IsNullOrEmpty(ancestor))
                return output;
            string realAncestor = CanonicalizeExistingDir(ancestor);
            string remainder = dir.Length > ancestor.Length
                ? dir.Substring(ancestor.Length).TrimStart(
                      Path.DirectorySeparatorChar,
                      Path.AltDirectorySeparatorChar)
                : "";
            string canonicalDir = remainder.Length == 0
                ? realAncestor
                : Path.Combine(realAncestor, remainder);
            return Path.Combine(canonicalDir, file);
        }

        // readlink(2) da libc: >0 = symlink (dangling inclusive, o
        // alvo nao precisa existir), -1 = nao e link/ausente/ilegivel.
        // GetAttributes/ReparsePoint nao basta: File.Exists/
        // Directory.Exists seguem o link e devolvem false p/
        // dangling, e o Mono pode nao expor ReparsePoint p/ link sem
        // alvo — um link stale assim sobreviveria ao delete e o
        // BuildPlayer escreveria atraves dele p/ fora do destino.
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern long readlink(string path, byte[] buffer,
                                            ulong bufsize);

        private static bool PathIsSymlink(string path)
        {
            if (Application.platform == RuntimePlatform.LinuxEditor)
            {
                try
                {
                    // Buffer pequeno basta p/ detectar: readlink
                    // trunca e devolve o tamanho do buffer se o alvo
                    // for maior. Alvo vazio nao existe.
                    var buffer = new byte[64];
                    return readlink(path, buffer, (ulong)buffer.Length) > 0;
                }
                catch (Exception)
                {
                    // libc sem o simbolo: cai p/ GetAttributes abaixo.
                }
            }
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Alvo textual do symlink, ou null se nao for link/ilegivel/
        // maior que o buffer (alvo > PATH_MAX nao e caminho usavel).
        private static string ReadLinkTarget(string path)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return null;
            try
            {
                var buffer = new byte[4096];
                long n = readlink(path, buffer, (ulong)buffer.Length);
                if (n <= 0 || n >= buffer.Length)
                    return null;
                return System.Text.Encoding.UTF8.GetString(buffer, 0, (int)n);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Caminho canonico de um reservado p/ a guarda de saida.
        // Existente: realpath. Symlink dangling (Assets -> /alvo que
        // ainda nao existe): resolve o alvo via readlink, senao o
        // output no alvo criaria a pasta, o reservado passaria a
        // apontar p/ o player e o Editor o importaria. Alvo
        // ilegivel/loop no Linux ABORTA (antes de mutar): seguir sem
        // conhecer o alvo reabriria o furo. Fora do Linux mantem o
        // caminho textual (comportamento anterior).
        private static string ReservedCanonicalPath(string reservedPath)
        {
            if (Directory.Exists(reservedPath))
                return CanonicalizeExistingDir(reservedPath);
            if (!PathIsSymlink(reservedPath) ||
                Application.platform != RuntimePlatform.LinuxEditor)
                return reservedPath;
            string target = ReadLinkTarget(reservedPath);
            if (target == null)
                throw new InvalidOperationException(
                    "reservado e symlink com alvo ilegivel: " + reservedPath +
                    "; abortando sem mutar nada em vez de furar a guarda.");
            string parent = Path.GetDirectoryName(reservedPath);
            string absolute = Path.IsPathRooted(target)
                ? target
                : Path.Combine(parent ?? "", target);
            // Sem GetFullPath: colapsar ".." textualmente antes de
            // resolver symlink intermediario daria outro caminho que
            // o kernel ("/a/link/../evil" com link->/x/y e /x/evil).
            return CanonicalizeMaybeDangling(absolute, 0);
        }

        // Canonico de caminho que pode nao existir e pode atravessar
        // symlink dangling em qualquer componente (o realpath falha
        // nesses casos): anda componente a componente, resolvendo
        // link onde houver e realpath onde a pasta existe; o resto
        // inexistente (que nao pode ser symlink) vai textual. So p/
        // comparar com o output canonico na guarda de reservados.
        // Loop de links ABORTA (antes de mutar).
        private static string CanonicalizeMaybeDangling(string path, int depth)
        {
            if (depth > 16)
                throw new InvalidOperationException(
                    "loop de symlinks resolvendo reservado: " + path +
                    "; abortando sem mutar nada.");
            string root = Path.GetPathRoot(path) ?? "";
            string[] parts = path.Substring(root.Length).Split(
                new[] { Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            string current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                // "."/".." sobre o current ja resolvido (canonico
                // onde existe), nao colapso textual do caminho todo.
                if (parts[i] == ".")
                    continue;
                if (parts[i] == "..")
                {
                    string up = Path.GetDirectoryName(
                        current.TrimEnd(Path.DirectorySeparatorChar));
                    current = string.IsNullOrEmpty(up) ? root : up;
                    continue;
                }
                string candidate = current.Length == 0
                    ? parts[i]
                    : Path.Combine(current, parts[i]);
                if (PathIsSymlink(candidate))
                {
                    string target = ReadLinkTarget(candidate);
                    if (target == null)
                        throw new InvalidOperationException(
                            "symlink com alvo ilegivel resolvendo " +
                            "reservado: " + candidate +
                            "; abortando sem mutar nada.");
                    string resolved = Path.IsPathRooted(target)
                        ? target
                        : Path.Combine(
                            Path.GetDirectoryName(candidate) ?? "", target);
                    for (int j = i + 1; j < parts.Length; j++)
                        resolved = Path.Combine(resolved, parts[j]);
                    return CanonicalizeMaybeDangling(resolved, depth + 1);
                }
                if (Directory.Exists(candidate))
                {
                    current = CanonicalizeExistingDir(candidate);
                    continue;
                }
                // Inexistente (ou arquivo com resto apos ele): daqui
                // p/ frente nada existe, logo nada e symlink.
                current = candidate;
                for (int j = i + 1; j < parts.Length; j++)
                    current = Path.Combine(current, parts[j]);
                return current;
            }
            return current.Length == 0 ? path : current;
        }

        // statx(2) da libc: identidade fisica (dev+inode) de uma
        // pasta, p/ enxergar alias que realpath/texto nao veem —
        // bind mount da mesma pasta noutro caminho e FS
        // case-insensitive ("assets/" resolvendo p/ Assets) tem
        // caminho canonico diferente e inode igual. Layout do
        // struct statx (ABI do kernel): stx_ino no offset 32,
        // stx_dev_major/minor em 136/140. null = nao deu p/ saber
        // (fora do Linux, libc/kernel sem statx, sem permissao):
        // as guardas por identidade sao suplementares as de texto/
        // realpath, entao null nao aborta (fail-open documentado,
        // como o /proc/mounts ilegivel).
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern int statx(int dirfd, string path, int flags,
                                        uint mask, byte[] buffer);

        // stat(2) classico como reserva: kernel/libc/seccomp sem
        // statx deixava TODAS as guardas por identidade fail-open.
        // Layout x86_64 do struct stat: st_dev no offset 0,
        // st_ino no 8. O dev_t e decodificado p/ major:minor no
        // mesmo formato do statx, p/ identidade de uma chamada nao
        // divergir da outra conforme o caminho que respondeu.
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern int stat(string path, byte[] buffer);

        private static string DirIdentityOrNull(string path)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return null;
            try
            {
                var buffer = new byte[256];
                // AT_FDCWD=-100, flags=0 (segue symlink: identidade
                // do alvo, que e a pasta onde o player cairia),
                // STATX_BASIC_STATS=0x07ff.
                if (statx(-100, path, 0, 0x07ff, buffer) == 0)
                {
                    ulong ino = BitConverter.ToUInt64(buffer, 32);
                    if (ino != 0)
                    {
                        uint devMajor = BitConverter.ToUInt32(buffer, 136);
                        uint devMinor = BitConverter.ToUInt32(buffer, 140);
                        return devMajor + ":" + devMinor + ":" + ino;
                    }
                }
            }
            catch (Exception)
            {
                // Sem o simbolo: tenta o stat abaixo.
            }
            try
            {
                var buffer = new byte[144];
                if (stat(path, buffer) != 0)
                    return null;
                ulong dev = BitConverter.ToUInt64(buffer, 0);
                ulong ino = BitConverter.ToUInt64(buffer, 8);
                if (ino == 0)
                    return null;
                ulong devMajor = ((dev >> 8) & 0xfff) |
                                 ((dev >> 32) & ~0xfffUL);
                ulong devMinor = (dev & 0xff) |
                                 ((dev >> 12) & ~0xffUL);
                return devMajor + ":" + devMinor + ":" + ino;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // "major:minor" de uma identidade DirIdentityOrNull, ou
        // null: troca de device dentro do _Data/companheira e
        // mount/subvolume mesmo sem /proc/mounts legivel.
        private static string IdentityDevice(string identity)
        {
            if (string.IsNullOrEmpty(identity))
                return null;
            int cut = identity.LastIndexOf(':');
            return cut > 0 ? identity.Substring(0, cut) : null;
        }

        // Output dentro de reservado via alias fisico (bind mount/
        // case-insensitive): algum ancestral EXISTENTE da pasta de
        // saida e a mesma pasta que um reservado existente. Ancestral
        // inexistente nao pode ser alias de nada (ainda nao existe);
        // o existente mais proximo e quem decide onde a cauda nova
        // vai ser criada. Aborta antes de apagar/mutar.
        private static void ThrowIfOutputInsideReservedAlias(
            string output, string projectDir, string[] reservedNames)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return;
            var reservedIds =
                new System.Collections.Generic.HashSet<string>();
            foreach (string reserved in reservedNames)
            {
                string reservedPath = Path.Combine(projectDir, reserved);
                if (!Directory.Exists(reservedPath))
                    continue;
                string id = DirIdentityOrNull(reservedPath);
                if (id != null)
                    reservedIds.Add(id);
            }
            if (reservedIds.Count == 0)
                return;
            string dir = Path.GetDirectoryName(output);
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(dir))
                {
                    string id = DirIdentityOrNull(dir);
                    if (id != null && reservedIds.Contains(id))
                        throw new InvalidOperationException(
                            "output dentro de pasta reservada do projeto " +
                            "via alias (bind mount/case-insensitive): " +
                            output + " (ancestral " + dir +
                            " e a mesma pasta que um reservado); " +
                            "nada foi apagado ou mutado.");
                }
                string parent = Path.GetDirectoryName(dir);
                if (parent == dir)
                    break;
                dir = parent;
            }
        }

        // Mount da pasta de saida noexec/ro ABORTA antes de apagar
        // o player anterior e de gastar o pico: player completo em
        // FS noexec nao executa na captura e o access(X_OK) da
        // conferencia nao enxerga noexec (so o bit +x). Leitura
        // impossivel/parse incerto = segue (fail-open: quem decide
        // e o build/conferencia, como antes); so aborta com o mount
        // mais especifico (prefixo mais longo; empate = ultima
        // linha, overmount) declarando noexec/ro. A pasta-pai pode
        // ainda nao existir: mountpoint existente abaixo do
        // ancestral existente e impossivel, entao o mount do
        // caminho textual e o da pasta futura.
        private static void ThrowIfOutputMountBlocked(string outputDir)
        {
            string blocked = BlockedMountOptionForOutput(outputDir);
            if (blocked != null)
                throw new InvalidOperationException(
                    "output em mount " + blocked + ": " + outputDir +
                    "; player nao executaria na captura (ou nem seria " +
                    "gravado). Escolha outro -hudBuildOutput; nada foi " +
                    "apagado ou mutado.");
        }

        // Opcao bloqueante do mount da pasta de saida, ou null.
        // Duas fontes: statvfs(2) direto no ancestral existente
        // (f_flag com ST_RDONLY/ST_NOEXEC — nao depende de /proc
        // legivel, que em container mascarado deixava o noexec
        // passar fail-open) e o parse de /proc/mounts (mount mais
        // especifico; pega o que o statvfs de um ancestral acima
        // do mountpoint nao veria se a pasta ainda nao existe sob
        // ele... na pratica o ancestral existente ja esta no mount
        // certo, as duas fontes se cobrem). As duas indisponiveis
        // = null (fail-open: quem decide e o build/conferencia).
        // Reusado pos-build: remount durante o build tambem reprova.
        private static string BlockedMountOptionForOutput(string outputDir)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor ||
                string.IsNullOrEmpty(outputDir))
                return null;
            string blocked = StatvfsBlockedOption(outputDir);
            if (blocked != null)
                return blocked;
            try
            {
                return BlockedMountOption(outputDir,
                                          File.ReadAllText("/proc/mounts"));
            }
            catch (Exception)
            {
                return null;
            }
        }

        // statvfs(2) da libc: f_flag no offset 72 do struct
        // (x86_64), ST_RDONLY=0x1, ST_NOEXEC=0x8. Consulta o
        // ancestral existente mais proximo: pasta de saida ainda
        // inexistente herda o mount dele (mountpoint abaixo de
        // ancestral existente e impossivel sem criar a pasta).
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern int statvfs(string path, byte[] buffer);

        private static string StatvfsBlockedOption(string outputDir)
        {
            try
            {
                // Arquivo existente consulta ele mesmo: bind mount
                // noexec sobre UnityPlayer.so/executavel nao aparece
                // no statvfs da pasta. Inexistente sobe ao ancestral.
                string dir = outputDir;
                while (!string.IsNullOrEmpty(dir) &&
                       !Directory.Exists(dir) && !File.Exists(dir))
                {
                    string parent = Path.GetDirectoryName(dir);
                    if (parent == dir)
                        break;
                    dir = parent;
                }
                if (string.IsNullOrEmpty(dir) ||
                    (!Directory.Exists(dir) && !File.Exists(dir)))
                    return null;
                var buffer = new byte[144];
                if (statvfs(dir, buffer) != 0)
                    return null;
                ulong flags = BitConverter.ToUInt64(buffer, 72);
                if ((flags & 0x1) != 0)
                    return "ro";
                if ((flags & 0x8) != 0)
                    return "noexec";
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Mountpoints de /proc/mounts (desescapados), ou lista
        // vazia se ilegivel/fora do Linux.
        private static System.Collections.Generic.List<string> ReadMountPoints()
        {
            var points = new System.Collections.Generic.List<string>();
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return points;
            try
            {
                foreach (string line in
                         File.ReadAllText("/proc/mounts").Split('\n'))
                {
                    string[] fields = line.Split(' ');
                    if (fields.Length >= 2 && fields[1].Length > 0)
                        points.Add(UnescapeMountField(fields[1]));
                }
            }
            catch (Exception)
            {
                // Sem /proc: guardas por mountpoint ficam fail-open,
                // as de symlink/texto continuam valendo.
            }
            return points;
        }

        // Identidades (dev+inode) dos mountpoints existentes, p/
        // reconhecer mountpoint aninhado mesmo quando o caminho
        // listado e alias do caminho varrido. Mountpoint que e
        // bind da subpasta varrida (mesmo inode, montado tambem
        // noutro lugar) tambem entra: abortar e o lado seguro.
        private static System.Collections.Generic.HashSet<string>
            MountPointIdentities(
                System.Collections.Generic.List<string> mountPoints)
        {
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (string point in mountPoints)
            {
                string id = DirIdentityOrNull(point);
                if (id != null)
                    ids.Add(id);
            }
            return ids;
        }

        // Mountpoint igual ou abaixo de root (textual, root ja
        // canonico): delete recursivo atravessaria p/ o FS montado.
        private static void ThrowIfMountPointInside(
            string root, System.Collections.Generic.List<string> mountPoints)
        {
            foreach (string point in mountPoints)
                if (point == root ||
                    point.StartsWith(root + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        "mountpoint dentro de " + root + ": " + point +
                        "; delete recursivo nao atravessa p/ fora do " +
                        "destino declarado.");
        }

        // Opcao bloqueante ("noexec"/"ro") do mount mais especifico
        // de path em /proc/mounts, ou null. Separado do IO p/ a
        // regra ser conferivel isolada.
        private static string BlockedMountOption(string path, string mountsText)
        {
            string bestOption = null;
            int bestLength = -1;
            foreach (string line in mountsText.Split('\n'))
            {
                string[] fields = line.Split(' ');
                if (fields.Length < 4)
                    continue;
                string mountPoint = UnescapeMountField(fields[1]);
                bool matches = mountPoint == "/" ||
                               path == mountPoint ||
                               path.StartsWith(mountPoint + "/",
                                               StringComparison.Ordinal);
                if (!matches || mountPoint.Length < bestLength)
                    continue;
                bestLength = mountPoint.Length;
                // Vale a ULTIMA opcao de cada par: "noexec,exec"/
                // "ro,rw" (remount) nao bloqueia, e o statvfs ja
                // teria dito o mesmo — sem isto o parse abortava
                // um mount executavel/gravavel.
                bool? execState = null;
                bool? rwState = null;
                foreach (string option in fields[3].Split(','))
                {
                    if (option == "noexec") execState = false;
                    else if (option == "exec") execState = true;
                    else if (option == "ro") rwState = false;
                    else if (option == "rw") rwState = true;
                }
                bestOption = execState == false ? "noexec"
                           : rwState == false ? "ro" : null;
            }
            return bestOption;
        }

        // /proc/mounts escapa espaco/tab/newline/backslash como
        // \040 \011 \012 \134 no mountpoint.
        private static string UnescapeMountField(string field)
        {
            if (field.IndexOf('\\') < 0)
                return field;
            var builder = new System.Text.StringBuilder(field.Length);
            for (int i = 0; i < field.Length; i++)
            {
                if (field[i] == '\\' && i + 3 < field.Length &&
                    field[i + 1] >= '0' && field[i + 1] <= '7' &&
                    field[i + 2] >= '0' && field[i + 2] <= '7' &&
                    field[i + 3] >= '0' && field[i + 3] <= '7')
                {
                    builder.Append((char)(
                        (field[i + 1] - '0') * 64 +
                        (field[i + 2] - '0') * 8 +
                        (field[i + 3] - '0')));
                    i += 3;
                }
                else
                {
                    builder.Append(field[i]);
                }
            }
            return builder.ToString();
        }

        // Aborta se houver symlink ou mountpoint em qualquer
        // profundidade sob root (inclusive o proprio root ser
        // mountpoint/alias de um), ou subpasta nao-vazia sem
        // escrita (delete parcial). Iterativo com enumeração
        // preguiçosa: só nomes de diretório ficam na pilha, a
        // árvore inteira nunca é materializada em RAM. Entrada
        // ilegível lança — abortar antes do delete é o lado seguro
        // (nada foi apagado nem mutado ainda). Pasta vazia readonly
        // nao aborta: remove-la so exige escrita no pai, que por
        // ser nao-vazio ja foi conferido.
        private static void ThrowIfNestedSymlinkOrMount(
            string root, System.Collections.Generic.HashSet<string> mountIds,
            string parentDir)
        {
            string rootId = DirIdentityOrNull(root);
            if (rootId != null && mountIds.Contains(rootId))
                throw new InvalidOperationException(
                    root + " e um mountpoint (ou alias de um); delete " +
                    "recursivo nao atravessa p/ fora do destino declarado.");
            // Root em device diferente do pai = mount/subvolume
            // mesmo com /proc/mounts mascarado (mountIds vazio):
            // pasta comum dentro da pasta de saida herda o device.
            string rootDevice = IdentityDevice(rootId);
            string parentDevice = string.IsNullOrEmpty(parentDir)
                ? null
                : IdentityDevice(DirIdentityOrNull(parentDir));
            if (rootDevice != null && parentDevice != null &&
                rootDevice != parentDevice)
                throw new InvalidOperationException(
                    root + " esta em outro device que a pasta de saida " +
                    "(mount/subvolume); delete recursivo nao atravessa " +
                    "p/ fora do destino declarado.");
            var pending = new System.Collections.Generic.Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                bool anyEntry = false;
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if (PathIsSymlink(entry))
                        throw new InvalidOperationException(
                            "symlink aninhado dentro de " + root + ": " + entry +
                            "; delete recursivo nao atravessa p/ fora do " +
                            "destino declarado.");
                    if (!anyEntry)
                    {
                        anyEntry = true;
                        // W+X: sem X nao da p/ apagar (nem conferir)
                        // as entradas, e o delete falharia parcial.
                        if (AccessOk(dir, 2 /* W_OK */ | 1 /* X_OK */) == false)
                            throw new InvalidOperationException(
                                "subpasta sem escrita/busca dentro de " +
                                root + ": " + dir + "; delete recursivo " +
                                "apagaria o player anterior so parcialmente.");
                    }
                    // Identidade de TODA entrada, arquivo inclusive:
                    // bind mount de arquivo aninhado nao e pasta,
                    // mas unlink dele e EBUSY e o delete parcial
                    // aconteceria com os irmaos ja apagados.
                    string entryId = DirIdentityOrNull(entry);
                    if (entryId != null && mountIds.Contains(entryId))
                        throw new InvalidOperationException(
                            "mountpoint aninhado dentro de " + root +
                            ": " + entry + "; delete recursivo nao " +
                            "atravessa p/ fora do destino declarado.");
                    if (Directory.Exists(entry))
                    {
                        string entryDevice = IdentityDevice(entryId);
                        if (rootDevice != null && entryDevice != null &&
                            entryDevice != rootDevice)
                            throw new InvalidOperationException(
                                "subpasta em outro device dentro de " +
                                root + ": " + entry + " (mount/subvolume " +
                                "sem /proc legivel); delete recursivo " +
                                "nao atravessa p/ fora do destino declarado.");
                        pending.Push(entry);
                    }
                }
            }
        }

        // true se "chave=valor" (ASCII) aparece nos primeiros
        // 64 KiB do arquivo, com valor de verdade (>= 8 caracteres
        // alfanumericos/hifen logo apos a chave: "build-guid="
        // vazio ou truncado e lixo parcial, nao o guid do build).
        // boot.config e pequeno; leitura limitada p/ nao varrer
        // arquivo gigante/lixo no pico. Nunca lanca.
        private static bool FileContainsKeyWithValue(string path, string key)
        {
            try
            {
                byte[] wanted = System.Text.Encoding.ASCII.GetBytes(key);
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read, FileShare.Read))
                {
                    int limit = (int)Math.Min(stream.Length, 65536);
                    var buffer = new byte[limit];
                    if (!ReadExact(stream, buffer))
                        return false;
                    for (int i = 0; i + wanted.Length <= buffer.Length; i++)
                    {
                        // Ancorado no inicio da linha: boot.config e
                        // "chave=valor" por linha; "xbuild-guid=..."
                        // ou a chave dentro de outro valor nao conta.
                        if (i > 0 && buffer[i - 1] != (byte)'\n')
                            continue;
                        bool match = true;
                        for (int j = 0; j < wanted.Length; j++)
                            if (buffer[i + j] != wanted[j])
                            {
                                match = false;
                                break;
                            }
                        if (!match)
                            continue;
                        int valueChars = 0;
                        for (int k = i + wanted.Length;
                             k < buffer.Length; k++)
                        {
                            byte c = buffer[k];
                            bool valueChar =
                                (c >= (byte)'0' && c <= (byte)'9') ||
                                (c >= (byte)'a' && c <= (byte)'z') ||
                                (c >= (byte)'A' && c <= (byte)'Z') ||
                                c == (byte)'-';
                            if (!valueChar)
                                break;
                            valueChars++;
                        }
                        if (valueChars >= 8)
                            return true;
                    }
                    return false;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ELF64 little-endian x86-64 executavel/compartilhado de
        // verdade: cabecalho inteiro E tabelas de programa/secao e
        // segmentos PT_LOAD dentro do arquivo - so o magic (ou so o
        // cabecalho) aceitaria binario truncado com o nome certo, e
        // truncado nao abre na captura. Ausente/ilegivel/curto =
        // false, nunca lanca.
        private static bool FileIsElf64X64(string path)
        {
            return FileIsElf64X64(path, false);
        }

        // requireEntry: executavel de verdade (stub/crash handler)
        // tem e_entry dentro de um PT_LOAD executavel; .so tem
        // e_entry=0 e nao e cobrado. ELF com entry zerado/fora dos
        // segmentos carrega como biblioteca, nao executa.
        private static bool FileIsElf64X64(string path, bool requireEntry)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read, FileShare.Read))
                {
                    var header = new byte[64];
                    if (!ReadExact(stream, header))
                        return false;
                    if (header[0] != 0x7F || header[1] != (byte)'E' ||
                        header[2] != (byte)'L' || header[3] != (byte)'F' ||
                        header[4] != 2 ||   // ELFCLASS64
                        header[5] != 1 ||   // little-endian
                        header[6] != 1)     // EV_CURRENT
                        return false;
                    int type = header[16] | (header[17] << 8);
                    int machine = header[18] | (header[19] << 8);
                    // ET_EXEC/ET_DYN, EM_X86_64: o stub e o
                    // UnityPlayer.so do StandaloneLinux64 sao assim.
                    if ((type != 2 && type != 3) || machine != 62)
                        return false;
                    long fileLength = stream.Length;
                    ulong phoff = BitConverter.ToUInt64(header, 32);
                    ulong shoff = BitConverter.ToUInt64(header, 40);
                    int ehsize = header[52] | (header[53] << 8);
                    int phentsize = header[54] | (header[55] << 8);
                    int phnum = header[56] | (header[57] << 8);
                    int shentsize = header[58] | (header[59] << 8);
                    int shnum = header[60] | (header[61] << 8);
                    // phnum limitado: tabela gigante e lixo/forjado,
                    // e a varredura abaixo fica limitada em RAM/tempo.
                    // (PN_XNUM 0xFFFF, escape p/ sh_info, nao ocorre
                    // no stub/.so/libdecor reais.)
                    if (ehsize != 64 || phentsize != 56 ||
                        phnum < 1 || phnum > 128 ||
                        phoff > (ulong)fileLength ||
                        (ulong)(phnum * phentsize) >
                            (ulong)fileLength - phoff)
                        return false;
                    if (shnum > 0 &&
                        (shentsize != 64 || shoff > (ulong)fileLength ||
                         (ulong)(shnum * shentsize) >
                             (ulong)fileLength - shoff))
                        return false;
                    // Segmentos carregaveis dentro do arquivo: PT_LOAD
                    // apontando p/ alem do EOF e truncamento, mesmo
                    // com cabecalho e tabelas intactos. E tem que
                    // existir ao menos um PT_LOAD com dados: cabecalho
                    // + tabela so com PT_NULL/PT_NOTE e ELF forjado/
                    // vazio, nao stub/.so que o loader carregue.
                    ulong entryPoint = BitConverter.ToUInt64(header, 24);
                    var phdr = new byte[56];
                    bool hasLoadSegment = false;
                    bool entryInExecLoad = false;
                    for (int i = 0; i < phnum; i++)
                    {
                        stream.Seek((long)phoff + (long)i * phentsize,
                                    SeekOrigin.Begin);
                        if (!ReadExact(stream, phdr))
                            return false;
                        uint pType = BitConverter.ToUInt32(phdr, 0);
                        ulong pOffset = BitConverter.ToUInt64(phdr, 8);
                        ulong pFilesz = BitConverter.ToUInt64(phdr, 32);
                        if (pType == 3) // PT_INTERP
                        {
                            // Interpretador (ld-linux) nomeado tem
                            // que existir nesta maquina (build e
                            // captura sao a mesma VM): stub completo
                            // apontando p/ loader ausente nao executa
                            // e o access(X_OK) nao ve isso.
                            if (pFilesz < 2 || pFilesz > 4096 ||
                                pOffset > (ulong)fileLength ||
                                pFilesz > (ulong)fileLength - pOffset)
                                return false;
                            var interpBytes = new byte[(int)pFilesz];
                            stream.Seek((long)pOffset, SeekOrigin.Begin);
                            if (!ReadExact(stream, interpBytes))
                                return false;
                            int interpLength = Array.IndexOf(interpBytes, (byte)0);
                            if (interpLength <= 0)
                                return false;
                            string interp = System.Text.Encoding.ASCII
                                .GetString(interpBytes, 0, interpLength);
                            if (!interp.StartsWith("/", StringComparison.Ordinal) ||
                                !File.Exists(interp))
                                return false;
                            continue;
                        }
                        if (pType != 1) // PT_LOAD
                            continue;
                        ulong pVaddr = BitConverter.ToUInt64(phdr, 16);
                        ulong pMemsz = BitConverter.ToUInt64(phdr, 40);
                        if (pMemsz < pFilesz ||
                            (pMemsz > 0 && pVaddr > ulong.MaxValue - pMemsz))
                            return false;
                        if (pFilesz > 0)
                        {
                            hasLoadSegment = true;
                            if (pOffset > (ulong)fileLength ||
                                pFilesz > (ulong)fileLength - pOffset)
                                return false;
                            uint pFlags = BitConverter.ToUInt32(phdr, 4);
                            if ((pFlags & 1) != 0 /* PF_X */ &&
                                entryPoint >= pVaddr &&
                                entryPoint - pVaddr < pFilesz)
                                entryInExecLoad = true;
                        }
                    }
                    return hasLoadSegment &&
                           (!requireEntry ||
                            (entryPoint != 0 && entryInExecLoad));
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // PE gerenciado de verdade: MZ + e_lfanew (offset 0x3C)
        // apontando p/ a assinatura "PE\0\0", COFF/optional header
        // coerentes, dados crus das secoes dentro do arquivo e
        // diretorio CLR (data directory 14) presente — PE nativo
        // renomeado p/ .dll nao tem CLR e o Mono nao o carrega como
        // assembly. So "MZ" (ou so a assinatura) aceitaria arquivo
        // renomeado/truncado como DLL. A maquina do COFF nao e
        // conferida: DLL gerenciada AnyCPU declara I386 mesmo no
        // player x64. Ausente/ilegivel/curto = false, nunca lanca.
        private static bool FileIsPeImage(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length < 64)
                        return false;
                    var dosHeader = new byte[64];
                    if (!ReadExact(stream, dosHeader) ||
                        dosHeader[0] != (byte)'M' || dosHeader[1] != (byte)'Z')
                        return false;
                    int peOffset = BitConverter.ToInt32(dosHeader, 0x3C);
                    if (peOffset < 64 || peOffset > stream.Length - 24)
                        return false;
                    stream.Seek(peOffset, SeekOrigin.Begin);
                    // Assinatura (4) + COFF header (20).
                    var coff = new byte[24];
                    if (!ReadExact(stream, coff) ||
                        coff[0] != (byte)'P' || coff[1] != (byte)'E' ||
                        coff[2] != 0 || coff[3] != 0)
                        return false;
                    int sectionCount = coff[6] | (coff[7] << 8);
                    int optionalSize = coff[20] | (coff[21] << 8);
                    long sectionTable = (long)peOffset + 24 + optionalSize;
                    if (sectionCount < 1 || sectionCount > 96 ||
                        optionalSize < 2 ||
                        sectionTable > stream.Length ||
                        (long)sectionCount * 40 >
                            stream.Length - sectionTable)
                        return false;
                    // Optional header PE32/PE32+ de verdade.
                    stream.Seek(peOffset + 24, SeekOrigin.Begin);
                    var optionalMagic = new byte[2];
                    if (!ReadExact(stream, optionalMagic))
                        return false;
                    int magic = optionalMagic[0] | (optionalMagic[1] << 8);
                    if (magic != 0x10B && magic != 0x20B)
                        return false;
                    // Diretorio CLR (indice 14) no optional header:
                    // data directories comecam em 96 (PE32) ou 112
                    // (PE32+) dentro dele. RVA+tamanho zerados =
                    // PE nativo, nao assembly gerenciado.
                    int clrEntryOffset = (magic == 0x20B ? 112 : 96) + 14 * 8;
                    if (optionalSize < clrEntryOffset + 8)
                        return false;
                    // NumberOfRvaAndSizes (92 no PE32, 108 no PE32+):
                    // abaixo de 15, os bytes do "diretorio CLR" nem
                    // sao diretorio — e lixo da tabela de secoes.
                    stream.Seek(peOffset + 24 + (magic == 0x20B ? 108 : 92),
                                SeekOrigin.Begin);
                    var rvaCountBytes = new byte[4];
                    if (!ReadExact(stream, rvaCountBytes) ||
                        BitConverter.ToUInt32(rvaCountBytes, 0) < 15)
                        return false;
                    stream.Seek(peOffset + 24 + clrEntryOffset,
                                SeekOrigin.Begin);
                    var clrEntry = new byte[8];
                    if (!ReadExact(stream, clrEntry))
                        return false;
                    uint clrRva = BitConverter.ToUInt32(clrEntry, 0);
                    uint clrSize = BitConverter.ToUInt32(clrEntry, 4);
                    // Header CLR (IMAGE_COR20_HEADER) tem 72 bytes:
                    // diretorio menor/zerado nao e assembly.
                    if (clrRva == 0 || clrSize < 72)
                        return false;
                    // Dados crus de cada secao dentro do arquivo:
                    // secao apontando p/ alem do EOF e truncamento.
                    // Guarda os intervalos p/ mapear o RVA do CLR.
                    var section = new byte[40];
                    var secVa = new uint[sectionCount];
                    var secRawPtr = new uint[sectionCount];
                    var secRawSize = new uint[sectionCount];
                    var secSpan = new ulong[sectionCount];
                    long clrFileOffset = -1;
                    for (int i = 0; i < sectionCount; i++)
                    {
                        stream.Seek(sectionTable + (long)i * 40,
                                    SeekOrigin.Begin);
                        if (!ReadExact(stream, section))
                            return false;
                        uint virtualSize = BitConverter.ToUInt32(section, 8);
                        uint virtualAddress = BitConverter.ToUInt32(section, 12);
                        uint rawSize = BitConverter.ToUInt32(section, 16);
                        uint rawPointer = BitConverter.ToUInt32(section, 20);
                        if (rawSize > 0 &&
                            (rawPointer > stream.Length ||
                             rawSize > stream.Length - rawPointer))
                            return false;
                        secVa[i] = virtualAddress;
                        secRawPtr[i] = rawPointer;
                        secRawSize[i] = rawSize;
                        // RVA do CLR dentro desta secao e o header
                        // de 72 bytes cabendo nos dados crus dela:
                        // RVA p/ fora das secoes e PE forjado, o
                        // Mono nao carrega como assembly.
                        ulong span = Math.Max(virtualSize, rawSize);
                        secSpan[i] = span;
                        if (clrRva >= virtualAddress &&
                            (ulong)(clrRva - virtualAddress) < span)
                        {
                            ulong candidate = (ulong)rawPointer +
                                (clrRva - virtualAddress);
                            if (candidate + 72 <=
                                    (ulong)rawPointer + rawSize &&
                                candidate + 72 <= (ulong)stream.Length)
                                clrFileOffset = (long)candidate;
                        }
                    }
                    if (clrFileOffset < 0)
                        return false;
                    // Header CLR (IMAGE_COR20_HEADER) de verdade:
                    // cb=72 e diretorio de metadados apontando p/
                    // dentro de uma secao. Diretorio CLR p/ 72 bytes
                    // zerados passava antes e o Mono nao carrega.
                    stream.Seek(clrFileOffset, SeekOrigin.Begin);
                    var cor20 = new byte[72];
                    if (!ReadExact(stream, cor20) ||
                        BitConverter.ToUInt32(cor20, 0) != 72)
                        return false;
                    uint metadataRva = BitConverter.ToUInt32(cor20, 8);
                    uint metadataSize = BitConverter.ToUInt32(cor20, 12);
                    if (metadataRva == 0 || metadataSize < 32)
                        return false;
                    long metadataOffset = -1;
                    for (int i = 0; i < sectionCount; i++)
                    {
                        if (metadataRva < secVa[i] ||
                            (ulong)(metadataRva - secVa[i]) >= secSpan[i])
                            continue;
                        ulong candidate = (ulong)secRawPtr[i] +
                            (metadataRva - secVa[i]);
                        if (candidate + metadataSize <=
                                (ulong)secRawPtr[i] + secRawSize[i] &&
                            candidate + metadataSize <=
                                (ulong)stream.Length)
                            metadataOffset = (long)candidate;
                    }
                    if (metadataOffset < 0)
                        return false;
                    // Raiz dos metadados CLI: assinatura BSJB,
                    // versao, tabela de streams com #~ (ou #-,
                    // tabelas) e #Strings, cada stream dentro do
                    // tamanho declarado. E a identidade de assembly
                    // gerenciado; PE nativo/forjado nao tem.
                    int rootBytes = (int)Math.Min((long)metadataSize, 65536);
                    var root = new byte[rootBytes];
                    stream.Seek(metadataOffset, SeekOrigin.Begin);
                    if (!ReadExact(stream, root) ||
                        root[0] != (byte)'B' || root[1] != (byte)'S' ||
                        root[2] != (byte)'J' || root[3] != (byte)'B')
                        return false;
                    uint versionLength = BitConverter.ToUInt32(root, 12);
                    if (versionLength > 256)
                        return false;
                    long pos = 16 + ((versionLength + 3) & ~3u);
                    if (pos + 4 > rootBytes)
                        return false;
                    int streamCount = root[pos + 2] | (root[pos + 3] << 8);
                    if (streamCount < 1 || streamCount > 16)
                        return false;
                    pos += 4;
                    bool hasTables = false;
                    bool hasStrings = false;
                    for (int i = 0; i < streamCount; i++)
                    {
                        if (pos + 8 > rootBytes)
                            return false;
                        uint streamOffset =
                            BitConverter.ToUInt32(root, (int)pos);
                        uint streamSize =
                            BitConverter.ToUInt32(root, (int)pos + 4);
                        if ((ulong)streamOffset + streamSize > metadataSize)
                            return false;
                        pos += 8;
                        long nameStart = pos;
                        while (pos < rootBytes && root[pos] != 0)
                            pos++;
                        if (pos >= rootBytes || pos == nameStart ||
                            pos - nameStart > 32)
                            return false;
                        string streamName = System.Text.Encoding.ASCII
                            .GetString(root, (int)nameStart,
                                       (int)(pos - nameStart));
                        if (streamName == "#~" || streamName == "#-")
                            hasTables = true;
                        else if (streamName == "#Strings")
                            hasStrings = true;
                        // Nome null-terminado com padding ate 4.
                        pos = nameStart +
                              (((pos - nameStart) + 4) & ~3L);
                    }
                    return hasTables && hasStrings;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Bundle UnityFS de verdade: assinatura, versao de formato,
        // versoes Unity/revisao, tamanho total declarado igual ao
        // arquivo e bloco de informacao dentro dele. So o magic
        // aceitava bundle truncado substituindo managers/level0/
        // sharedassets na conferencia. Nunca lanca.
        private static bool FileIsUnityFsBundle(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read,
                                                   FileShare.Read))
                {
                    if (stream.Length < 32)
                        return false;
                    int headBytes = (int)Math.Min(stream.Length, 8192);
                    var head = new byte[headBytes];
                    if (!ReadExact(stream, head))
                        return false;
                    int pos = 0;
                    string signature;
                    if (!TryReadCString(head, ref pos, out signature) ||
                        signature != "UnityFS" ||
                        pos + 4 > headBytes)
                        return false;
                    uint formatVersion = ReadBigEndianUInt32(head, pos);
                    pos += 4;
                    if (formatVersion < 5 || formatVersion > 9)
                        return false;
                    string unityVersion;
                    string unityRevision;
                    if (!TryReadCString(head, ref pos, out unityVersion) ||
                        unityVersion.Length == 0 ||
                        !TryReadCString(head, ref pos, out unityRevision) ||
                        unityRevision.Length == 0 ||
                        pos + 20 > headBytes)
                        return false;
                    ulong totalSize =
                        ((ulong)ReadBigEndianUInt32(head, pos) << 32) |
                        ReadBigEndianUInt32(head, pos + 4);
                    uint compressedInfoSize =
                        ReadBigEndianUInt32(head, pos + 8);
                    uint uncompressedInfoSize =
                        ReadBigEndianUInt32(head, pos + 12);
                    long headerEnd = (long)pos + 20;
                    return totalSize == (ulong)stream.Length &&
                           compressedInfoSize > 0 &&
                           uncompressedInfoSize > 0 &&
                           headerEnd + compressedInfoSize <= stream.Length;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static uint ReadBigEndianUInt32(byte[] buffer, int offset)
        {
            return ((uint)buffer[offset] << 24) |
                   ((uint)buffer[offset + 1] << 16) |
                   ((uint)buffer[offset + 2] << 8) |
                   buffer[offset + 3];
        }

        private static bool TryReadCString(byte[] buffer, ref int pos,
                                           out string value)
        {
            value = null;
            int start = pos;
            while (pos < buffer.Length && buffer[pos] != 0)
            {
                if (buffer[pos] < 0x20 || buffer[pos] > 0x7e)
                    return false;
                pos++;
            }
            if (pos >= buffer.Length || pos - start > 128)
                return false;
            value = System.Text.Encoding.ASCII.GetString(
                buffer, start, pos - start);
            pos++; // null terminator
            return true;
        }

        // Texto UTF-8 presente no arquivo (nome do assembly na
        // #Strings, produto no app.info), varredura em blocos com
        // sobreposicao e teto de leitura: DLL gigante/lixo nao
        // vira leitura sem limite no pos-build. Nunca lanca.
        private static bool FileContainsUtf8(string path, string text)
        {
            try
            {
                byte[] needle = System.Text.Encoding.UTF8.GetBytes(text);
                if (needle.Length == 0)
                    return false;
                using (var stream = new FileStream(path, FileMode.Open,
                                                   FileAccess.Read,
                                                   FileShare.Read))
                {
                    const long limit = 64L * 1024 * 1024;
                    var buffer = new byte[65536 + needle.Length];
                    int carry = 0;
                    long readTotal = 0;
                    while (readTotal < limit)
                    {
                        int want = (int)Math.Min(
                            buffer.Length - carry, limit - readTotal);
                        int read = stream.Read(buffer, carry, want);
                        if (read <= 0)
                            return false;
                        readTotal += read;
                        int available = carry + read;
                        for (int i = 0; i + needle.Length <= available; i++)
                        {
                            bool match = true;
                            for (int j = 0; j < needle.Length; j++)
                                if (buffer[i + j] != needle[j])
                                {
                                    match = false;
                                    break;
                                }
                            if (match)
                                return true;
                        }
                        carry = Math.Min(needle.Length - 1, available);
                        Array.Copy(buffer, available - carry, buffer, 0,
                                   carry);
                    }
                    return false;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool ReadExact(Stream stream, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int n = stream.Read(buffer, read, buffer.Length - read);
                if (n <= 0)
                    return false;
                read += n;
            }
            return true;
        }

        // -1 = ausente/ilegível (p/ a conferência de player completo).
        private static long FileBytesOrMinusOne(string path)
        {
            try
            {
                return File.Exists(path) ? new FileInfo(path).Length : -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        // access(2) com X_OK: true/false = bit +x presente/ausente;
        // null = não deu p/ saber (Editor fora do Linux, libc sem o
        // símbolo) e aí não reprova um build válido. "libc.so.6"
        // explícito: o Mono do Unity não resolve "libc" sem symlink.
        [DllImport("libc.so.6", SetLastError = true)]
        private static extern int access(string pathname, int mode);

        private static bool? IsExecutableFile(string path)
        {
            return AccessOk(path, 1 /* X_OK */);
        }

        // access(2) generico: true/false = permissao presente/
        // ausente p/ o uid efetivo (ACL inclusa); null = nao deu
        // p/ saber (fora do Linux, libc sem o simbolo) e ai o
        // chamador nao aborta por diagnostico.
        private static bool? AccessOk(string path, int mode)
        {
            if (Application.platform != RuntimePlatform.LinuxEditor)
                return null;
            try
            {
                return access(path, mode) == 0;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // -1 = não deu p/ medir (nunca aborta por diagnóstico).
        // Mede o filesystem do destino, nao o de "/": GetPathRoot
        // no Linux e sempre "/" e output em outro mount (disco
        // externo, tmpfs) reportaria o espaco errado. DriveInfo
        // aceita qualquer caminho existente no Mono (statvfs);
        // sobe ate o ancestral existente mais proximo da pasta-pai.
        private static long FreeDiskMB(string output)
        {
            try
            {
                string dir = Path.GetDirectoryName(output);
                while (!string.IsNullOrEmpty(dir) &&
                       !Directory.Exists(dir))
                {
                    string parent = Path.GetDirectoryName(dir);
                    if (parent == dir)
                        break;
                    dir = parent;
                }
                if (string.IsNullOrEmpty(dir))
                    dir = Path.GetPathRoot(output);
                if (string.IsNullOrEmpty(dir))
                    return -1;
                return new DriveInfo(dir).AvailableFreeSpace / 1048576;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        // Qualquer -hud*/--hud* que não seja -hudBuildOutput é typo
        // do launcher: falhar alto em vez de buildar no output
        // default. Dois traços incluídos: "--hudBuildOutput" não
        // começa com "-hud" e escaparia p/ o default em silêncio.
        private static void ValidateHudArgs()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                // Deteccao case-insensitive ("-HudBuildOutput" e typo
                // do launcher, nao flag de outro sistema), aceitacao
                // exata abaixo: caixa errada falha em vez de cair no
                // output default em silencio.
                string lower = arg.ToLowerInvariant();
                if (!lower.StartsWith("-hud", StringComparison.Ordinal) &&
                    !lower.StartsWith("--hud", StringComparison.Ordinal))
                    continue;
                if (arg == "-hudBuildOutput" ||
                    arg.StartsWith("-hudBuildOutput=", StringComparison.Ordinal))
                    continue;
                throw new InvalidOperationException(
                    "argumento desconhecido (typo?): " + arg +
                    " — o unico -hud* aceito e -hudBuildOutput.");
            }
        }

        // null = flag ausente; "" = flag presente sem valor (próximo
        // argumento é outra flag ou não existe) — sem isto,
        // "-hudBuildOutput -logFile x" geraria um player chamado
        // "-logFile" no CWD em vez de falhar. Aceita "flag valor" e
        // "flag=valor" (nesta o valor pode começar com '-'); com a
        // flag repetida, a última ocorrência vence.
        private static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            string result = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(name + "=", StringComparison.Ordinal))
                {
                    result = args[i].Substring(name.Length + 1);
                    continue;
                }
                if (args[i] != name)
                    continue;
                result = i + 1 >= args.Length || args[i + 1].StartsWith("-")
                    ? ""
                    : args[i + 1];
            }
            return result;
        }
    }
}
