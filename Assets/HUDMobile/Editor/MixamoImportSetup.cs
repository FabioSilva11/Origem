// MIXAMO IMPORT (jogo origem) — preparo, 2026-12-11.
// Script de Editor PERMANENTE e MANUAL: nada aqui roda sozinho (sem
// AssetPostprocessor, sem InitializeOnLoad). Só age quando chamado pelo menu
// ou por -executeMethod, e só sobre os 17 FBX reais X_Bot_*.fbx em
// Assets/HUDMobile/Animations/Mixamo/ (nomes exatos na tabela abaixo;
// NAO renomear os arquivos).
//
// Uso no Editor:  menu Origem > Mixamo > 1 - Validar (dry-run, nao altera)
//                 menu Origem > Mixamo > 2 - Aplicar import settings
// Uso batchmode:  Unity -batchmode -nographics -quit -projectPath <origem> \
//                   -executeMethod Origem.HudMobile.Editor.MixamoImportSetup.Validate
//                 (idem com .Apply para aplicar; rodar Validate antes)
//                 Em batchmode o processo SEMPRE sai pelo script, sem
//                 depender do -quit: RESUMO com errors=0 e missing=0
//                 sai 0 (pending>0 sozinho nao e falha: e lote/espera,
//                 ler o RESUMO p/ saber se falta Apply); errors>0 ou
//                 missing>0 sai 1; rodada recusada (Play/compilando)
//                 ou abortada por excecao tambem sai 1, sem RESUMO.
//                 Chamada reentrante NAO sai: quem manda no codigo de
//                 saida e a rodada externa, que termina com o RESUMO
//                 dela (sair no meio abortaria o lote sem RESUMO).
//                 Nao encadear outro -executeMethod depois
//                 deste na mesma invocacao: a saida e imediata.
//                 UNICA excecao: invocado pelo MixamoPipeline
//                 (-executeMethod ...MixamoPipeline.Run, stage
//                 apply/all), este script NAO chama Exit em nenhum
//                 desfecho (RESUMO, recusa ou excecao — esta ultima
//                 relanca): quem manda no processo e o pipeline,
//                 que le o RESUMO capturado (pending>0 = lote
//                 parcial, nao sucesso) e segue p/ hip/build ou
//                 sai com o codigo dele. Exit aqui sairia "right
//                 away" no meio do pipeline — inclusive Exit(0)
//                 com pending=0, matando hip/build com cara de
//                 sucesso — sem depender de wantsToQuit cancelar.
// Apply em LOTES (RAM apertada): por padrao no maximo 4 reimports por
// rodada, mesmo sem variavel de ambiente — repetir o Apply (os JA-OK sao
// pulados sem reimport) ate o RESUMO sair pending=0. MIXAMO_APPLY_LIMIT=N
// muda o tamanho do lote; =0 e o unico jeito de liberar sem limite (so
// com RAM folgada); valor invalido/negativo cai p/ 4, nunca p/ sem limite.
//
// O que o Apply faz, por FBX conhecido:
//   Rig: Animation Type = Humanoid, Avatar Definition = Create From This
//        Model, autoGenerateAvatarMappingIfUnspecified ligado (sem ele,
//        humanDescription vazia nao gera mapeamento e o avatar nasce
//        invalido mesmo com o rig "certo") — avatar Humanoid PROPRIO de
//        cada FBX Mixamo, gerado do
//        esqueleto mixamorig:* contido nele. E esse avatar proprio que
//        habilita o retarget Mecanim (muscle space) para o personagem do
//        template, cujo Animator continua com o avatar de
//        Assets/Core/Art/Models/Armature.fbx (intocado aqui).
//        NUNCA Copy From Other Avatar num FBX Mixamo — nem do Armature.fbx,
//        nem de outro FBX Mixamo: esse modo so vale para clipes autorados
//        sobre o MESMO esqueleto (os clipes do template em
//        Assets/Shooter/Art/Animations/*.fbx.meta), que este script nao toca.
//        Compression Optimal / Resample Curves repetem o padrao do template.
//   Model: Material Creation Mode = None (download "Without Skin").
//   Animation: Import Animation ligado, Resample Curves ligado,
//        Anim. Compression = Optimal; clipe nomeado como o arquivo
//        (sem extensao), Loop Time conforme a tabela abaixo, take e
//        faixa de frames integrais do FBX (takeName/firstFrame/
//        lastFrame conferidos contra defaultClipAnimations; vazio =
//        sem artefato importado, nao e JA-OK; clipe truncado ou de
//        outro take tambem nao) e wrapMode Default (Once/PingPong
//        contradiz o loop da tabela). Campos que mudam o clipe sem
//        mudar loop/bake tambem sao pinados (mirror, cycleOffset,
//        rotation/heightOffset, additive pose, loop legacy, events,
//        curves, maskType None + maskSource null (sem mascara:
//        bodyMask/transformMask serializados ficam irrelevantes);
//        no importer: globalScale/useFileUnits/
//        useFileScale, bakeAxisConversion, preserveHierarchy,
//        humanoidOversampling X1, optimizeGameObjects,
//        optimizeBones ligado,
//        removeConstantScaleCurves, motionNodeName vazio,
//        importAnimatedCustomProperties/importConstraints desligados,
//        erros de compressao 0.5, animationWrapMode Default,
//        extraExposedTransformPaths/extraUserProperties vazios,
//        generateAnimations, importVisibility, sortHierarchyByName,
//        userData/assetBundle vazios, referencedClips vazio (sem
//        clipe referenciado tipo modelo@clipe) e os escalares
//        padrao da humanDescription. Mapeamento human/skeleton
//        vazio (13 FBX, autoGenerate gera) ou populado EXATO
//        (52 pares/68 nomes, 4 FBX) sao validos; populado
//        divergente nao e JA-OK e o Apply limpa p/ regenerar.
//        Identidade pinada: GUID do .meta por arquivo e
//        internalID/localFileIdentifier do clipe gerado — meta
//        recriado com GUID novo quebra as referencias do
//        controller em silencio, entao vira ERRO explicito
//        (o Apply nao consegue restaurar GUID; e sem .meta ele
//        nem importa, p/ nao criar um .meta com GUID novo).
//        Apos o SaveAndReimport, a pos-condicao confere tambem os
//        sub-assets GERADOS (so representacoes/sub-assets, sem
//        carregar a hierarquia principal do FBX; Avatar
//        valido/humanoid e todo
//        AnimationClip com o nome do arquivo: nao-legacy,
//        humanMotion, localFileIdentifier esperado, duracao e
//        frameRate finitos > 0, wrapMode Default, sem events e os
//        AnimationClipSettings espelhando a spec, bake Y incluso):
//        settings certos com avatar/clipe quebrado nao viram
//        APLICADO. Essa conferencia de gerados e so no Apply
//        (carregar gerados no dry-run carregaria os 17 FBX e
//        poderia disparar import fora do lote); JA-OK no Validate
//        continua sendo so settings do .meta. No Apply, JA-OK de
//        settings tambem confere os gerados um a um (load + unload,
//        sem reimport se estiverem certos): gerado quebrado vira
//        reparo dentro do lote em vez de JA-OK eterno — sem isto,
//        um ERRO de gerados numa rodada viraria skipped/pending=0
//        falso na seguinte, pois o skip nunca reolhava o artefato.
//   Root motion: Bake Into Pose Rotation e Position XZ ligados nos 17,
//        Based Upon = Body Orientation / Center of Mass. Position Y:
//        Bake Into Pose ligado em 15 clipes, DESLIGADO nos 2 pulos
//        (Jump_Forward e Rifle_Jump_In_Place) — quem sobe o personagem
//        e a fisica do CharacterController (CoreMovement); com o Y
//        assado na pose, o corpo subiria na pose E pelo controller,
//        duplicando a altura do pulo. Sem bake Y, o deslocamento
//        vertical fica no root motion, que o prefab Armature_Shooter
//        descarta (ApplyRootMotion = 0), e so o controller move em Y.
//        O XZ continua assado tambem nos pulos: o avanco horizontal do
//        Jump_Forward nao arrasta o root; quem move em XZ e o
//        controller. Based Upon Position Y = Feet nos 17.
//        Conferir no preview depois (pes deslizando ou altura errada =
//        ajustar Based Upon Position Y p/ Original).
// Reversivel: sao so import settings (.meta); apagar o .meta do FBX ou
// Reimport volta ao padrao do Unity. Nao toca em controller, prefab,
// cena, esqueleto, arma nem em nenhuma animacao do template.
// Gates G0-G7 (MIXAMO-IMPORT.md) continuam obrigatorios e externos a este
// script: rodar Validate antes do Apply, e nenhum clipe entra em
// controller antes de todos os gates verdes (import != integracao).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Origem.HudMobile.Editor
{
    public static class MixamoImportSetup
    {
        private const string k_MixamoFolder = "Assets/HUDMobile/Animations/Mixamo";

        // Invariantes da tabela abaixo, conferidas em toda rodada
        // (ValidateTable): se alguem editar a tabela e quebrar uma
        // delas, o RESUMO sai com errors>=1 e o Apply NAO importa nada
        // (os pendentes continuam contados como pending).
        private const int k_ExpectedTotal = 17;
        private const int k_ExpectedLoopOn = 9;   // loop OFF = 17-9 = 8
        private const int k_ExpectedBakeYOff = 2; // so os 2 pulos
        // Lote padrao do Apply (ver cabecalho): pequeno de proposito —
        // cada SaveAndReimport de FBX com skin tem pico de RAM e a VM
        // ja sofreu OOM com rodadas longas. Nao subir sem medir.
        private const int k_DefaultApplyLimit = 4;

        // Spec de import por clipe: Loop Time + Bake Into Pose Position Y.
        // Bake Rotation e Bake Position XZ sao sempre ligados (constantes
        // em ApplyTo/PendingReasons), por isso nao entram na spec.
        private struct ClipSpec
        {
            public readonly bool LoopTime;
            public readonly bool BakeIntoPoseY;

            public ClipSpec(bool loopTime, bool bakeIntoPoseY)
            {
                LoopTime = loopTime;
                BakeIntoPoseY = bakeIntoPoseY;
            }
        }

        // Arquivo real na pasta (nome exato, NAO renomear) -> spec.
        // Loop ON (9): tiro continuo, mira idle, strafe, walk/run com
        // rifle (as duas variantes de cada), pistol idle/run.
        // Loop OFF (8): soco, parar de andar, reload (as duas variantes),
        // pulos e transicoes de agachar/levantar (tocam uma vez).
        // Bake Y ON em 15; OFF so nos 2 pulos (Jump_Forward e
        // Rifle_Jump_In_Place): a subida e da fisica do
        // CharacterController, nao da pose (ver cabecalho).
        private static readonly Dictionary<string, ClipSpec> k_ExpectedClips =
            new Dictionary<string, ClipSpec>
            {
                // Loop Time ON (9)
                { "X_Bot_Firing_Rifle_0_1ync.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Strafe_3_ozd1.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Walk_With_Rifle_8_0wu8.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Walk_With_Rifle__1__7_fhp8.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Rifle_Run_5_ejyp.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Rifle_Run__1__4_8k5m.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Pistol_Idle_16_61n5.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                { "X_Bot_Pistol_Run_15_bvp4.fbx", new ClipSpec(loopTime: true, bakeIntoPoseY: true) },
                // Loop Time OFF (8)
                { "X_Bot_Punching_Bag_1_as8r.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
                { "X_Bot_Stop_Walking_With_Rifle_6_8gbl.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
                { "X_Bot_Reload_10_wdqz.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
                { "X_Bot_Reload__1__9_tjh0.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
                { "X_Bot_Jump_Forward_11_5ac7.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: false) },
                { "X_Bot_Rifle_Jump_In_Place_12_5n1b.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: false) },
                { "X_Bot_Crouch_To_Standing_With_Rifle_13_7qlb.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
                { "X_Bot_Crouch_To_Stand_14_wsar.fbx", new ClipSpec(loopTime: false, bakeIntoPoseY: true) },
            };

        // Nomes EXATOS dos 9 loop ON (espelho da coluna LoopTime da
        // tabela acima), conferidos em ValidateTable: contagem sozinha
        // (9 ON x 8 OFF) deixaria trocar o loop entre dois clipes —
        // ex.: Firing_Rifle OFF e Punching_Bag ON, ou um pulo com
        // loop ON compensado por outro clipe OFF — mantendo loopOn=9
        // com a spec errada, sem missing/IGNORADO p/ denunciar (os
        // nomes continuam os mesmos). Editar a tabela exige editar
        // este conjunto junto, de proposito.
        private static readonly HashSet<string> k_ExpectedLoopOnNames =
            new HashSet<string>
            {
                "X_Bot_Firing_Rifle_0_1ync.fbx",
                "X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx",
                "X_Bot_Strafe_3_ozd1.fbx",
                "X_Bot_Walk_With_Rifle_8_0wu8.fbx",
                "X_Bot_Walk_With_Rifle__1__7_fhp8.fbx",
                "X_Bot_Rifle_Run_5_ejyp.fbx",
                "X_Bot_Rifle_Run__1__4_8k5m.fbx",
                "X_Bot_Pistol_Idle_16_61n5.fbx",
                "X_Bot_Pistol_Run_15_bvp4.fbx",
            };

        // Nomes EXATOS dos 17 arquivos (espelho das chaves da tabela),
        // conferidos em ValidateTable: sem este conjunto, os 6 clipes
        // loop OFF que nao sao pulos (soco, parar de andar, reload x2,
        // agachar x2) nao tem o nome pinado em lugar nenhum — renomear
        // arquivo E chave da tabela juntos manteria total=17,
        // loopON=9, bakeY_OFF=2, sem missing nem IGNORADO, e a spec
        // mudaria em silencio. Com o conjunto, qualquer desvio de nome
        // (renomear, trocar variante, sufixo novo do download) quebra
        // a tabela e o Apply nao importa nada ate corrigir os dois.
        private static readonly HashSet<string> k_ExpectedNames =
            new HashSet<string>
            {
                "X_Bot_Firing_Rifle_0_1ync.fbx",
                "X_Bot_Punching_Bag_1_as8r.fbx",
                "X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx",
                "X_Bot_Strafe_3_ozd1.fbx",
                "X_Bot_Rifle_Run__1__4_8k5m.fbx",
                "X_Bot_Rifle_Run_5_ejyp.fbx",
                "X_Bot_Stop_Walking_With_Rifle_6_8gbl.fbx",
                "X_Bot_Walk_With_Rifle__1__7_fhp8.fbx",
                "X_Bot_Walk_With_Rifle_8_0wu8.fbx",
                "X_Bot_Reload__1__9_tjh0.fbx",
                "X_Bot_Reload_10_wdqz.fbx",
                "X_Bot_Jump_Forward_11_5ac7.fbx",
                "X_Bot_Rifle_Jump_In_Place_12_5n1b.fbx",
                "X_Bot_Crouch_To_Standing_With_Rifle_13_7qlb.fbx",
                "X_Bot_Crouch_To_Stand_14_wsar.fbx",
                "X_Bot_Pistol_Run_15_bvp4.fbx",
                "X_Bot_Pistol_Idle_16_61n5.fbx",
            };

        // GUID EXATO do .meta de cada FBX: e a identidade que o
        // controller/prefabs referenciam (fileID+guid). .meta
        // apagado e recriado pelo Unity gera GUID novo e quebra
        // essas referencias sem mudar nenhum import setting —
        // sem este pin, o Validate diria JA-OK com o clipe
        // orfao. Conferido em PendingReasons (AssetPathToGUID,
        // sem carregar asset); divergente e ERRO explicito, pois
        // o Apply nao tem como restaurar o GUID (restaurar o
        // .meta do repositorio).
        private static readonly Dictionary<string, string>
            k_ExpectedGuids = new Dictionary<string, string>
            {
                { "X_Bot_Crouch_To_Stand_14_wsar.fbx", "242c0b0e42f9fe35e85bc4a5e557ded6" },
                { "X_Bot_Crouch_To_Standing_With_Rifle_13_7qlb.fbx", "378092b0d80a01424818fcb16e04e8d1" },
                { "X_Bot_Firing_Rifle_0_1ync.fbx", "ac2c0f43b164023fe82852cbf3426590" },
                { "X_Bot_Jump_Forward_11_5ac7.fbx", "4b9b7ae552e621ff2a510b892aff657f" },
                { "X_Bot_Pistol_Idle_16_61n5.fbx", "5e29f549d05a058f0a6a150e76efab0a" },
                { "X_Bot_Pistol_Run_15_bvp4.fbx", "f289a18cce43f15b984e218da607c2fa" },
                { "X_Bot_Punching_Bag_1_as8r.fbx", "d41520bb8a8c3ea4886064ad3a6b9826" },
                { "X_Bot_Reload_10_wdqz.fbx", "04e5be3b584af1ff3832460b54ab70c7" },
                { "X_Bot_Reload__1__9_tjh0.fbx", "bd2f7f59c675ec79da203260eb547b74" },
                { "X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx", "68b08abc3dc3a5f96bf16c573c385da5" },
                { "X_Bot_Rifle_Jump_In_Place_12_5n1b.fbx", "9b60cfd6d594c68879404469459332b6" },
                { "X_Bot_Rifle_Run_5_ejyp.fbx", "7433766e778abac09857d7abb4216e8c" },
                { "X_Bot_Rifle_Run__1__4_8k5m.fbx", "b1df4c714870d764fb1eff7114dd37fe" },
                { "X_Bot_Stop_Walking_With_Rifle_6_8gbl.fbx", "199cf6fdfd4b08179815a999eee0278e" },
                { "X_Bot_Strafe_3_ozd1.fbx", "4274aa1d665485f9494c02ad84f8d1c2" },
                { "X_Bot_Walk_With_Rifle_8_0wu8.fbx", "03170f94d9212ad39bc19f67639648e0" },
                { "X_Bot_Walk_With_Rifle__1__7_fhp8.fbx", "720e734c6c43c29ee87e8875059f86a7" },
            };

        // internalID do clipe nos 17 .meta = localFileIdentifier
        // do AnimationClip gerado, o fileID que o controller
        // referencia junto do GUID. Sem API publica p/ gravar
        // (ModelImporterClipAnimation nao expoe internalID);
        // conferido nos gerados via
        // TryGetGUIDAndLocalFileIdentifier. Divergente (meta
        // editado, fileIdsGeneration mudado) quebra a referencia
        // mesmo com nome/settings certos: ERRO explicito.
        private const long k_ExpectedClipLocalId = -203655887218126122L;

        // Mapeamento human EXATO esperado quando populado (52 pares
        // boneName->humanName, identicos nos 4 .meta populados; os
        // outros 13 tem human/skeleton vazios e dependem do
        // autoGenerateAvatarMappingIfUnspecified). Vazio e valido;
        // populado divergente (troca L/R, dedo trocado, osso a
        // mais/menos, limit modificado) NAO e JA-OK mesmo com
        // Avatar valido/humanoid, pois retargeta errado em
        // silencio. Reparo no Apply: limpar human/skeleton e
        // deixar o autoGenerate gerar de novo (caminho ja provado
        // pelos 13 vazios).
        private static readonly string[,] k_ExpectedHumanMap =
        {
            { "mixamorig:Hips", "Hips" },
            { "mixamorig:LeftUpLeg", "LeftUpperLeg" },
            { "mixamorig:RightUpLeg", "RightUpperLeg" },
            { "mixamorig:LeftLeg", "LeftLowerLeg" },
            { "mixamorig:RightLeg", "RightLowerLeg" },
            { "mixamorig:LeftFoot", "LeftFoot" },
            { "mixamorig:RightFoot", "RightFoot" },
            { "mixamorig:Spine", "Spine" },
            { "mixamorig:Spine1", "Chest" },
            { "mixamorig:Neck", "Neck" },
            { "mixamorig:Head", "Head" },
            { "mixamorig:LeftShoulder", "LeftShoulder" },
            { "mixamorig:RightShoulder", "RightShoulder" },
            { "mixamorig:LeftArm", "LeftUpperArm" },
            { "mixamorig:RightArm", "RightUpperArm" },
            { "mixamorig:LeftForeArm", "LeftLowerArm" },
            { "mixamorig:RightForeArm", "RightLowerArm" },
            { "mixamorig:LeftHand", "LeftHand" },
            { "mixamorig:RightHand", "RightHand" },
            { "mixamorig:LeftToeBase", "LeftToes" },
            { "mixamorig:RightToeBase", "RightToes" },
            { "mixamorig:LeftHandThumb1", "Left Thumb Proximal" },
            { "mixamorig:LeftHandThumb2", "Left Thumb Intermediate" },
            { "mixamorig:LeftHandThumb3", "Left Thumb Distal" },
            { "mixamorig:LeftHandIndex1", "Left Index Proximal" },
            { "mixamorig:LeftHandIndex2", "Left Index Intermediate" },
            { "mixamorig:LeftHandIndex3", "Left Index Distal" },
            { "mixamorig:LeftHandMiddle1", "Left Middle Proximal" },
            { "mixamorig:LeftHandMiddle2", "Left Middle Intermediate" },
            { "mixamorig:LeftHandMiddle3", "Left Middle Distal" },
            { "mixamorig:LeftHandRing1", "Left Ring Proximal" },
            { "mixamorig:LeftHandRing2", "Left Ring Intermediate" },
            { "mixamorig:LeftHandRing3", "Left Ring Distal" },
            { "mixamorig:LeftHandPinky1", "Left Little Proximal" },
            { "mixamorig:LeftHandPinky2", "Left Little Intermediate" },
            { "mixamorig:LeftHandPinky3", "Left Little Distal" },
            { "mixamorig:RightHandThumb1", "Right Thumb Proximal" },
            { "mixamorig:RightHandThumb2", "Right Thumb Intermediate" },
            { "mixamorig:RightHandThumb3", "Right Thumb Distal" },
            { "mixamorig:RightHandIndex1", "Right Index Proximal" },
            { "mixamorig:RightHandIndex2", "Right Index Intermediate" },
            { "mixamorig:RightHandIndex3", "Right Index Distal" },
            { "mixamorig:RightHandMiddle1", "Right Middle Proximal" },
            { "mixamorig:RightHandMiddle2", "Right Middle Intermediate" },
            { "mixamorig:RightHandMiddle3", "Right Middle Distal" },
            { "mixamorig:RightHandRing1", "Right Ring Proximal" },
            { "mixamorig:RightHandRing2", "Right Ring Intermediate" },
            { "mixamorig:RightHandRing3", "Right Ring Distal" },
            { "mixamorig:RightHandPinky1", "Right Little Proximal" },
            { "mixamorig:RightHandPinky2", "Right Little Intermediate" },
            { "mixamorig:RightHandPinky3", "Right Little Distal" },
            { "mixamorig:Spine2", "UpperChest" },
        };

        // Skeleton EXATO (68 nomes, nesta ordem) quando populado;
        // "{root}" = nome do arquivo sem extensao + "(Clone)" (a
        // raiz varia por FBX, o resto e identico nos 4 populados).
        // parentName e interno (sem API publica), entao o pai nao
        // e conferido; transforms tambem nao sao pinados (pose de
        // referencia varia por download), so finitude, escala > 0
        // e quaternion nao-nulo. Nome/ordem errados quebram o
        // avatar mesmo com o mapeamento human certo.
        private static readonly string[] k_ExpectedSkeletonNames =
        {
            "{root}",
            "Beta_Surface",
            "Beta_Joints",
            "mixamorig:Hips",
            "mixamorig:Spine",
            "mixamorig:Spine1",
            "mixamorig:Spine2",
            "mixamorig:Neck",
            "mixamorig:Head",
            "mixamorig:HeadTop_End",
            "mixamorig:RightShoulder",
            "mixamorig:RightArm",
            "mixamorig:RightForeArm",
            "mixamorig:RightHand",
            "mixamorig:RightHandThumb1",
            "mixamorig:RightHandThumb2",
            "mixamorig:RightHandThumb3",
            "mixamorig:RightHandThumb4",
            "mixamorig:RightHandIndex1",
            "mixamorig:RightHandIndex2",
            "mixamorig:RightHandIndex3",
            "mixamorig:RightHandIndex4",
            "mixamorig:RightHandMiddle1",
            "mixamorig:RightHandMiddle2",
            "mixamorig:RightHandMiddle3",
            "mixamorig:RightHandMiddle4",
            "mixamorig:RightHandRing1",
            "mixamorig:RightHandRing2",
            "mixamorig:RightHandRing3",
            "mixamorig:RightHandRing4",
            "mixamorig:RightHandPinky1",
            "mixamorig:RightHandPinky2",
            "mixamorig:RightHandPinky3",
            "mixamorig:RightHandPinky4",
            "mixamorig:LeftShoulder",
            "mixamorig:LeftArm",
            "mixamorig:LeftForeArm",
            "mixamorig:LeftHand",
            "mixamorig:LeftHandThumb1",
            "mixamorig:LeftHandThumb2",
            "mixamorig:LeftHandThumb3",
            "mixamorig:LeftHandThumb4",
            "mixamorig:LeftHandIndex1",
            "mixamorig:LeftHandIndex2",
            "mixamorig:LeftHandIndex3",
            "mixamorig:LeftHandIndex4",
            "mixamorig:LeftHandMiddle1",
            "mixamorig:LeftHandMiddle2",
            "mixamorig:LeftHandMiddle3",
            "mixamorig:LeftHandMiddle4",
            "mixamorig:LeftHandRing1",
            "mixamorig:LeftHandRing2",
            "mixamorig:LeftHandRing3",
            "mixamorig:LeftHandRing4",
            "mixamorig:LeftHandPinky1",
            "mixamorig:LeftHandPinky2",
            "mixamorig:LeftHandPinky3",
            "mixamorig:LeftHandPinky4",
            "mixamorig:RightUpLeg",
            "mixamorig:RightLeg",
            "mixamorig:RightFoot",
            "mixamorig:RightToeBase",
            "mixamorig:RightToe_End",
            "mixamorig:LeftUpLeg",
            "mixamorig:LeftLeg",
            "mixamorig:LeftFoot",
            "mixamorig:LeftToeBase",
            "mixamorig:LeftToe_End",
        };

        // Guarda de reentrancia: um SaveAndReimport pode disparar
        // callbacks de importacao; se algum deles (ou um clique duplo
        // enfileirado) chamar Validate/Apply no meio de uma rodada,
        // a segunda chamada e recusada em vez de intercalar reimports
        // e estourar o lote/RAM da primeira.
        private static bool s_Running;

        [MenuItem("Origem/Mixamo/1 - Validar (dry-run, nao altera)")]
        public static void Validate()
        {
            Run(apply: false);
        }

        [MenuItem("Origem/Mixamo/2 - Aplicar import settings")]
        public static void Apply()
        {
            // SEM AssetDatabase.Refresh() global: ele importaria tudo o
            // que estiver pendente no projeto inteiro (pico de RAM fora
            // do lote e fora do escopo). FBX da tabela com .meta mas
            // sem ModelImporter (nao importado) e importado um a um
            // dentro do Report, contando no limite da rodada, antes do
            // ApplyTo dele. Sem .meta NAO importa: criaria GUID novo
            // e cementaria a quebra das referencias (ERRO explicito,
            // restaurar o .meta do repositorio).
            Run(apply: true);
        }

        private static void Run(bool apply)
        {
            if (s_Running)
            {
                // Reentrancia: NUNCA sair daqui, nem em batchmode —
                // o Exit abortaria a rodada externa no meio do lote,
                // sem RESUMO e com codigo 1 mesmo se ela fosse bem.
                // So avisar; a rodada externa decide a saida no fim.
                Debug.LogWarning("[Mixamo] ja ha uma rodada em andamento; " +
                                 "chamada ignorada (esperar o RESUMO).");
                return;
            }
            // Reimport durante Play ou compilacao de scripts pode
            // recarregar dominio/cena no meio do lote; recusar e pedir
            // nova chamada em vez de importar pela metade.
            // isUpdating (so fora de batchmode): chamada vinda de
            // um AssetPostprocessor durante um import alheio
            // (s_Running ainda falso) leria importer no meio do
            // import e o Apply faria SaveAndReimport reentrante
            // dentro do import externo. Em batchmode nao recusar
            // por isUpdating: a entrada provada e o -executeMethod
            // apos a carga do projeto, e a reentrancia da propria
            // rodada ja e barrada pelo s_Running acima.
            if (EditorApplication.isPlayingOrWillChangePlaymode
                || EditorApplication.isCompiling
                || (!Application.isBatchMode
                    && EditorApplication.isUpdating))
            {
                Refuse("[Mixamo] Editor em Play, compilando ou " +
                       "importando; chamada ignorada (rodar parado, " +
                       "sem compilar/importar).");
                return;
            }
            s_Running = true;
            try
            {
                Report(apply);
            }
            catch (Exception e)
            {
                // Excecao fora dos trechos ja protegidos por arquivo
                // (tabela, ambiente, listagem) nao pode virar sucesso
                // falso: sem RESUMO, batchmode standalone sai 1; no
                // menu/pipeline, relanca (Console/pipeline decidem).
                // O log por
                // arquivo da rodada se perde no aborto (so sai no
                // fim), mas reimport ja concluido antes dele continua
                // aplicado: revalidar p/ saber o estado real.
                Debug.LogError("[Mixamo] rodada abortada (" +
                               e.GetType().Name + ": " + OneLine(e.Message) +
                               ") — sem RESUMO; revalidar antes de repetir.");
                if (OwnsBatchExit())
                {
                    EditorApplication.Exit(1);
                    return;
                }
                // Menu ou pipeline: relancar. No pipeline, a
                // excecao (sem RESUMO capturado) e o que faz ele
                // abortar com o codigo dele; Exit(1) aqui mataria
                // o processo antes dessa decisao.
                throw;
            }
            finally
            {
                s_Running = false;
            }
        }

        // Recusa de rodada: no menu e so aviso (rodar de novo); em
        // batchmode standalone tem de sair 1, senao a automacao le
        // sucesso sem nenhum RESUMO/validacao ter acontecido. Sob o
        // pipeline, so avisar e retornar: sem RESUMO capturado ele
        // aborta com o codigo dele (Exit aqui o atropelaria).
        private static void Refuse(string message)
        {
            Debug.LogWarning(message);
            if (OwnsBatchExit())
                EditorApplication.Exit(1);
        }

        // Este script manda no codigo de saida do processo? So em
        // batchmode standalone (-executeMethod direto p/ Validate/
        // Apply): no menu nunca sai, e sob o MixamoPipeline quem
        // sai e o pipeline, depois de ler o RESUMO e rodar (ou
        // abortar) hip/build. EditorApplication.Exit sai "right
        // away" e nao e garantido passar por wantsToQuit, entao o
        // blocker do pipeline nao e protecao suficiente: sem este
        // predicado, um Apply que resolve os pendentes (pending=0)
        // sairia 0 no meio do stage=all e hip/build nunca
        // rodariam, com o processo reportando sucesso.
        private static bool OwnsBatchExit()
        {
            return Application.isBatchMode && !InvokedByPipeline();
        }

        // O processo foi lancado p/ o pipeline? Mesmo criterio que
        // o MixamoPipeline usa p/ se reconhecer: o valor do
        // -executeMethod (forma com espaco ou "=") apontando p/
        // MixamoPipeline.Run. Batchmode nao tem menu, entao valor
        // do pipeline aqui so pode ser a etapa apply/all dele;
        // standalone aponta p/ este script e mantem o Exit.
        private static bool InvokedByPipeline()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string value = null;
                if (args[i] == "-executeMethod" && i + 1 < args.Length)
                    value = args[i + 1];
                else if (args[i].StartsWith("-executeMethod=",
                                            StringComparison.Ordinal))
                    value = args[i].Substring("-executeMethod=".Length);
                if (value != null
                    && (value == "Origem.HudMobile.Editor.MixamoPipeline.Run"
                        || value.EndsWith(".MixamoPipeline.Run",
                                          StringComparison.Ordinal)
                        || value == "MixamoPipeline.Run"))
                    return true;
            }
            return false;
        }

        private static void Report(bool apply)
        {
            string mode = apply ? "APLICAR" : "VALIDAR (dry-run)";
            var lines = new List<string> { "[Mixamo] " + mode + " — pasta " + k_MixamoFolder };

            lines.Add("[Mixamo] Regra de avatar: Humanoid + Create From This Model " +
                      "por FBX (avatar proprio; nunca Copy From Other Avatar). " +
                      "Gates G0-G7 de MIXAMO-IMPORT.md continuam obrigatorios.");

            int found = 0, missing = 0, changed = 0, errors = 0;
            int skipped = 0, pending = 0, attempts = 0;
            bool tableOk = ValidateTable(lines);
            if (!tableOk)
                errors++;
            // Limite de reimports por rodada (RAM apertada na VM: cada
            // SaveAndReimport de FBX com skin custa pico; rodadas curtas
            // com skip dos ja aplicados avancam sem OOM).
            // Ausente = k_DefaultApplyLimit (lote seguro tambem pelo
            // menu, sem depender de variavel de ambiente). =N muda o
            // lote; =0 EXPLICITO e o unico sem-limite. Valor invalido/
            // negativo NAO vira "sem limite" (typo nao pode liberar 17
            // reimports de uma vez): cai p/ o padrao e avisa.
            // O limite conta TENTATIVAS, nao so sucessos: um ERRO pos-
            // reimport tambem custou o pico de RAM da rodada, e o
            // ImportAsset de um FBX sem ModelImporter conta na mesma
            // tentativa. Irreparavel recusado antes de reimportar
            // (sem .meta, GUID divergente, referencedClips, takes
            // != 1/sem match) NAO conta: nao custou RAM e contar
            // travaria os reparaveis atras dele para sempre.
            // Lido tambem no dry-run so p/ a linha PROXIMO anunciar o
            // lote real do Apply seguinte (nao muda a contagem).
            int applyLimit = k_DefaultApplyLimit;
            string limitText = Environment.GetEnvironmentVariable(
                "MIXAMO_APPLY_LIMIT");
            if (!string.IsNullOrEmpty(limitText))
            {
                int parsed;
                // NumberStyles.None: so digitos. O TryParse padrao
                // aceita sinal e espacos ("+0", " 0 "), e um typo
                // desses viraria lote SEM limite sem ser o "=0"
                // explicito; "00"/"000" idem (parseiam 0 sem ser o
                // texto exato). Qualquer desvio cai p/ o padrao seguro.
                if (!int.TryParse(limitText, NumberStyles.None,
                                  CultureInfo.InvariantCulture, out parsed)
                    || (parsed == 0 && limitText != "0"))
                    lines.Add("[Mixamo] AVISO MIXAMO_APPLY_LIMIT='" +
                              limitText + "' invalido; usando " +
                              k_DefaultApplyLimit + " nesta rodada.");
                else
                    applyLimit = parsed;
            }
            // Teto no total da tabela: limite maior que 17 nao
            // importa nada a mais (so ha 17 arquivos), mas o log
            // tem de dizer o lote real, nao um numero digitado.
            if (applyLimit > k_ExpectedTotal)
            {
                lines.Add("[Mixamo] AVISO MIXAMO_APPLY_LIMIT=" +
                          applyLimit + " acima do total; teto em " +
                          k_ExpectedTotal + " nesta rodada.");
                applyLimit = k_ExpectedTotal;
            }
            if (apply)
                lines.Add(applyLimit > 0
                    ? "[Mixamo] Lote: max " + applyLimit +
                      " reimport(s) nesta rodada; repetir o Apply ate pending=0."
                    : "[Mixamo] AVISO lote SEM limite (MIXAMO_APPLY_LIMIT=0): " +
                      "todos os pendentes reimportam de uma vez (risco de OOM).");
            // Caminho em disco derivado de Application.dataPath (nao do
            // CWD do processo, que em batchmode nem sempre e a raiz do
            // projeto); o caminho de asset continua relativo a Assets/
            // para AssetImporter.GetAtPath.
            string diskFolder = Path.Combine(Application.dataPath,
                                             "HUDMobile/Animations/Mixamo");
            // Ordem alfabetica fixa (Ordinal): a ordem de iteracao de
            // Dictionary e detalhe de implementacao; o lote e o log do
            // Validate tem de ser reproduziveis entre rodadas/runtimes
            // p/ conferir pending arquivo a arquivo.
            var orderedNames = new List<string>(k_ExpectedClips.Keys);
            orderedNames.Sort(StringComparer.Ordinal);
            if (apply)
            {
                // Pendentes ANTES dos JA-OK no Apply (alfabetico
                // dentro de cada grupo): conferir os gerados de um
                // JA-OK carrega as representations do FBX (mesh +
                // avatar + clipe) e esse load NAO conta no lote,
                // que so limita reimports. Na ordem alfabetica pura
                // com skipped=15/pending=2, o Jump_Forward so
                // aplicaria depois de 3 loads de JA-OK e o
                // Rifle_Jump_In_Place depois de 9 — um OOM/falha
                // nessa conferencia abortaria a rodada sem RESUMO
                // e sem aplicar nenhum pendente, rodada apos
                // rodada. Aplicando os pendentes primeiro, o pior
                // caso vira "pendentes aplicados, conferencia dos
                // JA-OK p/ a proxima rodada" (pending=0 de
                // settings), nunca o contrario. A pre-leitura e o
                // mesmo PendingReasons do loop (so .meta, sem
                // carregar asset nem mutar); erro de leitura conta
                // como pendente p/ o loop principal registrar o
                // ERRO na ordem dos pendentes. Contagens e RESUMO
                // nao mudam; so a ordem das linhas no log do Apply.
                var pendingFirst = new List<string>();
                var alreadyOk = new List<string>();
                foreach (string fileName in orderedNames)
                {
                    bool isPending;
                    try
                    {
                        isPending = !File.Exists(
                                Path.Combine(diskFolder, fileName))
                            || PendingReasons(
                                k_MixamoFolder + "/" + fileName,
                                k_ExpectedClips[fileName]).Count > 0;
                    }
                    catch (Exception)
                    {
                        isPending = true;
                    }
                    if (isPending)
                        pendingFirst.Add(fileName);
                    else
                        alreadyOk.Add(fileName);
                }
                orderedNames = pendingFirst;
                orderedNames.AddRange(alreadyOk);
            }
            foreach (string fileName in orderedNames)
            {
                var expected = new KeyValuePair<string, ClipSpec>(
                    fileName, k_ExpectedClips[fileName]);
                ClipSpec spec = expected.Value;
                string specText = " (loop=" + spec.LoopTime +
                                  ", bakeRot=True, bakeXZ=True" +
                                  ", bakeY=" + spec.BakeIntoPoseY;
                string path = k_MixamoFolder + "/" + expected.Key;
                if (!File.Exists(Path.Combine(diskFolder, expected.Key)))
                {
                    missing++;
                    lines.Add("[Mixamo] FALTA  " + expected.Key);
                    continue;
                }
                found++;
                // Motivos do pending (vazio = ja aplicado). Lidos uma
                // vez por arquivo: e a mesma leitura que decide o skip
                // no Apply e o pending no dry-run, entao os dois modos
                // nunca discordam sobre o que falta.
                List<string> reasons;
                try
                {
                    reasons = PendingReasons(path, spec);
                }
                catch (Exception e)
                {
                    // Leitura de um FBX nao pode abortar a rodada nem
                    // engolir o RESUMO: conta erro e segue p/ o resto.
                    errors++;
                    lines.Add("[Mixamo] ERRO ao ler " + expected.Key +
                              " (" + e.GetType().Name + ": " + e.Message +
                              ") — ver Console.");
                    continue;
                }
                bool alreadyApplied = reasons.Count == 0;
                string reasonsText = alreadyApplied
                    ? ""
                    : " motivos: " + string.Join("; ", reasons);
                if (!apply)
                {
                    // Dry-run conta sem reimportar: PendingReasons so
                    // le o ModelImporter (.meta), sem Refresh nem
                    // SaveAndReimport. skipped = ja-aplicados (o Apply
                    // pularia), pending = a aplicar (o Apply importaria,
                    // em lotes); skipped+pending == found. Cada PENDENTE
                    // lista os campos divergentes (motivos) p/ conferir
                    // se o pending e o esperado antes de aplicar.
                    if (alreadyApplied)
                        skipped++;
                    else
                        pending++;
                    lines.Add("[Mixamo] " +
                              (alreadyApplied ? "JA-OK    " : "PENDENTE ") +
                              expected.Key + specText +
                              (alreadyApplied ? ", ja-aplicado" : ", pendente") +
                              ") " + DescribeCurrentRig(path) + reasonsText);
                    continue;
                }
                if (alreadyApplied && tableOk)
                {
                    // JA-OK de settings nao prova artefato: avatar/
                    // clipe gerado quebrado (ERRO de gerados numa
                    // rodada anterior, Library corrompida, troca de
                    // versao do Unity) seria pulado p/ sempre e o
                    // RESUMO sairia pending=0 falso. Conferir os
                    // gerados aqui, um arquivo por vez com unload
                    // (sem reimport se certos; nao conta no lote,
                    // que limita reimports). JA-OK implica takes
                    // importados (PendingReasons), entao o load nao
                    // dispara import fora do lote no caso normal.
                    // Gerado quebrado cai p/ o reparo abaixo,
                    // contando no lote como qualquer pendente.
                    List<string> generated;
                    try
                    {
                        generated = GeneratedAssetReasons(path, spec);
                    }
                    catch (Exception e)
                    {
                        errors++;
                        lines.Add("[Mixamo] ERRO ao conferir gerados de " +
                                  expected.Key + " (" + e.GetType().Name +
                                  ": " + e.Message + ") — ver Console.");
                        continue;
                    }
                    finally
                    {
                        UnloadGenerated();
                    }
                    if (generated.Count == 0)
                    {
                        skipped++;
                        lines.Add("[Mixamo] JA-OK    " + expected.Key +
                                  specText +
                                  ", sem reimport, gerados conferidos)");
                        continue;
                    }
                    reasons = generated.ConvertAll(
                        r => "gerado: " + r);
                    reasonsText = " motivos: " +
                                  string.Join("; ", reasons);
                }
                else if (alreadyApplied)
                {
                    // Tabela invalida: nao importar nada e nem
                    // carregar gerados; o ERRO TABELA ja conta no
                    // RESUMO e a saida batchmode e 1.
                    skipped++;
                    lines.Add("[Mixamo] JA-OK    " + expected.Key +
                              specText + ", sem reimport)");
                    continue;
                }
                if (!tableOk)
                {
                    // Tabela quebrada: nao importar nada nesta rodada.
                    pending++;
                    lines.Add("[Mixamo] PENDENTE " + expected.Key +
                              " (tabela invalida, ver ERRO acima; nada aplicado)" +
                              reasonsText);
                    continue;
                }
                if (!File.Exists(Path.Combine(diskFolder,
                                              expected.Key + ".meta")))
                {
                    // Sem .meta: importar criaria um .meta com GUID
                    // novo e cementaria a quebra das referencias
                    // (ver PendingReasons). Irreparavel pelo Apply,
                    // sem reimport e sem pico de RAM: ERRO explicito
                    // sem consumir o lote — consumir travaria os
                    // pendentes seguintes na ordem alfabetica atras
                    // de um arquivo que nenhuma rodada repara.
                    errors++;
                    lines.Add("[Mixamo] ERRO " + expected.Key +
                              " sem .meta (restaurar o .meta do " +
                              "repositorio; nada importado)" +
                              reasonsText);
                    continue;
                }
                // Irreparavel pelo Apply (GUID divergente,
                // referencedClips, takes != 1, takeName sem match,
                // sem clipes): o ApplyTo recusaria ANTES de mutar/
                // reimportar, sem pico de RAM — mesmo caso do sem
                // .meta acima. Contar no lote travaria os
                // reparaveis seguintes para sempre: com 4
                // irreparaveis antes dos 2 pulos na ordem dos
                // pendentes, toda rodada gastaria o lote neles,
                // os pulos nunca aplicariam e o pending nunca
                // zeraria, sem nenhum reimport ter acontecido.
                // ERRO explicito sem consumir o lote; o ApplyTo
                // mantem a mesma guarda (IrreparableReason) como
                // defesa, caso seja chamado sem passar por aqui.
                string irreparable;
                try
                {
                    irreparable = IrreparableReason(path);
                }
                catch (Exception e)
                {
                    errors++;
                    lines.Add("[Mixamo] ERRO ao ler " + expected.Key +
                              " (" + e.GetType().Name + ": " + e.Message +
                              ") — ver Console.");
                    continue;
                }
                if (irreparable != null)
                {
                    errors++;
                    lines.Add("[Mixamo] ERRO " + expected.Key +
                              " irreparavel pelo Apply (" +
                              irreparable + "; nada importado, sem " +
                              "consumir o lote)" + reasonsText);
                    continue;
                }
                if (applyLimit > 0 && attempts >= applyLimit)
                {
                    pending++;
                    lines.Add("[Mixamo] PENDENTE " + expected.Key +
                              " (limite do lote; rodar o Apply de novo)" +
                              reasonsText);
                    continue;
                }
                attempts++;
                try
                {
                    // Com .meta mas ainda sem ModelImporter (Library
                    // nova/incompleta, ou importer de outro tipo):
                    // importar so ele, sincrono,
                    // dentro desta tentativa do lote — nada de Refresh
                    // global (ver Apply). Sem isto, o
                    // ApplyTo retornaria false em toda rodada e o
                    // pending nunca zeraria, apesar de o motivo
                    // "sem ModelImporter" prometer import em lote.
                    // Depois o ApplyTo grava a spec e reimporta; sao
                    // 2 imports do mesmo arquivo, por isso contam
                    // como 1 tentativa e o lote padrao e pequeno.
                    if (AssetImporter.GetAtPath(path) as ModelImporter == null)
                        AssetDatabase.ImportAsset(
                            path, ImportAssetOptions.ForceSynchronousImport);
                    if (ApplyTo(path, spec))
                    {
                        changed++;
                        lines.Add("[Mixamo] APLICADO " + expected.Key +
                                  specText + ")" + reasonsText);
                    }
                    else
                    {
                        errors++;
                        lines.Add("[Mixamo] ERRO ao importar " + expected.Key +
                                  " — ver Console." + reasonsText);
                    }
                }
                catch (Exception e)
                {
                    // Uma excecao num FBX nao pode abortar o lote nem
                    // engolir o RESUMO: conta como erro e segue (os
                    // demais pendentes ficam p/ a proxima rodada).
                    errors++;
                    lines.Add("[Mixamo] ERRO ao importar " + expected.Key +
                              " (" + e.GetType().Name + ": " + e.Message +
                              ") — ver Console." + reasonsText);
                }
                finally
                {
                    // Devolve memoria entre reimports (pico menor),
                    // tambem no erro/excecao: o import que falhou
                    // tambem carregou o FBX.
                    UnloadGenerated();
                }
            }

            // FBX fora da tabela: relatar e NAO tocar (nao renomear nada;
            // conferir se entrou arquivo novo e atualizar a tabela).
            // Extensao comparada sem caixa: no Linux "*.fbx" nao pegaria
            // um ".FBX" solto na pasta e ele passaria despercebido.
            // Busca recursiva e comparacao pelo caminho RELATIVO: o
            // Unity importa subpastas tambem, e um FBX de mesmo nome
            // numa subpasta nao e o arquivo da tabela (na raiz).
            try
            {
                if (Directory.Exists(diskFolder))
                {
                    // Ordem fixa (Ordinal pelo caminho relativo):
                    // GetFiles devolve ordem do filesystem, que
                    // varia entre maquinas/rodadas e tornaria o
                    // log de IGNORADO nao reproduzivel.
                    var extraNames = new List<string>();
                    foreach (string file in Directory.GetFiles(
                                 diskFolder, "*", SearchOption.AllDirectories))
                    {
                        if (!string.Equals(Path.GetExtension(file), ".fbx",
                                           StringComparison.OrdinalIgnoreCase))
                            continue;
                        extraNames.Add(file.Substring(diskFolder.Length)
                            .TrimStart(Path.DirectorySeparatorChar,
                                       Path.AltDirectorySeparatorChar));
                    }
                    extraNames.Sort(StringComparer.Ordinal);
                    foreach (string name in extraNames)
                    {
                        if (!k_ExpectedClips.ContainsKey(name))
                        {
                            // Conta no errors do RESUMO: so a linha
                            // IGNORADO passaria despercebida num grep
                            // do resumo batchmode, com a tabela velha.
                            errors++;
                            lines.Add("[Mixamo] IGNORADO (fora da tabela, nao tocado): " + name);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                errors++;
                lines.Add("[Mixamo] ERRO ao listar a pasta (" +
                          e.GetType().Name + ": " + e.Message + ").");
            }

            // Linha final contavel (grep no log batchmode), nos dois modos:
            // [Mixamo] RESUMO found=17 applied=0 skipped=13 pending=4 errors=0 missing=0 total=17 (dry-run, nada foi alterado)
            // No dry-run applied e sempre 0 e skipped/pending sao a
            // contagem ja-aplicados/a-aplicar (so settings); no Apply,
            // skipped = JA-OK de settings com gerados conferidos e
            // pending = adiados pelo MIXAMO_APPLY_LIMIT (inclui JA-OK
            // de settings com gerado quebrado aguardando reparo).
            // Invariantes (tabela valida, sem erro de leitura/extra):
            // found+missing == total=17; dry-run:
            // skipped+pending == found; Apply:
            // skipped+pending+applied+errors == found. Erro de
            // leitura conta em errors no lugar de skipped/pending, e
            // FBX fora da tabela soma +1 em errors por arquivo. Com a
            // tabela invalida errors ganha +1 (ERRO TABELA) e nada e
            // aplicado.
            lines.Add("[Mixamo] RESUMO found=" + found +
                      " applied=" + changed +
                      " skipped=" + skipped +
                      " pending=" + pending +
                      " errors=" + errors +
                      " missing=" + missing +
                      " total=" + k_ExpectedClips.Count +
                      (apply ? "" : " (dry-run, nada foi alterado)"));
            // Proximo passo explicito no proprio log: pending>0 sem
            // erro nem falta nao e falha, e lote/espera de Apply
            // (ex.: os 2 pulos com bakeY ainda ligado). Sem esta
            // linha, um RESUMO pending=2 parece erro em vez de
            // rodada seguinte. Com missing>0 o proximo passo e
            // repor o arquivo, nao aplicar: nao anunciar Apply.
            if (pending > 0 && errors == 0 && missing == 0)
                lines.Add(applyLimit > 0
                    ? "[Mixamo] PROXIMO: " +
                      (apply ? "rodar o Apply de novo" : "o Apply importa") +
                      " em lotes de ate " + applyLimit +
                      " por rodada (JA-OK pulados sem reimport); " +
                      "repetir ate pending=0 e revalidar."
                    : "[Mixamo] PROXIMO: MIXAMO_APPLY_LIMIT=0 (sem limite) " +
                      "importa os " + pending + " pendente(s) de uma vez " +
                      "(risco de OOM); repetir ate pending=0 e revalidar.");
            // Uma linha por entrada, sempre: texto vindo de fora
            // (valor da variavel de ambiente, nome de arquivo solto
            // na pasta, mensagem de excecao, nome de clipe/avatar)
            // pode conter quebra de linha e injetar um RESUMO falso
            // no log que a automacao le por grep. Achatar \r/\n de
            // cada linha preserva o RESUMO real como unica linha
            // contavel da rodada.
            Debug.Log(string.Join("\n", lines.ConvertAll(OneLine)));
            // Batchmode standalone: sair sempre pelo script, com o
            // codigo do RESUMO — sem isto, sucesso sem -quit
            // pendura o processo e erro/falta sem Exit le sucesso
            // falso. pending>0 sozinho NAO e falha (lote seguinte /
            // Validate esperado), por isso nao entra no codigo:
            // quem chama le o RESUMO p/ decidir repetir o Apply.
            // No menu, nunca sair; sob o pipeline, retornar sem
            // Exit p/ ele decidir pelo RESUMO capturado (pending>0
            // la e lote parcial e aborta, nao sucesso) e seguir
            // p/ hip/build quando pending=0.
            if (OwnsBatchExit())
                EditorApplication.Exit(errors > 0 || missing > 0 ? 1 : 0);
        }

        // Achata quebras de linha de texto externo antes de logar
        // (ver o Debug.Log final do Report): nenhuma entrada do log
        // pode virar duas linhas, senao um nome/mensagem com \n
        // injeta um RESUMO falso p/ quem le o log por grep.
        private static string OneLine(string text)
        {
            // Alem de \r/\n: \v, \f e os separadores Unicode
            // U+2028/U+2029 tambem quebram linha em leitores de log
            // e injetariam um RESUMO falso do mesmo jeito.
            return text == null
                ? ""
                : text.Replace('\r', ' ').Replace('\n', ' ')
                      .Replace('\v', ' ').Replace('\f', ' ')
                      .Replace('\u2028', ' ').Replace('\u2029', ' ');
        }

        // Devolve memoria entre arquivos (reimport ou conferencia de
        // gerados de JA-OK): pico de RAM de um FBX por vez, tambem
        // no erro/excecao. Protegido: uma excecao aqui nao pode
        // mascarar o resultado do arquivo nem abortar o lote/RESUMO.
        // Sem GC.Collect por arquivo: o peso e nativo (sub-assets
        // do FBX) e quem libera e o UnloadUnusedAssetsImmediate;
        // um GC full por JA-OK (15x por Apply) so adiciona hitch
        // no Editor sem baixar o pico de RAM.
        private static void UnloadGenerated()
        {
            try
            {
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            catch (Exception)
            {
                // Limpeza e best-effort; excecao no finally
                // mascararia o resultado do arquivo e abortaria
                // o RESUMO.
            }
        }

        // Confere as invariantes da tabela (17 nomes exatos de
        // k_ExpectedNames, loop ON exatamente nos 9 nomes de
        // k_ExpectedLoopOnNames — logo 8 OFF, pulos inclusos —,
        // bake Y OFF so nos 2 pulos).
        // Chave duplicada lancaria na inicializacao do Dictionary,
        // por isso aqui so contam-se os valores. Retorna false com linha
        // ERRO TABELA detalhando o desvio; quem chama soma errors e, no
        // Apply, nao importa nada.
        private static bool ValidateTable(List<string> lines)
        {
            int loopOn = 0, bakeYOff = 0;
            bool jumpForwardOff = false, rifleJumpOff = false;
            bool ok = true;
            foreach (KeyValuePair<string, ClipSpec> entry in k_ExpectedClips)
            {
                // Nome fora do conjunto exato: com os dois lados em 17
                // e chaves unicas no Dictionary, "toda chave esta no
                // conjunto" equivale a igualdade dos conjuntos.
                if (!k_ExpectedNames.Contains(entry.Key))
                    ok = false;
                if (entry.Value.LoopTime)
                    loopOn++;
                // Loop ON e exclusivo dos 9 nomes EXATOS, pelo mesmo
                // motivo dos pulos abaixo: trocar o loop entre dois
                // clipes mantem loopOn=9 e nenhum outro check
                // (missing/IGNORADO) denuncia, pois os nomes nao mudam.
                if (k_ExpectedLoopOnNames.Contains(entry.Key)
                    != entry.Value.LoopTime)
                    ok = false;
                if (!entry.Value.BakeIntoPoseY)
                {
                    bakeYOff++;
                    // Bake Y desligado e exclusivo dos 2 pulos EXATOS:
                    // qualquer outro clipe sem bake Y flutua/perde a
                    // altura, e um pulo com bake Y ligado duplica a
                    // subida do CharacterController. Contagem sozinha
                    // (ou "contem Jump") deixaria trocar um pulo por
                    // outro clipe mantendo bakeYOff=2.
                    if (entry.Key == "X_Bot_Jump_Forward_11_5ac7.fbx")
                        jumpForwardOff = true;
                    else if (entry.Key == "X_Bot_Rifle_Jump_In_Place_12_5n1b.fbx")
                        rifleJumpOff = true;
                    else
                        ok = false;
                }
                if (!entry.Key.StartsWith("X_Bot_", StringComparison.Ordinal)
                    || !entry.Key.EndsWith(".fbx", StringComparison.Ordinal))
                    ok = false;
            }
            // Tabela de GUIDs: mesmas 17 chaves, valores 32 hex
            // minusculos e unicos (GUID duplicado na tabela
            // esconderia um .meta trocado entre dois FBX).
            bool guidsOk = k_ExpectedGuids.Count == k_ExpectedTotal;
            var seenGuids = new HashSet<string>();
            foreach (KeyValuePair<string, string> entry in k_ExpectedGuids)
            {
                if (!k_ExpectedNames.Contains(entry.Key)
                    || entry.Value == null || entry.Value.Length != 32
                    || !seenGuids.Add(entry.Value))
                    guidsOk = false;
                else
                {
                    foreach (char ch in entry.Value)
                    {
                        if (!((ch >= '0' && ch <= '9')
                              || (ch >= 'a' && ch <= 'f')))
                            guidsOk = false;
                    }
                }
            }
            ok = ok && guidsOk
                 && jumpForwardOff && rifleJumpOff
                 && k_ExpectedClips.Count == k_ExpectedTotal
                 && k_ExpectedNames.Count == k_ExpectedTotal
                 && loopOn == k_ExpectedLoopOn
                 && k_ExpectedLoopOnNames.Count == k_ExpectedLoopOn
                 && bakeYOff == k_ExpectedBakeYOff;
            if (!ok)
                lines.Add("[Mixamo] ERRO TABELA total=" + k_ExpectedClips.Count +
                          " (esperado " + k_ExpectedTotal +
                          ", so nos nomes exatos de k_ExpectedNames)" +
                          " loopON=" + loopOn +
                          " (esperado " + k_ExpectedLoopOn +
                          ", so nos nomes de k_ExpectedLoopOnNames)" +
                          " bakeY_OFF=" + bakeYOff +
                          " (esperado " + k_ExpectedBakeYOff +
                          ", so nos pulos) — corrigir k_ExpectedClips/" +
                          "k_ExpectedGuids.");
            return ok;
        }

        // Dry-run (G3/G6): le o rig atual sem alterar nem importar nada e
        // sinaliza qualquer FBX fora da regra (ex.: Copy From Other Avatar
        // aplicado por versao antiga deste script ou na mao).
        private static string DescribeCurrentRig(string path)
        {
            // So diagnostico do dry-run: uma excecao aqui nao pode
            // derrubar a rodada depois de o arquivo ja ter sido contado.
            try
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                    return "[atual: sem ModelImporter — conferir no Editor]";
                bool ok = importer.animationType == ModelImporterAnimationType.Human
                          && importer.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel
                          && importer.sourceAvatar == null;
                return "[atual: type=" + importer.animationType +
                       ", avatarSetup=" + importer.avatarSetup +
                       ", sourceAvatar=" +
                       (importer.sourceAvatar == null ? "null" : importer.sourceAvatar.name) +
                       (ok ? "]" : "] <-- CORRIGIR p/ Humanoid + Create From This Model (G3)");
            }
            catch (Exception e)
            {
                return "[atual: erro ao ler (" + e.GetType().Name + ")]";
            }
        }

        // Campos que divergem da spec, um motivo por campo (vazio =
        // ja aplicado, o que permite pular o SaveAndReimport caro em
        // RAM em rodadas repetidas apos OOM no meio da lista).
        // Espelho exato do que ApplyTo grava (incl. bake
        // Y por clipe: um pulo com bake Y ligado NAO esta aplicado e
        // reimporta; um pulo ja com bake Y desligado e pulado). So le
        // o ModelImporter: seguro p/ o dry-run.
        private static List<string> PendingReasons(string path, ClipSpec spec)
        {
            var reasons = new List<string>();
            // Identidade ANTES do retorno por sem-ModelImporter:
            // GUID divergente = .meta recriado/trocado; settings
            // certos com GUID novo deixam o controller apontando
            // p/ um asset que nao existe mais. O Apply nao
            // restaura GUID (ver ApplyTo): ERRO explicito ate
            // restaurar o .meta do repositorio. Conferir so depois
            // do importer escondia o GUID justamente no caso sem
            // .meta/importer, e o pending prometia "o Apply importa
            // em lote" p/ um arquivo irreparavel — pior, importar
            // sem .meta CRIARIA um .meta com GUID novo, cementando
            // a quebra. Sem .meta em disco tambem e motivo proprio:
            // com o Editor aberto, importer/GUID em cache podem
            // continuar "certos" apos apagar o .meta, e o JA-OK
            // seria falso.
            string fileName = Path.GetFileName(path);
            string expectedGuid;
            bool guidMismatch = false;
            if (k_ExpectedGuids.TryGetValue(fileName, out expectedGuid))
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                guidMismatch = guid != expectedGuid;
                if (guidMismatch)
                    reasons.Add("guid=" + guid + " (esperado " +
                                expectedGuid + "; .meta recriado/trocado " +
                                "quebra as referencias do controller)");
            }
            bool metaMissing = !File.Exists(Path.Combine(
                Application.dataPath,
                path.Substring("Assets/".Length) + ".meta"));
            if (metaMissing)
                reasons.Add("sem .meta em disco (restaurar o .meta " +
                            "do repositorio; o Apply nao importa sem " +
                            ".meta, p/ nao criar GUID novo)");
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                reasons.Add("sem ModelImporter (nao importado; " +
                            (guidMismatch || metaMissing
                                ? "irreparavel sem restaurar o .meta)"
                                : "o Apply importa em lote)"));
                return reasons;
            }
            // Clipe referenciado (modelo@clipe.fbx): entraria como
            // sub-asset extra deste FBX sem passar pela tabela.
            // Getter string[] (sem carregar clipe), so leitura no
            // dry-run; o arquivo @ tambem cai no IGNORADO da
            // varredura da pasta. O Apply nao limpa isto (deriva
            // dos arquivos em disco): remover o @/referencia.
            string[] referenced = importer.referencedClips;
            if (referenced != null && referenced.Length > 0)
            {
                var sortedReferenced = new List<string>(referenced);
                sortedReferenced.Sort(StringComparer.Ordinal);
                reasons.Add("referencedClips=" +
                            string.Join(", ", sortedReferenced) +
                            " (esperado vazio)");
            }
            if (!string.IsNullOrEmpty(importer.userData)
                || !string.IsNullOrEmpty(importer.assetBundleName)
                || !string.IsNullOrEmpty(importer.assetBundleVariant))
                reasons.Add("userData/assetBundle nao vazios " +
                            "(esperado vazios; bundle arrastaria o " +
                            "FBX p/ o build)");
            if (importer.animationType != ModelImporterAnimationType.Human)
                reasons.Add("animationType=" + importer.animationType +
                            " (esperado Human)");
            if (importer.avatarSetup
                != ModelImporterAvatarSetup.CreateFromThisModel)
                reasons.Add("avatarSetup=" + importer.avatarSetup +
                            " (esperado CreateFromThisModel)");
            if (importer.sourceAvatar != null)
                reasons.Add("sourceAvatar=" + importer.sourceAvatar.name +
                            " (esperado null; nunca Copy From Other Avatar)");
            if (!importer.autoGenerateAvatarMappingIfUnspecified)
                reasons.Add("autoGenerateAvatarMappingIfUnspecified=off " +
                            "(esperado on; sem ele a humanDescription " +
                            "vazia nao gera o mapeamento do avatar)");
            if (importer.materialImportMode
                != ModelImporterMaterialImportMode.None)
                reasons.Add("materialImportMode=" +
                            importer.materialImportMode + " (esperado None)");
            if (!importer.importAnimation)
                reasons.Add("importAnimation=off (esperado on)");
            if (!importer.resampleCurves)
                reasons.Add("resampleCurves=off (esperado on)");
            if (importer.animationCompression
                != ModelImporterAnimationCompression.Optimal)
                reasons.Add("animationCompression=" +
                            importer.animationCompression +
                            " (esperado Optimal)");
            // Campos do importer que mudam avatar/clipe sem mudar
            // loop/bake: sem pinar, um ajuste manual (ou de outra
            // versao do script) passava como JA-OK p/ sempre.
            // Valores = padrao atual dos 17 .meta; o Apply grava os
            // mesmos (espelho em ApplyTo).
            if (importer.globalScale != 1f || !importer.useFileUnits
                || !importer.useFileScale)
                reasons.Add("globalScale=" + F(importer.globalScale) +
                            " useFileUnits=" + importer.useFileUnits +
                            " useFileScale=" + importer.useFileScale +
                            " (esperado 1/True/True)");
            if (importer.bakeAxisConversion
                || importer.preserveHierarchy)
                reasons.Add("bakeAxisConversion=" +
                            importer.bakeAxisConversion +
                            " preserveHierarchy=" +
                            importer.preserveHierarchy +
                            " (esperado False/False)");
            if (importer.humanoidOversampling
                != ModelImporterHumanoidOversampling.X1)
                reasons.Add("humanoidOversampling=" +
                            importer.humanoidOversampling +
                            " (esperado X1)");
            // optimizeBones ligado nos 17 .meta: desligado importa
            // tambem ossos sem vertice conectado (End bones etc.),
            // mudando hierarquia/esqueleto gerado sem mudar loop/
            // bake nem reprovar avatar/clipe gerados — sem pinar,
            // passava como JA-OK p/ sempre e o Apply nunca reparava.
            if (importer.optimizeGameObjects
                || !importer.optimizeBones
                || importer.removeConstantScaleCurves
                || importer.importAnimatedCustomProperties
                || importer.importConstraints)
                reasons.Add("optimizeGameObjects=" +
                            importer.optimizeGameObjects +
                            " optimizeBones=" +
                            importer.optimizeBones +
                            " removeConstantScaleCurves=" +
                            importer.removeConstantScaleCurves +
                            " importAnimatedCustomProperties=" +
                            importer.importAnimatedCustomProperties +
                            " importConstraints=" +
                            importer.importConstraints +
                            " (esperado False/True/False/False/False)");
            if (!string.IsNullOrEmpty(importer.motionNodeName))
                reasons.Add("motionNodeName=" + importer.motionNodeName +
                            " (esperado vazio)");
            if (importer.animationRotationError != 0.5f
                || importer.animationPositionError != 0.5f
                || importer.animationScaleError != 0.5f)
                reasons.Add("animationErrors=" +
                            F(importer.animationRotationError) + "/" +
                            F(importer.animationPositionError) + "/" +
                            F(importer.animationScaleError) +
                            " (esperado 0.5/0.5/0.5)");
            if (importer.animationWrapMode != WrapMode.Default)
                reasons.Add("animationWrapMode=" +
                            importer.animationWrapMode +
                            " (esperado Default)");
            // generateAnimations fora do padrao muda onde/como os
            // clipes sao gerados; importVisibility adiciona curvas
            // de visibilidade ao clipe; sortHierarchyByName muda a
            // ordem da hierarquia/esqueleto gerado. Valores =
            // uniformes nos 17 .meta (legacyGenerateAnimations: 4).
            if (importer.generateAnimations
                != ModelImporterGenerateAnimations.GenerateAnimations
                || !importer.importVisibility
                || !importer.sortHierarchyByName)
                reasons.Add("generateAnimations=" +
                            importer.generateAnimations +
                            " importVisibility=" +
                            importer.importVisibility +
                            " sortHierarchyByName=" +
                            importer.sortHierarchyByName +
                            " (esperado GenerateAnimations/True/True)");
            if ((importer.extraExposedTransformPaths != null
                 && importer.extraExposedTransformPaths.Length > 0)
                || (importer.extraUserProperties != null
                    && importer.extraUserProperties.Length > 0))
                reasons.Add("extraExposedTransformPaths/" +
                            "extraUserProperties nao vazios " +
                            "(esperado vazios)");
            // Escalares da humanDescription: twist/stretch/feetSpacing
            // mudam o muscle do avatar gerado. O mapeamento
            // human/skeleton e conferido logo abaixo: vazio (13
            // FBX, autoGenerate) ou populado exato (4 FBX); o
            // Avatar gerado valido/humanoid no Apply NAO prova
            // mapeamento populado errado (troca L/R continua
            // valido e retargeta torto).
            HumanDescription hd = importer.humanDescription;
            if (hd.upperArmTwist != 0.5f || hd.lowerArmTwist != 0.5f
                || hd.upperLegTwist != 0.5f || hd.lowerLegTwist != 0.5f
                || hd.armStretch != 0.05f || hd.legStretch != 0.05f
                || hd.feetSpacing != 0f || hd.hasTranslationDoF)
                reasons.Add("humanDescription escalares fora do " +
                            "padrao (twist=" + F(hd.upperArmTwist) + "/" +
                            F(hd.lowerArmTwist) + "/" + F(hd.upperLegTwist) +
                            "/" + F(hd.lowerLegTwist) + " stretch=" +
                            F(hd.armStretch) + "/" + F(hd.legStretch) +
                            " feetSpacing=" + F(hd.feetSpacing) +
                            " hasTranslationDoF=" +
                            hd.hasTranslationDoF +
                            "; esperado 0.5/0.5/0.5/0.5, 0.05/0.05, " +
                            "0, False)");
            reasons.AddRange(HumanMappingReasons(path, hd));
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length != 1)
            {
                reasons.Add("clips=" + (clips == null ? 0 : clips.Length) +
                            " (esperado 1)");
                return reasons;
            }
            ModelImporterClipAnimation clip = clips[0];
            string expectedName = Path.GetFileNameWithoutExtension(path);
            if (clip.name != expectedName)
                reasons.Add("clip.name=" + clip.name +
                            " (esperado " + expectedName + ")");
            // Take e faixa integral: sem isto, um clipe truncado
            // (lastFrame cortado no Inspector) ou apontando p/ um
            // take inexistente passava como JA-OK com todos os
            // outros campos certos, e o Apply nunca reparava.
            // defaultClipAnimations vazio = artefato ainda nao
            // importado (Library nova/incompleta): tambem nao e
            // JA-OK — settings certos sem artefato nao provam
            // avatar/clipe, e o Apply reimporta em lote (o ApplyTo
            // grava a spec do clipAnimations do .meta e o
            // SaveAndReimport gera o artefato; a pos-condicao de
            // gerados decide). Se o FBX nao tiver take nenhum, o
            // Apply conta ERRO a cada rodada em vez de pending=0
            // falso.
            ModelImporterClipAnimation[] takes =
                importer.defaultClipAnimations;
            if (takes == null || takes.Length == 0)
            {
                reasons.Add("sem takes/artefato importado " +
                            "(defaultClipAnimations vazio; o Apply " +
                            "reimporta em lote)");
            }
            else
            {
                ModelImporterClipAnimation take = null;
                foreach (ModelImporterClipAnimation candidate in takes)
                {
                    if (candidate.takeName == clip.takeName)
                    {
                        take = candidate;
                        break;
                    }
                }
                if (take == null)
                {
                    var takeNames = new List<string>();
                    foreach (ModelImporterClipAnimation candidate in takes)
                        takeNames.Add(candidate.takeName);
                    takeNames.Sort(StringComparer.Ordinal);
                    reasons.Add("takeName=" + clip.takeName +
                                " (esperado um dos takes do FBX: " +
                                string.Join(", ", takeNames) + ")");
                }
                else if (clip.firstFrame != take.firstFrame
                         || clip.lastFrame != take.lastFrame)
                {
                    reasons.Add("frames=" + F(clip.firstFrame) + ".." +
                                F(clip.lastFrame) + " (esperado integral " +
                                F(take.firstFrame) + ".." + F(take.lastFrame) +
                                " do take " + take.takeName + ")");
                }
            }
            if (clip.wrapMode != WrapMode.Default)
                reasons.Add("wrapMode=" + clip.wrapMode +
                            " (esperado Default; Once/PingPong " +
                            "contradiz o loop da tabela)");
            if (clip.loopTime != spec.LoopTime)
                reasons.Add("loopTime=" + clip.loopTime +
                            " (esperado " + spec.LoopTime + ")");
            if (clip.loopPose != spec.LoopTime)
                reasons.Add("loopPose=" + clip.loopPose +
                            " (esperado " + spec.LoopTime + ")");
            if (!clip.lockRootRotation)
                reasons.Add("bakeRot=off (esperado on)");
            if (clip.keepOriginalOrientation)
                reasons.Add("basedUponRot=Original (esperado BodyOrientation)");
            if (clip.lockRootHeightY != spec.BakeIntoPoseY)
                reasons.Add("bakeY=" + clip.lockRootHeightY +
                            " (esperado " + spec.BakeIntoPoseY + ")");
            if (clip.keepOriginalPositionY || !clip.heightFromFeet)
                reasons.Add("basedUponY!=Feet (esperado Feet)");
            if (!clip.lockRootPositionXZ)
                reasons.Add("bakeXZ=off (esperado on)");
            if (clip.keepOriginalPositionXZ)
                reasons.Add("basedUponXZ=Original (esperado CenterOfMass)");
            // Campos do clipe que mudam a animacao sem mudar loop/
            // bake (mirror inverte esquerda/direita, cycleOffset
            // desloca a fase do loop, mascara corta parte do corpo,
            // events disparam callbacks): pinados no padrao dos 17
            // .meta, espelho em ApplyTo. maskType=None e o valor
            // serializado 3 dos 17 .meta (enum publico conferido:
            // CreateFromThisModel=0, CopyFromOther=1, None=3); com
            // None + maskSource null, bodyMask/transformMask
            // serializados (sem API publica) ficam irrelevantes —
            // nenhuma parte do corpo e mascarada.
            if (clip.mirror)
                reasons.Add("mirror=on (esperado off)");
            if (clip.cycleOffset != 0f || clip.rotationOffset != 0f
                || clip.heightOffset != 0f)
                reasons.Add("cycleOffset=" + F(clip.cycleOffset) +
                            " rotationOffset=" + F(clip.rotationOffset) +
                            " heightOffset=" + F(clip.heightOffset) +
                            " (esperado 0/0/0)");
            if (clip.hasAdditiveReferencePose
                || clip.additiveReferencePoseFrame != 0f)
                reasons.Add("hasAdditiveReferencePose=" +
                            clip.hasAdditiveReferencePose +
                            " additiveReferencePoseFrame=" +
                            F(clip.additiveReferencePoseFrame) +
                            " (esperado False/0)");
            if (clip.loop)
                reasons.Add("loop(legacy)=on (esperado off; quem " +
                            "manda e loopTime da tabela)");
            if (clip.events != null && clip.events.Length > 0)
                reasons.Add("events=" + clip.events.Length +
                            " (esperado 0)");
            if (clip.curves != null && clip.curves.Length > 0)
                reasons.Add("curves=" + clip.curves.Length +
                            " (esperado 0)");
            if (clip.maskType != ClipAnimationMaskType.None)
                reasons.Add("maskType=" + clip.maskType +
                            " (esperado None; mascara cortaria parte " +
                            "do corpo do clipe)");
            if (clip.maskSource != null)
                reasons.Add("maskSource=" + clip.maskSource.name +
                            " (esperado null)");
            return reasons;
        }

        // Mapeamento human/skeleton populado divergente (vazio =
        // autoGenerate, valido). Sem isto, um mapeamento editado
        // na mao (troca L/R, limit modificado, skeleton com nome/
        // ordem errados) passava como JA-OK p/ sempre: o Avatar
        // gerado continua valido/humanoid e o retarget sai torto
        // em silencio. O Apply repara limpando human/skeleton
        // (ver ApplyTo). Comparacao exata e ordem-sensivel: e o
        // que os 4 .meta populados tem, identicos entre si.
        private static List<string> HumanMappingReasons(
            string path, HumanDescription hd)
        {
            var reasons = new List<string>();
            HumanBone[] human = hd.human;
            if (human != null && human.Length > 0)
            {
                int expected = k_ExpectedHumanMap.GetLength(0);
                if (human.Length != expected)
                {
                    reasons.Add("humanDescription.human=" +
                                human.Length + " ossos (esperado " +
                                expected + " exatos ou vazio p/ " +
                                "autoGenerate)");
                }
                else
                {
                    for (int i = 0; i < expected; i++)
                    {
                        HumanBone bone = human[i];
                        if (bone.boneName != k_ExpectedHumanMap[i, 0]
                            || bone.humanName
                               != k_ExpectedHumanMap[i, 1])
                        {
                            reasons.Add(
                                "humanDescription.human[" + i + "]=" +
                                bone.boneName + "->" + bone.humanName +
                                " (esperado " +
                                k_ExpectedHumanMap[i, 0] + "->" +
                                k_ExpectedHumanMap[i, 1] + ")");
                            break;
                        }
                        // Limit modificado muda o muscle range do
                        // osso sem mudar o mapeamento; o padrao dos
                        // 4 populados e useDefaultValues (modified:
                        // 0 no .meta) com min/max/center/axisLength
                        // zerados.
                        HumanLimit limit = bone.limit;
                        if (!limit.useDefaultValues
                            || limit.min != Vector3.zero
                            || limit.max != Vector3.zero
                            || limit.center != Vector3.zero
                            || limit.axisLength != 0f)
                        {
                            reasons.Add(
                                "humanDescription.human[" + i +
                                "].limit modificado (esperado " +
                                "useDefaultValues, min/max/center/" +
                                "axisLength zerados)");
                            break;
                        }
                    }
                }
            }
            SkeletonBone[] skeleton = hd.skeleton;
            if (skeleton != null && skeleton.Length > 0)
            {
                string root = Path.GetFileNameWithoutExtension(path)
                              + "(Clone)";
                if (skeleton.Length != k_ExpectedSkeletonNames.Length)
                {
                    reasons.Add("humanDescription.skeleton=" +
                                skeleton.Length + " ossos (esperado " +
                                k_ExpectedSkeletonNames.Length +
                                " exatos ou vazio p/ autoGenerate)");
                }
                else
                {
                    for (int i = 0; i < skeleton.Length; i++)
                    {
                        SkeletonBone bone = skeleton[i];
                        string expectedName =
                            k_ExpectedSkeletonNames[i] == "{root}"
                                ? root
                                : k_ExpectedSkeletonNames[i];
                        if (bone.name != expectedName)
                        {
                            reasons.Add(
                                "humanDescription.skeleton[" + i +
                                "]=" + bone.name + " (esperado " +
                                expectedName + ")");
                            break;
                        }
                        // Transforms nao pinados (pose varia por
                        // download), mas NaN/infinito, escala
                        // nao-positiva ou quaternion nulo geram
                        // avatar quebrado/torto sem mudar nomes.
                        if (!IsFinite(bone.position)
                            || !IsFinite(bone.scale)
                            || bone.scale.x <= 0f
                            || bone.scale.y <= 0f
                            || bone.scale.z <= 0f
                            || !IsFinite(bone.rotation)
                            || bone.rotation.x == 0f
                               && bone.rotation.y == 0f
                               && bone.rotation.z == 0f
                               && bone.rotation.w == 0f)
                        {
                            reasons.Add(
                                "humanDescription.skeleton[" + i +
                                "] transform invalido (posicao/" +
                                "rotacao/escala nao finitos, escala " +
                                "<= 0 ou quaternion nulo)");
                            break;
                        }
                    }
                }
            }
            // Um lado populado e o outro vazio e estado parcial:
            // nao e o vazio do autoGenerate nem o populado exato
            // dos 4; o avatar sairia de uma mistura nao conferida.
            bool humanEmpty = human == null || human.Length == 0;
            bool skeletonEmpty = skeleton == null
                                 || skeleton.Length == 0;
            if (humanEmpty != skeletonEmpty)
                reasons.Add("humanDescription parcial (human " +
                            (humanEmpty ? "vazio" : "populado") +
                            ", skeleton " +
                            (skeletonEmpty ? "vazio" : "populado") +
                            "; esperado os dois vazios ou os dois " +
                            "populados exatos)");
            return reasons;
        }

        private static bool IsFinite(Vector3 v)
        {
            return IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
        }

        private static bool IsFinite(Quaternion q)
        {
            return IsFinite(q.x) && IsFinite(q.y)
                   && IsFinite(q.z) && IsFinite(q.w);
        }

        private static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        // Float no log sempre invariante: concatenar float usa a
        // cultura do processo (pt-BR escreve 1,5), e o log/RESUMO
        // tem de ser reproduzivel e grep-avel entre maquinas.
        private static string F(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        // Motivo pelo qual o Apply NAO consegue reparar este FBX
        // (null = reparavel, ou ainda sem ModelImporter — esse o
        // Report importa dentro da tentativa do lote). So leitura
        // do importer/GUID, sem mutar nem reimportar: e o que
        // permite ao Report registrar ERRO sem consumir o lote
        // (ver Report) e ao ApplyTo recusar antes de mutar.
        // Casos: GUID divergente (.meta recriado; restaurar o
        // .meta do repositorio — o Apply nao restaura GUID),
        // referencedClips nao vazio (remover o arquivo
        // modelo@clipe/referencia), nenhum clipe/take, mais de 1
        // take (nao aplicar so no primeiro: PendingReasons exige
        // exatamente 1 clipe e esse FBX nunca viraria JA-OK) e
        // takeName que nao casa com nenhum take havendo varios
        // (nao adivinhar qual e o clipe; com take unico, o
        // ApplyTo adota ele — download individual Mixamo).
        private static string IrreparableReason(string path)
        {
            string expectedGuid;
            if (k_ExpectedGuids.TryGetValue(Path.GetFileName(path),
                                            out expectedGuid)
                && AssetDatabase.AssetPathToGUID(path) != expectedGuid)
                return "guid=" + AssetDatabase.AssetPathToGUID(path) +
                       " (esperado " + expectedGuid + "; restaurar " +
                       "o .meta do repositorio, o Apply nao " +
                       "restaura GUID)";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
                return null;
            string[] referenced = importer.referencedClips;
            if (referenced != null && referenced.Length > 0)
                return "referencedClips=" +
                       string.Join(", ", referenced) +
                       " (esperado vazio; remover o clipe " +
                       "referenciado modelo@clipe da pasta)";
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0)
                return "sem clipes/takes no importer (conferir no " +
                       "Inspector)";
            if (clips.Length > 1)
                return "tem " + clips.Length + " takes; esperado 1 " +
                       "(download individual; conferir no Inspector)";
            ModelImporterClipAnimation[] takes =
                importer.defaultClipAnimations;
            if (takes != null && takes.Length > 1)
            {
                foreach (ModelImporterClipAnimation candidate in takes)
                {
                    if (candidate.takeName == clips[0].takeName)
                        return null;
                }
                return "takeName=" + clips[0].takeName +
                       " nao casa com nenhum dos " + takes.Length +
                       " takes do FBX (conferir no Inspector)";
            }
            return null;
        }

        private static bool ApplyTo(string path, ClipSpec spec)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
                return false;
            // Irreparavel: recusar ANTES de mutar/reimportar (nao
            // gastar reimport num FBX que a pos-condicao
            // reprovaria de qualquer jeito). O Report ja filtrou
            // sem consumir o lote; aqui e a defesa p/ chamada
            // direta. ERRO explicito na rodada, nada aplicado.
            string irreparable = IrreparableReason(path);
            if (irreparable != null)
            {
                Debug.LogWarning(OneLine(
                    "[Mixamo] " + path + " irreparavel pelo Apply (" +
                    irreparable + "). Nada aplicado."));
                return false;
            }

            // Validar os clipes ANTES de mutar o importer: sair no meio
            // com campos ja alterados em memoria (sem SaveAndReimport)
            // deixaria o Inspector mostrando uma spec que nao foi
            // gravada nem importada. IrreparableReason garante
            // exatamente 1 clipe (clipAnimations ou, vazio, o
            // defaultClipAnimations).
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;
            // Take de referencia p/ reparar takeName/faixa de frames
            // (espelho do PendingReasons), resolvido ANTES de mutar:
            // casa pelo takeName atual; se nao casa e o FBX tem um
            // unico take, adota ele (download individual Mixamo);
            // sem defaultClipAnimations disponivel, preserva o que
            // esta gravado e a pos-condicao de gerados decide.
            // (Nao casar havendo varios ja foi recusado acima.)
            ModelImporterClipAnimation take = null;
            ModelImporterClipAnimation[] takes =
                importer.defaultClipAnimations;
            if (takes != null && takes.Length > 0)
            {
                foreach (ModelImporterClipAnimation candidate in takes)
                {
                    if (candidate.takeName == clips[0].takeName)
                    {
                        take = candidate;
                        break;
                    }
                }
                if (take == null && takes.Length == 1)
                    take = takes[0];
            }

            // Rig — Humanoid com avatar PROPRIO deste FBX (Create From This
            // Model, do esqueleto mixamorig:* dele): e o que habilita o
            // retarget Mecanim para o avatar do Armature.fbx no Animator.
            // Limpar sourceAvatar remove referencia residual de um eventual
            // Copy From Other Avatar anterior; nunca apontar para o avatar
            // do template nem para o de outro FBX Mixamo.
            importer.animationType = ModelImporterAnimationType.Human;
            importer.sourceAvatar = null;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            // Sem isto, humanDescription vazia (padrao do download)
            // nao gera mapeamento e o avatar proprio nasce invalido,
            // mesmo com Humanoid + Create From This Model gravados.
            importer.autoGenerateAvatarMappingIfUnspecified = true;
            importer.humanoidOversampling =
                ModelImporterHumanoidOversampling.X1;
            // Escalares padrao da humanDescription. Mapeamento
            // human/skeleton vazio ou populado exato e preservado;
            // populado divergente/parcial e LIMPO p/ o
            // autoGenerateAvatarMappingIfUnspecified gerar de novo
            // no reimport (o estado vazio dos 13 FBX ja prova esse
            // caminho) — preservar mapeamento errado so porque
            // esta gravado manteria o retarget torto p/ sempre.
            HumanDescription hd = importer.humanDescription;
            if (HumanMappingReasons(path, hd).Count > 0)
            {
                hd.human = new HumanBone[0];
                hd.skeleton = new SkeletonBone[0];
            }
            hd.upperArmTwist = 0.5f;
            hd.lowerArmTwist = 0.5f;
            hd.upperLegTwist = 0.5f;
            hd.lowerLegTwist = 0.5f;
            hd.armStretch = 0.05f;
            hd.legStretch = 0.05f;
            hd.feetSpacing = 0f;
            hd.hasTranslationDoF = false;
            importer.humanDescription = hd;

            // Model — "Without Skin": sem malha util, sem material.
            // Escala/eixos pinados: globalScale ou conversao de eixo
            // fora do padrao mudam avatar e root motion em silencio.
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.globalScale = 1f;
            importer.useFileUnits = true;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = false;

            // Animation — mesmo padrao do template (compression Optimal).
            importer.importAnimation = true;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            importer.animationRotationError = 0.5f;
            importer.animationPositionError = 0.5f;
            importer.animationScaleError = 0.5f;
            importer.animationWrapMode = WrapMode.Default;
            importer.optimizeGameObjects = false;
            importer.optimizeBones = true;
            importer.removeConstantScaleCurves = false;
            importer.motionNodeName = "";
            importer.importAnimatedCustomProperties = false;
            importer.importConstraints = false;
            importer.extraExposedTransformPaths = new string[0];
            importer.extraUserProperties = new string[0];
            importer.generateAnimations =
                ModelImporterGenerateAnimations.GenerateAnimations;
            importer.importVisibility = true;
            importer.sortHierarchyByName = true;
            importer.userData = "";
            importer.SetAssetBundleNameAndVariant("", "");

            ModelImporterClipAnimation clip = clips[0];
            clip.name = Path.GetFileNameWithoutExtension(path);
            if (take != null)
            {
                // Faixa integral do take: repara clipe truncado ou
                // takeName errado que o PendingReasons denunciou.
                clip.takeName = take.takeName;
                clip.firstFrame = take.firstFrame;
                clip.lastFrame = take.lastFrame;
            }
            clip.wrapMode = WrapMode.Default;
            clip.loopTime = spec.LoopTime;
            clip.loopPose = spec.LoopTime;
            // Bake Into Pose (ApplyRootMotion = 0 no prefab): Rotation e
            // Position XZ sempre ligados; Position Y conforme a spec —
            // desligado nos 2 pulos p/ nao duplicar a subida da fisica
            // do CharacterController (ver cabecalho).
            clip.lockRootRotation = true;   // Bake Into Pose: Rotation
            clip.keepOriginalOrientation = false; // Based Upon: Body Orientation
            clip.lockRootHeightY = spec.BakeIntoPoseY; // Bake: Position Y
            clip.keepOriginalPositionY = false; // Based Upon: Feet (heightFromFeet)
            clip.heightFromFeet = true;
            clip.lockRootPositionXZ = true;    // Bake Into Pose: Position XZ
            clip.keepOriginalPositionXZ = false; // Based Upon: Center of Mass
            // Campos que mudam a animacao sem mudar loop/bake,
            // pinados no padrao (espelho do PendingReasons).
            clip.mirror = false;
            clip.cycleOffset = 0f;
            clip.rotationOffset = 0f;
            clip.heightOffset = 0f;
            clip.hasAdditiveReferencePose = false;
            clip.additiveReferencePoseFrame = 0f;
            clip.loop = false;
            clip.events = new AnimationEvent[0];
            clip.curves = new ClipAnimationInfoCurve[0];
            // Sem mascara: corpo inteiro importa (bodyMask/
            // transformMask serializados ficam irrelevantes).
            clip.maskType = ClipAnimationMaskType.None;
            clip.maskSource = null;
            clips[0] = clip;
            importer.clipAnimations = clips;

            try
            {
                importer.SaveAndReimport();
            }
            catch (Exception)
            {
                // O importer em memoria ja foi mutado acima; se o
                // SaveAndReimport falhar, ele continuaria mostrando a
                // spec nova sem ela estar no .meta, e um Validate na
                // mesma sessao diria JA-OK falso. Reimportar o asset
                // ressincroniza o importer com o .meta em disco (o
                // pending volta a ser verdade); best-effort, e a
                // excecao original e quem conta como ERRO da rodada.
                try
                {
                    AssetDatabase.ImportAsset(
                        path, ImportAssetOptions.ForceSynchronousImport);
                }
                catch (Exception)
                {
                    // Ressincronizar e best-effort; nao mascarar a
                    // excecao original do SaveAndReimport.
                }
                throw;
            }
            // Pos-condicao: o que ficou gravado tem de satisfazer o
            // mesmo PendingReasons vazio que pula a proxima rodada. Se o
            // Unity normalizou algum campo (ex.: sourceAvatar
            // repovoado), reportar ERRO agora em vez de APLICADO falso
            // seguido de pending infinito nas rodadas seguintes.
            List<string> remaining = PendingReasons(path, spec);
            if (remaining.Count > 0)
            {
                Debug.LogWarning(OneLine(
                    "[Mixamo] " + path + " reimportou mas " +
                    "nao ficou como a spec; motivos restantes: " +
                    string.Join("; ", remaining) +
                    " — conferir o .meta/Inspector antes de repetir."));
                return false;
            }
            // Settings certos nao garantem artefato certo: avatar
            // invalido (mapeamento que nao fechou) ou clipe gerado
            // ausente/sem humanMotion/com settings divergentes
            // passariam como APLICADO, quebrando o retarget em
            // silencio. Conferir os gerados agora, com o artefato
            // recem-importado (1 arquivo, dentro da tentativa do
            // lote; o finally do Report descarrega). Se falhar,
            // conta ERRO nesta rodada; o Validate seguinte mostra
            // JA-OK de settings (dry-run nao carrega gerados), mas
            // o Apply seguinte reconfere os gerados do JA-OK e
            // tenta reparar em lote — conferir antes de integrar.
            List<string> generated = GeneratedAssetReasons(path, spec);
            if (generated.Count > 0)
            {
                Debug.LogWarning(OneLine(
                    "[Mixamo] " + path + " reimportou com settings da " +
                    "spec, mas os sub-assets gerados nao conferem: " +
                    string.Join("; ", generated) +
                    " — conferir avatar/clipe no Inspector antes de " +
                    "integrar (Validate de settings nao pega isto)."));
                return false;
            }
            return true;
        }

        // Sub-assets gerados pelo import: avatar Humanoid proprio
        // valido e todo AnimationClip com o nome do arquivo,
        // nao-legacy, humanMotion, localFileIdentifier esperado
        // (internalID do .meta, fileID referenciado pelo
        // controller), duracao/frameRate finitos > 0 e
        // AnimationClipSettings espelhando a spec inteira (loop,
        // loopPose, bake rot/Y/XZ, basedUpon, mirror, offsets) —
        // conferir so loopTime deixava artefato velho (ex.: pulo
        // ainda com bake Y) passar como APLICADO/JA-OK. Chamado
        // pos-SaveAndReimport e nos JA-OK do Apply; nunca no
        // dry-run, onde carregar os FBX poderia disparar import
        // fora do lote/RAM. LoadAllAssetRepresentationsAtPath
        // (so sub-assets: Avatar/AnimationClip/mesh) em vez de
        // LoadAllAssetsAtPath: nao carrega a hierarquia
        // principal (GameObjects) do FBX, que esta conferencia
        // nao usa — pico menor por JA-OK conferido. Clipe de
        // preview (__preview__*) nao casa o nome exato e e
        // ignorado; duplicado com o nome exato nao mascara: todos
        // os nomeados tem de conferir.
        private static List<string> GeneratedAssetReasons(
            string path, ClipSpec spec)
        {
            var reasons = new List<string>();
            UnityEngine.Object[] assets =
                AssetDatabase.LoadAllAssetRepresentationsAtPath(path);
            if (assets == null || assets.Length == 0)
            {
                reasons.Add("sem sub-assets gerados (import nao " +
                            "produziu artefato)");
                return reasons;
            }
            string expectedName = Path.GetFileNameWithoutExtension(path);
            bool avatarOk = false;
            var namedClips = new List<AnimationClip>();
            foreach (UnityEngine.Object asset in assets)
            {
                var avatar = asset as Avatar;
                if (avatar != null && avatar.isValid && avatar.isHuman)
                    avatarOk = true;
                var clip = asset as AnimationClip;
                if (clip != null && clip.name == expectedName)
                    namedClips.Add(clip);
            }
            if (!avatarOk)
                reasons.Add("sem Avatar valido/humanoid gerado " +
                            "(mapeamento nao fechou; retarget nao roda)");
            if (namedClips.Count == 0)
            {
                reasons.Add("sem AnimationClip gerado chamado " +
                            expectedName);
                return reasons;
            }
            foreach (AnimationClip clip in namedClips)
            {
                if (clip.legacy)
                    reasons.Add("clipe gerado legacy (esperado " +
                                "Humanoid/Mecanim, nao legacy)");
                // Identidade do sub-asset: nome certo com fileID
                // errado e outro clipe p/ quem referencia
                // (controller guarda fileID+guid). Tambem pega
                // duplicado com o nome exato: so um pode ter o
                // localFileIdentifier esperado.
                string clipGuid;
                long clipLocalId;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                        clip, out clipGuid, out clipLocalId)
                    || clipLocalId != k_ExpectedClipLocalId
                    || clipGuid != AssetDatabase.AssetPathToGUID(path))
                    reasons.Add("clipe gerado fileID=" + clipLocalId +
                                " guid=" + clipGuid + " (esperado " +
                                k_ExpectedClipLocalId + " no guid " +
                                "deste FBX; internalID/.meta " +
                                "divergente quebra o controller)");
                if (!clip.isHumanMotion)
                    reasons.Add("clipe gerado nao e humanMotion " +
                                "(nao retargeta p/ o avatar do template)");
                // !(> 0) tambem pega NaN, que "<= 0" deixava passar.
                if (!(clip.length > 0f) || float.IsInfinity(clip.length))
                    reasons.Add("clipe gerado com duracao " +
                                F(clip.length) + " (esperado finito > 0)");
                if (!(clip.frameRate > 0f)
                    || float.IsInfinity(clip.frameRate))
                    reasons.Add("clipe gerado com frameRate " +
                                F(clip.frameRate) +
                                " (esperado finito > 0)");
                if (clip.wrapMode != WrapMode.Default)
                    reasons.Add("clipe gerado wrapMode=" + clip.wrapMode +
                                " (esperado Default)");
                if (clip.events != null && clip.events.Length > 0)
                    reasons.Add("clipe gerado events=" +
                                clip.events.Length + " (esperado 0)");
                AnimationClipSettings s =
                    AnimationUtility.GetAnimationClipSettings(clip);
                CheckGenerated(reasons, "loopTime",
                               s.loopTime, spec.LoopTime);
                CheckGenerated(reasons, "loopBlend(loopPose)",
                               s.loopBlend, spec.LoopTime);
                CheckGenerated(reasons, "loopBlendOrientation(bakeRot)",
                               s.loopBlendOrientation, true);
                CheckGenerated(reasons, "loopBlendPositionY(bakeY)",
                               s.loopBlendPositionY, spec.BakeIntoPoseY);
                CheckGenerated(reasons, "loopBlendPositionXZ(bakeXZ)",
                               s.loopBlendPositionXZ, true);
                CheckGenerated(reasons, "keepOriginalOrientation",
                               s.keepOriginalOrientation, false);
                CheckGenerated(reasons, "keepOriginalPositionY",
                               s.keepOriginalPositionY, false);
                CheckGenerated(reasons, "keepOriginalPositionXZ",
                               s.keepOriginalPositionXZ, false);
                CheckGenerated(reasons, "heightFromFeet",
                               s.heightFromFeet, true);
                CheckGenerated(reasons, "mirror", s.mirror, false);
                CheckGenerated(reasons, "hasAdditiveReferencePose",
                               s.hasAdditiveReferencePose, false);
                if (s.cycleOffset != 0f || s.orientationOffsetY != 0f
                    || s.level != 0f)
                    reasons.Add("clipe gerado cycleOffset=" +
                                F(s.cycleOffset) + " orientationOffsetY=" +
                                F(s.orientationOffsetY) + " level=" +
                                F(s.level) + " (esperado 0/0/0)");
            }
            return reasons;
        }

        private static void CheckGenerated(List<string> reasons,
                                           string field, bool actual,
                                           bool expected)
        {
            if (actual != expected)
                reasons.Add("clipe gerado " + field + "=" + actual +
                            " (esperado " + expected + ")");
        }
    }
}
