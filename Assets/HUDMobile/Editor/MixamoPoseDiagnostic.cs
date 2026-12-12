// DIAGNÓSTICO DE POSE MIXAMO (2026-12-12) — somente leitura.
//
// Sintoma no player: camada UpperBodyHip peso 1, estado HipCarry,
// clipe X_Bot_Rifle_Aiming_Idle_2_vj8i peso 1, mas os braços ficam
// para baixo ao lado do corpo (arma vertical na lateral), como se
// a camada não contribuísse pose nenhuma.
//
// Este script roda em batchmode/edit mode, SEM play mode e SEM
// salvar nada: instancia o prefab do jogador na cena aberta,
// força pesos/estados, avalia Animator.Update em passos e loga
// posições world dos ossos relativas à raiz do Animator. Como
// nenhum MonoBehaviour de runtime roda aqui (sem Awake/Update/
// LateUpdate, sem NetworkAnimator, sem HudHipCarryPose), o
// resultado isola Animator+controller+clipe+avatar+máscara de
// qualquer escritor pós-Animator do player.
//
// Fases:
//   BASE   bind pose (Rebind, sem Update) — referência T-pose.
//   A      UpperBodyHip=1 / UpperBody=0, Play HipCarry (Speed=0)
//          — reproduz o estado reportado pelo HudTestState.
//   B      UpperBody=1 / UpperBodyHip=0, IsAiming=true,
//          Play "Assault Rifle" — pose de mira do template,
//          referência de "retargeting funciona neste avatar".
//   C      igual a A, mas com a máscara da UpperBodyHip removida
//          num CLONE em memória do controller (asset intacto)
//          — isola máscara vs clipe/avatar.
//   D      igual a A, com RigBuilder(s) desativado(s) — isola
//          Animation Rigging (no edit mode o rig pode nem
//          avaliar; se A já vier certo, D é só confirmação).
//
// Leitura dos resultados (mãos relativas à raiz, personagem
// olhando +Z): braços para baixo = mãos y≈0,75–0,90 e z≈0;
// rifle carry/mira = mãos y≈1,05–1,35 e z≈0,2–0,45.
//   A certo + player errado  -> escritor pós-Animator em runtime
//      (rig/IK/código) ou Animator avaliado é outro (rede/culling).
//   A errado + C certo       -> máscara UpperBody.mask é a causa.
//   A errado + C errado + B certo -> clipe/avatar Mixamo não
//      retargeta neste avatar (ver logs avatar/clip isHuman*).
//   A errado + B errado      -> avatar do Animator/prefab é o
//      problema (template também não posa), não o Mixamo.
//
// Batchmode:
//   Unity -batchmode -nographics -projectPath <origem> \
//     -executeMethod Origem.HudMobile.Editor.MixamoPoseDiagnostic.Run \
//     -logFile -
// Exit code 0 = diagnóstico executou (pose certa ou errada é dado,
// não falha); 2 = não conseguiu executar (prefab/camada/clipe).
// Todos os logs têm prefixo [PoseDiag] p/ grep no log do batch.

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Origem.HudMobile.Editor
{
    public static class MixamoPoseDiagnostic
    {
        private const string PlayerPrefabPath =
            "Assets/Shooter/Prefabs/[BB] ShooterPlayer.prefab";
        private const string ArmaturePrefabPath =
            "Assets/Shooter/Prefabs/Armature_Shooter.prefab";
        private const string ControllerPath =
            "Assets/Shooter/Art/Animator/ShooterAnimator.controller";
        private const string MixamoClipFbxPath =
            "Assets/HUDMobile/Animations/Mixamo/" +
            "X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx";
        private const string TemplateModelFbxPath =
            "Assets/Core/Art/Models/Armature.fbx";

        private const string BaseLayerName = "Base Layer";
        private const string UpperBodyLayerName = "UpperBody";
        private const string HipLayerName = "UpperBodyHip";

        // 2 s em passos de 1/30: cobre transição/blend e passa de
        // um ciclo do clipe idle (93 frames) p/ pose estabilizar.
        private const int StepCount = 60;
        private const float StepDelta = 1f / 30f;

        private static readonly HumanBodyBones[] LoggedBones =
        {
            HumanBodyBones.Hips,
            HumanBodyBones.Head,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.RightLowerArm,
            HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperArm,
            HumanBodyBones.LeftLowerArm,
            HumanBodyBones.LeftHand,
        };

        [MenuItem("Origem/Mixamo/Diagnóstico de pose (HipCarry)")]
        public static void RunMenu() => Run();

        public static void Run()
        {
            int exitCode;
            try
            {
                exitCode = RunInternal() ? 0 : 2;
            }
            catch (Exception e)
            {
                Debug.LogError("[PoseDiag] FAIL exceção: " + e);
                exitCode = 2;
            }

            Debug.Log("[PoseDiag] DONE exitCode=" + exitCode);
            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }

        private static bool RunInternal()
        {
            LogAvatarAsset("templateModel", TemplateModelFbxPath);
            LogAvatarAsset("mixamoFbx", MixamoClipFbxPath);
            LogClipAsset(MixamoClipFbxPath);

            var controller =
                AssetDatabase.LoadAssetAtPath<AnimatorController>(
                    ControllerPath);
            if (controller == null)
            {
                Debug.LogError("[PoseDiag] FAIL controller não " +
                    "encontrado: " + ControllerPath);
                return false;
            }
            LogControllerLayers("asset", controller);

            GameObject instance = null;
            AnimatorController clone = null;
            try
            {
                instance = InstantiatePlayerPrefab(out string prefabPath);
                if (instance == null)
                    return false;
                Debug.Log("[PoseDiag] prefab=" + prefabPath +
                    " instance=" + instance.name);

                Animator animator = FindShooterAnimator(instance);
                if (animator == null)
                {
                    Debug.LogError("[PoseDiag] FAIL nenhum Animator " +
                        "com controller ShooterAnimator no prefab");
                    return false;
                }
                LogAnimator(animator);
                LogRigComponents(instance);

                int baseLayer = animator.GetLayerIndex(BaseLayerName);
                int upperLayer =
                    animator.GetLayerIndex(UpperBodyLayerName);
                int hipLayer = animator.GetLayerIndex(HipLayerName);
                Debug.Log("[PoseDiag] layers base=" + baseLayer +
                    " upperBody=" + upperLayer +
                    " upperBodyHip=" + hipLayer +
                    " layerCount=" + animator.layerCount);
                if (upperLayer < 0 || hipLayer < 0)
                {
                    Debug.LogError("[PoseDiag] FAIL camada " +
                        "UpperBody/UpperBodyHip ausente no Animator");
                    return false;
                }

                // Edit mode: sem isto o Animator pode ser culled
                // (cullingMode do FBX) e Update não escrever ossos.
                animator.enabled = true;
                animator.cullingMode =
                    AnimatorCullingMode.AlwaysAnimate;
                animator.updateMode = AnimatorUpdateMode.Normal;
                animator.speed = 1f;
                if (animator.gameObject != instance)
                    Debug.Log("[PoseDiag] animatorGO=" +
                        animator.gameObject.name +
                        " (raiz das posições relativas)");

                // BASE: bind pose, referência p/ comparar.
                animator.Rebind();
                LogPose("BASE-bindpose", animator);

                // A: estado reportado no player.
                RunPhase("A-HipCarry-masked", animator, baseLayer,
                    upperLayer, hipLayer,
                    hipWeight: 1f, upperWeight: 0f,
                    stateFullPath: HipLayerName + ".HipCarry",
                    stateLayer: hipLayer, isAiming: false);

                // B: pose de mira do template no mesmo avatar.
                RunPhase("B-TemplateAim", animator, baseLayer,
                    upperLayer, hipLayer,
                    hipWeight: 0f, upperWeight: 1f,
                    stateFullPath:
                        UpperBodyLayerName + ".Assault Rifle",
                    stateLayer: upperLayer, isAiming: true);

                // C: HipCarry sem máscara, num clone do controller.
                // O asset em disco NÃO é tocado nem salvo; o clone
                // morre no finally. Confere no fim que a máscara
                // do asset continua lá.
                clone = Object.Instantiate(controller);
                clone.name = controller.name + " (PoseDiag clone)";
                AnimatorControllerLayer[] layers = clone.layers;
                string removedMask = layers[hipLayer].avatarMask != null
                    ? layers[hipLayer].avatarMask.name : "<null>";
                layers[hipLayer].avatarMask = null;
                clone.layers = layers;
                animator.runtimeAnimatorController = clone;
                Debug.Log("[PoseDiag] fase C: máscara removida no " +
                    "clone (era " + removedMask + ")");
                RunPhase("C-HipCarry-noMask", animator, baseLayer,
                    upperLayer, hipLayer,
                    hipWeight: 1f, upperWeight: 0f,
                    stateFullPath: HipLayerName + ".HipCarry",
                    stateLayer: hipLayer, isAiming: false);
                animator.runtimeAnimatorController = controller;
                LogControllerLayers("asset-apos-clone", controller);

                // D: HipCarry com máscara, RigBuilder desligado.
                List<MonoBehaviour> rigBuilders =
                    FindComponentsByTypeName(instance, "RigBuilder");
                foreach (MonoBehaviour rig in rigBuilders)
                    rig.enabled = false;
                Debug.Log("[PoseDiag] fase D: RigBuilders " +
                    "desativados=" + rigBuilders.Count);
                RunPhase("D-HipCarry-noRig", animator, baseLayer,
                    upperLayer, hipLayer,
                    hipWeight: 1f, upperWeight: 0f,
                    stateFullPath: HipLayerName + ".HipCarry",
                    stateLayer: hipLayer, isAiming: false);

                return true;
            }
            finally
            {
                if (instance != null)
                    Object.DestroyImmediate(instance);
                if (clone != null)
                    Object.DestroyImmediate(clone);
                // Nada foi salvo: sem SaveAssets/SaveScene aqui.
            }
        }

        private static void RunPhase(string phase, Animator animator,
            int baseLayer, int upperLayer, int hipLayer,
            float hipWeight, float upperWeight,
            string stateFullPath, int stateLayer, bool isAiming)
        {
            // Rebind zera parâmetros/pesos p/ defaults do
            // controller e volta os ossos ao bind pose: cada fase
            // parte do mesmo ponto, sem resíduo da anterior.
            animator.Rebind();
            SetParameterIfExists(animator, "Speed", 0f);
            SetParameterIfExists(animator, "MotionSpeed", 1f);
            SetParameterIfExists(animator, "Grounded", true);
            SetParameterIfExists(animator, "IsAiming", isAiming);
            SetParameterIfExists(animator, "HipUnarmed", false);
            SetParameterIfExists(animator, "HipFiring", false);
            SetParameterIfExists(animator, "HipReloading", false);
            SetParameterIfExists(animator, "HipPistol", false);
            SetParameterIfExists(animator, "HipCrouched", false);
            if (baseLayer >= 0)
                animator.SetLayerWeight(baseLayer, 1f);
            animator.SetLayerWeight(upperLayer, upperWeight);
            animator.SetLayerWeight(hipLayer, hipWeight);

            animator.Play(Animator.StringToHash(stateFullPath),
                stateLayer, 0f);
            animator.Update(0f);
            LogPhaseState(phase + " t=0", animator, upperLayer,
                hipLayer);
            LogPose(phase + " t=0", animator);

            for (int i = 1; i <= StepCount; i++)
            {
                animator.Update(StepDelta);
                if (i == StepCount / 2)
                {
                    LogPhaseState(phase + " t=mid", animator,
                        upperLayer, hipLayer);
                    LogPose(phase + " t=mid", animator);
                }
            }

            LogPhaseState(phase + " t=end", animator, upperLayer,
                hipLayer);
            LogPose(phase + " t=end", animator);
            LogVerdict(phase, animator);
        }

        private static void LogPhaseState(string label,
            Animator animator, int upperLayer, int hipLayer)
        {
            Debug.Log("[PoseDiag] " + label +
                " wUpper=" + F(animator.GetLayerWeight(upperLayer)) +
                " wHip=" + F(animator.GetLayerWeight(hipLayer)) +
                " stateUpper=" + StateName(animator, upperLayer) +
                " stateHip=" + StateName(animator, hipLayer) +
                " clipsUpper=" + ClipInfos(animator, upperLayer) +
                " clipsHip=" + ClipInfos(animator, hipLayer) +
                " IsAiming=" + SafeBool(animator, "IsAiming") +
                " Speed=" + SafeFloat(animator, "Speed"));
        }

        private static string StateName(Animator animator, int layer)
        {
            AnimatorStateInfo info =
                animator.GetCurrentAnimatorStateInfo(layer);
            // fullPathHash não devolve nome; testa os estados
            // conhecidos das duas camadas.
            string[] known =
            {
                "HipCarry", "HipEmpty", "HipFire", "HipReload",
                "HipCrouch", "HipPistolCarry", "Assault Rifle",
                "HandGun", "Shotgun", "Grenade Launcher", "Reload",
                "WeaponSwitch", "WallCollision",
                "No UpperBody Override",
            };
            foreach (string name in known)
            {
                if (info.IsName(name) ||
                    info.IsName(UpperBodyLayerName + "." + name) ||
                    info.IsName(HipLayerName + "." + name))
                    return name + "(norm=" +
                        F(info.normalizedTime) + ")";
            }
            return "hash" + info.fullPathHash +
                "(norm=" + F(info.normalizedTime) + ")";
        }

        private static string ClipInfos(Animator animator, int layer)
        {
            AnimatorClipInfo[] infos =
                animator.GetCurrentAnimatorClipInfo(layer);
            if (infos.Length == 0)
                return "[]";
            var parts = new List<string>();
            foreach (AnimatorClipInfo info in infos)
            {
                AnimationClip clip = info.clip;
                parts.Add((clip != null ? clip.name : "<null>") +
                    " w=" + F(info.weight) +
                    " human=" + (clip != null && clip.isHumanMotion) +
                    " len=" + (clip != null ? F(clip.length) : "?"));
            }
            return "[" + string.Join(", ", parts) + "]";
        }

        private static void LogPose(string label, Animator animator)
        {
            Transform root = animator.transform;
            var parts = new List<string>();
            foreach (HumanBodyBones bone in LoggedBones)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t == null)
                {
                    parts.Add(bone + "=<null>");
                    continue;
                }
                Vector3 rel = root.InverseTransformPoint(t.position);
                parts.Add(bone + "=" + V(rel) +
                    "(" + t.name + ")");
            }
            Debug.Log("[PoseDiag] POSE " + label + " " +
                string.Join(" ", parts));
        }

        private static void LogVerdict(string phase, Animator animator)
        {
            Transform root = animator.transform;
            Transform right = animator.GetBoneTransform(
                HumanBodyBones.RightHand);
            Transform left = animator.GetBoneTransform(
                HumanBodyBones.LeftHand);
            if (right == null || left == null)
            {
                Debug.Log("[PoseDiag] VERDICT " + phase +
                    " SEM-OSSOS (GetBoneTransform null: avatar " +
                    "não-human ou inválido)");
                return;
            }
            Vector3 r = root.InverseTransformPoint(right.position);
            Vector3 l = root.InverseTransformPoint(left.position);
            string verdict;
            if (r.z < 0.12f && l.z < 0.12f && r.y < 1.0f &&
                l.y < 1.0f)
                verdict = "BRACOS-PARA-BAIXO (reproduz o player)";
            else if (r.z > 0.18f && r.y > 1.05f)
                verdict = "ARMA-PARA-FRENTE (pose aplicada)";
            else
                verdict = "OUTRA-POSE (ver POSE acima)";
            Debug.Log("[PoseDiag] VERDICT " + phase + " " + verdict +
                " rightHandRel=" + V(r) + " leftHandRel=" + V(l));
        }

        private static GameObject InstantiatePlayerPrefab(
            out string usedPath)
        {
            // [BB] ShooterPlayer é o prefab spawnado em jogo (nesta
            // o Armature_Shooter com Animator+controller); se ele
            // não instanciar, cai p/ o Armature_Shooter direto.
            foreach (string path in
                new[] { PlayerPrefabPath, ArmaturePrefabPath })
            {
                var prefab =
                    AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    Debug.LogWarning("[PoseDiag] prefab não " +
                        "encontrado: " + path);
                    continue;
                }
                var instance = (GameObject)PrefabUtility
                    .InstantiatePrefab(prefab);
                if (instance != null)
                {
                    usedPath = path;
                    return instance;
                }
            }
            usedPath = null;
            Debug.LogError("[PoseDiag] FAIL nenhum prefab do " +
                "jogador instanciou");
            return null;
        }

        private static Animator FindShooterAnimator(GameObject root)
        {
            Animator fallback = null;
            foreach (Animator animator in
                root.GetComponentsInChildren<Animator>(true))
            {
                RuntimeAnimatorController rtc =
                    animator.runtimeAnimatorController;
                Debug.Log("[PoseDiag] animatorCandidato go=" +
                    animator.gameObject.name +
                    " controller=" +
                    (rtc != null ? rtc.name : "<null>") +
                    " avatar=" + (animator.avatar != null
                        ? animator.avatar.name : "<null>"));
                if (rtc != null && rtc.name == "ShooterAnimator")
                    return animator;
                if (fallback == null && rtc != null)
                    fallback = animator;
            }
            return fallback;
        }

        private static void LogAnimator(Animator animator)
        {
            Avatar avatar = animator.avatar;
            Debug.Log("[PoseDiag] animator go=" +
                animator.gameObject.name +
                " enabled=" + animator.enabled +
                " isHuman=" + animator.isHuman +
                " humanScale=" + F(animator.humanScale) +
                " applyRootMotion=" + animator.applyRootMotion +
                " cullingMode=" + animator.cullingMode +
                " updateMode=" + animator.updateMode +
                " controller=" +
                (animator.runtimeAnimatorController != null
                    ? animator.runtimeAnimatorController.name
                    : "<null>") +
                " avatar=" + (avatar != null
                    ? avatar.name +
                      " isHuman=" + avatar.isHuman +
                      " isValid=" + avatar.isValid
                    : "<null>"));
            var parameters = new List<string>();
            foreach (AnimatorControllerParameter p in
                animator.parameters)
                parameters.Add(p.name + ":" + p.type);
            Debug.Log("[PoseDiag] parameters=[" +
                string.Join(", ", parameters) + "]");
        }

        private static void LogControllerLayers(string label,
            AnimatorController controller)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                AnimatorControllerLayer layer = layers[i];
                Debug.Log("[PoseDiag] controller " + label +
                    " layer[" + i + "]=" + layer.name +
                    " defaultWeight=" + F(layer.defaultWeight) +
                    " blending=" + layer.blendingMode +
                    " ikPass=" + layer.iKPass +
                    " synced=" + layer.syncedLayerIndex +
                    " mask=" + (layer.avatarMask != null
                        ? layer.avatarMask.name : "<null>") +
                    " defaultState=" +
                    (layer.stateMachine != null &&
                     layer.stateMachine.defaultState != null
                        ? layer.stateMachine.defaultState.name
                        : "<null>"));
            }
        }

        private static void LogAvatarAsset(string label, string path)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            bool found = false;
            foreach (Object asset in assets)
            {
                if (asset is Avatar avatar)
                {
                    found = true;
                    Debug.Log("[PoseDiag] avatarAsset " + label +
                        " path=" + path + " name=" + avatar.name +
                        " isHuman=" + avatar.isHuman +
                        " isValid=" + avatar.isValid);
                }
            }
            if (!found)
                Debug.LogWarning("[PoseDiag] avatarAsset " + label +
                    " NENHUM Avatar em " + path +
                    " (subAssets=" + assets.Length + ")");
        }

        private static void LogClipAsset(string fbxPath)
        {
            Object[] assets =
                AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            bool found = false;
            foreach (Object asset in assets)
            {
                if (asset is AnimationClip clip &&
                    !clip.name.StartsWith("__preview__"))
                {
                    found = true;
                    Debug.Log("[PoseDiag] clipAsset path=" + fbxPath +
                        " name=" + clip.name +
                        " isHumanMotion=" + clip.isHumanMotion +
                        " empty=" + clip.empty +
                        " length=" + F(clip.length) +
                        " frameRate=" + F(clip.frameRate) +
                        " wrapMode=" + clip.wrapMode +
                        " legacy=" + clip.legacy);
                }
            }
            if (!found)
                Debug.LogWarning("[PoseDiag] clipAsset NENHUM " +
                    "AnimationClip em " + fbxPath);
        }

        // RigBuilder/Rig/constraints são do pacote Animation
        // Rigging; reflexão evita referência de assembly extra
        // neste script de diagnóstico.
        private static void LogRigComponents(GameObject root)
        {
            foreach (MonoBehaviour behaviour in
                root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null)
                    continue;
                string typeName = behaviour.GetType().Name;
                if (typeName != "RigBuilder" && typeName != "Rig" &&
                    !typeName.EndsWith("Constraint"))
                    continue;
                string weight = "?";
                PropertyInfo prop = behaviour.GetType()
                    .GetProperty("weight");
                if (prop != null)
                {
                    object value = prop.GetValue(behaviour, null);
                    if (value is float f)
                        weight = F(f);
                }
                Debug.Log("[PoseDiag] rigComponent go=" +
                    behaviour.gameObject.name + " type=" + typeName +
                    " enabled=" + behaviour.enabled +
                    " weight=" + weight);
            }
        }

        private static List<MonoBehaviour> FindComponentsByTypeName(
            GameObject root, string typeName)
        {
            var result = new List<MonoBehaviour>();
            foreach (MonoBehaviour behaviour in
                root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null &&
                    behaviour.GetType().Name == typeName)
                    result.Add(behaviour);
            }
            return result;
        }

        private static void SetParameterIfExists(Animator animator,
            string name, float value)
        {
            if (HasParameter(animator, name,
                    AnimatorControllerParameterType.Float))
                animator.SetFloat(name, value);
        }

        private static void SetParameterIfExists(Animator animator,
            string name, bool value)
        {
            if (HasParameter(animator, name,
                    AnimatorControllerParameterType.Bool))
                animator.SetBool(name, value);
        }

        private static bool HasParameter(Animator animator,
            string name, AnimatorControllerParameterType type)
        {
            foreach (AnimatorControllerParameter p in
                animator.parameters)
            {
                if (p.name == name && p.type == type)
                    return true;
            }
            return false;
        }

        private static string SafeBool(Animator animator, string name)
        {
            return HasParameter(animator, name,
                    AnimatorControllerParameterType.Bool)
                ? animator.GetBool(name).ToString()
                : "<ausente>";
        }

        private static string SafeFloat(Animator animator, string name)
        {
            return HasParameter(animator, name,
                    AnimatorControllerParameterType.Float)
                ? F(animator.GetFloat(name))
                : "<ausente>";
        }

        private static string F(float value) =>
            value.ToString("F3",
                System.Globalization.CultureInfo.InvariantCulture);

        private static string V(Vector3 v) =>
            "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")";
    }
}
