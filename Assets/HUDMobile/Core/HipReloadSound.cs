using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// FRENTE RELOAD HIP (som) + correção de conflito com a frente
    /// <see cref="HudHipCarryPose"/>.
    ///
    /// O som de recarga do template não sai do código da arma — sai do
    /// animation event <c>ShooterAnimator.OnWeaponReload</c>, embutido no
    /// clip "Reload" em tempo NORMALIZADO 0,63046354 (fração do clip,
    /// não segundos: no Armature_Shoot_Reload.fbx.meta o OnReloadEnd
    /// está em 1,0); como o HandleReloadStarted do template escala o
    /// clip com ReloadSpeed = clipLength/reloadTime, o evento dispara
    /// a ~63,046% do reloadTime depois que o estado Reload é alcançado.
    /// A única transição (AnyState, camada UpperBody) para o estado
    /// Reload exige IsAiming=true + IsReloading=true +
    /// !IsSwitchingWeapon + !IsColliding, e tem CanTransitionToSelf=0.
    ///
    /// HISTÓRICO DO CONFLITO: sem mirar, o IsAiming do Animator era false
    /// e o estado nunca era alcançado (recarga hip muda) — este
    /// componente tocava o som por código no raise do OnReloadStarted.
    /// A HudHipCarryPose passou a forçar IsAiming=true no Animator local
    /// sempre que armado/vivo/slot de arma/UI fechada (peso UpperBody
    /// 0,65 hip / 1,0 ADS/recarga), então o estado Reload AGORA toca
    /// também no hip e o animation event dispara: tocar no raise
    /// duplicava o som no caminho principal. Acoplamento real, portanto:
    /// este componente só é a fonte do som quando o estado Reload NÃO é
    /// alcançado (ou é alcançado tarde demais para o evento disparar).
    ///
    /// CORREÇÃO (decisão adiada, sem tocar no raise): a cada
    /// OnReloadStarted vigiamos o Animator até o instante em que o
    /// animation event dispararia (~63,046% do reloadTime, parâmetro
    /// que o handler recebe):
    /// - estado Reload alcançado e normalizedTime cruza a fração do
    ///   evento: o evento do template é a única fonte; não tocamos
    ///   (log de supressão). Cobre hip com pose ativa, ADS, soltar a
    ///   mira no início (a pose mantém IsAiming forçado), auto-reload
    ///   e reload enfileirado após troca — todos passam pelo mesmo
    ///   OnReloadStarted e entram no estado em 1-2 frames.
    /// - até a fração do evento o estado não foi alcançado (gate da
    ///   pose fechado: mochila/personalização aberta, item selecionado,
    ///   desarmado; ou transição bloqueada por
    ///   IsColliding/IsSwitchingWeapon — alcançável via
    ///   WeaponHudUpdater.RequestReload chamando TryReload direto,
    ///   furando a fila de troca) ou foi alcançado e saiu antes do
    ///   evento (abrir mochila/desarmar no meio fecha a pose): tocamos
    ///   por código o mesmo SoundDef que o evento tocaria, com o índice
    ///   da arma CAPTURADO no raise (troca de arma durante a recarga
    ///   não muda o som do fallback; o evento do template, esse sim, lê
    ///   o índice na hora e pode tocar a arma nova — defeito do
    ///   template, fora do nosso escopo).
    /// - entrada tardia (bloqueio cai entre ~37% e ~63%): o estado está
    ///   ativo na fração do evento mas o evento só dispararia depois do
    ///   fim da recarga; seguimos vigiando enquanto o estado ainda
    ///   puder disparar o evento (normalizedTime abaixo da fração,
    ///   inclusive no blend de saída) e só tocamos quando ele sair sem
    ///   cruzar — nunca num prazo fixo com o clip ainda a caminho do
    ///   evento, que duplicaria se o estado persistisse (ex.: segunda
    ///   recarga mantém IsReloading). Teto da vigia em dois estágios
    ///   (segundos escalados): início + 2×reloadTime + 0,35 s e teto
    ///   final início + 3×reloadTime + 0,7 s. Passar do primeiro teto
    ///   com o clip ainda abaixo da fração do evento NÃO toca o
    ///   fallback — nem com IsReloading=false, pois o blend de saída
    ///   ainda pode cruzar a fração e disparar o evento por cima do
    ///   som por código; estendemos até o estado sair/cruzar. Só no
    ///   teto final, com o clip ainda abaixo da fração (animator
    ///   congelado/lento demais), suprimimos com LogWarning em vez de
    ///   duplicar: recarga muda logada é preferível a som dobrado.
    ///
    /// ESTADO HipReload (camada UpperBodyHip, clipe Mixamo
    /// Reload_10): no modo hip Mixamo a pose NÃO força IsAiming,
    /// então quem anima a recarga sem mirar é o HipReload, não o
    /// Reload do template — a vigia amostra os DOIS estados, em
    /// qualquer camada, com a mesma fração ~0,63. Diferença
    /// decisiva: o clipe do HipReload NÃO tem animation event
    /// (events: [] no X_Bot_Reload_10_wdqz.fbx.meta) e o estado
    /// não é escalado pelo ReloadSpeed (speed 1 no setup), logo
    /// tratar HipReload como o Reload — suprimir ao cruzar a
    /// fração e/ou estender a vigia enquanto ele estiver abaixo
    /// dela — SILENCIARIA a recarga hip: sem evento para tocar e,
    /// com o clipe mais longo que o reloadTime (1-2 s), o estado
    /// sai (HipReloading=false) antes de o normalizedTime chegar
    /// a 0,63. Regras adotadas, sem duplicar nem silenciar:
    /// - HipReload presente abaixo da fração NÃO bloqueia nem
    ///   estende a decisão: na fração do reloadTime o fallback
    ///   toca por código, como antes (é o som da recarga hip).
    /// - HipReload fresco cruzando a fração com o evento do
    ///   template comprovadamente perdido: o fallback toca nesse
    ///   cruzamento, sincronizado ao gesto, em vez de esperar o
    ///   prazo. "Reload ausente agora" NÃO basta: ele ainda pode
    ///   entrar depois (fechar a mochila, fim da troca/colisão) e
    ///   cruzar o evento antes do fim da recarga — tocar no
    ///   cruzamento hip duplicaria. O evento só está perdido
    ///   quando uma entrada tardia já não alcançaria a fração
    ///   antes da interrupção do clip (fim da recarga + blend de
    ///   saída de 0,25 s, durante o qual o evento ainda dispara:
    ///   o handler do template ignora o peso do blend), ou quando
    ///   IsReloading já caiu (sem ele a transição de entrada não
    ///   casa; só uma recarga nova o religaria, e ela substitui
    ///   esta vigia). Fora isso o cruzamento só é registrado e a
    ///   decisão no prazo (nunca antes desse mesmo limite de
    ///   entrada tardia) toca o fallback. Com o Reload presente
    ///   abaixo da fração, quem
    ///   manda é o evento do template (ADS + hip coexistem em
    ///   camadas distintas): o cruzamento hip só é registrado e,
    ///   se o Reload sair antes do evento, a decisão toca o
    ///   fallback — nunca os dois.
    /// - Se um OnWeaponReload for adicionado ao clipe do
    ///   HipReload no futuro, a vigia detecta o evento em runtime
    ///   (clipe com "Reload_10"/"HipReload" no nome, fração =
    ///   event.time/clip.length) e aí sim o cruzamento hip vira
    ///   fonte do template: suprime o fallback e a presença
    ///   abaixo da fração estende a vigia como a do Reload.
    ///   Instância hip velha (recarga anterior, sem restart:
    ///   CanTransitionToSelf=0 também no AnyState hip) segue a
    ///   mesma classificação stale do Reload: cruzamento dela só
    ///   suprime se houver evento no clipe e ele ainda não tinha
    ///   passado antes do raise; sem evento, não dispara o
    ///   fallback fora de hora — a decisão no prazo cobre.
    ///
    /// RELÓGIO: os prazos da decisão usam Time.time (escalado), o mesmo
    /// relógio do timer da arma (WeaponStateManager usa Time.deltaTime)
    /// e do Animator em modo Normal. Com Time.unscaledTime, um
    /// timeScale &lt; 1, um hitch ou a volta do background vencia o
    /// prazo antes de o Animator chegar ao evento e o fallback tocava
    /// por cima do som do template. O poll de resolução do jogador
    /// continua unscaled (não decide som; só não travar com pausa).
    /// Hitch que salta a decisão E o fim da recarga num frame só não
    /// vira "recarga cancelada": IsReloading já caiu pelo completed,
    /// mas a recarga rodou até o fim e o fallback toca (atrasado).
    /// IsReloading, aliás, não gateia o fallback na decisão: ele pode
    /// ter caído antes da fração por OnReloadEnd/completed de uma
    /// instância anterior, e não há caminho de cancelamento que o
    /// derrube sem concluir a recarga (troca de arma é bloqueada
    /// durante Reloading); morte/troca de jogador têm guardas
    /// próprias. Ele entra só no motivo logado.
    ///
    /// NORMALIZEDTIME VELHO: uma segunda recarga pode começar com o
    /// estado Reload da anterior ainda presente (blend de saída, ou
    /// ativo sem restart porque CanTransitionToSelf=0). Um
    /// normalizedTime incompatível com o tempo escalado decorrido
    /// desta recarga (maior que decorrido/reloadTime + margem) é da
    /// instância anterior: não conta como entrada desta recarga nem
    /// suprime o fallback se o evento dela já passou antes do raise
    /// (senão a segunda recarga ficava muda). Se a instância velha
    /// ainda não tinha cruzado a fração e cruza durante a janela, o
    /// evento do template dispara uma vez e suprimimos. Transição de
    /// saída (current=Reload, next≠Reload) também não é entrada; só
    /// transição de entrada (next=Reload) ou estado ativo compatível
    /// contam. Queda brusca do normalizedTime = restart, instância
    /// nova. A classificação é refeita enquanto a instância está
    /// abaixo da fração: o offset normalizedTime −
    /// decorrido/reloadTime (fração adimensional) é invariante numa
    /// instância que começou no raise, então um Entering amostrado
    /// com nt≈0 que no frame seguinte revela nt velho é
    /// reclassificado. A quantização de 1 frame somada à margem é
    /// limitada a 0,05 s antes de virar fração (÷reloadTime, em
    /// segundos): o decorrido já inclui o frame do hitch, e somar o
    /// deltaTime inteiro de um hitch contava o mesmo frame duas
    /// vezes, classificando instância velha como fresca e calando a
    /// segunda recarga. Cruzamento da fração entre duas amostras
    /// (hitch inclusive) é evento disparado na janela: suprime.
    /// Recarga nova aceita substitui a vigia anterior (geração):
    /// duas vigias vivas sobre o mesmo estado podiam tocar fallback
    /// + evento do template para recargas sobrepostas; a vigia
    /// substituída encerra logando e só a mais nova decide.
    ///
    /// Por que NÃO gatear por HudHipCarryPose.HipPoseActive: é um
    /// estático atualizado no Update da pose (ordem 10000), fica stale
    /// por até 1 frame nos dois sentidos — ex.: item selecionado +
    /// toque no card reseleciona o slot e chama TryReload na mesma
    /// chamada, com HipPoseActive ainda false, mas a pose liga no
    /// Update seguinte e o estado entra (duplicaria); e abrir a mochila
    /// no meio da recarga fecha a pose antes do evento (ficaria mudo).
    /// O estado real do Animator é a fonte confiável; HipPoseActive
    /// entra só no log de diagnóstico. O preço da decisão adiada: nos
    /// casos sem estado, o som por código sai a ~63% da recarga, não
    /// no início — é o instante em que o som do template sairia.
    ///
    /// Guardas de cache/reflexão: o handler re-resolve o jogador local
    /// antes de agir e exige jogador fresco (== HudLocalPlayer.Object),
    /// ShooterAnimator/WeaponController IsSpawned+IsOwner e jogador vivo
    /// (mesma semântica de morte da pose), para a janela de poll de
    /// 0,25 s não tocar som anexado ao transform de um jogador antigo.
    /// O cache só é dado como completo com ShooterAnimator,
    /// WeaponController, array de sons não-vazio e evento resolvidos
    /// (AimController é só conferência do índice, nunca fonte: o
    /// weaponTypeID da arma atual que recarrega manda — fuzil 0,
    /// pistola 1 — porque o índice do Aim depende do evento de
    /// troca ter sido ouvido e pode estar stale; sem índice
    /// autoritativo o fallback não toca som de outra arma);
    /// enquanto faltar peça, o poll tenta de novo (nulo transitório de
    /// spawn não vira cache definitivo) e, se a falta persistir por
    /// ≥2 s no mesmo jogador, gera LogWarning — um por detalhe
    /// distinto, e o conjunto de avisos é limpo quando a resolução
    /// completa, para uma falha futura voltar a avisar. Campo privado
    /// renomeado no template avisa na hora, pelo mesmo mecanismo.
    /// Nenhum caminho de supressão/falha é silencioso: cada guarda que
    /// impede o som loga o motivo (uma vez por recarga).
    ///
    /// Limites residuais: (1) a fração 0,63046354 acopla este
    /// componente ao clip/evento atuais — se o clip Reload ou a
    /// posição do evento mudarem, ajustar EventFraction; idem o
    /// nome Reload_10/HipReload na detecção de evento do clipe
    /// hip e o nome do estado HipReload, e o blend de saída de
    /// 0,25 s no limite de entrada tardia; (2) a classificação
    /// fresco/velho do HipReload assume speed 1 do estado (setup
    /// atual) e usa o comprimento do clipe detectado — escalar o
    /// estado no futuro exige rever a escala; (3) morte durante a janela
    /// suprime o fallback (sem som de recarga de morto), mesmo que o
    /// estado tenha sido alcançado antes; a vigia encerra na morte
    /// confirmada (vida ≤ 0 com máximo &gt; 0) em vez de esperar o
    /// prazo.
    /// </summary>
    public class HipReloadSound : MonoBehaviour
    {
        // Fração NORMALIZADA do clip Reload em que o animation event
        // OnWeaponReload dispara (tempo normalizado 0,63046354 no
        // Armature_Shoot_Reload.fbx.meta; não é segundos). Como o clip
        // inteiro é escalado para o reloadTime, é também a fração do
        // reloadTime. Ver cabeçalho: acoplamento assumido e logado.
        private const float EventFraction = 0.63046354f;

        // Blend de saída mais longo do estado Reload no controller
        // (AnyState com IsReloading=false: 0,25 s; a saída por
        // !IsAiming é 0). Durante o blend o clip continua e o
        // animation event ainda pode disparar, então uma entrada
        // tardia só está comprovadamente sem evento quando
        // entrada + EventFraction×reloadTime passa do fim da
        // recarga + este blend. Ver cabeçalho.
        private const float ReloadExitBlendSeconds = 0.25f;

        // Margem para reconhecer normalizedTime da recarga anterior
        // (fração do clip, adimensional — não segundos): numa entrada
        // desta recarga, nt ≤ decorrido/reloadTime (+1 frame de
        // quantização, somado à parte). Acima disso + esta margem, o
        // estado presente começou antes do raise.
        private const float StaleNormalizedMargin = 0.2f;

        // Teto da quantização de 1 frame, em SEGUNDOS escalados,
        // antes de converter para fração dividindo pelo reloadTime
        // (também em segundos). Sem teto, o deltaTime de um hitch
        // inflava a margem stale e o frame era contado duas vezes
        // (o decorrido já o inclui). Ver cabeçalho.
        private const float MaxFrameQuantizationSeconds = 0.05f;

        // Queda de normalizedTime (fração do clip, adimensional) que
        // caracteriza restart do estado entre duas amostras.
        private const float NormalizedRestartDrop = 0.1f;

        // Tempo de falta persistente (mesmo jogador, mesmo detalhe)
        // antes de avisar: cobre o spawn montando sem falso alarme.
        private const float IncompleteWarnAfterSeconds = 2f;

        // Campos privados do template, lidos por reflexão (mesmo
        // padrão das outras frentes; nada é escrito neles).
        private static readonly FieldInfo s_ReloadStartedField =
            typeof(ShooterAnimator).GetField("onReloadStartedEvent",
                BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo s_ReloadSoundsField =
            typeof(ShooterAnimator).GetField("soundDefWeaponReload",
                BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo s_AimControllerField =
            typeof(WeaponController).GetField("aimController",
                BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly int s_IsReloadingHash =
            Animator.StringToHash("IsReloading");
        private static readonly int s_ReloadStateHash =
            Animator.StringToHash("Reload");
        // Estado da recarga hip na camada UpperBodyHip (clipe
        // Mixamo Reload_10, sem animation event — ver cabeçalho).
        private static readonly int s_HipReloadStateHash =
            Animator.StringToHash("HipReload");

        // Um aviso por detalhe distinto; limpo quando a resolução
        // completa, para falha futura não ficar muda atrás de um
        // aviso antigo de outra causa.
        private static readonly HashSet<string> s_WarnedDetails =
            new HashSet<string>();

        private GameObject m_Player;
        private ShooterAnimator m_ShooterAnimator;
        private WeaponController m_WeaponController;
        private AimController m_AimController;
        private SoundDef[] m_ReloadSounds;
        // Asset do evento: persiste entre spawns, então a inscrição é
        // mantida e só refeita se o asset trocar (RegisterListener do
        // template já ignora inscrição duplicada).
        private FloatEvent m_ReloadStartedEvent;
        private float m_NextPoll;
        // Geração da recarga mais nova aceita; vigia de geração antiga
        // encerra sem tocar (recargas sobrepostas não duplicam).
        private int m_ReloadGeneration;
        // Geração com vigia viva (0 = nenhuma), para logar a
        // desativação que interrompe a coroutine em silêncio.
        private int m_ActiveWatchGeneration;
        private string m_IncompleteDetail;
        private float m_IncompleteSince = -1f;

        private enum ReloadPresence
        {
            Absent,
            Entering, // transição com next=Reload: entrada nova
            Active,   // current=Reload sem transição
            Exiting,  // current=Reload com next≠Reload: blend de saída
        }

        private void Update()
        {
            if (Time.unscaledTime < m_NextPoll) return;
            m_NextPoll = Time.unscaledTime + 0.25f;
            ResolveLocalPlayer();
        }

        private void OnDisable()
        {
            // Desativar o GameObject mata a coroutine da vigia sem
            // passar por nenhum yield break: sem este log, a recarga
            // ficava muda sem motivo registrado. Desabilitar só o
            // componente (GameObject ativo) não para a coroutine.
            if (m_ActiveWatchGeneration != 0 &&
                !gameObject.activeInHierarchy)
                Debug.LogWarning("[HudMobile][ReloadHip] desativado " +
                    "com vigia de recarga ativa (geração " +
                    $"{m_ActiveWatchGeneration}); coroutine " +
                    "interrompida e o fallback pode não tocar.");
        }

        private void OnDestroy()
        {
            if (m_ReloadStartedEvent != null)
                m_ReloadStartedEvent.UnregisterListener(
                    HandleReloadStarted);
        }

        private static void WarnOnce(string detail)
        {
            if (!s_WarnedDetails.Add(detail)) return;
            Debug.LogWarning("[HudMobile][ReloadHip] " + detail +
                " Som de recarga por código pode ficar indisponível — " +
                "conferir campos privados do template.");
        }

        // AimController fora do cache obrigatório: ele só confere o
        // índice/loga a mira; a arma que recarrega vem do
        // WeaponController. Exigi-lo calava o fallback se ele
        // faltasse/atrasasse no spawn.
        private bool CacheComplete =>
            m_ShooterAnimator != null &&
            m_WeaponController != null &&
            m_ReloadSounds != null && m_ReloadSounds.Length > 0 &&
            m_ReloadStartedEvent != null;

        private void NoteIncomplete(string detail)
        {
            // O relógio da falta persistente começa na primeira
            // incompletude e NÃO reinicia quando o detalhe oscila
            // entre polls (peça que aparece/some): reiniciar adiava o
            // aviso para sempre. O aviso continua um por detalhe.
            if (m_IncompleteDetail == null)
                m_IncompleteSince = Time.unscaledTime;
            m_IncompleteDetail = detail;
            if (Time.unscaledTime - m_IncompleteSince >=
                IncompleteWarnAfterSeconds)
                WarnOnce($"resolução incompleta persistente ({detail}).");
        }

        private void ClearIncomplete()
        {
            m_IncompleteDetail = null;
            m_IncompleteSince = -1f;
        }

        private void ResolveLocalPlayer()
        {
            // aimController renomeado não pode matar o fallback: sem
            // ele seguimos com WeaponController (índice autoritativo).
            if (s_ReloadStartedField == null ||
                s_ReloadSoundsField == null)
            {
                WarnOnce("reflexão no template falhou (" +
                    $"onReloadStartedEvent={s_ReloadStartedField != null}, " +
                    $"soundDefWeaponReload={s_ReloadSoundsField != null}, " +
                    $"aimController={s_AimControllerField != null}).");
                return;
            }

            var player = HudLocalPlayer.Object;
            if (player != m_Player)
            {
                if (player == null && m_Player != null)
                    Debug.Log("[HudMobile][ReloadHip] jogador local " +
                        "sumiu; cache limpo e fallback indisponível " +
                        "até o próximo spawn.");
                m_Player = player;
                m_ShooterAnimator = null;
                m_WeaponController = null;
                m_AimController = null;
                m_ReloadSounds = null;
                ClearIncomplete();
            }
            if (player == null)
            {
                ClearIncomplete();
                return;
            }
            // Completo e íntegro: nada a refazer. Se alguma peça
            // cacheada foi destruída (Unity null) ou o array esvaziou,
            // CacheComplete cai e re-resolvemos em vez de confiar no
            // cache nulo para sempre.
            if (CacheComplete) return;

            // Ainda não resolvido (spawn montando ou peça faltando):
            // guarda o que achou, registra o evento assim que ele
            // existir e tenta de novo no próximo poll — sem cachear o
            // nulo como definitivo.
            var shooterAnimator =
                player.GetComponentInChildren<ShooterAnimator>(true);
            var weaponController =
                player.GetComponentInChildren<WeaponController>(true);
            var aimController = weaponController != null &&
                    s_AimControllerField != null
                ? s_AimControllerField.GetValue(weaponController)
                    as AimController
                : null;
            var reloadSounds = shooterAnimator != null
                ? s_ReloadSoundsField.GetValue(shooterAnimator)
                    as SoundDef[]
                : null;
            var reloadStarted = shooterAnimator != null
                ? s_ReloadStartedField.GetValue(shooterAnimator)
                    as FloatEvent
                : null;

            m_ShooterAnimator = shooterAnimator;
            m_WeaponController = weaponController;
            m_AimController = aimController;
            m_ReloadSounds = reloadSounds;
            if (reloadStarted != m_ReloadStartedEvent)
            {
                if (m_ReloadStartedEvent != null)
                    m_ReloadStartedEvent.UnregisterListener(
                        HandleReloadStarted);
                m_ReloadStartedEvent = reloadStarted;
                if (m_ReloadStartedEvent != null)
                    m_ReloadStartedEvent.RegisterListener(
                        HandleReloadStarted);
            }

            if (CacheComplete)
            {
                ClearIncomplete();
                s_WarnedDetails.Clear();
                return;
            }
            NoteIncomplete(
                $"ShooterAnimator={shooterAnimator != null}, " +
                $"WeaponController={weaponController != null}, " +
                $"AimController={aimController != null}, " +
                $"sons={(reloadSounds == null ? "nulo" : reloadSounds.Length.ToString())}, " +
                $"evento={reloadStarted != null}");
        }

        // Mesma semântica de morte da HudHipCarryPose/AimButton:
        // State inativo ou vida <= 0 com max > 0 (0/0 = spawn ainda
        // inicializando, não é morte).
        private static bool IsLocalPlayerAlive()
        {
            if (!HudLocalPlayer.Exists) return false;
            var state = HudLocalPlayer.State;
            if (state != null && !state.IsActive) return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return !(maxHealth > 0f && health <= 0f);
        }

        // Morte confirmada (sem o ramo State inativo, que pode ser
        // transição): encerra a vigia sem esperar o prazo.
        private static bool IsLocalPlayerDead()
        {
            if (!HudLocalPlayer.Exists) return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return maxHealth > 0f && health <= 0f;
        }

        private void HandleReloadStarted(float reloadTime)
        {
            // Re-resolve fora do poll: se o jogador trocou há <0,25 s, o
            // cache antigo não pode receber o som desta recarga.
            ResolveLocalPlayer();
            if (m_Player == null || m_Player != HudLocalPlayer.Object)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] recarga " +
                    "ignorada: jogador local ausente ou trocou " +
                    $"(cache={m_Player != null}).");
                return;
            }
            if (m_ShooterAnimator == null ||
                !m_ShooterAnimator.IsSpawned ||
                !m_ShooterAnimator.IsOwner)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] recarga " +
                    "ignorada: ShooterAnimator " +
                    (m_ShooterAnimator == null
                        ? "não resolvido."
                        : $"IsSpawned={m_ShooterAnimator.IsSpawned}, " +
                          $"IsOwner={m_ShooterAnimator.IsOwner}."));
                return;
            }
            if (m_WeaponController == null ||
                !m_WeaponController.IsSpawned ||
                !m_WeaponController.IsOwner)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] recarga " +
                    "ignorada: WeaponController " +
                    (m_WeaponController == null
                        ? "não resolvido."
                        : $"IsSpawned={m_WeaponController.IsSpawned}, " +
                          $"IsOwner={m_WeaponController.IsOwner}."));
                return;
            }
            // Recarga só começa vivo nos caminhos conhecidos (card,
            // teclado e auto-reload); morto aqui = evento/cache velho.
            if (!IsLocalPlayerAlive())
            {
                Debug.LogWarning("[HudMobile][ReloadHip] recarga " +
                    "ignorada: jogador local não está vivo no raise.");
                return;
            }
            if (reloadTime <= 0f)
                Debug.LogWarning("[HudMobile][ReloadHip] reloadTime " +
                    $"inválido ({reloadTime}); usando piso de 0,2 s " +
                    "para os prazos da decisão.");
            if (!CacheComplete)
                Debug.LogWarning("[HudMobile][ReloadHip] recarga com " +
                    "cache incompleto (" +
                    (m_IncompleteDetail ?? "detalhe indisponível") +
                    "); vigia segue, mas o fallback pode não tocar.");

            // Índice capturado AGORA: troca de arma durante a recarga
            // não pode mudar o som do fallback (o evento do template lê
            // o índice na hora de tocar — defeito dele, não nosso).
            // Fonte autoritativa: WeaponData da arma ATUAL que está
            // recarregando (weaponTypeID indexa soundDefWeaponReload:
            // fuzil 0, pistola 1, shotgun 2, lança-granadas 3 —
            // conferido nos assets/prefab). O TryGetWeaponIndex do
            // AimController depende de m_CurrentWeaponData, só
            // preenchido no evento de troca: se o raise inicial foi
            // perdido (spawn/owner/listener) ele falha, e se ele
            // estiver stale, tocaria a arma errada. Ele é SÓ
            // conferência/divergência logada, nunca fonte: sem
            // CurrentWeapon/WeaponData no raise, weaponIndex fica
            // -1 e o fallback não toca som de outra arma (a vigia
            // segue para suprimir/logar; o evento do template, se
            // disparar, continua sendo a única fonte).
            int weaponIndex = -1;
            var currentData =
                m_WeaponController.CurrentWeapon?.GetWeaponData();
            if (currentData != null)
                weaponIndex = currentData.weaponTypeID;
            int aimIndex = -1;
            bool hasAimIndex = m_AimController != null &&
                m_AimController.IsSpawned && m_AimController.IsOwner &&
                m_AimController.TryGetWeaponIndex(out aimIndex);
            if (weaponIndex >= 0 && hasAimIndex &&
                aimIndex != weaponIndex)
                Debug.LogWarning("[HudMobile][ReloadHip] índice do " +
                    $"AimController ({aimIndex}) diverge da arma que " +
                    $"recarrega ({weaponIndex}); fallback usa o da " +
                    "arma atual — o evento do template, se disparar, " +
                    "pode tocar o som da outra arma.");
            if (weaponIndex < 0)
                Debug.LogWarning("[HudMobile][ReloadHip] índice " +
                    "autoritativo da arma indisponível no raise " +
                    $"(CurrentWeapon=" +
                    $"{m_WeaponController.CurrentWeapon != null}, " +
                    $"WeaponData={currentData != null}, índice do " +
                    $"Aim={(hasAimIndex ? aimIndex.ToString() : "indisponível")} " +
                    "não usado); fallback por código não tocará " +
                    "som de outra arma se o evento se perder.");
            if (!gameObject.activeInHierarchy)
            {
                // Coroutine em GameObject inativo nunca roda: a
                // recarga ficaria muda sem log.
                Debug.LogWarning("[HudMobile][ReloadHip] recarga " +
                    "ignorada: GameObject do HUD inativo, a vigia " +
                    "não rodaria e o fallback ficaria indisponível.");
                return;
            }
            // Recarga nova substitui a vigia anterior ainda viva.
            int generation = ++m_ReloadGeneration;
            StartCoroutine(DecideReloadSound(m_Player, weaponIndex,
                reloadTime, HudHipCarryPose.HipPoseActive,
                m_AimController != null && m_AimController.IsAiming,
                generation));
        }

        private IEnumerator DecideReloadSound(GameObject player,
            int weaponIndex, float reloadTime, bool poseAtStart,
            bool aimingAtStart, int generation)
        {
            float duration = Mathf.Max(reloadTime, 0.2f);
            // Relógio ESCALADO: mesmo do timer da arma e do Animator.
            // Unscaled vencia o prazo em timeScale/hitch/background e
            // duplicava com o animation event.
            float start = Time.time;
            float decisionAt = start + duration * EventFraction;
            // Instante mais cedo em que o evento está comprovadamente
            // perdido para uma entrada tardia: entrando agora, o
            // evento sairia a now+EventFraction×duration, mas o clip
            // é interrompido no fim da recarga + blend de saída.
            // Para reloadTime ≥ ~0,96 s (armas atuais: 1-2 s) isto é
            // ≤ decisionAt e nada muda; para recarga curta, a
            // decisão espera este limite em vez de duplicar com uma
            // entrada logo após o fallback. Ver cabeçalho.
            float fallbackEarliestAt = Mathf.Max(decisionAt,
                start + duration + ReloadExitBlendSeconds -
                    duration * EventFraction);
            // Fim da recarga + blend de saída: a partir daqui, se o
            // estado ainda puder disparar o evento, estendemos a vigia
            // em vez de tocar por cima dele.
            float hardAt = start + duration + 0.35f;
            float capAt = hardAt + duration;
            // Teto final: além dele, clip ainda abaixo da fração é
            // suprimido com aviso em vez de tocar por cima do evento.
            float finalCapAt = capAt + duration + 0.35f;
            bool enteredFresh = false;
            bool sawStalePastEvent = false;
            bool instancePresent = false;
            bool instanceStale = false;
            bool stalePassedBeforeRaise = false;
            bool extensionLogged = false;
            bool capExtensionLogged = false;
            bool reloadingParamChecked = false;
            bool hasReloadingParam = false;
            float lastNormalizedTime = 0f;
            var lastPresence = ReloadPresence.Absent;
            // Instância HipReload acompanhada em paralelo, com a
            // mesma classificação fresco/velho do Reload.
            bool hipEnteredFresh = false;
            bool hipInstancePresent = false;
            bool hipInstanceStale = false;
            bool hipStalePassedBeforeRaise = false;
            bool hipCrossedFraction = false;
            bool hipCrossingLogged = false;
            float hipLastNormalizedTime = 0f;
            var hipLastPresence = ReloadPresence.Absent;
            // Fração do OnWeaponReload no clipe do HipReload, se um
            // dia ele existir (hoje events: []); -1 = sem evento,
            // detectado uma vez por vigia no primeiro frame.
            bool hipEventChecked = false;
            float hipEventFraction = -1f;
            // Comprimento do clipe do HipReload (speed 1, sem escala
            // pelo ReloadSpeed): é a escala do normalizedTime hip
            // na classificação fresco/velho — usar o reloadTime
            // classificava instância velha como fresca quando o
            // clipe é mais longo que a recarga. 0 = não detectado,
            // cai para a escala do reloadTime (comportamento antigo).
            float hipClipLength = 0f;

            m_ActiveWatchGeneration = generation;
            try
            {
                while (true)
                {
                    if (generation != m_ReloadGeneration)
                    {
                        Debug.Log("[HudMobile][ReloadHip] vigia encerrada: " +
                            "recarga mais nova substituiu esta (geração " +
                            $"{generation} -> {m_ReloadGeneration}); o " +
                            "fallback desta não toca, para recargas " +
                            "sobrepostas não duplicarem o som.");
                        yield break;
                    }
                    if (player == null || player != m_Player ||
                        player != HudLocalPlayer.Object)
                    {
                        Debug.Log("[HudMobile][ReloadHip] vigia encerrada: " +
                            "jogador local trocou/saiu durante a recarga; " +
                            "fallback não toca.");
                        yield break;
                    }
                    if (m_ShooterAnimator == null ||
                        !m_ShooterAnimator.IsSpawned ||
                        m_ShooterAnimator.Animator == null)
                    {
                        Debug.LogWarning("[HudMobile][ReloadHip] vigia " +
                            "encerrada: ShooterAnimator/Animator sumiu ou " +
                            "despawnou durante a recarga; fallback não toca.");
                        yield break;
                    }
                    if (IsLocalPlayerDead())
                    {
                        Debug.Log("[HudMobile][ReloadHip] vigia encerrada: " +
                            "jogador morreu durante a recarga; fallback " +
                            "suprimido.");
                        yield break;
                    }
                    var animator = m_ShooterAnimator.Animator;
                    float now = Time.time;
                    float elapsed = now - start;
                    if (!reloadingParamChecked)
                    {
                        reloadingParamChecked = true;
                        foreach (var parameter in animator.parameters)
                        {
                            if (parameter.nameHash != s_IsReloadingHash)
                                continue;
                            hasReloadingParam = true;
                            break;
                        }
                        if (!hasReloadingParam)
                            Debug.LogWarning("[HudMobile][ReloadHip] " +
                                "parâmetro IsReloading ausente no " +
                                "Animator; a decisão segue sem ele (só " +
                                "entra no motivo logado).");
                        if (animator.layerCount == 0)
                            Debug.LogWarning("[HudMobile][ReloadHip] " +
                                "Animator sem camadas; estado Reload " +
                                "nunca será amostrado e o fallback decide " +
                                "sozinho na fração do evento.");
                    }
                    bool isReloading = hasReloadingParam &&
                        animator.GetBool(s_IsReloadingHash);

                    var presence = SampleReloadPresence(animator,
                        s_ReloadStateHash, out float normalizedTime);
                    bool canStillFireEvent = false;
                    if (presence != ReloadPresence.Absent)
                    {
                        float previousNormalizedTime = lastNormalizedTime;
                        bool hadPreviousPresence = instancePresent;
                        bool newInstance = !instancePresent ||
                            normalizedTime <
                                lastNormalizedTime - NormalizedRestartDrop ||
                            (presence == ReloadPresence.Entering &&
                             lastPresence == ReloadPresence.Exiting);
                        if (newInstance)
                        {
                            instancePresent = true;
                            float expectedMax = elapsed / duration +
                                StaleNormalizedMargin +
                                Mathf.Min(Time.deltaTime,
                                    MaxFrameQuantizationSeconds) / duration;
                            instanceStale =
                                normalizedTime > expectedMax;
                            stalePassedBeforeRaise = instanceStale &&
                                normalizedTime >= EventFraction;
                            if (instanceStale)
                            {
                                if (stalePassedBeforeRaise)
                                    sawStalePastEvent = true;
                                Debug.Log("[HudMobile][ReloadHip] estado " +
                                    "Reload presente é da recarga anterior " +
                                    $"(nt={normalizedTime:0.###}, " +
                                    $"decorrido={elapsed:0.###}s/" +
                                    $"{duration:0.###}s, presença=" +
                                    $"{presence}); não conta como entrada " +
                                    "desta recarga.");
                            }
                            else
                            {
                                enteredFresh = true;
                            }
                        }
                        else if (!instanceStale &&
                                 normalizedTime < EventFraction &&
                                 normalizedTime > elapsed / duration +
                                     StaleNormalizedMargin +
                                     Mathf.Min(Time.deltaTime,
                                         MaxFrameQuantizationSeconds) /
                                         duration)
                        {
                            // Entering amostrado com nt≈0 pode revelar a
                            // instância velha só no frame seguinte. O
                            // offset nt - decorrido/duração é invariante
                            // numa instância desta recarga; acima da
                            // margem, ela começou antes do raise.
                            instanceStale = true;
                            enteredFresh = false;
                            Debug.Log("[HudMobile][ReloadHip] estado " +
                                "Reload reclassificado como da recarga " +
                                $"anterior (nt={normalizedTime:0.###}, " +
                                $"decorrido={elapsed:0.###}s/" +
                                $"{duration:0.###}s); não conta como " +
                                "entrada desta recarga.");
                        }
                        lastNormalizedTime = normalizedTime;
                        lastPresence = presence;

                        if (normalizedTime >= EventFraction)
                        {
                            if (hadPreviousPresence &&
                                previousNormalizedTime < EventFraction &&
                                !stalePassedBeforeRaise)
                            {
                                // Cruzou a fração entre duas amostras
                                // (hitch inclusive): o animation event
                                // disparou dentro da janela, seja a
                                // instância fresca ou velha.
                                Debug.Log("[HudMobile][ReloadHip] estado " +
                                    "Reload cruzou o animation event " +
                                    "durante a janela; som do template, " +
                                    "código não toca");
                                yield break;
                            }
                            if (!instanceStale)
                            {
                                // Animation event disparou/vai disparar
                                // neste frame: som é do template, sem
                                // duplicar.
                                Debug.Log("[HudMobile][ReloadHip] estado " +
                                    "Reload alcançou o animation event " +
                                    $"(poseHip={poseAtStart}, " +
                                    $"mirando={aimingAtStart}); som do " +
                                    "template, código não toca");
                                yield break;
                            }
                            if (!stalePassedBeforeRaise)
                            {
                                // Instância velha cruzou a fração durante
                                // a janela: o evento do template dispara
                                // uma vez; fallback duplicaria.
                                Debug.Log("[HudMobile][ReloadHip] estado " +
                                    "Reload da recarga anterior cruzou o " +
                                    "animation event durante a janela; " +
                                    "som do template, código não toca");
                                yield break;
                            }
                            // Velha e evento já passado antes do raise:
                            // não dispara de novo (sem restart); a decisão
                            // abaixo toca o fallback desta recarga.
                        }
                        else
                        {
                            // Abaixo da fração (inclusive blend de saída):
                            // o clip ainda pode cruzar e disparar.
                            canStillFireEvent = true;
                        }
                    }
                    else
                    {
                        instancePresent = false;
                        instanceStale = false;
                        stalePassedBeforeRaise = false;
                        lastPresence = ReloadPresence.Absent;
                    }

                    // ---- Estado HipReload (recarga hip Mixamo) ----
                    // Amostrado em paralelo ao Reload, mesma fração
                    // ~0,63, mas SEM o poder de suprimir/estender
                    // enquanto o clipe dele não tiver animation
                    // event (hoje não tem): suprimir silenciaria e
                    // estender atrasaria além da saída do estado,
                    // que ocorre antes de o normalizedTime do
                    // clipe não escalado chegar à fração. Ver
                    // cabeçalho.
                    bool templateCanStillFireEvent = canStillFireEvent;
                    if (!hipEventChecked)
                    {
                        hipEventChecked = true;
                        hipEventFraction =
                            DetectHipReloadEventFraction(animator,
                                out hipClipLength);
                        if (hipEventFraction >= 0f)
                            Debug.Log("[HudMobile][ReloadHip] clipe " +
                                "do HipReload TEM OnWeaponReload na " +
                                $"fração {hipEventFraction:0.###}; o " +
                                "cruzamento hip passa a ser fonte do " +
                                "template e suprime o fallback.");
                    }
                    float hipFraction = hipEventFraction >= 0f
                        ? hipEventFraction
                        : EventFraction;
                    // Escala do normalizedTime hip: comprimento do
                    // clipe (speed 1), não o reloadTime.
                    float hipScaleSeconds = hipClipLength > 0f
                        ? hipClipLength
                        : duration;
                    var hipPresence = SampleReloadPresence(animator,
                        s_HipReloadStateHash,
                        out float hipNormalizedTime);
                    if (hipPresence != ReloadPresence.Absent)
                    {
                        float hipPreviousNormalizedTime =
                            hipLastNormalizedTime;
                        bool hipHadPreviousPresence =
                            hipInstancePresent;
                        bool hipNewInstance = !hipInstancePresent ||
                            hipNormalizedTime <
                                hipLastNormalizedTime -
                                    NormalizedRestartDrop ||
                            (hipPresence == ReloadPresence.Entering &&
                             hipLastPresence ==
                                 ReloadPresence.Exiting);
                        if (hipNewInstance)
                        {
                            hipInstancePresent = true;
                            float hipExpectedMax =
                                elapsed / hipScaleSeconds +
                                StaleNormalizedMargin +
                                Mathf.Min(Time.deltaTime,
                                    MaxFrameQuantizationSeconds) /
                                    hipScaleSeconds;
                            hipInstanceStale =
                                hipNormalizedTime > hipExpectedMax;
                            hipStalePassedBeforeRaise =
                                hipInstanceStale &&
                                hipNormalizedTime >= hipFraction;
                            if (hipInstanceStale)
                            {
                                Debug.Log("[HudMobile][ReloadHip] " +
                                    "estado HipReload presente é da " +
                                    "recarga anterior " +
                                    $"(nt={hipNormalizedTime:0.###}, " +
                                    $"decorrido={elapsed:0.###}s/" +
                                    $"clipeHip={hipScaleSeconds:0.###}s, presença=" +
                                    $"{hipPresence}); não conta como " +
                                    "entrada desta recarga.");
                            }
                            else
                            {
                                hipEnteredFresh = true;
                                hipCrossedFraction = false;
                                hipCrossingLogged = false;
                            }
                        }
                        else if (!hipInstanceStale &&
                                 hipNormalizedTime < hipFraction &&
                                 hipNormalizedTime >
                                     elapsed / hipScaleSeconds +
                                     StaleNormalizedMargin +
                                     Mathf.Min(Time.deltaTime,
                                         MaxFrameQuantizationSeconds) /
                                         hipScaleSeconds)
                        {
                            // Mesmo Entering amostrado com nt≈0 do
                            // Reload: offset incompatível revela a
                            // instância velha no frame seguinte.
                            hipInstanceStale = true;
                            hipEnteredFresh = false;
                            Debug.Log("[HudMobile][ReloadHip] estado " +
                                "HipReload reclassificado como da " +
                                "recarga anterior " +
                                $"(nt={hipNormalizedTime:0.###}, " +
                                $"decorrido={elapsed:0.###}s/" +
                                $"clipeHip={hipScaleSeconds:0.###}s); não conta como " +
                                "entrada desta recarga.");
                        }
                        hipLastNormalizedTime = hipNormalizedTime;
                        hipLastPresence = hipPresence;

                        bool hipCrossedNow =
                            hipNormalizedTime >= hipFraction &&
                            !hipStalePassedBeforeRaise &&
                            (!hipHadPreviousPresence ||
                             hipPreviousNormalizedTime < hipFraction ||
                             (hipNewInstance && !hipInstanceStale));
                        if (hipCrossedNow && !hipCrossedFraction)
                        {
                            hipCrossedFraction = true;
                            if (hipEventFraction >= 0f)
                            {
                                // Evento no clipe hip disparou
                                // nesta janela (instância fresca ou
                                // velha que ainda não tinha passado):
                                // som é do template, sem duplicar.
                                Debug.Log("[HudMobile][ReloadHip] " +
                                    "estado HipReload cruzou o " +
                                    "animation event do clipe hip " +
                                    "durante a janela; som do " +
                                    "template, código não toca");
                                yield break;
                            }
                            // Evento do template comprovadamente
                            // perdido: Reload presente abaixo da
                            // fração ainda dispara; ausente agora
                            // ainda pode entrar tarde e disparar,
                            // salvo se já passou o limite de
                            // entrada tardia ou se IsReloading caiu
                            // (entrada exige IsReloading=true; só
                            // recarga nova o religa, e ela substitui
                            // esta vigia). Sem isso, tocar aqui
                            // duplicava com a entrada tardia.
                            bool templateEventLost =
                                !templateCanStillFireEvent &&
                                (now >= fallbackEarliestAt ||
                                 (hasReloadingParam &&
                                  !isReloading && elapsed > 0f));
                            if (!hipInstanceStale &&
                                templateEventLost)
                            {
                                // Gesto hip passou da fração e o
                                // evento do template está perdido:
                                // o fallback toca aqui, sincronizado
                                // à animação hip, em vez de esperar
                                // o prazo da decisão.
                                if (!IsLocalPlayerAlive())
                                {
                                    Debug.Log("[HudMobile]" +
                                        "[ReloadHip] fallback " +
                                        "suprimido no cruzamento " +
                                        "HipReload: jogador não está " +
                                        "vivo.");
                                }
                                else
                                {
                                    PlayReloadSound(player,
                                        weaponIndex,
                                        "estado HipReload cruzou a " +
                                        "fração do evento com o " +
                                        "evento do template perdido");
                                }
                                yield break;
                            }
                            if (!hipCrossingLogged)
                            {
                                hipCrossingLogged = true;
                                Debug.Log("[HudMobile][ReloadHip] " +
                                    "estado HipReload cruzou a " +
                                    "fração " +
                                    (hipInstanceStale
                                        ? "mas é instância da recarga " +
                                          "anterior; fallback decide " +
                                          "no prazo, sem tocar fora " +
                                          "de hora."
                                        : "mas o Reload do template " +
                                          "ainda pode disparar o " +
                                          "evento; código espera o " +
                                          "template ou a decisão, sem " +
                                          "duplicar."));
                            }
                        }
                        else if (hipNormalizedTime < hipFraction &&
                                 hipEventFraction >= 0f &&
                                 !hipStalePassedBeforeRaise)
                        {
                            // Só com evento no clipe a presença hip
                            // abaixo da fração estende a vigia,
                            // igual à do Reload. Sem evento, ela
                            // não bloqueia a decisão (anti-silêncio).
                            canStillFireEvent = true;
                        }
                    }
                    else
                    {
                        hipInstancePresent = false;
                        hipInstanceStale = false;
                        hipStalePassedBeforeRaise = false;
                        hipLastPresence = ReloadPresence.Absent;
                    }

                    if (now >= fallbackEarliestAt &&
                        !canStillFireEvent)
                    {
                        // Nunca entrou (gate da pose fechado/bloqueio),
                        // entrou e saiu antes do evento (mochila/punho no
                        // meio) ou só havia estado velho com evento já
                        // passado — e já passou o limite em que uma
                        // (re)entrada tardia ainda alcançaria o evento
                        // (fallbackEarliestAt; = decisionAt nas armas
                        // atuais): o evento desta recarga está perdido,
                        // o som é nosso. IsReloading NÃO gateia aqui: ele
                        // pode ter caído pelo OnReloadEnd/completed de
                        // instância anterior, ou o hitch saltou decisão
                        // e fim da recarga num frame — nos dois casos a
                        // recarga conclui e ficar mudo seria o defeito.
                        // Morto continua suprimindo, logado.
                        if (!IsLocalPlayerAlive())
                        {
                            Debug.Log("[HudMobile][ReloadHip] fallback " +
                                "suprimido na decisão: jogador não está " +
                                "vivo.");
                        }
                        else
                        {
                            string reason = enteredFresh
                                ? "estado Reload saiu antes do evento"
                                : sawStalePastEvent
                                    ? "só havia estado Reload velho com " +
                                      "evento já passado"
                                    : elapsed >= duration
                                        ? "estado Reload não alcançado " +
                                          "e hitch saltou decisão e " +
                                          "fim da recarga"
                                        : isReloading
                                            ? "estado Reload não " +
                                              "alcançado"
                                            : "estado Reload não " +
                                              "alcançado e IsReloading " +
                                              "já caiu (OnReloadEnd/" +
                                              "completed anterior)";
                            // Contexto hip no mesmo log: presente
                            // sem evento é o caminho normal da
                            // recarga sem mirar (fallback é a
                            // fonte); cruzado sem tocar foi espera
                            // pelo template que não disparou.
                            if (hipCrossedFraction)
                                reason += "; HipReload já cruzou a " +
                                    "fração sem evento no clipe";
                            else if (hipEnteredFresh)
                                reason += "; HipReload entrou sem " +
                                    "evento no clipe";
                            else if (hipInstancePresent)
                                reason += "; só HipReload velho " +
                                    "presente";
                            PlayReloadSound(player, weaponIndex,
                                reason);
                        }
                        yield break;
                    }
                    if (now >= finalCapAt)
                    {
                        // Só alcançável com o clip ainda abaixo da fração
                        // do evento muito além do fim da recarga (se não
                        // pudesse mais disparar, a decisão acima já teria
                        // tocado o fallback). Tocar aqui duplicaria se o
                        // blend de saída cruzasse a fração depois;
                        // suprimimos com aviso, mesmo com
                        // IsReloading=false.
                        if (!IsLocalPlayerAlive())
                        {
                            Debug.Log("[HudMobile][ReloadHip] fallback " +
                                "suprimido no teto final da vigia: " +
                                "jogador não está vivo.");
                        }
                        else
                        {
                            Debug.LogWarning("[HudMobile][ReloadHip] teto " +
                                "final da vigia com estado Reload/" +
                                "HipReload com evento ainda abaixo da " +
                                "fração " +
                                $"(IsReloading={isReloading}); suprimindo " +
                                "o fallback para não duplicar se o evento " +
                                "disparar — esta recarga pode ficar muda.");
                        }
                        yield break;
                    }
                    if (now >= capAt && canStillFireEvent &&
                        !capExtensionLogged)
                    {
                        capExtensionLogged = true;
                        Debug.Log("[HudMobile][ReloadHip] teto inicial da " +
                            "vigia com clip ainda abaixo do evento " +
                            $"(IsReloading={isReloading}); estendendo até " +
                            "o estado sair/cruzar em vez de tocar por " +
                            "cima do animation event.");
                    }
                    if (now >= hardAt && canStillFireEvent &&
                        !extensionLogged)
                    {
                        extensionLogged = true;
                        Debug.Log("[HudMobile][ReloadHip] entrada tardia: " +
                            "estado Reload/HipReload com evento ainda " +
                            "abaixo da fração após o fim da recarga; " +
                            "estendendo a vigia em vez de tocar por " +
                            "cima do animation event.");
                    }
                    yield return null;
                }
            }
            finally
            {
                if (m_ActiveWatchGeneration == generation)
                    m_ActiveWatchGeneration = 0;
            }
        }

        // Amostra um estado de recarga (Reload do template ou
        // HipReload) em qualquer camada: a primeira camada com
        // Entering/Active vence; Exiting só é devolvido se
        // nenhuma camada estiver entrando/ativa no estado.
        private static ReloadPresence SampleReloadPresence(
            Animator animator, int stateHash,
            out float normalizedTime)
        {
            bool hasExiting = false;
            float exitingNormalizedTime = 0f;
            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                bool inTransition = animator.IsInTransition(layer);
                if (inTransition)
                {
                    var next = animator.GetNextAnimatorStateInfo(layer);
                    if (next.shortNameHash == stateHash)
                    {
                        normalizedTime = next.normalizedTime;
                        return ReloadPresence.Entering;
                    }
                }
                var current =
                    animator.GetCurrentAnimatorStateInfo(layer);
                if (current.shortNameHash != stateHash)
                    continue;
                if (!inTransition)
                {
                    normalizedTime = current.normalizedTime;
                    return ReloadPresence.Active;
                }
                // current=Reload com transição para outro estado:
                // blend de saída, não é entrada desta recarga.
                hasExiting = true;
                exitingNormalizedTime = current.normalizedTime;
            }
            normalizedTime = exitingNormalizedTime;
            return hasExiting
                ? ReloadPresence.Exiting
                : ReloadPresence.Absent;
        }

        // Fração (0-1) de um OnWeaponReload embutido no clipe do
        // HipReload, ou -1 se ele não tiver evento (caso atual:
        // events: [] no Reload_10). Só clipes com "Reload_10" ou
        // "HipReload" no nome contam — o clipe "Reload" do
        // template e o Reload alternativo fora de uso não podem
        // fazer a vigia suprimir por um evento que nunca dispara
        // no estado hip. AnimationEvent.time em runtime é em
        // segundos; a fração é time/length do clipe. Também devolve
        // o comprimento do clipe hip (0 se não achado): é a escala
        // do normalizedTime do HipReload (speed 1) na classificação
        // fresco/velho, no lugar do reloadTime.
        private static float DetectHipReloadEventFraction(
            Animator animator, out float hipClipLength)
        {
            hipClipLength = 0f;
            var controller = animator.runtimeAnimatorController;
            if (controller == null) return -1f;
            foreach (var clip in controller.animationClips)
            {
                if (clip == null || clip.length <= 0f) continue;
                if (clip.name.IndexOf("Reload_10",
                        System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    clip.name.IndexOf("HipReload",
                        System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (hipClipLength <= 0f)
                    hipClipLength = clip.length;
                foreach (var animationEvent in clip.events)
                {
                    if (animationEvent.functionName !=
                            "OnWeaponReload")
                        continue;
                    float fraction =
                        animationEvent.time / clip.length;
                    if (fraction > 0f && fraction <= 1f)
                    {
                        hipClipLength = clip.length;
                        return fraction;
                    }
                }
            }
            return -1f;
        }

        private void PlayReloadSound(GameObject player, int weaponIndex,
            string reason)
        {
            if (player == null || player != m_Player ||
                player != HudLocalPlayer.Object)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] fallback não " +
                    $"tocou ({reason}): jogador local ausente ou trocou.");
                return;
            }
            if (m_ShooterAnimator == null ||
                !m_ShooterAnimator.IsSpawned ||
                !m_ShooterAnimator.IsOwner)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] fallback não " +
                    $"tocou ({reason}): ShooterAnimator " +
                    (m_ShooterAnimator == null
                        ? "não resolvido."
                        : $"IsSpawned={m_ShooterAnimator.IsSpawned}, " +
                          $"IsOwner={m_ShooterAnimator.IsOwner}."));
                return;
            }
            if (m_ReloadSounds == null || m_ReloadSounds.Length == 0)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] fallback não " +
                    $"tocou ({reason}): array de sons de recarga " +
                    (m_ReloadSounds == null ? "nulo." : "vazio."));
                return;
            }
            if (weaponIndex < 0 ||
                weaponIndex >= m_ReloadSounds.Length)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] fallback não " +
                    $"tocou ({reason}): índice da arma {weaponIndex} " +
                    $"fora do array de sons " +
                    $"(tamanho {m_ReloadSounds.Length}).");
                return;
            }
            var soundDef = m_ReloadSounds[weaponIndex];
            if (soundDef == null)
            {
                Debug.LogWarning("[HudMobile][ReloadHip] fallback não " +
                    $"tocou ({reason}): SoundDef da arma " +
                    $"{weaponIndex} é nulo.");
                return;
            }
            // Espelho exato do ShooterAnimator.OnWeaponReload do
            // template (mesmo SoundDef, mesmo volume 0.5).
            CoreDirector.RequestAudio(soundDef)
                .AttachedTo(m_ShooterAnimator.transform)
                .Play(0.5f);
            // "Solicitado": se o SoundSystem não estiver inicializado,
            // o CoreDirector devolve builder dummy e loga o erro dele;
            // não afirmamos reprodução que não podemos confirmar.
            Debug.Log("[HudMobile][ReloadHip] som de recarga por " +
                      $"código solicitado (arma {weaponIndex}; {reason})");
        }
    }
}
