using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using Origem.HudMobile.Crosshair;
using UnityEngine;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Fachada pública da tela "Personalizar HUD" para a engrenagem
    /// (PlayerPanel) e para a integração/testes (Frente 8), sem expor a
    /// hierarquia interna. O controlador é registrado pelo
    /// <see cref="HudCustomizeModule"/> ao construir o HUD.
    ///
    /// QUARENTENA DE INPUT (entrar/sair sem vazar gameplay): o controlador
    /// já solta toques em curso e desliga joystick/botões/câmera ao abrir
    /// (e religa ao fechar), mas a transição em si é o ponto frágil —
    /// delta de câmera acumulado no mesmo frame do toque na engrenagem,
    /// escrita de ponte feita por um OnDisable/OnEnable de produtor
    /// durante a troca, ou reentrada por evento (mira/engrenagem) no meio
    /// da abertura/fechamento vazaria movimento/tiro/giro para a partida.
    /// Por isso toda entrada/saída por esta fachada (inclusive o Toggle
    /// da engrenagem e os Salvar/Cancelar do painel, que chamam o
    /// controlador direto só se ele não for o registrado) passa por aqui:
    /// trava anti-reentrância durante a transição e, confirmada a troca
    /// de estado, sai da mira e zera a ponte de gameplay pelo reset
    /// atômico dela (HudInputBridge.ResetActionInput: Move/correr/
    /// atirar/mira-espelho/look acumulado + posse do giro + âncora do
    /// joystick). CrouchToggled é estado, não toque: não é zerado (abrir
    /// agachado não levanta o jogador), e SelectedSlot também fica
    /// (troca de arma não é toque vazado).
    /// </summary>
    public static class HudCustomizeScreen
    {
        private static HudCustomizeController s_Controller;

        // Transição de abertura/fechamento em curso: Open/Close/Toggle
        // reentrantes (evento disparado no meio da troca) são ignorados,
        // para não religar input de gameplay com o editor meio aberto
        // nem fechar duas vezes restaurando a lista de desligados errada.
        private static bool s_Transitioning;

        public static bool IsOpen => s_Controller != null && s_Controller.IsOpen;

        internal static void Register(HudCustomizeController controller)
        {
            if (controller == null || s_Controller == controller) return;
            // Troca de dono com o editor aberto: o dono antigo fecha
            // descartando ANTES do registro, para ser ele quem religa os
            // componentes que desligou (lista de desligados é dele);
            // sem isto, input ficaria desligado ou religado pelo dono
            // errado. O fechar passa pela mesma quarentena do Close
            // (trava + reset da ponte depois de religar), e a atribuição
            // só acontece no fim: um CloseViaFacade disparado durante o
            // fechamento do antigo ainda enxerga o antigo como dono.
            // Dono antigo capturado: assinante da quarentena/fechar
            // pode desregistrar ou registrar um terceiro no meio, e
            // reler s_Controller depois fecharia/consultaria o dono
            // errado (ou null) em vez do antigo.
            HudCustomizeController previous = s_Controller;
            if (previous != null && previous.IsOpen)
            {
                bool wasTransitioning = s_Transitioning;
                s_Transitioning = true;
                System.Exception first = null;
                try
                {
                    // Sanduíche como no Close: o descartar do dono
                    // antigo dispara assinantes síncronos antes da
                    // quarentena dele; latch velho não é consumido
                    // aí (editor aberto: produtores desligados).
                    try { ClearGameplayBridgeInput(); }
                    catch (System.Exception ex) { first = ex; }
                    if (first == null && previous.IsOpen)
                    {
                        try { previous.Close(save: false); }
                        catch (System.Exception ex) { first = ex; }
                    }
                    // Fechamento quebrou no meio (ele pode já ter
                    // religado os produtores): nenhum latch de tiro/
                    // mira/look atravessa a troca de dono, e a falha
                    // da quarentena não mascara a causa original.
                    if (first != null || !previous.IsOpen)
                        ClearPreservingFirst(ref first);
                }
                finally
                {
                    s_Transitioning = wasTransitioning;
                }
                // Registro novo não acontece se o fechamento falhou
                // (exceção segue p/ o Build, que destrói o
                // controlador novo e mantém o antigo).
                if (first != null)
                    ExceptionDispatchInfo.Capture(first).Throw();
                // Terceiro registrado durante o fechar do antigo não
                // é sobrescrito em silêncio (ficaria órfão vivo):
                // o registro novo falha e o Build destrói o dele.
                if (s_Controller != null && s_Controller != previous)
                    throw new System.InvalidOperationException(
                        "[HudMobile] Dono do Personalizar HUD trocou " +
                        "durante o registro.");
            }
            s_Controller = controller;
        }

        /// <summary>Desregistra se for o dono atual (dono velho destruído
        /// pelo Build sob outro pai/canvas). Não fecha: quem chama já
        /// fechou pela quarentena antes de destruir.</summary>
        internal static void Unregister(HudCustomizeController controller)
        {
            if (s_Controller == controller) s_Controller = null;
        }

        /// <summary>Controlador vivo já registrado, ou null (Build
        /// duplicado). Destruído vira null de verdade, não o fake-null
        /// do Unity: quem recebe não pode guardar a referência morta
        /// e furar a fachada chamando método nela depois.</summary>
        internal static HudCustomizeController RegisteredController =>
            s_Controller != null ? s_Controller : null;

        /// <summary>Transição/minimização/edição em curso (Build reentrante).</summary>
        internal static bool IsTransitioning => s_Transitioning;

        public static void Open()
        {
            // Dono capturado antes de qualquer callback: assinante
            // do Open pode desregistrar/trocar o dono, e reler
            // s_Controller depois consultaria o errado (ou null).
            HudCustomizeController controller = s_Controller;
            if (controller == null)
            {
                Debug.LogWarning(
                    "[HudMobile] Personalizar HUD ainda não foi construído.");
                return;
            }
            if (s_Transitioning || controller.IsOpen) return;
            s_Transitioning = true;
            System.Exception first = null;
            try
            {
                try { controller.Open(); }
                catch (System.Exception ex) { first = ex; }
                // Só limpa se abriu de verdade: abertura recusada (ex.:
                // raiz ausente) não pode comer o toque em curso do jogo.
                // Look acumulado antes do toque na engrenagem morre aqui,
                // antes de qualquer handler consumi-lo com o editor
                // aberto. Abertura quebrou no meio (IsOpen pode já estar
                // true com produtores ainda ligados): limpa também, sem
                // a quarentena mascarar a causa original.
                if (first != null || controller.IsOpen)
                    ClearPreservingFirst(ref first);
            }
            finally
            {
                s_Transitioning = false;
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>Fecha salvando (save=true) ou descartando (save=false).</summary>
        public static void Close(bool save)
        {
            // Dono capturado (ver Open): a quarentena prévia dispara
            // assinante que pode desregistrar/trocar o dono — sem a
            // captura, o Close(save) abaixo caía no dono novo
            // fechado (e o antigo já tinha sido descartado pela
            // troca) ou em null.
            HudCustomizeController controller = s_Controller;
            if (controller == null || s_Transitioning ||
                !controller.IsOpen)
                return;
            s_Transitioning = true;
            System.Exception first = null;
            try
            {
                // Quarentena ANTES também (sanduíche, como em
                // SetPanelMinimized): salvar/descartar no controlador
                // dispara assinantes (Changed/PlayerPrefs/apply) de
                // forma síncrona ANTES da quarentena dele no finally,
                // e um handler consumindo latch velho de tiro/Move/
                // look/mira-espelho aí vazaria gameplay ainda com o
                // editor aberto — limpar só depois não desfaz o tiro/
                // giro já consumido. Com o editor aberto os produtores
                // estão desligados, então nada legítimo se perde.
                // Se a quarentena prévia lançar, o fechar não roda
                // (editor segue aberto p/ tentar de novo), mas a
                // limpeza de depois roda mesmo assim.
                try { ClearGameplayBridgeInput(); }
                catch (System.Exception ex) { first = ex; }
                // Só fecha quem ainda está aberto: se a quarentena
                // prévia trocou o dono, a troca já descartou este
                // (fechar de novo não salva) e o novo não é fechado
                // por um Salvar que não era dele.
                if (first == null && controller.IsOpen)
                {
                    try { controller.Close(save); }
                    catch (System.Exception ex) { first = ex; }
                }
                // O controlador religa os produtores e limpa a ponte;
                // limpar de novo DEPOIS cobre escrita feita por OnEnable
                // de produtor durante a religação. O dedo que tocou
                // Salvar/Cancelar segue abaixado sobre o HUD: sem latch
                // de tiro/movimento nem look acumulado, ele não atira,
                // anda nem gira até um toque novo de verdade.
                // Fechamento quebrou no meio (produtores podem já ter
                // religado): limpa também, sem mascarar a causa.
                if (first != null || !controller.IsOpen)
                    ClearPreservingFirst(ref first);
            }
            finally
            {
                s_Transitioning = false;
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        public static void Toggle()
        {
            if (s_Controller == null)
            {
                Debug.LogWarning(
                    "[HudMobile] Personalizar HUD ainda não foi construído.");
                return;
            }
            // Mesmo comportamento do controlador (abrir / fechar
            // descartando), mas passando pela quarentena acima — é o
            // caminho real da engrenagem. No meio de uma transição o
            // IsOpen ainda é o estado velho: decidir a direção por ele
            // inverteria o toque reentrante, então nem decide.
            if (s_Transitioning) return;
            if (s_Controller.IsOpen) Close(save: false);
            else Open();
        }

        /// <summary>Painel de opções minimizado num ícone (editor
        /// aberto). Editor fechado é sempre false: estado minimizado
        /// velho do controlador (fechado por OnDisable/direto sem
        /// zerar) não vaza p/ a fachada nem inverte o
        /// TogglePanelMinimized da próxima abertura.</summary>
        public static bool PanelMinimized =>
            s_Controller != null && s_Controller.IsOpen &&
            s_Controller.PanelMinimized;

        /// <summary>
        /// Minimiza/reabre o painel de opções (Restaurar/Salvar) sem
        /// perder a edição. Com o editor fechado é no-op: mexer no
        /// cluster/ícone ocultos não pode deixar estado para a próxima
        /// abertura (que sempre começa expandida, como antes). Durante a
        /// transição também é no-op: evento reentrante não mexe no painel
        /// que está nascendo/morrendo.
        /// </summary>
        public static void SetPanelMinimized(bool minimized)
        {
            // Dono capturado (ver Open): sem isto, troca de dono na
            // quarentena prévia minimizava o painel do dono novo
            // fechado e deixava o estado p/ a próxima abertura dele.
            HudCustomizeController controller = s_Controller;
            if (s_Transitioning || controller == null ||
                !controller.IsOpen)
                return;
            // Minimizar/reabrir também é transição p/ a trava: o
            // SetActive do cluster/ícone e o UpdateCluster disparam
            // OnEnable/OnDisable/slider de forma síncrona, e um evento
            // reentrante (fechar/abrir/minimizar de novo/editar) no
            // meio mexeria no painel meio trocado — fechar aqui dentro
            // religaria produtores e o retorno abaixo ainda trataria o
            // toque como "dentro do editor". Com a trava, reentrância
            // pela fachada é no-op, como em Open/Close.
            s_Transitioning = true;
            System.Exception first = null;
            try
            {
                // Quarentena ANTES também (sanduíche, como a mira em
                // ClearGameplayBridgeInput): o SetActive do cluster/
                // ícone e o UpdateCluster abaixo disparam OnEnable/
                // OnDisable/slider de forma síncrona, e um handler
                // desses consumindo latch velho de tiro/Move/look ou
                // mira-espelho no meio da troca vazaria gameplay com o
                // editor aberto — limpar só depois não desfaz o tiro/
                // giro já consumido. Com o editor aberto os produtores
                // estão desligados, então nada legítimo se perde aqui;
                // a limpeza de depois mata o que for escrito DURANTE.
                // Quarentena prévia lançando: o painel não mexe, mas
                // a limpeza de depois roda mesmo assim.
                try { ClearGameplayBridgeInput(); }
                catch (System.Exception ex) { first = ex; }
                // Revalida posse/abertura depois da quarentena:
                // dono trocado/desregistrado ou editor fechado no
                // meio não recebe o minimizar (a quarentena de
                // fecho abaixo roda mesmo assim).
                if (first == null && s_Controller == controller &&
                    controller.IsOpen)
                {
                    try { controller.SetPanelMinimized(minimized); }
                    catch (System.Exception ex) { first = ex; }
                }
                // Quarentena mesmo se o SetActive/UpdateCluster lançar
                // (antes, exceção aqui pulava a limpeza e o latch do
                // toque no ícone/painel vazava p/ o Salvar/Cancelar
                // seguinte) e mesmo se o editor fechou no meio: limpar
                // com produtores religados só come o toque em curso,
                // que é justamente o que não pode virar tiro/mira/look.
                // Só visual p/ a edição: seleção, alças e prévia não
                // mudam; CrouchToggled fica (postura). A trava só cai
                // depois da limpeza: assinante de AimingChanged durante
                // o reset não reabre/minimiza no meio da quarentena, e
                // a falha dela não mascara a do minimizar/reabrir.
                ClearPreservingFirst(ref first);
            }
            finally
            {
                s_Transitioning = false;
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        // Aliases do painel minimizável: nenhum caminho próprio —
        // todos caem em SetPanelMinimized/PanelMinimized acima, com a
        // mesma trava anti-reentrância e o mesmo sanduíche de
        // quarentena (minimizar/reabrir nunca vaza input, nem pelo
        // alias). Toggle decide pelo estado atual fora de transição;
        // no meio de uma, SetPanelMinimized já é no-op.
        /// <summary>Alias de <see cref="PanelMinimized"/>.</summary>
        public static bool IsPanelMinimized => PanelMinimized;

        /// <summary>Alias de SetPanelMinimized(true).</summary>
        public static void MinimizePanel() => SetPanelMinimized(true);

        /// <summary>Alias de SetPanelMinimized(false): reabre o
        /// painel de opções (não confundir com Restaurar padrões).</summary>
        public static void ExpandPanel() => SetPanelMinimized(false);

        /// <summary>Alterna minimizado/expandido pela quarentena.</summary>
        public static void TogglePanelMinimized() =>
            SetPanelMinimized(!PanelMinimized);

        /// <summary>Opacidade (0,15–1,0) de um elemento, aplicada na hora.
        /// Fora da faixa é clampada pelo controlador (Sanitize); NaN/
        /// infinito viram 1,0. Com o editor aberto é prévia (Salvar
        /// persiste, Cancelar desfaz); persist=true grava já.</summary>
        public static bool SetElementAlpha(string elementId, float alpha,
            bool persist = false)
        {
            if (!CanEditElement(elementId)) return false;
            // Dono capturado: a lambda relendo s_Controller depois
            // da quarentena prévia editava o dono novo se um
            // assinante trocasse o registro no meio.
            HudCustomizeController controller = s_Controller;
            return EditElement(controller, () =>
                controller.SetElementAlpha(elementId, alpha, persist));
        }

        /// <summary>Tamanho (escala 0,60–1,60) de um elemento, aplicado
        /// na hora — simétrico ao <see cref="SetElementAlpha"/>: antes a
        /// fachada só expunha transparência e o tamanho só era ajustável
        /// pelo slider/alça do overlay ou furando a fachada via
        /// <see cref="Controller"/>. Fora da faixa é clampado pelo
        /// controlador (Sanitize, com clamp de tela); NaN/infinito viram
        /// 1,0. Prévia enquanto o editor está aberto: persiste no Salvar
        /// e o Cancelar desfaz (o controlador não tem persist aqui).</summary>
        public static bool SetElementScale(string elementId, float scale)
        {
            if (!CanEditElement(elementId)) return false;
            HudCustomizeController controller = s_Controller;
            return EditElement(controller, () =>
                controller.SetElementScale(elementId, scale));
        }

        // Edição delegada sob a mesma trava das transições: aplicar
        // tamanho/opacidade sincroniza alças/sliders (UpdateCluster
        // escreve slider.value, que dispara onValueChanged) e um
        // evento reentrante fechar/abrir/minimizar/editar no meio
        // salvaria/descartaria a prévia meio aplicada ou religaria
        // produtores com o editor aberto. Reentrância pela fachada
        // vira no-op até a edição terminar. Com o editor ABERTO a
        // edição também é sanduíche de quarentena (como minimizar):
        // sincronizar alças/sliders dispara onValueChanged/Changed de
        // forma síncrona, e handler consumindo/escrevendo latch de
        // tiro/Move/look/mira-espelho aí vazaria gameplay com o
        // editor aberto (produtores desligados: nada legítimo se
        // perde). Com o editor FECHADO (persist programático) não
        // limpa: não pode comer o toque em curso do jogo.
        private static bool EditElement(
            HudCustomizeController controller,
            System.Func<bool> edit)
        {
            bool wasOpen = controller != null && controller.IsOpen;
            s_Transitioning = true;
            System.Exception first = null;
            bool result = false;
            try
            {
                if (wasOpen)
                {
                    try { ClearGameplayBridgeInput(); }
                    catch (System.Exception ex) { first = ex; }
                }
                // Revalida a posse depois da quarentena: dono
                // trocado/desregistrado no meio não recebe a edição
                // (prévia/persist iria p/ o controlador errado) e o
                // retorno false diz que nada foi aplicado.
                if (first == null && s_Controller == controller)
                {
                    try { result = edit(); }
                    catch (System.Exception ex) { first = ex; }
                }
                // Limpa também se a edição lançou ou se o editor
                // abriu/fechou no meio por caminho direto: latch
                // escrito durante a sincronização não atravessa, e a
                // falha da quarentena não mascara a da edição.
                if (wasOpen || IsOpen)
                    ClearPreservingFirst(ref first);
            }
            finally { s_Transitioning = false; }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
            return result;
        }

        // Porta única da edição pela fachada (transparência e tamanho):
        // controlador vivo, fora de transição e id que não seja a mira.
        private static bool CanEditElement(string elementId)
        {
            // Mira central nunca editável (correção do Fabio): rejeitada
            // já na fachada, antes de qualquer delegação — o controlador
            // também rejeita e ela nem entra no catálogo/entradas, mas
            // nenhum caminho público pode mover/redimensionar/apagar a
            // mira, mesmo se um dia ela voltar ao catálogo. Mesma regra
            // de token do controlador/catálogo (ver IsNonEditableId):
            // a regra anterior da fachada era mais fraca que a deles e
            // deixava "aimpoint"/"aim-point"/"cross-hair"/
            // "reticulocentral"/"mira2"/"mirinha"/"mi-ra" passarem,
            // dependendo só da trava do controlador. O botão de mirar
            // ("aim-button", "mirar", "BotaoMirar") NÃO entra: controle
            // comum editável.
            if (IsNonEditableId(elementId)) return false;
            // No meio da abertura/fechamento não se edita (nem persiste):
            // o snapshot/layout está sendo fotografado ou restaurado.
            if (s_Transitioning) return false;
            return s_Controller != null;
        }

        // Null/vazio/só separadores ou mira/alias: id que a fachada
        // nunca edita. União das regras do controlador (IsCrosshairId),
        // das alças (HudHandlePointerClaim.IsCrosshairId) e da loja
        // (HudLayoutStore.IsCrosshairId), sem ficar atrás de nenhum —
        // a fachada já foi a mais fraca em auditorias anteriores:
        // sem a normalização de grafia escapavam largura cheia,
        // zero-width, acento combinante e homóglifo; sem o leet de
        // símbolo/dígito escapavam "mir@"/"@impoint"/"cro$$hair"/
        // "6unsight"/"r3t1c1e" (1=i e l) /"$ight"/"si#ht"; sem as
        // duas leituras do homóglifo ambíguo escapava a leitura não
        // escolhida ("croсshair" с=s, "miрa" р=r, "crossхair" х=h,
        // "guнsight" н=n, "gуnsight" у=u, "croσshair" σ=s,
        // "crωsshair" ω=o, "гunsight" г=g, "mиra" и=i,
        // "reticлe" л=l, "gոnsight" ո=u, "croսshair" ս=s,
        // "մira" մ=m — μ/Η idem); e sem a união de tabelas
        // escapavam cherokee/lisu/armênio ("Ꮇira", "ꓟira",
        // "mիra"), ħ/ŋ/ŧ/Ɔ, λ ("reticλe"), dígito de outro
        // sistema ("m١ra") e cercado ("m①ra", sem depender do
        // FormKD do runtime). Auditoria seguinte: faltavam o
        // "reticule" legado, o §=s ("§ight"/"cro§§hair"), a
        // segunda leitura só-letras p/ dígito/símbolo inserido
        // ("cross2hair"/"mi1ra"), o sight partido por token sem
        // letra ou símbolo inserido ("si-2-ght"/"si§ght") e
        // romano/ɰ/ɒ ("Ⅿira"/"ɰira"/"mirɒ") — todos já barrados
        // por controlador/loja/alças e escapando só da fachada.
        // Auditoria seguinte (união de tabelas refeita): faltavam
        // ×/✕/✖/╳/✗/✘=x + termo "xhair" ("×hair"/"cross×hair"), vertical ¡/¦/│/ǀ/ǁ/∣/❘
        // como '|' i/l ("m¡ra"/"retic│e"), °/º/ɤ=o, Ƈ=c, ʅ/ℓ=l,
        // ª=a, µ=μ, ℹ=i, ℮=e e letra cercada/parentesada BMP
        // (ⓜira/⒨ira, sem depender do FormKD) — idem.
        // Auditoria seguinte: faltavam o token "mira" explícito
        // ("mira-r"/"mirad-a"/"MiraR"/"mir@ar"/"miradæ" — o
        // plano virava mirar/mirada e a whitelist cobria), as
        // leituras extras da loja (ɣ=r/g, и=i/n/u, ո=n/u/o:
        // "ɣunsight"/"gиnsight"/"aimpոint"), o sight partido
        // com token sem letra de 2+ caracteres ("s-11-ght"/
        // "sigh-77", DP de formas da loja), o sight com
        // símbolo/dígito separador ou inserido ("gu@sight"/
        // "gu1sight"/"s1ight"/"in5ight"), a cobertura estrita
        // da whitelist ("@mirar"/"ad@mirar"/"miraг" barram) e o
        // token inserido qualquer no sight partido
        // ("si-foo-ght") — idem. Diferencial contra as três
        // regras vizinhas (61 mil ids mutados/aleatórios):
        // nenhum id barrado por vizinho escapa da fachada.
        // Auditoria seguinte: faltava a mira/acessório em inglês
        // que catálogo (ForbiddenTokens/GluedForbiddenTerms) e
        // loja (CrosshairWords/SplitCrosshairTerms/compostos
        // colados) já barravam — "scope"/"scopes"/"scoped"/
        // "optic"/"optics"/"reddot"/"red-dot" escapavam daqui
        // p/ SetElementAlpha/Scale dependendo só do controlador,
        // inclusive token inteiro ("player-scope"), partido
        // ("sco-pe"/"op-tic"), leet ("sc0pe"/"5cope"/"r3dd0t"),
        // inserido ("sc1ope"/"red2dot") e composto de HUD colado
        // ("scopebutton"/"opticcard"). Alinhado sem termo solto
        // no texto plano: "escopeta"/"telescope"/"microscope"/
        // "optical"/"optica" NÃO são a mira e passam (scope/
        // optic só token inteiro/partido ou nos compostos de
        // HUD; reddot colado é inequívoco, como nos vizinhos).
        // Termo inequívoco colado no texto plano (crosshair/xhair/
        // reticle/reticulo/reticula/reticule/aimpoint/gunsight/
        // ironsight/reddot, os compostos scope/optic+bar/button/
        // icon/slot/panel/menu/card e os sinônimos aimdot/
        // centerdot/centredot/graticule/graticula/crosswire/
        // sightline/mirilla/mirino — separador, camelCase, leet
        // e homóglifo não disfarçam), "mira"/"mirinh" fora da
        // whitelist do botão ("mi-ra", "mirinha", "miracentral";
        // "mirar"/"mirada"/"BotaoMirar"/"m1rar" passam) e token
        // inteiro/partido sight(s)/scope(s)/scoped/optic(s)/
        // reddot(s) ("sight2", "si-ght", "s1ght", "player-scope",
        // "sco-pe", "op-tic", "red-dot"; "insight"/"oversight"/
        // "ins-ight"/"minimap"/"escopeta"/"telescope"/"optical"
        // não casam).
        private static bool IsNonEditableId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return true;
            string normalized = NormalizeIdText(elementId);
            // Texto plano: alfanumérico + símbolo-leet (separador
            // some; símbolo-leet pode ser a letra ou só separador,
            // quem decide é o MatchAliasAt).
            var flatBuilder = new StringBuilder(normalized.Length);
            bool hasLetterOrDigit = false;
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if (char.IsLetterOrDigit(c)) hasLetterOrDigit = true;
                if (char.IsLetterOrDigit(c) || IsLeetSymbol(c))
                    flatBuilder.Append(NormalizeGluedChar(c));
            }
            // Só separadores/símbolos (" ", "---", "@"): nenhum
            // elemento tem esse id; não delega p/ o controlador.
            if (!hasLetterOrDigit) return true;
            string flat = flatBuilder.ToString();
            if (FlatHasCrosshairTerm(flat)) return true;
            // Dígito/símbolo INSERIDO no meio do termo
            // ("cross2hair", "mi2ra", "mi1ra", "cro0sshair",
            // "si§ght" não — esse é substituição): na forma cheia
            // ele vira letra a mais ou quebra o termo e o
            // MatchAliasAt só pula símbolo-leet, nunca dígito;
            // só-letras (placeholder ambíguo é letra e fica) o
            // termo volta — mesma segunda leitura do controlador/
            // loja/alças, que a fachada não tinha. "mirar1"/
            // "aim-button"/"insight" seguem passando: só-letras é
            // "mirar" (whitelist), "aimbutton" e "insight" (sight
            // sozinho não é termo plano).
            var lettersBuilder = new StringBuilder(flat.Length);
            foreach (char c in flat)
                if (char.IsLetter(c)) lettersBuilder.Append(c);
            string lettersOnly = lettersBuilder.ToString();
            if (lettersOnly.Length != flat.Length &&
                FlatHasCrosshairTerm(lettersOnly))
                return true;
            // Mira exata sem pular símbolo: no plano comum o
            // MatchAliasAt pula símbolo-leet e a whitelist cobria
            // "mir-@-ada"/"mir-2-@" (plano mir@ada/mir2@), que
            // loja/alças barram — símbolo que completa o "mira"
            // não é separador pulável. Leitura estrita do plano e
            // do plano sem dígitos (símbolo fica: "mir@" é mira);
            // "mir@r"/"admirar"/"mirada@" seguem cobertos pelo
            // prefixo exato da whitelist.
            if (ContainsUncoveredMiraStrict(flat)) return true;
            var noDigitBuilder = new StringBuilder(flat.Length);
            foreach (char c in flat)
                if (!char.IsDigit(c)) noDigitBuilder.Append(c);
            if (noDigitBuilder.Length != flat.Length &&
                ContainsUncoveredMiraStrict(noDigitBuilder.ToString()))
                return true;
            // Tokens (separador, camelCase e letra↔dígito; símbolo-
            // leet é caractere de token, como na loja, p/ "$ight"/
            // "si#ht"/"$cope" não partirem em pedaços inocentes): o
            // sight/scope/optic/reddot inteiro/partido e o token
            // "mira" precisam deles — os outros termos já caem no
            // texto plano acima (scope/optic soltos NÃO caem lá:
            // "escopeta"/"telescope"/"optical" contêm o termo).
            // Todo token vale, inclusive o partido só por
            // camelCase: "MiraR"/"MiradA" têm token "Mira"/"Mirad"
            // explícito e os vizinhos barram (id real do botão é
            // "aim-button"/"BotaoMirar", sem esse camelCase).
            var tokens =
                new System.Collections.Generic.List<string>();
            var token = new StringBuilder();
            for (int i = 0; i <= normalized.Length; i++)
            {
                char c = i < normalized.Length ? normalized[i] : '\0';
                bool tokenChar = i < normalized.Length &&
                    (char.IsLetterOrDigit(c) || IsLeetSymbol(c));
                bool camelBoundary = tokenChar && token.Length > 0 &&
                    char.IsUpper(c) &&
                    (char.IsLower(normalized[i - 1]) ||
                     (char.IsUpper(normalized[i - 1]) &&
                      i + 1 < normalized.Length &&
                      char.IsLower(normalized[i + 1])));
                // Dígito-disfarce é letra p/ o token (como na
                // loja/alças); só dígito sem letra correspondente
                // (2/8) separa letra↔dígito ("mira2" continua
                // token "mira"; "M1iraR" é token "M1ira" + "R").
                bool boundary = !tokenChar ||
                    (token.Length > 0 &&
                     (IsTokenDigit(c) !=
                          IsTokenDigit(normalized[i - 1]) ||
                      camelBoundary ||
                      (char.IsUpper(c) &&
                       char.IsDigit(normalized[i - 1]))));
                if (boundary && token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Length = 0;
                }
                if (tokenChar)
                    token.Append(NormalizeGluedChar(c));
            }
            if (TokensMatchSightOrAccessory(tokens)) return true;
            // Token com "mira"/"mirinh" fora da whitelist do
            // botão: no texto plano a whitelist cobria "mira-r"/
            // "mira-da"/"mirad-a"/"mira-ndo"/"MiraR"/"mir@ar"/
            // "mira@r"/"miradæ" (o plano vira mirar/mirada/
            // mirando), mas o token explícito é a mira — mesma
            // regra do controlador/loja/alças, que já barravam
            // todos estes e da fachada escapavam p/ edição.
            // Whitelist exata em qualquer grafia ("mir@r",
            // "m1rar", "mirar1", "BotaoMirar") continua passando;
            // símbolo inserido ("m|irar"/"m@irar") não é grafia
            // da whitelist e barra, como no controlador.
            foreach (string t in tokens)
                if (TokenHasUncoveredMira(t)) return true;
            // Token sem letra entre os pedaços não separa os
            // vizinhos ("si-2-ght", "si2ght", "si-§-ght",
            // "sco-2-pe") e símbolo-leet inserido dentro do token
            // também não ("si§ght"/"si$ght"/"sc@ope": no
            // controlador/loja o símbolo é fronteira e os pedaços
            // juntam; aqui ele é caractere de token, então a
            // segunda leitura tira os símbolos de cada token e
            // descarta token só de dígito/símbolo). A primeira
            // leitura fica: símbolo/dígito-disfarce também é letra
            // ("§ight"/"s1-ght"/"$cope" só casam com ele valendo
            // s/i). "ins-2-ight"/"ins$ight"/"e-scopeta" continuam
            // passando: a junção é "insight"/"escopeta", nunca o
            // termo — TokenMatchesSightOrAccessory é exato, não
            // contém.
            var letterTokens =
                new System.Collections.Generic.List<string>();
            foreach (string t in tokens)
            {
                var stripped = new StringBuilder(t.Length);
                bool hasLetter = false;
                foreach (char c in t)
                {
                    if (char.IsLetter(c)) hasLetter = true;
                    if (!IsLeetSymbol(c)) stripped.Append(c);
                }
                if (hasLetter) letterTokens.Add(stripped.ToString());
            }
            if (TokensMatchSightOrAccessory(letterTokens)) return true;
            // Símbolo-leet/dígito também pode ser só separador ou
            // inserido dentro do token ("gu@sight", "gu1sight",
            // "s1ight", "in5ight", "sight@foo", "player@scope",
            // "sc1ope", "s1cope"): com eles como caractere de
            // token (leitura acima, p/ "$ight"/"s1ght"/"$cope") o
            // termo colado no prefixo/sufixo não casa e a junção
            // de vizinhos nunca acontece — segunda leitura
            // partindo os tokens nos símbolos (descartados) e nas
            // fronteiras de dígito (dígito fica como peça:
            // "5"+"ight" é sight e "5"+"cope" é scope por alias,
            // como no controlador/loja). "ins@ight"/"ins1ight"
            // continuam passando: a junção é "insight".
            var splitTokens =
                new System.Collections.Generic.List<string>();
            foreach (string t in tokens)
            {
                var piece = new StringBuilder();
                foreach (char c in t)
                {
                    if (IsLeetSymbol(c))
                    {
                        if (piece.Length > 0)
                        {
                            splitTokens.Add(piece.ToString());
                            piece.Length = 0;
                        }
                    }
                    else
                    {
                        if (piece.Length > 0 &&
                            char.IsDigit(c) !=
                                char.IsDigit(piece[piece.Length - 1]))
                        {
                            splitTokens.Add(piece.ToString());
                            piece.Length = 0;
                        }
                        piece.Append(c);
                    }
                }
                if (piece.Length > 0)
                    splitTokens.Add(piece.ToString());
            }
            if (TokensMatchSightOrAccessory(splitTokens)) return true;
            var splitLetterTokens =
                new System.Collections.Generic.List<string>();
            foreach (string t in splitTokens)
            {
                bool hasLetter = false;
                foreach (char c in t)
                    if (char.IsLetter(c)) hasLetter = true;
                if (hasLetter) splitLetterTokens.Add(t);
            }
            if (TokensMatchSightOrAccessory(splitLetterTokens)) return true;
            // Token sem letra de 2+ caracteres entre os pedaços é
            // ambíguo: um caractere dele pode ser a letra que
            // falta e o resto só inserido ("s-11-ght"/"s-!!-ght"/
            // "sigh-77"/"s-1-1-ght") — descartar o token inteiro
            // (leitura acima) deixava "sght"/"sigh" e a junção
            // cheia ("s11ght") não casa por alias. DP da loja
            // sobre as formas de cada token (cheia, sem sufixo,
            // só-letras; sem letra: vazia e cada caractere
            // sozinho), exigindo 2+ tokens p/ "insight"/
            // "escopeta"/"optical" (um token só) passarem. Idem
            // scope/optic partidos com token inserido qualquer
            // ("sco-foo-pe"/"op-foo-tic"), como na loja.
            return SplitSightOrAccessoryToken(tokens);
        }

        // Dígito que separa token: só o sem disfarce de letra
        // (2=z e 8=b valem letra no alias, mas loja/alças os
        // tratam como dígito p/ fronteira — "mira2" é token
        // "mira"; os demais dígitos são letra do token).
        private static bool IsTokenDigit(char c)
        {
            return c == '2' || c == '8';
        }

        // Termo casa a partir de start caractere a caractere,
        // sem pular símbolo-leet (diferente do MatchAliasAt).
        private static bool MatchExactAt(string text, int start,
            string term)
        {
            if (start + term.Length > text.Length) return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(text[start + i], term[i]))
                    return false;
            return true;
        }

        // "mira"/"mirinh" exato no texto fora da whitelist do
        // botão, sem pular símbolo (ver IsNonEditableId).
        private static bool ContainsUncoveredMiraStrict(string flat)
        {
            for (int start = 0; start < flat.Length; start++)
            {
                if (!CharMatchesAlias(flat[start], 'm')) continue;
                if (MatchExactAt(flat, start, "mirinh")) return true;
                if (!MatchExactAt(flat, start, "mira")) continue;
                bool covered = false;
                foreach (string allowed in MiraAllowedWords)
                    if (MatchExactAt(flat, start, allowed))
                    {
                        covered = true;
                        break;
                    }
                if (!covered) return true;
            }
            return false;
        }

        // Token com "mira"/"mirinh" fora da whitelist do botão
        // (ver IsNonEditableId): símbolo-leet na ponta é
        // sufixo/prefixo, não letra ("mira@"/"@mira" são a mira;
        // "mirada@" é o botão; "@mirar" barra no plano, cobertura
        // estrita). A ocorrência pode ser
        // interna ("admir@ar"/"admira@r": no plano a whitelist
        // cobria pulando o símbolo, mas loja/alças barram);
        // "admirar"/"admirando"/"admirarfoo" seguem o botão.
        // Cobertura é exata por caractere (alias), sem pular
        // símbolo inserido: "m|irar"/"mir|ada"/"m@irar" barram
        // como no controlador. Ocorrência no início do token
        // exige a palavra inteira ("miradæ"/"mirad@a" são a
        // mira); interna, basta o prefixo exato da whitelist.
        private static bool TokenHasUncoveredMira(string token)
        {
            int start = 0;
            int end = token.Length;
            while (start < end && IsLeetSymbol(token[start])) start++;
            while (end > start &&
                   (char.IsDigit(token[end - 1]) ||
                    IsLeetSymbol(token[end - 1]))) end--;
            if (end <= start) return false;
            string word = token.Substring(start, end - start);
            // Token cheio é a mira com símbolo completando a
            // letra ("mir@" em "mir@-r": despido vira "mir" e
            // escapava; loja/alças julgam a forma cheia exata).
            string full = token.Substring(start);
            if (ExactAliasMatch(full, "mira") ||
                ExactAliasMatch(full, "mirinha"))
                return true;
            // Só-letras do token é a mira ("M1ira" em "M1iraR":
            // dígito inserido, loja/alças julgam as letras).
            var letters = new StringBuilder(word.Length);
            foreach (char c in word)
                if (char.IsLetter(c)) letters.Append(c);
            if (ExactAliasMatch(letters.ToString(), "mira") ||
                ExactAliasMatch(letters.ToString(), "mirinha"))
                return true;
            for (int at = 0; at < word.Length; at++)
            {
                // Início do token: detecção com símbolo pulável
                // ("m|irar" é mira disfarçada); interna, só
                // ocorrência exata ("adm@irar"/"ad@mirar" são o
                // botão, símbolo inserido antes do "mirar").
                bool detected = at == 0
                    ? MatchAliasAt(word, 0, "mira") ||
                      MatchAliasAt(word, 0, "mirinh")
                    : CharMatchesAlias(word[at], 'm') &&
                      (MatchExactAt(word, at, "mira") ||
                       MatchExactAt(word, at, "mirinh"));
                if (!detected) continue;
                if (at > 0 && MatchExactAt(word, at, "mirinh"))
                    return true;
                string rest = word.Substring(at);
                bool covered = false;
                foreach (string allowed in MiraAllowedWords)
                {
                    // Início: palavra inteira exata ("miradæ"/
                    // "mirad@a" são a mira). Interna: prefixo
                    // exato da whitelist, ou resto que é prefixo
                    // dela e o token seguinte completa
                    // ("admira-r"/"admira-da" são o botão).
                    if (at == 0
                            ? ExactAliasMatch(rest, allowed)
                            : MatchExactAt(rest, 0, allowed) ||
                              (rest.Length < allowed.Length &&
                               MatchExactAt(rest, 0,
                                   allowed.Substring(0,
                                       rest.Length))))
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered) return true;
            }
            return false;
        }

        // Termos partidos aceitos e a forma longa de cada um p/
        // a poda por prefixo (a forma longa cobre o singular:
        // prefixo de "sights"/"scoped"/"optics" também é caminho
        // p/ "sight"/"scope"/"optic") — mesma lista da loja
        // (SplitCrosshairTerms). "reddot" fica fora: colado no
        // texto plano ele já barra qualquer partido ("red-do-t"
        // vira "reddot" no plano), como nos vizinhos.
        private static readonly string[] SplitSightOrAccessoryTerms =
        {
            "sight", "sights", "scope", "scopes", "scoped",
            "optic", "optics",
        };

        private static readonly string[] SplitSightOrAccessoryLongForms =
        {
            "sights", "scoped", "optics",
        };

        // "sight"/"scope"/"optic" (e plurais/scoped) partido
        // entre tokens VIZINHOS, em qualquer forma de cada token:
        // DP sobre os prefixos parciais que ainda podem virar o
        // termo por alias. Exigir 2+ tokens separa isto de
        // "insight"/"oversight"/"escopeta"/"telescope"/
        // "microscope"/"optical" (termo dentro de um token só,
        // que passa) e o prefixo poda "ins-ight" (começa "ins",
        // nunca vira "sight") e "e-scopeta" ("e" não é prefixo
        // e "scopeta" não cabe no termo).
        private static bool SplitSightOrAccessoryToken(
            System.Collections.Generic.List<string> tokens)
        {
            var tokenForms =
                new System.Collections.Generic.List<string[]>();
            foreach (string raw in tokens)
            {
                int end = raw.Length;
                while (end > 0 && (char.IsDigit(raw[end - 1]) ||
                       IsLeetSymbol(raw[end - 1]))) end--;
                var letters = new StringBuilder(raw.Length);
                foreach (char c in raw)
                    if (char.IsLetter(c)) letters.Append(c);
                var forms =
                    new System.Collections.Generic.List<string>();
                AddTokenForm(forms, raw);
                AddTokenForm(forms, raw.Substring(0, end));
                AddTokenForm(forms, letters.ToString());
                if (letters.Length == 0)
                {
                    AddTokenForm(forms, string.Empty);
                    foreach (char c in raw)
                        AddTokenForm(forms, c.ToString());
                }
                // Todo token vale vazio no partido (formas da
                // loja): token misto ("si-1a-ght"), de um
                // caractere ("si-x-ght") ou só de letras
                // ("si-foo-ght"/"s-xy-ight"/"sco-foo-pe") pode ser
                // só inserido entre os pedaços — si/ght e sco/pe
                // não são palavras. "insight"/"design-height"/
                // "escopeta"/"optical" seguem passando: o DP exige
                // 2+ tokens e prefixo válido a cada passo. Token
                // misto idem cada dígito/símbolo sozinho
                // ("s-1a-ght" = s + 1(i) + ght).
                bool hasDigitOrSymbol = false;
                foreach (char c in raw)
                    if (!char.IsLetter(c)) hasDigitOrSymbol = true;
                AddTokenForm(forms, string.Empty);
                if (hasDigitOrSymbol)
                    foreach (char c in raw)
                        if (!char.IsLetter(c))
                            AddTokenForm(forms, c.ToString());
                tokenForms.Add(forms.ToArray());
            }
            var partials =
                new System.Collections.Generic.List<string>();
            var partialTokens =
                new System.Collections.Generic.List<int>();
            for (int i = 0; i < tokenForms.Count; i++)
            {
                var next =
                    new System.Collections.Generic.List<string>();
                var nextTokens =
                    new System.Collections.Generic.List<int>();
                var seen =
                    new System.Collections.Generic.HashSet<string>();
                for (int s = -1; s < partials.Count; s++)
                {
                    string source = s < 0 ? string.Empty : partials[s];
                    int used = s < 0 ? 0 : partialTokens[s];
                    foreach (string form in tokenForms[i])
                    {
                        string built = source + form;
                        if (built.Length > 6 ||
                            !IsSplitTermPrefix(built))
                            continue;
                        int usedTokens = used + 1;
                        if (usedTokens >= 2 &&
                            IsSplitSightOrAccessoryTerm(built))
                            return true;
                        string key = built + "|" +
                            (usedTokens >= 2 ? "2" : "1");
                        if (seen.Add(key))
                        {
                            next.Add(built);
                            nextTokens.Add(usedTokens);
                        }
                    }
                }
                partials = next;
                partialTokens = nextTokens;
            }
            return false;
        }

        private static void AddTokenForm(
            System.Collections.Generic.List<string> forms, string form)
        {
            if (!forms.Contains(form)) forms.Add(form);
        }

        private static bool IsSplitSightOrAccessoryTerm(string text)
        {
            foreach (string term in SplitSightOrAccessoryTerms)
                if (ExactAliasMatch(text, term)) return true;
            return false;
        }

        // O texto ainda pode virar um termo partido por alias?
        private static bool IsSplitTermPrefix(string text)
        {
            foreach (string term in SplitSightOrAccessoryLongForms)
            {
                if (text.Length > term.Length) continue;
                bool prefix = true;
                for (int i = 0; i < text.Length; i++)
                    if (!CharMatchesAlias(text[i], term[i]))
                    {
                        prefix = false;
                        break;
                    }
                if (prefix) return true;
            }
            return false;
        }

        // Termo inequívoco colado no texto plano (inclui
        // "reticule", alias legado que controlador/loja/alças já
        // barravam e a fachada não: não contém "reticle") ou
        // "mira"/"mirinh" fora da whitelist do botão.
        private static bool FlatHasCrosshairTerm(string flat)
        {
            // "xhair": ×/✕/✖/╳/✗/✘ viram x na normalização, então
            // "×hair" (cross abreviado) e "cross×hair" (× inserido)
            // caem aqui — sem o termo, mapear ×=x não barrava nada,
            // pois nenhum termo acima contém x.
            return ContainsAlias(flat, "crosshair") ||
                   ContainsAlias(flat, "xhair") ||
                   ContainsAlias(flat, "reticle") ||
                   ContainsAlias(flat, "reticulo") ||
                   ContainsAlias(flat, "reticula") ||
                   ContainsAlias(flat, "reticule") ||
                   ContainsAlias(flat, "aimpoint") ||
                   ContainsAlias(flat, "gunsight") ||
                   ContainsAlias(flat, "ironsight") ||
                   // Sinônimos que controlador/loja já barravam e
                   // daqui escapavam p/ SetElementAlpha/Scale
                   // (dependendo só da trava do controlador):
                   // ponto central (aimdot/centerdot/centredot),
                   // retículo (graticule/graticula), fios
                   // (crosswire), sightline (token único: a regra
                   // do sight exato não o alcançava) e
                   // mirilla (ES)/mirino (IT) — estes não contêm
                   // "mira", então a whitelist não os alcançava.
                   // Termo colado, como nos vizinhos: "aim"/
                   // "center"/"dot"/"wire" sozinhos e o botão
                   // "aim-button"/"mirar" seguem editáveis.
                   ContainsAlias(flat, "aimdot") ||
                   ContainsAlias(flat, "centerdot") ||
                   ContainsAlias(flat, "centredot") ||
                   ContainsAlias(flat, "graticule") ||
                   ContainsAlias(flat, "graticula") ||
                   ContainsAlias(flat, "crosswire") ||
                   ContainsAlias(flat, "sightline") ||
                   ContainsAlias(flat, "mirilla") ||
                   ContainsAlias(flat, "mirino") ||
                   // Mira/acessório em inglês que catálogo/loja já
                   // barravam e daqui escapava: "reddot" colado é
                   // inequívoco ("red-dot"/"RedDot"/"r3dd0t"/
                   // "red2dot" via só-letras), mas "scope"/"optic"
                   // soltos no plano pegariam "escopeta"/
                   // "telescope"/"microscope"/"optical", que são
                   // legítimos — colados só nos compostos de HUD
                   // inequívocos (mesma lista do catálogo/loja);
                   // token inteiro ("scope", "player-scope") e
                   // partido ("sco-pe", "op-tic") caem em
                   // TokensMatchSightOrAccessory/
                   // SplitSightOrAccessoryToken.
                   ContainsAlias(flat, "reddot") ||
                   ContainsAlias(flat, "scopebar") ||
                   ContainsAlias(flat, "scopebutton") ||
                   ContainsAlias(flat, "scopeicon") ||
                   ContainsAlias(flat, "scopeslot") ||
                   ContainsAlias(flat, "scopepanel") ||
                   ContainsAlias(flat, "scopemenu") ||
                   ContainsAlias(flat, "scopecard") ||
                   ContainsAlias(flat, "opticbar") ||
                   ContainsAlias(flat, "opticbutton") ||
                   ContainsAlias(flat, "opticicon") ||
                   ContainsAlias(flat, "opticslot") ||
                   ContainsAlias(flat, "opticpanel") ||
                   ContainsAlias(flat, "opticmenu") ||
                   ContainsAlias(flat, "opticcard") ||
                   ContainsUncoveredMira(flat);
        }

        // sight/scope/optic/reddot inteiro ou partido ("si-ght",
        // "s1-ght", "siGht", "player-scope", "sco-pe", "op-tic",
        // "red-dot"): concatenação de tokens vizinhos formando o
        // termo exato é a mira/acessório; começar num token e
        // terminar noutro separa isto de "insight"/"escopeta"/
        // "optical" (termo dentro de um token maior só) e de
        // "ins-ight"/"e-scopeta" (a junção não é o termo).
        private static bool TokensMatchSightOrAccessory(
            System.Collections.Generic.List<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                if (TokenMatchesSightOrAccessory(tokens[i])) return true;
                string joined = tokens[i];
                for (int j = i + 1;
                     j < tokens.Count && joined.Length < 7; j++)
                {
                    joined += tokens[j];
                    if (TokenMatchesSightOrAccessory(joined)) return true;
                }
            }
            return false;
        }

        // Palavras com "mira" permitidas: o botão de mirar e
        // derivados (mesma whitelist do controlador/catálogo).
        private static readonly string[] MiraAllowedWords =
        {
            "mirar", "mirando", "mirada", "miradas",
            "mirante", "mirantes", "mirador", "miradores",
        };

        // "mira"/"mirinh" no texto plano fora da whitelist:
        // ocorrência de "mira" coberta por palavra permitida
        // começando no mesmo ponto ("mirar", também "admirar"/
        // "m1rar") é o botão; qualquer outra ("miracentral",
        // "mirar-mira" na segunda, "mir@") é a mira.
        private static bool ContainsUncoveredMira(string flat)
        {
            for (int start = 0; start < flat.Length; start++)
            {
                // Mesma guarda barata do ContainsAlias: sem 'm'
                // (ou disfarce dele) nem símbolo pulável na posição,
                // nenhum dos dois termos pode começar aqui.
                if (!IsLeetSymbol(flat[start]) &&
                    !CharMatchesAlias(flat[start], 'm'))
                    continue;
                if (MatchAliasAt(flat, start, "mirinh")) return true;
                if (!MatchAliasAt(flat, start, "mira")) continue;
                // Placeholder ambíguo completando o "mirar"
                // ("miraр"/"miraг"/"miraγ"/"miraɣ", р/г/γ/ɣ=r):
                // as alças barram (o plano delas contém "mira" e
                // a remoção da whitelist não alcança o
                // placeholder) — fachada não fica atrás.
                if (start + 4 < flat.Length &&
                    MatchExactAt(flat, start, "mira") &&
                    IsAmbiguousPlaceholder(flat[start + 4]) &&
                    CharMatchesAlias(flat[start + 4], 'r'))
                    return true;
                bool covered = false;
                foreach (string allowed in MiraAllowedWords)
                    // Cobertura só estrita: símbolo inserido na
                    // palavra permitida ("m|irar"/"@mirar"/
                    // "ad@mirar") não é o botão — id real dele é
                    // "aim-button"/"BotaoMirar", sem símbolo — e
                    // controlador/alças já barravam; pular o
                    // símbolo aqui liberava a edição. Disfarce que
                    // VALE a letra ("m1rar"/"mir@r") segue coberto.
                    if (MatchExactAt(flat, start, allowed))
                    {
                        covered = true;
                        break;
                    }
                if (!covered) return true;
            }
            return false;
        }

        private static bool ContainsAlias(string flat, string term)
        {
            for (int start = 0; start < flat.Length; start++)
                // Guarda barata antes do MatchAliasAt (que aloca
                // HashSet por posição): o casamento só pode começar
                // onde o caractere vale a 1ª letra do termo ou é
                // símbolo-leet pulável — sem ela, id longo custava
                // segundos de alocação por termo testado.
                if ((IsLeetSymbol(flat[start]) ||
                     CharMatchesAlias(flat[start], term[0])) &&
                    MatchAliasAt(flat, start, term)) return true;
            return false;
        }

        // Termo casa a partir de start no texto plano, com
        // dígito/símbolo/letra ambígua valendo pelas letras que
        // imitam (CharMatchesAlias) e símbolo-leet podendo ser
        // também só separador pulado ("cross+hair"/"mir@": no
        // primeiro o + separa, no segundo o @ é o a). Conjunto de
        // posições, sem recursão exponencial em id cheio de
        // símbolos.
        private static bool MatchAliasAt(string flat, int start,
            string term)
        {
            var positions =
                new System.Collections.Generic.HashSet<int> { start };
            foreach (char termChar in term)
            {
                var next =
                    new System.Collections.Generic.HashSet<int>();
                foreach (int pos in positions)
                {
                    for (int p = pos; p < flat.Length; p++)
                    {
                        if (CharMatchesAlias(flat[p], termChar))
                            next.Add(p + 1);
                        if (!IsLeetSymbol(flat[p])) break;
                    }
                }
                if (next.Count == 0) return false;
                positions = next;
            }
            return positions.Count > 0;
        }

        // Termos de mira/acessório julgados por token inteiro
        // (mesma lista da loja, CrosshairWords, neste recorte):
        // exato, nunca contém — "escopeta"/"telescope"/"optical"/
        // "insight" não casam.
        private static readonly string[] SightOrAccessoryTerms =
        {
            "sight", "sights",
            "scope", "scopes", "scoped",
            "optic", "optics",
            "reddot", "reddots",
        };

        // Token (ou junção de tokens vizinhos) é um termo acima,
        // com dígito/símbolo-disfarce desfeito e sufixo numérico/
        // símbolo ignorado ("sight2"/"si-ght2"/"sight!"/"scope2"/
        // "optic!"/"reddot2" são a mira/acessório; "sight5" idem,
        // pelo 5=s do sights; "sc0pe"/"$cope"/"opt1c" pelo alias).
        private static bool TokenMatchesSightOrAccessory(string word)
        {
            foreach (string term in SightOrAccessoryTerms)
                if (ExactAliasMatch(word, term)) return true;
            int end = word.Length;
            while (end > 0 && (char.IsDigit(word[end - 1]) ||
                   IsLeetSymbol(word[end - 1]))) end--;
            if (end == word.Length) return false;
            string stripped = word.Substring(0, end);
            foreach (string term in SightOrAccessoryTerms)
                if (ExactAliasMatch(stripped, term)) return true;
            return false;
        }

        private static bool ExactAliasMatch(string word, string term)
        {
            if (word.Length != term.Length) return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(word[i], term[i])) return false;
            return true;
        }

        private static bool IsLeetSymbol(char c)
        {
            switch (c)
            {
                case '@': case '$': case '!': case '+':
                case '\u20AC': case '|': case '(': case '<':
                case '#': case '\u00A3': case '\u00A2':
                case '\u00A5': case '\u00A7':
                    return true;
                default:
                    return false;
            }
        }

        // Caractere do texto plano/token: dígito, símbolo-leet e
        // placeholder ambíguo ficam crus (quem decide a letra é
        // CharMatchesAlias, pois 1/!/| valem i E l e o homóglifo
        // ambíguo imita duas latinas); letra sai sem caixa nem
        // acento. Id comum com dígito ("slot1") não vira mira.
        private static char NormalizeGluedChar(char c)
        {
            if (IsLeetSymbol(c) || char.IsDigit(c) ||
                IsAmbiguousPlaceholder(c))
                return c;
            return NormalizeIdChar(c);
        }

        // Placeholder canônico do homóglifo ambíguo (ver
        // AppendNormalizedChar): as duas leituras de cada um.
        private static bool IsAmbiguousPlaceholder(char c)
        {
            switch (c)
            {
                case '\u03BC': case '\u03C5': case '\u0440':
                case '\u0441': case '\u0445': case '\u043D':
                case '\u0397': case '\u03BD': case '\u0438':
                case '\u0433': case '\u043B': case '\u03B3':
                case '\u03C3': case '\u03C9': case '\u0578':
                case '\u057D': case '\u0574': case '\u0263':
                    return true;
                default:
                    return false;
            }
        }

        // O caractere (já normalizado) pode ser a letra do termo:
        // ele mesmo, dígito/símbolo disfarçado dela, ou homóglifo
        // ambíguo pelas duas latinas que ele imita (escolher uma
        // só deixava a outra grafia escapar da fachada).
        private static bool CharMatchesAlias(char c, char termChar)
        {
            if (c == termChar) return true;
            switch (c)
            {
                case '0': return termChar == 'o';
                case '1': case '!': case '|':
                    return termChar == 'i' || termChar == 'l';
                case '2': return termChar == 'z';
                case '3': case '\u20AC': return termChar == 'e';
                case '4': case '@': return termChar == 'a';
                case '5': case '$': case '\u00A7':
                    return termChar == 's';
                case '6': return termChar == 'g';
                case '7': return termChar == 't' || termChar == 'l';
                case '8': return termChar == 'b';
                case '9': return termChar == 'g' || termChar == 'q';
                case '+': return termChar == 't';
                case '(': case '<': case '\u00A2':
                    return termChar == 'c';
                case '#': return termChar == 'h';
                case '\u00A3': return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                case '\u03BC': // μ = m/u
                    return termChar == 'm' || termChar == 'u';
                case '\u03C5': // υ/у = u/y
                    return termChar == 'u' || termChar == 'y';
                case '\u0440': // р/ρ = p/r
                    return termChar == 'p' || termChar == 'r';
                case '\u0441': // с/ς/ϲ = c/s
                    return termChar == 'c' || termChar == 's';
                case '\u0445': // х/χ = x/h
                    return termChar == 'x' || termChar == 'h';
                case '\u043D': // н = h/n
                    return termChar == 'h' || termChar == 'n';
                case '\u0397': // Η = h/n
                    return termChar == 'h' || termChar == 'n';
                case '\u03BD': // ν = v/n
                    return termChar == 'v' || termChar == 'n';
                case '\u0438': // и = i/n/u (itálico imita u)
                    return termChar == 'i' || termChar == 'n' ||
                           termChar == 'u';
                case '\u0433': // г = r/g
                    return termChar == 'r' || termChar == 'g';
                case '\u043B': // л = l/n
                    return termChar == 'l' || termChar == 'n';
                case '\u03B3': // γ = r/y
                    return termChar == 'r' || termChar == 'y';
                case '\u03C3': // σ/Σ = o/s
                    return termChar == 'o' || termChar == 's';
                case '\u03C9': // ω/Ω = w/o
                    return termChar == 'w' || termChar == 'o';
                case '\u0578': // ո = n/u/o
                    return termChar == 'n' || termChar == 'u' ||
                           termChar == 'o';
                case '\u057D': // ս = u/s
                    return termChar == 'u' || termChar == 's';
                case '\u0574': // մ = m/u
                    return termChar == 'm' || termChar == 'u';
                case '\u0263': // ɣ = r/g
                    return termChar == 'r' || termChar == 'g';
                default: return false;
            }
        }

        private static char NormalizeIdChar(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case 'á': case 'à': case 'â': case 'ã': case 'ä':
                    return 'a';
                case 'é': case 'è': case 'ê': case 'ë': return 'e';
                case 'í': case 'ì': case 'î': case 'ï': return 'i';
                case 'ó': case 'ò': case 'ô': case 'õ': case 'ö':
                    return 'o';
                case 'ú': case 'ù': case 'û': case 'ü': return 'u';
                case 'ç': return 'c';
                case 'ñ': return 'n';
                default: return char.ToLowerInvariant(c);
            }
        }

        // Tira os disfarces de grafia antes de tokenizar (união do
        // controlador e das alças, sem ficar atrás de nenhum):
        // largura cheia, zero-width/soft-hyphen, acento combinante,
        // letras sem decomposição (ı, ø, æ...), homóglifos
        // cirílicos/gregos/armênios/coptas, small caps/IPA e letra
        // matemática do plano suplementar (o FormKD do Mono não a
        // decompõe: bloco mapeado à mão pelo par de surrogates).
        // FormKD desfaz compatibilidade (cercadas, ligaduras) e
        // decompõe o acento composto, removido em seguida; o mapa
        // de homóglifos roda DE NOVO sobre o decomposto, p/ o
        // pré-composto acentuado ("m\u0457ra" -> "m\u0456ra",
        // "\u03ACimpoint" -> "\u03B1impoint") não escapar.
        private static string NormalizeIdText(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char raw = text[i];
                if (char.IsHighSurrogate(raw) &&
                    i + 1 < text.Length &&
                    char.IsLowSurrogate(text[i + 1]))
                {
                    int cp = char.ConvertToUtf32(raw, text[i + 1]);
                    char math = MathAlphanumeric(cp);
                    if (math != '\0')
                    {
                        sb.Append(math);
                        i++;
                        continue;
                    }
                }
                AppendNormalizedChar(sb, raw);
            }
            string decomposed = sb.ToString()
                .Normalize(NormalizationForm.FormKD);
            var clean = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                UnicodeCategory category =
                    CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark ||
                    category == UnicodeCategory.EnclosingMark)
                    continue;
                AppendNormalizedChar(clean, c);
            }
            return clean.ToString();
        }

        /// <summary>
        /// Um caractere sem disfarce: largura cheia vira ASCII,
        /// formato (zero-width/soft-hyphen) some e homóglifo visual
        /// (cirílico/grego/armênio/copta, small caps, IPA, letra sem
        /// decomposição) vira a letra latina que ele imita. Roda
        /// antes E depois do FormKD (ver NormalizeIdText): a segunda
        /// passada pega o homóglifo que só aparece ao decompor o
        /// pré-composto acentuado. Id legítimo do catálogo é ASCII
        /// simples, então mapear a mais nunca alcança um controle
        /// de verdade — e o botão de mirar continua passando porque
        /// "mirar" normalizado cai na whitelist, venha ele em
        /// qualquer grafia. Tabela = união controlador+alças+loja
        /// (cherokee/lisu/modificador/subscrito e dígito de outro
        /// sistema/cercado incluídos): homóglifo que imita duas
        /// letras dos termos (μ, Η, с, р, х, н, ν, υ/у, σ, ω, γ,
        /// г, и, л, ո, ս, մ) vira o placeholder canônico dele e
        /// CharMatchesAlias testa as duas leituras — escolher uma
        /// só deixava a outra grafia escapar da fachada.
        /// </summary>
        private static void AppendNormalizedChar(StringBuilder sb, char c)
        {
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            // Dígito decimal de outro sistema (١٢٣, १२३...): o
            // valor é o mesmo dígito ASCII p/ leet/sufixo.
            if (category == UnicodeCategory.DecimalDigitNumber)
            {
                int digit = CharUnicodeInfo.GetDigitValue(c);
                if (digit >= 0 && digit <= 9)
                {
                    sb.Append((char)('0' + digit));
                    return;
                }
            }
            // Dígito cercado do BMP (①-⑨, ⓪, ❶-❾...): o FormKD
            // decompõe em alguns runtimes e não em outros (Mono);
            // mapear à mão p/ "m①ra" não depender do runtime.
            if (c >= '\u2460' && c <= '\u2468')
            {
                sb.Append((char)('1' + (c - '\u2460')));
                return;
            }
            if (c == '\u24EA')
            {
                sb.Append('0');
                return;
            }
            if (c >= '\u2776' && c <= '\u277E')
            {
                sb.Append((char)('1' + (c - '\u2776')));
                return;
            }
            if (c >= '\u2780' && c <= '\u2788')
            {
                sb.Append((char)('1' + (c - '\u2780')));
                return;
            }
            if (c >= '\u278A' && c <= '\u2792')
            {
                sb.Append((char)('1' + (c - '\u278A')));
                return;
            }
            // Letra cercada/parentesada do BMP (ⓜⓘⓡⓐ, ⒨⒤⒭⒜,
            // Ⓐ-Ⓩ): idem dígito cercado — loja/alças já mapeavam à
            // mão e a fachada dependia do FormKD do runtime.
            if (c >= '\u24B6' && c <= '\u24CF')
            {
                sb.Append((char)('A' + (c - '\u24B6')));
                return;
            }
            if (c >= '\u24D0' && c <= '\u24E9')
            {
                sb.Append((char)('a' + (c - '\u24D0')));
                return;
            }
            if (c >= '\u249C' && c <= '\u24B5')
            {
                sb.Append((char)('a' + (c - '\u249C')));
                return;
            }
            switch (c)
            {
                case '\u0430': case '\u0410':
                case '\u03B1': case '\u0391':
                case '\u0251': case '\u0250': case '\u1D00':
                case '\u1D2C': case '\u1D43': case '\u2090':
                case '\u2C6D': case '\u2C6F': case '\u2C70':
                case '\u2C80': case '\u2C81':
                case '\u0561': case '\u0531': case '\u13AA':
                case '\u0252': case '\u00AA':
                    sb.Append('a'); break;
                case '\u00E6': case '\u00C6': case '\u1D01':
                    sb.Append("ae"); break;
                case '\u0432': case '\u0412':
                case '\u03B2': case '\u0392':
                case '\u0299': case '\u1D03': case '\u1D47':
                case '\u13CF':
                    sb.Append('b'); break;
                case '\u1D04': case '\u1D9C':
                case '\u2CA4': case '\u2CA5': case '\u13DF':
                case '\u0186': case '\u0188': case '\u0187':
                case '\u2183': case '\u2184': case '\uA4DA':
                case '\u216D': case '\u217D':
                    sb.Append('c'); break;
                // с/ς/ϲ: placeholder ambíguo c/s.
                case '\u0441': case '\u0421':
                case '\u03C2': case '\u03F2': case '\u03F9':
                    sb.Append('\u0441'); break;
                case '\u0111': case '\u0110':
                case '\u0434': case '\u0414':
                case '\u03B4': case '\u0394':
                case '\u00F0': case '\u00D0':
                case '\u1D05': case '\u1D06': case '\u1D30':
                case '\u1D48': case '\u13A0':
                case '\u216E': case '\u217E':
                    sb.Append('d'); break;
                case '\u0435': case '\u0415':
                case '\u0454': case '\u0404':
                case '\u044D': case '\u042D':
                case '\u03B5': case '\u0395': case '\u03F5':
                case '\u0258': case '\u0259': case '\u025A':
                case '\u025B': case '\u025C': case '\u01DD':
                case '\u1D07': case '\u1D08': case '\u1D31':
                case '\u1D49': case '\u2091':
                case '\u2C88': case '\u2C89': case '\u2C7B':
                case '\u0565': case '\u0567': case '\u13AC':
                case '\u0190': case '\u029A': case '\u212E':
                    sb.Append('e'); break;
                case '\u0192': case '\uA730': case '\u1D4A':
                    sb.Append('f'); break;
                case '\u0261': case '\u0262': case '\u0581':
                case '\u1D33': case '\u1D4D': case '\u13A6':
                case '\u0193': case '\u0260': case '\uA4D6':
                    sb.Append('g'); break;
                // г: placeholder ambíguo r/g.
                case '\u0433': case '\u0413':
                    sb.Append('\u0433'); break;
                // γ: placeholder ambíguo r/y.
                case '\u03B3': case '\u0393':
                    sb.Append('\u03B3'); break;
                case '\u04BB': case '\u04BA':
                case '\u0570': case '\u0540': case '\u029C':
                case '\u0126': case '\u0127': case '\u02B0':
                case '\u2095': case '\u13BB': case '\u0266':
                case '\uA4E6':
                    sb.Append('h'); break;
                // Η: placeholder ambíguo h/n.
                case '\u0397':
                    sb.Append('\u0397'); break;
                // н: placeholder ambíguo h/n.
                case '\u043D': case '\u041D':
                    sb.Append('\u043D'); break;
                case '\u0131': case '\u2139':
                case '\u0456': case '\u0406':
                case '\u0457': case '\u0407':
                case '\u03B9': case '\u0399':
                case '\u0268': case '\u0269': case '\u026A':
                case '\u0196': case '\u0197':
                case '\u1D09': case '\u1D7B': case '\u1D35':
                case '\u2071': case '\u1D62':
                case '\u2C92': case '\u2C93':
                case '\u056B': case '\u13A5':
                case '\u04C0': case '\u04CF': case '\uA4F2':
                case '\u2160': case '\u2170':
                    sb.Append('i'); break;
                // и: placeholder ambíguo i/n.
                case '\u0438': case '\u0418':
                    sb.Append('\u0438'); break;
                case '\u0133': case '\u0132':
                    sb.Append("ij"); break;
                case '\u0458': case '\u0408':
                case '\u03F3': case '\u1D0A': case '\u1D7C':
                case '\u1D36': case '\u02B2': case '\u2C7C':
                case '\u13D9':
                    sb.Append('j'); break;
                case '\u03BA': case '\u039A':
                case '\u043A': case '\u041A':
                case '\u1D0B': case '\u1D37': case '\u1D4F':
                case '\u2096': case '\u2C94': case '\u2C95':
                case '\u056F': case '\u13E6':
                    sb.Append('k'); break;
                case '\u0142': case '\u0141':
                case '\u0285': case '\u2113':
                case '\u029F': case '\u1D0C': case '\u1D38':
                case '\u02E1': case '\u2097':
                case '\u056C': case '\u13DE':
                case '\u019A': case '\u026D': case '\uA4E1':
                case '\u03BB': case '\u216C': case '\u217C':
                    sb.Append('l'); break;
                // л: placeholder ambíguo l/n.
                case '\u043B': case '\u041B':
                    sb.Append('\u043B'); break;
                case '\u043C': case '\u041C':
                case '\u039C': case '\u0271': case '\u026F':
                case '\u1D0D': case '\u1D39': case '\u1D50':
                case '\u2098': case '\u2C6E':
                case '\u2C98': case '\u2C99': case '\u13B7':
                case '\uA4DF': case '\u0270':
                case '\u216F': case '\u217F':
                    sb.Append('m'); break;
                // μ/µ: placeholder ambíguo m/u.
                case '\u03BC': case '\u00B5':
                    sb.Append('\u03BC'); break;
                // մ: placeholder ambíguo m/u.
                case '\u0574': case '\u0544':
                    sb.Append('\u0574'); break;
                case '\u03B7':
                case '\u03C0': case '\u03A0':
                case '\u043F': case '\u041F':
                case '\u0274': case '\u1D0E': case '\u1D28':
                case '\u1D2B': case '\u1D3A': case '\u207F':
                case '\u2099': case '\u0576':
                case '\u2C9A': case '\u2C9B': case '\u13C1':
                case '\u014A': case '\u014B':
                case '\u019D': case '\u019E':
                case '\u0272': case '\u0273': case '\uA4E0':
                    sb.Append('n'); break;
                // ν: placeholder ambíguo v/n.
                case '\u03BD': case '\u039D':
                    sb.Append('\u03BD'); break;
                // ո: placeholder ambíguo n/u.
                case '\u0578': case '\u0548':
                    sb.Append('\u0578'); break;
                case '\u00F8': case '\u00D8':
                case '\u00B0': case '\u00BA': case '\u0264':
                case '\u043E': case '\u041E':
                case '\u03BF': case '\u039F':
                case '\u03B8': case '\u0398':
                case '\u0275': case '\u0254': case '\u1D0F':
                case '\u1D10': case '\u1D3C': case '\u1D52':
                case '\u2092': case '\u0585': case '\u0555':
                case '\u2C9E': case '\u2C9F': case '\u13A3':
                case '\u019F': case '\u2126': case '\uA4F3':
                    sb.Append('o'); break;
                // σ/Σ: placeholder ambíguo o/s.
                case '\u03C3': case '\u03A3':
                    sb.Append('\u03C3'); break;
                // ω/Ω: placeholder ambíguo w/o.
                case '\u03C9': case '\u03A9':
                    sb.Append('\u03C9'); break;
                case '\u0153': case '\u0152': case '\u0276':
                    sb.Append("oe"); break;
                case '\u1D18': case '\u1D29': case '\u1D7D':
                case '\u1D3E': case '\u1D56': case '\u209A':
                case '\u0584': case '\u057A':
                case '\u2CA2': case '\u2CA3':
                case '\u00FE': case '\u00DE': case '\u13E2':
                case '\uA4D1':
                    sb.Append('p'); break;
                // р/ρ: placeholder ambíguo p/r.
                case '\u0440': case '\u0420':
                case '\u03C1': case '\u03A1': case '\u03F1':
                    sb.Append('\u0440'); break;
                case '\u044F': case '\u042F':
                case '\u0279': case '\u0280': case '\u0281':
                case '\u1D19': case '\u1D1A':
                case '\u1D26': case '\u1D3F': case '\u02B3':
                case '\u1D63': case '\u0580': case '\u13A1':
                case '\u01A6':
                case '\u027C': case '\u027D': case '\u027E':
                    sb.Append('r'); break;
                // ɣ: placeholder ambíguo r/g (leitura da loja:
                // "ɣunsight" com ɣ=g escapava da fachada, que só
                // lia r; "miɣa" com ɣ=r continua barrado).
                case '\u0263':
                    sb.Append('\u0263'); break;
                case '\u0455': case '\u0405':
                case '\u017F': case '\u0282': case '\u0283':
                case '\uA731': case '\u02E2': case '\u209B':
                case '\u13CD':
                case '\u01A7': case '\u01A8': case '\u01A9':
                case '\uA4E2':
                    sb.Append('s'); break;
                case '\u00DF':
                    sb.Append("ss"); break;
                case '\u0442': case '\u0422':
                case '\u03C4': case '\u03A4':
                case '\u0288': case '\u0287': case '\u1D1B':
                case '\u1D40': case '\u1D57': case '\u209C':
                case '\u0166': case '\u0167':
                case '\u057F': case '\u2CA6': case '\u2CA7':
                case '\u01AC': case '\u01AD': case '\u01AE':
                case '\uA4D4': case '\u13A2':
                    sb.Append('t'); break;
                case '\u0289': case '\u028A':
                case '\u1D1C': case '\u1D7E': case '\u1D1D':
                case '\u1D41': case '\u1D58': case '\u1D64':
                case '\u13ED': case '\u01B1':
                    sb.Append('u'); break;
                // υ/у: placeholder ambíguo u/y.
                case '\u03C5': case '\u03A5': case '\u03D2':
                case '\u0443': case '\u0423':
                    sb.Append('\u03C5'); break;
                // ս: placeholder ambíguo u/s.
                case '\u057D': case '\u054D':
                    sb.Append('\u057D'); break;
                case '\u028B': case '\u028C': case '\u1D20':
                case '\u1D65': case '\u057E': case '\u13E4':
                case '\u2164': case '\u2174':
                    sb.Append('v'); break;
                case '\u0448': case '\u0428':
                case '\u0449': case '\u0429':
                case '\u1D21': case '\u1D42': case '\u02B7':
                case '\u0582': case '\u13B3':
                    sb.Append('w'); break;
                case '\u2CAC': case '\u2CAD':
                case '\u02E3': case '\u2093':
                case '\u2169': case '\u2179':
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    sb.Append('x'); break;
                // х/χ: placeholder ambíguo x/h.
                case '\u0445': case '\u0425':
                case '\u03C7': case '\u03A7':
                    sb.Append('\u0445'); break;
                case '\u028F': case '\u1D7F': case '\u02B8':
                case '\u0575': case '\u2CA8': case '\u2CA9':
                case '\u13EF':
                    sb.Append('y'); break;
                case '\u03B6': case '\u0396': case '\u1D22':
                case '\u0292': case '\u1DBB': case '\u13C3':
                    sb.Append('z'); break;
                // Símbolo vertical disfarçado de i/l ("m¡ra",
                // "m│ra", "retic│e"): sem mapear, ele era descartado
                // do texto plano e o termo quebrava — o controlador
                // já barrava e a fachada não. Vira o '|' leet, que
                // CharMatchesAlias lê como i E l e o MatchAliasAt
                // também pode pular como separador.
                case '\u00A1': case '\u00A6': case '\u2502':
                case '\u01C0': case '\u01C1': case '\u2223':
                case '\u2758':
                    sb.Append('|'); break;
                default: sb.Append(c); break;
            }
        }

        /// <summary>
        /// Letra/dígito matemático (U+1D400–U+1D6A3, estilos de 52
        /// em 52: A-Z depois a-z; U+1D7CE–U+1D7FF, dígitos de 10 em
        /// 10) e letra astral cercada/quadrada/indicador regional
        /// (🄼/🅜/🄼/🇲, blocos de 26 maiúsculas, como na loja)
        /// como ASCII, ou '\0' se não for um deles. Buracos
        /// reservados dos blocos (letra que já existia noutro ponto,
        /// ex. ℭ) mapeiam p/ a letra do buraco — inofensivo: id
        /// legítimo não usa o plano suplementar.
        /// </summary>
        private static char MathAlphanumeric(int codePoint)
        {
            if (codePoint >= 0x1D400 && codePoint <= 0x1D6A3)
            {
                int idx = (codePoint - 0x1D400) % 52;
                return (char)(idx < 26 ? 'A' + idx : 'a' + idx - 26);
            }
            if (codePoint >= 0x1D7CE && codePoint <= 0x1D7FF)
                return (char)('0' + (codePoint - 0x1D7CE) % 10);
            // Cercadas/quadradas/regionais astrais: sem isto o par
            // de surrogates quebrava o token e "🄼ira"/"🇲ira"
            // passavam com o resto ASCII inocente.
            if ((codePoint >= 0x1F130 && codePoint <= 0x1F149) ||
                (codePoint >= 0x1F150 && codePoint <= 0x1F169) ||
                (codePoint >= 0x1F170 && codePoint <= 0x1F189) ||
                (codePoint >= 0x1F1E6 && codePoint <= 0x1F1FF))
            {
                int start = codePoint >= 0x1F1E6 ? 0x1F1E6 :
                    codePoint >= 0x1F170 ? 0x1F170 :
                    codePoint >= 0x1F150 ? 0x1F150 : 0x1F130;
                return (char)('A' + codePoint - start);
            }
            return '\0';
        }

        /// <summary>Acesso ao controlador (testes da Frente 8 e
        /// identidade no overlay), ou null — destruído também é null
        /// de verdade (ver <see cref="RegisteredController"/>).
        /// INTERNO, nunca público: exposto, qualquer chamador furava
        /// a fachada inteira chamando Open/Close/SetPanelMinimized/
        /// SetElementAlpha/SetElementScale direto no controlador —
        /// sem a trava anti-reentrância, sem o sanduíche de
        /// quarentena (latch de tiro/Move/look/mira-espelho vazando
        /// na transição) e sem a rejeição de mira/scope/optic/
        /// reddot da edição. Quem está fora do assembly só tem a
        /// fachada quarentenada acima; dentro dele, o uso é o
        /// test driver e a comparação de identidade do overlay.</summary>
        internal static HudCustomizeController Controller =>
            s_Controller != null ? s_Controller : null;

        /// <summary>
        /// Zera a ponte de gameplay na borda da transição (ver resumo da
        /// classe), no mesmo sanduíche do controlador
        /// (ResetActionAndAimInput): ponte zerada ANTES de sair da mira
        /// (assinante de AimingChanged não lê latch velho de tiro/Move/
        /// look nem age sobre ele), sai da mira pela FONTE
        /// (HudAimState.Reset dispara AimingChanged p/ sair do ADS do
        /// template) e ponte zerada DEPOIS em finally (escrita de
        /// assinante durante o dispatch morre, e o reset final roda
        /// mesmo se um assinante lançar — antes, exceção no dispatch
        /// pulava o ResetActionInput e o latch atravessava a borda).
        /// ResetActionInput (não o manual Move/Sprint/Fire/look) porque
        /// ele cobre também o espelho AimingHeld, a posse do giro
        /// (LookOwner vazada bloquearia a outra fonte de câmera para
        /// sempre), a âncora do joystick e o flag de exausto. Não toca
        /// CrouchToggled (postura) nem SelectedSlot. Internal p/ a rede
        /// de segurança do Build usar o mesmo sanduíche, não uma cópia.
        /// </summary>
        internal static void ClearGameplayBridgeInput()
        {
            // Cada passo tentado mesmo se o anterior lançar (como o
            // ResetActionAndAimInput do controlador): o sanduíche
            // try/finally antigo pulava sair da mira E o reset final
            // se o primeiro ResetActionInput lançasse, deixando
            // mira/latch vivos justamente no caminho de exceção —
            // minimizar/reabrir pelo alias vazaria input. A primeira
            // exceção segue no fim, com a pilha original.
            System.Exception first = null;
            try { HudInputBridge.ResetActionInput(); }
            catch (System.Exception ex) { first = ex; }
            try { HudAimState.Reset(); }
            catch (System.Exception ex)
            {
                if (first == null) first = ex;
                else Debug.LogError("[HudMobile] Quarentena da " +
                    "transição também falhou: " + ex);
            }
            try { HudInputBridge.ResetActionInput(); }
            catch (System.Exception ex)
            {
                if (first == null) first = ex;
                else Debug.LogError("[HudMobile] Quarentena da " +
                    "transição também falhou: " + ex);
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        /// <summary>
        /// Quarentena de fecho que nunca mascara a causa original:
        /// tenta o sanduíche inteiro; se ele lançar e já houver uma
        /// exceção em curso (abrir/fechar/minimizar/editar/Build),
        /// a original segue e a da quarentena fica registrada à
        /// parte — quem chamou precisa da causa, e a limpeza já foi
        /// tentada passo a passo. Sem exceção em curso, a da
        /// quarentena vira a que segue. Internal p/ o Build usar o
        /// mesmo fecho na limpeza de exceção dele.
        /// </summary>
        internal static void ClearPreservingFirst(
            ref System.Exception first)
        {
            try { ClearGameplayBridgeInput(); }
            catch (System.Exception ex)
            {
                if (first == null) first = ex;
                else Debug.LogError("[HudMobile] Quarentena da " +
                    "transição também falhou: " + ex);
            }
        }
    }

    /// <summary>
    /// Módulo da personalização do HUD (Frente 7, fase 2). Ordem 90: constrói
    /// depois de todos os outros módulos para já encontrar os elementos na
    /// hierarquia, capturar as posições originais e aplicar o layout salvo
    /// assim que o HUD abre. A tela em si fica oculta até a engrenagem abrir.
    ///
    /// PAI/CANVAS: o controlador nasce filho DIRETO da raiz recebida (a
    /// SafeArea sob o HudMobileCanvas do bootstrap, sortingOrder 500) e o
    /// overlay nasce filho da mesma raiz pelo controlador — um Canvas
    /// próprio aqui duplicaria scaler/raycaster e escaparia do
    /// CanvasGroup raiz que some/aparece o HUD nos menus (o painel já tem
    /// o Canvas aninhado dele, sortingOrder raiz+10, dentro do overlay).
    /// Filho da raiz também é o que faz o OnDisable do controlador
    /// acompanhar o ciclo do HUD e devolver o input se o HUD desligar
    /// com o editor aberto. Raiz nula ou sem Canvas ancestral é recusada
    /// SEM registrar nada: controlador órfão na cena não receberia toque
    /// nem ciclo de vida do HUD, e registrar o dono quebrado impediria
    /// um Build válido posterior de corrigir.
    /// </summary>
    [HudModule(90)]
    public sealed class HudCustomizeModule : IHudModule
    {
        // Build em curso: callback síncrono disparado no meio dele
        // (OnDisable de órfão destruído, Init, assinante de
        // AimingChanged na quarentena da troca/limpeza) chamando
        // Build de novo não pode reconstruir por baixo do externo
        // — sem a guarda, o interno via o controlador externo
        // ainda não registrado como órfão, destruía-o, registrava
        // o dele, e o externo retomava o Init no destruído e
        // registrava o morto por cima. Estática porque cada Build
        // recebe uma instância nova do módulo (bootstrap usa
        // Activator). A chamada externa já garante o dono único;
        // o próximo Build corrige raiz/estado. A recusa por
        // transição (abrir/fechar/minimizar/editar) continua no
        // BuildCore, com a mensagem própria dela.
        private static bool s_Building;

        public void Build(RectTransform root)
        {
            if (s_Building)
            {
                Debug.LogWarning("[HudMobile] Personalizar HUD: " +
                    "Build reentrante recusado (dono atual preservado).");
                return;
            }
            s_Building = true;
            try
            {
                BuildCore(root);
            }
            finally
            {
                s_Building = false;
            }
        }

        private static void BuildCore(RectTransform root)
        {
            // Build reentrante no meio de abrir/fechar/minimizar/editar
            // (assinante de AimingChanged/slider reconstruindo o HUD):
            // sem esta recusa ele fecharia/destruiria o dono que a
            // transição em curso ainda está usando — o Close da troca
            // de raiz seria recusado pela trava, mas o DestroyImmediate
            // abaixo rodaria mesmo assim, religando produtores pelo
            // OnDisable com a fachada apontando p/ outro controlador.
            // Recusar preserva dono e estado de input; quem chamou
            // reconstrói depois da transição.
            if (HudCustomizeScreen.IsTransitioning)
            {
                Debug.LogWarning("[HudMobile] Personalizar HUD: Build " +
                    "durante transição recusado (dono atual preservado).");
                return;
            }
            if (root == null ||
                root.GetComponentInParent<Canvas>() == null)
            {
                Debug.LogError("[HudMobile] Personalizar HUD sem raiz " +
                    "sob um Canvas; Build recusado (nada registrado).");
                return;
            }

            HudCustomizeController existing =
                HudCustomizeScreen.RegisteredController;
            if (existing != null)
            {
                if (existing.transform.IsChildOf(root))
                {
                    // Build duplicado criaria um segundo controlador/
                    // overlay e partiria o dono do bloqueio de input em
                    // dois (um desliga, o outro religa) — vazamento
                    // clássico ao entrar/sair. O primeiro controlador
                    // vivo sob esta raiz continua sendo o dono.
                    Debug.LogWarning("[HudMobile] Personalizar HUD já " +
                        "construído; Build duplicado ignorado.");
                    return;
                }
                // Dono vivo sob OUTRO pai/canvas (HUD reconstruído): ele
                // não é dono desta raiz — manter a fachada nele abriria
                // o editor no canvas velho (ou num destruído). Fecha
                // descartando pela quarentena (religa o que ele desligou
                // e zera a ponte), desregistra e destrói controlador +
                // overlay dele antes de construir o novo sob esta raiz.
                Debug.LogWarning("[HudMobile] Personalizar HUD de outra " +
                    "raiz/canvas substituído no Build.");
                // Cada passo tentado mesmo se o anterior lançar:
                // fechar/destruir que lança no meio não pode pular
                // desregistrar, destruir o resto nem a quarentena —
                // antes, um DestroyImmediate lançando deixava dono
                // desregistrado mas vivo e latch/mira atravessando a
                // troca. Pai/gameObject capturados antes do fechar:
                // callback do Close pode destruir o dono velho.
                Transform oldParent = existing.transform != null
                    ? existing.transform.parent : null;
                GameObject oldGo = existing.gameObject;
                System.Exception first = null;
                AttemptPreservingFirst(() =>
                {
                    if (existing.IsOpen)
                        HudCustomizeScreen.Close(save: false);
                }, ref first);
                AttemptPreservingFirst(
                    () => HudCustomizeScreen.Unregister(existing),
                    ref first);
                AttemptPreservingFirst(
                    () => DestroyOrphan(oldParent,
                        "HudCustomizeOverlay"),
                    ref first);
                AttemptPreservingFirst(
                    () => Object.DestroyImmediate(oldGo), ref first);
                // Rede: o OnDisable do destruído religa os produtores
                // mas só zera um subconjunto da ponte — mira/posse do
                // giro não atravessam a troca. Mesmo sanduíche da
                // fachada, sem mascarar a causa original; se algo
                // falhou, o Build aborta aqui (novo não nasce sobre
                // resíduo) e o próximo Build tenta de novo.
                HudCustomizeScreen.ClearPreservingFirst(ref first);
                if (first != null)
                    ExceptionDispatchInfo.Capture(first).Throw();
            }

            // Órfãos de um Build que quebrou no Init ou de um controlador
            // destruído (o overlay é filho da RAIZ, não do controlador,
            // então sobrevive a ele — ativo, bloquearia todo toque do
            // HUD sem dono para fechar). Sem dono registrado, overlay/
            // controlador sob esta raiz são resíduo: destrói antes de
            // construir, p/ nunca existirem dois overlays. Os dois
            // tentados mesmo se um lançar; destruiu algo (OnDisable
            // pode escrever latch/mira) ou falhou: quarentena antes
            // de seguir/abortar. Nada destruído: não limpa, p/ Build
            // normal não comer o toque em curso do jogo.
            {
                System.Exception first = null;
                bool destroyedOverlay = false;
                bool destroyedController = false;
                AttemptPreservingFirst(
                    () => destroyedOverlay = DestroyOrphan(root,
                        "HudCustomizeOverlay"),
                    ref first);
                AttemptPreservingFirst(
                    () => destroyedController = DestroyOrphan(root,
                        "HudCustomizeController"),
                    ref first);
                if (first != null || destroyedOverlay ||
                    destroyedController)
                    HudCustomizeScreen.ClearPreservingFirst(ref first);
                if (first != null)
                    ExceptionDispatchInfo.Capture(first).Throw();
            }

            var go = new GameObject("HudCustomizeController",
                typeof(RectTransform));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            // Só hospeda o componente (o overlay visual é irmão, filho
            // da raiz): retângulo zero, sem gráfico/raycast, transform
            // local identidade p/ não herdar deslocamento de um pai
            // futuro nem empurrar o ciclo de vida p/ fora da raiz.
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            var controller = go.AddComponent<HudCustomizeController>();
            try
            {
                controller.Init(root);
                HudCustomizeScreen.Register(controller);
            }
            catch (System.Exception ex)
            {
                // Init/Register quebrado não deixa overlay/controlador
                // órfãos nem dono registrado: o próximo Build começa
                // limpo. Cada passo da limpeza tentado mesmo se o
                // anterior lançar, e quarentena no fim: destruir o
                // resíduo dispara OnDisable/assinantes que podem
                // escrever latch/mira, e antes essa limpeza não
                // zerava a ponte — o latch atravessava o Build que
                // falhou. Causa original segue, sem máscara.
                System.Exception first = ex;
                AttemptPreservingFirst(
                    () => HudCustomizeScreen.Unregister(controller),
                    ref first);
                AttemptPreservingFirst(
                    () => DestroyOrphan(root, "HudCustomizeOverlay"),
                    ref first);
                AttemptPreservingFirst(
                    () => Object.DestroyImmediate(go), ref first);
                HudCustomizeScreen.ClearPreservingFirst(ref first);
                ExceptionDispatchInfo.Capture(first).Throw();
            }
            Debug.Log("[HudMobile] Personalizar HUD pronto. Faltando: " +
                      (controller.MissingElementIds.Count == 0
                          ? "nenhum elemento"
                          : string.Join(", ", controller.MissingElementIds)));
        }

        // Filho direto pelo nome (overlay/controlador nascem assim);
        // DestroyImmediate p/ o resíduo não bloquear toque nem por um
        // frame nem coexistir com o overlay novo. TODOS os de mesmo
        // nome, não só o primeiro do Find: resíduo duplicado (Build
        // que quebrou duas vezes) deixaria o segundo overlay ativo
        // bloqueando o HUD sem dono, que é justamente o que esta
        // limpeza promete impedir. Pai nulo/destruído e filho
        // ausente são no-op. Foto dos filhos antes de destruir e
        // cada um tentado mesmo se outro lançar (Find em loop
        // pararia no primeiro que lançasse — e giraria para sempre
        // se um destruir não removesse o filho). True se destruiu
        // algo (quem chama decide a quarentena).
        private static bool DestroyOrphan(Transform parent, string name)
        {
            if (parent == null) return false;
            var orphans =
                new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child != null && child.name == name)
                    orphans.Add(child);
            }
            System.Exception first = null;
            foreach (Transform orphan in orphans)
            {
                try { Object.DestroyImmediate(orphan.gameObject); }
                catch (System.Exception ex)
                {
                    if (first == null) first = ex;
                    else Debug.LogError("[HudMobile] Destruir resíduo " +
                        name + " também falhou: " + ex);
                }
            }
            if (first != null)
                ExceptionDispatchInfo.Capture(first).Throw();
            return orphans.Count > 0;
        }

        // Passo de limpeza do Build tentado sem mascarar a causa
        // original nem pular os passos seguintes (ver troca de
        // raiz/órfãos/Init acima).
        private static void AttemptPreservingFirst(System.Action step,
            ref System.Exception first)
        {
            try { step(); }
            catch (System.Exception ex)
            {
                if (first == null) first = ex;
                else Debug.LogError("[HudMobile] Limpeza do Build " +
                    "também falhou: " + ex);
            }
        }
    }
}
