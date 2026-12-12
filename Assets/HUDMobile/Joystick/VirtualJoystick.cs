using Blocks.Gameplay.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Lógica do joystick virtual: 360°, sensibilidade proporcional à distância
    /// do centro, zona morta pequena e retorno automático ao centro ao soltar.
    ///
    /// Entrada via interfaces de ponteiro do uGUI. Multitoque: o primeiro toque
    /// que cai na área do joystick é "dono" dele (rastreado pelo pointerId);
    /// toques simultâneos de outros dedos (câmera, correr, pular, atirar...)
    /// são ignorados aqui e continuam livres para os outros controles, porque
    /// o EventSystem entrega cada pointerId ao objeto que o capturou no
    /// PointerDown. Um segundo dedo sobre o próprio joystick não rouba nem
    /// reseta o controle.
    ///
    /// Saída: escreve o vetor normalizado (magnitude ≤ 1, x = direita,
    /// y = frente) em <see cref="HudInputBridge.Move"/> a cada mudança e zera
    /// ao soltar. Quem injeta isso no movimento do template é a Frente 9.
    ///
    /// AUDITORIA DE CONVENÇÕES (Frente 5, 2026-12-11) — a saída acima casa
    /// 1:1 com a semântica do Move do template, sem inversão nem reescala:
    /// 1. Origem: CoreInputHandler.HandleMove (CoreInputHandler.cs:225) lê o
    ///    Vector2 cru do InputSystem e RaiseMergedMove (:288-291) soma
    ///    HudInputBridge.Move ao do dispositivo com ClampMagnitude(...,1) —
    ///    nenhum sinal trocado. Os bindings (GameplayInputSystem_Actions.
    ///    inputactions, ação Move, sem processors): composite WASD
    ///    up=w / down=s / left=a / right=d e &lt;Gamepad&gt;/leftStick, ou
    ///    seja, W/analógico para cima = +Y (frente), D/direita = +X. É
    ///    exatamente o que este joystick escreve (local do uGUI tem Y para
    ///    cima: dedo para cima = +Y, para a direita = +X).
    /// 2. Consumo: onMoveInput -> CorePlayerManager.HandleMoveInput
    ///    (CorePlayerManager.cs:246) -> CoreMovement.SetMoveInput
    ///    (CoreMovement.cs:296), sem transformar o vetor.
    /// 3. Direção: WalkAbility.Process (WalkAbility.cs:116) monta
    ///    Vector3(MoveInput.x, 0, MoveInput.y).normalized — +Y vira +Z
    ///    (frente), +X vira +X (direita), diagonal normalizada (não anda
    ///    mais rápido na diagonal). O modo é CameraRelative
    ///    (CoreMovement.cs:64; directionMode: 2 no [BB] ShooterPlayer.
    ///    prefab:495): WalkAbility.cs:128 gira esse vetor só pelo yaw da
    ///    câmera (TargetRotationY, alimentado por CorePlayerManager.cs:404
    ///    a partir de CoreCameraController.CurrentHorizontalLookAngle).
    ///    Logo: joystick para cima = para onde a câmera olha, direita =
    ///    direita da câmera — relativo à câmera, não ao personagem/mundo.
    /// 4. Magnitude/velocidade: andar vs correr é o Sprint (WalkAbility.
    ///    cs:72: sprintSpeed vs moveSpeed; no ShooterPlayer 6 vs 3), MAS a
    ///    magnitude também conta: a velocidade-alvo já nasce multiplicada
    ///    pela magnitude analógica (WalkAbility.cs:88-94, patch da Frente 9
    ///    na fase 1: targetSpeed *= Clamp01(InputMagnitude)) — meio curso
    ///    ≈ metade da velocidade, e reduzir o curso sem soltar desacelera
    ///    de verdade (o "snap" antigo que travava na velocidade cheia foi
    ///    corrigido lá). A zona morta de 10% com reescala 0..1 daqui é
    ///    compatível (o template não aplica zona morta própria ao vetor
    ///    já mesclado).
    /// 5. Animação: ShooterAnimator.cs:290 usa InputMagnitude (MotionSpeed)
    ///    e :313-314 copia MoveInput.x/y direto para StrafeX/StrafeY ao
    ///    mirar — mesmos sinais, sem inversão.
    /// Conclusão: nenhuma correção necessária nesta pasta; não inverter
    /// eixos nem aplicar escala extra aqui, senão anda invertido/torto.
    ///
    /// FASE 2 (Frente 1, 2026-12-11) — robustez do toque, sem mudar a saída:
    /// 1. O HUD some via CanvasGroup (blocksRaycasts=false) ao morrer /
    ///    trocar de cena / abrir menu, SEM OnDisable — e o PointerUp pode
    ///    nunca chegar (EventSystem recriado na troca de cena). Sem rede de
    ///    segurança, m_HasActivePointer ficava preso para sempre: Move
    ///    congelado e o joystick morto até reiniciar (segundo dedo é
    ///    ignorado por desenho). Agora: Update solta se o grupo do HUD
    ///    parar de receber raycast, sceneLoaded solta, e um watchdog lê o
    ///    dispositivo real (Touchscreen/Mouse/Pen via ExtendedPointer-
    ///    EventData — pointerId de toque NÃO é o touchId, é
    ///    (deviceId&lt;&lt;24)+touchId) e solta se o dedo/botão já não está
    ///    pressionado.
    /// 2. O watchdog também aplica a posição atual do dedo a cada frame,
    ///    então o ajuste fino perto do centro não espera o limiar de drag
    ///    do EventSystem (pixelDragThreshold ~10 px de tela ≈ 17% do curso
    ///    na resolução de referência): andar devagar responde na hora.
    /// 3. CoreInputHandler.OnNetworkDespawn zera HudInputBridge.Move por
    ///    fora; com a deduplicação antiga (m_Output == value), segurar o
    ///    dedo parado após o respawn nunca reescrevia o vetor. SetOutput
    ///    agora compara também com a ponte e o Update reafirma a saída
    ///    enquanto o toque dono estiver vivo.
    ///
    /// GUARDA DE MENU/PAUSE (revisão pausa/menu, 2026-12-11) — diferente
    /// de morte/sem jogador, abrir o menu NÃO desliga blocksRaycasts do
    /// HUD (ele continua tocável atrás do menu) e o template só suprime
    /// o input mesclado enquanto o menu está aberto: sem guarda aqui, o
    /// joystick escrevia Move atrás do menu e o latch sobrevivia ao
    /// fechamento — voltava andando sozinho, ou retomava com o dedo
    /// ainda segurado. Mesma semântica do AimButton/ActionButton
    /// (GameManager.IsGameplayInputAllowed falso = menu/pause/sessão):
    /// PointerDown atrás do menu é ignorado sem capturar o dedo, e
    /// OnDrag/poll/Update com menu aberto soltam e ESQUECEM o toque
    /// dono (Release zera o latch Move) — dedo segurado através do
    /// fechamento não retoma nada, exige levantar e tocar de novo.
    /// Mochila/personalização (jogo em Playing, input permitido) e
    /// background (OnApplicationPause/Focus) seguem como estavam.
    ///
    /// POSSE/INOPERÁVEL (revisão joystick, 2026-12-11) — furos fechados:
    /// 1. Mochila/personalização desativam este componente (enabled=
    ///    false), mas o EventSystem entrega PointerDown/OnDrag mesmo a
    ///    Behaviour desativado (mesmo achado do AimButton): sem guarda,
    ///    tocar no joystick atrás do painel capturava o dedo, escrevia
    ///    Move (personagem andando atrás da mochila), podia cancelar a
    ///    corrida e, ao fechar, o dedo segurado retomava — sem Update
    ///    (desativado) nenhum watchdog soltava. Agora PointerDown com
    ///    enabled=false é ignorado sem capturar, e OnDrag/Apply com o
    ///    componente desativado soltam e esquecem o dono.
    /// 2. Operabilidade lida de TODOS os CanvasGroups ancestrais
    ///    (interactable E blocksRaycasts, respeitando
    ///    ignoreParentGroups), sem cache do grupo mais próximo: o
    ///    grupo de opacidade do elemento (personalização/dynamic
    ///    canvas) pode ser o mais próximo e espelhar a raiz com
    ///    atraso, então morte/menu podiam não ser vistos aqui e o
    ///    poll seguia reafirmando Move no escuro. Mesmo padrão do
    ///    ActionButton.IsHudOperable. Menu/morte/EventSystem sumido
    ///    no meio do gesto: Release limpa o latch e esquece o dedo —
    ///    fechar/reviver com o dedo abaixado não retoma.
    /// 3. sceneUnloaded também solta (troca aditiva sem sceneLoaded
    ///    novo deixava o toque vivo); PointerDown repetido com o
    ///    MESMO pointerId do dono (PointerUp perdido/id reusado, ex.:
    ///    mouse -1) descarta o rastreio velho e recaptura limpo, em
    ///    vez de ignorar o toque novo e manter âncora/device velhos.
    ///    Segundo dedo (outro pointerId) continua sem roubar nada.
    /// 4. Watchdog de toque não depende de touchId != 0: o tipo do
    ///    ponteiro é guardado à parte e o poll casa o touchId (0
    ///    incluso) ignorando slots inativos (fase None); dispositivo
    ///    removido (added=false) ou touchscreen sumido solta em vez
    ///    de prender o dedo. Sem evento estendido continua só por
    ///    eventos (menu/morte/foco/cena seguem soltando).
    /// Independência do tiro/câmera intacta: nada aqui bloqueia Move
    /// por FireHeld/AimingHeld nem escreve look — mover
    /// atirando/mirando funciona
    /// (quem cancela a corrida ao atirar/mirar é a ponte/integração),
    /// e a saída segue deadzone 0,10 + reescala, sem curva (a
    /// magnitude^0,75 e as velocidades 4,2/6,8/1,68 são da integração).
    ///
    /// MEXER CANCELA A CORRIDA AUTOMÁTICA (Frente 6/24, 2026-12-11):
    /// cruzar 0,20 de saída com o correr ligado desliga SprintHeld na
    /// hora do gesto (borda, sem depender da amostragem por frame da
    /// integração), e mexer a partir da âncora também cancela quando o
    /// correr ligou com o joystick já segurado acima do limiar — caso
    /// em que não existe borda. Toque parado (na âncora ou abaixo do
    /// limiar/zona morta) nunca cancela. Ver EvaluateSprintCancel.
    ///
    /// POSSE POR pointerId+BOTÃO (revisão invariantes, 2026-12-11):
    /// pointerId sozinho não identifica o gesto do mouse (é sempre -1
    /// p/ qualquer botão): botão direito/meio com o esquerdo dono
    /// derrubava a posse no recapture de mesmo id e o Up dele soltava
    /// o joystick com o esquerdo ainda abaixado. Só o botão esquerdo
    /// (toque é sempre Left) captura/move/solta; os demais são
    /// ignorados sem tocar no dono. Guardas usam isActiveAndEnabled
    /// (enabled=true com hierarquia inativa não opera), o filtro de
    /// raycast não captura desativado/menu/morte, posição não-finita
    /// zera a saída sem envenenar knob/m_Output (dono mantido, próximo
    /// poll válido retoma o andar — inclusive atirando), e touchId
    /// reusado (fase Began depois de toque já estabelecido no poll,
    /// Up perdido) solta em vez de adotar o dedo novo.
    ///
    /// REAUDITORIA Bridge/JoystickModule (2026-12-11) — invariantes
    /// conferidas de ponta a ponta, sem duplicar o que já mora fora:
    /// andar 4,2 / correr 6,8 m/s e a curva magnitude^0,75 continuam
    /// SÓ no CoreInputHandler (k_Walk/SprintSpeedMetersPerSecond,
    /// k_TouchMoveResponseExponent sobre a saída bruta da ponte) e o
    /// cancelamento da corrida ao mexer também mora no setter de
    /// HudInputBridge.Move (mesma borda 0,20 + âncora 0,08 daqui);
    /// reaplicar curva/velocidade aqui dobraria o efeito. Daqui saem
    /// só deadzone 0,10 + reescala 0..1 e o dono por pointerId.
    /// Furos fechados nesta revisão:
    /// 1. MORTE DIRETA: morrer não despawna e o HUD segue operável;
    ///    a única barreira era o CanvasGroup do JoystickTouchGuard
    ///    (JoystickModule) — se esse guarda for desativado/destruído,
    ///    o OnDisable dele REABRE o grupo e este joystick voltava a
    ///    capturar e escrever Move morto, com latch p/ o respawn.
    ///    Agora o mesmo predicado do guarda/ActionButtonsStateGuard
    ///    (sem jogador local, eliminado ou vida &lt;= 0 com max &gt; 0;
    ///    0/0 de spawn falha aberto) é lido aqui no raycast, no
    ///    PointerDown, no Apply e no Update: morto não captura, e
    ///    morrer segurando solta/esquece o dedo (reviver segurado
    ///    não retoma), sem depender do guarda existir.
    /// 2. SEGUNDO DEDO: com dono ativo, quem fazia o raycast
    ///    atravessar a base era só o PassThrough do guarda — mas o
    ///    OnPointerUp/OnEndDrag dele não filtra botão, então o Up
    ///    do botão direito/meio (pointerId -1 igual ao do dono
    ///    esquerdo) limpava o dono do guarda e o próximo dedo sobre
    ///    a base voltava a ser engolido aqui (ignorado) em vez de
    ///    cair em tiro/câmera embaixo; guarda desativado no meio do
    ///    gesto idem. Agora o filtro de raycast DESTE componente
    ///    também devolve "não acertei" enquanto há dono: o dono não
    ///    precisa de raycast (Drag/Up chegam pela captura do
    ///    EventSystem no PointerDown dele) e qualquer dedo novo
    ///    atravessa a base. Mover atirando/mirando intacto: FireHeld/
    ///    AimingHeld nunca bloqueiam Move aqui.
    ///
    /// POSSE POR pointerId+DISPOSITIVO (revisão andar/correr/tiro,
    /// 2026-12-11): pointerId só é único dentro do dispositivo —
    /// todo mouse é -1 e toda caneta é -2 no módulo de UI do
    /// InputSystem (só o toque codifica o deviceId no pointerId).
    /// Com posse só por pointerId, um segundo mouse/caneta caía no
    /// recapture de mesmo id e ROUBAVA o joystick do dono ainda
    /// abaixado, e o PointerUp dele soltava o controle no meio do
    /// andar (inclusive atirando com o outro dedo). Agora Down/
    /// Drag/Up/EndDrag só comandam se o deviceId do evento
    /// estendido for o do dono (IsOwnerDevice); dispositivo
    /// diferente com o mesmo pointerId é segundo dedo: não rouba,
    /// não move, não solta. Sem evento estendido (módulo legado)
    /// ou sem device conhecido do dono, vale só o pointerId, como
    /// antes — o poll/watchdog continua soltando dono removido.
    ///
    /// ANTI-FANTASMA DO POLL + TIRO CANCELA CORRIDA (revisão
    /// andar/correr/tiro): o poll de toque só lê o Touchscreen
    /// EXATO do dono (sem cair p/ Touchscreen.current, que adotava
    /// dedo estranho com o mesmo touchId quando o device do evento
    /// vinha nulo/não-touchscreen); Began reusado longe da posição
    /// do press (Up perdido + dedo novo no mesmo frame, ex. no
    /// botão de tiro) solta em vez de adotar; device conhecido que
    /// não é Mouse/Pen/Touch solta (posse não verificável não fica
    /// presa). E o Update cancela SprintHeld se FireHeld estiver
    /// ligado com arma/punho (slots 3/4, espelho da ponte) — rede
    /// local da regra "atirar cancela a corrida" (ponte/handler já
    /// cancelam; aqui NÃO se bloqueia Move: mover atirando segue
    /// livre, só o correr cai). Velocidades 4,2/6,8 continuam só
    /// no CoreInputHandler (não duplicar aqui).
    ///
    /// POSSE ESTRITA + DEVICE DO TOQUE (revisão andar/correr/tiro):
    /// 1. Dono com device conhecido só obedece a evento estendido do
    ///    MESMO device: evento sem device (módulo legado/sintético,
    ///    pointerId -1/-2 compartilhado) não move, não solta e não
    ///    recaptura — era o caminho p/ um segundo mouse/caneta
    ///    derrubar o andar (inclusive atirando). Sem risco de
    ///    fantasma: o poll lê o device dono e solta/aplica posição
    ///    mesmo se Drag/Up vierem sem device. Dono capturado sem
    ///    device (legado puro) segue valendo só pelo pointerId.
    /// 2. Toque com device nulo/não-Touchscreen no evento estendido
    ///    não fica mais só-por-eventos p/ sempre (Up perdido =
    ///    Move fantasma e joystick morto): o deviceId é decodificado
    ///    do pointerId ((deviceId&lt;&lt;24)+touchId; touchId 0 =
    ///    pointerId é o próprio deviceId, ver MakePointerIdForTouch
    ///    do pacote) e o Touchscreen exato é resolvido no Down e,
    ///    se ainda não existir, a cada poll — sem cair p/
    ///    Touchscreen.current (dedo estranho). Não resolvendo,
    ///    segue só por eventos, como antes.
    /// 3. A rede do Update também cancela SprintHeld com
    ///    AimingHeld ligado (mirar cancela a corrida, igual atirar/
    ///    socar; ponte já recusa religar mirando). Move não é
    ///    tocado: mover mirando/atirando segue livre, só o correr
    ///    cai p/ andar.
    ///
    /// DONO DE OUTRA VIDA/SESSÃO (revisão andar/correr/tiro,
    /// 2026-12-11): o predicado morto/sem-jogador é poll — morrer e
    /// renascer inteiro entre dois frames (ou despawn+spawn de outro
    /// jogador/sessão reusando o objeto) nunca lê como morto aqui, e
    /// o dedo segurado seguia dono reafirmando Move já na vida nova.
    /// Quem fechava era só o JoystickTouchGuard (Generation dele
    /// fecha o grupo), com corrida de ordem de Update de 1 frame e
    /// furo total se o guarda for desativado/destruído (OnDisable
    /// dele reabre o grupo). Agora a posse carimba
    /// HudLocalPlayer.Generation no PointerDown e Apply/Update
    /// soltam/esquecem o dedo se ela avançou — mesmo token que o
    /// guarda/AimButton usam, sem depender de nenhum dos dois.
    /// Reviver/reconectar com o dedo abaixado não retoma: exige
    /// levantar e tocar de novo já na vida nova. Mover
    /// atirando/mirando na MESMA vida não muda (Generation só avança
    /// em morte/respawn/troca de identidade/sessão/componente).
    ///
    /// CAPTURA VÁLIDA + REUSO MOUSE/CANETA (revisão captura/
    /// ponteiro, 2026-12-12): PointerDown só captura se a posição
    /// converte p/ dentro do TouchRadius com a câmera do press
    /// viva — Down que borbulha de gráfico filho/sintético ou
    /// recapture de press longe (clique no tiro após Up perdido)
    /// não vira deflexão cheia, e posição NaN não captura dono
    /// bloqueando o segundo dedo (no filtro de raycast, NaN
    /// passava no teste de sqrMagnitude). Câmera do press
    /// destruída no meio do gesto solta em vez de virar overlay
    /// (mapeamento errado). Mouse/caneta ganham o anti-reuso do
    /// toque: wasPressedThisFrame depois de posse estabelecida é
    /// clique novo após Up perdido — solta sem adotar a posição
    /// dele. Drag só marca posse estabelecida depois do frame do
    /// press (flick rápido no frame do Down não faz o poll ver
    /// Began/wasPressed como reuso e derrubar o dono legítimo).
    /// Mover atirando/mirando, borda de corrida e guardas de
    /// menu/morte inalterados.
    ///
    /// REUSO QUE PULA O Began (revisão captura/ponteiro,
    /// 2026-12-12): o anti-reuso do poll só via a fase Began — num
    /// hitch, soltar o dono (Up perdido) + dedo novo reusando o
    /// touchId em outro controle + mover são processados no mesmo
    /// update de input e o poll já encontra Moved/Stationary,
    /// adotando a posição do dedo estranho como deflexão (e
    /// podendo cancelar a corrida). Agora o poll carimba o
    /// startPosition do slot dono na primeira adoção (o pacote
    /// preserva startPosition/startTime por toque) e slot ativo
    /// do mesmo touchId com start longe do carimbo é dedo novo:
    /// segue procurando o dono e, sem slot dele, solta sem adotar.
    /// Comparar com o carimbo (não com o press) não derruba flick
    /// legítimo cujo Down só foi processado já deslocado.
    ///
    /// IDENTIDADE EXATA DO TOQUE (revisão captura/ponteiro,
    /// 2026-12-12): o carimbo de startPosition tinha tolerância de
    /// 24 px — dedo novo reusando o touchId e começando perto do
    /// ponto onde o dono começou (ex.: retocar a base após Up
    /// perdido, já Moved num hitch) passava como dono e a posição
    /// dele virava deflexão sem PointerDown, podendo cancelar a
    /// corrida; e startPosition não-finito nunca carimbava, deixando
    /// o anti-reuso desarmado. Agora o poll também carimba o
    /// startTime do slot dono (DoubleControl fixo por toque no
    /// pacote, mesmo padrão do CameraDragArea): slot ativo do mesmo
    /// touchId com startTime válido diferente é outro toque —
    /// segue procurando o dono e, sem ele, solta sem adotar.
    /// startTime 0/não-finito (sintético) não prova nada e cai no
    /// comportamento anterior (startPosition/Began/press).
    ///
    /// CÂMERA DESTRUÍDA SOLTA EM QUALQUER CAMINHO (revisão
    /// captura/ponteiro, 2026-12-12): a guarda de câmera do press
    /// destruída morava só no ApplyScreenPosition — dono legado
    /// (sem device, poll só-por-eventos) e toque com Touchscreen
    /// ainda não resolvido (poll retorna dono sem aplicar) nunca
    /// passavam por ela: com o Up perdido (EventSystem recriado,
    /// current já não-nulo) o Update reafirmava o latch Move para
    /// sempre, personagem andando sozinho e joystick morto
    /// (filtro de raycast fechado enquanto há dono). Agora o
    /// Update solta/esquece o dono se a câmera do press morreu,
    /// antes do poll/reaffirmação, valendo p/ todo caminho —
    /// mesma semântica do Apply (exige toque novo já com a
    /// câmera nova). Overlay (câmera nula de verdade) não solta.
    ///
    /// REUSO ANTES DO PRIMEIRO POLL (revisão captura/ponteiro,
    /// 2026-12-12): a identidade do toque só era carimbada na
    /// primeira adoção pelo poll e o anti-reuso de mouse/caneta
    /// só armava com posse estabelecida — Down depois do Update
    /// deste componente + Up perdido + dedo/clique novo reusando
    /// touchId/botão (ex.: no tiro) antes do poll seguinte fazia
    /// o poll adotar o estranho (já Moved, ou Began perto do
    /// press) e ainda carimbar a identidade DELE como dono:
    /// deflexão fantasma e borda falsa cancelando a corrida,
    /// sem PointerDown no joystick. Agora o PointerDown carimba
    /// startTime/startPosition do slot dono no ato (slot ativo
    /// do touchId nascendo no press), e Began/wasPressedThisFrame
    /// visto em frame POSTERIOR ao do press é press novo mesmo
    /// sem posse estabelecida (o do dono nasce no frame do Down;
    /// flick no frame do press segue legítimo). Sem slot legível
    /// no Down (sintético/device por resolver), vale o carimbo
    /// da primeira adoção, como antes.
    ///
    /// CARIMBO DO FLICK DESLOCADO (revisão captura/ponteiro,
    /// 2026-12-12): o carimbo no Down só aceitava o slot se o
    /// startPosition estivesse a ≤24 px do press — num flick/
    /// hitch o Down é processado já deslocado do ponto onde o
    /// dedo nasceu e o carimbo falhava, reabrindo a janela
    /// acima (dono solta com Up perdido + touchId reusado já
    /// Moved antes do primeiro poll = poll adota o estranho e
    /// carimba a identidade dele: Move fantasma e borda falsa
    /// cancelando a corrida). A posição ATUAL do slot dono no
    /// Down é o próprio press (o módulo entrega a posição
    /// corrente do dedo), então ela também prova o slot:
    /// candidato é quem tem start OU posição atual a ≤24 px do
    /// press. Estranho em outro controle (Down velho entregue
    /// depois de o dono soltar e o id ser reusado no tiro) não
    /// tem nenhum dos dois perto e segue sem carimbo, como
    /// antes; dedo novo sobre a própria base carimba, mas ele
    /// está fisicamente no joystick e o Down dele recaptura.
    /// Mover atirando/mirando e a borda de corrida inalterados.
    ///
    /// RETAP APÓS Up PERDIDO (revisão captura/ponteiro,
    /// 2026-12-12): o filtro de raycast devolvia "não acertei"
    /// sempre que havia dono, sem conferir se ele ainda existia —
    /// dono fantasma (Up perdido, touchId reusado, device
    /// removido) com o poll do Update ainda por rodar fazia o
    /// retap na base cair em câmera/tiro embaixo e ficar
    /// capturado lá: joystick morto p/ esse dedo até levantar e
    /// tocar de novo, e o recapture de mesmo pointerId do
    /// OnPointerDown era inalcançável pelo raycast. Agora o
    /// filtro confere o dono no ato (poll + guardas do Update)
    /// e só atravessa com dono vivo; dono morto é solto ali e o
    /// retap captura limpo pelas guardas normais. Segundo dedo
    /// com dono vivo segue p/ tiro/câmera: mover atirando
    /// inalterado.
    /// </summary>
    public sealed class VirtualJoystick : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler,
        ICanvasRaycastFilter
    {
        /// <summary>Distância máxima do centro do knob (px de referência).
        /// Base Ø210, knob Ø82: com 58 o knob fica dentro do contorno da base.</summary>
        public const float TravelRadius = 58f;

        /// <summary>Raio da área de toque (px de referência) — maior que a base
        /// (105) para o polegar não precisar acertar o círculo exato, sem
        /// invadir a barra de vida à direita nem a metade da câmera.</summary>
        public const float TouchRadius = 145f;

        /// <summary>Zona morta como fração do raio de curso (pequena).</summary>
        public const float DeadZone = 0.10f;

        /// <summary>Magnitude da saída (pós-zona-morta/reescala, ANTES da
        /// curva magnitude^0,75 que a integração aplica sobre a ponte em
        /// CoreInputHandler.RaiseMergedMove — não reaplicar aqui, senão a
        /// curva dobra) acima da qual mexer no joystick durante a corrida
        /// automática cancela o correr. Mesmo limiar da integração
        /// (k_JoystickCancelSprintThreshold = 0,20 sobre HudInputBridge.
        /// Move); cancelar também aqui, na hora do gesto, fecha dois
        /// buracos da detecção só por frame de lá: (1) empurrar além do
        /// limiar e voltar dentro do mesmo frame (flick rápido) nunca
        /// aparecia como borda no Update; (2) joystick já segurado acima
        /// do limiar quando o correr liga não gera borda nenhuma ao mexer
        /// depois (segue acima) e a corrida continuava em magnitude
        /// cheia mesmo pedindo direção/velocidade manual.</summary>
        public const float SprintCancelThreshold = 0.20f;

        /// <summary>Deslocamento mínimo da saída (unidades 0..1) a partir
        /// da posição em que o correr foi visto ligado com o joystick já
        /// acima do limiar para contar como "mexer" e cancelar. Toque
        /// parado (e tremida de poucos px: 0,08 ≈ 4 px de referência no
        /// curso) não cancela; arrastar devagar cancela ao acumular,
        /// porque a âncora não acompanha o dedo.</summary>
        public const float SprintCancelMoveDelta = 0.08f;

        /// <summary>Distância máxima (px de tela) p/ um slot do poll
        /// ser o próprio dono: entre o press e um Began (primeiro
        /// frame do toque, na posição em que ele nasceu = press) e
        /// entre o startPosition carimbado do dono e o de um slot
        /// ativo do mesmo touchId. Longe disso é dedo novo reusando
        /// o touchId após Up perdido — adotar a posição dele
        /// escreveria Move fantasma (ex.: dedo do tiro virando
        /// deflexão cheia). 24 px tolera jitter de síntese do evento
        /// sem aceitar outro dedo em outro controle.</summary>
        private const float TouchReuseMaxDistancePx = 24f;

        // Feedback discreto, sem neon/brilho (estilo HudTheme).
        public static readonly Color ArrowIdleColor = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color ArrowActiveColor = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color BaseIdleTint = new Color(1f, 1f, 1f, 0.92f);
        private static readonly Color KnobIdleTint = new Color(0.94f, 0.94f, 0.94f, 1f);

        private RectTransform m_Rect;      // TouchArea (pivot no centro do joystick)
        private RectTransform m_Knob;
        private Image m_BaseImage;
        private Image m_KnobImage;
        private Image[] m_Arrows;
        private Vector2[] m_ArrowDirs;

        private bool m_HasActivePointer;
        private int m_ActivePointerId;
        private int m_ActiveTouchId;       // touchId real (pode ser 0)
        private bool m_IsTouchPointer;     // dono é toque (touchId válido)
        // Posse já estabelecida além do frame do press (poll viu
        // Moved/Stationary/botão segurado, ou Drag em frame
        // posterior): Began de toque / wasPressedThisFrame de
        // mouse-caneta depois disso é dedo/clique NOVO reusando a
        // identidade após Up perdido, não o dono.
        private bool m_PollSawEstablishedPointer;
        private int m_PressFrame; // frame do PointerDown dono
        private InputDevice m_ActiveDevice; // Touchscreen/Mouse/Pen do dono
        // Época do jogador local (HudLocalPlayer.Generation) carimbada
        // no PointerDown: avançou = dono é de outra vida/sessão
        // (morte+respawn entre frames não passa pelo poll de morto).
        private int m_OwnerGeneration;
        private bool m_OwnerGenerationValid;
        private Camera m_PressCamera;      // câmera do PointerDown (overlay = null)
        private Vector2 m_PressScreenPosition; // px de tela do PointerDown (anti-fantasma do Began reusado)
        // startPosition do slot dono carimbado na primeira adoção
        // pelo poll: identidade do toque além do touchId (reuso que
        // já chega Moved/Stationary num hitch tem start de outro
        // controle). Só carimba finito; sem carimbo, vale o
        // comportamento anterior (Began/press).
        private Vector2 m_OwnerTouchStartPosition;
        private bool m_OwnerTouchStartValid;
        // startTime do slot dono carimbado na primeira adoção:
        // identidade exata do toque (fixo por toque no pacote),
        // fecha o reuso que começa dentro dos 24 px do carimbo de
        // posição e o slot cujo startPosition nunca é finito.
        // Só carimba finito > 0; sem carimbo, vale o anterior.
        private double m_OwnerTouchStartTime;
        private bool m_OwnerTouchStartTimeValid;
        private Vector2 m_KnobOffset;      // px de referência a partir do centro
        private Vector2 m_Output;          // último vetor escrito no bridge
        // Cancelamento da corrida automática ao mexer (ver
        // SprintCancelThreshold): saída anterior estava acima do limiar
        // (borda de subida) e âncora da posição em que o correr foi
        // visto ligado já acima do limiar (mexer a partir dela cancela;
        // parado nela, não).
        private bool m_PrevAboveSprintCancelThreshold;
        private bool m_SprintCancelAnchorValid;
        private Vector2 m_SprintCancelAnchor;

        public void Initialize(RectTransform knob, Image baseImage, Image knobImage,
            Image[] arrows, Vector2[] arrowDirs)
        {
            m_Knob = knob;
            m_BaseImage = baseImage;
            m_KnobImage = knobImage;
            m_Arrows = arrows;
            m_ArrowDirs = arrowDirs;
            // Knob novo já nasce na deflexão atual (Initialize pode
            // trocar o visual com o dedo segurado).
            SetKnobOffset(m_KnobOffset);
            SetPressedVisual(m_HasActivePointer);
            UpdateArrows();
        }

        private void Awake()
        {
            m_Rect = (RectTransform)transform;
            // Começa neutro mesmo se uma sessão anterior deixou resíduo.
            HudInputBridge.Move = Vector2.zero;
        }

        private void OnEnable()
        {
            // Posse/saída velha não sobrevive a reativar (OnDisable já
            // solta; isto cobre qualquer caminho que o tenha pulado):
            // dedo segurado através de desativar/reativar não retoma.
            if (m_HasActivePointer || m_Output != Vector2.zero) Release();
            // Troca de cena no meio do toque: o PointerUp pode se perder
            // (EventSystem da cena antiga destruído) — solta aqui para o
            // toque nunca ficar preso nem o joystick morto na cena nova.
            // sceneUnloaded cobre a troca aditiva sem load novo.
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (m_HasActivePointer || m_Output != Vector2.zero) Release();
            SetKnobOffset(Vector2.zero);
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (m_HasActivePointer || m_Output != Vector2.zero) Release();
            SetKnobOffset(Vector2.zero);
        }

        /// <summary>HUD operável = nenhum CanvasGroup ancestral (do
        /// próprio joystick até a raiz) com interactable ou
        /// blocksRaycasts desligado, respeitando ignoreParentGroups.
        /// Ler TODOS, sem cache: o grupo mais próximo pode ser o de
        /// opacidade do elemento (personalização/dynamic canvas),
        /// que espelha a raiz com atraso possível — cachear só ele
        /// escondia morte/menu do watchdog. Sem alocação (sobe a
        /// hierarquia curta; só roda com dedo/evento).</summary>
        private bool IsHudOperable()
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null) continue;
                if (!group.interactable || !group.blocksRaycasts)
                    return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        /// <summary>Sem jogador local ou jogador eliminado/sem vida —
        /// predicado único do HudLocalPlayer.IsDeadOrAbsent (vida só
        /// conta com max &gt; 0 p/ spawn 0/0 não virar morte; sem
        /// estado/vida legível falha aberto), o mesmo do
        /// JoystickTouchGuard/ActionButtonsStateGuard. Lido direto
        /// aqui, sem depender do CanvasGroup do guarda: guarda
        /// desativado reabre o grupo no OnDisable dele e, sem isto,
        /// o joystick capturava/escrevia Move morto. Resolve em O(1)
        /// com cache (sem Find/alocação no caminho quente).</summary>
        private static bool LocalPlayerDeadOrAbsent =>
            HudLocalPlayer.IsDeadOrAbsent;

        /// <summary>O dono nasceu em outra época do jogador local?
        /// Generation avança por evento em morte, respawn (inclusive
        /// mesmo objeto), despawn+spawn, troca de sessão e perda/
        /// troca de Stats/State — inclusive o ciclo inteiro entre
        /// dois frames, que o poll de LocalPlayerDeadOrAbsent nunca
        /// vê. Só lê Generation com dono carimbado (sem dono, sem
        /// custo e sem soltar nada).</summary>
        private bool OwnerGenerationStale =>
            m_HasActivePointer && m_OwnerGenerationValid
            && HudLocalPlayer.Generation != m_OwnerGeneration;

        // ------------------------------------------------------------------
        // Área de toque circular: os cantos do quadrado da TouchArea não
        // recebem raycast, então não bloqueiam controles vizinhos.
        // ------------------------------------------------------------------
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            // Desativado (mochila/personalização), menu aberto ou HUD
            // inoperável (morte): nem captura o raycast — o toque
            // atravessa p/ o que estiver embaixo em vez de ser
            // engolido por um joystick que não vai operar. (O grupo
            // raiz já desliga blocksRaycasts nesses casos; isto cobre
            // canvas aninhado/atraso de espelho e o componente
            // desativado, cujo gráfico continua com raycastTarget.)
            if (!isActiveAndEnabled || !GameManager.IsGameplayInputAllowed)
                return false;
            // Já há dono: o raycast atravessa a base p/ qualquer dedo
            // novo cair em tiro/câmera embaixo, sem depender do
            // PassThrough do JoystickTouchGuard (cujo Up sem filtro
            // de botão podia limpar o dono dele com o esquerdo ainda
            // abaixado). O dono não precisa de raycast: Drag/Up
            // chegam pela captura do EventSystem no PointerDown.
            // MAS dono morto não bloqueia: se o PointerUp se perdeu
            // (dedo levantou, touchId reusado em outro controle,
            // device removido) e o poll do Update ainda não rodou
            // neste frame, devolver false aqui fazia o retap na base
            // cair em câmera/tiro embaixo e ficar capturado lá —
            // joystick morto p/ esse dedo (inclusive atirando com o
            // outro) até levantar e tocar de novo, e o recapture de
            // mesmo pointerId do OnPointerDown nunca era alcançado
            // pelo raycast. Conferir o dono no ato (mesmo poll/
            // guardas do Update: geração velha, câmera do press
            // destruída, morto, HUD inoperável) e, se ele já não
            // existe, soltar e deixar ESTE toque seguir p/ as
            // guardas abaixo e capturar limpo. Dono vivo (ou legado
            // sem device p/ conferir): false, como antes — segundo
            // dedo segue p/ tiro/câmera e mover atirando não muda.
            // Poll aqui é idempotente (aplica a posição do dono,
            // igual ao Update) e sem reentrância no EventSystem.
            if (m_HasActivePointer)
            {
                if (OwnerGenerationStale
                    || IsDestroyedCamera(m_PressCamera)
                    || LocalPlayerDeadOrAbsent || !IsHudOperable())
                    Release();
                else if (PollActivePointer())
                    return false;
                // Poll/guardas soltaram o dono fantasma: cai p/ a
                // validação normal deste toque (raio/morto/operável
                // abaixo ainda recusam captura inválida).
            }
            // Posição/câmera inválida não captura: NaN passava no
            // teste de sqrMagnitude abaixo (comparação com NaN é
            // sempre falsa) e câmera destruída não é overlay.
            if (!IsFinite(screenPoint) || IsDestroyedCamera(eventCamera))
                return false;
            if (m_Rect == null) m_Rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Rect, screenPoint, eventCamera, out Vector2 local)
                || !IsFinite(local))
                return false;
            // 'local' está em px de referência (pivot no centro), em qualquer
            // resolução — o CanvasScaler cuida da escala.
            if (local.sqrMagnitude > TouchRadius * TouchRadius)
                return false;
            // Morto/sem jogador: nem captura (o grupo do guarda pode
            // estar reaberto se ele foi desativado — ver
            // LocalPlayerDeadOrAbsent).
            if (LocalPlayerDeadOrAbsent) return false;
            return IsHudOperable();
        }

        // ------------------------------------------------------------------
        // Ponteiro (multitoque: só o pointerId dono comanda o joystick)
        // ------------------------------------------------------------------
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null) return;
            // Só o botão esquerdo/toque comanda (mesmo padrão do
            // IsPrimaryPointer da personalização) — e ANTES de
            // qualquer posse: o pointerId do mouse é -1 p/ todo botão,
            // então um Down direito/meio caía no recapture de mesmo id
            // abaixo e derrubava o dono esquerdo ainda abaixado.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            // Mochila/personalização desativam este componente, mas o
            // EventSystem entrega PointerDown mesmo a Behaviour
            // desativado: sem esta guarda o toque atrás do painel
            // capturava o dedo e escrevia Move sem watchdog (Update
            // não roda desativado). Não capturar: segurar através do
            // fechamento não retoma, exige toque novo já reativado.
            // isActiveAndEnabled (não enabled): hierarquia inativa
            // também não opera. Dono velho improvável é esquecido.
            if (!isActiveAndEnabled)
            {
                if (m_HasActivePointer) Release();
                return;
            }
            if (m_HasActivePointer)
            {
                // Mesmo pointerId do dono = PointerUp anterior perdido
                // ou id reusado (mouse é sempre -1): um dedo de verdade
                // só recebe um Down, então isto é toque novo — descarta
                // o rastreio velho (device/âncora/visual) e recaptura
                // limpo abaixo. Outro pointerId é segundo dedo: não
                // rouba nem reseta o joystick. Mesmo pointerId de OUTRO
                // dispositivo (segundo mouse -1 / caneta -2) também é
                // segundo dedo: não rouba a posse do dono abaixado.
                if (eventData.pointerId != m_ActivePointerId
                    || !IsOwnerDevice(eventData)) return;
                Release();
            }
            // Menu/pause aberto: o HUD continua tocável atrás dele, mas o
            // toque não captura o joystick nem escreve Move. Como o dedo
            // nunca vira dono, segurar através do fechamento do menu
            // também não retoma (OnDrag/poll ignoram quem não é dono) —
            // exige levantar e tocar de novo já em jogo.
            if (!GameManager.IsGameplayInputAllowed) return;
            // Morto/sem jogador local (direto, sem depender do grupo
            // do guarda) ou HUD inoperável: idem, sem capturar —
            // reviver com o dedo abaixado não retoma.
            if (LocalPlayerDeadOrAbsent) return;
            if (!IsHudOperable()) return;
            // Captura só de press válido dentro da área: o Down pode
            // chegar borbulhando de gráfico filho (o filtro de
            // raycast da TouchArea não é consultado nesse caminho),
            // sintético, ou ser o recapture de um press longe após
            // Up perdido (clique no tiro com o mesmo mouse -1) —
            // capturar viraria deflexão cheia a partir de outro
            // controle. Posição não-finita idem: dono fantasma
            // bloqueando o segundo dedo pelo filtro. Câmera do
            // press destruída não é overlay: sem mapeamento
            // confiável, não captura. Press legítimo já passou
            // pelo filtro com este mesmo raio/conversão, então
            // nada válido é recusado aqui.
            if (IsDestroyedCamera(eventData.pressEventCamera)
                || !IsFinite(eventData.position))
                return;
            if (m_Rect == null) m_Rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Rect, eventData.position,
                    eventData.pressEventCamera, out Vector2 pressLocal)
                || !IsFinite(pressLocal)
                || pressLocal.sqrMagnitude > TouchRadius * TouchRadius)
                return;

            m_HasActivePointer = true;
            // Carimba a época DEPOIS das guardas de menu/morte acima:
            // se a vida trocar daqui em diante (inclusive entre
            // frames), Apply/Update veem o dono obsoleto e soltam.
            // O Apply imediato abaixo relê morto/operável, então
            // morrer entre a guarda e o carimbo não escreve Move.
            m_OwnerGeneration = HudLocalPlayer.Generation;
            m_OwnerGenerationValid = true;
            m_ActivePointerId = eventData.pointerId;
            m_PressCamera = eventData.pressEventCamera;
            m_PressScreenPosition = eventData.position;
            m_PressFrame = Time.frameCount;
            // Identidade real do dedo/botão para o watchdog do Update.
            // (pointerId de toque é (deviceId<<24)+touchId — não serve para
            // consultar o Touchscreen; o touchId vem no evento estendido.)
            m_ActiveTouchId = 0;
            m_IsTouchPointer = false;
            m_PollSawEstablishedPointer = false;
            m_OwnerTouchStartValid = false;
            m_OwnerTouchStartTimeValid = false;
            m_ActiveDevice = null;
            if (eventData is ExtendedPointerEventData extended)
            {
                m_ActiveDevice = extended.device;
                // Touchscreen é toque mesmo com touchId 0: o módulo de
                // UI só marca UIPointerType.Touch quando touchId != 0
                // (touchId 0 cai em MouseOrPen com device Touchscreen)
                // e, sem isto, o poll caía no "device não pollável" e
                // soltava o dono no primeiro Update.
                if (extended.pointerType == UIPointerType.Touch
                    || m_ActiveDevice is Touchscreen)
                {
                    // touchId pode ser 0: quem diz "é toque" é o flag,
                    // não o id (senão o watchdog nunca armava p/ ele).
                    m_IsTouchPointer = true;
                    m_ActiveTouchId = extended.touchId;
                    // Device nulo/não-Touchscreen: resolve o exato
                    // pelo pointerId p/ o poll armar (senão Up
                    // perdido virava fantasma só-por-eventos).
                    if (!(m_ActiveDevice is Touchscreen))
                    {
                        Touchscreen resolved = ResolveTouchscreen(
                            m_ActivePointerId, m_ActiveTouchId);
                        if (resolved != null) m_ActiveDevice = resolved;
                    }
                }
            }
            // Carimba a identidade do toque JÁ no Down: esperar a
            // primeira adoção pelo poll deixava a janela em que o
            // dono solta (Up perdido) e um dedo novo reusa o
            // touchId antes do poll seguinte — o poll adotava o
            // estranho e carimbava a identidade dele. Com o
            // carimbo do press, slot de outro toque não casa e o
            // poll solta sem adotar.
            if (m_IsTouchPointer && m_ActiveDevice is Touchscreen ownerScreen)
                StampOwnerTouchIdentity(ownerScreen);
            SetPressedVisual(true);
            ApplyPointer(eventData); // resposta imediata, sem esperar arrastar
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null) return;
            // Botão direito/meio arrastando (mesmo pointerId -1 do
            // mouse) não move nem derruba o dono esquerdo.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            // Desativado no meio do gesto (mochila/personalização):
            // OnDisable já soltou, mas o EventSystem pode seguir
            // entregando Drag a Behaviour desativado — nunca aplicar.
            if (!isActiveAndEnabled)
            {
                if (m_HasActivePointer) Release();
                return;
            }
            if (!IsActivePointer(eventData)) return;
            // Drag em frame posterior ao press prova posse
            // estabelecida mesmo antes do primeiro poll (fecha a
            // janela de reuso de touchId/botão). No frame do press
            // NÃO marca: flick rápido cruzando o limiar de drag já
            // no Down fazia o poll do mesmo frame ver Began/
            // wasPressedThisFrame como reuso e derrubar o dono
            // legítimo recém-capturado.
            if (Time.frameCount > m_PressFrame)
                m_PollSawEstablishedPointer = true;
            // Menu abriu no meio do gesto: solta e esquece o dedo em vez
            // de escrever Move atrás do menu. Fechar o menu com o dedo
            // ainda abaixado não retoma (já não há dono; os próximos
            // OnDrag deste pointerId caem no IsActivePointer acima).
            if (!GameManager.IsGameplayInputAllowed) { Release(); return; }
            ApplyPointer(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData == null) return;
            // Up do botão direito/meio (pointerId -1 igual ao do dono
            // esquerdo) não solta o joystick com o esquerdo abaixado.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!IsActivePointer(eventData)) return;
            Release();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData == null) return;
            // Rede de segurança: se o arrasto terminar sem PointerUp (ex.: o
            // EventSystem cancelar o ponteiro), solta do mesmo jeito. Se o
            // PointerUp vier depois, ele é ignorado (já não há dono).
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!IsActivePointer(eventData)) return;
            Release();
        }

        private bool IsActivePointer(PointerEventData eventData)
        {
            return m_HasActivePointer
                && eventData.pointerId == m_ActivePointerId
                && IsOwnerDevice(eventData);
        }

        /// <summary>O evento veio do dispositivo dono do gesto?
        /// pointerId sozinho não basta: todo mouse compartilha -1 e
        /// toda caneta -2, então Drag/Up de um segundo mouse/caneta
        /// moveria/soltaria o joystick com o dono ainda abaixado
        /// (andar atirando cortado no meio). Compara o deviceId do
        /// evento estendido com o capturado no PointerDown. Dono
        /// COM device conhecido só obedece a evento estendido do
        /// mesmo device: evento sem device (legado/sintético, id
        /// -1/-2 compartilhado) não prova ser o dono, então não
        /// move/solta/recaptura — e não vira fantasma, porque o
        /// poll aplica a posição e solta pelo device real mesmo
        /// se Drag/Up vierem sem device. Só o dono capturado SEM
        /// device (legado puro) vale só pelo pointerId, como antes.
        /// Dono removido/reconectado com deviceId
        /// novo: os eventos dele são ignorados, mas o poll solta a
        /// posse no próximo Update (added=false), sem prender.</summary>
        private bool IsOwnerDevice(PointerEventData eventData)
        {
            if (m_ActiveDevice == null) return true;
            return eventData is ExtendedPointerEventData extended
                && extended.device != null
                && extended.device.deviceId == m_ActiveDevice.deviceId;
        }

        /// <summary>Touchscreen exato de um toque pelo pointerId:
        /// (deviceId&lt;&lt;24)+touchId, exceto touchId 0, em que o
        /// pointerId é o próprio deviceId (MakePointerIdForTouch/
        /// GetPointerStateIndexFor do pacote InputSystem). Null se
        /// o device não existe (ainda) ou não é Touchscreen — aí o
        /// poll tenta de novo no próximo frame, sem adotar
        /// Touchscreen.current nem dedo estranho.</summary>
        private static Touchscreen ResolveTouchscreen(
            int pointerId, int touchId)
        {
            // & 0xFF: deviceId 128..255 deixa o pointerId negativo e o
            // >> aritmético sinal-estenderia p/ um id inexistente.
            int deviceId = touchId != 0
                ? (pointerId >> 24) & 0xFF : pointerId;
            return UnityEngine.InputSystem.InputSystem
                .GetDeviceById(deviceId) as Touchscreen;
        }

        /// <summary>Carimba startTime/startPosition do slot dono
        /// no PointerDown (ver REUSO ANTES DO PRIMEIRO POLL e
        /// CARIMBO DO FLICK DESLOCADO no resumo da classe).
        /// Candidato: slot ativo do touchId com startPosition OU
        /// posição atual a ≤24 px do press — o start prova o
        /// Down entregue atrasado (dedo já andou), a posição
        /// atual prova o flick cujo Down já nasceu deslocado do
        /// start; entre candidatos, o mais perto por qualquer
        /// uma das duas. Slot encerrado do mesmo id coexistindo
        /// é ignorado. Sem candidato (device ainda sem o slot,
        /// evento sintético, Down velho com o id já reusado em
        /// outro controle), não carimba nada: o poll carimba na
        /// primeira adoção, como antes.</summary>
        private void StampOwnerTouchIdentity(Touchscreen touchscreen)
        {
            var touches = touchscreen.touches;
            float bestSqrDistance = TouchReuseMaxDistancePx
                * TouchReuseMaxDistancePx;
            bool found = false;
            Vector2 bestStart = Vector2.zero;
            bool bestStartFinite = false;
            double bestStartTime = 0.0;
            bool bestStartTimeUsable = false;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId.ReadValue() != m_ActiveTouchId) continue;
                UnityEngine.InputSystem.TouchPhase phase =
                    touch.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None
                    || phase == UnityEngine.InputSystem.TouchPhase.Ended
                    || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    continue;
                Vector2 start = touch.startPosition.ReadValue();
                bool startFinite = IsFinite(start);
                Vector2 current = touch.position.ReadValue();
                // Start OU posição atual perto do press provam o
                // slot (ver CARIMBO DO FLICK DESLOCADO): só o
                // start falhava no flick/hitch em que o Down já
                // é processado deslocado de onde o dedo nasceu,
                // deixando a identidade sem carimbo até o poll.
                float sqrDistance = float.PositiveInfinity;
                if (startFinite)
                    sqrDistance = (start - m_PressScreenPosition)
                        .sqrMagnitude;
                if (IsFinite(current))
                    sqrDistance = Mathf.Min(sqrDistance,
                        (current - m_PressScreenPosition)
                            .sqrMagnitude);
                if (sqrDistance > bestSqrDistance) continue;
                double startTime = touch.startTime.ReadValue();
                bestSqrDistance = sqrDistance;
                found = true;
                bestStart = start;
                bestStartFinite = startFinite;
                bestStartTime = startTime;
                bestStartTimeUsable = startTime > 0.0
                    && !double.IsNaN(startTime)
                    && !double.IsInfinity(startTime);
            }
            if (!found) return;
            if (bestStartFinite)
            {
                m_OwnerTouchStartPosition = bestStart;
                m_OwnerTouchStartValid = true;
            }
            if (bestStartTimeUsable)
            {
                m_OwnerTouchStartTime = bestStartTime;
                m_OwnerTouchStartTimeValid = true;
            }
        }

        private static bool IsFinite(Vector2 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x)
            && !float.IsNaN(v.y) && !float.IsInfinity(v.y);

        /// <summary>Câmera destruída (fake-null do Unity) não é a
        /// câmera nula de overlay: ReferenceEquals distingue a
        /// referência morta do null de verdade. Tratar destruída
        /// como overlay mapearia o dedo com a matemática errada
        /// num canvas em câmera, em vez de soltar/recusar.</summary>
        private static bool IsDestroyedCamera(Camera camera) =>
            !ReferenceEquals(camera, null) && camera == null;

        private void ApplyPointer(PointerEventData eventData)
        {
            ApplyScreenPosition(eventData.position, eventData.pressEventCamera);
        }

        private void ApplyScreenPosition(Vector2 screenPosition, Camera eventCamera)
        {
            // Defesa em profundidade p/ todos os caminhos (Down/Drag/
            // poll): desativado, menu aberto, morto/sem jogador,
            // dono de outra vida/sessão (Generation avançou) ou HUD
            // inoperável nunca escreve Move nem cancela corrida
            // — solta e esquece o dedo. FireHeld/AimingHeld NÃO
            // entram: mover atirando/mirando é o comportamento pedido.
            if (!isActiveAndEnabled || !GameManager.IsGameplayInputAllowed
                || OwnerGenerationStale || LocalPlayerDeadOrAbsent
                || !IsHudOperable())
            {
                if (m_HasActivePointer) Release();
                return;
            }
            // Câmera do press destruída no meio do gesto (troca de
            // rig sem troca de cena): solta e esquece o dedo em vez
            // de mapear como overlay. Exige toque novo já com a
            // câmera nova, igual a menu/morte.
            if (IsDestroyedCamera(eventCamera))
            {
                if (m_HasActivePointer) Release();
                return;
            }
            if (m_Rect == null) m_Rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_Rect, screenPosition, eventCamera, out Vector2 local)
                || !IsFinite(local))
            {
                // Posição inválida/não-finita (device glitch, câmera
                // destruída): parar de andar sem envenenar knob/
                // m_Output com NaN (a ponte já sanitiza, o visual e a
                // deduplicação não). Dono mantido: o próximo poll com
                // posição válida retoma — diferente de menu/morte,
                // que esquecem o dedo nas guardas acima.
                SetKnobOffset(Vector2.zero);
                EvaluateSprintCancel(Vector2.zero);
                SetOutput(Vector2.zero);
                return;
            }

            // Knob acompanha o dedo, limitado ao raio de curso (360°).
            SetKnobOffset(Vector2.ClampMagnitude(local, TravelRadius));

            // Sensibilidade proporcional: magnitude = distância/raio, com a
            // zona morta descontada e reescalonada para a saída ir de 0 a 1
            // de forma suave (sem salto ao sair da zona morta).
            Vector2 normalized = m_KnobOffset / TravelRadius;
            float magnitude = normalized.magnitude;
            Vector2 output = Vector2.zero;
            if (magnitude > DeadZone)
            {
                float scaled = Mathf.Clamp01((magnitude - DeadZone) / (1f - DeadZone));
                output = normalized / magnitude * scaled; // direção × intensidade ≤ 1
            }
            // Antes de escrever na ponte: se este gesto cancela a corrida
            // automática, o SprintHeld já cai neste mesmo frame (a
            // integração não injeta um frame de corrida na direção nova).
            // A saída em si não muda: zona morta 0,10 + reescala como
            // estavam, e a curva magnitude^0,75 continua só na integração.
            EvaluateSprintCancel(output);
            SetOutput(output);
        }

        /// <summary>
        /// Mexer no joystick enquanto corre (corrida automática do toggle)
        /// cancela o correr e volta a andar na direção/velocidade pedidas:
        /// - BORDA de subida: cruzar SprintCancelThreshold com o correr
        ///   ligado (pegar e empurrar, inclusive flick dentro de um frame
        ///   só) desliga SprintHeld na hora.
        /// - Já segurado acima do limiar quando o correr liga: a primeira
        ///   posição vista vira âncora e NÃO cancela (toque parado segue
        ///   correndo na direção segurada, como a integração já fazia);
        ///   mexer SprintCancelMoveDelta a partir dela cancela — sem isto
        ///   não havia borda nenhuma e a corrida seguia em magnitude
        ///   cheia por mais que o dedo mudasse de direção/curso.
        /// - Abaixo do limiar (zona morta inclusa) nunca cancela, parado
        ///   ou mexendo; voltar a cruzar para cima é borda nova.
        /// Chamado a cada ApplyScreenPosition (PointerDown/Drag e poll por
        /// frame do watchdog), então ligar o correr com o dedo parado
        /// ancora na posição atual mesmo sem a saída mudar.
        /// </summary>
        private void EvaluateSprintCancel(Vector2 output)
        {
            bool above = output.magnitude > SprintCancelThreshold;
            if (!HudInputBridge.SprintHeld)
            {
                // Sem corrida, só acompanha o nível p/ a próxima borda ser
                // real (ligar o correr já acima não é borda) e esquece a
                // âncora: ela renasce na posição em que o correr ligar.
                m_PrevAboveSprintCancelThreshold = above;
                m_SprintCancelAnchorValid = false;
                return;
            }
            if (!above)
            {
                m_PrevAboveSprintCancelThreshold = false;
                m_SprintCancelAnchorValid = false;
                return;
            }
            if (!m_PrevAboveSprintCancelThreshold)
            {
                // Borda de subida acima do limiar durante a corrida.
                HudInputBridge.SprintHeld = false;
                m_PrevAboveSprintCancelThreshold = true;
                m_SprintCancelAnchorValid = false;
                return;
            }
            if (!m_SprintCancelAnchorValid)
            {
                // Correr ligou com o joystick já segurado acima do limiar:
                // ancora aqui, sem cancelar toque parado.
                m_SprintCancelAnchor = output;
                m_SprintCancelAnchorValid = true;
                return;
            }
            if ((output - m_SprintCancelAnchor).magnitude > SprintCancelMoveDelta)
            {
                HudInputBridge.SprintHeld = false;
                m_SprintCancelAnchorValid = false;
            }
        }

        private void Release()
        {
            m_HasActivePointer = false;
            // Soltou: próximo pegar-e-empurrar é borda nova (se a corrida
            // automática estiver ligada, cancela ao cruzar o limiar) e
            // nenhuma âncora velha cancela o toque seguinte.
            m_PrevAboveSprintCancelThreshold = false;
            m_SprintCancelAnchorValid = false;
            m_ActiveTouchId = 0;
            m_IsTouchPointer = false;
            m_PollSawEstablishedPointer = false;
            m_OwnerTouchStartValid = false;
            m_OwnerTouchStartTimeValid = false;
            m_ActiveDevice = null;
            m_OwnerGenerationValid = false;
            m_PressCamera = null;
            m_PressScreenPosition = Vector2.zero;
            m_PressFrame = -1;
            SetOutput(Vector2.zero);   // zera na hora ao soltar
            SetPressedVisual(false);
            // O knob volta ao centro animado no Update (só o visual).
        }

        // ------------------------------------------------------------------
        // Saída / visual
        // ------------------------------------------------------------------
        private void SetOutput(Vector2 value)
        {
            // A ponte pode ter sido zerada por fora (OnNetworkDespawn do
            // CoreInputHandler): só deduplica se ela já tem este valor,
            // senão segurar o dedo parado nunca reescreveria o vetor.
            if (m_Output == value && HudInputBridge.Move == value) return;
            m_Output = value;
            HudInputBridge.Move = value;
            UpdateArrows();
        }

        private void SetKnobOffset(Vector2 offset)
        {
            m_KnobOffset = offset;
            if (m_Knob != null) m_Knob.anchoredPosition = offset;
        }

        private void SetPressedVisual(bool pressed)
        {
            if (m_BaseImage != null)
                m_BaseImage.color = pressed ? Color.white : BaseIdleTint;
            if (m_KnobImage != null)
                m_KnobImage.color = pressed ? Color.white : KnobIdleTint;
        }

        private void UpdateArrows()
        {
            if (m_Arrows == null || m_ArrowDirs == null) return;
            float magnitude = m_Output.magnitude;
            for (int i = 0; i < m_Arrows.Length && i < m_ArrowDirs.Length; i++)
            {
                if (m_Arrows[i] == null) continue;
                // Acende (discretamente) a(s) setinha(s) da direção atual;
                // na diagonal, as duas vizinhas acendem parcialmente.
                float intensity = 0f;
                if (magnitude > 0.001f)
                    intensity = Mathf.Clamp01(Vector2.Dot(m_ArrowDirs[i], m_Output / magnitude))
                                * magnitude;
                m_Arrows[i].color = Color.Lerp(ArrowIdleColor, ArrowActiveColor, intensity);
            }
        }

        private void Update()
        {
            // Atirar/socar/mirar cancela a corrida (rede local: ponte
            // e handler já cancelam no ato/frame; isto fecha qualquer
            // caminho que religue SprintHeld com o tiro/mira segurado
            // sem passar por eles). Tiro só nos slots que atiram/
            // socam (3=arma, 4=punho, espelho de HudInputBridge): com
            // item (0..2) o botão não dispara e não cancela; mira
            // cancela em qualquer slot (espelho AimingHeld). Move
            // NÃO é tocado — mover atirando/mirando continua livre,
            // só o correr cai p/ andar (4,2 m/s na integração).
            if (HudInputBridge.SprintHeld
                && (HudInputBridge.AimingHeld
                    || (HudInputBridge.FireHeld
                        && (HudInputBridge.SelectedSlot == 3
                            || HudInputBridge.SelectedSlot == 4))))
                HudInputBridge.SprintHeld = false;
            // Menu/pause abriu, HUD inoperável (morte/sem jogador
            // local: HudBootstrap desliga o grupo raiz sem OnDisable),
            // dono de outra vida/sessão (Generation avançou — cobre
            // morte+respawn entre frames e o caminho legado sem
            // device, cujo poll não passa pelo Apply antes de
            // reafirmar a saída abaixo), câmera do press destruída
            // (idem: dono legado/toque sem device resolvido nunca
            // passa pelo Apply, então sem esta guarda o poll
            // retornava dono e a reafirmação abaixo prendia o
            // latch Move p/ sempre com o Up perdido) ou EventSystem
            // sumiu no meio do gesto — mesmo com o dedo parado, sem
            // OnDrag para disparar a guarda: limpa o latch Move e
            // esquece o toque dono na hora, para não voltar andando
            // sozinho ao fechar/reviver nem retomar com o dedo
            // segurado. Sem toque nem saída, não escreve nada (não
            // briga com quem zera a ponte por fora:
            // mochila/personalização/despawn).
            // (dono/saída primeiro: sem gesto não lê estado nenhum)
            if ((m_HasActivePointer || m_Output != Vector2.zero)
                && (!GameManager.IsGameplayInputAllowed
                    || OwnerGenerationStale || LocalPlayerDeadOrAbsent
                    || IsDestroyedCamera(m_PressCamera)
                    || !IsHudOperable() || EventSystem.current == null))
            {
                Release();
            }
            else if (m_HasActivePointer)
            {
                if (PollActivePointer())
                {
                    // Reafirma a saída se a ponte foi zerada por fora
                    // (despawn) com o dedo ainda pressionado.
                    if (HudInputBridge.Move != m_Output)
                        HudInputBridge.Move = m_Output;
                    return;
                }
                // PollActivePointer soltou o toque: cai para o retorno
                // animado do knob abaixo.
            }
            if (m_KnobOffset.sqrMagnitude < 0.25f)
            {
                if (m_KnobOffset != Vector2.zero) SetKnobOffset(Vector2.zero);
                return;
            }
            // Retorno automático ao centro (~0,15 s), em tempo não escalado
            // para funcionar mesmo com o jogo pausado em timeScale 0.
            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            SetKnobOffset(Vector2.Lerp(m_KnobOffset, Vector2.zero, t));
        }

        /// <summary>
        /// Watchdog do toque dono: lê o dispositivo real a cada frame.
        /// - Aplica a posição atual do dedo/botão (ajuste fino sem esperar
        ///   o limiar de drag do EventSystem; o OnDrag continua valendo e
        ///   aplicar a mesma posição é idempotente).
        /// - Se o dedo/botão já soltou e o PointerUp se perdeu (troca de
        ///   cena, EventSystem recriado, morte), solta aqui — nunca fica
        ///   toque preso nem joystick morto.
        /// Retorna false se soltou o toque. Sem dispositivo conhecido
        /// (evento não estendido), mantém o comportamento só por eventos.
        /// </summary>
        private bool PollActivePointer()
        {
            // Guarda do poll (defesa em profundidade: o Update já soltou
            // antes de chamar aqui com menu aberto): nunca aplicar a
            // posição do dedo nem reafirmar Move atrás do menu.
            if (!GameManager.IsGameplayInputAllowed) { Release(); return false; }
            if (m_IsTouchPointer)
            {
                var touchscreen = m_ActiveDevice as Touchscreen;
                if (touchscreen == null)
                {
                    // Device do Down era nulo/não-Touchscreen e a
                    // resolução pelo pointerId ainda não achou o
                    // exato (device registrado depois do Down?):
                    // tenta de novo a cada poll. NÃO cair p/
                    // Touchscreen.current — ele adotaria qualquer
                    // dedo com o mesmo touchId em outra tela/
                    // dispositivo (Move fantasma). Não resolvendo,
                    // fica só por eventos: Up/EndDrag do dono
                    // soltam, e menu/morte/foco/cena seguem
                    // soltando nas guardas do Update.
                    touchscreen = ResolveTouchscreen(
                        m_ActivePointerId, m_ActiveTouchId);
                    if (touchscreen == null) return true;
                    m_ActiveDevice = touchscreen;
                }
                // Dispositivo removido no meio do toque: o dedo não
                // existe mais — solta em vez de ler estado velho.
                if (!touchscreen.added)
                {
                    Release();
                    return false;
                }
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.touchId.ReadValue() != m_ActiveTouchId) continue;
                    UnityEngine.InputSystem.TouchPhase phase = touch.phase.ReadValue();
                    // Slot inativo tem touchId 0 + fase None: não é o
                    // dedo dono (cujo id pode ser 0 de verdade) — segue
                    // procurando; se só houver slot inativo, cai no
                    // "sumiu da lista" abaixo e solta.
                    if (phase == UnityEngine.InputSystem.TouchPhase.None)
                        continue;
                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended
                        || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        // Slot encerrado pode coexistir com o slot ativo
                        // do mesmo touchId (reuso no mesmo frame): segue
                        // procurando o ativo — as guardas abaixo
                        // decidem se ele é o dono ou dedo novo. Sem slot
                        // ativo do dono, cai no Release após o laço.
                        continue;
                    }
                    // Identidade além do touchId: slot ativo cujo
                    // startPosition está longe do carimbado na
                    // primeira adoção é dedo novo reusando o id —
                    // inclusive quando o reuso já chega
                    // Moved/Stationary (hitch processou Began+Moved
                    // no mesmo update e a guarda de Began nunca vê
                    // a fase). Não adota nem solta de imediato:
                    // segue procurando o slot do dono (slots do
                    // mesmo id podem coexistir); sem ele, o Release
                    // após o laço esquece o dono sem escrever a
                    // posição estranha. Start não-finito não prova
                    // nada: trata como candidato, como antes.
                    // Identidade exata: startTime válido diferente
                    // do carimbado é outro toque reusando o id,
                    // mesmo começando dentro dos 24 px do carimbo
                    // de posição abaixo (retocar a base após Up
                    // perdido). 0/não-finito não prova nada.
                    double touchStartTime = touch.startTime.ReadValue();
                    bool touchStartTimeUsable = touchStartTime > 0.0
                        && !double.IsNaN(touchStartTime)
                        && !double.IsInfinity(touchStartTime);
                    if (m_OwnerTouchStartTimeValid
                        && touchStartTimeUsable
                        && touchStartTime != m_OwnerTouchStartTime)
                        continue;
                    Vector2 touchStart = touch.startPosition.ReadValue();
                    if (m_OwnerTouchStartValid && IsFinite(touchStart)
                        && (touchStart - m_OwnerTouchStartPosition)
                            .sqrMagnitude
                            > TouchReuseMaxDistancePx
                              * TouchReuseMaxDistancePx)
                        continue;
                    if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                    {
                        // Began no mesmo frame do Down é o próprio dono
                        // (ordem Update×EventSystem); Began DEPOIS de o
                        // poll já ter visto o dono estabelecido — ou em
                        // frame posterior ao do press, mesmo sem posse
                        // estabelecida (dono soltou com Up perdido e o
                        // touchId foi reusado antes do primeiro poll;
                        // o Began do dono nasce no frame do Down) — é
                        // dedo novo reusando o touchId: solta e esquece
                        // em vez de adotar a posição dele (posse só
                        // nasce num PointerDown).
                        if (m_PollSawEstablishedPointer
                            || Time.frameCount > m_PressFrame)
                        {
                            Release();
                            return false;
                        }
                        // Began ainda não estabelecido mas longe do
                        // press: Up perdido + dedo novo reusando o
                        // touchId dentro do mesmo frame (o Began do
                        // dono nasce na posição do press). Solta sem
                        // adotar — posse só nasce num PointerDown.
                        // !(<=) também pega distância NaN (press ou
                        // posição não-finita): sem prova de ser o dono,
                        // solta em vez de adotar.
                        if (!((touch.position.ReadValue()
                                - m_PressScreenPosition).sqrMagnitude
                            <= TouchReuseMaxDistancePx
                              * TouchReuseMaxDistancePx))
                        {
                            Release();
                            return false;
                        }
                    }
                    else
                    {
                        m_PollSawEstablishedPointer = true;
                    }
                    // Primeira adoção: carimba a identidade do slot
                    // dono p/ o anti-reuso acima. Comparar com o
                    // carimbo (e não com o press) preserva flick
                    // legítimo cujo PointerDown só foi processado
                    // já deslocado do startPosition.
                    if (!m_OwnerTouchStartValid && IsFinite(touchStart))
                    {
                        m_OwnerTouchStartPosition = touchStart;
                        m_OwnerTouchStartValid = true;
                    }
                    if (!m_OwnerTouchStartTimeValid
                        && touchStartTimeUsable)
                    {
                        m_OwnerTouchStartTime = touchStartTime;
                        m_OwnerTouchStartTimeValid = true;
                    }
                    ApplyScreenPosition(touch.position.ReadValue(), m_PressCamera);
                    // Apply pode ter soltado (guarda de operável/menu).
                    return m_HasActivePointer;
                }
                // Nenhum slot ativo com o touchId (sumiu da lista ou só
                // restou Ended/Canceled): o dedo já soltou e o
                // PointerUp se perdeu — solta aqui.
                Release();
                return false;
            }

            if (m_ActiveDevice is Mouse mouse)
            {
                if (!mouse.added || !mouse.leftButton.isPressed)
                {
                    Release();
                    return false;
                }
                // Anti-reuso (espelho do Began do toque): botão
                // pressionado DE NOVO depois de posse estabelecida
                // só acontece se ele soltou no meio — Up perdido +
                // clique novo (ex.: no tiro, longe da base) não
                // adota a posição dele como deflexão. Idem press
                // visto em frame posterior ao do Down mesmo sem
                // posse estabelecida: o press do dono nasce no
                // frame do Down, então wasPressedThisFrame depois
                // dele é clique novo após Up perdido antes do
                // primeiro poll. No frame do press
                // wasPressedThisFrame é o próprio dono: não solta,
                // só arma o estabelecido quando o botão segue
                // segurado sem novo press.
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (m_PollSawEstablishedPointer
                        || Time.frameCount > m_PressFrame)
                    {
                        Release();
                        return false;
                    }
                }
                else
                {
                    m_PollSawEstablishedPointer = true;
                }
                ApplyScreenPosition(mouse.position.ReadValue(), m_PressCamera);
            }
            else if (m_ActiveDevice is Pen pen)
            {
                if (!pen.added || !pen.tip.isPressed)
                {
                    Release();
                    return false;
                }
                // Mesmo anti-reuso do mouse, na ponta da caneta
                // (inclusive press em frame posterior ao do Down
                // sem posse estabelecida).
                if (pen.tip.wasPressedThisFrame)
                {
                    if (m_PollSawEstablishedPointer
                        || Time.frameCount > m_PressFrame)
                    {
                        Release();
                        return false;
                    }
                }
                else
                {
                    m_PollSawEstablishedPointer = true;
                }
                ApplyScreenPosition(pen.position.ReadValue(), m_PressCamera);
            }
            else if (m_ActiveDevice != null)
            {
                // Device conhecido mas não pollável aqui (não é
                // Mouse/Pen, e toque já foi tratado acima): posse
                // não verificável — se o Up se perder, ficaria
                // fantasma prendendo o joystick e o latch Move.
                // Solta; um toque novo recaptura limpo.
                Release();
                return false;
            }
            // Sem dispositivo conhecido: só por eventos (retorna dono).
            // Com dispositivo: Apply pode ter soltado nas guardas.
            return m_HasActivePointer;
        }

        // ------------------------------------------------------------------
        // Segurança: nunca deixar Move preso se o HUD sumir / app pausar
        // no meio do toque.
        // ------------------------------------------------------------------
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (m_HasActivePointer || m_Output != Vector2.zero) Release();
            SetKnobOffset(Vector2.zero);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (m_HasActivePointer || m_Output != Vector2.zero)
            {
                m_HasActivePointer = false;
                m_OwnerGenerationValid = false;
                m_Output = Vector2.zero;
                HudInputBridge.Move = Vector2.zero;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // Perder foco no meio do toque: o PointerUp pode nunca
            // chegar e o dedo segurado ao voltar não retoma. Knob
            // zera já (ausência longa: não voltar defletido).
            if (!hasFocus
                && (m_HasActivePointer || m_Output != Vector2.zero))
            {
                Release();
                SetKnobOffset(Vector2.zero);
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus
                && (m_HasActivePointer || m_Output != Vector2.zero))
            {
                Release();
                SetKnobOffset(Vector2.zero);
            }
        }
    }
}
