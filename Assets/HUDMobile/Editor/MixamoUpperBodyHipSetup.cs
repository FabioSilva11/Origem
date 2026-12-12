// FRENTE INTEGRAÇÃO ANIMATOR MIXAMO (2026-12-11/12): cria/atualiza
// no ShooterAnimator.controller, a partir dos clipes Mixamo JÁ
// importados em Assets/HUDMobile/Animations/Mixamo/ (busca por
// trecho do nome do clipe, nunca clipe do template):
//
//   Camada UpperBodyHip (Override, mesma máscara da UpperBody,
//   peso default 0 — quem modula é o HudHipCarryPose):
//     HipEmpty       (sem motion; HipUnarmed=true)
//     HipReload      (Reload_10; HipReloading=true, armado)
//     HipFire        (Firing_Rifle; HipFiring=true, armado,
//                     sem recarregar) — a pistola TAMBÉM atira
//                     neste estado: não há clipe "pistol shooting"
//                     no lote Mixamo do Fabio, então o tiro de
//                     pistola reusa o Firing Rifle do rifle
//                     (tronco/braços de rifle com pistola na mão;
//                     trocar quando houver clipe próprio).
//     HipCrouch      (Crouch_To_Standing_With_Rifle_13;
//                     HipCrouched=true, sem recarregar/atirar)
//     HipPistolCarry (Pistol_Idle_16; HipPistol=true, sem
//                     recarregar/atirar/agachar)
//     HipCarry       (BlendTree Speed: Rifle_Aiming_Idle @0 +
//                     Strafe @3 + Rifle_Run__1__4 @6,8 — correr
//                     com a arma pra frente; armado, nenhum dos
//                     acima)
//   Prioridade das transições AnyState (ordem de adição, com
//   condições mutuamente exclusivas p/ nenhum estado "vazar" p/
//   outro enquanto o bool dele estiver ligado):
//     unarmed > reload > fire > crouch > pistolCarry > carry.
//
//   Camada PunchUpperBody (índice seguinte, mesma máscara, peso
//   default 0): PunchEmpty (default, sem motion) e Punch
//   (Punching_Bag_1, speed 2.5), AnyState pelo trigger EXISTENTE
//   "Punch" (WeaponController.TryPunch; criado aqui se faltar) e
//   saída Punch->PunchEmpty com exitTime 0.35/duração 0.15. O
//   peso sobe p/ 1 no HudHipCarryPose enquanto o estado Punch
//   está ativo (local e remoto, por leitura de estado).
//
//   Registro NetworkAnimator: após salvar o controller, carrega
//   Armature_Shooter e [BB] ShooterPlayer via
//   PrefabUtility.LoadPrefabContents, força o OnValidate do
//   NetworkAnimator (é ele que registra parâmetros novos com
//   Synchronize=true — conferido no fonte do pacote NGO), marca
//   dirty e salva no mesmo caminho. Sem isso os bools Hip* não
//   chegam às cópias remotas.
//
// SERIALIZAÇÃO (bug corrigido 2026-12-11): AnimatorStateMachine
// criada com `new` NÃO entra no .controller sozinha — sem
// AssetDatabase.AddObjectToAsset a camada serializa com
// m_StateMachine {fileID: 0} e estados/transições criados nela
// somem no save (AddState/AddAnyStateTransition só registram o
// sub-asset se a SM já estiver dentro de um asset; era por isso
// que só o HipCarryBlend, com AddObjectToAsset explícito,
// sobrevivia órfão no YAML). EnsureLayer registra a SM ANTES de
// criar qualquer estado e REPARA camada existente com SM nula
// (recria a SM; os estados são recriados pelo fluxo normal);
// EnsureSubAsset garante SM/estado/BlendTree/transição como
// sub-assets do controller sem duplicar quem já é.
//
// ENDURECIMENTO (auditoria 2026-12-11): EnsureSubAsset confere o
// CAMINHO (sub-asset de OUTRO asset não conta como registrado —
// SM/estado/tree estrangeiro é substituído por um novo registrado
// aqui, sem destruir o estrangeiro); camada existente é
// normalizada (máscara/Override/peso 0/IK/synced) mesmo com SM
// válida, duplicatas de camada/estado são removidas, e as
// camadas gerenciadas são forçadas p/ os índices 2/3 (Hip antes
// de Punch, logo após a UpperBody); estado opcional cujo clipe
// sumiu é REMOVIDO (antes o Punch velho continuava ativo sem
// clipe, pois o ClearAnyState ficava dentro do if do clipe);
// transições de estado/entry velhas dos estados gerenciados são
// limpas (só AnyState manda); parâmetro existente com tipo
// errado/duplicado aborta ANTES de mutar; FindClip respeita a
// ordem dos fragmentos (exato antes do genérico); no fim,
// ValidateBuilt confere o grafo inteiro em memória (só salva se
// passar) e, após SaveAssets+reimport forçado, VerifySaved
// relê o controller do disco e confere SM/estados/blend — prova
// de serialização, não só de memória. Destruição de sub-asset só
// acontece p/ objeto deste controller (ou sem asset).
//
// ENDURECIMENTO 3 (auditoria 2026-12-12): sub-asset gerenciado
// ÓRFÃO no YAML (SM UpperBodyHip/PunchUpperBody, estado Hip*/Punch
// ou HipCarryBlend de execução quebrada, fora de qualquer camada;
// transição inalcançável vinculada idem — ver endurecimento 4)
// é podado com a subárvore
// dele antes de validar — antes ele ficava p/ sempre no arquivo e
// cada reparo acumulava outro. Alcançável = a partir de qualquer
// camada, seguindo destino de transição fora da lista de estados;
// filho de órfão ainda alcançado por outra camada é poupado.
// ValidateBuilt e VerifySaved conferem que não sobrou órfão
// gerenciado (em memória e no disco). Nome da SM existente é
// normalizado p/ o nome da camada. Órfão com nome NÃO gerenciado
// (SM/estado/tree da Base/UpperBody) não é tocado.
//
// ENDURECIMENTO 4 (auditoria 2026-12-12): o registro nos
// prefabs procurava GetType().Name == "NetworkAnimator", mas o
// componente real é ShooterAnimator : NetworkAnimator — nunca
// achava, e os bools Hip* nunca eram registrados p/ sincronizar
// (multiplayer quebrado em silêncio). Agora casa pela hierarquia
// de tipos, processa TODOS os NetworkAnimator do prefab, força
// Synchronize=true nos Hip* (o OnValidate do NGO preserva um
// false existente) e só salva/loga sucesso se as entradas
// Hip* existirem sincronizadas; senão erro alto e prefab
// intacto. Destino/defaultState de transição de OUTRA camada
// protege estado/SM/tree de destruição e de mutação (antes só
// a lista de estados contava: estado compartilhado só como
// destino era sobrescrito/destruído, quebrando a outra camada,
// ex. a mira); transição compartilhada com outra SM não é
// destruída ao limpar AnyState/entry/saídas; HipCarryBlend
// referenciado fora do HipCarry não é reaproveitado/mutado;
// syncedLayerIndex das demais camadas é remapeado quando
// duplicata sai ou a ordem muda (índice cru apontaria p/ outra
// camada); default dos parâmetros gerenciados é normalizado
// (Hip*=false, Speed=0) e conferido em memória e no disco;
// órfão transição/behaviour sem vínculo gerenciado (destino/
// condição Hip*) não é podado nem cobrado — pode ser da
// Base/UpperBody; UpperBody fora do índice 1 só aborta se
// camadas não gerenciadas impedirem Hip=2/Punch=3 (gerenciada
// arrastada p/ antes da UpperBody é reparada pela ordem).
//
// ENDURECIMENTO 5 (auditoria 2026-12-12): referência INTERNA
// da camada gerenciada (defaultState da própria SM, transição
// de estado mantido p/ dentro de sub-SM podada) não protege o
// alvo da destruição — antes o estado podado sobrevivia órfão
// e, com nome não gerenciado, vazava no YAML p/ sempre (a poda
// de órfãos só conhece nomes gerenciados). Motion BlendTree
// antiga substituída (EnsureState/ConfigureCarryTree) é
// destruída se ninguém mais a alcança, em vez de virar órfã
// idem. Entrada Hip* duplicada no NetworkAnimator é forçada
// em TODAS as cópias, não só na primeira. O save é
// SaveAssetIfDirty(controller), não SaveAssets: não persiste
// asset sujo alheio que esteja aberto no editor. Filho nulo
// na SM (YAML quebrado) é filtrado em vez de quebrar o setup
// antes da validação. ValidateBuilt/VerifySaved também
// conferem nome da SM/tree, speed/WD/behaviours dos estados,
// offset das transições e min/max threshold do HipCarryBlend.
//
// ENDURECIMENTO 6 (auditoria 2026-12-12, gate exato do
// pipeline): TODOS os clipes são obrigatórios no preflight
// (AimingIdle/Strafe/RifleRun p/ o blend 0/3/6,8, Firing,
// Reload, PistolIdle, Crouch, Punch) — substitui o "clipe
// opcional pula o estado" do endurecimento 2: com clipe
// faltando, aborta SEM alterar nada e preserva o grafo salvo
// anterior, em vez de salvar grafo degradado (sem Punch o
// gate do pipeline reprova; sem RifleRun/Reload o gate até
// aceita o subconjunto e a regressão passava em silêncio).
// UpperBody duplicada ou com SM nula também aborta no
// preflight (o gate exige única no índice 1 com SM; este
// setup não toca a UpperBody p/ reparar). ValidateBuilt e
// VerifySaved conferem o restante do grafo exato do gate:
// unicidade UpperBody/Hip/Punch, SMs distintas e não-nulas,
// syncedLayerAffectsTiming desligado, estado sem parâmetro/
// tag, transição sem destino-SM, sem interrupção e com
// threshold de condição 0, hasFixedDuration também no
// enter/exit do Punch (exit sem condição e sem self), e
// filho do HipCarryBlend com cycleOffset/mirror/
// directBlendParameter canônicos. Antes do save, TODOS os
// objetos gerenciados são marcados dirty (não só SMs/
// controller). Validação em memória reprovada reverte o
// controller p/ o estado em disco (reimport forçado): o
// grafo inválido não fica sujo na sessão p/ um SaveAssets
// posterior persistir, e API/YAML do gate leem o mesmo.
//
// ENDURECIMENTO 7 (auditoria 2026-12-12): behaviour/motions da
// CAMADA gerenciada também são limpos e conferidos (antes só
// SM/estado: behaviour de camada sobrevivia ao rerun e o
// m_Motions de um syncedLayerIndex antigo ficava no YAML);
// behaviour/motion referenciado por camada (inclusive Base)
// entra no conjunto alcançável e não é destruído pela limpeza
// de estado/SM. Transição sem exitTime nasce com exitTime 0
// (o default 0,75 do construtor não fica no YAML), o
// HipCarryBlend reaproveitado é registrado/hideFlags e
// blendParameterY/normalizedBlendValues/posição dos filhos
// são canônicos, default de parâmetro gerenciado é zero nos
// três campos e a pilha exata inclui Base Layer única com SM
// no índice 0 (preflight aborta sem mutar, como a UpperBody).
//
// ENDURECIMENTO 8 (auditoria 2026-12-12): SM raiz de destruição
// ainda referenciada como SM de camada restante (duplicata cuja
// SM é a da UpperBody/Base/Punch, sub-SM podada que é a SM de
// outra camada) é poupada com a subárvore — antes a exclusão da
// raiz na coleta fazia a SM compartilhada ser destruída e a
// outra camada ficar com SM morta. Entrada órfã de
// m_StateMachineTransitions (dicionário sem sub-SM
// correspondente, invisível p/ a API) é limpa via
// SerializedObject e conferida em memória/disco — o gate YAML
// reprova resíduo que o VerifySaved por API não via. O registro
// nos prefabs força Synchronize=true em TODOS os parâmetros
// gerenciados (Speed do blend e trigger Punch inclusive, não só
// os Hip*): false existente neles quebrava blend/soco remotos
// com log de sucesso. Exceção no meio do Run reverte o
// controller p/ o estado em disco (como a validação reprovada)
// e relança — grafo mutado não fica sujo na sessão.
//
// ENDURECIMENTO 9 (auditoria 2026-12-12): behaviour/BlendTree
// compartilhado só com o m_Behaviours/m_Motions de uma camada
// (inclusive Base/UpperBody) entra no conjunto referenciado da
// destruição profunda — antes DestroyCollected só coletava
// SM/estados e destruía o objeto ainda referenciado pela
// camada, deixando referência pendurada nela. Idem o
// reaproveitamento do HipCarryBlend: tree referenciada só pelo
// m_Motions de outra camada não é mutada. Motion BlendTree
// limpa da camada gerenciada (ou de duplicata removida) é
// destruída se ninguém mais a alcança, em vez de virar órfã de
// nome qualquer no YAML. Gate exato também em identidade:
// ValidateBuilt exige hipSm/punchSm == SM das camadas 2/3 e
// VerifySaved exige default/destino == estado da lista (nome
// igual de objeto órfão não passa), SMs distintas inclusive a
// da Base, hideFlags HideInHierarchy e transição sem isExit/
// nome. SM da Base/UpperBody estrangeira (fora deste
// controller) aborta no preflight, como SM nula.
//
// ENDURECIMENTO 10 (auditoria 2026-12-12): Base deslocada
// p/ a cauda com Hip/Punch já em 2/3 ([Estranha, UpperBody,
// Hip, Punch, Base]) passava no preflight e o
// EnsureManagedLayerOrder retornava cedo sem reparar —
// ValidateBuilt reprovava p/ sempre; a ordem agora extrai
// Base/UpperBody/Hip/Punch p/ 0/1/2/3 e manda o resto p/ a
// cauda na ordem relativa. HipCarryBlend órfão removido no
// EnsureCarryState é destruído fundo (tree aninhada dele
// vazava órfã de nome qualquer). Nos prefabs, o
// ShooterAnimator do [BB] ShooterPlayer é instância ANINHADA
// do Armature_Shooter: OnValidate muta campo direto e isso
// não vira override — o SaveAsPrefabAsset podia descartar
// as entradas novas e logar sucesso; aninhado agora só é
// conferido/forçado via SerializedObject (override de
// verdade) e entrada ausente é erro, sem OnValidate. O
// Animator de cada NetworkAnimator tem que apontar p/ ESTE
// controller (entries velhas com os nomes Hip* passavam no
// ForceHipSynchronize mesmo com o Animator em outro
// controller/sem controller, pois o ProcessParameterEntries
// do NGO retorna cedo nesses casos) e, após salvar, o prefab
// é relido do disco e as entradas sincronizadas são
// reconferidas — prova de persistência, como o VerifySaved.
// Prefab homônimo duplicado na pasta não é escolhido no
// escuro (caminho exato primeiro; duplicata sem exato é
// erro) e pasta Mixamo/Prefabs ausente é erro tratado, não
// exceção do FindAssets.
//
// ENDURECIMENTO 11 (auditoria 2026-12-12, divergência com o
// gate do pipeline): Base/UpperBody sincronizada
// (syncedLayerIndex != -1, SM própria ignorada no runtime) ou
// sem defaultState dentro da própria SM (nulo, estrangeiro ou
// fora dela, sub-SM inclusa) aborta no preflight sem mutar e é
// conferida em ValidateBuilt/VerifySaved — antes o setup
// salvava/logava sucesso e só o gate reprovava, p/ sempre.
// Parâmetro duplicado de QUALQUER nome (não só gerenciado)
// também aborta antes de mutar: o gate reprova duplicata
// qualquer e este setup não apaga parâmetro do template.
// Camada estranha antes da UpperBody não aborta mais: a
// reordenação já a mandava p/ a cauda quando a Base estava no
// fim, mas [Base, Estranha, UpperBody] travava o rerun p/
// sempre — agora converge p/ Base/Upper/Hip/Punch + cauda.
//
// ENDURECIMENTO 12 (auditoria 2026-12-12): log de poda lia
// .name DEPOIS do DestroyImmediate profundo — objeto destruído
// lança MissingReferenceException, então podar estado/sub-SM
// desconhecido abortava o setup no meio
// em vez de convergir; o nome é capturado antes de destruir.
// Idem o VerifySaved lia spec.Destination.name após o reimport:
// se o save quebrou e o reimport destruiu o estado não
// serializado, a conferência lançava em vez de reprovar com
// diagnóstico — a spec agora guarda o nome em string. No
// NetworkAnimator a identidade runtime da entrada é o NameHash
// (tabela por hash, TryAdd: a primeira cópia vence), não o
// nome: entrada aninhada com hash certo, nome velho e
// Synchronize=false na frente da cópia boa passava na
// conferência por nome e dessincronizava em silêncio; agora
// casa por nome OU hash, repara nome/hash/tipo/sync via
// SerializedObject (override no aninhado) e entrada com nome
// de um parâmetro gerenciado e hash de outro é erro sem
// aplicar nada (reparar um quebraria o outro). Parâmetro sem
// nome/nulo aborta no preflight (antes passava e o gate
// reprovava), clipe obrigatório empty/legacy conta como
// ausente (motion presente sem curva ou fora do Mecanim é
// pose morta com log de sucesso) e máscara da UpperBody sem
// nenhuma parte ativa aborta (Hip/Punch copiariam uma máscara
// que não anima nada).
//
//
// ENDURECIMENTO 13 (auditoria 2026-12-12): contenção externa
// da raiz de destruição protege a subárvore — estado
// compartilhado listado também na SM de outra camada (o
// EnsureState o tira daqui por isso), sub-SM podada que
// também é sub-SM alheia e SM de duplicata contida como
// sub-SM de outra camada eram destruídos (a coleta com
// exclude pula a raiz e a proteção externa só cobria
// destino/default), deixando filho nulo na outra camada.
// Como quem chama já desreferenciou a raiz do contêiner
// gerenciado, alcançabilidade restante é referência de fora.
//
// ENDURECIMENTO 14 (auditoria 2026-12-12): entrada nula ou
// duplicada nas listas serializadas (AnyState/entry/transições
// de estado, sub-SM e estado desconhecido repetidos na SM,
// behaviour nulo) abortava o setup no meio da mutação —
// Remove*Transition(null), .destinationState/.name de objeto
// já destruído na 2ª ocorrência — e o rerun nunca convergia,
// embora filho nulo/duplicado de estado já fosse filtrado.
// Agora toda limpeza/poda itera DistinctLive (sem nulo, sem
// repetir objeto), o resíduo nulo/duplicado que o Remove*
// deixa na lista é zerado pelo setter, behaviour nulo não
// entra nas coletas (o log de poda de órfãos lia .name dele)
// e o VerifySaved reprova transição nula no disco com
// diagnóstico em vez de lançar.
//
// ENDURECIMENTO 15 (auditoria 2026-12-12): o retorno do
// EnsureSubAsset era IGNORADO nos pontos de criação (SM nova/
// reparada, estado novo, HipCarryBlend novo/reaproveitado,
// AnyState e enter/exit do Punch). Se o AddObjectToAsset
// falhasse, o setup montava o grafo inteiro numa SM não
// registrada — o padrão exato do bug original — e só
// reprovava no ValidateBuilt, revertendo a memória e
// mantendo m_StateMachine {fileID: 0} no disco com erro
// genérico de validação. Agora RegisterOrThrow aborta na
// hora (Run reverte p/ o disco e relança): nenhum estado/
// transição é criado dentro de SM não registrada e a causa
// raiz aparece no log, não o sintoma. Registro que já
// existia (rerun idempotente) não muda de comportamento.
//
// ENDURECIMENTO 16 (auditoria 2026-12-12, gate): todo caminho
// de falha tratada (controller/UpperBody/Base/máscara/clipe
// ausente, parâmetro inválido, ValidateBuilt/VerifySaved
// reprovados, registro nos prefabs incompleto) era só
// LogError + return — o -executeMethod do pipeline saía com
// código 0 e o gate podia aprovar a execução com SM nula/sem
// sincronização, em todo rerun (idempotência do erro com
// sucesso falso). RunInternal/RegisterPlayerPrefabs retornam
// bool e Run lança fora do try de reversão (cada false já
// está em estado seguro: preflight sem mutar, validação
// revertida, pós-save relido do disco). ValidateBuilt também
// ganhou os guardas de transição nula que o VerifySaved já
// tinha (NRE genérico vira diagnóstico na lista).
//
// ENDURECIMENTO 17 (2026-12-12, falha real no Unity
// 6000.3.10f1): IsInController era só IsSubAsset &&
// GetAssetPath == ControllerPath e retornou false p/ a SM
// legítima da UpperBody (YAML: m_StateMachine
// {fileID: -1279900245386204752}, AnimatorStateMachine
// UpperBody no mesmo arquivo) — preflight abortava
// "estrangeira" e Hip/Punch (SM {fileID: 0}) nunca eram
// reparadas. Identidade agora é comprovável por qualquer
// uma de três vias estritas: a clássica acima; GUID+
// localFileIdentifier do objeto == GUID deste controller
// com localId != 0 (é a identidade de serialização
// {fileID, guid} — SM de outro controller tem outro GUID);
// ou o objeto ser uma das representações carregadas de
// ControllerPath (LoadAllAssetsAtPath, por referência).
// EnsureSubAsset/DestroyManaged usam a mesma prova p/
// estrangeiro: GetAssetPath vazio sozinho não autoriza
// AddObjectToAsset (moveria asset alheio) nem
// DestroyImmediate. Aborto de preflight/registro loga
// DescribeIdentity (IsSubAsset/GetAssetPath/guid/localId).
//
// IDEMPOTENTE: rodar de novo não duplica camada/estado/parâmetro;
// as transições AnyState da UpperBodyHip e as do Punch são
// RECONSTRUÍDAS na ordem de prioridade a cada execução (edições
// manuais nessas transições são sobrescritas — a camada é deste
// setup).
//
// ENDURECIMENTO 2 (auditoria 2026-12-12): SM compartilhada com
// outra camada (ex.: camada duplicada no editor apontando p/ a
// SM da UpperBody, ou Hip e Punch na mesma SM) NÃO é mutada —
// ganha SM nova registrada, a compartilhada fica intacta;
// estados/sub-SMs desconhecidos nas camadas gerenciadas são
// podados (com transições/behaviours, sem órfão no YAML e sem
// destruir objeto ainda referenciado por outra camada); estado
// gerenciado é normalizado por inteiro (mirror/IK/cycleOffset/
// parâmetros/behaviours) e transição nasce sem mute/solo/offset;
// VerifySaved confere no disco TODOS os estados
// (fire/carry/reload/crouch/pistol/punch), AnyState com
// destino/condições, parâmetros e propriedades das camadas —
// não só HipEmpty/HipFire/HipCarry. Clipe obrigatório
// (AimingIdle/Firing) ausente = aborta
// SEM alterar o controller. Clipe opcional (Reload/Pistol/
// Crouch/Punch/RifleRun) ausente = loga erro, pula só aquele
// estado/filho do BlendTree (as condições dos demais nem citam
// o bool dele, p/ não travar a
// máquina) e um rerun após a importação completa o resto.
// NÃO edita FBX/import settings, NÃO toca Base/UpperBody
// (mira/ADS intocados), esqueleto nem modelo da arma.
// Batchmode: -executeMethod
// Origem.HudMobile.Editor.MixamoUpperBodyHipSetup.Run
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Origem.HudMobile.Editor
{
    public static class MixamoUpperBodyHipSetup
    {
        private const string ControllerPath =
            "Assets/Shooter/Art/Animator/ShooterAnimator.controller";
        private const string MixamoFolder =
            "Assets/HUDMobile/Animations/Mixamo";
        private const string PrefabsFolder = "Assets/Shooter/Prefabs";
        private const string HipLayerName = "UpperBodyHip";
        private const string PunchLayerName = "PunchUpperBody";

        // Strafe entra no BlendTree de locomoção do tronco (Speed):
        // sem ele o tronco ficaria congelado no Aiming Idle enquanto
        // as pernas andam/correm.
        private const bool UseStrafeInBlend = true;

        // Clipe Punching Bag: 3,23 s / 8 golpes. Speed 2.5 encurta
        // p/ ~1,29 s e, com exitTime 0.35, mostra ~0,45 s de golpe
        // antes de sair — aproximação p/ captura; CALIBRAÇÃO
        // PENDENTE no preview (onde um golpe começa/termina).
        private const float PunchSpeed = 2.5f;
        private const float PunchExitTime = 0.35f;

        // Terceiro filho do HipCarry: Rifle Run B no Speed de
        // corrida (6,8). Andar (4,2) mistura Strafe->Run; correr
        // satura no Run, arma pra frente em vez de lateral.
        private const float RifleRunThreshold = 6.8f;

        // Parâmetros que o setup garante (criação, validação em
        // memória e pós-save leem a mesma lista). "Speed" é do
        // BlendTree (já existe na Base) e "Punch" do TryPunch:
        // só cria se faltar. Default normalizado: Bool=false,
        // Float=0 (spawn/late-join não nasce em pose errada).
        private static readonly (string name,
            AnimatorControllerParameterType type)[] ManagedParameters =
        {
            ("Speed", AnimatorControllerParameterType.Float),
            ("HipFiring", AnimatorControllerParameterType.Bool),
            ("HipUnarmed", AnimatorControllerParameterType.Bool),
            ("HipReloading", AnimatorControllerParameterType.Bool),
            ("HipPistol", AnimatorControllerParameterType.Bool),
            ("HipCrouched", AnimatorControllerParameterType.Bool),
            ("Punch", AnimatorControllerParameterType.Trigger),
        };

        [MenuItem("Origem/Mixamo/3 - Criar camadas UpperBodyHip + Punch")]
        public static void RunMenu() => Run();

        public static void Run()
        {
            bool ok;
            try
            {
                ok = RunInternal();
            }
            catch (System.Exception)
            {
                // Exceção no meio da mutação (API/YAML quebrado,
                // SerializedObject de outra versão) não pode
                // deixar o grafo meio-construído sujo na sessão:
                // o gate leria API != YAML e um SaveAssets
                // posterior persistiria o que não foi validado.
                // Reverte p/ o disco (como a validação reprovada)
                // e relança — quem chama (pipeline) trata a
                // exceção como falha do gate, sem sucesso falso.
                try
                {
                    AssetDatabase.ImportAsset(ControllerPath,
                        ImportAssetOptions.ForceUpdate);
                }
                catch (System.Exception revertError)
                {
                    Debug.LogError("[MixamoHip] falha ao reverter "
                        + "o controller após exceção: "
                        + revertError.Message);
                }
                throw;
            }
            // Falha tratada (preflight/validação/pós-save/
            // prefabs) NÃO é sucesso: só LogError + return
            // fazia o -executeMethod do pipeline sair com
            // código 0 e o gate aprovar controller com SM
            // nula/sem registro, em todo rerun. Lança fora do
            // try p/ não reverter: cada caminho false já está
            // em estado seguro (preflight sem mutar, validação
            // revertida, pós-save relido do disco, prefabs
            // com controller válido salvo).
            if (!ok)
                throw new System.InvalidOperationException(
                    "[MixamoHip] setup falhou (ver LogError "
                    + "acima) — sucesso NÃO reportado; o gate "
                    + "deve reprovar esta execução.");
        }

        // false = falha já logada e em estado seguro (ver
        // Run); exceção = falha no meio da mutação (Run
        // reverte p/ o disco e relança).
        private static bool RunInternal()
        {
            var controller = AssetDatabase.LoadAssetAtPath<
                AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogError("[MixamoHip] controller não encontrado: "
                    + ControllerPath);
                return false;
            }
            int upperBodyIndex = FindLayerIndex(controller, "UpperBody");
            // UpperBody fora do 1 é reparada por
            // EnsureManagedLayerOrder (Base/Upper/Hip/Punch
            // extraídas p/ 0/1/2/3, resto p/ a cauda na ordem
            // relativa, synced remapeado): gerenciada ou
            // estranha antes dela não aborta — antes
            // [Base, Estranha, UpperBody] travava o rerun p/
            // sempre, embora [Estranha, UpperBody, Hip, Punch,
            // Base] já fosse reparado pela mesma reordenação.
            if (upperBodyIndex < 0)
            {
                Debug.LogError("[MixamoHip] UpperBody não "
                    + "encontrada — abortando sem alterar nada.");
                return false;
            }
            // Gate exato: UpperBody única e com SM. Duplicata
            // ou SM nula não é reparável aqui (não tocamos a
            // UpperBody) — aborta antes de mutar, em vez de
            // salvar Hip/Punch e só o gate do pipeline reprovar.
            int upperBodyCount = 0;
            foreach (AnimatorControllerLayer layer in controller.layers)
                if (layer.name == "UpperBody") upperBodyCount++;
            if (upperBodyCount != 1
                || !IsInController(controller
                    .layers[upperBodyIndex].stateMachine))
            {
                Debug.LogError("[MixamoHip] UpperBody "
                    + upperBodyCount + "x, stateMachine "
                    + (controller.layers[upperBodyIndex]
                            .stateMachine == null
                        ? "nula" : "estrangeira")
                    + " — esperado única com SM; abortando sem "
                    + "alterar nada. Identidade: "
                    + DescribeIdentity(controller
                        .layers[upperBodyIndex].stateMachine));
                return false;
            }
            // Idem p/ a Base: pilha exata do gate é
            // Base=0/UpperBody=1/Hip=2/Punch=3. Sem Base única
            // com SM, o ValidateBuilt reprovaria só depois de
            // mutar (e camada estranha no 0 passava) — aborta
            // no preflight, sem tocar na Base.
            int baseCount = 0;
            AnimatorControllerLayer baseLayer = null;
            foreach (AnimatorControllerLayer layer in controller.layers)
                if (layer.name == "Base Layer")
                {
                    baseCount++;
                    baseLayer = layer;
                }
            AnimatorStateMachine baseSm = baseLayer != null
                ? baseLayer.stateMachine : null;
            if (baseCount != 1 || !IsInController(baseSm))
            {
                Debug.LogError("[MixamoHip] Base Layer "
                    + baseCount + "x, stateMachine "
                    + (baseSm == null ? "nula" : "estrangeira")
                    + " — esperado única com SM; abortando sem "
                    + "alterar nada. Identidade: "
                    + DescribeIdentity(baseSm));
                return false;
            }
            // Gate exato, idem: Base/UpperBody sincronizada tem
            // a SM própria ignorada no runtime (máquina morta
            // mesmo não-nula) e SM sem defaultState dentro dela
            // nasce sem pose — o gate do pipeline reprova os
            // dois, mas o setup não conferia: salvava Hip/Punch,
            // registrava prefabs e logava sucesso p/ o gate
            // reprovar depois, em todo rerun. Não tocamos
            // Base/UpperBody p/ reparar (default é escolha do
            // template): aborta no preflight, sem mutar.
            AnimatorControllerLayer upperLayer =
                controller.layers[upperBodyIndex];
            foreach (AnimatorControllerLayer layer
                in new[] { baseLayer, upperLayer })
            {
                if (layer.syncedLayerIndex != -1
                    || !LayerSmDefaultOk(layer))
                {
                    Debug.LogError("[MixamoHip] camada "
                        + layer.name + " syncedLayerIndex="
                        + layer.syncedLayerIndex
                        + ", defaultState "
                        + (LayerSmDefaultOk(layer)
                            ? "ok"
                            : layer.stateMachine.defaultState
                                    == null
                                ? "nulo"
                                : "'" + layer.stateMachine
                                    .defaultState.name
                                  + "' fora da própria "
                                  + "SM/estrangeiro")
                        + " — esperado não-sincronizada com "
                        + "default dentro da própria SM; "
                        + "abortando sem alterar nada.");
                    return false;
                }
            }
            AvatarMask mask =
                controller.layers[upperBodyIndex].avatarMask;
            if (mask == null)
            {
                // Sem máscara o Hip/Punch animaria o corpo
                // inteiro (pernas inclusive) por cima da Base.
                Debug.LogError("[MixamoHip] UpperBody sem "
                    + "AvatarMask — abortando sem alterar nada.");
                return false;
            }
            if (!MaskHasAnyActivePart(mask))
            {
                // Máscara presente mas sem nenhuma parte ativa
                // (humanoid nem transform): Hip/Punch herdariam
                // uma camada que não anima osso nenhum, com
                // grafo/gate aprovando — pose morta silenciosa.
                Debug.LogError("[MixamoHip] AvatarMask da "
                    + "UpperBody sem nenhuma parte ativa — "
                    + "abortando sem alterar nada.");
                return false;
            }

            // Fragmento exato (com o número do take) primeiro:
            // FindClip respeita a ordem, então um take novo
            // importado depois não rouba o estado do take
            // escolhido; o genérico é só fallback de reimport.
            AnimationClip aimingIdle = FindClip(
                "Rifle_Aiming_Idle_2", "Rifle_Aiming_Idle",
                "RifleAimingIdle", "Mixamo_RifleIdle");
            AnimationClip firing = FindClip("Firing_Rifle_0",
                "Firing_Rifle", "FiringRifle", "Mixamo_RifleFire");
            AnimationClip strafe = FindClip("Strafe_3", "Strafe",
                "Mixamo_RifleStrafe");
            // Rifle Run B pelo fragmento exato: "Rifle_Run" solto
            // pegaria também o Rifle_Run_5 (o outro take).
            AnimationClip rifleRun = FindClip("Rifle_Run__1__4");
            // Reload B (Reload_10), não o Reload__1__9: escolha do
            // Fabio/coordenador p/ o estado HipReload.
            AnimationClip reload = FindClip("Reload_10");
            AnimationClip pistolIdle = FindClip("Pistol_Idle_16",
                "Pistol_Idle");
            AnimationClip crouch = FindClip(
                "Crouch_To_Standing_With_Rifle_13",
                "Crouch_To_Standing_With_Rifle");
            AnimationClip punch = FindClip("Punching_Bag_1",
                "Punching_Bag");
            // TODOS obrigatórios (ENDURECIMENTO 6): faltando
            // qualquer um, aborta sem alterar nada e preserva
            // o grafo salvo anterior — salvar degradado (blend
            // sem 6,8, sem HipReload, sem Punch) ou reprova no
            // gate do pipeline ou passa como regressão muda.
            // Clipe empty (sem curva, import quebrado) ou
            // legacy (fora do Mecanim) conta como ausente:
            // motion presente que não anima é pose morta com
            // grafo/gate aprovando.
            if (!ClipUsable(aimingIdle) || !ClipUsable(firing)
                || (UseStrafeInBlend && !ClipUsable(strafe))
                || !ClipUsable(rifleRun) || !ClipUsable(reload)
                || !ClipUsable(pistolIdle) || !ClipUsable(crouch)
                || !ClipUsable(punch))
            {
                Debug.LogError("[MixamoHip] clipes obrigatórios "
                    + "ausentes/inválidos (empty/legacy) "
                    + "(AimingIdle=" + Name(aimingIdle)
                    + ", Strafe=" + Name(strafe)
                    + ", RifleRun=" + Name(rifleRun)
                    + ", Firing=" + Name(firing)
                    + ", Reload=" + Name(reload)
                    + ", PistolIdle=" + Name(pistolIdle)
                    + ", Crouch=" + Name(crouch)
                    + ", Punch=" + Name(punch) + ") em "
                    + MixamoFolder + " — importação ainda não "
                    + "gerou todos os clipes; controller NÃO "
                    + "alterado.");
                return false;
            }

            // Valida tipo/duplicata de TODOS antes de criar
            // qualquer um: parâmetro Hip* com tipo errado (ex.:
            // Float) quebraria condição If/IfNot e SetBool em
            // runtime silenciosamente — aborta sem mutar nada.
            if (!EnsureParameters(controller, ManagedParameters))
                return false;

            AnimatorStateMachine hipSm = EnsureLayer(
                controller, HipLayerName, mask);
            // Limpa AnyState/entry ANTES de remover/criar estado:
            // nenhuma transição velha pode apontar p/ estado que
            // vai ser removido nesta execução.
            ClearAnyStateTransitions(controller, hipSm);
            ClearEntryTransitions(controller, hipSm);
            // Estado/sub-SM desconhecido (versão velha do setup,
            // edição manual) sai: a camada é gerenciada e o
            // rerun tem que convergir p/ o mesmo grafo, sem
            // estado inalcançável acumulando no YAML.
            PruneUnknownStates(controller, hipSm,
                "HipEmpty", "HipReload", "HipFire", "HipCrouch",
                "HipPistolCarry", "HipCarry");
            // Clipe opcional sumiu: remove o estado velho em vez
            // de deixá-lo órfão no YAML (inalcançável, mas sujo).
            if (reload == null)
                RemoveManagedState(controller, hipSm, "HipReload");
            if (crouch == null)
                RemoveManagedState(controller, hipSm, "HipCrouch");
            if (pistolIdle == null)
                RemoveManagedState(controller, hipSm, "HipPistolCarry");
            AnimatorState empty = EnsureState(controller, hipSm, "HipEmpty", null);
            hipSm.defaultState = empty;
            AnimatorState reloadState = reload != null
                ? EnsureState(controller, hipSm, "HipReload", reload) : null;
            AnimatorState fire = EnsureState(controller, hipSm, "HipFire", firing);
            AnimatorState crouchState = crouch != null
                ? EnsureState(controller, hipSm, "HipCrouch", crouch) : null;
            AnimatorState pistolState = pistolIdle != null
                ? EnsureState(controller, hipSm, "HipPistolCarry", pistolIdle)
                : null;
            AnimatorState carry = EnsureCarryState(
                controller, hipSm, aimingIdle, strafe, rifleRun);

            // AnyState reconstruídas na ordem de prioridade
            // unarmed > reload > fire > crouch > pistol > carry.
            // As condições citam só bools de estados EXISTENTES:
            // sem o estado de reload, por exemplo,
            // HipReloading=true não pode bloquear Fire/Carry
            // (senão a máquina trava no estado anterior durante a
            // recarga). Mutuamente exclusivas e exaustivas: p/
            // qualquer combinação dos bools, exatamente uma casa.
            // A lista de specs é a mesma que o ValidateBuilt
            // confere depois — construção e conferência não
            // divergem.
            var hipSpecs = new List<AnyStateSpec>
            {
                new AnyStateSpec(empty, 0.25f,
                    Conditions(("HipUnarmed", true, true))),
            };
            if (reloadState != null)
                hipSpecs.Add(new AnyStateSpec(reloadState, 0.15f,
                    Conditions(("HipUnarmed", false, true),
                        ("HipReloading", true, true))));
            hipSpecs.Add(new AnyStateSpec(fire, 0.12f, Conditions(
                ("HipUnarmed", false, true),
                ("HipReloading", false, reloadState != null),
                ("HipFiring", true, true))));
            if (crouchState != null)
                hipSpecs.Add(new AnyStateSpec(crouchState, 0.2f,
                    Conditions(("HipUnarmed", false, true),
                        ("HipReloading", false, reloadState != null),
                        ("HipFiring", false, true),
                        ("HipCrouched", true, true))));
            if (pistolState != null)
                hipSpecs.Add(new AnyStateSpec(pistolState, 0.25f,
                    Conditions(("HipUnarmed", false, true),
                        ("HipReloading", false, reloadState != null),
                        ("HipFiring", false, true),
                        ("HipCrouched", false, crouchState != null),
                        ("HipPistol", true, true))));
            hipSpecs.Add(new AnyStateSpec(carry, 0.25f, Conditions(
                ("HipUnarmed", false, true),
                ("HipReloading", false, reloadState != null),
                ("HipFiring", false, true),
                ("HipCrouched", false, crouchState != null),
                ("HipPistol", false, pistolState != null))));
            foreach (AnyStateSpec spec in hipSpecs)
                AddAnyState(controller, hipSm, spec);

            // ---- Camada do soco (desarmado) ----
            AnimatorStateMachine punchSm = EnsureLayer(
                controller, PunchLayerName, mask);
            // Limpa SEMPRE, mesmo sem clipe: antes o clear ficava
            // dentro do if(punch) e um Punch velho continuava
            // ativo (AnyState pelo trigger) se o clipe sumisse.
            ClearAnyStateTransitions(controller, punchSm);
            ClearEntryTransitions(controller, punchSm);
            PruneUnknownStates(controller, punchSm,
                "PunchEmpty", "Punch");
            if (punch == null)
                RemoveManagedState(controller, punchSm, "Punch");
            AnimatorState punchEmpty =
                EnsureState(controller, punchSm, "PunchEmpty", null);
            punchSm.defaultState = punchEmpty;
            AnimatorState punchState = null;
            if (punch != null)
            {
                // EnsureState já limpou as transições de saída
                // velhas do estado; speed é reaplicado aqui.
                punchState =
                    EnsureState(controller, punchSm, "Punch", punch);
                punchState.speed = PunchSpeed;
                AnimatorStateTransition enter =
                    punchSm.AddAnyStateTransition(punchState);
                enter.hasExitTime = false;
                enter.hasFixedDuration = true;
                enter.duration = 0.08f;
                enter.canTransitionToSelf = false;
                NormalizeTransition(enter);
                enter.AddCondition(AnimatorConditionMode.If, 0f,
                    "Punch");
                RegisterOrThrow(controller, enter,
                    "AnyState do Punch");
                // Saída por tempo: um golpe visível e volta ao
                // vazio (peso cai no HudHipCarryPose ao sair).
                AnimatorStateTransition exit =
                    punchState.AddTransition(punchEmpty);
                // Normalize antes: ele zera o exitTime (canônico
                // p/ transição sem exitTime); o da saída é o
                // único não-zero e é gravado depois.
                NormalizeTransition(exit);
                exit.hasExitTime = true;
                exit.exitTime = PunchExitTime;
                exit.hasFixedDuration = true;
                exit.duration = 0.15f;
                exit.canTransitionToSelf = false;
                RegisterOrThrow(controller, exit,
                    "saída do Punch");
            }

            // Hip no 2, Punch no 3 (Punch por cima do Hip):
            // camada existente fora de ordem é movida, as demais
            // mantêm a ordem relativa.
            EnsureManagedLayerOrder(controller);
            // Órfão gerenciado de execução quebrada anterior
            // (SM/estado/tree fora de qualquer camada) sai antes
            // de validar/salvar: rerun converge p/ o mesmo YAML,
            // sem acumular sub-asset morto a cada reparo.
            PruneOrphanManagedSubAssets(controller);

            // Não salva grafo inválido: se algo não registrou/
            // não casou, loga cada problema e aborta antes do
            // SaveAssets e do registro nos prefabs.
            if (!ValidateBuilt(controller, mask, hipSm, punchSm,
                    hipSpecs, empty, reloadState, fire, crouchState,
                    pistolState, carry, punchEmpty, punchState,
                    aimingIdle, strafe, rifleRun, reload, firing,
                    crouch, pistolIdle, punch))
            {
                Debug.LogError("[MixamoHip] validação falhou — "
                    + "controller NÃO salvo e prefabs NÃO "
                    + "registrados; revertendo a memória p/ o "
                    + "estado em disco. Corrija os erros acima e "
                    + "rode de novo.");
                // Sem isto o grafo inválido fica sujo na sessão:
                // o gate leria API != YAML e um SaveAssets
                // posterior persistiria o que foi reprovado.
                AssetDatabase.ImportAsset(ControllerPath,
                    ImportAssetOptions.ForceUpdate);
                return false;
            }

            EditorUtility.SetDirty(hipSm);
            EditorUtility.SetDirty(punchSm);
            foreach (AnimatorState state in new[]
                     { empty, reloadState, fire, crouchState,
                       pistolState, carry, punchEmpty, punchState })
                if (state != null) EditorUtility.SetDirty(state);
            if (carry.motion != null)
                EditorUtility.SetDirty(carry.motion);
            foreach (AnimatorStateTransition t
                in hipSm.anyStateTransitions)
                EditorUtility.SetDirty(t);
            foreach (AnimatorStateTransition t
                in punchSm.anyStateTransitions)
                EditorUtility.SetDirty(t);
            if (punchState != null)
                foreach (AnimatorStateTransition t
                    in punchState.transitions)
                    EditorUtility.SetDirty(t);
            EditorUtility.SetDirty(controller);
            // Só este asset: SaveAssets persistiria também
            // qualquer outro asset sujo aberto no editor
            // (edição manual/outra frente ainda não salva).
            AssetDatabase.SaveAssetIfDirty(controller);
            // Prova de serialização: reimporta e relê do disco.
            // Se o YAML voltou com SM nula/estado faltando, é
            // erro alto aqui, não animação morta em runtime.
            if (!VerifySaved(mask, hipSpecs, aimingIdle, strafe,
                    rifleRun, reload, firing, crouch, pistolIdle,
                    punch))
            {
                Debug.LogError("[MixamoHip] verificação pós-save "
                    + "falhou — confira o YAML do controller "
                    + "(m_StateMachine das camadas 2/3) antes de "
                    + "testar; prefabs NÃO registrados.");
                return false;
            }
            Debug.Log("[MixamoHip] camadas prontas: " + HipLayerName
                + " (índice " + FindLayerIndex(controller, HipLayerName)
                + ", carry=" + aimingIdle.name
                + (strafe != null && UseStrafeInBlend
                    ? "+" + strafe.name : "")
                + (rifleRun != null ? "+" + rifleRun.name : "")
                + ", fire=" + firing.name
                + ", reload=" + Name(reload)
                + ", pistol=" + Name(pistolIdle)
                + ", crouch=" + Name(crouch)
                + ", estados=" + hipSm.states.Length
                + ", anyState=" + hipSm.anyStateTransitions.Length
                + ") e " + PunchLayerName
                + " (índice "
                + FindLayerIndex(controller, PunchLayerName)
                + ", punch=" + Name(punch) + " speed=" + PunchSpeed
                + "). Registrando prefabs no NetworkAnimator...");

            return RegisterPlayerPrefabs();
        }

        // -------------------------------------------------- prefabs

        // Força o OnValidate do NetworkAnimator nos prefabs do
        // jogador p/ os parâmetros/camadas novos entrarem na lista
        // sincronizada (Synchronize=true p/ parâmetro novo).
        // Falha aqui NÃO desfaz as camadas (controller válido
        // já salvo e verificado), mas retorna false: quem
        // chama propaga p/ o gate em vez de logar sucesso.
        private static bool RegisterPlayerPrefabs()
        {
            string[] wanted = { "Armature_Shooter", "[BB] ShooterPlayer" };
            bool allRegistered = true;
            foreach (string prefabName in wanted)
            {
                string path = FindPrefabPath(prefabName);
                if (path == null)
                {
                    Debug.LogError("[MixamoHip] prefab não encontrado: "
                        + prefabName + " em " + PrefabsFolder
                        + " — registro NetworkAnimator PULADO p/ ele; "
                        + "abra o prefab no editor e salve p/ registrar "
                        + "os parâmetros Hip*.");
                    allRegistered = false;
                    continue;
                }
                if (!RegisterPrefab(path))
                    allRegistered = false;
            }
            if (!allRegistered)
                Debug.LogError("[MixamoHip] registro nos prefabs "
                    + "INCOMPLETO (ver erros acima): as camadas "
                    + "estão salvas no controller, mas os "
                    + "parâmetros gerenciados podem não "
                    + "sincronizar nas cópias remotas até o "
                    + "registro ser concluído.");
            return allRegistered;
        }

        private static string FindPrefabPath(string prefabName)
        {
            // Caminho exato primeiro: homônimo em subpasta não
            // rouba o registro do prefab do jogador (a ordem
            // do FindAssets não é contrato).
            string exact = PrefabsFolder + "/" + prefabName
                + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(exact)
                != null)
                return exact;
            if (!AssetDatabase.IsValidFolder(PrefabsFolder))
                return null;
            string found = null;
            foreach (string guid in AssetDatabase.FindAssets(
                "t:Prefab", new[] { PrefabsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path)
                    != prefabName)
                    continue;
                if (found != null)
                {
                    Debug.LogError("[MixamoHip] prefab "
                        + prefabName + " duplicado em "
                        + PrefabsFolder + " (" + found + " e "
                        + path + ") e nenhum no caminho exato "
                        + exact + " — não escolho no escuro; "
                        + "registro pulado p/ ele.");
                    return null;
                }
                found = path;
            }
            return found;
        }

        // O componente real dos prefabs é ShooterAnimator :
        // NetworkAnimator — casar só GetType().Name ==
        // "NetworkAnimator" nunca achava nada e os bools Hip*
        // nunca eram registrados p/ sincronizar. Casa pela
        // hierarquia, sem referência de compilação ao assembly
        // do Netcode neste script de editor.
        private static bool IsNetworkAnimator(Component component)
        {
            for (System.Type type = component.GetType();
                 type != null; type = type.BaseType)
                if (type.FullName
                    == "Unity.Netcode.Components.NetworkAnimator")
                    return true;
            return false;
        }

        // Força e confere Synchronize=true nas entradas de
        // TODOS os parâmetros gerenciados do NetworkAnimator
        // (AnimatorParameterEntries.ParameterEntries, NGO 2.x):
        // o OnValidate só cria entrada nova sincronizada e
        // PRESERVA um false já existente — sem isto o setup
        // salvava o prefab e logava sucesso com os Hip*
        // dessincronizados. Speed (blend 0/3/6,8 remoto) e
        // Punch (trigger do soco remoto) entram junto: false
        // neles quebrava a cópia remota do mesmo jeito, fora
        // do alcance da conferência antiga só-Bools.
        // ParameterType da entrada é AnimatorController-
        // ParameterType no NGO (conferido no fonte do pacote),
        // então o int confere p/ Float/Trigger também.
        // Entrada ausente (Animator sem este controller, campo
        // de outra versão do NGO) retorna false: quem chama
        // não salva o prefab e loga erro alto. Com
        // applyChanges=false é só conferência (pós-save relido
        // do disco): Synchronize=false reprova em vez de ser
        // forçado na memória e mascarar o que não persistiu.
        private static bool ForceHipSynchronize(
            Component networkAnimator, string path,
            bool applyChanges = true)
        {
            var serialized = new SerializedObject(networkAnimator);
            SerializedProperty entries = serialized.FindProperty(
                "AnimatorParameterEntries.ParameterEntries");
            if (entries == null || !entries.isArray)
            {
                Debug.LogError("[MixamoHip] "
                    + networkAnimator.GetType().Name + " de " + path
                    + " sem AnimatorParameterEntries."
                    + "ParameterEntries — registro dos parâmetros "
                    + "gerenciados NÃO confirmado; prefab não "
                    + "salvo por este setup.");
                return false;
            }
            // Identidade runtime da entrada é o NameHash (a
            // tabela do NGO é por hash e a primeira cópia
            // vence no TryAdd), não o nome: entrada com hash
            // certo, nome velho e Synchronize=false na frente
            // da cópia boa dessincroniza sem a conferência por
            // nome ver. Entrada com nome de um gerenciado e
            // hash de OUTRO gerenciado é conflito: reparar um
            // lado roubaria a entrada do outro — erro sem
            // aplicar nada.
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry =
                    entries.GetArrayElementAtIndex(i);
                SerializedProperty entryName =
                    entry.FindPropertyRelative("name");
                SerializedProperty entryHash =
                    entry.FindPropertyRelative("NameHash");
                if (entryName == null || entryHash == null)
                    continue;
                string byName = null, byHash = null;
                foreach (var (managedName, _) in ManagedParameters)
                {
                    if (entryName.stringValue == managedName)
                        byName = managedName;
                    if (entryHash.intValue
                            == Animator.StringToHash(managedName))
                        byHash = managedName;
                }
                if (byName != null && byHash != null
                    && byName != byHash)
                {
                    Debug.LogError("[MixamoHip] entrada do "
                        + "NetworkAnimator de " + path + " com "
                        + "nome '" + byName + "' e NameHash de '"
                        + byHash + "' — identidade conflitante; "
                        + "prefab não salvo.");
                    return false;
                }
            }
            bool ok = true;
            foreach (var (name, type) in ManagedParameters)
            {
                int nameHash = Animator.StringToHash(name);
                // TODAS as cópias, casadas por nome OU hash:
                // duplicada (YAML editado) com Synchronize=
                // false em qualquer cópia — inclusive a de
                // nome velho que o runtime lê pelo hash —
                // continuaria dessincronizando se só a
                // primeira/boa fosse forçada.
                int found = 0;
                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry =
                        entries.GetArrayElementAtIndex(i);
                    SerializedProperty entryName =
                        entry.FindPropertyRelative("name");
                    SerializedProperty entryHash =
                        entry.FindPropertyRelative("NameHash");
                    if (entryName == null || entryHash == null
                        || (entryName.stringValue != name
                            && entryHash.intValue != nameHash))
                        continue;
                    found++;
                    SerializedProperty synchronize =
                        entry.FindPropertyRelative("Synchronize");
                    SerializedProperty parameterType =
                        entry.FindPropertyRelative("ParameterType");
                    if (synchronize == null || parameterType == null)
                    {
                        Debug.LogError("[MixamoHip] entrada " + name
                            + " do NetworkAnimator de " + path
                            + " sem Synchronize/ParameterType "
                            + "— prefab não salvo.");
                        ok = false;
                        continue;
                    }
                    if (applyChanges)
                    {
                        // Repara a identidade inteira (override
                        // de verdade no aninhado, onde não há
                        // OnValidate p/ reconstruir a lista).
                        entryName.stringValue = name;
                        entryHash.intValue = nameHash;
                        parameterType.intValue = (int)type;
                        synchronize.boolValue = true;
                    }
                    else if (entryName.stringValue != name
                        || entryHash.intValue != nameHash
                        || parameterType.intValue != (int)type
                        || !synchronize.boolValue)
                    {
                        Debug.LogError("[MixamoHip] entrada "
                            + name + " do NetworkAnimator de "
                            + path + " divergente no disco "
                            + "(nome/hash/tipo/Synchronize) — o "
                            + "registro não persistiu.");
                        ok = false;
                    }
                }
                if (found == 0)
                {
                    Debug.LogError("[MixamoHip] entrada " + name
                        + " ausente no NetworkAnimator de " + path
                        + " após OnValidate (Animator dele usa o "
                        + "ShooterAnimator.controller?) — parâmetro "
                        + "gerenciado não sincronizaria; prefab "
                        + "não salvo.");
                    ok = false;
                }
            }
            if (ok && applyChanges)
                serialized.ApplyModifiedPropertiesWithoutUndo();
            return ok;
        }

        // O Animator associado ao NetworkAnimator (m_Animator
        // do NGO) tem que usar ESTE controller: com outro
        // controller (ou nenhum), o ProcessParameterEntries
        // do OnValidate retorna cedo e as entradas velhas com
        // nomes Hip* passariam no ForceHipSynchronize com log
        // de sucesso, sem as camadas novas no Animator real.
        // Override controller é desembrulhado até a base.
        private static bool VerifyNetworkAnimatorController(
            Component networkAnimator, string path)
        {
            var serialized = new SerializedObject(networkAnimator);
            SerializedProperty animatorProperty =
                serialized.FindProperty("m_Animator");
            Animator animator = animatorProperty != null
                ? animatorProperty.objectReferenceValue as Animator
                : null;
            RuntimeAnimatorController runtime = animator != null
                ? animator.runtimeAnimatorController : null;
            while (runtime is AnimatorOverrideController
                overrideController)
                runtime = overrideController
                    .runtimeAnimatorController;
            // Identidade por caminho OU GUID de serialização:
            // GetAssetPath sozinho já retornou divergente p/
            // objeto legítimo deste controller neste Unity
            // (ver IsInController); GUID de outro controller
            // continua reprovando.
            bool isThisController = runtime != null
                && (AssetDatabase.GetAssetPath(runtime)
                        == ControllerPath
                    || (AssetDatabase
                            .TryGetGUIDAndLocalFileIdentifier(
                                runtime, out string runtimeGuid,
                                out long runtimeLocalId)
                        && runtimeLocalId != 0
                        && !string.IsNullOrEmpty(ControllerGuid())
                        && runtimeGuid == ControllerGuid()));
            if (!isThisController)
            {
                Debug.LogError("[MixamoHip] "
                    + networkAnimator.GetType().Name + " de "
                    + path + " com Animator "
                    + (animator == null
                        ? "ausente"
                        : "em controller '"
                          + (runtime != null
                              ? AssetDatabase.GetAssetPath(runtime)
                              : "<nenhum>") + "'")
                    + ", esperado " + ControllerPath
                    + " — prefab não salvo por este setup. "
                    + "Identidade: "
                    + DescribeIdentity(runtime));
                return false;
            }
            return true;
        }

        private static bool RegisterPrefab(string path)
        {
            GameObject root = null;
            try
            {
                root = PrefabUtility.LoadPrefabContents(path);
                var networkAnimators = new List<Component>();
                foreach (Component component in
                    root.GetComponentsInChildren<Component>(true))
                    if (component != null
                        && IsNetworkAnimator(component))
                        networkAnimators.Add(component);
                if (networkAnimators.Count == 0)
                {
                    Debug.LogError("[MixamoHip] NetworkAnimator "
                        + "(ou subclasse, ex. ShooterAnimator) não "
                        + "achado em " + path + " — prefab NÃO "
                        + "salvo; registre manualmente no editor.");
                    return false;
                }
                // OnValidate é protected virtual no NGO e é quem
                // reconstrói a lista de parâmetros sincronizados;
                // SetDirty sozinho não o chama. Todos os
                // NetworkAnimator do prefab, não só o primeiro.
                foreach (Component networkAnimator
                    in networkAnimators)
                {
                    if (!VerifyNetworkAnimatorController(
                            networkAnimator, path))
                        return false;
                    // Componente de instância ANINHADA (o
                    // ShooterAnimator do [BB] ShooterPlayer vem
                    // do Armature_Shooter): mutação direta do
                    // OnValidate não vira override e o save a
                    // descartaria com log de sucesso. Quem
                    // registra é o prefab-fonte (processado
                    // antes); aqui só confere/força via
                    // SerializedObject, que grava override de
                    // verdade — entrada ausente é erro alto.
                    bool nested = PrefabUtility
                        .IsPartOfPrefabInstance(networkAnimator);
                    if (!nested)
                    {
                        MethodInfo onValidate = FindOnValidate(
                            networkAnimator.GetType());
                        if (onValidate == null)
                        {
                            Debug.LogError("[MixamoHip] OnValidate "
                                + "não achado no "
                                + networkAnimator.GetType().Name
                                + " de " + path + " — prefab NÃO "
                                + "salvo; registre manualmente.");
                            return false;
                        }
                        onValidate.Invoke(networkAnimator, null);
                    }
                    if (!ForceHipSynchronize(networkAnimator, path))
                        return false; // erro já logado; intacto
                    EditorUtility.SetDirty(networkAnimator);
                }
                EditorUtility.SetDirty(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                root = null;
                // Prova de persistência: relê do disco e
                // reconfere controller + entradas sincronizadas
                // sem forçar nada na memória.
                if (!VerifyPrefabSaved(path))
                    return false;
                Debug.Log("[MixamoHip] prefab registrado: " + path
                    + " (" + networkAnimators.Count
                    + " NetworkAnimator, parâmetros gerenciados "
                    + "Synchronize=true, relido do disco).");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError("[MixamoHip] falha ao registrar "
                    + path + ": " + e.Message
                    + " — camadas criadas, mas abra o prefab no "
                    + "editor e salve p/ o NetworkAnimator registrar "
                    + "os parâmetros Hip*.");
                return false;
            }
            finally
            {
                if (root != null)
                    PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Relê o prefab salvo e confere, sem mutar, que todo
        // NetworkAnimator dele aponta p/ este controller e
        // tem as entradas gerenciadas Synchronize=true no
        // disco (override de aninhado incluído).
        private static bool VerifyPrefabSaved(string path)
        {
            GameObject root = null;
            try
            {
                root = PrefabUtility.LoadPrefabContents(path);
                int count = 0;
                foreach (Component component in
                    root.GetComponentsInChildren<Component>(true))
                {
                    if (component == null
                        || !IsNetworkAnimator(component))
                        continue;
                    count++;
                    if (!VerifyNetworkAnimatorController(
                            component, path)
                        || !ForceHipSynchronize(component, path,
                            applyChanges: false))
                        return false;
                }
                if (count == 0)
                {
                    Debug.LogError("[MixamoHip] NetworkAnimator "
                        + "sumiu de " + path + " após o save.");
                    return false;
                }
                return true;
            }
            finally
            {
                if (root != null)
                    PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static MethodInfo FindOnValidate(System.Type type)
        {
            for (System.Type t = type; t != null; t = t.BaseType)
            {
                MethodInfo method = t.GetMethod("OnValidate",
                    BindingFlags.NonPublic | BindingFlags.Public
                    | BindingFlags.Instance
                    | BindingFlags.DeclaredOnly);
                if (method != null && method.GetParameters().Length == 0)
                    return method;
            }
            return null;
        }

        // -------------------------------------------------- helpers

        private static string Name(AnimationClip clip) =>
            clip != null ? clip.name : "AUSENTE";

        private static bool ClipUsable(AnimationClip clip) =>
            clip != null && !clip.empty && !clip.legacy;

        private static int FindLayerIndex(
            AnimatorController controller, string layerName)
        {
            for (int i = 0; i < controller.layers.Length; i++)
                if (controller.layers[i].name == layerName) return i;
            return -1;
        }

        // Estado mora na SM (sub-SM inclusa, sem loop se o YAML
        // tiver SM referenciando a si mesma)?
        private static bool SmContainsState(
            AnimatorStateMachine sm, AnimatorState state,
            HashSet<AnimatorStateMachine> visited)
        {
            if (sm == null || state == null || !visited.Add(sm))
                return false;
            foreach (ChildAnimatorState child in sm.states)
                if (child.state == state) return true;
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
                if (SmContainsState(child.stateMachine, state,
                        visited))
                    return true;
            return false;
        }

        // Default da camada existe, é sub-asset deste
        // controller e mora dentro da própria SM: SM não-nula
        // mas vazia/sem default (ou default estrangeiro/fora)
        // é camada sem pose inicial, tão quebrada quanto SM
        // nula — é o que o gate exige de Base/UpperBody.
        private static bool LayerSmDefaultOk(
            AnimatorControllerLayer layer)
        {
            AnimatorStateMachine sm = layer != null
                ? layer.stateMachine : null;
            AnimatorState defaultState = sm != null
                ? sm.defaultState : null;
            return defaultState != null
                && IsInController(defaultState)
                && SmContainsState(sm, defaultState,
                    new HashSet<AnimatorStateMachine>());
        }

        // Máscara anima alguma coisa? Parte humanoid ativa ou
        // transform ativo — máscara só de transforms (genérica)
        // e só humanoid contam as duas.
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

        // GUID do arquivo deste controller (identidade de
        // serialização). AssetPathToGUID primeiro; se o asset
        // ainda não estiver importado e ele voltar vazio, o
        // GUID do próprio objeto controller carregado é, por
        // definição, o do arquivo dele.
        private static string ControllerGuid()
        {
            string guid = AssetDatabase.AssetPathToGUID(
                ControllerPath);
            if (!string.IsNullOrEmpty(guid)) return guid;
            AnimatorController controller = AssetDatabase
                .LoadAssetAtPath<AnimatorController>(
                    ControllerPath);
            if (controller != null
                && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    controller, out string loadedGuid, out _))
                return loadedGuid;
            return string.Empty;
        }

        // Verdadeiro só se o objeto é sub-asset DESTE controller.
        // IsSubAsset sozinho não basta: SM/estado copiado de
        // outro controller também é sub-asset — do asset errado,
        // e os filhos criados nele registrariam lá, não aqui.
        // E IsSubAsset && GetAssetPath sozinhos NÃO bastam no
        // Unity 6000.3.10f1: retornaram false p/ a SM legítima
        // da UpperBody (fileID próprio no YAML deste arquivo)
        // e o preflight abortava "estrangeira" sem reparar
        // Hip/Punch. Aceita qualquer via ESTRITA de identidade:
        // (1) clássica IsSubAsset + caminho exato; (2) GUID +
        // localFileIdentifier == GUID deste controller com
        // localId != 0 — é o par {fileID, guid} que serializa
        // a referência, SM de outro controller tem outro GUID
        // e objeto recém-criado tem GUID vazio/localId 0;
        // (3) o objeto é, por referência, uma das
        // representações carregadas de ControllerPath.
        // Nenhuma via aceita objeto de outro asset.
        private static bool IsInController(Object obj)
        {
            if (obj == null || obj is AnimatorController)
                return false;
            if (AssetDatabase.IsSubAsset(obj)
                && AssetDatabase.GetAssetPath(obj)
                    == ControllerPath)
                return true;
            string controllerGuid = ControllerGuid();
            if (!string.IsNullOrEmpty(controllerGuid)
                && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    obj, out string guid, out long localId)
                && localId != 0
                && guid == controllerGuid)
                return true;
            foreach (Object asset in AssetDatabase
                .LoadAllAssetsAtPath(ControllerPath))
                if (asset == obj) return true;
            return false;
        }

        // Objeto comprovadamente de OUTRO asset (não deste
        // controller, não recém-criado): GUID de serialização
        // presente e diferente do deste controller, ou caminho
        // presente e diferente. GetAssetPath vazio sozinho não
        // prova "sem asset" (ver IsInController) — sem esta
        // checagem, EnsureSubAsset tentaria AddObjectToAsset
        // num objeto alheio e DestroyManaged o destruiria.
        private static bool IsForeignAsset(Object obj)
        {
            if (obj == null || IsInController(obj)) return false;
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    obj, out string guid, out long localId)
                && !string.IsNullOrEmpty(guid)
                && localId != 0)
                return true;
            string path = AssetDatabase.GetAssetPath(obj);
            return !string.IsNullOrEmpty(path)
                && path != ControllerPath;
        }

        // Diagnóstico de identidade p/ log de aborto (sem dado
        // sensível: GUID/localId são do asset no repositório).
        // Se um preflight/registro ainda abortar, o log mostra
        // qual via falhou em vez de só "estrangeira".
        private static string DescribeIdentity(Object obj)
        {
            if (obj == null) return "<nulo>";
            bool hasId = AssetDatabase
                .TryGetGUIDAndLocalFileIdentifier(
                    obj, out string guid, out long localId);
            bool inLoadAll = false;
            foreach (Object asset in AssetDatabase
                .LoadAllAssetsAtPath(ControllerPath))
                if (asset == obj) { inLoadAll = true; break; }
            return obj.GetType().Name + " '" + obj.name
                + "' IsSubAsset=" + AssetDatabase.IsSubAsset(obj)
                + " IsMainAsset="
                + AssetDatabase.IsMainAsset(obj)
                + " GetAssetPath='"
                + AssetDatabase.GetAssetPath(obj)
                + "' TryGetGUIDAndLocalFileIdentifier=" + hasId
                + " guid='" + guid + "' localId=" + localId
                + " controllerGuid='" + ControllerGuid()
                + "' controllerPath='" + ControllerPath
                + "' emLoadAllAssetsAtPath=" + inLoadAll;
        }

        // Registra o objeto como sub-asset do controller se ele
        // ainda não for asset nenhum. Sem isso ele não serializa
        // (referência vira {fileID: 0}). Retorna se, ao final,
        // ele está registrado NESTE controller; objeto de outro
        // asset retorna false (quem chama substitui por um novo
        // — nunca move nem destrói asset alheio).
        private static bool EnsureSubAsset(
            AnimatorController controller, Object obj)
        {
            if (obj == null) return false;
            if (IsInController(obj))
            {
                obj.hideFlags = HideFlags.HideInHierarchy;
                return true;
            }
            // Estrangeiro comprovado por GUID/caminho (não só
            // GetAssetPath não-vazio): AddObjectToAsset num
            // objeto de outro asset o moveria p/ cá.
            if (IsForeignAsset(obj))
            {
                Debug.LogError("[MixamoHip] " + obj.GetType().Name
                    + " '" + obj.name + "' pertence a outro asset, "
                    + "não ao controller — não registrado aqui. "
                    + "Identidade: " + DescribeIdentity(obj));
                return false;
            }
            obj.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(obj, controller);
            if (!IsInController(obj))
            {
                Debug.LogError("[MixamoHip] AddObjectToAsset não "
                    + "registrou " + obj.GetType().Name + " '"
                    + obj.name + "' no controller. Identidade: "
                    + DescribeIdentity(obj));
                return false;
            }
            return true;
        }

        // Registro de objeto CRIADO por este setup (SM nova/
        // reparada, estado novo, HipCarryBlend, transição
        // nova): falhar aqui é fatal na hora, não no
        // ValidateBuilt. Ignorar o retorno montava o grafo
        // inteiro dentro de SM não registrada (estados/
        // transições criados nela também não registram — o
        // bug original do m_StateMachine {fileID: 0}), a
        // validação reprovava, a memória revertia e o disco
        // ficava com SM nula e erro genérico. Lançar faz o
        // Run reverter p/ o disco e relançar com a causa
        // raiz no log; objeto já registrado (rerun) passa
        // direto, sem mudar a idempotência.
        private static void RegisterOrThrow(
            AnimatorController controller, Object obj, string label)
        {
            if (EnsureSubAsset(controller, obj)) return;
            throw new System.InvalidOperationException(
                "[MixamoHip] registro de sub-asset falhou p/ "
                + label + " (" + (obj != null
                    ? obj.GetType().Name + " '" + obj.name + "'"
                    : "nulo")
                + ") — abortando antes de criar estado/transição "
                + "dentro de objeto não registrado; controller "
                + "revertido p/ o estado em disco.");
        }

        // Destrói só o que é deste controller (ou ainda não é
        // asset nenhum). Remove*Transition/RemoveState só tiram
        // da lista: sem destruir, o sub-asset órfão acumula no
        // YAML a cada rerun. Objeto estrangeiro nunca é
        // destruído — só desreferenciado por quem chama.
        private static void DestroyManaged(Object obj)
        {
            if (obj == null) return;
            // Só destrói sub-asset comprovado deste controller
            // ou objeto ainda sem asset nenhum. GetAssetPath
            // vazio sozinho não autoriza: no Unity
            // 6000.3.10f1 ele pode vir vazio p/ sub-asset
            // legítimo — inclusive de OUTRO controller, que
            // seria destruído aqui (IsForeignAsset barra).
            if (IsInController(obj) || !IsForeignAsset(obj))
                Object.DestroyImmediate(obj, true);
        }

        // Destrói só se nenhuma camada ainda alcança o objeto
        // (lista de estados, destino/default de transição,
        // motion): transição/behaviour compartilhado com a
        // Base/UpperBody (YAML editado/cópia) sobrevive à
        // limpeza da camada gerenciada — destruir quebraria a
        // outra camada. Chamar DEPOIS de desreferenciar daqui.
        private static void DestroyIfUnreferenced(
            AnimatorController controller, Object obj)
        {
            if (obj != null
                && !CollectReachable(controller).Contains(obj))
                DestroyManaged(obj);
        }

        // Lista serializada sem entrada nula (fileID pendurado)
        // nem objeto repetido, na ordem original: iterar a
        // lista crua p/ limpar/podar quebrava no meio da
        // mutação — Remove*Transition(null) lança e a 2ª
        // ocorrência do mesmo objeto já foi destruída pela 1ª
        // (.destinationState/.name de destruído lança
        // MissingReferenceException). Objeto destruído também
        // cai no filtro: == null do Unity o reconhece.
        private static List<T> DistinctLive<T>(
            IEnumerable<T> items) where T : Object
        {
            var seen = new HashSet<T>();
            var result = new List<T>();
            foreach (T item in items)
                if (item != null && seen.Add(item))
                    result.Add(item);
            return result;
        }

        // A SM já é a SM de OUTRA camada? (duplicar camada no
        // editor reaproveita a SM; YAML editado à mão idem.)
        private static bool IsStateMachineShared(
            AnimatorController controller, int ownIndex,
            AnimatorStateMachine sm)
        {
            for (int i = 0; i < controller.layers.Length; i++)
                if (i != ownIndex
                    && controller.layers[i].stateMachine == sm)
                    return true;
            return false;
        }

        // O estado também vive na SM de outra camada (ou numa
        // sub-SM dela)? Mutar/destruir ele mexeria na outra.
        private static bool IsStateInOtherLayer(
            AnimatorController controller, AnimatorStateMachine ownSm,
            AnimatorState state)
        {
            foreach (AnimatorControllerLayer layer
                in controller.layers)
            {
                AnimatorStateMachine sm = layer.stateMachine;
                if (sm == null || sm == ownSm) continue;
                var objects = new HashSet<Object>();
                CollectSmObjects(sm, objects, null);
                if (objects.Contains(state)) return true;
            }
            return false;
        }

        // Behaviour em camada/estado gerenciado é resíduo de
        // edição manual: sai (destruído, sem órfão no YAML),
        // poupando o que outra camada/estado ainda referencia
        // (behaviour copiado pode ser o mesmo objeto).
        private static void ClearBehaviours(
            AnimatorController controller, AnimatorStateMachine sm)
        {
            DestroyUnreferencedBehaviours(controller, sm,
                sm.behaviours);
            sm.behaviours = new StateMachineBehaviour[0];
        }

        private static void ClearBehaviours(
            AnimatorController controller, AnimatorState state)
        {
            DestroyUnreferencedBehaviours(controller, state,
                state.behaviours);
            state.behaviours = new StateMachineBehaviour[0];
        }

        // m_Behaviours/m_Motions da camada não têm API pública
        // no AnimatorControllerLayer do editor: lê/escreve pelo
        // SerializedObject do controller (m_AnimatorLayers).
        private static SerializedProperty LayerArrayProperty(
            AnimatorController controller, int layerIndex,
            string field)
        {
            var serialized = new SerializedObject(controller);
            SerializedProperty layers =
                serialized.FindProperty("m_AnimatorLayers");
            if (layers == null || !layers.isArray
                || layerIndex < 0
                || layerIndex >= layers.arraySize)
                return null;
            return layers.GetArrayElementAtIndex(layerIndex)
                .FindPropertyRelative(field);
        }

        private static int LayerArrayCount(
            AnimatorController controller, int layerIndex,
            string field)
        {
            SerializedProperty array = LayerArrayProperty(
                controller, layerIndex, field);
            return array != null && array.isArray
                ? array.arraySize : -1;
        }

        private static List<Object> LayerArrayObjects(
            AnimatorController controller, int layerIndex,
            string field)
        {
            var objects = new List<Object>();
            SerializedProperty array = LayerArrayProperty(
                controller, layerIndex, field);
            if (array == null || !array.isArray) return objects;
            for (int i = 0; i < array.arraySize; i++)
            {
                Object obj = array.GetArrayElementAtIndex(i)
                    .objectReferenceValue;
                if (obj != null) objects.Add(obj);
            }
            return objects;
        }

        // Behaviours/motions de TODAS as camadas: alcançáveis,
        // não órfãos podáveis (destruir deixaria referência
        // pendurada na camada, inclusive Base/UpperBody).
        private static void CollectLayerSerializedRefs(
            AnimatorController controller, HashSet<Object> into)
        {
            for (int i = 0; i < controller.layers.Length; i++)
            {
                foreach (Object behaviour in LayerArrayObjects(
                    controller, i, "m_Behaviours"))
                    into.Add(behaviour);
                foreach (Object motion in LayerArrayObjects(
                    controller, i, "m_Motions"))
                {
                    into.Add(motion);
                    CollectBlendTreeObjects(motion as BlendTree,
                        into);
                }
            }
        }

        // Camada gerenciada sem behaviour e sem m_Motions:
        // behaviour de camada rodaria código fora do grafo
        // conferido e motions é resíduo de syncedLayerIndex
        // antigo (já normalizado p/ -1). Destrói só o que
        // nenhuma outra camada/estado ainda referencia:
        // behaviour e motion BlendTree (clipe nunca — pode ser
        // de outro asset; tree órfã de nome qualquer não é
        // alcançada pela poda de órfãos gerenciados).
        private static void ClearLayerBehavioursAndMotions(
            AnimatorController controller, int layerIndex)
        {
            List<Object> behaviours = LayerArrayObjects(
                controller, layerIndex, "m_Behaviours");
            List<Object> motions = LayerArrayObjects(
                controller, layerIndex, "m_Motions");
            foreach (string field in
                new[] { "m_Behaviours", "m_Motions" })
            {
                SerializedProperty array = LayerArrayProperty(
                    controller, layerIndex, field);
                if (array != null && array.isArray
                    && array.arraySize > 0)
                {
                    array.arraySize = 0;
                    array.serializedObject
                        .ApplyModifiedPropertiesWithoutUndo();
                }
            }
            if (behaviours.Count == 0 && motions.Count == 0)
                return;
            HashSet<Object> referenced =
                CollectReachable(controller);
            foreach (Object behaviour in behaviours)
                DestroyIfUnreferenced(behaviour, referenced);
            foreach (Object motion in motions)
                if (motion is BlendTree tree
                    && !referenced.Contains(tree))
                    // Profundo: tree aninhada também sai.
                    DestroyBlendTreeIfUnreferenced(controller,
                        tree);
        }

        private static void DestroyUnreferencedBehaviours(
            AnimatorController controller, Object owner,
            StateMachineBehaviour[] behaviours)
        {
            if (behaviours.Length == 0) return;
            var referenced = new HashSet<Object>();
            foreach (AnimatorControllerLayer layer
                in controller.layers)
                CollectSmObjects(layer.stateMachine, referenced,
                    owner);
            // Behaviour também vive na CAMADA (inclusive
            // Base/UpperBody): compartilhado com ela, a
            // limpeza do estado/SM não pode destruí-lo.
            CollectLayerSerializedRefs(controller, referenced);
            foreach (StateMachineBehaviour behaviour
                in DistinctLive(behaviours))
                DestroyIfUnreferenced(behaviour, referenced);
        }

        // Transição gerenciada nasce limpa: mute/solo/offset/
        // interrupção de edição manual não sobrevivem ao rerun.
        // exitTime zerado: o default do construtor (0,75) com
        // hasExitTime=false é resíduo no YAML exato; quem tem
        // exitTime (saída do Punch) grava depois de normalizar.
        private static void NormalizeTransition(
            AnimatorStateTransition transition)
        {
            transition.mute = false;
            transition.solo = false;
            transition.isExit = false;
            transition.name = string.Empty;
            transition.offset = 0f;
            transition.exitTime = 0f;
            transition.interruptionSource =
                TransitionInterruptionSource.None;
            transition.orderedInterruption = true;
        }

        // Coleta SM + estados + transições + behaviours +
        // BlendTrees (recursivo) alcançáveis de uma SM,
        // incluindo defaultState e DESTINO de cada transição
        // (estado compartilhado só como destino de outra camada
        // conta como referenciado/compartilhado, não como
        // livre p/ mutar/destruir), pulando a subárvore
        // `exclude` (o que vai ser destruído não se protege a
        // si mesmo; referência externa ao exclude é tratada em
        // DestroyCollected).
        private static void CollectSmObjects(
            AnimatorStateMachine sm, HashSet<Object> into,
            Object exclude)
        {
            if (sm == null || sm == exclude || !into.Add(sm)) return;
            foreach (StateMachineBehaviour b in sm.behaviours)
                if (b != null) into.Add(b);
            foreach (AnimatorStateTransition t
                in sm.anyStateTransitions)
                CollectTransitionObjects(t, into, exclude);
            foreach (AnimatorTransition t in sm.entryTransitions)
                CollectTransitionObjects(t, into, exclude);
            CollectStateObjects(sm.defaultState, into, exclude);
            foreach (ChildAnimatorState child in sm.states)
                CollectStateObjects(child.state, into, exclude);
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
            {
                if (child.stateMachine == null) continue;
                foreach (AnimatorTransition t in
                    sm.GetStateMachineTransitions(
                        child.stateMachine))
                    CollectTransitionObjects(t, into, exclude);
                CollectSmObjects(child.stateMachine, into, exclude);
            }
        }

        private static void CollectStateObjects(AnimatorState state,
            HashSet<Object> into, Object exclude)
        {
            if (state == null || state == exclude
                || !into.Add(state))
                return;
            foreach (StateMachineBehaviour b in state.behaviours)
                if (b != null) into.Add(b);
            foreach (AnimatorStateTransition t in state.transitions)
                CollectTransitionObjects(t, into, exclude);
            CollectBlendTreeObjects(state.motion as BlendTree, into);
        }

        private static void CollectTransitionObjects(
            AnimatorTransitionBase transition, HashSet<Object> into,
            Object exclude)
        {
            if (transition == null || transition == exclude
                || !into.Add(transition))
                return;
            CollectStateObjects(transition.destinationState, into,
                exclude);
            CollectSmObjects(transition.destinationStateMachine,
                into, exclude);
        }

        private static void CollectBlendTreeObjects(BlendTree tree,
            HashSet<Object> into)
        {
            if (tree == null || !into.Add(tree)) return;
            foreach (ChildMotion child in tree.children)
                CollectBlendTreeObjects(
                    child.motion as BlendTree, into);
        }

        // Destrói os objetos coletados que nenhuma outra parte
        // do controller referencia. Clipe nunca entra na
        // coleta (só BlendTree); DestroyManaged ainda barra
        // objeto de outro asset. Ordem: transições/behaviours,
        // estados, trees, SMs.
        private static void DestroyCollected(
            AnimatorController controller, HashSet<Object> doomed,
            Object excludeRoot, Motion protectedMotion = null)
        {
            var referenced = new HashSet<Object>();
            foreach (AnimatorControllerLayer layer
                in controller.layers)
                CollectSmObjects(layer.stateMachine, referenced,
                    excludeRoot);
            // Behaviour/motion referenciado só pelo
            // m_Behaviours/m_Motions de uma camada restante
            // (inclusive Base/UpperBody) também está vivo:
            // sem isto a destruição profunda do estado/SM que
            // compartilha o objeto deixava a camada com
            // referência pendurada. Camada gerenciada já teve
            // os arrays limpos antes da poda, então isto não
            // protege o resíduo dela.
            CollectLayerSerializedRefs(controller, referenced);
            // Raiz SM ainda é a SM de uma camada RESTANTE
            // (duplicata removida cuja SM é a da UpperBody/
            // Base/Punch, ou sub-SM podada que é a SM de outra
            // camada): a coleta acima exclui a raiz e nunca a
            // registra como referenciada, então ela e os
            // estados dela seriam destruídos e a outra camada
            // ficaria com SM morta. Camada que continua no
            // controller protege a SM inteira; quem chamou
            // já removeu a camada/sub-SM gerenciada da lista.
            if (excludeRoot is AnimatorStateMachine excludeSmRoot)
                foreach (AnimatorControllerLayer layer
                    in controller.layers)
                    if (layer.stateMachine == excludeSmRoot)
                        CollectSmObjects(excludeSmRoot, referenced,
                            null);
            // Referência de FORA da subárvore excluída p/ dentro
            // dela (destino/default de outra camada apontando
            // p/ o estado/SM que sairia) protege o alvo e a
            // subárvore dele: destruir deixaria destino
            // pendurado na outra camada (ex.: mira). O objeto
            // poupado vira órfão gerenciado e a validação falha
            // alto sem salvar — preferível a quebrar a outra
            // camada em silêncio. Referência interna ao exclude
            // não protege (não se protege a si mesmo).
            if (excludeRoot != null)
            {
                var excludeObjects = new HashSet<Object>();
                if (excludeRoot is AnimatorStateMachine excludeSm)
                    CollectSmObjects(excludeSm, excludeObjects, null);
                else if (excludeRoot is AnimatorState excludeState)
                    CollectStateObjects(excludeState, excludeObjects,
                        null);
                var visited = new HashSet<Object>();
                foreach (AnimatorControllerLayer layer
                    in controller.layers)
                    CollectExternalDestinationRefs(
                        layer.stateMachine, excludeObjects, visited,
                        referenced);
            }
            // CONTENÇÃO externa da raiz: estado listado também
            // na SM de outra camada (EnsureState o remove daqui
            // justamente por ser compartilhado), sub-SM podada
            // que também é sub-SM alheia, ou SM de duplicata
            // contida como sub-SM de outra camada. A coleta com
            // exclude pula a raiz onde quer que ela apareça e a
            // proteção acima só cobre destino/default — sem
            // isto a subárvore era destruída e a outra camada
            // ficava com filho nulo no YAML. Quem chama já
            // desreferenciou a raiz do contêiner gerenciado
            // (RemoveState/RemoveStateMachine/RemoveLayer,
            // default e inbound limpos), então alcançabilidade
            // restante a partir das camadas é referência de
            // fora: protege a subárvore inteira. Auto-referência
            // interna (self-transition/ciclo) não alcança a
            // raiz sem ponto de entrada externo e não protege.
            if (excludeRoot != null
                && CollectReachable(controller)
                    .Contains(excludeRoot))
            {
                if (excludeRoot is AnimatorStateMachine rootSm)
                    CollectSmObjects(rootSm, referenced, null);
                else if (excludeRoot is AnimatorState rootState)
                    CollectStateObjects(rootState, referenced,
                        null);
                else
                    referenced.Add(excludeRoot);
            }
            // Motion que o estado mantido ainda vai receber
            // (ex.: HipCarryBlend do HipCarry estrangeiro/
            // compartilhado removido): não destruir.
            CollectBlendTreeObjects(
                protectedMotion as BlendTree, referenced);
            foreach (Object obj in new List<Object>(doomed))
            {
                if (obj is AnimatorTransitionBase
                    || obj is AnimatorTransition
                    || obj is StateMachineBehaviour)
                    DestroyIfUnreferenced(obj, referenced);
            }
            foreach (Object obj in new List<Object>(doomed))
                if (obj is AnimatorState)
                    DestroyIfUnreferenced(obj, referenced);
            foreach (Object obj in new List<Object>(doomed))
                if (obj is BlendTree)
                    DestroyIfUnreferenced(obj, referenced);
            foreach (Object obj in new List<Object>(doomed))
                if (obj is AnimatorStateMachine)
                    DestroyIfUnreferenced(obj, referenced);
        }

        private static void DestroyIfUnreferenced(Object obj,
            HashSet<Object> referenced)
        {
            if (obj != null && !referenced.Contains(obj))
                DestroyManaged(obj);
        }

        // Percorre o que está FORA da subárvore excluída e
        // registra em `referenced` todo destino/default que
        // aponta p/ dentro dela (com a subárvore do alvo).
        private static void CollectExternalDestinationRefs(
            AnimatorStateMachine sm, HashSet<Object> excludeObjects,
            HashSet<Object> visited, HashSet<Object> referenced)
        {
            if (sm == null || excludeObjects.Contains(sm)
                || !visited.Add(sm))
                return;
            ProtectDestination(sm.defaultState, null,
                excludeObjects, referenced);
            foreach (AnimatorStateTransition t
                in DistinctLive(sm.anyStateTransitions))
                ProtectDestination(t.destinationState,
                    t.destinationStateMachine, excludeObjects,
                    referenced);
            foreach (AnimatorTransition t
                in DistinctLive(sm.entryTransitions))
                ProtectDestination(t.destinationState,
                    t.destinationStateMachine, excludeObjects,
                    referenced);
            foreach (ChildAnimatorState child in sm.states)
                CollectExternalDestinationRefs(child.state,
                    excludeObjects, visited, referenced);
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
            {
                if (child.stateMachine == null) continue;
                foreach (AnimatorTransition t in DistinctLive(
                    sm.GetStateMachineTransitions(
                        child.stateMachine)))
                    ProtectDestination(t.destinationState,
                        t.destinationStateMachine, excludeObjects,
                        referenced);
                CollectExternalDestinationRefs(
                    child.stateMachine, excludeObjects, visited,
                    referenced);
            }
        }

        private static void CollectExternalDestinationRefs(
            AnimatorState state, HashSet<Object> excludeObjects,
            HashSet<Object> visited, HashSet<Object> referenced)
        {
            if (state == null || excludeObjects.Contains(state)
                || !visited.Add(state))
                return;
            // Transição listada aqui é referência externa mesmo
            // se o mesmo objeto também vive na subárvore
            // excluída (compartilhada): o destino dela protege.
            foreach (AnimatorStateTransition t
                in DistinctLive(state.transitions))
                ProtectDestination(t.destinationState,
                    t.destinationStateMachine, excludeObjects,
                    referenced);
        }

        private static void ProtectDestination(
            AnimatorState destinationState,
            AnimatorStateMachine destinationSm,
            HashSet<Object> excludeObjects,
            HashSet<Object> referenced)
        {
            if (destinationState != null
                && excludeObjects.Contains(destinationState))
                CollectStateObjects(destinationState, referenced,
                    null);
            if (destinationSm != null
                && excludeObjects.Contains(destinationSm))
                CollectSmObjects(destinationSm, referenced, null);
        }

        // SM inteira fora (camada duplicada/podada): estados e
        // transições dela não ficam órfãos no YAML, e o que
        // outra camada ainda referencia é poupado.
        private static void DestroyStateMachineDeep(
            AnimatorController controller, AnimatorStateMachine sm)
        {
            var doomed = new HashSet<Object>();
            CollectSmObjects(sm, doomed, null);
            DestroyCollected(controller, doomed, sm);
        }

        private static void DestroyStateDeep(
            AnimatorController controller, AnimatorState state,
            Motion protectedMotion = null)
        {
            var doomed = new HashSet<Object>();
            CollectStateObjects(state, doomed, null);
            DestroyCollected(controller, doomed, state,
                protectedMotion);
        }

        // Referência interna da SM gerenciada não protege o
        // alvo: defaultState apontando p/ estado que vai sair
        // é limpo antes da destruição (o Run reatribui o
        // default logo depois). Sem isto o ProtectDestination
        // poupava o estado podado e ele vazava órfão no YAML
        // — com nome não gerenciado, p/ sempre.
        private static void ClearDefaultIfDoomed(
            AnimatorStateMachine sm, HashSet<Object> doomed)
        {
            if (sm.defaultState != null
                && doomed.Contains(sm.defaultState))
                sm.defaultState = null;
        }

        // Transição de estado mantido da SM p/ dentro do que
        // vai sair (estado podado ou interior de sub-SM
        // podada) é removida antes: pendurada, ela protegia o
        // destino da destruição e sobrava apontando p/ órfão.
        private static void RemoveInboundTransitions(
            AnimatorController controller, AnimatorStateMachine sm,
            HashSet<Object> doomed)
        {
            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state == null
                    || doomed.Contains(child.state))
                    continue;
                // Reconstrói a lista sem nulo/duplicado/inbound:
                // RemoveTransition só tira uma ocorrência e a
                // entrada repetida da transição destruída
                // quebrava a leitura da 2ª ocorrência.
                var kept = new List<AnimatorStateTransition>();
                var inbound = new List<AnimatorStateTransition>();
                foreach (AnimatorStateTransition t
                    in DistinctLive(child.state.transitions))
                {
                    bool isInbound =
                        (t.destinationState != null
                            && doomed.Contains(t.destinationState))
                        || (t.destinationStateMachine != null
                            && doomed.Contains(
                                t.destinationStateMachine));
                    if (isInbound) inbound.Add(t);
                    else kept.Add(t);
                }
                if (kept.Count != child.state.transitions.Length)
                    child.state.transitions = kept.ToArray();
                foreach (AnimatorStateTransition t in inbound)
                    DestroyIfUnreferenced(controller, t);
            }
        }

        // BlendTree que deixou de ser motion de qualquer
        // estado (substituída em EnsureState ou filho trocado
        // em ConfigureCarryTree): destrói ela e as aninhadas
        // se nenhuma camada mais as alcança. Sem isto a tree
        // antiga — nome qualquer, fora da poda de órfãos
        // gerenciados — acumulava no YAML a cada troca.
        // Clipe nunca é tocado (pode ser referenciado por
        // outro asset fora deste controller).
        private static void DestroyBlendTreeIfUnreferenced(
            AnimatorController controller, BlendTree tree,
            BlendTree keepAlive = null)
        {
            if (tree == null || tree == keepAlive) return;
            var collected = new HashSet<Object>();
            CollectBlendTreeObjects(tree, collected);
            // Ciclo/self-nesting alcançando a tree mantida:
            // não destrói nada desta subárvore.
            if (keepAlive != null && collected.Contains(keepAlive))
                return;
            HashSet<Object> reachable =
                CollectReachable(controller);
            foreach (Object obj in collected)
                DestroyIfUnreferenced(obj, reachable);
        }

        // Tudo que alguma camada alcança: SM/estados/sub-SMs,
        // transições (AnyState/entry/estado/sub-SM), behaviours,
        // BlendTrees aninhados e — diferente de CollectSmObjects,
        // que serve p/ destruição — o DESTINO de cada transição,
        // mesmo se ele não estiver na lista de estados da SM
        // (YAML editado à mão): destino referenciado não é órfão.
        private static HashSet<Object> CollectReachable(
            AnimatorController controller)
        {
            var reachable = new HashSet<Object>();
            foreach (AnimatorControllerLayer layer
                in controller.layers)
            {
                if (layer.avatarMask != null)
                    reachable.Add(layer.avatarMask);
                CollectReachable(layer.stateMachine, reachable);
            }
            CollectLayerSerializedRefs(controller, reachable);
            return reachable;
        }

        private static void CollectReachable(
            AnimatorStateMachine sm, HashSet<Object> into)
        {
            if (sm == null || !into.Add(sm)) return;
            foreach (StateMachineBehaviour b in sm.behaviours)
                if (b != null) into.Add(b);
            foreach (AnimatorStateTransition t
                in sm.anyStateTransitions)
                CollectReachable(t, into);
            foreach (AnimatorTransition t in sm.entryTransitions)
                CollectReachable(t, into);
            CollectReachable(sm.defaultState, into);
            foreach (ChildAnimatorState child in sm.states)
                CollectReachable(child.state, into);
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
            {
                if (child.stateMachine == null) continue;
                foreach (AnimatorTransition t in
                    sm.GetStateMachineTransitions(
                        child.stateMachine))
                    CollectReachable(t, into);
                CollectReachable(child.stateMachine, into);
            }
        }

        private static void CollectReachable(AnimatorState state,
            HashSet<Object> into)
        {
            if (state == null || !into.Add(state)) return;
            foreach (StateMachineBehaviour b in state.behaviours)
                if (b != null) into.Add(b);
            foreach (AnimatorStateTransition t in state.transitions)
                CollectReachable(t, into);
            if (state.motion != null) into.Add(state.motion);
            CollectBlendTreeObjects(state.motion as BlendTree, into);
        }

        private static void CollectReachable(
            AnimatorTransitionBase transition, HashSet<Object> into)
        {
            if (transition == null || !into.Add(transition))
                return;
            CollectReachable(transition.destinationState, into);
            CollectReachable(
                transition.destinationStateMachine, into);
        }

        private static bool IsManagedStateName(string name)
        {
            return name == "HipEmpty" || name == "HipReload"
                || name == "HipFire" || name == "HipCrouch"
                || name == "HipPistolCarry" || name == "HipCarry"
                || name == "PunchEmpty" || name == "Punch";
        }

        // Órfão DESTE setup: SM/estado/tree com nome gerenciado
        // fora de qualquer camada (execução quebrada/reparo
        // antigo), ou transição inalcançável VINCULADA ao setup
        // (destino gerenciado ou condição Hip*). Transição/
        // behaviour órfão sem vínculo pode ser trabalho da
        // Base/UpperBody desligado à mão: não é tocado nem
        // cobrado na validação (antes qualquer transição/
        // behaviour inalcançável era podado, inclusive da mira).
        private static bool IsManagedOrphan(Object asset,
            HashSet<Object> reachable)
        {
            if (asset == null || reachable.Contains(asset))
                return false;
            if (asset is AnimatorTransitionBase transition)
            {
                if (transition.destinationState != null
                    && IsManagedStateName(
                        transition.destinationState.name))
                    return true;
                if (transition.destinationStateMachine != null
                    && (transition.destinationStateMachine.name
                            == HipLayerName
                        || transition.destinationStateMachine.name
                            == PunchLayerName))
                    return true;
                foreach (AnimatorCondition condition
                    in transition.conditions)
                    if (condition.parameter != null
                        && condition.parameter.StartsWith("Hip"))
                        return true;
                return false;
            }
            if (asset is AnimatorStateMachine sm)
                return sm.name == HipLayerName
                    || sm.name == PunchLayerName;
            if (asset is BlendTree tree)
                return tree.name == "HipCarryBlend";
            if (asset is AnimatorState state)
                return IsManagedStateName(state.name);
            return false;
        }

        // Poda o órfão gerenciado com a subárvore dele
        // (transições/behaviours/filhos não ficam p/ trás),
        // poupando filho que outra camada ainda alcança
        // (objeto compartilhado ou destino de transição).
        // DestroyCollected ainda barra objeto de outro asset.
        private static void PruneOrphanManagedSubAssets(
            AnimatorController controller)
        {
            HashSet<Object> reachable =
                CollectReachable(controller);
            var doomed = new HashSet<Object>();
            foreach (Object asset in AssetDatabase
                .LoadAllAssetsAtPath(ControllerPath))
            {
                if (!IsManagedOrphan(asset, reachable)) continue;
                if (asset is AnimatorStateMachine sm)
                    CollectSmObjects(sm, doomed, null);
                else if (asset is AnimatorState state)
                    CollectStateObjects(state, doomed, null);
                else if (asset is BlendTree tree)
                    CollectBlendTreeObjects(tree, doomed);
                else
                    doomed.Add(asset);
            }
            doomed.ExceptWith(reachable);
            if (doomed.Count == 0) return;
            foreach (Object obj in doomed)
                Debug.LogWarning("[MixamoHip] sub-asset órfão "
                    + obj.GetType().Name + " '" + obj.name
                    + "' removido do controller (execução "
                    + "quebrada anterior; rerun não acumula).");
            DestroyCollected(controller, doomed, null);
        }

        private static void CheckNoOrphanManaged(
            AnimatorController controller, string where,
            List<string> problems)
        {
            HashSet<Object> reachable =
                CollectReachable(controller);
            foreach (Object asset in AssetDatabase
                .LoadAllAssetsAtPath(ControllerPath))
                if (IsManagedOrphan(asset, reachable))
                    problems.Add("sub-asset órfão gerenciado "
                        + asset.GetType().Name + " '" + asset.name
                        + "' " + where);
        }

        // Poda estado/sub-SM fora da lista gerenciada. AnyState/
        // entry o chamador já limpou; transição de estado
        // mantido apontando p/ podado é removida aqui.
        private static void PruneUnknownStates(
            AnimatorController controller, AnimatorStateMachine sm,
            params string[] allowedNames)
        {
            var allowed = new HashSet<string>(allowedNames);
            // Filho nulo (YAML quebrado, fileID pendurado) ou
            // repetido (mesmo objeto listado 2x): filtra em
            // vez de quebrar com NRE/objeto destruído na 2ª
            // ocorrência antes da validação apontar o
            // problema. Fica a 1ª entrada (posição dela).
            var liveSubSms = new List<ChildAnimatorStateMachine>();
            var seenSubSms = new HashSet<AnimatorStateMachine>();
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
                if (child.stateMachine != null
                    && seenSubSms.Add(child.stateMachine))
                    liveSubSms.Add(child);
            if (liveSubSms.Count != sm.stateMachines.Length)
                sm.stateMachines = liveSubSms.ToArray();
            var liveStates = new List<ChildAnimatorState>();
            var seenStates = new HashSet<AnimatorState>();
            foreach (ChildAnimatorState child in sm.states)
                if (child.state != null
                    && seenStates.Add(child.state))
                    liveStates.Add(child);
            if (liveStates.Count != sm.states.Length)
                sm.states = liveStates.ToArray();
            foreach (ChildAnimatorStateMachine child in
                new List<ChildAnimatorStateMachine>(
                    sm.stateMachines))
            {
                // Referência interna (default/transição de
                // estado mantido p/ dentro da sub-SM) não
                // protege o interior dela da destruição.
                var doomedObjects = new HashSet<Object>();
                CollectSmObjects(child.stateMachine, doomedObjects,
                    null);
                ClearDefaultIfDoomed(sm, doomedObjects);
                RemoveInboundTransitions(controller, sm,
                    doomedObjects);
                // Transições do pai p/ a sub-SM morreriam órfãs:
                // captura antes, destrói depois da remoção.
                AnimatorTransition[] inbound =
                    sm.GetStateMachineTransitions(
                        child.stateMachine);
                // Nome antes de destruir: .name de objeto
                // destruído lança MissingReferenceException e
                // a poda abortava o setup em vez de convergir.
                string subSmName = child.stateMachine.name;
                sm.RemoveStateMachine(child.stateMachine);
                foreach (AnimatorTransition t
                    in DistinctLive(inbound))
                    DestroyIfUnreferenced(controller, t);
                DestroyStateMachineDeep(controller,
                    child.stateMachine);
                Debug.LogWarning("[MixamoHip] sub-state-machine "
                    + subSmName + " podada de "
                    + sm.name + " (camada gerenciada).");
            }
            // Resíduo que o RemoveStateMachine não tirou
            // (entrada repetida/nula): camada gerenciada não
            // tem sub-SM no grafo final.
            if (sm.stateMachines.Length != 0)
                sm.stateMachines =
                    new ChildAnimatorStateMachine[0];
            var doomed = new List<AnimatorState>();
            foreach (ChildAnimatorState child in sm.states)
                if (!allowed.Contains(child.state.name))
                    doomed.Add(child.state);
            foreach (AnimatorState state in doomed)
            {
                var doomedObjects = new HashSet<Object> { state };
                ClearDefaultIfDoomed(sm, doomedObjects);
                RemoveInboundTransitions(controller, sm,
                    doomedObjects);
                string stateName = state.name;
                sm.RemoveState(state);
                DestroyStateDeep(controller, state);
                Debug.LogWarning("[MixamoHip] estado desconhecido "
                    + stateName + " podado de " + sm.name
                    + " (camada gerenciada).");
            }
            // Sem sub-SM restante, qualquer entrada do
            // dicionário m_StateMachineTransitions é resíduo
            // órfão (a API não o enumera; o gate YAML cobra).
            ClearStateMachineTransitions(controller, sm);
        }

        private static AnimatorStateMachine CreateStateMachine(
            string layerName)
        {
            return new AnimatorStateMachine
            {
                name = layerName,
                hideFlags = HideFlags.HideInHierarchy,
            };
        }

        // syncedLayerIndex é índice cru no array de camadas:
        // remover duplicata ou reordenar sem remapear faz a
        // camada sincronizada apontar p/ OUTRA camada. Captura
        // o alvo por identidade antes e restaura o índice novo
        // depois (alvo removido vira -1, sem sync). O casamento
        // cai p/ nome+ocorrência se o getter de layers devolver
        // cópias dos elementos em vez das mesmas referências.
        private sealed class SyncedSnapshot
        {
            public AnimatorControllerLayer[] Layers;
            public AnimatorControllerLayer[] Targets;
        }

        private static SyncedSnapshot CaptureSyncedTargets(
            AnimatorController controller)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            var targets = new AnimatorControllerLayer[layers.Length];
            for (int i = 0; i < layers.Length; i++)
                targets[i] = layers[i].syncedLayerIndex >= 0
                        && layers[i].syncedLayerIndex < layers.Length
                    ? layers[layers[i].syncedLayerIndex]
                    : null;
            return new SyncedSnapshot
            {
                Layers = layers,
                Targets = targets,
            };
        }

        private static int FindSnapshotLayer(
            AnimatorControllerLayer[] current,
            AnimatorControllerLayer[] snapshot, int snapshotIndex)
        {
            for (int i = 0; i < current.Length; i++)
                if (current[i] == snapshot[snapshotIndex])
                    return i;
            int occurrence = 0;
            for (int i = 0; i < snapshotIndex; i++)
                if (snapshot[i].name == snapshot[snapshotIndex].name)
                    occurrence++;
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i].name != snapshot[snapshotIndex].name)
                    continue;
                if (occurrence == 0) return i;
                occurrence--;
            }
            return -1;
        }

        private static void RestoreSyncedTargets(
            AnimatorController controller, SyncedSnapshot snapshot)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < snapshot.Layers.Length; i++)
            {
                int currentIndex = FindSnapshotLayer(layers,
                    snapshot.Layers, i);
                if (currentIndex < 0) continue;
                int targetIndex = -1;
                if (snapshot.Targets[i] != null)
                {
                    int targetSnapshot = System.Array.IndexOf(
                        snapshot.Layers, snapshot.Targets[i]);
                    if (targetSnapshot >= 0)
                        targetIndex = FindSnapshotLayer(layers,
                            snapshot.Layers, targetSnapshot);
                }
                layers[currentIndex].syncedLayerIndex = targetIndex;
            }
            controller.layers = layers;
        }

        private static AnimatorStateMachine EnsureLayer(
            AnimatorController controller, string layerName,
            AvatarMask mask)
        {
            // Duplicata da camada (rerun quebrado/manual): fica a
            // primeira, as outras saem (de trás p/ frente p/ o
            // índice não andar) e a SM delas é destruída se for
            // deste controller e não for a da camada mantida.
            int index = FindLayerIndex(controller, layerName);
            if (index >= 0)
            {
                var syncedTargets = CaptureSyncedTargets(controller);
                AnimatorStateMachine kept =
                    controller.layers[index].stateMachine;
                for (int i = controller.layers.Length - 1;
                     i > index; i--)
                {
                    if (controller.layers[i].name != layerName)
                        continue;
                    AnimatorStateMachine dupSm =
                        controller.layers[i].stateMachine;
                    List<Object> dupBehaviours = LayerArrayObjects(
                        controller, i, "m_Behaviours");
                    List<Object> dupMotions = LayerArrayObjects(
                        controller, i, "m_Motions");
                    controller.RemoveLayer(i);
                    // Behaviour/motion BlendTree da camada
                    // duplicada não fica órfão no YAML (poupa o
                    // ainda referenciado; clipe nunca).
                    if (dupBehaviours.Count > 0
                        || dupMotions.Count > 0)
                    {
                        HashSet<Object> referenced =
                            CollectReachable(controller);
                        foreach (Object behaviour
                            in dupBehaviours)
                            DestroyIfUnreferenced(behaviour,
                                referenced);
                        foreach (Object motion in dupMotions)
                            if (motion is BlendTree dupTree
                                && !referenced.Contains(dupTree))
                                DestroyBlendTreeIfUnreferenced(
                                    controller, dupTree);
                    }
                    // Profundo: destruir só a SM deixava
                    // estados/transições dela órfãos no YAML.
                    // Objeto ainda referenciado por outra camada
                    // é poupado; o default da SM mantida é
                    // referência interna gerenciada (o Run o
                    // reatribui) e não protege a duplicata.
                    if (dupSm != null && dupSm != kept)
                    {
                        if (kept != null)
                        {
                            var dupObjects = new HashSet<Object>();
                            CollectSmObjects(dupSm, dupObjects,
                                null);
                            ClearDefaultIfDoomed(kept, dupObjects);
                            RemoveInboundTransitions(controller,
                                kept, dupObjects);
                        }
                        DestroyStateMachineDeep(controller, dupSm);
                    }
                    Debug.LogWarning("[MixamoHip] camada duplicada "
                        + layerName + " removida (índice " + i + ").");
                }
                // Índices andaram p/ quem estava após a
                // duplicata: syncedLayerIndex segue o alvo.
                RestoreSyncedTargets(controller, syncedTargets);
            }
            index = FindLayerIndex(controller, layerName);
            if (index >= 0)
            {
                // layers devolve cópia do array (struct): reparo
                // precisa gravar de volta em controller.layers.
                AnimatorControllerLayer[] layers = controller.layers;
                AnimatorControllerLayer layer = layers[index];
                // SM compartilhada com outra camada (duplicar
                // camada no editor reaproveita a SM; Hip e Punch
                // também podem cair na mesma): mutar ela
                // apagaria AnyState/estados da outra camada
                // (ex.: a mira da UpperBody). Trata como o
                // reparo de SM nula: SM nova registrada, a
                // compartilhada NÃO é destruída nem tocada.
                bool shared = layer.stateMachine != null
                    && IsStateMachineShared(controller, index,
                        layer.stateMachine);
                if (shared
                    || layer.stateMachine == null
                    || !EnsureSubAsset(controller, layer.stateMachine))
                {
                    // Reparo do bug de serialização: camada existe
                    // mas m_StateMachine {fileID: 0} (ou SM de
                    // outro asset) — os estados da execução
                    // quebrada nunca foram salvos aqui. Cria a SM
                    // nova, REGISTRA no controller e só então
                    // atribui à camada; EnsureState/AddAnyState
                    // do fluxo normal recriam estados/transições.
                    AnimatorStateMachine fresh =
                        CreateStateMachine(layerName);
                    // Antes de atribuir/criar estado: SM não
                    // registrada aqui é o fileID 0 original.
                    RegisterOrThrow(controller, fresh,
                        "stateMachine reparada da camada "
                        + layerName);
                    layer.stateMachine = fresh;
                    Debug.LogWarning("[MixamoHip] camada "
                        + layerName + " existia com stateMachine "
                        + (shared
                            ? "compartilhada com outra camada"
                            : "nula/estrangeira (não serializada "
                              + "neste controller)")
                        + " — SM recriada e registrada, "
                        + "estados serão recriados nesta execução.");
                }
                // Normaliza SEMPRE (não só no reparo): máscara,
                // Override, peso default 0 (spawn/late-join; quem
                // modula é o HudHipCarryPose), sem IK, sem sync.
                layer.avatarMask = mask;
                layer.blendingMode =
                    AnimatorLayerBlendingMode.Override;
                layer.defaultWeight = 0f;
                layer.iKPass = false;
                layer.syncedLayerIndex = -1;
                layer.syncedLayerAffectsTiming = false;
                layers[index] = layer;
                controller.layers = layers;
                ClearLayerBehavioursAndMotions(controller, index);
                // Nome da SM converge p/ o da camada (SM
                // renomeada à mão não sobrevive ao rerun).
                layer.stateMachine.name = layerName;
                ClearBehaviours(controller, layer.stateMachine);
                return layer.stateMachine;
            }
            AnimatorStateMachine sm = CreateStateMachine(layerName);
            // Registra a SM ANTES do AddLayer e de qualquer
            // estado: AddState/AddAnyStateTransition só registram
            // o sub-asset se a SM já estiver dentro do asset do
            // controller — era exatamente esse o bug do
            // m_StateMachine {fileID: 0}.
            RegisterOrThrow(controller, sm,
                "stateMachine nova da camada " + layerName);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = layerName,
                defaultWeight = 0f, // nasce desligada (spawn/late-join)
                blendingMode = AnimatorLayerBlendingMode.Override,
                avatarMask = mask,
                iKPass = false,
                syncedLayerIndex = -1,
                syncedLayerAffectsTiming = false,
                stateMachine = sm,
            });
            ClearLayerBehavioursAndMotions(controller,
                controller.layers.Length - 1);
            ClearBehaviours(controller, sm);
            return sm;
        }

        // Força Base=0/UpperBody=1/UpperBodyHip=2/
        // PunchUpperBody=3 (Punch por cima do Hip). As demais
        // camadas vão p/ a cauda mantendo a ordem relativa.
        // Base/UpperBody são únicas (preflight) e Hip/Punch
        // já foram deduplicadas no EnsureLayer. Extrair as
        // quatro pelo nome repara também a Base deslocada p/
        // a cauda com Hip/Punch já em 2/3 ([Estranha,
        // UpperBody, Hip, Punch, Base]), caso em que o retorno
        // cedo antigo travava o rerun na validação p/ sempre.
        private static void EnsureManagedLayerOrder(
            AnimatorController controller)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            if (layers.Length >= 4
                && layers[0].name == "Base Layer"
                && layers[1].name == "UpperBody"
                && layers[2].name == HipLayerName
                && layers[3].name == PunchLayerName)
                return;
            var syncedTargets = CaptureSyncedTargets(controller);
            AnimatorControllerLayer baseLayer = null;
            AnimatorControllerLayer upper = null;
            AnimatorControllerLayer hip = null;
            AnimatorControllerLayer punch = null;
            var tail = new List<AnimatorControllerLayer>();
            foreach (AnimatorControllerLayer layer in layers)
            {
                if (layer.name == "Base Layer" && baseLayer == null)
                    baseLayer = layer;
                else if (layer.name == "UpperBody" && upper == null)
                    upper = layer;
                else if (layer.name == HipLayerName && hip == null)
                    hip = layer;
                else if (layer.name == PunchLayerName
                    && punch == null)
                    punch = layer;
                else
                    tail.Add(layer);
            }
            if (baseLayer == null || upper == null
                || hip == null || punch == null)
                return; // ValidateBuilt aponta o problema
            var ordered = new List<AnimatorControllerLayer>
            {
                baseLayer, upper, hip, punch,
            };
            ordered.AddRange(tail);
            controller.layers = ordered.ToArray();
            RestoreSyncedTargets(controller, syncedTargets);
            Debug.LogWarning("[MixamoHip] ordem das camadas "
                + "normalizada: Base=0, UpperBody=1, "
                + HipLayerName + "=2, " + PunchLayerName + "=3.");
        }

        // Remove estado gerenciado (clipe opcional sumiu):
        // tira da SM, limpa transições de outros estados que
        // apontavam p/ ele e destrói o sub-asset se for deste
        // controller. AnyState/entry o chamador já limpou.
        private static void RemoveManagedState(
            AnimatorController controller, AnimatorStateMachine sm,
            string name)
        {
            var doomed = new List<AnimatorState>();
            var seenDoomed = new HashSet<AnimatorState>();
            foreach (ChildAnimatorState child in sm.states)
                if (child.state != null
                    && child.state.name == name
                    && seenDoomed.Add(child.state))
                    doomed.Add(child.state);
            foreach (AnimatorState state in doomed)
            {
                var doomedObjects = new HashSet<Object> { state };
                ClearDefaultIfDoomed(sm, doomedObjects);
                RemoveInboundTransitions(controller, sm,
                    doomedObjects);
                sm.RemoveState(state);
                // Profundo: saída/behaviour/BlendTree do estado
                // não ficam órfãos; compartilhado é poupado.
                // (Log usa o parâmetro `name`, não state.name:
                // objeto destruído lançaria no log.)
                DestroyStateDeep(controller, state);
                Debug.LogWarning("[MixamoHip] estado " + name
                    + " removido de " + sm.name
                    + " (clipe ausente nesta execução).");
            }
        }

        private static AnimatorState EnsureState(
            AnimatorController controller, AnimatorStateMachine sm,
            string name, Motion motion)
        {
            // Mesmo objeto listado 2x na SM (YAML quebrado):
            // RemoveState/Destroy no duplicado mataria o
            // mantido. Deduplica as entradas antes.
            var seenStates = new HashSet<AnimatorState>();
            var deduped = new List<ChildAnimatorState>();
            foreach (ChildAnimatorState child in sm.states)
                if (child.state != null
                    && seenStates.Add(child.state))
                    deduped.Add(child);
            if (deduped.Count != sm.states.Length)
                sm.states = deduped.ToArray();
            AnimatorState kept = null;
            foreach (ChildAnimatorState child
                in new List<ChildAnimatorState>(sm.states))
            {
                if (child.state.name != name) continue;
                if (kept == null
                    && EnsureSubAsset(controller, child.state)
                    && !IsStateInOtherLayer(controller, sm,
                        child.state))
                {
                    kept = child.state;
                    continue;
                }
                // Duplicata do mesmo nome, estado de outro
                // asset ou compartilhado com outra camada: sai
                // da SM (destrói fundo só o que ninguém mais
                // referencia) e o mantido/recriado assume o
                // nome sozinho. Default apontando p/ ele é
                // referência interna: limpa (Run reatribui).
                ClearDefaultIfDoomed(sm,
                    new HashSet<Object> { child.state });
                sm.RemoveState(child.state);
                DestroyStateDeep(controller, child.state, motion);
                Debug.LogWarning("[MixamoHip] estado duplicado/"
                    + "estrangeiro " + name + " removido de "
                    + sm.name + ".");
            }
            if (kept == null)
            {
                kept = sm.AddState(name);
                RegisterOrThrow(controller, kept,
                    "estado novo " + name + " de " + sm.name);
            }
            // Determinístico a cada rerun: motion, WD=true,
            // speed 1 (o Punch reaplica o dele depois), sem
            // mirror/IK/cycleOffset/parâmetro/behaviour de
            // edição manual e NENHUMA transição de saída velha
            // — quem manda é AnyState (Hip) / a saída recriada
            // (Punch). BlendTree antiga substituída não vira
            // órfã no YAML.
            BlendTree oldTree = kept.motion as BlendTree;
            kept.motion = motion;
            DestroyBlendTreeIfUnreferenced(controller, oldTree,
                motion as BlendTree);
            kept.writeDefaultValues = true;
            kept.speed = 1f;
            kept.mirror = false;
            kept.iKOnFeet = false;
            kept.cycleOffset = 0f;
            kept.tag = string.Empty;
            kept.speedParameterActive = false;
            kept.speedParameter = string.Empty;
            kept.mirrorParameterActive = false;
            kept.mirrorParameter = string.Empty;
            kept.cycleOffsetParameterActive = false;
            kept.cycleOffsetParameter = string.Empty;
            kept.timeParameterActive = false;
            kept.timeParameter = string.Empty;
            ClearBehaviours(controller, kept);
            List<AnimatorStateTransition> oldTransitions =
                DistinctLive(kept.transitions);
            foreach (AnimatorStateTransition t in oldTransitions)
                kept.RemoveTransition(t);
            // Resíduo nulo/duplicado que o RemoveTransition
            // não tirou: estado gerenciado nasce sem saída.
            if (kept.transitions.Length != 0)
                kept.transitions = new AnimatorStateTransition[0];
            foreach (AnimatorStateTransition t in oldTransitions)
                DestroyIfUnreferenced(controller, t);
            return kept;
        }

        // A tree é usada por algum estado que não é o HipCarry
        // desta SM (outra camada, sub-SM, filho aninhado de
        // outra tree)? Reaproveitar/mutar ela mexeria nesse
        // estado (ex.: mira da UpperBody usando o mesmo
        // HipCarryBlend por cópia/YAML).
        private static bool IsTreeReferencedOutsideHipCarry(
            AnimatorController controller, AnimatorStateMachine hipSm,
            BlendTree tree)
        {
            // Referência só pelo m_Motions de uma camada
            // (resíduo de syncedLayerIndex) também conta:
            // reaproveitar/mutar a tree mexeria nessa camada.
            var layerRefs = new HashSet<Object>();
            CollectLayerSerializedRefs(controller, layerRefs);
            if (layerRefs.Contains(tree)) return true;
            foreach (AnimatorControllerLayer layer
                in controller.layers)
                if (IsTreeReferencedOutsideHipCarry(
                        layer.stateMachine, layer.stateMachine == hipSm,
                        tree, new HashSet<Object>()))
                    return true;
            return false;
        }

        private static bool IsTreeReferencedOutsideHipCarry(
            AnimatorStateMachine sm, bool isHipSm, BlendTree tree,
            HashSet<Object> visited)
        {
            if (sm == null || !visited.Add(sm)) return false;
            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state == null) continue;
                if (isHipSm && child.state.name == "HipCarry")
                    continue;
                var motions = new HashSet<Object>();
                CollectBlendTreeObjects(
                    child.state.motion as BlendTree, motions);
                if (motions.Contains(tree)) return true;
            }
            // Estado só alcançável como destino/default também
            // conta: a coleta dele inclui a tree da motion.
            var reachable = new HashSet<Object>();
            CollectSmObjects(sm, reachable, null);
            if (reachable.Contains(tree))
            {
                // Pode ser só o próprio HipCarry: confirma que
                // algum estado fora dele referencia a tree.
                foreach (Object obj in reachable)
                {
                    if (!(obj is AnimatorState state)) continue;
                    if (isHipSm && state.name == "HipCarry"
                        && IsStateInSm(sm, state))
                        continue;
                    var motions = new HashSet<Object>();
                    CollectBlendTreeObjects(
                        state.motion as BlendTree, motions);
                    if (motions.Contains(tree)) return true;
                }
            }
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
                if (IsTreeReferencedOutsideHipCarry(
                        child.stateMachine, false, tree, visited))
                    return true;
            return false;
        }

        private static bool IsStateInSm(AnimatorStateMachine sm,
            AnimatorState state)
        {
            foreach (ChildAnimatorState child in sm.states)
                if (child.state == state) return true;
            return false;
        }

        private static AnimatorState EnsureCarryState(
            AnimatorController controller, AnimatorStateMachine sm,
            AnimationClip aimingIdle, AnimationClip strafe,
            AnimationClip rifleRun)
        {
            // Tree mantida, em ordem de preferência: a que o
            // HipCarry já usa (se for deste controller e não
            // for compartilhada fora do HipCarry); senão um
            // HipCarryBlend órfão já sub-asset do controller
            // — a execução quebrada deixou um assim no YAML —
            // em vez de criar outro a cada reparo; senão uma
            // nova registrada. Motion estrangeira/clipe solto no
            // HipCarry NÃO é aceita: o estado é do BlendTree.
            BlendTree carryTree = null;
            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state.name != "HipCarry") continue;
                if (child.state.motion is BlendTree existing
                    && IsInController(existing)
                    && !IsTreeReferencedOutsideHipCarry(
                        controller, sm, existing))
                    carryTree = existing;
                break;
            }
            if (carryTree == null)
            {
                foreach (Object asset in AssetDatabase
                    .LoadAllAssetsAtPath(ControllerPath))
                {
                    if (asset is BlendTree tree
                        && tree.name == "HipCarryBlend"
                        && !IsTreeReferencedOutsideHipCarry(
                            controller, sm, tree))
                    {
                        carryTree = tree;
                        break;
                    }
                }
            }
            if (carryTree == null)
            {
                carryTree = new BlendTree
                {
                    name = "HipCarryBlend",
                    hideFlags = HideFlags.HideInHierarchy,
                };
                RegisterOrThrow(controller, carryTree,
                    "HipCarryBlend novo");
            }
            carryTree.name = "HipCarryBlend";
            // Reaproveitada (existente/órfã) também converge:
            // registrada neste controller e HideInHierarchy,
            // como SM/estado/transição.
            RegisterOrThrow(controller, carryTree,
                "HipCarryBlend reaproveitado");
            ConfigureCarryTree(controller, carryTree, aimingIdle,
                strafe, rifleRun);
            AnimatorState carry = EnsureState(
                controller, sm, "HipCarry", carryTree);
            // Órfãos HipCarryBlend que sobraram (execuções
            // quebradas acumulavam um por reparo) e que nenhum
            // estado de camada nenhuma referencia: destrói.
            var referenced = new HashSet<Motion>();
            foreach (AnimatorControllerLayer layer
                in controller.layers)
                if (layer.stateMachine != null)
                    CollectReferencedMotions(
                        layer.stateMachine, referenced);
            foreach (Object asset in AssetDatabase
                .LoadAllAssetsAtPath(ControllerPath))
            {
                if (asset is BlendTree tree
                    && tree.name == "HipCarryBlend"
                    && tree != carryTree
                    && !referenced.Contains(tree))
                {
                    // Fundo: tree aninhada do órfão (nome
                    // qualquer, fora da poda de órfãos
                    // gerenciados) não vaza no YAML; o que
                    // outra camada alcança é poupado dentro.
                    DestroyBlendTreeIfUnreferenced(controller,
                        tree, carryTree);
                    Debug.LogWarning("[MixamoHip] HipCarryBlend "
                        + "órfão removido do controller.");
                }
            }
            return carry;
        }

        // Carry: BlendTree 1D por Speed (mesmo parâmetro da Base;
        // limiares 0/3/6,8 — parado no Aiming Idle, andar 4,2
        // mistura Strafe->Rifle Run e correr 6,8 satura no Rifle
        // Run, arma pra frente). RECONSTRÓI os filhos na mesma
        // ordem/limiares a cada execução (ex.: Rifle Run
        // importado depois da 1ª execução entra no rerun; rerun
        // sem mudança gera a lista idêntica, sem duplicar filho).
        // timeScale explícito: o default do struct ChildMotion é
        // 0, não 1. useAutomaticThresholds=false p/ o 6,8 valer.
        private static void ConfigureCarryTree(
            AnimatorController controller, BlendTree tree,
            AnimationClip aimingIdle, AnimationClip strafe,
            AnimationClip rifleRun)
        {
            // Filho BlendTree antigo (edição manual/aninhado)
            // sai junto com a reconstrução, sem órfão no YAML.
            var oldChildTrees = new List<BlendTree>();
            foreach (ChildMotion child in tree.children)
                if (child.motion is BlendTree childTree)
                    oldChildTrees.Add(childTree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            // Simple1D ignora o Y, mas o YAML exato converge:
            // tree reaproveitada com Y editado não sobrevive.
            tree.blendParameterY = "Blend";
            tree.useAutomaticThresholds = false;
            var children = new List<ChildMotion>
            {
                new ChildMotion
                {
                    motion = aimingIdle, threshold = 0f,
                    timeScale = 1f, cycleOffset = 0f,
                    mirror = false,
                    directBlendParameter = "Blend",
                },
            };
            if (UseStrafeInBlend && strafe != null)
                children.Add(new ChildMotion
                {
                    motion = strafe, threshold = 3f,
                    timeScale = 1f, cycleOffset = 0f,
                    mirror = false,
                    directBlendParameter = "Blend",
                });
            if (rifleRun != null)
                children.Add(new ChildMotion
                {
                    motion = rifleRun,
                    threshold = RifleRunThreshold,
                    timeScale = 1f, cycleOffset = 0f,
                    mirror = false,
                    directBlendParameter = "Blend",
                });
            tree.children = children.ToArray();
            // m_Min/MaxThreshold não acompanham os filhos via API
            // (o YAML órfão tinha max=1 com filho em 3): sincroniza
            // pelo SerializedObject p/ o YAML refletir 0..último.
            var serialized = new SerializedObject(tree);
            SerializedProperty min =
                serialized.FindProperty("m_MinThreshold");
            SerializedProperty max =
                serialized.FindProperty("m_MaxThreshold");
            if (min != null) min.floatValue = 0f;
            if (max != null)
                max.floatValue =
                    children[children.Count - 1].threshold;
            // Sem API pública; idem resíduo de edição manual.
            SerializedProperty normalized =
                serialized.FindProperty("m_NormalizedBlendValues");
            if (normalized != null) normalized.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            foreach (BlendTree oldChildTree in oldChildTrees)
                DestroyBlendTreeIfUnreferenced(controller,
                    oldChildTree, tree);
        }

        private static void CollectReferencedMotions(
            AnimatorStateMachine sm, HashSet<Motion> referenced)
        {
            foreach (ChildAnimatorState child in sm.states)
                if (child.state != null
                    && child.state.motion != null)
                    referenced.Add(child.state.motion);
            foreach (ChildAnimatorStateMachine child
                in sm.stateMachines)
                if (child.stateMachine != null)
                    CollectReferencedMotions(
                        child.stateMachine, referenced);
        }

        private static void ClearAnyStateTransitions(
            AnimatorController controller, AnimatorStateMachine sm)
        {
            List<AnimatorStateTransition> oldTransitions =
                DistinctLive(sm.anyStateTransitions);
            foreach (AnimatorStateTransition transition
                in oldTransitions)
                sm.RemoveAnyStateTransition(transition);
            // Resíduo nulo/duplicado que o Remove não tirou
            // (ele só remove uma ocorrência): zera a lista
            // antes de destruir, senão a entrada repetida
            // protegia a transição da destruição e ela
            // sobrava órfã no YAML.
            if (sm.anyStateTransitions.Length != 0)
                sm.anyStateTransitions =
                    new AnimatorStateTransition[0];
            foreach (AnimatorStateTransition transition
                in oldTransitions)
                DestroyIfUnreferenced(controller, transition);
        }

        // Entry transition velha desviaria a entrada da SM do
        // defaultState: camada gerenciada entra pelo default.
        private static void ClearEntryTransitions(
            AnimatorController controller, AnimatorStateMachine sm)
        {
            List<AnimatorTransition> oldTransitions =
                DistinctLive(sm.entryTransitions);
            foreach (AnimatorTransition transition
                in oldTransitions)
                sm.RemoveEntryTransition(transition);
            if (sm.entryTransitions.Length != 0)
                sm.entryTransitions = new AnimatorTransition[0];
            foreach (AnimatorTransition transition
                in oldTransitions)
                DestroyIfUnreferenced(controller, transition);
        }

        // Referências (chaves SM + transições) dentro do
        // dicionário serializado m_StateMachineTransitions da
        // SM. Entrada órfã (chave sem sub-SM correspondente,
        // YAML editado/sub-SM removida à mão) não é enumerável
        // pela API — GetStateMachineTransitions só responde
        // por sub-SM existente — mas o gate YAML conta os
        // fileIDs da seção e reprova resíduo. -1 = campo não
        // exposto pelo SerializedObject nesta versão (quem
        // confere trata como resíduo: falha alto, não sucesso
        // cego sobre campo que o gate lê do disco).
        private static int StateMachineTransitionRefCount(
            AnimatorStateMachine sm)
        {
            if (sm == null) return -1;
            var serialized = new SerializedObject(sm);
            SerializedProperty property = serialized.FindProperty(
                "m_StateMachineTransitions");
            if (property == null) return -1;
            int count = 0;
            SerializedProperty iterator = property.Copy();
            SerializedProperty end = property.GetEndProperty();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren)
                && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = true;
                if (iterator.propertyType
                        == SerializedPropertyType.ObjectReference
                    && iterator.objectReferenceValue != null)
                    count++;
            }
            return count;
        }

        // Esvazia o m_StateMachineTransitions da SM gerenciada
        // (grafo final não tem sub-SM, logo não tem transição
        // de sub-SM): limpa os arrays filhos do dicionário
        // (m_Keys/m_Values na serialização atual; array direto
        // se a forma mudar) e destrói as transições que
        // ninguém mais referencia. Chave SM nunca é destruída
        // aqui — só desreferenciada do dicionário.
        private static void ClearStateMachineTransitions(
            AnimatorController controller, AnimatorStateMachine sm)
        {
            var serialized = new SerializedObject(sm);
            SerializedProperty property = serialized.FindProperty(
                "m_StateMachineTransitions");
            if (property == null)
            {
                Debug.LogWarning("[MixamoHip] "
                    + "m_StateMachineTransitions não exposto em "
                    + sm.name + " — resíduo órfão, se houver, "
                    + "será cobrado na validação.");
                return;
            }
            var transitions = new List<Object>();
            SerializedProperty iterator = property.Copy();
            SerializedProperty end = property.GetEndProperty();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren)
                && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = true;
                if (iterator.propertyType
                        == SerializedPropertyType.ObjectReference
                    && iterator.objectReferenceValue
                        is AnimatorTransition)
                    transitions.Add(
                        iterator.objectReferenceValue);
            }
            var arrayPaths = new List<string>();
            if (property.isArray)
                arrayPaths.Add(property.propertyPath);
            else
            {
                SerializedProperty child = property.Copy();
                SerializedProperty childEnd =
                    property.GetEndProperty();
                bool enter = true;
                while (child.NextVisible(enter)
                    && !SerializedProperty.EqualContents(child,
                        childEnd))
                {
                    // Só filhos diretos: zerar o array pai
                    // invalida os caminhos dos netos.
                    enter = child.depth == property.depth;
                    if (child.depth == property.depth + 1
                        && child.isArray)
                        arrayPaths.Add(child.propertyPath);
                }
            }
            bool cleared = false;
            foreach (string path in arrayPaths)
            {
                SerializedProperty array =
                    serialized.FindProperty(path);
                if (array != null && array.isArray
                    && array.arraySize > 0)
                {
                    array.arraySize = 0;
                    cleared = true;
                }
            }
            if (cleared)
                serialized.ApplyModifiedPropertiesWithoutUndo();
            foreach (Object transition in transitions)
                DestroyIfUnreferenced(controller, transition);
        }

        // Condição opcional: (nome, valor, incluir). Sem o terceiro
        // elemento, inclui sempre.
        private static List<(string, bool)> Conditions(
            params (string parameter, bool value, bool include)[]
                conditions)
        {
            var result = new List<(string, bool)>();
            foreach (var (parameter, value, include) in conditions)
                if (include) result.Add((parameter, value));
            return result;
        }


        // Spec de uma transição AnyState do Hip: destino,
        // duração e condições. Construção e ValidateBuilt leem
        // a mesma lista, na ordem de prioridade.
        private sealed class AnyStateSpec
        {
            public readonly AnimatorState Destination;
            // Nome em string: o VerifySaved lê a spec DEPOIS
            // do reimport pós-save, e se o save quebrou o
            // reimport pode ter destruído o estado não
            // serializado — Destination.name lançaria em vez
            // de a conferência reprovar com diagnóstico.
            public readonly string DestinationName;
            public readonly float Duration;
            public readonly List<(string parameter, bool value)>
                Conditions;

            public AnyStateSpec(AnimatorState destination,
                float duration,
                List<(string parameter, bool value)> conditions)
            {
                Destination = destination;
                DestinationName = destination.name;
                Duration = duration;
                Conditions = conditions;
            }
        }

        private static void AddAnyState(
            AnimatorController controller, AnimatorStateMachine sm,
            AnyStateSpec spec)
        {
            AnimatorStateTransition t =
                sm.AddAnyStateTransition(spec.Destination);
            RegisterOrThrow(controller, t,
                "AnyState -> " + spec.DestinationName
                + " de " + sm.name);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = spec.Duration;
            t.canTransitionToSelf = false;
            NormalizeTransition(t);
            foreach (var (parameter, value) in spec.Conditions)
                t.AddCondition(value
                    ? AnimatorConditionMode.If
                    : AnimatorConditionMode.IfNot, 0f, parameter);
        }

        // Valida TODOS os parâmetros antes de criar qualquer um:
        // existente com tipo errado ou duplicado = aborta sem
        // mutar (condição If/IfNot em parâmetro Float e SetBool
        // em Trigger falham em silêncio no runtime).
        private static bool EnsureParameters(
            AnimatorController controller,
            params (string name,
                AnimatorControllerParameterType type)[] wanted)
        {
            // Duplicata de QUALQUER parâmetro reprova no gate
            // (nome duplicado = SetBool/SetFloat ambíguo no
            // runtime), não só dos gerenciados: sem isto o
            // setup salvava sucesso sobre um Jump duplicado e
            // só o gate falhava, em todo rerun. Não apagamos
            // parâmetro do template p/ reparar: aborta sem
            // mutar, como tipo errado/duplicata gerenciada.
            var seenNames = new HashSet<string>();
            foreach (AnimatorControllerParameter parameter
                in controller.parameters)
            {
                // Sem nome (YAML quebrado): o gate reprova e
                // SetBool/SetFloat nele é ambíguo — aborta sem
                // mutar em vez de salvar sucesso por cima.
                if (parameter == null
                    || string.IsNullOrEmpty(parameter.name))
                {
                    Debug.LogError("[MixamoHip] parâmetro sem "
                        + "nome no controller — abortando sem "
                        + "alterar nada. Remova-o no Animator e "
                        + "rode de novo.");
                    return false;
                }
                if (!seenNames.Add(parameter.name))
                {
                    Debug.LogError("[MixamoHip] parâmetro "
                        + parameter.name + " duplicado no "
                        + "controller — abortando sem alterar "
                        + "nada. Remova a duplicata no Animator "
                        + "e rode de novo.");
                    return false;
                }
            }
            foreach (var (name, type) in wanted)
            {
                int count = 0;
                foreach (var p in controller.parameters)
                {
                    if (p.name != name) continue;
                    count++;
                    if (p.type != type)
                    {
                        Debug.LogError("[MixamoHip] parâmetro "
                            + name + " existe com tipo " + p.type
                            + ", esperado " + type + " — abortando "
                            + "sem alterar o controller. Corrija o "
                            + "tipo no Animator e rode de novo.");
                        return false;
                    }
                }
                if (count > 1)
                {
                    Debug.LogError("[MixamoHip] parâmetro " + name
                        + " duplicado (" + count + "x) — abortando "
                        + "sem alterar o controller.");
                    return false;
                }
            }
            foreach (var (name, type) in wanted)
            {
                bool exists = false;
                foreach (var p in controller.parameters)
                    if (p.name == name) exists = true;
                if (!exists) controller.AddParameter(name, type);
            }
            // Default determinístico: Hip* nasce false e Speed
            // 0 mesmo se edição manual ligou o default (spawn/
            // late-join entraria em HipFire/HipReload até o
            // primeiro SetBool do runtime). Grava o array de
            // volta: mutar só o objeto devolvido pelo getter
            // não garante serialização.
            AnimatorControllerParameter[] parameters =
                controller.parameters;
            foreach (AnimatorControllerParameter parameter
                in parameters)
            {
                foreach (var (name, type) in wanted)
                {
                    if (parameter.name != name) continue;
                    // Os três campos: resíduo no campo de outro
                    // tipo (ex.: defaultInt de um Bool) também
                    // converge p/ o YAML canônico.
                    parameter.defaultBool = false;
                    parameter.defaultFloat = 0f;
                    parameter.defaultInt = 0;
                }
            }
            controller.parameters = parameters;
            return true;
        }

        // Parâmetro gerenciado presente 1x, tipo e default
        // certos (memória e disco leem a mesma conferência).
        private static void CheckManagedParameters(
            AnimatorController controller, string where,
            List<string> problems)
        {
            // Duplicata qualquer (gate reprova; preflight do
            // EnsureParameters aborta — aqui é a prova em
            // memória/disco de que nenhuma apareceu no save).
            var seenNames = new HashSet<string>();
            foreach (AnimatorControllerParameter parameter
                in controller.parameters)
            {
                if (parameter == null
                    || string.IsNullOrEmpty(parameter.name))
                    problems.Add("parâmetro sem nome " + where);
                else if (!seenNames.Add(parameter.name))
                    problems.Add("parâmetro " + parameter.name
                        + " duplicado " + where);
            }
            foreach (var (name, type) in ManagedParameters)
            {
                int count = 0;
                foreach (AnimatorControllerParameter parameter
                    in controller.parameters)
                {
                    if (parameter == null
                        || parameter.name != name
                        || parameter.type != type)
                        continue;
                    count++;
                    if (parameter.defaultBool
                        || parameter.defaultFloat != 0f
                        || parameter.defaultInt != 0)
                        problems.Add("parâmetro " + name
                            + " com default não-zero (bool="
                            + parameter.defaultBool + ", float="
                            + parameter.defaultFloat + ", int="
                            + parameter.defaultInt + ") " + where);
                }
                Check(count == 1,
                    "parâmetro " + name + "/" + type + " " + where
                    + ": " + count + "x, esperado 1", problems);
            }
        }

        // ------------------------------------------------ validação

        private static AnimatorState FindState(
            AnimatorStateMachine sm, string name)
        {
            AnimatorState found = null;
            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state == null
                    || child.state.name != name) continue;
                if (found != null) return null; // duplicado
                found = child.state;
            }
            return found;
        }

        private static bool Check(bool condition, string problem,
            List<string> problems)
        {
            if (!condition) problems.Add(problem);
            return condition;
        }

        private static void CheckRegistered(Object obj, string label,
            List<string> problems)
        {
            Check(obj != null && IsInController(obj)
                    && obj.hideFlags
                        == HideFlags.HideInHierarchy,
                label + " não é sub-asset do controller com "
                + "hideFlags HideInHierarchy", problems);
        }

        // Normalização completa do estado gerenciado (o que o
        // EnsureState grava e o gate do pipeline exige em API
        // e YAML): speed exata, WD, sem mirror/IK/cycleOffset,
        // sem parâmetro de estado, sem tag, sem behaviour.
        private static void CheckStateNormalized(
            AnimatorState state, string name, float expectedSpeed,
            List<string> problems)
        {
            if (state == null) return;
            Check(state.speed == expectedSpeed
                && state.writeDefaultValues
                && !state.mirror && !state.iKOnFeet
                && state.cycleOffset == 0f
                && !state.speedParameterActive
                && !state.mirrorParameterActive
                && !state.cycleOffsetParameterActive
                && !state.timeParameterActive
                && string.IsNullOrEmpty(state.speedParameter)
                && string.IsNullOrEmpty(state.mirrorParameter)
                && string.IsNullOrEmpty(state.cycleOffsetParameter)
                && string.IsNullOrEmpty(state.timeParameter)
                && string.IsNullOrEmpty(state.tag)
                && state.behaviours.Length == 0,
                name + " não normalizado (speed/WD/mirror/IK/"
                + "cycleOffset/parâmetros/tag/behaviour)",
                problems);
        }

        // Transição gerenciada sem destino-SM nem interrupção
        // (NormalizeTransition grava; destino-SM desviaria p/
        // outra máquina e interrupção mudaria a prioridade).
        private static void CheckTransitionNormalized(
            AnimatorStateTransition transition, string label,
            List<string> problems, float expectedExitTime = 0f)
        {
            Check(transition != null
                && transition.destinationStateMachine == null
                && !transition.isExit
                && transition.interruptionSource
                    == TransitionInterruptionSource.None
                && transition.orderedInterruption
                && string.IsNullOrEmpty(transition.name)
                && transition.exitTime == expectedExitTime,
                label + " nula ou com destino-SM/isExit/"
                + "interrupção/nome/exitTime="
                + (transition != null
                    ? transition.exitTime.ToString() : "nula"),
                problems);
        }

        // Pilha exata do gate: UpperBody/Hip/Punch únicas, SM
        // da UpperBody presente e as três SMs distintas (SM
        // compartilhada faria uma camada animar a outra).
        private static void CheckLayerStackExact(
            AnimatorController controller, string where,
            List<string> problems)
        {
            int baseLayer = 0, upper = 0, hip = 0, punch = 0;
            foreach (AnimatorControllerLayer layer
                in controller.layers)
            {
                if (layer.name == "Base Layer") baseLayer++;
                else if (layer.name == "UpperBody") upper++;
                else if (layer.name == HipLayerName) hip++;
                else if (layer.name == PunchLayerName) punch++;
            }
            Check(baseLayer == 1 && upper == 1 && hip == 1
                    && punch == 1,
                "camadas Base/UpperBody/Hip/Punch " + where + ": "
                + baseLayer + "/" + upper + "/" + hip + "/" + punch
                + ", esperado 1/1/1/1", problems);
            if (controller.layers.Length < 4) return;
            Check(controller.layers[0].name == "Base Layer"
                    && controller.layers[0].stateMachine != null,
                "Base Layer fora do índice 0 ou com SM nula "
                + where, problems);
            Check(controller.layers[1].name == "UpperBody"
                    && controller.layers[2].name == HipLayerName
                    && controller.layers[3].name == PunchLayerName,
                "camadas 1/2/3 != UpperBody/Hip/Punch " + where,
                problems);
            // Base/UpperBody não-sincronizadas e com default
            // dentro da própria SM (preflight aborta; aqui é a
            // prova em memória/disco — sincronizada, a SM dela
            // é ignorada no runtime mesmo não-nula).
            foreach (int i in new[] { 0, 1 })
            {
                AnimatorControllerLayer layer =
                    controller.layers[i];
                if (layer.name != "Base Layer"
                    && layer.name != "UpperBody")
                    continue;
                Check(layer.syncedLayerIndex == -1,
                    layer.name + " sincronizada ("
                    + layer.syncedLayerIndex + ") " + where,
                    problems);
                Check(LayerSmDefaultOk(layer),
                    layer.name + " sem defaultState dentro da "
                    + "própria SM " + where, problems);
            }
            AnimatorStateMachine baseSm =
                controller.layers[0].stateMachine;
            AnimatorStateMachine upperSm =
                controller.layers[1].stateMachine;
            AnimatorStateMachine hipSm =
                controller.layers[2].stateMachine;
            AnimatorStateMachine punchSm =
                controller.layers[3].stateMachine;
            Check(upperSm != null,
                "UpperBody com stateMachine nula " + where,
                problems);
            Check(hipSm == null || punchSm == null
                    || hipSm != punchSm,
                "Hip e Punch compartilham a SM " + where,
                problems);
            Check(upperSm == null || hipSm == null
                    || hipSm != upperSm,
                "Hip compartilha a SM da UpperBody " + where,
                problems);
            Check(upperSm == null || punchSm == null
                    || punchSm != upperSm,
                "Punch compartilha a SM da UpperBody " + where,
                problems);
            Check(baseSm == null
                    || (hipSm != baseSm && punchSm != baseSm
                        && upperSm != baseSm),
                "SM da Base compartilhada com outra camada "
                + where, problems);
        }

        private static void CheckState(AnimatorStateMachine sm,
            string name, AnimatorState expected, Motion motion,
            List<string> problems, float expectedSpeed = 1f)
        {
            if (expected == null)
            {
                Check(FindState(sm, name) == null,
                    name + " deveria estar ausente (sem clipe)",
                    problems);
                return;
            }
            Check(FindState(sm, name) == expected,
                name + " ausente/duplicado em " + sm.name, problems);
            Check(expected.motion == motion,
                name + " com motion errada", problems);
            CheckStateNormalized(expected, name, expectedSpeed,
                problems);
            CheckRegistered(expected, name, problems);
        }

        private static void CheckCarryTree(BlendTree tree,
            AnimationClip aimingIdle, AnimationClip strafe,
            AnimationClip rifleRun, List<string> problems)
        {
            if (!Check(tree != null, "HipCarry sem BlendTree",
                    problems))
                return;
            CheckRegistered(tree, "HipCarryBlend", problems);
            Check(tree.name == "HipCarryBlend",
                "BlendTree do HipCarry com nome " + tree.name,
                problems);
            Check(tree.blendType == BlendTreeType.Simple1D,
                "HipCarryBlend não é Simple1D", problems);
            Check(tree.blendParameter == "Speed",
                "HipCarryBlend blendParameter != Speed", problems);
            Check(tree.blendParameterY == "Blend",
                "HipCarryBlend blendParameterY != Blend", problems);
            Check(!tree.useAutomaticThresholds,
                "HipCarryBlend com thresholds automáticos",
                problems);
            var expected =
                new List<(AnimationClip clip, float threshold)>
                {
                    (aimingIdle, 0f),
                };
            if (UseStrafeInBlend && strafe != null)
                expected.Add((strafe, 3f));
            if (rifleRun != null)
                expected.Add((rifleRun, RifleRunThreshold));
            ChildMotion[] children = tree.children;
            if (!Check(children.Length == expected.Count,
                    "HipCarryBlend com " + children.Length
                    + " filhos, esperado " + expected.Count,
                    problems))
                return;
            for (int i = 0; i < expected.Count; i++)
            {
                Check(children[i].motion == expected[i].clip,
                    "HipCarryBlend filho " + i + " motion errada ("
                    + Name(children[i].motion as AnimationClip)
                    + ")", problems);
                Check(children[i].threshold == expected[i].threshold,
                    "HipCarryBlend filho " + i + " threshold "
                    + children[i].threshold + ", esperado "
                    + expected[i].threshold, problems);
                Check(children[i].timeScale == 1f,
                    "HipCarryBlend filho " + i + " timeScale "
                    + children[i].timeScale, problems);
                Check(children[i].cycleOffset == 0f
                    && !children[i].mirror
                    && children[i].position == Vector2.zero
                    && children[i].directBlendParameter
                        == "Blend",
                    "HipCarryBlend filho " + i
                    + " cycleOffset/mirror/position/"
                    + "directBlendParameter não canônico",
                    problems);
            }
            // m_Min/MaxThreshold sincronizados com os filhos
            // (ConfigureCarryTree grava via SerializedObject;
            // conferir aqui pega serialização que reverta).
            var serialized = new SerializedObject(tree);
            SerializedProperty min =
                serialized.FindProperty("m_MinThreshold");
            SerializedProperty max =
                serialized.FindProperty("m_MaxThreshold");
            if (min != null)
                Check(min.floatValue == 0f,
                    "HipCarryBlend m_MinThreshold "
                    + min.floatValue, problems);
            if (max != null)
                Check(max.floatValue
                        == expected[expected.Count - 1].threshold,
                    "HipCarryBlend m_MaxThreshold "
                    + max.floatValue + ", esperado "
                    + expected[expected.Count - 1].threshold,
                    problems);
            SerializedProperty normalized =
                serialized.FindProperty("m_NormalizedBlendValues");
            if (normalized != null)
                Check(!normalized.boolValue,
                    "HipCarryBlend m_NormalizedBlendValues ligado",
                    problems);
        }

        // Confere o grafo inteiro em memória antes de salvar:
        // ordem/propriedades das camadas, SM/estado/tree/
        // transição registrados neste controller, defaults,
        // motions, BlendTree 0/3/6,8 e AnyState na ordem de
        // prioridade com as condições exatas das specs.
        private static bool ValidateBuilt(
            AnimatorController controller, AvatarMask mask,
            AnimatorStateMachine hipSm, AnimatorStateMachine punchSm,
            List<AnyStateSpec> hipSpecs, AnimatorState empty,
            AnimatorState reloadState, AnimatorState fire,
            AnimatorState crouchState, AnimatorState pistolState,
            AnimatorState carry, AnimatorState punchEmpty,
            AnimatorState punchState, AnimationClip aimingIdle,
            AnimationClip strafe, AnimationClip rifleRun,
            AnimationClip reload, AnimationClip firing,
            AnimationClip crouch, AnimationClip pistolIdle,
            AnimationClip punch)
        {
            var problems = new List<string>();
            CheckManagedParameters(controller, "em memória",
                problems);
            AnimatorControllerLayer[] layers = controller.layers;
            Check(layers.Length >= 4
                && layers[1].name == "UpperBody"
                && layers[2].name == HipLayerName
                && layers[3].name == PunchLayerName,
                "camadas fora da ordem UpperBody=1/Hip=2/Punch=3",
                problems);
            CheckLayerStackExact(controller, "em memória",
                problems);
            for (int i = 0; i < layers.Length; i++)
            {
                AnimatorControllerLayer layer = layers[i];
                if (layer.name != HipLayerName
                    && layer.name != PunchLayerName)
                    continue;
                Check(layer.stateMachine != null,
                    layer.name + " com stateMachine nula", problems);
                CheckRegistered(layer.stateMachine,
                    layer.name + ".stateMachine", problems);
                Check(layer.avatarMask == mask,
                    layer.name + " com máscara errada", problems);
                Check(layer.blendingMode
                    == AnimatorLayerBlendingMode.Override,
                    layer.name + " não é Override", problems);
                Check(layer.defaultWeight == 0f,
                    layer.name + " defaultWeight != 0", problems);
                Check(!layer.iKPass && layer.syncedLayerIndex == -1
                    && !layer.syncedLayerAffectsTiming,
                    layer.name + " com IK/synced ligado", problems);
                Check(LayerArrayCount(controller, i,
                        "m_Behaviours") == 0
                    && LayerArrayCount(controller, i,
                        "m_Motions") == 0,
                    layer.name + " com behaviour/motions de camada",
                    problems);
            }
            Check(layers.Length >= 4
                    && layers[2].stateMachine == hipSm
                    && layers[3].stateMachine == punchSm,
                "SM conferida != SM das camadas 2/3", problems);
            Check(hipSm.name == HipLayerName
                && punchSm.name == PunchLayerName,
                "nome da SM gerenciada != nome da camada",
                problems);
            Check(hipSm.defaultState == empty,
                "default do Hip != HipEmpty", problems);
            Check(punchSm.defaultState == punchEmpty,
                "default do Punch != PunchEmpty", problems);
            Check(hipSm.entryTransitions.Length == 0
                && punchSm.entryTransitions.Length == 0,
                "entry transition sobrando em camada gerenciada",
                problems);
            // Contagem exata: estado extra (podado deveria ter
            // saído) ou sub-SM = grafo não determinístico.
            int expectedHipStates = 3
                + (reloadState != null ? 1 : 0)
                + (crouchState != null ? 1 : 0)
                + (pistolState != null ? 1 : 0);
            Check(hipSm.states.Length == expectedHipStates,
                "Hip com " + hipSm.states.Length + " estados, "
                + "esperado " + expectedHipStates, problems);
            Check(punchSm.states.Length
                    == (punchState != null ? 2 : 1),
                "Punch com " + punchSm.states.Length
                + " estados, esperado "
                + (punchState != null ? 2 : 1), problems);
            Check(hipSm.stateMachines.Length == 0
                && punchSm.stateMachines.Length == 0,
                "sub-state-machine sobrando em camada gerenciada",
                problems);
            Check(hipSm.behaviours.Length == 0
                && punchSm.behaviours.Length == 0,
                "behaviour sobrando em SM gerenciada", problems);
            Check(StateMachineTransitionRefCount(hipSm) == 0
                && StateMachineTransitionRefCount(punchSm) == 0,
                "m_StateMachineTransitions com resíduo órfão "
                + "em SM gerenciada (gate YAML reprova)",
                problems);
            CheckState(hipSm, "HipEmpty", empty, null, problems);
            CheckState(hipSm, "HipReload", reloadState, reload,
                problems);
            CheckState(hipSm, "HipFire", fire, firing, problems);
            CheckState(hipSm, "HipCrouch", crouchState, crouch,
                problems);
            CheckState(hipSm, "HipPistolCarry", pistolState,
                pistolIdle, problems);
            Check(FindState(hipSm, "HipCarry") == carry,
                "HipCarry ausente/duplicado", problems);
            CheckStateNormalized(carry, "HipCarry", 1f,
                problems);
            CheckRegistered(carry, "HipCarry", problems);
            CheckCarryTree(carry.motion as BlendTree, aimingIdle,
                strafe, rifleRun, problems);
            CheckState(punchSm, "PunchEmpty", punchEmpty, null,
                problems);
            CheckState(punchSm, "Punch", punchState, punch,
                problems, PunchSpeed);

            AnimatorStateTransition[] anyState =
                hipSm.anyStateTransitions;
            if (Check(anyState.Length == hipSpecs.Count,
                    "Hip com " + anyState.Length
                    + " AnyState, esperado " + hipSpecs.Count,
                    problems))
            {
                for (int i = 0; i < hipSpecs.Count; i++)
                {
                    AnimatorStateTransition t = anyState[i];
                    AnyStateSpec spec = hipSpecs[i];
                    string label = "AnyState[" + i + "]->"
                        + spec.DestinationName;
                    if (t == null)
                    {
                        problems.Add(label + " nula em memória");
                        continue;
                    }
                    Check(t.destinationState == spec.Destination,
                        label + " destino errado ("
                        + (t.destinationState != null
                            ? t.destinationState.name : "nulo") + ")",
                        problems);
                    Check(!t.hasExitTime && t.hasFixedDuration
                        && t.duration == spec.Duration
                        && !t.canTransitionToSelf
                        && !t.mute && !t.solo && t.offset == 0f,
                        label + " timing errado", problems);
                    CheckRegistered(t, label, problems);
                    CheckTransitionNormalized(t, label, problems);
                    AnimatorCondition[] conditions = t.conditions;
                    if (!Check(conditions.Length
                            == spec.Conditions.Count,
                            label + " com " + conditions.Length
                            + " condições, esperado "
                            + spec.Conditions.Count, problems))
                        continue;
                    for (int c = 0; c < conditions.Length; c++)
                    {
                        var (parameter, value) = spec.Conditions[c];
                        Check(conditions[c].parameter == parameter
                            && conditions[c].threshold == 0f
                            && conditions[c].mode == (value
                                ? AnimatorConditionMode.If
                                : AnimatorConditionMode.IfNot),
                            label + " condição " + c + " errada ("
                            + conditions[c].parameter + "/"
                            + conditions[c].mode + ")", problems);
                    }
                }
            }
            // Nenhuma transição de saída nos estados do Hip nem
            // no PunchEmpty: só AnyState (e a saída do Punch).
            foreach (AnimatorState state in new[]
                     { empty, reloadState, fire, crouchState,
                       pistolState, carry, punchEmpty })
                if (state != null)
                    Check(state.transitions.Length == 0,
                        state.name + " com transição de saída "
                        + "sobrando", problems);

            AnimatorStateTransition[] punchAny =
                punchSm.anyStateTransitions;
            if (punchState == null)
            {
                Check(punchAny.Length == 0,
                    "Punch sem clipe mas com AnyState ativo",
                    problems);
            }
            else if (Check(punchAny.Length == 1,
                         "Punch com " + punchAny.Length
                         + " AnyState, esperado 1", problems))
            {
                AnimatorStateTransition enter = punchAny[0];
                Check(enter != null
                    && enter.destinationState == punchState
                    && !enter.hasExitTime && enter.hasFixedDuration
                    && enter.duration == 0.08f
                    && !enter.canTransitionToSelf
                    && !enter.mute && !enter.solo && enter.offset == 0f,
                    "AnyState do Punch errado", problems);
                CheckRegistered(enter, "AnyState do Punch",
                    problems);
                Check(enter != null
                    && enter.conditions.Length == 1
                    && enter.conditions[0].parameter == "Punch"
                    && enter.conditions[0].threshold == 0f
                    && enter.conditions[0].mode
                        == AnimatorConditionMode.If,
                    "AnyState do Punch sem condição If Punch",
                    problems);
                CheckTransitionNormalized(enter,
                    "AnyState do Punch", problems);
                Check(punchState.speed == PunchSpeed,
                    "Punch speed != " + PunchSpeed, problems);
                if (Check(punchState.transitions.Length == 1,
                        "Punch com " + punchState.transitions.Length
                        + " saídas, esperado 1", problems))
                {
                    AnimatorStateTransition exit =
                        punchState.transitions[0];
                    Check(exit != null
                        && exit.destinationState == punchEmpty
                        && exit.hasExitTime && exit.hasFixedDuration
                        && exit.exitTime == PunchExitTime
                        && exit.duration == 0.15f
                        && !exit.canTransitionToSelf
                        && exit.conditions.Length == 0
                        && !exit.mute && !exit.solo && exit.offset == 0f,
                        "saída do Punch errada", problems);
                    CheckRegistered(exit, "saída do Punch",
                        problems);
                    CheckTransitionNormalized(exit,
                        "saída do Punch", problems, PunchExitTime);
                }
            }

            CheckNoOrphanManaged(controller, "em memória",
                problems);
            foreach (string problem in problems)
                Debug.LogError("[MixamoHip] validação: " + problem);
            return problems.Count == 0;
        }

        // Estado relido do disco: presente uma única vez, com a
        // motion esperada e registrado neste controller; clipe
        // nulo = estado tem que estar ausente.
        private static AnimatorState CheckSavedState(
            AnimatorStateMachine sm, string name,
            AnimationClip clip, List<string> problems,
            float expectedSpeed = 1f)
        {
            AnimatorState state = FindState(sm, name);
            if (clip == null)
            {
                Check(state == null,
                    name + " presente no disco sem clipe", problems);
                return null;
            }
            if (!Check(state != null,
                    name + " ausente/duplicado no disco", problems))
                return null;
            Check(state.motion == clip,
                name + " com motion errada no disco ("
                + Name(state.motion as AnimationClip) + ", esperado "
                + clip.name + ")", problems);
            CheckStateNormalized(state, name + " (disco)",
                expectedSpeed, problems);
            CheckRegistered(state, name + " (disco)", problems);
            return state;
        }

        // Pós-save: reimporta o controller e relê do disco.
        // É a prova de que o YAML serializou SM/estados/tree/
        // transições (o bug original passava em memória e
        // gravava m_StateMachine {fileID: 0}). Confere o grafo
        // inteiro — camadas, parâmetros, TODOS os estados
        // (fire/carry/reload/crouch/pistol/punch) com motion,
        // AnyState na ordem com destino/condições e a saída do
        // Punch — não só um subconjunto: serialização parcial
        // (ex.: HipReload caindo do YAML) tem que falhar aqui,
        // antes de registrar os prefabs.
        private static bool VerifySaved(AvatarMask mask,
            List<AnyStateSpec> hipSpecs, AnimationClip aimingIdle,
            AnimationClip strafe, AnimationClip rifleRun,
            AnimationClip reload, AnimationClip firing,
            AnimationClip crouch, AnimationClip pistolIdle,
            AnimationClip punch)
        {
            AssetDatabase.ImportAsset(ControllerPath,
                ImportAssetOptions.ForceUpdate);
            var saved = AssetDatabase.LoadAssetAtPath<
                AnimatorController>(ControllerPath);
            var problems = new List<string>();
            if (!Check(saved != null,
                    "controller não recarregou após save", problems))
            {
                foreach (string p in problems)
                    Debug.LogError("[MixamoHip] pós-save: " + p);
                return false;
            }
            CheckManagedParameters(saved, "no disco", problems);
            AnimatorControllerLayer[] layers = saved.layers;
            Check(layers.Length >= 4
                && layers[1].name == "UpperBody"
                && layers[2].name == HipLayerName
                && layers[3].name == PunchLayerName,
                "camadas 1/2/3 erradas no disco", problems);
            CheckLayerStackExact(saved, "no disco", problems);
            if (layers.Length >= 4)
            {
                foreach (int i in new[] { 2, 3 })
                {
                    AnimatorControllerLayer layer = layers[i];
                    Check(layer.stateMachine != null,
                        layer.name
                        + " m_StateMachine nula no disco", problems);
                    CheckRegistered(layer.stateMachine,
                        layer.name + ".stateMachine (disco)",
                        problems);
                    Check(layer.avatarMask == mask
                        && layer.blendingMode
                            == AnimatorLayerBlendingMode.Override
                        && layer.defaultWeight == 0f
                        && !layer.iKPass
                        && layer.syncedLayerIndex == -1
                        && !layer.syncedLayerAffectsTiming
                        && LayerArrayCount(saved, i,
                            "m_Behaviours") == 0
                        && LayerArrayCount(saved, i,
                            "m_Motions") == 0,
                        layer.name
                        + " com propriedades erradas no disco",
                        problems);
                }
                AnimatorStateMachine hipSm = layers[2].stateMachine;
                AnimatorStateMachine punchSm =
                    layers[3].stateMachine;
                if (hipSm != null)
                {
                    Check(hipSm.name == HipLayerName,
                        "nome da SM do Hip errado no disco: "
                        + hipSm.name, problems);
                    Check(hipSm.defaultState != null
                        && hipSm.defaultState
                            == FindState(hipSm, "HipEmpty"),
                        "default do Hip errado no disco", problems);
                    Check(hipSm.entryTransitions.Length == 0
                        && hipSm.stateMachines.Length == 0
                        && hipSm.behaviours.Length == 0
                        && StateMachineTransitionRefCount(hipSm)
                            == 0,
                        "entry/sub-SM/behaviour/"
                        + "m_StateMachineTransitions sobrando no "
                        + "Hip do disco", problems);
                    int expectedStates = 3
                        + (reload != null ? 1 : 0)
                        + (crouch != null ? 1 : 0)
                        + (pistolIdle != null ? 1 : 0);
                    Check(hipSm.states.Length == expectedStates,
                        "Hip no disco com " + hipSm.states.Length
                        + " estados, esperado " + expectedStates,
                        problems);
                    // HipEmpty sem motion: presença conferida
                    // à parte (CheckSavedState com clipe nulo
                    // exige ausência).
                    AnimatorState empty =
                        FindState(hipSm, "HipEmpty");
                    Check(empty != null && empty.motion == null,
                        "HipEmpty ausente/com motion no disco",
                        problems);
                    CheckStateNormalized(empty, "HipEmpty (disco)",
                        1f, problems);
                    if (empty != null)
                        CheckRegistered(empty, "HipEmpty (disco)",
                            problems);
                    CheckSavedState(hipSm, "HipReload", reload,
                        problems);
                    CheckSavedState(hipSm, "HipFire", firing,
                        problems);
                    CheckSavedState(hipSm, "HipCrouch", crouch,
                        problems);
                    CheckSavedState(hipSm, "HipPistolCarry",
                        pistolIdle, problems);
                    AnimatorState carry =
                        FindState(hipSm, "HipCarry");
                    Check(carry != null,
                        "HipCarry ausente/duplicado no disco",
                        problems);
                    if (carry != null)
                    {
                        CheckStateNormalized(carry,
                            "HipCarry (disco)", 1f, problems);
                        CheckRegistered(carry, "HipCarry (disco)",
                            problems);
                        CheckCarryTree(carry.motion as BlendTree,
                            aimingIdle, strafe, rifleRun, problems);
                    }
                    foreach (ChildAnimatorState child in hipSm.states)
                        Check(child.state != null
                            && child.state.transitions.Length == 0,
                            (child.state != null
                                ? child.state.name : "<nulo>")
                            + " com saída sobrando no disco",
                            problems);
                    AnimatorStateTransition[] anyState =
                        hipSm.anyStateTransitions;
                    if (Check(anyState.Length == hipSpecs.Count,
                            "AnyState do Hip no disco: "
                            + anyState.Length + ", esperado "
                            + hipSpecs.Count, problems))
                    {
                        for (int i = 0; i < hipSpecs.Count; i++)
                        {
                            AnimatorStateTransition t = anyState[i];
                            AnyStateSpec spec = hipSpecs[i];
                            string label = "AnyState[" + i + "]->"
                                + spec.DestinationName + " (disco)";
                            if (t == null)
                            {
                                problems.Add(label
                                    + " nula no disco");
                                continue;
                            }
                            Check(t.destinationState != null
                                && t.destinationState == FindState(
                                    hipSm, spec.DestinationName),
                                label + " destino errado", problems);
                            Check(!t.hasExitTime
                                && t.hasFixedDuration
                                && t.duration == spec.Duration
                                && !t.canTransitionToSelf
                                && !t.mute && !t.solo && t.offset == 0f,
                                label + " timing errado", problems);
                            CheckRegistered(t, label, problems);
                    CheckTransitionNormalized(t, label, problems);
                            AnimatorCondition[] conditions =
                                t.conditions;
                            if (!Check(conditions.Length
                                    == spec.Conditions.Count,
                                    label + " com "
                                    + conditions.Length
                                    + " condições, esperado "
                                    + spec.Conditions.Count,
                                    problems))
                                continue;
                            for (int c = 0; c < conditions.Length;
                                 c++)
                            {
                                var (parameter, value) =
                                    spec.Conditions[c];
                                Check(conditions[c].parameter
                                        == parameter
                                    && conditions[c].threshold == 0f
                                    && conditions[c].mode == (value
                                        ? AnimatorConditionMode.If
                                        : AnimatorConditionMode.IfNot),
                                    label + " condição " + c
                                    + " errada", problems);
                            }
                        }
                    }
                }
                if (punchSm != null)
                {
                    Check(punchSm.name == PunchLayerName,
                        "nome da SM do Punch errado no disco: "
                        + punchSm.name, problems);
                    Check(punchSm.defaultState != null
                        && punchSm.defaultState
                            == FindState(punchSm, "PunchEmpty"),
                        "default do Punch errado no disco",
                        problems);
                    Check(punchSm.entryTransitions.Length == 0
                        && punchSm.stateMachines.Length == 0
                        && punchSm.behaviours.Length == 0
                        && StateMachineTransitionRefCount(punchSm)
                            == 0,
                        "entry/sub-SM/behaviour/"
                        + "m_StateMachineTransitions sobrando no "
                        + "Punch do disco", problems);
                    Check(punchSm.states.Length
                            == (punch != null ? 2 : 1),
                        "Punch no disco com "
                        + punchSm.states.Length
                        + " estados, esperado "
                        + (punch != null ? 2 : 1), problems);
                    AnimatorState punchEmpty =
                        FindState(punchSm, "PunchEmpty");
                    Check(punchEmpty != null
                        && punchEmpty.motion == null
                        && punchEmpty.transitions.Length == 0,
                        "PunchEmpty errado no disco", problems);
                    CheckStateNormalized(punchEmpty,
                        "PunchEmpty (disco)", 1f, problems);
                    if (punchEmpty != null)
                        CheckRegistered(punchEmpty,
                            "PunchEmpty (disco)", problems);
                    AnimatorState punchState = CheckSavedState(
                        punchSm, "Punch", punch, problems,
                        PunchSpeed);
                    AnimatorStateTransition[] punchAny =
                        punchSm.anyStateTransitions;
                    if (punch == null)
                    {
                        Check(punchAny.Length == 0,
                            "Punch sem clipe mas com AnyState "
                            + "no disco", problems);
                    }
                    else if (Check(punchAny.Length == 1,
                                 "Punch com " + punchAny.Length
                                 + " AnyState no disco, esperado 1",
                                 problems))
                    {
                        AnimatorStateTransition enter = punchAny[0];
                        Check(enter != null
                            && enter.destinationState != null
                            && enter.destinationState == punchState
                            && !enter.hasExitTime
                            && enter.hasFixedDuration
                            && enter.duration == 0.08f
                            && !enter.canTransitionToSelf
                            && !enter.mute && !enter.solo && enter.offset == 0f
                            && enter.conditions.Length == 1
                            && enter.conditions[0].parameter
                                == "Punch"
                            && enter.conditions[0].threshold == 0f
                            && enter.conditions[0].mode
                                == AnimatorConditionMode.If,
                            "AnyState do Punch errado no disco",
                            problems);
                        CheckRegistered(enter,
                            "AnyState do Punch (disco)", problems);
                        CheckTransitionNormalized(enter,
                            "AnyState do Punch (disco)", problems);
                        if (punchState != null)
                        {
                            Check(punchState.speed == PunchSpeed,
                                "Punch speed errada no disco",
                                problems);
                            if (Check(
                                    punchState.transitions.Length
                                        == 1,
                                    "Punch com "
                                    + punchState.transitions.Length
                                    + " saídas no disco, esperado 1",
                                    problems))
                            {
                                AnimatorStateTransition exit =
                                    punchState.transitions[0];
                                Check(exit != null
                                    && exit.destinationState != null
                                    && exit.destinationState
                                        == punchEmpty
                                    && exit.hasExitTime
                                    && exit.hasFixedDuration
                                    && exit.exitTime
                                        == PunchExitTime
                                    && exit.duration == 0.15f
                                    && !exit.canTransitionToSelf
                                    && exit.conditions.Length == 0
                                    && !exit.mute && !exit.solo && exit.offset == 0f,
                                    "saída do Punch errada "
                                    + "no disco", problems);
                                CheckRegistered(exit,
                                    "saída do Punch (disco)",
                                    problems);
                                CheckTransitionNormalized(exit,
                                    "saída do Punch (disco)",
                                    problems, PunchExitTime);
                            }
                        }
                    }
                }
            }
            CheckNoOrphanManaged(saved, "no disco", problems);
            foreach (string problem in problems)
                Debug.LogError("[MixamoHip] pós-save: " + problem);
            if (problems.Count == 0)
                Debug.Log("[MixamoHip] pós-save OK: SM/estados/"
                    + "AnyState/HipCarryBlend relidos do disco.");
            return problems.Count == 0;
        }

        // Clipe cujo nome contém um dos trechos, só dentro da
        // pasta Mixamo — nunca pega clipe do template por
        // acidente. A ORDEM dos trechos é prioridade (exato
        // antes do genérico: um take novo não rouba o estado);
        // dentro do mesmo trecho, ordenado por caminho
        // (determinístico) e sem duplicar o mesmo clipe.
        private static AnimationClip FindClip(params string[] fragments)
        {
            // Pasta ausente/renomeada: clipe ausente tratado
            // (preflight aborta sem mutar), não exceção do
            // FindAssets com pasta inválida.
            if (!AssetDatabase.IsValidFolder(MixamoFolder))
                return null;
            var clips = new List<AnimationClip>();
            var seen = new HashSet<int>();
            foreach (string guid in AssetDatabase.FindAssets(
                "t:AnimationClip", new[] { MixamoFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (Object asset
                    in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    var clip = asset as AnimationClip;
                    if (clip == null) continue;
                    if (seen.Add(clip.GetInstanceID()))
                        clips.Add(clip);
                }
            }
            // Caminho e, no empate (vários takes no mesmo FBX),
            // nome do clipe: ordem totalmente determinística.
            clips.Sort((a, b) =>
            {
                int byPath = string.CompareOrdinal(
                    AssetDatabase.GetAssetPath(a),
                    AssetDatabase.GetAssetPath(b));
                return byPath != 0 ? byPath
                    : string.CompareOrdinal(a.name, b.name);
            });
            foreach (string fragment in fragments)
                foreach (AnimationClip clip in clips)
                    if (clip.name.Contains(fragment))
                        return clip;
            return null;
        }
    }
}
