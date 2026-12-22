using UnityEngine;

namespace Origem.HudMobile.CameraTouch
{
    /// <summary>
    /// Frente 8 — Controle de câmera por arrastar (metade direita da tela) + multitoque.
    ///
    /// Cria UMA área invisível cobrindo a metade direita da área segura
    /// (âncoras x 0.5..1, y 0..1). Arrastar o dedo sobre ela acumula o delta
    /// (pixels de tela, bruto — sem multiplicador) via
    /// HudInputBridge.TryAddLookDelta (primeiro dedo que arrastar é
    /// dono do giro até levantar); quem gira a
    /// câmera do template com esse delta é a Frente 9 (integração).
    ///
    /// Por que os botões/joystick/inventário NÃO são bloqueados:
    /// 1. Ordem no Canvas: embora este módulo seja [HudModule(80)] (construído por
    ///    último), a área é forçada para o FUNDO com SetAsFirstSibling(). No uGUI,
    ///    o GraphicRaycaster entrega o toque ao elemento mais à frente (irmão
    ///    posterior) — logo correr/pular/agachar/atirar, inventário, minimapa,
    ///    contador e engrenagem recebem o toque primeiro e a câmera só recebe
    ///    toques que começam em área livre da metade direita. O joystick fica na
    ///    metade esquerda, fora desta área.
    /// 2. Defesa extra em CameraDragArea.OnPointerDown: se o primeiro resultado
    ///    do raycast não for esta área, o toque é ignorado (não captura toque que
    ///    começou sobre botão/painel, mesmo se a ordem de irmãos mudar).
    /// 3. Multitoque: cada pointerId é rastreado separadamente pelo EventSystem;
    ///    esta área reivindica apenas o PRIMEIRO dedo que começar nela e ignora
    ///    os demais. Dedos que começam sobre botões/joystick nunca chegam aqui,
    ///    então joystick + câmera + correr/pular/agachar/atirar/itens funcionam
    ///    ao mesmo tempo. Um segundo dedo na área livre não rouba nem duplica o
    ///    delta da câmera.
    ///
    /// Sem nenhum elemento visual: o Graphic da área não gera malha (ver
    /// InvisibleGraphic em CameraDragArea.cs) — nada é desenhado, a mira não é
    /// tampada e a tela não escurece.
    ///
    /// SEM sensibilidade ajustável: o Fabio proibiu a opção na interface
    /// (2026-12-11) e a maquinaria interna que a lia (propriedade pública,
    /// busca por reflexão de um membro do painel e PlayerPrefs legadas) foi
    /// removida na fase 3 — o delta sai sempre bruto (1x), na velocidade
    /// padrão de sempre. Não reintroduzir slider, PlayerPrefs nem reflexão
    /// para isso; quem converte px em giro é só o fator fixo da integração
    /// (auditoria abaixo) somado à sensibilidade interna do template.
    ///
    /// =====================================================================
    /// AUDITORIA DA SEMÂNTICA DE LOOK DO TEMPLATE (Frente 8, fase 2) — leia
    /// antes de consumir HudInputBridge.ConsumeLookDelta() (Frente 9).
    /// =====================================================================
    /// Cadeia do template:
    ///   CoreInputHandler.HandleLook (CoreInputHandler.cs:230) levanta o
    ///   Vector2 CRU do InputSystem em onLookInput, sem escala nem inversão.
    ///   Binding de Look (GameplayInputSystem_Actions.inputactions):
    ///   &lt;Pointer&gt;/delta SEM processadores = delta de ponteiro em PIXELS
    ///   por evento (+x direita, +y para cima); &lt;Gamepad&gt;/rightStick
    ///   (-1..1) cai no mesmo evento sem normalização — ou seja, a unidade
    ///   esperada é "delta de ponteiro em px", NÃO graus nem radianos.
    ///   Quem consome é CoreCameraController.SetLookInput
    ///   (CoreCameraController.cs:147-155), registrado uma única vez
    ///   (GameEvent&lt;T&gt;.RegisterListener deduplica; CorePlayerManager.cs:341
    ///   registra o mesmo método e não duplica):
    ///       yaw   += lookInput.x * sensibilidade;
    ///       pitch  = Clamp(pitch - lookInput.y * sensibilidade, -limite, +limite);
    ///   aplicado em LateUpdate como Euler(0, yaw, 0) * Euler(pitch, 0, 0)
    ///   (CoreCameraController.cs:131-137). Yaw livre (sem clamp, 360°);
    ///   pitch clampado no template — não clampar de novo na integração.
    ///
    /// SINAIS (conferidos — o delta desta frente já está no sinal certo,
    /// NÃO inverter nada na Frente 9):
    ///   - PointerEventData.delta do uGUI usa coordenadas de tela com origem
    ///     no canto inferior esquerdo: arrastar p/ direita = +x, p/ cima = +y.
    ///     É a MESMA convenção do &lt;Pointer&gt;/delta do template.
    ///   - +x => yaw aumenta => câmera gira para a DIREITA.
    ///   - +y (arrastar p/ cima) => pitch diminui => Euler.x negativo =>
    ///     câmera olha para CIMA. Arrastar p/ baixo olha p/ baixo.
    ///   Comportamento não-invertido, igual ao mouse. (Erro comum a evitar:
    ///   inverter o Y achando que UI é "origem no topo" — aqui não é.)
    ///
    /// SENSIBILIDADE JÁ APLICADA PELO TEMPLATE (graus por unidade do evento):
    ///   SwitchCameraMode aplica o override do modo (CoreCameraController.cs:
    ///   195-204): FreeLook = 0,5°/unid., pitch ±70° ([BB] FreeLook.prefab:
    ///   144-146); Aim = 0,2°/unid., pitch ±25° ([BB] Aim.prefab:166-168);
    ///   sem override vale defaultLookSensitivity = 1,0, ±70°.
    ///   ATENÇÃO — inconsistência do template no Shooter: ShooterAddon
    ///   sobrescreve a sensibilidade DEPOIS de trocar de modo
    ///   (ShooterAddon.cs:177 e 219-220, valores do [BB] ShooterPlayer.prefab:
    ///   748-749): mirando = 0,5°/unid. (não 0,2) e, ao voltar p/ FreeLook,
    ///   = 1,0°/unid. (não 0,5). Resultado: no spawn FreeLook rende 0,5°/unid.,
    ///   mas depois do primeiro ciclo de mira rende 1,0°/unid. — o dobro,
    ///   para mouse e touch igualmente. O limite de pitch NÃO é sobrescrito
    ///   (±70° FreeLook / ±25° Aim valem sempre). Dimensionar a conversão
    ///   pelo estado estável (1,0), não pelo spawn.
    ///
    /// CONVERSÃO RECOMENDADA px-de-arrastar -> unidade do evento (Frente 9):
    ///   O delta acumulado já vem em px de tela reais e BRUTO (1x): não há
    ///   sensibilidade ajustável no HUD (ver acima), então nada foi
    ///   multiplicado aqui na Frente 8. Falta só um fator fixo, porque 1 px
    ///   de dedo "vale" menos que 1 px de mouse (arrasto de dedo é mais
    ///   amplo) e porque px puro gira mais rápido em tela de maior resolução
    ///   pelo mesmo gesto proporcional.
    ///   Recomendado:
    ///       onLookInput.Raise(HudInputBridge.ConsumeLookDelta()
    ///                         * 0.2f * (1672f / Screen.width));
    ///   (1672 = largura de referência do HUD; o termo normaliza o gesto
    ///   por fração de tela — mesma fração arrastada = mesmos graus em
    ///   qualquer celular.) Com o delta bruto (1x) isso dá, em qualquer
    ///   resolução:
    ///     - FreeLook estável (1,0°/unid.): 0,20°/px de referência;
    ///       arrastar meia largura da tela ≈ 167°, 180° em ~54% da largura,
    ///       400 px (ref.) = 80°.
    ///     - Spawn FreeLook e Aim (0,5°/unid.): metade disso, 0,10°/px —
    ///       mira mais lenta que o giro livre, como deve ser.
    ///   Faixa sensata do fator: 0,15–0,20. NÃO converter para graus antes
    ///   do evento: quem converte unidade->graus é o template (acima).
    ///   Estado atual da integração: a fórmula acima JÁ está aplicada
    ///   (CoreInputHandler: k_TouchLookScale = 0,2, k_ReferenceWidth = 1672).
    ///
    ///   CAUSA RAIZ da "aceleração muito alta" no celular (Frente CÂMERA,
    ///   2026-12-11): o binding &lt;Pointer&gt;/delta também casa com a
    ///   Touchscreen (que herda de Pointer; delta = primaryTouch/delta em
    ///   px crus). O mesmo dedo alimentava a câmera duas vezes — cru e sem
    ///   escala via HandleLook (1 unid./px ≈ 1,0°/px no FreeLook estável,
    ///   ~8x o pretendido; meia largura de 2400 px ≈ 1367°) e escalado por
    ///   esta ponte. Se o dedo primário fosse o do joystick, arrastar o
    ///   joystick girava a câmera. No Editor não aparecia: mouse é o caminho
    ///   pretendido e o driver de teste suprime o look de dispositivo.
    ///   Correção: HandleLook ignora look vindo de Touchscreen; o toque só
    ///   gira a câmera por esta ponte (linear, normalizada por largura,
    ///   independente de resolução/DPI). NÃO remover esse filtro.
    /// </summary>
    [HudModule(80)]
    public sealed class CameraTouchModule : IHudModule
    {
        public void Build(RectTransform root)
        {
            // Metade direita da área segura, altura inteira. Inventário (centro-
            // inferior), botões de ação, minimapa e contador ficam POR CIMA desta
            // área (ver SetAsFirstSibling abaixo) e recebem o toque antes dela.
            var area = HudTheme.Rect(root, "CameraTouchArea",
                new Vector2(0.5f, 0f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);

            // ATRÁS de todos os outros módulos no Canvas: construído por último
            // (ordem 80), mas desenhado/raycastado primeiro = fundo. Módulos com
            // ordem maior que 80, se existirem um dia, nascem depois e também
            // ficam por cima, o que continua correto.
            area.SetAsFirstSibling();

            var graphic = area.gameObject.AddComponent<InvisibleGraphic>();
            graphic.color = Color.clear;   // nada desenhado (malha vazia) e sem fundo
            graphic.raycastTarget = true;  // mas recebe o arrastar na área livre

            area.gameObject.AddComponent<CameraDragArea>();
        }
    }
}
