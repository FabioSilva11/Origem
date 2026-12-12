// HUD MOBILE — orquestrador batchmode do pipeline Mixamo.
// Uma única invocação do Unity encadeia, nesta ordem:
//   1. MixamoImportSetup.Apply()        (import settings dos FBX)
//   2. MixamoUpperBodyHipSetup.Run()    (camadas UpperBodyHip/Punch)
//   3. HudMobileBuild.BuildLinux()      (player Linux, -hudBuildOutput)
// Motivo: abrir o Editor três vezes nesta VM (RAM apertada) triplica o
// pico de memória e o tempo de import; aqui é um processo só, com
// liberação de assets não usados entre as etapas.
//
// Uso batchmode (launcher externo cuida de RAM, timeout, log e
// exit code; não há script versionado no projeto):
//   Unity -batchmode -nographics -quit -projectPath <origem> \
//     -executeMethod Origem.HudMobile.Editor.MixamoPipeline.Run \
//     -mixamoStage apply|hip|build|all \
//     -hudBuildOutput <caminho/origem> -logFile <log>
//
// -mixamoStage (default all, só quando o argumento está AUSENTE):
// apply = só import settings; hip = só camadas + gate (NÃO builda);
// build = só gate + player (controller em disco precisa estar íntegro);
// all = as três etapas. Valor ausente, desconhecido ou repetido com
// valores conflitantes é ERRO DE USO (exit 5) e nada roda — nunca cai
// no build por acidente de digitação ("biuld" buildava antes!). Idem
// qualquer argumento -mixamo* desconhecido (ex.: "-mixamoStag hip"
// caía no default all e buildava) e variantes com traço a mais/
// travessão/sem traço ("--mixamoStage apply" caía no default all e
// buildava o pipeline inteiro): erro de uso, nada roda.
//
// Apply() e Run() são void. O Run() do hip só loga [MixamoHip] e
// retorna. Já o Apply() em batchmode chama EditorApplication.Exit
// SEMPRE ao fim do RESUMO — Exit(1) com errors/missing > 0 e
// Exit(0) nos demais casos, INCLUSIVE pending>0 (lote parcial!) e
// sucesso completo — e o BuildLinux idem, Exit(0|1) ao fim e
// Exit(1) na exceção do wrapper dele. EditorApplication.Exit sai
// "right away" (doc Unity): sem interceptação, o stage=all morreria
// no Exit(0) do Apply sem rodar hip/build, o stage=apply com
// pending>0 sairia 0 (sucesso falso) e o código pós-BuildLinux
// (captura do result=, exit 4) nunca rodaria. Por isso
// o Run instala em batchmode um handler
// EditorApplication.wantsToQuit que retorna false durante TODO o
// pipeline — não só durante a etapa: o Exit da etapa pode ser
// diferido e só tentar quitar depois que ela retorna, já no
// hip/gate/decisão final, quando um handler removido no finally
// da etapa não protegeria mais nada. O handler só retorna true
// UMA vez depois que este orquestrador pede o próprio Exit
// (ExitPipeline/ExitSuccess marcam s_OwnExitRequested ANTES de
// chamar Exit): se esse quit for cancelado por wantsToQuit de
// terceiros e um quit estranho chegar depois (-quit/exit diferido
// de etapa), liberá-lo de novo encerraria o processo com o código
// DELE (tipicamente 0), mascarando a falha do pipeline — o 2º
// quit é bloqueado e quem encerra é o watchdog, com o código
// pedido. O handler loga quando cancela um quit, e é
// esse log que prova a interceptação na rodada real; se o Exit da
// etapa não passar por wantsToQuit nesta versão do Editor, o
// processo sai no código da etapa e a correção definitiva é no
// MixamoImportSetup/HudMobileBuild (não chamarem Exit quando
// invocados pelo pipeline), fora deste arquivo. Por isso
// este orquestrador confere o resultado observável de cada etapa: o
// RESUMO do Apply é capturado do log (pending/errors/missing > 0 ou
// RESUMO ausente = etapa incompleta, aborta sem hip/build — o lote de
// reimports do Apply NÃO é sucesso parcial) e a etapa 2 passa pelo gate
// ValidateHipIntegration, abortando ANTES do build se a integração não
// estiver íntegra: gerar o player sem ela gastaria o pico de RAM do
// build para produzir um binário quebrado, com cara de sucesso. Erro de
// registro dos prefabs no NetworkAnimator (log [MixamoHip] da etapa 2,
// fora do controller) também aborta, idem exceção logada dentro da
// etapa (LogType.Exception, sem prefixo): sem ele os bools Hip* não chegam
// às cópias remotas e o player sairia quebrado com gate verde. Idem
// aborto precoce do setup (preflight/clipes obrigatórios ausentes):
// ele retorna sem registrar os prefabs, e um controller antigo íntegro
// em disco passaria no gate com exit 0/build como se a etapa tivesse
// rodado até o fim.
//
// O gate exige, nas DUAS leituras (API do Editor E YAML salvo em disco,
// seguindo os fileIDs camada -> state machine -> estados/transições), o
// grafo EXATO que o MixamoUpperBodyHipSetup grava — camada gerenciada
// com edição manual divergente é falha, não variação aceita:
//   * Base Layer única no índice 0 e UpperBody/UpperBodyHip/
//     PunchUpperBody únicas nos índices 1/2/3, e NENHUMA camada
//     além dessas quatro (camada intrusa entre elas esconderia o
//     hip/punch; uma 5ª camada POR CIMA do Punch, índice >= 4,
//     passava nas duas leituras e, em Override com peso, escondia
//     hip e soco com o gate verde), Override, MESMA máscara da
//     UpperBody COM parte ativa (humanoid ou transform — máscara
//     presente mas vazia é pose morta: o setup barra no preflight,
//     mas o stage=build não roda o setup e o gate aprovava),
//     não-sincronizadas, sem IK, defaultWeight 0 (nascem
//     desligadas; quem modula é o runtime) e state machines
//     NÃO-nulas, DISTINTAS e NÃO-sincronizadas nas QUATRO camadas
//     (Base/UpperBody sincronizadas também reprovam: a SM própria
//     é ignorada no runtime, máquina morta mesmo não-nula; SM
//     compartilhada faria uma camada animar os estados da outra; Base
//     ou UpperBody com SM nula/duplicada é player quebrado mesmo com
//     hip/punch íntegros — é a pilha exata que o setup valida). SM
//     não-nula mas VAZIA também reprova nas quatro: Base/UpperBody
//     exigem defaultState não-nulo dentro da própria SM (API e
//     m_DefaultState do YAML apontando p/ estado filho dela), como
//     Hip/Punch já exigiam HipEmpty/PunchEmpty;
//   * estado default HipEmpty/PunchEmpty (sem motion) dentro da SM,
//     sem sub-state-machine, sem entry transition, sem transição
//     de sub-SM (m_StateMachineTransitions, leitura YAML) e sem
//     estado desconhecido nas camadas gerenciadas;
//   * HipCarry/HipFire/Punch presentes COM motion válido (clipe
//     NÃO-empty e NÃO-legacy — clipe sem curva/fora do Mecanim é
//     pose morta que o setup trata como ausente, mas o gate do
//     stage=build aprovava só por ser AnimationClip; idem filhos
//     do BlendTree; HipCarry é BlendTree Simple1D por Speed,
//     thresholds manuais
//     0/3/6,8 conforme os filhos presentes, timeScale 1, filhos sem
//     mirror/cycleOffset, m_Min/MaxThreshold sincronizados com os
//     filhos e sem normalizedBlendValues), speed EXATA do setup
//     (1; Punch 2,5 — speed 100 passava no "> 0" e o golpe sumia),
//     estado normalizado (writeDefaultValues, sem mirror/IK/cycle
//     offset/parâmetro de velocidade, sem behaviour), camada sem
//     behaviour/motions próprios e sem syncedLayerAffectsTiming, e
//     transição AnyState EXATA p/ cada estado presente: conjunto
//     completo de condições mutuamente exclusivas do setup (ex.:
//     HipCarry exige HipUnarmed/HipFiring=false e os bools dos
//     estados opcionais presentes=false — condição a mais pode
//     tornar o estado inalcançável, a menos deixa dois estados
//     casando), sem mute/solo/canTransitionToSelf/exit time/isExit
//     (isExit desviaria p/ o nó Exit da SM em vez do destino),
//     duração fixa EXATA do setup (duração 10s passava no "> 0" e o
//     estado nunca chegava), exitTime 0, offset 0 e interrupção
//     normalizada do setup (source None, orderedInterruption), e
//     NENHUMA AnyState extra (prioridade é a ordem da lista: uma
//     transição intrusa na frente rouba o estado);
//   * saída única Punch -> PunchEmpty por exit time EXATO 0,35 e
//     duração fixa 0,15, sem isExit e sem condições (sem ela, preso
//     no Punch ou saindo no mesmo frame); os demais estados
//     gerenciados não têm transição de saída;
//   * estados opcionais do setup (HipReload/HipCrouch/HipPistolCarry)
//     NÃO são exigidos (clipe opcional ausente é tolerado pelo setup),
//     mas, se presentes, entram no grafo exato acima (motion,
//     AnyState com as condições completas, sem saída);
//   * parâmetros HipFiring/HipUnarmed/HipReloading/HipPistol/
//     HipCrouched (Bool), Punch (Trigger) e Speed (Float), todos
//     com default zerado (bool/float/int) como o setup grava —
//     HipFiring default true nascia em HipFire no spawn/late-join
//     e passava no gate do stage=build, que só conferia o tipo.
// Só o nome da camada NÃO basta: já houve controller salvo com as duas
// camadas presentes mas m_StateMachine: {fileID: 0} (SM nula, nenhum
// estado), que passava na checagem antiga. Controller não-YAML também
// FALHA no gate (sem leitura em disco não há como provar o que o build
// vai consumir; neste projeto o asset é YAML texto).
//
// O gate NÃO salva nada antes de validar: salvar persistiria um
// controller quebrado em memória por cima do bom em disco (o setup,
// quando valida, já salva; import persiste via SaveAndReimport). API e
// YAML têm que passar como estão — é o YAML em disco que o build
// consome. No caminho do build, o gate roda DE NOVO depois do
// FreeMemoryBeforeBuild (que também não salva), imediatamente antes
// do BuildLinux — nenhum unload posterior ao gate pode trocar o
// controller validado por um quebrado sem revalidação. Depois do
// Apply NÃO há AssetDatabase.Refresh global (importaria tudo que
// estiver pendente no projeto, pico de RAM fora do lote).
//
// Para forçar o build mesmo com o gate falhando (ex.: screenshot de
// outra frente), passar a flag EXATA -mixamoPipelineAllowMissingHip
// (sem "=valor"). Ela só libera o BUILD (stage build/all): no
// stage=hip ela é ignorada com aviso, porque ali o objetivo é provar a
// integração — sair 0 com hip quebrado esconderia a falha.
//
// Exit codes: 0 ok; 1 falha de build (HudMobileBuild, inclusive
// result=Succeeded com player incompleto ou totalErrors>0 — o log
// result= sozinho NÃO prova sucesso, ver captura); 2 Apply
// incompleto/falhou (exceção, RESUMO ausente/inconsistente ou
// pending/errors/missing
// > 0 — repetir o stage=apply até pending=0 antes do all); 3 gate
// hip falhou (ou exceção no Run/validação, erro de registro dos
// prefabs ou aborto precoce do setup); 4 exceção no BuildLinux
// (capturada do log do wrapper dele, que chamaria Exit(1));
// 5 erro de uso
// (-mixamoStage/-mixamo* inválido). RESSALVA: os códigos 2 e 4 e o
// encadeamento do all dependem de o wantsToQuit cancelar o Exit
// interno do Apply/BuildLinux (ver acima); sem o log de
// cancelamento na rodada, launcher deve tratar 0/1 vindos direto
// da etapa apply (sem "[MixamoPipeline] Apply completo" no log)
// como etapa truncada, não como pipeline ok.
// Em batchmode, apply/hip com sucesso chamam Exit(0) explícito (não
// dependem do -quit: sem ele o processo ficaria aberto segurando
// RAM até o timeout). No build, o resultado é capturado do log do
// HudMobileBuild ("result=..." com errors=0/restoreFailures=0 +
// player completo + sem exceção do wrapper): sucesso comprovado
// chama Exit(0), falha comprovada Exit(1) e exceção capturada
// Exit(4), mesmo sem -quit; sem
// resultado capturado em batchmode NÃO há Exit(0) no escuro —
// repete-se Exit(1) com log claro. E se o Exit PRÓPRIO for
// diferido e cancelado por wantsToQuit de terceiros (o nosso
// handler libera, outro pode não liberar), um watchdog força
// Environment.Exit(código) após 120s em batchmode — timer de
// thread (dispara mesmo se o Editor parar de bombear o update,
// ex.: quit preso no shutdown) + EditorApplication.update como
// reserva: sem ele o processo penduraria segurando a
// RAM até o timeout do launcher (que mataria do mesmo jeito,
// só que sem preservar o exit code). Fora de batchmode
// (menu do Editor) este orquestrador não chama Exit: loga e retorna
// sem fechar o Editor; e o BuildLinux recusa rodar interativo (só
// batchmode), ou seja, pelo menu as etapas apply/hip/gate rodam mas
// NENHUM player é gerado. EXCEÇÃO anti-pendura: invocado por
// -executeMethod SEM -batchmode (launcher esqueceu a flag), não é
// menu — é automação que esperaria um exit code de um Editor GUI
// aberto p/ sempre; aí nada roda e o processo sai 5 na hora
// (Environment.Exit, sem prompt de salvar pendurando a automação).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Origem.HudMobile.Editor
{
    public static class MixamoPipeline
    {
        private const string k_ControllerPath =
            "Assets/Shooter/Art/Animator/ShooterAnimator.controller";
        private const string k_HipLayerName = "UpperBodyHip";
        private const string k_PunchLayerName = "PunchUpperBody";
        private const string k_AllowMissingHipArg =
            "-mixamoPipelineAllowMissingHip";
        private const string k_StageArg = "-mixamoStage";
        private const string k_UpperBodyLayerName = "UpperBody";
        private const string k_BaseLayerName = "Base Layer";

        // Exit codes (ver cabeçalho): nomeados p/ o log e o launcher
        // nunca divergirem do número mágico solto no meio do Run().
        private const int k_ExitOk = 0;
        private const int k_ExitBuildFailed = 1;
        private const int k_ExitApplyFailed = 2;
        private const int k_ExitGateFailed = 3;
        private const int k_ExitBuildThrew = 4;
        private const int k_ExitUsage = 5;

        // Interceptação de quit (ver cabeçalho): handler instalado
        // pelo Run em batchmode e mantido até o processo sair.
        // s_OwnExitRequested é a ÚNICA liberação: sem ela, qualquer
        // quit (Exit interno de etapa, -quit do launcher) é
        // cancelado; com ela, o quit do próprio pipeline passa.
        private static Func<bool> s_QuitBlocker;
        private static string s_QuitBlockerStage = "pipeline";
        private static bool s_OwnExitRequested;
        // O quit do Exit próprio já passou pelo handler uma vez:
        // um 2º quit depois disso é estranho (o 1º foi cancelado
        // por terceiros, senão o processo já teria encerrado) e
        // liberá-lo mascararia o código pedido com o dele (0).
        // Resetado a cada RequestOwnExit/InstallQuitBlocker.
        private static bool s_OwnQuitAttemptSeen;
        // Watchdog do Exit próprio (ver cabeçalho): código pedido,
        // prazo (EditorApplication.timeSinceStartup) e se o
        // callback já foi assinado em EditorApplication.update.
        private const double k_ExitWatchdogSeconds = 120.0;
        private static int s_OwnExitCode = k_ExitBuildFailed;
        private static double s_OwnExitDeadline;
        private static bool s_ExitWatchdogArmed;
        // Timer do watchdog (thread própria: não depende de o
        // Editor continuar bombeando EditorApplication.update).
        // Referência estática p/ o GC não coletar o timer armado;
        // token invalida callback de pedido anterior (2ª rodada na
        // mesma sessão não herda o prazo da 1ª).
        private static Timer s_ExitWatchdogTimer;
        private static int s_ExitWatchdogToken;
        // Exit code da fase atual p/ exceção que escape dos
        // tratamentos por etapa (wrapper do Run): apply=2,
        // hip/gate=3, build=1 (exceção do BuildLinux em si é 4,
        // tratada na etapa 3).
        private static int s_FailureExitCode = k_ExitBuildFailed;

        // Estado gerenciado esperado na camada. As condições AnyState
        // NÃO ficam aqui: o conjunto exato depende de quais estados
        // opcionais estão presentes (ver ExpectedConditions).
        private sealed class StateSpec
        {
            public string Name;
            public bool MotionRequired;   // false = estado vazio (sem motion)
            public bool AnyStateRequired;
            public bool Optional;         // clipe ausente = estado pulado
            public bool BlendTree;        // HipCarry: árvore, não clipe
            // Valores EXATOS que o setup grava (EnsureState speed=1,
            // PunchSpeed=2,5; durações das AnyStateSpec do setup):
            // "> 0" deixava speed/duração de edição manual passar
            // no stage=build com o grafo "exato" quebrado no tempo.
            public float Speed = 1f;
            public float AnyStateDuration;
        }

        // Saída do Punch (PunchExitTime/duração do setup).
        private const float k_PunchExitTime = 0.35f;
        private const float k_PunchExitDuration = 0.15f;

        // Ordem = prioridade das AnyState no setup (unarmed > reload >
        // fire > crouch > pistol > carry); o gate confere destino e
        // condições de cada uma e que não há AnyState a mais.
        private static readonly StateSpec[] k_HipStates =
        {
            new StateSpec { Name = "HipEmpty", MotionRequired = false,
                AnyStateRequired = true, AnyStateDuration = 0.25f },
            new StateSpec { Name = "HipReload", MotionRequired = true,
                AnyStateRequired = true, Optional = true,
                AnyStateDuration = 0.15f },
            new StateSpec { Name = "HipFire", MotionRequired = true,
                AnyStateRequired = true, AnyStateDuration = 0.12f },
            new StateSpec { Name = "HipCrouch", MotionRequired = true,
                AnyStateRequired = true, Optional = true,
                AnyStateDuration = 0.2f },
            new StateSpec { Name = "HipPistolCarry",
                MotionRequired = true, AnyStateRequired = true,
                Optional = true, AnyStateDuration = 0.25f },
            new StateSpec { Name = "HipCarry", MotionRequired = true,
                AnyStateRequired = true, BlendTree = true,
                AnyStateDuration = 0.25f },
        };

        private static readonly StateSpec[] k_PunchStates =
        {
            new StateSpec { Name = "PunchEmpty", MotionRequired = false,
                AnyStateRequired = false },
            new StateSpec { Name = "Punch", MotionRequired = true,
                AnyStateRequired = true, Speed = 2.5f,
                AnyStateDuration = 0.08f },
        };

        // Conjunto EXATO de condições da AnyState de cada estado
        // (parâmetro -> m_ConditionMode: 1 = If, 2 = IfNot; mesmos
        // valores do enum da API). Espelho das specs do
        // MixamoUpperBodyHipSetup: mutuamente exclusivas e exaustivas
        // p/ qualquer combinação dos bools, citando só bools de
        // estados opcionais PRESENTES (sem HipReload, HipReloading=
        // true não pode bloquear Fire/Carry). Condição a mais/a menos
        // no controller salvo é divergência do grafo gerenciado.
        private static List<KeyValuePair<string, int>>
            ExpectedConditions(string stateName,
                HashSet<string> presentOptional)
        {
            var conditions = new List<KeyValuePair<string, int>>();
            bool reload = presentOptional.Contains("HipReload");
            bool crouch = presentOptional.Contains("HipCrouch");
            bool pistol = presentOptional.Contains("HipPistolCarry");
            switch (stateName)
            {
                case "HipEmpty":
                    AddCondition(conditions, "HipUnarmed", true);
                    break;
                case "HipReload":
                    AddCondition(conditions, "HipUnarmed", false);
                    AddCondition(conditions, "HipReloading", true);
                    break;
                case "HipFire":
                    AddCondition(conditions, "HipUnarmed", false);
                    if (reload)
                        AddCondition(conditions, "HipReloading", false);
                    AddCondition(conditions, "HipFiring", true);
                    break;
                case "HipCrouch":
                    AddCondition(conditions, "HipUnarmed", false);
                    if (reload)
                        AddCondition(conditions, "HipReloading", false);
                    AddCondition(conditions, "HipFiring", false);
                    AddCondition(conditions, "HipCrouched", true);
                    break;
                case "HipPistolCarry":
                    AddCondition(conditions, "HipUnarmed", false);
                    if (reload)
                        AddCondition(conditions, "HipReloading", false);
                    AddCondition(conditions, "HipFiring", false);
                    if (crouch)
                        AddCondition(conditions, "HipCrouched", false);
                    AddCondition(conditions, "HipPistol", true);
                    break;
                case "HipCarry":
                    AddCondition(conditions, "HipUnarmed", false);
                    if (reload)
                        AddCondition(conditions, "HipReloading", false);
                    AddCondition(conditions, "HipFiring", false);
                    if (crouch)
                        AddCondition(conditions, "HipCrouched", false);
                    if (pistol)
                        AddCondition(conditions, "HipPistol", false);
                    break;
                case "Punch":
                    AddCondition(conditions, "Punch", true);
                    break;
            }
            return conditions;
        }

        private static void AddCondition(
            List<KeyValuePair<string, int>> conditions, string parameter,
            bool value)
        {
            conditions.Add(new KeyValuePair<string, int>(parameter,
                value ? 1 : 2));
        }

        private static string DescribeConditions(
            List<KeyValuePair<string, int>> conditions)
        {
            var parts = new List<string>();
            foreach (var condition in conditions)
                parts.Add(condition.Key +
                    (condition.Value == 1 ? "=true" : "=false"));
            return string.Join(", ", parts.ToArray());
        }

        // Thresholds aceitos do HipCarryBlend: Aiming Idle @0 sempre;
        // Strafe @3 e Rifle Run @6,8 só se o clipe entrou no setup.
        // Comparação na forma "!(dif <= tolerância)": com
        // "dif > tolerância", threshold NaN (API ou m_Threshold: NaN
        // no YAML) dava dif NaN, NaN > x é false e a sequência
        // [0, NaN, 6,8] casava com [0, 3, 6,8] nas DUAS leituras —
        // gate verde com blend quebrado. NaN/Infinity não casam.
        private static bool CarryThresholdsOk(List<float> thresholds)
        {
            float[][] allowed =
            {
                new[] { 0f },
                new[] { 0f, 3f },
                new[] { 0f, 6.8f },
                new[] { 0f, 3f, 6.8f },
            };
            foreach (float[] sequence in allowed)
            {
                if (sequence.Length != thresholds.Count) continue;
                bool match = true;
                for (int i = 0; i < sequence.Length; i++)
                    if (!(Math.Abs(sequence[i] - thresholds[i]) <=
                          0.001f))
                        match = false;
                if (match) return true;
            }
            return false;
        }

        // Parâmetro -> tipo exigido (código YAML entre parênteses no
        // comentário de YamlParameterTypeCode).
        private static readonly KeyValuePair<string,
            AnimatorControllerParameterType>[] k_RequiredParameters =
        {
            Param("HipFiring", AnimatorControllerParameterType.Bool),
            Param("HipUnarmed", AnimatorControllerParameterType.Bool),
            Param("HipReloading", AnimatorControllerParameterType.Bool),
            Param("HipPistol", AnimatorControllerParameterType.Bool),
            Param("HipCrouched", AnimatorControllerParameterType.Bool),
            Param("Punch", AnimatorControllerParameterType.Trigger),
            Param("Speed", AnimatorControllerParameterType.Float),
        };

        private static KeyValuePair<string, AnimatorControllerParameterType>
            Param(string name, AnimatorControllerParameterType type)
        {
            return new KeyValuePair<string,
                AnimatorControllerParameterType>(name, type);
        }

        // ------------------------------------------------------ estágios

        // -mixamoStage apply|hip|build|all (também aceita
        // -mixamoStage=hip). Ausente = "all". Presente sem valor, com
        // valor desconhecido ou repetido com valores diferentes =
        // erro de uso: quem digitou errado NÃO pode cair no build.
        private static bool TryParseStage(out string stage, out string error)
        {
            stage = null;
            error = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string value = null;
                if (args[i] == k_StageArg)
                {
                    if (i + 1 >= args.Length ||
                        args[i + 1].StartsWith("-", StringComparison.Ordinal))
                    {
                        error = k_StageArg + " sem valor (esperado " +
                            "apply|hip|build|all)";
                        return false;
                    }
                    value = args[++i];
                }
                else if (args[i].StartsWith(k_StageArg + "=",
                             StringComparison.Ordinal))
                {
                    value = args[i].Substring(k_StageArg.Length + 1);
                }
                else if (LooksLikeMixamoFlag(args[i]) &&
                         !args[i].StartsWith(k_AllowMissingHipArg,
                             StringComparison.Ordinal))
                {
                    // "-mixamoStag hip" (typo) NÃO pode cair no
                    // default all/build; idem "mixamoStage hip",
                    // "--mixamoStage apply" (traço a mais: caía no
                    // default all e buildava o pipeline inteiro
                    // quando o pedido era só apply) ou travessão
                    // Unicode no lugar do '-' (copy-paste). A flag
                    // de liberação exata e suas variantes com um
                    // '-' têm tratamento próprio (aviso); variante
                    // dela com traço a mais/sem traço cai aqui e é
                    // erro de uso, não liberação silenciosa.
                    error = "argumento desconhecido '" + args[i] +
                        "' (esperado " + k_StageArg + " ou " +
                        k_AllowMissingHipArg + ")";
                    return false;
                }
                else continue;

                value = value.Trim().ToLowerInvariant();
                if (value != "apply" && value != "hip" &&
                    value != "build" && value != "all")
                {
                    error = k_StageArg + " com valor desconhecido '" +
                        value + "' (esperado apply|hip|build|all)";
                    return false;
                }
                if (stage != null && stage != value)
                {
                    error = k_StageArg + " repetido com valores " +
                        "conflitantes ('" + stage + "' e '" + value + "')";
                    return false;
                }
                stage = value;
            }
            if (stage == null) stage = "all";
            return true;
        }

        // Qualquer grafia de flag do pipeline que não seja a exata
        // (já tratada por quem chama): traço ausente, duplicado ou
        // travessão Unicode, caixa trocada, nome truncado — é typo
        // de flag, não valor: valor legítimo de outro argumento
        // não começa com "mixamo" depois dos traços. Quem chama
        // trata como erro de uso p/ não cair no default all/build.
        private static bool LooksLikeMixamoFlag(string arg)
        {
            string stripped = arg.TrimStart('-', '\u2013', '\u2014',
                '\u2212');
            if (stripped.Length != arg.Length)
                return stripped.StartsWith("mixamo",
                    StringComparison.OrdinalIgnoreCase);
            // Sem traço nenhum só os nomes das flags contam:
            // valor legítimo (ex.: output "mixamo/origem") não é
            // typo de flag.
            return stripped.StartsWith("mixamoStage",
                       StringComparison.OrdinalIgnoreCase) ||
                   stripped.StartsWith(
                       "mixamoPipelineAllowMissingHip",
                       StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasArg(string name)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg == name) return true;
            return false;
        }

        // Variante parecida com a flag de liberação ("...=true",
        // "...Please") NÃO libera nada — avisa p/ não parecer que
        // liberou. Só a flag exata conta.
        private static void WarnUnrecognizedAllowFlagVariants()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg != k_AllowMissingHipArg &&
                    arg.StartsWith(k_AllowMissingHipArg,
                        StringComparison.Ordinal))
                    Debug.LogWarning("[MixamoPipeline] argumento '" + arg +
                        "' NÃO é reconhecido e não libera build nenhum; " +
                        "a flag exata é " + k_AllowMissingHipArg +
                        " (sem '=valor').");
        }

        // Exit só em batchmode: pelo menu do Editor, fechar o Editor
        // (perdendo trabalho não salvo) nunca é o comportamento certo.
        private static void ExitPipeline(int code)
        {
            // Log é diagnóstico: se ele lançar (disco/log quebrado),
            // o pedido de Exit ainda tem de acontecer — sem ele o
            // blocker cancelaria o -quit e o processo penduraria
            // segurando RAM, sem watchdog armado.
            try
            {
                Debug.LogError("[MixamoPipeline] EXIT " + code + " (" +
                    ExitMeaning(code) + ").");
            }
            catch { }
            RequestOwnExit(code);
            if (!Application.isBatchMode)
            {
                try
                {
                    Debug.LogError("[MixamoPipeline] Editor " +
                        "interativo não foi fechado.");
                }
                catch { }
            }
        }

        // Único caminho de saída do pipeline: libera o wantsToQuit
        // ANTES do Exit (é este quit, e só ele, que pode encerrar
        // o processo) e arma o watchdog anti-pendura. O prazo é
        // renovado a cada pedido (2ª rodada na mesma sessão não
        // herda prazo vencido); a assinatura no update é uma só.
        private static void RequestOwnExit(int code)
        {
            s_OwnExitRequested = true;
            // Pedido novo (ex.: catch do Run após um Exit cancelado)
            // tem direito a liberar o quit DELE uma vez.
            s_OwnQuitAttemptSeen = false;
            s_OwnExitCode = code;
            if (!Application.isBatchMode) return;
            s_OwnExitDeadline = EditorApplication.timeSinceStartup +
                k_ExitWatchdogSeconds;
            if (!s_ExitWatchdogArmed)
            {
                s_ExitWatchdogArmed = true;
                EditorApplication.update += ExitWatchdog;
            }
            // Timer armado ANTES do Exit: se o Exit lançar ou o
            // quit ficar preso sem bombear update, o prazo ainda
            // força a saída com este código. Pedido novo renova
            // prazo/token e descarta o timer anterior. Falha ao
            // armar o timer NÃO pode impedir o Exit em si; e se o
            // Exit lançar sem watchdog de thread armado, a saída
            // forçada é imediata — exceção propagada daqui com
            // s_OwnExitRequested já marcado deixaria o processo
            // aberto (sem -quit) ou saindo no código do Unity.
            bool timerArmed = false;
            try
            {
                int token = ++s_ExitWatchdogToken;
                if (s_ExitWatchdogTimer != null)
                    s_ExitWatchdogTimer.Dispose();
                s_ExitWatchdogTimer = new Timer(
                    _ => ExitWatchdogTimerFired(token, code), null,
                    (int)(k_ExitWatchdogSeconds * 1000.0),
                    Timeout.Infinite);
                timerArmed = true;
            }
            catch { }
            try
            {
                EditorApplication.Exit(code);
            }
            catch
            {
                if (!timerArmed)
                    Environment.Exit(code);
                // Com watchdog armado, o prazo força a saída com
                // este código; relançar só faria o Run pedir Exit
                // de novo e logar exceção inesperada enganosa.
            }
        }

        // Se o Editor não encerrou no prazo (Exit diferido e
        // cancelado por wantsToQuit de terceiros, ou quit preso),
        // força a saída com o MESMO código em vez de pendurar
        // segurando RAM até o timeout matar sem código. Só roda
        // em batchmode (armado em RequestOwnExit) e só depois do
        // prazo: quit limpo lento tem 120s p/ terminar. Não salva
        // nada — quem decide o desfecho já persistiu o que era
        // dele (import/setup/build) antes de pedir o Exit.
        private static void ExitWatchdog()
        {
            if (!s_OwnExitRequested ||
                EditorApplication.timeSinceStartup < s_OwnExitDeadline)
                return;
            try
            {
                Debug.LogError("[MixamoPipeline] Editor não " +
                    "encerrou " + k_ExitWatchdogSeconds + "s após o " +
                    "Exit(" + s_OwnExitCode + ") do pipeline (quit " +
                    "diferido/cancelado?): forçando " +
                    "Environment.Exit(" + s_OwnExitCode + ") p/ não " +
                    "pendurar segurando RAM.");
            }
            catch { }
            Environment.Exit(s_OwnExitCode);
        }

        // Mesmo watchdog, na thread do timer: cobre o quit preso
        // em que o Editor já não bombeia EditorApplication.update
        // (shutdown travado) — o callback do update nunca rodaria
        // e o processo penduraria até o timeout do launcher matar
        // sem código. Token/código capturados: pedido substituído
        // ou rodada nova (InstallQuitBlocker invalida) não sai.
        private static void ExitWatchdogTimerFired(int token, int code)
        {
            if (!s_OwnExitRequested || token != s_ExitWatchdogToken)
                return;
            try
            {
                Debug.LogError("[MixamoPipeline] Editor não encerrou " +
                    k_ExitWatchdogSeconds + "s após o Exit(" + code +
                    ") do pipeline (watchdog de thread; quit " +
                    "diferido/cancelado/preso?): forçando " +
                    "Environment.Exit(" + code + ") p/ não pendurar " +
                    "segurando RAM.");
            }
            catch
            {
                // Log é diagnóstico; a saída forçada é o que importa.
            }
            Environment.Exit(code);
        }

        // Sucesso comprovado em batchmode: Exit(0) explícito, sem
        // depender do -quit do launcher (sem ele o Editor ficaria
        // aberto segurando a RAM até o timeout matar). Após o
        // BuildLinux só com resultado capturado do log (ver cabeçalho).
        private static void ExitSuccess(string stage)
        {
            try
            {
                Debug.Log("[MixamoPipeline] EXIT " + k_ExitOk +
                    " (ok, stage=" + stage + ").");
            }
            catch { }
            RequestOwnExit(k_ExitOk);
        }

        // Apply e BuildLinux chamam EditorApplication.Exit por conta
        // própria em batchmode (ver cabeçalho): sem cancelar esse
        // quit, a etapa encerra o processo no código dela e o
        // orquestrador nunca decide o desfecho (all truncado no
        // Apply, pending>0 saindo 0, exit 4 inalcançável). O
        // handler é instalado uma vez pelo Run e NÃO é removido ao
        // fim da etapa: se o Exit interno for diferido, a tentativa
        // de quit pode chegar depois que a etapa retornou (durante
        // hip/gate/decisão final) e precisa continuar cancelada até
        // o Exit do próprio pipeline marcar s_OwnExitRequested.
        // Remover no finally da etapa, como antes, deixava essa
        // janela aberta. O log do cancelamento é a prova, na
        // rodada real, de que o Exit interno passou por
        // wantsToQuit. Fora de batchmode nada é registrado (nunca
        // bloquear o quit do Editor interativo).
        private static void InstallQuitBlocker()
        {
            if (!Application.isBatchMode) return;
            if (s_QuitBlocker != null)
                EditorApplication.wantsToQuit -= s_QuitBlocker;
            s_OwnExitRequested = false;
            s_OwnQuitAttemptSeen = false;
            // Rodada nova: watchdog da anterior não pode matar
            // esta no meio (token novo + timer descartado).
            s_ExitWatchdogToken++;
            if (s_ExitWatchdogTimer != null)
            {
                s_ExitWatchdogTimer.Dispose();
                s_ExitWatchdogTimer = null;
            }
            s_QuitBlockerStage = "pipeline";
            s_QuitBlocker = () =>
            {
                // Libera só o PRIMEIRO quit após o Exit próprio:
                // se ele foi cancelado por terceiros e outro quit
                // chega, é estranho (-quit/exit diferido de etapa)
                // e liberá-lo encerraria com o código dele (0),
                // mascarando o código do pipeline. Bloqueado, quem
                // encerra é o watchdog, com s_OwnExitCode.
                if (s_OwnExitRequested && !s_OwnQuitAttemptSeen)
                {
                    s_OwnQuitAttemptSeen = true;
                    return true;
                }
                Debug.LogWarning("[MixamoPipeline] quit cancelado " +
                    "via wantsToQuit (fase atual: " +
                    s_QuitBlockerStage + "): quem decide o exit " +
                    "code é o pipeline, pelo resultado capturado " +
                    "das etapas" +
                    (s_OwnExitRequested
                        ? "; Exit próprio já liberado uma vez e " +
                          "cancelado por terceiros — este quit " +
                          "estranho não mascara o código " +
                          s_OwnExitCode + ", o watchdog encerra"
                        : "") + ".");
                return false;
            };
            EditorApplication.wantsToQuit += s_QuitBlocker;
        }

        // Só marca a fase p/ o log do blocker; quem bloqueia é o
        // handler instalado pelo Run (ver InstallQuitBlocker).
        private static void RunStageBlockingQuit(string stageName,
            Action run)
        {
            s_QuitBlockerStage = stageName;
            run();
        }

        private static string ExitMeaning(int code)
        {
            switch (code)
            {
                case k_ExitOk: return "ok";
                case k_ExitBuildFailed:
                    return "falha de build (HudMobileBuild)";
                case k_ExitApplyFailed:
                    return "Apply incompleto/falhou";
                case k_ExitGateFailed: return "gate hip falhou";
                case k_ExitBuildThrew: return "exceção no BuildLinux";
                case k_ExitUsage: return "erro de uso";
                default: return "código desconhecido";
            }
        }

        // Captura de log de UMA etapa (Apply/Hip/Build são void e só
        // logam o resultado). Guarda só os números/flags parseados —
        // nunca a mensagem inteira (o RESUMO vem num Log multilinha
        // com os 17 FBX; reter isso é RAM à toa). Assinatura sempre
        // removida no finally de quem usa.
        private sealed class StageLogCapture
        {
            public bool ApplySummaryFound;
            public int ApplyFound, ApplyApplied, ApplySkipped;
            public int ApplyPending, ApplyErrors;
            public int ApplyMissing, ApplyTotal;
            // Erro da etapa hip fora do grafo do controller: registro
            // dos prefabs OU aborto precoce do setup (ver OnLog).
            public bool HipStageError;
            public bool BuildResultFound;
            public bool BuildSucceeded;
            public int BuildRestoreFailures;
            public int BuildErrors;
            // result=Succeeded NÃO basta: player incompleto E
            // totalErrors>0 rebaixam o sucesso dentro do
            // HudMobileBuild (exit 1 dele), mas a linha result=
            // continua Succeeded — sem estas flags (e o errors=
            // da própria linha) o pipeline, ao retomar o
            // controle, sairia 0 no escuro.
            public bool BuildPlayerIncomplete;
            public bool BuildSucceededWithErrors;
            // Exceção capturada pelo wrapper do BuildLinux (ele
            // chamaria Exit(1)): aqui vira exit 4, como documentado.
            public bool BuildThrew;

            public void OnLog(string condition, string stackTrace,
                LogType type)
            {
                if (condition == null) return;
                // RESUMO de dry-run NÃO conta: ele prova validação,
                // não import aplicado (Apply() roda apply:true, mas
                // um RESUMO "(dry-run...)" capturado aqui nunca pode
                // liberar hip/build).
                if (condition.Contains("[Mixamo] RESUMO ") &&
                    !condition.Contains("(dry-run"))
                {
                    Match m = Regex.Match(condition,
                        @"\[Mixamo\] RESUMO found=(\d+) applied=(\d+) " +
                        @"skipped=(\d+) pending=(\d+) errors=(\d+) " +
                        @"missing=(\d+) total=(\d+)");
                    // TryParse, nunca Parse: handler de log não pode
                    // lançar p/ dentro da etapa (número absurdo no
                    // RESUMO é etapa incompleta, exit 2 — não uma
                    // exceção nova no meio do Apply).
                    int found, applied, skipped, pending, errors;
                    int missing, total;
                    if (m.Success &&
                        int.TryParse(m.Groups[1].Value, out found) &&
                        int.TryParse(m.Groups[2].Value, out applied) &&
                        int.TryParse(m.Groups[3].Value, out skipped) &&
                        int.TryParse(m.Groups[4].Value, out pending) &&
                        int.TryParse(m.Groups[5].Value, out errors) &&
                        int.TryParse(m.Groups[6].Value, out missing) &&
                        int.TryParse(m.Groups[7].Value, out total))
                    {
                        ApplySummaryFound = true;
                        ApplyFound = found;
                        ApplyApplied = applied;
                        ApplySkipped = skipped;
                        ApplyPending = pending;
                        ApplyErrors = errors;
                        ApplyMissing = missing;
                        ApplyTotal = total;
                    }
                }
                // Erro de registro dos prefabs E aborto precoce do
                // setup. "registrar" (infinitivo, "falha ao registrar
                // <path>") e não "registr": "não registrado aqui"/
                // "não registrou" são sub-asset do CONTROLLER que o
                // setup substitui/repara na mesma rodada — com o gate
                // verde não podem abortar como se fosse prefab. Já
                // "prefabs NÃO registrados" (validação/pós-save) casa
                // por "prefab" de propósito: sem registro novo não há
                // prova de sincronização, abortar é o lado seguro
                // (flag de liberação cobre o build forçado). Os
                // abortos de preflight ("abortando sem alterar...",
                // "clipes obrigatórios ausentes", controller não
                // encontrado) retornam ANTES do registro dos prefabs:
                // sem capturá-los, um controller antigo íntegro em
                // disco passava no gate e a etapa saía 0/buildava
                // como se o setup tivesse rodado até o fim, com os
                // prefabs possivelmente dessincronizados.
                // Exceção logada DENTRO da etapa (setup capturou e
                // retornou, ou LogException sem o prefixo
                // [MixamoHip]): sem isto, um controller antigo
                // íntegro em disco passava no gate e a etapa saía
                // 0/buildava com os prefabs não registrados. A
                // captura é por etapa e HipStageError só é lido
                // após a etapa hip; nas outras, a flag é descartada
                // com o objeto de captura.
                if (type == LogType.Exception)
                    HipStageError = true;
                if (type == LogType.Error &&
                    condition.StartsWith("[MixamoHip]",
                        StringComparison.Ordinal) &&
                    (condition.Contains("prefab") ||
                     condition.Contains("NetworkAnimator") ||
                     condition.Contains("registrar") ||
                     condition.Contains("abortando sem alterar") ||
                     condition.Contains("clipes obrigatórios " +
                         "ausentes") ||
                     condition.Contains("controller não encontrado")))
                    HipStageError = true;
                if (type == LogType.Error &&
                    condition.Contains("[HudMobileBuild] " +
                        "BuildResult.Succeeded mas player incompleto"))
                    BuildPlayerIncomplete = true;
                if (type == LogType.Error &&
                    condition.Contains("[HudMobileBuild] " +
                        "BuildResult.Succeeded mas totalErrors="))
                    BuildSucceededWithErrors = true;
                if (type == LogType.Error &&
                    condition.Contains("[HudMobileBuild] exception " +
                        "fora do build"))
                    BuildThrew = true;
                if (condition.Contains("[HudMobileBuild] result="))
                {
                    // errors= é obrigatório p/ contar como
                    // resultado: sem ele não dá p/ distinguir
                    // Succeeded limpo de Succeeded rebaixado por
                    // totalErrors>0 (exit 1 do HudMobileBuild).
                    // Linha sem errors=/restoreFailures= (formato
                    // mudou) NÃO é resultado — o desfecho cai no
                    // ramo sem-resultado (exit 1), nunca 0.
                    Match m = Regex.Match(condition,
                        @"\[HudMobileBuild\] result=(\w+).*?" +
                        @"errors=(\d+).*?restoreFailures=(\d+)");
                    int errors, restoreFailures;
                    if (m.Success &&
                        int.TryParse(m.Groups[2].Value, out errors) &&
                        int.TryParse(m.Groups[3].Value,
                            out restoreFailures))
                    {
                        BuildResultFound = true;
                        BuildSucceeded = m.Groups[1].Value == "Succeeded";
                        BuildErrors = errors;
                        BuildRestoreFailures = restoreFailures;
                    }
                }
            }

            // Apply completo de verdade: RESUMO presente, nada
            // pendente/errado/faltando, found+missing == total e a
            // invariante do próprio Apply fecha
            // (applied+skipped+pending+errors == found) — RESUMO
            // inconsistente é etapa incompleta, não sucesso.
            public bool ApplyComplete
            {
                get
                {
                    return ApplySummaryFound && ApplyTotal > 0 &&
                        ApplyPending == 0 && ApplyErrors == 0 &&
                        ApplyMissing == 0 &&
                        ApplyFound + ApplyMissing == ApplyTotal &&
                        ApplyApplied + ApplySkipped + ApplyPending +
                            ApplyErrors == ApplyFound;
                }
            }

            public string ApplySummaryText()
            {
                return ApplySummaryFound
                    ? "found=" + ApplyFound + " applied=" +
                      ApplyApplied + " skipped=" + ApplySkipped +
                      " pending=" + ApplyPending +
                      " errors=" + ApplyErrors + " missing=" +
                      ApplyMissing + " total=" + ApplyTotal
                    : "RESUMO não capturado do log do Apply";
            }
        }

        // Invocado por -executeMethod (automação) ou pelo menu?
        // O menu nunca tem este argumento apontando p/ cá; um
        // Editor lançado p/ outro -executeMethod e depois usado
        // pelo menu também não casa (valor diferente).
        private static bool InvokedViaExecuteMethod()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                // Forma com espaço e forma "-executeMethod=...":
                // se o Unity aceitou a segunda p/ invocar, ela
                // também é automação — sem reconhecê-la, a
                // rodada sem -batchmode pareceria menu e
                // penduraria o Editor GUI sem exit code.
                string value = null;
                if (args[i] == "-executeMethod" &&
                    i + 1 < args.Length)
                    value = args[i + 1];
                else if (args[i].StartsWith("-executeMethod=",
                             StringComparison.Ordinal))
                    value = args[i].Substring(
                        "-executeMethod=".Length);
                if (value != null &&
                    (value ==
                         "Origem.HudMobile.Editor.MixamoPipeline.Run" ||
                     value.EndsWith(".MixamoPipeline.Run",
                         StringComparison.Ordinal) ||
                     value == "MixamoPipeline.Run"))
                    return true;
            }
            return false;
        }

        [MenuItem("Origem/Mixamo/4 - Pipeline completo (import+hip+build)")]
        public static void Run()
        {
            // Automação sem -batchmode: rodar as etapas num Editor
            // GUI e nunca sair (sem exit code, segurando RAM até
            // alguém fechar na mão) é pendura, não menu. Nada
            // rodou ainda, então sair já com erro de uso — via
            // Environment.Exit p/ não depender de prompt de
            // salvar/wantsToQuit de terceiros.
            if (!Application.isBatchMode && InvokedViaExecuteMethod())
            {
                Debug.LogError("[MixamoPipeline] ERRO DE USO: " +
                    "invocado por -executeMethod SEM -batchmode. " +
                    "Nada foi executado; relançar com -batchmode " +
                    "-nographics (ver cabeçalho) ou usar o menu " +
                    "Origem/Mixamo/4 no Editor interativo.");
                Environment.Exit(k_ExitUsage);
                return;
            }
            s_FailureExitCode = k_ExitBuildFailed;
            try
            {
                // Dentro do try: se instalar o blocker lançar, a
                // exceção não escapa sem Exit próprio (sem -quit,
                // processo pendurado segurando RAM).
                InstallQuitBlocker();
                RunInner();
            }
            catch (Exception e)
            {
                // Exceção fora dos tratamentos por etapa (parse,
                // logs, liberação de memória...): sem isto ela
                // escaparia com o blocker ativo — o Unity tentaria
                // sair 1, o wantsToQuit cancelaria e o processo
                // penduraria segurando RAM até o timeout.
                Debug.LogError("[MixamoPipeline] exceção inesperada " +
                    "fora das etapas tratadas (fase " +
                    s_QuitBlockerStage + "): " + e);
                ExitPipeline(s_FailureExitCode);
            }
            finally
            {
                // Todo desfecho em batchmode pede Exit próprio; se
                // o RunInner retornou sem pedir (caminho novo/bug),
                // sair com o código da fase em vez de depender do
                // -quit — que o blocker cancelaria, pendurando o
                // processo — ou de sair 0 no escuro.
                if (Application.isBatchMode && !s_OwnExitRequested)
                {
                    Debug.LogError("[MixamoPipeline] Run terminou " +
                        "sem Exit próprio em batchmode (fase " +
                        s_QuitBlockerStage + ").");
                    ExitPipeline(s_FailureExitCode);
                }
            }
        }

        private static void RunInner()
        {
            // Exceção no parse é erro de uso (5), não falha de
            // build (1): nada rodou ainda.
            s_FailureExitCode = k_ExitUsage;
            string stage, stageError;
            if (!TryParseStage(out stage, out stageError))
            {
                Debug.LogError("[MixamoPipeline] ERRO DE USO: " +
                    stageError + ". Nada foi executado (nem build).");
                ExitPipeline(k_ExitUsage);
                return;
            }
            WarnUnrecognizedAllowFlagVariants();
            bool willBuild = stage == "build" || stage == "all";
            // Código da primeira fase que vai rodar, p/ exceção
            // fora dos tratamentos por etapa não sair com o 5 do
            // parse nem com código de fase já concluída.
            s_FailureExitCode = stage == "apply" || stage == "all"
                ? k_ExitApplyFailed : k_ExitGateFailed;
            // Sem -quit não é problema: todo desfecho de build em
            // batchmode chama Exit explícito (0/1/4) — o processo não
            // fica aberto segurando RAM esperando o timeout.
            if (willBuild && !Application.isBatchMode)
                Debug.LogWarning("[MixamoPipeline] Editor interativo: " +
                    "apply/hip/gate rodam, mas o HudMobileBuild recusa " +
                    "build fora de batchmode — NENHUM player será " +
                    "gerado nesta rodada.");
            if (!willBuild && HasArg(k_AllowMissingHipArg))
                Debug.LogWarning("[MixamoPipeline] " +
                    k_AllowMissingHipArg + " presente, mas stage=" +
                    stage + " não builda: a flag é ignorada aqui.");
            Debug.Log("[MixamoPipeline] início stage=" + stage +
                " (apply=" + (stage == "apply" || stage == "all") +
                ", hip=" + (stage == "hip" || stage == "all") +
                ", build=" + willBuild + ")" +
                (willBuild && HasArg(k_AllowMissingHipArg)
                    ? " [" + k_AllowMissingHipArg + " presente: gate " +
                      "falhando NÃO bloqueia o build]"
                    : ""));

            // 1/3 — import settings, em lote limitado pelo próprio
            // Apply (RAM). SEM Refresh/SaveAssets global depois: o
            // Refresh importaria tudo que estiver pendente no projeto
            // (pico fora do lote) e cada FBX já persiste via
            // SaveAndReimport. O RESUMO capturado decide: lote parcial
            // (pending > 0) NÃO segue p/ hip/build nem sai 0 — repetir
            // o stage=apply até pending=0.
            if (stage == "apply" || stage == "all")
            {
                s_FailureExitCode = k_ExitApplyFailed;
                var capture = new StageLogCapture();
                Application.logMessageReceived += capture.OnLog;
                try
                {
                    Debug.Log("[MixamoPipeline] etapa 1/3 " +
                        "MixamoImportSetup.Apply()");
                    // Exit interno do Apply cancelado: o RESUMO
                    // capturado decide (pending>0 = exit 2, não 0).
                    RunStageBlockingQuit("apply",
                        MixamoImportSetup.Apply);
                }
                catch (Exception e)
                {
                    Debug.LogError("[MixamoPipeline] FALHA etapa 1 " +
                        "(Apply): " + e);
                    ExitPipeline(k_ExitApplyFailed);
                    return;
                }
                finally
                {
                    Application.logMessageReceived -= capture.OnLog;
                }
                if (!capture.ApplyComplete)
                {
                    Debug.LogError("[MixamoPipeline] Apply incompleto (" +
                        capture.ApplySummaryText() + "): import settings " +
                        "não estão todos aplicados — abortando sem " +
                        "hip/build. Repetir stage=apply (lote por " +
                        "rodada) até pending=0/errors=0/missing=0.");
                    ExitPipeline(k_ExitApplyFailed);
                    return;
                }
                Debug.Log("[MixamoPipeline] Apply completo (" +
                    capture.ApplySummaryText() + ").");
            }
            if (stage == "apply")
            {
                // Sem FreeMemory: o processo vai sair; descarregar
                // assets aqui só gastaria tempo/RAM à toa.
                Debug.Log("[MixamoPipeline] fim stage=apply (sem gate " +
                    "hip e sem build, como pedido).");
                ExitSuccess(stage);
                return;
            }
            // Fase hip/gate a partir daqui — inclusive o FreeMemory
            // de transição: exceção nele não pode sair com o código
            // do Apply (2) depois de o Apply já ter completado.
            s_FailureExitCode = k_ExitGateFailed;
            s_QuitBlockerStage = "hip/gate";
            // Só libera entre etapas de verdade (apply -> hip, no
            // all): nos stages puros não houve import p/ descarregar,
            // e o gate recarregaria o controller à toa.
            if (stage == "all") FreeMemory();

            // 2/3 — camadas UpperBodyHip/PunchUpperBody no controller.
            // Sem SaveAssets global: o setup salva controller/prefabs
            // quando valida, e o gate não salva (ver cabeçalho).
            bool hipStageError = false;
            if (stage == "hip" || stage == "all")
            {
                var capture = new StageLogCapture();
                Application.logMessageReceived += capture.OnLog;
                try
                {
                    Debug.Log("[MixamoPipeline] etapa 2/3 " +
                        "MixamoUpperBodyHipSetup.Run()");
                    MixamoUpperBodyHipSetup.Run();
                }
                catch (Exception e)
                {
                    Debug.LogError("[MixamoPipeline] FALHA etapa 2 " +
                        "(Hip): " + e);
                    ExitPipeline(k_ExitGateFailed);
                    return;
                }
                finally
                {
                    Application.logMessageReceived -= capture.OnLog;
                }
                hipStageError = capture.HipStageError;
            }

            // Gate de verdade (API + YAML salvo). Roda também no
            // stage=build (sem etapa hip): o controller em disco precisa
            // estar íntegro antes de gastar o pico do build. A flag de
            // liberação só vale quando haverá build; no stage=hip o
            // gate precisa provar a integração, sem atalho.
            if (!GateHip(stage, "gate pós-hip/pré-build", willBuild))
            {
                ExitPipeline(k_ExitGateFailed);
                return;
            }
            // Controller íntegro não basta: sem o registro nos prefabs
            // (NetworkAnimator) os parâmetros Hip* não sincronizam p/
            // as cópias remotas, e aborto precoce do setup nem chega
            // ao registro. A flag de liberação cobre também isto
            // (build forçado p/ screenshot), com aviso.
            if (hipStageError)
            {
                if (willBuild && HasArg(k_AllowMissingHipArg))
                    Debug.LogWarning("[MixamoPipeline] erro na etapa " +
                        "hip fora do controller (registro dos prefabs " +
                        "ou aborto do setup, ver [MixamoHip] acima); " +
                        "seguindo p/ o build só pela flag " +
                        k_AllowMissingHipArg + ".");
                else
                {
                    Debug.LogError("[MixamoPipeline] etapa hip falhou " +
                        "fora do controller (registro dos prefabs no " +
                        "NetworkAnimator ou aborto precoce do setup, " +
                        "ver [MixamoHip] acima) — abortando sem " +
                        "build, mesmo com o gate do controller ok.");
                    ExitPipeline(k_ExitGateFailed);
                    return;
                }
            }
            if (stage == "hip")
            {
                Debug.Log("[MixamoPipeline] fim stage=hip (gate ok, " +
                    "sem build, como pedido).");
                ExitSuccess(stage);
                return;
            }
            // Build: uma liberação só, a forte (FreeMemoryBeforeBuild
            // abaixo) — um FreeMemory extra aqui era unload+GC
            // duplicado antes do pico, sem ganho de RAM.

            // 3/3 — player Linux. FreeMemoryBeforeBuild faz unload;
            // por isso o gate roda DE NOVO depois dele, colado no
            // BuildLinux: o que foi validado é o que será buildado.
            s_FailureExitCode = k_ExitBuildFailed;
            FreeMemoryBeforeBuild();
            // Revalidação é gate: exceção fora do try interno do
            // GateHip (log/HasArg) sai 3, não 1 de build.
            s_FailureExitCode = k_ExitGateFailed;
            if (!GateHip(stage, "revalidação imediatamente antes do build",
                    willBuild))
            {
                ExitPipeline(k_ExitGateFailed);
                return;
            }
            s_FailureExitCode = k_ExitBuildFailed;
            var buildCapture = new StageLogCapture();
            Application.logMessageReceived += buildCapture.OnLog;
            try
            {
                Debug.Log("[MixamoPipeline] etapa 3/3 " +
                    "HudMobileBuild.BuildLinux()");
                // Exit interno do BuildLinux cancelado: o resultado
                // capturado decide 0/1/4 abaixo.
                RunStageBlockingQuit("build",
                    HudMobileBuild.BuildLinux);
            }
            catch (Exception e)
            {
                Debug.LogError("[MixamoPipeline] FALHA etapa 3 " +
                    "(BuildLinux): " + e);
                ExitPipeline(k_ExitBuildThrew);
                return;
            }
            finally
            {
                Application.logMessageReceived -= buildCapture.OnLog;
            }

            // Resultado comprovado pelo log do build: Exit explícito
            // em batchmode mesmo sem -quit, sem mascarar falha.
            // result=Succeeded com player incompleto ou
            // totalErrors>0 é falha (o HudMobileBuild rebaixa o
            // sucesso sem mudar a linha result=) e exceção do
            // wrapper é exit 4, não 1. Sem resultado capturado,
            // nada de Exit(0) no escuro (ver ramo final).
            if (buildCapture.BuildThrew)
            {
                Debug.LogError("[MixamoPipeline] exceção no " +
                    "BuildLinux (capturada do log do wrapper dele, " +
                    "ver [HudMobileBuild] acima).");
                ExitPipeline(k_ExitBuildThrew);
            }
            else if (buildCapture.BuildResultFound &&
                buildCapture.BuildSucceeded &&
                !buildCapture.BuildPlayerIncomplete &&
                !buildCapture.BuildSucceededWithErrors &&
                buildCapture.BuildErrors == 0 &&
                buildCapture.BuildRestoreFailures == 0)
            {
                Debug.Log("[MixamoPipeline] fim — pipeline completo, " +
                    "build Succeeded (player completo, errors=0, " +
                    "restoreFailures=0).");
                ExitSuccess(stage);
            }
            else if (buildCapture.BuildResultFound)
            {
                Debug.LogError("[MixamoPipeline] build falhou " +
                    "(result capturado do HudMobileBuild, " +
                    "playerIncompleto=" +
                    buildCapture.BuildPlayerIncomplete +
                    ", succeededComErros=" +
                    buildCapture.BuildSucceededWithErrors +
                    ", errors=" + buildCapture.BuildErrors +
                    ", restoreFailures=" +
                    buildCapture.BuildRestoreFailures + ").");
                ExitPipeline(k_ExitBuildFailed);
            }
            else if (Application.isBatchMode)
            {
                // Sem "result=" e sem exceção capturada: desfecho
                // desconhecido em batchmode — falha com log claro,
                // nunca sucesso no escuro nem depender do -quit
                // segurando RAM.
                Debug.LogError("[MixamoPipeline] build sem resultado " +
                    "capturado do log em batchmode (ver " +
                    "[HudMobileBuild] acima).");
                ExitPipeline(k_ExitBuildFailed);
            }
            else
                Debug.LogError("[MixamoPipeline] fim SEM player: o " +
                    "HudMobileBuild recusou o build interativo (só " +
                    "batchmode). Editor continua aberto.");
        }

        // Gate com log claro em PT: lista TODOS os problemas, um por
        // linha. true = pode seguir. allowBypass=false (stage=hip)
        // ignora a flag de liberação de propósito.
        private static bool GateHip(string stage, string momento,
            bool allowBypass)
        {
            List<string> problems;
            try
            {
                // Sem salvar antes: persistir o controller em memória
                // poderia gravar um grafo quebrado por cima do bom em
                // disco. API e YAML valem como estão; divergência
                // entre os dois é problema do gate, não algo a
                // esconder com um save.
                problems = ValidateHipIntegration();
            }
            catch (Exception e)
            {
                Debug.LogError("[MixamoPipeline] exceção inesperada no " +
                    momento + " (tratada como gate FALHOU): " + e);
                problems = new List<string>
                    { "exceção na validação: " + e.Message };
            }

            if (problems.Count == 0)
            {
                Debug.Log("[MixamoPipeline] " + momento + ": OK — " +
                    k_BaseLayerName + "/" + k_UpperBodyLayerName + "/" +
                    k_HipLayerName + "/" + k_PunchLayerName +
                    " nos índices 0/1/2/3, SMs distintas não-nulas, " +
                    "grafo " +
                    "exato de estados/motions/AnyState (condições " +
                    "completas) e parâmetros conferidos via API + " +
                    "YAML salvo.");
                return true;
            }

            Debug.LogError("[MixamoPipeline] " + momento + ": FALHOU com " +
                problems.Count + " problema(s) na integração hip:");
            for (int i = 0; i < problems.Count; i++)
                Debug.LogError("[MixamoPipeline]   " + (i + 1) + "/" +
                    problems.Count + " " + problems[i]);

            if (allowBypass && HasArg(k_AllowMissingHipArg))
            {
                Debug.LogWarning("[MixamoPipeline] seguindo para o build " +
                    "MESMO com a integração hip quebrada, só porque a " +
                    "flag explícita " + k_AllowMissingHipArg + " foi " +
                    "passada. O player gerado NÃO prova a integração.");
                return true;
            }
            if (HasArg(k_AllowMissingHipArg))
                Debug.LogWarning("[MixamoPipeline] " +
                    k_AllowMissingHipArg + " foi passada, mas no stage=" +
                    stage + " ela é IGNORADA: ela só libera build, e " +
                    "aqui o objetivo é provar a integração.");
            Debug.LogError("[MixamoPipeline] abortando ANTES do build " +
                "para não gastar RAM gerando player sem a integração " +
                "(ver [MixamoHip] acima: clipes ausentes, controller " +
                "inesperado ou state machine não persistida). Para " +
                "forçar o build assim mesmo, passe a flag exata " +
                k_AllowMissingHipArg + ".");
            return false;
        }

        // -------------------------------------------------- validação hip
        //
        // Duas leituras independentes do mesmo controller:
        //  1. API do Editor (objeto em memória, sem salvar antes);
        //  2. YAML salvo em disco, seguindo os fileIDs camada ->
        //     AnimatorStateMachine -> estados/transições. É a leitura
        //     que pega SM criada em memória mas não registrada como
        //     sub-asset (salva como m_StateMachine: {fileID: 0} e some
        //     no próximo import/build).
        // Acumula TODOS os problemas (não para no primeiro) p/ o log
        // mostrar o estrago inteiro de uma vez. Lista vazia = íntegro.
        private static List<string> ValidateHipIntegration()
        {
            var problems = new List<string>();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                k_ControllerPath);
            if (controller == null)
            {
                problems.Add("API: controller não encontrado/carregável: " +
                    k_ControllerPath);
                // Mesmo assim lê o YAML: o log mostra o estado do disco.
                ValidateControllerYaml(problems);
                return problems;
            }

            ValidateParametersApi(controller, problems);
            ValidateLayerStackApi(controller, problems);
            ValidateLayerApi(controller, problems, k_HipLayerName,
                "HipEmpty", k_HipStates, null, null);
            ValidateLayerApi(controller, problems, k_PunchLayerName,
                "PunchEmpty", k_PunchStates, "Punch", "PunchEmpty");
            ValidateControllerYaml(problems);
            return problems;
        }

        // ---------------------------------------------------------- API

        private static void ValidateParametersApi(
            AnimatorController controller, List<string> problems)
        {
            var byName = new Dictionary<string, AnimatorControllerParameter>();
            foreach (var parameter in controller.parameters ??
                     new AnimatorControllerParameter[0])
            {
                if (parameter == null || parameter.name == null) continue;
                if (byName.ContainsKey(parameter.name))
                    problems.Add("API: parâmetro '" + parameter.name +
                        "' duplicado no controller");
                else
                    byName[parameter.name] = parameter;
            }
            foreach (var required in k_RequiredParameters)
            {
                AnimatorControllerParameter found;
                if (!byName.TryGetValue(required.Key, out found))
                    problems.Add("API: parâmetro '" + required.Key +
                        "' (" + required.Value + ") ausente — transições " +
                        "que dependem dele nunca disparam");
                else if (found.type != required.Value)
                    problems.Add("API: parâmetro '" + required.Key +
                        "' é " + found.type + ", esperado " +
                        required.Value);
                else if (found.defaultBool ||
                         found.defaultFloat != 0f ||
                         found.defaultInt != 0)
                    // Default que o setup zera (spawn/late-join não
                    // nasce em HipFire/HipReload): tipo certo com
                    // default ligado passava no stage=build.
                    problems.Add("API: parâmetro '" + required.Key +
                        "' com default não-zero (bool=" +
                        found.defaultBool + ", float=" +
                        found.defaultFloat + ", int=" +
                        found.defaultInt + "), esperado zerado");
            }
        }

        // Índices exatos 0/1/2/3 + máscara compartilhada + SMs
        // distintas: Punch por cima do Hip, Hip por cima da UpperBody
        // e UpperBody por cima da Base, sem camada intrusa entre elas
        // (Override: a de cima esconde a de baixo), mesma máscara nas
        // três de cima e nenhuma SM compartilhada/nula nas quatro
        // (é a pilha que o setup valida/grava; Base com SM nula é
        // locomoção morta com gate verde se não conferir aqui).
        private static void ValidateLayerStackApi(
            AnimatorController controller, List<string> problems)
        {
            AnimatorControllerLayer[] layers = controller.layers ??
                new AnimatorControllerLayer[0];
            // Pilha EXATA de 4: conferir só os índices 0..3 deixava
            // uma 5ª camada (índice >= 4, por cima do Punch) passar
            // nas duas leituras — em Override ela esconde hip/soco
            // com o grafo gerenciado perfeito embaixo.
            if (layers.Length != 4)
            {
                var extras = new List<string>();
                for (int i = 4; i < layers.Length; i++)
                    extras.Add(i + ":'" + layers[i].name + "'");
                problems.Add("API: controller com " + layers.Length +
                    " camada(s), esperado exatamente 4 (Base Layer/" +
                    k_UpperBodyLayerName + "/" + k_HipLayerName + "/" +
                    k_PunchLayerName + ")" +
                    (extras.Count > 0
                        ? " — camada(s) extra(s) por cima do Punch: " +
                          string.Join(", ", extras.ToArray())
                        : ""));
            }
            int baseLayer = -1, upper = -1, hip = -1, punch = -1;
            int baseCount = 0, upperCount = 0;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].name == k_BaseLayerName)
                {
                    if (baseLayer < 0) baseLayer = i;
                    baseCount++;
                }
                else if (layers[i].name == k_UpperBodyLayerName)
                {
                    if (upper < 0) upper = i;
                    upperCount++;
                }
                else if (layers[i].name == k_HipLayerName && hip < 0)
                    hip = i;
                else if (layers[i].name == k_PunchLayerName && punch < 0)
                    punch = i;
            }
            if (baseLayer < 0)
                problems.Add("API: camada " + k_BaseLayerName +
                    " ausente (esperada única no índice 0)");
            else
            {
                if (baseCount > 1)
                    problems.Add("API: camada " + k_BaseLayerName +
                        " duplicada (" + baseCount + "x)");
                if (baseLayer != 0)
                    problems.Add("API: camada " + k_BaseLayerName +
                        " no índice " + baseLayer + ", esperado 0");
                // Sincronizada, a SM própria é ignorada no runtime
                // (valem as motions da camada-fonte): SM não-nula
                // mas sincronizada é máquina morta do mesmo jeito.
                if (layers[baseLayer].syncedLayerIndex != -1)
                    problems.Add("API: camada " + k_BaseLayerName +
                        " sincronizada com a camada " +
                        layers[baseLayer].syncedLayerIndex +
                        " (syncedLayerIndex != -1): a state machine " +
                        "dela é ignorada no runtime");
                if (layers[baseLayer].stateMachine == null)
                    problems.Add("API: camada " + k_BaseLayerName +
                        " com stateMachine NULA (não serializada no " +
                        "asset?) — locomoção sem máquina, player " +
                        "quebrado mesmo com hip/punch íntegros");
                else
                    ValidateSmDefaultApi(k_BaseLayerName,
                        layers[baseLayer].stateMachine, problems);
            }
            if (upper < 0)
            {
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " ausente (referência de máscara/ordem do hip)");
                return;
            }
            if (upperCount > 1)
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " duplicada (" + upperCount + "x) — referência de " +
                    "máscara/ordem do hip ambígua");
            if (layers[upper].syncedLayerIndex != -1)
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " sincronizada com a camada " +
                    layers[upper].syncedLayerIndex +
                    " (syncedLayerIndex != -1): a state machine " +
                    "dela é ignorada no runtime");
            if (layers[upper].stateMachine == null)
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " com stateMachine NULA (não serializada no " +
                    "asset?) — upper body sem máquina, player quebrado " +
                    "mesmo com hip/punch íntegros");
            else
                ValidateSmDefaultApi(k_UpperBodyLayerName,
                    layers[upper].stateMachine, problems);
            if (upper != 1)
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " no índice " + upper + ", esperado 1 (setup " +
                    "aborta sem ela aí; camada intrusa muda o blend)");
            if (hip >= 0 && hip != 2)
                problems.Add("API: camada " + k_HipLayerName +
                    " no índice " + hip + ", esperado 2 (logo acima " +
                    "da UpperBody; fora daí outra camada pode " +
                    "esconder o hip)");
            if (punch >= 0 && punch != 3)
                problems.Add("API: camada " + k_PunchLayerName +
                    " no índice " + punch + ", esperado 3 (logo acima " +
                    "do Hip; fora daí o hip/outra camada esconde o " +
                    "soco)");
            // SM compartilhada: duas camadas animando a mesma máquina
            // (default/AnyState de uma vazam p/ a outra).
            AnimatorStateMachine baseSm = baseLayer >= 0
                ? layers[baseLayer].stateMachine : null;
            AnimatorStateMachine upperSm = layers[upper].stateMachine;
            AnimatorStateMachine hipSm = hip >= 0
                ? layers[hip].stateMachine : null;
            AnimatorStateMachine punchSm = punch >= 0
                ? layers[punch].stateMachine : null;
            if (baseSm != null && baseSm == upperSm)
                problems.Add("API: " + k_BaseLayerName + " compartilha " +
                    "a state machine da " + k_UpperBodyLayerName);
            if (baseSm != null && hipSm != null && baseSm == hipSm)
                problems.Add("API: " + k_BaseLayerName + " compartilha " +
                    "a state machine da " + k_HipLayerName);
            if (baseSm != null && punchSm != null && baseSm == punchSm)
                problems.Add("API: " + k_BaseLayerName + " compartilha " +
                    "a state machine da " + k_PunchLayerName);
            if (hipSm != null && hipSm == upperSm)
                problems.Add("API: " + k_HipLayerName + " compartilha a " +
                    "state machine da " + k_UpperBodyLayerName);
            if (punchSm != null && punchSm == upperSm)
                problems.Add("API: " + k_PunchLayerName +
                    " compartilha a state machine da " +
                    k_UpperBodyLayerName);
            if (hipSm != null && punchSm != null && hipSm == punchSm)
                problems.Add("API: " + k_HipLayerName + " e " +
                    k_PunchLayerName + " compartilham a mesma state " +
                    "machine");
            AvatarMask mask = layers[upper].avatarMask;
            if (mask == null)
                problems.Add("API: camada " + k_UpperBodyLayerName +
                    " sem avatar mask (referência do hip/punch)");
            else
            {
                // Máscara presente mas sem parte ativa: Hip/Punch
                // herdam a mesma e não animam osso nenhum — pose
                // morta com grafo perfeito. O setup barra no
                // preflight, mas o stage=build não roda o setup;
                // sem esta checagem o gate aprovava e buildava.
                if (!MaskHasAnyActivePart(mask))
                    problems.Add("API: avatar mask da camada " +
                        k_UpperBodyLayerName + " sem nenhuma parte " +
                        "ativa (humanoid nem transform) — hip/punch " +
                        "herdariam uma camada que não anima osso " +
                        "nenhum");

                if (hip >= 0 && layers[hip].avatarMask != null &&
                    layers[hip].avatarMask != mask)
                    problems.Add("API: máscara da " + k_HipLayerName +
                        " difere da máscara da " + k_UpperBodyLayerName);
                if (punch >= 0 && layers[punch].avatarMask != null &&
                    layers[punch].avatarMask != mask)
                    problems.Add("API: máscara da " + k_PunchLayerName +
                        " difere da máscara da " + k_UpperBodyLayerName);
            }
        }

        // Espelho do MaskHasAnyActivePart do setup: alguma parte
        // humanoid ou transform ativa na máscara.
        private static bool MaskHasAnyActivePart(AvatarMask mask)
        {
            for (int i = 0;
                 i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                if (mask.GetHumanoidBodyPartActive(
                        (AvatarMaskBodyPart)i))
                    return true;
            for (int i = 0; i < mask.transformCount; i++)
                if (mask.GetTransformActive(i)) return true;
            return false;
        }

        // SM não-nula mas vazia/sem default é tão quebrada quanto
        // SM nula: a camada nasce sem estado nenhum. Base/UpperBody
        // não são gerenciadas (grafo delas é do template), mas o
        // default precisa existir e morar dentro da própria SM
        // (sub-SM inclusa, como no CollectApiStates).
        private static void ValidateSmDefaultApi(string layerName,
            AnimatorStateMachine sm, List<string> problems)
        {
            if (sm.defaultState == null)
            {
                problems.Add("API: camada " + layerName +
                    " com stateMachine sem estado default (SM vazia " +
                    "ou default não serializado) — camada sem pose " +
                    "inicial, player quebrado mesmo com SM não-nula");
                return;
            }
            var statesByName =
                new Dictionary<string, List<AnimatorState>>();
            CollectApiStates(sm, statesByName,
                new List<AnimatorStateTransition>(),
                new HashSet<AnimatorStateMachine>());
            if (!ContainsState(statesByName, sm.defaultState))
                problems.Add("API: estado default '" +
                    sm.defaultState.name + "' da camada " + layerName +
                    " não está dentro da state machine dela");
        }

        // Primeira camada com o nome é a que o runtime usa
        // (Animator.GetLayerIndex), então é ela que precisa estar
        // íntegra — duplicata é ambiguidade e falha no gate.
        private static void ValidateLayerApi(AnimatorController controller,
            List<string> problems, string layerName, string defaultStateName,
            StateSpec[] specs, string exitFromState, string exitToState)
        {
            AnimatorControllerLayer layer = null;
            int layerCount = 0;
            foreach (var candidate in controller.layers ??
                     new AnimatorControllerLayer[0])
                if (candidate.name == layerName)
                {
                    if (layer == null) layer = candidate;
                    layerCount++;
                }
            if (layer == null)
            {
                problems.Add("API: camada " + layerName + " ausente");
                return;
            }
            if (layerCount > 1)
                problems.Add("API: camada " + layerName + " duplicada (" +
                    layerCount + "x) — o runtime usa a primeira; remova " +
                    "a(s) duplicata(s)");
            if (layer.syncedLayerIndex != -1)
                problems.Add("API: camada " + layerName +
                    " está sincronizada com a camada " +
                    layer.syncedLayerIndex + " (syncedLayerIndex != -1): " +
                    "a state machine própria dela é ignorada no runtime");
            if (layer.blendingMode != AnimatorLayerBlendingMode.Override)
                problems.Add("API: camada " + layerName + " está em modo " +
                    layer.blendingMode + ", esperado Override");
            if (layer.avatarMask == null)
                problems.Add("API: camada " + layerName + " sem avatar " +
                    "mask — Override de corpo inteiro brigaria com a " +
                    "locomoção das pernas");
            if (layer.defaultWeight != 0f)
                problems.Add("API: camada " + layerName +
                    " com defaultWeight " + layer.defaultWeight +
                    ", esperado 0 (nasce desligada no spawn/late-join; " +
                    "quem modula o peso é o runtime)");
            if (layer.iKPass)
                problems.Add("API: camada " + layerName +
                    " com iKPass ligado (setup grava desligado; IK " +
                    "nesta camada brigaria com o IK das pernas)");
            if (layer.syncedLayerAffectsTiming)
                problems.Add("API: camada " + layerName +
                    " com syncedLayerAffectsTiming ligado (setup " +
                    "grava desligado; resíduo de sincronização " +
                    "mexeria no timing da camada)");
            if (layer.stateMachine == null)
            {
                problems.Add("API: camada " + layerName +
                    " com stateMachine NULA (não serializada no asset?)");
                return;
            }

            // Grafo exato do setup: sem sub-SM, sem entry transition
            // (desviaria do default), sem behaviour na SM.
            if (layer.stateMachine.stateMachines != null &&
                layer.stateMachine.stateMachines.Length > 0)
                problems.Add("API: camada " + layerName + " com " +
                    layer.stateMachine.stateMachines.Length +
                    " sub-state-machine(s) — setup poda; estado " +
                    "escondido nela foge do grafo gerenciado");
            if (layer.stateMachine.entryTransitions != null &&
                layer.stateMachine.entryTransitions.Length > 0)
                problems.Add("API: camada " + layerName + " com " +
                    layer.stateMachine.entryTransitions.Length +
                    " entry transition(s) — setup limpa; desviaria " +
                    "do estado default");
            if (layer.stateMachine.behaviours != null &&
                layer.stateMachine.behaviours.Length > 0)
                problems.Add("API: camada " + layerName + " com " +
                    layer.stateMachine.behaviours.Length +
                    " behaviour(s) na state machine — setup não grava");

            var statesByName = new Dictionary<string, List<AnimatorState>>();
            var anyStateTransitions = new List<AnimatorStateTransition>();
            CollectApiStates(layer.stateMachine, statesByName,
                anyStateTransitions, new HashSet<AnimatorStateMachine>());

            var allowedNames = new HashSet<string>();
            var presentOptional = new HashSet<string>();
            int expectedAnyState = 0;
            foreach (StateSpec spec in specs)
            {
                allowedNames.Add(spec.Name);
                if (spec.Optional && statesByName.ContainsKey(spec.Name))
                    presentOptional.Add(spec.Name);
                if (spec.AnyStateRequired &&
                    (!spec.Optional ||
                     statesByName.ContainsKey(spec.Name)))
                    expectedAnyState++;
            }
            foreach (string stateName in statesByName.Keys)
                if (!allowedNames.Contains(stateName))
                    problems.Add("API: estado desconhecido '" + stateName +
                        "' na camada gerenciada " + layerName +
                        " — setup poda; pode roubar pose/AnyState");
            if (anyStateTransitions.Count != expectedAnyState)
                problems.Add("API: camada " + layerName + " com " +
                    anyStateTransitions.Count + " transição(ões) " +
                    "AnyState, esperado " + expectedAnyState +
                    " (uma por estado presente; extra/faltante muda " +
                    "a prioridade da máquina)");

            AnimatorState defaultState = layer.stateMachine.defaultState;
            if (defaultState == null)
                problems.Add("API: camada " + layerName +
                    " sem estado default (esperado " + defaultStateName + ")");
            else if (defaultState.name != defaultStateName)
                problems.Add("API: estado default da camada " + layerName +
                    " é '" + defaultState.name + "', esperado '" +
                    defaultStateName + "'");
            else if (!ContainsState(statesByName, defaultState))
                problems.Add("API: estado default " + defaultStateName +
                    " da camada " + layerName + " não está dentro da " +
                    "state machine dela");

            foreach (StateSpec spec in specs)
                ValidateStateApi(problems, layerName, spec, statesByName,
                    anyStateTransitions, presentOptional);

            // Saídas: só Punch -> PunchEmpty (única, por exit time,
            // sem condições). Qualquer outra saída de estado
            // gerenciado compete com o AnyState que manda na máquina.
            foreach (var pair in statesByName)
            {
                if (!allowedNames.Contains(pair.Key)) continue;
                foreach (AnimatorState state in pair.Value)
                {
                    AnimatorStateTransition[] outgoing =
                        state.transitions ??
                        new AnimatorStateTransition[0];
                    if (pair.Key != exitFromState)
                    {
                        if (outgoing.Length > 0)
                            problems.Add("API: estado " + pair.Key +
                                " com " + outgoing.Length +
                                " transição(ões) de saída na camada " +
                                layerName + " — só AnyState manda " +
                                "nesta camada");
                        continue;
                    }
                    bool exitOk = outgoing.Length == 1 &&
                        outgoing[0] != null && !outgoing[0].mute &&
                        !outgoing[0].solo && !outgoing[0].isExit &&
                        outgoing[0].offset == 0f &&
                        outgoing[0].interruptionSource ==
                            TransitionInterruptionSource.None &&
                        outgoing[0].orderedInterruption &&
                        !outgoing[0].canTransitionToSelf &&
                        outgoing[0].hasExitTime &&
                        outgoing[0].exitTime == k_PunchExitTime &&
                        outgoing[0].hasFixedDuration &&
                        outgoing[0].duration == k_PunchExitDuration &&
                        outgoing[0].destinationStateMachine == null &&
                        outgoing[0].destinationState != null &&
                        outgoing[0].destinationState.name == exitToState &&
                        (outgoing[0].conditions == null ||
                         outgoing[0].conditions.Length == 0);
                    if (!exitOk)
                        problems.Add("API: estado " + exitFromState +
                            " sem saída ÚNICA não-mutada/sem-solo/" +
                            "sem-isExit/offset-0/sem-interrupção por " +
                            "exit time exato " + k_PunchExitTime +
                            ", duração fixa exata " +
                            k_PunchExitDuration + " e " +
                            "sem condições p/ " + exitToState +
                            " na camada " + layerName + " — preso no " +
                            "estado, repetindo o golpe ou saindo no " +
                            "mesmo frame");
                }
            }
        }

        private static bool ContainsState(
            Dictionary<string, List<AnimatorState>> statesByName,
            AnimatorState wanted)
        {
            foreach (var pair in statesByName)
                foreach (AnimatorState state in pair.Value)
                    if (state == wanted) return true;
            return false;
        }

        private static void ValidateStateApi(List<string> problems,
            string layerName, StateSpec spec,
            Dictionary<string, List<AnimatorState>> statesByName,
            List<AnimatorStateTransition> anyStateTransitions,
            HashSet<string> presentOptional)
        {
            List<AnimatorState> candidates;
            if (!statesByName.TryGetValue(spec.Name, out candidates) ||
                candidates.Count == 0)
            {
                if (!spec.Optional)
                    problems.Add("API: estado " + spec.Name +
                        " ausente na camada " + layerName);
                return;
            }
            if (candidates.Count > 1)
                problems.Add("API: estado " + spec.Name + " duplicado (" +
                    candidates.Count + "x) na camada " + layerName);

            bool motionOk = false, speedOk = false, normalizedOk = false;
            bool anyStateOk = false;
            foreach (AnimatorState candidate in candidates)
            {
                if (spec.MotionRequired
                        ? MotionIsValid(candidate.motion, spec)
                        : candidate.motion == null)
                    motionOk = true;
                if (candidate.speed == spec.Speed)
                    speedOk = true;
                // Normalização do setup: sem writeDefaultValues a pose
                // anterior vaza p/ o estado vazio; mirror/IK/cycle
                // offset/parâmetro/behaviour mudam a pose em silêncio.
                if (candidate.writeDefaultValues && !candidate.mirror &&
                    !candidate.iKOnFeet && candidate.cycleOffset == 0f &&
                    !candidate.speedParameterActive &&
                    !candidate.mirrorParameterActive &&
                    !candidate.cycleOffsetParameterActive &&
                    !candidate.timeParameterActive &&
                    (candidate.behaviours == null ||
                     candidate.behaviours.Length == 0))
                    normalizedOk = true;
                if (!spec.AnyStateRequired ||
                    HasAnyStateTo(anyStateTransitions, candidate, spec,
                        presentOptional))
                    anyStateOk = true;
            }
            if (!motionOk)
                problems.Add(!spec.MotionRequired
                    ? "API: estado vazio " + spec.Name + " na camada " +
                      layerName + " tem motion — deveria ser pose vazia"
                    : spec.BlendTree
                        ? "API: estado " + spec.Name + " na camada " +
                          layerName + " sem BlendTree válido (Simple1D " +
                          "por Speed, thresholds manuais 0/3/6,8, " +
                          "filhos clipe timeScale 1 sem mirror/" +
                          "cycleOffset, min/max sincronizados)"
                        : "API: estado " + spec.Name + " na camada " +
                          layerName + " sem clipe válido (motion nula, " +
                          "clipe empty/legacy ou BlendTree no lugar " +
                          "do clipe)");
            if (!speedOk)
                problems.Add("API: estado " + spec.Name + " na camada " +
                    layerName + " com speed != " + spec.Speed +
                    " do setup (pose congelada, invertida ou no " +
                    "tempo errado)");
            if (!normalizedOk)
                problems.Add("API: estado " + spec.Name + " na camada " +
                    layerName + " fora da normalização do setup " +
                    "(writeDefaultValues/mirror/IKOnFeet/cycleOffset/" +
                    "parâmetros de estado/behaviour)");
            if (!anyStateOk)
                problems.Add("API: estado " + spec.Name + " inalcançável " +
                    "ou divergente na camada " + layerName + ": sem " +
                    "transição AnyState não-mutada/sem-solo/sem-isExit/" +
                    "offset-0/sem-interrupção/sem-self-" +
                    "transition/sem-exit-time, duração fixa exata " +
                    spec.AnyStateDuration + " e " +
                    "condições EXATAS [" + DescribeConditions(
                        ExpectedConditions(spec.Name, presentOptional)) +
                    "] p/ ele");
        }

        // AnyState exata: destino certo e conjunto de condições igual
        // ao esperado (nem a mais — pode nunca disparar — nem a
        // menos — dois estados casam e a ordem decide errado).
        private static bool HasAnyStateTo(
            List<AnimatorStateTransition> transitions,
            AnimatorState destination, StateSpec spec,
            HashSet<string> presentOptional)
        {
            var expected = ExpectedConditions(spec.Name, presentOptional);
            foreach (AnimatorStateTransition transition in transitions)
            {
                if (transition == null || transition.mute ||
                    transition.solo || transition.isExit ||
                    transition.offset != 0f ||
                    transition.interruptionSource !=
                        TransitionInterruptionSource.None ||
                    !transition.orderedInterruption ||
                    transition.canTransitionToSelf ||
                    transition.hasExitTime ||
                    transition.exitTime != 0f ||
                    !transition.hasFixedDuration ||
                    transition.duration != spec.AnyStateDuration ||
                    transition.destinationStateMachine != null ||
                    transition.destinationState != destination)
                    continue;
                AnimatorCondition[] conditions =
                    transition.conditions ?? new AnimatorCondition[0];
                if (conditions.Length != expected.Count) continue;
                bool exact = true;
                foreach (var wanted in expected)
                {
                    int matches = 0;
                    foreach (AnimatorCondition condition in conditions)
                        if (condition.parameter == wanted.Key &&
                            (int)condition.mode == wanted.Value)
                            matches++;
                    if (matches != 1) exact = false;
                }
                if (exact) return true;
            }
            return false;
        }

        // Motion do estado: clipe (todos, menos HipCarry) ou a árvore
        // exata do HipCarry. BlendTree solta num estado de clipe, ou
        // clipe solto no HipCarry, é divergência do setup.
        // Espelho do ClipUsable do setup: clipe empty (sem curva,
        // import quebrado) ou legacy (fora do Mecanim) é pose
        // morta — o setup trata como ausente, mas o gate aprovava
        // só por ser AnimationClip (stage=build não roda o setup).
        private static bool ClipUsable(Motion motion)
        {
            var clip = motion as AnimationClip;
            return clip != null && !clip.empty && !clip.legacy;
        }

        private static bool MotionIsValid(Motion motion, StateSpec spec)
        {
            if (!spec.BlendTree)
                return ClipUsable(motion);
            var tree = motion as BlendTree;
            if (tree == null || tree.blendType != BlendTreeType.Simple1D ||
                tree.blendParameter != "Speed" ||
                tree.useAutomaticThresholds)
                return false;
            // Sem API pública (o setup confere via SerializedObject
            // também): normalized ligado distorce o blend.
            SerializedProperty normalized = new SerializedObject(tree)
                .FindProperty("m_NormalizedBlendValues");
            if (normalized != null && normalized.boolValue)
                return false;
            ChildMotion[] children = tree.children;
            if (children == null || children.Length == 0) return false;
            var thresholds = new List<float>();
            foreach (ChildMotion child in children)
            {
                // Mirror/cycleOffset do filho mudam a pose em
                // silêncio (setup grava 0/false); só timeScale e
                // threshold eram conferidos.
                if (!ClipUsable(child.motion) ||
                    child.timeScale != 1f || child.mirror ||
                    child.cycleOffset != 0f)
                    return false;
                thresholds.Add(child.threshold);
            }
            // Min/max dessincronizados dos filhos (ex.: max=1 com
            // thresholds 0/3 no controller salvo) distorcem o
            // blend; o setup sincroniza via SerializedObject.
            return CarryThresholdsOk(thresholds) &&
                tree.minThreshold == 0f &&
                tree.maxThreshold == thresholds[thresholds.Count - 1];
        }

        // Estados/transições AnyState da SM e das sub-SMs aninhadas;
        // visited evita loop infinito se o asset tiver SM referenciando
        // a si mesma.
        private static void CollectApiStates(AnimatorStateMachine sm,
            Dictionary<string, List<AnimatorState>> statesByName,
            List<AnimatorStateTransition> anyStateTransitions,
            HashSet<AnimatorStateMachine> visited)
        {
            if (sm == null || !visited.Add(sm)) return;
            if (sm.states != null)
                foreach (var child in sm.states)
                {
                    if (child.state == null) continue;
                    List<AnimatorState> list;
                    if (!statesByName.TryGetValue(child.state.name, out list))
                        statesByName[child.state.name] =
                            list = new List<AnimatorState>();
                    list.Add(child.state);
                }
            if (sm.anyStateTransitions != null)
                anyStateTransitions.AddRange(sm.anyStateTransitions);
            if (sm.stateMachines != null)
                foreach (var child in sm.stateMachines)
                    CollectApiStates(child.stateMachine, statesByName,
                        anyStateTransitions, visited);
        }

        // --------------------------------------------------------- YAML

        private sealed class YamlLayerInfo
        {
            public long StateMachineId;
            public long MaskId;
            public int? BlendingMode;     // 0 Override, 1 Additive
            public int? SyncedLayerIndex; // -1 = não sincronizada
            public string MaskGuid;       // guid do m_Mask, ou null
            public float? DefaultWeight;  // esperado 0
            public int? IkPass;           // esperado 0
            public int? SyncedAffectsTiming; // esperado 0
            // null = campo ausente; setup grava listas vazias nas
            // camadas gerenciadas (behaviour/motions de camada
            // executariam por cima do grafo conferido).
            public int? BehaviourCount;
            public int? MotionCount;
        }

        private sealed class YamlParameterInfo
        {
            public int? TypeCode;
            // Defaults zerados pelo setup; null = campo ausente.
            public float? DefaultFloat;
            public int? DefaultInt;
            public int? DefaultBool;
        }

        private sealed class YamlStateInfo
        {
            public string Name;
            public long MotionId;
            public bool MotionHasGuid;
            public float? Speed;
            // Normalização do setup; null = campo ausente no YAML
            // (formato inesperado não passa no escuro).
            public int? WriteDefaultValues;
            public int? Mirror;
            public int? IkOnFeet;
            public float? CycleOffset;
            public int? SpeedParameterActive;
            public int? MirrorParameterActive;
            public int? CycleOffsetParameterActive;
            public int? TimeParameterActive;
            public int BehaviourCount;
            public List<long> TransitionIds = new List<long>();
        }

        private sealed class YamlTransitionInfo
        {
            public long DestinationStateId;
            public long DestinationStateMachineId;
            // bool? — campo ausente no YAML é divergência, não false.
            public bool? Muted;
            public bool? Solo;
            public bool? IsExit;
            public bool? CanTransitionToSelf;
            public bool? HasExitTime;
            public bool? HasFixedDuration;
            public float? Duration;
            public float? ExitTime;
            // Normalização do setup: offset 0, interrupção None (0),
            // orderedInterruption ligado; ausente = divergência.
            public float? Offset;
            public int? InterruptionSource;
            public bool? OrderedInterruption;
            public List<KeyValuePair<string, int>> Conditions =
                new List<KeyValuePair<string, int>>();
        }

        // Leitura do .controller salvo. Serialização binária (sem %YAML)
        // NÃO passa: sem leitura em disco o gate não prova o que o
        // build consome (neste projeto o asset é YAML texto).
        private static void ValidateControllerYaml(List<string> problems)
        {
            string[] lines;
            try
            {
                string fullPath = Path.Combine(
                    Directory.GetParent(Application.dataPath).FullName,
                    k_ControllerPath);
                lines = File.ReadAllLines(fullPath);
            }
            catch (Exception e)
            {
                problems.Add("YAML: não consegui ler " + k_ControllerPath +
                    " em disco (" + e.Message + ")");
                return;
            }
            if (lines.Length == 0 ||
                !lines[0].TrimStart('\uFEFF').StartsWith("%YAML",
                    StringComparison.Ordinal))
            {
                problems.Add("YAML: " + k_ControllerPath + " não é YAML " +
                    "texto (%YAML ausente) — impossível conferir o " +
                    "controller salvo; gate não aprova no escuro");
                return;
            }

            // Documentos Unity YAML: "--- !u!<classe> &<fileID>" +
            // linha do tipo ("AnimatorStateMachine:" etc.). RAM: só
            // as linhas dos tipos que o gate relê ficam retidas
            // (controller/SM/estado/transição/BlendTree); dos demais
            // documentos guarda-se só o tipo por fileID — reter o
            // arquivo inteiro duplicado em listas é pico à toa, e o
            // gate roda 2x no caminho do build.
            var typeById = new Dictionary<long, string>();
            var linesById = new Dictionary<long, List<string>>();
            var seenIds = new HashSet<long>();
            long currentId = 0;
            List<string> currentLines = null;
            bool currentDuplicate = false;
            foreach (string line in lines)
            {
                Match header = Regex.Match(line, @"^--- !u!\d+ &(-?\d+)");
                if (header.Success)
                {
                    currentId = long.Parse(header.Groups[1].Value);
                    currentDuplicate = !seenIds.Add(currentId);
                    if (currentDuplicate)
                        problems.Add("YAML: fileID " + currentId +
                            " duplicado no arquivo (asset corrompido?) — " +
                            "mantida a primeira ocorrência");
                    // Buffer até a linha do tipo decidir se retém;
                    // duplicado nem bufferiza.
                    currentLines = currentDuplicate
                        ? null : new List<string>();
                    continue;
                }
                if (currentLines == null) continue;
                if (!typeById.ContainsKey(currentId) &&
                    Regex.IsMatch(line, @"^\w+:$"))
                {
                    string type = line.TrimEnd(':');
                    if (!currentDuplicate)
                    {
                        typeById[currentId] = type;
                        if (type == "AnimatorController" ||
                            type == "AnimatorStateMachine" ||
                            type == "AnimatorState" ||
                            type == "AnimatorStateTransition" ||
                            type == "BlendTree")
                            linesById[currentId] = currentLines;
                        else
                            currentLines = null; // só o tipo interessa
                    }
                    else
                        currentLines = null; // descarta a 2ª ocorrência
                    if (currentLines == null) continue;
                }
                currentLines.Add(line);
            }
            lines = null; // libera o array; retidas só as linhas úteis

            // Documento AnimatorController: parâmetros + camadas.
            var layersByName = new Dictionary<string, YamlLayerInfo>();
            var layerCounts = new Dictionary<string, int>();
            var layerOrder = new List<string>();
            var parametersByName =
                new Dictionary<string, YamlParameterInfo>();
            int controllerDocs = 0;
            foreach (var doc in linesById)
            {
                string type;
                if (!typeById.TryGetValue(doc.Key, out type) ||
                    type != "AnimatorController")
                    continue;
                controllerDocs++;
                ParseControllerDoc(doc.Value, layersByName, layerCounts,
                    layerOrder, parametersByName, problems);
            }
            if (controllerDocs == 0)
            {
                problems.Add("YAML: nenhum documento AnimatorController " +
                    "em " + k_ControllerPath);
                return;
            }
            if (controllerDocs > 1)
                problems.Add("YAML: " + controllerDocs + " documentos " +
                    "AnimatorController no arquivo (esperado 1)");

            ValidateParametersYaml(parametersByName, problems);
            ValidateLayerStackYaml(layersByName, layerCounts,
                layerOrder, typeById, linesById, problems);
            ValidateLayerYaml(problems, typeById, linesById, layersByName,
                layerCounts, k_HipLayerName, "HipEmpty", k_HipStates,
                null, null);
            ValidateLayerYaml(problems, typeById, linesById, layersByName,
                layerCounts, k_PunchLayerName, "PunchEmpty", k_PunchStates,
                "Punch", "PunchEmpty");
        }

        // m_AnimatorParameters (- m_Name/m_Type/m_Default*) e
        // m_AnimatorLayers (- serializedVersion, m_Name,
        // m_StateMachine, m_Mask, m_Motions, m_Behaviours,
        // m_BlendingMode, m_SyncedLayerIndex,
        // m_SyncedLayerAffectsTiming) do documento principal.
        // Parâmetro só fecha na próxima entrada/seção: os
        // m_Default* vêm DEPOIS do m_Type na entrada.
        private static void ParseControllerDoc(List<string> doc,
            Dictionary<string, YamlLayerInfo> layersByName,
            Dictionary<string, int> layerCounts,
            List<string> layerOrder,
            Dictionary<string, YamlParameterInfo> parametersByName,
            List<string> problems)
        {
            string section = null;
            string pendingParameter = null;
            YamlParameterInfo pendingInfo = null;
            YamlLayerInfo currentLayer = null;
            bool currentLayerIsFirst = false;
            string layerListField = null;
            foreach (string line in doc)
            {
                string trimmed = line.Trim();
                if (line.StartsWith("  m_", StringComparison.Ordinal))
                {
                    FlushYamlParameter(pendingParameter, pendingInfo,
                        parametersByName, problems);
                    pendingParameter = null;
                    pendingInfo = null;
                    section = trimmed;
                    currentLayer = null;
                    layerListField = null;
                    continue;
                }
                if (section == "m_AnimatorParameters:")
                {
                    if (trimmed.StartsWith("- m_Name:",
                            StringComparison.Ordinal))
                    {
                        FlushYamlParameter(pendingParameter, pendingInfo,
                            parametersByName, problems);
                        pendingParameter = YamlScalar(
                            trimmed.Substring("- m_Name:".Length));
                        pendingInfo = new YamlParameterInfo();
                    }
                    else if (pendingInfo != null &&
                             trimmed.StartsWith("m_Type:",
                                 StringComparison.Ordinal))
                        pendingInfo.TypeCode =
                            YamlIntField(trimmed, "m_Type:");
                    else if (pendingInfo != null &&
                             trimmed.StartsWith("m_DefaultFloat:",
                                 StringComparison.Ordinal))
                        pendingInfo.DefaultFloat =
                            YamlFloatField(trimmed, "m_DefaultFloat:");
                    else if (pendingInfo != null &&
                             trimmed.StartsWith("m_DefaultInt:",
                                 StringComparison.Ordinal))
                        pendingInfo.DefaultInt =
                            YamlIntField(trimmed, "m_DefaultInt:");
                    else if (pendingInfo != null &&
                             trimmed.StartsWith("m_DefaultBool:",
                                 StringComparison.Ordinal))
                        pendingInfo.DefaultBool =
                            YamlIntField(trimmed, "m_DefaultBool:");
                }
                else if (section == "m_AnimatorLayers:")
                {
                    // Nova entrada de camada é "- serializedVersion:";
                    // itens de m_Motions/m_Behaviours também começam
                    // com "- " e NÃO podem resetar a camada atual
                    // (m_BlendingMode/m_SyncedLayerIndex vêm depois).
                    if (trimmed.StartsWith("- serializedVersion:",
                            StringComparison.Ordinal))
                    {
                        currentLayer = null;
                        layerListField = null;
                        continue;
                    }
                    // Itens de m_Motions/m_Behaviours da camada:
                    // contam p/ o gate (setup grava listas vazias
                    // nas gerenciadas).
                    if (layerListField != null &&
                        trimmed.StartsWith("- {fileID:",
                            StringComparison.Ordinal))
                    {
                        if (currentLayer != null &&
                            currentLayerIsFirst)
                        {
                            if (layerListField == "m_Behaviours")
                                currentLayer.BehaviourCount =
                                    (currentLayer.BehaviourCount ?? 0) + 1;
                            else
                                currentLayer.MotionCount =
                                    (currentLayer.MotionCount ?? 0) + 1;
                        }
                        continue;
                    }
                    if (!trimmed.StartsWith("m_", StringComparison.Ordinal))
                        continue;
                    layerListField = null;
                    string field = trimmed.Substring(0,
                        Math.Max(0, trimmed.IndexOf(':')));
                    string value = trimmed.Substring(field.Length + 1);
                    if (field == "m_Name")
                    {
                        string name = YamlScalar(value);
                        int count;
                        layerCounts.TryGetValue(name, out count);
                        layerCounts[name] = count + 1;
                        layerOrder.Add(name);
                        currentLayer = new YamlLayerInfo();
                        currentLayerIsFirst =
                            !layersByName.ContainsKey(name);
                        if (currentLayerIsFirst)
                            layersByName[name] = currentLayer;
                    }
                    else if (currentLayer != null && currentLayerIsFirst)
                    {
                        int number;
                        if (field == "m_StateMachine")
                            currentLayer.StateMachineId = YamlFileId(trimmed);
                        else if (field == "m_Mask")
                        {
                            currentLayer.MaskId = YamlFileId(trimmed);
                            Match guid = Regex.Match(trimmed,
                                @"guid:\s*([0-9a-fA-F]+)");
                            currentLayer.MaskGuid = guid.Success
                                ? guid.Groups[1].Value : null;
                        }
                        else if (field == "m_DefaultWeight")
                        {
                            float weight;
                            if (float.TryParse(value.Trim(),
                                    NumberStyles.Float,
                                    CultureInfo.InvariantCulture,
                                    out weight))
                                currentLayer.DefaultWeight = weight;
                        }
                        else if (field == "m_IKPass" &&
                                 int.TryParse(value.Trim(), out number))
                            currentLayer.IkPass = number;
                        else if (field == "m_BlendingMode" &&
                                 int.TryParse(value.Trim(), out number))
                            currentLayer.BlendingMode = number;
                        else if (field == "m_SyncedLayerIndex" &&
                                 int.TryParse(value.Trim(), out number))
                            currentLayer.SyncedLayerIndex = number;
                        else if (field == "m_SyncedLayerAffectsTiming" &&
                                 int.TryParse(value.Trim(), out number))
                            currentLayer.SyncedAffectsTiming = number;
                        else if (field == "m_Behaviours" ||
                                 field == "m_Motions")
                        {
                            // "[]" inline = vazia; sem valor, os
                            // itens "- {fileID" seguintes contam.
                            bool empty = value.Trim() == "[]";
                            if (field == "m_Behaviours")
                                currentLayer.BehaviourCount = 0;
                            else
                                currentLayer.MotionCount = 0;
                            layerListField = empty ? null : field;
                        }
                    }
                }
            }
            // Parâmetros como última seção do documento também fecham.
            FlushYamlParameter(pendingParameter, pendingInfo,
                parametersByName, problems);
        }

        // Códigos m_Type do YAML: Float=1, Int=3, Bool=4, Trigger=9
        // (conferidos no ShooterAnimator.controller salvo).
        private static int YamlParameterTypeCode(
            AnimatorControllerParameterType type)
        {
            switch (type)
            {
                case AnimatorControllerParameterType.Float: return 1;
                case AnimatorControllerParameterType.Int: return 3;
                case AnimatorControllerParameterType.Bool: return 4;
                case AnimatorControllerParameterType.Trigger: return 9;
                default: return -1;
            }
        }

        private static void FlushYamlParameter(string name,
            YamlParameterInfo info,
            Dictionary<string, YamlParameterInfo> parametersByName,
            List<string> problems)
        {
            if (name == null || info == null) return;
            if (parametersByName.ContainsKey(name))
                problems.Add("YAML: parâmetro '" + name +
                    "' duplicado no controller salvo");
            else
                parametersByName[name] = info;
        }

        private static void ValidateParametersYaml(
            Dictionary<string, YamlParameterInfo> parametersByName,
            List<string> problems)
        {
            foreach (var required in k_RequiredParameters)
            {
                YamlParameterInfo info;
                if (!parametersByName.TryGetValue(required.Key, out info))
                    problems.Add("YAML: parâmetro '" + required.Key + "' (" +
                        required.Value + ") ausente no controller salvo");
                else if (!info.TypeCode.HasValue ||
                         info.TypeCode.Value !=
                             YamlParameterTypeCode(required.Value))
                    problems.Add("YAML: parâmetro '" + required.Key +
                        "' salvo com m_Type " +
                        (info.TypeCode.HasValue
                            ? info.TypeCode.Value.ToString() : "ausente") +
                        ", esperado " +
                        YamlParameterTypeCode(required.Value) + " (" +
                        required.Value + ")");
                else if (!info.DefaultFloat.HasValue ||
                         info.DefaultFloat.Value != 0f ||
                         !info.DefaultInt.HasValue ||
                         info.DefaultInt.Value != 0 ||
                         !info.DefaultBool.HasValue ||
                         info.DefaultBool.Value != 0)
                    problems.Add("YAML: parâmetro '" + required.Key +
                        "' com default não-zero/ausente no controller " +
                        "salvo (m_DefaultFloat/m_DefaultInt/" +
                        "m_DefaultBool), esperado zerado — spawn/" +
                        "late-join nasceria em pose errada");
            }
        }

        // Espelho YAML do ValidateLayerStackApi: ordem de blend e
        // mesma máscara (fileID+guid) da UpperBody no arquivo salvo.
        private static void ValidateLayerStackYaml(
            Dictionary<string, YamlLayerInfo> layersByName,
            Dictionary<string, int> layerCounts,
            List<string> layerOrder,
            Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById,
            List<string> problems)
        {
            int baseLayer = layerOrder.IndexOf(k_BaseLayerName);
            int upper = layerOrder.IndexOf(k_UpperBodyLayerName);
            int hip = layerOrder.IndexOf(k_HipLayerName);
            int punch = layerOrder.IndexOf(k_PunchLayerName);
            // Espelho YAML da pilha exata de 4 (ver API): 5ª camada
            // salva por cima do Punch também reprova no disco, que
            // é o que o build consome.
            if (layerOrder.Count != 4)
            {
                var extras = new List<string>();
                for (int i = 4; i < layerOrder.Count; i++)
                    extras.Add(i + ":'" + layerOrder[i] + "'");
                problems.Add("YAML: controller salvo com " +
                    layerOrder.Count + " camada(s), esperado " +
                    "exatamente 4 (Base Layer/" +
                    k_UpperBodyLayerName + "/" + k_HipLayerName + "/" +
                    k_PunchLayerName + ")" +
                    (extras.Count > 0
                        ? " — camada(s) extra(s) por cima do Punch: " +
                          string.Join(", ", extras.ToArray())
                        : ""));
            }
            // Base espelhando a API (índice 0, única, SM não-nula de
            // verdade no disco): sem isto, stage=build com Base
            // m_StateMachine {fileID: 0} buildava com gate verde.
            if (baseLayer < 0)
                problems.Add("YAML: camada " + k_BaseLayerName +
                    " ausente no controller salvo (esperada única " +
                    "no índice 0)");
            else
            {
                int baseCount;
                if (layerCounts.TryGetValue(k_BaseLayerName,
                        out baseCount) && baseCount > 1)
                    problems.Add("YAML: camada " + k_BaseLayerName +
                        " duplicada (" + baseCount + "x) no " +
                        "controller salvo");
                if (baseLayer != 0)
                    problems.Add("YAML: camada " + k_BaseLayerName +
                        " no índice " + baseLayer + " no controller " +
                        "salvo, esperado 0");
                YamlLayerInfo baseInfo;
                if (layersByName.TryGetValue(k_BaseLayerName,
                        out baseInfo))
                {
                    // Sincronizada no disco = SM própria ignorada
                    // no runtime (espelho da API); campo ausente
                    // também reprova, não aprova no escuro.
                    if (!baseInfo.SyncedLayerIndex.HasValue ||
                        baseInfo.SyncedLayerIndex.Value != -1)
                        problems.Add("YAML: camada " +
                            k_BaseLayerName +
                            " com m_SyncedLayerIndex " +
                            (baseInfo.SyncedLayerIndex.HasValue
                                ? baseInfo.SyncedLayerIndex.Value
                                    .ToString()
                                : "ausente") +
                            " no controller salvo, esperado -1 " +
                            "(não sincronizada; sincronizada ignora " +
                            "a própria state machine)");
                    string baseSmType;
                    if (baseInfo.StateMachineId == 0)
                        problems.Add("YAML: camada " + k_BaseLayerName +
                            " com m_StateMachine {fileID: 0} (SM nula " +
                            "no disco) — player quebrado mesmo com " +
                            "hip/punch íntegros");
                    else if (!typeById.TryGetValue(
                                 baseInfo.StateMachineId,
                                 out baseSmType) ||
                             baseSmType != "AnimatorStateMachine")
                        problems.Add("YAML: camada " + k_BaseLayerName +
                            " aponta p/ fileID " +
                            baseInfo.StateMachineId + ", que não é um " +
                            "AnimatorStateMachine no arquivo");
                    else
                        ValidateYamlSmDefault(k_BaseLayerName,
                            baseInfo.StateMachineId, typeById,
                            linesById, problems);
                }
            }
            if (upper < 0)
            {
                problems.Add("YAML: camada " + k_UpperBodyLayerName +
                    " ausente no controller salvo (referência de " +
                    "máscara/ordem do hip)");
                return;
            }
            int upperCount;
            if (layerCounts.TryGetValue(k_UpperBodyLayerName,
                    out upperCount) && upperCount > 1)
                problems.Add("YAML: camada " + k_UpperBodyLayerName +
                    " duplicada (" + upperCount + "x) no controller " +
                    "salvo — referência de máscara/ordem ambígua");
            YamlLayerInfo upperSmInfo;
            if (layersByName.TryGetValue(k_UpperBodyLayerName,
                    out upperSmInfo))
            {
                if (!upperSmInfo.SyncedLayerIndex.HasValue ||
                    upperSmInfo.SyncedLayerIndex.Value != -1)
                    problems.Add("YAML: camada " +
                        k_UpperBodyLayerName +
                        " com m_SyncedLayerIndex " +
                        (upperSmInfo.SyncedLayerIndex.HasValue
                            ? upperSmInfo.SyncedLayerIndex.Value
                                .ToString()
                            : "ausente") +
                        " no controller salvo, esperado -1 " +
                        "(não sincronizada; sincronizada ignora " +
                        "a própria state machine)");
                string upperSmType;
                if (upperSmInfo.StateMachineId == 0)
                    problems.Add("YAML: camada " + k_UpperBodyLayerName +
                        " com m_StateMachine {fileID: 0} (SM nula no " +
                        "disco) — player quebrado mesmo com hip/punch " +
                        "íntegros");
                else if (!typeById.TryGetValue(
                             upperSmInfo.StateMachineId,
                             out upperSmType) ||
                         upperSmType != "AnimatorStateMachine")
                    problems.Add("YAML: camada " + k_UpperBodyLayerName +
                        " aponta p/ fileID " +
                        upperSmInfo.StateMachineId + ", que não é um " +
                        "AnimatorStateMachine no arquivo");
                else
                    ValidateYamlSmDefault(k_UpperBodyLayerName,
                        upperSmInfo.StateMachineId, typeById,
                        linesById, problems);
            }
            if (upper != 1)
                problems.Add("YAML: camada " + k_UpperBodyLayerName +
                    " no índice " + upper + " no controller salvo, " +
                    "esperado 1");
            if (hip >= 0 && hip != 2)
                problems.Add("YAML: camada " + k_HipLayerName +
                    " no índice " + hip + " no controller salvo, " +
                    "esperado 2 (logo acima da UpperBody)");
            if (punch >= 0 && punch != 3)
                problems.Add("YAML: camada " + k_PunchLayerName +
                    " no índice " + punch + " no controller salvo, " +
                    "esperado 3 (logo acima do Hip)");
            // SM compartilhada no disco (mesmo fileID em duas camadas).
            YamlLayerInfo baseLayerInfo, upperInfo, hipInfo, punchInfo;
            layersByName.TryGetValue(k_BaseLayerName, out baseLayerInfo);
            layersByName.TryGetValue(k_UpperBodyLayerName, out upperInfo);
            layersByName.TryGetValue(k_HipLayerName, out hipInfo);
            layersByName.TryGetValue(k_PunchLayerName, out punchInfo);
            if (baseLayerInfo != null && upperInfo != null &&
                baseLayerInfo.StateMachineId != 0 &&
                baseLayerInfo.StateMachineId == upperInfo.StateMachineId)
                problems.Add("YAML: " + k_BaseLayerName + " compartilha " +
                    "a state machine (fileID " +
                    baseLayerInfo.StateMachineId + ") da " +
                    k_UpperBodyLayerName + " no controller salvo");
            if (baseLayerInfo != null && hipInfo != null &&
                baseLayerInfo.StateMachineId != 0 &&
                baseLayerInfo.StateMachineId == hipInfo.StateMachineId)
                problems.Add("YAML: " + k_BaseLayerName + " compartilha " +
                    "a state machine (fileID " +
                    baseLayerInfo.StateMachineId + ") da " +
                    k_HipLayerName + " no controller salvo");
            if (baseLayerInfo != null && punchInfo != null &&
                baseLayerInfo.StateMachineId != 0 &&
                baseLayerInfo.StateMachineId == punchInfo.StateMachineId)
                problems.Add("YAML: " + k_BaseLayerName + " compartilha " +
                    "a state machine (fileID " +
                    baseLayerInfo.StateMachineId + ") da " +
                    k_PunchLayerName + " no controller salvo");
            if (upperInfo != null && hipInfo != null &&
                upperInfo.StateMachineId != 0 &&
                upperInfo.StateMachineId == hipInfo.StateMachineId)
                problems.Add("YAML: " + k_HipLayerName + " compartilha " +
                    "a state machine (fileID " +
                    hipInfo.StateMachineId + ") da " +
                    k_UpperBodyLayerName + " no controller salvo");
            if (upperInfo != null && punchInfo != null &&
                upperInfo.StateMachineId != 0 &&
                upperInfo.StateMachineId == punchInfo.StateMachineId)
                problems.Add("YAML: " + k_PunchLayerName +
                    " compartilha a state machine (fileID " +
                    punchInfo.StateMachineId + ") da " +
                    k_UpperBodyLayerName + " no controller salvo");
            if (hipInfo != null && punchInfo != null &&
                hipInfo.StateMachineId != 0 &&
                hipInfo.StateMachineId == punchInfo.StateMachineId)
                problems.Add("YAML: " + k_HipLayerName + " e " +
                    k_PunchLayerName + " compartilham a state machine " +
                    "(fileID " + hipInfo.StateMachineId + ") no " +
                    "controller salvo");
            YamlLayerInfo upperLayer;
            if (!layersByName.TryGetValue(k_UpperBodyLayerName,
                    out upperLayer) || upperLayer.MaskId == 0)
            {
                problems.Add("YAML: camada " + k_UpperBodyLayerName +
                    " sem máscara no controller salvo (referência " +
                    "do hip/punch)");
                return;
            }
            foreach (string name in
                     new[] { k_HipLayerName, k_PunchLayerName })
            {
                YamlLayerInfo layer;
                if (layersByName.TryGetValue(name, out layer) &&
                    layer.MaskId != 0 &&
                    (layer.MaskId != upperLayer.MaskId ||
                     layer.MaskGuid != upperLayer.MaskGuid))
                    problems.Add("YAML: máscara da " + name +
                        " difere da máscara da " +
                        k_UpperBodyLayerName + " no controller salvo");
            }
        }

        // Espelho YAML do ValidateSmDefaultApi: m_DefaultState da
        // SM raiz precisa apontar p/ um AnimatorState filho dela
        // (sub-SMs inclusas). Travessia própria, sem os contadores
        // do CollectYamlStates: sub-SM/entry/behaviour são legítimos
        // na Base/UpperBody do template, só o default é exigido.
        private static void ValidateYamlSmDefault(string layerName,
            long smId, Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById,
            List<string> problems)
        {
            var stateIds = new HashSet<long>();
            var visited = new HashSet<long>();
            var pending = new List<long> { smId };
            long defaultStateId = 0;
            bool defaultSeen = false;
            while (pending.Count > 0)
            {
                long currentId = pending[pending.Count - 1];
                pending.RemoveAt(pending.Count - 1);
                List<string> doc;
                string type;
                if (!visited.Add(currentId) ||
                    !linesById.TryGetValue(currentId, out doc) ||
                    !typeById.TryGetValue(currentId, out type) ||
                    type != "AnimatorStateMachine")
                    continue;
                foreach (string line in doc)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("m_State:",
                            StringComparison.Ordinal))
                    {
                        long stateId = YamlFileId(trimmed);
                        if (stateId != 0) stateIds.Add(stateId);
                    }
                    else if (trimmed.StartsWith("m_StateMachine:",
                                 StringComparison.Ordinal))
                    {
                        long childId = YamlFileId(trimmed);
                        if (childId != 0) pending.Add(childId);
                    }
                    else if (currentId == smId && !defaultSeen &&
                             trimmed.StartsWith("m_DefaultState:",
                                 StringComparison.Ordinal))
                    {
                        defaultSeen = true;
                        defaultStateId = YamlFileId(trimmed);
                    }
                }
            }
            string defaultType;
            if (!defaultSeen || defaultStateId == 0)
                problems.Add("YAML: camada " + layerName +
                    " com state machine sem m_DefaultState no " +
                    "controller salvo (SM vazia ou default não " +
                    "persistido) — camada sem pose inicial mesmo " +
                    "com m_StateMachine não-nula");
            else if (!typeById.TryGetValue(defaultStateId,
                         out defaultType) ||
                     defaultType != "AnimatorState" ||
                     !stateIds.Contains(defaultStateId))
                problems.Add("YAML: m_DefaultState da camada " +
                    layerName + " (fileID " + defaultStateId + ") não " +
                    "é um estado dentro da state machine dela no " +
                    "controller salvo");
        }

        private static void ValidateLayerYaml(List<string> problems,
            Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById,
            Dictionary<string, YamlLayerInfo> layersByName,
            Dictionary<string, int> layerCounts, string layerName,
            string defaultStateName, StateSpec[] specs,
            string exitFromState, string exitToState)
        {
            YamlLayerInfo layer;
            if (!layersByName.TryGetValue(layerName, out layer))
            {
                problems.Add("YAML: camada " + layerName +
                    " ausente no controller salvo");
                return;
            }
            int count;
            if (layerCounts.TryGetValue(layerName, out count) && count > 1)
                problems.Add("YAML: camada " + layerName + " duplicada (" +
                    count + "x) no controller salvo");
            // Campo ausente no YAML também falha: formato inesperado
            // não aprova no escuro (antes, HasValue falso passava).
            if (!layer.SyncedLayerIndex.HasValue ||
                layer.SyncedLayerIndex.Value != -1)
                problems.Add("YAML: camada " + layerName +
                    " com m_SyncedLayerIndex " +
                    (layer.SyncedLayerIndex.HasValue
                        ? layer.SyncedLayerIndex.Value.ToString()
                        : "ausente") +
                    " no controller salvo, esperado -1 (não " +
                    "sincronizada)");
            if (!layer.BlendingMode.HasValue ||
                layer.BlendingMode.Value != 0)
                problems.Add("YAML: camada " + layerName +
                    " com m_BlendingMode " +
                    (layer.BlendingMode.HasValue
                        ? layer.BlendingMode.Value.ToString()
                        : "ausente") +
                    " no controller salvo, esperado 0 (Override)");
            if (layer.MaskId == 0)
                problems.Add("YAML: camada " + layerName +
                    " sem máscara no controller salvo (m_Mask {fileID: 0})");
            if (!layer.DefaultWeight.HasValue ||
                layer.DefaultWeight.Value != 0f)
                problems.Add("YAML: camada " + layerName +
                    " com m_DefaultWeight " +
                    (layer.DefaultWeight.HasValue
                        ? layer.DefaultWeight.Value.ToString(
                            CultureInfo.InvariantCulture)
                        : "ausente") +
                    " no controller salvo, esperado 0 (nasce " +
                    "desligada; quem modula é o runtime)");
            if (!layer.IkPass.HasValue || layer.IkPass.Value != 0)
                problems.Add("YAML: camada " + layerName +
                    " com m_IKPass " +
                    (layer.IkPass.HasValue
                        ? layer.IkPass.Value.ToString() : "ausente") +
                    " no controller salvo, esperado 0");
            if (!layer.SyncedAffectsTiming.HasValue ||
                layer.SyncedAffectsTiming.Value != 0)
                problems.Add("YAML: camada " + layerName +
                    " com m_SyncedLayerAffectsTiming " +
                    (layer.SyncedAffectsTiming.HasValue
                        ? layer.SyncedAffectsTiming.Value.ToString()
                        : "ausente") +
                    " no controller salvo, esperado 0");
            if (!layer.BehaviourCount.HasValue ||
                layer.BehaviourCount.Value != 0 ||
                !layer.MotionCount.HasValue ||
                layer.MotionCount.Value != 0)
                problems.Add("YAML: camada " + layerName +
                    " com m_Behaviours/m_Motions de camada não-vazios " +
                    "ou ausentes no controller salvo (behaviours=" +
                    (layer.BehaviourCount.HasValue
                        ? layer.BehaviourCount.Value.ToString()
                        : "ausente") + ", motions=" +
                    (layer.MotionCount.HasValue
                        ? layer.MotionCount.Value.ToString()
                        : "ausente") +
                    ") — setup grava listas vazias; behaviour de " +
                    "camada executaria fora do grafo conferido");
            if (layer.StateMachineId == 0)
            {
                problems.Add("YAML: camada " + layerName +
                    " com m_StateMachine {fileID: 0} (SM nula no disco — " +
                    "estados/transições não foram persistidos)");
                return;
            }
            string smType;
            if (!typeById.TryGetValue(layer.StateMachineId, out smType) ||
                smType != "AnimatorStateMachine")
            {
                problems.Add("YAML: camada " + layerName +
                    " aponta p/ fileID " + layer.StateMachineId +
                    ", que não é um AnimatorStateMachine no arquivo");
                return;
            }

            var stateIds = new List<long>();
            var anyStateTransitionIds = new List<long>();
            int entryTransitionCount, childSmCount, smBehaviourCount;
            long defaultStateId = CollectYamlStates(layer.StateMachineId,
                typeById, linesById, stateIds, anyStateTransitionIds,
                new HashSet<long>(), problems, layerName,
                out entryTransitionCount, out childSmCount,
                out smBehaviourCount);
            if (childSmCount > 0)
                problems.Add("YAML: camada " + layerName + " com " +
                    childSmCount + " sub-state-machine(s) no " +
                    "controller salvo — setup poda");
            if (entryTransitionCount > 0)
                problems.Add("YAML: camada " + layerName + " com " +
                    entryTransitionCount + " entry transition(s) no " +
                    "controller salvo — setup limpa");
            if (smBehaviourCount > 0)
                problems.Add("YAML: camada " + layerName + " com " +
                    smBehaviourCount + " behaviour(s) na state " +
                    "machine no controller salvo — setup não grava");

            var statesByName = new Dictionary<string, List<long>>();
            var infoById = new Dictionary<long, YamlStateInfo>();
            foreach (long stateId in stateIds)
            {
                YamlStateInfo info = ParseYamlState(stateId, typeById,
                    linesById);
                if (info == null || info.Name == null) continue;
                infoById[stateId] = info;
                List<long> list;
                if (!statesByName.TryGetValue(info.Name, out list))
                    statesByName[info.Name] = list = new List<long>();
                if (!list.Contains(stateId)) list.Add(stateId);
            }

            YamlStateInfo defaultInfo;
            if (defaultStateId == 0)
                problems.Add("YAML: camada " + layerName +
                    " sem m_DefaultState no controller salvo (esperado " +
                    defaultStateName + ")");
            else if (!infoById.TryGetValue(defaultStateId, out defaultInfo))
                problems.Add("YAML: m_DefaultState da camada " + layerName +
                    " (fileID " + defaultStateId + ") não é um estado " +
                    "dentro da state machine dela no controller salvo");
            else if (defaultInfo.Name != defaultStateName)
                problems.Add("YAML: estado default da camada " + layerName +
                    " é '" + defaultInfo.Name + "' no controller salvo, " +
                    "esperado '" + defaultStateName + "'");

            var anyStateTransitions = new List<YamlTransitionInfo>();
            foreach (long transitionId in anyStateTransitionIds)
            {
                YamlTransitionInfo transition = ParseYamlTransition(
                    transitionId, typeById, linesById);
                if (transition == null)
                    problems.Add("YAML: transição AnyState fileID " +
                        transitionId + " da camada " + layerName +
                        " não existe/não é AnimatorStateTransition no " +
                        "controller salvo");
                else
                    anyStateTransitions.Add(transition);
            }

            var allowedNames = new HashSet<string>();
            var presentOptional = new HashSet<string>();
            int expectedAnyState = 0;
            foreach (StateSpec spec in specs)
            {
                allowedNames.Add(spec.Name);
                if (spec.Optional && statesByName.ContainsKey(spec.Name))
                    presentOptional.Add(spec.Name);
                if (spec.AnyStateRequired &&
                    (!spec.Optional ||
                     statesByName.ContainsKey(spec.Name)))
                    expectedAnyState++;
            }
            foreach (string stateName in statesByName.Keys)
                if (!allowedNames.Contains(stateName))
                    problems.Add("YAML: estado desconhecido '" +
                        stateName + "' na camada gerenciada " +
                        layerName + " no controller salvo — setup poda");
            if (anyStateTransitionIds.Count != expectedAnyState)
                problems.Add("YAML: camada " + layerName + " com " +
                    anyStateTransitionIds.Count + " transição(ões) " +
                    "AnyState no controller salvo, esperado " +
                    expectedAnyState);

            foreach (StateSpec spec in specs)
                ValidateStateYaml(problems, typeById, linesById, layerName,
                    spec, statesByName, infoById, anyStateTransitions,
                    presentOptional);

            // Saídas espelhando a API: só Punch -> PunchEmpty única.
            List<long> exitToIds;
            statesByName.TryGetValue(exitToState ?? "",
                out exitToIds);
            foreach (var pair in statesByName)
            {
                if (!allowedNames.Contains(pair.Key)) continue;
                foreach (long stateId in pair.Value)
                {
                    List<long> outgoing = infoById[stateId].TransitionIds;
                    if (pair.Key != exitFromState)
                    {
                        if (outgoing.Count > 0)
                            problems.Add("YAML: estado " + pair.Key +
                                " com " + outgoing.Count +
                                " transição(ões) de saída na camada " +
                                layerName + " no controller salvo — " +
                                "só AnyState manda nesta camada");
                        continue;
                    }
                    YamlTransitionInfo exit = outgoing.Count == 1
                        ? ParseYamlTransition(outgoing[0], typeById,
                            linesById)
                        : null;
                    bool exitOk = exit != null &&
                        exit.Muted == false && exit.Solo == false &&
                        exit.IsExit == false &&
                        exit.Offset.HasValue && exit.Offset.Value == 0f &&
                        exit.InterruptionSource == 0 &&
                        exit.OrderedInterruption == true &&
                        exit.CanTransitionToSelf == false &&
                        exit.HasExitTime == true &&
                        exit.ExitTime.HasValue &&
                        exit.ExitTime.Value == k_PunchExitTime &&
                        exit.HasFixedDuration == true &&
                        exit.Duration.HasValue &&
                        exit.Duration.Value == k_PunchExitDuration &&
                        exit.DestinationStateMachineId == 0 &&
                        exitToIds != null &&
                        exitToIds.Contains(exit.DestinationStateId) &&
                        exit.Conditions.Count == 0;
                    if (!exitOk)
                        problems.Add("YAML: estado " + exitFromState +
                            " sem saída ÚNICA não-mutada/sem-solo/" +
                            "sem-isExit/offset-0/sem-interrupção por " +
                            "exit time exato " + k_PunchExitTime +
                            ", duração fixa exata " +
                            k_PunchExitDuration + " e " +
                            "sem condições p/ " + exitToState +
                            " na camada " + layerName + " no " +
                            "controller salvo");
                }
            }
        }

        private static void ValidateStateYaml(List<string> problems,
            Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById, string layerName,
            StateSpec spec, Dictionary<string, List<long>> statesByName,
            Dictionary<long, YamlStateInfo> infoById,
            List<YamlTransitionInfo> anyStateTransitions,
            HashSet<string> presentOptional)
        {
            List<long> candidates;
            if (!statesByName.TryGetValue(spec.Name, out candidates) ||
                candidates.Count == 0)
            {
                if (!spec.Optional)
                    problems.Add("YAML: estado " + spec.Name +
                        " ausente na camada " + layerName + " no " +
                        "controller salvo (estado órfão fora da SM " +
                        "não conta)");
                return;
            }
            if (candidates.Count > 1)
                problems.Add("YAML: estado " + spec.Name + " duplicado (" +
                    candidates.Count + "x) na camada " + layerName +
                    " no controller salvo");

            bool motionOk = false, speedOk = false, normalizedOk = false;
            bool anyStateOk = false;
            foreach (long candidateId in candidates)
            {
                YamlStateInfo info = infoById[candidateId];
                if (spec.MotionRequired
                        ? YamlMotionIsValid(info, spec, typeById, linesById)
                        : info.MotionId == 0)
                    motionOk = true;
                if (info.Speed.HasValue &&
                    info.Speed.Value == spec.Speed)
                    speedOk = true;
                if (info.WriteDefaultValues == 1 && info.Mirror == 0 &&
                    info.IkOnFeet == 0 &&
                    info.CycleOffset.HasValue &&
                    info.CycleOffset.Value == 0f &&
                    info.SpeedParameterActive == 0 &&
                    info.MirrorParameterActive == 0 &&
                    info.CycleOffsetParameterActive == 0 &&
                    info.TimeParameterActive == 0 &&
                    info.BehaviourCount == 0)
                    normalizedOk = true;
                if (!spec.AnyStateRequired ||
                    HasYamlAnyStateTo(anyStateTransitions, candidateId,
                        spec, presentOptional))
                    anyStateOk = true;
            }
            if (!motionOk)
                problems.Add(spec.MotionRequired
                    ? "YAML: estado " + spec.Name + " na camada " +
                      layerName + " sem motion válido no controller " +
                      "salvo " + (spec.BlendTree
                          ? "(BlendTree Simple1D por Speed, thresholds " +
                            "manuais 0/3/6,8, filhos clipe com " +
                            "m_TimeScale 1 sem mirror/cycleOffset, " +
                            "min/max sincronizados)"
                          : "(m_Motion {fileID: 0}/referência quebrada " +
                            "ou BlendTree no lugar do clipe)")
                    : "YAML: estado vazio " + spec.Name + " na camada " +
                      layerName + " tem motion no controller salvo — " +
                      "deveria ser pose vazia");
            if (!speedOk)
                problems.Add("YAML: estado " + spec.Name + " na camada " +
                    layerName + " com m_Speed ausente/!= " + spec.Speed +
                    " do setup no controller salvo (pose congelada, " +
                    "invertida ou no tempo errado)");
            if (!normalizedOk)
                problems.Add("YAML: estado " + spec.Name + " na camada " +
                    layerName + " fora da normalização do setup no " +
                    "controller salvo (m_WriteDefaultValues/m_Mirror/" +
                    "m_IKOnFeet/m_CycleOffset/parâmetros de estado/" +
                    "behaviour, ou campo ausente)");
            if (!anyStateOk)
                problems.Add("YAML: estado " + spec.Name +
                    " inalcançável ou divergente na camada " + layerName +
                    " no controller salvo: sem transição AnyState " +
                    "não-mutada/sem-solo/sem-isExit/offset-0/" +
                    "sem-interrupção/sem-self-transition/sem-exit-" +
                    "time, duração fixa exata " +
                    spec.AnyStateDuration + " e condições EXATAS [" +
                    DescribeConditions(ExpectedConditions(spec.Name,
                        presentOptional)) + "] p/ ele");
        }

        private static bool HasYamlAnyStateTo(
            List<YamlTransitionInfo> transitions, long destinationId,
            StateSpec spec, HashSet<string> presentOptional)
        {
            var expected = ExpectedConditions(spec.Name, presentOptional);
            foreach (YamlTransitionInfo transition in transitions)
            {
                if (transition.Muted != false || transition.Solo != false ||
                    transition.IsExit != false ||
                    !transition.Offset.HasValue ||
                    transition.Offset.Value != 0f ||
                    transition.InterruptionSource != 0 ||
                    transition.OrderedInterruption != true ||
                    transition.CanTransitionToSelf != false ||
                    transition.HasExitTime != false ||
                    !transition.ExitTime.HasValue ||
                    transition.ExitTime.Value != 0f ||
                    transition.HasFixedDuration != true ||
                    !transition.Duration.HasValue ||
                    transition.Duration.Value != spec.AnyStateDuration ||
                    transition.DestinationStateMachineId != 0 ||
                    transition.DestinationStateId != destinationId ||
                    transition.Conditions.Count != expected.Count)
                    continue;
                bool exact = true;
                foreach (var wanted in expected)
                {
                    int matches = 0;
                    foreach (var condition in transition.Conditions)
                        if (condition.Key == wanted.Key &&
                            condition.Value == wanted.Value)
                            matches++;
                    if (matches != 1) exact = false;
                }
                if (exact) return true;
            }
            return false;
        }

        // Percorre a SM (e sub-SMs, p/ diagnóstico — o gate reprova
        // sub-SM/entry/behaviour pelos contadores): m_ChildStates
        // (m_State), m_ChildStateMachines (m_StateMachine),
        // m_AnyStateTransitions, m_EntryTransitions,
        // m_StateMachineBehaviours e m_DefaultState (só o da SM raiz
        // é retornado). Estado órfão no arquivo, fora da SM da
        // camada, NÃO conta.
        private static long CollectYamlStates(long smId,
            Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById,
            List<long> stateIds, List<long> anyStateTransitionIds,
            HashSet<long> visited, List<string> problems, string layerName,
            out int entryTransitionCount, out int childSmCount,
            out int smBehaviourCount)
        {
            entryTransitionCount = 0;
            childSmCount = 0;
            smBehaviourCount = 0;
            List<string> doc;
            if (!visited.Add(smId) || !linesById.TryGetValue(smId, out doc))
                return 0;
            long defaultStateId = 0;
            int smTransitionCount = 0;
            string section = null;
            foreach (string line in doc)
            {
                string trimmed = line.Trim();
                if (line.StartsWith("  m_", StringComparison.Ordinal))
                    section = trimmed;
                if (trimmed.StartsWith("- {fileID:",
                        StringComparison.Ordinal) &&
                    (section == "m_AnyStateTransitions:" ||
                     section == "m_EntryTransitions:" ||
                     section == "m_StateMachineBehaviours:"))
                {
                    long refId = YamlFileId(trimmed);
                    if (refId == 0) continue;
                    if (section == "m_AnyStateTransitions:")
                        anyStateTransitionIds.Add(refId);
                    else if (section == "m_EntryTransitions:")
                        entryTransitionCount++;
                    else
                        smBehaviourCount++;
                }
                else if (trimmed.StartsWith("- {fileID:",
                             StringComparison.Ordinal) &&
                         section == "m_StateMachineTransitions:")
                {
                    // Transição de sub-SM (exit/entry de máquina
                    // aninhada): fora do grafo gerenciado. A API não
                    // lista órfãs sem sub-SM correspondente; o YAML
                    // pega. Dicionário vazio ("{}") não gera itens.
                    if (YamlFileId(trimmed) != 0) smTransitionCount++;
                }
                else if (trimmed.StartsWith("m_State:",
                             StringComparison.Ordinal))
                {
                    long stateId = YamlFileId(trimmed);
                    string stateType;
                    if (stateId != 0 &&
                        typeById.TryGetValue(stateId, out stateType) &&
                        stateType == "AnimatorState")
                    {
                        if (!stateIds.Contains(stateId))
                            stateIds.Add(stateId);
                    }
                    else
                        problems.Add("YAML: camada " + layerName +
                            " referencia estado fileID " + stateId +
                            " que não é AnimatorState no controller salvo");
                }
                else if (trimmed.StartsWith("m_StateMachine:",
                             StringComparison.Ordinal))
                {
                    long childId = YamlFileId(trimmed);
                    string childType;
                    if (childId != 0) childSmCount++;
                    if (childId != 0 &&
                        typeById.TryGetValue(childId, out childType) &&
                        childType == "AnimatorStateMachine")
                    {
                        int childEntry, childChild, childBehaviour;
                        CollectYamlStates(childId, typeById, linesById,
                            stateIds, anyStateTransitionIds, visited,
                            problems, layerName, out childEntry,
                            out childChild, out childBehaviour);
                        entryTransitionCount += childEntry;
                        childSmCount += childChild;
                        smBehaviourCount += childBehaviour;
                    }
                    else if (childId != 0)
                        problems.Add("YAML: camada " + layerName +
                            " referencia sub-state-machine fileID " +
                            childId + " inválida no controller salvo");
                }
                else if (trimmed.StartsWith("m_DefaultState:",
                             StringComparison.Ordinal))
                {
                    defaultStateId = YamlFileId(trimmed);
                }
            }
            if (smTransitionCount > 0)
                problems.Add("YAML: camada " + layerName + " com " +
                    smTransitionCount + " transição(ões) de " +
                    "sub-state-machine (m_StateMachineTransitions) " +
                    "no controller salvo — setup poda; desviaria do " +
                    "grafo gerenciado");
            return defaultStateId;
        }

        private static YamlStateInfo ParseYamlState(long stateId,
            Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById)
        {
            List<string> doc;
            string type;
            if (!linesById.TryGetValue(stateId, out doc) ||
                !typeById.TryGetValue(stateId, out type) ||
                type != "AnimatorState")
                return null;
            var info = new YamlStateInfo();
            string section = null;
            foreach (string line in doc)
            {
                string trimmed = line.Trim();
                if (line.StartsWith("  m_", StringComparison.Ordinal))
                    section = trimmed;
                if (trimmed.StartsWith("- {fileID:",
                        StringComparison.Ordinal) &&
                    (section == "m_Transitions:" ||
                     section == "m_StateMachineBehaviours:"))
                {
                    long refId = YamlFileId(trimmed);
                    if (refId == 0) continue;
                    if (section == "m_Transitions:")
                        info.TransitionIds.Add(refId);
                    else
                        info.BehaviourCount++;
                }
                else if (info.Name == null &&
                         trimmed.StartsWith("m_Name:",
                             StringComparison.Ordinal))
                    info.Name = YamlScalar(
                        trimmed.Substring("m_Name:".Length));
                else if (trimmed.StartsWith("m_Motion:",
                             StringComparison.Ordinal))
                {
                    info.MotionId = YamlFileId(trimmed);
                    info.MotionHasGuid = trimmed.Contains("guid:");
                }
                else if (trimmed.StartsWith("m_Speed:",
                             StringComparison.Ordinal))
                    info.Speed = YamlFloatField(trimmed, "m_Speed:");
                else if (trimmed.StartsWith("m_CycleOffset:",
                             StringComparison.Ordinal))
                    info.CycleOffset =
                        YamlFloatField(trimmed, "m_CycleOffset:");
                else if (trimmed.StartsWith("m_WriteDefaultValues:",
                             StringComparison.Ordinal))
                    info.WriteDefaultValues =
                        YamlIntField(trimmed, "m_WriteDefaultValues:");
                else if (trimmed.StartsWith("m_Mirror:",
                             StringComparison.Ordinal))
                    info.Mirror = YamlIntField(trimmed, "m_Mirror:");
                else if (trimmed.StartsWith("m_IKOnFeet:",
                             StringComparison.Ordinal))
                    info.IkOnFeet = YamlIntField(trimmed, "m_IKOnFeet:");
                else if (trimmed.StartsWith("m_SpeedParameterActive:",
                             StringComparison.Ordinal))
                    info.SpeedParameterActive = YamlIntField(trimmed,
                        "m_SpeedParameterActive:");
                else if (trimmed.StartsWith("m_MirrorParameterActive:",
                             StringComparison.Ordinal))
                    info.MirrorParameterActive = YamlIntField(trimmed,
                        "m_MirrorParameterActive:");
                else if (trimmed.StartsWith(
                             "m_CycleOffsetParameterActive:",
                             StringComparison.Ordinal))
                    info.CycleOffsetParameterActive = YamlIntField(
                        trimmed, "m_CycleOffsetParameterActive:");
                else if (trimmed.StartsWith("m_TimeParameterActive:",
                             StringComparison.Ordinal))
                    info.TimeParameterActive = YamlIntField(trimmed,
                        "m_TimeParameterActive:");
            }
            return info;
        }

        // "m_Campo: 1" -> true, ": 0" -> false, resto -> null.
        private static bool? YamlBoolField(string trimmed, string field)
        {
            string value = trimmed.Substring(field.Length).Trim();
            if (value == "1") return true;
            if (value == "0") return false;
            return null;
        }

        // "m_Campo: 1" -> 1; sem número parseável -> null (ausente).
        private static int? YamlIntField(string trimmed, string field)
        {
            int value;
            return int.TryParse(trimmed.Substring(field.Length).Trim(),
                out value) ? value : (int?)null;
        }

        private static float? YamlFloatField(string trimmed, string field)
        {
            float value;
            return float.TryParse(trimmed.Substring(field.Length).Trim(),
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out value) ? value : (float?)null;
        }

        private static YamlTransitionInfo ParseYamlTransition(
            long transitionId, Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById)
        {
            List<string> doc;
            string type;
            if (transitionId == 0 ||
                !linesById.TryGetValue(transitionId, out doc) ||
                !typeById.TryGetValue(transitionId, out type) ||
                type != "AnimatorStateTransition")
                return null;
            var info = new YamlTransitionInfo();
            int? pendingMode = null;
            foreach (string line in doc)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("- m_ConditionMode:",
                        StringComparison.Ordinal))
                {
                    int mode;
                    pendingMode = int.TryParse(trimmed.Substring(
                        "- m_ConditionMode:".Length).Trim(), out mode)
                        ? mode : (int?)null;
                }
                else if (pendingMode.HasValue &&
                         trimmed.StartsWith("m_ConditionEvent:",
                             StringComparison.Ordinal))
                {
                    info.Conditions.Add(new KeyValuePair<string, int>(
                        YamlScalar(trimmed.Substring(
                            "m_ConditionEvent:".Length)),
                        pendingMode.Value));
                    pendingMode = null;
                }
                else if (trimmed.StartsWith("m_DstStateMachine:",
                             StringComparison.Ordinal))
                    info.DestinationStateMachineId = YamlFileId(trimmed);
                else if (trimmed.StartsWith("m_DstState:",
                             StringComparison.Ordinal))
                    info.DestinationStateId = YamlFileId(trimmed);
                else if (trimmed.StartsWith("m_Solo:",
                             StringComparison.Ordinal))
                    info.Solo = YamlBoolField(trimmed, "m_Solo:");
                else if (trimmed.StartsWith("m_Mute:",
                             StringComparison.Ordinal))
                    info.Muted = YamlBoolField(trimmed, "m_Mute:");
                else if (trimmed.StartsWith("m_IsExit:",
                             StringComparison.Ordinal))
                    info.IsExit = YamlBoolField(trimmed, "m_IsExit:");
                else if (trimmed.StartsWith("m_CanTransitionToSelf:",
                             StringComparison.Ordinal))
                    info.CanTransitionToSelf =
                        YamlBoolField(trimmed, "m_CanTransitionToSelf:");
                else if (trimmed.StartsWith("m_HasExitTime:",
                             StringComparison.Ordinal))
                    info.HasExitTime =
                        YamlBoolField(trimmed, "m_HasExitTime:");
                else if (trimmed.StartsWith("m_HasFixedDuration:",
                             StringComparison.Ordinal))
                    info.HasFixedDuration =
                        YamlBoolField(trimmed, "m_HasFixedDuration:");
                else if (trimmed.StartsWith("m_TransitionDuration:",
                             StringComparison.Ordinal))
                    info.Duration =
                        YamlFloatField(trimmed, "m_TransitionDuration:");
                else if (trimmed.StartsWith("m_ExitTime:",
                             StringComparison.Ordinal))
                    info.ExitTime = YamlFloatField(trimmed, "m_ExitTime:");
                else if (trimmed.StartsWith("m_TransitionOffset:",
                             StringComparison.Ordinal))
                    info.Offset =
                        YamlFloatField(trimmed, "m_TransitionOffset:");
                else if (trimmed.StartsWith("m_InterruptionSource:",
                             StringComparison.Ordinal))
                    info.InterruptionSource =
                        YamlIntField(trimmed, "m_InterruptionSource:");
                else if (trimmed.StartsWith("m_OrderedInterruption:",
                             StringComparison.Ordinal))
                    info.OrderedInterruption = YamlBoolField(trimmed,
                        "m_OrderedInterruption:");
            }
            return info;
        }

        // Motion salvo válido, espelhando a API: estado de clipe exige
        // clipe (referência externa com guid — a leitura via API
        // confirma que resolve — ou documento AnimationClip);
        // HipCarry exige o BlendTree exato (Simple1D m_BlendType 0,
        // m_BlendParameter Speed, thresholds manuais 0/3/6,8, filhos
        // clipe com m_TimeScale 1). Referência sem guid e sem
        // documento no arquivo = quebrada.
        private static bool YamlMotionIsValid(YamlStateInfo state,
            StateSpec spec, Dictionary<long, string> typeById,
            Dictionary<long, List<string>> linesById)
        {
            if (state.MotionId == 0) return false;
            List<string> doc = null;
            string type = null;
            // inFile pelo tipo (linhas de AnimationClip não são
            // retidas — ver ValidateControllerYaml); doc só existe
            // p/ BlendTree, que é o único relido linha a linha.
            bool inFile = typeById.TryGetValue(state.MotionId, out type);
            linesById.TryGetValue(state.MotionId, out doc);
            if (!spec.BlendTree)
                return inFile ? type == "AnimationClip"
                              : state.MotionHasGuid;
            if (!inFile || type != "BlendTree" || doc == null)
                return false;

            bool inChildren = false;
            bool childrenOk = true;
            bool blendParameterOk = false;
            bool blendTypeOk = false;
            bool automaticOk = false;
            bool normalizedOk = false;
            float? minThreshold = null;
            float? maxThreshold = null;
            var thresholds = new List<float>();
            float? pendingTimeScale = null;
            float? pendingThreshold = null;
            float? pendingCycleOffset = null;
            int? pendingMirror = null;
            long pendingChildId = 0;
            bool pendingChildHasGuid = false;
            // Fecha um filho: clipe válido, timeScale 1, sem
            // mirror/cycleOffset, threshold presente (entra na
            // sequência conferida no fim).
            Func<bool> closeChild = () =>
            {
                if (pendingChildId == 0) return true;
                string childType;
                bool childInFile = typeById.TryGetValue(pendingChildId,
                    out childType);
                bool ok = pendingTimeScale.HasValue &&
                    pendingTimeScale.Value == 1f &&
                    pendingMirror == 0 &&
                    pendingCycleOffset.HasValue &&
                    pendingCycleOffset.Value == 0f &&
                    pendingThreshold.HasValue &&
                    (childInFile ? childType == "AnimationClip"
                                 : pendingChildHasGuid);
                if (pendingThreshold.HasValue)
                    thresholds.Add(pendingThreshold.Value);
                return ok;
            };
            foreach (string line in doc)
            {
                string trimmed = line.Trim();
                if (line.StartsWith("  m_", StringComparison.Ordinal))
                {
                    if (inChildren && trimmed != "m_Childs:" &&
                        pendingChildId != 0)
                    {
                        if (!closeChild()) childrenOk = false;
                        pendingChildId = 0;
                        pendingTimeScale = null;
                        pendingThreshold = null;
                        pendingCycleOffset = null;
                        pendingMirror = null;
                    }
                    inChildren = trimmed == "m_Childs:";
                }
                if (inChildren &&
                    trimmed.StartsWith("m_Motion:",
                        StringComparison.Ordinal))
                {
                    if (!closeChild()) childrenOk = false;
                    pendingChildId = YamlFileId(trimmed);
                    pendingChildHasGuid = trimmed.Contains("guid:");
                    pendingTimeScale = null;
                    pendingThreshold = null;
                    pendingCycleOffset = null;
                    pendingMirror = null;
                    if (pendingChildId == 0) childrenOk = false;
                }
                else if (inChildren &&
                         trimmed.StartsWith("m_Threshold:",
                             StringComparison.Ordinal))
                    pendingThreshold =
                        YamlFloatField(trimmed, "m_Threshold:");
                else if (inChildren &&
                         trimmed.StartsWith("m_TimeScale:",
                             StringComparison.Ordinal))
                    pendingTimeScale =
                        YamlFloatField(trimmed, "m_TimeScale:");
                else if (inChildren &&
                         trimmed.StartsWith("m_CycleOffset:",
                             StringComparison.Ordinal))
                    pendingCycleOffset =
                        YamlFloatField(trimmed, "m_CycleOffset:");
                else if (inChildren &&
                         trimmed.StartsWith("m_Mirror:",
                             StringComparison.Ordinal))
                    pendingMirror = YamlIntField(trimmed, "m_Mirror:");
                else if (trimmed.StartsWith("m_MinThreshold:",
                             StringComparison.Ordinal))
                    minThreshold =
                        YamlFloatField(trimmed, "m_MinThreshold:");
                else if (trimmed.StartsWith("m_MaxThreshold:",
                             StringComparison.Ordinal))
                    maxThreshold =
                        YamlFloatField(trimmed, "m_MaxThreshold:");
                else if (trimmed.StartsWith("m_NormalizedBlendValues:",
                             StringComparison.Ordinal))
                    normalizedOk = YamlIntField(trimmed,
                        "m_NormalizedBlendValues:") == 0;
                else if (trimmed.StartsWith("m_BlendParameter:",
                             StringComparison.Ordinal))
                    blendParameterOk = YamlScalar(trimmed.Substring(
                        "m_BlendParameter:".Length)) == "Speed";
                else if (trimmed.StartsWith("m_BlendType:",
                             StringComparison.Ordinal))
                    blendTypeOk =
                        YamlIntField(trimmed, "m_BlendType:") == 0;
                else if (trimmed.StartsWith("m_UseAutomaticThresholds:",
                             StringComparison.Ordinal))
                    automaticOk = YamlIntField(trimmed,
                        "m_UseAutomaticThresholds:") == 0;
            }
            if (!closeChild()) childrenOk = false;
            // Min/max dessincronizados dos filhos distorcem o
            // blend (controller salvo já teve max=1 com filhos
            // 0/3); setup sincroniza, gate exige sincronizado.
            return childrenOk && thresholds.Count > 0 &&
                CarryThresholdsOk(thresholds) && blendParameterOk &&
                blendTypeOk && automaticOk && normalizedOk &&
                minThreshold.HasValue && minThreshold.Value == 0f &&
                maxThreshold.HasValue &&
                maxThreshold.Value == thresholds[thresholds.Count - 1];
        }

        // "{fileID: -123, guid: ..., type: 2}" -> -123; sem fileID -> 0.
        private static long YamlFileId(string line)
        {
            Match m = Regex.Match(line, @"\{fileID:\s*(-?\d+)");
            long id;
            return m.Success && long.TryParse(m.Groups[1].Value, out id)
                ? id : 0;
        }

        // Valor escalar YAML simples, sem aspas envolventes.
        private static string YamlScalar(string value)
        {
            value = value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[value.Length - 1] == '"') ||
                 (value[0] == '\'' && value[value.Length - 1] == '\'')))
                value = value.Substring(1, value.Length - 2);
            return value;
        }

        // ------------------------------------------------------- memória

        // Entre etapas: devolve o que der antes do pico do build.
        // Best-effort: falha aqui nunca troca o resultado do pipeline.
        private static void FreeMemory()
        {
            try
            {
                EditorUtility.UnloadUnusedAssetsImmediate();
                GC.Collect();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MixamoPipeline] liberação de memória " +
                    "entre etapas falhou (seguindo): " + e.Message);
            }
        }

        // Antes do build (o pico de RAM do pipeline): versão forte do
        // FreeMemory, com MemAvailable logado antes/depois para o log
        // mostrar se a liberação adiantou. Best-effort de propósito:
        // falha aqui nunca aborta nem troca o exit code do build. SEM
        // SaveAssets: salvar o projeto inteiro aqui pagaria pico de
        // RAM e persistiria asset sujo de outra frente (inclusive um
        // controller quebrado) antes da revalidação do gate — import
        // e setup já persistem o que é deles. Quem chama revalida o
        // gate depois daqui, sobre o que ficou em disco.
        private static void FreeMemoryBeforeBuild()
        {
            LogMemAvailable("antes da liberação pré-build");
            try
            {
                // Duas passadas: descarrega assets e força GC
                // bloqueante/compactante; os finalizadores podem soltar
                // mais referências, então a 2ª passada recolhe o resto.
                for (int pass = 0; pass < 2; pass++)
                {
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced,
                               true, true);
                    GC.WaitForPendingFinalizers();
                }
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MixamoPipeline] liberação pré-build " +
                    "falhou (seguindo para o build): " + e.Message);
            }
            LogMemAvailable("depois da liberação pré-build");
        }

        private static void LogMemAvailable(string when)
        {
            long managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
            long kb;
            if (TryReadMemAvailableKb(out kb))
                Debug.Log("[MixamoPipeline] MemAvailable ~" + (kb / 1024) +
                    " MB (" + when + ", /proc/meminfo); heap gerenciado ~" +
                    managedMb + " MB.");
            else
                Debug.Log("[MixamoPipeline] MemAvailable indisponível (" +
                    when + ", sem /proc/meminfo legível); heap " +
                    "gerenciado ~" + managedMb + " MB.");
        }

        // MemAvailable do /proc/meminfo (Linux), em kB. Sem /proc
        // (ex.: Editor no Windows) ou formato inesperado: false.
        private static bool TryReadMemAvailableKb(out long kb)
        {
            kb = 0;
            try
            {
                // Streaming, para no MemAvailable: sem carregar o
                // meminfo inteiro p/ um número de log.
                using (var reader = new StreamReader("/proc/meminfo"))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (!line.StartsWith("MemAvailable:",
                                             StringComparison.Ordinal))
                            continue;
                        // "MemAvailable:   1234567 kB"
                        string[] parts = line.Split(new[] { ' ', '\t' },
                            StringSplitOptions.RemoveEmptyEntries);
                        return parts.Length >= 2 &&
                               long.TryParse(parts[1], out kb);
                    }
                }
            }
            catch
            {
                // Só não loga o valor; nunca é erro do pipeline.
            }
            return false;
        }
    }
}
