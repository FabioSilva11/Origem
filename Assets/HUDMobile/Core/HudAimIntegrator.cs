using System;
using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.Customize;
using Origem.HudMobile.WeaponHud;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// FRENTE 8 (integração, fase 2): consome o estado de mira da Frente 4
    /// (<see cref="HudAimState"/>: toggle por toque no AimButton) e injeta
    /// no template pelo caminho que ele já tem: o GameEvent
    /// <c>onAimToggled</c> do <c>ShooterAddon</c> do jogador local — o mesmo
    /// evento que o clique direito (SecondaryAction) dispara via
    /// ShooterInputHandler. Resultado: câmera troca para o modo "Aim"
    /// (zoom/enquadramento de mira do template), sensibilidade de mira e
    /// estado de mira do AimController, SEM tocar arma, esqueleto ou
    /// animações (só usamos o sistema de mira existente, nada é editado).
    ///
    /// Por que reflexão no addon: o ShooterAddon está no asmdef
    /// Blocks.Gameplay.Shooter e o HudAimState no Assembly-CSharp
    /// (invisível de dentro dos asmdefs do template). Este integrador mora
    /// em Assets/HUDMobile/Core/ (Assembly-CSharp, enxerga os dois lados) e
    /// acessa os campos privados do addon por reflexão, evitando patch no
    /// template.
    ///
    /// SENSIBILIDADE CANÔNICA: hip = 1,0 / ADS = 0,5, sempre. Os campos
    /// públicos freeLookSensitivity/aimSensitivity do addon são forçados
    /// para esses valores ao resolver o addon, imediatamente antes de
    /// cada toggle, em toda recusa e TODO frame com o addon resolvido
    /// (mutação externa não vaza p/ toggle de mouse nem ResetAimState
    /// nem dentro da janela de um throttle), porque
    /// é deles que o HandleAimToggled lê ao
    /// chamar SetLookSensitivity de forma síncrona na troca de modo —
    /// valor divergente no prefab não vaza para a entrada nem para a
    /// saída do ADS. (A imposição contínua na câmera, inclusive no spawn
    /// e na corrida de 1 frame da borda, segue sendo do CameraDragArea,
    /// com os mesmos números; aqui garantimos a fonte do template.)
    ///
    /// RECUSA SEM FILA FANTASMA: cada borda do HudAimState gera NO
    /// MÁXIMO uma tentativa de toggle, nunca retry periódico. Entrar no
    /// ADS obstruído ou desarmado, e entrar OU sair durante a recarga
    /// (o template barra os dois sentidos recarregando), são recusados
    /// ANTES de disparar o evento; qualquer outra recusa do template
    /// (morto, IsReloading do animator etc.) é detectada relendo o
    /// m_IsAiming logo após o Raise síncrono — se não virou para o
    /// estado pedido, foi recusado. Em toda recusa o HudAimState volta
    /// na hora para o estado real do template: o botão não fica
    /// "mirando" sem mira (nem "no hip" ainda mirando), a sensibilidade
    /// pendente do CameraDragArea recebe a borda de volta para o estado
    /// real (hip 1,0 / ADS 0,5) e NADA fica enfileirado para entrar ou
    /// sair da mira sozinho quando a parede/recarga acabar — exige
    /// toque novo. Entrar fora de contexto de mira (menu/mochila/
    /// personalização/punho/slot sem arma/morto — mesmo predicado do
    /// CanAimNow do AimButton) também é recusado antes do Raise: ADS
    /// ligado dentro do menu viraria zoom preso ao fechar, com o
    /// watchdog desligando o HUD e a saída recusada na recarga sem
    /// fila para sair depois. A única espera tolerada é o addon ainda não resolvido
    /// (spawn montando), com teto de 2 s e as mesmas pré-checagens ao
    /// resolver; vencido o teto, recusa igual. O pedido é carimbado com
    /// a Generation do HudLocalPlayer: morrer/renascer (inclusive no
    /// mesmo GameObject), trocar de sessão ou o jogador aparecer/sumir
    /// avança o token e o pedido da época anterior é recusado na hora,
    /// nunca aplicado na vida nova — inclusive se o objeto do jogador
    /// trocar dentro do próprio Raise, quando a leitura pós-Raise
    /// seria do addon do objeto velho. Divergência sem borda do
    /// HUD (mira pelo mouse/dispositivo) não é combatida.
    /// Destroy/recreate (ou disable/enable) DENTRO do Raise não
    /// quebra nada disso: o desfecho roda só com estado
    /// gerenciado na instância que disparou (propriedade nativa
    /// de objeto destruído lançaria antes de criar a dívida de
    /// saída estática), e quem nasce/religa em voo adia o pedido
    /// herdado/consumo da dívida para o desfecho — entrada
    /// recusada não é repetida pelo substituto no frame seguinte
    /// e dívida criada no desfecho vira saída dele já ligado,
    /// sem esperar outro disable/enable.
    ///
    /// OBSTRUÇÃO (hip + ADS): quem avalia é o ModularWeapon, nos dois
    /// modos, e publica em AimController.IsWeaponObstructed — é esse
    /// estado que o WeaponHudUpdater mostra como "Obstruída" no card.
    /// Aqui ele é consumido nos dois modos (exposto em
    /// <see cref="WeaponObstructed"/>) com uma única ação: ENTRAR no ADS
    /// com a arma obstruída é recusado (acima). Quem JÁ está no ADS e
    /// fica obstruído continua mirando e atirando pelo caminho de
    /// sempre (quem barra o disparo através da parede é o CanFire
    /// geométrico da arma, nos dois modos), e sair da mira obstruído é
    /// sempre permitido. Idem recarga: recarregar já mirando não sai do
    /// ADS nem quebra o tiro mirando ao terminar; só o toggle durante a
    /// recarga é recusado, com o HUD revertido para o estado real.
    /// </summary>
    public class HudAimIntegrator : MonoBehaviour
    {
        // Sensibilidade canônica (mesmos números do CameraDragArea):
        // hip 1,0 desde o spawn e após qualquer ciclo, ADS metade.
        private const float k_HipLookSensitivity = 1.0f;
        private const float k_AdsLookSensitivity = 0.5f;
        // Teto só para o addon ainda não resolvido (spawn); recusa do
        // template nunca espera (ver cabeçalho).
        private const float k_PendingTimeoutSeconds = 2f;

        // PERFORMANCE: o Update lia o ShooterAddon TODO frame com
        // GetComponentsInChildren<Component>(true) (array novo com TODOS os
        // componentes do personagem + GetType().Name em cada um) e dois
        // GetField de reflexão por frame — alocação e GC contínuos, piores
        // ainda no IL2CPP Debug do APK atual. Agora addon, campos e método
        // Raise são resolvidos UMA vez por objeto de jogador e cacheados;
        // por frame resta só o GetValue do bool (boxing pequeno).
        private GameObject m_CachedPlayer;
        // Generation do spawn cacheado: respawn no mesmo GameObject não
        // troca a referência, mas avança o token — sem ele o cache (e o
        // pedido pendente) atravessaria a morte para a vida nova.
        private int m_CachedPlayerGeneration = int.MinValue;
        private Component m_CachedAddon;
        private AimController m_CachedAimController;
        private WeaponController m_CachedWeaponController;
        private float m_NextComponentResolveAt;
        private float m_NextAddonResolveAt;
        private bool m_WasObstructed;
        private FieldInfo m_AimingField;
        private FieldInfo m_EventField;
        private FieldInfo m_FreeLookSensitivityField;
        private FieldInfo m_AimSensitivityField;
        private object m_CachedAimEvent;
        private MethodInfo m_RaiseMethod;
        private readonly List<Component> m_ComponentScratch = new List<Component>();

        // Pedido da última borda do HudAimState ainda não aplicado ao
        // template (null = nenhum). Uma tentativa só: ou o Raise vira o
        // estado, ou é recusa e o HUD reverte — sem retry.
        private bool? m_PendingAiming;
        private float m_PendingUntil;
        private GameObject m_PendingPlayer;
        private int m_PendingPlayerGeneration = int.MinValue;
        // True enquanto NÓS revertemos o HudAimState numa recusa, para a
        // borda da reversão não virar um pedido novo (os outros
        // assinantes — botão, CameraDragArea — recebem normalmente).
        // Só a borda IGUAL ao alvo da reversão é nossa: um assinante
        // pode mudar o estado de novo dentro do dispatch da reversão
        // (HudAimState entrega a borda aninhada a todos ainda nessa
        // chamada) e essa borda oposta é explícita — engoli-la deixava
        // HUD e template divergentes sem pendente p/ reconciliar
        // (ex.: saída recusada revertendo p/ ADS, corte síncrono p/
        // hip no meio do dispatch, template preso em ADS com HUD em
        // hip até um toque novo ligar/desligar). ESTÁTICA, não da
        // instância: substituto que nasceu no meio do Raise recebe
        // a borda da reversão da instância destruída e, sem a
        // guarda global, ela virava pendente dele — pendente de
        // saída contra o hip já real, que desligaria um ADS de
        // mouse entrado antes do Update dele.
        private static bool s_RevertingHudState;
        private static bool s_RevertingToAiming;
        // Último estado do HUD que este integrador VIU (borda recebida,
        // inclusive a da própria reversão, ou o herdado no OnEnable).
        // Separa a borda de saída perdida no meio do dispatch (abaixo)
        // do ADS só do mouse, em que o HUD nunca ligou: sem ele, os
        // dois leem igual no OnDisable (HUD desligado, template
        // mirando, sem pendente).
        private bool m_LastHudAimingSeen;
        // Saída devida através de um disable/enable do integrador:
        // borda de saída com ele desativado não chega ao assinante, e
        // sem isto o template ficava em ADS com o HUD desligado para
        // sempre (OnEnable só re-pedia entrada). Só nasce de saída
        // pendente, de entrada pendente com o template já mirando, de
        // borda de saída perdida no meio do dispatch (disable antes do
        // handler, HUD já em hip e template em ADS) ou
        // de HUD mirando no OnDisable com o HUD desligando no
        // meio-tempo (inclusive disable no meio do Raise de entrada
        // aplicada, com o HUD desligando já desassinado, antes ou
        // depois do desfecho pós-Raise) — ADS só do
        // mouse (HUD desligado nos dois momentos) nunca gera dívida.
        // Vale só na mesma época (objeto+Generation) do disable:
        // morte/respawn no meio-tempo já saiu pelo ResetAimState e
        // aplicar a saída na vida nova ENTRARIA na mira (toggle).
        // ESTÁTICA, não da instância: o bootstrap recria companheiro
        // destruído no meio da cena (EnsureCompanions) e a dívida da
        // instância morria com ela — saída pendente (ou HUD mirando)
        // no destroy, HUD desligando sem integrador e a instância
        // nova nascendo com HUD em hip deixavam o ADS preso sem
        // dívida p/ consumir. O carimbo de época impede a dívida
        // estática de atravessar morte/respawn/sessão, e ela é
        // limpa em toda resolução de pedido (sync/recusa/sucesso) e
        // em toda borda de entrada, p/ dívida criada por clone
        // duplicado destruído não sair depois contra um ADS só do
        // mouse quando o integrador vigente desliga/religa.
        private static bool s_ExitOwedOnEnable;
        private static GameObject s_ExitOwedPlayer;
        private static int s_ExitOwedGeneration = int.MinValue;
        // Enabled em campo GERENCIADO, não isActiveAndEnabled: o
        // desfecho pós-Raise roda na instância que disparou mesmo
        // se um listener a destruiu no meio do Raise, e ler
        // propriedade nativa de objeto destruído lança
        // MissingReferenceException — antes de criar a dívida de
        // saída acima, que é justamente o que o destroy/recreate
        // precisa preservar (ADS preso com HUD em hip, sem dívida
        // p/ a instância nova consumir).
        private bool m_IsEnabled;
        // Raise nosso em voo (contador p/ Raise aninhado de outra
        // instância): OnEnable nesse intervalo NÃO cria pedido
        // herdado nem consome dívida na hora — o desfecho do
        // toggle ainda não é conhecido. Entrada recusada com
        // substituto (ou a mesma instância religada) nascendo no
        // meio do Raise virava pedido de entrada novo no OnEnable
        // dele e o Update seguinte repetia o Raise recusado
        // (fila fantasma de 1 frame: ADS entrando sozinho se a
        // recarga acabasse entre os frames); saída recusada com
        // substituto já ligado criava a dívida DEPOIS do OnEnable
        // dele, e ela só era consumida num próximo disable/enable
        // que talvez nunca viesse (ADS preso, botão invertido).
        // Quem nasce em voo entra na lista de sincronização
        // adiada e o desfecho pós-Raise a resolve com o estado
        // final: HUD revertido não re-pede, dívida criada no
        // desfecho vira pedido de saída do substituto já ligado,
        // pedido explícito de borda no meio do Raise é preservado.
        private static int s_RaiseInFlight;
        private bool m_EnableSyncDeferred;
        private static readonly List<HudAimIntegrator>
            s_DeferredEnableSyncs = new List<HudAimIntegrator>();
        private bool m_LoggedAddonMissing;
        private bool m_LoggedSensitivityFieldsMissing;

        /// <summary>Estado real de mira do ShooterAddon (para testes/logs).</summary>
        public static bool TemplateAiming { get; private set; }

        /// <summary>
        /// Arma obstruída agora, no hip ou no ADS (espelho do
        /// AimController.IsWeaponObstructed do jogador local; false sem
        /// jogador). É o mesmo estado que o card mostra como
        /// "Obstruída"; exposto para HUD/testes sem nova varredura.
        /// </summary>
        public static bool WeaponObstructed { get; private set; }

        private void OnEnable()
        {
            m_IsEnabled = true;
            HudAimState.AimingChanged -= OnHudAimingChanged;
            HudAimState.AimingChanged += OnHudAimingChanged;
            m_LastHudAimingSeen = HudAimState.Aiming;
            if (s_RaiseInFlight > 0)
            {
                // Nasceu/religou no meio do Raise de outra (ou
                // desta) instância: assina já (borda explícita
                // seguinte chega normal), mas o pedido herdado e o
                // consumo da dívida esperam o desfecho pós-Raise
                // (ver s_RaiseInFlight).
                if (!m_EnableSyncDeferred)
                {
                    m_EnableSyncDeferred = true;
                    s_DeferredEnableSyncs.Add(this);
                }
                return;
            }
            SyncInheritedStateOnEnable();
        }

        // Pedido herdado do OnEnable (ou da sincronização adiada
        // pós-Raise, com o estado final já conhecido).
        private void SyncInheritedStateOnEnable()
        {
            // Mira ligada herdada (borda ocorreu com o integrador
            // desativado): vira pedido de entrada com o mesmo teto e as
            // mesmas pré-checagens. Desligada não gera pedido de saída —
            // ADS do mouse/dispositivo não é combatido.
            if (HudAimState.Aiming)
            {
                ClearExitDebt();
                SetPending(true);
            }
            else if (s_ExitOwedOnEnable)
            {
                // Captura e limpa antes de consumir: a dívida é
                // estática e pode ter vindo de instância destruída;
                // consumida ou vencida por época, não fica p/ um
                // próximo enable sair contra ADS só do mouse.
                GameObject owedPlayer = s_ExitOwedPlayer;
                int owedGeneration = s_ExitOwedGeneration;
                ClearExitDebt();
                HudLocalPlayer.TryGetSnapshot(
                    out GameObject player, out int generation);
                // Mesma época do disable: a saída pedida (ou a borda
                // perdida com o integrador desligado) ainda é devida,
                // com o mesmo teto/pré-checagens de qualquer pedido.
                // Época trocou: o ResetAimState já resolveu; nada a
                // aplicar na vida nova.
                if (player != null && player == owedPlayer
                    && generation == owedGeneration)
                    SetPending(false);
            }
        }

        private void OnDisable()
        {
            m_IsEnabled = false;
            if (m_EnableSyncDeferred)
            {
                m_EnableSyncDeferred = false;
                RemoveDeferredEnableSync(this);
            }
            HudAimState.AimingChanged -= OnHudAimingChanged;
            // Dívida de saída (ver campo): captura ANTES de limpar o
            // pendente e os espelhos. Pedido pendente carrega a época
            // do próprio pedido; HUD mirando sem pendente usa a época
            // atual. Entrada pendente com template no hip não deve
            // nada (se o HUD seguir mirando, o OnEnable re-pede).
            if (m_PendingAiming.HasValue && !m_PendingAiming.Value)
            {
                s_ExitOwedOnEnable = true;
                s_ExitOwedPlayer = m_PendingPlayer;
                s_ExitOwedGeneration = m_PendingPlayerGeneration;
            }
            else if (m_PendingAiming.HasValue && ReadTemplateAiming())
            {
                // Entrada pendente, mas o template JÁ está mirando
                // (toggle de mouse/dispositivo chegou antes do nosso
                // Update, que sincronizaria sem Raise): o espelho
                // TemplateAiming ainda lê o hip do frame anterior e
                // a dívida não nascia — HUD desligando com o
                // integrador desativado perdia a borda de saída e o
                // ADS ficava preso com o HUD em hip. Dívida carimbada
                // com a época do próprio pedido; se o HUD seguir
                // mirando, o OnEnable a descarta e re-pede a entrada
                // (sincroniza sem toggle).
                s_ExitOwedOnEnable = true;
                s_ExitOwedPlayer = m_PendingPlayer;
                s_ExitOwedGeneration = m_PendingPlayerGeneration;
            }
            else if (HudAimState.Aiming)
            {
                // HUD mirando no disable já é envolvimento do HUD,
                // mesmo com o espelho/cache ainda sem refletir o ADS
                // real (addon não resolvido no spawn, toggle de
                // mouse neste frame): exigir TemplateAiming aqui
                // perdia a saída se o HUD desligasse com o
                // integrador desativado. Template no hip não sofre:
                // HUD seguindo mirando descarta a dívida no
                // OnEnable, e saída devida contra hip só sincroniza
                // sem Raise. ADS só do mouse (HUD desligado) segue
                // sem dívida.
                HudLocalPlayer.TryGetSnapshot(
                    out s_ExitOwedPlayer, out s_ExitOwedGeneration);
                s_ExitOwedOnEnable = s_ExitOwedPlayer != null;
            }
            else if (m_LastHudAimingSeen && !HudAimState.Aiming
                && ReadTemplateAiming())
            {
                // Borda de saída perdida no meio do dispatch: um
                // assinante anterior desativou o integrador antes de
                // o handler dele receber o hip — sem pendente e com o
                // HUD já desligado, nenhuma dívida nascia e o ADS
                // ficava preso com o HUD em hip (sensibilidade 1,0
                // mirando) até um toque novo ligar/desligar. O HUD
                // tinha ligado (visto), então não é ADS só do mouse.
                // Dívida só se o addon lido é do jogador atual: cache
                // de objeto velho mirando carimbaria a saída na vida
                // nova e o toggle ENTRARIA na mira.
                HudLocalPlayer.TryGetSnapshot(
                    out s_ExitOwedPlayer, out s_ExitOwedGeneration);
                s_ExitOwedOnEnable = s_ExitOwedPlayer != null
                    && s_ExitOwedPlayer == m_CachedPlayer;
            }
            // Sem integrador não há fila: pedido pendente morre aqui e
            // não ressuscita na reativação (o OnEnable só re-pede se o
            // HUD continuar mirando, que é o estado visível ao jogador).
            ClearPending();
            // Espelhos estáticos não sobrevivem ao dono: TemplateAiming
            // travado em true suprimiria o hip carry (HudHipCarryPose)
            // para sempre após um desligamento mirando.
            TemplateAiming = false;
            WeaponObstructed = false;
            m_WasObstructed = false;
        }

        private void OnHudAimingChanged(bool aiming)
        {
            // Antes da guarda: a borda da reversão também é estado
            // visto (recusa de entrada revertendo p/ hip não pode
            // deixar "mirando" velho p/ a dívida do OnDisable).
            m_LastHudAimingSeen = aiming;
            // Entrada explícita (ou reversão p/ ADS) encerra qualquer
            // dívida de saída anterior: quem manda agora é esta
            // borda, e a saída futura nasce da borda de hip dela.
            if (aiming) ClearExitDebt();
            if (s_RevertingHudState && aiming == s_RevertingToAiming)
                return;
            SetPending(aiming);
            Debug.Log($"[HudMobile][Mira] HudAimState.Aiming = {aiming}");
        }

        private void SetPending(bool aiming)
        {
            m_PendingAiming = aiming;
            m_PendingUntil = Time.unscaledTime + k_PendingTimeoutSeconds;
            // Snapshot atômico (objeto + Generation do mesmo Resolve):
            // o pedido só vale para esta época do jogador local.
            HudLocalPlayer.TryGetSnapshot(
                out m_PendingPlayer, out m_PendingPlayerGeneration);
            m_LoggedAddonMissing = false;
        }

        private void ClearPending()
        {
            m_PendingAiming = null;
            m_PendingPlayer = null;
            m_PendingPlayerGeneration = int.MinValue;
        }

        // Dívida de saída resolvida/vencida: limpa o carimbo junto,
        // p/ a dívida estática não reter o objeto da época velha nem
        // ser consumida por um enable futuro fora de contexto.
        private static void ClearExitDebt()
        {
            s_ExitOwedOnEnable = false;
            s_ExitOwedPlayer = null;
            s_ExitOwedGeneration = int.MinValue;
        }

        private static void RemoveDeferredEnableSync(
            HudAimIntegrator integrator)
        {
            // ReferenceEquals: igualdade do Unity confunde
            // instância destruída (fake-null) com null e clone
            // com o original não pode sair da lista no lugar dele.
            for (int i = s_DeferredEnableSyncs.Count - 1; i >= 0; i--)
                if (ReferenceEquals(s_DeferredEnableSyncs[i], integrator))
                    s_DeferredEnableSyncs.RemoveAt(i);
        }

        // Pedido explícito (borda) já registrado numa instância
        // que nasceu/religou no meio do Raise: a reversão da
        // recusa desta instância não pode apagá-lo via dispatch
        // (o handler dela sobrescreveria o pendente com a borda
        // da reversão) — quem manda é o toque novo, no Update
        // dela, com as mesmas pré-checagens.
        private static bool HasDeferredExplicitPending(bool aiming)
        {
            for (int i = 0; i < s_DeferredEnableSyncs.Count; i++)
            {
                var other = s_DeferredEnableSyncs[i];
                if (other.m_IsEnabled
                    && other.m_PendingAiming.HasValue
                    && other.m_PendingAiming.Value == aiming)
                    return true;
            }
            return false;
        }

        // Fim do Raise mais externo: resolve quem nasceu/religou
        // em voo com o estado FINAL (HUD já revertido na recusa,
        // dívida já criada no desfecho). Pedido explícito de
        // borda registrado no meio do Raise manda e a
        // sincronização herdada não o sobrescreve. O contador só
        // cai depois: OnEnable vindo de dispatch dentro da
        // própria sincronização ainda adia e entra neste loop.
        private static void FinishRaiseInFlight()
        {
            if (s_RaiseInFlight > 1)
            {
                s_RaiseInFlight--;
                return;
            }
            try
            {
                while (s_DeferredEnableSyncs.Count > 0)
                {
                    var integrator = s_DeferredEnableSyncs[0];
                    s_DeferredEnableSyncs.RemoveAt(0);
                    integrator.m_EnableSyncDeferred = false;
                    if (integrator.m_IsEnabled
                        && !integrator.m_PendingAiming.HasValue)
                        integrator.SyncInheritedStateOnEnable();
                }
            }
            finally
            {
                s_RaiseInFlight = 0;
            }
        }

        private void Update()
        {
            bool hudAiming = HudAimState.Aiming;

            // Pedido de outra época do jogador (morte/respawn no mesmo
            // GameObject, reconexão, jogador apareceu/sumiu): não
            // aplicar na vida nova — seria zoom fantasma de um toque
            // de outra vida. A Generation detecta o que a referência
            // do objeto não detecta; a recusa é imediata, sem esperar
            // um novo jogador aparecer. Reverte o HUD para o estado
            // real lido do addon cacheado quando ele ainda é deste
            // objeto (troca só de componente), senão para o hip do
            // spawn novo; mirar de novo é toque novo.
            HudLocalPlayer.TryGetSnapshot(
                out GameObject currentPlayer, out int currentGeneration);
            if (m_PendingAiming.HasValue
                && (currentGeneration != m_PendingPlayerGeneration
                    || (m_PendingPlayer != null
                        && currentPlayer != m_PendingPlayer)))
            {
                bool realAiming = currentPlayer != null
                    && currentPlayer == m_CachedPlayer
                    && ReadTemplateAiming();
                RefusePending(realAiming,
                    "jogador/época trocou antes do toggle");
                hudAiming = HudAimState.Aiming;
            }

            if (!TryGetAddon(currentPlayer, currentGeneration,
                    out bool templateAiming, out object aimEvent))
            {
                TemplateAiming = false;
                WeaponObstructed = false;
                m_WasObstructed = false;
                if (m_PendingAiming.HasValue)
                {
                    if (Time.unscaledTime > m_PendingUntil)
                    {
                        // Addon nunca resolveu dentro do teto: recusa,
                        // não fila eterna esperando spawn.
                        RefusePending(false,
                            "ShooterAddon/onAimToggled não encontrado");
                    }
                    else if (!m_LoggedAddonMissing)
                    {
                        m_LoggedAddonMissing = true;
                        Debug.LogWarning("[HudMobile][Mira] ShooterAddon/onAimToggled não " +
                                         "encontrado no jogador local; aguardando resolução.");
                    }
                }
                return;
            }
            TemplateAiming = templateAiming;

            // Obstrução avaliada nos dois modos (hip e ADS): a fonte é o
            // AimController, alimentado pelo ModularWeapon armado/equipado
            // também fora da mira. Sem AimController resolvido, fail-open
            // (não barra a mira por componente faltando; o template segue
            // mandando, como antes desta frente).
            bool obstructed = m_CachedAimController != null
                && m_CachedAimController.IsWeaponObstructed;
            WeaponObstructed = obstructed;
            if (obstructed != m_WasObstructed)
            {
                m_WasObstructed = obstructed;
                Debug.Log($"[HudMobile][Mira] arma " +
                          $"{(obstructed ? "OBSTRUÍDA" : "desobstruída")} " +
                          $"({(templateAiming ? "ADS" : "hip")})");
            }

            // Canônico na fonte também fora do nosso toggle: mutação
            // externa dos campos (inspector/prefab tardio/outro sistema)
            // não pode vazar para o toggle de mouse/dispositivo nem
            // para o ResetAimState de morte/respawn, que leem os campos
            // sem passar por aqui — inclusive um toggle de mouse no
            // mesmo frame da mutação, que um throttle de 0,5 s deixava
            // passar com o valor divergente já imposto na câmera.
            // Todo frame: duas leituras de float via reflexão (mesma
            // ordem de custo do GetValue do m_IsAiming acima), escrita
            // só se divergir.
            EnforceCanonicalSensitivityFields();

            if (!m_PendingAiming.HasValue) return;
            bool desiredAiming = m_PendingAiming.Value;

            // HUD mudou por fora sem passar pela borda assinada (ex.:
            // teto anti-ping-pong do HudAimState reteve a entrega da
            // borda final): o pedido velho não manda mais que o
            // estado atual, mas só limpar a fila deixava HUD e
            // template divergentes sem pendente p/ reconciliar
            // (HUD em hip, ADS preso). Adota o estado vigente como
            // pedido novo — é o estado explícito final, não retry
            // do velho — e o próximo Update aplica/recusa com as
            // mesmas pré-checagens. ANTES do sync abaixo: template
            // igual ao pedido VELHO não é sincronia se o HUD já
            // está no estado oposto.
            if (hudAiming != desiredAiming)
            {
                SetPending(hudAiming);
                return;
            }
            // Já sincronizado (toggle do mouse chegou antes, borda
            // repetida, reversão de outro caminho): nada a disparar —
            // Raise aqui DESLIGARIA a mira que já está certa.
            if (templateAiming == desiredAiming)
            {
                // Resolvido sem toggle: dívida estática de clone/
                // instância anterior não sobrevive p/ sair depois
                // contra um ADS só do mouse.
                ClearPending();
                ClearExitDebt();
                return;
            }

            // PRÉ-CHECAGENS DE RECUSA (sem disparar o evento, sem fila):
            // entrada obstruída/desarmada e toggle durante a recarga —
            // nos dois sentidos, igual ao template — revertem o HUD para
            // o estado real na hora. Sair obstruído NÃO cai aqui; já
            // mirando obstruído/recarregando sem toggle também não: o
            // tiro mirando segue intacto.
            if (desiredAiming && !AimStillAllowed())
            {
                // Menu/mochila/personalização/punho/slot/morto: o
                // template não barra entrada nesses contextos (só o
                // input é suprimido) e o watchdog do AimButton
                // desligaria o HUD no frame seguinte, deixando ADS
                // preso com a saída recusada na recarga e sem fila.
                RefusePending(templateAiming, "fora de contexto de mira");
                return;
            }
            if (desiredAiming && obstructed)
            {
                RefusePending(templateAiming, "arma obstruída");
                return;
            }
            if (desiredAiming && m_CachedWeaponController != null
                && m_CachedWeaponController.IsUnequipped)
            {
                RefusePending(templateAiming, "desarmado");
                return;
            }
            if (IsReloading())
            {
                RefusePending(templateAiming, "recarregando");
                return;
            }

            if (m_RaiseMethod == null)
            {
                // Evento sem Raise resolvível é addon quebrado, não
                // espera: recusa em vez de segurar o pedido.
                RefusePending(templateAiming, "onAimToggled sem Raise");
                return;
            }

            // Sensibilidade canônica na fonte, imediatamente antes do
            // toggle: o HandleAimToggled lê estes campos e impõe na
            // câmera de forma síncrona (ADS 0,5 / hip 1,0 na saída).
            EnforceCanonicalSensitivityFields();

            // Única tentativa deste pedido (mesmo caminho do clique
            // direito). O pedido é consumido ANTES do Raise: se um
            // listener lançar exceção (inclusive depois de já ter
            // virado o estado), o pendente não sobrevive para o
            // próximo Update repetir o Raise — retry aqui alternaria
            // a mira de volta ou viraria fila fantasma de exceção.
            // O Raise é síncrono: reler o estado real logo depois
            // separa sucesso de recusa sem retry nenhum.
            // Época do pedido capturada antes de consumi-lo: se um
            // listener desativar o integrador no meio do Raise e o
            // HUD desligar depois da desassinatura, a dívida de
            // saída abaixo precisa do carimbo DESTA época — snapshot
            // novo poderia carimbar a vida seguinte se morte/respawn
            // também cair dentro do Raise.
            GameObject pendingPlayer = m_PendingPlayer;
            int pendingGeneration = m_PendingPlayerGeneration;
            ClearPending();
            string raiseFailure = null;
            // Em voo da invocação até o desfecho resolvido: quem
            // nascer/religar no meio adia a sincronização herdada
            // (ver s_RaiseInFlight) e o finally a resolve com o
            // estado final mesmo se o desfecho lançar — contador
            // vazado adiaria todo OnEnable futuro para sempre.
            s_RaiseInFlight++;
            try
            {
                try
                {
                    m_RaiseMethod.Invoke(aimEvent, null);
                }
                catch (Exception e)
                {
                    // TargetInvocationException embrulha a falha do
                    // listener; o estado real relido no desfecho
                    // decide se foi sucesso apesar dela ou recusa
                    // com reversão do HUD.
                    raiseFailure = (e.InnerException ?? e).Message;
                }
                HandleRaiseOutcome(desiredAiming, pendingPlayer,
                    pendingGeneration, raiseFailure);
            }
            finally
            {
                FinishRaiseInFlight();
            }
        }

        // Desfecho do Raise síncrono, na instância que disparou —
        // inclusive destruída no meio dele: só campos gerenciados
        // e estáticos aqui, nenhuma propriedade nativa do objeto
        // (m_IsEnabled, não isActiveAndEnabled).
        private void HandleRaiseOutcome(bool desiredAiming,
            GameObject pendingPlayer, int pendingGeneration,
            string raiseFailure)
        {
            bool afterAiming = ReadTemplateAiming();
            HudLocalPlayer.TryGetSnapshot(
                out GameObject playerAfterRaise, out _);
            if (playerAfterRaise != m_CachedPlayer)
            {
                // Objeto do jogador trocou (respawn/reconexão com
                // GameObject novo, ou sumiu) DENTRO do Raise: o
                // afterAiming acima é do addon do objeto velho, não
                // do template atual. Declarar sucesso aqui deixava o
                // HUD mirando com o jogador novo no hip e nenhum
                // pendente para reconciliar (watchdog não desliga em
                // contexto válido); com disable no meio, o OnEnable
                // ainda re-pediria a entrada carimbada na vida nova.
                // É a mesma recusa de época do início do Update:
                // HUD volta ao hip do spawn, dívida da época velha
                // morre, espelhos zeram até a re-resolução do próximo
                // frame e mirar de novo é toque novo. Pedido novo
                // reentrante é preservado pelo RefusePending. Mesmo
                // objeto com Generation nova não cai aqui: o addon
                // cacheado é o atual e a leitura pós-Raise é real
                // (ResetAimState inclusive).
                ClearExitDebt();
                TemplateAiming = false;
                WeaponObstructed = false;
                m_WasObstructed = false;
                // Pedido explícito de entrada já registrado no
                // substituto que nasceu em voo (carimbado na época
                // nova) manda: reverter o HUD aqui o apagaria via
                // dispatch. Sem ele, recusa de época como sempre.
                if (!(HudAimState.Aiming
                        && HasDeferredExplicitPending(true)))
                    RefusePending(false,
                        "jogador trocou durante o Raise", desiredAiming);
                return;
            }
            if (!m_IsEnabled)
            {
                // Listener desativou/destruiu o integrador no meio
                // do Raise: o OnDisable já limpou pendente/espelhos
                // e desassinou — não ressuscitar TemplateAiming.
                // Template mirando com o HUD já desligado vira
                // dívida de saída da época do pedido, senão o ADS
                // ficava preso com o HUD em hip; se um substituto
                // já nasceu em voo, a sincronização adiada consome
                // a dívida no fim deste Raise, sem esperar um
                // próximo disable/enable. Vale também para a
                // ENTRADA aplicada neste Raise: listener que
                // desativa o integrador e só depois desliga o HUD
                // (menu/mochila/punho reagindo ao
                // onAimingStateChanged) faz a borda de saída cair
                // já desassinada, e exigir desiredAiming == false
                // aqui perdia essa saída. Template mirando com o
                // HUD AINDA mirando também vira dívida (condicional,
                // igual ao branch HudAimState.Aiming do OnDisable):
                // entrada aplicada com disable no meio do Raise e
                // HUD desligando só DEPOIS do desfecho, já
                // desassinado, perdia a borda de saída — limpar a
                // dívida no sucesso aqui (como no caminho ligado,
                // onde a borda chega ao assinante) apagava a que o
                // próprio OnDisable criou e o ADS ficava preso com
                // o HUD em hip no re-enable. Idem saída recusada
                // com o HUD religando dentro do Raise. HUD seguindo
                // mirando no re-enable descarta a dívida e re-pede
                // a entrada (SyncInheritedStateOnEnable); substituto
                // em voo a consome/limpa na sincronização adiada ou
                // na resolução do pedido explícito dele. Entrada
                // RECUSADA com o HUD ainda mirando reverte o HUD
                // para o hip real já aqui: deixar p/ o OnEnable do
                // substituto re-pedir a entrada repetia o Raise
                // recusado no frame seguinte (fila fantasma).
                if (afterAiming)
                {
                    s_ExitOwedPlayer = pendingPlayer;
                    s_ExitOwedGeneration = pendingGeneration;
                    s_ExitOwedOnEnable = s_ExitOwedPlayer != null;
                }
                else if (afterAiming != desiredAiming
                    && HudAimState.Aiming == desiredAiming
                    && !HasDeferredExplicitPending(desiredAiming))
                {
                    RefusePending(afterAiming,
                        raiseFailure != null
                            ? $"onAimToggled lançou exceção: {raiseFailure}"
                            : "template recusou o toggle",
                        desiredAiming);
                }
                else if (afterAiming == desiredAiming)
                {
                    ClearExitDebt();
                }
                Debug.Log($"[HudMobile][Mira] onAimToggled com integrador " +
                          $"desativado no meio do Raise: pedido={desiredAiming} " +
                          $"real={afterAiming}.");
                return;
            }
            TemplateAiming = afterAiming;
            if (afterAiming == desiredAiming)
            {
                // Toggle aplicado resolve também qualquer dívida
                // estática anterior (clone/instância destruída).
                ClearExitDebt();
                Debug.Log($"[HudMobile][Mira] onAimToggled aplicado -> mirar={desiredAiming} " +
                          $"(sensibilidade {(desiredAiming ? k_AdsLookSensitivity : k_HipLookSensitivity):0.0})" +
                          $"{(raiseFailure != null ? $" (listener lançou: {raiseFailure})" : "")}");
            }
            else if (HasDeferredExplicitPending(desiredAiming))
            {
                // Toque novo explícito já registrado no substituto
                // que nasceu em voo: reverter o HUD aqui o
                // apagaria via dispatch; quem manda é ele.
                EnforceCanonicalSensitivityFields();
                Debug.Log($"[HudMobile][Mira] toggle de mira recusado: " +
                          $"pedido={desiredAiming} real={afterAiming}; " +
                          $"pedido explícito do substituto preservado.");
            }
            else
            {
                // Template recusou (morto, recarga do animator, listener
                // ainda não registrado no spawn...) ou o Raise quebrou
                // antes de virar: reverte o HUD para o estado real e
                // encerra — nada de tentar de novo sozinho quando a
                // condição passar.
                RefusePending(afterAiming,
                    raiseFailure != null
                        ? $"onAimToggled lançou exceção: {raiseFailure}"
                        : "template recusou o toggle",
                    desiredAiming);
            }
        }

        /// <summary>
        /// Encerra o pedido pendente como recusa: limpa a fila e volta o
        /// HudAimState para o estado real do template, para botão, card
        /// e sensibilidade concordarem com a câmera. A borda da reversão
        /// não gera pedido novo aqui (s_RevertingHudState), mas chega
        /// aos demais assinantes normalmente.
        /// </summary>
        private void RefusePending(bool templateAiming, string reason,
            bool? desiredOverride = null)
        {
            // desiredOverride: caminho pós-Raise, em que o pedido já foi
            // consumido antes da tentativa única (ver Update).
            bool desiredAiming = desiredOverride
                ?? m_PendingAiming ?? HudAimState.Aiming;
            // Recusa encerra o pedido sem fila — inclusive a dívida
            // estática anterior: ela não pode ressuscitar a saída
            // recusada num enable futuro (seria a fila fantasma que
            // a recusa existe p/ evitar). Pedido novo reentrante,
            // abaixo, carrega a si mesmo e recria a dívida no
            // OnDisable se o integrador cair antes do Update.
            ClearExitDebt();
            if (desiredOverride.HasValue && m_PendingAiming.HasValue)
            {
                // Pedido NOVO nasceu durante o Raise (borda reentrante
                // de um listener): ele é mais novo que esta recusa —
                // limpar a fila ou reverter o HUD aqui apagaria o
                // toque e deixaria botão/câmera divergentes. Quem
                // manda é o pedido novo, no próximo Update, com as
                // mesmas pré-checagens (sem fila fantasma: é borda
                // explícita, não retry desta).
                EnforceCanonicalSensitivityFields();
                Debug.Log($"[HudMobile][Mira] toggle de mira recusado ({reason}): " +
                          $"pedido={desiredAiming} real={templateAiming}; " +
                          $"pedido novo reentrante preservado.");
                return;
            }
            ClearPending();
            // Recusa não dispara toggle, mas a fonte segue canônica:
            // campo divergente não fica esperando o próximo toggle de
            // mouse/ResetAimState para vazar. No-op sem addon cacheado.
            EnforceCanonicalSensitivityFields();
            // Saída recusada em contexto forçado (menu/pause, slot sem
            // arma, morto/sem jogador): NÃO reverter para ADS — o
            // watchdog do AimButton desligaria de novo no frame
            // seguinte e os dois brigariam (flip-flop de estado e de
            // sensibilidade) até a recarga acabar. O HUD fica desligado,
            // sem fila: quem sai do ADS é o ResetAimState do template
            // (morte/respawn) ou um toque novo já sincronizado. Em
            // gameplay normal (toque de saída do jogador) reverte para
            // ADS, que é o estado real.
            bool forcedExitContext = !desiredAiming && templateAiming
                && !AimStillAllowed();
            if (!forcedExitContext
                && HudAimState.Aiming != templateAiming)
            {
                // Guarda global com restauração: recusa aninhada
                // no dispatch desta reversão não apaga a guarda da
                // reversão externa ao terminar.
                bool wasReverting = s_RevertingHudState;
                bool wasRevertingTo = s_RevertingToAiming;
                s_RevertingHudState = true;
                s_RevertingToAiming = templateAiming;
                try
                {
                    HudAimState.SetAiming(templateAiming);
                }
                finally
                {
                    s_RevertingHudState = wasReverting;
                    s_RevertingToAiming = wasRevertingTo;
                }
            }
            Debug.Log($"[HudMobile][Mira] toggle de mira recusado ({reason}): " +
                      $"pedido={desiredAiming} real={templateAiming}; segue no " +
                      $"{(templateAiming ? "ADS" : "hip")}, sem fila" +
                      $"{(forcedExitContext ? " (HUD desligado por contexto forçado)" : "")}.");
        }

        /// <summary>
        /// Espelho COMPLETO do CanAimNow do AimButton (gameplay
        /// liberado sem mochila/personalização, armado no card —
        /// pin da rodada E estado vivo, p/ a janela punho-com-slot-3 —
        /// slot de arma, jogador local vivo): decide a recusa de
        /// entrada fora de contexto e se a reversão de uma saída
        /// recusada brigaria com o watchdog dele. Espelho parcial
        /// (sem punho/mochila/personalização) fazia flip-flop todo
        /// frame durante a recarga: reversão p/ ADS aqui, watchdog
        /// desligando no LateUpdate, saída recusada de novo — com a
        /// sensibilidade alternando 0,5/1,0 a cada borda e a saída
        /// aplicando sozinha ao fim da recarga (fila fantasma via
        /// watchdog). O watchdog roda em Update+LateUpdate mesmo com
        /// mochila/personalização abertos; botão inoperável não é
        /// componente desativado.
        /// </summary>
        private static bool AimStillAllowed()
        {
            if (!GameManager.IsGameplayInputAllowed) return false;
            if (HudCustomizeScreen.IsOpen) return false;
            if (IsBackpackOpen()) return false;
            if (!WeaponCardState.IsArmed
                || !WeaponCardState.LatestSnapshot.IsArmed) return false;
            if (HudInputBridge.SelectedSlot != 3) return false;
            if (!HudLocalPlayer.Exists) return false;
            var localState = HudLocalPlayer.State;
            if (localState != null && !localState.IsActive) return false;
            HudLocalPlayer.GetHealth(out float health, out float maxHealth);
            return !(maxHealth > 0f && health <= 0f);
        }

        // Sem fachada estática da mochila: busca só nos caminhos
        // raros que chamam AimStillAllowed (tentativa de entrada e
        // recusa de saída), nunca por frame — sem cache p/ não
        // prender controlador de cena anterior.
        private static bool IsBackpackOpen()
        {
            var backpack = FindFirstObjectByType<BackpackController>(
                FindObjectsInactive.Include);
            return backpack != null && backpack.IsOpen;
        }

        private bool IsReloading()
        {
            var weapon = m_CachedWeaponController != null
                ? m_CachedWeaponController.CurrentWeapon
                : null;
            return weapon != null
                && weapon.GetCurrentState() == WeaponState.Reloading;
        }

        private bool ReadTemplateAiming()
        {
            return m_CachedAddon != null && m_AimingField != null
                && m_AimingField.GetValue(m_CachedAddon) is bool b && b;
        }

        /// <summary>
        /// Força freeLookSensitivity = 1,0 e aimSensitivity = 0,5 no
        /// addon cacheado. Só escreve quando diverge (duas leituras
        /// de float via reflexão por chamada; chamado todo frame com
        /// o addon resolvido). Campo ausente (template mudou) é fail-open com
        /// log único: o toggle segue, e o CameraDragArea continua
        /// impondo o canônico na câmera todo frame.
        /// </summary>
        private void EnforceCanonicalSensitivityFields()
        {
            if (m_CachedAddon == null) return;
            if (m_FreeLookSensitivityField == null
                || m_AimSensitivityField == null)
            {
                if (!m_LoggedSensitivityFieldsMissing)
                {
                    m_LoggedSensitivityFieldsMissing = true;
                    Debug.LogWarning("[HudMobile][Mira] campos de sensibilidade do " +
                                     "ShooterAddon não encontrados; canônico só na câmera.");
                }
                return;
            }
            if (m_FreeLookSensitivityField.GetValue(m_CachedAddon) is float hip
                && hip != k_HipLookSensitivity)
                m_FreeLookSensitivityField.SetValue(
                    m_CachedAddon, k_HipLookSensitivity);
            if (m_AimSensitivityField.GetValue(m_CachedAddon) is float ads
                && ads != k_AdsLookSensitivity)
                m_AimSensitivityField.SetValue(
                    m_CachedAddon, k_AdsLookSensitivity);
        }

        private bool TryGetAddon(GameObject player, int generation,
            out bool isAiming, out object aimEvent)
        {
            isAiming = false;
            aimEvent = null;
            if (player == null)
            {
                m_CachedPlayer = null;
                m_CachedPlayerGeneration = generation;
                m_CachedAddon = null;
                m_CachedAimController = null;
                m_CachedWeaponController = null;
                m_CachedAimEvent = null;
                return false;
            }
            // Re-resolve só quando o objeto OU a época do jogador troca
            // (spawn/respawn — inclusive no mesmo GameObject —/
            // reconexão) ou o addon cacheado foi destruído. Na troca de
            // época a re-resolução também reimpõe a sensibilidade
            // canônica na fonte já no respawn, sem esperar o próximo
            // frame nem o primeiro toggle. Se a resolução falhar
            // (addon ainda não montado), tenta de novo no próximo
            // frame — mesmo comportamento de antes, sem custo no
            // caminho bom.
            // Addon ausente sem pedido pendente: não varrer a
            // hierarquia inteira todo frame para sempre (prefab sem
            // ShooterAddon / spawn longo) — 2 tentativas/s bastam p/
            // os espelhos; com pedido pendente varre todo frame até
            // o teto de 2 s, p/ o toque no spawn não esperar throttle.
            if (player == m_CachedPlayer
                && generation == m_CachedPlayerGeneration
                && m_CachedAddon == null
                && !m_PendingAiming.HasValue
                && Time.unscaledTime < m_NextAddonResolveAt)
                return false;
            if (player != m_CachedPlayer
                || generation != m_CachedPlayerGeneration
                || m_CachedAddon == null
                || m_CachedAimEvent == null)
            {
                bool generationChanged =
                    generation != m_CachedPlayerGeneration;
                m_CachedPlayer = player;
                m_CachedPlayerGeneration = generation;
                // Throttles da época anterior não atrasam a nova: sem
                // isto, AimController montado logo após o respawn só
                // seria resolvido até 0,5 s depois e um toque nesse
                // intervalo furaria a recusa por obstrução.
                m_NextComponentResolveAt = 0f;
                if (generationChanged) m_WasObstructed = false;
                m_CachedAddon = null;
                m_CachedAimController = null;
                m_CachedWeaponController = null;
                m_CachedAimEvent = null;
                m_RaiseMethod = null;
                m_FreeLookSensitivityField = null;
                m_AimSensitivityField = null;
                m_LoggedSensitivityFieldsMissing = false;
                m_ComponentScratch.Clear();
                player.GetComponentsInChildren(true, m_ComponentScratch);
                foreach (var c in m_ComponentScratch)
                {
                    if (c == null) continue;
                    if (m_CachedAddon == null
                        && c.GetType().Name == "ShooterAddon")
                        m_CachedAddon = c;
                    // Mesmo AimController que o WeaponController consulta
                    // nas guardas de troca (obstrução hip+ADS).
                    if (m_CachedAimController == null
                        && c is AimController aimController)
                        m_CachedAimController = aimController;
                    // WeaponController p/ pré-checagem de recarga/desarmado
                    // (mesma fonte que o HandleAimToggled consulta).
                    if (m_CachedWeaponController == null
                        && c is WeaponController weaponController)
                        m_CachedWeaponController = weaponController;
                    if (m_CachedAddon != null
                        && m_CachedAimController != null
                        && m_CachedWeaponController != null)
                        break;
                }
                m_ComponentScratch.Clear();
                if (m_CachedAddon == null)
                {
                    m_NextAddonResolveAt = Time.unscaledTime + 0.5f;
                    return false;
                }
                var t = m_CachedAddon.GetType();
                m_AimingField = t.GetField("m_IsAiming",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                m_EventField = t.GetField("onAimToggled",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                m_FreeLookSensitivityField = t.GetField("freeLookSensitivity",
                    BindingFlags.Public | BindingFlags.Instance);
                m_AimSensitivityField = t.GetField("aimSensitivity",
                    BindingFlags.Public | BindingFlags.Instance);
                if (m_AimingField == null || m_EventField == null)
                {
                    m_CachedAddon = null;
                    m_NextAddonResolveAt = Time.unscaledTime + 0.5f;
                    return false;
                }
                m_CachedAimEvent = m_EventField.GetValue(m_CachedAddon);
                if (m_CachedAimEvent == null)
                {
                    m_CachedAddon = null;
                    m_NextAddonResolveAt = Time.unscaledTime + 0.5f;
                    return false;
                }
                m_RaiseMethod = m_CachedAimEvent.GetType()
                    .GetMethod("Raise", Type.EmptyTypes);
                // Canônico já na resolução: toggle pelo mouse/dispositivo
                // e ResetAimState de morte/respawn também leem estes
                // campos, não só o nosso Raise.
                EnforceCanonicalSensitivityFields();
            }
            // AimController/WeaponController podem montar depois do addon
            // já cacheado (spawn fora de ordem): re-resolve com throttle
            // em vez de varrer a hierarquia todo frame ou ficar sem
            // obstrução/recarga para sempre. Exceção: com pedido de
            // toggle pendente e controller faltando, resolve JÁ neste
            // frame (uma varredura no frame do toque) — esperar o
            // throttle deixaria a pré-checagem de obstrução fail-open
            // e o ADS entraria obstruído, recusa que o template não
            // faz por nós.
            if ((m_CachedAimController == null
                    || m_CachedWeaponController == null)
                && (m_PendingAiming.HasValue
                    || Time.unscaledTime >= m_NextComponentResolveAt))
            {
                m_NextComponentResolveAt = Time.unscaledTime + 0.5f;
                if (m_CachedAimController == null)
                    m_CachedAimController =
                        player.GetComponentInChildren<AimController>(true);
                if (m_CachedWeaponController == null)
                    m_CachedWeaponController =
                        player.GetComponentInChildren<WeaponController>(true);
            }
            isAiming = ReadTemplateAiming();
            aimEvent = m_CachedAimEvent;
            return true;
        }
    }
}
