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
    ///   -hudTestFireDragSeq[=A|B|C|D]
    ///     Roteiro de toques sintéticos do botão de tiro arrastável
    ///     (mesmo caminho uGUI/multitoque do TouchSeq/WeaponSeq;
    ///     coordenadas de referência 1672x941, y de cima; passos
    ///     espaçados &gt;=16 s p/ o player lento; marcadores id=0 são
    ///     pontos de captura/medição no [HudTestState]). Sem "=fase"
    ///     roda a fase A. UMA fase (e um roteiro de toque) por
    ///     execução do player: m_TouchStep é compartilhado, então não
    ///     combinar com -hudTestTouchSeq/-hudTestWeaponSeq. Usar junto
    ///     com -hudTestState -hudTestFast.
    ///     A: arrasto horizontal +200 px mirando (1450,787 -&gt; 1650,787
    ///     em 4x50), marcadores a-base/a-arrastou.
    ///     B: vertical 200 px p/ cima mirando e retorno (soltar +
    ///     recarregar entre subida e retorno p/ não esvaziar o pente),
    ///     depois +200 px horizontal SEM mirar (gira, não atira).
    ///     C: joystick p/ frente segurado + tiro arrastando +200 px
    ///     mirando (joystick e tiro segurados ao mesmo tempo).
    ///     D: arbitragem (área livre arrasta primeiro, botão depois;
    ///     soltar o livre e seguir arrastando o botão sem
    ///     re-pressionar), arrastar p/ fora do botão e soltar lá,
    ///     toque novo, área livre de novo e tap/parado sem arrastar.
    ///     Zona morta de 14 px-ref do botão: +200 px rende ~186 px
    ///     efetivos (~18,6 graus mirando a 0,10 grau/px; ~37,2 sem
    ///     mirar a 0,20 grau/px). Os marcadores base/arrastou medem
    ///     isso; o roteiro NÃO compensa a zona morta.
    /// </summary>
    public class HudTestDriver : MonoBehaviour
    {
        private bool m_State;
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

        // -hudTestFireDragSeq[=A|B|C|D]: fase escolhida e roteiro dela
        // (null sem o argumento ou com fase inválida; ver doc da classe).
        private string m_FireDragPhase;
        private (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] m_FireDragSeq;

        public static bool Requested =>
            HasArg("-hudTestState") || HasArg("-hudTestDumpUi") || HasArg("-hudTestDamage")
            || HasArg("-hudTestScript") || HasArg("-hudTestFast")
            || HasArg("-hudTestCustomize") || HasArg("-hudTestTouchSeq")
            || HasArg("-hudTestCustomize2") || HasArg("-hudTestClientServer")
            || HasArg("-hudTestKillWhenDuo") || HasArg("-hudTestKillAfterOtherRespawn")
            || HasArg("-hudTestWebSocket")
            || HasArg("-hudTestCustomize3") || HasArg("-hudTestLayoutDump")
            || HasArg("-hudTestWeaponSeq") || HasArg("-hudTestCustomizeFase3")
            || HasArgValue("-hudTestFireDragSeq");

        private static bool HasArg(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (a == name) return true;
            return false;
        }

        // Como HasArg, mas aceita também "nome=valor" (ex.:
        // -hudTestFireDragSeq=B), sem casar prefixo de outro argumento.
        private static bool HasArgValue(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (a == name || a.StartsWith(name + "=", StringComparison.Ordinal))
                    return true;
            return false;
        }

        private void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-hudTestState") m_State = true;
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
                else if (args[i] == "-hudTestFireDragSeq")
                {
                    m_FireDragPhase = "A"; // sem "=fase": fase A
                }
                else if (args[i].StartsWith("-hudTestFireDragSeq=",
                             StringComparison.Ordinal))
                {
                    m_FireDragPhase = args[i]
                        .Substring("-hudTestFireDragSeq=".Length)
                        .Trim().ToUpperInvariant();
                }
            }
            if (m_FireDragPhase != null)
            {
                switch (m_FireDragPhase)
                {
                    case "A": m_FireDragSeq = FireDragSeqA; break;
                    case "B": m_FireDragSeq = FireDragSeqB; break;
                    case "C": m_FireDragSeq = FireDragSeqC; break;
                    case "D": m_FireDragSeq = FireDragSeqD; break;
                    default:
                        Debug.LogWarning("[HudTestFireDrag] fase inválida " +
                            $"'{m_FireDragPhase}' (use =A, =B, =C ou =D); " +
                            "nenhum roteiro de arrasto roda");
                        m_FireDragPhase = null;
                        break;
                }
                if (m_FireDragSeq != null)
                    Debug.Log($"[HudTestFireDrag] fase={m_FireDragPhase} " +
                        $"passos={m_FireDragSeq.Length} " +
                        $"ultimoPasso={m_FireDragSeq[m_FireDragSeq.Length - 1].at:0}s " +
                        "apos o spawn (um roteiro de toque por execucao)");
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
        // gameplay de 2026-12-11 e de novo nos prints do botão
        // arrastável em 2026-12-22). No Android a qualidade é Mobile
        // (Mobile_Renderer sem SSAO), então o jogo real não passa por
        // aqui. Desliga SSAO+Decal por reflexão (sem referência nova de
        // asmdef) só neste modo de teste; sem o argumento, nada muda.
        //
        // A versão anterior lia a propriedade rendererDataList por
        // reflexão e SEMPRE falhava ("Exception has been thrown by the
        // target of an invocation"): no URP 17 ela retorna
        // ReadOnlySpan<ScriptableRendererData> (ref struct, não pode ser
        // boxed via reflexão). Por isso os campos internos
        // m_RendererDataList/m_RendererFeatures, que são array/Lista.
        private static void DisableSsaoForCapture()
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic;
            try
            {
                var pipeline = UnityEngine.Rendering.GraphicsSettings
                    .currentRenderPipeline;
                if (pipeline == null)
                {
                    Debug.LogWarning("[HudTest] SSAO: sem pipeline atual; " +
                                     "3D pode não renderizar");
                    return;
                }
                var dataList = pipeline.GetType()
                    .GetField("m_RendererDataList", flags)
                    ?.GetValue(pipeline) as System.Collections.IEnumerable;
                if (dataList == null)
                {
                    Debug.LogWarning("[HudTest] SSAO: m_RendererDataList " +
                                     "não encontrado; 3D pode não renderizar");
                    return;
                }
                var desligadas = 0;
                foreach (var data in dataList)
                {
                    if (data == null) continue;
                    var features = data.GetType()
                        .GetField("m_RendererFeatures", flags)
                        ?.GetValue(data) as System.Collections.IEnumerable;
                    if (features == null) continue;
                    foreach (var feature in features)
                    {
                        if (feature == null) continue;
                        var nome = feature.GetType().Name;
                        if (nome != "ScreenSpaceAmbientOcclusion"
                            && nome != "DecalRendererFeature")
                            continue;
                        feature.GetType().GetMethod("SetActive",
                            new[] { typeof(bool) })
                            ?.Invoke(feature, new object[] { false });
                        desligadas++;
                        Debug.Log($"[HudTest] {nome} desligado só p/ " +
                                  "captura (recursos stripados no " +
                                  "player Linux)");
                    }
                    // Invalida o renderer p/ reconstruir os passes sem
                    // as features desligadas.
                    data.GetType().GetMethod("SetDirty", Type.EmptyTypes)
                        ?.Invoke(data, null);
                }
                if (desligadas == 0)
                    Debug.LogWarning("[HudTest] SSAO/Decal: nenhuma feature " +
                                     "encontrada p/ desligar");
            }
            catch (Exception e)
            {
                var inner = e.InnerException ?? e;
                Debug.LogWarning("[HudTest] SSAO: falha ao desligar: " +
                                 $"{inner.GetType().Name}: {inner.Message}");
            }
        }

        private void Update()
        {
            var player = HudLocalPlayer.Object;
            if (player != null && m_SpawnAt < 0f)
            {
                m_SpawnAt = Time.unscaledTime;
                Debug.Log($"[HudTest] jogador local spawnou em t={m_SpawnAt:0.0}");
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
            if (m_FireDragSeq != null && m_SpawnAt >= 0f)
                RunTouchSeq(Time.unscaledTime - m_SpawnAt, m_FireDragSeq,
                    "HudTestFireDrag");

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

        // Roteiros do botão de tiro arrastável (-hudTestFireDragSeq=A|B|C|D,
        // ver doc da classe). Convenções, iguais nas 4 fases:
        // - Tempos em segundos após o spawn, TODOS os passos espaçados
        //   >=16 s (player lento: frame vizinho dista ~7 s; passo curto
        //   seria engolido entre frames). Base aos 150 s, como o
        //   WeaponSeq (loadout/câmera assentados).
        // - Coordenadas de referência 1672x941 (y de cima): atirar centro
        //   (1507,787) toque circular Ø141 (raio ~70); mirar (1325,700);
        //   joystick centro (215,745); card de armas/recarregar (1468,76).
        //   Arrasto p/ direita começa em (1450,787), dentro do raio, p/
        //   +200 px caber na tela (1650,787). id=0 é só marcador de
        //   captura/medição; id=1 mira/joystick/recarregar, id=2 tiro,
        //   id=3 área livre.
        // - Esperado com a zona morta de 14 px-ref do botão (NÃO
        //   compensada aqui): +200 px = ~186 px efetivos = ~18,6 graus
        //   mirando (0,10 grau/px) e ~37,2 sem mirar (0,20 grau/px).
        //   Sem zona morta/recuperando o pré-limiar seria 20/40 graus —
        //   o par de marcadores base/arrastou distingue os dois casos.
        // - Munição: medir QUEDA entre marcadores, nunca valor absoluto;
        //   fases de tiro longas são separadas por soltar + tocar o card
        //   (recarregar) + marcador, p/ não esvaziar o pente de 30 nem
        //   recarregar no meio da medição (reloading= no log denuncia).
        //
        // Fase A — horizontal mirando: a-base (mirando, print) ->
        // a-arrastou (ainda segurando: ΔcamYaw ~+18,6, fire=True,
        // aimHud=True, munição caiu) -> a-fim (soltou: fire=False,
        // camYaw estável vs a-arrastou). No v2 sem arrasto: ΔcamYaw ~0
        // com a mesma queda de munição (só o giro é novo).
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] FireDragSeqA =
        {
            (150f, "a-base-inicial", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (166f, "a-mirar", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (182f, "a-mirar-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (198f, "a-base", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (214f, "a-atirar-arrastar", 2, 1450f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (230f, "a-arrastar-m1", 2, 1500f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (246f, "a-arrastar-m2", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (262f, "a-arrastar-m3", 2, 1600f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (278f, "a-arrastar-m4", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (294f, "a-arrastou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (310f, "a-soltar", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (326f, "a-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
        };

        // Fase B — vertical mirando + retorno + horizontal sem mirar.
        // Subida (1507,850)->(1507,650): b-topo ΔcamPitch ~-18,6 vs
        // b-base (olhar p/ cima), munição caiu. Retorno é um toque NOVO
        // (soltar + recarregar entre as fases de tiro): começa em
        // (1507,730), dentro do raio, e desce 200 px até (1507,930);
        // b-retorno deve voltar a ~b-base (a zona morta reaplica no
        // toque novo, então subida e retorno rendem ~186 px cada e se
        // cancelam; deriva/histerese apareceria aqui). Sem mirar:
        // b-sem-mirar-arrastou ΔcamYaw ~+37,2 vs b-base-sem-mirar,
        // fire=True mas munição INALTERADA (tiro exige mira).
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] FireDragSeqB =
        {
            (150f, "b-base-inicial", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (166f, "b-mirar", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (182f, "b-mirar-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (198f, "b-base", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (214f, "b-atirar-cima", 2, 1507f, 850f, UnityEngine.InputSystem.TouchPhase.Began),
            (230f, "b-cima-m1", 2, 1507f, 800f, UnityEngine.InputSystem.TouchPhase.Moved),
            (246f, "b-cima-m2", 2, 1507f, 750f, UnityEngine.InputSystem.TouchPhase.Moved),
            (262f, "b-cima-m3", 2, 1507f, 700f, UnityEngine.InputSystem.TouchPhase.Moved),
            (278f, "b-cima-m4", 2, 1507f, 650f, UnityEngine.InputSystem.TouchPhase.Moved),
            (294f, "b-topo", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (310f, "b-soltar-topo", 2, 1507f, 650f, UnityEngine.InputSystem.TouchPhase.Ended),
            (326f, "b-fim-subida", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (342f, "b-recarregar", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Began),
            (358f, "b-recarregar-fim", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Ended),
            (374f, "b-recarregou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (390f, "b-atirar-retorno", 2, 1507f, 730f, UnityEngine.InputSystem.TouchPhase.Began),
            (406f, "b-retorno-m1", 2, 1507f, 780f, UnityEngine.InputSystem.TouchPhase.Moved),
            (422f, "b-retorno-m2", 2, 1507f, 830f, UnityEngine.InputSystem.TouchPhase.Moved),
            (438f, "b-retorno-m3", 2, 1507f, 880f, UnityEngine.InputSystem.TouchPhase.Moved),
            (454f, "b-retorno-m4", 2, 1507f, 930f, UnityEngine.InputSystem.TouchPhase.Moved),
            (470f, "b-retorno", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (486f, "b-soltar-retorno", 2, 1507f, 930f, UnityEngine.InputSystem.TouchPhase.Ended),
            (502f, "b-fim-retorno", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (518f, "b-mirar-off", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (534f, "b-mirar-off-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (550f, "b-base-sem-mirar", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (566f, "b-sem-mirar-arrastar", 2, 1450f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (582f, "b-sem-mirar-m1", 2, 1500f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (598f, "b-sem-mirar-m2", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (614f, "b-sem-mirar-m3", 2, 1600f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (630f, "b-sem-mirar-m4", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (646f, "b-sem-mirar-arrastou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (662f, "b-sem-mirar-soltar", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (678f, "b-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
        };

        // Fase C — andar + atirar + girar ao mesmo tempo (mirando).
        // Joystick (215,745)->(215,665) segurado (frente cheia) e, sem
        // soltar, tiro arrastando +200 px como na fase A. c-andando:
        // move~(0,1), speed~3,00, camYaw = c-base (joystick não gira).
        // c-arrastou-andando (os dois dedos ainda segurados): ΔcamYaw
        // ~+18,6 vs c-base, move~(0,1) e speed~3,00 DURANTE o arrasto,
        // pos deslocada vs c-andando, munição caiu. c-fim: fire=False,
        // move~(0,0) depois de soltar os dois.
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] FireDragSeqC =
        {
            (150f, "c-base-inicial", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (166f, "c-mirar", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (182f, "c-mirar-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (198f, "c-base", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (214f, "c-joystick", 1, 215f, 745f, UnityEngine.InputSystem.TouchPhase.Began),
            (230f, "c-joystick-frente", 1, 215f, 665f, UnityEngine.InputSystem.TouchPhase.Moved),
            (246f, "c-andando", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (262f, "c-atirar-arrastar", 2, 1450f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (278f, "c-arrastar-m1", 2, 1500f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (294f, "c-arrastar-m2", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (310f, "c-arrastar-m3", 2, 1600f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (326f, "c-arrastar-m4", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (342f, "c-arrastou-andando", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (358f, "c-soltar-tiro", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (374f, "c-soltar-joystick", 1, 215f, 665f, UnityEngine.InputSystem.TouchPhase.Ended),
            (390f, "c-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
        };

        // Fase D — arbitragem e bordas, em 3 subfases separadas por
        // soltar (e recarregar antes da última):
        // D1 sem mirar (não gasta munição): área livre arrasta primeiro
        // (1000,400)->(1200,400) em 2x100 e vira dona do giro
        // (d1-livre-arrastou ΔcamYaw ~+40, área livre sem a zona morta
        // do botão); botão pressionado e arrastado +200 px depois NÃO
        // soma giro (d1-botao-arrastou ΔcamYaw ~0 vs d1-livre-arrastou,
        // fire=True, munição inalterada sem mirar). Soltar o livre e
        // seguir arrastando o botão SEM re-pressionar, -100 px:
        // d1-botao-pos-livre mede a transferência de posse — ΔcamYaw
        // ~-20 (ou ~-17,2 se a zona morta reaplicar) se o botão assume
        // no próximo delta, ~0 se a posse não transfere no meio do
        // gesto. O roteiro só mede; não presume nenhum dos dois.
        // D2 mirando: arrastar o botão p/ bem fora dele até (900,400) e
        // soltar lá (d2-fora-segurando fire=True e munição caiu vs
        // d2-base; d2-soltou fire=False); toque novo no botão atira de
        // novo (d2-novo-toque-atira munição caiu vs d2-soltou, sem hold
        // preso); área livre arrastando em seguida gira ~+20 mirando
        // (d2-livre-apos-fora vs d2-fim, sem posse vazada).
        // D3 mirando, após recarregar: tap/parado no botão sem arrastar
        // (d3-parado-segurando e d-fim ΔcamYaw ~0 vs d3-recarregou,
        // munição caiu — segurar parado atira, não gira).
        private static readonly (float at, string label, int id, float x, float y,
            UnityEngine.InputSystem.TouchPhase phase)[] FireDragSeqD =
        {
            (150f, "d-base-inicial", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (166f, "d1-livre", 3, 1000f, 400f, UnityEngine.InputSystem.TouchPhase.Began),
            (182f, "d1-livre-m1", 3, 1100f, 400f, UnityEngine.InputSystem.TouchPhase.Moved),
            (198f, "d1-livre-m2", 3, 1200f, 400f, UnityEngine.InputSystem.TouchPhase.Moved),
            (214f, "d1-livre-arrastou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (230f, "d1-botao", 2, 1450f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (246f, "d1-botao-m1", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (262f, "d1-botao-m2", 2, 1650f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (278f, "d1-botao-arrastou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (294f, "d1-livre-soltar", 3, 1200f, 400f, UnityEngine.InputSystem.TouchPhase.Ended),
            (310f, "d1-livre-soltou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (326f, "d1-botao-volta", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Moved),
            (342f, "d1-botao-pos-livre", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (358f, "d1-botao-soltar", 2, 1550f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (374f, "d1-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (390f, "d-mirar", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Began),
            (406f, "d-mirar-fim", 1, 1325f, 700f, UnityEngine.InputSystem.TouchPhase.Ended),
            (422f, "d2-base", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (438f, "d2-botao", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (454f, "d2-fora-m1", 2, 1204f, 593f, UnityEngine.InputSystem.TouchPhase.Moved),
            (470f, "d2-fora-m2", 2, 900f, 400f, UnityEngine.InputSystem.TouchPhase.Moved),
            (486f, "d2-fora-segurando", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (502f, "d2-soltar-fora", 2, 900f, 400f, UnityEngine.InputSystem.TouchPhase.Ended),
            (518f, "d2-soltou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (534f, "d2-novo-toque", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (550f, "d2-novo-toque-atira", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (566f, "d2-novo-toque-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (582f, "d2-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (598f, "d2-livre", 3, 1000f, 400f, UnityEngine.InputSystem.TouchPhase.Began),
            (614f, "d2-livre-m1", 3, 1100f, 400f, UnityEngine.InputSystem.TouchPhase.Moved),
            (630f, "d2-livre-m2", 3, 1200f, 400f, UnityEngine.InputSystem.TouchPhase.Moved),
            (646f, "d2-livre-apos-fora", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (662f, "d2-livre-fim", 3, 1200f, 400f, UnityEngine.InputSystem.TouchPhase.Ended),
            (678f, "d-recarregar", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Began),
            (694f, "d-recarregar-fim", 1, 1468f, 76f, UnityEngine.InputSystem.TouchPhase.Ended),
            (710f, "d3-recarregou", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (726f, "d3-tap", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Began),
            (742f, "d3-parado-segurando", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
            (758f, "d3-tap-fim", 2, 1507f, 787f, UnityEngine.InputSystem.TouchPhase.Ended),
            (774f, "d-fim", 0, 0f, 0f, UnityEngine.InputSystem.TouchPhase.None),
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
                    sb.Append($" {id}=offset({layout.Offset.x:0},{layout.Offset.y:0})" +
                              $" escala={layout.Scale:0.00} alfa={layout.Alpha:0.00}");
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

        private void LogState(GameObject player)
        {
            string pos = "-", yaw = "-", ctrlH = "-";
            if (player != null)
            {
                var p = player.transform.position;
                pos = $"({p.x:0.00},{p.y:0.00},{p.z:0.00})";
                yaw = player.transform.eulerAngles.y.ToString("0", CultureInfo.InvariantCulture);
                var cc = player.GetComponent<CharacterController>();
                if (cc != null) ctrlH = cc.height.ToString("0.00", CultureInfo.InvariantCulture);
            }
            HudLocalPlayer.GetHealth(out float hp, out float max);
            int alive = 0, total = 0;
            var playersSb = new StringBuilder();
            foreach (var s in FindObjectsByType<CorePlayerState>(FindObjectsSortMode.None))
            {
                total++;
                if (s.IsActive) alive++;
                if (playersSb.Length > 0) playersSb.Append(",");
                playersSb.Append(s.OwnerClientId).Append(":")
                    .Append(string.IsNullOrEmpty(s.PlayerName) ? "?" : s.PlayerName)
                    .Append(s.IsActive ? ":vivo" : ":eliminado");
            }
            var nm = Unity.Netcode.NetworkManager.Singleton;
            string net = nm == null ? "sem-nm"
                : $"localId={nm.LocalClientId} host={nm.IsHost} client={nm.IsClient}";
            float fov = Camera.main != null ? Camera.main.fieldOfView : -1f;
            // Yaw/pitch da câmera p/ provar em log o giro da câmera.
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
                camYaw = e.y.ToString("0.0", CultureInfo.InvariantCulture);
                float pitch = e.x > 180f ? e.x - 360f : e.x;
                camPitch = pitch.ToString("0.0", CultureInfo.InvariantCulture);
                // Enquadramento: personagem à frente da câmera e a uma
                // distância plausível. Captura de "céu" (câmera colada
                // na parede/personagem fora do quadro) tinha gate verde
                // porque nada disto era exposto.
                if (player != null)
                {
                    Vector3 toPlayer = player.transform.position
                        + Vector3.up * 1.2f - camT.position;
                    camPlayerDist = toPlayer.magnitude.ToString(
                        "0.00", CultureInfo.InvariantCulture);
                    camPlayerDot = (toPlayer.sqrMagnitude > 0.0001f
                        ? Vector3.Dot(camForward, toPlayer.normalized)
                        : 0f).ToString("0.00", CultureInfo.InvariantCulture);
                }
                // Céu/horizonte aberto: raio pelo centro da tela sem
                // hit (ou hit longe demais) = não há cenário enquadrado.
                centerHitDist = Physics.Raycast(camT.position, camForward,
                        out RaycastHit hit, 200f, ~0,
                        QueryTriggerInteraction.Ignore)
                    ? hit.distance.ToString("0.0", CultureInfo.InvariantCulture)
                    : "-1";
            }
            string ammo = "-";
            ModularWeapon weaponRef = null;
            if (player != null)
            {
                var controller = player.GetComponentInChildren<WeaponController>(true);
                weaponRef = controller != null && controller.CurrentWeapon != null
                    ? controller.CurrentWeapon as ModularWeapon
                    : player.GetComponentInChildren<ModularWeapon>(true);
                if (weaponRef != null)
                {
                    weaponRef.GetAmmoInfo(out int cur, out int maxAmmo);
                    ammo = $"{cur}/{maxAmmo}";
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
            if (weaponRef != null)
            {
                Transform muzzle = weaponRef.Muzzle != null
                    ? weaponRef.Muzzle : weaponRef.transform;
                Vector3 dir = muzzle.forward.normalized;
                weaponDir = $"({dir.x:0.00},{dir.y:0.00},{dir.z:0.00})";
                var mp = muzzle.position;
                muzzlePos = $"({mp.x:0.00},{mp.y:0.00},{mp.z:0.00})";
                if (camForward != Vector3.zero)
                {
                    float dot = Vector3.Dot(dir, camForward);
                    weaponDotCam = dot.ToString(
                        "0.00", CultureInfo.InvariantCulture);
                    weaponAlign = Mathf.Abs(dot).ToString(
                        "0.00", CultureInfo.InvariantCulture);
                }
            }
            string qty = "-";
            var updater = FindFirstObjectByType<HealthInventoryUpdater>();
            if (updater != null)
                qty = $"{updater.GetQuantity(0)},{updater.GetQuantity(1)}," +
                      $"{updater.GetQuantity(2)},{updater.GetQuantity(3)}";
            var move = HudInputBridge.Move;
            string speed = "-", stamina = "-";
            bool sprinting = false;
            if (player != null)
            {
                var movement = player.GetComponent<CoreMovement>();
                if (movement != null)
                {
                    speed = movement.CurrentSpeed.ToString("0.00", CultureInfo.InvariantCulture);
                    sprinting = movement.IsSprinting;
                }
                var stats = HudLocalPlayer.Stats;
                if (stats != null)
                    stamina = stats.GetCurrentValue(StatKeys.Stamina)
                        .ToString("0", CultureInfo.InvariantCulture);
            }
            var weaponUpdater = FindFirstObjectByType<Origem.HudMobile.WeaponHud.WeaponHudUpdater>();
            int equipped = weaponUpdater != null ? weaponUpdater.EquippedWeaponIndex : -1;
            var aimCtl = player != null
                ? player.GetComponentInChildren<AimController>(true) : null;
            bool obstructed = aimCtl != null && aimCtl.IsWeaponObstructed;
            var wc = player != null
                ? player.GetComponentInChildren<WeaponController>(true) : null;
            bool reloading = wc != null && wc.CurrentWeapon != null &&
                wc.CurrentWeapon.GetCurrentState() == WeaponState.Reloading;
            bool reticleVisible = ActualReticleVisible(player);
            bool reticleExpected =
                Origem.HudMobile.Crosshair.HudAimState.Aiming
                && Origem.HudMobile.WeaponHud.WeaponCardState.IsArmed
                && HudInputBridge.SelectedSlot == 3
                && weaponRef != null
                && weaponRef.GetWeaponData() != null
                && weaponRef.GetWeaponData().reticleImage != null;
            string stored = string.Join(",",
                Origem.HudMobile.WeaponHud.WeaponCardState.StoredWeaponIndices);
            // frame= amarra log<->captura: o gate exige frame avançando
            // entre hits e estado válido ANTES e DEPOIS do x11grab
            // (frame atrasado do llvmpipe não certifica mais a foto).
            Debug.Log($"[HudTestState] t={Time.unscaledTime:0.0} frame={Time.frameCount} pos={pos} yaw={yaw} " +
                      $"speed={speed} sprinting={sprinting} stamina={stamina} " +
                      $"hp={hp:0}/{max:0} slot={HudInputBridge.SelectedSlot} ammo={ammo} qty={qty} " +
                      $"move=({move.x:0.00},{move.y:0.00}) sprint={HudInputBridge.SprintHeld} " +
                      $"crouch={HudInputBridge.CrouchToggled} fire={HudInputBridge.FireHeld} " +
                      $"aimHud={Origem.HudMobile.Crosshair.HudAimState.Aiming} aimTpl={HudAimIntegrator.TemplateAiming} " +
                      $"fov={fov:0.0} camYaw={camYaw} camPitch={camPitch} " +
                      $"camPlayerDist={camPlayerDist} camPlayerDot={camPlayerDot} " +
                      $"centerHitDist={centerHitDist} ctrlH={ctrlH} alive={alive}/{total} " +
                      $"weaponDir={weaponDir} weaponAlign={weaponAlign} " +
                      $"weaponDotCam={weaponDotCam} muzzlePos={muzzlePos} " +
                      $"card=[principal={Origem.HudMobile.WeaponHud.WeaponCardState.PrincipalIndex} " +
                      $"sec={string.Join(",", Origem.HudMobile.WeaponHud.WeaponCardState.SecondaryIndices)} " +
                      $"armed={Origem.HudMobile.WeaponHud.WeaponCardState.IsArmed}] " +
                      $"equipped={equipped} obstructed={obstructed} reloading={reloading} " +
                      $"reticleVisible={reticleVisible} reticleExpected={reticleExpected} " +
                      $"stored=[{stored}] " +
                      $"{net} players=[{playersSb}]");
        }

        // Visibilidade real do "player-reticle" (TemplateReticleReviver):
        // documento ligado + display computado != none + visibility
        // visível. Fail-closed: sem elemento/documento, False.
        private static bool ActualReticleVisible(GameObject player)
        {
            if (player == null) return false;
            foreach (var doc in player.GetComponentsInChildren<UnityEngine.UIElements.UIDocument>(true))
            {
                if (doc == null || !doc.enabled) continue;
                var root = doc.rootVisualElement;
                if (root == null) continue;
                // Sem Q<>: a extension mora em UnityEngine.UIElements e
                // importar o namespace torna Cursor ambíguo neste arquivo.
                var reticle = FindByName(root, "player-reticle");
                if (reticle == null) continue;
                return reticle.resolvedStyle.display
                        != UnityEngine.UIElements.DisplayStyle.None
                    && reticle.resolvedStyle.visibility
                        == UnityEngine.UIElements.Visibility.Visible;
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
