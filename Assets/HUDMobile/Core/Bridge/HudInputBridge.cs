using System;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// Ponte de entrada touch do HUD mobile.
    /// Os controles na tela (joystick, botões, arrastar câmera) ESCREVEM aqui;
    /// a integração (Frente 9) LÊ daqui e injeta nos sistemas do template
    /// (CoreInputHandler / câmera / arma), sem configurar servidor novo.
    /// NOTA (Frente 9): este arquivo vive em Core/Bridge/ com asmdef próprio
    /// (Origem.HudMobile.Bridge, sem dependências) porque o CoreInputHandler está
    /// no asmdef Blocks.Gameplay.Core, que não enxerga o Assembly-CSharp, e um
    /// asmdef único do HUDMobile referenciando o Core seria circular
    /// (HudLocalPlayer -> Core). Namespace e API não mudaram.
    /// </summary>
    public static class HudInputBridge
    {
        private static Vector2 s_Move;
        // Estado da invariante joystick×correr (ver setter de Move):
        // nível anterior acima do limiar (borda) e âncora da posição em
        // que o correr ligou com o joystick já segurado acima dele.
        private static bool s_MoveAboveSprintCancelThreshold;
        private static bool s_SprintCancelAnchorValid;
        private static Vector2 s_SprintCancelAnchor;

        /// <summary>Magnitude de Move acima da qual mexer no joystick
        /// durante a corrida cancela o correr. Espelho de
        /// VirtualJoystick.SprintCancelThreshold /
        /// CoreInputHandler.k_JoystickCancelSprintThreshold (0,20) —
        /// manter em sincronia.</summary>
        private const float JoystickSprintCancelThreshold = 0.20f;
        /// <summary>Deslocamento a partir da âncora (correr ligado com o
        /// joystick já acima do limiar) que conta como "mexer" e cancela.
        /// Espelho de VirtualJoystick.SprintCancelMoveDelta (0,08).</summary>
        private const float JoystickSprintCancelMoveDelta = 0.08f;

        private static bool IsFinite(Vector2 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x)
            && !float.IsNaN(v.y) && !float.IsInfinity(v.y);

        /// <summary>Vetor do joystick virtual, magnitude 0..1 (x = direita,
        /// y = frente). Campo virou propriedade p/ a invariante
        /// "joystick durante a corrida cancela" morar aqui também (antes
        /// só VirtualJoystick/CoreInputHandler, por frame): qualquer
        /// escritor fica sujeito, no ato da escrita, com a MESMA
        /// semântica de lá — BORDA de subida acima do limiar com o
        /// correr ligado cancela (pegar e empurrar, inclusive flick
        /// dentro de um frame); correr ligado com o joystick JÁ segurado
        /// acima do limiar NÃO cancela com o dedo parado (âncora na
        /// posição do ligar, ver SprintHeld) e só cancela ao mexer mais
        /// que o delta a partir dela; abaixo do limiar nunca cancela e
        /// voltar a cruzar é borda nova. Soltar (zero) não religa o
        /// correr. Valor não-finito (NaN/Infinity) vira zero e magnitude
        /// acima de 1 é grampeada: vetor envenenado não fica preso na
        /// ponte envenenando a mescla do handler até o próximo reset.</summary>
        public static Vector2 Move
        {
            get => s_Move;
            set
            {
                Vector2 v = Vector2.zero;
                if (IsFinite(value))
                {
                    v = value;
                    // Componente finito gigante (ex.: 1e38) estouraria
                    // sqrMagnitude p/ Infinity dentro do ClampMagnitude
                    // e voltaria NaN; pré-escalar pela maior componente
                    // mantém o clamp exato e o resultado finito.
                    float maxComponent = Mathf.Max(
                        Mathf.Abs(v.x), Mathf.Abs(v.y));
                    if (maxComponent > 1f)
                        v /= maxComponent;
                    v = Vector2.ClampMagnitude(v, 1f);
                }
                bool above = v.sqrMagnitude
                    > JoystickSprintCancelThreshold
                      * JoystickSprintCancelThreshold;
                if (s_SprintHeld && above)
                {
                    if (!s_MoveAboveSprintCancelThreshold)
                    {
                        // Borda: pegou e empurrou durante a corrida.
                        CancelSprint();
                    }
                    else if (!s_SprintCancelAnchorValid)
                    {
                        // Sem âncora (correr já estava ligado quando o
                        // nível subiu por fora do setter de SprintHeld):
                        // ancora aqui, sem cancelar toque parado.
                        s_SprintCancelAnchor = v;
                        s_SprintCancelAnchorValid = true;
                    }
                    else if ((v - s_SprintCancelAnchor).sqrMagnitude
                             > JoystickSprintCancelMoveDelta
                               * JoystickSprintCancelMoveDelta)
                    {
                        // Mexeu a partir da posição em que o correr ligou.
                        CancelSprint();
                    }
                }
                s_MoveAboveSprintCancelThreshold = above;
                s_Move = v;
            }
        }

        // ================================================================
        // CANCELAMENTO DO CORRER (Frente 7/24 — auditoria): a regra
        // "atirar/socar/mirar/agachar cancela o correr" vivia espalhada
        // nos produtores/integração (ActionButton, HudAimState,
        // CoreInputHandler.CancelSprintOnFireOrJoystick) e tinha furos:
        // (a) atirar/socar só cancelava no próximo Update do handler —
        //     com handler desabilitado (morte/menu/remoto) o latch
        //     sobrevivia e o disco seguia aceso;
        // (b) a guarda "não ligar o correr com o tiro segurado" do
        //     ActionButton só cobria o slot da arma (3), não o soco
        //     desarmado (4);
        // (c) trocar p/ arma/punho com o dedo já no tiro só cancelava
        //     no frame seguinte do handler;
        // (d) ENTRAR na mira cancelava, mas tocar correr JÁ mirando
        //     religava e ninguém cancelava (corrida automática mirando).
        // Agora a invariante mora AQUI, nos setters (API idêntica p/
        // quem lê/escreve — campo virou propriedade): qualquer escritor
        // (botão, integração, HudTestDriver) fica sujeito à mesma regra,
        // no ato da escrita, sem depender de Update/ordem de frame.
        // Os cancelamentos antigos continuam válidos como rede (nível
        // no handler cobre tiro de DISPOSITIVO, que não passa por aqui).
        // O joystick entrou na mesma regra: Move virou propriedade com
        // borda+âncora idênticas às do VirtualJoystick/handler (ver
        // setter de Move) — as cópias de lá viram rede, não fonte única.
        // Morte/menu/respawn: ResetActionInput/ResetAllInput (fim do
        // arquivo) zeram tiro/mira/corrida/Move/look de uma vez; quem
        // detecta morte/menu continua sendo o guarda/integração (esta
        // ponte não enxerga jogador nem GameManager, asmdef sem deps).
        // Velocidades NÃO moram aqui e não mudam: andar 4,2 / correr
        // 6,8 / agachado 4,2x0,40=1,68 m/s no CoreInputHandler.
        // Multiplayer: estado estático LOCAL do dono; nada aqui é
        // replicado (quem sincroniza é o template a partir do input
        // mesclado do owner) — remoto nunca lê esta ponte.
        // ================================================================

        /// <summary>Slot da arma em SelectedSlot (espelho de
        /// CoreInputHandler.k_SlotWeapon — manter em sincronia).</summary>
        private const int SlotWeapon = 3;
        /// <summary>Sentinela desarmado/punho em SelectedSlot (espelho de
        /// CoreInputHandler.k_SlotUnarmed / WeaponHudUpdater.SlotUnarmed
        /// — manter em sincronia). Nele o botão de ação é o soco.</summary>
        private const int SlotUnarmed = 4;

        private static bool s_SprintHeld;
        private static bool s_SprintExhausted;
        private static bool s_FireHeld;
        // Sequência monotônica das TRANSIÇÕES de FireHeld (setter e
        // cortes internos de SelectedSlot/reset/rollback, estes só
        // quando cortam um hold de verdade): distingue hold contínuo
        // de soltar-e-re-pressionar, p/ o rollback do slot pendente
        // descartado não converter ação (ver dispatch de
        // ItemSlotTapped). Reescrever o mesmo valor (republicação em
        // nível do mesmo hold) NÃO incrementa: não é borda nova em
        // nenhum leitor e contá-la cortava hold contínuo no
        // rollback 3↔4, exigindo re-pressionar sem o dedo levantar.
        private static long s_FireHeldWriteSequence;
        private static bool s_CrouchToggled;
        private static bool s_AimingHeld;
        private static int s_SelectedSlot = SlotWeapon;

        /// <summary>Ação primária de verdade em curso: dedo no tiro E
        /// slot que atira (3) ou soca (4). Com kit/energético/granada
        /// (0..2) o botão não atira nem soca, então não cancela o
        /// correr — mesma condição do handler.</summary>
        private static bool PrimaryActionActive =>
            s_FireHeld && (s_SelectedSlot == SlotWeapon
                           || s_SelectedSlot == SlotUnarmed);

        /// <summary>Desliga o correr e o flag visual de exausto junto
        /// (sem isto, religar antes do próximo PublishSprintExhausted
        /// do handler piscava o disco "exausto" por um frame).</summary>
        private static void CancelSprint()
        {
            s_SprintHeld = false;
            s_SprintExhausted = false;
            // Âncora só existe com o correr ligado; esquecer p/ ela não
            // cancelar (nem poupar) o próximo ligar.
            s_SprintCancelAnchorValid = false;
            s_SprintCancelAnchor = Vector2.zero;
        }

        /// <summary>Correr ligado (ALTERNADO pelo botão de correr: um toque
        /// liga, outro desliga — Frente Correr; nome mantido por compat).
        /// Ligado, a integração corre em magnitude cheia e, sem joystick,
        /// para a frente (corrida automática). Atirar/socar (FireHeld),
        /// agachar (CrouchToggled), mirar (AimingHeld) e pegar/mexer no
        /// joystick (setter de Move) desligam isto; sair da mira/levantar/soltar o tiro
        /// NÃO religa. Ligar com a ação primária segurada ou mirando é
        /// RECUSADO no setter (fica desligado, sem efeito parcial: nem
        /// levanta o agachar) — mesma semântica da guarda B3 do
        /// ActionButton, agora também p/ o soco (slot 4) e p/ qualquer
        /// escritor. Ligar ACEITO agachado levanta no ato (última ação
        /// vence, mesmo resultado do segundo passo do ActionButton):
        /// SprintHeld e CrouchToggled nunca coexistem, venha a escrita
        /// de onde vier. Hip-fire não passa por aqui: FireHeld sem
        /// AimingHeld continua atirando e Move continua andando
        /// atirando — só o correr é cancelado/recusado.</summary>
        public static bool SprintHeld
        {
            get => s_SprintHeld;
            set
            {
                if (value && (PrimaryActionActive || s_AimingHeld))
                {
                    CancelSprint();
                    return;
                }
                if (value && !s_SprintHeld)
                {
                    // Ligando agora: se o joystick já está segurado acima
                    // do limiar, ancora na posição atual — dedo parado
                    // segue correndo na direção segurada e só mexer além
                    // do delta cancela (setter de Move). Reescrever true
                    // já ligado NÃO re-ancora: senão um escritor repetindo
                    // o toggle perdoaria o movimento acumulado.
                    s_MoveAboveSprintCancelThreshold = s_Move.sqrMagnitude
                        > JoystickSprintCancelThreshold
                          * JoystickSprintCancelThreshold;
                    s_SprintCancelAnchor = s_Move;
                    s_SprintCancelAnchorValid =
                        s_MoveAboveSprintCancelThreshold;
                }
                s_SprintHeld = value;
                if (value)
                {
                    // Ligar aceito levanta o agachar no ato (ver doc).
                    s_CrouchToggled = false;
                }
                else
                {
                    s_SprintExhausted = false;
                    s_SprintCancelAnchorValid = false;
                    s_SprintCancelAnchor = Vector2.zero;
                }
            }
        }

        /// <summary>Correr pedido mas NÃO correndo de fato (Frente EXAUSTO
        /// VISUAL): exatamente SprintHeld &amp;&amp; !CoreMovement.IsSprinting,
        /// publicado todo frame pela integração (CoreInputHandler, único
        /// escritor — o HUD não enxerga o CoreMovement, asmdefs). Caso
        /// típico: stamina zerou, o template desligou o sprint e o toggle
        /// continua ligado esperando o retry (limiar 5, decisão do Fabio,
        /// INALTERADO — isto é só visual); também cobre ligar o correr já
        /// sem stamina (recusado no &lt;1). Sem isto o disco ativo era
        /// idêntico correndo e exausto, e o ciclo serra 0–5 (corre um
        /// sopro, para, regenera, corre) parecia botão quebrado. Quem lê é
        /// só o visual do botão de correr (disco apagado pulsante); nenhum
        /// sistema de gameplay lê esta flag. Propriedade (não campo) p/
        /// a invariante morar aqui: exausto sem correr ligado não
        /// existe — escrever true com SprintHeld desligado é recusado
        /// (fica false) e desligar/cancelar o correr limpa junto, sem
        /// depender de o leitor exigir os dois nem do próximo frame
        /// do escritor.</summary>
        public static bool SprintExhausted
        {
            get => s_SprintExhausted;
            set => s_SprintExhausted = value && s_SprintHeld;
        }

        /// <summary>Botão de atirar pressionado (segurar). Ligar com a
        /// arma (slot 3) ou o punho (slot 4) selecionado cancela o
        /// correr NO ATO (atirar e socar, mesma ação primária), sem
        /// esperar o Update do handler; com item (0..2) não cancela,
        /// pois nada dispara. Soltar não religa o correr.</summary>
        public static bool FireHeld
        {
            get => s_FireHeld;
            set
            {
                // Só transição conta na sequência (ver campo);
                // o cancelar-correr continua em toda escrita, rede.
                if (value != s_FireHeld)
                {
                    s_FireHeldWriteSequence++;
                    // Pressão NOVA já dentro de cadeia pendente de
                    // slot, num slot primário diferente do
                    // pré-pendente: se a cadeia for descartada e o
                    // rollback restaurar o pré-pendente, o hold não
                    // converte p/ a outra ação (ver dispatch de
                    // ItemSlotTapped). A marca NÃO apaga ao cair o
                    // hold: soltar, corte externo (FireHeld=false
                    // de outro sistema) e reset são a mesma escrita
                    // p/ a ponte, e a trava do soco/restore religa
                    // depois sem pressão nova — apagar aqui (ou no
                    // reset/corte de slot) fazia esse religar já no
                    // slot de origem atravessar o rollback e
                    // converter soco↔tiro fantasma. Ela vive até o
                    // fim da cadeia (finally do dispatch) ou novo
                    // pré-pendente; re-pressionar de verdade dentro
                    // da mesma cadeia síncrona e ter a cadeia
                    // descartada exige re-pressionar após o
                    // rollback (fail-closed, igual ao cruzamento
                    // 3↔4 pela sequência). Cadeia entregue não
                    // corta nada: o finally só limpa a marca.
                    if (value
                        && s_ItemDispatching && s_ItemPending
                        && (s_SelectedSlot == SlotWeapon
                            || s_SelectedSlot == SlotUnarmed)
                        && s_SelectedSlot
                           != s_ItemPendingPreviousSlot)
                        s_ItemPendingFirePressedInOtherSlot = true;
                }
                s_FireHeld = value;
                if (PrimaryActionActive)
                    CancelSprint();
            }
        }

        /// <summary>Sequência monotônica das TRANSIÇÕES de FireHeld,
        /// só leitura (o contador interno do rollback, exposto sem
        /// setter nem callback p/ nenhum assinante reentrar na
        /// ponte). Incrementa uma vez por mudança efetiva de nível,
        /// venha ela do setter ou de corte interno (troca de slot,
        /// rollback de pendente descartado, reset atômico/sessão);
        /// reescrever o mesmo valor NÃO incrementa — republicação em
        /// nível do mesmo hold não é borda nova. Não volta a zero em
        /// reset nem na fronteira de sessão. Uso: quem só amostra o
        /// nível por poll (ActionButtons/trava do soco) guarda o
        /// carimbo junto do gesto e compara no poll seguinte —
        /// nível igual com carimbo diferente prova que houve
        /// corte-e-religar (soltar-e-re-pressionar, reset+trava)
        /// entre as amostras, hold que o nível sozinho lia como
        /// contínuo e que abria a janela estreita do 2º soco; com
        /// FireHeld ligado, o carimbo identifica a época deste hold.
        /// Ler não muda estado nenhum: hip/ADS/soco/tiro, cancelar-
        /// correr e rollback seguem exatamente como estavam.</summary>
        public static long FireHeldTransitionSequence =>
            s_FireHeldWriteSequence;

        /// <summary>Estado agachado (alternado pelo botão de agachar).
        /// Agachar cancela o correr NO ATO, venha a escrita de onde
        /// vier (antes só o ActionButton desligava, num segundo passo
        /// que outro escritor podia esquecer); levantar não religa.</summary>
        public static bool CrouchToggled
        {
            get => s_CrouchToggled;
            set
            {
                s_CrouchToggled = value;
                if (value)
                    CancelSprint();
            }
        }

        /// <summary>Espelho do estado de mira p/ a invariante do correr:
        /// ligar cancela o correr e, enquanto ligado, SprintHeld recusa
        /// religar (fecha o furo de tocar correr já mirando); desligar
        /// NÃO religa o correr nem corta tiro/Move/look — hip-fire e
        /// ADS movem e giram atirando, só o correr é barrado.
        /// QUEM PUBLICA (já publicado, fora deste arquivo):
        /// HudAimState.SetAiming — único caminho de entrada/saída da
        /// mira (Toggle/Reset passam por ele) — escreve aqui o mesmo
        /// valor em toda chamada, inclusive no no-op, e o AimButton
        /// republica em nível como rede. Não escrever de outro lugar
        /// nem valor próprio: espelho divergente travaria o correr.
        /// SEM LATCH: ResetActionInput/ResetAllInput zeram este
        /// espelho junto c/ tiro/correr/Move/look/posse, então pós-
        /// reset o correr volta a ligar sem depender de republicação;
        /// quem chama o reset continua devendo HudAimState.Reset()
        /// p/ a mira de verdade sair do ADS (ver seção de resets).
        /// ADS SÓ COM ARMA: ligar fora do slot 3 (item/punho, onde
        /// CanAimNow já barra a mira de verdade) é RECUSADO e o
        /// espelho fica false — aceitar travava o correr por uma
        /// mira impossível e, ao voltar p/ arma, ressuscitava ADS
        /// sem toque novo. Sair do slot 3 limpa o espelho no ato
        /// (setter de SelectedSlot), mesmo p/ escritor direto que
        /// não dispara ItemSlotTapped nem passa pelo AimButton.
        /// Quem publica de verdade (HudAimState.PublishMirror) só
        /// liga já no slot 3 e ainda escreve SprintHeld=false em
        /// seguida, então a recusa não afrouxa o cancelar-correr
        /// do ADS legítimo; republicação em nível do AimButton
        /// religa o espelho se a mira real seguir ligada na arma.</summary>
        public static bool AimingHeld
        {
            get => s_AimingHeld;
            set
            {
                // Mira impossível sem arma: recusar (ver doc).
                s_AimingHeld = value && s_SelectedSlot == SlotWeapon;
                if (s_AimingHeld)
                    CancelSprint();
            }
        }

        private static Vector2 s_LookDelta;

        /// <summary>Teto de magnitude (px) do delta/acumulado de look.
        /// Delta de dedo real é limitado pela tela (arrastar a tela
        /// inteira num frame já é ~largura); 16384 dá margem folgada
        /// p/ qualquer tela/frame e p/ a reescala de sensibilidade da
        /// CameraDragArea (consume+add ×2 do pendente legítimo, que
        /// nunca chega perto do teto). Sem teto, um delta finito
        /// gigante (ex.: 3e38 injetado/corrompido) passava no
        /// IsFinite, acumulava e estourava p/ Infinity/NaN só no
        /// consumidor (delta × escala) — câmera envenenada mesmo com
        /// a ponte "finita". Com o teto, ConsumeLookDelta devolve no
        /// máximo isto, e o produto no handler fica finito.</summary>
        private const float MaxLookDeltaMagnitude = 16384f;

        // Grampeia sem estourar: pré-escalar pela maior componente
        // (como no setter de Move) evita sqrMagnitude Infinity
        // dentro do ClampMagnitude com componente gigante.
        private static Vector2 ClampLookDelta(Vector2 v)
        {
            float maxComponent = Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
            if (maxComponent > MaxLookDeltaMagnitude)
                v *= MaxLookDeltaMagnitude / maxComponent;
            return Vector2.ClampMagnitude(v, MaxLookDeltaMagnitude);
        }

        /// <summary>
        /// Acumula delta de arrastar a câmera (pixels de tela) SEM
        /// arbitragem. Só para injeção de teste (HudTestDriver, script
        /// look=dx,dy — não é um dedo) e p/ a reescala de
        /// sensibilidade da CameraDragArea (consume+add do pendente
        /// já arbitrado). Dedos de verdade (área livre e botão de
        /// tiro-joystick) usam TryAddLookDelta: se os dois somassem
        /// direto aqui, dois dedos arrastando ao mesmo tempo dobravam
        /// o giro (ver arbitragem abaixo).
        /// </summary>
        public static void AddLookDelta(Vector2 delta)
        {
            // Delta não-finito envenenaria o acumulado até o consumo
            // (câmera NaN); descartar na entrada. Delta/acumulado são
            // grampeados ao teto (ClampLookDelta): soma que estouraria
            // p/ Infinity vira o teto na mesma direção, então
            // ConsumeLookDelta nunca devolve NaN/Infinity nem valor
            // que estoure no consumidor.
            if (!IsFinite(delta))
                return;
            s_LookDelta = ClampLookDelta(
                s_LookDelta + ClampLookDelta(delta));
        }

        // ================================================================
        // ARBITRAGEM DO GIRO (Frente Arbitragem Look — achado: dedo no
        // tiro arrastável + dedo na área livre somavam os deltas e o giro
        // dobrava). Há DOIS produtores de look por dedo na nossa camada:
        // a CameraDragArea (área livre, metade direita) e o botão de
        // atirar-joystick (ActionButton FireHold). Cada um já arbitrava
        // os próprios dedos (só o primeiro gira), mas um não enxergava o
        // outro — os dois alimentavam AddLookDelta ao mesmo tempo.
        //
        // ESCOLHA DOCUMENTADA: o PRIMEIRO dedo que começar a ARRASTAR
        // (de qualquer uma das duas fontes) vira dono do giro até
        // levantar; o outro dedo NÃO soma delta enquanto isso, mas
        // mantém todas as outras funções (o dedo do tiro continua
        // atirando; o da área livre só não gira). Sem roubo no meio do
        // gesto: trocar de dono com os dois dedos abaixados faria a
        // câmera mudar de "mão" sem o jogador pedir. Quando o dono
        // levanta, o outro dedo — se ainda estiver abaixado e arrastar
        // de novo — assume no próximo evento de drag, sem salto (os
        // produtores descartam o delta suprimido e limpam o flag de
        // primeiro evento, então nada acumulado é despejado na troca).
        //
        // A posse é reivindicada no primeiro delta de drag, NÃO no
        // PointerDown: segurar o tiro parado não bloqueia olhar com
        // outro dedo na área livre, e vice-versa. O joystick esquerdo
        // não participa (Move é outro canal): joystick + tiro e
        // joystick + área livre seguem simultâneos como antes.
        //
        // Quem reivindica é responsável por liberar em TODOS os caminhos
        // de fim de gesto (PointerUp/EndDrag, ForceRelease/watchdogs,
        // OnDisable) via ReleaseLook — posse vazada bloquearia o giro
        // da outra fonte para sempre. ReleaseLook só solta se a posse
        // for exatamente dessa fonte+pointerId, então liberar duas
        // vezes é inofensivo e nunca rouba a posse da OUTRA fonte.
        // Limite conhecido (ABA): fonte+pointerId não distingue
        // gestos — um release OBSOLETO repetido depois de a mesma
        // fonte reivindicar de novo com o mesmo pointerId reciclado
        // soltaria a posse do gesto novo (e o outro dedo poderia
        // reivindicar no meio dele). A ponte não tem como separar os
        // dois releases (mesma assinatura, sem token de gesto e os
        // produtores não passariam um), então quem produz encerra
        // cada gesto uma vez só: os caminhos de fim são idempotentes
        // no produtor (esquece o pointerId ao encerrar) e nenhum
        // watchdog repete release de gesto já esquecido.
        //
        // SEM LEASE/TIMEOUT NESTA PONTE (Frente Robustez Look, decisão
        // documentada): um timeout por ausência de delta quebraria a
        // regra acima — dono segurando o dedo PARADO enquanto o outro
        // arrasta continua dono, e parado é indistinguível de morto
        // para quem só vê deltas. Um lease renovado por heartbeat do
        // produtor só duplicaria o watchdog do produtor. E a ponte não
        // tem como conferir o dedo real: este asmdef não referencia o
        // InputSystem e ela só conhece fonte+pointerId (sem device/
        // touchId). A rede de segurança fica nos produtores, que leem
        // o dispositivo: CameraDragArea.PollActivePointer (Touchscreen
        // real, espelho do VirtualJoystick) + sceneLoaded/Unloaded;
        // o ActionButton precisa do espelho equivalente (pendente).
        // ================================================================

        /// <summary>Fonte de um dedo que gira a câmera (arbitragem).</summary>
        public enum LookSource
        {
            /// <summary>Sem dono: nenhum dedo arrastando.</summary>
            None,
            /// <summary>Dedo na área livre (CameraDragArea).</summary>
            FreeArea,
            /// <summary>Dedo no botão de atirar-joystick (ActionButton).</summary>
            FireButton,
        }

        private static LookSource s_LookOwnerSource;
        private static int s_LookOwnerPointerId;

        /// <summary>Fonte dona do giro agora (None = livre). Só leitura,
        /// p/ diagnóstico/teste; quem muda é TryAddLookDelta/ReleaseLook.</summary>
        public static LookSource LookOwner => s_LookOwnerSource;

        /// <summary>PointerId do dono do giro (só vale com
        /// LookOwner != None; livre devolve 0, que também é um id
        /// legítimo de dono). Só leitura, p/ diagnóstico e p/ a
        /// limpeza EXATA de posse forjada/vazada sem reset:
        /// ReleaseLook(LookOwner, LookOwnerPointerId) solta a posse
        /// corrente qualquer que seja o id — sem isto, quem limpa
        /// resíduo de assinante (ex.: assentamento de morte/menu)
        /// só conseguia tentar o id 0 e posse forjada com id != 0
        /// ficava bloqueando a outra fonte até o watchdog do
        /// produtor. Não é token de gesto (ver ABA acima): ler e
        /// liberar continua sendo ato de quem sabe que a posse é
        /// resíduo, não de quem quer roubar o giro.</summary>
        public static int LookOwnerPointerId => s_LookOwnerPointerId;

        /// <summary>
        /// Tenta somar o delta de um dedo ao giro, arbitrando entre as
        /// fontes: sem dono (ou já dono), reivindica/mantém a posse e
        /// soma; se o outro dedo é o dono, descarta o delta e retorna
        /// false. Delta zero não reivindica posse (dedo parado não
        /// bloqueia o outro). Retorna true se o delta foi somado.
        /// </summary>
        public static bool TryAddLookDelta(LookSource source, int pointerId, Vector2 delta)
        {
            // !IsFinite primeiro: NaN passaria no <= 0 (comparação falsa),
            // reivindicaria a posse e envenenaria o acumulado. Fonte fora
            // do enum (cast inválido) também não reivindica: posse
            // bogus bloquearia as duas fontes reais p/ sempre. Delta
            // acima do teto também não reivindica nem soma: dedo real
            // não produz isso (limitado pela tela) — é evento
            // corrompido/injetado, e aceitá-lo grampeado daria a posse
            // a um gesto bogus bloqueando o dedo legítimo do outro.
            // O teto é de MAGNITUDE, não por componente: a diagonal
            // (16384,16384) passava no teste por componente e
            // reivindicava a posse com magnitude ~23170. A ordem dos
            // testes importa: o por-componente vem antes e curto-
            // circuita, então sqrMagnitude só roda com componentes
            // já limitadas e nunca estoura p/ Infinity.
            if ((source != LookSource.FreeArea
                 && source != LookSource.FireButton)
                || !IsFinite(delta)
                || Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y))
                   > MaxLookDeltaMagnitude
                || delta.sqrMagnitude <= 0f
                || delta.sqrMagnitude
                   > MaxLookDeltaMagnitude * MaxLookDeltaMagnitude)
                return false;
            if (s_LookOwnerSource != LookSource.None &&
                (s_LookOwnerSource != source || s_LookOwnerPointerId != pointerId))
                return false; // outro dedo é o dono do giro: não somar
            // Acumulado grampeado ao teto: muitos eventos legítimos
            // antes do consumo somam até o teto na mesma direção, sem
            // estourar no consumidor nem perder a posse no meio do
            // gesto (rejeitar a soma soltaria o dono de verdade).
            s_LookOwnerSource = source;
            s_LookOwnerPointerId = pointerId;
            s_LookDelta = ClampLookDelta(s_LookDelta + delta);
            return true;
        }

        /// <summary>
        /// Libera a posse do giro se ela for dessa fonte+pointerId.
        /// Idempotente e seguro chamar sem posse ou com posse da outra
        /// fonte (não faz nada) — os produtores chamam em todos os
        /// caminhos de fim de gesto sem precisar saber se chegaram a
        /// reivindicar, mas encerram cada gesto uma vez só: release
        /// obsoleto repetido após a mesma fonte reivindicar com o
        /// mesmo pointerId reciclado soltaria o gesto novo (ABA, ver
        /// arbitragem acima).
        /// </summary>
        public static void ReleaseLook(LookSource source, int pointerId)
        {
            if (source == LookSource.None)
                return;
            if (s_LookOwnerSource == source && s_LookOwnerPointerId == pointerId)
            {
                s_LookOwnerSource = LookSource.None;
                s_LookOwnerPointerId = 0;
            }
        }

        /// <summary>Lê e zera o delta de câmera acumulado.</summary>
        public static Vector2 ConsumeLookDelta()
        {
            Vector2 d = s_LookDelta;
            s_LookDelta = Vector2.zero;
            return d;
        }

        public static event Action JumpPressed;

        // Dispatch dos dois eventos isolado por assinante e com
        // reentrada coalescida (mesmo espírito do HudAimState):
        // Invoke() cru parava no primeiro assinante que lançasse —
        // os seguintes nunca recebiam (ex.: AimButton sem o corte
        // de mira do ItemSlotTapped, handler sem o pulo) e a
        // exceção vazava p/ o produtor do toque. Reentrada
        // (assinante disparando de novo) não recursa nem entrega
        // payload velho depois do novo: vira rodada pendente
        // entregue ao fim da atual, com teto anti-ping-pong.
        // RESET NO MEIO DO DISPATCH (morte/menu detectados por um
        // assinante): a entrega em voo é input de ANTES do reset e
        // não atravessa — assinantes restantes da rodada não
        // recebem e rodada pendente pedida antes do reset é
        // descartada (senão pulo/slot da vida anterior agia depois
        // do ResetAllInput, latch pelo evento). Raise novo DEPOIS
        // do reset, mesmo reentrante na mesma pilha, é input novo:
        // o carimbo de geração dele é o corrente e ele é entregue
        // na rodada seguinte a todos. Sem reset, nada muda.
        // ASSINATURA VALE PELO TEMPO DO RAISE: a lista de entrega de
        // cada rodada é capturada no Raise dela (o reentrante
        // captura a dele p/ a rodada pendente) e quem assina depois
        // — inclusive entre o Raise pendente e a entrega dele —
        // não recebe payload anterior à assinatura (handler recém-
        // habilitado pulando/trocando de slot por toque de antes de
        // ele existir; quem assina lê o nível corrente, SelectedSlot,
        // ao habilitar). E quem DESASSINA durante a rodada não
        // recebe a vez dele: o snapshot cru do GetInvocationList
        // entregava a assinante já removido (OnDisable de objeto
        // desativado/destruído por outro assinante rodando e
        // religando latch). A conferência é por contagem de
        // ocorrências (assinatura duplicada removida uma vez perde
        // só uma entrega) e só roda se o delegate do evento mudou
        // desde a captura — sem mutação, custo zero além da
        // comparação de referência. Remover e reassinar antes da
        // vez mantém a entrega (contagem igual, indistinguível).
        // SLOT PENDENTE DESCARTADO NÃO FICA APLICADO: o Raise de
        // slot seleciona ANTES de entregar (inclusive o reentrante,
        // cuja entrega é a rodada pendente), então descartar a
        // entrega sem desfazer a seleção deixava a ponte num slot
        // que nenhum assinante recebeu (desync/latch pós-reset, e
        // idem no descarte pelo teto anti-ping-pong). Ao descartar,
        // o slot volta ao estado PRÉ-PENDENTE (ver abaixo) pelo
        // SETTER de SelectedSlot (não só o backing): o rollback é uma
        // transição como outra qualquer e precisa dos mesmos
        // cortes dela — sem isto, input legítimo pós-reset feito
        // ainda no slot pendente atravessava o rollback furando a
        // invariante (mira ligada na arma pendente seguia ligada
        // no item/punho restaurado, travando o correr e
        // ressuscitando o ADS ao voltar p/ arma; tiro+corrida
        // ligados no item pendente viravam hip-fire correndo na
        // arma restaurada, sem toque novo). Os cortes que a
        // seleção pendente já fez (FireHeld cortado na transição
        // p/ item/arma, espelho de mira limpo fora da arma,
        // corrida cancelada) NÃO são desfeitos pelo rollback,
        // pois ressuscitar tiro/mira/corrida seria o latch
        // inverso; re-pressionar/re-mirar é o caminho seguro. A
        // transição arma↔punho do rollback é a exceção que o setter
        // NÃO corta (hold atravessa 3↔4 de propósito numa troca do
        // jogador): tiro pressionado JÁ no slot pendente (ex.:
        // soco pós-reset no punho pendente) viraria tiro de arma
        // ao restaurar, e vice-versa, sem troca nenhuma do jogador
        // — conversão fantasma. Por isso o rollback corta o
        // FireHeld ao cruzar 3↔4 se houve TRANSIÇÃO dele desde o
        // pré-pendente (sequência capturada no Raise reentrante,
        // mesmo padrão da do slot: soltar-e-re-pressionar no
        // pendente também corta); hold contínuo desde antes do
        // pendente atravessa e é restaurado como estava, mesmo com
        // reescrita do mesmo valor no meio (republicação em nível
        // não é borda nova). Cadeia coalescida que VOLTA ao slot
        // de origem (pré-pendente 4 → pendente 3 → pendente 4)
        // escapava desse corte: os extremos são iguais, mas o
        // tiro foi pressionado no slot intermediário nunca
        // entregue e o rollback o convertia na outra ação. A
        // marca s_ItemPendingFirePressedInOtherSlot (setter de
        // FireHeld) registra a pressão nova em slot primário
        // diferente do pré-pendente durante a cadeia e o rollback
        // corta por ela também. A marca sobrevive a soltar, a
        // corte externo, a corte interno de slot (item
        // intermediário na cadeia) e a reset: todos derrubam o
        // hold sem encerrar a cadeia, e a trava do soco/restore
        // pode religar já no slot de origem antes do rollback —
        // com a marca apagada no corte, esse religar convertia
        // a ação fantasma (resíduo do corte externo). Só o fim
        // da cadeia (finally) ou novo pré-pendente a limpa;
        // cadeia ENTREGUE não corta (troca 3↔4 entregue preserva
        // o hold de propósito) e hold nascido na origem, sem
        // pressão no outro slot, atravessa igual. O
        // rollback só vale se a última escrita aceita de
        // SelectedSlot ainda é a do próprio pendente (sequência
        // monotônica de escrita do setter, gravada no Raise
        // reentrante): qualquer escrita posterior — direta ou
        // outro Raise, mesmo com o mesmo valor, na mesma geração
        // ou pós-reset — é input mais novo que o pendente e
        // fica (reset preserva SelectedSlot; desfazer escrita
        // direta pelo rollback era latch inverso). Carimbo por
        // GERAÇÃO não bastava: escrita direta com o mesmo valor
        // na mesma geração era indistinguível da do pendente e
        // o rollback a desfazia.
        // ESCRITA DIRETA NO MEIO DA RODADA também supera o
        // payload: assinante que escreve SelectedSlot=1 durante
        // a entrega do 3 já mudou a seleção que os leitores em
        // nível enxergam, então quem ainda não recebeu pula o 3
        // velho (recebê-lo dizia "arma" com o slot já no item,
        // ex.: AimButton sem o corte de mira) — mesma regra do
        // Raise reentrante, detectada pelo valor corrente
        // divergir do payload (vai-e-volta p/ o mesmo slot
        // mantém a entrega, o payload segue corrente). Pelo
        // mesmo motivo o alvo do rollback é o estado
        // PRÉ-PENDENTE (slot antes da seleção pendente,
        // capturado no Raise reentrante), não o último
        // entregue: escrita direta entre a rodada entregue e o
        // Raise pendente (ou entre dois Raises coalescidos) já
        // é seleção vigente p/ quem lê em nível, e voltar ao
        // último entregue a desfazia — latch inverso igual ao
        // da escrita posterior. Sem escrita direta no meio, o
        // pré-pendente É o slot da rodada corrente e nada muda;
        // Raises coalescidos sem escrita no meio mantêm o
        // pré-pendente do primeiro (os intermediários também
        // foram descartados). Raise novo pós-reset substituindo
        // pendente descartado pelo reset HERDA o pré-pendente
        // dele (slot e sequência do FireHeld) quando nenhuma
        // escrita direta interveio: capturar o estado corrente
        // fazia o rollback de um descarte posterior (segundo
        // reset) ressuscitar a seleção pré-reset que ninguém
        // recebeu (ex.: item pendente voltando após a morte,
        // bloqueando o tiro). Escrita direta pós-reset no
        // meio legitima o estado corrente como pré-pendente
        // (sequência diverge, captura normal).
        // JUMP PENDENTE DESCARTADO NÃO LEVANTA: o "pular levanta"
        // (CrouchToggled=false) só roda no início de uma rodada
        // ENTREGUE, não na entrada do Raise — raise reentrante
        // cuja rodada o reset/teto descarta não pode deixar o
        // personagem em pé como latch de um pulo que ninguém
        // recebeu (ResetActionInput preserva a postura).
        private const int MaxEventDispatchRounds = 16;
        private static long s_ResetGeneration;

        private static void InvokeIsolated(Delegate handler, object arg)
        {
            try
            {
                if (handler is Action<int> slotHandler)
                    slotHandler((int)arg);
                else
                    ((Action)handler)();
            }
            catch (Exception error)
            {
                try { Debug.LogException(error); }
                catch { /* log quebrado não aborta a entrega */ }
            }
        }

        // Assinante da rodada ainda está assinado na vez dele?
        // (ver ASSINATURA VALE PELO TEMPO DO RAISE acima). Delegate
        // imutável: referência igual = ninguém assinou/desassinou
        // desde a captura e a entrega é a do snapshot. Mudou:
        // contagem de ocorrências — a ocorrência de índice i do
        // snapshot só entrega se a lista corrente ainda tem pelo
        // menos i+1 ocorrências daquele assinante (remover uma de
        // duas assinaturas iguais perde só a segunda entrega).
        private static bool IsStillSubscribed(
            Delegate capturedDelegate, Delegate[] captured,
            int index, Delegate currentDelegate)
        {
            if (ReferenceEquals(capturedDelegate, currentDelegate))
                return true;
            if (currentDelegate == null)
                return false;
            Delegate[] current = currentDelegate.GetInvocationList();
            int inCurrent = 0;
            for (int i = 0; i < current.Length; i++)
                if (current[i].Equals(captured[index]))
                    inCurrent++;
            int upToIndex = 0;
            for (int i = 0; i <= index; i++)
                if (captured[i].Equals(captured[index]))
                    upToIndex++;
            return inCurrent >= upToIndex;
        }

        private static bool s_JumpDispatching;
        private static bool s_JumpPending;
        private static long s_JumpPendingGeneration;
        // Lista de entrega capturada no Raise pendente (tempo de
        // assinatura da rodada seguinte); limpa no fim do dispatch
        // e no reset, p/ não segurar assinante além da entrega.
        private static Delegate s_JumpPendingDelegate;
        private static Delegate[] s_JumpPendingHandlers;

        /// <summary>Pulo tocado. Levanta o agachar no início de cada
        /// rodada ENTREGUE, antes dos assinantes (mesma semântica do
        /// ActionButton JumpTap: "pular levanta e pula"), p/ qualquer
        /// escritor — sem isto, um Raise direto (teste/integração)
        /// pulava agachado, estado que o botão nunca produz e que o
        /// handler não barra. Raise reentrante pendente NÃO levanta
        /// na entrada: se o reset/teto descartar a rodada dele, o
        /// agachar fica como o reset deixou (sem latch de pulo não
        /// entregue). Correr NÃO é cancelado (pulo correndo é
        /// legítimo) e tiro/mira seguem como estão — hip/ADS pulam,
        /// movem e giram atirando. Assinante que lança não bloqueia
        /// os outros nem vaza p/ o produtor; Raise reentrante
        /// coalesce numa rodada extra.</summary>
        public static void RaiseJumpPressed()
        {
            if (s_JumpDispatching)
            {
                s_JumpPending = true;
                s_JumpPendingGeneration = s_ResetGeneration;
                // Entrega da rodada pendente é p/ quem já assinava
                // neste Raise (ver acima); Raise coalescido novo
                // recaptura, pois o payload entregue é o dele.
                s_JumpPendingDelegate = JumpPressed;
                s_JumpPendingHandlers =
                    JumpPressed?.GetInvocationList();
                return;
            }
            s_JumpDispatching = true;
            try
            {
                int rounds = 0;
                Delegate roundDelegate = JumpPressed;
                Delegate[] handlers =
                    roundDelegate?.GetInvocationList();
                while (true)
                {
                    s_JumpPending = false;
                    // Rodada entregue levanta (ver doc); pendente
                    // descartado nunca chega aqui.
                    s_CrouchToggled = false;
                    long roundGeneration = s_ResetGeneration;
                    if (handlers != null)
                        for (int i = 0; i < handlers.Length; i++)
                        {
                            // Reset no meio da rodada: o resto da
                            // entrega é input pré-reset (ver acima).
                            if (s_ResetGeneration != roundGeneration)
                                break;
                            // Desassinou durante a rodada: pula só
                            // a vez dele, os demais recebem.
                            if (!IsStillSubscribed(
                                    roundDelegate, handlers, i,
                                    JumpPressed))
                                continue;
                            InvokeIsolated(handlers[i], null);
                        }
                    rounds++;
                    if (!s_JumpPending
                        || s_JumpPendingGeneration != s_ResetGeneration
                        || rounds >= MaxEventDispatchRounds)
                        break;
                    roundDelegate = s_JumpPendingDelegate;
                    handlers = s_JumpPendingHandlers;
                }
            }
            finally
            {
                s_JumpDispatching = false;
                s_JumpPending = false;
                s_JumpPendingDelegate = null;
                s_JumpPendingHandlers = null;
            }
        }

        /// <summary>Slot do inventário rápido tocado (0=kit médico, 1=energético, 2=granada, 3=arma, 4=punho). Payload fora do domínio 0..4 é IGNORADO (sem selecionar, sem evento, sem cortar tiro/look): grampear transformava lixo em ação de verdade — Raise(-1) virava toque no kit (assinante curando sem toque) e Raise(99) virava punho. Seleciona o slot ANTES de disparar: os produtores já escreviam SelectedSlot=slot antes do Raise, então p/ eles nada muda; um escritor que só disparasse o evento deixava assinantes agindo sobre um slot que não era o selecionado (e, p/ item, sem o corte de tiro do setter).</summary>
        public static event Action<int> ItemSlotTapped;

        private static bool s_ItemDispatching;
        private static bool s_ItemPending;
        private static int s_ItemPendingSlot;
        private static long s_ItemPendingGeneration;
        // Lista de entrega capturada no Raise pendente (tempo de
        // assinatura da rodada seguinte, como no pulo); limpa no
        // fim do dispatch e no reset.
        private static Delegate s_ItemPendingDelegate;
        private static Delegate[] s_ItemPendingHandlers;
        // Sequência monotônica das escritas aceitas de SelectedSlot
        // (setter incrementa a cada uma, mesmo p/ o mesmo valor) e
        // a sequência da escrita do pendente corrente: o rollback
        // do pendente descartado só roda se a última escrita ainda
        // é a dele — qualquer escrita posterior, mesmo valor/
        // geração, é input mais novo e fica (ver dispatch acima).
        private static long s_SelectedSlotWriteSequence;
        private static long s_ItemPendingSlotWriteSequence;
        // Slot vigente antes da seleção pendente (alvo do
        // rollback se a rodada pendente for descartada): captura
        // no Raise reentrante, preservando escrita direta
        // anterior ao pendente (ver dispatch acima).
        private static int s_ItemPendingPreviousSlot;
        // Sequência de escrita do FireHeld no pré-pendente (mesma
        // captura acima): escrita posterior = tiro pressionado (ou
        // solto-e-re-pressionado) já no slot pendente, que o
        // rollback 3↔4 corta p/ não converter soco↔tiro (ver
        // dispatch acima).
        private static long s_ItemPendingPreviousFireHeldWriteSequence;
        // Tiro pressionado (transição p/ true) durante a cadeia
        // pendente num slot primário diferente do pré-pendente:
        // o rollback corta por esta marca mesmo quando a cadeia
        // coalescida volta ao slot de origem e os extremos não
        // cruzam 3↔4 (ver dispatch acima). NÃO limpa ao soltar,
        // em corte externo/interno nem em reset (o religar da
        // trava/restore na origem converteria a ação); limpa só
        // ao capturar novo pré-pendente, no fim do dispatch e
        // na fronteira de sessão — nunca sobrevive à cadeia.
        private static bool s_ItemPendingFirePressedInOtherSlot;

        public static void RaiseItemSlotTapped(int slot)
        {
            if (slot < 0 || slot > SlotUnarmed)
                return;
            // Estado pré-seleção p/ o rollback do pendente
            // descartado (só usado na reentrada, abaixo).
            int previousSlot = s_SelectedSlot;
            long previousWriteSequence = s_SelectedSlotWriteSequence;
            long previousFireHeldWriteSequence = s_FireHeldWriteSequence;
            SelectedSlot = slot;
            if (s_ItemDispatching)
            {
                // Reentrada: a seleção já valeu acima; a entrega
                // coalesce na próxima rodada (só o slot mais novo),
                // sem recursar nem entregar o velho depois dele.
                // Se a rodada for descartada (reset/teto), a seleção
                // é desfeita no finally do dispatch externo, de
                // volta ao pré-pendente: captura aqui quando este
                // Raise abre a cadeia pendente ou quando uma
                // escrita direta interveio desde a seleção
                // pendente anterior (o pré-pendente passa a ser
                // ela); Raise coalescido logo após o pendente —
                // inclusive input novo pós-reset substituindo
                // pendente que o reset descartou, sem escrita
                // direta no meio — mantém o pré-pendente
                // original, pois o intermediário também foi
                // descartado e capturá-lo o ressuscitaria no
                // rollback de um descarte posterior (ver acima).
                if (!s_ItemPending
                    || previousWriteSequence
                       != s_ItemPendingSlotWriteSequence)
                {
                    s_ItemPendingPreviousSlot = previousSlot;
                    s_ItemPendingPreviousFireHeldWriteSequence =
                        previousFireHeldWriteSequence;
                    // Pré-pendente novo (cadeia nova ou escrita
                    // direta legitimando o estado): marca da cadeia
                    // anterior não vale p/ esta.
                    s_ItemPendingFirePressedInOtherSlot = false;
                }
                s_ItemPending = true;
                s_ItemPendingSlot = slot;
                s_ItemPendingGeneration = s_ResetGeneration;
                // Entrega da rodada pendente é p/ quem já assinava
                // neste Raise (ver dispatch acima); Raise coalescido
                // novo recaptura, pois o payload entregue é o dele.
                s_ItemPendingDelegate = ItemSlotTapped;
                s_ItemPendingHandlers =
                    ItemSlotTapped?.GetInvocationList();
                // Sequência da escrita feita logo acima: é ela que
                // o rollback pode desfazer, e só ela.
                s_ItemPendingSlotWriteSequence =
                    s_SelectedSlotWriteSequence;
                return;
            }
            s_ItemDispatching = true;
            try
            {
                int deliver = slot;
                int rounds = 0;
                Delegate roundDelegate = ItemSlotTapped;
                Delegate[] handlers =
                    roundDelegate?.GetInvocationList();
                while (true)
                {
                    s_ItemPending = false;
                    long roundGeneration = s_ResetGeneration;
                    if (handlers != null)
                        for (int i = 0; i < handlers.Length; i++)
                        {
                            // Superado no meio da rodada: quem ainda
                            // não recebeu pula o slot velho e recebe
                            // só o novo na rodada seguinte. Escrita
                            // direta de SelectedSlot no meio da
                            // rodada supera igual (slot corrente
                            // diverge do payload; sem rodada
                            // seguinte, pois escrita direta não é
                            // evento — quem lê em nível já vê o
                            // novo). Reset no meio da rodada: idem,
                            // o resto é input pré-reset e não
                            // atravessa (ver acima).
                            if (s_ItemPending
                                || s_SelectedSlot != deliver
                                || s_ResetGeneration != roundGeneration)
                                break;
                            // Desassinou durante a rodada: pula só
                            // a vez dele, os demais recebem.
                            if (!IsStillSubscribed(
                                    roundDelegate, handlers, i,
                                    ItemSlotTapped))
                                continue;
                            InvokeIsolated(handlers[i], deliver);
                        }
                    rounds++;
                    if (!s_ItemPending
                        || s_ItemPendingGeneration != s_ResetGeneration
                        || rounds >= MaxEventDispatchRounds)
                        break;
                    deliver = s_ItemPendingSlot;
                    roundDelegate = s_ItemPendingDelegate;
                    handlers = s_ItemPendingHandlers;
                }
            }
            finally
            {
                // Rodada pendente descartada (reset no meio ou teto
                // anti-ping-pong): desfazer a seleção dela, de volta
                // ao estado pré-pendente capturado no Raise
                // reentrante, PELO SETTER — o rollback
                // é uma transição e aplica os cortes dela (mira
                // fora da arma limpa, tiro item<->arma/punho cortado,
                // corrida cancelada se a ação primária ficar ativa)
                // sobre o estado corrente, sem ressuscitar
                // tiro/mira/corrida cortados pela seleção pendente
                // (ver comentário do dispatch). Só desfaz se a
                // última escrita aceita ainda é a do pendente
                // (sequência igual): escrita posterior qualquer —
                // direta mesmo valor/geração, vai-e-volta, pós-
                // reset — é input mais novo e não é desfeita.
                if (s_ItemPending
                    && s_SelectedSlot == s_ItemPendingSlot
                    && s_SelectedSlotWriteSequence
                       == s_ItemPendingSlotWriteSequence)
                {
                    // Cruzar arma↔punho no rollback não converte a
                    // ação: tiro escrito desde o pré-pendente foi
                    // pressionado no slot pendente e corta aqui (o
                    // setter preserva 3↔4 de propósito p/ troca do
                    // jogador); hold contínuo sem escrita atravessa.
                    bool crossesWeaponUnarmed =
                        (s_ItemPendingSlot == SlotWeapon
                         && s_ItemPendingPreviousSlot == SlotUnarmed)
                        || (s_ItemPendingSlot == SlotUnarmed
                            && s_ItemPendingPreviousSlot == SlotWeapon);
                    SelectedSlot = s_ItemPendingPreviousSlot;
                    if (s_FireHeld
                        && ((crossesWeaponUnarmed
                             && s_FireHeldWriteSequence
                                != s_ItemPendingPreviousFireHeldWriteSequence)
                            // Cadeia que voltou ao slot de origem:
                            // extremos iguais, mas a pressão nasceu
                            // no slot intermediário não entregue.
                            || s_ItemPendingFirePressedInOtherSlot))
                    {
                        s_FireHeld = false;
                        s_FireHeldWriteSequence++;
                    }
                }
                s_ItemDispatching = false;
                s_ItemPending = false;
                s_ItemPendingFirePressedInOtherSlot = false;
                s_ItemPendingDelegate = null;
                s_ItemPendingHandlers = null;
            }
        }

        /// <summary>Slot atualmente selecionado no inventário rápido
        /// (3 = arma, como na referência; 4 = punho desarmado).
        /// Valor fora de 0..4 é IGNORADO na escrita (slot atual,
        /// FireHeld e look intactos): grampear transformava slot
        /// envenenado em ação — 99 virava punho (4) e, com o dedo
        /// já no tiro-joystick, PrimaryActionActive ligava sem
        /// toque novo; -1 virava kit (0) cortando o tiro à toa.
        /// Ignorar mantém o slot válido anterior, que é o único
        /// estado que handler/hip-fire sabem ler (só disparam em
        /// 3/4). Trocar de arma/punho p/ ITEM (0..2) corta o
        /// FireHeld no ato, na ponte: antes quem cortava era
        /// só o produtor (HandleSlotTapped) e a rede de nível do
        /// HealthInventoryUpdater.Update — um escritor que trocasse o
        /// slot por fora e voltasse p/ arma/punho antes desse Update
        /// (ou com ele desabilitado) retomava o tiro/soco sem toque
        /// novo, latch fantasma inclusive da trava do soco sem dedo.
        /// O sentido INVERSO tinha o mesmo furo e agora também corta:
        /// pressionar o botão JÁ em slot de item liga o FireHeld (é o
        /// que sustenta o tiro-joystick arrastável; quem corta em
        /// nível é o Update citado) — mas equipar arma/punho com esse
        /// dedo ainda abaixado ANTES do Update (ex.:
        /// WeaponHudUpdater.ReselectWeaponMode no poll) retomava
        /// tiro/soco sem toque novo, borda fantasma no handler.
        /// Transição item→arma/punho com FireHeld corta o hold no
        /// ato; re-selecionar arma/punho exige re-pressionar
        /// (semântica já documentada no HealthInventoryUpdater) e o
        /// resultado deixa de depender de o Update já ter rodado.
        /// Esse corte NÃO cancela o correr: nenhum tiro/soco chegou a
        /// acontecer (em item o botão não dispara e não cancela) e
        /// equipar não é atirar — cancelar aqui tornava o correr
        /// dependente da mesma ordem de frame (equipar depois do
        /// Update, com o hold já cortado, mantinha a corrida).
        /// ITEM→ITEM (incl. re-tocar o mesmo item) NÃO corta: o
        /// FireHeld segurado em item é o dedo do tiro-joystick
        /// girando a câmera sem disparar, e cortá-lo aqui matava
        /// esse look sem fechar furo nenhum — o fantasma só nasceria
        /// ao voltar p/ arma/punho, e essa transição corta acima.
        /// Nenhum corte daqui toca posse/delta de look: o dedo que
        /// estava girando continua dono e o próximo drag dele soma
        /// (TryAddLookDelta não exige FireHeld); quem encerra o
        /// gesto é o produtor ao ver o dedo levantar.
        /// Arma↔punho (3↔4) NÃO corta o hold: ele atravessa a troca
        /// de propósito (UnarmedPunchGate: nenhuma borda nova nasce
        /// na troca) e PrimaryActionActive cancela o correr no ato
        /// como rede. A mira (espelho) SIM é limpa ao sair do slot
        /// 3 (item ou punho): ADS sem arma não existe (CanAimNow),
        /// e manter o espelho travava o correr fora da arma e
        /// ressuscitava a mira ao voltar p/ ela sem toque novo —
        /// latch fantasma p/ escritor direto de SelectedSlot, que
        /// não dispara o ItemSlotTapped que faz o AimButton
        /// desligar a mira real. Limpar só o espelho não libera
        /// correr mirando de verdade: sem arma não há ADS, e se
        /// HudAimState seguir ligado ao voltar p/ arma, a
        /// republicação em nível do AimButton religa o espelho e
        /// cancela o correr no ato. Re-selecionar a própria arma
        /// (3→3) preserva a mira.</summary>
        public static int SelectedSlot
        {
            get => s_SelectedSlot;
            set
            {
                if (value < 0 || value > SlotUnarmed)
                    return; // fora do domínio: ignorar (ver doc)
                bool wasItem = s_SelectedSlot != SlotWeapon
                    && s_SelectedSlot != SlotUnarmed;
                s_SelectedSlot = value;
                // Sequência p/ o rollback do slot pendente
                // descartado (ver dispatch de ItemSlotTapped):
                // toda escrita aceita, mesmo p/ o mesmo valor, é
                // uma seleção mais nova que a anterior.
                s_SelectedSlotWriteSequence++;
                // ADS só com arma: sair do slot 3 limpa o espelho
                // da mira no ato (ver doc); 3→3 preserva.
                if (value != SlotWeapon)
                    s_AimingHeld = false;
                bool isItem = s_SelectedSlot != SlotWeapon
                    && s_SelectedSlot != SlotUnarmed;
                // Corta só nas transições arma/punho→item e
                // item→arma/punho com hold; item→item preserva o
                // hold do look (ver doc). Posse/delta de look nunca
                // são tocados aqui.
                if ((isItem && !wasItem) || (wasItem && !isItem && s_FireHeld))
                {
                    // Sequência só na transição (ver campo): corte
                    // com o hold já solto não é escrita nova.
                    if (s_FireHeld)
                        s_FireHeldWriteSequence++;
                    s_FireHeld = false;
                    // Marca da cadeia pendente NÃO apaga neste
                    // corte (item intermediário): ver campo.
                }
                if (PrimaryActionActive)
                    CancelSprint();
            }
        }

        /// <summary>
        /// Só para captura/teste (Frente 8): ignora o look de dispositivo
        /// (mouse) para o ponteiro do XTest não girar a câmera ao clicar
        /// nos controles. No jogo real fica sempre false.
        /// </summary>
        public static bool SuppressDeviceLook;

        // ================================================================
        // RESET MORTE/MENU/RESPAWN (invariante: nenhum input atravessa).
        // Antes cada caminho zerava um subconjunto à mão (guarda de
        // botões: sprint/fire/crouch+mira via HudAimState; morte:
        // fire/sprint/mira/look; despawn: move/sprint/fire/crouch/look;
        // mochila/personalização: move/sprint/fire/look) e os furos eram
        // justamente os itens esquecidos num caminho ou noutro: posse do
        // giro vazada (bloqueia a outra fonte p/ sempre), delta de look
        // acumulado girando a câmera no 1º frame vivo, Move preso
        // andando sozinho no respawn, âncora velha do joystick.
        // Estes dois métodos são o ponto único e atômico; idempotentes,
        // seguros todo frame (morto/menu aberto) e na borda do respawn.
        // Escrita direta nos backings num único passo (ResetInput):
        // nenhum setter/evento roda no meio do reset, então não há
        // ordem parcial observável, religamento (desligar nunca religa
        // nada nesta ponte) nem reentrância a partir daqui. Se mesmo
        // assim um reset reentrar (callback futuro/assinante), ele não
        // intercala: é coalescido e reaplicado ao fim do passo externo
        // (ResetAll reentrante durante ResetAction ainda levanta o
        // agachar; o inverso já está contido no externo).
        //
        // Limpar a posse aqui é rede p/ posse vazada, não quarentena:
        // dedo ainda abaixado que arrastar de novo reivindica (quem
        // impede retomada através de morte/menu é o produtor soltando
        // o gesto — CameraDragArea/ActionButton já fazem; quarentenar
        // source+pointerId bloquearia um dedo futuro com id reciclado
        // se o ReleaseLook nunca viesse).
        // O QUE NÃO ZERA, de propósito: SelectedSlot (quem sincroniza
        // armado/punho é a morte/inventário), SuppressDeviceLook (teste)
        // e as inscrições de evento — nos resets de GAMEPLAY acima.
        // Na fronteira de SESSÃO (ResetStatics, abaixo) tudo isso volta
        // ao default: sem domain reload (EnterPlayModeOptions=1 neste
        // projeto) o estado estático sobrevive ao stop/play e o latch
        // era real — SuppressDeviceLook=true do HudTestDriver nunca é
        // desligado por ninguém (look de dispositivo morto na sessão
        // seguinte), slot de item/punho da sessão anterior abria a nova
        // dessincronizado do inventário, e assinante que não
        // desinscreveu recebia evento de objeto destruído.
        // AimingHeld aqui é só o ESPELHO:
        // quem chama continua devendo HudAimState.Reset() (esta assembly
        // não enxerga HudAimState) p/ disparar AimingChanged e sair do
        // ADS do template — qualquer ordem entre os dois converge,
        // porque o Reset republica AimingHeld=false.
        // ================================================================

        /// <summary>Zera tiro, mira (espelho), corrida (+exausto), Move,
        /// delta de look acumulado e posse do giro, preservando o
        /// agachar (postura). É a semântica de MENU/pause/mochila/
        /// personalização: fechar o menu exige toque novo em
        /// correr/atirar/mirar e dedo que continuou abaixado através do
        /// menu não retoma nada sozinho (os watchdogs dos botões veem o
        /// latch zerado e esquecem o pointerId).</summary>
        public static void ResetActionInput() => ResetInput(clearCrouch: false);

        /// <summary>ResetActionInput + levantar (CrouchToggled=false).
        /// É a semântica de MORTE/respawn/despawn/troca de cena: renasce
        /// em pé, parado, sem atirar/mirar/correr e sem look/posse
        /// presos da vida anterior — tudo exige toque novo.</summary>
        public static void ResetAllInput() => ResetInput(clearCrouch: true);

        private static bool s_Resetting;
        private static bool s_ResetClearCrouchPending;

        // Passo único dos dois resets: todos os backings zerados sem
        // passar por setter/evento (sem callback, sem estado parcial
        // observável na main thread). Reentrada é coalescida (ver
        // comentário da seção): o pedido aninhado não intercala no
        // meio deste passo e, se pedir mais (levantar), é reaplicado
        // inteiro ao fim — nunca se perde nem deixa latch religado
        // por quem reentrou depois do campo já zerado.
        private static void ResetInput(bool clearCrouch)
        {
            if (s_Resetting)
            {
                s_ResetClearCrouchPending |= clearCrouch;
                return;
            }
            s_Resetting = true;
            // Nova geração: entrega de evento em voo (dispatch dos
            // Raise*) reconhece o reset e não atravessa (ver lá).
            s_ResetGeneration++;
            try
            {
                bool clear = clearCrouch;
                do
                {
                    s_ResetClearCrouchPending = false;
                    if (s_FireHeld)
                        s_FireHeldWriteSequence++;
                    s_FireHeld = false;
                    // Marca da cadeia pendente NÃO apaga no reset:
                    // trava/restore religando na origem antes do
                    // rollback converteria soco↔tiro (ver campo);
                    // quem limpa é o finally do dispatch.
                    s_AimingHeld = false;
                    s_SprintHeld = false;
                    s_SprintExhausted = false;
                    s_SprintCancelAnchorValid = false;
                    s_SprintCancelAnchor = Vector2.zero;
                    s_Move = Vector2.zero;
                    s_MoveAboveSprintCancelThreshold = false;
                    s_LookDelta = Vector2.zero;
                    s_LookOwnerSource = LookSource.None;
                    s_LookOwnerPointerId = 0;
                    // Entrega pendente pré-reset está descartada
                    // pela geração; soltar a lista capturada dela
                    // aqui também (o finally do dispatch limpa de
                    // novo) p/ nenhum assinante pré-reset ficar
                    // segurado além do passo atômico. Raise novo
                    // pós-reset recaptura a lista dele.
                    s_JumpPendingDelegate = null;
                    s_JumpPendingHandlers = null;
                    s_ItemPendingDelegate = null;
                    s_ItemPendingHandlers = null;
                    if (clear)
                        s_CrouchToggled = false;
                    clear = s_ResetClearCrouchPending;
                }
                while (clear);
            }
            finally
            {
                s_Resetting = false;
                s_ResetClearCrouchPending = false;
            }
        }

        // Fronteira de sessão (stop/play sem domain reload, ou start do
        // player): SubsystemRegistration roda antes de qualquer cena/
        // Awake, então nenhum toque nem assinante legítimo da sessão
        // nova existe ainda — restaurar os defaults de declaração aqui
        // não apaga input vivo, só latch da sessão anterior (ver
        // comentário da seção: SuppressDeviceLook/slot/assinantes).
        // Mesmo padrão de DeathHudModule.ResetStatics/CoreDirector.
        // O ResetAllInput do HudBootstrap (AfterSceneLoad) continua
        // válido como rede; este aqui cobre o que ele não zera.
        // Geração/sequência de escrita NÃO voltam a zero: monotônicas,
        // qualquer carimbo pendente da sessão anterior segue velho.
        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_SelectedSlot = SlotWeapon;
            SuppressDeviceLook = false;
            JumpPressed = null;
            ItemSlotTapped = null;
            s_JumpDispatching = false;
            s_JumpPending = false;
            s_JumpPendingDelegate = null;
            s_JumpPendingHandlers = null;
            s_ItemDispatching = false;
            s_ItemPending = false;
            s_ItemPendingFirePressedInOtherSlot = false;
            s_ItemPendingDelegate = null;
            s_ItemPendingHandlers = null;
            // s_Resetting preso da sessão anterior faria o ResetInput
            // coalescer e não limpar nada: soltar antes de chamar.
            s_Resetting = false;
            s_ResetClearCrouchPending = false;
            ResetInput(clearCrouch: true);
        }

        /// <summary>Algum input touch em curso: joystick fora do centro,
        /// correr/mira/tiro ligados, dedo dono do giro arrastando,
        /// delta de look ainda não consumido ou toque momentâneo
        /// (pulo/slot) em entrega no dispatch dos Raise*.
        /// Agachar fora de propósito (postura alternada, não toque em
        /// curso — ResetActionInput a preserva pelo mesmo motivo).
        /// Move conta qualquer valor não-zero, sem limiar: a zona
        /// morta já mora no VirtualJoystick (saída zero dentro dela,
        /// reescalada a partir de zero fora), então Move minúsculo
        /// não-zero é dedo logo fora da zona morta ou escrita
        /// forjada — o limiar antigo (magnitude 0,01) lia os dois
        /// como "sem toque" e quem usa isto p/ decidir se o estado
        /// estava limpo (assentamento de morte/menu) consumia
        /// look/soltava posse legítimos por cima dele.
        /// O dispatch conta pelo mesmo motivo, no sentido inverso:
        /// pulo/slot não deixam nível ligado, então um assentamento
        /// REENTRANTE (assinante detectando morte/menu no meio da
        /// entrega) lia "limpo" com o toque ainda em voo — e a
        /// rodada pendente dele entregava depois do assentamento,
        /// ressuscitando input que o reset dele devia descartar
        /// pela geração. Fora do dispatch nada muda: quem lê em
        /// Update nunca vê os flags de dispatch ligados (main
        /// thread, entrega síncrona), e toque já entregue não
        /// fica "ativo" depois que o Raise retorna.</summary>
        public static bool AnyTouchActive =>
            // Componente != 0, não sqrMagnitude > 0: o quadrado de
            // valor minúsculo (denormal) underflow p/ zero e lia
            // input não-zero como centro exato.
            s_Move.x != 0f || s_Move.y != 0f
            || s_SprintHeld || s_FireHeld
            || s_AimingHeld || s_LookOwnerSource != LookSource.None
            || s_LookDelta.x != 0f || s_LookDelta.y != 0f
            || s_JumpDispatching || s_ItemDispatching;
    }
}
