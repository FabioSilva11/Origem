using System.Collections.Generic;
using System.Reflection;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Crosshair;
using Origem.HudMobile.Customize;
using Origem.HudMobile.WeaponHud;
using Unity.Netcode;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// FRENTE HIP CARRY POSE: corrige o "atira para baixo" sem mirar
    /// (reclamação do Fabio) reusando a pose UpperBody que o template já
    /// tem para as 4 armas — sem animação nova (Mixamo bloqueado por login
    /// Adobe), sem tocar câmera/AimController/HudAimState/esqueleto/
    /// animações/arma. Só a NOSSA camada escreve nos Animators dos
    /// jogadores, depois do ShooterAnimator e antes da avaliação do
    /// Animator (ver DefaultExecutionOrder).
    ///
    /// MECÂNICA: armado e fora do ADS, forçamos o parâmetro IsAiming=true
    /// do Animator (o ShooterAnimator escreve o valor real do
    /// AimController no Update dele, em TODAS as instâncias; nós
    /// sobrescrevemos no nosso Update, que roda depois). Com
    /// IsAiming=true as transições AnyState existentes da camada
    /// UpperBody levam ao estado da arma equipada (Assault Rifle/
    /// HandGun/Shotgun/Grenade Launcher, por WeaponTypeID), e modulamos
    /// o PESO da camada: ~0,65 no hip (arma levantada mas relaxada,
    /// misturada com a locomoção da Base Layer) e 1,0 no
    /// ADS/recarga/troca/colisão, com amortecimento exponencial entre
    /// os dois. StrafeX/StrafeY são escritos enquanto forçamos a pose,
    /// porque a Base Layer também reage ao IsAiming (estado "Walk when
    /// Aiming", blend por StrafeX/Y): sem isso as pernas ficariam no
    /// centro do blend andando de lado/trás. Jogador local: do
    /// CoreMovement.MoveInput mesclado (joystick + teclado/gamepad +
    /// corrida automática, a MESMA fonte que o ShooterAnimator usa no
    /// ADS) e só no hip — no ADS quem escreve continua sendo o
    /// ShooterAnimator, sem dois escritores. Sem CoreMovement
    /// resolvido, fallback HudInputBridge.Move/SprintHeld (só touch).
    /// Jogador remoto: derivado do deslocamento sincronizado do
    /// NetworkTransform (ver REDE), no hip e no ADS.
    ///
    /// TRADE-OFF "sempre que armado" vs "só com FireHeld": escolhemos
    /// SEMPRE que armado, para a arma já estar levantada andando/correndo
    /// e o tiro do hip sair da pose certa desde o primeiro frame (só com
    /// FireHeld haveria o atraso da transição de 0,25 s da camada e o
    /// personagem voltaria a "apontar para baixo" entre rajadas). Custos:
    /// (1) a Base Layer fica no "Walk when Aiming" enquanto armado — as
    /// pernas andam em strafe e não há mais a corrida com arma baixa;
    /// (2) o parâmetro IsAiming do Animator deixa de significar ADS de
    /// verdade (o único leitor de volta é o ShooterAnimator, que usa
    /// o true forçado do frame anterior como "pose armada" p/ o
    /// modificador de cadência do sprint — cooperação intencional;
    /// o AimController.IsAiming, que manda em câmera/rig, não é
    /// tocado, e é ELE que lemos para decidir ADS — nunca o
    /// parâmetro, poluído
    /// pelo forçamento); (3) recarga e troca de arma passam a animar
    /// também no hip local — as transições existentes de
    /// Reload/WeaponSwitch EXIGEM IsAiming=true, então forçar a pose
    /// conserta isso de quebra (peso vai a 1,0 nesses estados para a
    /// animação não ficar diluída).
    ///
    /// GATES DO JOGADOR LOCAL (fora deles não forçamos nada; o
    /// ShooterAnimator volta a ser o único escritor de IsAiming/Strafe):
    /// - punho/desarmado (WeaponCardState.IsArmed == false), item
    ///   selecionado no inventário rápido (SelectedSlot != 3; o
    ///   sentinela "desarmado" do WeaponHudUpdater também cai aqui)
    ///   ou SEM ARMA REAL na mão (WeaponController ausente,
    ///   CurrentWeapon null no pré-loadout/falha de loadout, ou
    ///   IsUnequipped — ver LocalArmed; o card nasce armado no
    ///   slot 3, então sem este gate o spawn levantava os braços
    ///   vazios e jogava as pernas no "Walk when Aiming" enquanto
    ///   o remoto, gateado por hasWeapon, ficava em peso 0):
    ///   alvo de peso 0, o MESMO que o WeaponHudUpdater reaplica no
    ///   poll de 0,05 s. Restaurar 1,0 aqui criava dente de serra
    ///   (nós amortecíamos 0→~0,39 todo frame, o poll zerava) com
    ///   transmissão de peso a cada frame onde esta cópia é a
    ///   autoridade do NetworkAnimator — ele compara peso com
    ///   igualdade exata. Com alvo 0 os dois escritores concordam e
    ///   o peso fica estável em 0 (snap abaixo de 0,001), sem churn.
    ///   Este gate tem precedência sobre morte/UI: morto ou com mochila
    ///   aberta E desarmado, o peso continua 0 (o poll do updater não
    ///   escreve morto, mas também não há o que restaurar).
    /// - morte/eliminado (State.IsActive falso ou vida &lt;= 0 com
    ///   max &gt; 0, mesma semântica do watchdog do AimButton) e
    ///   mochila/personalização abertas: alvo de peso 1,0 (comportamento
    ///   do template armado). Sem jogador local não há instância local
    ///   para escrever (menus de sessão).
    /// Troca/recarga NÃO são gate de desligar: são as transições
    /// existentes que decidem (pose da arma exige
    /// !IsSwitchingWeapon &amp;&amp; !IsReloading; Reload/WeaponSwitch
    /// exigem IsAiming, que mantemos forçado, com peso 1,0).
    ///
    /// REDE — por que forçamos TODAS as instâncias em TODAS as máquinas:
    /// TOPOLOGIA conferida nos assets, NÃO provada em runtime: prefab/
    /// cenas do template serializam NetworkTopology=1
    /// (DistributedAuthority) e o ShooterAnimator (Armature_Shooter)
    /// não serializa AuthorityMode (padrão Server=0) — mas em
    /// DistributedAuthority o NetworkAnimator é SEMPRE owner-
    /// authoritative (OnIsServerAuthoritative retorna false), ou seja
    /// quem transmite parâmetros/peso é o DONO, não um host. Client-
    /// Server só aparece forçado no teste local do HudTestDriver
    /// (-hudTestClientServer); a topologia real da sessão (UGS/CMB)
    /// não foi observada, então NÃO ramificamos comportamento por
    /// topologia — só logamos a topologia uma vez por sessão para
    /// prova futura (LogTopologyOnce). Forçar todas as instâncias a
    /// partir de estado já sincronizado NÃO prova convergência entre
    /// topologias (ver abaixo): o que ele garante é só que cada cópia
    /// recebe o forçamento localmente. O ShooterAnimator roda em
    /// TODAS as instâncias e sobrescreve o
    /// IsAiming do Animator com o ADS real (inclusive por cima do
    /// valor recebido em rede), então sem o forçamento local em cada
    /// cópia remota o outro jogador voltaria a apontar para baixo na
    /// nossa tela, qualquer que seja a autoridade do NetworkAnimator.
    /// Sem tocar AuthorityMode/template/prefab, cada máquina replica
    /// o forçamento em cada instância:
    /// - hasWeapon: PlayerWeaponState.hasWeapon do WeaponController
    ///   (NetworkVariable owner-write, leitura Everyone; campo privado,
    ///   lido por reflection com cache — mesmo padrão de outras frentes
    ///   do HUD). SEM fallback AimController.m_HasWeapon: ele segue
    ///   CurrentWeapon e o punho (SetUnequipped) não o zera, logo não
    ///   é equivalente. Se a reflection quebrar, a quebra é VISÍVEL:
    ///   LogError uma vez + gate fechado (peso 0, sem forçar), em vez
    ///   de assumir armado e mascarar o punho remoto;
    /// - ADS real: AimController.IsAiming (no não-dono, atualizado pelo
    ///   callback da NetworkVariable de rigging);
    /// - arma: WeaponController.GetWeaponIndex() (weaponIndex em rede)
    ///   escrito em WeaponTypeID nas instâncias remotas como garantia
    ///   local idempotente (só quando difere), sem depender de a cópia
    ///   remota ter recebido/escrito o parâmetro na troca. ATENÇÃO:
    ///   isso assume weaponIndex == weaponTypeID, verdade no loadout
    ///   atual (AR/HandGun/Shotgun/Grenade Launcher = 0/1/2/3,
    ///   conferido nos WeaponData_*.asset e na ordem do
    ///   WeaponLoadout.asset); se o loadout for reordenado, o
    ///   mapeamento quebra. No jogador local NÃO escrevemos
    ///   WeaponTypeID (o template escreve o typeID real);
    /// - vivo: CorePlayerState.IsActive (NetworkVariable) e
    ///   CoreStatsHandler.IsAlive (atualizado em todos os clientes via
    ///   NetworkList de stats).
    /// Gates locais (punho do card, item, mochila, personalização) NÃO
    /// existem em rede e só valem para o jogador local; remotos usam só
    /// os gates acima: sem arma em rede → peso 0 (concorda com o
    /// ApplyPlayerWeaponState do template); morto → peso 1,0 sem
    /// forçar; armado e vivo → força, 0,65 no hip e 1,0 no ADS.
    /// Ordem por frame: ShooterAnimator.Update (IsAiming real em todas
    /// as instâncias; Strafe só do dono) → nosso Update (ordem 10000,
    /// força) → avaliação do Animator. O NetworkAnimator aplica o
    /// recebido e, na cópia que é autoridade (dono em
    /// DistributedAuthority; host em ClientServer/Relay), transmite o
    /// que mudou por comparação EXATA de float/peso. CONVERGÊNCIA
    /// ENTRE TOPOLOGIAS NÃO PROVADA: mesmo alvo não é mesmo valor nem
    /// mesmo frame — o amortecimento parte do peso que cada cópia já
    /// tinha, o valor recebido pode sobrescrever o parâmetro entre
    /// frames, o Strafe derivado é calculado localmente de posição
    /// interpolada/dt de cada máquina (valores diferentes por tela) e
    /// há parâmetros que nem chegam à cópia remota em Relay (Speed/
    /// Grounded congelados e recarga/troca/colisão de cliente nunca
    /// ligando, ver LIMITES). Forçar em todas as máquinas evita o
    /// "aponta para baixo" em cada tela, mas equivalência visual e
    /// custo de rede entre DistributedAuthority e Relay só se provam
    /// em teste duo com contagem de mensagens — não neste cabeçalho.
    /// Strafe remoto é derivado sem tráfego novo de entrada: velocidade
    /// horizontal = deslocamento do transform (sincronizado pelo
    /// NetworkTransform) / dt, convertida para o espaço local do
    /// jogador e normalizada por CoreMovement.moveSpeed (clamp 1).
    /// Escrevemos também no ADS remoto: o ShooterAnimator só escreve
    /// Strafe do dono, então a cópia remota em ADS dependeria só do
    /// valor transmitido pelo dono. O valor derivado é QUANTIZADO em
    /// degraus de 0,05 COM HISTERESE (ver RemoteStrafeQuantum) e
    /// escrito com snap (sem damp): isso só MITIGA o churn de
    /// transmissão onde a cópia remota é a autoridade (host em
    /// Relay/ClientServer) — o degrau anterior de 0,01 sem histerese
    /// podia alternar a cada frame perto de fronteira, porque o
    /// ruído da derivada da posição interpolada é muito maior que a
    /// fronteira de ~0,04 m/s, e cada alternância no host vira
    /// mensagem Reliable; ruído maior que a banda de histerese ainda
    /// alterna. Durante o amortecimento de peso a autoridade
    /// transmite o peso a cada frame (comparação exata) até o snap no
    /// alvo — ~0,59 s de 0,65→1,0 e ~0,69 s de 0→1,0 com a taxa 10/s
    /// (95% do caminho em ~0,30 s); estabilizado, para.
    ///
    /// LIMITES HONESTOS restantes (template, não piorados aqui):
    /// - Punho remoto: CORRIGIDO pelo patch SetUnequipped já aplicado
    ///   no WeaponController/WeaponHudUpdater — hasWeapon vai a false
    ///   em rede, nosso gate remoto fecha sozinho (peso 0 em todas as
    ///   telas, late-join incluso) e a arma é escondida/detachada.
    ///   Ressalva do próprio patch: attach/detach/SetEnabled exigem
    ///   autoridade do objeto; se a topologia real for ClientServer
    ///   com dono não-host, o visual da arma pode não detachar — mas
    ///   a pose (peso 0 via hasWeapon) fecha de qualquer forma.
    /// - Mochila/personalização abertas e item selecionado são gates
    ///   LOCAIS sem estado em rede: na própria tela o peso vai a 1,0
    ///   sem forçar (UI) ou a 0 (item), mas hasWeapon segue true e os
    ///   OUTROS continuam vendo a pose hip levantada a 0,65 — o
    ///   forçamento remoto deles sobrescreve qualquer peso transmitido
    ///   pelo dono. Só o punho (SetUnequipped) baixa a pose para
    ///   todos. Não é assimetria de host: vale igual para qualquer
    ///   jogador, nas duas topologias.
    /// - Relay (ClientServer): Speed/Grounded remotos CONGELAM na
    ///   cópia do outro jogador (o ShooterAnimator só os escreve no
    ///   dono e eles não chegam à cópia remota nessa topologia),
    ///   então a locomoção da Base Layer não reflete a velocidade
    ///   real do remoto — as pernas dependem só do Strafe derivado
    ///   acima (mais o IsAiming forçado). É limite aceito, não
    ///   corrigido aqui; em DistributedAuthority o dono transmite e
    ///   esses parâmetros andam.
    /// - Recarga/troca/colisão: IsReloading/IsSwitchingWeapon são
    ///   setados por eventos registrados só no dono e IsColliding pelo
    ///   ModularWeapon do dono. Se esses parâmetros chegam às cópias
    ///   remotas depende da autoridade do NetworkAnimator: em
    ///   DistributedAuthority o dono transmite e nosso peso remoto vai
    ///   a 1,0; em Relay/ClientServer com dono não-host (cliente)
    ///   eles nunca ligam na cópia do host e o peso remoto fica em
    ///   0,65 durante a recarga/troca/colisão hip do outro (pose
    ///   levantada mantida, animação diluída). Não ramificamos: lemos
    ///   o parâmetro como ele estiver na cópia.
    /// - O rig de mira (AimController) continua 0 fora do ADS: a pose
    ///   hip é só a camada UpperBody a 0,65, sem IK de mira — por
    ///   desenho, para não tocar AimController/câmera.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class HudHipCarryPose : MonoBehaviour
    {
        /// <summary>Peso da camada UpperBody no hip (pose relaxada).</summary>
        public const float HipWeight = 0.65f;

        /// <summary>Peso da camada UpperBody no ADS/recarga/troca.</summary>
        public const float FullWeight = 1f;

        // Velocidade do amortecimento exponencial do peso (1/s):
        // 63% do caminho em 0,10 s, 95% em ~0,30 s; o snap (<0,001 do
        // alvo) fecha em ~0,59 s de 0,65→1,0 e ~0,69 s de 0→1,0.
        private const float WeightDampRate = 10f;

        // Quantização do Strafe remoto derivado COM HISTERESE.
        // Escolha: degrau de 0,05 (não 0,01) + limiar de troca de
        // 0,04 a partir do degrau retido. O degrau antigo de 0,01
        // tinha fronteiras a cada 0,01*moveSpeed de velocidade
        // (~0,04 m/s com moveSpeed 4): o ruído da derivada da posição
        // interpolada passa disso com folga, então perto de uma
        // fronteira o degrau podia alternar a cada frame — e, onde a
        // cópia remota é a autoridade (host em Relay/ClientServer),
        // cada alternância é uma escrita que o NetworkAnimator
        // transmite (comparação exata de float), ou seja churn
        // Reliable justamente onde se prometia eliminá-lo. Com degrau
        // 0,05 a fronteira fica a 0,025 do degrau retido e só trocamos
        // quando o valor BRUTO passa da fronteira por margem de
        // 0,015 (|bruto - retido| >= 0,04): para alternar de volta o
        // bruto precisa atravessar uma banda de histerese de 0,03
        // (sobe em retido+0,04, só desce em retido+0,01), o que
        // MITIGA o churn — não o elimina: ruído maior que a banda
        // ainda alterna degrau e transmite. Deadband de escrita sobre
        // degrau 0,01 (|Δ|>=0,02) foi descartado porque a banda
        // resultante é menor e o degrau retido continua fino.
        // Sem travar Strafe errado nem atrasar direção: o erro do
        // retido é limitado a <0,04 do bruto (4% do blend, invisível
        // nas pernas) e qualquer mudança maior — inclusive reversão
        // de direção e saltos de vários degraus — cruza o limiar no
        // mesmo frame em que o bruto se move. Snap exato a 0/-1/1
        // sai do próprio limiar, sem bypass: do degrau vizinho
        // (±0,05 ou ±0,95) o bruto em 0/±1 está a 0,05 do retido,
        // acima de 0,04, então troca no frame; um bypass para
        // bruto==0 reintroduziria alternância quando a interpolação
        // alterna stall (bruto 0) e catch-up. Escrito com snap (sem
        // damp assintótico) e reafirmado só quando o Animator difere
        // do retido (valor recebido em rede pode ter sobrescrito o
        // parâmetro; onde somos a autoridade o Animator já é o
        // retido e nada é reescrito).
        private const float RemoteStrafeQuantum = 0.05f;
        private const float RemoteStrafeSwitchThreshold = 0.04f;

        // Descoberta de jogadores: varre SpawnedObjectsList quando a
        // contagem muda (spawn/despawn), com throttle e trailing edge
        // (mesmo padrão do KillFeedView — projéteis mudam a contagem
        // até 1x/frame), mais uma rede de segurança periódica.
        private const float DiscoverThrottleSeconds = 0.25f;
        private const float DiscoverSafetySeconds = 2f;

        private static readonly int s_IsAimingHash =
            Animator.StringToHash("IsAiming");
        private static readonly int s_WeaponTypeHash =
            Animator.StringToHash("WeaponTypeID");
        private static readonly int s_StrafeXHash =
            Animator.StringToHash("StrafeX");
        private static readonly int s_StrafeYHash =
            Animator.StringToHash("StrafeY");
        private static readonly int s_IsReloadingHash =
            Animator.StringToHash("IsReloading");
        private static readonly int s_IsSwitchingWeaponHash =
            Animator.StringToHash("IsSwitchingWeapon");
        private static readonly int s_IsCollidingHash =
            Animator.StringToHash("IsColliding");

        private const string UpperBodyLayerName = "UpperBody";

        // ---- MIXAMO UpperBodyHip (frente integração Animator) ----
        // Camada NOVA acima da UpperBody (índice esperado 2, Override,
        // mesma máscara), criada pelo editor script
        // MixamoUpperBodyHipSetup quando os clipes Mixamo estiverem
        // importados. Enquanto a camada NÃO existe no controller
        // (estado de hoje: só Base+UpperBody), todo este caminho fica
        // dormente e a pose interina acima continua mandando — zero
        // mudança de comportamento, zero referência quebrada.
        // Quando a camada existe, ela assume o hip (arma para a
        // frente sem mirar, clipes Rifle Aiming Idle/Firing Rifle) e
        // a pose interina DESLIGA no mesmo build: paramos de forçar
        // IsAiming/Strafe no hip (exceção: troca/colisão hip, cujas
        // transições da UpperBody exigem IsAiming=true — ver
        // ProcessLocalMixamo/ProcessRemoteMixamo) e os pesos
        // UpperBody (mira) x UpperBodyHip
        // passam a um CROSSFADE SINCRONIZADO de fase única
        // (ApplyAdsHipCrossfade): hip = UpperBodyHip 1 / UpperBody 0
        // (recarregando/agachado inclusos: HipReload/HipCrouch),
        // ADS/troca/colisão/morto/UI = UpperBody 1 / UpperBodyHip 0,
        // desarmado = ambas 0. A camada que ENTRA sobe a 1 antes de
        // a que SAI descer (curvas sobrepostas), então nunca há
        // vazamento para a Base Layer — sem o dip de braço que pesos
        // complementares (a+h=1) causariam no meio da transição de
        // camadas Override empilhadas. A camada PunchUpperBody
        // (soco) tem peso próprio, 1 só durante o estado Punch.
        // Rollback: MixamoHipEnabled=false volta à pose interina e
        // zera o peso das camadas novas, sem remover asset nenhum.
        // CAMADA SEM ESTADOS = DORMENTE (guard 2026-12-12): camada
        // presente NÃO basta — no controller atual a UpperBodyHip
        // (e a PunchUpperBody) serializam m_StateMachine
        // {fileID: 0} e não há estado Hip* nenhum (só o
        // HipCarryBlend órfão e os parâmetros): o setup ainda não
        // foi rerodado após a correção de serialização dele. Sem
        // o guard, UseMixamoHip desligava a pose interina e o
        // crossfade levava UpperBody->0 / UpperBodyHip->1 numa
        // camada sem motion = vazamento TOTAL p/ a Base e arma
        // baixa, o defeito original. Por isso o caminho Mixamo só
        // liga com estado de POSE conhecido sondado na camada
        // (HipCarry/Fire/Reload/Crouch/PistolCarry; HipEmpty
        // sozinho, hash 0 ou estado estranho de SM compartilhada
        // não validam) E com os 5 bools Hip* presentes como Bool,
        // sondado no RefreshLayerIndices com recheck de 1 s
        // enquanto não validar; não validado = interina manda
        // (arma p/ a frente a 0,65) e um LogWarning por instância
        // aponta o rerun do MixamoUpperBodyHipSetup. Quando o
        // setup criar a SM, o recheck detecta, semeia o crossfade
        // dos pesos interinos (UpperBody 0,65/hip 0) e cruza sem
        // dip. Sonda falsa-negativa no spawn (Animator ainda não
        // avaliado) cai p/ o lado seguro (interina) e se corrige
        // no recheck seguinte. A sonda prova UM estado; estado
        // de pose com motion vazio alcançado depois (HipReload/
        // HipFire/HipCrouch/HipPistolCarry sem clipe, HipEmpty
        // preso armado, Punch sem clipe) é pego pelo watchdog
        // WatchHipLayerState/UpdatePunchLayerWeight: suprime o
        // bool daquele estado (volta ao carry) ou rebaixa p/ a
        // interina, nunca peso 1 sobre vazio. A camada hip
        // também precisa estar ACIMA da UpperBody: abaixo dela,
        // a UpperBody vazia a peso 1 mascara a hip na volta do
        // ADS e o crossfade vaza — fora de ordem é dormente
        // igual a SM vazia. Camada controlada DUPLICADA (setup
        // rerodado acrescentando outra UpperBodyHip/
        // PunchUpperBody em vez de consertar a SM nula da
        // existente, ou uma segunda UpperBody) também não pode
        // mandar: GetLayerIndex só devolve a primeira, mas a
        // segunda recebe os mesmos parâmetros (bools Hip* ou
        // IsAiming/WeaponTypeID), entra na pose dela e, no peso
        // default 1, mascara o ADS, todo o crossfade e — a
        // UpperBody duplicada, que ninguém zerava — até o soco
        // desarmado, sem nenhum dos guards acima enxergá-la.
        // As duplicadas são zeradas todo frame
        // (ZeroDuplicateControlledLayers) e só a primeira vale:
        // primeira vazia + segunda íntegra = interina a 0,65 e
        // aviso, nunca ADS mascarado.
        private const bool MixamoHipEnabled = true;
        private const string UpperBodyHipLayerName = "UpperBodyHip";
        private static readonly int s_HipFiringHash =
            Animator.StringToHash("HipFiring");
        private static readonly int s_HipUnarmedHash =
            Animator.StringToHash("HipUnarmed");
        // Estados novos da UpperBodyHip (setup 2026-12-12): reload,
        // pistola e agachado. Escritos no dono (local) E derivados
        // nas cópias remotas em ProcessRemoteMixamo, sem depender
        // de sincronização de parâmetros do NetworkAnimator (que
        // não entrega estes bools novos ao remoto): pistola do
        // weaponIndex em rede, agachado da NetworkVariable do
        // CoreInputHandler (m_NetworkedCrouch, leitura Everyone) e
        // reload do parâmetro IsReloading presente nesta cópia —
        // a MESMA fonte que o local lê (ver limite em
        // ProcessRemoteMixamo). HipFiring/HipUnarmed seguem só do
        // dono. Prioridade no controller:
        // unarmed > reload > fire > crouch > pistolCarry > carry.
        // Tiro de pistola usa HipFire (clipe do rifle): não há
        // clipe "pistol shooting" no lote Mixamo.
        private static readonly int s_HipReloadingHash =
            Animator.StringToHash("HipReloading");
        private static readonly int s_HipPistolHash =
            Animator.StringToHash("HipPistol");
        private static readonly int s_HipCrouchedHash =
            Animator.StringToHash("HipCrouched");
        // Estados de POSE da UpperBodyHip (setup): a sonda de
        // validação da camada exige um destes assentado como
        // estado atual — HipEmpty sozinho (camada só com o estado
        // vazio), hash 0 (SM nula) ou estado estranho (SM
        // compartilhada/errada) NÃO validam: validar neles levaria
        // o crossfade a peso hip 1 sobre motion vazio/errado,
        // vazamento total p/ a Base com a pose interina desligada.
        private static readonly int s_HipCarryStateHash =
            Animator.StringToHash("HipCarry");
        private static readonly int s_HipFireStateHash =
            Animator.StringToHash("HipFire");
        private static readonly int s_HipReloadStateHash =
            Animator.StringToHash("HipReload");
        private static readonly int s_HipCrouchStateHash =
            Animator.StringToHash("HipCrouch");
        private static readonly int s_HipPistolCarryStateHash =
            Animator.StringToHash("HipPistolCarry");
        // Índice da pistola no loadout (AR/HandGun/Shotgun/Grenade
        // Launcher = 0/1/2/3; mesma ressalva index==typeID do topo).
        private const int PistolWeaponIndex = 1;
        // Camada do soco desarmado (trigger "Punch" do
        // WeaponController.TryPunch). Peso 1 só enquanto o estado
        // Punch está ativo — leitura de estado, vale p/ local e
        // remoto (o trigger sincronizado entra no estado na cópia
        // remota e o peso sobe lá também).
        private const string PunchLayerName = "PunchUpperBody";
        private static readonly int s_PunchStateHash =
            Animator.StringToHash("Punch");
        private static readonly int s_HipEmptyStateHash =
            Animator.StringToHash("HipEmpty");
        // Confirmação do watchdog de estado vazio: a condição
        // (estado de pose/HipEmpty/Punch atual sem clipe tocando,
        // peso da camada alto) precisa persistir este tempo
        // antes de suprimir/rebaixar — Animator ainda não
        // avaliado, cullado ou transição em andamento não podem
        // derrubar uma camada íntegra num frame só. O vazamento
        // fica limitado a esta janela + transição de saída.
        private const float EmptyStateConfirmSeconds = 0.15f;

        // HipReload AUSENTE (setup parcial/edição manual removeu o
        // estado, ou a transição AnyState dele quebrou): o watchdog
        // de estado vazio nunca o vê — a camada fica no HipCarry com
        // clipe, HipReloading=true atrás dele, e a recarga some sem
        // fallback nenhum (crossfade no lado hip, UpperBody em 0).
        // Detecção por não-entrada: HipReloading já escrito true,
        // HipUnarmed false, recarregando, e a camada assentada fora
        // do HipReload por este tempo (o dobro da transição de
        // entrada de 0,15 s do setup + o frame da escrita do bool;
        // em transição p/ outro estado a acumulação pausa, ver
        // WatchHipReloadEntry) = estado inalcançável; suprime o
        // bool e o fallback existente cruza p/ o Reload da
        // UpperBody com IsAiming forçado, arma p/ a frente.
        // Falso-positivo custa só esse fallback nas recargas
        // seguintes — recarga visível e arma p/ a frente — até
        // troca de controller/índice limpar a supressão, igual às
        // demais do watchdog.
        private const float HipReloadEntryConfirmSeconds = 0.30f;

        // Crossfade ADS<->hip (só caminho Mixamo): fase única
        // p em [0,1] por jogador (0=hip, 1=ADS) avançando linear.
        // ASSIMÉTRICO de propósito: entrar no ADS leva 0,24 s
        // (casa com a transição AnyState de 0,25 s da UpperBody:
        // ela sobe a 1 sob a UpperBodyHip ainda cheia na primeira
        // metade e só então a hip desce revelando a pose de mira
        // já formada); voltar ao hip leva 0,12 s, porque a saída
        // NÃO é o espelho — ao soltar o ADS (ou terminar
        // troca/colisão hip) o ShooterAnimator escreve
        // IsAiming=false e a UpperBody cai p/ "No UpperBody
        // Override" numa transição de 0 s (conferido no
        // controller): a pose de mira some no mesmo frame e o
        // peso 1 dela não segura nada, então quem segura o braço
        // é só a subida da hip. Com 0,24 s simétricos a hip só
        // enchia aos ~0,12 s e o braço mergulhava p/ a locomoção
        // da Base nesse intervalo (arma baixa ao sair da mira);
        // com 0,12 s ela enche aos ~0,06 s, ainda suave e sem o
        // mergulho. Cada metade mexe em UM peso só, então o churn
        // de transmissão do NetworkAnimator é o de um peso por
        // transição, e nos extremos os pesos são exatamente 0/1
        // (estáveis, sem micro-variação). Reverter no meio só
        // inverte a fase do ponto atual, na taxa do novo sentido:
        // sem snap em nenhum dos sentidos. O envelope de entrada
        // (rearmar do zero) sobe sempre na taxa lenta de 0,24 s:
        // levantar o braço da Base não tem pose sumindo p/
        // compensar.
        private const float AdsHipCrossfadeSeconds = 0.24f;
        private const float HipReturnCrossfadeSeconds = 0.12f;

        // COMPENSAÇÃO DE ALINHAMENTO DA ARMA NO HIP (LateUpdate):
        // medido no editor com UpperBodyHip a peso 1 / HipCarry
        // (Rifle Aiming Idle): as mãos sobem ao peito, mas a arma
        // attachada no nó da mão — offset calibrado p/ a
        // orientação de mão do template (ADS) — fica diagonal
        // (weaponDir=(-0,73; 0,13; 0,67) olhando +Z, align 0,67;
        // gate de prova 0,85). A pose Mixamo gira a mão p/ outra
        // orientação e o attach não sabe disso. Correção aditiva
        // e puramente visual, proporcional ao peso da camada hip:
        // depois do Animator, restauramos a localRotation BASE da
        // arma, medimos o cano (Muzzle.right, eixo +X local nos 4
        // prefabs) e premultiplicamos a rotação world que leva o
        // cano ao forward horizontal do personagem, escalada pelo
        // peso hip (Slerp identidade->q). Peso 0 (ADS/morto/
        // desarmado/UI/rollback) = base EXATA, sem resíduo — o
        // ADS, onde o alinhamento já é bom, não muda. Teto de
        // 60° p/ pose extrema/estado errado nunca virar a arma
        // do avesso (o desvio medido é ~48°). Ver
        // ApplyHipWeaponAlignment p/ hierarquia/rede/base.
        private const float HipWeaponAlignMaxDegrees = 60f;
        private const float HipWeaponAlignWeightEpsilon = 0.0001f;

        // PlayerWeaponState.hasWeapon é o hasWeapon em rede que o
        // próprio template usa para o peso da UpperBody
        // (ApplyPlayerWeaponState), mas a NetworkVariable é privada.
        // Reflection com cache, como WeaponHudUpdater/HipReloadSound.
        // Sem fallback AimController.m_HasWeapon (não equivalente: o
        // punho não o zera) — se quebrar, LogError + gate fechado.
        private static readonly FieldInfo s_PlayerWeaponStateField =
            typeof(WeaponController).GetField("m_PlayerWeaponState",
                BindingFlags.NonPublic | BindingFlags.Instance);
        private static bool s_LoggedHasWeaponReflectionError;

        // Agachado remoto: o dono publica o alvo efetivo em
        // CoreInputHandler.m_NetworkedCrouch (NetworkVariable<bool>
        // leitura Everyone, escrita Owner — frente SYNC AGACHAR),
        // mas o campo é privado. Reflection com cache, mesmo
        // padrão do hasWeapon acima; se quebrar, LogError uma vez
        // e HipCrouched remoto fica false (gate fechado), sem
        // inventar postura a partir da cápsula/blend local.
        private static readonly FieldInfo s_NetworkedCrouchField =
            typeof(CoreInputHandler).GetField("m_NetworkedCrouch",
                BindingFlags.NonPublic | BindingFlags.Instance);
        private static bool s_LoggedCrouchReflectionError;

        /// <summary>Uma instância de jogador (local ou remota) nesta máquina.</summary>
        private sealed class PlayerEntry
        {
            public GameObject Root;
            public Animator Animator;
            public int UpperBodyLayer = -1;
            // Mixamo: -1 = camada UpperBodyHip ausente (dormente).
            public int HipLayer = -1;
            // Camada presente mas sem state machine/estados
            // (m_StateMachine {fileID: 0} no asset) também é
            // dormente: só true depois de sondado um estado de
            // POSE conhecido (HipCarry/Fire/Reload/Crouch/
            // PistolCarry) neste controller+índice. É LATCH: uma
            // vez validada, passar por HipEmpty (desarmado) não
            // desvalida — só troca de controller ou de índice da
            // camada reseta e exige sonda nova.
            public bool HipLayerHasStates;
            public bool LoggedHipLayerEmpty;
            // Índices de camadas UpperBody/UpperBodyHip/
            // PunchUpperBody DUPLICADAS (além da primeira de
            // cada nome, que é a que GetLayerIndex devolve e a
            // única que vale): zeradas todo frame p/ a segunda
            // não mascarar ADS/crossfade/soco a peso default 1
            // (ver bloco MIXAMO).
            // Reconstruída no RefreshLayerIndices quando o
            // controller/índices mudam.
            public readonly List<int> DuplicateControlledLayers =
                new List<int>();
            public bool LoggedDuplicateControlledLayer;
            // Desde quando a camada presente segue sem validar
            // (aviso único após a janela em que a interina já
            // deveria ter levado a máquina ao HipCarry).
            public float HipLayerUnvalidatedSince = -1f;
            // IsAiming Bool presente no controller atual (lido no
            // RefreshLayerIndices): controller trocado sem ele não
            // pode receber SetBool todo frame (warning + pose que
            // nunca entra) — ForcePose/forçamento de troca-colisão
            // checam antes de escrever.
            public bool HasIsAimingParam;
            public bool HasHipFiringParam;
            public bool HasHipUnarmedParam;
            public bool HasHipReloadingParam;
            public bool HasHipPistolParam;
            public bool HasHipCrouchedParam;
            // Parâmetros do template lidos/escritos por nós, com
            // presença E tipo conferidos no RefreshLayerIndices:
            // controller trocado sem eles (ou com tipo errado)
            // não pode gerar warning de GetBool/SetFloat todo
            // frame nem fingir estado — leitura vira false e
            // escrita é pulada, igual aos Hip*.
            public bool HasIsReloadingParam;
            public bool HasIsSwitchingWeaponParam;
            public bool HasIsCollidingParam;
            public bool HasWeaponTypeParam;
            public bool HasStrafeXParam;
            public bool HasStrafeYParam;
            // Watchdog de estado vazio (ver
            // EmptyStateConfirmSeconds): bool suprimido porque o
            // estado dele provou não ter clipe — escrever false
            // mantém a camada no carry em vez de peso 1 sobre
            // motion vazio. Reset só em troca de controller/
            // índice de camada. HipBadState* é o candidato em
            // confirmação (hash + desde quando).
            public bool SuppressHipFire;
            public bool SuppressHipReload;
            public bool SuppressHipCrouch;
            public bool SuppressHipPistol;
            public bool SuppressPunch;
            // Estado Punch que já esteve proibido (armado/morto/
            // UI/item/desconhecido, componente desligado ou
            // camada ausente) não ressuscita quando o gate
            // reabre ainda dentro do mesmo estado: soco velho
            // não volta ao desarmar/respawnar/fechar a UI no
            // meio dele. Limpa só quando o estado sai do Punch.
            public bool PunchBlocked = true;
            public int HipBadStateHash;
            // Tempo ACUMULADO no relógio do Animator (ver
            // AnimatorDeltaTime): pausa (timeScale 0) não confirma
            // estado vazio de um Animator que nem avaliou.
            public float HipBadStateSeconds;
            public float PunchBadSeconds;
            // normalizedTime do estado suspeito na última
            // acumulação: watchdog só confirma com o Animator
            // AVANÇANDO — cullado por completo/congelado o clip
            // info vem vazio sem motion faltando, e confirmar
            // suprimia/rebaixava camada íntegra fora de tela.
            public float HipBadNormTime = -1f;
            public float PunchBadNormTime = -1f;
            // Não-entrada no HipReload (ver
            // HipReloadEntryConfirmSeconds): tempo acumulado
            // recarregando fora do estado + normalizedTime da
            // última acumulação (mesma guarda de Animator
            // avançando dos watchdogs acima).
            public float HipReloadMissingSeconds;
            public float HipReloadMissingNormTime = -1f;
            // Trigger "Punch" presente como Trigger: camada do
            // soco sem SM (hash 0) nunca consome o trigger e ele
            // ficaria latched p/ um controller futuro.
            public bool HasPunchParam;
            // Mixamo: -1 = camada PunchUpperBody ausente (dormente).
            public int PunchLayer = -1;
            // Crossfade ADS<->hip: fase 0=hip..1=ADS e envelope de
            // entrada (0=ambas as camadas zeradas, ex. desarmado;
            // 1=crossfade pleno). Defaults = pesos default do
            // controller (UpperBody 1, UpperBodyHip 0): spawn armado
            // cruza para o hip sem snap, spawn desarmado cai no gate
            // que zera o envelope.
            public float AdsPhase = 1f;
            public float CrossfadeEnvelope = 1f;
            // Fase/envelope já semeados dos pesos REAIS do Animator
            // nesta entrada no estado armado (spawn, late-join com
            // peso recebido em rede, rearmar após punho/item,
            // religar o componente, rollback). Sem semear, uma
            // entrada criada com UpperBodyHip já em 1 (peso do dono
            // recebido antes da descoberta) sofreria snap p/ o lado
            // ADS default da fase no primeiro frame.
            public bool CrossfadeSeeded;
            // Recheck tardio das camadas Mixamo: controller trocado/
            // atribuído depois de o Animator ser resolvido não pode
            // deixar HipLayer/PunchLayer presos em -1 (ou apontando
            // p/ fora do controller novo). A identidade do controller
            // é guardada porque uma troca pode manter os MESMOS
            // índices de camada e ainda assim mudar os parâmetros
            // Hip* existentes — índice igual não é controller igual.
            public float NextLayerRecheckAt;
            public RuntimeAnimatorController LastController;
            public AimController Aim;
            public WeaponController Weapon;
            public NetworkVariable<PlayerWeaponState> WeaponState;
            // Dono do WeaponState em cache: componente substituído
            // na mesma raiz não pode deixar a NetworkVariable do
            // componente velho mandando no gate remoto.
            public WeaponController WeaponStateOwner;
            public CorePlayerState State;
            public CoreStatsHandler Stats;
            public CoreMovement Movement;
            // Agachado em rede: leitura no remoto e no local
            // spawnado (alvo efetivo); toggle só fora de sessão
            // (ver LocalCrouched).
            public CoreInputHandler InputHandler;
            public NetworkVariable<bool> NetworkedCrouch;
            // Idem WeaponStateOwner, p/ o agachado em rede.
            public CoreInputHandler CrouchOwner;
            public float NextCrouchResolveAt;
            public bool IsLocal;
            public bool Forcing;
            public float NextResolveAt;
            // Strafe remoto derivado: posição do frame anterior e
            // degrau retido por eixo (índice inteiro, -20..20, para o
            // valor escrito ser sempre o mesmo float) da histerese.
            public Vector3 PrevPosition;
            public bool HasPrevPosition;
            public int HeldStrafeStepX;
            public int HeldStrafeStepY;
            public bool HasHeldStrafe;
            // Strafe LOCAL suavizado por nós (ver WriteLocalStrafe):
            // valor/velocidade do SmoothDamp próprio e último frame
            // escrito — lacuna (ADS/UI/morte/desligar) ressemeia do
            // parâmetro atual do Animator, sem salto na volta.
            public Vector2 LocalStrafe;
            public Vector2 LocalStrafeVelocity;
            public int LastLocalStrafeFrame = -2;
            // Compensação de alinhamento da arma no hip (ver
            // HipWeaponAlignMaxDegrees): arma/transform/pai
            // rastreados, localRotation BASE capturada (a do
            // attach, sem compensação) e a última localRotation
            // que NÓS escrevemos — comparar a atual com ela
            // distingue escrita externa (detach resetando p/ a
            // rotação original, attach novo) da nossa própria
            // compensação carregada por um SetParent.
            public ModularWeapon AlignedWeapon;
            public Transform AlignedWeaponTransform;
            public Transform AlignedWeaponParent;
            public Quaternion AlignedWeaponBaseRotation;
            public Quaternion AlignedWeaponLastRotation;
        }

        private readonly List<PlayerEntry> m_Entries =
            new List<PlayerEntry>();
        private readonly List<Animator> m_AnimatorScratch =
            new List<Animator>();
        // Scratch do watchdog: GetCurrentAnimatorClipInfo sem
        // alocar array por jogador/frame.
        private readonly List<AnimatorClipInfo> m_ClipScratch =
            new List<AnimatorClipInfo>();
        // Raízes vistas na descoberta atual (spawnados + local):
        // a poda compara contra esta lista, não contra o State
        // em cache (ver DiscoverPlayers).
        private readonly List<GameObject> m_SeenRoots =
            new List<GameObject>();
        private int m_LastSpawnedCount = -1;
        // Último objeto local visto na descoberta: troca p/ outro
        // objeto local (respawn/rejoin sem mudar a contagem de
        // spawnados) dispara descoberta imediata em vez de
        // esperar a safety de 2 s processando o jogador velho
        // como local e o novo como remoto/ausente.
        private GameObject m_LastLocalObject;
        private float m_LastDiscoverTime = -10f;
        private float m_NextSafetyDiscoverAt;
        private bool m_DiscoverPending;
        private bool m_LoggedTopology;

        // Mochila não tem fachada estática de IsOpen (a personalização
        // tem: HudCustomizeScreen); cacheamos o controlador e só
        // procuramos de novo, com throttle, enquanto ele não existir.
        private BackpackController m_Backpack;
        private float m_NextBackpackSearchAt;

        /// <summary>true enquanto a pose hip do jogador LOCAL está forçada (testes/logs).</summary>
        public static bool HipPoseActive { get; private set; }

        /// <summary>Peso atual da UpperBody do jogador LOCAL (testes/logs).</summary>
        public static float CurrentUpperBodyWeight { get; private set; } =
            FullWeight;

        /// <summary>Instâncias (local + remotas) com a pose forçada nesta máquina (testes/logs).</summary>
        public static int ForcedPlayerCount { get; private set; }

        /// <summary>true se algum jogador tem a camada Mixamo UpperBodyHip UTILIZÁVEL (com estados; testes/logs).</summary>
        public static bool MixamoHipLayerActive { get; private set; }

        /// <summary>Peso atual da UpperBodyHip do jogador LOCAL (0 sem a camada).</summary>
        public static float CurrentHipLayerWeight { get; private set; }

        /// <summary>Peso atual da PunchUpperBody do jogador LOCAL (0 sem a camada).</summary>
        public static float CurrentPunchLayerWeight { get; private set; }

        // Update com execution order alto: roda DEPOIS do
        // ShooterAnimator.Update (ordem 0, escreve IsAiming real e zera
        // StrafeX/Y do dono fora da mira) e ANTES da avaliação do
        // Animator, que acontece depois dos Updates. LateUpdate NÃO
        // serviria: o Animator já avaliou o frame com o IsAiming=false
        // do template.
        private void Update()
        {
            MaybeDiscoverPlayers();

            int forced = 0;
            bool localForcing = false;
            for (int i = m_Entries.Count - 1; i >= 0; i--)
            {
                PlayerEntry entry = m_Entries[i];
                if (entry.Root == null)
                {
                    // A arma é NetworkObject separado e pode
                    // sobreviver à raiz: sem devolver a base, a
                    // compensação hip ficava congelada nela.
                    RestoreHipWeaponAlignment(entry);
                    m_Entries.RemoveAt(i);
                    continue;
                }
                ProcessEntry(entry);
                if (entry.Forcing) forced++;
                if (entry.IsLocal) localForcing = entry.Forcing;
            }
            ForcedPlayerCount = forced;
            HipPoseActive = localForcing;
            bool anyHipLayer = false;
            foreach (PlayerEntry e in m_Entries)
                if (UseMixamoHip(e))
                { anyHipLayer = true; break; }
            MixamoHipLayerActive = anyHipLayer;
            if (!anyHipLayer) CurrentHipLayerWeight = 0f;
            if (!HasLocalEntry())
            {
                // Sem jogador local, nenhum peso local p/ reportar:
                // não deixar valor velho de um spawn anterior.
                CurrentUpperBodyWeight = FullWeight;
                CurrentHipLayerWeight = 0f;
                CurrentPunchLayerWeight = 0f;
            }
        }

        // Compensação de alinhamento da arma (ver
        // HipWeaponAlignMaxDegrees): LateUpdate porque o Animator
        // já avaliou o frame (mão na pose final do hip/ADS) — no
        // Update a mão ainda estaria na pose do frame anterior e
        // o cano medido sairia atrasado. Execution order 10000
        // também vale aqui: rodamos depois dos LateUpdates
        // comuns. Só escreve na arma; nenhum parâmetro/peso é
        // tocado, então crossfade/envelope/watchdog/rollback
        // seguem exatamente como estavam.
        private void LateUpdate()
        {
            for (int i = 0; i < m_Entries.Count; i++)
                ApplyHipWeaponAlignment(m_Entries[i]);
        }

        // QUAL TRANSFORM: o da própria ModularWeapon (filho
        // "Weapon" do container Weapon_* nos 4 prefabs, mesmo
        // GameObject do AttachableBehaviour). É ele que o
        // Attach() reparenta no nó da mão
        // (InternalAttach: SetParent(node, false), SEM resetar
        // localPosition/localRotation — o offset do attach é a
        // localRotation que já estava lá, identidade no prefab)
        // e que o Detach() devolve ao container restaurando a
        // localRotation original do Awake. Ou seja: é o
        // transform mais externo da arma que não é o nó da mão,
        // e rotacioná-lo não quebra attach nem rede — o
        // AttachableBehaviour sincroniza só QUAL nó, o
        // NetworkObject/NetworkTransform vivem no container
        // (pai original, nunca reparentado) e nenhum dos dois
        // lê/escreve a localRotation deste filho. Cada cliente
        // compensa a própria cópia visual a partir do peso hip
        // local dela; sem tráfego novo, remoto incluso.
        //
        // BASE: capturada na primeira vista da arma, quando o
        // peso hip está ~0 e alguém de fora escreveu a
        // localRotation (detach/attach), e quando o pai muda com
        // escrita externa. Troca de arma restaura a base da
        // antiga antes de rastrear a nova. Se a base capturada
        // já vier compensada (primeira vista com peso hip alto
        // depois de um attach que carregou a nossa rotação, ou
        // pai trocado sem reset), o sistema continua estável:
        // toda medição parte da base restaurada, então a
        // compensação nunca acumula frame a frame e a peso 1 o
        // cano cai no forward do mesmo jeito; o único resíduo
        // possível é a peso 0 restaurar essa base capturada em
        // vez da original do prefab — janela fechada pelo
        // cuidado com pai abaixo (pai mudou mas a
        // localRotation é exatamente a que nós escrevemos =
        // SetParent carregou a compensação, então MANTEMOS a
        // base antiga em vez de capturar a compensada; o offset
        // de attach é o mesmo valor local em qualquer nó).
        private void ApplyHipWeaponAlignment(PlayerEntry entry)
        {
            if (entry.Root == null || entry.Weapon == null)
            {
                RestoreHipWeaponAlignment(entry);
                return;
            }
            ModularWeapon weapon =
                entry.Weapon.CurrentWeapon as ModularWeapon;
            Transform weaponTransform =
                weapon != null ? weapon.transform : null;
            Transform parent = weaponTransform != null
                ? weaponTransform.parent : null;
            if (weapon == null || weapon.Muzzle == null
                || parent == null)
            {
                // Sem arma/muzzle/pai não há o que compensar;
                // soltar o rastreio restaurando a base p/ nenhuma
                // compensação ficar congelada numa arma que saiu
                // do nosso controle (troca/despawn/detach p/ raiz).
                RestoreHipWeaponAlignment(entry);
                return;
            }

            // Peso efetivo: só camada hip UTILIZÁVEL e jogador
            // armado (local: LocalArmed; remoto: hasWeapon em
            // rede — punho/Punch nunca compensa). ADS/morto/UI/
            // desarmado/rollback já levam o peso da camada a 0
            // pelo crossfade/ZeroHipLayerIfPresent; o gate de
            // armado cobre o envelope ainda caindo após desarmar,
            // com a arma já detachada/escondida.
            float weight = 0f;
            if (UseMixamoHip(entry)
                && (entry.IsLocal
                    ? LocalArmed(entry)
                    : HasWeaponInNetwork(entry)))
                weight = Mathf.Clamp01(entry.Animator.GetLayerWeight(
                    entry.HipLayer));

            if (entry.AlignedWeapon != weapon)
            {
                // Primeira vista ou troca de arma: devolve a base
                // da antiga (o detach da troca já resetou, mas
                // restaurar é idempotente) e captura a da nova
                // como ela está — attach recém-feito, sem
                // compensação nossa nela.
                RestoreHipWeaponAlignment(entry);
                entry.AlignedWeapon = weapon;
                entry.AlignedWeaponTransform = weaponTransform;
                entry.AlignedWeaponParent = parent;
                entry.AlignedWeaponBaseRotation =
                    weaponTransform.localRotation;
                entry.AlignedWeaponLastRotation =
                    weaponTransform.localRotation;
            }
            else if (entry.AlignedWeaponParent != parent)
            {
                // Pai mudou (attach/detach/troca de nó). Se a
                // localRotation atual NÃO é a que escrevemos,
                // alguém de fora a definiu no pai novo (detach
                // restaura a original; attach pós-detach idem):
                // ela é a base nova. Se É a que escrevemos, o
                // SetParent(node, false) carregou a nossa
                // compensação p/ o nó novo: manter a base antiga
                // (mesmo offset local) em vez de capturar a
                // compensada e deixá-la como resíduo no ADS.
                if (Quaternion.Angle(weaponTransform.localRotation,
                        entry.AlignedWeaponLastRotation) > 0.01f)
                    entry.AlignedWeaponBaseRotation =
                        weaponTransform.localRotation;
                entry.AlignedWeaponParent = parent;
            }
            else if (weight <= HipWeaponAlignWeightEpsilon
                && Quaternion.Angle(weaponTransform.localRotation,
                    entry.AlignedWeaponLastRotation) > 0.01f)
            {
                // Peso ~0 e escrita externa sem troca de pai:
                // recapturar a base do que o template deixou,
                // em vez de sobrescrevê-la com a base velha.
                entry.AlignedWeaponBaseRotation =
                    weaponTransform.localRotation;
            }

            // Sempre partir da base: é isto que torna a
            // compensação função só do peso/pose atuais, sem
            // acumular, e peso 0 = base exata (ADS intacto).
            weaponTransform.localRotation =
                entry.AlignedWeaponBaseRotation;
            entry.AlignedWeaponLastRotation =
                entry.AlignedWeaponBaseRotation;
            if (weight <= HipWeaponAlignWeightEpsilon) return;

            Vector3 desired = entry.Root.transform.forward;
            desired.y = 0f;
            if (desired.sqrMagnitude < 0.000001f) return;
            desired.Normalize();
            // Cano = +X local do Muzzle (confirmado nos 4
            // prefabs; mesmo eixo que o HudTestDriver mede).
            Vector3 barrel = weapon.Muzzle.right;
            if (barrel.sqrMagnitude < 0.000001f) return;
            barrel.Normalize();

            Quaternion align =
                Quaternion.FromToRotation(barrel, desired);
            float angle = Quaternion.Angle(Quaternion.identity,
                align);
            if (angle > HipWeaponAlignMaxDegrees)
                align = Quaternion.Slerp(Quaternion.identity,
                    align, HipWeaponAlignMaxDegrees / angle);
            Quaternion scaled = Quaternion.Slerp(
                Quaternion.identity, align, weight);
            // Premultiplicar em world sobre a base restaurada:
            // o setter de rotation converte p/ local no pai
            // (nó da mão) sozinho, sem conta manual de espaço.
            weaponTransform.rotation =
                scaled * weaponTransform.rotation;
            entry.AlignedWeaponLastRotation =
                weaponTransform.localRotation;
        }

        // Devolve a base e solta o rastreio. Chamado na troca de
        // arma, sem arma/muzzle/pai, e em toda saída do nosso
        // controle (RestoreEntryWeights: OnDisable, poda de
        // despawn, troca de Animator) — sem isto a compensação
        // ficaria congelada na arma com o componente desligado
        // ou o jogador fora da lista, inclusive no ADS.
        private static void RestoreHipWeaponAlignment(
            PlayerEntry entry)
        {
            if (entry.AlignedWeaponTransform != null)
                entry.AlignedWeaponTransform.localRotation =
                    entry.AlignedWeaponBaseRotation;
            entry.AlignedWeapon = null;
            entry.AlignedWeaponTransform = null;
            entry.AlignedWeaponParent = null;
        }

        private void OnDisable()
        {
            // Não deixar peso/pose presos se o componente for desligado
            // com jogadores ainda em cena — mas NÃO restaurar 1,0 em
            // quem o gate mantém rebaixado: punho/item local e sem
            // arma em rede (punho remoto via SetUnequipped) voltam a 0
            // exato (não ao meio do amortecimento, que ficaria preso
            // sem o nosso Update; o poll do WeaponHudUpdater e o
            // ApplyPlayerWeaponState concordam com 0). Armado volta a
            // 1,0 — INCLUSIVE morto: o gate de morte já cruza p/ o
            // lado mira (UpperBody 1 / UpperBodyHip 0) enquanto
            // ligado, e zerar a hip sem restaurar a UpperBody
            // deixaria morto armado que morreu no hip com as DUAS
            // camadas em 0 (vazamento total p/ a Base, preso sem o
            // nosso Update). 1,0 é o estado do template armado sem
            // o forçamento; visibilidade do cadáver não é peso.
            float localWeight = FullWeight;
            foreach (PlayerEntry entry in m_Entries)
            {
                RestoreEntryWeights(entry);
                if (entry.IsLocal && entry.Animator != null
                    && IsValidLayer(entry, entry.UpperBodyLayer))
                    localWeight = entry.Animator.GetLayerWeight(
                        entry.UpperBodyLayer);
            }
            CurrentUpperBodyWeight = localWeight;
            CurrentHipLayerWeight = 0f;
            CurrentPunchLayerWeight = 0f;
            MixamoHipLayerActive = false;
            HipPoseActive = false;
            ForcedPlayerCount = 0;
        }

        // Restore de UMA entrada ao sair do nosso controle
        // (componente desligado ou jogador despawnado podado da
        // descoberta): pesos/bools de volta ao template, sem nada
        // preso num objeto que pode seguir em cena/ser reutilizado.
        private void RestoreEntryWeights(PlayerEntry entry)
        {
            // IsLocal pode estar velho se o restore vem do
            // OnDisable no mesmo frame da troca de objeto local,
            // antes da descoberta: restaurar pelo gate errado
            // (card local num agora-remoto armado, ou hasWeapon
            // num agora-local) prendia o peso sem o nosso Update
            // p/ corrigir. Só recomputa com objeto local
            // conhecido; null transitório mantém o cache.
            GameObject localObject = HudLocalPlayer.Object;
            if (localObject != null)
                entry.IsLocal = entry.Root == localObject
                    || (entry.State != null && entry.State.IsSpawned
                        && entry.State.IsOwner);
            entry.Forcing = false;
            // Soco interrompido pela saída não ressuscita ao
            // voltar ainda dentro do estado Punch.
            entry.PunchBlocked = true;
            // Pesos restaurados abaixo = lado ADS do crossfade;
            // ao voltar, semear a fase dos pesos reais (que podem
            // ter mudado sem o nosso Update).
            entry.AdsPhase = 1f;
            entry.CrossfadeEnvelope = 1f;
            entry.CrossfadeSeeded = false;
            // Acumulador da não-entrada no HipReload não atravessa
            // a saída: recarga velha quase confirmada + recarga
            // nova na volta suprimiria um HipReload íntegro. Idem
            // os watchdogs de estado vazio e a base do Strafe
            // derivado: evidência/posição de antes da saída não
            // confirma supressão nem deriva salto na volta.
            entry.HipReloadMissingSeconds = 0f;
            entry.HipReloadMissingNormTime = -1f;
            entry.HipBadStateHash = 0;
            entry.HipBadStateSeconds = 0f;
            entry.HipBadNormTime = -1f;
            entry.PunchBadSeconds = 0f;
            entry.PunchBadNormTime = -1f;
            entry.HasPrevPosition = false;
            entry.HasHeldStrafe = false;
            entry.LastLocalStrafeFrame = -2;
            entry.LocalStrafeVelocity = Vector2.zero;
            // Arma de volta à base do attach: sair do nosso
            // controle (desligar/poda/troca de Animator) com a
            // compensação hip aplicada a congelaria na arma,
            // inclusive mirando. Antes do return de Animator
            // nulo: a arma pode viver sem Animator resolvido.
            RestoreHipWeaponAlignment(entry);
            if (entry.Animator == null) return;
            // Controller trocado desde o último ProcessEntry (o
            // desligar/despawn pode vir no mesmo frame da troca,
            // antes do recheck): os índices em cache apontam p/
            // camadas QUAISQUER do grafo novo e zerar/restaurar
            // por eles prendia peso errado sem o nosso Update.
            // Refresh primeiro relê índices/parâmetros do grafo
            // atual; só então os writes abaixo são seguros.
            if (entry.Animator.runtimeAnimatorController
                    != entry.LastController)
                RefreshLayerIndices(entry);
            // Hip/Punch/bools são limpos mesmo se a UpperBody
            // sumiu do controller: pular a entrada inteira
            // deixaria peso hip preso sem o nosso Update. Escrita
            // só na mudança: restore em quem já está no alvo não
            // vira transmissão do NetworkAnimator. Duplicadas
            // idem: sair do nosso controle com uma segunda
            // UpperBody/hip a peso 1 mascararia o template
            // p/ sempre.
            ZeroDuplicateControlledLayers(entry);
            if (IsValidLayer(entry, entry.HipLayer)
                && entry.Animator.GetLayerWeight(entry.HipLayer)
                    != 0f)
                entry.Animator.SetLayerWeight(entry.HipLayer, 0f);
            if (IsValidLayer(entry, entry.PunchLayer)
                && entry.Animator.GetLayerWeight(entry.PunchLayer)
                    != 0f)
                entry.Animator.SetLayerWeight(entry.PunchLayer, 0f);
            ClearHipBools(entry);
            if (!IsValidLayer(entry, entry.UpperBodyLayer))
                return;
            float target = IsUnequippedForRestore(entry)
                ? 0f : FullWeight;
            if (entry.Animator.GetLayerWeight(
                    entry.UpperBodyLayer) != target)
                entry.Animator.SetLayerWeight(
                    entry.UpperBodyLayer, target);
        }

        // Rollback/desligar limpo: nenhum bool Hip* preso em true
        // atrás de peso 0 (se a camada voltar, o estado é reescrito
        // do zero pelo dono/derivação remota, não herdado velho).
        private static void ClearHipBools(PlayerEntry entry)
        {
            if (entry.Animator == null) return;
            if (entry.HasHipFiringParam)
                SetBoolIfDifferent(entry, s_HipFiringHash, false);
            if (entry.HasHipUnarmedParam)
                SetBoolIfDifferent(entry, s_HipUnarmedHash, false);
            if (entry.HasHipReloadingParam)
                SetBoolIfDifferent(entry, s_HipReloadingHash, false);
            if (entry.HasHipPistolParam)
                SetBoolIfDifferent(entry, s_HipPistolHash, false);
            if (entry.HasHipCrouchedParam)
                SetBoolIfDifferent(entry, s_HipCrouchedHash, false);
        }

        // Índice de camada ainda válido no controller ATUAL (troca
        // de controller pode encolher a lista; escrever fora dela
        // só gera erro e peso preso).
        private static bool IsValidLayer(PlayerEntry entry, int layer)
        {
            return entry.Animator != null && layer >= 0
                && layer < entry.Animator.layerCount;
        }

        // Zera camadas controladas duplicadas (ver
        // DuplicateControlledLayers): só a primeira de cada nome
        // vale, as demais não podem mascarar ADS/crossfade/
        // punch a peso default/recebido — inclusive uma segunda
        // UpperBody, que recebe IsAiming/WeaponTypeID, entra na
        // pose de mira a peso 1 e mascararia hip, crossfade e
        // soco desarmado sem nenhum escritor dela existir.
        // Escrita só na mudança (peso já 0 não reescreve nem
        // transmite) e aviso único por controller — duplicada é
        // erro do setup, não estado de jogo. Vale no caminho
        // Mixamo, na interina (SM nula/rollback: a segunda hip
        // íntegra também mascararia a UpperBody a 0,65/1,0) e
        // no restore.
        private static void ZeroDuplicateControlledLayers(
            PlayerEntry entry)
        {
            if (entry.DuplicateControlledLayers.Count == 0) return;
            if (!entry.LoggedDuplicateControlledLayer)
            {
                entry.LoggedDuplicateControlledLayer = true;
                Debug.LogWarning("[HudMobile][HipPose] camada " +
                    "controlada duplicada no controller " +
                    "(UpperBody/UpperBodyHip/PunchUpperBody " +
                    "além da primeira); duplicadas zeradas, só " +
                    "a primeira vale — rerodar " +
                    "MixamoUpperBodyHipSetup consertando a " +
                    "camada existente, sem acrescentar outra.");
            }
            foreach (int layer in entry.DuplicateControlledLayers)
            {
                if (IsValidLayer(entry, layer)
                    && entry.Animator.GetLayerWeight(layer) != 0f)
                    entry.Animator.SetLayerWeight(layer, 0f);
            }
        }

        private bool IsUnequippedForRestore(PlayerEntry entry)
        {
            if (entry.IsLocal)
            {
                // Idem remoto abaixo: resolve o WeaponController
                // AGORA se o cache ainda não o tem (componente
                // tardio) — restaurar 0 num armado só porque o
                // resolve preguiçoso não rodou prendia o peso sem
                // o nosso Update p/ corrigir.
                if (entry.Weapon == null && entry.Root != null)
                    entry.Weapon = entry.Root
                        .GetComponentInChildren<WeaponController>(true);
                return !LocalArmed(entry);
            }
            // Remoto: tenta resolver o hasWeapon AGORA antes de
            // decidir — entrada descoberta mas ainda não processada
            // (WeaponState null por preguiça do resolve, não por
            // quebra) restaurava 0 num jogador armado e o peso
            // ficava preso sem o nosso Update (o template só
            // reaplica na MUDANÇA de hasWeapon). Se mesmo assim não
            // resolver (reflection quebrada/Weapon ausente), o gate
            // já estava fechado com peso 0 e o LogError já saiu —
            // não restaurar 1,0 às cegas.
            if (entry.Weapon != null)
                HasWeaponInNetwork(entry);
            return entry.WeaponState == null
                || !entry.WeaponState.Value.hasWeapon;
        }

        // ---------------------------------------------------------- decisão

        private void ProcessEntry(PlayerEntry entry)
        {
            // State/Stats/Movement também disparam o re-resolve:
            // componente destruído/substituído (fake-null) sem
            // gatilho deixava o cache morto mandando — Stats
            // null era lido como "vivo" no remoto e Movement
            // null caía nas velocidades default do Strafe
            // derivado p/ sempre. O prefab de jogador tem os
            // três; faltando de verdade, o throttle de 0,25 s
            // limita a busca na hierarquia, igual Aim/Weapon.
            if (entry.Animator == null || entry.Aim == null
                || entry.Weapon == null || entry.State == null
                || entry.Stats == null || entry.Movement == null)
            {
                if (Time.unscaledTime >= entry.NextResolveAt)
                {
                    entry.NextResolveAt = Time.unscaledTime + 0.25f;
                    ResolveEntry(entry);
                }
                if (entry.Animator == null)
                {
                    SetForcing(entry, false);
                    entry.HasPrevPosition = false;
                    if (entry.IsLocal)
                    {
                        // Sem Animator local, nenhum peso local p/
                        // reportar: não deixar valor velho.
                        CurrentUpperBodyWeight = FullWeight;
                        CurrentHipLayerWeight = 0f;
                        CurrentPunchLayerWeight = 0f;
                    }
                    return;
                }
            }

            // Camadas Mixamo podem aparecer (controller atribuído/
            // trocado após o Animator resolvido) ou sumir (rollback
            // de asset): recheck com throttle enquanto faltar alguma
            // ou o índice não for mais válido, sem varrer a
            // hierarquia de novo. Troca de controller com os mesmos
            // índices também dispara o recheck na hora (comparação
            // de referência, sem throttle): os parâmetros Hip*
            // podem ter sumido/aparecido sem nenhum índice mudar.
            if (entry.Animator.runtimeAnimatorController
                    != entry.LastController
                || ((entry.HipLayer < 0 || entry.PunchLayer < 0
                    || !IsValidLayer(entry, entry.HipLayer)
                    || !IsValidLayer(entry, entry.PunchLayer)
                    // UpperBody ausente/inválida também re-sonda:
                    // sem isto, ela aparecer/mudar de índice num
                    // grafo trocado por dentro (override) nunca era
                    // relida e a lista de duplicadas podia zerar a
                    // UpperBody que virou a primeira.
                    || !IsValidLayer(entry, entry.UpperBodyLayer)
                    // Camada hip presente mas ainda não validada
                    // (sem SM, só HipEmpty ou estado estranho):
                    // re-sondar até aparecer estado de pose.
                    || !entry.HipLayerHasStates
                    // Bool Hip* faltando/com tipo errado também
                    // re-sonda: sem ele o caminho Mixamo não liga
                    // (UseMixamoHip) e a interina segue mandando.
                    || !HasAllHipParams(entry)
                    || !HasAllCoreParams(entry)
                    || !entry.HasPunchParam)
                && Time.unscaledTime >= entry.NextLayerRecheckAt))
            {
                entry.NextLayerRecheckAt = Time.unscaledTime + 1f;
                RefreshLayerIndices(entry);
            }

            // Duplicadas zeradas antes de qualquer decisão de
            // peso deste frame: a segunda UpperBodyHip/UpperBody
            // recebe os mesmos parâmetros e o peso dela (default
            // 1, ou recebido em rede) mascararia ADS/crossfade/
            // punch por cima das camadas que valem. Só na
            // mudança, sem churn.
            ZeroDuplicateControlledLayers(entry);
            // Watchdog antes do despacho: estado hip vazio
            // confirmado suprime o bool/rebaixa p/ a interina
            // já neste frame, sem um frame extra de peso sobre
            // motion vazio.
            WatchHipLayerState(entry);
            // Peso do soco independe do caminho hip/interino: só
            // depende do estado Punch da camada (se ela existir).
            UpdatePunchLayerWeight(entry);
            if (entry.IsLocal) ProcessLocal(entry);
            else ProcessRemote(entry);
        }

        // PunchUpperBody: peso 1 enquanto o estado Punch está ativo
        // (atual OU próximo, p/ o peso já estar cheio durante a
        // transição de entrada de 0,08 s — amortecer a 10/s
        // comeria metade do golpe visível de ~0,45 s), 0 fora dele.
        // Snap direto, só quando muda (sem churn de transmissão).
        // Local e remoto iguais: quem entra no estado é o trigger
        // "Punch" (local: TryPunch; remoto: trigger sincronizado
        // pelo NetworkAnimator). Sem a camada, nada acontece e a
        // pose interina segue intacta. Rollback
        // MixamoHipEnabled=false zera também esta camada.
        private void UpdatePunchLayerWeight(PlayerEntry entry)
        {
            if (!IsValidLayer(entry, entry.PunchLayer))
            {
                // Sem camada não há soco legítimo em andamento:
                // se ela aparecer já dentro do estado Punch, esse
                // estado não ganha peso (ver PunchBlocked).
                entry.PunchBlocked = true;
                if (entry.IsLocal) CurrentPunchLayerWeight = 0f;
                return;
            }
            Animator animator = entry.Animator;
            AnimatorStateInfo punchInfo = animator
                .GetCurrentAnimatorStateInfo(entry.PunchLayer);
            int currentHash = punchInfo.shortNameHash;
            // Camada sem SM (asset atual, m_StateMachine
            // {fileID: 0}): hash 0, peso já fica 0, mas o trigger
            // "Punch" (local ou sincronizado do remoto) nunca é
            // consumido e ficaria latched — se um controller com
            // SM entrar nesta sessão, o primeiro frame socaria
            // sozinho. Limpar só com hash 0: SM íntegra tem
            // estado atual não-zero e o trigger legítimo, que
            // ainda vai ser avaliado neste frame, não é tocado.
            // CullCompletely fora: hash 0 pode ser só a consulta
            // cullada, e limpar comeria um trigger legítimo de
            // soco remoto fora de tela.
            if (currentHash == 0 && entry.HasPunchParam
                && animator.cullingMode
                    != AnimatorCullingMode.CullCompletely
                && !animator.IsInTransition(entry.PunchLayer))
                animator.ResetTrigger(s_PunchStateHash);
            // Supressão do watchdog não é latch cego: Animator
            // cullado fora de tela congela o estado Punch sem
            // clip info e podia suprimir p/ sempre um soco
            // íntegro. Se o estado Punch volta a mostrar clipe
            // tocando (peso da camada não afeta o clip info),
            // a camada provou ter motion e a supressão cai já
            // neste frame, antes do cálculo do peso abaixo.
            if (entry.SuppressPunch
                && currentHash == s_PunchStateHash
                && !animator.IsInTransition(entry.PunchLayer)
                && LayerHasPlayingClip(animator, entry.PunchLayer))
            {
                entry.SuppressPunch = false;
                entry.PunchBadSeconds = 0f;
            }
            // Watchdog do soco: estado Punch atual, fora de
            // transição e sem clipe tocando = motion vazio
            // (setup parcial/clipe apagado). Peso 1 sobre vazio
            // mascararia o tronco p/ a Base durante o golpe;
            // confirmado, suprime a camada (peso 0 sempre) até
            // troca de controller/índice. SM nula nunca entra
            // aqui: hash 0 != Punch e o peso já fica 0.
            if (MixamoHipEnabled && !entry.SuppressPunch
                && animator.isActiveAndEnabled
                && currentHash == s_PunchStateHash
                && !animator.IsInTransition(entry.PunchLayer)
                && !LayerHasPlayingClip(animator, entry.PunchLayer))
            {
                // Só acumula com o estado avançando (ver
                // PunchBadNormTime): cullado/congelado não prova
                // motion vazio.
                if (punchInfo.normalizedTime
                        != entry.PunchBadNormTime)
                {
                    entry.PunchBadNormTime =
                        punchInfo.normalizedTime;
                    entry.PunchBadSeconds +=
                        AnimatorDeltaTime(entry);
                }
                if (entry.PunchBadSeconds
                    >= EmptyStateConfirmSeconds)
                {
                    entry.SuppressPunch = true;
                    entry.PunchBadSeconds = 0f;
                    Debug.LogWarning("[HudMobile][HipPose] estado " +
                        "Punch sem clipe tocando; camada do soco " +
                        "suprimida (peso 0) — rerodar " +
                        "MixamoUpperBodyHipSetup.");
                }
            }
            else
            {
                entry.PunchBadSeconds = 0f;
                entry.PunchBadNormTime = -1f;
            }
            // Soco só desarmado e vivo (mesmo gate do TryPunch):
            // estado Punch velho/trigger atrasado NÃO pode
            // sobrepor a pose da arma ao rearmar (a camada do soco
            // fica ACIMA da hip/mira), nem animar cadáver/UI.
            // Local com item do inventário rápido selecionado
            // (slot 0..2) também não soca: o FireHeld é cortado
            // nesses slots e um estado Punch velho sobreporia o
            // uso do item; slot 3 (arma, sentinela do punho ainda
            // atrasada) e 4 (punho) seguem permitidos desarmado.
            // Remoto DESCONHECIDO não soca: sem Weapon resolvido
            // ou com a reflection do hasWeapon quebrada,
            // HasWeaponInNetwork devolve false igual ao punho de
            // verdade — tratar desconhecido como desarmado
            // deixaria o soco sobrepor a arma remota justamente
            // na quebra que o gate existe p/ fechar.
            // Gate de jogo separado da supressão/rollback: só o
            // gate (armado/morto/UI/item/desconhecido) bloqueia o
            // soco até ele sair do estado (PunchBlocked abaixo).
            // Supressão que se prova falsa (clipe volta a tocar,
            // acima) ou rollback não são input velho: se o gate
            // ficou aberto o golpe inteiro, o peso sobe quando a
            // supressão cai, sem esperar o próximo soco; se o gate
            // fechou no meio, o bloqueio já foi posto e a queda
            // da supressão não ressuscita nada.
            bool punchGateAllowed = true;
            if (entry.IsLocal)
                // Slot exato 3 (arma, sentinela atrasada) ou 4
                // (punho): >= 3 aceitaria slot lixo > 4 escrito
                // fora do domínio 0..4 da ponte, onde o FireHeld
                // já é cortado mas um estado Punch velho ganharia
                // peso por cima do que estiver na mão.
                punchGateAllowed = !WeaponCardState.IsArmed
                    && (HudInputBridge.SelectedSlot == 3
                        || HudInputBridge.SelectedSlot == 4)
                    && IsLocalAlive(entry) && !IsUiOpen();
            else
                // Vivo DESCONHECIDO também não soca (espelho do
                // hasWeapon acima): sem State nem Stats não há
                // como distinguir vivo de cadáver, e remoto
                // spawnado sempre tem State (a descoberta exige),
                // então exigir uma das fontes não perde soco
                // legítimo.
                punchGateAllowed = entry.Weapon != null
                    && !HasWeaponInNetwork(entry)
                    && entry.WeaponState != null
                    && (entry.State != null || entry.Stats != null)
                    && (entry.State == null || entry.State.IsActive)
                    && (entry.Stats == null || entry.Stats.IsAlive);
            bool inPunchState = currentHash == s_PunchStateHash
                || (animator.IsInTransition(entry.PunchLayer)
                    && animator.GetNextAnimatorStateInfo(
                        entry.PunchLayer).shortNameHash
                        == s_PunchStateHash);
            // Gate fechado dentro do estado bloqueia ESTE soco
            // até ele sair: rearmar/morrer/abrir UI no meio do
            // golpe e voltar desarmado/vivo ainda dentro do
            // estado não ressuscita o resto da animação sem
            // input novo. Só sair do estado limpa o bloqueio.
            if (!inPunchState) entry.PunchBlocked = false;
            else if (!punchGateAllowed) entry.PunchBlocked = true;
            // Curto-circuito (não if const): rollback compila sem
            // warning de código inalcançável e zera a camada.
            bool punching = MixamoHipEnabled
                && !entry.SuppressPunch && punchGateAllowed
                && inPunchState && !entry.PunchBlocked;
            float target = punching ? FullWeight : 0f;
            if (entry.Animator.GetLayerWeight(entry.PunchLayer)
                    != target)
                entry.Animator.SetLayerWeight(entry.PunchLayer, target);
            if (entry.IsLocal) CurrentPunchLayerWeight = target;
        }

        // Armado LOCAL de verdade: intenção do card (armado no slot
        // da arma) E arma real na mão. O card nasce armado no slot
        // 3 (defaults do WeaponCardState/HudInputBridge), então só
        // ele forçava a pose no pré-loadout — braços levantados
        // vazios, pernas em strafe e IsAiming transmitido pelo
        // dono, enquanto hasWeapon=false mantinha o remoto em
        // peso 0 — e p/ sempre se o loadout falhasse/vazio ou o
        // WeaponController sumisse. CurrentWeapon/IsUnequipped são
        // a mesma verdade que o UpdatePlayerWeaponState publica
        // como hasWeapon (morte à parte: CanShowWeapon derruba o
        // hasWeapon do cadáver, mas o gate de morte local já
        // decide o peso dele; aqui morto com arma continua
        // "armado" p/ cair naquele gate, não neste). Usado na
        // interina, no Mixamo, no watchdog e no restore: definições
        // divergentes fariam o watchdog julgar HipEmpty de um
        // pré-loadout como camada quebrada e rebaixar a Mixamo.
        private static bool LocalArmed(PlayerEntry entry)
        {
            return WeaponCardState.IsArmed
                && HudInputBridge.SelectedSlot == 3
                && entry.Weapon != null
                && entry.Weapon.CurrentWeapon != null
                && !entry.Weapon.IsUnequipped;
        }

        private void ProcessLocal(PlayerEntry entry)
        {
            if (UseMixamoHip(entry)) { ProcessLocalMixamo(entry); return; }
            ZeroHipLayerIfPresent(entry);
            // Punho/item/sem arma real: alvo 0, concordando com o
            // poll do WeaponHudUpdater (sem dente de serra — ver
            // cabeçalho). Precedência sobre morte/UI.
            if (!LocalArmed(entry))
            {
                SetForcing(entry, false);
                DampLayerWeight(entry, 0f);
                return;
            }

            if (!IsLocalAlive(entry) || IsUiOpen())
            {
                // Gate fechado: para de forçar e devolve o peso a 1,0
                // (o ShooterAnimator volta a mandar em IsAiming/Strafe).
                SetForcing(entry, false);
                DampLayerWeight(entry, FullWeight);
                return;
            }

            bool ads = HudAimState.Aiming
                || HudAimIntegrator.TemplateAiming;
            ForcePose(entry, ads);

            // Só com a pose realmente forçada: sem UpperBody/
            // IsAiming o ForcePose não liga o "Walk when Aiming"
            // e escrever Strafe só gera transmissão do dono sem
            // perna nenhuma lendo o blend.
            if (!ads && entry.Forcing) WriteLocalStrafe(entry);
            // No ADS local quem escreve Strafe é o ShooterAnimator.
        }

        // Pernas em strafe a partir do MoveInput MESCLADO do
        // CoreMovement (joystick + teclado/gamepad + corrida
        // automática já injetada pelo CoreInputHandler) — a mesma
        // fonte que o ShooterAnimator usa no ADS, então teclado
        // também move as pernas no hip forçado. Sem conflito:
        // rodamos depois dele (ordem 10000) e só fora do ADS real,
        // onde ele zera o Strafe do dono. Fallback sem
        // CoreMovement resolvido: joystick da ponte, com a corrida
        // automática (SprintHeld sem joystick = frente) virando
        // StrafeY=1 para as pernas não ficarem paradas no centro
        // do blend correndo. Usado na pose interina e no
        // forçamento de troca/colisão do caminho Mixamo (a Base
        // entra no "Walk when Aiming" pelo IsAiming forçado).
        private static void WriteLocalStrafe(PlayerEntry entry)
        {
            Vector2 move;
            if (entry.Movement != null)
            {
                move = entry.Movement.MoveInput;
            }
            else
            {
                move = HudInputBridge.Move;
                if (HudInputBridge.SprintHeld
                    && move.sqrMagnitude < 0.01f)
                    move = Vector2.up;
            }
            // Suavização PRÓPRIA + escrita exata, NUNCA o damp do
            // SetFloat: fora do ADS o ShooterAnimator (dono, ordem
            // 0) já deu um passo de damp de StrafeX/Y p/ 0 neste
            // frame, e um segundo damp nosso p/ o move não
            // "sobrescreve" o dele — os dois passos opostos por
            // frame convergem p/ ~METADE do MoveInput (equilíbrio
            // dos dois amortecedores iguais), ou seja pernas no
            // blend "Walk when Aiming" em meia magnitude andando
            // em velocidade cheia (foot sliding no hip interino e
            // na troca/colisão do caminho Mixamo; no ADS só há um
            // escritor e o Strafe chegava cheio, e o remoto usa
            // snap quantizado, também cheio — só o local ficava
            // pela metade). Suavizando aqui (mesmo smoothTime de
            // 0,1 s do template, no relógio do Animator — idem
            // crossfade/damp, p/ UnscaledTime com timeScale 0 não
            // congelar fora do alvo) e escrevendo o valor exato,
            // o passo p/ 0 do ShooterAnimator é anulado no mesmo
            // frame e o parâmetro assenta EXATO no move (snap a
            // 0,001): estável, sem churn de transmissão do dono.
            // Lacuna de escrita (ADS, onde quem suaviza é o
            // ShooterAnimator, UI/morte/punho, desligar) ressemeia
            // do parâmetro atual: voltar ao hip continua do valor
            // que as pernas já mostravam, sem salto.
            int frame = Time.frameCount;
            if (entry.LastLocalStrafeFrame != frame - 1)
            {
                entry.LocalStrafe = new Vector2(
                    entry.HasStrafeXParam
                        ? entry.Animator.GetFloat(s_StrafeXHash)
                        : move.x,
                    entry.HasStrafeYParam
                        ? entry.Animator.GetFloat(s_StrafeYHash)
                        : move.y);
                entry.LocalStrafeVelocity = Vector2.zero;
            }
            entry.LastLocalStrafeFrame = frame;
            float dt = AnimatorDeltaTime(entry);
            if (dt > 0f)
            {
                entry.LocalStrafe = Vector2.SmoothDamp(
                    entry.LocalStrafe, move,
                    ref entry.LocalStrafeVelocity, 0.1f,
                    Mathf.Infinity, dt);
                if ((entry.LocalStrafe - move).sqrMagnitude
                        <= 0.000001f)
                {
                    entry.LocalStrafe = move;
                    entry.LocalStrafeVelocity = Vector2.zero;
                }
            }
            if (entry.HasStrafeXParam
                && entry.Animator.GetFloat(s_StrafeXHash)
                    != entry.LocalStrafe.x)
                entry.Animator.SetFloat(s_StrafeXHash,
                    entry.LocalStrafe.x);
            if (entry.HasStrafeYParam
                && entry.Animator.GetFloat(s_StrafeYHash)
                    != entry.LocalStrafe.y)
                entry.Animator.SetFloat(s_StrafeYHash,
                    entry.LocalStrafe.y);
        }

        private void ProcessRemote(PlayerEntry entry)
        {
            // Rollback/sem camada Mixamo: zerar a hip ANTES do gate
            // de resolução — peso hip recebido em rede não pode ficar
            // preso só porque Aim/Weapon ainda não resolveram.
            if (!UseMixamoHip(entry)) ZeroHipLayerIfPresent(entry);
            // Só gates de rede (ver cabeçalho): hasWeapon, vivo, ADS
            // real do AimController. Sem Weapon resolvido não
            // forçamos às cegas — o ResolveEntry tenta de novo.
            // Sem AimController resolvido o ADS é desconhecido =
            // tratado como hip (arma p/ a frente), em vez de
            // congelar peso/bools recebidos em rede sem dono local
            // da decisão; pistol/crouch/reload derivam igual.
            if (entry.Weapon == null)
            {
                // Desconhecido = gate fechado, igual à reflection
                // quebrada: só parar de forçar deixava o último
                // peso/bools congelados (hip cheia de um armado
                // cujo WeaponController foi destruído/removido
                // seguia mascarando a Base p/ sempre, sem dono da
                // decisão). Espelha o hasWeapon=false dos dois
                // caminhos: interina amortiza a UpperBody a 0,
                // Mixamo cruza p/ desarmado (UpperBody 0 exato,
                // hip amortecendo, envelope ressincronizado p/
                // rearmar sem snap quando o Weapon voltar).
                SetForcing(entry, false);
                entry.HasPrevPosition = false;
                if (UseMixamoHip(entry))
                {
                    // Bools idem hasWeapon=false: HipUnarmed
                    // true leva a camada ao HipEmpty enquanto o
                    // peso amortiza, sem carry/fire velho atrás
                    // do peso parcial.
                    if (entry.HasHipUnarmedParam)
                        SetBoolIfDifferent(entry,
                            s_HipUnarmedHash, true);
                    if (entry.HasHipFiringParam)
                        SetBoolIfDifferent(entry,
                            s_HipFiringHash, false);
                    if (entry.HasHipReloadingParam)
                        SetBoolIfDifferent(entry,
                            s_HipReloadingHash, false);
                    if (entry.HasHipPistolParam)
                        SetBoolIfDifferent(entry,
                            s_HipPistolHash, false);
                    if (entry.HasHipCrouchedParam)
                        SetBoolIfDifferent(entry,
                            s_HipCrouchedHash, false);
                    ApplyAdsHipCrossfade(entry, false, false, false);
                }
                else
                    DampLayerWeight(entry, 0f);
                return;
            }

            if (UseMixamoHip(entry)) { ProcessRemoteMixamo(entry); return; }

            if (!HasWeaponInNetwork(entry))
            {
                // Sem arma em rede: peso 0, mesmo estado que o
                // ApplyPlayerWeaponState do template aplica na mudança.
                // É o caminho do punho remoto (SetUnequipped já
                // aplicado: hasWeapon false fecha este gate).
                SetForcing(entry, false);
                DampLayerWeight(entry, 0f);
                TrackPosition(entry);
                return;
            }

            bool alive = (entry.State == null || entry.State.IsActive)
                && (entry.Stats == null || entry.Stats.IsAlive);
            if (!alive)
            {
                SetForcing(entry, false);
                DampLayerWeight(entry, FullWeight);
                TrackPosition(entry);
                return;
            }

            // WeaponTypeID a partir do weaponIndex em rede (garantia
            // local idempotente; ver ressalva index==typeID no topo).
            int weaponIndex = entry.Weapon.GetWeaponIndex();
            if (entry.HasWeaponTypeParam
                && entry.Animator.GetInteger(s_WeaponTypeHash)
                    != weaponIndex)
                entry.Animator.SetInteger(s_WeaponTypeHash, weaponIndex);

            // ADS real, nunca o parâmetro IsAiming do Animator.
            ForcePose(entry,
                entry.Aim != null && entry.Aim.IsAiming);
            // Idem local: sem pose forçada (UpperBody/IsAiming
            // ausentes) a derivada só viraria churn onde esta
            // cópia é a autoridade; mantém a base fresca.
            if (entry.Forcing) WriteDerivedStrafe(entry);
            else TrackPosition(entry);
        }

        private static bool HasAllHipParams(PlayerEntry entry)
        {
            return entry.HasHipFiringParam
                && entry.HasHipUnarmedParam
                && entry.HasHipReloadingParam
                && entry.HasHipPistolParam
                && entry.HasHipCrouchedParam;
        }

        private static bool HasAllCoreParams(PlayerEntry entry)
        {
            return entry.HasIsAimingParam
                && entry.HasIsReloadingParam
                && entry.HasIsSwitchingWeaponParam
                && entry.HasIsCollidingParam
                && entry.HasWeaponTypeParam
                && entry.HasStrafeXParam
                && entry.HasStrafeYParam;
        }

        // Leitura de bool do template só se o parâmetro existe
        // como Bool no controller atual: ausente/tipo errado
        // vira false sem warning por frame (ver campos Has*).
        private static bool GetBoolParam(PlayerEntry entry, int hash,
            bool present)
        {
            return present && entry.Animator.GetBool(hash);
        }

        private static bool UseMixamoHip(PlayerEntry entry)
        {
            // HipLayerHasStates: camada sem SM/estados de pose
            // (asset atual) NÃO desliga a pose interina nem recebe
            // o crossfade — ver guard no bloco MIXAMO acima. Bool
            // Hip* faltando/com tipo errado idem: sem escrever
            // reload/pistol/crouch/unarmed a máquina hip travaria
            // no estado errado com peso 1; a interina cobre todos
            // (reload/troca a peso cheio, arma p/ a frente).
            // HipLayer acima da UpperBody é pré-condição do
            // crossfade (ver bloco MIXAMO); UpperBody ausente
            // (-1) passa e o crossfade segura só a hip.
            return MixamoHipEnabled
                && entry.HipLayerHasStates
                && HasAllHipParams(entry)
                && IsValidLayer(entry, entry.HipLayer)
                && entry.HipLayer > entry.UpperBodyLayer;
        }

        // Sonda de validação da camada: só estado de POSE
        // conhecido JÁ ASSENTADO (fora de transição) COM clipe
        // tocando valida. SM nula/vazia devolve
        // AnimatorStateInfo default (shortNameHash 0); camada
        // só com HipEmpty devolve HipEmpty; SM compartilhada
        // devolve estado de outra camada; e estado de pose
        // presente mas SEM motion (setup parcial, clipe
        // apagado depois) devolve o nome certo com pose
        // nenhuma — nenhum dos quatro prova arma p/ a frente,
        // e validar neles é o vazamento que o guard existe p/
        // evitar. Em transição o GetCurrentAnimatorClipInfo
        // lista clipes dos DOIS lados sem dizer de qual estado
        // cada um é: sondar HipFire(com clipe)->HipCarry(sem
        // motion) validaria a camada pelo clipe que está
        // SAINDO e desligaria a interina sobre o carry vazio.
        // Assentado, o clipe listado é do estado atual, sem
        // ambiguidade. Falso-negativo (Animator ainda não
        // avaliado/cullado no spawn, ou sondado no meio da
        // transição HipEmpty->HipCarry) cai p/ o lado seguro —
        // a interina manda e o recheck de 1 s sonda de novo. A
        // pose interina limpa os bools Hip* todo frame enquanto
        // não valida, então uma camada íntegra sai do HipEmpty,
        // assenta no HipCarry (transição de 0,25 s) e valida no
        // recheck seguinte, armado ou não.
        private bool LayerHasKnownPoseState(Animator animator,
            int layer)
        {
            if (animator == null || layer < 0
                || layer >= animator.layerCount
                || animator.IsInTransition(layer))
                return false;
            if (!IsKnownHipPoseState(animator
                    .GetCurrentAnimatorStateInfo(layer)
                    .shortNameHash))
                return false;
            return LayerHasPlayingClip(animator, layer);
        }

        // Algum clipe tocando na camada agora (peso > 0):
        // estado sem motion não lista clipe nenhum; durante
        // transição lista os dois lados com peso.
        private bool LayerHasPlayingClip(Animator animator,
            int layer)
        {
            animator.GetCurrentAnimatorClipInfo(layer, m_ClipScratch);
            foreach (AnimatorClipInfo clipInfo in m_ClipScratch)
                if (clipInfo.clip != null && clipInfo.weight > 0f)
                    return true;
            return false;
        }

        // Relógio em que o Animator desta entrada avança: o
        // watchdog de estado vazio confirma em tempo de
        // ANIMAÇÃO, não de parede — com timeScale 0 (pausa) o
        // Animator Normal não avalia nem transiciona, e
        // confirmar por unscaledTime rebaixaria/suprimiria
        // camada íntegra só por ficar pausado em HipEmpty/
        // Punch. Animator em UnscaledTime avança na pausa e
        // confirma pelo relógio dele. Animator desligado/
        // inativo ou com speed 0 também não avalia: dt 0
        // congela crossfade/damp/strafe junto com a SM — sem
        // isso o crossfade completava sobre estado congelado
        // (ex. HipEmpty com peso hip 1 vazando p/ a Base) e
        // só a SM ficava p/ trás. speed escala o dt p/ o
        // crossfade acompanhar a duração real das transições
        // (negativo não rebobina SM: clamp em 0).
        private static float AnimatorDeltaTime(PlayerEntry entry)
        {
            Animator animator = entry.Animator;
            if (animator == null || !animator.isActiveAndEnabled)
                return 0f;
            float dt = animator.updateMode
                    == AnimatorUpdateMode.UnscaledTime
                ? Time.unscaledDeltaTime
                : Time.deltaTime;
            return dt * Mathf.Max(0f, animator.speed);
        }

        // Watchdog pós-validação: a sonda prova UM estado com
        // clipe; outro estado de pose pode existir sem motion
        // (setup parcial, clipe apagado) e a prioridade do
        // controller levaria a camada a peso 1 sobre vazio —
        // vazamento total p/ a Base, o defeito que o guard da
        // SM vazia existe p/ evitar. Armado, em QUALQUER peso
        // hip, estado atual HipEmpty (preso: HipUnarmed já é
        // false) ou sem clipe tocando, fora de transição p/
        // estado de pose, confirmado por
        // EmptyStateConfirmSeconds: HipFire/HipReload/
        // HipCrouch/HipPistolCarry vazios suprimem só o bool
        // deles (camada volta ao carry, arma p/ a frente —
        // HipReload suprimido cruza p/ o Reload da UpperBody,
        // ver ProcessLocalMixamo; se mesmo suprimido não sair
        // do estado, a próxima confirmação rebaixa); HipCarry/
        // HipEmpty/desconhecido/hash 0 rebaixam a camada p/ a
        // interina e exigem sonda nova. Julgar também com peso
        // baixo (ADS/UI/morto, crossfade ainda subindo) é de
        // propósito: o gate antigo de peso > 0,5 só descobria
        // o estado vazio DEPOIS de o crossfade de volta do ADS
        // (0,12 s) já ter posto peso sobre o vazio, somando a
        // janela de confirmação ao vazamento; julgando no ADS
        // a supressão/rebaixamento já está pronto quando o
        // peso volta. Desarmado continua sem julgar (HipEmpty
        // é o estado certo dele). Falso-positivo com peso
        // baixo cai p/ o lado seguro — interina a 0,65/1,0,
        // arma p/ a frente — e a guarda de normalizedTime
        // avançando abaixo segue barrando Animator cullado/
        // congelado. Rearmar assenta 1 frame em HipEmpty antes
        // de a transição p/ o carry começar (o bool é escrito
        // depois do watchdog neste frame): candidato só, a
        // transição p/ pose reseta antes da confirmação.
        private void WatchHipLayerState(PlayerEntry entry)
        {
            if (!UseMixamoHip(entry))
            {
                entry.HipBadStateHash = 0;
                entry.HipBadStateSeconds = 0f;
                ResetHipReloadMissing(entry);
                return;
            }
            bool armed = entry.IsLocal
                ? LocalArmed(entry)
                : entry.Weapon != null
                    && HasWeaponInNetwork(entry);
            Animator animator = entry.Animator;
            // Animator inativo não renderiza vazamento e o clip
            // info pode vir vazio sem motion faltando: não julga.
            if (!armed || !animator.isActiveAndEnabled)
            {
                entry.HipBadStateHash = 0;
                entry.HipBadStateSeconds = 0f;
                ResetHipReloadMissing(entry);
                return;
            }
            AnimatorStateInfo hipInfo = animator
                .GetCurrentAnimatorStateInfo(entry.HipLayer);
            int current = hipInfo.shortNameHash;
            // Antes do julgamento de estado vazio e do retorno
            // dele: HipReload ausente mora justamente no estado
            // BOM (HipCarry com clipe), que retornaria daqui sem
            // nunca acumular a não-entrada.
            WatchHipReloadEntry(entry, hipInfo);
            bool transitioningToPose =
                animator.IsInTransition(entry.HipLayer)
                && IsKnownHipPoseState(animator
                    .GetNextAnimatorStateInfo(entry.HipLayer)
                    .shortNameHash);
            bool bad = !transitioningToPose
                && (current == s_HipEmptyStateHash
                    || !LayerHasPlayingClip(animator,
                        entry.HipLayer));
            if (!bad)
            {
                entry.HipBadStateHash = 0;
                entry.HipBadStateSeconds = 0f;
                return;
            }
            if (entry.HipBadStateHash != current)
            {
                entry.HipBadStateHash = current;
                entry.HipBadStateSeconds = 0f;
                entry.HipBadNormTime = hipInfo.normalizedTime;
                return;
            }
            // Só acumula com o estado avançando (ver
            // HipBadNormTime): Animator cullado por completo/
            // congelado devolve clip info vazio sem motion
            // faltando e não pode rebaixar camada íntegra.
            if (hipInfo.normalizedTime == entry.HipBadNormTime)
                return;
            entry.HipBadNormTime = hipInfo.normalizedTime;
            entry.HipBadStateSeconds += AnimatorDeltaTime(entry);
            if (entry.HipBadStateSeconds
                < EmptyStateConfirmSeconds)
                return;
            entry.HipBadStateHash = 0;
            entry.HipBadStateSeconds = 0f;
            if (current == s_HipFireStateHash
                && !entry.SuppressHipFire)
            {
                entry.SuppressHipFire = true;
                LogSuppressedHipState("HipFire");
                return;
            }
            if (current == s_HipReloadStateHash
                && !entry.SuppressHipReload)
            {
                entry.SuppressHipReload = true;
                LogSuppressedHipState("HipReload");
                return;
            }
            if (current == s_HipCrouchStateHash
                && !entry.SuppressHipCrouch)
            {
                entry.SuppressHipCrouch = true;
                LogSuppressedHipState("HipCrouch");
                return;
            }
            if (current == s_HipPistolCarryStateHash
                && !entry.SuppressHipPistol)
            {
                entry.SuppressHipPistol = true;
                LogSuppressedHipState("HipPistolCarry");
                return;
            }
            entry.HipLayerHasStates = false;
            entry.LoggedHipLayerEmpty = false;
            entry.HipLayerUnvalidatedSince = Time.unscaledTime;
            entry.CrossfadeSeeded = false;
            // Rebaixamento é emergência: neste mesmo frame o
            // caminho interino zera a hip exato, mas só
            // AMORTECE a UpperBody a partir do peso do
            // crossfade — no lado hip ela está em 0 e a arma
            // ficaria baixa por mais ~0,1-0,3 s de damp depois
            // da janela de confirmação. Levantar já ao peso
            // interino do hip (sem baixar quem já está acima,
            // ex. meio do crossfade p/ o ADS com as duas
            // cheias); o Process deste frame força IsAiming e
            // amortiza daí p/ o alvo certo (0,65/1,0).
            if (IsValidLayer(entry, entry.UpperBodyLayer)
                && animator.GetLayerWeight(entry.UpperBodyLayer)
                    < HipWeight)
                SetLayerWeightExact(entry, entry.UpperBodyLayer,
                    HipWeight);
            Debug.LogWarning("[HudMobile][HipPose] camada " +
                "UpperBodyHip em estado sem pose armado " +
                "(HipCarry/HipEmpty/desconhecido sem clipe); " +
                "pose interina retomada — rerodar " +
                "MixamoUpperBodyHipSetup.");
        }

        private static void ResetHipReloadMissing(PlayerEntry entry)
        {
            entry.HipReloadMissingSeconds = 0f;
            entry.HipReloadMissingNormTime = -1f;
        }

        // HipReload ausente/inalcançável (ver
        // HipReloadEntryConfirmSeconds): recarregando, com o
        // HipReloading já escrito true por nós (local/remoto,
        // frame anterior) e HipUnarmed false — ou seja, a
        // condição AnyState do setup está posta — mas a camada
        // nem entrou no HipReload nem está em transição p/ ele.
        // Confirmado, SuppressHipReload liga o fallback que já
        // existe p/ o estado vazio (bool false, crossfade p/ o
        // Reload da UpperBody, IsAiming forçado) já neste frame,
        // porque o watchdog roda antes do Process. CullCompletely
        // fora: fora de tela a SM pode estar congelada no carry
        // sem o estado faltar, e suprimir por isso trocaria o
        // HipReload íntegro pelo fallback p/ o resto da sessão.
        private void WatchHipReloadEntry(PlayerEntry entry,
            AnimatorStateInfo hipInfo)
        {
            Animator animator = entry.Animator;
            bool reloading = GetBoolParam(entry,
                s_IsReloadingHash, entry.HasIsReloadingParam);
            bool entering = hipInfo.shortNameHash
                    == s_HipReloadStateHash
                || (animator.IsInTransition(entry.HipLayer)
                    && animator.GetNextAnimatorStateInfo(
                        entry.HipLayer).shortNameHash
                        == s_HipReloadStateHash);
            if (entry.SuppressHipReload || !reloading || entering
                || animator.cullingMode
                    == AnimatorCullingMode.CullCompletely
                || !entry.HasHipReloadingParam
                || !animator.GetBool(s_HipReloadingHash)
                || (entry.HasHipUnarmedParam
                    && animator.GetBool(s_HipUnarmedHash)))
            {
                ResetHipReloadMissing(entry);
                return;
            }
            // Em transição p/ outro estado a não-entrada não
            // prova nada: as AnyState do setup têm
            // interruptionSource=None, então recarga que começa
            // no meio de HipEmpty->HipCarry (0,25 s) só entra no
            // HipReload depois que ela assenta — acumular aí
            // suprimia HipReload íntegro em fps baixo. Pausa
            // (sem resetar a evidência já acumulada assentado);
            // assentado sem entrar, volta a acumular.
            if (animator.IsInTransition(entry.HipLayer))
                return;
            // Só acumula com o estado avançando (mesma guarda
            // dos watchdogs de estado vazio): Animator congelado
            // não prova estado ausente.
            if (hipInfo.normalizedTime
                    == entry.HipReloadMissingNormTime)
                return;
            entry.HipReloadMissingNormTime =
                hipInfo.normalizedTime;
            entry.HipReloadMissingSeconds +=
                AnimatorDeltaTime(entry);
            if (entry.HipReloadMissingSeconds
                < HipReloadEntryConfirmSeconds)
                return;
            ResetHipReloadMissing(entry);
            entry.SuppressHipReload = true;
            Debug.LogWarning("[HudMobile][HipPose] HipReload " +
                "não entrou recarregando (estado ausente ou " +
                "transição quebrada); fallback p/ o Reload da " +
                "UpperBody — rerodar MixamoUpperBodyHipSetup.");
        }

        private static void LogSuppressedHipState(string state)
        {
            Debug.LogWarning("[HudMobile][HipPose] estado " +
                state + " sem clipe tocando; bool dele suprimido " +
                "(camada fica no carry) — rerodar " +
                "MixamoUpperBodyHipSetup.");
        }

        private static bool IsKnownHipPoseState(int shortNameHash)
        {
            return shortNameHash == s_HipCarryStateHash
                || shortNameHash == s_HipFireStateHash
                || shortNameHash == s_HipReloadStateHash
                || shortNameHash == s_HipCrouchStateHash
                || shortNameHash == s_HipPistolCarryStateHash;
        }

        // Rollback (MixamoHipEnabled=false) com a camada já no
        // controller: peso 0 EXATO já no primeiro frame, sem
        // amortecer. Amortecer a hip enquanto a pose interina
        // sobe a UpperBody só a 0,65 abriria uma janela de
        // vazamento p/ a Base ((1-hip)(1-0,65) > 0 no meio do
        // caminho) e deixaria a camada Mixamo meio-visível
        // justamente no caminho de emergência; rollback é troca
        // de build/const, determinismo vale mais que suavidade.
        // Nenhum bool Hip* fica preso atrás do peso 0. A camada
        // Punch é zerada em UpdatePunchLayerWeight. Nenhum asset
        // é removido: religar a const volta ao crossfade (a fase
        // é semeada dos pesos reais, sem snap).
        private void ZeroHipLayerIfPresent(PlayerEntry entry)
        {
            if (IsValidLayer(entry, entry.HipLayer))
                SetLayerWeightExact(entry, entry.HipLayer, 0f);
            else if (entry.IsLocal)
                // Camada ausente não passa pelo SetLayerWeightExact:
                // sem zerar aqui, a estática reportava peso hip de
                // um controller anterior (o Update só zera quando
                // NENHUM jogador tem a camada utilizável).
                CurrentHipLayerWeight = 0f;
            ClearHipBools(entry);
            // Rollback: fase de volta ao lado ADS (peso que a pose
            // interina mantém na UpperBody) e semeadura invalidada,
            // p/ religar o Mixamo cruzando dos pesos reais da época,
            // sem snap.
            entry.AdsPhase = 1f;
            entry.CrossfadeEnvelope = 1f;
            entry.CrossfadeSeeded = false;
        }

        // Hip Mixamo LOCAL: não força IsAiming nem Strafe no hip
        // (Base volta à locomoção normal; UpperBody só no ADS, como
        // o template) — exceção troca/colisão hip, abaixo.
        // HipFiring/HipUnarmed são escritos SÓ aqui (dono do input);
        // nas cópias remotas quem os entrega é a sincronização de
        // parâmetros do NetworkAnimator (exige o prefab aberto no
        // editor após criar a camada — ver MIXAMO-UPPERBODY §4.3).
        private void ProcessLocalMixamo(PlayerEntry entry)
        {
            SetForcing(entry, false);
            bool armed = LocalArmed(entry);
            bool alive = IsLocalAlive(entry);
            bool ads = HudAimState.Aiming
                || HudAimIntegrator.TemplateAiming;
            bool reloading = GetBoolParam(entry, s_IsReloadingHash,
                entry.HasIsReloadingParam);
            bool switching = GetBoolParam(entry,
                s_IsSwitchingWeaponHash,
                entry.HasIsSwitchingWeaponParam);
            bool ui = IsUiOpen();
            // HipFiring só armado: desarmado o FireHeld é o soco e
            // o bool true atrás do HipUnarmed só herdaria HipFire
            // ao rearmar com o dedo ainda no botão.
            bool firing = armed && HudInputBridge.FireHeld
                && alive && !ui && !entry.SuppressHipFire;

            // Escritas só na mudança (SetBoolIfDifferent, mesmo
            // padrão do remoto): o dono é a autoridade do
            // NetworkAnimator e reescrever o mesmo bool todo frame
            // não pode virar churn de transmissão.
            if (entry.HasHipUnarmedParam)
                SetBoolIfDifferent(entry, s_HipUnarmedHash, !armed);
            if (entry.HasHipFiringParam)
                SetBoolIfDifferent(entry, s_HipFiringHash, firing);
            // Bools novos, do estado real já lido aqui. Só escritos
            // se o parâmetro existir (controller antigo = dormente).
            // HipPistol: arma equipada é a pistola (índice 1 do
            // loadout). HipCrouched: alvo EFETIVO local
            // (LocalCrouched — mesma NetworkVariable que o
            // remoto lê; toggle só fora de sessão).
            if (entry.HasHipReloadingParam)
                SetBoolIfDifferent(entry, s_HipReloadingHash,
                    armed && reloading && !entry.SuppressHipReload);
            if (entry.HasHipPistolParam)
                SetBoolIfDifferent(entry, s_HipPistolHash,
                    armed && entry.Weapon != null
                    && entry.Weapon.GetWeaponIndex()
                        == PistolWeaponIndex
                    && !entry.SuppressHipPistol);
            if (entry.HasHipCrouchedParam)
                SetBoolIfDifferent(entry, s_HipCrouchedHash,
                    armed && LocalCrouched(entry)
                    && !entry.SuppressHipCrouch);

            // Pesos: crossfade sincronizado mira x hip. Lado ADS =
            // mirando, trocando de arma, colidindo (pose de colisão
            // vive na UpperBody do template), morto ou UI aberta;
            // lado hip = armado vivo sem mirar, INCLUSIVE
            // recarregando (HipReload) e agachado (HipCrouch).
            // Desarmado: ambas 0 — o soco vive na PunchUpperBody.
            bool colliding = GetBoolParam(entry, s_IsCollidingHash,
                entry.HasIsCollidingParam);
            // Troca/colisão no HIP precisam do IsAiming forçado
            // igual à pose interina: as transições AnyState p/
            // WeaponSwitch/WallCollision EXIGEM IsAiming=true
            // (conferido no controller) e não há estado
            // HipSwitch/HipCollide no setup — sem forçar, o
            // crossfade levava UpperBody->1/Hip->0 sobre o estado
            // vazio de saída da mira, vazamento p/ a Base e arma
            // baixa durante toda a troca/colisão hip. Forçando, a
            // Base entra no "Walk when Aiming" e o Strafe local
            // acompanha (fora do ADS real o ShooterAnimator o
            // zera). Morto/UI/desarmado não forçam: lado ADS deles
            // é o comportamento do template, sem pose de troca.
            // Recarga com HipReload SUPRIMIDO pelo watchdog
            // (estado vazio) entra no mesmo fallback: sem ele o
            // bool HipReloading fica false, a camada hip fica no
            // carry e a recarga some por completo (UpperBody em
            // 0 no hip) — cruzando p/ o lado mira com IsAiming
            // forçado, o estado Reload do template anima a
            // recarga e o crossfade mantém a arma p/ a frente.
            // HipFire/HipCrouch/HipPistol suprimidos NÃO cruzam:
            // o carry já é arma p/ a frente e a UpperBody não
            // tem pose melhor p/ tiro hip/agachado/pistola.
            bool reloadFallback = reloading
                && entry.SuppressHipReload;
            if (armed && alive && !ui && !ads
                && (switching || colliding || reloadFallback))
            {
                ForceIsAimingParam(entry);
                // Sem IsAiming no controller a Base não entra no
                // "Walk when Aiming": Strafe escrito só churnaria
                // a transmissão do dono.
                if (entry.HasIsAimingParam)
                    WriteLocalStrafe(entry);
            }
            // Sem parâmetro IsAiming no controller, a UpperBody
            // nunca entra em mira/troca/colisão: cruzar p/ o
            // lado ADS poria peso 1 sobre o estado vazio dela e
            // 0 na hip (arma baixa). Fica no lado hip, arma p/
            // a frente — inclusive com UI aberta (vivo atrás da
            // mochila não é motivo p/ vazar p/ a Base). Morto
            // segue o template (lado mira) mesmo sem IsAiming:
            // a hip cheia mascararia a animação de morte da
            // Base com a pose de carry no cadáver.
            ApplyAdsHipCrossfade(entry, armed,
                ((ads || switching || colliding || ui
                    || reloadFallback)
                    && entry.HasIsAimingParam)
                || !alive, !alive);
        }

        // Hip Mixamo REMOTO: mesmos alvos, só de estado em rede
        // (hasWeapon, AimController.IsAiming, vivo). HipFiring
        // armado/vivo NÃO é escrito aqui (input do dono, sem
        // estado replicado equivalente; vem da sincronização de
        // parâmetros); Strafe só o derivado no ADS/troca/colisão
        // (abaixo); HipUnarmed é DERIVADO de
        // hasWeapon (!hasWeapon, espelho exato do !armed local) —
        // se a sincronização não entregar o bool, um HipUnarmed
        // velho em true travaria a camada em HipEmpty ao rearmar
        // (prioridade máxima) mesmo com peso hip 1, arma baixa
        // de novo. HipFiring velho é limpo morto/desarmado pelo
        // mesmo motivo (respawn/rearmar não pode nascer em
        // HipFire); armado e vivo, quem manda é o dono.
        // HipReloading/HipPistol/HipCrouched são DERIVADOS abaixo
        // do estado replicado, espelhando as fórmulas do local
        // (armed -> hasWeapon em rede), porque a sincronização de
        // parâmetros não entrega estes bools novos à cópia remota:
        // - HipPistol: weaponIndex em rede == índice da pistola
        //   (GetWeaponIndex lê PlayerWeaponState.weaponIndex,
        //   owner-write/leitura Everyone; mesma ressalva
        //   index==typeID do WeaponTypeID abaixo);
        // - HipCrouched: CoreInputHandler.m_NetworkedCrouch
        //   (NetworkVariable<bool> Everyone/Owner, alvo efetivo
        //   pós-IsStandBlocked que o dono já publica p/ a cápsula
        //   remota; reflection com cache — ver RemoteCrouched);
        // - HipReloading: parâmetro IsReloading DESTA cópia, a
        //   mesma fonte do local. LIMITE honesto: não existe
        //   estado de recarga replicado fora do Animator —
        //   WeaponStateManager é MonoBehaviour comum e só o dono
        //   transiciona p/ Reloading (AmmoHandler.TryReload é
        //   IsOwner-only, sem RPC), e a munição em rede
        //   (AmmoHandler.m_CurrentClipAmmo) só muda no FIM da
        //   recarga (salto p/ pente cheio), sem sinal de início
        //   derivável. Logo HipReloading remoto liga exatamente
        //   quando IsReloading chega a esta cópia (dono
        //   transmitindo em DistributedAuthority, ou dono host);
        //   em ClientServer/Relay com dono não-host ele fica
        //   false durante a recarga dele — mesmo limite
        //   pré-existente de IsReloading/IsSwitchingWeapon/
        //   IsColliding no cabeçalho, sem piorá-lo. Fechar isso
        //   exige publicar a recarga em rede (fora deste arquivo).
        // Escritas só quando o valor difere: onde esta cópia é a
        // autoridade do NetworkAnimator (host em ClientServer),
        // reescrever o mesmo bool não gera tráfego, e o valor
        // derivado é a mesma verdade que o dono escreveria —
        // sem luta com valor recebido. Troca remota de cliente
        // não-host pode não chegar como parâmetro (limite
        // pré-existente): nesse caso o peso hip remoto fica 1
        // durante a troca dele.
        private void ProcessRemoteMixamo(PlayerEntry entry)
        {
            SetForcing(entry, false);
            bool hasWeapon = HasWeaponInNetwork(entry);
            bool alive = (entry.State == null || entry.State.IsActive)
                && (entry.Stats == null || entry.Stats.IsAlive);
            int weaponIndex = entry.Weapon.GetWeaponIndex();
            if (hasWeapon && entry.HasWeaponTypeParam
                && entry.Animator.GetInteger(s_WeaponTypeHash)
                    != weaponIndex)
                entry.Animator.SetInteger(
                    s_WeaponTypeHash, weaponIndex);
            if (entry.HasHipUnarmedParam)
                SetBoolIfDifferent(entry, s_HipUnarmedHash,
                    !hasWeapon);
            // SuppressHipFire também limpa armado/vivo: o estado
            // HipFire desta cópia provou não ter clipe e o bool
            // do dono o manteria em peso 1 sobre vazio.
            if (entry.HasHipFiringParam
                && (!hasWeapon || !alive || entry.SuppressHipFire))
                SetBoolIfDifferent(entry, s_HipFiringHash, false);
            if (entry.HasHipReloadingParam)
                SetBoolIfDifferent(entry, s_HipReloadingHash,
                    hasWeapon && !entry.SuppressHipReload
                    && GetBoolParam(entry, s_IsReloadingHash,
                        entry.HasIsReloadingParam));
            if (entry.HasHipPistolParam)
                SetBoolIfDifferent(entry, s_HipPistolHash,
                    hasWeapon && weaponIndex == PistolWeaponIndex
                    && !entry.SuppressHipPistol);
            if (entry.HasHipCrouchedParam)
                SetBoolIfDifferent(entry, s_HipCrouchedHash,
                    hasWeapon && RemoteCrouched(entry)
                    && !entry.SuppressHipCrouch);
            // Recarga mantém o lado hip (HipReload); ADS, troca,
            // colisão e morte vão p/ o lado mira, igual ao local.
            // HipReload suprimido (vazio) é a exceção espelhada
            // do local: fallback p/ o Reload da UpperBody, senão
            // a recarga remota some atrás do carry.
            bool reloadFallback = entry.SuppressHipReload
                && GetBoolParam(entry, s_IsReloadingHash,
                    entry.HasIsReloadingParam);
            bool switching = GetBoolParam(entry,
                s_IsSwitchingWeaponHash,
                entry.HasIsSwitchingWeaponParam);
            bool colliding = GetBoolParam(entry, s_IsCollidingHash,
                entry.HasIsCollidingParam);
            bool aiming = entry.Aim != null && entry.Aim.IsAiming;
            // Espelho do local: WeaponSwitch/WallCollision exigem
            // IsAiming=true e não há HipSwitch/HipCollide — troca/
            // colisão hip remota sem forçar cruzava p/ a UpperBody
            // vazia com a hip em 0 (arma baixa nesta tela). O
            // Strafe derivado acompanha sempre que a Base está no
            // "Walk when Aiming" nesta cópia (ADS real OU
            // forçamento): o ShooterAnimator só escreve Strafe do
            // dono, então no ADS remoto as pernas dependiam só do
            // valor transmitido — a derivada quantizada com
            // histerese é a mesma da pose interina, sem tráfego
            // novo de entrada. Fora disso só mantém a base da
            // derivada fresca p/ não derivar salto ao mirar.
            if (hasWeapon && alive
                && (switching || colliding || reloadFallback))
                ForceIsAimingParam(entry);
            // Sem IsAiming no controller, lado hip (espelho do
            // local): UpperBody nunca entra em mira/troca.
            ApplyAdsHipCrossfade(entry, hasWeapon,
                ((aiming || switching || colliding
                    || reloadFallback)
                    && entry.HasIsAimingParam)
                || !alive, !alive);
            if (hasWeapon && alive && entry.HasIsAimingParam
                && (aiming || switching || colliding
                    || reloadFallback))
                WriteDerivedStrafe(entry);
            else
                TrackPosition(entry);
        }

        // Escrita de bool só na mudança (mesmo padrão do
        // WeaponTypeID remoto): valor estável não é reescrito,
        // então onde esta cópia é a autoridade do NetworkAnimator
        // não há transmissão repetida do mesmo bool.
        private static void SetBoolIfDifferent(PlayerEntry entry,
            int hash, bool value)
        {
            if (entry.Animator.GetBool(hash) != value)
                entry.Animator.SetBool(hash, value);
        }

        // Agachado do jogador LOCAL: mesma NetworkVariable do
        // remoto quando spawnado — é o alvo EFETIVO pós-
        // IsStandBlocked que o dono publica (desligar o toggle
        // sob teto mantém cápsula agachada; pelo toggle cru a
        // pose hip levantava com o corpo ainda agachado, e a
        // própria tela discordava da dos outros). Fora de
        // sessão/sem spawn o dono não publica (PublishCrouch
        // exige IsSpawned) e vale o toggle do HUD. Reflection
        // quebrada cai no toggle sem LogError: aqui existe
        // fonte local equivalente, diferente do remoto.
        private bool LocalCrouched(PlayerEntry entry)
        {
            // InputHandler destruído (fake-null) com a
            // NetworkVariable ainda cacheada também re-resolve:
            // sem isso o valor do componente morto mandava na
            // postura p/ sempre, sem dono publicando.
            if ((entry.NetworkedCrouch == null
                    || entry.InputHandler == null)
                && Time.unscaledTime >= entry.NextCrouchResolveAt)
            {
                entry.NextCrouchResolveAt =
                    Time.unscaledTime + 0.25f;
                ResolveNetworkedCrouch(entry);
            }
            if (entry.NetworkedCrouch != null
                && entry.State != null && entry.State.IsSpawned)
                return entry.NetworkedCrouch.Value;
            return HudInputBridge.CrouchToggled;
        }

        // Agachado do jogador remoto, da NetworkVariable que o
        // dono publica (ver s_NetworkedCrouchField). Resolve
        // tardio com throttle: a entrada pode ter nascido antes
        // de o CoreInputHandler existir na hierarquia. Se o
        // componente/campo sumir (template renomeou), quebra
        // VISÍVEL — LogError uma vez e false (HipCrouched remoto
        // desligado), em vez de chutar postura.
        private bool RemoteCrouched(PlayerEntry entry)
        {
            if ((entry.NetworkedCrouch == null
                    || entry.InputHandler == null)
                && Time.unscaledTime >= entry.NextCrouchResolveAt)
            {
                entry.NextCrouchResolveAt =
                    Time.unscaledTime + 0.25f;
                ResolveNetworkedCrouch(entry);
            }
            if (entry.NetworkedCrouch != null)
                return entry.NetworkedCrouch.Value;
            // Componente ainda não presente na hierarquia (spawn em
            // andamento) não é quebra de reflection: false silencioso
            // e o resolve com throttle tenta de novo. Só é quebra
            // visível se o campo sumiu do tipo ou o componente existe
            // mas a NetworkVariable não resolveu dele.
            if (entry.InputHandler == null
                && s_NetworkedCrouchField != null)
                return false;
            if (!s_LoggedCrouchReflectionError)
            {
                s_LoggedCrouchReflectionError = true;
                Debug.LogError("[HudMobile][HipPose] agachado em " +
                    "rede indisponível (CoreInputHandler." +
                    "m_NetworkedCrouch); HipCrouched remoto " +
                    "DESLIGADO até corrigir o campo/componente.");
            }
            return false;
        }

        private void ResolveNetworkedCrouch(PlayerEntry entry)
        {
            // Re-busca sempre que chamado (chamadores têm
            // throttle ou são a descoberta): componente
            // SUBSTITUÍDO com o velho ainda vivo na hierarquia
            // não é fake-null e nunca dispararia a re-busca
            // antiga, deixando a NetworkVariable do dono velho
            // mandando na postura p/ sempre.
            if (entry.Root != null)
                entry.InputHandler = entry.Root
                    .GetComponentInChildren<CoreInputHandler>(true);
            if (entry.CrouchOwner != entry.InputHandler)
            {
                // Componente substituído: variável do dono velho
                // não manda mais na postura.
                entry.NetworkedCrouch = null;
                entry.CrouchOwner = entry.InputHandler;
            }
            // Relê a INSTÂNCIA da variável, não só quando o
            // cache é null: o mesmo componente pode recriar a
            // NetworkVariable (reinit no spawn/round sem
            // despawnar) e o cache da instância velha — cujo
            // Value ninguém mais atualiza — mandaria na postura
            // p/ sempre, sem dono nem fake-null p/ disparar
            // re-busca. Reler aqui limita a obsolescência ao
            // intervalo da descoberta, igual aos componentes
            // re-buscados acima; valor null/tipo errado vira
            // cache null e os chamadores retentam/logam.
            if (entry.InputHandler != null
                && s_NetworkedCrouchField != null)
            {
                entry.NetworkedCrouch = s_NetworkedCrouchField
                    .GetValue(entry.InputHandler)
                    as NetworkVariable<bool>;
            }
        }

        // Crossfade sincronizado UpperBody (mira, camada de baixo) x
        // UpperBodyHip (camada de cima, ambas Override, mesma
        // máscara). Fase única p: 0=hip, 1=ADS.
        //   aimWeight = envelope * smoothstep(clamp01(2p))
        //   hipWeight = envelope * smoothstep(clamp01(2(1-p)))
        // Com envelope 1, max(aim,hip)=1 em TODA a fase: a camada
        // que entra chega a 1 (p=0,5) antes de a que sai começar a
        // descer, logo o coeficiente da Base Layer,
        // (1-hip)(1-aim), é 0 o tempo todo — sem dip de braço.
        // Pesos complementares (aim=1-hip) dariam (1-hip)(1-aim)
        // até 0,25 no meio: o braço cairia p/ a locomoção e
        // voltaria, justamente o defeito a evitar ao sair do ADS.
        // Entrando no ADS, a pose de mira se forma sob a hip cheia
        // (a transição AnyState de 0,25 s da UpperBody roda
        // escondida na primeira metade) e é revelada já formada;
        // saindo, a pose de mira some em 0 s (transição p/ "No
        // UpperBody Override") e a hip sobe na taxa rápida de
        // retorno p/ cobrir a Base antes do mergulho do braço
        // (ver HipReturnCrossfadeSeconds).
        // armed=false (punho local / sem arma em rede): UpperBody
        // 0 exato, concordando com o poll do WeaponHudUpdater e o
        // ApplyPlayerWeaponState do template (sem dente de serra),
        // hip amortecendo p/ 0 como antes; o envelope ressincroniza
        // com o peso hip restante e a fase continua avançando p/ o
        // lado pedido, p/ rearmar sem snap (se o envelope zerou, a
        // fase salta invisível p/ o alvo e o envelope sobe a
        // camada certa do zero — o braço levanta da Base, como no
        // damp antigo). Escritores externos de peso (poll restaurando
        // 1 ao rearmar, ApplyPlayerWeaponState na mudança de
        // hasWeapon) rodam antes de nós (ordem 10000) e são
        // sobrescritos no mesmo frame, antes da avaliação do
        // Animator; o poll só restaura se ELE baixou (m_LayerLowered),
        // então baixar a UpperBody no hip não luta com ele.
        private void ApplyAdsHipCrossfade(PlayerEntry entry,
            bool armed, bool adsSide, bool dead)
        {
            // Taxa por sentido (ver HipReturnCrossfadeSeconds):
            // p/ o ADS 0,24 s, de volta ao hip 0,12 s porque a
            // pose da UpperBody some em 0 s ao soltar a mira.
            // Relógio do Animator (AnimatorDeltaTime), não
            // Time.deltaTime cru: Animator em UnscaledTime
            // continua avaliando com timeScale 0 e o crossfade
            // congelado no meio deixaria as duas camadas
            // meio-peso (ou o envelope em 0 ao rearmar na
            // pausa, arma baixa) enquanto a animação anda.
            float dt = AnimatorDeltaTime(entry);
            float step = dt / (adsSide
                ? AdsHipCrossfadeSeconds
                : HipReturnCrossfadeSeconds);
            float envelopeStep = dt / AdsHipCrossfadeSeconds;
            // Camada de mira sumiu do controller (troca de asset
            // com a hip válida): cruzar p/ o lado ADS zeraria a
            // hip sobre uma UpperBody inexistente = vazamento
            // total p/ a Base justamente mirando/trocando. Sem
            // mira, a hip segura a arma p/ a frente a peso cheio
            // enquanto armado e VIVO (bools seguem mandando no
            // estado: carry/fire/reload/crouch/pistol); morto
            // amortiza p/ 0 — hip cheia no cadáver mascararia a
            // animação de morte da Base com o carry, o mesmo
            // motivo do lado mira do morto no caminho normal.
            // Desarmado amortiza p/ 0 como no caminho normal.
            // Semeadura invalidada: se a UpperBody voltar, o
            // crossfade nasce dos pesos reais. Espelho defensivo
            // se a hip sumir. Estática da camada ausente zera:
            // peso velho de outro controller não é reportado.
            if (!IsValidLayer(entry, entry.UpperBodyLayer)
                || !IsValidLayer(entry, entry.HipLayer))
            {
                if (entry.IsLocal
                    && !IsValidLayer(entry, entry.UpperBodyLayer))
                    CurrentUpperBodyWeight = 0f;
                if (entry.IsLocal
                    && !IsValidLayer(entry, entry.HipLayer))
                    CurrentHipLayerWeight = 0f;
                if (IsValidLayer(entry, entry.HipLayer))
                {
                    if (armed && !dead)
                    {
                        // Envelope sobe na taxa do crossfade, sem
                        // snap: rearmar/respawnar com a hip ainda
                        // amortecendo p/ 0 (desarmado/morto acima)
                        // pulava o peso direto a 1 num frame. O
                        // envelope acompanha o peso real nos
                        // ramos desarmado/morto, então a subida
                        // parte dele; se a UpperBody acabou de
                        // sumir no meio do crossfade (envelope já
                        // alto), a hip cobre a Base no mesmo
                        // frame, sem janela de vazamento nova.
                        // Sem semeadura (spawn, virada da
                        // interina) o envelope default/velho não
                        // vale: nasce do peso hip real.
                        if (!entry.CrossfadeSeeded)
                            entry.CrossfadeEnvelope = Mathf.Clamp01(
                                entry.Animator.GetLayerWeight(
                                    entry.HipLayer));
                        entry.CrossfadeEnvelope =
                            Mathf.MoveTowards(
                                entry.CrossfadeEnvelope, 1f,
                                envelopeStep);
                        SetLayerWeightExact(entry, entry.HipLayer,
                            entry.CrossfadeEnvelope);
                    }
                    else
                    {
                        DampLayerWeight(entry, entry.HipLayer, 0f);
                        entry.CrossfadeEnvelope = entry.Animator
                            .GetLayerWeight(entry.HipLayer);
                    }
                }
                else if (IsValidLayer(entry, entry.UpperBodyLayer))
                {
                    DampLayerWeight(entry, entry.UpperBodyLayer,
                        armed ? FullWeight : 0f);
                    entry.CrossfadeEnvelope = entry.Animator
                        .GetLayerWeight(entry.UpperBodyLayer);
                }
                entry.AdsPhase = adsSide ? 1f : 0f;
                entry.CrossfadeSeeded = false;
                return;
            }
            if (!armed)
            {
                SetLayerWeightExact(entry, entry.UpperBodyLayer, 0f);
                DampLayerWeight(entry, entry.HipLayer, 0f);
                entry.CrossfadeEnvelope =
                    IsValidLayer(entry, entry.HipLayer)
                        ? entry.Animator.GetLayerWeight(entry.HipLayer)
                        : 0f;
                entry.AdsPhase = entry.CrossfadeEnvelope <= 0.001f
                    ? (adsSide ? 1f : 0f)
                    : Mathf.MoveTowards(entry.AdsPhase,
                        adsSide ? 1f : 0f, step);
                // Rearmar semeia dos pesos reais (ver abaixo): a
                // fase que avançou desarmado pode não reproduzir o
                // par (UpperBody 0, hip restante) e rearmar no meio
                // dela faria a UpperBody pular p/ cima do nada.
                entry.CrossfadeSeeded = false;
                return;
            }

            if (!entry.CrossfadeSeeded)
            {
                SeedCrossfadeFromWeights(entry, adsSide);
                entry.CrossfadeSeeded = true;
            }
            if (entry.CrossfadeEnvelope <= 0.001f)
                entry.AdsPhase = adsSide ? 1f : 0f;
            entry.CrossfadeEnvelope = Mathf.MoveTowards(
                entry.CrossfadeEnvelope, 1f, envelopeStep);
            entry.AdsPhase = Mathf.MoveTowards(entry.AdsPhase,
                adsSide ? 1f : 0f, step);

            float p = entry.AdsPhase;
            float envelope = entry.CrossfadeEnvelope;
            SetLayerWeightExact(entry, entry.UpperBodyLayer,
                envelope * SmoothStep01(p * 2f));
            SetLayerWeightExact(entry, entry.HipLayer,
                envelope * SmoothStep01((1f - p) * 2f));
        }

        private static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        // Semeia fase/envelope dos pesos que o Animator JÁ tem, ao
        // entrar no estado armado (spawn, late-join com peso do dono
        // já aplicado, rearmar, religar, sair do rollback). Sem
        // isso a fase default (lado ADS) sobrescreveria no primeiro
        // frame uma hip já cheia recebida em rede — snap visual,
        // embora sem vazamento. Inversão exata das curvas: com
        // envelope = max(aim,hip), a camada maior está saturada e a
        // menor é envelope*smoothstep(2*distância à extremidade),
        // logo a fase sai da inversa do smoothstep da razão.
        // Pesos fora da curva (ex. UpperBody 0,65 da pose interina,
        // hip 0) semeiam envelope 0,65/fase 1 e o envelope sobe a 1
        // em até 0,24 s sem o max(aim,hip) nunca cair abaixo do
        // valor semeado — sem dip novo, só o levantamento.
        private void SeedCrossfadeFromWeights(PlayerEntry entry,
            bool adsSide)
        {
            float aim = IsValidLayer(entry, entry.UpperBodyLayer)
                ? Mathf.Clamp01(entry.Animator.GetLayerWeight(
                    entry.UpperBodyLayer))
                : 0f;
            float hip = IsValidLayer(entry, entry.HipLayer)
                ? Mathf.Clamp01(entry.Animator.GetLayerWeight(
                    entry.HipLayer))
                : 0f;
            entry.CrossfadeEnvelope = Mathf.Max(aim, hip);
            if (entry.CrossfadeEnvelope <= 0.001f)
            {
                entry.CrossfadeEnvelope = 0f;
                entry.AdsPhase = adsSide ? 1f : 0f;
            }
            else if (hip >= aim)
            {
                entry.AdsPhase = 0.5f * InverseSmoothStep01(
                    aim / entry.CrossfadeEnvelope);
            }
            else
            {
                entry.AdsPhase = 1f - 0.5f * InverseSmoothStep01(
                    hip / entry.CrossfadeEnvelope);
            }
        }

        // Inversa de t*t*(3-2t) em [0,1] (solução trigonométrica da
        // cúbica): 0->0, 0,5->0,5, 1->1, monótona.
        private static float InverseSmoothStep01(float y)
        {
            y = Mathf.Clamp01(y);
            return 0.5f - Mathf.Sin(
                Mathf.Asin(1f - 2f * y) / 3f);
        }

        // Escrita direta do peso do crossfade (sem damp: quem
        // suaviza é a fase), só quando difere — comparação EXATA,
        // sem tolerância: com limiar de 0,0001 um último passo
        // pequeno (dt curto) deixava resíduo permanente de até
        // 0,0001 na camada que devia estar em 0 (vazamento
        // residual p/ a Base) e a camada cheia em 0,9999. Nos
        // extremos fase/envelope são exatamente 0/1
        // (MoveTowards), o peso calculado repete o mesmo float
        // todo frame e nada é reescrito/transmitido.
        private void SetLayerWeightExact(PlayerEntry entry, int layer,
            float weight)
        {
            if (!IsValidLayer(entry, layer)) return;
            if (entry.Animator.GetLayerWeight(layer) != weight)
                entry.Animator.SetLayerWeight(layer, weight);
            if (!entry.IsLocal) return;
            if (layer == entry.UpperBodyLayer)
                CurrentUpperBodyWeight = weight;
            else if (layer == entry.HipLayer)
                CurrentHipLayerWeight = weight;
        }

        // Força o parâmetro IsAiming só se ele existe como Bool no
        // controller atual: controller trocado sem o parâmetro
        // geraria warning a cada frame e nenhuma transição.
        private static void ForceIsAimingParam(PlayerEntry entry)
        {
            if (entry.HasIsAimingParam)
                entry.Animator.SetBool(s_IsAimingHash, true);
        }

        /// <summary>Força IsAiming e amortiza o peso (0,65 hip / 1,0 demais).</summary>
        private void ForcePose(PlayerEntry entry, bool ads)
        {
            // Sem a camada UpperBody no controller atual (troca de
            // asset) forçar IsAiming só joga a Base no "Walk when
            // Aiming" sem pose de arma nenhuma por cima: não
            // forçar é o comportamento do template, estritamente
            // melhor que pernas em strafe com arma baixa.
            if (!IsValidLayer(entry, entry.UpperBodyLayer)
                || !entry.HasIsAimingParam)
            {
                SetForcing(entry, false);
                if (entry.IsLocal)
                    // Reporta o peso real (template/poll mandando)
                    // ou 0 sem a camada, nunca o valor velho do
                    // último damp nosso.
                    CurrentUpperBodyWeight =
                        IsValidLayer(entry, entry.UpperBodyLayer)
                            ? entry.Animator.GetLayerWeight(
                                entry.UpperBodyLayer)
                            : 0f;
                return;
            }
            SetForcing(entry, true);

            // No ADS o template já escreve true; reescrever mantém um
            // único caminho. Recarga/troca/colisão também precisam do
            // true (transições existentes) e do peso cheio. Nas cópias
            // remotas de cliente esses parâmetros nunca ligam (limite
            // do template, ver cabeçalho) e o peso fica no hip.
            ForceIsAimingParam(entry);

            bool fullWeight = ads
                || GetBoolParam(entry, s_IsReloadingHash,
                    entry.HasIsReloadingParam)
                || GetBoolParam(entry, s_IsSwitchingWeaponHash,
                    entry.HasIsSwitchingWeaponParam)
                || GetBoolParam(entry, s_IsCollidingHash,
                    entry.HasIsCollidingParam);
            DampLayerWeight(entry, fullWeight ? FullWeight : HipWeight);
        }

        /// <summary>
        /// Strafe remoto derivado do deslocamento sincronizado: o
        /// ShooterAnimator só escreve Strafe do dono, então sem isto as
        /// pernas do outro ficariam no centro do blend (ou congeladas
        /// ao entrar no ADS). Sem tráfego novo de entrada. O valor é
        /// quantizado em degraus de 0,05 com histerese (ver
        /// RemoteStrafeQuantum) e escrito com snap (sem damp
        /// assintótico, que mudaria o float todo frame): isso mitiga,
        /// sem eliminar, o churn onde a cópia remota é a autoridade do
        /// NetworkAnimator (comparação exata).
        /// </summary>
        private void WriteDerivedStrafe(PlayerEntry entry)
        {
            Vector3 position = entry.Root.transform.position;
            Vector2 strafe = Vector2.zero;
            float dt = Time.deltaTime;
            if (entry.HasPrevPosition && dt > 0f)
            {
                Vector3 delta = position - entry.PrevPosition;
                delta.y = 0f;
                float moveSpeed = entry.Movement != null
                    && entry.Movement.moveSpeed > 0f
                    ? entry.Movement.moveSpeed
                    : 4f;
                float sprintSpeed = entry.Movement != null
                    && entry.Movement.sprintSpeed > moveSpeed
                    ? entry.Movement.sprintSpeed
                    : moveSpeed * 1.5f;
                // Salto muito maior que corrida no frame = teleporte/
                // respawn/interpolação inicial: não vira strafe.
                if (delta.sqrMagnitude
                    <= Mathf.Pow(sprintSpeed * dt * 3f, 2f))
                {
                    Vector3 velocity = delta / dt;
                    Vector3 local = entry.Root.transform
                        .InverseTransformDirection(velocity);
                    strafe = new Vector2(local.x, local.z) / moveSpeed;
                    if (strafe.sqrMagnitude > 1f)
                        strafe = strafe.normalized;
                }
            }
            entry.PrevPosition = position;
            entry.HasPrevPosition = true;

            bool initialized = entry.HasHeldStrafe;
            entry.HeldStrafeStepX = UpdateHeldStrafeStep(
                entry.HeldStrafeStepX, strafe.x, initialized);
            entry.HeldStrafeStepY = UpdateHeldStrafeStep(
                entry.HeldStrafeStepY, strafe.y, initialized);
            entry.HasHeldStrafe = true;
            WriteHeldStrafe(entry.Animator, s_StrafeXHash,
                entry.HeldStrafeStepX, entry.HasStrafeXParam);
            WriteHeldStrafe(entry.Animator, s_StrafeYHash,
                entry.HeldStrafeStepY, entry.HasStrafeYParam);
        }

        // Histerese: o degrau candidato (bruto arredondado ao degrau
        // de 0,05) só substitui o retido quando o bruto está a pelo
        // menos RemoteStrafeSwitchThreshold do retido — ou seja,
        // passou da fronteira entre degraus (0,025) por margem de
        // 0,015. Na primeira escrita (spawn/entrada nova) não há
        // retido: snap direto ao candidato, sem partir de um 0
        // artificial. Erro máximo do retido <0,04; mudança maior,
        // inclusive reversão, troca no mesmo frame.
        private static int UpdateHeldStrafeStep(int heldStep,
            float rawValue, bool initialized)
        {
            float raw = Mathf.Clamp(rawValue, -1f, 1f);
            int candidate = Mathf.Clamp(
                Mathf.RoundToInt(raw / RemoteStrafeQuantum), -20, 20);
            if (!initialized || candidate == heldStep)
                return candidate;
            float held = heldStep * RemoteStrafeQuantum;
            return Mathf.Abs(raw - held)
                    >= RemoteStrafeSwitchThreshold
                ? candidate
                : heldStep;
        }

        private static void WriteHeldStrafe(Animator animator,
            int hash, int heldStep, bool present)
        {
            if (!present) return;
            float held = heldStep * RemoteStrafeQuantum;
            if (held == 0f) held = 0f; // sem -0 no parâmetro
            // Snap direto no degrau retido, só quando difere do que já
            // está no Animator: reafirma o retido se o valor recebido
            // em rede sobrescreveu o parâmetro entre frames (não
            // deixar as pernas presas no valor recebido enquanto a
            // histerese segura o degrau), e não reescreve nada onde o
            // Animator já está no retido — o caso da cópia autoridade,
            // em que reescrever geraria transmissão.
            if (Mathf.Abs(animator.GetFloat(hash) - held) > 0.0001f)
                animator.SetFloat(hash, held);
        }

        private static void TrackPosition(PlayerEntry entry)
        {
            // Mantém a base do strafe derivado fresca mesmo com o gate
            // fechado, para não derivar um salto ao reabrir.
            entry.PrevPosition = entry.Root.transform.position;
            entry.HasPrevPosition = true;
        }

        private bool HasWeaponInNetwork(PlayerEntry entry)
        {
            if (entry.WeaponStateOwner != entry.Weapon)
            {
                // Componente substituído (ou sumido): a variável
                // em cache era do dono velho e não manda mais.
                entry.WeaponState = null;
                entry.WeaponStateOwner = entry.Weapon;
            }
            if (entry.WeaponState == null
                && s_PlayerWeaponStateField != null
                && entry.Weapon != null)
            {
                // Resolve tardio: a entrada pode ter nascido antes de o
                // WeaponController existir na hierarquia.
                entry.WeaponState = s_PlayerWeaponStateField
                    .GetValue(entry.Weapon)
                    as NetworkVariable<PlayerWeaponState>;
            }
            if (entry.WeaponState != null)
                return entry.WeaponState.Value.hasWeapon;
            // Sem WeaponController resolvido é DESCONHECIDO, não
            // quebra de reflection: gate fechado sem LogError (o
            // resolve com throttle tenta de novo).
            if (entry.Weapon == null) return false;
            // Reflection quebrou (template renomeou o campo): quebra
            // VISÍVEL — LogError uma vez e gate FECHADO (peso 0, sem
            // forçar pose remota). Assumir armado mascararia o punho
            // remoto; o fallback AimController.m_HasWeapon também não
            // serve, pois o SetUnequipped não o zera.
            if (!s_LoggedHasWeaponReflectionError)
            {
                s_LoggedHasWeaponReflectionError = true;
                Debug.LogError("[HudMobile][HipPose] hasWeapon em rede " +
                    "indisponível por reflection " +
                    "(WeaponController.m_PlayerWeaponState); pose remota " +
                    "DESLIGADA (peso 0) até corrigir o campo.");
            }
            return false;
        }

        private static bool IsLocalAlive(PlayerEntry entry)
        {
            // Morte/eliminado: mesma semântica do watchdog do AimButton
            // (0/0 = stats ainda não inicializados no spawn, não é morte).
            if (entry.State != null && !entry.State.IsActive)
                return false;
            HudLocalPlayer.GetHealth(
                out float health, out float maxHealth);
            if (maxHealth > 0f && health <= 0f) return false;
            return true;
        }

        private bool IsUiOpen()
        {
            if (HudCustomizeScreen.IsOpen) return true;
            // Re-busca com throttle mesmo com cache vivo:
            // controlador substituído (velho ainda em cena)
            // não é fake-null e o IsOpen dele fecharia/abriria
            // o gate p/ sempre.
            if (Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                m_NextBackpackSearchAt = Time.unscaledTime + 0.5f;
                m_Backpack = FindFirstObjectByType<BackpackController>(
                    FindObjectsInactive.Include);
            }
            return m_Backpack != null && m_Backpack.IsOpen;
        }

        private void SetForcing(PlayerEntry entry, bool forcing)
        {
            if (entry.Forcing == forcing) return;
            entry.Forcing = forcing;
            string who = entry.IsLocal
                ? "local"
                : entry.State != null && entry.State.IsSpawned
                    ? $"remoto dono {entry.State.OwnerClientId}"
                    : "remoto";
            Debug.Log($"[HudMobile][HipPose] pose hip {(forcing ? "LIGADA" : "desligada")} ({who})");
        }

        private void DampLayerWeight(PlayerEntry entry, float target)
        {
            DampLayerWeight(entry, entry.UpperBodyLayer, target);
        }

        private void DampLayerWeight(PlayerEntry entry, int layer,
            float target)
        {
            if (!IsValidLayer(entry, layer))
            {
                if (entry.IsLocal && layer == entry.UpperBodyLayer)
                    CurrentUpperBodyWeight = 0f;
                if (entry.IsLocal && layer == entry.HipLayer)
                    CurrentHipLayerWeight = 0f;
                return;
            }
            float current = entry.Animator.GetLayerWeight(layer);
            // Mesmo relógio do crossfade: damp no relógio do
            // Animator, p/ Animator UnscaledTime não ficar com
            // o peso congelado fora do alvo com timeScale 0.
            float t = 1f - Mathf.Exp(
                -WeightDampRate * AnimatorDeltaTime(entry));
            float next = Mathf.Lerp(current, target, t);
            // Snap no alvo: peso estável de verdade, sem micro-variação
            // que o NetworkAnimator transmitiria a cada frame.
            // Comparação exata pelo mesmo motivo do
            // SetLayerWeightExact: Approximately deixaria resíduo
            // de até ~1e-6 fora do alvo para sempre.
            if (Mathf.Abs(next - target) < 0.001f) next = target;
            if (next != current)
                entry.Animator.SetLayerWeight(layer, next);
            if (entry.IsLocal && layer == entry.UpperBodyLayer)
                CurrentUpperBodyWeight = next;
            if (entry.IsLocal && layer == entry.HipLayer)
                CurrentHipLayerWeight = next;
        }

        // ---------------------------------------------------------- descoberta

        private bool HasLocalEntry()
        {
            foreach (PlayerEntry entry in m_Entries)
                if (entry.IsLocal && entry.Root != null) return true;
            return false;
        }

        // Prova observável da topologia real da sessão (assets dizem
        // DistributedAuthority; runtime nunca foi observado): log uma
        // vez por sessão, SEM ramificar comportamento por topologia.
        // Convergência entre topologias NÃO provada (ver cabeçalho
        // REDE); este log é parte da prova futura, não a prova.
        private void LogTopologyOnce(NetworkManager nm)
        {
            if (nm == null || !nm.IsListening)
            {
                m_LoggedTopology = false;
                return;
            }
            if (m_LoggedTopology) return;
            m_LoggedTopology = true;
            string topology = nm.NetworkConfig != null
                ? nm.NetworkConfig.NetworkTopology.ToString()
                : "?";
            Debug.Log("[HudMobile][HipPose] sessão de rede: " +
                $"topologia={topology} " +
                $"distributedAuthority={nm.DistributedAuthorityMode} " +
                $"isServer={nm.IsServer} isHost={nm.IsHost} " +
                $"isClient={nm.IsClient} localClientId={nm.LocalClientId}");
        }

        private void MaybeDiscoverPlayers()
        {
            NetworkManager nm = NetworkManager.Singleton;
            LogTopologyOnce(nm);
            int spawnedCount = nm != null && nm.SpawnManager != null
                ? nm.SpawnManager.SpawnedObjectsList.Count
                : -1;
            if (spawnedCount != m_LastSpawnedCount)
            {
                m_LastSpawnedCount = spawnedCount;
                m_DiscoverPending = true;
            }
            // Objeto local NOVO (não-nulo e diferente do último
            // descoberto): descoberta já, sem o throttle de
            // projéteis — IsLocal/estáticas/gates locais têm que
            // migrar no frame da troca. Sumir p/ null não força:
            // contagem/safety tratam o despawn, e um null
            // transitório de 1 frame não poda/restaura a entrada
            // local à toa.
            GameObject localObject = HudLocalPlayer.Object;
            if (localObject != null
                && localObject != m_LastLocalObject)
            {
                m_DiscoverPending = true;
                m_LastDiscoverTime = -10f;
            }
            if (Time.unscaledTime >= m_NextSafetyDiscoverAt)
            {
                m_NextSafetyDiscoverAt =
                    Time.unscaledTime + DiscoverSafetySeconds;
                m_DiscoverPending = true;
            }
            if (!m_DiscoverPending) return;
            if (Time.unscaledTime - m_LastDiscoverTime
                < DiscoverThrottleSeconds)
                return; // trailing edge: roda quando o throttle abrir
            m_LastDiscoverTime = Time.unscaledTime;
            m_DiscoverPending = false;
            DiscoverPlayers(nm);
        }

        private void DiscoverPlayers(NetworkManager nm)
        {
            GameObject localObject = HudLocalPlayer.Object;
            m_LastLocalObject = localObject;
            m_SeenRoots.Clear();

            if (nm != null && nm.SpawnManager != null)
            {
                // SpawnedObjectsList existe em todos os clientes (ao
                // contrário de ConnectedClientsList, só do servidor).
                foreach (NetworkObject netObj
                    in nm.SpawnManager.SpawnedObjectsList)
                {
                    if (netObj == null) continue;
                    CorePlayerState state =
                        netObj.GetComponent<CorePlayerState>();
                    if (state == null) continue;
                    m_SeenRoots.Add(netObj.gameObject);
                    EnsureEntry(netObj.gameObject, state, localObject);
                }
            }

            // Jogador local ainda fora da lista de spawnados (join em
            // andamento) ou cena sem sessão: a instância local entra
            // pelo HudLocalPlayer, como na versão anterior.
            if (localObject != null)
            {
                if (!m_SeenRoots.Contains(localObject))
                    m_SeenRoots.Add(localObject);
                EnsureEntry(localObject,
                    localObject.GetComponent<CorePlayerState>(),
                    localObject);
            }

            // Atualiza quem é local (dono não muda, mas a entrada pode
            // ter nascido antes do spawn) e poda quem não foi visto
            // nesta descoberta. A poda é pela lista de vistos, NÃO
            // por entry.State.IsSpawned: State destruído/removido
            // (fake-null) ou sessão encerrada (nm/SpawnManager
            // nulos) faziam a condição antiga falhar e a entrada
            // seguia forçando pose/peso num objeto despawnado/
            // pooled p/ sempre, sem dono da decisão. Entrada só
            // nasce de spawnado ou do objeto local, então não-visto
            // = fora do nosso controle; se a lista esvaziar só por
            // transição de sessão, o restore deixa o template
            // mandando e a redescoberta semeia do zero.
            for (int i = m_Entries.Count - 1; i >= 0; i--)
            {
                PlayerEntry entry = m_Entries[i];
                if (entry.Root == null)
                {
                    RestoreHipWeaponAlignment(entry);
                    m_Entries.RemoveAt(i);
                    continue;
                }
                entry.IsLocal = entry.Root == localObject
                    || (entry.State != null && entry.State.IsSpawned
                        && entry.State.IsOwner);
                if (!m_SeenRoots.Contains(entry.Root))
                {
                    // Despawnado pode seguir em cena/ser
                    // reutilizado (pool): sem o restore, peso hip/
                    // punch e bools Hip* ficavam presos nele sem
                    // o nosso Update — mesmo restore do OnDisable.
                    RestoreEntryWeights(entry);
                    m_Entries.RemoveAt(i);
                }
            }
            m_SeenRoots.Clear();
        }

        private void EnsureEntry(GameObject root, CorePlayerState state,
            GameObject localObject)
        {
            foreach (PlayerEntry entry in m_Entries)
            {
                if (entry.Root == root)
                {
                    if (state != null) entry.State = state;
                    // Descoberta periódica (safety de 2 s) também
                    // re-resolve os caches: componente substituído
                    // com o velho ainda vivo não é fake-null e
                    // sem isto mandava p/ sempre (ver ResolveEntry).
                    ResolveEntry(entry);
                    return;
                }
            }
            var created = new PlayerEntry
            {
                Root = root,
                State = state,
                IsLocal = root == localObject
                    || (state != null && state.IsSpawned && state.IsOwner),
            };
            ResolveEntry(created);
            m_Entries.Add(created);
        }

        private void ResolveEntry(PlayerEntry entry)
        {
            GameObject root = entry.Root;
            if (root == null) return;
            // Re-busca incondicional (descoberta/throttle, nunca
            // por frame): só buscar quando o cache é fake-null
            // cobre componente DESTRUÍDO, não SUBSTITUÍDO com o
            // velho ainda vivo/fora da hierarquia — esse seguia
            // mandando em ADS/hasWeapon/vivo/velocidade p/
            // sempre. Weapon trocado limpa o WeaponState pelo
            // dono abaixo; InputHandler idem no crouch.
            // Atribuição incondicional: componente removido vira
            // null de verdade em vez de fake-null herdado mandando
            // em vivo/local/crouch (a poda por vistos tira a
            // entrada remota sem State da lista de qualquer forma).
            entry.State = root.GetComponent<CorePlayerState>();
            entry.Aim =
                root.GetComponentInChildren<AimController>(true);
            entry.Weapon =
                root.GetComponentInChildren<WeaponController>(true);
            if (entry.WeaponStateOwner != entry.Weapon)
            {
                entry.WeaponState = null;
                entry.WeaponStateOwner = entry.Weapon;
            }
            // Relê a INSTÂNCIA da variável, não só quando o
            // cache é null (idem ResolveNetworkedCrouch): o
            // mesmo WeaponController pode recriar a
            // NetworkVariable no spawn/round sem despawnar, e
            // o hasWeapon da instância velha — congelado no
            // valor de antes — prenderia o gate remoto p/
            // sempre (armado com peso 0/arma baixa, ou punho
            // com pose forçada), divergindo de todas as telas
            // que entraram depois. Reler na descoberta limita
            // a obsolescência ao intervalo dela.
            if (entry.Weapon != null
                && s_PlayerWeaponStateField != null)
            {
                entry.WeaponState = s_PlayerWeaponStateField
                    .GetValue(entry.Weapon)
                    as NetworkVariable<PlayerWeaponState>;
            }
            entry.Stats =
                root.GetComponentInChildren<CoreStatsHandler>(true);
            entry.Movement =
                root.GetComponentInChildren<CoreMovement>(true);
            ResolveNetworkedCrouch(entry);

            // Animator também re-resolve: candidato DIFERENTE
            // com as marcas (UpperBody+IsAiming) substitui o em
            // cache mesmo com o velho vivo; nenhum candidato
            // mantém o atual (controller trocado sem as marcas
            // é tratado pelo Refresh, não apagando o Animator).
            Animator found = FindPoseAnimator(root);
            if (found == null || found == entry.Animator) return;
            if (entry.Animator != null)
            {
                // Não deixar peso/bools presos no Animator que
                // sai do nosso controle.
                RestoreEntryWeights(entry);
            }
            // Animator novo (primeira resolução ou componente
            // substituído/destruído): nada do Animator velho
            // herda — validação da camada Mixamo, supressões do
            // watchdog, índices e semeadura do crossfade são
            // deste Animator, e um Animator recém-criado nasce
            // no HipEmpty com pesos default. Sem o reset, a
            // validação herdada desligava a pose interina e o
            // crossfade punha peso hip sobre o HipEmpty.
            entry.UpperBodyLayer = -1;
            entry.HipLayer = -1;
            entry.PunchLayer = -1;
            entry.HipLayerHasStates = false;
            entry.LoggedHipLayerEmpty = false;
            entry.HipLayerUnvalidatedSince = -1f;
            // Índices de duplicadas são do Animator velho: sem
            // limpar, o Refresh do novo (controllerChanged pelo
            // LastController null abaixo) reconstrói, mas um
            // restore entre o reset e ele zeraria camada
            // qualquer do grafo novo.
            entry.DuplicateControlledLayers.Clear();
            entry.LoggedDuplicateControlledLayer = false;
            entry.SuppressHipFire = false;
            entry.SuppressHipReload = false;
            entry.SuppressHipCrouch = false;
            entry.SuppressHipPistol = false;
            entry.SuppressPunch = false;
            entry.PunchBlocked = true;
            entry.HipBadStateHash = 0;
            entry.HipBadStateSeconds = 0f;
            entry.HipBadNormTime = -1f;
            ResetHipReloadMissing(entry);
            entry.PunchBadSeconds = 0f;
            entry.PunchBadNormTime = -1f;
            entry.HasPrevPosition = false;
            entry.HasHeldStrafe = false;
            entry.CrossfadeSeeded = false;
            entry.LastController = null;
            entry.Animator = found;
            entry.UpperBodyLayer =
                found.GetLayerIndex(UpperBodyLayerName);
            RefreshLayerIndices(entry);
        }

        // O Animator certo é o do ShooterAnimator: o que tem a
        // camada UpperBody e o parâmetro IsAiming. Procurar por
        // essas marcas evita pegar Animator de arma/efeito que por
        // acaso esteja na hierarquia do jogador.
        private Animator FindPoseAnimator(GameObject root)
        {
            m_AnimatorScratch.Clear();
            root.GetComponentsInChildren(true, m_AnimatorScratch);
            Animator found = null;
            foreach (Animator candidate in m_AnimatorScratch)
            {
                if (candidate == null) continue;
                if (candidate.GetLayerIndex(UpperBodyLayerName)
                        < 0)
                    continue;
                if (!HasParameter(candidate.parameters, s_IsAimingHash))
                    continue;
                found = candidate;
                break;
            }
            m_AnimatorScratch.Clear();
            return found;
        }

        // (Re)lê índices das camadas Mixamo e presença dos parâmetros
        // Hip* do controller ATUAL do Animator já resolvido. Chamado
        // na descoberta e no recheck tardio (controller atribuído/
        // trocado depois). Camada que aparece invalida a semeadura
        // do crossfade: a fase nasce dos pesos reais, sem snap.
        private void RefreshLayerIndices(PlayerEntry entry)
        {
            Animator animator = entry.Animator;
            if (animator == null) return;
            bool controllerChanged =
                animator.runtimeAnimatorController
                    != entry.LastController;
            entry.LastController =
                animator.runtimeAnimatorController;
            // UpperBody que sumiu vira -1: manter o índice velho
            // escreveria o peso do crossfade/interino numa camada
            // qualquer do controller novo.
            int upper = animator.GetLayerIndex(UpperBodyLayerName);
            bool upperChanged = upper != entry.UpperBodyLayer;
            if (upperChanged)
            {
                entry.UpperBodyLayer = upper;
                entry.CrossfadeSeeded = false;
            }
            int hip = animator.GetLayerIndex(UpperBodyHipLayerName);
            bool hipChanged = hip != entry.HipLayer;
            if (hipChanged)
            {
                entry.HipLayer = hip;
                entry.CrossfadeSeeded = false;
            }
            // Validação é latch por controller+índice: troca de
            // controller (mesmo com índices iguais, o grafo pode
            // ser outro) ou de índice reseta e exige sonda nova;
            // já validada, passar por HipEmpty desarmado NÃO
            // desvalida (senão o recheck por Punch/param faltando
            // derrubaria o caminho Mixamo no meio do punho).
            if (controllerChanged || hipChanged)
            {
                entry.HipLayerHasStates = false;
                entry.LoggedHipLayerEmpty = false;
                entry.HipLayerUnvalidatedSince = -1f;
                entry.CrossfadeSeeded = false;
                // Grafo novo pode ter os clipes: supressões do
                // watchdog não herdam p/ outro controller/índice.
                entry.SuppressHipFire = false;
                entry.SuppressHipReload = false;
                entry.SuppressHipCrouch = false;
                entry.SuppressHipPistol = false;
                entry.HipBadStateHash = 0;
                entry.HipBadStateSeconds = 0f;
                ResetHipReloadMissing(entry);
            }
            bool hipValidatedNow = false;
            // Rollback não sonda nem loga: validar/logar
            // "interina desligada" com MixamoHipEnabled=false
            // era falso (UseMixamoHip segue false e a interina
            // manda) e o aviso de camada vazia pedia rerun do
            // setup num build que nem usa a camada.
            if (MixamoHipEnabled && hip >= 0
                && !entry.HipLayerHasStates)
            {
                // Animator inativo não avalia nem transiciona:
                // não acumular janela do aviso enquanto ele não
                // pode sair do HipEmpty.
                if (!animator.isActiveAndEnabled)
                    entry.HipLayerUnvalidatedSince =
                        Time.unscaledTime;
                else if (entry.HipLayerUnvalidatedSince < 0f)
                    entry.HipLayerUnvalidatedSince =
                        Time.unscaledTime;
                // Sonda no refresh (descoberta, troca de
                // controller, recheck de 1 s enquanto não valida):
                // só estado de pose conhecido valida. Enquanto
                // isso a interina manda e limpa os bools Hip*, o
                // que leva uma camada íntegra do HipEmpty ao
                // HipCarry; a virada invalida a semeadura e o
                // crossfade nasce dos pesos reais, sem dip. Fora
                // de ordem (hip abaixo da UpperBody) nunca valida:
                // o crossfade vazaria na volta do ADS.
                if (hip > entry.UpperBodyLayer
                    && LayerHasKnownPoseState(animator, hip))
                {
                    entry.HipLayerHasStates = true;
                    hipValidatedNow = true;
                    entry.CrossfadeSeeded = false;
                    entry.LoggedHipLayerEmpty = false;
                    entry.HipLayerUnvalidatedSince = -1f;
                    Debug.Log("[HudMobile][HipPose] camada Mixamo " +
                        $"UpperBodyHip utilizável (índice {hip}, " +
                        "estado de pose sondado); pose interina " +
                        "desligada nesta instância.");
                }
                else if (!entry.LoggedHipLayerEmpty
                    && Time.unscaledTime
                        - entry.HipLayerUnvalidatedSince >= 2f)
                {
                    // Janela vencida sem estado de pose: SM vazia,
                    // só HipEmpty, SM errada ou camada fora de
                    // ordem. Aviso único por controller+índice;
                    // interina segue mandando (arma p/ a frente
                    // a 0,65, sem vazamento novo).
                    entry.LoggedHipLayerEmpty = true;
                    Debug.LogWarning("[HudMobile][HipPose] camada " +
                        "UpperBodyHip presente mas sem estado de " +
                        "pose sondável ou fora de ordem (SM " +
                        "vazia/só HipEmpty/abaixo da UpperBody?); " +
                        "pose interina mantida — rerodar " +
                        "MixamoUpperBodyHipSetup.");
                }
            }
            int punch = animator.GetLayerIndex(PunchLayerName);
            bool punchChanged = punch != entry.PunchLayer;
            bool layersChanged = controllerChanged || upperChanged
                || hipChanged || punchChanged || hipValidatedNow;
            entry.PunchLayer = punch;
            if (controllerChanged || punchChanged)
            {
                entry.SuppressPunch = false;
                entry.PunchBadSeconds = 0f;
                // Grafo/camada novos: um estado Punch que já
                // nasce ativo no controller trocado (default
                // errado, trigger latched da SM vazia anterior)
                // não é soco pedido — bloqueado até sair do
                // estado, igual a Animator substituído
                // (ResolveEntry) e a desligar o componente.
                // Sem isto, PunchBlocked=false herdado de fora
                // do estado deixava o soco velho ganhar peso
                // sozinho ao trocar o controller desarmado/vivo.
                entry.PunchBlocked = true;
            }
            // Duplicadas controladas: GetLayerIndex devolve só a
            // primeira de cada nome; qualquer outra camada
            // UpperBody/UpperBodyHip/PunchUpperBody é duplicada
            // do setup e entra na lista de zeragem
            // (ZeroDuplicateControlledLayers) — a segunda
            // UpperBody incluída, senão ela mascara hip/ADS/
            // soco a peso default 1 sem escritor nenhum.
            // Reconstruir só quando controller/índices mudam
            // (upperChanged incluído: sem ele, a lista velha
            // zeraria a UpperBody que virou a primeira num
            // grafo reordenado) — GetLayerName aloca string por
            // camada e o recheck de 1 s não pode pagar isso à
            // toa; controller trocado com os mesmos índices
            // também reconstrói (controllerChanged).
            if (controllerChanged || upperChanged || hipChanged
                || punchChanged)
            {
                entry.DuplicateControlledLayers.Clear();
                entry.LoggedDuplicateControlledLayer = false;
                for (int i = 0; i < animator.layerCount; i++)
                {
                    if (i == entry.UpperBodyLayer
                        || i == entry.HipLayer
                        || i == entry.PunchLayer)
                        continue;
                    string layerName = animator.GetLayerName(i);
                    if (layerName == UpperBodyLayerName
                        || layerName == UpperBodyHipLayerName
                        || layerName == PunchLayerName)
                        entry.DuplicateControlledLayers.Add(i);
                }
            }
            // animator.parameters aloca um array por leitura: só
            // reler a presença dos parâmetros quando o controller
            // ou alguma camada mudou, a camada acabou de validar
            // ou algum segue faltando (recheck de 1 s), não a
            // cada recheck enquanto faltar só a camada do soco.
            if (!layersChanged && HasAllHipParams(entry)
                && HasAllCoreParams(entry)
                && entry.HasPunchParam) return;
            // Um array só p/ as 13 leituras abaixo (cada
            // animator.parameters aloca o array inteiro).
            AnimatorControllerParameter[] parameters =
                animator.parameters;
            entry.HasIsAimingParam =
                HasParameter(parameters, s_IsAimingHash);
            entry.HasHipFiringParam =
                HasParameter(parameters, s_HipFiringHash);
            entry.HasHipUnarmedParam =
                HasParameter(parameters, s_HipUnarmedHash);
            entry.HasHipReloadingParam =
                HasParameter(parameters, s_HipReloadingHash);
            entry.HasHipPistolParam =
                HasParameter(parameters, s_HipPistolHash);
            entry.HasHipCrouchedParam =
                HasParameter(parameters, s_HipCrouchedHash);
            entry.HasIsReloadingParam =
                HasParameter(parameters, s_IsReloadingHash);
            entry.HasIsSwitchingWeaponParam =
                HasParameter(parameters, s_IsSwitchingWeaponHash);
            entry.HasIsCollidingParam =
                HasParameter(parameters, s_IsCollidingHash);
            entry.HasWeaponTypeParam = HasParameter(parameters,
                s_WeaponTypeHash,
                AnimatorControllerParameterType.Int);
            entry.HasStrafeXParam = HasParameter(parameters,
                s_StrafeXHash, AnimatorControllerParameterType.Float);
            entry.HasStrafeYParam = HasParameter(parameters,
                s_StrafeYHash, AnimatorControllerParameterType.Float);
            // Mesmo hash do estado Punch (mesma string "Punch"),
            // conferido como Trigger.
            entry.HasPunchParam = HasParameter(parameters,
                s_PunchStateHash,
                AnimatorControllerParameterType.Trigger);
        }

        // Presença E tipo: parâmetro com tipo errado (ex.
        // IsAiming Float, WeaponTypeID Bool) aceitaria o nome
        // mas SetBool/GetInteger/condição If não funcionariam
        // — tratar como ausente (gate fechado/interina) em vez
        // de fingir que existe.
        private static bool HasParameter(
            AnimatorControllerParameter[] parameters, int hash)
        {
            return HasParameter(parameters, hash,
                AnimatorControllerParameterType.Bool);
        }

        private static bool HasParameter(
            AnimatorControllerParameter[] parameters, int hash,
            AnimatorControllerParameterType type)
        {
            foreach (AnimatorControllerParameter parameter
                in parameters)
                if (parameter.nameHash == hash
                    && parameter.type == type)
                    return true;
            return false;
        }
    }
}
