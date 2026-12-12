using System;
using System.Globalization;
using System.Text;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.HealthInventory;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile
{
    /// <summary>
    /// FRENTE 8 (integração/testes, fase 2): suporte de verificação SOMENTE
    /// por linha de comando (como o -hudDemo da fase 1; sem argumento, este
    /// componente nem é criado e nada muda no jogo):
    ///
    ///   -hudTestState
    ///     Loga 2x/s uma linha [HudTestState] com posição/yaw do jogador
    ///     local, vida, slot selecionado, estado do HudInputBridge
    ///     (joystick/correr/agachar/atirar), mira (HUD e template), FOV da
    ///     câmera, altura do CharacterController e jogadores vivos/total.
    ///     É a prova em log de cada item, junto das capturas.
    ///   -hudTestAnim
    ///     Acrescenta à linha [HudTestState] (implica -hudTestState) o
    ///     segmento animV=1 somente leitura de MIXAMO-CAPTURA-ESTADO-
    ///     PLANO.md §2: por camada do Animator local (nome/peso real/
    ///     estado/nt/transição/clipe dominante + 2º do BlendTree),
    ///     parâmetros, arma e os campos nomeados das camadas Mixamo
    ///     (punchActive/punchCycle, hipLayerWeight/punchLayerWeight,
    ///     upperBodyHipState/punchUpperBodyState + próximos em
    ///     transição; "-" se a camada não existe) e as flags de
    ///     captura crouchActive/pistolInHand/reloadActive/jumpActive
    ///     (+jumpCycle/jumpVy; "-" sem a fonte real). Sem o argumento,
    ///     a linha sai byte-idêntica à de antes.
    ///   -hudTestDumpUi
    ///     Loga a cada 5 s os textos visíveis do Canvas do HUD
    ///     ([HudTestUi] "..." | "..."), para conferir ausência de
    ///     CONTROLES/INFORMAÇÃO/SENSIBILIDADE/VIBRAÇÃO/GRAVAÇÕES etc.
    ///   -hudTestDamage &lt;valor&gt; &lt;atrasoSeg&gt; &lt;sourceClientId&gt;
    ///     Depois do spawn + atraso, aplica dano REAL no jogador local via
    ///     CoreStatsHandler.ModifyStat(Health, -valor, source, Damage) —
    ///     mesmo caminho de um tiro (ModifyStat é owner-only, por isso o
    ///     dano é aplicado na própria instância; a fonte é quem "atirou").
    ///     Usos: deixar a vida baixa p/ provar o kit médico e, no cliente,
    ///     gerar a eliminação real (StatDepleted -> Eliminated -> kill feed
    ///     + contador) atribuída ao host.
    ///   -hudTestClientServer
    ///     Só teste local Host+Client na mesma VM: força a topologia
    ///     ClientServer (a DistributedAuthority do template exige sessão
    ///     CMB/UGS) + transporte WebSocket em 127.0.0.1:7777. WebSocket é
    ///     TCP: o sandbox desta VM bloqueia UDP (mesmo loopback), então o
    ///     UTP em UDP nunca conecta — foi assim que o vídeo PvP
    ///     Host+Client anterior funcionou (build builds-shooter). Sem o
    ///     argumento, topologia/transporte do template ficam intactos.
    ///   -hudTestKillWhenDuo &lt;atrasoSeg&gt; &lt;sourceClientId&gt;
    ///     Quando houver 2 jogadores vivos com nome sincronizado, espera o
    ///     atraso e aplica dano letal no jogador local com a fonte indicada
    ///     (mesmo ModifyStat do -hudTestDamage). No duo: host usa
    ///     "20 1" (client elimina host).
    ///   -hudTestKillAfterOtherRespawn &lt;otherId&gt; &lt;atrasoSeg&gt; &lt;sourceClientId&gt;
    ///     Espera o outro jogador ser eliminado E respawnar (vivo de novo),
    ///     espera o atraso e aplica dano letal local com a fonte indicada.
    ///     No duo: client usa "0 15 0" (host elimina client, depois).
    ///   -hudTestCustomize3
    ///     Sequência Cancelar/Restaurar: abre, arrasta/redimensiona,
    ///     cancela (reverte), reabre, Restaurar padrão (prévia) e salva.
    ///   -hudTestLayoutDump
    ///     Loga [HudTestLayout] offset/escala/alfa de joystick e fire-button
    ///     a cada 5 s (prova de persistência após reiniciar o player).
    ///   -hudTestScript "10:move=0,1,sprint=1;16:move=0,0,sprint=0"
    ///     Escreve no HudInputBridge nos tempos (segundos após o spawn)
    ///     indicados. Existe porque o mouse do XTest é UM ponteiro só e não
    ///     prova combinações multitoque (joystick+correr); os controles
    ///     individuais são provados com cliques/arrastos reais, e o combo
    ///     prova a integração com o template (velocidade maior correndo).
    ///     Chaves: move=x,y sprint=0/1 crouch=0/1 fire=0/1 look=dx,dy jump=1
    /// </summary>
    public class HudTestDriver : MonoBehaviour
    {
        private bool m_State;
        private bool m_Anim;
        private bool m_DumpUi;
        private float m_DamageAmount;
        private float m_DamageDelay;
        private ulong m_DamageSource;
        private bool m_HasDamage;
        private bool m_DamageDone;
        private float m_SpawnAt = -1f;
        private int m_CustomizeStep;
        private float m_NextStateLog;
        private float m_NextUiDump;
        private float m_NextLayoutDump;

        // Duo (abate Host+Client): dano letal orientado a evento, para a
        // ordem client->host e depois host->client não depender do tempo
        // de boot de cada processo sob llvmpipe.
        private bool m_KillWhenDuo;
        private float m_KillWhenDuoDelay;
        private ulong m_KillWhenDuoSource;
        private float m_DuoReadyAt = -1f;
        private bool m_KillAfterRespawn;
        private ulong m_KillAfterRespawnOther;
        private float m_KillAfterRespawnDelay;
        private ulong m_KillAfterRespawnSource;
        private int m_OtherRespawnPhase; // 0 vivo, 1 eliminado, 2 respawnou
        private float m_OtherRespawnedAt = -1f;
        private bool m_DuoKillDone;

        private readonly System.Collections.Generic.List<(float at, string body)> m_Script =
            new System.Collections.Generic.List<(float, string)>();
        private int m_ScriptIndex;

        public static bool Requested =>
            HasArg("-hudTestState") || HasArg("-hudTestAnim")
            || HasArg("-hudTestDumpUi") || HasArg("-hudTestDamage")
            || HasArg("-hudTestScript") || HasArg("-hudTestFast")
            || HasArg("-hudTestCustomize") || HasArg("-hudTestTouchSeq")
            || HasArg("-hudTestCustomize2") || HasArg("-hudTestClientServer")
            || HasArg("-hudTestKillWhenDuo") || HasArg("-hudTestKillAfterOtherRespawn")
            || HasArg("-hudTestWebSocket")
            || HasArg("-hudTestCustomize3") || HasArg("-hudTestLayoutDump")
            || HasArg("-hudTestWeaponSeq") || HasArg("-hudTestCustomizeFase3");

        private static bool HasArg(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (a == name) return true;
            return false;
        }

        private void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-hudTestState") m_State = true;
                // Segmento anim mora na linha [HudTestState]: pedir o
                // segmento implica logar a linha (senão o argumento
                // sozinho não produziria prova nenhuma).
                else if (args[i] == "-hudTestAnim") { m_Anim = true; m_State = true; }
                else if (args[i] == "-hudTestDumpUi") m_DumpUi = true;
                else if (args[i] == "-hudTestDamage" && i + 3 < args.Length)
                {
                    m_HasDamage = true;
                    float.TryParse(args[i + 1], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out m_DamageAmount);
                    float.TryParse(args[i + 2], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out m_DamageDelay);
                    ulong.TryParse(args[i + 3], out m_DamageSource);
                }
                else if (args[i] == "-hudTestKillWhenDuo" && i + 2 < args.Length)
                {
                    m_KillWhenDuo = true;
                    float.TryParse(args[i + 1], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out m_KillWhenDuoDelay);
                    ulong.TryParse(args[i + 2], out m_KillWhenDuoSource);
                }
                else if (args[i] == "-hudTestKillAfterOtherRespawn" && i + 3 < args.Length)
                {
                    m_KillAfterRespawn = true;
                    ulong.TryParse(args[i + 1], out m_KillAfterRespawnOther);
                    float.TryParse(args[i + 2], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out m_KillAfterRespawnDelay);
                    ulong.TryParse(args[i + 3], out m_KillAfterRespawnSource);
                }
                else if (args[i] == "-hudTestScript" && i + 1 < args.Length)
                {
                    foreach (var step in args[i + 1].Split(';'))
                    {
                        int colon = step.IndexOf(':');
                        if (colon <= 0) continue;
                        if (float.TryParse(step.Substring(0, colon), NumberStyles.Float,
                                CultureInfo.InvariantCulture, out float at))
                            m_Script.Add((at, step.Substring(colon + 1)));
                    }
                    m_Script.Sort((a, b) => a.at.CompareTo(b.at));
                }
            }
            if (HasArg("-hudTestClientServer"))
            {
                // Só teste local Host+Client na mesma VM: a topologia
                // DistributedAuthority do template exige sessão CMB/UGS,
                // indisponível aqui (Start Client não conecta). Força
                // ClientServer + transporte WebSocket (TCP) em
                // 127.0.0.1:7777 antes do Start: o sandbox bloqueia UDP
                // mesmo em loopback, e foi com WebSocket que o vídeo PvP
                // Host+Client anterior funcionou nesta VM. Sem este
                // argumento nada muda no jogo (template intacto).
                var nm = Unity.Netcode.NetworkManager.Singleton;
                if (nm != null)
                {
                    nm.NetworkConfig.NetworkTopology =
                        Unity.Netcode.NetworkTopologyTypes.ClientServer;
                    if (nm.NetworkConfig.NetworkTransport is
                        Unity.Netcode.Transports.UTP.UnityTransport utp)
                    {
                        utp.UseWebSockets = true;
                        utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
                    }
                    Debug.Log("[HudTest] topologia ClientServer local + " +
                              "WebSocket 127.0.0.1:7777 (só teste duo)");
                }
                else
                {
                    Debug.LogWarning("[HudTest] NetworkManager.Singleton null " +
                                     "no Awake; ClientServer/WebSocket não aplicados");
                }
            }
            if (HasArg("-hudTestWebSocket"))
            {
                // Só teste local Host+Client: troca SÓ o transporte para
                // WebSocket (TCP 127.0.0.1:7777, path "/"), mantendo a
                // topologia DistributedAuthority do template. O sandbox
                // bloqueia UDP; forçar ClientServer (argumento acima)
                // estabelecia o TCP mas o handshake NGO nunca completava
                // (cliente preso em Connecting, depois Failed) — o caminho
                // do vídeo PvP anterior era WebSocket no template.
                var nm = Unity.Netcode.NetworkManager.Singleton;
                if (nm != null && nm.NetworkConfig.NetworkTransport is
                        Unity.Netcode.Transports.UTP.UnityTransport utp)
                {
                    utp.UseWebSockets = true;
                    utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
                    utp.ConnectionData.WebSocketPath = "/";
                    // Dois players sob llvmpipe rodam a poucos FPS: os
                    // timeouts padrão do UTP (heartbeat 500 ms, connect
                    // 1000 ms) estouram entre frames e o handshake morre
                    // com o TCP já estabelecido (Recv-Q parado, cliente em
                    // Connecting -> Failed). Só no teste local.
                    utp.HeartbeatTimeoutMS = 10000;
                    utp.ConnectTimeoutMS = 10000;
                    utp.MaxConnectAttempts = 60;
                    utp.DisconnectTimeoutMS = 60000;
                    nm.NetworkConfig.ClientConnectionBufferTimeout = 60;
                    nm.NetworkConfig.SpawnTimeout = 60f;
                    nm.NetworkConfig.LoadSceneTimeOut = 300;
                    Debug.Log("[HudTest] transporte WebSocket 127.0.0.1:7777 " +
                              $"topologia={nm.NetworkConfig.NetworkTopology} " +
                              "(só teste duo)");
                }
                else
                {
                    Debug.LogWarning("[HudTest] NetworkManager/transporte " +
                                     "indisponível; WebSocket não aplicado");
                }
            }
            if (HasArg("-hudTestFast"))
            {
                // Só captura sob Xvfb/llvmpipe: sem isto o player roda a
                // ~0,5 FPS em 1672x941 e cliques caem entre frames.
                QualitySettings.shadows = ShadowQuality.Disable;
                QualitySettings.antiAliasing = 0;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 30;
                ScalableBufferManager.ResizeBuffers(0.6f, 0.6f);
                Debug.Log("[HudTest] modo rápido de captura (sem sombras/AA, buffer 0,6)");
                DisableSsaoForCapture();
            }
            Debug.Log($"[HudTest] driver ativo state={m_State} dumpUi={m_DumpUi} " +
                      $"damage={(m_HasDamage ? m_DamageAmount.ToString(CultureInfo.InvariantCulture) : "-")} " +
                      $"delay={m_DamageDelay} source={m_DamageSource}");
        }

        // Só captura Linux (-hudTestFast): o player Standalone usa a
        // qualidade PC (PC_Renderer com SSAO ativo), mas os recursos do
        // SSAO são stripados deste build — exceção de RenderGraph a cada
        // frame e NADA do 3D renderiza (só skybox/HUD; visto nas capturas
        // gameplay de 2026-12-11). No Android a qualidade é Mobile
        // (Mobile_Renderer sem SSAO), então o jogo real não passa por
        // aqui. Desliga a feature por reflexão (sem referência nova de
        // asmdef) só neste modo de teste; sem o argumento, nada muda.
        private static void DisableSsaoForCapture()
        {
            try
            {
                var pipeline = UnityEngine.Rendering.GraphicsSettings
                    .currentRenderPipeline;
                if (pipeline == null) return;
                var getRenderer = pipeline.GetType().GetMethod("GetRenderer",
                    new[] { typeof(int) });
                var renderer = getRenderer?.Invoke(pipeline, new object[] { 0 });
                var features = renderer?.GetType()
                    .GetProperty("rendererFeatures")?.GetValue(renderer)
                    as System.Collections.IEnumerable;
                if (features == null)
                {
                    Debug.LogWarning("[HudTest] SSAO: rendererFeatures " +
                                     "não encontrado; 3D pode não renderizar");
                    return;
                }
                foreach (var feature in features)
                {
                    if (feature == null
                        || feature.GetType().Name != "ScreenSpaceAmbientOcclusion")
                        continue;
                    feature.GetType().GetMethod("SetActive",
                        new[] { typeof(bool) })
                        ?.Invoke(feature, new object[] { false });
                    Debug.Log("[HudTest] SSAO desligado só p/ captura " +
                              "(recursos stripados no player Linux)");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[HudTest] SSAO: falha ao desligar: {e.Message}");
            }
        }

        private void Update()
        {
            var player = HudLocalPlayer.Object;
            if (player != null && m_SpawnAt < 0f)
            {
                m_SpawnAt = Time.unscaledTime;
                Debug.Log($"[HudTest] jogador local spawnou em t={AnimF1(m_SpawnAt)}");
            }

            if (m_HasDamage && !m_DamageDone && m_SpawnAt >= 0f
                && Time.unscaledTime >= m_SpawnAt + m_DamageDelay)
            {
                var stats = HudLocalPlayer.Stats;
                if (stats != null)
                {
                    stats.ModifyStat(StatKeys.Health, -m_DamageAmount,
                        m_DamageSource, ModificationSource.Damage);
                    m_DamageDone = true;
                    HudLocalPlayer.GetHealth(out float hp, out float max);
                    Debug.Log($"[HudTest] dano aplicado valor={m_DamageAmount} " +
                              $"source={m_DamageSource} hp={hp:0}/{max:0}");
                }
            }

            if ((m_KillWhenDuo || m_KillAfterRespawn) && !m_DuoKillDone
                && m_SpawnAt >= 0f)
                RunDuoKill();

            if (HasArg("-hudTestCustomize") && m_SpawnAt >= 0f)
            {
                float since = Time.unscaledTime - m_SpawnAt;
                if (m_CustomizeStep == 0 && since >= 20f)
                {
                    m_CustomizeStep = 1;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Open();
                    var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                    if (c != null) c.SelectElement("joystick");
                    Debug.Log("[HudTestCustomize] passo=aberta");
                }
                else if (m_CustomizeStep == 1 && since >= 48f)
                {
                    m_CustomizeStep = 2;
                    var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                    if (c != null)
                    {
                        c.DragElementBy("joystick", new Vector2(160f, 120f));
                        c.SetElementScale("fire-button", 1.4f);
                        c.SelectElement("joystick");
                    }
                    Debug.Log("[HudTestCustomize] passo=editada");
                }
                else if (m_CustomizeStep == 2 && since >= 76f)
                {
                    m_CustomizeStep = 3;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: true);
                    Debug.Log("[HudTestCustomize] passo=salva");
                }
                else if (m_CustomizeStep == 3 && since >= 104f)
                {
                    m_CustomizeStep = 4;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Open();
                    var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                    if (c != null) c.SelectElement("joystick");
                    Debug.Log("[HudTestCustomize] passo=reaberta");
                }
            }

            if (HasArg("-hudTestCustomize2") && m_SpawnAt >= 0f)
            {
                float since = Time.unscaledTime - m_SpawnAt;
                var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                if (m_CustomizeStep == 0 && since >= 20f && c != null)
                {
                    m_CustomizeStep = 1;
                    c.Open();
                    c.SelectElement("joystick");
                    c.SetElementAlpha("joystick", 0.35f);
                    // Selecionado com tamanho !=100% e opacidade parcial:
                    // preenchimento dos seekbars visível na captura.
                    c.SetElementScale("joystick", 1.3f);
                    c.SetElementScale("fire-button", 1.4f);
                    Debug.Log("[HudTestCustomize2] passo=transparencia");
                }
                else if (m_CustomizeStep == 1 && since >= 48f && c != null)
                {
                    m_CustomizeStep = 2;
                    c.SetPanelMinimized(true);
                    c.DragElementBy("joystick", new Vector2(686f, 650f));
                    Debug.Log("[HudTestCustomize2] passo=minimizado");
                }
                else if (m_CustomizeStep == 2 && since >= 76f && c != null)
                {
                    m_CustomizeStep = 3;
                    c.SetPanelMinimized(false);
                    c.SelectElement("joystick");
                    Debug.Log("[HudTestCustomize2] passo=reaberto");
                }
                else if (m_CustomizeStep == 3 && since >= 104f && c != null)
                {
                    m_CustomizeStep = 4;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: true);
                    Debug.Log("[HudTestCustomize2] passo=salva");
                }
            }

            if (HasArg("-hudTestCustomize3") && m_SpawnAt >= 0f)
            {
                // Cancelar/Restaurar: parte de um layout já salvo (o da
                // sequência -hudTestCustomize, mesmo HOME), edita e cancela
                // (volta ao salvo), reabre, Restaurar padrão (prévia) e
                // salva o padrão. Passos espaçados p/ captura sob llvmpipe.
                float since = Time.unscaledTime - m_SpawnAt;
                var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                if (m_CustomizeStep == 0 && since >= 20f && c != null)
                {
                    m_CustomizeStep = 1;
                    c.Open();
                    c.DragElementBy("joystick", new Vector2(-220f, -160f));
                    c.SetElementScale("fire-button", 0.7f);
                    c.SelectElement("joystick");
                    Debug.Log("[HudTestCustomize3] passo=editada-antes-cancelar");
                }
                else if (m_CustomizeStep == 1 && since >= 48f && c != null)
                {
                    m_CustomizeStep = 2;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: false);
                    Debug.Log("[HudTestCustomize3] passo=cancelada");
                }
                else if (m_CustomizeStep == 2 && since >= 76f && c != null)
                {
                    m_CustomizeStep = 3;
                    c.Open();
                    c.RestoreDefaultsPreview();
                    c.SelectElement("joystick");
                    Debug.Log("[HudTestCustomize3] passo=restaurar-preview");
                }
                else if (m_CustomizeStep == 3 && since >= 104f && c != null)
                {
                    m_CustomizeStep = 4;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: true);
                    Debug.Log("[HudTestCustomize3] passo=restaurada-salva");
                }
            }

            if (HasArg("-hudTestCustomizeFase3") && m_SpawnAt >= 0f)
            {
                // Personalização no layout novo: "Armas" (weapon-row)
                // arrastar/redimensionar/opacidade, salvar; minimizar e
                // arrastar "Mochila" (backpack-button), reabrir pelo ícone;
                // Restaurar padrão volta ao layout novo e salva.
                float since = Time.unscaledTime - m_SpawnAt;
                var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
                if (m_CustomizeStep == 0 && since >= 20f && c != null)
                {
                    m_CustomizeStep = 1;
                    c.Open();
                    c.SelectElement("weapon-row");
                    Debug.Log("[HudTestCustomizeFase3] passo=aberta");
                }
                else if (m_CustomizeStep == 1 && since >= 48f && c != null)
                {
                    m_CustomizeStep = 2;
                    c.DragElementBy("weapon-row", new Vector2(-180f, 90f));
                    c.SetElementScale("weapon-row", 1.2f);
                    c.SetElementAlpha("weapon-row", 0.5f);
                    c.SelectElement("weapon-row");
                    Debug.Log("[HudTestCustomizeFase3] passo=armas-editada");
                }
                else if (m_CustomizeStep == 2 && since >= 76f && c != null)
                {
                    m_CustomizeStep = 3;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: true);
                    Debug.Log("[HudTestCustomizeFase3] passo=salva");
                }
                else if (m_CustomizeStep == 3 && since >= 104f && c != null)
                {
                    m_CustomizeStep = 4;
                    c.Open();
                    c.SetPanelMinimized(true);
                    c.DragElementBy("backpack-button", new Vector2(160f, 60f));
                    c.SelectElement("backpack-button");
                    Debug.Log("[HudTestCustomizeFase3] passo=minimizado-mochila");
                }
                else if (m_CustomizeStep == 4 && since >= 132f && c != null)
                {
                    m_CustomizeStep = 5;
                    c.SetPanelMinimized(false);
                    c.SelectElement("backpack-button");
                    Debug.Log("[HudTestCustomizeFase3] passo=reaberto");
                }
                else if (m_CustomizeStep == 5 && since >= 160f && c != null)
                {
                    m_CustomizeStep = 6;
                    c.RestoreDefaultsPreview();
                    c.SelectElement("weapon-row");
                    Debug.Log("[HudTestCustomizeFase3] passo=restaurar-preview");
                }
                else if (m_CustomizeStep == 6 && since >= 188f && c != null)
                {
                    m_CustomizeStep = 7;
                    Origem.HudMobile.Customize.HudCustomizeScreen.Close(save: true);
                    Debug.Log("[HudTestCustomizeFase3] passo=restaurado");
                }
            }

            if (HasArg("-hudTestTouchSeq") && m_SpawnAt >= 0f)
                RunTouchSeq(Time.unscaledTime - m_SpawnAt, TouchSeq, "HudTestTouch");
            if (HasArg("-hudTestWeaponSeq") && m_SpawnAt >= 0f)
                RunTouchSeq(Time.unscaledTime - m_SpawnAt, WeaponSeq, "HudTestWeapon");

            while (m_SpawnAt >= 0f && m_ScriptIndex < m_Script.Count
                   && Time.unscaledTime >= m_SpawnAt + m_Script[m_ScriptIndex].at)
            {
                ApplyScriptStep(m_Script[m_ScriptIndex].body);
                m_ScriptIndex++;
            }

            if (HasArg("-hudTestFast"))
            {
                // O template trava o cursor no gameplay (mouse look); no
                // celular o toque não tem cursor. Sem destravar, o ponteiro
                // do XTest fica preso no centro e nenhum controle recebe
                // clique — só para captura/teste.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                HudInputBridge.SuppressDeviceLook = true;
            }

            // punchCycle conta bordas de entrada no estado Punch a
            // cada frame (o log é 2x/s e o soco dura ~0,6 s: contar
            // só no log perderia socos entre linhas). Só leitura do
            // Animator, só com -hudTestAnim; sem o argumento, nada.
            if (m_Anim)
            {
                TrackPunchCycle(player);
                TrackJumpCycle(player);
            }

            if (m_State && Time.unscaledTime >= m_NextStateLog)
            {
                m_NextStateLog = Time.unscaledTime + 0.5f;
                LogState(player);
            }
            if (m_DumpUi && Time.unscaledTime >= m_NextUiDump)
            {
                m_NextUiDump = Time.unscaledTime + 5f;
                DumpUi();
            }
            if (HasArg("-hudTestLayoutDump")
                && Time.unscaledTime >= m_NextLayoutDump)
            {
                m_NextLayoutDump = Time.unscaledTime + 5f;
                DumpLayout();
            }
        }

        // Sequência de toques sintéticos (Touchscreen virtual do
        // InputSystem): o mouse do XTest perde cliques neste player
        // (llvmpipe/FPS baixo + cursor do template); o toque virtual usa
        // o mesmo caminho uGUI do celular, inclusive multitoque.
        // Coordenadas de referência 1672x941 (y de cima).
        private UnityEngine.InputSystem.Touchscreen m_Touch;
        private int m_TouchStep;
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] TouchSeq =
        {
            (10f, "granada", 1, 918f, 832f, UnityEngine.InputSystem.TouchPhase.Began),
            (12f, "granada-fim", 1, 918f, 832f, UnityEngine.InputSystem.TouchPhase.Ended),
            (16f, "granada-atirar", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (22f, "granada-atirar-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (26f, "arma", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Began),
            (28f, "arma-fim", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Ended),
            (32f, "arma-atirar", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (38f, "arma-atirar-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (42f, "mira-on", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (44f, "mira-on-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (52f, "mira-off", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (54f, "mira-off-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (60f, "correr", 3, 1451f, 634f, UnityEngine.InputSystem.TouchPhase.Began),
            (66f, "correr-fim", 3, 1451f, 634f, UnityEngine.InputSystem.TouchPhase.Ended),
            (70f, "agachar", 1, 1368f, 819f, UnityEngine.InputSystem.TouchPhase.Began),
            (72f, "agachar-fim", 1, 1368f, 819f, UnityEngine.InputSystem.TouchPhase.Ended),
            (80f, "levantar", 1, 1368f, 819f, UnityEngine.InputSystem.TouchPhase.Began),
            (82f, "levantar-fim", 1, 1368f, 819f, UnityEngine.InputSystem.TouchPhase.Ended),
        };

        // Roteiro da frente arma (medidor/seletor): toques reais no SlotArma
        // (1034,879), medidor (978,791), opções do seletor (centros x=638/
        // 762/886/1010, y=699 na referência) e botão atirar (1507,787).
        // id=0 é só marcador de captura. Ordem do loadout: Rifle, Pistola,
        // Escopeta, Lança-granadas.
        // Fase 4: card de armas (principal grande + 2 secundárias +
        // punho) — coordenadas da referência 1672x941. Base aos 150s:
        // loadout só spawna ~50s após o jogador sob llvmpipe.
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] WeaponSeq =
        {
            (150f, "base-card", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (166f, "mirar", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (168f, "mirar-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (176f, "mira-unica-on", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (192f, "atirar-rifle", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (212f, "atirar-rifle-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (220f, "municao-caiu", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (236f, "tocar-card", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Began),
            (238f, "tocar-card-fim", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Ended),
            (240f, "recarregando", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (256f, "recarregou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (272f, "mirar-off", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (274f, "mirar-off-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (282f, "mira-unica-off", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (298f, "sec0-escopeta", 1, 1345f, 200f, UnityEngine.InputSystem.TouchPhase.Began),
            (300f, "sec0-escopeta-fim", 1, 1345f, 200f, UnityEngine.InputSystem.TouchPhase.Ended),
            (308f, "troca-escopeta", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (324f, "sec1-pistola", 1, 1468f, 200f, UnityEngine.InputSystem.TouchPhase.Began),
            (326f, "sec1-pistola-fim", 1, 1468f, 200f, UnityEngine.InputSystem.TouchPhase.Ended),
            (334f, "troca-pistola", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (350f, "punho", 1, 1591f, 200f, UnityEngine.InputSystem.TouchPhase.Began),
            (352f, "punho-fim", 1, 1591f, 200f, UnityEngine.InputSystem.TouchPhase.Ended),
            (360f, "desarmado", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (376f, "mirar-desarmado", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (378f, "mirar-desarmado-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (384f, "atirar-desarmado", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (394f, "atirar-desarmado-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (400f, "desarmado-atira-nada", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (416f, "rearmar-card", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Began),
            (418f, "rearmar-card-fim", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Ended),
            (426f, "rearmado", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (442f, "abrir-mochila", 1, 51f, 523f, UnityEngine.InputSystem.TouchPhase.Began),
            (444f, "abrir-mochila-fim", 1, 51f, 523f, UnityEngine.InputSystem.TouchPhase.Ended),
            (452f, "mochila-padrao", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (468f, "arrastar-guardada", 1, 386f, 461f, UnityEngine.InputSystem.TouchPhase.Began),
            (472f, "arrastar-guardada-m1", 1, 386f, 382f, UnityEngine.InputSystem.TouchPhase.Moved),
            (476f, "arrastar-guardada-m2", 1, 386f, 303f, UnityEngine.InputSystem.TouchPhase.Moved),
            (480f, "arrastar-guardada-m3", 1, 386f, 224f, UnityEngine.InputSystem.TouchPhase.Moved),
            (484f, "arrastar-guardada-m4", 1, 386f, 146f, UnityEngine.InputSystem.TouchPhase.Moved),
            (488f, "arrastar-guardada-soltar", 1, 386f, 146f, UnityEngine.InputSystem.TouchPhase.Ended),
            (496f, "mochila-guardada-equipada", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (512f, "fechar-mochila", 1, 1120f, 430f, UnityEngine.InputSystem.TouchPhase.Began),
            (514f, "fechar-mochila-fim", 1, 1120f, 430f, UnityEngine.InputSystem.TouchPhase.Ended),
            (522f, "punho2", 1, 1591f, 200f, UnityEngine.InputSystem.TouchPhase.Began),
            (524f, "punho2-fim", 1, 1591f, 200f, UnityEngine.InputSystem.TouchPhase.Ended),
            (532f, "abrir-mochila2", 1, 51f, 523f, UnityEngine.InputSystem.TouchPhase.Began),
            (534f, "abrir-mochila2-fim", 1, 51f, 523f, UnityEngine.InputSystem.TouchPhase.Ended),
            (542f, "mochila-punho", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
        };

        // Abate do duo orientado a evento (ver doc da classe). O dano é o
        // mesmo ModifyStat que o ShooterHitProcessor chama num tiro real
        // (owner-only, por isso aplicado na vítima com a fonte do outro
        // jogador); eliminação, kill feed e contador são os do template/HUD.
        private void RunDuoKill()
        {
            var states = FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None);
            if (m_KillWhenDuo)
            {
                // O nome do client não replica p/ o host nesta topologia
                // local (fica "?"); basta 2 vivos — o kill feed resolve
                // os nomes localmente em cada cliente.
                int aliveNamed = 0;
                foreach (var s in states)
                    if (s.IsActive)
                        aliveNamed++;
                if (aliveNamed >= 2 && m_DuoReadyAt < 0f)
                {
                    m_DuoReadyAt = Time.unscaledTime;
                    Debug.Log($"[HudTestDuo] duo vivo com nomes; dano letal " +
                              $"local em {m_KillWhenDuoDelay:0}s source={m_KillWhenDuoSource}");
                }
                if (m_DuoReadyAt >= 0f
                    && Time.unscaledTime >= m_DuoReadyAt + m_KillWhenDuoDelay)
                    ApplyLethal(m_KillWhenDuoSource, "kill-when-duo");
                return;
            }

            // KillAfterOtherRespawn: eliminado -> vivo de novo -> atraso.
            foreach (var s in states)
            {
                if (s.OwnerClientId != m_KillAfterRespawnOther) continue;
                if (m_OtherRespawnPhase == 0 && !s.IsActive)
                {
                    m_OtherRespawnPhase = 1;
                    Debug.Log($"[HudTestDuo] outro ({m_KillAfterRespawnOther}) " +
                              "eliminado; aguardando respawn");
                }
                else if (m_OtherRespawnPhase == 1 && s.IsActive)
                {
                    m_OtherRespawnPhase = 2;
                    m_OtherRespawnedAt = Time.unscaledTime;
                    Debug.Log($"[HudTestDuo] outro ({m_KillAfterRespawnOther}) " +
                              $"respawnou; dano letal local em " +
                              $"{m_KillAfterRespawnDelay:0}s source={m_KillAfterRespawnSource}");
                }
            }
            if (m_OtherRespawnPhase == 2
                && Time.unscaledTime >= m_OtherRespawnedAt + m_KillAfterRespawnDelay)
                ApplyLethal(m_KillAfterRespawnSource, "kill-after-other-respawn");
        }

        private void ApplyLethal(ulong source, string why)
        {
            var stats = HudLocalPlayer.Stats;
            if (stats == null) return;
            stats.ModifyStat(StatKeys.Health, -999f, source,
                ModificationSource.Damage);
            m_DuoKillDone = true;
            HudLocalPlayer.GetHealth(out float hp, out float max);
            var nm = Unity.Netcode.NetworkManager.Singleton;
            Debug.Log($"[HudTestDuo] dano letal aplicado ({why}) " +
                      $"localId={(nm != null ? nm.LocalClientId.ToString() : "?")} " +
                      $"source={source} hp={hp:0}/{max:0}");
        }

        private void DumpLayout()
        {
            var c = Origem.HudMobile.Customize.HudCustomizeScreen.Controller;
            if (c == null)
            {
                Debug.Log("[HudTestLayout] controlador ainda não construído");
                return;
            }
            var sb = new StringBuilder("[HudTestLayout]");
            foreach (var id in new[] { "joystick", "fire-button" })
            {
                if (c.TryGetLayout(id, out var layout))
                    sb.Append($" {id}=offset({AnimF0(layout.Offset.x)},{AnimF0(layout.Offset.y)})" +
                              $" escala={AnimF2(layout.Scale)} alfa={AnimF2(layout.Alpha)}");
                else
                    sb.Append($" {id}=?");
            }
            Debug.Log(sb.ToString());
        }

        private void RunTouchSeq(float since,
            (float at, string label, int id, float x, float y,
             UnityEngine.InputSystem.TouchPhase phase)[] seq, string tag)
        {
            if (m_Touch == null)
            {
                m_Touch = UnityEngine.InputSystem.Touchscreen.current
                    ?? UnityEngine.InputSystem.InputSystem.AddDevice<
                        UnityEngine.InputSystem.Touchscreen>();
                Debug.Log("[HudTestTouch] touchscreen virtual pronto");
            }
            while (m_TouchStep < seq.Length && since >= seq[m_TouchStep].at)
            {
                var step = seq[m_TouchStep++];
                var pos = new Vector2(step.x / 1672f * Screen.width,
                    (1f - step.y / 941f) * Screen.height);
                var state = new UnityEngine.InputSystem.LowLevel.TouchState
                {
                    touchId = step.id,
                    position = pos,
                    phase = step.phase,
                    pressure = step.phase == UnityEngine.InputSystem.TouchPhase.Ended ? 0f : 1f,
                };
                if (step.id != 0)
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(m_Touch, state);
                Debug.Log($"[{tag}] {step.label} id={step.id} fase={step.phase}");
            }
        }

        private void ApplyScriptStep(string body)
        {
            Debug.Log($"[HudTest] script: {body}");
            foreach (var pair in body.Split(','))
            {
                // move/look têm vírgula interna (x,y): tratados antes do split
                // simples abaixo via prefixo; aqui só chaves escalares.
                var kv = pair.Split('=');
                if (kv.Length != 2) continue;
                switch (kv[0].Trim())
                {
                    case "sprint": HudInputBridge.SprintHeld = kv[1].Trim() == "1"; break;
                    case "crouch": HudInputBridge.CrouchToggled = kv[1].Trim() == "1"; break;
                    case "fire": HudInputBridge.FireHeld = kv[1].Trim() == "1"; break;
                    case "jump": if (kv[1].Trim() == "1") HudInputBridge.RaiseJumpPressed(); break;
                }
            }
            // move=x,y / look=dx,dy (valores com vírgula, fora do split acima)
            foreach (var key in new[] { "move=", "look=" })
            {
                int start = body.IndexOf(key, StringComparison.Ordinal);
                if (start < 0) continue;
                string rest = body.Substring(start + key.Length);
                var parts = rest.Split(',');
                if (parts.Length < 2) continue;
                if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(parts[1].Split(' ')[0], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out float y))
                {
                    if (key == "move=") HudInputBridge.Move = new Vector2(x, y);
                    else HudInputBridge.AddLookDelta(new Vector2(x, y));
                }
            }
        }

        // Mesh da arma realmente desenhável: algum MeshRenderer/
        // SkinnedMeshRenderer ligado e ativo na hierarquia dela.
        // activeInHierarchy do GO NÃO basta — punho/morte desligam
        // só os MeshRenderers (ComponentController) e a arma segue
        // filha/ativa com transform/ammo/estado congelados; e o
        // container guardado nasce SetActive(false). Flash/laser
        // (outros Renderer) ligados sem mesh não contam. Renderer
        // ligado/ativo também NÃO basta: sem mesh (MeshFilter sem
        // sharedMesh, SkinnedMeshRenderer sem sharedMesh, ou mesh
        // vazio — ex.: stripping/referência perdida no build) nada
        // é desenhado, mas o transform alinhado emitia
        // weaponVisible=True/weaponAlign~1/ammo/pistolInHand=True
        // numa foto sem arma. Exige mesh com vértices.
        private static bool WeaponMeshVisible(ModularWeapon weapon)
        {
            if (weapon == null) return false;
            foreach (var renderer in
                     weapon.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled
                    || !renderer.gameObject.activeInHierarchy)
                    continue;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    if (skinned.sharedMesh != null
                        && skinned.sharedMesh.vertexCount > 0)
                        return true;
                }
                else if (renderer is MeshRenderer)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null
                        && filter.sharedMesh.vertexCount > 0)
                        return true;
                }
            }
            return false;
        }

        private void LogState(GameObject player)
        {
            string pos = "-", yaw = "-", ctrlH = "-";
            // Jogador inativo (despawn/morte que só desativa): posição/
            // yaw/cápsula congelados não provam a foto — "-" nos três
            // (mesmo fail-closed das flags anim). AnimF*: NaN/Infinity
            // vira "-" em vez de literal que o parser leria ilegível.
            if (player != null && player.activeInHierarchy)
            {
                var p = player.transform.position;
                // Invariante: interpolação :0.00 em cultura pt-BR
                // sairia "(1,23,4,56,...)" e quebraria o parser.
                pos = $"({AnimF2(p.x)},{AnimF2(p.y)},{AnimF2(p.z)})";
                yaw = AnimF0(player.transform.eulerAngles.y);
                var cc = player.GetComponent<CharacterController>();
                if (cc != null && cc.enabled
                    && cc.gameObject.activeInHierarchy
                    && cc.height > 0f)
                    ctrlH = AnimF2(cc.height);
            }
            HudLocalPlayer.GetHealth(out float hp, out float max);
            // Fonte de stats VIVA p/ hp e stamina (mesma guarda dos
            // outros segmentos): statsConfig nulo desliga o handler
            // no Awake (enabled=false) e deixa m_RuntimeStats nulo;
            // religado à mão sem config, as definições seguem vazias.
            // Handler desligado/pré-spawn/sem dono congela hp e
            // stamina do spawn anterior — hp volta p/ 0/0 (sentinela
            // de desconhecido do GetHealth) e stamina p/ "-"
            // abaixo, nunca valor fantasma provando a foto.
            var stats = player != null && player.activeInHierarchy
                ? HudLocalPlayer.Stats : null;
            bool statsLive = stats != null && stats.enabled
                && stats.IsSpawned && stats.IsOwner
                && stats.gameObject.activeInHierarchy;
            // max não-positivo/não-finito = stat Health ausente ou
            // config quebrada: 0/0, não hp real sobre max inválido.
            if (!statsLive || !(max > 0f) || float.IsInfinity(max))
            {
                hp = 0f;
                max = 0f;
            }
            int alive = 0, total = 0;
            var playersSb = new StringBuilder();
            foreach (var s in FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None))
            {
                total++;
                // State desligado congela IsActive: não conta vivo
                // nem sai ":vivo" sobre fonte morta (fail-closed;
                // total/lista mantêm o jogador, só o vivo cai).
                bool stateAlive = s.enabled
                    && s.gameObject.activeInHierarchy && s.IsActive;
                if (stateAlive) alive++;
                if (playersSb.Length > 0) playersSb.Append(",");
                playersSb.Append(AnimU(s.OwnerClientId)).Append(":")
                    // Nome cru com espaço/"punchActive=True"/quebra de
                    // linha injetaria token duplicado (ou partiria a
                    // linha) no fim do [HudTestState]: sanitiza igual
                    // aos tokens anim (espaço->_, sem =[]/controle).
                    .Append(string.IsNullOrEmpty(s.PlayerName)
                        ? "?" : SanitizeAnimToken(s.PlayerName))
                    .Append(stateAlive ? ":vivo" : ":eliminado");
            }
            var nm = Unity.Netcode.NetworkManager.Singleton;
            // NetworkManager desligado/inativo congela IsHost/
            // IsClient/LocalClientId da sessão anterior: "sem-nm"
            // (sentinela já existente), nunca papel fantasma. Idem
            // sem sessão (!IsListening: menu/pré-Start/pós-shutdown
            // emitiam localId=0/host=False/client=False com cara de
            // sessão) e no shutdown gracioso em curso
            // (ShutdownInProgress: IsListening/host/client seguem
            // válidos por até ~5 s no host com clientes remotos,
            // mas o jogador já é ausência no Resolve do
            // HudLocalPlayer — papel True de sessão morrendo não
            // prova captura nenhuma).
            string net = nm == null || !nm.enabled
                    || !nm.gameObject.activeInHierarchy
                    || !nm.IsListening || nm.ShutdownInProgress ? "sem-nm"
                : $"localId={AnimU(nm.LocalClientId)} host={AnimBool(nm.IsHost)} " +
                  $"client={AnimBool(nm.IsClient)}";
            float fov = Camera.main != null ? Camera.main.fieldOfView : -1f;
            // Frente integração gameplay: yaw/pitch da câmera p/ provar em
            // log que arrastar o botão de tiro gira a câmera atirando (o
            // yaw do personagem pode não acompanhar 1:1 no FreeLook).
            // camPitch ASSINADO (-180..180): euler cru 350 = olhando p/
            // cima 10 graus, não pitch 350 (gate de recentrar compara
            // com 0 e o valor cru quebrava a comparação).
            string camYaw = "-", camPitch = "-";
            Vector3 camForward = Vector3.zero;
            string camPlayerDist = "-", camPlayerDot = "-";
            string centerHitDist = "-";
            if (Camera.main != null)
            {
                var camT = Camera.main.transform;
                var e = camT.eulerAngles;
                camForward = camT.forward;
                camYaw = AnimF1(e.y);
                float pitch = e.x > 180f ? e.x - 360f : e.x;
                camPitch = AnimF1(pitch);
                // Enquadramento: personagem à frente da câmera e a uma
                // distância plausível. Captura de "céu" (câmera colada
                // na parede/personagem fora do quadro) tinha gate verde
                // porque nada disto era exposto.
                if (player != null && player.activeInHierarchy)
                {
                    Vector3 toPlayer = player.transform.position
                        + Vector3.up * 1.2f - camT.position;
                    camPlayerDist = AnimF2(toPlayer.magnitude);
                    camPlayerDot = AnimF2(toPlayer.sqrMagnitude > 0.0001f
                        ? Vector3.Dot(camForward, toPlayer.normalized)
                        : 0f);
                }
                // Céu/horizonte aberto: raio pelo centro da tela sem
                // hit (ou hit longe demais) = não há cenário enquadrado.
                // Hit no PRÓPRIO corpo/arma não conta: o centro da
                // tela sobre o personagem (ou a arma erguida) dava
                // distância curta e o gate de cenário passava com a
                // foto no céu atrás dele. RaycastAll só no driver de
                // teste, 2x/s.
                float centerBest = -1f;
                foreach (var hit in Physics.RaycastAll(camT.position,
                             camForward, 200f, ~0,
                             QueryTriggerInteraction.Ignore))
                {
                    if (player != null
                        && hit.transform.IsChildOf(player.transform))
                        continue;
                    if (centerBest < 0f || hit.distance < centerBest)
                        centerBest = hit.distance;
                }
                centerHitDist = centerBest >= 0f
                    ? AnimF1(centerBest) : "-1";
            }
            string ammo = "-";
            ModularWeapon weaponRef = null;
            if (player != null)
            {
                var controller = player.GetComponentInChildren<WeaponController>(true);
                weaponRef = controller != null && controller.CurrentWeapon != null
                    ? controller.CurrentWeapon as ModularWeapon
                    : player.GetComponentInChildren<ModularWeapon>(true);
                // Arma detachada (morte/punho: volta ao container na
                // raiz, pode seguir ativa) ou de outro jogador não é
                // a arma deste corpo: ammo/weaponDir dela provariam a
                // foto com a arma errada. Não anula o weaponRef: o
                // segmento anim emite weaponVisible=False p/ ela
                // (prova do punho), em vez de "-" ausente.
                bool weaponOnPlayer = weaponRef != null
                    && weaponRef.transform.IsChildOf(player.transform);
                // Ammo só de arma VIVA e visível na mão: o fallback
                // GetComponentInChildren(true) acha arma guardada/
                // oculta (container inativo ou MeshRenderers
                // desligados no punho/morte, GO ainda filho e ativo)
                // e o ammo dela provaria a foto com a arma errada;
                // desligada/sem spawn/sem dono congela o handler.
                // Sem ela ammo="-" (sentinela já existente).
                if (weaponOnPlayer && weaponRef.enabled
                    && weaponRef.IsSpawned && weaponRef.IsOwner
                    && WeaponMeshVisible(weaponRef))
                {
                    try
                    {
                        weaponRef.GetAmmoInfo(out int cur, out int maxAmmo);
                        ammo = $"{AnimI(cur)}/{AnimI(maxAmmo)}";
                    }
                    catch (Exception) { ammo = "-"; }
                }
            }
            // Direção REAL da arma (auditoria 2026-12-11: capturas com a
            // arma apontando p/ baixo passaram em todos os gates, que só
            // viam equipped/ammo). weaponDir = forward do cano (muzzle);
            // weaponDotCam assinado expõe a convenção do eixo do modelo
            // (se o forward do muzzle apontar p/ trás, o dot fica ~-1
            // com a arma erguida) e weaponAlign = |dot| é o que o gate
            // usa: arma p/ baixo => align ~0; erguida na direção da
            // câmera => align ~1, qualquer que seja a convenção.
            string weaponDir = "-", weaponAlign = "-",
                   weaponDotCam = "-", muzzlePos = "-";
            // Mesh visível exigida: arma oculta (renderers
            // desligados/inativa) ainda filha do jogador mantém
            // transform alinhado e weaponAlign~1 provaria "arma
            // erguida" numa foto de punho/morte. Sem mesh, "-"
            // nos quatro (fail-closed).
            if (weaponRef != null && player != null
                && weaponRef.transform.IsChildOf(player.transform)
                && WeaponMeshVisible(weaponRef))
            {
                Transform muzzle = weaponRef.Muzzle != null
                    ? weaponRef.Muzzle : weaponRef.transform;
                // Eixo do cano é o +X local (Muzzle fica em
                // x=+0.746 no prefab do fuzil; idem nas outras
                // armas). muzzle.forward (+Z) é perpendicular ao
                // cano: com a arma erguida ele aponta p/ cima e o
                // align travava ~0.46, reprovando foto boa.
                Vector3 dir = muzzle.right.normalized;
                weaponDir = $"({AnimF2(dir.x)},{AnimF2(dir.y)},{AnimF2(dir.z)})";
                var mp = muzzle.position;
                muzzlePos = $"({AnimF2(mp.x)},{AnimF2(mp.y)},{AnimF2(mp.z)})";
                if (camForward != Vector3.zero)
                {
                    float dot = Vector3.Dot(dir, camForward);
                    weaponDotCam = AnimF2(dot);
                    weaponAlign = AnimF2(Mathf.Abs(dot));
                }
            }
            string qty = "-";
            var updater = FindFirstObjectByType<HealthInventoryUpdater>();
            // Updater desligado/sem jogador: quantidade congelada do
            // spawn anterior não prova nada — qty="-" (sentinela já
            // existente), equipped=-1 idem abaixo.
            if (updater != null && updater.enabled
                && player != null && player.activeInHierarchy)
                qty = $"{AnimI(updater.GetQuantity(0))},{AnimI(updater.GetQuantity(1))}," +
                      $"{AnimI(updater.GetQuantity(2))},{AnimI(updater.GetQuantity(3))}";
            var move = HudInputBridge.Move;
            string speed = "-", stamina = "-";
            bool sprinting = false;
            if (player != null && player.activeInHierarchy)
            {
                var movement = player.GetComponent<CoreMovement>();
                // CoreMovement desligado/pré-spawn/sem dono congela
                // CurrentSpeed/IsSprinting (Update owner-only): só
                // fonte viva emite speed/sprinting=True; sem ela
                // speed="-" e sprinting=False (bool da linha base é
                // True/False exato p/ o parser — False é o lado que
                // nunca prova corrida).
                if (movement != null && movement.enabled
                    && movement.IsSpawned && movement.IsOwner
                    && movement.gameObject.activeInHierarchy)
                {
                    speed = AnimF2(movement.CurrentSpeed);
                    sprinting = movement.IsSprinting;
                }
                // Stamina só de fonte viva DESTE jogador, revalidada
                // no ponto de leitura (statsLive foi calculado antes
                // de raycast/ammo/etc. nesta mesma linha): handler
                // desligado/pré-spawn/sem dono/inativo congela o
                // valor do spawn anterior, e handler de outro corpo
                // provaria a foto com o fôlego errado.
                // max>0 NÃO basta: GetMaxValue lê o dicionário de
                // definições (Awake/StatsConfig), não a NetworkList
                // — definição presente com entrada ausente/removida/
                // ainda não inserida na lista fazia o
                // GetCurrentValue devolver 0 fantasma + warning,
                // indistinguível de fôlego esgotado real (gate de
                // corrida/dreno lia prova falsa). E sem statsConfig
                // (handler religado à mão) a lista interna é nula e
                // a leitura lançaria NRE. Por isso a presença é
                // provada enumerando GetAllStats (só entradas reais
                // da lista com definição; lista nula lança aqui e
                // cai no catch): sem entrada "Stamina", stamina="-"
                // (sentinela já existente), nunca 0. Duplicata: a
                // PRIMEIRA entrada vence, igual ao FindStatIndex
                // que a lógica do jogo lê. Atual fora de [0,max]
                // (startingValue entra na lista sem clamp; NaN
                // reprova nas comparações) também é "-": valor
                // impossível não prova captura nenhuma. Try/catch
                // é a rede residual: exceção vira "-", nunca linha
                // [HudTestState] morta.
                if (statsLive && stats.enabled && stats.IsSpawned
                    && stats.IsOwner
                    && stats.gameObject.activeInHierarchy
                    && stats.transform.IsChildOf(player.transform))
                {
                    try
                    {
                        foreach (var stat in stats.GetAllStats())
                        {
                            if (stat.name != "Stamina") continue;
                            if (stat.max > 0f
                                && !float.IsInfinity(stat.max)
                                && stat.current >= 0f
                                && stat.current <= stat.max)
                                stamina = AnimF0(stat.current);
                            break;
                        }
                    }
                    catch (Exception) { stamina = "-"; }
                }
            }
            var weaponUpdater = FindFirstObjectByType<Origem.HudMobile.WeaponHud.WeaponHudUpdater>();
            int equipped = weaponUpdater != null && weaponUpdater.enabled
                && player != null && player.activeInHierarchy
                ? weaponUpdater.EquippedWeaponIndex : -1;
            // Estáticos de input/card sobrevivem a despawn (e os
            // defaults já nascem provando: SelectedSlot=SlotWeapon,
            // IsArmed=True, principal/secundárias padrão): sem
            // jogador local presente, slot/card/stored saem
            // sentinela — nunca o estado do spawn anterior nem o
            // default pré-spawn. Card/stored exigem também o
            // WeaponHudUpdater ligado (mesma fonte do equipped
            // acima): updater desligado/ausente congela o card e
            // equipped=-1 sozinho não impedia armed=True/
            // principal=N de provar a foto. Sentinelas preservam
            // tipo/aridade p/ o parser: slot/principal=-1 (fora
            // dos domínios 0..4 e 0..3, igual equipped),
            // sec=-1,-1, stored=[-1], armed=False. Morte NÃO
            // entra aqui de propósito: o objeto segue presente e
            // card/slot persistem/sincronizam na morte (DeathHud)
            // p/ o respawn — hp/alive da linha distinguem.
            bool playerLive = player != null && player.activeInHierarchy;
            bool cardLive = playerLive && weaponUpdater != null
                && weaponUpdater.enabled;
            int slot = playerLive ? HudInputBridge.SelectedSlot : -1;
            int cardPrincipal = cardLive
                ? Origem.HudMobile.WeaponHud.WeaponCardState.PrincipalIndex
                : -1;
            string cardSec = cardLive
                ? AnimIntList(Origem.HudMobile.WeaponHud.WeaponCardState
                    .SecondaryIndices)
                : "-1,-1";
            bool cardArmed = cardLive
                && Origem.HudMobile.WeaponHud.WeaponCardState.IsArmed;
            // Latches de input/mira idem, e um grau além: morte
            // não despawna (objeto ativo, HUD visível), então
            // move/sprint/crouch/fire/aimHud/aimTpl congelados
            // provariam corrida/tiro/mira de jogador morto se o
            // guarda que os reseta (ActionButtonsStateGuard)
            // estivesse ausente/desligado. Input só vale com
            // jogador presente E vivo; sem isso move=(0,0) e
            // False nos cinco (lado que nunca prova, igual
            // sprinting/obstructed/reloading).
            bool inputLive = playerLive && HudLocalPlayer.IsAlive;
            if (!inputLive) move = Vector2.zero;
            bool sprintHeld = inputLive && HudInputBridge.SprintHeld;
            bool crouchToggled = inputLive && HudInputBridge.CrouchToggled;
            bool fireHeld = inputLive && HudInputBridge.FireHeld;
            bool aimHud = inputLive
                && Origem.HudMobile.Crosshair.HudAimState.Aiming;
            bool aimTpl = inputLive && HudAimIntegrator.TemplateAiming;
            var aimCtl = player != null
                ? player.GetComponentInChildren<AimController>(true) : null;
            // IsSpawned+IsOwner como reloading/jump: pré-spawn ou
            // cópia sem dono congela IsWeaponObstructed e um True
            // velho provaria obstrução que a foto não mostra.
            bool obstructed = aimCtl != null && aimCtl.enabled
                && aimCtl.IsSpawned && aimCtl.IsOwner
                && aimCtl.gameObject.activeInHierarchy
                && aimCtl.IsWeaponObstructed;
            var wc = player != null
                ? player.GetComponentInChildren<WeaponController>(true) : null;
            // reloading (linha base) com a MESMA guarda do
            // reloadActive: controller/arma vivos, spawnados, do
            // dono, na hierarquia deste jogador — e GetCurrentState
            // sem WeaponStateManager resolvido lançaria AQUI, antes
            // do segmento anim, matando a linha inteira (a guarda
            // do reloadActive nunca era alcançada).
            bool reloading = false;
            if (wc != null && wc.enabled && wc.IsSpawned && wc.IsOwner
                && wc.gameObject.activeInHierarchy
                && wc.CurrentWeapon is ModularWeapon reloadWeapon
                && reloadWeapon.enabled
                && reloadWeapon.IsSpawned && reloadWeapon.IsOwner
                && reloadWeapon.gameObject.activeInHierarchy
                && reloadWeapon.transform.IsChildOf(player.transform)
                // Mesh oculta (punho/morte) recarregando no estado
                // não prova recarga na foto: False é o lado que
                // nunca prova, igual ao reloadActive.
                && WeaponMeshVisible(reloadWeapon))
            {
                try
                {
                    reloading = reloadWeapon.GetCurrentState()
                        == WeaponState.Reloading;
                }
                catch (Exception) { reloading = false; }
            }
            // reticleVisible = estado REAL do elemento na UI (lido do
            // UIDocument do jogador local), não uma fórmula. A fórmula
            // antiga (Aiming && IsArmed) dizia False no hip fire com o
            // retículo visível na tela (frente Hip Fire o mostra armado
            // sem mirar) e True no ADS mesmo se o reviver falhasse —
            // gate nenhum podia confiar nela. reticleExpected espelha a
            // regra do TemplateReticleReviver p/ diagnosticar divergência
            // entre regra e tela; quem manda no gate é o real.
            // A regra lê os MESMOS cardArmed/slot já guardados
            // acima, não os estáticos crus: updater desligado
            // emitia card sentinela com reticleExpected=True do
            // card congelado — divergência fabricada, não da tela.
            bool reticleVisible = ActualReticleVisible(player);
            bool reticleExpected = false;
            if (playerLive && cardArmed && slot == 3
                && weaponRef != null
                && weaponRef.transform.IsChildOf(player.transform))
            {
                try
                {
                    var reticleData = weaponRef.GetWeaponData();
                    reticleExpected = reticleData != null
                        && reticleData.reticleImage != null;
                }
                catch (Exception) { reticleExpected = false; }
            }
            // stored na mesma guarda do card (cardLive acima):
            // guardada do spawn anterior não prova a mochila.
            string stored = cardLive
                ? AnimIntList(Origem.HudMobile.WeaponHud.WeaponCardState
                    .StoredWeaponIndices)
                : "-1";
            // hipWeight/hipActive fail-closed e formato exato: os
            // estáticos do HudHipCarryPose sobrevivem a despawn/
            // desligamento (default 1,000/False, ou valor do spawn
            // anterior se o componente sumir sem OnDisable) — sem
            // jogador local E componente vivo, "-" nos dois, nunca
            // peso/flag fantasma. Decimal invariante via AnimF3
            // (interpolação :0.000 sairia "0,650" em cultura pt-BR e
            // quebraria o parser) e bool literal via AnimBool.
            string hipWeight = "-", hipActive = "-";
            var hipPose = player != null && player.activeInHierarchy
                ? FindFirstObjectByType<HudHipCarryPose>() : null;
            float hipWeightValue = HudHipCarryPose.CurrentUpperBodyWeight;
            // Faixa [0,1] reprova NaN/Infinity/fora-de-faixa de uma
            // vez (comparação com NaN é falsa). E o estático só vale
            // se BATER com o peso real da camada UpperBody do
            // Animator DESTE jogador: antes da descoberta do spawn
            // (throttle do HudHipCarryPose) ou quando outro escritor
            // (poll do WeaponHudUpdater/ApplyPlayerWeaponState)
            // zerou/restaurou a camada, o estático é velho e não é
            // o que a foto mostra — "-" nos dois, fail-closed.
            if (hipPose != null && hipPose.enabled
                && hipPose.gameObject.activeInHierarchy
                && hipWeightValue >= 0f && hipWeightValue <= 1f)
            {
                var hipShooter =
                    player.GetComponentInChildren<ShooterAnimator>(true);
                var hipAnimator = hipShooter != null
                        && hipShooter.Animator != null
                    ? hipShooter.Animator
                    : player.GetComponentInChildren<Animator>(true);
                // Animator desligado/inativo/sem controller congela o
                // peso da camada (o estático batia com o congelado e
                // saía hipWeight/hipActive de fonte morta); camada 0
                // tem peso 1 automático e não prova pose nenhuma.
                int upperBodyLayer = hipAnimator != null
                        && hipAnimator.enabled
                        && hipAnimator.gameObject.activeInHierarchy
                        && hipAnimator.runtimeAnimatorController != null
                        && hipAnimator.transform.IsChildOf(player.transform)
                    ? hipAnimator.GetLayerIndex("UpperBody") : -1;
                if (upperBodyLayer > 0
                    && Mathf.Abs(hipAnimator.GetLayerWeight(upperBodyLayer)
                        - hipWeightValue) <= 0.002f)
                {
                    hipWeight = AnimF3(hipWeightValue);
                    hipActive = AnimBool(HudHipCarryPose.HipPoseActive);
                }
            }
            // frame= amarra log<->captura: o gate exige frame avançando
            // entre hits e estado válido ANTES e DEPOIS do x11grab
            // (frame atrasado do llvmpipe não certifica mais a foto).
            // Números da linha TODOS invariantes (t/hp/move/fov idem
            // pos/weaponDir acima; inteiros via AnimI/AnimU) e bool
            // SEMPRE literal via AnimBool — nada de interpolação/
            // ToString dependente de cultura na linha de captura.
            // Não-finito vira "-" (AnimF*).
            Debug.Log($"[HudTestState] t={AnimF1(Time.unscaledTime)} frame={AnimI(Time.frameCount)} pos={pos} yaw={yaw} " +
                      $"speed={speed} sprinting={AnimBool(sprinting)} stamina={stamina} " +
                      $"hp={AnimF0(hp)}/{AnimF0(max)} slot={AnimI(slot)} ammo={ammo} qty={qty} " +
                      $"move=({AnimF2(move.x)},{AnimF2(move.y)}) sprint={AnimBool(sprintHeld)} " +
                      $"crouch={AnimBool(crouchToggled)} fire={AnimBool(fireHeld)} " +
                      $"aimHud={AnimBool(aimHud)} aimTpl={AnimBool(aimTpl)} " +
                      $"fov={AnimF1(fov)} camYaw={camYaw} camPitch={camPitch} " +
                      $"camPlayerDist={camPlayerDist} camPlayerDot={camPlayerDot} " +
                      $"centerHitDist={centerHitDist} ctrlH={ctrlH} alive={AnimI(alive)}/{AnimI(total)} " +
                      $"weaponDir={weaponDir} weaponAlign={weaponAlign} " +
                      // Calibração hip: peso UpperBody local por frame
                      // (alvo hip=0,65 / ADS-recarga=1,0 / punho-item=0;
                      // tolerância de gate |peso-alvo|<=0,01, espera
                      // ~0,6 s do damp 10/s). Sem override runtime:
                      // HipWeight é const — calibrar exige rebuild por
                      // peso agrupando as 4 armas (CALIBRACAO-PESO-HIP.md).
                      $"hipWeight={hipWeight} " +
                      $"hipActive={hipActive} " +
                      $"weaponDotCam={weaponDotCam} muzzlePos={muzzlePos} " +
                      $"card=[principal={AnimI(cardPrincipal)} " +
                      $"sec={cardSec} " +
                      $"armed={AnimBool(cardArmed)}] " +
                      $"equipped={AnimI(equipped)} obstructed={AnimBool(obstructed)} reloading={AnimBool(reloading)} " +
                      $"reticleVisible={AnimBool(reticleVisible)} reticleExpected={AnimBool(reticleExpected)} " +
                      $"stored=[{stored}] " +
                      // Segmento -hudTestAnim: append-only IMEDIATAMENTE
                      // antes de net/players (players=[...] é ancorado no
                      // fim da linha no parser). Sem o argumento é "" e a
                      // linha sai byte-idêntica à de antes.
                      $"{(m_Anim ? BuildAnimSegment(player, weaponRef) : "")}" +
                      $"{net} players=[{playersSb}]");
        }

        // ---- Segmento -hudTestAnim (MIXAMO-CAPTURA-ESTADO-PLANO.md §2,
        // herdando o contrato de MIXAMO-PROVA-LOG-PLANO.md §§1-2) ----
        // SOMENTE LEITURA: lê Animator/parâmetros/arma do jogador local
        // e não escreve peso, parâmetro nem estado — prova não pode
        // alterar o provado. Sem -hudTestAnim nada disto roda (nem o
        // cache é montado). Token sem espaço/]/=, nomes sanitizados,
        // decimais invariantes, ausente = "-" (fail-closed).
        private GameObject m_AnimPlayer;
        private ShooterAnimator m_AnimShooter;
        private Animator m_AnimAnimator;
        private RuntimeAnimatorController m_AnimController;
        private System.Collections.Generic.Dictionary<int,
            AnimatorControllerParameterType> m_AnimParams;

        // AnimatorStateInfo só expõe hash: tabela hash->nome dos estados
        // conhecidos (controller atual + camada UpperBodyHip futura do
        // MixamoUpperBodyHipSetup). Fora da tabela = "unknown" +
        // stateHash cru, e o gate reprova — nunca "provavelmente é".
        private static System.Collections.Generic.Dictionary<int, string>
            s_AnimStateNames;

        private static string AnimStateName(int shortNameHash)
        {
            // Hash 0 = sem estado (SM nula/camada dormente): "-"
            // fail-closed, não "unknown" (que é estado REAL fora
            // da tabela e reprova o gate por outro motivo).
            if (shortNameHash == 0) return "-";
            if (s_AnimStateNames == null)
            {
                s_AnimStateNames =
                    new System.Collections.Generic.Dictionary<int, string>();
                foreach (var name in new[]
                {
                    // Base Layer / UpperBody (ShooterAnimator atual)
                    "Idle Walk Run Blend", "Walk when Aiming", "JumpStart",
                    "InAir", "JumpLand", "Fly", "No UpperBody Override",
                    "Assault Rifle", "HandGun", "Shotgun",
                    "Grenade Launcher", "Reload", "WeaponSwitch",
                    "WallCollision",
                    // UpperBodyHip (MixamoUpperBodyHipSetup) + nomes do
                    // plano de prova-log, se a integração os usar
                    "HipEmpty", "HipCarry", "HipFire", "HipPunch",
                    "HipRifle", "HipHandgun", "HipShotgun", "HipGrenade",
                    "HipReload", "HipCrouch", "HipPistolCarry",
                    // PunchUpperBody (MixamoUpperBodyHipSetup)
                    "PunchEmpty", "Punch",
                })
                    s_AnimStateNames[Animator.StringToHash(name)] = name;
            }
            return s_AnimStateNames.TryGetValue(shortNameHash, out var found)
                ? SanitizeAnimToken(found) : "unknown";
        }

        // Espaço -> "_", remove =[] e não-ASCII; vazio vira "-".
        private static string SanitizeAnimToken(string value)
        {
            if (string.IsNullOrEmpty(value)) return "-";
            var sb = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                if (c == ' ' || c == '\t') sb.Append('_');
                else if (c < 32 || c > 126 || c == '=' || c == '[' || c == ']')
                    continue;
                else sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        // Formato EXATO das flags de captura: "True"/"False" literais
        // (nunca 1/0, true/false nem dependente de cultura/ToString).
        // Sem fonte real o chamador mantém "-" (fail-closed) e nem
        // chama isto — "-" nunca vira False mentiroso.
        private static string AnimBool(bool value) =>
            value ? "True" : "False";

        // Inteiros da linha de captura também sem cultura: dígito/
        // sinal interpolados ou via StringBuilder.Append(int) seguem
        // a cultura corrente (ex.: sinal de equipped=-1); o parser
        // espera ASCII invariante sempre.
        private static string AnimI(int value) =>
            value.ToString(CultureInfo.InvariantCulture);

        private static string AnimU(ulong value) =>
            value.ToString(CultureInfo.InvariantCulture);

        private static string AnimIntList(int[] values)
        {
            if (values == null) return "-";
            var sb = new StringBuilder();
            foreach (int value in values)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(AnimI(value));
            }
            return sb.ToString();
        }

        // Não-finito (NaN/Infinity) não é medida: "-" fail-closed em
        // vez de "NaN"/"Infinity" (ex.: hipLayerWeight/jumpVy).
        // Decimal SEMPRE invariante: em cultura pt-BR a interpolação
        // :0.00 sairia "0,65" e quebraria o parser da captura.
        private static string AnimF(float value, string format) =>
            float.IsNaN(value) || float.IsInfinity(value)
                ? "-"
                : value.ToString(format, CultureInfo.InvariantCulture);

        private static string AnimF3(float value) => AnimF(value, "0.000");

        private static string AnimF2(float value) => AnimF(value, "0.00");

        private static string AnimF1(float value) => AnimF(value, "0.0");

        private static string AnimF0(float value) => AnimF(value, "0");

        // Animator do jogador local (o que ShooterAnimator.Animator
        // expõe), cacheado; invalida se o spawn trocar ou o Animator
        // for destruído (fake-null) / ainda não tiver sido resolvido.
        private Animator ResolveAnimAnimator(GameObject player)
        {
            if (player == null)
            {
                m_AnimPlayer = null;
                m_AnimShooter = null;
                m_AnimAnimator = null;
                return null;
            }
            // Revalida o ShooterAnimator cacheado a cada chamada
            // (leitura de campo, sem busca): se o campo Animator dele
            // foi reapontado (troca de modelo) ou o componente foi
            // destruído/substituído, o cache velho lia punch/camada
            // do corpo anterior ainda filho deste jogador.
            // Shooter ausente/destruído (fake-null: wrapper managed
            // segue não-null) também é stale: um ShooterAnimator que
            // aparece depois do fallback, ou substitui o destruído
            // apontando p/ outro Animator, tem de mandar na fonte.
            bool shooterStale = m_AnimShooter == null
                || m_AnimShooter.Animator != m_AnimAnimator;
            if (m_AnimPlayer != player || m_AnimAnimator == null
                || shooterStale
                || !m_AnimAnimator.transform.IsChildOf(player.transform))
            {
                // Cache também invalida se o Animator resolvido saiu
                // da hierarquia deste jogador (troca de modelo): ler
                // punch/camada de um Animator alheio ainda ativo
                // provaria a foto com o corpo errado.
                m_AnimPlayer = player;
                m_AnimShooter =
                    player.GetComponentInChildren<ShooterAnimator>(true);
                m_AnimAnimator = m_AnimShooter != null
                        && m_AnimShooter.Animator != null
                    ? m_AnimShooter.Animator
                    : player.GetComponentInChildren<Animator>(true);
                m_AnimController = null;
                m_AnimParams = null;
            }
            // Animator resolvido FORA deste jogador (ShooterAnimator
            // apontando p/ o corpo de outro, ou fallback achando
            // Animator alheio): fonte ausente, "-" em tudo — nunca
            // provar a foto com o Animator errado. O cache guarda a
            // identidade p/ não repetir a busca a cada frame; se o
            // campo for corrigido, shooterStale re-resolve.
            if (m_AnimAnimator == null
                || !m_AnimAnimator.transform.IsChildOf(player.transform))
                return null;
            return m_AnimAnimator;
        }

        // Parâmetro ausente/tipo errado = "-", nunca GetBool/GetFloat
        // em hash inexistente (loga erro e devolve valor mentiroso).
        private bool TryAnimParam(Animator animator, string name,
            AnimatorControllerParameterType type, out int hash)
        {
            hash = Animator.StringToHash(name);
            if (m_AnimController != animator.runtimeAnimatorController
                || m_AnimParams == null)
            {
                m_AnimController = animator.runtimeAnimatorController;
                m_AnimParams = new System.Collections.Generic.Dictionary<int,
                    AnimatorControllerParameterType>();
                if (m_AnimController != null)
                    foreach (var p in animator.parameters)
                        m_AnimParams[p.nameHash] = p.type;
            }
            return m_AnimParams.TryGetValue(hash, out var found)
                && found == type;
        }

        private string AnimBoolParam(Animator animator, string name) =>
            TryAnimParam(animator, name, AnimatorControllerParameterType.Bool,
                out int hash)
                ? AnimBool(animator.GetBool(hash)) : "-";

        // ---- Campos nomeados Mixamo (soco + camadas) ----
        // Índices resolvidos por NOME (nunca assumidos 2/3), cacheados
        // por Animator+controller; camada ausente = -1 e os campos
        // saem "-" (fail-closed: captura não prova soco/hip sem a
        // camada, em vez de ler peso/estado de outra camada).
        private static readonly int s_PunchStateHash =
            Animator.StringToHash("Punch");
        private Animator m_MixamoAnimator;
        private RuntimeAnimatorController m_MixamoController;
        private int m_HipLayerIndex = -1;
        private int m_PunchLayerIndex = -1;
        // Contador de socos OBSERVADOS neste driver (bordas de
        // entrada no estado Punch, por frame em TrackPunchCycle):
        // não existe flag/contador autoritativo no WeaponController
        // (TryPunch só dispara o trigger), então a prova é o estado
        // real do Animator + este ciclo monotônico por instância do
        // jogador local (zera quando Animator/controller trocam).
        private int m_PunchCycle;
        private bool m_PunchWasActive;
        private bool m_PunchSeen;

        // Índice cacheado só vale se AINDA aponta p/ a camada de
        // mesmo nome e não é a base (peso da camada 0 é 1 automático:
        // hipLayerWeight=1.000 de uma "UpperBodyHip" na base não
        // prova crossfade nenhum). Controller editado no lugar
        // (camadas reordenadas sem trocar o asset) invalidava o
        // cache por identidade e o índice passava a ler OUTRA
        // camada com nome de hip/punch.
        private static bool MixamoLayerIndexValid(Animator animator,
            int layer, string name) =>
            layer > 0 && layer < animator.layerCount
            && animator.GetLayerName(layer) == name;

        private void ResolveMixamoLayers(Animator animator)
        {
            if (animator == null
                || animator.runtimeAnimatorController == null)
            {
                m_MixamoAnimator = null;
                m_MixamoController = null;
                m_HipLayerIndex = -1;
                m_PunchLayerIndex = -1;
                m_PunchSeen = false;
                return;
            }
            // Índices conferidos a cada chamada (GetLayerIndex por
            // nome, só no driver de teste): camada que surge, some
            // ou muda de índice no MESMO asset de controller não
            // fica presa no cache por identidade — nem o -1 de
            // camada ausente, nem índice que passou a ser de outra.
            int hip = animator.GetLayerIndex("UpperBodyHip");
            int punch = animator.GetLayerIndex("PunchUpperBody");
            hip = MixamoLayerIndexValid(
                animator, hip, "UpperBodyHip") ? hip : -1;
            punch = MixamoLayerIndexValid(
                animator, punch, "PunchUpperBody") ? punch : -1;
            bool sameSource = m_MixamoAnimator == animator
                && m_MixamoController
                    == animator.runtimeAnimatorController;
            if (sameSource && m_HipLayerIndex == hip
                && m_PunchLayerIndex == punch)
                return;
            m_MixamoAnimator = animator;
            m_MixamoController = animator.runtimeAnimatorController;
            m_HipLayerIndex = hip;
            m_PunchLayerIndex = punch;
            if (!sameSource)
            {
                m_PunchCycle = 0;
                m_PunchWasActive = false;
            }
            // Índice (re)resolvido: desarma a borda — a 1ª observação
            // na camada nova só arma, não conta soco já em curso
            // como ciclo novo (espelho do m_JumpSeen).
            m_PunchSeen = false;
        }

        // Camada EXISTE de verdade = índice válido E algum estado
        // (atual ou próximo em transição) com hash != 0. Camada
        // presente mas sem state machine — o controller atual tem
        // UpperBodyHip/PunchUpperBody com m_StateMachine {fileID: 0}
        // — devolve AnimatorStateInfo default (hash 0): sem este
        // guard os campos nomeados saíam punchActive=False,
        // punchCycle=0, hipLayerWeight=0.000 e estado "unknown",
        // ou seja, a captura "provava" não-soco/peso-zero de uma
        // camada dormente em vez de "-" fail-closed (mesma sonda
        // do HudHipCarryPose.LayerHasKnownPoseState). Camada válida
        // ainda não avaliada (hash 0 no 1º frame) também sai "-"
        // e se corrige no log seguinte — nunca False mentiroso.
        private static bool AnimLayerHasState(Animator animator, int layer)
        {
            if (animator == null || layer < 0
                || layer >= animator.layerCount)
                return false;
            if (animator.GetCurrentAnimatorStateInfo(layer)
                    .shortNameHash != 0)
                return true;
            return animator.IsInTransition(layer)
                && animator.GetNextAnimatorStateInfo(layer)
                    .shortNameHash != 0;
        }

        // Soco ativo = estado Punch atual OU entrando nele em
        // transição — mesma definição que o HudHipCarryPose usa p/
        // subir o peso da PunchUpperBody a 1 (a captura prova o
        // soco já na transição de entrada de 0,08 s).
        private bool IsPunchStateActive(Animator animator) =>
            m_PunchLayerIndex >= 0
            && m_PunchLayerIndex < animator.layerCount
            && (animator.GetCurrentAnimatorStateInfo(m_PunchLayerIndex)
                    .shortNameHash == s_PunchStateHash
                || (animator.IsInTransition(m_PunchLayerIndex)
                    && animator.GetNextAnimatorStateInfo(m_PunchLayerIndex)
                        .shortNameHash == s_PunchStateHash));

        private void TrackPunchCycle(GameObject player)
        {
            if (player == null)
            {
                // Despawn: ciclo é por vida do jogador local — objeto
                // reaproveitado no respawn (mesmo Animator/controller)
                // não herda socos da vida anterior.
                m_PunchCycle = 0;
                m_PunchWasActive = false;
                m_PunchSeen = false;
                ResolveAnimAnimator(null);
                ResolveMixamoLayers(null);
                return;
            }
            var animator = ResolveAnimAnimator(player);
            if (animator == null
                || animator.runtimeAnimatorController == null
                || !animator.enabled
                || !animator.gameObject.activeInHierarchy)
            {
                // Animator desligado/inativo congela estado/peso:
                // não conta ciclo sobre fonte morta (fail-closed) e
                // desarma a borda — religar ainda dentro do MESMO
                // soco não reconta o ciclo (antes wasActive=false
                // fazia a volta contar soco fantasma).
                m_PunchSeen = false;
                return;
            }
            ResolveMixamoLayers(animator);
            if (!AnimLayerHasState(animator, m_PunchLayerIndex))
            {
                // Camada ausente/dormente: sem observação válida;
                // quando ela ganhar estado já em Punch, a 1ª
                // observação só arma (não inventa a borda).
                m_PunchSeen = false;
                return;
            }
            bool active = IsPunchStateActive(animator);
            if (!m_PunchSeen)
            {
                m_PunchSeen = true;
                m_PunchWasActive = active;
                return;
            }
            if (active && !m_PunchWasActive) m_PunchCycle++;
            m_PunchWasActive = active;
        }

        // ---- Flags de captura (agachado/pistola/recarga/pulo) ----
        // Mesma regra do soco/hip: fonte REAL do corpo/arma, nunca
        // input nem fórmula de HUD; fonte ausente = "-" (fail-closed),
        // nunca False mentiroso. Só leitura, só com -hudTestAnim.
        //
        // crouchActive: cápsula real (CharacterController.height)
        // contra a maior altura já vista DESTE jogador (em pé; o
        // agachar do CoreInputHandler interpola p/ 0,62x). Toggle
        // sozinho não prova: sob teto o corpo segue agachado com o
        // toggle desligado, e no início do blend o toggle já ligou
        // com o corpo ainda em pé. Limiar 0,75x = blend >= ~0,66,
        // já visivelmente agachado, sem exigir o fim do blend.
        // Ressalva: se a 1ª observação já for agachado, a base nasce
        // baixa e a flag fica False até ele levantar uma vez (a base
        // sobe p/ a altura em pé e passa a valer) — nunca True falso.
        private GameObject m_CrouchPlayer;
        private CharacterController m_CrouchController;
        private float m_StandHeightSeen;

        private string CrouchActiveFlag(GameObject player)
        {
            var cc = player != null
                ? player.GetComponent<CharacterController>() : null;
            if (cc == null || !cc.enabled
                || !cc.gameObject.activeInHierarchy
                || float.IsNaN(cc.height) || float.IsInfinity(cc.height)
                || cc.height <= 0f)
            {
                // Sem cápsula viva/medida válida: "-" (fail-closed),
                // nunca False sobre altura congelada/inválida. A base
                // observada é descartada: ao voltar, remede do zero.
                m_CrouchPlayer = null;
                m_CrouchController = null;
                m_StandHeightSeen = 0f;
                return "-";
            }
            // Jogador OU cápsula trocou (componente substituído no
            // mesmo objeto, altura em pé diferente): base velha
            // casaria com a cápsula nova e poderia sair True com o
            // corpo em pé — remede do zero (espelho do jumpCycle).
            if (m_CrouchPlayer != player
                || !ReferenceEquals(m_CrouchController, cc))
            {
                m_CrouchPlayer = player;
                m_CrouchController = cc;
                m_StandHeightSeen = 0f;
            }
            if (cc.height > m_StandHeightSeen)
                m_StandHeightSeen = cc.height;
            if (m_StandHeightSeen <= 0f) return "-";
            return AnimBool(cc.height <= m_StandHeightSeen * 0.75f);
        }

        // jumpCycle: bordas chão->ar COM subida (vy > 0,1, mesmo
        // limiar do CoreAnimator p/ o bool Jump), por frame como o
        // punchCycle — o voo dura ~1 s e o log é 2x/s sob llvmpipe,
        // então a flag instantânea pode cair entre linhas; o ciclo
        // prova que o pulo aconteceu, jumpActive prova o instante.
        // Cair de uma borda (vy <= 0,1 na saída do chão) não conta.
        private GameObject m_JumpPlayer;
        private CoreMovement m_JumpMovement;
        private int m_JumpCycle;
        private bool m_JumpWasGrounded;
        private bool m_JumpSeen;

        private CoreMovement ResolveJumpMovement(GameObject player)
        {
            if (player == null)
            {
                // Despawn zera o ciclo (por vida, espelho do soco):
                // objeto reaproveitado não herda pulos anteriores.
                m_JumpPlayer = null;
                m_JumpMovement = null;
                m_JumpCycle = 0;
                m_JumpSeen = false;
                return null;
            }
            // Re-resolve a cada chamada (GetComponent na raiz, sem
            // busca na hierarquia): componente substituído com o
            // velho ainda vivo em outro objeto escapava do cache
            // (só re-resolvia com jogador trocado ou fake-null) e
            // jumpActive/vy liam o CoreMovement errado.
            var resolved = player.GetComponent<CoreMovement>();
            if (m_JumpPlayer != player
                || !ReferenceEquals(m_JumpMovement, resolved))
            {
                // Jogador OU componente trocou: zera ciclo e desarma
                // a borda — senão o IsGrounded do componente velho
                // casava com o vy do novo e contava pulo fantasma
                // (espelho do reset do punchCycle na troca de
                // Animator).
                m_JumpCycle = 0;
                m_JumpSeen = false;
                m_JumpPlayer = player;
                m_JumpMovement = resolved;
                if (m_JumpMovement != null)
                    m_JumpWasGrounded = m_JumpMovement.IsGrounded;
            }
            return m_JumpMovement;
        }

        private void TrackJumpCycle(GameObject player)
        {
            var movement = ResolveJumpMovement(player);
            // IsSpawned+IsOwner: o Update do CoreMovement é owner-
            // only; pré-spawn/sem dono IsGrounded/vy são default
            // (false/0) ou congelados e jumpActive sairia True sem
            // pulo nenhum. Fonte não-autoritativa = desarma.
            if (movement == null || !movement.enabled
                || !movement.IsSpawned || !movement.IsOwner
                || !movement.gameObject.activeInHierarchy
                || float.IsNaN(movement.VerticalVelocity)
                || float.IsInfinity(movement.VerticalVelocity))
            {
                // Fonte morta congela IsGrounded/vy e vy não-finito
                // não é medida: desarma a observação p/ a volta não
                // contar borda fantasma (fail-closed; jumpCycle
                // volta a "-" até reobservar com vy finito).
                m_JumpSeen = false;
                return;
            }
            bool grounded = movement.IsGrounded;
            if (!m_JumpSeen)
            {
                // 1ª observação (spawn/volta): só arma a borda.
                m_JumpSeen = true;
                m_JumpWasGrounded = grounded;
                return;
            }
            if (m_JumpWasGrounded && !grounded
                && movement.VerticalVelocity > 0.1f)
                m_JumpCycle++;
            m_JumpWasGrounded = grounded;
        }

        // Estado atual (e próximo, em transição) de uma camada pelo
        // índice resolvido; camada ausente = "-".
        private static void AnimLayerState(Animator animator, int layer,
            out string state, out string next)
        {
            state = "-";
            next = "-";
            // Sem estado (SM nula/hash 0): "-" nos dois, nunca
            // "unknown" — camada dormente não é estado estranho.
            if (!AnimLayerHasState(animator, layer)) return;
            state = AnimStateName(animator
                .GetCurrentAnimatorStateInfo(layer).shortNameHash);
            if (animator.IsInTransition(layer))
                next = AnimStateName(animator
                    .GetNextAnimatorStateInfo(layer).shortNameHash);
        }

        private string BuildAnimSegment(GameObject player,
            ModularWeapon weaponRef)
        {
            var sb = new StringBuilder("animV=1 ");
            var animator = ResolveAnimAnimator(player);
            if (animator == null || animator.runtimeAnimatorController == null
                || !animator.enabled
                || !animator.gameObject.activeInHierarchy)
            {
                // Fail-closed: segmento presente mas sem fonte VIVA —
                // Animator desligado/inativo congela camada/clipe/
                // parâmetro, e ler o congelado provaria a foto com
                // estado velho (punch/hip já saíam "-"; agora o
                // segmento inteiro). Gate que exige camada/clipe
                // reprova, não passa no chute.
                sb.Append("animCtrl=- animLayers=- animSpeed=- animStrafe=- " +
                          "animWeaponType=- animIsAiming=- animReloading=- " +
                          "animSwitching=- animColliding=- animGrounded=- ");
            }
            else
            {
                // Cache de parâmetros remontado a cada segmento
                // (2x/s, só teste): controller editado no lugar
                // (parâmetro removido/trocado de tipo sem trocar o
                // asset) mantinha o cache por identidade e
                // GetBool em hash inexistente devolvia False
                // mentiroso — espelho da revalidação das camadas
                // Mixamo. Dentro do segmento o cache segue válido.
                m_AnimController = null;
                m_AnimParams = null;
                sb.Append("animCtrl=")
                  .Append(SanitizeAnimToken(
                      animator.runtimeAnimatorController.name))
                  .Append(" animLayers=").Append(animator.layerCount
                      .ToString(CultureInfo.InvariantCulture))
                  .Append(' ');
                for (int i = 0; i < animator.layerCount; i++)
                {
                    var info = animator.GetCurrentAnimatorStateInfo(i);
                    bool trans = animator.IsInTransition(i);
                    // Clipe dominante + 2º do BlendTree (Speed 0/2/6,
                    // strafe 2D): sem o 2º, meia-velocidade parece
                    // clipe errado. Em transição são os clipes do
                    // estado que sai — gate de clipe exige trans=False.
                    string clip = "-", clipW = "-", clip2 = "-", clip2W = "-";
                    var clips = animator.GetCurrentAnimatorClipInfo(i);
                    AnimatorClipInfo best = default, second = default;
                    bool hasBest = false, hasSecond = false;
                    foreach (var c in clips)
                    {
                        if (c.clip == null) continue;
                        if (!hasBest || c.weight > best.weight)
                        {
                            second = best; hasSecond = hasBest;
                            best = c; hasBest = true;
                        }
                        else if (!hasSecond || c.weight > second.weight)
                        {
                            second = c; hasSecond = true;
                        }
                    }
                    if (hasBest)
                    {
                        clip = SanitizeAnimToken(best.clip.name);
                        clipW = AnimF3(best.weight);
                    }
                    if (hasSecond)
                    {
                        clip2 = SanitizeAnimToken(second.clip.name);
                        clip2W = AnimF3(second.weight);
                    }
                    // Camada sem estado (SM nula/dormente): peso/nt/
                    // trans também "-" — trans=False e w=0.000 de
                    // camada inexistente provariam "parada em peso
                    // zero" o que é ausência de fonte (fail-closed,
                    // mesmo guard dos campos nomeados punch/hip).
                    bool layerHasState = AnimLayerHasState(animator, i);
                    if (!layerHasState)
                    {
                        clip = "-"; clipW = "-";
                        clip2 = "-"; clip2W = "-";
                    }
                    string li = AnimI(i);
                    sb.Append("animL").Append(li).Append("name=")
                      .Append(SanitizeAnimToken(animator.GetLayerName(i)))
                      .Append(" animL").Append(li).Append("w=")
                      .Append(layerHasState
                          ? AnimF3(animator.GetLayerWeight(i)) : "-")
                      .Append(" animL").Append(li).Append("state=")
                      .Append(AnimStateName(info.shortNameHash))
                      .Append(" animL").Append(li).Append("stateHash=")
                      .Append(info.shortNameHash
                          .ToString(CultureInfo.InvariantCulture))
                      .Append(" animL").Append(li).Append("nt=")
                      .Append(layerHasState
                          ? AnimF3(info.normalizedTime) : "-")
                      .Append(" animL").Append(li).Append("trans=")
                      .Append(layerHasState ? AnimBool(trans) : "-")
                      .Append(" animL").Append(li).Append("next=")
                      .Append(layerHasState && trans
                          ? AnimStateName(animator
                              .GetNextAnimatorStateInfo(i).shortNameHash)
                          : "-")
                      .Append(" animL").Append(li).Append("clip=").Append(clip)
                      .Append(" animL").Append(li).Append("clipW=").Append(clipW)
                      .Append(" animL").Append(li).Append("clip2=").Append(clip2)
                      .Append(" animL").Append(li).Append("clip2W=")
                      .Append(clip2W).Append(' ');
                }
                // Parâmetros/arma (§2.2 do prova-log). animIsAiming é o
                // parâmetro DO ANIMATOR: no hip interino ele é forçado
                // True e NÃO prova ADS (mira = aimHud+aimTpl+fov).
                string animSpeed = TryAnimParam(animator, "Speed",
                        AnimatorControllerParameterType.Float, out int speedHash)
                    ? AnimF2(animator.GetFloat(speedHash)) : "-";
                string animStrafe = "-";
                if (TryAnimParam(animator, "StrafeX",
                        AnimatorControllerParameterType.Float, out int strafeXHash)
                    && TryAnimParam(animator, "StrafeY",
                        AnimatorControllerParameterType.Float, out int strafeYHash))
                    animStrafe = $"({AnimF2(animator.GetFloat(strafeXHash))}," +
                                 $"{AnimF2(animator.GetFloat(strafeYHash))})";
                string animWeaponType = TryAnimParam(animator, "WeaponTypeID",
                        AnimatorControllerParameterType.Int, out int weaponTypeHash)
                    ? animator.GetInteger(weaponTypeHash)
                        .ToString(CultureInfo.InvariantCulture) : "-";
                sb.Append("animSpeed=").Append(animSpeed)
                  .Append(" animStrafe=").Append(animStrafe)
                  .Append(" animWeaponType=").Append(animWeaponType)
                  .Append(" animIsAiming=")
                  .Append(AnimBoolParam(animator, "IsAiming"))
                  .Append(" animReloading=")
                  .Append(AnimBoolParam(animator, "IsReloading"))
                  .Append(" animSwitching=")
                  .Append(AnimBoolParam(animator, "IsSwitchingWeapon"))
                  .Append(" animColliding=")
                  .Append(AnimBoolParam(animator, "IsColliding"))
                  .Append(" animGrounded=")
                  .Append(AnimBoolParam(animator, "Grounded"))
                  .Append(' ');
            }
            // Punho prova-se com armed=False+weaponVisible=False
            // (ammo= pode estar stale da arma oculta).
            WeaponData weaponData = null;
            if (weaponRef != null)
            {
                try { weaponData = weaponRef.GetWeaponData(); }
                catch (Exception) { weaponData = null; }
            }
            // Soco + camadas Mixamo, somente leitura do Animator
            // local: punchActive = estado Punch atual/entrando na
            // PunchUpperBody; punchCycle = socos observados por
            // frame neste driver (ver TrackPunchCycle); pesos são o
            // GetLayerWeight real (não o alvo do HudHipCarryPose);
            // estados pelo nome da camada, sem assumir índice.
            // Camada/Animator ausente = "-" em tudo (fail-closed).
            string punchActive = "-", punchCycle = "-",
                   hipLayerWeight = "-", punchLayerWeight = "-",
                   upperBodyHipState = "-", upperBodyHipNext = "-",
                   punchUpperBodyState = "-", punchUpperBodyNext = "-";
            if (animator != null
                && animator.runtimeAnimatorController != null
                && animator.enabled
                && animator.gameObject.activeInHierarchy)
            {
                ResolveMixamoLayers(animator);
                // AnimLayerHasState, não só índice: camada sem SM
                // (asset atual) mantém TODOS os campos em "-"
                // (punchActive/punchCycle inclusos), fail-closed.
                if (AnimLayerHasState(animator, m_HipLayerIndex))
                {
                    hipLayerWeight = AnimF3(
                        animator.GetLayerWeight(m_HipLayerIndex));
                    AnimLayerState(animator, m_HipLayerIndex,
                        out upperBodyHipState, out upperBodyHipNext);
                }
                if (AnimLayerHasState(animator, m_PunchLayerIndex))
                {
                    punchActive = AnimBool(IsPunchStateActive(animator));
                    // Ciclo só com observação armada (espelho do
                    // jumpCycle): camada que (re)ganhou estado
                    // antes do TrackPunchCycle reobservar emitia a
                    // contagem velha de antes da dormência como se
                    // fosse desta época — "-" até armar.
                    if (m_PunchSeen)
                        punchCycle = m_PunchCycle.ToString(
                            CultureInfo.InvariantCulture);
                    punchLayerWeight = AnimF3(
                        animator.GetLayerWeight(m_PunchLayerIndex));
                    AnimLayerState(animator, m_PunchLayerIndex,
                        out punchUpperBodyState, out punchUpperBodyNext);
                }
            }
            // Flags de captura, append-only DEPOIS dos campos
            // punch/hip (tokens existentes intactos). pistolInHand/
            // reloadActive leem o CurrentWeapon do WeaponController
            // direto — nunca o weaponRef, cujo fallback
            // (GetComponentInChildren) pode achar arma guardada/
            // oculta e provar "na mão" o que está na mochila.
            // pistolInHand: WeaponData da pistola (weaponTypeID=1,
            // WeaponData_HandGun) + objeto visível na hierarquia +
            // armado no slot de arma (mesma definição do
            // HudHipCarryPose). reloadActive: estado real
            // WeaponState.Reloading da arma atual visível (recarga
            // de arma oculta/desarmada não prova a foto). Sem
            // controller/arma atual/dados = "-" nas duas.
            // jumpActive: CoreMovement fora do chão (subindo, no
            // ápice ou caindo do pulo; jumpVy distingue queda de
            // borda, vy bem negativo sem jumpCycle novo). Sem
            // CoreMovement = "-" em jumpActive/jumpCycle/jumpVy.
            string crouchActive = CrouchActiveFlag(player);
            string pistolInHand = "-", reloadActive = "-";
            var weaponCtl = player != null
                ? player.GetComponentInChildren<WeaponController>(true)
                : null;
            var currentWeapon = weaponCtl != null
                ? weaponCtl.CurrentWeapon as ModularWeapon : null;
            // WeaponController OU arma desligados/inativos congelam
            // CurrentWeapon/estado: "-" nas duas, nunca True/False
            // sobre arma fantasma. reloadActive exige a MESMA mão do
            // pistolInHand (armado + slot de arma): recarga de arma
            // ativa mas fora da mão (slot trocado/desarmado) não
            // prova a foto. GetCurrentState sem WeaponStateManager
            // resolvido lançaria e mataria a linha inteira — exceção
            // vira "-" nas duas (fail-closed), nunca crash do log.
            // IsSpawned+IsOwner como no jump: CurrentWeapon/estado
            // pré-spawn ou de cópia sem dono não provam a mão local.
            if (weaponCtl != null && weaponCtl.enabled
                && weaponCtl.IsSpawned && weaponCtl.IsOwner
                && weaponCtl.gameObject.activeInHierarchy
                && currentWeapon != null && currentWeapon.enabled
                // Arma sem spawn/sem dono congela estado/dados
                // mesmo com o controller vivo: "-" nas duas.
                && currentWeapon.IsSpawned && currentWeapon.IsOwner)
            {
                try
                {
                    // GetWeaponData DENTRO do try: fora, uma exceção
                    // dele matava a linha inteira antes das flags.
                    var currentData = currentWeapon.GetWeaponData();
                    if (currentData == null)
                        throw new InvalidOperationException(
                            "sem WeaponData");
                    // Attachada DESTE jogador: detachada (morte/
                    // punho) a arma volta ao container na raiz e o
                    // GameObject pode seguir ativo — activeInHierarchy
                    // sozinho provaria "na mão" arma escondida fora
                    // da hierarquia, com IsArmed/slot ainda armados.
                    bool inHand = currentWeapon.gameObject
                            .activeInHierarchy
                        // Mesh oculta (renderers desligados no
                        // punho/morte, GO ativo e filho) não está
                        // "na mão" na foto: pistol/reload False.
                        && WeaponMeshVisible(currentWeapon)
                        && currentWeapon.transform
                            .IsChildOf(player.transform)
                        && Origem.HudMobile.WeaponHud.WeaponCardState
                            .IsArmed
                        && HudInputBridge.SelectedSlot == 3;
                    pistolInHand = AnimBool(inHand
                        && currentData.weaponTypeID == 1);
                    reloadActive = AnimBool(inHand
                        && currentWeapon.GetCurrentState()
                            == WeaponState.Reloading);
                }
                catch (Exception)
                {
                    pistolInHand = "-";
                    reloadActive = "-";
                }
            }
            string jumpActive = "-", jumpCycle = "-", jumpVy = "-";
            var jumpMovement = ResolveJumpMovement(player);
            if (jumpMovement != null && jumpMovement.enabled
                && jumpMovement.IsSpawned && jumpMovement.IsOwner
                && jumpMovement.gameObject.activeInHierarchy
                && !float.IsNaN(jumpMovement.VerticalVelocity)
                && !float.IsInfinity(jumpMovement.VerticalVelocity))
            {
                jumpActive = AnimBool(!jumpMovement.IsGrounded);
                jumpVy = AnimF2(jumpMovement.VerticalVelocity);
                if (m_JumpSeen)
                    jumpCycle = m_JumpCycle.ToString(
                        CultureInfo.InvariantCulture);
            }
            bool weaponOnPlayer = weaponRef != null && player != null
                && weaponRef.transform.IsChildOf(player.transform);
            // Nome/visível só com mesh desenhável: arma guardada/
            // oculta (inativa ou renderers desligados) ainda filha
            // emitia weaponName da arma errada e weaponVisible=
            // True numa foto de punho/morte.
            bool weaponMeshVisible = weaponOnPlayer
                && WeaponMeshVisible(weaponRef);
            sb.Append("weaponName=")
              .Append(weaponMeshVisible && weaponData != null
                  ? SanitizeAnimToken(weaponData.name) : "-")
              .Append(" weaponVisible=")
              // Detachada ativa na raiz não é "visível na mão":
              // activeInHierarchy sozinho provava arma escondida
              // fora da hierarquia (mesma guarda do pistolInHand).
              .Append(weaponRef != null
                  ? AnimBool(weaponMeshVisible) : "-")
              .Append(" punchActive=").Append(punchActive)
              .Append(" punchCycle=").Append(punchCycle)
              .Append(" hipLayerWeight=").Append(hipLayerWeight)
              .Append(" punchLayerWeight=").Append(punchLayerWeight)
              .Append(" upperBodyHipState=").Append(upperBodyHipState)
              .Append(" upperBodyHipNext=").Append(upperBodyHipNext)
              .Append(" punchUpperBodyState=").Append(punchUpperBodyState)
              .Append(" punchUpperBodyNext=").Append(punchUpperBodyNext)
              .Append(" crouchActive=").Append(crouchActive)
              .Append(" pistolInHand=").Append(pistolInHand)
              .Append(" reloadActive=").Append(reloadActive)
              .Append(" jumpActive=").Append(jumpActive)
              .Append(" jumpCycle=").Append(jumpCycle)
              .Append(" jumpVy=").Append(jumpVy)
              .Append(' ');
            return sb.ToString();
        }

        // Visibilidade real do "player-reticle" (TemplateReticleReviver):
        // documento ligado + display computado != none + visibility
        // visível + tamanho resolvido > 0 nos dois eixos. Fail-closed:
        // sem elemento/documento, False. Display/visibility/opacity
        // NÃO bastam: elemento 0x0 (USS não aplicado, layout ainda não
        // resolvido ou tamanho inline zerado) não desenha background
        // nenhum, mas emitia reticleVisible=True numa foto sem mira —
        // mesmo padrão do mesh sem vértices em WeaponMeshVisible, e
        // com o resto da linha verde (jogador vivo, arma alinhada),
        // então o gate de ADS/hip passava inteiro. NaN reprova junto
        // (comparação > 0 é falsa).
        private static bool ActualReticleVisible(GameObject player)
        {
            if (player == null) return false;
            foreach (var doc in player.GetComponentsInChildren<UnityEngine.UIElements.UIDocument>(true))
            {
                if (doc == null || !doc.enabled
                    || !doc.gameObject.activeInHierarchy) continue;
                var root = doc.rootVisualElement;
                if (root == null) continue;
                // Sem Q<>: a extension mora em UnityEngine.UIElements e
                // importar o namespace torna Cursor ambíguo neste arquivo.
                var reticle = FindByName(root, "player-reticle");
                if (reticle == null) continue;
                // Ancestral display:none ou opacity:0 esconde o
                // retículo sem mudar o estilo DELE: ler só o
                // elemento emitia True com a mira invisível na
                // foto. display/opacity não têm override do filho
                // (visibility tem, por isso só a do elemento).
                for (var e = reticle; e != null; e = e.parent)
                {
                    if (e.resolvedStyle.display
                            == UnityEngine.UIElements.DisplayStyle.None
                        || !(e.resolvedStyle.opacity > 0f))
                        return false;
                }
                return reticle.resolvedStyle.visibility
                        == UnityEngine.UIElements.Visibility.Visible
                    && reticle.resolvedStyle.width > 0f
                    && reticle.resolvedStyle.height > 0f;
            }
            return false;
        }

        private static UnityEngine.UIElements.VisualElement FindByName(
            UnityEngine.UIElements.VisualElement element, string name)
        {
            if (element == null) return null;
            if (element.name == name) return element;
            for (int i = 0; i < element.childCount; i++)
            {
                var found = FindByName(element[i], name);
                if (found != null) return found;
            }
            return null;
        }

        private void DumpUi()
        {
            // Diagnóstico de entrada: EventSystem/módulo/mouse + quem recebe
            // o raycast nos pontos-chave do HUD (coordenadas de referência
            // 1672x941, y de cima -> tela).
            var es = UnityEngine.EventSystems.EventSystem.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            Debug.Log($"[HudTestInput] eventSystem={(es != null ? es.name : "null")} " +
                      $"module={(es != null && es.currentInputModule != null ? es.currentInputModule.GetType().Name : "null")} " +
                      $"mouse={(mouse != null ? mouse.position.ReadValue().ToString() : "null")} " +
                      $"left={(mouse != null && mouse.leftButton.isPressed)} " +
                      $"touch={(UnityEngine.InputSystem.Touchscreen.current != null)}");
            if (es != null && es.currentInputModule is
                    UnityEngine.InputSystem.UI.InputSystemUIInputModule uiModule)
            {
                Debug.Log($"[HudTestInput] actionsAsset={(uiModule.actionsAsset != null ? uiModule.actionsAsset.name : "null")} " +
                          $"pointEnabled={(uiModule.point != null && uiModule.point.action != null && uiModule.point.action.enabled)} " +
                          $"clickEnabled={(uiModule.leftClick != null && uiModule.leftClick.action != null && uiModule.leftClick.action.enabled)} " +
                          $"touchEnabled={(uiModule.trackedDevicePosition != null && uiModule.trackedDevicePosition.action != null && uiModule.trackedDevicePosition.action.enabled)}");
            }
            var canvasGo = GameObject.Find("HudMobileCanvas");
            var raycaster = canvasGo != null
                ? canvasGo.GetComponent<UnityEngine.UI.GraphicRaycaster>() : null;
            if (raycaster != null && es != null)
            {
                var points = new[]
                {
                    ("joystick", 215f, 745f), ("kit", 754f, 832f),
                    ("granada", 918f, 832f), ("mira", 1325f, 700f),
                    ("card", 1468f, 76f), ("sec0", 1345f, 200f),
                    ("sec1", 1468f, 200f), ("punho", 1591f, 200f),
                    ("centro", 836f, 470f), ("mochila", 51f, 523f),
                    ("atirar", 1507f, 787f), ("engrenagem", 379f, 60f),
                };
                foreach (var (label, rx, ry) in points)
                {
                    var screen = new Vector2(rx / 1672f * Screen.width,
                        (1f - ry / 941f) * Screen.height);
                    var data = new UnityEngine.EventSystems.PointerEventData(es)
                        { position = screen };
                    var hits = new System.Collections.Generic.List<
                        UnityEngine.EventSystems.RaycastResult>();
                    raycaster.Raycast(data, hits);
                    var names = new StringBuilder();
                    for (int i = 0; i < Math.Min(4, hits.Count); i++)
                        names.Append(hits[i].gameObject.name).Append(" > ");
                    Debug.Log($"[HudTestRaycast] {label} tela={screen} hits={hits.Count} {names}");
                }
            }

            var sb = new StringBuilder("[HudTestUi]");
            var canvas = GameObject.Find("HudMobileCanvas");
            if (canvas == null) { Debug.Log(sb + " (sem canvas)"); return; }
            foreach (var text in canvas.GetComponentsInChildren<Text>(false))
            {
                if (!text.gameObject.activeInHierarchy) continue;
                string value = (text.text ?? "").Replace("\n", " ").Trim();
                if (value.Length > 0) sb.Append(" \"").Append(value).Append("\" |");
            }
            Debug.Log(sb.ToString());
        }
    }
}
