using System;
using System.Collections.Generic;
using UnityEngine;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// FRENTE 4 — Contrato do estado de mira (fase 2, COORDENACAO2.md).
    ///
    /// Quem ESCREVE: o botão de mira do HUD (<see cref="AimButton"/>, toque
    /// alterna liga/desliga) e, se precisar, a integração para forçar o
    /// desligamento (ex.: morte/despawn) via <see cref="SetAiming"/>/<see cref="Reset"/>.
    /// Quem LÊ: a Frente 8 (integração), que injeta o estado no template —
    /// zoom/FOV da câmera ou modo de mira equivalente — SEM tocar em arma,
    /// esqueleto ou animações. Esta classe não conhece câmera nem template:
    /// é só o estado + o evento de mudança.
    ///
    /// Semântica: mirar é ALTERNADO (toggle), não segurar. No celular o
    /// polegar direito precisa ficar livre para atirar e arrastar a câmera
    /// enquanto mira (multitoque: joystick + câmera + atirar + mira ao mesmo
    /// tempo); segurar-para-mirar ocuparia esse polegar e quebraria o
    /// conjunto. Um toque liga, outro toque desliga. O botão também desliga
    /// sozinho ao trocar para um slot sem arma (SelectedSlot != 3) ou ao ser
    /// eliminado — ver AimButton.
    ///
    /// ENTRAR na mira desliga o correr alternado (Frente Mirar Cancela
    /// Corrida): mesma regra do atirar (CoreInputHandler.
    /// CancelSprintOnFireOrJoystick) e do agachar (ActionButton) — última
    /// ação explícita vence. Sem isto, sprint esquecido ligado + tocar
    /// mirar fazia o personagem sair correndo para a frente mirando a
    /// 6,8 m/s (corrida automática do toggle), sem o jogador pedir
    /// movimento. É só a borda de entrada: sair da mira NÃO religa o
    /// correr (tocar correr de novo), e nenhuma penalidade de velocidade
    /// ADS é aplicada aqui — andando mirando segue a velocidade normal
    /// de andar (tuning de ADS é decisão pendente, não desta frente).
    ///
    /// ATENÇÃO ASSEMBLY (para a Frente 8): esta classe vive em
    /// Assets/HUDMobile/Crosshair/, ou seja, no Assembly-CSharp — o mesmo do
    /// restante do HUD (HudTheme, HudLocalPlayer, Core/). Ela NÃO é visível
    /// de dentro dos asmdefs do template (Blocks.Gameplay.Core), pelo mesmo
    /// motivo que o HudInputBridge precisou da assembly própria
    /// Origem.HudMobile.Bridge. Portanto a Frente 8 deve consumir este
    /// contrato a partir de código do HUD (Assets/HUDMobile/Core/, que é
    /// Assembly-CSharp e enxerga o template) chamando a API pública do
    /// template/câmera, OU espelhar o estado para o HudInputBridge na pasta
    /// dela se o patch precisar morar dentro do CoreInputHandler. Não
    /// referenciar HudAimState de dentro de Blocks.Gameplay.Core: não compila.
    ///
    /// Uso esperado pela Frente 8:
    ///   HudAimState.AimingChanged += aiming => { /* zoom/FOV/modo mira */ };
    ///   bool mirandoAgora = HudAimState.Aiming; // estado corrente, a qualquer momento
    /// O evento só dispara em MUDANÇA real (SetAiming com o mesmo valor é
    /// no-op silencioso), sempre na thread principal (quem escreve é o toque
    /// na UI / Update). Quem assina deve desassinar ao ser destruído
    /// (HudAimState.AimingChanged -= handler) para não vazar assinatura
    /// entre cenas/sessões.
    ///
    /// Publicação SÍNCRONA e IDEMPOTENTE (SetAiming/Reset): Aiming e o
    /// espelho HudInputBridge.AimingHeld mudam no ato da chamada e os
    /// assinantes recebem o valor ANTES de a chamada retornar — também
    /// reentrante, de dentro de um handler. Reset no meio do dispatch
    /// de entrada no ADS (morte/menu/troca de arma/punho) entrega o
    /// hip (false) a TODOS ainda dentro do próprio Reset, sem esperar
    /// o loop da chamada externa desenrolar: ao retornar, integrador,
    /// botão e CameraDragArea (sensibilidade hip 1,0, não mais ADS
    /// 0,5) já viram o desligamento, e código do chamador logo após o
    /// Reset não consome look nem age sob sensibilidade/estado de ADS
    /// velho. Quem ainda não tinha recebido o valor superado nunca o
    /// vê (só o corrente); quem já tinha recebe o novo em seguida —
    /// ninguém recebe valor antigo DEPOIS do novo. Repetir o mesmo
    /// valor não redispara borda já entregue (só ressincroniza o
    /// espelho, caso algum reset externo o tenha zerado); se a entrega
    /// desse valor ainda estiver pendente (Reset repetido dentro do
    /// próprio dispatch do hip), a repetição DRENA os assinantes que
    /// faltam antes de retornar, sem reentregar a quem já viu — cursor
    /// de rodada compartilhado, não recursão por assinante. Ping-pong
    /// de assinante alternando a mira a cada entrega é contido por
    /// teto de profundidade+rodadas+entregas em Dispatch — o de
    /// entregas porque assinante que assina clone a cada entrega
    /// dobrava o conjunto por rodada e as rodadas sozinhas não
    /// limitavam o trabalho de um toque (estado e espelho
    /// finais valem mesmo no teto, e repetir SetAiming/Reset depois
    /// entrega o valor final a todos). Rodada nova NÃO recomeça
    /// cegamente do primeiro assinante: ordena as épocas pela
    /// geração da última entrega de cada uma (mais atrasada
    /// primeiro, ordem de assinatura no empate), senão quem
    /// alterna/reverte a mira no início da lista substituía a
    /// rodada antes da vez dos seguintes a cada geração e eles
    /// nunca recebiam valor algum — nem o hip do Reset de
    /// recuperação pós-teto, consumido pelo mesmo ping-pong
    /// recomeçando do início (câmera/integrador presos no ADS
    /// com o HUD em hip). Com o atraso primeiro, o assinante
    /// tardio recebe já a geração seguinte e o Reset drena
    /// nele antes de o ping-pong consumir a concessão. Assinante NOVO no meio do
    /// dispatch (handler reabilita componente que assina no OnEnable)
    /// também recebe o valor vigente antes de a chamada retornar —
    /// rodada suplementar só p/ quem entrou depois do snapshot, sem
    /// reentregar a quem já viu; sem isto ele só saberia do hip/ADS
    /// se relesse Aiming por conta própria. Vale também p/ o MESMO
    /// handler desassinado e REassinado no meio do dispatch depois
    /// de já ter recebido (disable+enable do integrador durante o
    /// hip: o OnDisable limpa o pedido pendente e o OnEnable só
    /// re-pede ADS, nunca o hip): cada assinatura é uma época com
    /// identidade própria (evento com acessores próprios, abaixo),
    /// então a época nova é novata e recebe o valor vigente, em vez
    /// de a igualdade de delegate confundir as duas épocas e pular
    /// a entrega. Exceção de assinante é
    /// contida e logada aqui: não priva os demais da borda nem vaza
    /// para o chamador — um Reset de morte/menu/troca de arma não
    /// pode abortar os passos seguintes do chamador (slot do punho,
    /// esconder arma, reset da ponte) por causa de um handler
    /// quebrado. Idem falha do log, da escrita do espelho ou da
    /// própria infraestrutura de entrega (snapshot/lista de
    /// novatos): contida aqui, nunca aborta a entrega aos demais
    /// nem faz Reset lançar (a geração
    /// é publicada ANTES do espelho, então nem uma falha dele perde
    /// a pendência — repetir SetAiming/Reset ressincroniza o espelho
    /// e drena a entrega). As duas escritas do espelho (AimingHeld
    /// e o cancelar-correr) são tentadas de forma independente:
    /// falha de uma não pula a outra. Depois do teto anti-ping-pong,
    /// uma chamada explícita nova ainda dentro da cascata (o Reset
    /// de morte que um handler faz após a chamada aninhada voltar)
    /// ganha rodadas de recuperação p/ drenar o valor final ainda
    /// dentro da cascata (antes de a chamada mais externa retornar;
    /// no teto de profundidade, quem drena é o frame ancestral ao
    /// desenrolar); sem isto ela quebrava no mesmo teto e o hip só
    /// chegava numa repetição futura fora da cascata. A recuperação
    /// vem em concessões, não uma só de uso único: um ping-pong
    /// explícito que consuma a primeira não deixa o Reset legítimo
    /// seguinte sem orçamento. O total por cascata segue limitado
    /// (teto + teto de recuperação, profundidade idem). Vale também
    /// p/ o Reset explícito vindo do espelho/log já fora do loop
    /// de Dispatch (finally: profundidade 0, mas ainda dentro da
    /// cascata): exigir profundidade > 0 p/ a concessão negava o
    /// orçamento justo a ele e o hip ficava pendente com Aiming e
    /// espelho já em false — assinante preso no ADS até uma
    /// repetição futura fora da cascata. Assinatura
    /// multicast também é época por handler da lista de invocação:
    /// desassinar um deles remove só ele (semântica padrão de
    /// delegate) e um quebrado não bloqueia o seguinte da mesma
    /// assinatura composta. Vale também p/ quem assina DEPOIS de uma
    /// chamada aninhada já ter drenado a entrega, ainda dentro do
    /// handler externo (morte: Reset entrega o hip a todos e só então
    /// reabilita câmera/integrador, que assina no OnEnable; ou o
    /// próprio integrador disable+enable após o Reset): a rodada já
    /// tinha sido desativada pela drenagem aninhada e a conta de
    /// novatos do frame externo nunca via essa época — ela ficava
    /// sem o hip/ADS vigente e repetir Reset/SetAiming do mesmo
    /// valor era no-op, ou seja, nunca recebia até a próxima borda.
    /// Época assinada dentro da cascata deve o valor vigente
    /// (OwesCurrent) até uma entrega de fato; o frame ancestral (ou
    /// a drenagem pós-Dispatch do SetAiming, p/ assinatura vinda do
    /// log/espelho já fora do loop) abre rodada suplementar só p/
    /// quem deve, sem reentregar a quem já viu. Assinar fora da
    /// cascata não deve nada: sem disparo na assinatura, como sempre.
    /// Reentrância vinda do ESPELHO/LOG também fica dentro dos tetos:
    /// handler de log (logMessageReceived) que alterna a mira a cada
    /// falha de escrita do espelho recursava fora deles — no finally
    /// do Dispatch a profundidade já tinha sido decrementada e o
    /// Dispatch aninhado resetava o orçamento de rodadas a cada
    /// falha, e no PublishMirror do core a recursão nem chegava ao
    /// Dispatch (falha -> log -> toggle -> falha -> ...). Agora a
    /// publicação do espelho é guardada (chamada aninhada dentro
    /// dela não reescreve nem reloga: o frame ancestral republica o
    /// valor corrente ao retomar, com repetições limitadas por
    /// cascata) e o orçamento de rodadas nasce na chamada mais
    /// externa de SetAiming/Reset, sem reset p/ geração pendente
    /// vinda de dentro do espelho — o toggle do log entrega dentro
    /// do mesmo teto de profundidade/rodadas, e no teto vale a
    /// regra de sempre: estado final publicado, repetir
    /// SetAiming/Reset fora da cascata entrega e ressincroniza.
    /// </summary>
    public static class HudAimState
    {
        /// <summary>True enquanto o jogador está mirando (botão de mira ligado).</summary>
        public static bool Aiming { get; private set; }

        /// <summary>
        /// Dispara só quando <see cref="Aiming"/> muda de fato, com o novo
        /// valor. Não dispara na assinatura (leia <see cref="Aiming"/> para o
        /// estado inicial) nem em SetAiming repetido com o mesmo valor.
        /// No dispatch, <see cref="Aiming"/> e HudInputBridge.AimingHeld já
        /// valem o valor entregue; se um assinante mudar o estado de novo
        /// no meio da entrega (ex.: Reset saindo do ADS), o valor novo é
        /// entregue a todos ainda dentro dessa chamada aninhada e o
        /// valor superado não chega aos restantes.
        /// </summary>
        // Acessores próprios (não evento de campo): cada assinatura
        // é uma ÉPOCA com identidade (Id monotônico), não só um
        // delegate. Com a lista de invocação comum, desassinar e
        // reassinar o mesmo handler no meio do dispatch — depois de
        // ele já ter recebido — era indistinguível da assinatura
        // original p/ a conta de novatos (igualdade de delegate +
        // multiplicidade), e a época nova nunca recebia o valor
        // vigente: disable+enable do integrador durante o hip
        // apagava o pedido de saída no OnDisable e nada o recriava
        // (o OnEnable dele só re-pede ADS), deixando o template em
        // ADS com o HUD em hip. Com Id por época, a reassinatura é
        // novata de verdade e recebe na rodada suplementar; a
        // época removida antes da sua vez é pulada pelo Id, mesmo
        // que o mesmo handler volte depois. Remover tira a época
        // MAIS RECENTE daquele handler, igual ao -= de delegate
        // (que remove a última ocorrência); assinar/desassinar
        // null é no-op, idem. API externa idêntica (+=/-=).
        // MULTICAST: assinar um delegate composto (a+b) cria uma
        // época POR handler da lista de invocação, não uma época
        // com o composto dentro. Numa época só, -= a não encontrava
        // igualdade com a+b e vazava a assinatura p/ sempre (handler
        // de objeto destruído recebendo borda), e a lançando impedia
        // b de receber na mesma invocação, furando o isolamento por
        // assinante. Remover um composto tira a última sequência
        // CONTÍGUA igual à lista dele — exatamente Delegate.Remove:
        // [a,x,b] -= a+b é no-op, [a,b,a,b] -= a+b tira o último par.
        public static event Action<bool> AimingChanged
        {
            add
            {
                if (value == null) return;
                Delegate[] singles = value.GetInvocationList();
                // Monta todas as épocas antes de anexar: falha de
                // alocação no meio não deixa assinatura parcial.
                var epochs = new Subscription[singles.Length];
                for (int i = 0; i < singles.Length; i++)
                {
                    epochs[i] = new Subscription
                    {
                        Handler = (Action<bool>)singles[i],
                        Id = ++s_NextSubscriptionId,
                        // Assinada dentro da cascata de um
                        // SetAiming/Reset (handler, log, espelho):
                        // deve o valor vigente até receber uma
                        // entrega — ver cabeçalho. Fora da cascata
                        // não deve nada (sem disparo na assinatura).
                        OwesCurrent = s_SetAimingDepth > 0,
                        // Geração da última entrega p/ a ordem
                        // anti-inanição das rodadas (ver cabeçalho):
                        // fora da cascata nasce em dia com a
                        // geração vigente (lê Aiming em nível, não
                        // fura a fila da próxima borda); dentro
                        // dela nasce uma geração atrasada, pois
                        // deve o vigente e, se um teto adiar a
                        // suplementar, a rodada da geração
                        // seguinte a entrega antes de quem já
                        // recebeu a anterior.
                        LastDeliveredVersion = s_SetAimingDepth > 0
                            ? s_PublicationVersion - 1
                            : s_PublicationVersion,
                    };
                }
                s_Subscriptions.AddRange(epochs);
            }
            remove
            {
                if (value == null) return;
                Delegate[] targets = value.GetInvocationList();
                for (int start = s_Subscriptions.Count - targets.Length;
                     start >= 0; start--)
                {
                    bool match = true;
                    for (int i = 0; i < targets.Length; i++)
                    {
                        if (s_Subscriptions[start + i].Handler
                            != (Action<bool>)targets[i])
                        {
                            match = false;
                            break;
                        }
                    }
                    if (!match) continue;
                    s_Subscriptions.RemoveRange(start, targets.Length);
                    return;
                }
            }
        }

        private sealed class Subscription
        {
            public Action<bool> Handler;
            public long Id;
            // True da assinatura dentro da cascata até a primeira
            // entrega de fato a esta época (limpo ao invocar, mesmo
            // se o handler lançar — tentativa conta, igual aos
            // demais). É o que enxerga o novato que assina depois
            // de a drenagem aninhada desativar a rodada.
            public bool OwesCurrent;
            // Geração (s_PublicationVersion) da última entrega de
            // fato a esta época, carimbada ao invocar (lançar
            // conta, idem OwesCurrent). É o critério anti-inanição
            // da ordem das rodadas: época que ficou para trás
            // porque uma reversão no início da lista substituía
            // a rodada antes da vez dela vai primeiro na rodada
            // seguinte, em vez de esperar uma repetição fora da
            // cascata que talvez nunca venha.
            public long LastDeliveredVersion;
        }

        // Profundidade de SetAiming/Reset/Toggle em andamento
        // (inclui PublishMirror/log fora do loop de Dispatch):
        // marca época nascida na cascata como devedora do vigente.
        private static int s_SetAimingDepth;

        private static readonly List<Subscription> s_Subscriptions =
            new List<Subscription>();
        private static long s_NextSubscriptionId;

        // Geração da última mudança real publicada e geração cuja
        // entrega a todos os assinantes já terminou. Diferentes =
        // entrega pendente: qualquer SetAiming/Reset — mesmo repetindo
        // o valor corrente, mesmo reentrante — drena a pendência antes
        // de retornar. long p/ a igualdade nunca colidir por overflow.
        private static long s_PublicationVersion;
        private static long s_DeliveredVersion;

        // Rodada de entrega corrente, COMPARTILHADA entre a chamada
        // externa e as aninhadas: snapshot de assinantes + cursor do
        // próximo a receber. É o cursor que torna a reentrância
        // síncrona sem duplicar: Reset repetido dentro de um handler
        // continua do cursor (só quem falta recebe o hip), e mudança
        // nova substitui a rodada (snapshot novo, cursor do início)
        // entregando o valor corrente a todos antes de retornar; ao
        // desenrolar, os frames externos veem a geração já entregue e
        // não reentregam nada.
        private static bool s_RoundActive;
        private static long s_RoundVersion;
        private static bool s_RoundValue;
        private static Subscription[] s_RoundHandlers;
        private static int s_RoundIndex;
        // Rodada suplementar só de devedores (OwesCurrent) após a
        // geração já entregue: não passa pela conta de novatos
        // (todos os outros pareceriam novatos fora do snapshot
        // enxuto e receberiam de novo).
        private static bool s_RoundSupplementary;

        // Profundidade de Dispatch aninhado e rodadas gastas na
        // cascata corrente (orçamento zerado ao ENTRAR na chamada
        // mais externa de SetAiming — ver lá; não no Dispatch de
        // profundidade 0, que o log do espelho alcança no meio da
        // cascata).
        // Tetos contra assinante em ping-pong alternando a mira a cada
        // entrega: cadeia legítima (morte/menu/troca de arma revertendo
        // a mira dentro do handler) resolve em 2–3 rodadas. No teto, a
        // entrega para sem travar/estourar a pilha, Aiming e o espelho
        // já valem o último valor publicado, a geração fica pendente e
        // repetir SetAiming/Reset fora da cascata entrega o final.
        // s_CapHit marca que um teto já quebrou NESTA cascata: a
        // próxima chamada explícita ainda dentro dela (handler que,
        // após a chamada aninhada voltar no teto, faz o Reset de
        // morte/menu) ganha uma CONCESSÃO de rodadas de recuperação
        // (limite sobe, contador monotônico não zera) p/ drenar o
        // final antes de retornar, em vez de quebrar no mesmo teto
        // e deixar o hip p/ uma repetição futura que talvez nunca
        // venha. Concessões repetidas até o teto total: a versão de
        // uso único era consumível pelo próprio ping-pong (handler
        // que alterna de novo após a chamada aninhada voltar no
        // teto), e o Reset legítimo seguinte quebrava sem
        // orçamento. Ping-pong que tenta se recuperar a cada
        // entrega segue limitado ao total (teto + recuperação).
        private static int s_DispatchDepth;
        private static int s_DispatchRounds;
        private static int s_DispatchRoundLimit;
        private static bool s_DispatchCapLogged;
        private static bool s_CapHit;
        private const int MaxDispatchDepth = 16;
        private const int MaxDispatchRounds = 16;
        // Concessão por chamada explícita pós-teto: folga p/ a
        // rodada do valor final + levas de novatos encadeadas
        // (integrador/câmera reabilitados no meio do hip).
        private const int CapRecoveryGrantRounds = 8;
        private const int MaxDispatchRoundsWithRecovery =
            MaxDispatchRounds + 16;
        // Teto de ENTREGAS (invocações de handler) por cascata,
        // além dos tetos de profundidade/rodadas: rodadas sozinhas
        // não limitam trabalho quando o conjunto de assinantes
        // CRESCE no meio da cascata — handler que assina um clone
        // a cada entrega + toggle no fim da lista dobrava os
        // assinantes a cada rodada (snapshot novo inclui todos os
        // clones, cada um assina outro) e um único toque fazia
        // 8.382 entregas/8 mil assinantes em 16 rodadas, com as
        // varreduras O(n)/O(n²) por cima: trava/OOM no celular,
        // exatamente o que os tetos deviam impedir. Orçamento
        // nasce na chamada mais externa (SetAiming) dimensionado
        // pelos assinantes que JÁ existiam — base generosa +
        // teto-total-de-rodadas por assinante inicial, então
        // ping-pong/recuperação legítimos com o conjunto normal
        // (botão/integrador/câmera) nunca encostam nele — e NÃO
        // é zerado pelo reset de dreno de devedor em profundidade
        // 0 (senão cada tentativa do wrapper ganhava orçamento
        // novo). No teto, igual às rodadas: CapHit, geração/
        // devedor pendentes, concessão fixa por chamada explícita
        // pós-teto (limitada pelas concessões de rodada) e
        // repetir fora da cascata entrega o final com orçamento
        // fresco já dimensionado pelo conjunto crescido.
        private static long s_DispatchDeliveries;
        private static long s_DispatchDeliveryLimit;
        private const int MaxDispatchDeliveriesBase = 512;
        private const int CapRecoveryGrantDeliveries = 512;

        // Publicação do espelho em andamento (inclui o log de uma
        // falha dele): SetAiming reentrante vindo daí (handler de
        // log alternando a mira, setter da ponte chamando de volta)
        // NÃO republica o espelho — sem a guarda, cada falha gerava
        // log -> toggle -> nova falha antes de qualquer Dispatch, e
        // os tetos de profundidade/rodadas nunca eram alcançados.
        // Quem republica o valor corrente é o frame ancestral de
        // PublishMirror, em loop ao retomar (ver PublishMirror);
        // s_MirrorRepublishRetries limita essas repetições POR
        // CASCATA (zerado na chamada mais externa): log que alterna
        // a cada republicação para no teto, com Aiming/geração
        // finais publicados e espelho/entrega p/ a repetição fora
        // da cascata, igual ao teto anti-ping-pong. A primeira
        // escrita de cada PublishMirror nunca é pulada pelo teto —
        // só as repetições por mudança reentrante contam.
        private static bool s_PublishingMirror;
        private static int s_MirrorRepublishRetries;
        private const int MaxMirrorRepublishRetries =
            MaxDispatchRoundsWithRecovery;

        /// <summary>Liga/desliga a mira; sem evento se já estiver nesse estado.
        /// Publica Aiming e o espelho HudInputBridge.AimingHeld ANTES do
        /// evento (e mesmo no no-op, para ressincronizar o bridge): ligar
        /// cancela o correr alternado no ato e, enquanto mirando, o setter
        /// de SprintHeld recusa religar a corrida; desligar libera o
        /// correr (sem religá-lo). Nenhum assinante/integração enxerga
        /// mira ligada com sprint ainda ativo nem por um frame — o disco
        /// do botão de correr apaga sozinho (ActionButton.Update
        /// sincroniza com SprintHeld), igual no atirar/agachar. Nunca
        /// lança por causa de assinante (ver cabeçalho).</summary>
        public static void SetAiming(bool aiming)
        {
            // Orçamento da cascata nasce AQUI, na chamada mais
            // externa, não no Dispatch de profundidade 0: toggle
            // reentrante vindo do log de uma falha do espelho no
            // finally do Dispatch chega com a profundidade já
            // decrementada a 0, e o reset lá dentro lhe dava
            // rodadas novas a cada falha (recursão fora do teto).
            // Com o nascimento aqui, toda a cascata — handler, log,
            // espelho, dreno pós-Dispatch — divide o mesmo
            // orçamento; chamada nova fora da cascata (repetição
            // pós-teto) nasce com orçamento fresco, como sempre.
            if (s_SetAimingDepth == 0)
            {
                s_DispatchRounds = 0;
                s_DispatchRoundLimit = MaxDispatchRounds;
                s_DispatchCapLogged = false;
                s_CapHit = false;
                s_MirrorRepublishRetries = 0;
                // Orçamento de entregas idem (ver campos):
                // dimensionado pelos assinantes pré-cascata.
                s_DispatchDeliveries = 0;
                s_DispatchDeliveryLimit =
                    MaxDispatchDeliveriesBase
                    + (long)MaxDispatchRoundsWithRecovery
                      * s_Subscriptions.Count;
            }
            s_SetAimingDepth++;
            try
            {
                SetAimingCore(aiming);
                // Devedor que nasceu já fora do loop de Dispatch
                // (assinatura vinda do log de uma falha de
                // infra/espelho, ou do PublishMirror do finally,
                // depois de a geração já entregue): nenhum frame
                // ancestral vai enxergá-lo, então drena aqui, antes
                // de retornar. Só fora de Dispatch (dentro, quem
                // drena é o while ancestral) e sem teto atingido
                // (pós-teto quem entrega é a recuperação/repetição —
                // drenar aqui resetaria o orçamento da cascata a
                // cada volta). Tentativas limitadas: log que assina
                // um novo a cada drenagem não gira para sempre;
                // devedor restante recebe na próxima repetição.
                int attempts = 0;
                while (s_DispatchDepth == 0 && !s_CapHit
                       && attempts++ < MaxDispatchRounds
                       && HasOwingSubscriber())
                {
                    Dispatch();
                }
            }
            finally
            {
                s_SetAimingDepth--;
            }
        }

        private static void SetAimingCore(bool aiming)
        {
            bool changed = Aiming != aiming;
            Aiming = aiming;

            // Geração ANTES do espelho: se a escrita do espelho
            // falhar, a mudança já está registrada como pendente e a
            // entrega do hip/ADS acontece mesmo assim (e um Reset
            // repetido drena/ressincroniza). Na ordem inversa, a
            // exceção perdia a publicação: Aiming já valia o novo,
            // geração entregue == publicada, e repetir o mesmo valor
            // virava no-op sem nunca avisar os assinantes.
            if (changed) s_PublicationVersion++;

            // Espelho sempre, mesmo no no-op: se um reset do bridge
            // (menu/morte) zerou AimingHeld com a mira ainda ligada aqui,
            // repetir SetAiming(true) religa o espelho e a trava do
            // correr; se o espelho ficou true com a mira desligada,
            // SetAiming(false)/Reset o destrava. Vale também reentrante:
            // quem lê Aiming/AimingHeld logo após o SetAiming aninhado já
            // vê o valor novo.
            PublishMirror();

            // Idempotente: mesmo valor e entrega já concluída, nenhum
            // evento. Mesmo valor com entrega PENDENTE (Reset repetido
            // dentro do dispatch do hip, ou pendência deixada pelo teto
            // anti-ping-pong) drena quem falta antes de retornar — sem
            // isto o Reset retornaria com assinante ainda sob ADS.
            // Idem devedor do vigente (assinou na cascata depois da
            // drenagem): geração entregue, mas ele ainda não viu —
            // repetir o mesmo valor entrega só a ele, não é no-op.
            if (!changed && s_DeliveredVersion == s_PublicationVersion
                && !HasOwingSubscriber())
                return;

            // Recuperação pós-teto (ver campos): esta chamada chegou
            // DEPOIS de um teto quebrar nesta cascata — não é a
            // entrega ping-pong que estourou o orçamento, é um
            // pedido explícito novo (Reset de morte após a chamada
            // aninhada voltar). Concessão de rodadas p/ ela drenar o
            // valor final antes de retornar, repetível até o teto
            // total (ping-pong que consome uma concessão não deixa
            // o próximo Reset legítimo sem orçamento); a profundidade
            // NÃO é renovada (pilha segue limitada — no teto de
            // profundidade quem drena é o frame ancestral ao
            // desenrolar, já com o limite novo). Sem exigir
            // DispatchDepth > 0: o Reset vindo do espelho/log no
            // finally do Dispatch chega com a profundidade já
            // decrementada a 0, ainda dentro da cascata, e sem a
            // concessão quebrava no mesmo teto — Aiming/espelho em
            // hip, assinantes presos no ADS. CapHit aqui já implica
            // cascata: a chamada mais externa o zera na entrada
            // (SetAiming), então concessão fora de cascata não
            // existe e o total segue limitado ao teto de
            // recuperação.
            if (s_CapHit
                && s_DispatchRoundLimit
                   < MaxDispatchRoundsWithRecovery)
            {
                s_CapHit = false;
                s_DispatchRoundLimit = Math.Min(
                    s_DispatchRoundLimit + CapRecoveryGrantRounds,
                    MaxDispatchRoundsWithRecovery);
                // Concessão de entregas FIXA, não proporcional ao
                // conjunto crescido: proporcional reabriria o
                // crescimento exponencial a cada Reset explícito
                // do próprio ping-pong/clone. 512 drena a rodada
                // final do conjunto normal com folga; conjunto
                // que cresceu além disso recebe o final na
                // repetição fora da cascata (orçamento fresco
                // dimensionado por ele).
                s_DispatchDeliveryLimit +=
                    CapRecoveryGrantDeliveries;
            }

            // Síncrono também reentrante: Dispatch aninhado entrega o
            // valor corrente a todos (mudança nova) ou só aos que
            // faltam (mesmo valor) antes de esta chamada retornar; não
            // delega ao loop externo. Só o teto anti-ping-pong adia —
            // e aí um frame ancestral, a recuperação acima ou a
            // próxima repetição drena.
            Dispatch();
        }

        // Espelho + invariante do correr a partir do estado CORRENTE
        // (nunca de um valor capturado antes do dispatch, que um
        // reentrante pode ter superado). O setter de AimingHeld=true já
        // cancela o sprint; o SprintHeld=false explícito mantém a
        // invariante mesmo se aquele setter mudar. Falha da escrita é
        // contida e logada: espelho divergente se corrige na próxima
        // publicação (SetAiming/Reset repetido republica sempre), mas
        // a entrega da borda aos assinantes não pode morrer junto —
        // integrador/câmera presos no ADS por falha do espelho seria
        // pior que o espelho atrasado. Escritas INDEPENDENTES: num
        // try só, a falha de AimingHeld pulava o SprintHeld=false e
        // o personagem saía correndo mirando mesmo com a borda
        // entregue; falha do cancelar-correr também não pode
        // desfazer nem mascarar o espelho já escrito.
        private static void PublishMirror()
        {
            // Reentrante dentro da própria publicação (toggle vindo
            // do log de uma falha, ou do setter da ponte): não
            // reescrever aqui — cada reescrita que falha reloga e
            // realterna antes de qualquer Dispatch, recursão fora
            // dos tetos. O frame ancestral republica o corrente no
            // loop abaixo ao retomar; o Dispatch do toggle aninhado
            // entrega a borda normalmente, dentro do orçamento da
            // cascata.
            if (s_PublishingMirror) return;
            s_PublishingMirror = true;
            try
            {
                while (true)
                {
                    bool published = Aiming;
                    long version = s_PublicationVersion;
                    bool aimWriteFailed = false;
                    bool sprintWriteFailed = false;
                    try
                    {
                        HudInputBridge.AimingHeld = published;
                    }
                    catch (Exception error)
                    {
                        aimWriteFailed = true;
                        SafeLogException(error);
                    }
                    // Cancelar-correr só se a mira segue ligada AGORA:
                    // toggle p/ hip vindo do log acima não pode
                    // cancelar corrida (sair da mira não mexe no
                    // correr), e toggle p/ ADS vindo dele precisa do
                    // cancelamento já nesta passada.
                    if (Aiming)
                    {
                        try
                        {
                            HudInputBridge.SprintHeld = false;
                        }
                        catch (Exception error)
                        {
                            sprintWriteFailed = true;
                            SafeLogException(error);
                        }
                    }
                    // Nada mudou durante escrita/log: espelho e
                    // invariante valem o corrente. Mudou (inclusive
                    // ida-e-volta à mesma mira, geração nova):
                    // republica o corrente, até o teto de repetições
                    // da cascata — no teto, Aiming/geração finais já
                    // estão publicados e repetir SetAiming/Reset fora
                    // da cascata ressincroniza espelho e entrega.
                    if (Aiming != published
                        || s_PublicationVersion != version)
                    {
                        if (s_MirrorRepublishRetries
                            >= MaxMirrorRepublishRetries)
                            return;
                        s_MirrorRepublishRetries++;
                        continue;
                    }
                    // Readback: escrita direta na ponte DURANTE a
                    // própria publicação (setter/log que zera o
                    // espelho ou religa o sprint sem tocar na mira)
                    // não muda Aiming/geração e o loop retornava
                    // divergente — template fora do ADS / correndo
                    // mirando com o HUD em ADS, inclusive na
                    // republicação do finally do Dispatch, que é a
                    // última defesa. Divergência com escrita bem-
                    // sucedida republica no mesmo teto de
                    // repetições; escrita que LANÇOU não entra no
                    // loop (repetir escrita falhando só reloga —
                    // ressincroniza na próxima publicação, como
                    // sempre) e falha da leitura é contida sem log
                    // (verificação best-effort, não pode abortar
                    // nem realimentar a cascata).
                    if (aimWriteFailed
                        || (Aiming && sprintWriteFailed))
                        return;
                    bool diverged;
                    try
                    {
                        diverged =
                            HudInputBridge.AimingHeld != Aiming
                            || (Aiming && HudInputBridge.SprintHeld);
                    }
                    catch { return; }
                    if (!diverged) return;
                    if (s_MirrorRepublishRetries
                        >= MaxMirrorRepublishRetries)
                        return;
                    s_MirrorRepublishRetries++;
                }
            }
            finally
            {
                s_PublishingMirror = false;
            }
        }

        // Log contido: handler de log que lança (ou log em teardown)
        // não pode abortar a entrega aos restantes nem fazer
        // SetAiming/Reset lançar — o contrato é nunca lançar por
        // assinante quebrado, e o log do erro dele é parte do caminho.
        private static void SafeLogException(Exception error)
        {
            try { Debug.LogException(error); }
            catch { /* sem log, mas a entrega continua */ }
        }

        private static void SafeLogError(string message)
        {
            try { Debug.LogError(message); }
            catch { /* idem SafeLogException */ }
        }

        // Entrega síncrona a TODOS os assinantes, inclusive
        // reentrante: o frame aninhado entrega antes de retornar,
        // não delega ao externo. Ordem da rodada: época mais
        // atrasada primeiro (SortByDeliveryLag), ordem de
        // assinatura no empate — na primeira rodada de uma borda
        // todos estão em dia com a geração anterior, então é a
        // ordem de assinatura de sempre; o atraso só aparece
        // quando uma reversão substituiu a rodada antes da vez
        // de alguém, e é esse alguém que vai primeiro na
        // seguinte (anti-inanição, ver cabeçalho). Rodada e
        // cursor são
        // compartilhados (ver campos): mudança nova no meio da entrega
        // substitui a rodada e entrega o valor corrente do primeiro
        // assinante (quem já recebeu o velho recebe o novo logo em
        // seguida; quem não recebeu nunca vê o velho); repetição do
        // mesmo valor continua do cursor (só quem falta recebe, sem
        // duplicar p/ quem já viu — é o que impede Reset dentro do
        // handler do hip de recursar). Ao desenrolar, frame externo
        // cuja geração já foi entregue pelo aninhado não reentrega
        // nada. Flip-flop reentrante que volta ao mesmo valor pode
        // reentregar esse valor a quem já o viu em rodada anterior —
        // bordas repetidas são idempotentes nos assinantes (visual,
        // pendência de sensibilidade/integrador) e preferíveis a
        // entregar obsoleto.
        private static void Dispatch()
        {
            // Teto de profundidade: mudança além dele já publicou
            // estado+espelho em SetAiming e fica pendente; o frame
            // ancestral mais próximo drena a geração corrente ao
            // retomar o loop (ou a próxima repetição, se o teto de
            // rodadas também estourar). Sem isto, ping-pong recursaria
            // até estourar a pilha.
            if (s_DispatchDepth >= MaxDispatchDepth)
            {
                s_CapHit = true;
                return;
            }
            // Reset de orçamento de RODADAS em profundidade 0 SÓ
            // p/ dreno de devedor com a geração já entregue, fora
            // do espelho (dreno pós-Dispatch do SetAiming: novato
            // nascido no log/espelho do finally recebe o vigente
            // mesmo se a cascata consumiu as rodadas entregando).
            // O orçamento de ENTREGAS não reseta aqui (ver campos):
            // é ele que impede o dreno/wrapper de multiplicar o
            // trabalho da cascata; devedor além dele recebe na
            // repetição fora da cascata.
            // Geração PENDENTE em profundidade 0 é toggle vindo de
            // dentro do espelho/log (finally já decrementou, core
            // ainda não despachou) ou a primeira entrega da cascata:
            // o orçamento já nasceu na chamada mais externa de
            // SetAiming e é compartilhado — resetar aqui era o que
            // dava rodadas novas a cada falha do espelho.
            if (s_DispatchDepth == 0
                && !s_PublishingMirror
                && s_DeliveredVersion == s_PublicationVersion)
            {
                s_DispatchRounds = 0;
                s_DispatchRoundLimit = MaxDispatchRounds;
                s_DispatchCapLogged = false;
                s_CapHit = false;
            }
            s_DispatchDepth++;
            try
            {
                // Orçamento de entregas na condição: esgotado no
                // meio da rodada, este frame e todos os ancestrais
                // saem do while sem criar rodada nova nem girar
                // (pendência/CapHit registrados após o loop).
                while ((s_DeliveredVersion != s_PublicationVersion
                        || HasOwingSubscriber())
                       && s_DispatchDeliveries
                          < s_DispatchDeliveryLimit)
                {
                    if (s_DeliveredVersion == s_PublicationVersion
                        && (!s_RoundActive
                            || s_RoundIndex >= s_RoundHandlers.Length)
                        && HasOwingSubscriber())
                    {
                        // Geração já entregue, mas há devedor do
                        // vigente: assinou na cascata depois de a
                        // drenagem aninhada desativar a rodada (ou
                        // depois da rodada suplementar anterior).
                        // Rodada suplementar só com quem deve —
                        // quem já viu não recebe de novo. Conta
                        // como rodada: handler que assina um novo
                        // a cada entrega cai no mesmo teto, com o
                        // devedor registrado p/ a próxima repetição
                        // (mesmo valor já não é no-op p/ ele).
                        if (s_DispatchRounds >= s_DispatchRoundLimit)
                        {
                            s_CapHit = true;
                            if (!s_DispatchCapLogged)
                            {
                                s_DispatchCapLogged = true;
                                SafeLogError(
                                    "[HudMobile][Mira] assinante novo " +
                                    "a cada entrega; dispatch " +
                                    "interrompido no teto de rodadas. " +
                                    "Estado final publicado: " +
                                    $"mirar={Aiming}; repetir " +
                                    "SetAiming/Reset entrega o final.");
                            }
                            break;
                        }
                        s_DispatchRounds++;
                        s_RoundVersion = s_PublicationVersion;
                        s_RoundValue = Aiming;
                        s_RoundIndex = 0;
                        s_RoundHandlers =
                            SortByDeliveryLag(OwingSubscribers());
                        s_RoundActive = true;
                        s_RoundSupplementary = true;
                        if (s_RoundHandlers.Length == 0)
                        {
                            s_RoundActive = false;
                            s_RoundHandlers = null;
                            s_RoundSupplementary = false;
                            continue;
                        }
                    }
                    else if (!s_RoundActive
                        || s_RoundVersion != s_PublicationVersion)
                    {
                        if (s_DispatchRounds >= s_DispatchRoundLimit)
                        {
                            // Pendência fica registrada (Delivered !=
                            // Publication): repetir SetAiming/Reset
                            // fora desta cascata entrega o valor final.
                            // CapHit ANTES do log: Reset reentrante
                            // vindo do próprio log (logMessageReceived)
                            // é chamada explícita pós-teto e precisa
                            // enxergar o teto p/ ganhar a concessão —
                            // marcando depois, ele quebrava no mesmo
                            // teto e o hip ficava pendente.
                            s_CapHit = true;
                            if (!s_DispatchCapLogged)
                            {
                                s_DispatchCapLogged = true;
                                SafeLogError(
                                    "[HudMobile][Mira] assinante " +
                                    "alternando a mira a cada entrega; " +
                                    "dispatch interrompido no teto de " +
                                    "rodadas. Estado final publicado: " +
                                    $"mirar={Aiming}; repetir " +
                                    "SetAiming/Reset entrega o final.");
                            }
                            break;
                        }
                        s_DispatchRounds++;
                        s_RoundVersion = s_PublicationVersion;
                        s_RoundValue = Aiming;
                        s_RoundIndex = 0;
                        s_RoundHandlers = SortByDeliveryLag(
                            s_Subscriptions.ToArray());
                        s_RoundActive = true;
                        s_RoundSupplementary = false;
                        if (s_RoundHandlers.Length == 0)
                        {
                            s_DeliveredVersion = s_RoundVersion;
                            s_RoundActive = false;
                            s_RoundHandlers = null;
                            continue;
                        }
                    }

                    // Cursor avança ANTES de invocar: handler que chama
                    // Reset/SetAiming do mesmo valor drena só os
                    // seguintes, nunca a si mesmo de novo nesta rodada.
                    // Se um aninhado substituir/concluir a rodada, os
                    // campos compartilhados refletem isso ao retomar e
                    // este loop para sem entregar valor superado.
                    while (s_RoundActive
                           && s_RoundVersion == s_PublicationVersion
                           && s_RoundIndex < s_RoundHandlers.Length)
                    {
                        // Orçamento de entregas ANTES de avançar o
                        // cursor: época no cursor não é pulada —
                        // concessão pós-teto retoma nela e a
                        // repetição fora da cascata a inclui na
                        // rodada nova (avançar e quebrar a deixava
                        // sem o valor final p/ sempre, pois repetir
                        // o mesmo valor viraria no-op).
                        if (s_DispatchDeliveries
                            >= s_DispatchDeliveryLimit)
                            break;
                        int index = s_RoundIndex++;
                        Subscription subscription =
                            s_RoundHandlers[index];
                        if (subscription == null) continue;
                        // Época desassinada no meio da rodada
                        // (OnDisable/destruição durante outro handler):
                        // não chamar objeto que já saiu. O slot vira
                        // null p/ a conta de novatos (abaixo) não
                        // tratar esta época como presente na rodada —
                        // uma REassinatura do mesmo handler tem Id
                        // novo e entra como novata de qualquer forma.
                        if (!IsStillSubscribed(subscription))
                        {
                            s_RoundHandlers[index] = null;
                            continue;
                        }
                        // Entrega de fato a esta época: deixa de
                        // dever o vigente antes de invocar (handler
                        // que desassina/reassina cria época nova,
                        // devedora por si; lançar também conta).
                        subscription.OwesCurrent = false;
                        // Carimbo anti-inanição idem: esta época
                        // está em dia com a geração da rodada, as
                        // que a reversão dela deixar para trás vão
                        // primeiro na próxima (SortByDeliveryLag).
                        subscription.LastDeliveredVersion =
                            s_RoundVersion;
                        // Conta antes de invocar: lançar, alternar
                        // ou assinar clones também consome o
                        // orçamento da cascata.
                        s_DispatchDeliveries++;
                        try
                        {
                            subscription.Handler(s_RoundValue);
                        }
                        catch (Exception error)
                        {
                            // Conter e logar, nunca relançar: os restantes
                            // precisam da borda (sem isto, integrador/
                            // câmera ficariam sem o desligamento) e o
                            // chamador precisa terminar o que veio fazer
                            // (morte/menu/troca de arma/punho).
                            SafeLogException(error);
                        }
                    }

                    if (s_RoundActive
                        && s_RoundVersion == s_PublicationVersion
                        && s_RoundIndex >= s_RoundHandlers.Length)
                    {
                        if (s_RoundSupplementary)
                        {
                            // Suplementar terminou: sem conta de
                            // novatos (ver campo). Devedor nascido
                            // durante ela é pego pelo while, que
                            // abre outra suplementar.
                            s_RoundActive = false;
                            s_RoundHandlers = null;
                            s_RoundSupplementary = false;
                            continue;
                        }
                        // Assinante que entrou DEPOIS do snapshot
                        // (handler reabilitou componente que assina no
                        // OnEnable, no meio do dispatch do hip/ADS):
                        // anexa só os novatos ao fim da mesma rodada —
                        // cursor compartilhado continua neles, quem já
                        // viu não recebe de novo — e o while externo
                        // entrega antes de a chamada retornar. Sem
                        // isto, o novato nunca via a borda vigente e
                        // dependia de reler Aiming por conta própria
                        // (câmera/integrador reabilitados no meio do
                        // Reset ficariam sob a sensibilidade/estado
                        // anterior). Cada leva de novatos conta como
                        // rodada: handler que assina um novo a cada
                        // entrega cai no mesmo teto anti-ping-pong, com
                        // a pendência registrada p/ a próxima repetição.
                        Subscription[] newcomers = NewSubscribers();
                        if (newcomers.Length == 0)
                        {
                            s_DeliveredVersion = s_RoundVersion;
                            s_RoundActive = false;
                            s_RoundHandlers = null;
                        }
                        else if (s_DispatchRounds >= s_DispatchRoundLimit)
                        {
                            // CapHit antes do log, idem teto de
                            // rodadas acima.
                            s_CapHit = true;
                            if (!s_DispatchCapLogged)
                            {
                                s_DispatchCapLogged = true;
                                SafeLogError(
                                    "[HudMobile][Mira] assinante novo " +
                                    "a cada entrega; dispatch " +
                                    "interrompido no teto de rodadas. " +
                                    "Estado final publicado: " +
                                    $"mirar={Aiming}; repetir " +
                                    "SetAiming/Reset entrega o final.");
                            }
                            break;
                        }
                        else
                        {
                            s_DispatchRounds++;
                            var grown = new Subscription[
                                s_RoundHandlers.Length + newcomers.Length];
                            Array.Copy(s_RoundHandlers, grown,
                                s_RoundHandlers.Length);
                            Array.Copy(newcomers, 0, grown,
                                s_RoundHandlers.Length,
                                newcomers.Length);
                            s_RoundHandlers = grown;
                        }
                    }
                    // Senão: rodada superada ou teto — o while externo
                    // reavalia a geração corrente (frame ancestral e
                    // aninhado convergem p/ o mesmo estado).
                }
                // Entrega completa (geração entregue e nenhum
                // devedor): o teto que quebrou no meio da cascata já
                // foi drenado pelo frame ancestral, então CapHit não
                // pode ficar obsoleto. Sem limpar, ele bloqueava o
                // dreno pós-Dispatch do SetAiming p/ devedor nascido
                // no log/espelho do finally mais externo (novato só
                // recebia numa repetição futura, contra o
                // vigente-antes-do-retorno) e ainda concedia
                // recuperação indevida à próxima alternância ping-pong
                // da mesma cascata. A condição é necessária: break de
                // teto também cai aqui, mas com pendência/devedor
                // restantes — aí CapHit segue valendo p/ a
                // concessão/repetição e p/ o wrapper não resetar o
                // orçamento da cascata. Exceção de infra nem chega
                // aqui (catch abaixo), idem.
                if (s_DeliveredVersion == s_PublicationVersion
                    && !HasOwingSubscriber())
                    s_CapHit = false;
                else if (s_DispatchDeliveries
                         >= s_DispatchDeliveryLimit)
                {
                    // Saiu do while pelo orçamento de entregas com
                    // pendência/devedor restantes (esgotar exato
                    // ao concluir cai no ramo acima, sem CapHit):
                    // registra o teto p/ a concessão da próxima
                    // chamada explícita e p/ o wrapper não drenar
                    // com orçamento novo. CapHit antes do log,
                    // idem tetos de rodada.
                    s_CapHit = true;
                    if (!s_DispatchCapLogged)
                    {
                        s_DispatchCapLogged = true;
                        SafeLogError(
                            "[HudMobile][Mira] assinantes " +
                            "crescendo/alternando a cada entrega; " +
                            "dispatch interrompido no teto de " +
                            "entregas da cascata. Estado final " +
                            $"publicado: mirar={Aiming}; repetir " +
                            "SetAiming/Reset entrega o final.");
                    }
                }
            }
            catch (Exception error)
            {
                // Infraestrutura da entrega (snapshot, lista de
                // novatos, montagem do log do teto) também contida:
                // handler já tem catch próprio, mas uma falha aqui
                // vazava p/ o chamador e abortava os passos seguintes
                // do Reset de morte/menu, quebrando o "nunca lança".
                // A geração continua pendente (Delivered !=
                // Publication) e rodada/cursor ficam como estavam:
                // repetir SetAiming/Reset retoma e drena.
                SafeLogException(error);
            }
            finally
            {
                s_DispatchDepth--;
                if (s_DispatchDepth == 0)
                {
                    // Não reter snapshot (seguraria assinantes) entre
                    // cascatas; pendência de teto sobrevive só nas
                    // gerações, e a próxima repetição abre rodada nova.
                    s_RoundActive = false;
                    s_RoundHandlers = null;
                    s_RoundSupplementary = false;
                }
                // Reafirma o espelho/invariante do estado corrente em
                // TODO frame, não só no externo: handler que escreveu
                // direto na ponte (reset só do espelho, SprintHeld
                // religado) não deixa divergência nem p/ quem chamou o
                // Reset aninhado e lê a ponte logo em seguida.
                PublishMirror();
            }
        }

        // Esta ÉPOCA ainda está assinada? Por Id, não por igualdade
        // de delegate: mesmo handler assinado 2x são duas épocas e
        // desassinar 1x (remove a mais recente) pula só aquela
        // entrega; desassinar e reassinar antes da vez pula a época
        // velha aqui e a nova entra como novata abaixo — recebe 1x,
        // na posição da época nova, nunca 2x nem 0x.
        private static bool IsStillSubscribed(Subscription subscription)
        {
            foreach (Subscription current in s_Subscriptions)
                if (current.Id == subscription.Id) return true;
            return false;
        }

        // Alguma época corrente ainda deve o valor vigente?
        // Varredura sem alocação, n pequeno — roda também no
        // no-op de SetAiming/Reset repetido (guarda todo frame).
        private static bool HasOwingSubscriber()
        {
            foreach (Subscription current in s_Subscriptions)
                if (current.OwesCurrent) return true;
            return false;
        }

        // Ordena o snapshot da rodada por atraso de entrega:
        // LastDeliveredVersion crescente, Id (ordem de
        // assinatura) no empate. Snapshot já nessa ordem — caso
        // comum, todos em dia — volta intacto sem ordenar.
        // Devolve o próprio array p/ uso direto na montagem da
        // rodada; falha de ordenação cai no catch de infra do
        // Dispatch, com a pendência registrada p/ repetir.
        private static Subscription[] SortByDeliveryLag(
            Subscription[] snapshot)
        {
            for (int i = 1; i < snapshot.Length; i++)
            {
                if (snapshot[i - 1].LastDeliveredVersion
                    > snapshot[i].LastDeliveredVersion)
                {
                    Array.Sort(snapshot, CompareByDeliveryLag);
                    break;
                }
            }
            return snapshot;
        }

        private static int CompareByDeliveryLag(
            Subscription a, Subscription b)
        {
            int byVersion = a.LastDeliveredVersion
                .CompareTo(b.LastDeliveredVersion);
            return byVersion != 0
                ? byVersion
                : a.Id.CompareTo(b.Id);
        }

        // Devedores correntes, na ordem de assinatura, p/ a
        // rodada suplementar (SortByDeliveryLag reordena por
        // atraso na montagem dela).
        private static Subscription[] OwingSubscribers()
        {
            var owing = new Subscription[s_Subscriptions.Count];
            int count = 0;
            foreach (Subscription current in s_Subscriptions)
                if (current.OwesCurrent) owing[count++] = current;
            if (count == owing.Length) return owing;
            var trimmed = new Subscription[count];
            Array.Copy(owing, trimmed, count);
            return trimmed;
        }

        // Épocas correntes que NÃO estavam na rodada (snapshot +
        // levas suplementares já anexadas), na ordem de assinatura:
        // Id ausente de s_RoundHandlers (slots null ignorados).
        // Inclui a reassinatura do mesmo handler após ele já ter
        // recebido nesta rodada (Id novo) — é o caso do integrador
        // reabilitado no meio do hip. n é pequeno
        // (botão/integrador/câmera), O(n²) sem alocação além do
        // resultado é irrelevante aqui.
        private static Subscription[] NewSubscribers()
        {
            var newcomers = new Subscription[s_Subscriptions.Count];
            int count = 0;
            foreach (Subscription current in s_Subscriptions)
            {
                bool inRound = false;
                foreach (Subscription inSnapshot in s_RoundHandlers)
                {
                    if (inSnapshot != null
                        && inSnapshot.Id == current.Id)
                    {
                        inRound = true;
                        break;
                    }
                }
                if (!inRound) newcomers[count++] = current;
            }
            if (count == newcomers.Length) return newcomers;
            var trimmed = new Subscription[count];
            Array.Copy(newcomers, trimmed, count);
            return trimmed;
        }

        /// <summary>Alterna a mira e devolve o estado FINAL após o dispatch
        /// (um assinante pode ter revertido a mudança, ex.: mira obstruída
        /// — quem chamou lê a realidade, não o pedido). É o que o toque no
        /// botão faz. Chamado reentrante, a entrega do novo valor também
        /// acontece dentro desta chamada, antes de retornar.</summary>
        public static bool Toggle()
        {
            SetAiming(!Aiming);
            return Aiming;
        }

        /// <summary>
        /// Desliga a mira de forma limpa (menu/pause/mochila, morte,
        /// despawn, troca de cena, fim de sessão). Equivale a
        /// SetAiming(false) e é idempotente: ao retornar, Aiming=false e
        /// HudInputBridge.AimingHeld=false (mesmo se um dos dois já estava
        /// false e o outro divergente — o espelho é republicado sempre),
        /// TODOS os assinantes receberam o hip (false) se estava mirando
        /// — inclusive com o Reset reentrante no meio do dispatch de
        /// entrada no ADS, sem esperar a chamada externa desenrolar; se
        /// já estava no hip mas a entrega estava pendente, drena quem
        /// falta — e o correr NÃO é
        /// religado — voltar exige toque novo, como nos resets do bridge.
        /// Não limpa assinaturas de propósito: botão/câmera/integrador
        /// precisam continuar ouvindo na próxima vida/menu. Nunca lança
        /// por assinante quebrado. Combinar
        /// com HudInputBridge.ResetActionInput (menu) /
        /// ResetAllInput (morte) em qualquer ordem converge para o mesmo
        /// estado final: aqueles zeram só o espelho, este zera a fonte e
        /// avisa os assinantes (sair do ADS/sensibilidade). Repetir o
        /// Reset (ex.: guarda chamando todo frame com menu aberto/morto)
        /// é no-op silencioso — salvo entrega pendente, que ele drena.
        /// </summary>
        public static void Reset() => SetAiming(false);
    }
}
