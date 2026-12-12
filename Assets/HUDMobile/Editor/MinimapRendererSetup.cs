// MINIMAP RENDERER SETUP (jogo origem) — script de Editor MANUAL e
// IDEMPOTENTE: nada aqui roda sozinho (sem InitializeOnLoad, sem
// AssetPostprocessor). Só age quando chamado pelo menu ou por
// -executeMethod.
//
// Uso no Editor:  menu Origem > Minimap > Setup Minimap Renderer (sem decal)
// Uso batchmode:  Unity -batchmode -nographics -quit -projectPath <origem> \
//                   -executeMethod Origem.HudMobile.Editor.MinimapRendererSetup.Setup
//                 (em batchmode, falha sai com código 1; sucesso depende
//                 do -quit, como nos demais scripts desta pasta)
//
// O que faz, e só isto:
//   1) Garante Assets/Core/Settings/Minimap_Renderer.asset, um
//      UniversalRendererData SEM DecalRendererFeature nem SSAO (nem
//      inativos). Se o asset não existe, cria um novo e mínimo: zero
//      renderer features (sem decal, sem SSAO), Forward+ como
//      PC_Renderer/Mobile_Renderer (m_RenderingMode: 2), mas SEM Native
//      Render Pass (m_UseNativeRenderPass: 0, ao contrário dos dois): é
//      o desenho do runtime (CounterMinimapModule também desliga no
//      clone) — a RT ortográfica pequena do minimapa não ganha nada com
//      RenderPass nativo e só herdaria essa superfície extra de falha.
//      E o mesmo postProcessData do
//      renderer padrão atual (só a referência é lida/copiada; o asset de
//      origem não é tocado). Se o asset já existe, só remove eventuais
//      DecalRendererFeature e ScreenSpaceAmbientOcclusion dele — as duas
//      que o runtime bloqueia, ativas ou não (lista + mapa + sub-asset,
//      inclusive sub-asset órfão fora da lista; feature que seja asset
//      externo ou sub-asset de OUTRO renderer só perde a referência,
//      nunca é destruída), remove slots nulos da lista (senão o
//      OnValidate da URP religaria um sub-asset órfão — possivelmente o
//      decal — no slot), ressincroniza o m_RendererFeatureMap com a
//      lista,
//      completa o postProcessData se estiver nulo e restaura o nome
//      interno "Minimap_Renderer" se tiver sido alterado (é por esse
//      nome, no índice 1, que o runtime reconhece o asset); qualquer
//      outro ajuste manual nele (rendering mode, máscaras, outras
//      features) é preservado.
//   2) Registra esse asset no índice 1 de m_RendererDataList dos dois
//      RPAssets (PC_RPAsset e Mobile_RPAsset), mantendo
//      m_DefaultRendererIndex = 0. O renderer do índice 0 (PC_Renderer /
//      Mobile_Renderer, com decal) não é alterado nem sai do lugar: quem
//      usa o índice 1 é só a câmera do minimapa
//      (CounterMinimapModule procura exatamente esse asset, pelo nome,
//      no índice 1 e sem decal/SSAO, na lista do pipeline ativo).
//
// Idempotência: rodar de novo com tudo já no lugar e limpo não escreve
// arquivo nenhum e só loga o estado. Asset que já estava dirty antes do
// setup (edição manual não salva, ou sobra de uma rodada que falhou no
// meio) é salvo mesmo sem mudança nova: sem isso a verificação em
// memória passaria com o disco desatualizado. Idem para a religação que
// o OnValidate da URP faz ao carregar o asset (slot nulo + sub-asset
// órfão: ValidateRendererFeatures preenche o slot e ressincroniza o
// mapa só em memória — o SetDirty dela é o sombreado de
// ScriptableRendererData, que só marca isInvalidated, nunca
// EditorUtility.SetDirty): em memória o asset já parece limpo, mas o
// disco continua com slot nulo + órfã, e sem comparar disco x memória
// o setup logaria OK sem nunca persistir a religação (o build leria o
// slot nulo). Divergência disco x memória na lista/mapa de features
// (ou nome/mode/native render pass/postProcessData) — ou formato em
// disco que não dá para conferir (binário etc.) — força o save do
// Minimap_Renderer; divergência provada na lista/default de um RPAsset
// força o save dele no registro (registro presente só em memória, com
// o disco revertido por escrita externa, não pode virar OK sem save);
// conferindo e batendo, nada é escrito. Todo save é verificado
// (nenhum objeto do arquivo pode continuar dirty depois dele) e a
// verificação final reprova asset ainda dirty, revalidando tudo: nome,
// asset principal no caminho combinado, sem feature bloqueada/nula/
// duplicada/não persistida, sem sub-asset estranho, órfão (mesmo de
// feature permitida), nulo (script faltando) ou bloqueado, lista
// serializada e mapa em sincronia e iguais aos do disco (relidos
// depois dos saves: dirty limpo não prova disco, religação do
// OnValidate e escrita externa no arquivo não marcam dirty),
// features restantes/postProcessData/
// rendering mode/native render pass exatamente os esperados (um
// AssetPostprocessor num save não pode trocá-los em silêncio, nem
// escrevendo direto no arquivo: nome/mode/native/postProcessData
// também são relidos do disco),
// Minimap_Renderer uma única vez e no índice 1 dos dois RPAssets,
// nenhum outro renderer com esse nome, lista dos RPAssets idêntica à
// de antes fora o índice 1 (índice 0 e cauda preservados, sem renderer
// acrescentado/removido/trocado), default 0, e lista/default dos dois
// RPAssets iguais aos do disco (relidos depois dos saves, pelo mesmo
// motivo: escrita externa num RPAsset durante o save do outro não
// marca dirty e o OK não pode sair com o disco sem o registro).
// Rollback: falha depois da primeira escrita desfaz o registro nos
// RPAssets (snapshot da lista + default tirado na pré-checagem, salvo
// de volta e conferido depois do save) e apaga o Minimap_Renderer se
// ele foi CRIADO nesta rodada (inclusive arquivo parcial/.meta de um
// CreateAsset que falhou no meio, conferindo que sumiu mesmo). A
// limpeza de um Minimap_Renderer pré-existente não é desfeita — feature
// bloqueada destruída não volta —, mas ela é o estado desejado e
// idempotente: rodar de novo completa o registro. O rollback é
// best-effort: se ele próprio falhar, loga o erro e mantém o que não
// deu para desfazer (nunca apaga asset ainda referenciado), e o estado
// parcial restante continua idempotente para a próxima rodada.
// Em Play mode aborta sem escrever: o clone runtime do minimapa pode
// estar anexado à lista do pipeline (ocuparia um índice) e salvar asset
// durante o Play persistiria estado de runtime — rodar em edit mode.
// Compilando ou importando assets também aborta: feature com script
// ainda não compilado apareceria como sub-asset sem tipo e o
// decal/SSAO passaria batido, e asset no meio da importação pode
// carregar incompleto.
// Pré-checagem antes de qualquer escrita: RPAsset ausente (ou que não
// seja o asset principal do seu arquivo), lista vazia ou sem renderer no
// índice 0, índice 1 ocupado por OUTRO asset, o Minimap_Renderer já
// presente em índice diferente de 1, OUTRO renderer chamado
// "Minimap_Renderer" em qualquer índice (sem diferenciar maiúsculas,
// como o runtime reconhece), arquivo já existente no caminho de destino
// sem carregar como UniversalRendererData principal dele (inclusive
// .meta órfão sozinho ou diretório com esse nome: criar por cima
// sobrescreveria/herdaria o GUID em silêncio), variante só
// de maiúsculas/minúsculas do nome coexistindo com o arquivo exato (ou
// sozinha, sem asset carregado: nos dois casos viraria arquivo
// duplicado/colisão em checkout case-insensitive — conferir só na
// criação deixava o par já coexistente passar com OK), sub-asset do
// Minimap_Renderer que não seja renderer feature, sub-asset nulo
// (script faltando — poderia ser um decal/SSAO órfão disfarçado) ou
// feature permitida órfã fora da lista (o OnValidate da URP a religaria
// num slot nulo futuro; só órfã bloqueada é destruída, permitida não é
// apagada em silêncio), propriedades
// serializadas da URP ausentes/com formato inesperado (inclusive o tipo
// de cada elemento das listas/mapa), renderer/feature/postProcessData
// referenciado mas não persistido como asset (instância em memória: a
// referência se perderia no save e a verificação em memória passaria
// com o disco diferente), feature permitida duplicada na lista, arquivo
// travado para edição (VCS) ou somente-leitura, ou feature bloqueada do
// Minimap_Renderer ainda referenciada por outro renderer — das listas
// PC/Mobile ou de qualquer ScriptableRendererData em Assets que dependa
// deste arquivo (destruí-la quebraria esse renderer) — abortam tudo com erro
// — nada é sobrescrito nem deslocado em silêncio. O registro em cada
// RPAsset revalida o pipeline logo antes de escrever (um
// AssetPostprocessor rodando num save anterior poderia ter ocupado o
// índice 1 depois da pré-checagem). Nesse caso, resolver na mão no
// Inspector e rodar de novo.
// Fora do escopo: nenhum outro asset é criado, editado ou salvo (cenas,
// prefabs, PC_Renderer, Mobile_Renderer, ProjectSettings, GraphicsSettings).
//
// APIs URP conferidas no pacote local (com.unity.render-pipelines.universal
// 17.3.0, Library/PackageCache): m_RendererDataList/m_DefaultRendererIndex
// são internos, então o registro usa SerializedObject com os mesmos nomes
// de propriedade do editor da URP (UniversalRenderPipelineAssetEditor);
// rendererDataList público (ReadOnlySpan) serve para leitura/validação;
// rendererFeatures é a lista pública de ScriptableRendererData.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Origem.HudMobile.Editor
{
    public static class MinimapRendererSetup
    {
        private const string k_SettingsFolder = "Assets/Core/Settings";
        private const string k_MinimapRendererPath =
            k_SettingsFolder + "/Minimap_Renderer.asset";
        private const string k_PcPipelinePath =
            k_SettingsFolder + "/PC_RPAsset.asset";
        private const string k_MobilePipelinePath =
            k_SettingsFolder + "/Mobile_RPAsset.asset";

        // postProcessData padrão da URP (mesmo GUID já referenciado por
        // PC_Renderer/Mobile_Renderer); só é o plano B se nenhum dos dois
        // renderers padrão tiver a referência preenchida.
        private const string k_DefaultPostProcessDataPath =
            "Packages/com.unity.render-pipelines.universal" +
            "/Runtime/Data/PostProcessData.asset";

        // Nome interno do asset: é assim (nome + índice 1) que
        // CounterMinimapModule reconhece o renderer sem decal.
        private const string k_MinimapRendererName = "Minimap_Renderer";

        private const int k_MinimapRendererIndex = 1;
        private const int k_DefaultRendererIndex = 0;

        // Sufixo das mensagens de ValidatePipeline conforme o momento:
        // na pré-checagem nada foi escrito; no registro/verificação já
        // pode ter havido escrita e quem desfaz é o rollback.
        private const string k_NothingChangedSuffix =
            "; nada foi alterado.";
        private const string k_RollbackSuffix =
            "; abortando (o rollback desfaz o registro desta rodada).";

        // Estado de um RPAsset antes de qualquer escrita: base da
        // verificação do índice 0 e do rollback do registro.
        private struct PipelineSnapshot
        {
            public ScriptableRendererData DefaultRenderer;
            public ScriptableRendererData[] RendererList;
            public int DefaultIndex;
        }

        // Estado que o Minimap_Renderer tem que ter no fim da rodada,
        // capturado ANTES da primeira escrita (criado: zero features,
        // Forward+, sem native render pass; pré-existente: features
        // permitidas na ordem atual e ajustes manuais preservados). A
        // verificação final compara por identidade: um postprocessor
        // rodando num save não pode trocar feature/postProcessData/mode
        // em silêncio e ainda assim o setup logar OK.
        private struct MinimapExpectation
        {
            public ScriptableRendererFeature[] Features;
            public PostProcessData PostProcessData;
            public RenderingMode RenderingMode;
            public bool UseNativeRenderPass;
        }

        [MenuItem("Origem/Minimap/Setup Minimap Renderer (sem decal)")]
        public static void Setup()
        {
            try
            {
                SetupInternal();
            }
            catch (Exception e)
            {
                Debug.LogError("[MinimapRendererSetup] FALHA: " + e.Message +
                               " (" + e.GetType().Name + ")");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        private static void SetupInternal()
        {
            // isPlaying explícito além do WillChange: cobre também a
            // saída do Play, quando o clone runtime ainda pode estar
            // anexado à lista do pipeline.
            if (EditorApplication.isPlaying ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException(
                    "em Play mode (ou entrando/saindo dele) o setup não " +
                    "roda: o clone runtime do minimapa pode estar anexado " +
                    "à lista do pipeline e salvar asset em Play " +
                    "persistiria estado de runtime. Parar o Play e rodar " +
                    "de novo; nada foi alterado.");
            if (EditorApplication.isCompiling)
                throw new InvalidOperationException(
                    "scripts compilando: uma feature bloqueada com script " +
                    "ainda não compilado não seria reconhecida como " +
                    "decal/SSAO. Esperar compilar e rodar de novo; nada " +
                    "foi alterado.");
            if (EditorApplication.isUpdating)
                throw new InvalidOperationException(
                    "AssetDatabase importando/atualizando assets: um asset " +
                    "no meio da importação pode carregar incompleto e a " +
                    "pré-checagem aprovaria um estado que não é o do disco. " +
                    "Esperar terminar e rodar de novo; nada foi alterado.");

            UniversalRenderPipelineAsset pcPipeline = LoadPipeline(k_PcPipelinePath);
            UniversalRenderPipelineAsset mobilePipeline =
                LoadPipeline(k_MobilePipelinePath);

            if (!AssetDatabase.IsValidFolder(k_SettingsFolder))
                throw new InvalidOperationException(
                    "pasta " + k_SettingsFolder + " não existe; nada foi alterado.");

            UniversalRendererData minimap =
                AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
                    k_MinimapRendererPath);
            // LoadAssetAtPath também encontra SUB-asset: se o asset
            // principal do arquivo é outra coisa e o UniversalRendererData
            // é só um sub-asset dele, o arquivo não é o Minimap_Renderer
            // (registrar o sub-asset esconderia o arquivo errado no
            // caminho combinado). Aborta sem escrever.
            if (AssetDatabase.LoadMainAssetAtPath(k_MinimapRendererPath) !=
                (UnityEngine.Object)minimap)
                throw new InvalidOperationException(
                    k_MinimapRendererPath + " existe mas o asset principal " +
                    "dele não é um UniversalRendererData; nada foi alterado.");
            // Arquivo no disco que o AssetDatabase não carregou (não
            // importado, erro de importação), .meta órfão sozinho ou
            // até um diretório com esse nome: CreateAsset poderia
            // sobrescrever/reaproveitar o .meta em silêncio (trocando
            // ou herdando um GUID que outras referências já usam),
            // então aborta para resolver na mão. Conferir só o .asset
            // deixava o .meta órfão passar. Caminho absoluto via
            // dataPath: File.Exists com caminho relativo dependeria do
            // cwd do processo do Editor.
            if (minimap == null)
            {
                string minimapDiskPath =
                    DiskPathForAssetsPath(k_MinimapRendererPath);
                if (File.Exists(minimapDiskPath) ||
                    File.Exists(minimapDiskPath + ".meta") ||
                    Directory.Exists(minimapDiskPath))
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + " (ou o .meta dele) existe " +
                        "no disco mas não carregou como " +
                        "UniversalRendererData; nada foi alterado.");
            }
            // Incondicional, não só na criação: variante coexistindo com
            // o arquivo exato (filesystem case-sensitive) também colide
            // em checkout case-insensitive, e o setup logar OK por cima
            // do par escondia a colisão até ela quebrar outro checkout.
            EnsureNoCaseVariantOfMinimapRenderer(minimap, k_NothingChangedSuffix);

            // Pré-checagem dos dois RPAssets ANTES de criar/editar qualquer
            // coisa: se algo estiver fora do esperado, aborta sem escrever.
            // Os snapshots (lista + default + renderer do índice 0) servem
            // para a verificação final provar, por identidade, que o
            // índice 0 não saiu do lugar, e para o rollback desfazer o
            // registro se algo falhar depois da primeira escrita.
            PipelineSnapshot pcSnapshot = ValidatePipeline(
                pcPipeline, k_PcPipelinePath, minimap, k_NothingChangedSuffix);
            PipelineSnapshot mobileSnapshot = ValidatePipeline(
                mobilePipeline, k_MobilePipelinePath, minimap,
                k_NothingChangedSuffix);
            if (minimap != null)
                ValidateMinimapAsset(minimap, pcPipeline, mobilePipeline);

            // O OnValidate da URP pode já ter religado, só em memória e
            // sem marcar dirty, um slot nulo com a órfã permitida do
            // arquivo (ver cabeçalho): nesse estado a pré-checagem acima
            // nem vê slot nulo/órfã, a limpeza não muda nada e, sem esta
            // comparação disco x memória capturada antes da primeira
            // escrita, nenhum save persistiria a religação.
            bool minimapDiskDiverges = minimap != null &&
                MinimapDiskDivergesFromMemory(minimap, out _);

            // Estado final esperado, capturado antes de qualquer escrita
            // (FindPostProcessData só lê): é contra isto que a
            // verificação final prova que a rodada não trocou feature
            // permitida, postProcessData nem mode/native render pass.
            var expectation = new MinimapExpectation();
            if (minimap == null)
            {
                expectation.Features = new ScriptableRendererFeature[0];
                expectation.PostProcessData =
                    FindPostProcessData(pcPipeline, mobilePipeline);
                expectation.RenderingMode = RenderingMode.ForwardPlus;
                expectation.UseNativeRenderPass = false;
            }
            else
            {
                var remaining = new List<ScriptableRendererFeature>();
                foreach (ScriptableRendererFeature feature in
                         minimap.rendererFeatures)
                {
                    if (feature != null && !IsBlockedFeature(feature))
                        remaining.Add(feature);
                }
                expectation.Features = remaining.ToArray();
                expectation.PostProcessData = minimap.postProcessData != null
                    ? minimap.postProcessData
                    : FindPostProcessData(pcPipeline, mobilePipeline);
                expectation.RenderingMode = minimap.renderingMode;
                expectation.UseNativeRenderPass = minimap.useNativeRenderPass;
            }

            // Arquivo travado/somente-leitura descoberto só no save seria
            // tarde demais: a limpeza já teria destruído features em
            // memória e o outro RPAsset já poderia estar salvo.
            EnsureOpenForEdit(k_PcPipelinePath);
            EnsureOpenForEdit(k_MobilePipelinePath);
            if (minimap != null)
                EnsureOpenForEdit(k_MinimapRendererPath);
            else
                EnsureSettingsFolderWritable();

            bool created = false;
            int blockedRemoved = 0;
            int nullSlotsRemoved = 0;
            bool pcChanged = false;
            bool mobileChanged = false;
            bool pcAttempted = false;
            bool mobileAttempted = false;

            try
            {
                bool minimapChanged = false;

                if (minimap == null)
                {
                    minimap = CreateMinimapRenderer(expectation.PostProcessData);
                    created = true;
                }
                else
                {
                    FeatureCleanup cleanup = CleanUpFeatures(minimap);
                    blockedRemoved = cleanup.BlockedRemoved;
                    nullSlotsRemoved = cleanup.NullSlotsRemoved;
                    minimapChanged = cleanup.Changed;

                    if (minimap.name != k_MinimapRendererName)
                    {
                        Debug.LogWarning("[MinimapRendererSetup] nome interno de " +
                                         k_MinimapRendererPath + " era '" +
                                         minimap.name + "', voltando para '" +
                                         k_MinimapRendererName + "'.");
                        minimap.name = k_MinimapRendererName;
                        minimapChanged = true;
                    }

                    if (minimap.postProcessData == null)
                    {
                        if (expectation.PostProcessData != null)
                        {
                            minimap.postProcessData =
                                expectation.PostProcessData;
                            minimapChanged = true;
                        }
                        else
                        {
                            Debug.LogWarning("[MinimapRendererSetup] " +
                                             "postProcessData padrão não " +
                                             "encontrado; Minimap_Renderer " +
                                             "segue sem ele (câmera do " +
                                             "minimapa roda com pós desligado).");
                        }
                    }
                }

                // Criado agora também passa pelo save verificado (CreateAsset
                // escreve, mas sem a prova de que nada ficou dirty), asset
                // pré-existente já dirty é salvo mesmo sem mudança nova, e
                // idem o cuja lista/mapa em memória diverge do disco sem
                // dirty (religação do OnValidate): sem o save, o disco
                // ficaria com slot nulo + órfã para sempre.
                if (created || minimapChanged || minimapDiskDiverges ||
                    IsAssetFileDirty(k_MinimapRendererPath))
                    SaveOrThrow(minimap, k_MinimapRendererPath);

                // Attempted antes da chamada: se o registro aplicar em memória
                // e o save falhar, o rollback ainda precisa saber que este
                // pipeline pode ter mudado.
                pcAttempted = true;
                pcChanged = RegisterRenderer(
                    pcPipeline, k_PcPipelinePath, minimap, pcSnapshot);
                mobileAttempted = true;
                mobileChanged = RegisterRenderer(
                    mobilePipeline, k_MobilePipelinePath, minimap, mobileSnapshot);

                VerifyAll(pcPipeline, mobilePipeline, minimap, expectation,
                          pcSnapshot, mobileSnapshot);

            }
            catch
            {
                // Rollback é best-effort e não pode mascarar o erro
                // original (nem o código de saída em batchmode).
                try
                {
                    Rollback(pcPipeline, mobilePipeline, minimap, created,
                             pcAttempted, pcSnapshot,
                             mobileAttempted, mobileSnapshot);
                }
                catch (Exception rollbackError)
                {
                    Debug.LogError("[MinimapRendererSetup] rollback falhou: " +
                                   rollbackError.Message +
                                   " O estado parcial é idempotente: rodar " +
                                   "o setup de novo completa o registro.");
                }
                throw;
            }

            Debug.Log("[MinimapRendererSetup] OK: " + k_MinimapRendererPath +
                      (created ? " criado (zero renderer features)" : " já existia") +
                      (blockedRemoved > 0
                          ? ", " + blockedRemoved +
                            " feature(s) bloqueada(s) removida(s) (decal/SSAO)"
                          : ", sem DecalRendererFeature nem SSAO") +
                      (nullSlotsRemoved > 0
                          ? ", " + nullSlotsRemoved +
                            " slot(s) nulo(s) removido(s) da lista de features"
                          : "") +
                      (!created && minimapDiskDiverges
                          ? ", lista/mapa de features em memória divergia " +
                            "do disco (religação do OnValidate?) e foi salva"
                          : "") +
                      "; índice " + k_MinimapRendererIndex + " em " +
                      k_PcPipelinePath + (pcChanged ? " (registrado agora)" : " (já estava)") +
                      " e " + k_MobilePipelinePath +
                      (mobileChanged ? " (registrado agora)" : " (já estava)") +
                      "; default continua " + k_DefaultRendererIndex + ".");
        }

        private static UniversalRenderPipelineAsset LoadPipeline(string path)
        {
            UniversalRenderPipelineAsset pipeline =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (pipeline == null)
                throw new InvalidOperationException(
                    "RPAsset não encontrado em " + path + "; nada foi alterado.");
            // Idem ao Minimap_Renderer: sub-asset de outro arquivo não é
            // o RPAsset do caminho combinado.
            if (AssetDatabase.LoadMainAssetAtPath(path) !=
                (UnityEngine.Object)pipeline)
                throw new InvalidOperationException(
                    path + " existe mas o asset principal dele não é um " +
                    "UniversalRenderPipelineAsset; nada foi alterado.");
            return pipeline;
        }

        // Só leitura: garante que dá para registrar no índice 1 sem
        // sobrescrever nem deslocar renderer de ninguém. Retorna o
        // snapshot atual (lista + default + renderer do índice 0) para a
        // verificação final e o rollback. Reusada na pré-checagem, logo
        // antes de cada registro e na verificação pós-save; abortSuffix
        // mantém a mensagem honesta sobre o que já foi escrito.
        private static PipelineSnapshot ValidatePipeline(
            UniversalRenderPipelineAsset pipeline,
            string path,
            UniversalRendererData minimap,
            string abortSuffix)
        {
            ReadOnlySpan<ScriptableRendererData> list = pipeline.rendererDataList;
            if (list.Length == 0 || list[k_DefaultRendererIndex] == null)
                throw new InvalidOperationException(
                    path + " sem renderer válido no índice " +
                    k_DefaultRendererIndex + abortSuffix);

            for (int i = 0; i < list.Length; i++)
            {
                if (minimap != null && list[i] == minimap &&
                    i != k_MinimapRendererIndex)
                    throw new InvalidOperationException(
                        "Minimap_Renderer já está no índice " + i + " de " + path +
                        " (esperado: só no " + k_MinimapRendererIndex + ")" +
                        abortSuffix);

                // Outro asset com o mesmo nome confundiria o runtime
                // (que reconhece nome + índice 1, sem diferenciar
                // maiúsculas — OrdinalIgnoreCase no CounterMinimapModule)
                // e a idempotência.
                if (list[i] != null && list[i] != minimap &&
                    string.Equals(list[i].name, k_MinimapRendererName,
                                  StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "outro renderer chamado '" + k_MinimapRendererName +
                        "' já está no índice " + i + " de " + path +
                        " (não é " + k_MinimapRendererPath + ")" + abortSuffix);

                // Renderer em memória (clone não salvo como asset): salvar
                // o RPAsset perderia a referência e a verificação em
                // memória passaria com o disco diferente — idempotência
                // ilusória, e o índice 0 "preservado" sumiria no reload.
                if (list[i] != null &&
                    string.IsNullOrEmpty(AssetDatabase.GetAssetPath(list[i])))
                    throw new InvalidOperationException(
                        "renderer '" + list[i].name + "' no índice " + i +
                        " de " + path + " não é um asset persistido " +
                        "(instância em memória); salvar o RPAsset perderia " +
                        "essa referência" + abortSuffix);
            }

            if (list.Length > k_MinimapRendererIndex &&
                list[k_MinimapRendererIndex] != null &&
                list[k_MinimapRendererIndex] != minimap)
                throw new InvalidOperationException(
                    "índice " + k_MinimapRendererIndex + " de " + path +
                    " já ocupado por '" + list[k_MinimapRendererIndex].name +
                    "'" + abortSuffix);

            // As propriedades internas precisam existir, com o formato
            // esperado e em sincronia com a lista lida acima, antes de
            // qualquer escrita (são as mesmas que o Inspector da URP
            // edita): descobrir um formato novo só no RegisterRenderer
            // deixaria o Minimap_Renderer já criado/salvo pela metade.
            using (var serialized = new SerializedObject(pipeline))
            {
                SerializedProperty serializedList =
                    serialized.FindProperty("m_RendererDataList");
                SerializedProperty serializedDefault =
                    serialized.FindProperty("m_DefaultRendererIndex");
                if (serializedList == null || !serializedList.isArray ||
                    serializedDefault == null ||
                    serializedDefault.propertyType !=
                        SerializedPropertyType.Integer ||
                    serializedList.arraySize != list.Length)
                    throw new InvalidOperationException(
                        path + ": propriedades m_RendererDataList/" +
                        "m_DefaultRendererIndex ausentes ou com formato " +
                        "inesperado (versão da URP mudou?)" + abortSuffix);
                for (int i = 0; i < list.Length; i++)
                {
                    SerializedProperty element =
                        serializedList.GetArrayElementAtIndex(i);
                    if (element.propertyType !=
                            SerializedPropertyType.ObjectReference ||
                        element.objectReferenceValue !=
                            (UnityEngine.Object)list[i])
                        throw new InvalidOperationException(
                            path + ": m_RendererDataList serializada diverge " +
                            "da lista em memória (ou tem formato inesperado) " +
                            "no índice " + i + abortSuffix);
                }

                var snapshot = new PipelineSnapshot
                {
                    DefaultRenderer = list[k_DefaultRendererIndex],
                    RendererList = new ScriptableRendererData[list.Length],
                    DefaultIndex = serializedDefault.intValue,
                };
                list.CopyTo(snapshot.RendererList);
                return snapshot;
            }
        }

        private static UniversalRendererData CreateMinimapRenderer(
            PostProcessData postProcessData)
        {
            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            data.name = k_MinimapRendererName;
            // rendererFeatures nasce vazia: sem DecalRendererFeature e sem
            // SSAO — o minimapa é uma planta fosca em RenderTexture pequena,
            // não precisa de nenhuma das duas.
            data.renderingMode = RenderingMode.ForwardPlus;
            // Sem Native Render Pass, ao contrário de PC/Mobile_Renderer:
            // mesmo desenho do clone runtime do CounterMinimapModule
            // (que desliga o dele citando que o asset dedicado nasce
            // com 0) — estrutura de passes, não variante de shader.
            data.useNativeRenderPass = false;
            data.postProcessData = postProcessData;
            if (data.postProcessData == null)
                Debug.LogWarning("[MinimapRendererSetup] postProcessData padrão " +
                                 "não encontrado; Minimap_Renderer criado sem ele " +
                                 "(câmera do minimapa roda com pós desligado).");

            try
            {
                AssetDatabase.CreateAsset(data, k_MinimapRendererPath);
            }
            catch
            {
                CleanupFailedCreate(data);
                throw;
            }
            if (AssetDatabase.GetAssetPath(data) != k_MinimapRendererPath)
            {
                CleanupFailedCreate(data);
                throw new InvalidOperationException(
                    "falha ao criar " + k_MinimapRendererPath + ".");
            }
            return data;
        }

        // CreateAsset que falha no meio pode deixar arquivo parcial (e
        // .meta) no destino: sem apagar, a próxima rodada abortaria no
        // "existe no disco mas não carregou" e exigiria limpeza manual
        // de um arquivo que esta própria rodada criou. A pré-checagem
        // garantiu que não havia arquivo no destino, então o que estiver
        // lá (ou no caminho onde a instância foi parar) é desta chamada.
        // Best-effort: falha aqui só loga, nunca mascara o erro original.
        private static void CleanupFailedCreate(UniversalRendererData data)
        {
            try
            {
                // Os dois lugares são limpos, sem return no meio: a
                // instância pode ter parado num caminho E ainda haver
                // arquivo parcial/.meta no destino combinado.
                string createdPath = data != null
                    ? AssetDatabase.GetAssetPath(data)
                    : null;
                if (!string.IsNullOrEmpty(createdPath) &&
                    !DeleteAssetAndConfirmGone(createdPath))
                    Debug.LogWarning("[MinimapRendererSetup] rollback da " +
                                     "criação não conseguiu apagar " +
                                     createdPath + "; apagar na mão " +
                                     "antes de rodar de novo.");

                if (!string.Equals(createdPath, k_MinimapRendererPath,
                                   StringComparison.OrdinalIgnoreCase) &&
                    AssetFileOrMetaExists(k_MinimapRendererPath) &&
                    !DeleteAssetAndConfirmGone(k_MinimapRendererPath))
                    Debug.LogWarning("[MinimapRendererSetup] rollback da " +
                                     "criação não conseguiu apagar o " +
                                     "arquivo parcial em " +
                                     k_MinimapRendererPath + "; apagar " +
                                     "na mão antes de rodar de novo.");

                // Instância que não virou asset (ou cujo asset foi
                // apagado) não pode ficar viva em memória com o nome
                // Minimap_Renderer confundindo a próxima rodada; se o
                // asset continua persistido porque o delete falhou, ela
                // é o asset e não é destruída por fora do arquivo.
                if (data != null &&
                    string.IsNullOrEmpty(AssetDatabase.GetAssetPath(data)))
                    UnityEngine.Object.DestroyImmediate(data);
            }
            catch (Exception cleanupError)
            {
                Debug.LogWarning("[MinimapRendererSetup] rollback da criação " +
                                 "falhou: " + cleanupError.Message +
                                 "; conferir " + k_MinimapRendererPath +
                                 " na mão antes de rodar de novo.");
            }
        }

        private static bool AssetFileOrMetaExists(string assetPath)
        {
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                return true;
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                return false;
            string diskPath = DiskPathForAssetsPath(assetPath);
            return File.Exists(diskPath) || File.Exists(diskPath + ".meta");
        }

        // DeleteAsset retornando true não é prova suficiente para o
        // rollback: confere que arquivo e .meta sumiram do disco (só
        // para caminho em Assets/; fora dele, o retorno é o que há).
        private static bool DeleteAssetAndConfirmGone(string assetPath)
        {
            AssetDatabase.DeleteAsset(assetPath);
            return !AssetFileOrMetaExists(assetPath);
        }

        // Arquivo com o mesmo nome só mudando maiúsculas/minúsculas:
        // LoadAssetAtPath/File.Exists pelo caminho exato não o veem num
        // filesystem case-sensitive. Dois casos abortam: (a) variante
        // sozinha, sem asset carregado — o CreateAsset criaria um
        // segundo arquivo que colide em checkout case-insensitive; e
        // (b) variante COEXISTINDO com o arquivo exato (duas formas de
        // caixa do .asset, ou duas do .meta) — a colisão já existe e
        // conferir só na criação deixava o setup registrar o exato e
        // logar OK por cima do par. O que continua tolerado é o arquivo
        // ÚNICO em outra caixa que já carregou como o Minimap_Renderer
        // (filesystem case-insensitive): uma forma só de cada nome não
        // colide com nada, e o VerifyMinimap já aceita o caminho em
        // outra caixa.
        private static void EnsureNoCaseVariantOfMinimapRenderer(
            UniversalRendererData minimap, string abortSuffix)
        {
            string diskFolder = DiskPathForAssetsPath(k_SettingsFolder);
            if (!Directory.Exists(diskFolder))
                return;
            string[] files;
            try
            {
                files = Directory.GetFiles(diskFolder);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException(
                    "não deu para listar " + k_SettingsFolder + " para " +
                    "conferir variante de maiúsculas de " +
                    k_MinimapRendererPath + " (" + e.Message + ")" +
                    abortSuffix);
            }
            var assetForms = new HashSet<string>(StringComparer.Ordinal);
            var metaForms = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, "Minimap_Renderer.asset",
                                  StringComparison.OrdinalIgnoreCase))
                    assetForms.Add(name);
                else if (string.Equals(name, "Minimap_Renderer.asset.meta",
                                       StringComparison.OrdinalIgnoreCase))
                    metaForms.Add(name);
            }
            bool loneVariantWithoutAsset = minimap == null &&
                (assetForms.Count > 0 &&
                     !assetForms.Contains("Minimap_Renderer.asset") ||
                 metaForms.Count > 0 &&
                     !metaForms.Contains("Minimap_Renderer.asset.meta"));
            if (assetForms.Count > 1 || metaForms.Count > 1 ||
                loneVariantWithoutAsset)
                throw new InvalidOperationException(
                    k_SettingsFolder + " tem variante de " +
                    "maiúsculas/minúsculas de " + k_MinimapRendererPath +
                    " (" + string.Join(", ", assetForms) +
                    (metaForms.Count > 0
                        ? "; meta: " + string.Join(", ", metaForms)
                        : "") +
                    "); renomear/apagar na mão antes de rodar de novo" +
                    abortSuffix);
        }

        // Caminho absoluto no disco de um asset "Assets/...": File.Exists
        // e atributos com caminho relativo dependeriam do cwd do Editor.
        private static string DiskPathForAssetsPath(string assetPath)
        {
            return Path.Combine(
                Application.dataPath,
                assetPath.Substring("Assets/".Length));
        }

        // Trava de VCS / somente-leitura antes de qualquer escrita:
        // descobrir no save deixaria limpeza feita em memória e o outro
        // RPAsset já persistido.
        private static void EnsureOpenForEdit(string path)
        {
            if (!AssetDatabase.IsOpenForEdit(path))
                throw new InvalidOperationException(
                    path + " não está aberto para edição (travado no " +
                    "controle de versão?); nada foi alterado.");
            string diskPath = DiskPathForAssetsPath(path);
            if (File.Exists(diskPath) &&
                (File.GetAttributes(diskPath) & FileAttributes.ReadOnly) != 0)
                throw new InvalidOperationException(
                    path + " está somente-leitura no disco; nada foi " +
                    "alterado.");
        }

        private static void EnsureSettingsFolderWritable()
        {
            string diskFolder = DiskPathForAssetsPath(k_SettingsFolder);
            if (Directory.Exists(diskFolder) &&
                (File.GetAttributes(diskFolder) & FileAttributes.ReadOnly) != 0)
                throw new InvalidOperationException(
                    k_SettingsFolder + " está somente-leitura no disco; " +
                    "não dá para criar " + k_MinimapRendererPath +
                    ". Nada foi alterado.");
        }

        // As duas features que o runtime (CounterMinimapModule) bloqueia
        // no renderer do minimapa, ativas ou não: inativa ainda recebe
        // Create() do ScriptableRenderer, então presença já reprova.
        private static bool IsBlockedFeature(ScriptableRendererFeature feature)
        {
            return feature is DecalRendererFeature ||
                   feature is ScreenSpaceAmbientOcclusion;
        }

        private struct FeatureCleanup
        {
            public int BlockedRemoved;
            public int NullSlotsRemoved;
            public bool Changed;
        }

        // Só leitura, antes de qualquer escrita: o Minimap_Renderer
        // pré-existente precisa ter as propriedades serializadas da URP
        // no formato esperado e em sincronia com a lista em memória
        // (senão a limpeza apagaria o índice errado), e nenhuma feature
        // bloqueada que seria destruída pode estar referenciada por
        // outro renderer das listas PC/Mobile.
        private static void ValidateMinimapAsset(
            UniversalRendererData minimap,
            UniversalRenderPipelineAsset pcPipeline,
            UniversalRenderPipelineAsset mobilePipeline)
        {
            List<ScriptableRendererFeature> features = minimap.rendererFeatures;
            if (features == null)
                throw new InvalidOperationException(
                    k_MinimapRendererPath + " sem lista de renderer features " +
                    "(asset corrompido?); nada foi alterado.");

            // Feature permitida duplicada ou não persistida, e
            // postProcessData em memória: a duplicata receberia Create()
            // duas vezes no runtime, e a referência não persistida se
            // perderia no save com a verificação em memória aprovando um
            // disco diferente (na próxima rodada ela viraria slot nulo /
            // postProcessData nulo e o setup "mudaria" de novo).
            var remainingSeen = new HashSet<ScriptableRendererFeature>();
            foreach (ScriptableRendererFeature feature in features)
            {
                if (feature == null || IsBlockedFeature(feature))
                    continue;
                if (!remainingSeen.Add(feature))
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + " tem a feature '" +
                        feature.name + "' duplicada na lista; nada foi " +
                        "alterado.");
                if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(feature)))
                    throw new InvalidOperationException(
                        "feature '" + feature.name + "' de " +
                        k_MinimapRendererPath + " não é um asset persistido " +
                        "(instância em memória); salvar perderia essa " +
                        "referência. Nada foi alterado.");
            }
            if (minimap.postProcessData != null &&
                string.IsNullOrEmpty(
                    AssetDatabase.GetAssetPath(minimap.postProcessData)))
                throw new InvalidOperationException(
                    "postProcessData de " + k_MinimapRendererPath + " não é " +
                    "um asset persistido (instância em memória); salvar " +
                    "perderia essa referência. Nada foi alterado.");

            // Sub-asset estranho: num UniversalRendererData só features
            // da lista moram no arquivo. Entrada NULA é script faltando
            // (pode ser justamente um decal/SSAO órfão que a limpeza não
            // reconheceria nem destruiria — ignorar o nulo deixaria o
            // órfão no build); não-feature é algo posto na mão; feature
            // permitida fora da lista é órfã que o OnValidate da URP
            // religaria num slot nulo futuro (só órfã BLOQUEADA é
            // destruída pela limpeza; permitida não é apagada em
            // silêncio). Tudo aborta sem escrever.
            var listed = new HashSet<ScriptableRendererFeature>();
            foreach (ScriptableRendererFeature feature in features)
            {
                if (feature != null)
                    listed.Add(feature);
            }
            foreach (UnityEngine.Object asset in
                     AssetDatabase.LoadAllAssetsAtPath(k_MinimapRendererPath))
            {
                if (asset == null)
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + " tem sub-asset nulo " +
                        "(script faltando — pode ser um decal/SSAO órfão " +
                        "disfarçado); nada foi alterado.");
                if (asset == minimap)
                    continue;
                var subFeature = asset as ScriptableRendererFeature;
                if (subFeature == null)
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + " tem sub-asset '" +
                        asset.name + "' (" + asset.GetType().Name + ") que " +
                        "não é renderer feature; nada foi alterado.");
                if (!listed.Contains(subFeature) &&
                    !IsBlockedFeature(subFeature))
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + " tem a feature permitida '" +
                        subFeature.name + "' órfã, fora da lista; resolver " +
                        "na mão no Inspector. Nada foi alterado.");
            }

            using (var serialized = new SerializedObject(minimap))
            {
                SerializedProperty featureList =
                    serialized.FindProperty("m_RendererFeatures");
                SerializedProperty featureMap =
                    serialized.FindProperty("m_RendererFeatureMap");
                if (featureList == null || !featureList.isArray ||
                    featureMap == null || !featureMap.isArray ||
                    featureList.arraySize != features.Count)
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + ": m_RendererFeatures/" +
                        "m_RendererFeatureMap ausentes ou com formato " +
                        "inesperado (versão da URP mudou?); nada foi alterado.");
                for (int i = 0; i < features.Count; i++)
                {
                    SerializedProperty element =
                        featureList.GetArrayElementAtIndex(i);
                    if (element.propertyType !=
                            SerializedPropertyType.ObjectReference ||
                        element.objectReferenceValue !=
                            (UnityEngine.Object)features[i])
                        throw new InvalidOperationException(
                            k_MinimapRendererPath + ": m_RendererFeatures " +
                            "serializada diverge da lista em memória (ou tem " +
                            "formato inesperado) no índice " + i +
                            "; nada foi alterado.");
                }
                // O tipo de cada entrada do mapa também é pré-checado: sem
                // isto, um formato novo só apareceria como exceção no meio
                // da limpeza, ao ler longValue.
                for (int i = 0; i < featureMap.arraySize; i++)
                {
                    if (featureMap.GetArrayElementAtIndex(i).propertyType !=
                        SerializedPropertyType.Integer)
                        throw new InvalidOperationException(
                            k_MinimapRendererPath + ": m_RendererFeatureMap " +
                            "com formato inesperado no índice " + i +
                            " (versão da URP mudou?); nada foi alterado.");
                }
            }

            // Features bloqueadas que a limpeza destruiria (sub-assets
            // deste arquivo, na lista ou órfãs): se outro renderer
            // referencia a mesma instância, destruí-la deixaria um slot
            // nulo lá — aborta para resolver na mão. Primeiro as listas
            // PC/Mobile em memória (pega até referência ainda não salva
            // nelas), depois qualquer ScriptableRendererData em Assets
            // que dependa deste arquivo (referência salva fora das duas
            // listas quebraria do mesmo jeito).
            var toDestroy = new HashSet<ScriptableRendererFeature>(
                BlockedSubAssetsOfMinimap(minimap));
            if (toDestroy.Count == 0)
                return;
            foreach (UniversalRenderPipelineAsset pipeline in
                     new[] { pcPipeline, mobilePipeline })
            {
                ReadOnlySpan<ScriptableRendererData> list =
                    pipeline.rendererDataList;
                for (int i = 0; i < list.Length; i++)
                {
                    ScriptableRendererData other = list[i];
                    if (other == null || other == minimap ||
                        other.rendererFeatures == null)
                        continue;
                    foreach (ScriptableRendererFeature feature in
                             other.rendererFeatures)
                    {
                        if (feature != null && toDestroy.Contains(feature))
                            throw new InvalidOperationException(
                                "feature bloqueada '" + feature.name +
                                "' de " + k_MinimapRendererPath +
                                " também é referenciada pelo renderer '" +
                                other.name + "'; removê-la quebraria esse " +
                                "renderer. Nada foi alterado.");
                    }
                }
            }

            var candidatePaths = new HashSet<string>();
            foreach (string filter in new[]
                     {
                         "t:ScriptableRendererData",
                         "t:UniversalRendererData",
                     })
            {
                foreach (string guid in AssetDatabase.FindAssets(
                             filter, new[] { "Assets" }))
                {
                    string candidatePath =
                        AssetDatabase.GUIDToAssetPath(guid);
                    if (!string.IsNullOrEmpty(candidatePath))
                        candidatePaths.Add(candidatePath);
                }
            }
            foreach (string otherPath in candidatePaths)
            {
                if (string.IsNullOrEmpty(otherPath) ||
                    string.Equals(otherPath, k_MinimapRendererPath,
                                  StringComparison.OrdinalIgnoreCase))
                    continue;
                bool dependsOnMinimap = false;
                foreach (string dependency in
                         AssetDatabase.GetDependencies(otherPath, false))
                {
                    if (string.Equals(dependency, k_MinimapRendererPath,
                                      StringComparison.OrdinalIgnoreCase))
                    {
                        dependsOnMinimap = true;
                        break;
                    }
                }
                if (!dependsOnMinimap)
                    continue;
                var other = AssetDatabase.LoadAssetAtPath<
                    ScriptableRendererData>(otherPath);
                if (other == null || other == minimap ||
                    other.rendererFeatures == null)
                    continue;
                foreach (ScriptableRendererFeature feature in
                         other.rendererFeatures)
                {
                    if (feature != null && toDestroy.Contains(feature))
                        throw new InvalidOperationException(
                            "feature bloqueada '" + feature.name + "' de " +
                            k_MinimapRendererPath + " também é referenciada " +
                            "pelo renderer '" + other.name + "' (" +
                            otherPath + "); removê-la quebraria esse " +
                            "renderer. Nada foi alterado.");
                }
            }
        }

        // Sub-assets bloqueados (decal/SSAO) que moram NESTE arquivo,
        // estejam na lista de features ou órfãos fora dela. Órfão também
        // reprova: entra no build junto do asset e o OnValidate da URP
        // pode religá-lo num slot nulo da lista.
        private static List<ScriptableRendererFeature>
            BlockedSubAssetsOfMinimap(UniversalRendererData minimap)
        {
            var result = new List<ScriptableRendererFeature>();
            foreach (UnityEngine.Object asset in
                     AssetDatabase.LoadAllAssetsAtPath(k_MinimapRendererPath))
            {
                var feature = asset as ScriptableRendererFeature;
                if (feature != null && feature != minimap &&
                    IsBlockedFeature(feature) &&
                    AssetDatabase.IsSubAsset(feature))
                    result.Add(feature);
            }
            return result;
        }

        // Limpa um Minimap_Renderer pré-existente: remove TODA feature
        // bloqueada (decal/SSAO, ativa ou não) da lista, os slots nulos
        // dela e os sub-assets bloqueados órfãos do arquivo, e
        // ressincroniza m_RendererFeatureMap com a lista resultante
        // (mesma regra do UpdateMap interno da URP). Outras features são
        // preservadas. Só destrói sub-asset DESTE arquivo: feature que
        // seja asset externo ou sub-asset de outro renderer (ex.: o
        // decal do PC_Renderer referenciado aqui) só perde a referência
        // — destruí-la apagaria um asset que não é nosso.
        private static FeatureCleanup CleanUpFeatures(
            UniversalRendererData minimap)
        {
            var result = new FeatureCleanup();
            List<ScriptableRendererFeature> features = minimap.rendererFeatures;
            if (features == null)
                throw new InvalidOperationException(
                    k_MinimapRendererPath + " sem lista de renderer features " +
                    "(asset corrompido?); nada foi alterado.");

            var removeIndices = new List<int>();
            var blockedInList = new List<ScriptableRendererFeature>();
            var remaining = new List<ScriptableRendererFeature>();
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i] == null)
                {
                    removeIndices.Add(i);
                    result.NullSlotsRemoved++;
                }
                else if (IsBlockedFeature(features[i]))
                {
                    removeIndices.Add(i);
                    blockedInList.Add(features[i]);
                }
                else
                {
                    remaining.Add(features[i]);
                }
            }

            List<ScriptableRendererFeature> blockedSubAssets =
                BlockedSubAssetsOfMinimap(minimap);
            var orphans = new List<ScriptableRendererFeature>();
            foreach (ScriptableRendererFeature feature in blockedSubAssets)
            {
                if (!blockedInList.Contains(feature))
                    orphans.Add(feature);
            }
            // Contagem de instâncias distintas: a mesma feature pode estar
            // referenciada duas vezes na lista e é destruída uma vez só.
            var blockedDistinct =
                new HashSet<ScriptableRendererFeature>(blockedInList);
            blockedDistinct.UnionWith(orphans);
            result.BlockedRemoved = blockedDistinct.Count;

            using (var serialized = new SerializedObject(minimap))
            {
                SerializedProperty featureList =
                    serialized.FindProperty("m_RendererFeatures");
                SerializedProperty featureMap =
                    serialized.FindProperty("m_RendererFeatureMap");
                // ValidateMinimapAsset já garantiu isto antes de qualquer
                // escrita; repetir aqui protege contra divergência entre
                // a pré-checagem e a limpeza.
                if (featureList == null || !featureList.isArray ||
                    featureMap == null || !featureMap.isArray ||
                    featureList.arraySize != features.Count)
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + ": m_RendererFeatures/" +
                        "m_RendererFeatureMap ausentes ou com formato " +
                        "inesperado (versão da URP mudou?).");
                for (int i = 0; i < featureMap.arraySize; i++)
                {
                    if (featureMap.GetArrayElementAtIndex(i).propertyType !=
                        SerializedPropertyType.Integer)
                        throw new InvalidOperationException(
                            k_MinimapRendererPath + ": m_RendererFeatureMap " +
                            "com formato inesperado no índice " + i +
                            " (versão da URP mudou?).");
                }

                bool mapNeedsRebuild = !FeatureMapMatches(featureMap, remaining);
                if (removeIndices.Count == 0 && orphans.Count == 0 &&
                    !mapNeedsRebuild)
                    return result;
                // Só há mudança serializada para aplicar se a lista ou o
                // mapa mudam; limpeza só de órfã bloqueada com lista/mapa
                // já limpos não tem nenhuma (ver o apply abaixo).
                bool serializedChanged =
                    removeIndices.Count > 0 || mapNeedsRebuild;

                for (int n = removeIndices.Count - 1; n >= 0; n--)
                {
                    int i = removeIndices[n];
                    // Em array de referência a objeto, o primeiro
                    // DeleteArrayElementAtIndex pode só zerar o elemento;
                    // repete até o tamanho cair de fato (nunca apaga o
                    // elemento seguinte por engano).
                    int sizeBefore = featureList.arraySize;
                    featureList.DeleteArrayElementAtIndex(i);
                    if (featureList.arraySize == sizeBefore)
                        featureList.DeleteArrayElementAtIndex(i);
                }

                // Mapa reconstruído do zero para a lista resultante, em
                // vez de apagar por índice: dessincronizado, apagar por
                // índice removeria a entrada errada e o mapa continuaria
                // inválido para sempre.
                featureMap.arraySize = remaining.Count;
                for (int i = 0; i < remaining.Count; i++)
                    featureMap.GetArrayElementAtIndex(i).longValue =
                        LocalFileIdOf(remaining[i]);

                // Se o apply falhar, NÃO destruir os sub-assets abaixo:
                // a lista continuaria referenciando objetos destruídos
                // (slots nulos persistidos no save). Mas
                // ApplyModifiedProperties retorna false quando não há
                // mudança serializada pendente — a limpeza só de órfã
                // bloqueada com lista/mapa já limpos (ex.: lista vazia e
                // decal órfão no arquivo) — e isso não é falha: tratar
                // como falha abortaria toda rodada sem nunca destruir a
                // órfã. Só reprova se havia mudança para aplicar.
                if (serializedChanged &&
                    !serialized.ApplyModifiedProperties())
                    throw new InvalidOperationException(
                        k_MinimapRendererPath + ": ApplyModifiedProperties " +
                        "da limpeza de features falhou; sub-assets não " +
                        "foram destruídos.");
                result.Changed = true;
            }

            // A mesma instância pode estar referenciada duas vezes na
            // lista; destruir uma vez basta.
            var destroyed = new HashSet<ScriptableRendererFeature>();
            foreach (ScriptableRendererFeature feature in blockedSubAssets)
            {
                if (!destroyed.Add(feature))
                    continue;
                AssetDatabase.RemoveObjectFromAsset(feature);
                UnityEngine.Object.DestroyImmediate(feature, true);
                result.Changed = true;
            }
            return result;
        }

        // O mapa está em sincronia 1:1 com a lista dada, com o localId
        // certo em cada posição (regra do UpdateMap interno da URP)?
        private static bool FeatureMapMatches(
            SerializedProperty featureMap,
            List<ScriptableRendererFeature> features)
        {
            if (featureMap.arraySize != features.Count)
                return false;
            for (int i = 0; i < features.Count; i++)
            {
                if (featureMap.GetArrayElementAtIndex(i).longValue !=
                    LocalFileIdOf(features[i]))
                    return false;
            }
            return true;
        }

        private static long LocalFileIdOf(ScriptableRendererFeature feature)
        {
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                       feature, out string _, out long localId)
                ? localId
                : 0;
        }

        // Registra o minimapa no índice 1 e força o default de volta para 0
        // se alguém tiver mudado. Só salva se algo mudou ou o RPAsset já
        // estava dirty, para rodar de novo limpo não sujar os RPAssets.
        // Retorna se o registro em si mudou.
        private static bool RegisterRenderer(
            UniversalRenderPipelineAsset pipeline,
            string path,
            UniversalRendererData minimap,
            PipelineSnapshot snapshot)
        {
            // Revalida logo antes de escrever: entre a pré-checagem e aqui
            // houve saves, e um AssetPostprocessor (ou OnValidate de outro
            // asset) pode ter ocupado o índice 1, trocado o renderer do
            // índice 0 ou posto outro "Minimap_Renderer" na lista.
            // Sobrescrever sem revalidar quebraria a promessa da
            // pré-checagem; abortar deixa o rollback desfazer a rodada.
            PipelineSnapshot current =
                ValidatePipeline(pipeline, path, minimap, k_RollbackSuffix);
            if (current.DefaultRenderer != snapshot.DefaultRenderer)
                throw new InvalidOperationException(
                    "renderer do índice " + k_DefaultRendererIndex + " de " +
                    path + " mudou durante o setup ('" +
                    snapshot.DefaultRenderer.name + "' -> '" +
                    current.DefaultRenderer.name + "')" + k_RollbackSuffix);
            CheckPipelineTail(current.RendererList, snapshot, minimap, path,
                              k_RollbackSuffix, finalState: false);

            bool changed = false;
            using (var serialized = new SerializedObject(pipeline))
            {
                SerializedProperty list =
                    serialized.FindProperty("m_RendererDataList");
                SerializedProperty defaultIndex =
                    serialized.FindProperty("m_DefaultRendererIndex");

                if (list.arraySize <= k_MinimapRendererIndex)
                {
                    // Aumentar o array pode duplicar o último elemento; o
                    // índice 1 é sobrescrito explicitamente logo abaixo.
                    list.arraySize = k_MinimapRendererIndex + 1;
                    changed = true;
                }

                SerializedProperty slot =
                    list.GetArrayElementAtIndex(k_MinimapRendererIndex);
                if (slot.objectReferenceValue != minimap)
                {
                    slot.objectReferenceValue = minimap;
                    changed = true;
                }

                if (defaultIndex.intValue != k_DefaultRendererIndex)
                {
                    Debug.LogWarning("[MinimapRendererSetup] " + path +
                                     ": m_DefaultRendererIndex estava " +
                                     defaultIndex.intValue + ", voltando para " +
                                     k_DefaultRendererIndex + ".");
                    defaultIndex.intValue = k_DefaultRendererIndex;
                    changed = true;
                }

                if (changed && !serialized.ApplyModifiedProperties())
                    throw new InvalidOperationException(
                        path + ": ApplyModifiedProperties do registro no " +
                        "índice " + k_MinimapRendererIndex + " falhou.");
            }

            // Divergência provada disco x memória também força o save:
            // registro já presente só em memória (escrita externa no
            // RPAsset revertendo o índice 1/default sem marcar dirty)
            // não mudaria nada aqui, não salvaria, e a verificação em
            // memória logaria OK com o disco sem o Minimap_Renderer —
            // o build leria a lista antiga. Formato não conferível
            // (binário) não força: quem reprova divergência provada
            // depois do save é o VerifyAll.
            bool diskDiverges = PipelineDiskDivergesFromMemory(
                pipeline, out bool diskProven);
            if (changed || IsAssetFileDirty(path) ||
                (diskDiverges && diskProven))
                SaveOrThrow(pipeline, path);
            return changed;
        }

        // Fora o índice 1, a lista tem que ser exatamente a do snapshot
        // da pré-checagem: renderer acrescentado, removido ou trocado no
        // índice 0/cauda por um postprocessor durante um save não pode
        // ser persistido em silêncio pelo registro nem aprovado pela
        // verificação. Antes do registro (finalState false) o índice 1
        // ainda pode estar como no snapshot (nulo/ausente) ou já com o
        // Minimap_Renderer posto por um postprocessor; no estado final
        // o tamanho é exato e quem confere o índice 1 é o VerifyPipeline.
        private static void CheckPipelineTail(
            ScriptableRendererData[] list,
            PipelineSnapshot snapshot,
            UniversalRendererData minimap,
            string path,
            string abortSuffix,
            bool finalState)
        {
            int snapshotLength = snapshot.RendererList.Length;
            int maxLength = Math.Max(snapshotLength,
                                     k_MinimapRendererIndex + 1);
            bool lengthOk = finalState
                ? list.Length == maxLength
                : list.Length >= snapshotLength && list.Length <= maxLength;
            if (!lengthOk)
                throw new InvalidOperationException(
                    "lista de renderers de " + path + " mudou de tamanho " +
                    "durante o setup (" + snapshotLength + " -> " +
                    list.Length + ")" + abortSuffix);
            for (int i = 0; i < snapshotLength; i++)
            {
                if (i == k_MinimapRendererIndex)
                    continue;
                // Identidade: referência destruída não é igual ao slot
                // nulo do snapshot, apesar do == da Unity (fake-null).
                if (!object.ReferenceEquals(list[i],
                                            snapshot.RendererList[i]))
                    throw new InvalidOperationException(
                        "renderer do índice " + i + " de " + path +
                        " mudou durante o setup" + abortSuffix);
            }
            if (!finalState && snapshotLength <= k_MinimapRendererIndex &&
                list.Length > k_MinimapRendererIndex &&
                list[k_MinimapRendererIndex] != minimap)
                throw new InvalidOperationException(
                    "índice " + k_MinimapRendererIndex + " de " + path +
                    " foi ocupado durante o setup por outro renderer" +
                    abortSuffix);
        }

        // Desfaz o que esta rodada persistiu, em ordem inversa: restaura
        // cada RPAsset tentado ao snapshot da pré-checagem (e salva) e
        // apaga o Minimap_Renderer se ele foi criado nesta rodada. A
        // limpeza de um asset pré-existente não é desfeita (feature
        // destruída não volta), mas é estado desejado/idempotente.
        // Best-effort: nunca lança (o erro original é quem propaga) e
        // nunca apaga asset ainda referenciado por um pipeline que não
        // deu para restaurar.
        private static void Rollback(
            UniversalRenderPipelineAsset pcPipeline,
            UniversalRenderPipelineAsset mobilePipeline,
            UniversalRendererData minimap,
            bool created,
            bool pcAttempted,
            PipelineSnapshot pcSnapshot,
            bool mobileAttempted,
            PipelineSnapshot mobileSnapshot)
        {
            bool pipelinesRestored = true;
            if (mobileAttempted &&
                !TryRestorePipeline(mobilePipeline, k_MobilePipelinePath,
                                    mobileSnapshot))
                pipelinesRestored = false;
            if (pcAttempted &&
                !TryRestorePipeline(pcPipeline, k_PcPipelinePath, pcSnapshot))
                pipelinesRestored = false;

            if (!created)
                return;
            // minimap destruído no meio da rodada (fake-null) não pula a
            // limpeza: o arquivo criado continua no disco e os pipelines
            // já restaurados não o referenciam (o snapshot é anterior à
            // criação). Só um minimap vivo pode ainda estar referenciado.
            bool stillReferenced = minimap != null &&
                (IsReferencedBy(pcPipeline, minimap) ||
                 IsReferencedBy(mobilePipeline, minimap));
            // Pipeline não tentado mas mexido por postprocessor durante
            // um save também impede apagar: a lista dele pode referenciar
            // o asset criado (inclusive já destruído, invisível ao ==).
            bool pipelinesMatchSnapshots =
                PipelineMatchesSnapshot(pcPipeline, pcSnapshot) &&
                PipelineMatchesSnapshot(mobilePipeline, mobileSnapshot);
            if (!pipelinesRestored || stillReferenced ||
                !pipelinesMatchSnapshots)
            {
                Debug.LogError("[MinimapRendererSetup] rollback incompleto: " +
                               k_MinimapRendererPath + " criado nesta rodada " +
                               "foi mantido porque um RPAsset não pôde ser " +
                               "restaurado ou ainda o referencia. Rodar o " +
                               "setup de novo completa o registro.");
                return;
            }
            if (!AssetFileOrMetaExists(k_MinimapRendererPath) ||
                DeleteAssetAndConfirmGone(k_MinimapRendererPath))
                Debug.LogWarning("[MinimapRendererSetup] rollback: registro " +
                                 "desfeito e " + k_MinimapRendererPath +
                                 " criado nesta rodada apagado.");
            else
                Debug.LogError("[MinimapRendererSetup] rollback não " +
                               "conseguiu apagar " + k_MinimapRendererPath +
                               " criado nesta rodada; ele ficou sem " +
                               "registro e rodar o setup de novo completa.");
        }

        private static bool TryRestorePipeline(
            UniversalRenderPipelineAsset pipeline,
            string path,
            PipelineSnapshot snapshot)
        {
            try
            {
                RestorePipelineIfDiffers(pipeline, path, snapshot);
                return true;
            }
            catch (Exception rollbackError)
            {
                Debug.LogError("[MinimapRendererSetup] rollback de " + path +
                               " falhou: " + rollbackError.Message +
                               " O estado parcial é idempotente: rodar o " +
                               "setup de novo completa o registro.");
                return false;
            }
        }

        private static void RestorePipelineIfDiffers(
            UniversalRenderPipelineAsset pipeline,
            string path,
            PipelineSnapshot snapshot)
        {
            ReadOnlySpan<ScriptableRendererData> list =
                pipeline.rendererDataList;
            using (var serialized = new SerializedObject(pipeline))
            {
                SerializedProperty serializedList =
                    serialized.FindProperty("m_RendererDataList");
                SerializedProperty serializedDefault =
                    serialized.FindProperty("m_DefaultRendererIndex");
                if (serializedList == null || !serializedList.isArray ||
                    serializedDefault == null ||
                    serializedDefault.propertyType !=
                        SerializedPropertyType.Integer)
                    throw new InvalidOperationException(
                        path + ": propriedades m_RendererDataList/" +
                        "m_DefaultRendererIndex ausentes ou com formato " +
                        "inesperado; não deu para restaurar.");

                bool same = list.Length == snapshot.RendererList.Length &&
                            serializedList.arraySize ==
                                snapshot.RendererList.Length &&
                            serializedDefault.intValue == snapshot.DefaultIndex;
                if (same)
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        // Memória E serializado, por identidade (slot
                        // com referência destruída não é o slot nulo do
                        // snapshot): divergência não pode passar como
                        // "já restaurado".
                        SerializedProperty element =
                            serializedList.GetArrayElementAtIndex(i);
                        if (!object.ReferenceEquals(
                                list[i], snapshot.RendererList[i]) ||
                            element.propertyType !=
                                SerializedPropertyType.ObjectReference ||
                            !object.ReferenceEquals(
                                element.objectReferenceValue,
                                snapshot.RendererList[i]))
                        {
                            same = false;
                            break;
                        }
                    }
                }
                // Igual ao snapshot: não salva nada. O RPAsset pode estar
                // dirty de uma edição manual anterior ao setup, e o
                // rollback não deve persistir o que não é dele.
                if (same)
                    return;

                serializedList.arraySize = snapshot.RendererList.Length;
                for (int i = 0; i < snapshot.RendererList.Length; i++)
                    serializedList.GetArrayElementAtIndex(i)
                        .objectReferenceValue = snapshot.RendererList[i];
                serializedDefault.intValue = snapshot.DefaultIndex;
                if (!serialized.ApplyModifiedProperties())
                    throw new InvalidOperationException(
                        path + ": ApplyModifiedProperties do rollback falhou.");
            }
            SaveOrThrow(pipeline, path);

            // Conferência pós-save: um postprocessor no save do rollback
            // pode ter religado o registro; sem isto o rollback diria
            // "restaurado" e apagaria um Minimap_Renderer ainda
            // referenciado (ou deixaria o registro pela metade).
            ReadOnlySpan<ScriptableRendererData> restored =
                pipeline.rendererDataList;
            bool restoredOk = restored.Length ==
                              snapshot.RendererList.Length;
            if (restoredOk)
            {
                for (int i = 0; i < restored.Length; i++)
                {
                    if (!object.ReferenceEquals(
                            restored[i], snapshot.RendererList[i]))
                    {
                        restoredOk = false;
                        break;
                    }
                }
            }
            if (restoredOk)
            {
                using (var serialized = new SerializedObject(pipeline))
                {
                    SerializedProperty serializedDefault =
                        serialized.FindProperty("m_DefaultRendererIndex");
                    restoredOk = serializedDefault != null &&
                        serializedDefault.propertyType ==
                            SerializedPropertyType.Integer &&
                        serializedDefault.intValue == snapshot.DefaultIndex;
                }
            }
            if (!restoredOk)
                throw new InvalidOperationException(
                    path + ": rollback salvou mas a lista/default não " +
                    "voltaram ao snapshot (postprocessor religou?).");
            Debug.LogWarning("[MinimapRendererSetup] rollback: " + path +
                             " restaurado ao estado anterior ao setup.");
        }

        private static bool PipelineMatchesSnapshot(
            UniversalRenderPipelineAsset pipeline,
            PipelineSnapshot snapshot)
        {
            ReadOnlySpan<ScriptableRendererData> list =
                pipeline.rendererDataList;
            if (list.Length != snapshot.RendererList.Length)
                return false;
            for (int i = 0; i < list.Length; i++)
            {
                if (!object.ReferenceEquals(list[i],
                                            snapshot.RendererList[i]))
                    return false;
            }
            return true;
        }

        private static bool IsReferencedBy(
            UniversalRenderPipelineAsset pipeline,
            UniversalRendererData minimap)
        {
            ReadOnlySpan<ScriptableRendererData> list =
                pipeline.rendererDataList;
            for (int i = 0; i < list.Length; i++)
            {
                // Identidade, não == da Unity: slot nulo/destruído não
                // pode "referenciar" um minimap destruído via fake-null.
                if (object.ReferenceEquals(list[i], minimap))
                    return true;
            }
            return false;
        }

        // Algum objeto do arquivo (principal ou sub-asset) dirty? O
        // principal limpo com uma feature dirty ainda é disco
        // desatualizado.
        private static bool IsAssetFileDirty(string path)
        {
            foreach (UnityEngine.Object asset in
                     AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset != null && EditorUtility.IsDirty(asset))
                    return true;
            }
            return false;
        }

        // A lista/mapa de features em memória é a mesma que está
        // serializada no disco? É a única forma de enxergar a religação
        // do OnValidate da URP (slot nulo preenchido com a órfã permitida
        // + mapa ressincronizado, sem EditorUtility.SetDirty): em
        // memória ela é indistinguível de um asset já limpo e salvo.
        // Retorna true (forçar save) em qualquer divergência E em
        // qualquer formato que não dê para conferir com certeza
        // (binário, YAML inesperado, erro de leitura): salvar a mais é
        // seguro, aprovar disco desatualizado não é. Só retorna false
        // com o YAML em texto conferido item a item e batendo — é o que
        // preserva o "rodar limpo não escreve nada". proven separa os
        // dois true: divergência PROVADA (YAML lido e diferente da
        // memória, ou arquivo sumido) de formato não conferível. A
        // pré-checagem trata os dois igual (força save); a verificação
        // final só reprova a provada — reprovar a não conferível
        // tornaria o setup impossível num projeto com serialização
        // binária, onde o save é a única prova que existe.
        private static bool MinimapDiskDivergesFromMemory(
            UniversalRendererData minimap, out bool proven)
        {
            proven = false;
            try
            {
                string assetPath = AssetDatabase.GetAssetPath(minimap);
                if (string.IsNullOrEmpty(assetPath) ||
                    !assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                    return true;
                string diskPath = DiskPathForAssetsPath(assetPath);
                if (!File.Exists(diskPath))
                {
                    proven = true;
                    return true;
                }
                string[] lines = File.ReadAllLines(diskPath);
                if (lines.Length == 0 ||
                    !lines[0].StartsWith("%YAML", StringComparison.Ordinal))
                    return true;

                // Só o documento YAML do asset principal: um sub-asset
                // com um campo homônimo antes dele no arquivo não pode
                // ser confundido com a lista do Minimap_Renderer (na
                // pré-checagem isso forçaria save à toa; na verificação
                // final reprovaria um disco correto).
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                        minimap, out string minimapGuid,
                        out long minimapLocalId))
                    return true;
                string documentAnchor = " &" + minimapLocalId;
                int i = 0;
                while (i < lines.Length &&
                       !(lines[i].StartsWith("--- !u!",
                                             StringComparison.Ordinal) &&
                         (lines[i].EndsWith(documentAnchor,
                                            StringComparison.Ordinal) ||
                          lines[i].Contains(documentAnchor + " "))))
                    i++;
                if (i >= lines.Length)
                    return true;
                int documentStart = i + 1;
                i++;
                while (i < lines.Length &&
                       !lines[i].StartsWith("--- ",
                                            StringComparison.Ordinal) &&
                       lines[i] != "  m_RendererFeatures:" &&
                       lines[i] != "  m_RendererFeatures: []")
                    i++;
                if (i >= lines.Length ||
                    lines[i].StartsWith("--- ", StringComparison.Ordinal))
                    return true;

                var diskFileIds = new List<long>();
                var diskGuids = new List<string>();
                if (lines[i] == "  m_RendererFeatures: []")
                {
                    i++;
                }
                else
                {
                    i++;
                    while (i < lines.Length &&
                           lines[i].StartsWith("  - ",
                                               StringComparison.Ordinal))
                    {
                        long fileId;
                        string guid;
                        if (!ParseDiskFeatureReference(lines[i], out fileId,
                                                       out guid))
                            return true;
                        diskFileIds.Add(fileId);
                        diskGuids.Add(guid);
                        i++;
                    }
                }

                if (i >= lines.Length ||
                    !lines[i].StartsWith("  m_RendererFeatureMap:",
                                         StringComparison.Ordinal))
                    return true;
                string mapValue = lines[i]
                    .Substring("  m_RendererFeatureMap:".Length).Trim();
                i++;
                var diskMap = new List<long>();
                if (mapValue.Length == 0)
                {
                    // Mapa vazio, ou em forma de lista YAML.
                    while (i < lines.Length &&
                           lines[i].StartsWith("  - ",
                                               StringComparison.Ordinal))
                    {
                        long entry;
                        if (!long.TryParse(lines[i].Substring(4).Trim(),
                                           out entry))
                            return true;
                        diskMap.Add(entry);
                        i++;
                    }
                }
                else if (mapValue != "[]")
                {
                    // List<long> em YAML de texto sai como hex dos
                    // int64 little-endian concatenados (conferido no
                    // PC_Renderer.asset); outro formato = não conferido.
                    if (mapValue.Length % 16 != 0)
                        return true;
                    for (int offset = 0; offset < mapValue.Length;
                         offset += 16)
                    {
                        long entry = 0;
                        for (int b = 0; b < 8; b++)
                        {
                            byte part = Convert.ToByte(
                                mapValue.Substring(offset + b * 2, 2), 16);
                            entry |= (long)part << (8 * b);
                        }
                        diskMap.Add(entry);
                    }
                }

                List<ScriptableRendererFeature> features =
                    minimap.rendererFeatures;
                if (features == null ||
                    diskFileIds.Count != features.Count)
                {
                    proven = true;
                    return true;
                }
                for (int n = 0; n < features.Count; n++)
                {
                    if (features[n] == null)
                    {
                        if (diskFileIds[n] != 0 ||
                            !string.IsNullOrEmpty(diskGuids[n]))
                        {
                            proven = true;
                            return true;
                        }
                        continue;
                    }
                    string guid;
                    long localId;
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                            features[n], out guid, out localId))
                        return true;
                    // Referência a outro arquivo sem guid no disco
                    // resolveria para um sub-asset deste arquivo (ou
                    // nulo), não para a feature em memória: divergência
                    // provada, não formato não conferível. Só sub-asset
                    // deste arquivo pode omitir o guid.
                    if (diskFileIds[n] != localId ||
                        (!string.IsNullOrEmpty(diskGuids[n]) &&
                         !string.Equals(diskGuids[n], guid,
                                        StringComparison.OrdinalIgnoreCase)) ||
                        (string.IsNullOrEmpty(diskGuids[n]) &&
                         !string.Equals(guid, minimapGuid,
                                        StringComparison.OrdinalIgnoreCase)))
                    {
                        proven = true;
                        return true;
                    }
                }

                using (var serialized = new SerializedObject(minimap))
                {
                    SerializedProperty featureMap =
                        serialized.FindProperty("m_RendererFeatureMap");
                    if (featureMap == null || !featureMap.isArray)
                        return true;
                    if (featureMap.arraySize != diskMap.Count)
                    {
                        proven = true;
                        return true;
                    }
                    for (int n = 0; n < diskMap.Count; n++)
                    {
                        if (featureMap.GetArrayElementAtIndex(n)
                                .longValue != diskMap[n])
                        {
                            proven = true;
                            return true;
                        }
                    }
                }

                // Nome/mode/native render pass/postProcessData também
                // são relidos do disco: conferir só lista/mapa deixava
                // escrita externa (ou postprocessor escrevendo direto
                // no arquivo durante um save) trocar qualquer um deles
                // sem marcar dirty, e a verificação em memória logaria
                // OK com o disco diferente — nome trocado, por exemplo,
                // faz o runtime não reconhecer o renderer no índice 1.
                // Campo ausente/inesperado no YAML = não conferível
                // (força save na pré-checagem, não reprova na final);
                // campo presente e diferente = divergência provada.
                string diskName = null;
                int? diskNativeRenderPass = null;
                int? diskRenderingMode = null;
                string diskPostProcessLine = null;
                for (int n = documentStart; n < lines.Length &&
                         !lines[n].StartsWith("--- ",
                                              StringComparison.Ordinal);
                     n++)
                {
                    if (lines[n].StartsWith("  m_Name:",
                                            StringComparison.Ordinal))
                        diskName = lines[n]
                            .Substring("  m_Name:".Length).Trim();
                    else if (lines[n].StartsWith(
                                 "  m_UseNativeRenderPass:",
                                 StringComparison.Ordinal))
                    {
                        if (!int.TryParse(lines[n].Substring(
                                              "  m_UseNativeRenderPass:"
                                                  .Length).Trim(),
                                          out int value))
                            return true;
                        diskNativeRenderPass = value;
                    }
                    else if (lines[n].StartsWith("  m_RenderingMode:",
                                                 StringComparison.Ordinal))
                    {
                        if (!int.TryParse(lines[n].Substring(
                                              "  m_RenderingMode:".Length)
                                              .Trim(), out int value))
                            return true;
                        diskRenderingMode = value;
                    }
                    else if (lines[n].StartsWith("  postProcessData:",
                                                 StringComparison.Ordinal))
                        diskPostProcessLine = lines[n];
                }
                if (diskName == null || diskNativeRenderPass == null ||
                    diskRenderingMode == null ||
                    diskPostProcessLine == null)
                    return true;
                // Nome com aspas/escape YAML não é comparável como
                // texto puro; o nome esperado é simples, então aspas
                // aqui já divergem dele em memória na verificação.
                if (diskName.StartsWith("'", StringComparison.Ordinal) ||
                    diskName.StartsWith("\"", StringComparison.Ordinal))
                    return true;
                if (diskName != minimap.name ||
                    diskNativeRenderPass.Value !=
                        (minimap.useNativeRenderPass ? 1 : 0) ||
                    diskRenderingMode.Value != (int)minimap.renderingMode)
                {
                    proven = true;
                    return true;
                }
                if (!ParseDiskFeatureReference(diskPostProcessLine,
                                               out long diskPostFileId,
                                               out string diskPostGuid))
                    return true;
                if (minimap.postProcessData == null)
                {
                    if (diskPostFileId != 0 ||
                        !string.IsNullOrEmpty(diskPostGuid))
                    {
                        proven = true;
                        return true;
                    }
                }
                else
                {
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                            minimap.postProcessData, out string postGuid,
                            out long postLocalId))
                        return true;
                    if (diskPostFileId != postLocalId ||
                        (!string.IsNullOrEmpty(diskPostGuid) &&
                         !string.Equals(diskPostGuid, postGuid,
                                        StringComparison.OrdinalIgnoreCase)) ||
                        (string.IsNullOrEmpty(diskPostGuid) &&
                         !string.Equals(postGuid, minimapGuid,
                                        StringComparison.OrdinalIgnoreCase)))
                    {
                        proven = true;
                        return true;
                    }
                }
                proven = true;
                return false;
            }
            catch
            {
                proven = false;
                return true;
            }
        }

        // Idem para um RPAsset: m_RendererDataList/m_DefaultRendererIndex
        // em memória são os mesmos serializados no disco? Sem esta
        // releitura, escrita externa no RPAsset durante um save (ou
        // antes da rodada, com o registro já presente em memória)
        // revertia o índice 1/default sem marcar dirty, o registro não
        // salvava nada e a verificação em memória logava OK — o build
        // leria o RPAsset sem o Minimap_Renderer no índice 1. Mesma
        // semântica de proven do MinimapDiskDivergesFromMemory:
        // divergência provada força save no registro e reprova na
        // verificação final; formato não conferível não faz nenhum
        // dos dois.
        private static bool PipelineDiskDivergesFromMemory(
            UniversalRenderPipelineAsset pipeline, out bool proven)
        {
            proven = false;
            try
            {
                string assetPath = AssetDatabase.GetAssetPath(pipeline);
                if (string.IsNullOrEmpty(assetPath) ||
                    !assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                    return true;
                string diskPath = DiskPathForAssetsPath(assetPath);
                if (!File.Exists(diskPath))
                {
                    proven = true;
                    return true;
                }
                string[] lines = File.ReadAllLines(diskPath);
                if (lines.Length == 0 ||
                    !lines[0].StartsWith("%YAML", StringComparison.Ordinal))
                    return true;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                        pipeline, out string pipelineGuid,
                        out long pipelineLocalId))
                    return true;
                string documentAnchor = " &" + pipelineLocalId;
                int i = 0;
                while (i < lines.Length &&
                       !(lines[i].StartsWith("--- !u!",
                                             StringComparison.Ordinal) &&
                         (lines[i].EndsWith(documentAnchor,
                                            StringComparison.Ordinal) ||
                          lines[i].Contains(documentAnchor + " "))))
                    i++;
                if (i >= lines.Length)
                    return true;
                int documentStart = i + 1;

                var diskFileIds = new List<long>();
                var diskGuids = new List<string>();
                int? diskDefaultIndex = null;
                bool foundList = false;
                for (int n = documentStart; n < lines.Length &&
                         !lines[n].StartsWith("--- ",
                                              StringComparison.Ordinal);
                     n++)
                {
                    if (lines[n] == "  m_RendererDataList:" ||
                        lines[n] == "  m_RendererDataList: []")
                    {
                        foundList = true;
                        if (lines[n].EndsWith("[]",
                                              StringComparison.Ordinal))
                            continue;
                        while (n + 1 < lines.Length &&
                               lines[n + 1].StartsWith(
                                   "  - ", StringComparison.Ordinal))
                        {
                            n++;
                            if (!ParseDiskFeatureReference(
                                    lines[n], out long fileId,
                                    out string guid))
                                return true;
                            diskFileIds.Add(fileId);
                            diskGuids.Add(guid);
                        }
                    }
                    else if (lines[n].StartsWith(
                                 "  m_DefaultRendererIndex:",
                                 StringComparison.Ordinal))
                    {
                        if (!int.TryParse(lines[n].Substring(
                                              "  m_DefaultRendererIndex:"
                                                  .Length).Trim(),
                                          out int value))
                            return true;
                        diskDefaultIndex = value;
                    }
                }
                if (!foundList || diskDefaultIndex == null)
                    return true;

                ReadOnlySpan<ScriptableRendererData> list =
                    pipeline.rendererDataList;
                if (diskFileIds.Count != list.Length)
                {
                    proven = true;
                    return true;
                }
                for (int n = 0; n < list.Length; n++)
                {
                    if (list[n] == null)
                    {
                        // Slot nulo em memória com referência no disco
                        // é renderer faltando (guid retido, asset
                        // ausente): não é divergência provada — forçar
                        // save apagaria o guid retido de um renderer da
                        // cauda que pode voltar. Não conferível: não
                        // força save nem reprova. (No índice 1 quem
                        // confere é a comparação com o Minimap_Renderer
                        // em memória, que nunca é nulo na verificação.)
                        if (diskFileIds[n] != 0 ||
                            !string.IsNullOrEmpty(diskGuids[n]))
                            return true;
                        continue;
                    }
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                            list[n], out string guid, out long localId))
                        return true;
                    if (diskFileIds[n] != localId ||
                        (!string.IsNullOrEmpty(diskGuids[n]) &&
                         !string.Equals(diskGuids[n], guid,
                                        StringComparison.OrdinalIgnoreCase)) ||
                        (string.IsNullOrEmpty(diskGuids[n]) &&
                         !string.Equals(guid, pipelineGuid,
                                        StringComparison.OrdinalIgnoreCase)))
                    {
                        proven = true;
                        return true;
                    }
                }

                using (var serialized = new SerializedObject(pipeline))
                {
                    SerializedProperty serializedDefault =
                        serialized.FindProperty("m_DefaultRendererIndex");
                    if (serializedDefault == null ||
                        serializedDefault.propertyType !=
                            SerializedPropertyType.Integer)
                        return true;
                    if (diskDefaultIndex.Value != serializedDefault.intValue)
                    {
                        proven = true;
                        return true;
                    }
                }
                proven = true;
                return false;
            }
            catch
            {
                proven = false;
                return true;
            }
        }

        // Item da lista em disco: "  - {fileID: 123}" (sub-asset deste
        // arquivo), "  - {fileID: 123, guid: abc..., type: 2}" (externo)
        // ou "  - {fileID: 0}" (slot nulo).
        private static bool ParseDiskFeatureReference(
            string line, out long fileId, out string guid)
        {
            fileId = 0;
            guid = null;
            int fileIdAt = line.IndexOf("fileID:", StringComparison.Ordinal);
            if (fileIdAt < 0)
                return false;
            string rest = line.Substring(fileIdAt + "fileID:".Length);
            int end = rest.IndexOfAny(new[] { ',', '}' });
            if (end < 0 ||
                !long.TryParse(rest.Substring(0, end).Trim(), out fileId))
                return false;
            int guidAt = line.IndexOf("guid:", StringComparison.Ordinal);
            if (guidAt >= 0)
            {
                string guidRest = line.Substring(guidAt + "guid:".Length);
                int guidEnd = guidRest.IndexOfAny(new[] { ',', '}' });
                if (guidEnd < 0)
                    return false;
                guid = guidRest.Substring(0, guidEnd).Trim();
            }
            return true;
        }

        // SaveAssetIfDirty falha em silêncio (arquivo somente-leitura,
        // lock de VCS): sem esta checagem o setup logaria OK — e em
        // batchmode sairia 0 — sem ter gravado nada. Dirty que sobra
        // depois do save, no principal ou em sub-asset, é a evidência
        // da falha.
        private static void SaveOrThrow(ScriptableObject asset, string path)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            if (IsAssetFileDirty(path))
                throw new InvalidOperationException(
                    "falha ao salvar " + path + " (arquivo somente-leitura " +
                    "ou travado?); o asset continua dirty em memória.");
        }

        private static PostProcessData FindPostProcessData(
            UniversalRenderPipelineAsset pcPipeline,
            UniversalRenderPipelineAsset mobilePipeline)
        {
            // Só candidato persistido como asset: copiar uma instância em
            // memória do renderer padrão perderia a referência no save do
            // Minimap_Renderer, e a verificação em memória aprovaria um
            // disco sem postProcessData.
            PostProcessData fromPc = PostProcessDataOfDefaultRenderer(pcPipeline);
            if (fromPc != null &&
                !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(fromPc)))
                return fromPc;

            PostProcessData fromMobile =
                PostProcessDataOfDefaultRenderer(mobilePipeline);
            if (fromMobile != null &&
                !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(fromMobile)))
                return fromMobile;

            return AssetDatabase.LoadAssetAtPath<PostProcessData>(
                k_DefaultPostProcessDataPath);
        }

        private static PostProcessData PostProcessDataOfDefaultRenderer(
            UniversalRenderPipelineAsset pipeline)
        {
            ReadOnlySpan<ScriptableRendererData> list = pipeline.rendererDataList;
            if (list.Length == 0)
                return null;
            var data = list[k_DefaultRendererIndex] as UniversalRendererData;
            return data != null ? data.postProcessData : null;
        }

        // Leitura de volta do estado final, revalidando as mesmas
        // invariantes da pré-checagem; se não bater, o Setup falha (e em
        // batchmode sai com código 1) em vez de logar um OK falso, e o
        // rollback desfaz o registro desta rodada.
        private static void VerifyAll(
            UniversalRenderPipelineAsset pcPipeline,
            UniversalRenderPipelineAsset mobilePipeline,
            UniversalRendererData minimap,
            MinimapExpectation expectation,
            PipelineSnapshot pcSnapshot,
            PipelineSnapshot mobileSnapshot)
        {
            VerifyMinimap(minimap, expectation);
            // Variante de caixa criada por postprocessor durante um save
            // também reprova (a pré-checagem só prova o estado inicial).
            EnsureNoCaseVariantOfMinimapRenderer(minimap, k_RollbackSuffix);
            VerifyPipeline(pcPipeline, k_PcPipelinePath, minimap, pcSnapshot);
            VerifyPipeline(mobilePipeline, k_MobilePipelinePath, minimap,
                           mobileSnapshot);

            // Save verificado: o estado acima tem que ser o do disco,
            // não só o da memória. Dirty limpo não prova isso sozinho:
            // a religação do OnValidate (slot nulo + órfã) não marca
            // dirty, e um postprocessor escrevendo direto no arquivo
            // durante um save também não — nos dois casos a memória
            // passaria e o build leria o disco desatualizado. Só
            // reprova divergência provada (YAML lido e diferente);
            // formato não conferível já forçou o save na pré-checagem.
            if (MinimapDiskDivergesFromMemory(minimap, out bool proven) &&
                proven)
                throw new InvalidOperationException(
                    "verificação falhou: lista/mapa de features (ou " +
                    "nome/mode/native render pass/postProcessData) de " +
                    k_MinimapRendererPath + " no disco diverge da memória " +
                    "depois do save (religação do OnValidate ou escrita " +
                    "externa durante a rodada?)" + k_RollbackSuffix);
            // Idem os RPAssets: sem reler a lista/default deles do
            // disco, escrita externa durante o save do outro RPAsset
            // revertia o registro sem marcar dirty e o OK saía com o
            // disco sem Minimap_Renderer no índice 1.
            foreach (var (pipeline, path) in new[]
                     {
                         (pcPipeline, k_PcPipelinePath),
                         (mobilePipeline, k_MobilePipelinePath),
                     })
            {
                if (PipelineDiskDivergesFromMemory(pipeline,
                                                   out bool pipelineProven) &&
                    pipelineProven)
                    throw new InvalidOperationException(
                        "verificação falhou: m_RendererDataList/" +
                        "m_DefaultRendererIndex de " + path + " no disco " +
                        "diverge da memória depois do save (escrita " +
                        "externa durante a rodada?)" + k_RollbackSuffix);
            }
            if (IsAssetFileDirty(k_MinimapRendererPath) ||
                IsAssetFileDirty(k_PcPipelinePath) ||
                IsAssetFileDirty(k_MobilePipelinePath))
                throw new InvalidOperationException(
                    "verificação falhou: " + k_MinimapRendererPath + ", " +
                    k_PcPipelinePath + " ou " + k_MobilePipelinePath +
                    " continua dirty depois do save.");
        }

        private static void VerifyMinimap(
            UniversalRendererData minimap,
            MinimapExpectation expectation)
        {
            if (minimap.name != k_MinimapRendererName)
                throw new InvalidOperationException(
                    "verificação falhou: nome interno de " +
                    k_MinimapRendererPath + " não é '" +
                    k_MinimapRendererName + "'.");

            // O asset registrado tem que ser o principal do caminho
            // combinado, não um clone em memória nem sub-asset de outro
            // arquivo que um postprocessor tenha trocado no meio. A
            // comparação de caminho ignora maiúsculas: um arquivo
            // pré-existente pode ter o nome em outra caixa no disco.
            if (!string.Equals(AssetDatabase.GetAssetPath(minimap),
                               k_MinimapRendererPath,
                               StringComparison.OrdinalIgnoreCase) ||
                AssetDatabase.LoadMainAssetAtPath(k_MinimapRendererPath) !=
                    (UnityEngine.Object)minimap)
                throw new InvalidOperationException(
                    "verificação falhou: o renderer registrado não é o " +
                    "asset principal de " + k_MinimapRendererPath + ".");

            if (minimap.rendererFeatures == null)
                throw new InvalidOperationException(
                    "verificação falhou: Minimap_Renderer sem lista de " +
                    "renderer features.");

            var seen = new HashSet<ScriptableRendererFeature>();
            foreach (ScriptableRendererFeature feature in minimap.rendererFeatures)
            {
                if (feature == null)
                    throw new InvalidOperationException(
                        "verificação falhou: Minimap_Renderer ainda tem " +
                        "slot nulo na lista de renderer features.");
                if (IsBlockedFeature(feature))
                    throw new InvalidOperationException(
                        "verificação falhou: Minimap_Renderer ainda tem " +
                        feature.GetType().Name + ".");
                if (!seen.Add(feature))
                    throw new InvalidOperationException(
                        "verificação falhou: Minimap_Renderer tem a " +
                        "feature '" + feature.name + "' duplicada.");
                if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(feature)))
                    throw new InvalidOperationException(
                        "verificação falhou: feature '" + feature.name +
                        "' do Minimap_Renderer não é um asset persistido; " +
                        "o disco não tem essa referência.");
            }

            if (minimap.postProcessData != null &&
                string.IsNullOrEmpty(
                    AssetDatabase.GetAssetPath(minimap.postProcessData)))
                throw new InvalidOperationException(
                    "verificação falhou: postProcessData do " +
                    "Minimap_Renderer não é um asset persistido; o disco " +
                    "não tem essa referência.");

            // Estado esperado capturado antes da primeira escrita:
            // feature permitida removida/acrescentada/trocada,
            // postProcessData trocado/anulado ou mode/native render
            // pass virado por um postprocessor durante um save reprova
            // aqui em vez de virar OK silencioso.
            if (minimap.rendererFeatures.Count != expectation.Features.Length)
                throw new InvalidOperationException(
                    "verificação falhou: Minimap_Renderer tem " +
                    minimap.rendererFeatures.Count + " feature(s), " +
                    "esperado " + expectation.Features.Length + ".");
            for (int i = 0; i < expectation.Features.Length; i++)
            {
                if (minimap.rendererFeatures[i] != expectation.Features[i])
                    throw new InvalidOperationException(
                        "verificação falhou: feature do índice " + i +
                        " do Minimap_Renderer mudou durante o setup.");
            }
            if (minimap.postProcessData != expectation.PostProcessData)
                throw new InvalidOperationException(
                    "verificação falhou: postProcessData do " +
                    "Minimap_Renderer mudou durante o setup.");
            if (minimap.renderingMode != expectation.RenderingMode ||
                minimap.useNativeRenderPass !=
                    expectation.UseNativeRenderPass)
                throw new InvalidOperationException(
                    "verificação falhou: rendering mode/native render " +
                    "pass do Minimap_Renderer mudou durante o setup.");

            foreach (UnityEngine.Object asset in
                     AssetDatabase.LoadAllAssetsAtPath(k_MinimapRendererPath))
            {
                if (asset == null)
                    throw new InvalidOperationException(
                        "verificação falhou: " + k_MinimapRendererPath +
                        " ainda tem sub-asset nulo (script faltando).");
                if (asset == minimap)
                    continue;
                var subFeature = asset as ScriptableRendererFeature;
                if (subFeature == null)
                    throw new InvalidOperationException(
                        "verificação falhou: " + k_MinimapRendererPath +
                        " ainda tem sub-asset '" + asset.name + "' que não " +
                        "é renderer feature.");
                if (!seen.Contains(subFeature))
                    throw new InvalidOperationException(
                        "verificação falhou: " + k_MinimapRendererPath +
                        " ainda tem a feature '" + subFeature.name +
                        "' órfã, fora da lista.");
            }
            if (BlockedSubAssetsOfMinimap(minimap).Count > 0)
                throw new InvalidOperationException(
                    "verificação falhou: " + k_MinimapRendererPath +
                    " ainda tem sub-asset bloqueado (decal/SSAO).");

            using (var serialized = new SerializedObject(minimap))
            {
                SerializedProperty featureList =
                    serialized.FindProperty("m_RendererFeatures");
                SerializedProperty featureMap =
                    serialized.FindProperty("m_RendererFeatureMap");
                if (featureList == null || !featureList.isArray ||
                    featureMap == null || !featureMap.isArray ||
                    featureList.arraySize != minimap.rendererFeatures.Count)
                    throw new InvalidOperationException(
                        "verificação falhou: m_RendererFeatures/" +
                        "m_RendererFeatureMap de " + k_MinimapRendererPath +
                        " ausentes ou com formato inesperado.");
                for (int i = 0; i < minimap.rendererFeatures.Count; i++)
                {
                    SerializedProperty element =
                        featureList.GetArrayElementAtIndex(i);
                    if (element.propertyType !=
                            SerializedPropertyType.ObjectReference ||
                        element.objectReferenceValue !=
                            (UnityEngine.Object)minimap.rendererFeatures[i])
                        throw new InvalidOperationException(
                            "verificação falhou: m_RendererFeatures " +
                            "serializada diverge da lista em memória no " +
                            "índice " + i + ".");
                }
                for (int i = 0; i < featureMap.arraySize; i++)
                {
                    if (featureMap.GetArrayElementAtIndex(i).propertyType !=
                        SerializedPropertyType.Integer)
                        throw new InvalidOperationException(
                            "verificação falhou: m_RendererFeatureMap com " +
                            "formato inesperado no índice " + i + ".");
                }
                if (!FeatureMapMatches(featureMap, minimap.rendererFeatures))
                    throw new InvalidOperationException(
                        "verificação falhou: m_RendererFeatureMap de " +
                        k_MinimapRendererPath +
                        " fora de sincronia com a lista de features.");
            }
        }

        private static void VerifyPipeline(
            UniversalRenderPipelineAsset pipeline,
            string path,
            UniversalRendererData minimap,
            PipelineSnapshot snapshot)
        {
            // Mesmas invariantes da pré-checagem (outro renderer com o
            // mesmo nome, Minimap_Renderer fora do índice 1, lista
            // serializada em sincronia, renderers persistidos): um save
            // ou postprocessor no meio da rodada não pode ter quebrado
            // nenhuma delas sem a verificação reprovar.
            ValidatePipeline(pipeline, path, minimap, k_RollbackSuffix);

            ReadOnlySpan<ScriptableRendererData> list = pipeline.rendererDataList;
            if (list.Length <= k_MinimapRendererIndex ||
                list[k_MinimapRendererIndex] != minimap ||
                list[k_DefaultRendererIndex] != snapshot.DefaultRenderer)
                throw new InvalidOperationException(
                    "verificação falhou: Minimap_Renderer não está no índice " +
                    k_MinimapRendererIndex + " de " + path +
                    ", ou o renderer do índice " + k_DefaultRendererIndex +
                    " mudou.");
            CheckPipelineTail(list.ToArray(), snapshot, minimap, path,
                              k_RollbackSuffix, finalState: true);

            using (var serialized = new SerializedObject(pipeline))
            {
                SerializedProperty defaultIndex =
                    serialized.FindProperty("m_DefaultRendererIndex");
                if (defaultIndex == null ||
                    defaultIndex.propertyType !=
                        SerializedPropertyType.Integer ||
                    defaultIndex.intValue != k_DefaultRendererIndex)
                    throw new InvalidOperationException(
                        "verificação falhou: m_DefaultRendererIndex de " + path +
                        " não é " + k_DefaultRendererIndex + ".");
            }
        }
    }
}
