using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Blocks.Gameplay.Core;
using Blocks.Gameplay.Shooter;
using Origem.HudMobile.ActionButtons;
using Origem.HudMobile.Backpack;
using Origem.HudMobile.Customize;
using Origem.HudMobile.WeaponHud;
using UnityEngine;
using UnityEngine.UIElements;

namespace Origem.HudMobile.Crosshair
{
    /// <summary>
    /// FRENTE 4 — Botão de mira do HUD mobile. MIRA CENTRAL ÚNICA
    /// (ordem do Fabio, 2026-12-11): no centro da tela fica SÓ a mira do
    /// template; a mira que este módulo desenhava por cima (contêiner
    /// "Crosshair" com 4 traços + ponto, CrosshairBehaviour com dispersão/
    /// cor de alvo/fechamento ao mirar) foi REMOVIDA de vez — o HUD não
    /// desenha nada no centro da tela.
    ///
    /// A mira que fica é a do template, intocada: WeaponHUD (UI Toolkit)
    /// exibe o elemento "player-reticle" dentro de "reticle-container"
    /// (WeaponHUD.uxml; WeaponHUD.uss centra com justify/align center),
    /// com a imagem/tamanho de dispersão do WeaponData da arma equipada
    /// (reticleImage/reticleBaseSize/reticleSpreadMultiplier) e visível
    /// armado mirando OU sem mirar (Frente Hip Fire: o tiro sem mirar
    /// sai para o centro da tela; quem dirige a visibilidade é o
    /// TemplateReticleReviver, não mais o isAiming do template).
    /// A visibilidade NÃO depende de HudAimState.Aiming nem do tipo da
    /// arma: hip e ADS mostram o mesmo retículo único, inclusive com a
    /// pistola (WeaponData_HandGun tem reticleImage próprio e
    /// reticleBaseSize 30, igual ao rifle/shotgun no caminho de código).
    /// Ele só some quando não há tiro para indicar: desarmado/punho,
    /// item rápido selecionado (slot != 3), morto/sem jogador local,
    /// arma sem WeaponData/reticleImage ou menu aberto (menu/pause do
    /// template, mochila ou personalização). Desarmado/morto/slot/arma
    /// são regra do TemplateReticleReviver; o gate de MENU não existia
    /// nele (mirando/armado, o retículo ficava desenhado atrás do menu)
    /// e é garantido pelo TemplateReticleVisibilityGuard deste arquivo,
    /// que roda em LateUpdate tardio (depois do reviver e do template)
    /// e tem a última palavra no display do "player-reticle" a cada
    /// frame, espelhando o predicado inteiro (sem gate de
    /// HudAimState.Aiming: hip e ADS mostram o mesmo retículo único).
    ///
    /// O que este módulo monta hoje é só o AimButton (id estável
    /// "AimButton", filho direto do root, para a personalização arrastar/
    /// redimensionar — geometria e vãos em AimButton). O toque alterna
    /// HudAimState.Aiming (contrato preservado); quem injeta o estado no
    /// template é o HudAimIntegrator (Core), que dispara o onAimToggled
    /// do ShooterAddon — câmera em modo Aim (zoom/FOV do template) e a
    /// mira do template aparecendo no centro. Ou seja: o botão continua
    /// ligando a mira, só que a mira ligada é a do template, única.
    ///
    /// Personalização: a mira central já estava fora do catálogo
    /// (HudElementCatalog: sem item "crosshair", layout legado apagado
    /// por HudLayoutStore.PurgeLegacyCrosshairLayout) e agora nem existe
    /// elemento central do HUD para catalogar. O AimButton segue no
    /// catálogo como "aim-button", sem mudança — personalizar o BOTÃO
    /// nunca move/redimensiona o retículo, que é UI Toolkit do template,
    /// fixo no centro e com picking ignorado (TemplateReticleReviver).
    ///
    /// Garantias deste Build (defesa em profundidade, sem desenhar nada
    /// no centro e sem duplicar a mira do template):
    /// 1. Remove qualquer retículo central UGUI legado/duplicado que já
    ///    esteja sob o root do HUD — em qualquer profundidade, não só
    ///    filho direto, e incluindo clone instanciado ("Crosshair
    ///    (Clone)") — para nunca coexistirem duas miras no centro. O
    ///    guarda repete a varredura com throttle em runtime: legado
    ///    instanciado DEPOIS do Build também sai, não só o que já
    ///    estava na árvore quando o módulo montou.
    /// 2. Garante UM ÚNICO TemplateReticleReviver ativo dirigindo o
    ///    "player-reticle" do template: cria se o auto-install dele não
    ///    tiver rodado, desliga/destrói extras e registra o sobrevivente
    ///    no singleton dele ANTES de ativá-lo (senão o OnEnable dele se
    ///    reconhece duplicado e se desliga: mira morta), preferindo
    ///    como sobrevivente quem já é o singleton/driver atual.
    /// 3. Garante UM ÚNICO TemplateReticleVisibilityGuard (gate de
    ///    menu/mochila/personalização + espelho desarmado/morto/slot/
    ///    arma, última palavra no display todo frame).
    /// 4. AimButton idempotente: um segundo Build não duplica o botão
    ///    (nem sobrescreve o layout personalizado já aplicado nele).
    ///
    /// Nome/namespace/ordem do módulo preservados para a descoberta por
    /// reflexão do HudBootstrap ([HudModule(40)]) não mudar.
    /// </summary>
    [HudModule(40)]
    public sealed class CrosshairModule : IHudModule
    {
        /// <summary>
        /// Contrato explícito: o retículo central nunca é movível nem
        /// customizável (sem item no catálogo, sem arrastar/redimensionar,
        /// sem opacidade própria). Quem é customizável é só o AimButton.
        /// </summary>
        public const bool ReticleCustomizable = false;

        // Roots de todos os Builds válidos: o guarda de
        // visibilidade re-varre legado UGUI neles com throttle
        // (segunda mira instanciada depois do Build). Guardar só
        // o último deixava o root anterior sem varredura se dois
        // HUDs coexistissem (rebuild sem destruir o antigo).
        // Fake-null após rebuild/cena nova é podado na varredura.
        private static readonly List<RectTransform> s_HudRoots =
            new List<RectTransform>();

        internal static void RemoveLegacyCentralReticlesFromKnownRoot()
        {
            for (int i = s_HudRoots.Count - 1; i >= 0; i--)
            {
                RectTransform root = s_HudRoots[i];
                if (root == null)
                {
                    s_HudRoots.RemoveAt(i);
                    continue;
                }
                RemoveLegacyCentralReticles(root);
            }
        }

        public void Build(RectTransform root)
        {
            if (root != null && !s_HudRoots.Contains(root))
                s_HudRoots.Add(root);
            if (root == null)
            {
                Debug.LogWarning(
                    "[HudMobile][Mira] CrosshairModule.Build sem root; " +
                    "AimButton não criado (retículo do template segue " +
                    "com o TemplateReticleReviver).");
                RunBuildStep(EnsureSingleTemplateReticleReviver,
                    "TemplateReticleReviver");
                RunBuildStep(EnsureSingleReticleVisibilityGuard,
                    "TemplateReticleVisibilityGuard");
                return;
            }

            // 1) Nenhuma mira central do HUD: apaga legado/duplicado
            //    antes de montar qualquer coisa (SetActive(false) já
            //    tira da tela neste frame; Destroy é adiado).
            // Cada passo contido: exceção num deles (ex.: busca de
            // duplicados) não pode impedir os demais — sem o guarda,
            // o retículo vazaria em menu/mochila/morte; sem o botão,
            // ADS morreria. O erro é logado, nunca engolido em silêncio.
            RunBuildStep(() => RemoveLegacyCentralReticles(root),
                "remover retículo legado");
            // 2) Um único driver do retículo do template (hip e ADS,
            //    qualquer arma armada, inclusive pistola) e um único
            //    guarda de visibilidade (some em menu/mochila/
            //    personalização, desarmado e morto).
            RunBuildStep(EnsureSingleTemplateReticleReviver,
                "TemplateReticleReviver");
            RunBuildStep(EnsureSingleReticleVisibilityGuard,
                "TemplateReticleVisibilityGuard");
            // 3) Só o botão de mira: filho direto do root (área segura),
            //    nome/id "AimButton" estável para a personalização
            //    localizar, arrastar e redimensionar. Nada é criado no
            //    centro da tela — lá quem desenha é só o template.
            RunBuildStep(() => EnsureSingleAimButton(root), "AimButton");
        }

        private static void RunBuildStep(Action step, string name)
        {
            try { step(); }
            catch (Exception e)
            {
                Debug.LogError(
                    "[HudMobile][Mira] Passo do Build falhou (" + name +
                    "); demais passos seguem: " + e);
            }
        }

        private static void RemoveLegacyCentralReticles(RectTransform root)
        {
            // Qualquer profundidade (inclui inativos): uma segunda mira
            // aninhada ("ActionButtons/Crosshair") desenharia no centro
            // igual à de filho direto. Só o casamento mais externo de
            // cada ramo é destruído — o Destroy do pai já leva os
            // descendentes, e destruir pai+filho no mesmo passe só
            // geraria referência morta.
            RescueAimButtonFromLegacy(root,
                OutermostLegacyReticles(root));
            // Re-varre depois do resgate: legado aninhado dentro do
            // botão resgatado ("Crosshair/AimButton/Crosshair") era
            // descendente do ramo destruído e, com o botão promovido
            // ao root, viraria o ramo mais externo — sem a segunda
            // varredura ele desenharia a segunda mira até o próximo
            // tick do guarda.
            foreach (Transform node in OutermostLegacyReticles(root))
            {
                node.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(node.gameObject);
            }
        }

        private static List<Transform> OutermostLegacyReticles(
            RectTransform root)
        {
            var legacy = new List<Transform>();
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform node = all[i];
                if (node != null && node != root
                    && IsLegacyCentralReticle(node.name)
                    && !HasLegacyCentralReticleAncestor(node, root))
                    legacy.Add(node);
            }
            return legacy;
        }

        // AimButton dentro de contêiner legado não morre junto: na
        // re-varredura em runtime não há EnsureSingleAimButton depois
        // para recriá-lo e o ADS ficaria sem botão até o próximo
        // Build. Resgatado para o root (a personalização o acha pelo
        // id e reaplica o layout salvo) — mas só UM e só se nenhum
        // botão sobreviver fora de TODOS os ramos legados: resgatar
        // todos, ou resgatar com keeper vivo fora, duplicava o toque
        // de mirar até o próximo Build. A decisão é global, não por
        // ramo: com dois contêineres legados, cada um com seu botão,
        // a checagem por ramo via o botão do outro como "fora",
        // nenhum era resgatado e os dois morriam com os contêineres
        // (ADS morto). Entre os candidatos resgatáveis vale o melhor
        // (id exato, ligado, cadeia ativa até o legado), não o
        // primeiro da varredura: duplicata desligada/inativa à frente
        // do botão de verdade era resgatada e o de verdade morria.
        // Botão no próprio nó legado não é resgatável (promovê-lo
        // promoveria a segunda mira junto).
        private static void RescueAimButtonFromLegacy(
            RectTransform root, List<Transform> legacy)
        {
            if (legacy.Count == 0) return;
            AimButton[] buttons =
                root.GetComponentsInChildren<AimButton>(true);
            AimButton candidate = null;
            int candidateScore = -1;
            for (int i = 0; i < buttons.Length; i++)
            {
                AimButton button = buttons[i];
                if (button == null) continue;
                Transform node = button.transform;
                Transform branch = null;
                foreach (Transform legacyNode in legacy)
                {
                    if (node != legacyNode
                        && node.IsChildOf(legacyNode))
                    {
                        branch = legacyNode;
                        break;
                    }
                }
                if (branch == null)
                {
                    // Fora de todo ramo legado (ou ancestral de um):
                    // sobrevive à varredura e já é o botão — nada a
                    // resgatar, mesmo com nome fora do id (o toque
                    // funciona; quem corrige nome/placeholder é o
                    // EnsureSingleAimButton do próximo Build). Botão
                    // no próprio nó legado morre com ele e não conta.
                    bool onLegacyNode = false;
                    foreach (Transform legacyNode in legacy)
                        if (node == legacyNode) onLegacyNode = true;
                    if (!onLegacyNode) return;
                    continue;
                }
                int score = 0;
                if (node.name == AimButton.ElementId) score += 4;
                if (button.enabled) score += 2;
                if (IsActiveChainBelow(button, branch)) score += 1;
                if (score > candidateScore)
                {
                    candidate = button;
                    candidateScore = score;
                }
            }
            if (candidate != null)
                candidate.transform.SetParent(root, false);
        }

        // Cadeia ativa do botão até (sem incluir) o contêiner legado:
        // o ativo/inativo do legado não conta, pois o resgate tira o
        // botão de lá; ancestral inativo entre os dois continua
        // inativo depois da promoção ao root.
        private static bool IsActiveChainBelow(
            AimButton button, Transform legacyNode)
        {
            for (Transform node = button.transform;
                 node != null && node != legacyNode;
                 node = node.parent)
            {
                if (!node.gameObject.activeSelf) return false;
            }
            return true;
        }

        private static bool HasLegacyCentralReticleAncestor(
            Transform node, Transform root)
        {
            for (Transform parent = node.parent;
                 parent != null && parent != root;
                 parent = parent.parent)
            {
                if (IsLegacyCentralReticle(parent.name))
                    return true;
            }
            return false;
        }

        // Legado/duplicado é qualquer nome que a personalização já
        // rejeita como id de mira, nas mesmas leituras: termo
        // inequívoco colado ("CrossHair"/"cross-hair"/
        // "ReticleContainer"/"player-reticle"/"AimPoint") e os
        // sinônimos que catálogo/loja/controlador já barravam e
        // daqui escapavam até em ASCII puro — abreviação
        // ("XHair"/"×hair"), ponto central ("AimDot"/
        // "CenterDot"/"CentreDot"/"RedDot"), retículo
        // ("Graticule"/"Graticula"), fios ("Crosswire"),
        // "Sightline" (token único: a regra do "sight" exato não
        // o alcançava), "Mirilla" (ES)/"Mirino" (IT), que não
        // contêm "mira", e a mira/acessório "Scope"/"Optic"
        // (token inteiro "scope(s)"/"scoped"/"optic(s)", como
        // catálogo/loja/controlador já barravam: "ScopeOverlay"/
        // "OpticContainer"/"sco-pe"/"sc0pe"/"op-tic" escapavam
        // inteiros daqui) — legado com qualquer um desses nomes
        // desenhava a segunda mira sem a varredura tocar nele,
        // "mira"
        // colada fora da whitelist do botão ("MiraCentral"/
        // "CentralMira"/"mirinha-container" — antes escapavam: só
        // token exato casava), "sight" inteiro ou partido entre
        // tokens vizinhos ("si-ght"/"s-1-ght"/"si-1-ght"/
        // "sigh-7"), dígito/símbolo leet substituído ou inserido
        // ("cr0sshair"/"6unsight"/"si6ht"/"retic1e"/"re7icu7e"/
        // "(rosshair"/"cross#air"/"mir@"/"cross2hair"/"mi1ra") e
        // Unicode disfarçado (largura cheia, acento, homóglifo
        // cirílico/grego/armênio/copta/cherokee/lisu, lunate
        // invertido, Latin Extended-A/B/C/D sem decomposição
        // ("Ɯira"/"croƨƨhair"/"sighŧ"/"Ɱira" — o FormKD não
        // desfaz gancho/traço, então escapavam inteiros), small
        // caps, cercada, modificadora (inclusive a capital
        // "ᴹᴵᴿᴬ"), script/fraktur de Letterlike ("ℳira"),
        // lunate maiúsculo ("Ϲrosshair"), IPA virado/com gancho
        // ("ɱira"/"ʃight"), símbolo-letra ("©rosshair"/"sigh†"),
        // matemática, dígito de outro sistema).
        // Sem falso positivo nos legítimos: "Miranda"/"Mirage"/
        // "insight"/"oversight"/"escopeta"/"WeaponHudEscopeta"/
        // "telescope"/"microscope"/"optical"/"mirar1"/"AimButton"
        // e o ícone qualificado ("CrosshairIcon"/
        // "KillFeedCrosshairIcon"/"CrosshairIconContainer"/
        // "WeaponSightIcon"/"ScopeIcon"/"WeaponScopeIcon"/
        // "OpticIcon", inclusive separado/leet/clone) passam —
        // apagar elemento legítimo
        // do HUD seria pior que o resíduo que esta varredura
        // remove.
        // Cache por nome (só main thread: Build/LateUpdate). O
        // julgamento completo (normalização Unicode + ~20 buscas
        // por alias + tokens) custa ~0,1 ms por nome comum, e as
        // varreduras o repetem nos MESMOS nomes para sempre:
        // legado UGUI a cada 1 s na árvore do HUD, duplicado a
        // cada 0,5 s na árvore do WeaponHUD e em todo UIDocument
        // estrangeiro — centenas de nós × 0,1 ms = hitch periódico
        // de dezenas de ms no meio do gameplay. Nome é imutável
        // como chave e o veredito é função pura do nome, então o
        // cache preserva a semântica exata; limitado (limpa ao
        // passar de 512) para nome gerado em runtime não vazar.
        private static readonly Dictionary<string, bool>
            s_LegacyVerdictCache = new Dictionary<string, bool>();

        internal static bool IsLegacyCentralReticle(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            bool verdict;
            if (s_LegacyVerdictCache.TryGetValue(name, out verdict))
                return verdict;
            verdict = IsLegacyCentralReticleUncached(name);
            if (s_LegacyVerdictCache.Count >= 512)
                s_LegacyVerdictCache.Clear();
            s_LegacyVerdictCache[name] = verdict;
            return verdict;
        }

        private static bool IsLegacyCentralReticleUncached(string name)
        {
            // Normalizar antes de tirar clone/duplicado: o sufixo
            // disfarçado ("Crosshair (Ｃｌｏｎｅ)") também sai, e
            // espaços nas pontas idem (" Crosshair " desenha a
            // segunda mira igual ao "Crosshair").
            name = StripCloneSuffixes(NormalizeName(name).Trim());
            if (name.Length == 0) return false;

            // Formas planas: só caracteres de token (letra/dígito/
            // símbolo leet) e só letras. A segunda revela o termo
            // com dígito/símbolo INSERIDO ("cross2hair" -> letras
            // "crosshair"; "mi1ra" -> "mira"), que na forma leet
            // vira letra a mais ("miira") e some.
            var glued = new StringBuilder(name.Length);
            var lettersOnly = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (char.IsLetterOrDigit(c) || LeetSymbolChar(c) != '\0')
                    glued.Append(LowerAliasChar(c));
                if (char.IsLetter(c))
                    lettersOnly.Append(LowerAliasChar(c));
            }
            string flat = glued.ToString();
            string letters = lettersOnly.ToString();

            // Ícone qualificado, não mira central — padrão exato
            // nas formas planas (separador/caixa/leet/sufixo
            // numérico não mudam o ícone: "Crosshair-Icon"/
            // "Cr0sshairIcon"/"CrosshairIcon2" passam).
            // "CrosshairIconMira"/"CentralCrosshairIcon" não são
            // o ícone e caem nas regras abaixo.
            if (IsReticleIconFlat(flat) || IsReticleIconFlat(letters))
                return false;

            if (GluedHasReticleTerm(flat)
                || (letters.Length != flat.Length
                    && GluedHasReticleTerm(letters)))
                return true;
            return HasReticleToken(name);
        }

        // Padrão fechado do ícone legítimo, por alias nas formas
        // planas: [killfeed|weapon] termo-de-mira icon(s)
        // [container(s)] e nada mais. Cobre o ícone do kill feed
        // ("KillFeedCrosshairIcon"), o contêiner dele
        // ("CrosshairIconContainer") e o ícone da arma
        // ("WeaponSightIcon"/"SightIcon"/"ReticleIcon"/
        // "MiraIcon") e o dos sinônimos ("XHairIcon"/
        // "CenterDotIcon"/"RedDotIcon"/"SightlineIcon"/
        // "ScopeIcon"/"ScopedIcon"/"OpticIcon" — sem
        // isto, barrar o sinônimo apagaria o ícone qualificado
        // junto) sem abrir brecha p/ a mira central se
        // esconder atrás de "icon": termo fora do padrão
        // ("CrosshairIconMira"), qualificador central
        // ("CentralCrosshairIcon"/"MiraCentralIcon") ou
        // contêiner antes do ícone ("CrosshairContainerIcon")
        // não casam e caem nas regras de legado.
        // Da mais longa p/ a mais curta onde há prefixo comum
        // ("sightline" antes de "sight": casar "sight" primeiro
        // deixaria "lineicon" e o ícone cairia como legado).
        private static readonly string[] IconReticleTerms =
        {
            "crosshair", "sightline", "centerdot", "centredot",
            "graticule", "graticula", "crosswire", "ironsight",
            "gunsight", "aimpoint", "reticulo", "reticula",
            "reticule", "reticle", "mirinha", "mirilla",
            "aimdot", "reddot", "mirino", "scoped", "scope",
            "optic", "xhair", "sight", "mira",
        };

        private static bool IsReticleIconFlat(string flat)
        {
            int end = flat.Length;
            while (end > 0 && (char.IsDigit(flat[end - 1])
                    || LeetSymbolChar(flat[end - 1]) != '\0'))
                end--;
            string core = end == flat.Length
                ? flat : flat.Substring(0, end);
            int pos = 0;
            if (MatchesAliasAt(core, pos, "killfeed")) pos += 8;
            else if (MatchesAliasAt(core, pos, "weapon")) pos += 6;
            bool term = false;
            foreach (string candidate in IconReticleTerms)
            {
                if (!MatchesAliasAt(core, pos, candidate)) continue;
                pos += candidate.Length;
                term = true;
                break;
            }
            if (!term) return false;
            if (MatchesAliasAt(core, pos, "icons")) pos += 5;
            else if (MatchesAliasAt(core, pos, "icon")) pos += 4;
            else return false;
            if (MatchesAliasAt(core, pos, "containers")) pos += 10;
            else if (MatchesAliasAt(core, pos, "container")) pos += 9;
            return pos == core.Length;
        }

        // Clone instanciado ganha " (Clone)" e duplicado ganha
        // " (1)"/" (2)"/..., possivelmente repetidos/combinados
        // ("Crosshair (Clone) (1)"); qualquer um desenha a
        // segunda mira igual ao nome base.
        private static string StripCloneSuffixes(string name)
        {
            const string cloneSuffix = " (Clone)";
            while (true)
            {
                name = name.TrimEnd();
                if (name.EndsWith(cloneSuffix,
                        StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(
                        0, name.Length - cloneSuffix.Length);
                    continue;
                }
                int open = name.LastIndexOf(" (",
                    StringComparison.Ordinal);
                if (open <= 0 || !name.EndsWith(")",
                        StringComparison.Ordinal))
                    break;
                bool digits = open + 2 < name.Length - 1;
                for (int i = open + 2; digits && i < name.Length - 1; i++)
                    digits = name[i] >= '0' && name[i] <= '9';
                if (!digits) break;
                name = name.Substring(0, open);
            }
            return name.Trim();
        }

        // Termo inequívoco contido no texto plano, por alias
        // (dígito/símbolo/homóglifo ambíguo vale pelas leituras
        // que imita): separador, camelCase, leet e inserido
        // valem igual p/ os sinônimos ("center-dot"/"CenterDot"/
        // "centerd0t"/"center2dot" via só-letras, "r3dd0t",
        // "sight1ine", "×hair" com × normalizado p/ x). "aim"/
        // "center"/"dot"/"wire" sozinhos seguem legítimos.
        // "mira" só depois de tirar as palavras
        // permitidas: "mirar"/"mirada"/"mirante" são o botão e
        // "Miranda"/"Mirage"/"admira..." são legítimos, mas
        // "MiraCentral"/"CentralMira" fora delas é a mira.
        private static bool GluedHasReticleTerm(string flat)
        {
            if (ContainsAlias(flat, "crosshair")
                || ContainsAlias(flat, "xhair")
                || ContainsAlias(flat, "reticle")
                || ContainsAlias(flat, "reticulo")
                || ContainsAlias(flat, "reticula")
                || ContainsAlias(flat, "reticule")
                || ContainsAlias(flat, "aimpoint")
                || ContainsAlias(flat, "gunsight")
                || ContainsAlias(flat, "ironsight")
                || ContainsAlias(flat, "aimdot")
                || ContainsAlias(flat, "centerdot")
                || ContainsAlias(flat, "centredot")
                || ContainsAlias(flat, "graticule")
                || ContainsAlias(flat, "graticula")
                || ContainsAlias(flat, "crosswire")
                || ContainsAlias(flat, "sightline")
                || ContainsAlias(flat, "mirilla")
                || ContainsAlias(flat, "mirino")
                || ContainsAlias(flat, "reddot"))
                return true;
            foreach (string allowed in MiraWhitelistWords)
                flat = RemoveAliasOccurrences(flat, allowed);
            return ContainsAlias(flat, "mira")
                || ContainsAlias(flat, "mirinh");
        }

        // Da mais longa p/ a mais curta: a remoção não pode comer
        // um prefixo e deixar resto que vire "mira".
        private static readonly string[] MiraWhitelistWords =
        {
            "miradores", "mirantes", "mirando", "miranda",
            "mirante", "mirador", "miradas", "mirage", "admira",
            "mirada", "mirar",
        };

        private static readonly string[] ReticleWords =
        {
            "crosshair", "crosshairs", "reticle", "reticles",
            "reticulo", "reticulos", "reticula", "reticulas",
            "reticule", "reticules", "mira", "miras", "mirinha",
            "mirinhas", "aimpoint", "aimpoints", "gunsight",
            "gunsights", "ironsight", "ironsights", "sight",
            "sights", "xhair", "xhairs", "aimdot", "aimdots",
            "centerdot", "centerdots", "centredot",
            "centredots", "graticule", "graticules",
            "graticula", "graticulas", "crosswire",
            "crosswires", "sightline", "sightlines",
            "mirilla", "mirillas", "mirino", "mirinos",
            "reddot", "reddots",
            // Mira/acessório só como token inteiro, como "sight":
            // colado no plano pegaria "escopeta" (a arma do HUD)/
            // "telescope"/"microscope"/"optical", legítimos.
            "scope", "scopes", "scoped", "optic", "optics",
        };

        private static bool IsExactReticleWord(string word)
        {
            foreach (string term in ReticleWords)
                if (EqualsAlias(word, term)) return true;
            return false;
        }

        private static bool IsReticleWord(string word)
        {
            if (IsExactReticleWord(word)) return true;
            // Mira colada sem fronteira ("miracentral"): prefixo
            // fora da whitelist é a mira; "miranda"/"mirage"/
            // "mirar" exatos são legítimos e passam.
            if (!MatchesAliasAt(word, 0, "mira")
                && !MatchesAliasAt(word, 0, "mirinh"))
                return false;
            foreach (string allowed in MiraWhitelistWords)
                if (EqualsAlias(word, allowed)) return false;
            return true;
        }

        // Token inteiro (separador/camelCase/letra↔dígito sem
        // disfarce) e termo curto partido entre tokens vizinhos
        // ("si-ght"/"sco-pe"/"op-tic"). "sight"/"scope"/"optic"
        // colados NÃO são procurados no plano: "insight"/
        // "oversight"/"sightseeing"/"escopeta"/"telescope"/
        // "optical" passam; partido exige 2+ tokens, o que
        // separa "si-ght" de "ins-ight" (a junção é "insight",
        // nunca prefixo do termo).
        private static bool HasReticleToken(string normalized)
        {
            var token = new StringBuilder();
            var tokenForms = new List<string[]>();
            bool prevDigit = false;
            for (int i = 0; i <= normalized.Length; i++)
            {
                char c = i < normalized.Length ? normalized[i] : '\0';
                bool alnum = i < normalized.Length
                    && char.IsLetterOrDigit(c);
                bool tokenChar = alnum
                    || (i < normalized.Length
                        && LeetSymbolChar(c) != '\0');
                // Dígito-disfarce é letra p/ token; só dígito sem
                // letra (2/8) separa ("mira2" é token "mira").
                bool digit = alnum && char.IsDigit(c)
                    && LeetDigitChar(c) == '\0';
                bool boundary = !tokenChar
                    || (token.Length > 0
                        && ((char.IsUpper(c)
                                && (char.IsLower(normalized[i - 1])
                                    || char.IsDigit(normalized[i - 1])
                                    || (char.IsUpper(normalized[i - 1])
                                        && i + 1 < normalized.Length
                                        && char.IsLower(
                                            normalized[i + 1]))))
                            || digit != prevDigit));
                if (boundary && token.Length > 0)
                {
                    if (FlushReticleToken(token.ToString(), tokenForms))
                        return true;
                    token.Length = 0;
                }
                if (tokenChar)
                {
                    token.Append(c);
                    prevDigit = digit;
                }
            }
            return SplitReticleToken(tokenForms);
        }

        private static bool FlushReticleToken(
            string raw, List<string[]> tokenForms)
        {
            // Sufixo dígito/símbolo não muda o nome: "sight1"/
            // "mira2" são a mira e "mirar1" é o botão — na forma
            // leet cheia "sight1" viraria "sighti" e escapava.
            int end = raw.Length;
            while (end > 0 && (char.IsDigit(raw[end - 1])
                    || LeetSymbolChar(raw[end - 1]) != '\0'))
                end--;
            string stripped = LowerAliasText(raw.Substring(0, end));
            string full = LowerAliasText(raw);
            var letters = new StringBuilder(raw.Length);
            foreach (char c in raw)
                if (char.IsLetter(c))
                    letters.Append(LowerAliasChar(c));
            string lettersText = letters.ToString();

            // Formas p/ o termo partido, todas as leituras do
            // token: cheia ("s1" vale "si" por alias; "1" vale
            // "i" em "s-1-ght"), sem sufixo ("si1" -> "si") e
            // só-letras ("s1i" -> "si", inserido). Token sem
            // letra ou misto também vale vazio (inserido entre
            // vizinhos: "si-1-ght"/"si-x-ght") e cada
            // dígito/símbolo sozinho (a letra que falta:
            // "s-1a-ght" = s + 1(i) + ght).
            var forms = new List<string>();
            AddTokenForm(forms, full);
            AddTokenForm(forms, stripped);
            AddTokenForm(forms, lettersText);
            bool hasDigitOrSymbol = false;
            foreach (char c in raw)
                if (!char.IsLetter(c)) hasDigitOrSymbol = true;
            if (lettersText.Length == 0 || hasDigitOrSymbol
                || raw.Length == 1)
                AddTokenForm(forms, string.Empty);
            if (hasDigitOrSymbol)
                foreach (char c in raw)
                    if (!char.IsLetter(c))
                        AddTokenForm(forms,
                            LowerAliasChar(c).ToString());
            tokenForms.Add(forms.ToArray());

            if (IsReticleWord(stripped)) return true;
            // Leet substituído dentro do token ("s1ght"/"$ight"/
            // "mir@"): a forma cheia é o termo exato. Só exato,
            // não prefixo: "mirar1" não cai como "mirari".
            if (IsExactReticleWord(full)) return true;
            // Leet inserido ("si1ght"/"mi1ra"): só as letras
            // revelam o termo. Exato, p/ "insight" passar.
            return lettersText.Length != raw.Length
                && IsExactReticleWord(lettersText);
        }

        private static void AddTokenForm(List<string> forms, string form)
        {
            if (!forms.Contains(form)) forms.Add(form);
        }

        // Termos curtos que só valem inteiros/partidos, nunca
        // colados no plano (ver ReticleWords).
        private static readonly string[] SplitReticleTerms =
        {
            "sight", "sights", "scope", "scopes", "scoped",
            "optic", "optics",
        };

        // Termo curto partido entre tokens vizinhos ("si-ght"/
        // "sco-pe"/"sc0-pe"/"op-tic"), em qualquer forma de cada
        // token (DP sobre prefixos que ainda podem virar um dos
        // termos por alias; 2+ tokens).
        private static bool SplitReticleToken(
            List<string[]> tokenForms)
        {
            var partials = new List<string>();
            var partialTokens = new List<int>();
            for (int i = 0; i < tokenForms.Count; i++)
            {
                var next = new List<string>();
                var nextTokens = new List<int>();
                var seen = new HashSet<string>();
                for (int s = -1; s < partials.Count; s++)
                {
                    string source = s < 0 ? string.Empty : partials[s];
                    int used = s < 0 ? 0 : partialTokens[s];
                    foreach (string form in tokenForms[i])
                    {
                        string built = source + form;
                        if (built.Length > 6
                            || !IsSplitTermPrefix(built))
                            continue;
                        int tokens = used + 1;
                        if (tokens >= 2)
                            foreach (string term in SplitReticleTerms)
                                if (EqualsAlias(built, term))
                                    return true;
                        string key = built + "|"
                            + (tokens >= 2 ? "2" : "1");
                        if (seen.Add(key))
                        {
                            next.Add(built);
                            nextTokens.Add(tokens);
                        }
                    }
                }
                partials = next;
                partialTokens = nextTokens;
            }
            return false;
        }

        private static bool IsSplitTermPrefix(string text)
        {
            foreach (string term in SplitReticleTerms)
            {
                if (text.Length > term.Length) continue;
                bool prefix = true;
                for (int i = 0; i < text.Length && prefix; i++)
                    prefix = CharMatchesAlias(text[i], term[i]);
                if (prefix) return true;
            }
            return false;
        }

        // Casamento por alias: o caractere cru (dígito, símbolo
        // leet ou placeholder de homóglifo ambíguo) pode ser a
        // letra do termo pelas leituras que imita (1/!/| = i e l,
        // 7 = t e l, 9 = g e q, р = p e r, с = c e s, μ = m e u).
        // Letra comum só casa consigo mesma (já vem sem
        // caixa/acento da normalização).
        private static bool CharMatchesAlias(char c, char termChar)
        {
            if (c == termChar) return true;
            switch (c)
            {
                case '0': return termChar == 'o';
                case '1': case '!': case '|': case '/': case '\\':
                    return termChar == 'i' || termChar == 'l';
                case '2': return termChar == 'z';
                case '3': case '\u20AC': return termChar == 'e';
                case '4': case '@': case '^': return termChar == 'a';
                case '5': case '$': case '\u00A7': case '~':
                    return termChar == 's';
                case '6': return termChar == 'g';
                case '7': return termChar == 't' || termChar == 'l';
                case '8': return termChar == 'b';
                case '9': return termChar == 'g' || termChar == 'q';
                case '+': return termChar == 't';
                case '(': case '<': case '{': case '[':
                case '\u00A2': return termChar == 'c';
                case '#': return termChar == 'h';
                case '\u00A3': return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                case '\u03BC': // μ = m/u
                    return termChar == 'm' || termChar == 'u';
                case '\u03C5': // υ = u/y
                    return termChar == 'u' || termChar == 'y';
                case '\u0440': // р/ρ = p/r
                    return termChar == 'p' || termChar == 'r';
                case '\u0441': // с/ς/ϲ = c/s
                    return termChar == 'c' || termChar == 's';
                case '\u0445': // х/χ = x/h
                    return termChar == 'x' || termChar == 'h';
                case '\u043D': // н = h/n
                case '\u0397': // Η = h/n
                    return termChar == 'h' || termChar == 'n';
                case '\u03BD': // ν = v/n
                    return termChar == 'v' || termChar == 'n';
                case '\u0438': // и = i/n/u
                    return termChar == 'i' || termChar == 'n'
                        || termChar == 'u';
                case '\u0433': // г = r/g
                case '\u0263': // ɣ = r/g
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
                    return termChar == 'n' || termChar == 'u'
                        || termChar == 'o';
                case '\u057D': // ս = u/s
                    return termChar == 'u' || termChar == 's';
                case '\u0574': // մ = m/u
                    return termChar == 'm' || termChar == 'u';
                // Placeholders copta/heta: sobrevivem ao FormKD
                // do Mono (placeholder Latin Extended-D vira '9'
                // na decomposição e a leitura se perde).
                case '\u2CA5': // ⲥ/ϵ/϶ = c/e
                    return termChar == 'c' || termChar == 'e';
                case '\u0371': // ͱ/ꟷ I deitado = h/i
                    return termChar == 'h' || termChar == 'i';
                case '\u2CB1': // ⲱ/ꟺ/ꟽ M virado = w/m/o
                    return termChar == 'w' || termChar == 'm'
                        || termChar == 'o';
                case '\u2CA3': // ⲣ/ꟼ P invertido = p/q/r
                    return termChar == 'p' || termChar == 'q'
                        || termChar == 'r';
                // Placeholders Latin Extended-B (forma plana já
                // vem em minúscula: Ɔ->ɔ, Ə->ə, Ʒ->ʒ, Ʌ->ʌ).
                case '\u0186': case '\u0254': // Ɔ/ɔ = c/o
                    return termChar == 'c' || termChar == 'o';
                case '\u018F': case '\u0259': // Ə/ə = e/a
                    return termChar == 'e' || termChar == 'a';
                case '\u01B7': case '\u0292': // Ʒ/ʒ = e/z
                    return termChar == 'e' || termChar == 'z';
                case '\u0245': case '\u028C': // Ʌ/ʌ = a/v
                    return termChar == 'a' || termChar == 'v';
                default: return false;
            }
        }

        private static bool MatchesAliasAt(
            string text, int start, string term)
        {
            if (start < 0 || start + term.Length > text.Length)
                return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(text[start + i], term[i]))
                    return false;
            return true;
        }

        private static bool ContainsAlias(string text, string term)
        {
            for (int i = 0; i + term.Length <= text.Length; i++)
                if (MatchesAliasAt(text, i, term)) return true;
            return false;
        }

        private static bool EqualsAlias(string text, string term)
        {
            return text.Length == term.Length
                && MatchesAliasAt(text, 0, term);
        }

        private static string RemoveAliasOccurrences(
            string text, string term)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length;)
            {
                if (MatchesAliasAt(text, i, term))
                {
                    i += term.Length;
                    continue;
                }
                sb.Append(text[i]);
                i++;
            }
            return sb.ToString();
        }

        // Minúscula p/ forma plana/token, preservando o Η
        // maiúsculo: o placeholder dele é a própria maiúscula
        // (a minúscula η já normaliza p/ 'n' e perderia o 'h').
        private static char LowerAliasChar(char c)
        {
            return c == '\u0397' ? c : char.ToLowerInvariant(c);
        }

        private static string LowerAliasText(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text) sb.Append(LowerAliasChar(c));
            return sb.ToString();
        }

        // Símbolo leet disfarçado de letra (leitura principal;
        // quem decide no casamento é CharMatchesAlias).
        private static char LeetSymbolChar(char c)
        {
            switch (c)
            {
                case '@': case '^': return 'a';
                case '$': case '\u00A7': case '~': return 's';
                case '!': case '|': case '/': case '\\': return 'i';
                case '+': return 't';
                case '\u20AC': return 'e';
                case '(': case '<': case '{': case '[':
                case '\u00A2': return 'c';
                case '#': return 'h';
                case '\u00A3': return 'l';
                case '\u00A5': return 'y';
                default: return '\0';
            }
        }

        private static char LeetDigitChar(char c)
        {
            switch (c)
            {
                case '0': return 'o';
                case '1': return 'i';
                case '3': return 'e';
                case '4': return 'a';
                case '5': return 's';
                case '6': return 'g';
                case '7': return 't';
                case '9': return 'g';
                default: return '\0';
            }
        }

        // Tira o disfarce Unicode antes de comparar: largura
        // cheia, zero-width/soft-hyphen/filler no meio da palavra,
        // acento composto ou combinante, homóglifo, small caps,
        // cercada/modificadora/subscrita, matemática/cercada
        // astral, indicador regional e dígito de outro sistema.
        // Homóglifo ambíguo sai como placeholder canônico e quem
        // decide a leitura é CharMatchesAlias. Nome legítimo do
        // HUD é ASCII simples, então mapear a mais não alcança
        // controle de verdade — e "Miranda"/"insight"/"mirar1"
        // normalizados continuam passando pelas regras acima.
        private static string NormalizeName(string name)
        {
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char raw = name[i];
                if (char.IsHighSurrogate(raw)
                    && i + 1 < name.Length
                    && char.IsLowSurrogate(name[i + 1]))
                {
                    int codePoint = char.ConvertToUtf32(
                        raw, name[i + 1]);
                    char astral = AstralLetter(codePoint);
                    if (astral != '\0')
                    {
                        sb.Append(astral);
                        i++;
                        continue;
                    }
                }
                AppendNormalizedChar(sb, raw);
            }
            // FormKD desfaz compatibilidade do BMP e decompõe
            // acento composto ("MÍRA" -> "MI" + combinante,
            // removido abaixo). Segunda passada do mapa: o
            // FormKD decompõe homóglifo acentuado ("mїra" ->
            // "mіra", "άimpoint" -> "αimpoint") depois da
            // primeira passada; sem remapear, escapava.
            string decomposed = sb.ToString()
                .Normalize(NormalizationForm.FormKD);
            var clean = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                UnicodeCategory category =
                    CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark
                    || category == UnicodeCategory.EnclosingMark)
                    continue;
                AppendNormalizedChar(clean, c);
            }
            return clean.ToString();
        }

        private static void AppendNormalizedChar(
            StringBuilder sb, char c)
        {
            // Filler invisível de categoria letra (Hangul filler,
            // braille em branco): some como o zero-width.
            if (c == '\u115F' || c == '\u1160' || c == '\u3164'
                || c == '\uFFA0' || c == '\u2800')
                return;
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            if (category == UnicodeCategory.DecimalDigitNumber)
            {
                int digit = CharUnicodeInfo.GetDigitValue(c);
                if (digit >= 0 && digit <= 9)
                {
                    sb.Append((char)('0' + digit));
                    return;
                }
            }
            // Cercada/parentesada/pontuada/sobre/subscrita do BMP
            // mapeada à mão: o FormKD do Mono nem sempre decompõe
            // (e ⑴ viraria "(1)", com "(" leet injetado).
            if (c >= '\u2460' && c <= '\u2468')
            { sb.Append((char)('1' + (c - '\u2460'))); return; }
            if (c == '\u24EA' || c == '\u2070' || c == '\u2080'
                || c == '\u24FF')
            { sb.Append('0'); return; }
            if (c >= '\u2776' && c <= '\u277E')
            { sb.Append((char)('1' + (c - '\u2776'))); return; }
            if (c >= '\u2780' && c <= '\u2788')
            { sb.Append((char)('1' + (c - '\u2780'))); return; }
            if (c >= '\u278A' && c <= '\u2792')
            { sb.Append((char)('1' + (c - '\u278A'))); return; }
            if (c >= '\u2474' && c <= '\u247C')
            { sb.Append((char)('1' + (c - '\u2474'))); return; }
            if (c >= '\u2488' && c <= '\u2490')
            { sb.Append((char)('1' + (c - '\u2488'))); return; }
            if (c >= '\u24F5' && c <= '\u24FD')
            { sb.Append((char)('1' + (c - '\u24F5'))); return; }
            if (c == '\u00B9') { sb.Append('1'); return; }
            if (c == '\u00B2') { sb.Append('2'); return; }
            if (c == '\u00B3') { sb.Append('3'); return; }
            if (c >= '\u2074' && c <= '\u2079')
            { sb.Append((char)('4' + (c - '\u2074'))); return; }
            if (c >= '\u2081' && c <= '\u2089')
            { sb.Append((char)('1' + (c - '\u2081'))); return; }
            if (c >= '\u24B6' && c <= '\u24CF')
            { sb.Append((char)('A' + (c - '\u24B6'))); return; }
            if (c >= '\u24D0' && c <= '\u24E9')
            { sb.Append((char)('a' + (c - '\u24D0'))); return; }
            if (c >= '\u249C' && c <= '\u24B5')
            { sb.Append((char)('a' + (c - '\u249C'))); return; }
            switch (c)
            {
                case '\u00DF': sb.Append("ss"); return;
                case '\u00E6': sb.Append("ae"); return;
                case '\u00C6': sb.Append("AE"); return;
                case '\u0153': sb.Append("oe"); return;
                case '\u0152': sb.Append("OE"); return;
            }
            char homoglyph = HomoglyphChar(c);
            if (homoglyph == '\0')
            {
                // Maiúscula de homóglifo cuja minúscula já mapeia
                // ("Աimpoint"/"Ϲrosshair"/"Яeticle"/"MИra"/
                // "Гunsight"): sem isto escapava, porque a forma
                // plana só baixa a caixa DEPOIS da normalização e
                // o alias compara com a letra latina, não com a
                // minúscula disfarçada. Resultado em maiúscula
                // preserva fronteira camelCase e placeholder
                // (a forma plana o baixa de volta p/ o alias).
                // ASCII/legítimo não muda: minúscula de letra
                // comum não está no mapa ("Miranda"/"insight"/
                // "AimButton" seguem passando).
                char lower = char.ToLowerInvariant(c);
                if (lower != c)
                {
                    char mapped = HomoglyphChar(lower);
                    if (mapped != '\0')
                        homoglyph = char.ToUpperInvariant(mapped);
                }
            }
            sb.Append(homoglyph != '\0' ? homoglyph : c);
        }

        // Astral: matemática (blocos de 52 letras), dígito
        // matemático, cercada/quadrada e indicador regional.
        private static char AstralLetter(int codePoint)
        {
            int[] letterBlocks =
            {
                0x1D400, 0x1D434, 0x1D468, 0x1D49C, 0x1D4D0,
                0x1D504, 0x1D538, 0x1D56C, 0x1D5A0, 0x1D5D4,
                0x1D608, 0x1D63C, 0x1D670,
            };
            foreach (int block in letterBlocks)
            {
                int offset = codePoint - block;
                if (offset >= 0 && offset < 52)
                    return offset < 26
                        ? (char)('A' + offset)
                        : (char)('a' + offset - 26);
            }
            if (codePoint >= 0x1D7CE && codePoint <= 0x1D7FF)
                return (char)('0' + (codePoint - 0x1D7CE) % 10);
            if (codePoint >= 0x1F130 && codePoint <= 0x1F149)
                return (char)('A' + codePoint - 0x1F130);
            if (codePoint >= 0x1F150 && codePoint <= 0x1F169)
                return (char)('A' + codePoint - 0x1F150);
            if (codePoint >= 0x1F170 && codePoint <= 0x1F189)
                return (char)('A' + codePoint - 0x1F170);
            if (codePoint >= 0x1F1E6 && codePoint <= 0x1F1FF)
                return (char)('A' + codePoint - 0x1F1E6);
            return '\0';
        }

        // Homóglifo visual -> letra latina que ele imita;
        // ambíguo -> placeholder canônico (ver CharMatchesAlias).
        private static char HomoglyphChar(char c)
        {
            // Cherokee (Ꭰ-Ᏽ maiúscula, ꭰ-ꮿ/ᏸ-ᏽ pequena): o
            // silabário emprestou glifos latinos com outro som
            // (Ꮯ lê C, Ꭺ lê A, Ꭵ lê i, Ꮇ lê M, Ꮝ lê S), então
            // a tabela é pela FORMA, não pelo nome fonético.
            // '.' = glifo sem leitura latina clara (laço), fica
            // como está. Maiúscula devolve maiúscula (fronteira
            // camelCase), pequena devolve minúscula.
            if ((c >= '\u13A0' && c <= '\u13F5')
                || (c >= '\uAB70' && c <= '\uABBF')
                || (c >= '\u13F8' && c <= '\u13FD'))
            {
                const string cherokee =
                    "drtooisory" + "ajeapah\u03B3aw"
                    + "o\u0440gmaaohsy" + "otgnhzqoi\u03C9"
                    + "\u03B3vweuo4bt." + "rlwsbjjvs\u03C3"
                    + ".llcu\u03B3pcvh" + "kdcgwoog6."
                    + "bshgbg";
                bool upper = c >= '\u13A0' && c <= '\u13F5';
                int index = upper ? c - '\u13A0'
                    : c >= '\uAB70' ? c - '\uAB70'
                    : 80 + (c - '\u13F8');
                char mapped = cherokee[index];
                if (mapped == '.') return '\0';
                return upper
                    ? char.ToUpperInvariant(mapped) : mapped;
            }
            // Lisu (ꓐ-ꓷ): letras de forma latina maiúscula,
            // algumas espelhadas/invertidas (ꓚ C, ꓛ C
            // invertido, ꓮ A, ꓲ I, ꓟ M, ꓢ S, ꓰ E, ꓡ L,
            // ꓑ P, ꓖ G, ꓧ H). Maiúscula preserva a fronteira
            // camelCase ("Weaponꓢight" separa Sight).
            if (c >= '\uA4D0' && c <= '\uA4F7')
            {
                const string lisu =
                    "BPdDTTGKKJ" + "CCZFFMNLSR"
                    + "RAVHGrWXYB" + "AAEEIOU\u0438rD";
                return lisu[c - '\uA4D0'];
            }
            switch (c)
            {
                // Capital modificadora (ᴬ-ᵂ/ⱽ): alfabeto inteiro
                // de forma maiúscula que o FormKD não desfaz —
                // "ᴹᴵᴿᴬ"/"ᴬimpoint"/"Sᴵght" escapavam inteiros,
                // embora a small cap e a modificadora minúscula já
                // estivessem mapeadas. Maiúscula preserva a
                // fronteira camelCase; nome legítimo é ASCII, e
                // "ᴹirar"/"ᴬimButton"/"Crosshairᴵcon" caem nas
                // mesmas regras do nome sem disfarce (botão e ícone
                // qualificado seguem passando).
                case '\u1D2C': return 'A';
                case '\u1D2E': return 'B';
                case '\u1D30': return 'D';
                case '\u1D31': return 'E';
                case '\u1D32': return '\u018F';
                case '\u1D33': return 'G';
                case '\u1D34': return 'H';
                case '\u1D35': return 'I';
                case '\u1D36': return 'J';
                case '\u1D37': return 'K';
                case '\u1D38': return 'L';
                case '\u1D39': return 'M';
                case '\u1D3A': case '\u1D3B': return 'N';
                case '\u1D3C': return 'O';
                case '\u1D3E': return 'P';
                case '\u1D3F': return 'R';
                case '\u1D40': return 'T';
                case '\u1D41': return 'U';
                case '\u2C7D': return 'V';
                case '\u1D42': return 'W';
                // Script/fraktur de Letterlike Symbols: são as
                // letras que faltam nos blocos matemáticos astrais
                // (ℬℰℱℋℐℒℳℛ/ℭℌℑℜℨ) mais ℯℊℎℴ℘ℹ — "ℳira"/
                // "ℛeticle"/"Crossℎair"/"Sℹght" escapavam.
                case '\u212C': return 'B';
                case '\u212D': return 'C';
                case '\u2130': return 'E';
                case '\u2131': case '\u2132': return 'F';
                case '\u210B': case '\u210C': return 'H';
                case '\u2110': case '\u2111': case '\u2139':
                case '\u2129': return 'I';
                case '\u2112': return 'L';
                case '\u2133': return 'M';
                case '\u2118': return 'P';
                case '\u211B': case '\u211C': return 'R';
                case '\u2128': return 'Z';
                case '\u212F': case '\u2107': return 'e';
                case '\u210A': return 'g';
                case '\u210E': return 'h';
                case '\u2134': return 'o';
                // Símbolo de forma de letra: ©/®/¶ valem pela
                // letra, † pelo t e ¦ pelo 1 leet (i/l) —
                // "©rosshair"/"mi®a"/"sigh†" escapavam porque
                // símbolo não é letra nem leet conhecido e sumia
                // da forma plana.
                case '\u00A9': return 'c';
                case '\u00AE': return 'r';
                case '\u00B6': return 'p';
                case '\u2020': case '\u2021': return 't';
                case '\u00A6': return '1';
                // Small caps / modificadora / subscrita / IPA.
                case '\u1D00': case '\u1D43': case '\u2090':
                case '\u0251': case '\u0250': case '\u00AA':
                    return 'a';
                case '\u0299': case '\u1D47': return 'b';
                case '\u1D04': case '\u1D9C': case '\u2102':
                    return 'c';
                case '\u1D05': case '\u1D48': case '\u00F0':
                    return 'd';
                case '\u00D0': return 'D';
                case '\u1D07': case '\u1D49': case '\u2091':
                case '\u025B': case '\u212E':
                    return 'e';
                case '\uA730': case '\u1DA0': case '\u0192':
                    return 'f';
                case '\u0262': case '\u1D4D': case '\u0261':
                    return 'g';
                case '\u029C': case '\u02B0': case '\u2095':
                case '\u210F': return 'h';
                case '\u026A': case '\u2071': case '\u1D62':
                case '\u0269': case '\u0131': return 'i';
                case '\u1D0A': case '\u02B2': case '\u2C7C':
                    return 'j';
                case '\u1D0B': case '\u1D4F': case '\u2096':
                    return 'k';
                case '\u212A': return 'K';
                case '\u029F': case '\u02E1': case '\u2097':
                case '\u2113': case '\u0142': return 'l';
                case '\u0141': return 'L';
                case '\u1D0D': case '\u1D50': case '\u2098':
                    return 'm';
                case '\u0274': case '\u207F': case '\u2099':
                    return 'n';
                case '\u1D0F': case '\u1D52': case '\u2092':
                case '\u00F8': case '\u00BA': return 'o';
                case '\u00D8': return 'O';
                case '\u1D18': case '\u1D56': case '\u209A':
                    return 'p';
                case '\uA7AF': return 'q';
                case '\u0280': case '\u02B3': case '\u1D63':
                    return 'r';
                case '\uA731': case '\u02E2': case '\u209B':
                case '\u017F': return 's';
                case '\u1D1B': case '\u1D57': case '\u209C':
                    return 't';
                case '\u1D1C': case '\u1D58': case '\u1D64':
                case '\u028A': return 'u';
                case '\u1D20': case '\u1D5B': case '\u1D65':
                case '\u028B': return 'v';
                case '\u1D21': case '\u02B7': return 'w';
                case '\u02E3': case '\u2093': return 'x';
                // Sinal de multiplicação/cruz: "×hair" é o
                // cross abreviado e "cross×hair" idem (mesmo
                // mapa da fachada de personalização).
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    return 'x';
                case '\u028F': case '\u02B8': return 'y';
                case '\u1D22': case '\u1DA6': case '\u0290':
                case '\u0291': return 'z';
                // IPA com gancho/virado que faltava: ɱ/ɹ/ʃ/ɯ/ʍ
                // ("ɱira"/"miɹa"/"ʃight" escapavam; "inʃight"
                // normaliza p/ insight e segue passando) e a
                // família de gancho pela letra-base. Ambíguo vira
                // placeholder (ɕ c/s, ʍ w/m, ɷ ω, ʓ Ʒ, ɤ γ).
                case '\u0271': case '\u026F': return 'm';
                case '\u0279': return 'r';
                case '\u0283': case '\u0282': return 's';
                case '\u0255': return '\u0441';
                case '\u028D': return '\u2CB1';
                case '\u026D': case '\u026B': return 'l';
                case '\u0273': case '\u0272': return 'n';
                case '\u0288': case '\u0287': return 't';
                case '\u0256': return 'd';
                case '\u0253': return 'b';
                case '\u0257': return 'd';
                case '\u0260': return 'g';
                case '\u029B': return 'G';
                case '\u0266': return 'h';
                case '\u0275': return 'o';
                case '\u028E': return 'y';
                case '\u029D': return 'j';
                case '\u029E': return 'k';
                case '\u0281': return 'R';
                case '\u0277': return '\u03C9';
                case '\u0293': return '\u01B7';
                case '\u0264': return '\u03B3';
                case '\u212B': return 'A';
                case '\u210D': return 'H';
                case '\u2115': return 'N';
                case '\u2119': return 'P';
                case '\u211A': return 'Q';
                case '\u211D': return 'R';
                case '\u2124': return 'Z';
                // Cirílico.
                case '\u0430': return 'a';
                case '\u0410': return 'A';
                case '\u0432': return 'b';
                case '\u0412': return 'B';
                case '\u0435': case '\u0451': case '\u0454':
                case '\u04D9': return 'e';
                case '\u0415': case '\u0401': case '\u0404':
                    return 'E';
                case '\u043A': return 'k';
                case '\u041A': return 'K';
                case '\u043C': return 'm';
                case '\u041C': return 'M';
                case '\u043E': return 'o';
                case '\u041E': return 'O';
                case '\u043F': return 'n';
                case '\u0442': return 't';
                case '\u0422': return 'T';
                case '\u0443': return 'y';
                case '\u0423': return 'Y';
                case '\u044F': return 'r';
                case '\u0456': return 'i';
                case '\u0406': return 'I';
                case '\u0458': return 'j';
                case '\u0408': return 'J';
                case '\u0455': return 's';
                case '\u0405': return 'S';
                case '\u04BB': return 'h';
                case '\u04BA': return 'H';
                case '\u0491': return 'g';
                case '\u041D': return '\u0397';
                case '\u0420': case '\u03C1': case '\u03F1':
                    return '\u0440';
                case '\u0421': case '\u03F2': return '\u0441';
                case '\u0425': case '\u03C7': return '\u0445';
                // Grego.
                case '\u03B1': return 'a';
                case '\u0391': return 'A';
                case '\u03B2': return 'b';
                case '\u0392': return 'B';
                case '\u03B5': return 'e';
                case '\u0395': return 'E';
                case '\u0396': return 'Z';
                case '\u03B7': return 'n';
                case '\u03B9': return 'i';
                case '\u0399': return 'I';
                case '\u03BA': case '\u03F0': return 'k';
                case '\u039A': return 'K';
                case '\u039C': return 'M';
                case '\u039D': return 'N';
                case '\u03BF': return 'o';
                case '\u039F': return 'O';
                case '\u03C0': return 'n';
                case '\u03C2': return '\u03C3';
                case '\u03A3': return '\u03C3';
                case '\u03C4': return 't';
                case '\u03A4': return 'T';
                case '\u03A1': return '\u0440';
                case '\u03A7': return '\u0445';
                case '\u03A5': return '\u03C5';
                case '\u03A9': case '\u2126': return '\u03C9';
                case '\u0393': return '\u03B3';
                case '\u00B5': return '\u03BC';
                // Armênio / copta.
                case '\u0561': return 'a';
                case '\u0565': return 'e';
                case '\u056B': return 'i';
                case '\u056D': return 'x';
                case '\u056F': return 'k';
                case '\u0570': return 'h';
                case '\u0575': return 'j';
                case '\u0576': return 'n';
                case '\u057A': return 'p';
                case '\u057C': case '\u0580': return 'r';
                case '\u057E': return 'v';
                case '\u057F': return 't';
                case '\u0585': return 'o';
                case '\u0586': return 'f';
                case '\u053B': return 'I';
                case '\u0540': return 'H';
                case '\u0544': return 'M';
                case '\u054F': return 'T';
                case '\u0555': return 'O';
                case '\u2C80': return 'A';
                case '\u2C81': return 'a';
                case '\u2C82': return 'B';
                case '\u2C83': return 'b';
                case '\u2C88': return 'E';
                case '\u2C89': return 'e';
                case '\u2C8E': return 'H';
                case '\u2C8F': return 'h';
                case '\u2C92': return 'I';
                case '\u2C93': return 'i';
                case '\u2C94': return 'K';
                case '\u2C95': return 'k';
                case '\u2C98': return 'M';
                case '\u2C99': return 'm';
                case '\u2C9A': return 'N';
                case '\u2C9B': return 'n';
                case '\u2C9E': return 'O';
                case '\u2C9F': return 'o';
                case '\u2CA2': return '\u0440';
                case '\u2CA3': return '\u2CA3';
                case '\u2CA4': return 'C';
                case '\u2CA5': return '\u2CA5';
                case '\u2CA6': return 'T';
                case '\u2CA7': return 't';
                case '\u2CA8': return '\u03C5';
                case '\u2CA9': return '\u03C5';
                case '\u2CAC': return 'X';
                case '\u2CAD': return 'x';
                case '\u2CB0': return '\u03C9';
                case '\u2CB1': return '\u2CB1';
                // Lunate invertido/pontuado (Ͻ/ͻ/Ͼ/ͼ/Ͽ/ͽ):
                // sigma de forma C espelhada — placeholder с
                // (c/s) cobre "Ͻrosshair" e "ͻight". Epsilon
                // lunate/invertido (ϵ/϶) idem p/ e/c.
                case '\u037B': case '\u037C': case '\u037D':
                case '\u03FD': case '\u03FE': case '\u03FF':
                    return '\u0441';
                // Lunate maiúsculo (Ϲ/Ϻ/ϻ) e símbolos gregos
                // (ϐ/ϖ/Ϸ/ϸ) que faltavam: "Ϲrosshair"/"Ϻira"
                // escapavam embora o lunate minúsculo já caísse.
                case '\u03F9': return 'C';
                case '\u03FA': return 'M';
                case '\u03FB': return 'm';
                case '\u03FC': return '\u0440';
                case '\u03D0': return 'b';
                case '\u03D6': return 'n';
                case '\u03F7': return 'P';
                case '\u03F8': return 'p';
                case '\u03F5': case '\u03F6': return '\u2CA5';
                case '\u0370': case '\u0371': return '\u0371';
                // Latin Extended-A/B/C sem decomposição (gancho,
                // traço, barra, virada): o FormKD não desfaz
                // nenhum deles, então a família inteira escapava
                // ("Ɯira"/"mɨra"/"Ƨight"/"sighŧ"/"croƨƨhair"/
                // "Ɱira"/"croⱾⱾhair"/"aimpoinⱦ"), embora o
                // Extended-D já estivesse mapeado. Vale a
                // letra-base pela FORMA, maiúscula preservando a
                // fronteira camelCase; ambíguo vira placeholder
                // (Ɔ/ɔ c/o, Ə/ə/ǝ e/a, Ʒ/ʒ/ȝ e/z, Ʌ/ʌ/Ɐ a/v,
                // Ɯ m/w pelo placeholder ⲱ, Ɣ pelo γ, Ʊ pelo υ).
                // Dígrafo (ȸ/ȹ/ƕ/Ƣ) fica fora: um char não vira
                // duas letras aqui e nenhum termo de mira usa
                // essas sequências. Nome legítimo é ASCII, então
                // mapear a mais não alcança controle de verdade
                // ("Ɯiranda" cai na whitelist, "inƨight" segue
                // insight, "CroƨƨhairIcon" segue ícone).
                case '\u00DE': return 'P';
                case '\u00FE': return 'p';
                case '\u0110': return 'D';
                case '\u0111': return 'd';
                case '\u0138': return 'k';
                case '\u014A': return 'N';
                case '\u014B': return 'n';
                case '\u0166': return 'T';
                case '\u0167': return 't';
                case '\u0180': case '\u0183': case '\u0185':
                    return 'b';
                case '\u0181': case '\u0182': case '\u0184':
                case '\u0243': return 'B';
                case '\u0186': case '\u0254': return '\u0186';
                case '\u0187': case '\u023B': return 'C';
                case '\u0188': case '\u023C': return 'c';
                case '\u0189': case '\u018A': case '\u018B':
                    return 'D';
                case '\u018C': case '\u0221': return 'd';
                case '\u018E': case '\u0190': case '\u0246':
                    return 'E';
                case '\u018F': case '\u0259': case '\u01DD':
                case '\u2C7B': return '\u018F';
                case '\u0191': return 'F';
                case '\u0193': case '\u01E4': return 'G';
                case '\u01E5': return 'g';
                case '\u0194': return '\u03B3';
                case '\u0196': case '\u0197': return 'I';
                case '\u0268': return 'i';
                case '\u0198': return 'K';
                case '\u0199': return 'k';
                case '\u019A': case '\u0234': return 'l';
                case '\u019C': return '\u2CB1';
                case '\u019D': case '\u0220': return 'N';
                case '\u019E': case '\u0235': return 'n';
                case '\u019F': case '\u0222': return 'O';
                case '\u0223': case '\u2C77': case '\u2C7A':
                    return 'o';
                case '\u01A4': case '\u01F7': case '\u2C63':
                    return 'P';
                case '\u01A5': case '\u01BF': return 'p';
                case '\u01A6': case '\u024C': case '\u2C64':
                    return 'R';
                case '\u024D': case '\u027E': case '\u2C79':
                    return 'r';
                case '\u01A7': case '\u01A9': case '\u2C7E':
                    return 'S';
                case '\u01A8': case '\u01AA': case '\u023F':
                    return 's';
                case '\u01AB': case '\u01AD': case '\u0236':
                case '\u2C66': return 't';
                case '\u01AC': case '\u01AE': case '\u023E':
                    return 'T';
                case '\u01B1': return '\u03C5';
                case '\u01B2': return 'V';
                case '\u2C71': case '\u2C74': return 'v';
                case '\u01B3': case '\u024E': return 'Y';
                case '\u01B4': case '\u024F': return 'y';
                case '\u01B5': case '\u0224': case '\u2C7F':
                    return 'Z';
                case '\u01B6': case '\u0225': case '\u0240':
                    return 'z';
                case '\u01B7': case '\u01B8': case '\u01B9':
                case '\u01BA': case '\u021C': case '\u021D':
                case '\u0292': return '\u01B7';
                case '\u01BB': return '2';
                case '\u01BC': case '\u01BD': return '5';
                case '\u01C0': case '\u01C1': case '\u01C3':
                    return '1';
                case '\u01F6': return 'H';
                case '\u0237': case '\u0249': return 'j';
                case '\u0248': return 'J';
                case '\u023A': case '\u2C6D': return 'A';
                case '\u2C65': case '\u2C70': return 'a';
                case '\u023D': case '\u2C60': case '\u2C62':
                    return 'L';
                case '\u2C61': return 'l';
                case '\u0244': return 'U';
                case '\u0289': return 'u';
                case '\u0245': case '\u028C': case '\u2C6F':
                    return '\u0245';
                case '\u0247': case '\u2C78': return 'e';
                case '\u024A': return 'Q';
                case '\u024B': return 'q';
                case '\u2C67': case '\u2C75': return 'H';
                case '\u2C68': case '\u2C76': return 'h';
                case '\u2C69': return 'K';
                case '\u2C6A': return 'k';
                case '\u2C6B': return 'Z';
                case '\u2C6C': return 'z';
                case '\u2C6E': return 'M';
                case '\u2C72': return 'W';
                case '\u2C73': return 'w';
                // Latin Extended-D: letra latina com modificador
                // (insular, traço, gancho, invertida) vale pela
                // letra-base — Ꞓ/ꞓ C, Ꞅ/ꞅ S insular, Ꞃ/ꞃ R
                // insular, Ꞇ/ꞇ T insular, Ꝇ/ꝇ L quebrado,
                // Ꝋ/ꝋ O com traço, Ɦ H com gancho, Ɪ I small
                // cap, ꟲ/ꟳ/ꟴ modificadoras. Forma de dígito
                // (ꜣ/Ꜭ/Ꝯ) sai como dígito leet.
                case '\uA722': case '\uA723':
                case '\uA72A': case '\uA72B':
                case '\uA762': case '\uA763':
                case '\uA76A': case '\uA76B': return '3';
                case '\uA724': case '\uA725': return 'c';
                case '\uA726': return 'H';
                case '\uA727': return 'h';
                case '\uA72C': case '\uA72D':
                case '\uA72E': case '\uA72F': return '4';
                case '\uA73E': return 'C';
                case '\uA73F': return 'c';
                case '\uA740': case '\uA742': case '\uA744':
                case '\uA7A2': case '\uA7B0': return 'K';
                case '\uA741': case '\uA743': case '\uA745':
                case '\uA7A3': return 'k';
                case '\uA746': case '\uA748': case '\uA780':
                    return 'L';
                case '\uA747': case '\uA749': case '\uA781':
                case '\uA78E': return 'l';
                case '\uA74A': case '\uA74C': case '\uA74E':
                case '\uA7C0': return 'O';
                case '\uA74B': case '\uA74D': case '\uA74F':
                case '\uA7C1': return 'o';
                case '\uA750': case '\uA752': case '\uA754':
                case '\uA764': case '\uA766': return 'P';
                case '\uA751': case '\uA753': case '\uA755':
                case '\uA765': case '\uA767': return 'p';
                case '\uA756': case '\uA758': case '\uA7F4':
                    return 'Q';
                case '\uA757': case '\uA759': return 'q';
                case '\uA75A': case '\uA75C': case '\uA782':
                case '\uA7A6': return 'R';
                case '\uA75B': case '\uA75D': case '\uA783':
                case '\uA775': case '\uA7A7': return 'r';
                case '\uA75E': case '\uA760': return 'V';
                case '\uA75F': case '\uA761': return 'v';
                case '\uA768': case '\uA769': return '\u03B3';
                case '\uA76C': case '\uA76D': return 'f';
                case '\uA76E': case '\uA76F':
                case '\uA770': return '9';
                case '\uA771': return 'd';
                case '\uA772': return 'l';
                case '\uA773': return 'm';
                case '\uA774': return 'n';
                case '\uA776': return 'R';
                case '\uA777': return 't';
                case '\uA778': return 'u';
                case '\uA779': return 'D';
                case '\uA77A': return 'd';
                case '\uA77B': return 'F';
                case '\uA77C': return 'f';
                case '\uA77D': case '\uA77E':
                case '\uA7D0': return 'G';
                case '\uA77F': case '\uA7D1': return 'g';
                case '\uA784': case '\uA7A8': case '\uA7C5':
                case '\uA7C9': case '\uA7D6': case '\uA7D8':
                    return 'S';
                case '\uA785': case '\uA7A9': case '\uA7CA':
                case '\uA7D7': case '\uA7D9': return 's';
                case '\uA786': case '\uA7B1': return 'T';
                case '\uA787': return 't';
                case '\uA78D': case '\uA7AA': return 'H';
                case '\uA795': return 'h';
                case '\uA790': case '\uA7A4': return 'N';
                case '\uA791': case '\uA7A5': return 'n';
                case '\uA792': case '\uA7C4': case '\uA7F2':
                    return 'C';
                case '\uA793': case '\uA794': return 'c';
                case '\uA796': return 'B';
                case '\uA797': return 'b';
                case '\uA798': case '\uA7F3': return 'F';
                case '\uA799': return 'f';
                case '\uA79A': return 'A';
                case '\uA79B': return 'a';
                case '\uA79C': return 'O';
                case '\uA79D': return 'o';
                case '\uA79E': return 'U';
                case '\uA79F': return 'u';
                case '\uA7A0': case '\uA7AC': return 'G';
                case '\uA7A1': return 'g';
                case '\uA7AB': return 'E';
                case '\uA7AD': return 'L';
                case '\uA7AE': return 'I';
                case '\uA7B2': return 'J';
                case '\uA7B3': return 'X';
                case '\uA7B4': case '\uA7B5': return 'b';
                case '\uA7B6': case '\uA7B7': return '\u03C9';
                case '\uA7B8': case '\uA7BE': return 'U';
                case '\uA7B9': case '\uA7BF': return 'u';
                case '\uA7BA': return 'A';
                case '\uA7BB': return 'a';
                case '\uA7BC': return 'I';
                case '\uA7BD': return 'i';
                case '\uA7C2': return 'W';
                case '\uA7C3': return 'w';
                case '\uA7C6': return 'Z';
                case '\uA7C7': return 'D';
                case '\uA7C8': return 'd';
                case '\uA7F5': case '\uA7F8':
                case '\u0126': return 'H';
                case '\uA7F6': case '\u0127': return 'h';
                case '\uA7F7': return '\u0371';
                case '\uA7FA': case '\uA7FD': return '\u2CB1';
                case '\uA7FB': return 'F';
                case '\uA7FC': return '\u2CA3';
                case '\uA7FE': return '1';
                default: return '\0';
            }
        }

        // internal: o guarda de visibilidade re-garante o driver em
        // runtime se ele for destruído/desligado depois do Build.
        internal static void EnsureSingleTemplateReticleReviver()
        {
            TemplateReticleReviver[] revivers =
                UnityEngine.Object.FindObjectsByType<TemplateReticleReviver>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);

            // Sobrevivente = quem JÁ é o singleton/driver atual, se
            // existir; senão o primeiro ativo+ligado; senão o primeiro.
            // Pegar revivers[0] às cegas podia escolher a instância
            // duplicada que o OnEnable dela já desligou (m_IsDuplicate)
            // e destruir o driver de verdade — e religar a duplicada
            // com o singleton ainda apontando para o destruído fazia o
            // OnEnable dela se desligar de novo: retículo morto em hip
            // e ADS até o próximo Build.
            TemplateReticleReviver singleton = GetReviverSingleton();
            TemplateReticleReviver keeper = null;
            for (int i = 0; i < revivers.Length && keeper == null; i++)
            {
                if (revivers[i] != null
                    && ReferenceEquals(revivers[i], singleton))
                    keeper = revivers[i];
            }
            for (int i = 0; i < revivers.Length && keeper == null; i++)
            {
                if (revivers[i] != null && revivers[i].enabled
                    && revivers[i].gameObject.activeInHierarchy)
                    keeper = revivers[i];
            }
            for (int i = 0; i < revivers.Length && keeper == null; i++)
            {
                if (revivers[i] != null)
                    keeper = revivers[i];
            }

            if (keeper == null)
            {
                // Auto-install (RuntimeInitializeOnLoadMethod) não rodou
                // ou o objeto foi destruído: cria igual ao Install dele.
                // Se um singleton morto ainda estiver registrado, o
                // OnEnable do recém-criado o marca duplicado/desligado;
                // o registro + religar abaixo desfaz isso.
                var go = new GameObject("TemplateReticleReviver");
                UnityEngine.Object.DontDestroyOnLoad(go);
                keeper = go.AddComponent<TemplateReticleReviver>();
            }

            // Registrar o sobrevivente ANTES de destruir extras e de
            // ativar/religar: o OnEnable do reviver só assume se
            // s_Instance for ele mesmo (ou nulo); com o singleton
            // apontando para um extra a caminho da destruição, ele se
            // reconheceria duplicado e se desligaria. Registrar antes
            // também impede o auto-install de criar um segundo driver
            // se este Build rodar antes dele.
            RegisterReviverSingleton(keeper);

            // Dois drivers escreveriam display/imagem/tamanho no mesmo
            // "player-reticle" (mira piscando/duplicada).
            for (int i = 0; i < revivers.Length; i++)
            {
                if (revivers[i] == null
                    || ReferenceEquals(revivers[i], keeper))
                    continue;
                revivers[i].enabled = false;
                UnityEngine.Object.Destroy(revivers[i]);
            }

            // Driver desligado/inativo = retículo invisível em hip e ADS.
            ActivateKeeper(keeper);
        }

        // Religar só o próprio objeto não basta se ele estiver sob um
        // pai inativo (cena/container desligado): enabled=true sem
        // activeInHierarchy nunca roda LateUpdate e os extras já foram
        // destruídos — ninguém dirige/esconde a mira. Singleton de
        // mira mora na raiz DDOL (como o auto-install cria); um keeper
        // aninhado/inativo é promovido para lá antes de religar.
        private static void ActivateKeeper(MonoBehaviour keeper)
        {
            if (!keeper.gameObject.activeInHierarchy
                && keeper.transform.parent != null)
                keeper.transform.SetParent(null, false);
            // DDOL só vale p/ objeto raiz (filho ativo aninhado fica
            // onde está; o Build da próxima cena o re-garante).
            if (keeper.transform.parent == null)
                UnityEngine.Object.DontDestroyOnLoad(keeper.gameObject);
            if (!keeper.gameObject.activeSelf)
                keeper.gameObject.SetActive(true);
            if (!keeper.enabled)
                keeper.enabled = true;
        }

        // Cacheado: o guarda lê o singleton todo frame para detectar
        // driver destruído/desligado/duplicado sem GetField por frame.
        private static readonly FieldInfo ReviverSingletonField =
            typeof(TemplateReticleReviver).GetField(
                "s_Instance",
                BindingFlags.NonPublic | BindingFlags.Static);

        internal static TemplateReticleReviver GetReviverSingleton()
        {
            try
            {
                FieldInfo field = ReviverSingletonField;
                return field?.GetValue(null) as TemplateReticleReviver;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Aponta o singleton privado do TemplateReticleReviver para o
        /// sobrevivente. Falha de reflexão nunca quebra o Build do HUD:
        /// só loga (e o sobrevivente preferido já é o singleton, então
        /// a falha é inofensiva no caso comum).
        /// </summary>
        private static void RegisterReviverSingleton(
            TemplateReticleReviver keeper)
        {
            try
            {
                FieldInfo field = ReviverSingletonField;
                if (field == null)
                {
                    Debug.LogWarning(
                        "[HudMobile][Mira] TemplateReticleReviver.s_Instance " +
                        "não encontrado; singleton não registrado.");
                    return;
                }
                if (!ReferenceEquals(field.GetValue(null), keeper))
                    field.SetValue(null, keeper);
            }
            catch (Exception e)
            {
                Debug.LogWarning(
                    "[HudMobile][Mira] Falha ao registrar o singleton do " +
                    "TemplateReticleReviver: " + e.Message);
            }
        }

        private static void EnsureSingleReticleVisibilityGuard()
        {
            TemplateReticleVisibilityGuard[] guards =
                UnityEngine.Object
                    .FindObjectsByType<TemplateReticleVisibilityGuard>(
                        FindObjectsInactive.Include,
                        FindObjectsSortMode.None);

            TemplateReticleVisibilityGuard keeper = null;
            for (int i = 0; i < guards.Length && keeper == null; i++)
            {
                if (guards[i] != null && guards[i].enabled
                    && guards[i].gameObject.activeInHierarchy)
                    keeper = guards[i];
            }
            for (int i = 0; i < guards.Length && keeper == null; i++)
            {
                if (guards[i] != null)
                    keeper = guards[i];
            }

            if (keeper == null)
            {
                var go = new GameObject("TemplateReticleVisibilityGuard");
                UnityEngine.Object.DontDestroyOnLoad(go);
                keeper = go.AddComponent<TemplateReticleVisibilityGuard>();
            }

            // Mesmo cuidado do reviver: reivindicar o singleton antes
            // de destruir extras/religar, para o OnEnable do
            // sobrevivente não se reconhecer duplicado e se desligar.
            keeper.ClaimSingleton();
            for (int i = 0; i < guards.Length; i++)
            {
                if (guards[i] == null
                    || ReferenceEquals(guards[i], keeper))
                    continue;
                guards[i].enabled = false;
                UnityEngine.Object.Destroy(guards[i]);
            }

            ActivateKeeper(keeper);
        }

        private static void EnsureSingleAimButton(RectTransform root)
        {
            // Inclui inativos e aninhados (ex.: "ActionButtons/AimButton",
            // achado pela reserva de nome da personalização): se já
            // existe um botão válido, ele é O botão — um segundo
            // duplicaria o toque de mirar e confundiria a
            // personalização. Extras são desligados/destruídos.
            // Válido exige nome EXATO do id e nenhum ancestral com esse
            // nome nem contêiner legado: componente em objeto com outro
            // nome ("MirarButton") ou sob placeholder
            // ("AimButton/AimButton") nunca é achado pelo caminho/
            // reserva do catálogo — contá-lo como o botão deixaria a
            // personalização mirando o placeholder e nenhum botão
            // novo seria criado. Botão em contêiner legado
            // ("Crosshair/AimButton") idem: o Destroy do contêiner é
            // adiado e ele ainda aparece nesta busca, mas morre no fim
            // do frame.
            AimButton[] buttons =
                root.GetComponentsInChildren<AimButton>(true);
            // Keeper = primeiro válido ATIVO+LIGADO (mesmo critério
            // do reviver/guarda); senão o primeiro válido. Pegar
            // buttons[0] às cegas podia manter uma duplicata
            // desligada/inativa e destruir o botão de verdade —
            // ADS morto até o próximo Build. O keeper NÃO é
            // religado aqui: enabled=false pode ser gate legítimo
            // (menu/morte) imposto por outro sistema.
            AimButton keeper = null;
            for (int i = 0; i < buttons.Length && keeper == null; i++)
            {
                if (buttons[i] != null && buttons[i].enabled
                    && buttons[i].gameObject.activeInHierarchy
                    && IsValidAimButton(buttons[i], root))
                    keeper = buttons[i];
            }
            for (int i = 0; i < buttons.Length && keeper == null; i++)
            {
                if (buttons[i] != null
                    && IsValidAimButton(buttons[i], root))
                    keeper = buttons[i];
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null
                    || ReferenceEquals(buttons[i], keeper)
                    || HasLegacyCentralReticleAncestor(
                        buttons[i].transform, root))
                    continue;
                // Extra no próprio root ou em ancestral do keeper:
                // destruir o GameObject levaria o HUD inteiro / o
                // botão de verdade junto (e nenhum novo seria
                // criado, pois o keeper "existe"). Só o componente
                // extra sai, desligado já neste frame.
                if (buttons[i].transform == root
                    || (keeper != null
                        && keeper.transform.IsChildOf(
                            buttons[i].transform)))
                {
                    buttons[i].enabled = false;
                    UnityEngine.Object.Destroy(buttons[i]);
                    continue;
                }
                buttons[i].gameObject.SetActive(false);
                UnityEngine.Object.Destroy(buttons[i].gameObject);
            }

            // Placeholder sem componente com o id do botão, em
            // QUALQUER profundidade, bloquearia a localização pela
            // personalização (a reserva de nome varre a árvore inteira
            // e pode achar o placeholder antes do botão de verdade) e
            // desenharia um botão fantasma; sai sempre, exista keeper
            // ou não. Só o mais externo de cada ramo (o Destroy do pai
            // leva os descendentes); ancestral do keeper não existe
            // aqui, pois isso invalidaria o keeper acima.
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform node = all[i];
                if (node == null || node == root
                    || node.name != AimButton.ElementId
                    || (keeper != null && node == keeper.transform)
                    || HasAncestorNamed(node, root, AimButton.ElementId,
                        keeper != null ? keeper.transform : null)
                    || HasLegacyCentralReticleAncestor(node, root))
                    continue;
                node.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(node.gameObject);
            }

            if (keeper == null)
                AimButton.Create(root);
        }

        private static bool IsValidAimButton(
            AimButton button, Transform root)
        {
            return button.transform.name == AimButton.ElementId
                && !HasLegacyCentralReticleAncestor(button.transform, root)
                && !HasAncestorNamed(
                    button.transform, root, AimButton.ElementId);
        }

        private static bool HasAncestorNamed(
            Transform node, Transform root, string name,
            Transform except = null)
        {
            for (Transform parent = node.parent;
                 parent != null && parent != root;
                 parent = parent.parent)
            {
                if (parent.name == name && parent != except)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Última palavra na visibilidade do retículo ÚNICO do template
    /// ("player-reticle"), todo frame, em LateUpdate tardio — depois do
    /// TemplateReticleReviver (ordem padrão) e de qualquer Update do
    /// template, antes do render.
    ///
    /// Por que existe: o reviver já escondia desarmado/punho, slot
    /// != 3, morto/sem jogador local e arma sem reticleImage, e já
    /// mostrava hip e ADS igual; mas NÃO tinha gate de menu — armado,
    /// o retículo continuava desenhado atrás do menu/pause do template
    /// (GameManager.IsGameplayInputAllowed falso), da mochila e da
    /// personalização. Este guarda espelha o predicado inteiro e soma
    /// os três gates de menu, escrevendo só o display do elemento:
    /// imagem/tamanho/dispersão/centramento continuam do reviver, e
    /// nenhum segundo retículo é desenhado aqui.
    ///
    /// Espelhar (em vez de só esconder no menu) é necessário: o reviver
    /// cacheia o último display aplicado, então um display:none
    /// externo no menu não seria desfeito por ele ao fechar — o
    /// retículo sumiria até o próximo cambio de estado. Escrevendo o
    /// display final todo frame (só quando muda), fechar o menu
    /// restaura a mira no mesmo frame, em hip ou ADS (sem gate de
    /// HudAimState.Aiming de propósito).
    ///
    /// Também mantém o isolamento todo frame (última palavra, não
    /// só entre os ticks do reviver): filhos da raiz exceto o
    /// "reticle-container" (segundo contêiner/HUD antigo religado),
    /// irmãos do retículo no contêiner (segundo "player-reticle"/
    /// enfeite) e filhos do próprio retículo ficam ocultos e sem
    /// picking. Documento desligado pelo reviver (fail-closed)
    /// continua desligado — escrever display numa árvore destacada
    /// não renderiza nada.
    ///
    /// Nunca móvel, imposto todo frame (última palavra também na
    /// geometria, não só no display): estrutura fora do exato
    /// raiz&gt;reticle-container&gt;player-reticle é fail-closed
    /// (oculta e não mostra — retículo solto/aninhado não é a mira
    /// centrada do template), e contêiner/retículo têm centramento,
    /// posição, margens/padding, transform (translate/rotate/scale),
    /// opacidade/visibilidade, picking e pintura (fundo da
    /// raiz/contêiner vazio, sem filter/material/overflow que
    /// recorte, sem slice/raio/aspect-ratio no retículo,
    /// imagem = reticleImage da arma equipada, nunca disabled)
    /// reafirmados inline só quando divergem — escrita externa
    /// (personalização, USS, outro sistema) não desloca, gira,
    /// escala, deforma nem apaga a mira além de um frame, em hip
    /// ou ADS, nem pinta uma segunda mira no fundo da árvore. O componente WeaponHUD do template
    /// também é mantido DESLIGADO todo frame: religado, ele viraria
    /// um segundo driver (visibilidade só-ADS, posição Initial)
    /// brigando com reviver/guarda até o poll de 0,25 s do reviver.
    ///
    /// Auto-instalável como o reviver (nenhuma cena/prefab editado) e
    /// singleton auto-defendido; o CrosshairModule.Build também o
    /// garante/deduplica. Em runtime o guarda ainda re-garante o
    /// reviver destruído/desligado/duplicado (throttle), re-oculta o
    /// último retículo todo frame sem jogador no snapshot e mantém o
    /// isolamento mesmo sem retículo válido/estrutura do template
    /// (duplicado nunca desenha sozinho). Custo por frame: gates
    /// estáticos baratos,
    /// referências cacheadas (jogador/documento/controlador/elemento,
    /// revalidadas por identidade/parentesco) e escrita de estilo só
    /// em mudança.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    internal sealed class TemplateReticleVisibilityGuard : MonoBehaviour
    {
        private static TemplateReticleVisibilityGuard s_Instance;

        private bool m_IsDuplicate;

        private GameObject m_PlayerObject;
        // Geração do spawn local: respawn reusando o MESMO GameObject
        // não muda a identidade acima, mas pode trocar documento/
        // controlador — sem isto o guarda seguiria escrevendo no
        // retículo do spawn anterior (menu/desarmado vazando).
        private int m_PlayerGeneration = int.MinValue;
        private UIDocument m_Document;
        // Componente do template: mantido desligado todo frame
        // (segundo driver do retículo se religado por fora).
        private WeaponHUD m_WeaponHud;
        private WeaponController m_Controller;
        private VisualElement m_Root;
        private VisualElement m_Container;
        private VisualElement m_Reticle;
        // Último retículo dirigido, retido mesmo depois de o snapshot
        // perder o jogador (m_Reticle é esquecido na troca): sem
        // jogador, o guarda re-oculta ESTE elemento todo frame —
        // escrita externa/template religado não ressuscita a mira no
        // menu/respawn só porque ninguém mais a dirige.
        private VisualElement m_LastKnownReticle;
        // Imagem que o predicado validou neste frame (reticleImage
        // da arma equipada): o guarda a reafirma como última palavra
        // da pintura, sem depender do reviver estar vivo/ter rodado
        // depois da última escrita externa. Null = não mostrar.
        private Sprite m_ReticleImage;
        // Tamanho que o predicado validou neste frame (fórmula do
        // template × ReticleScale, igual ao reviver): o guarda o
        // reafirma como última palavra também na geometria da
        // caixa — escrita externa entre o reviver e o guarda (ou
        // reviver morto aguardando o heal) redimensionando
        // width/height deixava a mira customizada em tamanho,
        // mesmo com centro/imagem/display certos. 0 = não mostrar.
        private float m_ReticleSize;
        private float m_LastReticleSize;
        // Driver único (imagem/tamanho/dispersão): se for destruído,
        // desligado ou duplicado depois do Build, o guarda o
        // re-garante (throttle) em vez de seguir só com o display.
        private TemplateReticleReviver m_Reviver;
        private float m_NextReviverHealAt;
        // Revalidação com throttle de documento/controlador (troca de
        // componente no mesmo jogador sem fake-null), da varredura de
        // "player-reticle" duplicado fora do contêiner e da
        // re-consulta de árvore inválida (estrutura fora do template:
        // sem throttle, Q na árvore inteira todo frame para sempre).
        // Centro fixo ja gravado inline nesta arvore: sem inline,
        // keyword e Null com valor default igual ao desejado, e um
        // USS deslocando/apagando passaria despercebido — a 1a
        // imposicao por arvore escreve tudo sem conferir.
        private bool m_FixedCenterApplied;
        private float m_NextRevalidateAt;
        private float m_NextDuplicateScanAt;
        private float m_NextTreeQueryAt;
        // Re-varredura do legado UGUI sob o root do HUD (1 s):
        // segunda mira instanciada depois do Build não espera o
        // próximo rebuild para sair.
        private float m_NextLegacyScanAt;
        // Varredura de documento estrangeiro (0,5 s): segundo
        // UIDocument/WeaponHUD fora da árvore conhecida desenhava
        // a segunda mira sem o isolamento daqui alcançar.
        private float m_NextForeignScanAt;

        // Mochila sem fachada estática: cache + busca com throttle.
        // TODOS os controladores, não o primeiro: duplicado inativo/
        // antigo fechado achado antes do ativo aberto deixaria a mira
        // desenhada atrás da mochila (e o inverso a esconderia em
        // hip/ADS). Vale qualquer um aberto E ativo/ligado.
        private BackpackController[] m_Backpacks;
        private float m_NextBackpackSearchAt;
        // Log do fail-closed por exceção: 1 por episódio.
        private bool m_LateUpdateErrorLogged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject("TemplateReticleVisibilityGuard");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<TemplateReticleVisibilityGuard>();
        }

        /// <summary>
        /// Promove esta instância a singleton (CrosshairModule.Build).
        /// Chamar ANTES de religar: o OnEnable só assume se o
        /// singleton for esta instância.
        /// </summary>
        internal void ClaimSingleton()
        {
            s_Instance = this;
            m_IsDuplicate = false;
        }

        private void OnEnable()
        {
            if (s_Instance == null || s_Instance == this)
            {
                s_Instance = this;
                m_IsDuplicate = false;
            }
            else
            {
                m_IsDuplicate = true;
                enabled = false;
            }
        }

        private void OnDisable()
        {
            // Guarda desligado não deixa mira congelada: oculta já.
            // Se o estado for válido, o reviver (driver anterior no
            // frame) volta a mostrar no próximo LateUpdate; se for
            // menu/morte/mochila, ninguém ressuscita. Duplicado nunca
            // dirigiu o retículo e não pode apagar o do keeper.
            if (m_IsDuplicate || s_Instance != this) return;
            HideCachedReticle();
        }

        private void OnDestroy()
        {
            if (s_Instance != this) return;
            s_Instance = null;
            HideCachedReticle();
        }

        // Display imposto com keyword conferido, não só valor:
        // escrita externa com keyword Initial/None/Auto deixa
        // style.display.value no default (Flex) e devolve a palavra
        // ao USS — conferir só o valor nunca reescrevia, e um USS/
        // classe com display:none apagava a mira em hip e ADS (o
        // reviver confere só o valor também; o guarda é a última
        // palavra). Inline concreto é keyword Undefined.
        private static void HideElement(VisualElement element)
        {
            if (element.style.display.keyword != StyleKeyword.Undefined
                || element.style.display.value != DisplayStyle.None)
                element.style.display = DisplayStyle.None;
        }

        private void HideCachedReticle()
        {
            try
            {
                if (m_Reticle != null)
                    HideElement(m_Reticle);
                if (m_LastKnownReticle != null
                    && m_LastKnownReticle != m_Reticle)
                    HideElement(m_LastKnownReticle);
            }
            catch (Exception)
            {
                // Árvore já destruída/destacada não renderiza nada;
                // esconder é best-effort e nunca pode lançar daqui
                // (OnDisable/OnDestroy/catch do LateUpdate).
            }
        }

        private void LateUpdate()
        {
            if (m_IsDuplicate) return;
            // FAIL-CLOSED por exceção: gate que lança (reparo do card
            // com handler que quebra, GetWeaponData, snapshot) não
            // pode deixar o display anterior (Flex) vivo em menu/
            // mochila/personalização/morte/punho — oculta neste frame
            // e tenta de novo no próximo, logando 1x por episódio.
            try
            {
                LateUpdateCore();
                m_LateUpdateErrorLogged = false;
            }
            catch (Exception e)
            {
                HideCachedReticle();
                if (!m_LateUpdateErrorLogged)
                {
                    m_LateUpdateErrorLogged = true;
                    Debug.LogError(
                        "[HudMobile][Mira] Guarda de visibilidade lançou; " +
                        "retículo ocultado (fail-closed): " + e);
                }
            }
        }

        private void LateUpdateCore()
        {
            EnsureReviverAlive();

            // Legado UGUI criado depois do Build (prefab/clone de
            // outro sistema sob o root do HUD) desenharia a segunda
            // mira para sempre: a remoção do Build só via a árvore
            // daquele instante. Re-varredura com throttle, mesmo
            // critério de nome; SetActive(false) tira da tela já
            // neste frame. Exceção cai no fail-closed do LateUpdate.
            if (Time.unscaledTime >= m_NextLegacyScanAt)
            {
                m_NextLegacyScanAt = Time.unscaledTime + 1f;
                CrosshairModule.RemoveLegacyCentralReticlesFromKnownRoot();
            }

            VisualElement reticle = ResolveReticle();

            // Mira única também fora da árvore conhecida: outro
            // UIDocument com "player-reticle" (ou disfarce dele)
            // ou um segundo WeaponHUD dirigindo documento próprio
            // desenharia a segunda mira sem o isolamento abaixo
            // alcançar — ele só varre m_Root. Throttle como a
            // varredura de duplicado; exceção cai no fail-closed.
            if (Time.unscaledTime >= m_NextForeignScanAt)
            {
                m_NextForeignScanAt = Time.unscaledTime + 0.5f;
                HideForeignReticles();
            }

            // Um único driver: o componente WeaponHUD do template
            // fica desligado (quem dirige é reviver+guarda). Religado
            // por fora, ele esconderia a mira em hip (visibilidade
            // só-ADS dele) e brigaria na posição; desligar aqui, todo
            // frame, fecha a janela até o poll do reviver para 1
            // frame — e o display abaixo já corrige esse frame.
            if (m_WeaponHud != null && m_WeaponHud.enabled)
                m_WeaponHud.enabled = false;

            if (reticle == null)
            {
                // Sem retículo dirigido (sem jogador, documento/raiz
                // ausentes ou UXML sem o elemento no contêiner): nada
                // pode desenhar no lugar dele. Re-oculta o último
                // conhecido e qualquer "player-reticle" duplicado na
                // árvore conhecida, com o mesmo isolamento do caminho
                // válido — antes, este retorno cedo deixava duplicado
                // visível se o reviver estivesse morto/desligado.
                HideCachedReticle();
                HideIsolationFailClosed();
                return;
            }
            m_LastKnownReticle = reticle;

            // FAIL-CLOSED de estrutura: só é a mira do template se
            // for exatamente raiz>reticle-container>player-reticle.
            // Solto na raiz/aninhado em wrapper, o centramento não é
            // garantido (pode estar deslocado/móvel) e o reviver já
            // desliga o documento nesse caso — mostrar aqui seria
            // ressuscitar uma mira fora do centro. Oculta e sai; a
            // re-consulta com throttle tenta de novo se o UXML
            // voltar à estrutura do template.
            if (m_Root == null || m_Container == null
                || m_Container.parent != m_Root
                || reticle.parent != m_Container)
            {
                HideElement(reticle);
                // Idem ao retículo ausente: estrutura inválida não
                // deixa duplicado/HUD antigo desenhando sozinho.
                HideIsolationFailClosed();
                return;
            }

            // Nunca móvel: centramento/transform/picking impostos
            // antes do display, no mesmo frame, hip e ADS igual.
            EnforceFixedCenter();

            // Mira única, última palavra também no isolamento (não
            // só entre os ticks do reviver): filho da raiz que não
            // é o contêiner (segundo "reticle-container" ou HUD
            // antigo do template religado por fora), irmão do
            // retículo no contêiner (segundo "player-reticle"/
            // enfeite) e filho do próprio retículo ficam ocultos
            // todo frame, com picking ignorado — mesmo com o
            // retículo dirigido oculto (menu/desarmado/morto), para
            // nenhum duplicado aparecer sozinho. É o mesmo
            // isolamento que o reviver já impõe; repeti-lo aqui
            // fecha a janela se ele estiver desligado/morto.
            HideChildrenExcept(m_Root, m_Container);
            HideChildrenExcept(m_Container, reticle);
            HideChildrenExcept(reticle, null);

            // Duplicado fora do contêiner (segundo "player-reticle" em
            // outro ramo do documento) também é segunda mira; o
            // isolamento do reviver é periódico, esta varredura com
            // throttle fecha a janela sem custo por frame.
            if (m_Root != null
                && Time.unscaledTime >= m_NextDuplicateScanAt)
            {
                m_NextDuplicateScanAt = Time.unscaledTime + 0.5f;
                HideDuplicateReticles(m_Root, reticle);
            }

            bool show = ShouldShowReticle();
            if (show)
            {
                // Snapshot revalidado DEPOIS do predicado: morte/
                // respawn/despawn observado durante as leituras (ex.:
                // handler síncrono do reparo do card, transição de
                // LifeState no Resolve do gate de morte) invalida o
                // retículo resolvido no início do frame — mostrar
                // seria mira do spawn anterior em menu/morte. Oculta
                // já; o próximo frame resolve o spawn novo.
                bool hasPlayer = HudLocalPlayer.TryGetSnapshot(
                    out GameObject player, out int generation);
                if (!hasPlayer || player != m_PlayerObject
                    || generation != m_PlayerGeneration)
                    show = false;
            }
            // Pintura, última palavra também na imagem: escrita
            // externa depois do reviver (ou reviver morto aguardando
            // o heal) limpando/trocando o background-image deixava
            // display Flex com mira vazia ou de outra arma em hip e
            // ADS. Keyword junto do sprite, como no display: keyword
            // Initial/None devolve a imagem ao USS.
            if (show && m_ReticleImage != null
                && (reticle.style.backgroundImage.keyword
                        != StyleKeyword.Undefined
                    || reticle.style.backgroundImage.value.sprite
                        != m_ReticleImage))
                reticle.style.backgroundImage =
                    new StyleBackground(m_ReticleImage);
            // Tamanho, última palavra também na caixa: keyword
            // junto do valor/unidade, como na imagem — keyword
            // Initial/None/Auto devolve width/height ao USS e
            // redimensionamento externo entre o reviver e o guarda
            // (ou com o reviver morto aguardando o heal) deixava a
            // mira maior/menor que a fórmula do template em hip e
            // ADS, ou seja, customizável em tamanho.
            if (show && m_ReticleSize > 0f
                && (reticle.style.width.keyword
                        != StyleKeyword.Undefined
                    || reticle.style.width.value.unit
                        != LengthUnit.Pixel
                    || reticle.style.width.value.value != m_ReticleSize
                    || reticle.style.height.keyword
                        != StyleKeyword.Undefined
                    || reticle.style.height.value.unit
                        != LengthUnit.Pixel
                    || reticle.style.height.value.value
                        != m_ReticleSize))
            {
                reticle.style.width = m_ReticleSize;
                reticle.style.height = m_ReticleSize;
            }
            DisplayStyle display = show
                ? DisplayStyle.Flex
                : DisplayStyle.None;
            // Keyword junto do valor (ver HideElement): keyword
            // Initial/None com value Flex passava e o USS decidia.
            if (reticle.style.display.keyword != StyleKeyword.Undefined
                || reticle.style.display.value != display)
                reticle.style.display = display;
        }

        /// <summary>
        /// Driver único vivo em runtime, não só no Build: reviver
        /// destruído/desligado/inativo depois do Build deixava imagem/
        /// tamanho/dispersão congelados (troca de arma sem refletir,
        /// redimensionamento externo sem correção) e um segundo driver
        /// religado brigaria no mesmo elemento. Saudável é só leitura
        /// de campo/singleton cacheado; o reparo (FindObjects +
        /// dedupe do CrosshairModule) tem throttle. Exceção aqui cai
        /// no fail-closed do LateUpdate (oculta neste frame).
        /// </summary>
        private void EnsureReviverAlive()
        {
            TemplateReticleReviver singleton =
                CrosshairModule.GetReviverSingleton();
            bool healthy = singleton != null && singleton.enabled
                && singleton.gameObject.activeInHierarchy;
            bool secondDriver = healthy && m_Reviver != null
                && m_Reviver != singleton && m_Reviver.enabled
                && m_Reviver.gameObject.activeInHierarchy;
            if (healthy && !secondDriver)
            {
                m_Reviver = singleton;
                return;
            }
            if (Time.unscaledTime < m_NextReviverHealAt) return;
            m_NextReviverHealAt = Time.unscaledTime + 0.5f;
            CrosshairModule.EnsureSingleTemplateReticleReviver();
            m_Reviver = CrosshairModule.GetReviverSingleton();
        }

        // Isolamento quando não há mira válida para mostrar: nenhum
        // "player-reticle" da árvore conhecida fica visível e, com
        // contêiner filho da raiz, o resto da raiz/contêiner também
        // some (mesmo isolamento do caminho válido). Contêiner fora
        // da raiz: ocultar os filhos da raiz exceto ele esconde o
        // ancestral que o contém — fail-closed igual.
        private void HideIsolationFailClosed()
        {
            if (m_Root == null) return;
            // Sem mira válida o fundo da raiz/contêiner também não
            // pinta (segunda mira/escurecimento sozinho enquanto o
            // documento estiver ligado e o reviver não desligá-lo).
            EnforceNoBackground(m_Root);
            if (m_Container != null)
                EnforceNoBackground(m_Container);
            HideDuplicateReticles(m_Root, null);
            if (m_Container != null && m_Container.parent == m_Root)
            {
                HideChildrenExcept(m_Root, m_Container);
                HideChildrenExcept(m_Container, null);
            }
            else
            {
                HideChildrenExcept(m_Root, m_Container);
            }
        }

        /// <summary>
        /// Centro fixo imposto todo frame, escrita de estilo só em
        /// divergência (caminho estável não suja layout/repaint):
        /// contêiner absoluto tela-inteira centrando nos dois eixos,
        /// retículo relativo sem offsets/margens e sem crescer/
        /// encolher no flex, nenhum dos dois com transform,
        /// opacidade/visibilidade apagadas ou picking ligado. É a
        /// rede contra escrita externa entre os isolamentos do
        /// reviver (1 s): arrastar/redimensionar/girar a mira —
        /// personalização ou qualquer outro sistema — dura no
        /// máximo um frame e nunca entra em layout salvo, porque o
        /// elemento nem está no catálogo. Tamanho/imagem NÃO são
        /// tocados aqui: são reafirmados no LateUpdateCore com a
        /// mesma fórmula/imagem do reviver (última palavra também
        /// na caixa, sem brigar com o driver); display do retículo
        /// é do predicado abaixo.
        /// </summary>
        private void EnforceFixedCenter()
        {
            // Inline concreto tem keyword Undefined; SEM inline o
            // keyword é Null, com style.X.value no default do tipo
            // (0/Flex/Relative), não no que o USS resolveu. Exigir
            // Undefined + valor certo grava o inline por cima do USS
            // (left/margem/display:none do USS não deslocam nem
            // apagam a mira) e detecta escrita externa posterior
            // (valor trocado ou keyword Auto/None/Initial/Null).
            // Conferir "!= Null" como antes reescrevia ~30 estilos
            // TODO frame (inline válido já é Undefined), sujando
            // layout/repaint sem necessidade. A 1ª imposição em
            // cada árvore (force) escreve tudo sem conferir; o
            // caminho estável não escreve nada.
            bool force = !m_FixedCenterApplied;
            IStyle rootStyle = m_Root.style;
            if (force || rootStyle.display.keyword != StyleKeyword.Undefined
                || rootStyle.display.value != DisplayStyle.Flex)
                rootStyle.display = DisplayStyle.Flex;
            // Geometria da raiz: contêiner absoluto de 100% centra na
            // caixa da RAIZ, não na tela — raiz encolhida/deslocada
            // por USS/escrita externa (width/left) tirava o centro do
            // conteúdo do centro da tela mesmo com contêiner e
            // retículo perfeitos. Raiz é tela-inteira em (0,0), como o
            // #hud-root do WeaponHUD.uss.
            if (force || rootStyle.position.keyword != StyleKeyword.Undefined
                || rootStyle.position.value != Position.Absolute)
                rootStyle.position = Position.Absolute;
            if (force || rootStyle.left.keyword != StyleKeyword.Undefined
                || rootStyle.left.value.value != 0f)
                rootStyle.left = 0f;
            if (force || rootStyle.top.keyword != StyleKeyword.Undefined
                || rootStyle.top.value.value != 0f)
                rootStyle.top = 0f;
            if (force || rootStyle.right.keyword != StyleKeyword.Auto)
                rootStyle.right = StyleKeyword.Auto;
            if (force || rootStyle.bottom.keyword != StyleKeyword.Auto)
                rootStyle.bottom = StyleKeyword.Auto;
            if (force || rootStyle.width.keyword != StyleKeyword.Undefined
                || rootStyle.width.value.unit != LengthUnit.Percent
                || rootStyle.width.value.value != 100f)
                rootStyle.width = Length.Percent(100f);
            if (force || rootStyle.height.keyword != StyleKeyword.Undefined
                || rootStyle.height.value.unit != LengthUnit.Percent
                || rootStyle.height.value.value != 100f)
                rootStyle.height = Length.Percent(100f);
            if (force || rootStyle.minWidth.keyword != StyleKeyword.Undefined
                || rootStyle.minWidth.value.value != 0f)
                rootStyle.minWidth = 0f;
            if (force || rootStyle.maxWidth.keyword != StyleKeyword.Auto)
                rootStyle.maxWidth = StyleKeyword.Auto;
            if (force || rootStyle.minHeight.keyword != StyleKeyword.Undefined
                || rootStyle.minHeight.value.value != 0f)
                rootStyle.minHeight = 0f;
            if (force || rootStyle.maxHeight.keyword != StyleKeyword.Auto)
                rootStyle.maxHeight = StyleKeyword.Auto;
            // Margem/borda assimétricas na raiz encolhem/deslocam a
            // caixa onde o contêiner absoluto de 100% centra: o
            // centro do conteúdo sairia do centro da tela mesmo com
            // contêiner e retículo perfeitos.
            if (force || rootStyle.marginLeft.keyword != StyleKeyword.Undefined
                || rootStyle.marginLeft.value.value != 0f)
                rootStyle.marginLeft = 0f;
            if (force || rootStyle.marginRight.keyword != StyleKeyword.Undefined
                || rootStyle.marginRight.value.value != 0f)
                rootStyle.marginRight = 0f;
            if (force || rootStyle.marginTop.keyword != StyleKeyword.Undefined
                || rootStyle.marginTop.value.value != 0f)
                rootStyle.marginTop = 0f;
            if (force || rootStyle.marginBottom.keyword != StyleKeyword.Undefined
                || rootStyle.marginBottom.value.value != 0f)
                rootStyle.marginBottom = 0f;
            if (force || rootStyle.borderLeftWidth.keyword != StyleKeyword.Undefined
                || rootStyle.borderLeftWidth.value != 0f)
                rootStyle.borderLeftWidth = 0f;
            if (force || rootStyle.borderRightWidth.keyword != StyleKeyword.Undefined
                || rootStyle.borderRightWidth.value != 0f)
                rootStyle.borderRightWidth = 0f;
            if (force || rootStyle.borderTopWidth.keyword != StyleKeyword.Undefined
                || rootStyle.borderTopWidth.value != 0f)
                rootStyle.borderTopWidth = 0f;
            if (force || rootStyle.borderBottomWidth.keyword != StyleKeyword.Undefined
                || rootStyle.borderBottomWidth.value != 0f)
                rootStyle.borderBottomWidth = 0f;
            // Padding assimétrico na raiz desloca a caixa de
            // contenção do contêiner absoluto (left/width % são da
            // padding-box): centro do conteúdo fora do centro da
            // tela mesmo com margem/borda zeradas.
            if (force || rootStyle.paddingLeft.keyword != StyleKeyword.Undefined
                || rootStyle.paddingLeft.value.value != 0f)
                rootStyle.paddingLeft = 0f;
            if (force || rootStyle.paddingRight.keyword != StyleKeyword.Undefined
                || rootStyle.paddingRight.value.value != 0f)
                rootStyle.paddingRight = 0f;
            if (force || rootStyle.paddingTop.keyword != StyleKeyword.Undefined
                || rootStyle.paddingTop.value.value != 0f)
                rootStyle.paddingTop = 0f;
            if (force || rootStyle.paddingBottom.keyword != StyleKeyword.Undefined
                || rootStyle.paddingBottom.value.value != 0f)
                rootStyle.paddingBottom = 0f;
            // Raiz com opacity/visibility/transform externos apaga
            // ou desloca a mira inteira mesmo com contêiner e
            // retículo perfeitos. Não ressuscita o fail-closed do
            // reviver: lá quem desliga é o UIDocument (não
            // renderiza árvore nenhuma), não o display da raiz.
            EnforceVisibleOpaqueUntransformed(m_Root);
            EnforceNoBackground(m_Root);

            IStyle c = m_Container.style;
            if (force || c.display.keyword != StyleKeyword.Undefined
                || c.display.value != DisplayStyle.Flex)
                c.display = DisplayStyle.Flex;
            if (force || c.position.keyword != StyleKeyword.Undefined
                || c.position.value != Position.Absolute)
                c.position = Position.Absolute;
            if (force || c.left.keyword != StyleKeyword.Undefined
                || c.left.value.value != 0f)
                c.left = 0f;
            if (force || c.top.keyword != StyleKeyword.Undefined
                || c.top.value.value != 0f)
                c.top = 0f;
            if (force || c.right.keyword != StyleKeyword.Auto)
                c.right = StyleKeyword.Auto;
            if (force || c.bottom.keyword != StyleKeyword.Auto)
                c.bottom = StyleKeyword.Auto;
            if (force || c.width.keyword != StyleKeyword.Undefined
                || c.width.value.unit != LengthUnit.Percent
                || c.width.value.value != 100f)
                c.width = Length.Percent(100f);
            if (force || c.height.keyword != StyleKeyword.Undefined
                || c.height.value.unit != LengthUnit.Percent
                || c.height.value.value != 100f)
                c.height = Length.Percent(100f);
            // min/max do USS encolheriam a caixa de 100% e o centro
            // do conteúdo sairia do centro da tela.
            if (force || c.minWidth.keyword != StyleKeyword.Undefined
                || c.minWidth.value.value != 0f)
                c.minWidth = 0f;
            if (force || c.maxWidth.keyword != StyleKeyword.Auto)
                c.maxWidth = StyleKeyword.Auto;
            if (force || c.minHeight.keyword != StyleKeyword.Undefined
                || c.minHeight.value.value != 0f)
                c.minHeight = 0f;
            if (force || c.maxHeight.keyword != StyleKeyword.Auto)
                c.maxHeight = StyleKeyword.Auto;
            if (force || c.justifyContent.keyword != StyleKeyword.Undefined
                || c.justifyContent.value != Justify.Center)
                c.justifyContent = Justify.Center;
            if (force || c.alignItems.keyword != StyleKeyword.Undefined
                || c.alignItems.value != Align.Center)
                c.alignItems = Align.Center;
            // Direção/wrap/align-content do USS: com wrap e
            // align-content fora do centro, a linha do retículo
            // encosta numa borda mesmo com justify/align center;
            // direção reversa idem com qualquer resíduo de margem.
            // Coluna sem wrap é o padrão do template, imposto aqui.
            if (force || c.flexDirection.keyword != StyleKeyword.Undefined
                || c.flexDirection.value != FlexDirection.Column)
                c.flexDirection = FlexDirection.Column;
            if (force || c.flexWrap.keyword != StyleKeyword.Undefined
                || c.flexWrap.value != Wrap.NoWrap)
                c.flexWrap = Wrap.NoWrap;
            if (force || c.alignContent.keyword != StyleKeyword.Undefined
                || c.alignContent.value != Align.Center)
                c.alignContent = Align.Center;
            // Margem/padding/borda assimétricos deslocariam o
            // centro do conteúdo mesmo com justify/align center.
            if (force || c.marginLeft.keyword != StyleKeyword.Undefined
                || c.marginLeft.value.value != 0f)
                c.marginLeft = 0f;
            if (force || c.marginRight.keyword != StyleKeyword.Undefined
                || c.marginRight.value.value != 0f)
                c.marginRight = 0f;
            if (force || c.marginTop.keyword != StyleKeyword.Undefined
                || c.marginTop.value.value != 0f)
                c.marginTop = 0f;
            if (force || c.marginBottom.keyword != StyleKeyword.Undefined
                || c.marginBottom.value.value != 0f)
                c.marginBottom = 0f;
            if (force || c.paddingLeft.keyword != StyleKeyword.Undefined
                || c.paddingLeft.value.value != 0f)
                c.paddingLeft = 0f;
            if (force || c.paddingRight.keyword != StyleKeyword.Undefined
                || c.paddingRight.value.value != 0f)
                c.paddingRight = 0f;
            if (force || c.paddingTop.keyword != StyleKeyword.Undefined
                || c.paddingTop.value.value != 0f)
                c.paddingTop = 0f;
            if (force || c.paddingBottom.keyword != StyleKeyword.Undefined
                || c.paddingBottom.value.value != 0f)
                c.paddingBottom = 0f;
            if (force || c.borderLeftWidth.keyword != StyleKeyword.Undefined
                || c.borderLeftWidth.value != 0f)
                c.borderLeftWidth = 0f;
            if (force || c.borderRightWidth.keyword != StyleKeyword.Undefined
                || c.borderRightWidth.value != 0f)
                c.borderRightWidth = 0f;
            if (force || c.borderTopWidth.keyword != StyleKeyword.Undefined
                || c.borderTopWidth.value != 0f)
                c.borderTopWidth = 0f;
            if (force || c.borderBottomWidth.keyword != StyleKeyword.Undefined
                || c.borderBottomWidth.value != 0f)
                c.borderBottomWidth = 0f;
            EnforceVisibleOpaqueUntransformed(m_Container);
            EnforceNoBackground(m_Container);

            IStyle r = m_Reticle.style;
            if (force || r.position.keyword != StyleKeyword.Undefined
                || r.position.value != Position.Relative)
                r.position = Position.Relative;
            if (force || r.left.keyword != StyleKeyword.Auto)
                r.left = StyleKeyword.Auto;
            if (force || r.top.keyword != StyleKeyword.Auto)
                r.top = StyleKeyword.Auto;
            if (force || r.right.keyword != StyleKeyword.Auto)
                r.right = StyleKeyword.Auto;
            if (force || r.bottom.keyword != StyleKeyword.Auto)
                r.bottom = StyleKeyword.Auto;
            if (force || r.marginLeft.keyword != StyleKeyword.Undefined
                || r.marginLeft.value.value != 0f)
                r.marginLeft = 0f;
            if (force || r.marginRight.keyword != StyleKeyword.Undefined
                || r.marginRight.value.value != 0f)
                r.marginRight = 0f;
            if (force || r.marginTop.keyword != StyleKeyword.Undefined
                || r.marginTop.value.value != 0f)
                r.marginTop = 0f;
            if (force || r.marginBottom.keyword != StyleKeyword.Undefined
                || r.marginBottom.value.value != 0f)
                r.marginBottom = 0f;
            if (force || r.borderLeftWidth.keyword != StyleKeyword.Undefined
                || r.borderLeftWidth.value != 0f)
                r.borderLeftWidth = 0f;
            if (force || r.borderRightWidth.keyword != StyleKeyword.Undefined
                || r.borderRightWidth.value != 0f)
                r.borderRightWidth = 0f;
            if (force || r.borderTopWidth.keyword != StyleKeyword.Undefined
                || r.borderTopWidth.value != 0f)
                r.borderTopWidth = 0f;
            if (force || r.borderBottomWidth.keyword != StyleKeyword.Undefined
                || r.borderBottomWidth.value != 0f)
                r.borderBottomWidth = 0f;
            // min/max do USS deformariam a caixa quadrada que o
            // reviver dimensiona pela fórmula do template.
            if (force || r.minWidth.keyword != StyleKeyword.Undefined
                || r.minWidth.value.value != 0f)
                r.minWidth = 0f;
            if (force || r.maxWidth.keyword != StyleKeyword.Auto)
                r.maxWidth = StyleKeyword.Auto;
            if (force || r.minHeight.keyword != StyleKeyword.Undefined
                || r.minHeight.value.value != 0f)
                r.minHeight = 0f;
            if (force || r.maxHeight.keyword != StyleKeyword.Auto)
                r.maxHeight = StyleKeyword.Auto;
            // Padding assimétrico desloca a área da imagem dentro
            // da caixa quadrada (o centro desenhado sai do centro
            // da tela com a caixa perfeitamente centrada).
            if (force || r.paddingLeft.keyword != StyleKeyword.Undefined
                || r.paddingLeft.value.value != 0f)
                r.paddingLeft = 0f;
            if (force || r.paddingRight.keyword != StyleKeyword.Undefined
                || r.paddingRight.value.value != 0f)
                r.paddingRight = 0f;
            if (force || r.paddingTop.keyword != StyleKeyword.Undefined
                || r.paddingTop.value.value != 0f)
                r.paddingTop = 0f;
            if (force || r.paddingBottom.keyword != StyleKeyword.Undefined
                || r.paddingBottom.value.value != 0f)
                r.paddingBottom = 0f;
            // align-self/flex fora do padrão tiram o retículo do
            // centro ou deformam a caixa quadrada do reviver;
            // flex-basis concreto sobrescreve a altura que o
            // reviver escreve. Exigir inline Undefined (não só
            // conferir valor/resolvido): keyword Initial/None/Auto
            // escrito por fora devolve a palavra ao USS e passava
            // despercebido na conferência antiga.
            if (force || r.alignSelf.keyword != StyleKeyword.Undefined
                || r.alignSelf.value != Align.Auto)
                r.alignSelf = Align.Auto;
            if (force || r.flexGrow.keyword != StyleKeyword.Undefined
                || r.flexGrow.value != 0f)
                r.flexGrow = 0f;
            if (force || r.flexShrink.keyword != StyleKeyword.Undefined
                || r.flexShrink.value != 0f)
                r.flexShrink = 0f;
            if (force || r.flexBasis.keyword != StyleKeyword.Auto)
                r.flexBasis = StyleKeyword.Auto;
            // Fundo da mira: imagem preenchendo a caixa quadrada
            // (100%×100%), centrada, sem repetir e com tint branco
            // (repouso do template). Sem isto, USS/escrita externa
            // com tint alpha 0, posição deslocada ou tamanho
            // parcial apaga/descentra o desenho mesmo com display
            // Flex, caixa centrada e imagem certa do reviver — o
            // reviver também impõe tamanho/tint, mas o guarda é a
            // última palavra e não depende dele estar vivo.
            if (force || r.backgroundSize.keyword != StyleKeyword.Undefined
                || r.backgroundSize.value.x.unit != LengthUnit.Percent
                || r.backgroundSize.value.x.value != 100f
                || r.backgroundSize.value.y.unit != LengthUnit.Percent
                || r.backgroundSize.value.y.value != 100f)
                r.backgroundSize = new BackgroundSize(
                    Length.Percent(100f), Length.Percent(100f));
            if (force
                || r.backgroundPositionX.keyword != StyleKeyword.Undefined
                || r.backgroundPositionX.value.keyword
                    != BackgroundPositionKeyword.Center
                || r.backgroundPositionX.value.offset.value != 0f)
                r.backgroundPositionX = new StyleBackgroundPosition(
                    new BackgroundPosition(
                        BackgroundPositionKeyword.Center));
            if (force
                || r.backgroundPositionY.keyword != StyleKeyword.Undefined
                || r.backgroundPositionY.value.keyword
                    != BackgroundPositionKeyword.Center
                || r.backgroundPositionY.value.offset.value != 0f)
                r.backgroundPositionY = new StyleBackgroundPosition(
                    new BackgroundPosition(
                        BackgroundPositionKeyword.Center));
            if (force || r.backgroundRepeat.keyword != StyleKeyword.Undefined
                || r.backgroundRepeat.value.x != Repeat.NoRepeat
                || r.backgroundRepeat.value.y != Repeat.NoRepeat)
                r.backgroundRepeat = new StyleBackgroundRepeat(
                    new BackgroundRepeat(
                        Repeat.NoRepeat, Repeat.NoRepeat));
            if (force
                || r.unityBackgroundImageTintColor.keyword
                    != StyleKeyword.Undefined
                || r.unityBackgroundImageTintColor.value != Color.white)
                r.unityBackgroundImageTintColor =
                    new StyleColor(Color.white);
            // Fundo transparente: background-color externo pintaria
            // um quadrado atrás das partes transparentes do sprite
            // (segundo elemento no centro, mesmo com a mira certa).
            if (force || r.backgroundColor.keyword
                    != StyleKeyword.Undefined
                || r.backgroundColor.value != Color.clear)
                r.backgroundColor = new StyleColor(Color.clear);
            // Slice (9-slice) externo deforma o sprite dentro da
            // caixa quadrada centrada — centro desenhado fora do
            // centro da tela com geometria perfeita. Template não
            // usa slice (WeaponHUD.uss sem -unity-slice-*): bordas
            // 0 e escala 1, inline concreto como o resto.
            if (force || r.unitySliceLeft.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceLeft.value != 0)
                r.unitySliceLeft = 0;
            if (force || r.unitySliceRight.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceRight.value != 0)
                r.unitySliceRight = 0;
            if (force || r.unitySliceTop.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceTop.value != 0)
                r.unitySliceTop = 0;
            if (force || r.unitySliceBottom.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceBottom.value != 0)
                r.unitySliceBottom = 0;
            if (force || r.unitySliceScale.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceScale.value != 1f)
                r.unitySliceScale = 1f;
            if (force || r.unitySliceType.keyword
                    != StyleKeyword.Undefined
                || r.unitySliceType.value != SliceType.Sliced)
                r.unitySliceType = SliceType.Sliced;
            // (Scale-mode legado não entra: obsoleto, quem manda é
            // o background-size/position/repeat impostos acima.)
            // Aspect-ratio externo deforma a caixa quadrada que o
            // reviver dimensiona (personalização não redimensiona
            // a mira nem por proporção): Auto, como o template.
            if (force || r.aspectRatio.keyword != StyleKeyword.Auto)
                r.aspectRatio = StyleKeyword.Auto;
            // Raio de borda externo recorta o fundo do retículo —
            // e o fundo É a mira: border-radius grande (ex.: 50%)
            // corta os cantos do sprite mesmo com caixa quadrada
            // centrada, slice zerado e imagem certa do reviver.
            // Template não usa raio (WeaponHUD.uss sem
            // border-*-radius no #player-reticle): 0 inline
            // concreto nos quatro cantos, como o resto. Raiz/
            // contêiner não precisam: sem fundo próprio e com
            // overflow visível, raio neles não recorta o retículo.
            if (force || r.borderTopLeftRadius.keyword
                    != StyleKeyword.Undefined
                || r.borderTopLeftRadius.value.value != 0f)
                r.borderTopLeftRadius = 0f;
            if (force || r.borderTopRightRadius.keyword
                    != StyleKeyword.Undefined
                || r.borderTopRightRadius.value.value != 0f)
                r.borderTopRightRadius = 0f;
            if (force || r.borderBottomLeftRadius.keyword
                    != StyleKeyword.Undefined
                || r.borderBottomLeftRadius.value.value != 0f)
                r.borderBottomLeftRadius = 0f;
            if (force || r.borderBottomRightRadius.keyword
                    != StyleKeyword.Undefined
                || r.borderBottomRightRadius.value.value != 0f)
                r.borderBottomRightRadius = 0f;
            EnforceVisibleOpaqueUntransformed(m_Reticle);
            m_FixedCenterApplied = true;
        }

        private static void EnforceVisibleOpaqueUntransformed(
            VisualElement element)
        {
            if (element.pickingMode != PickingMode.Ignore)
                element.pickingMode = PickingMode.Ignore;
            // visible é propriedade do elemento, não estilo: false
            // nele (raiz/contêiner/retículo) não renderiza a árvore
            // mesmo com display Flex + visibility Visible inline —
            // escrita externa apagava a mira em hip e ADS sem nenhum
            // estilo divergir para a imposição abaixo corrigir.
            if (!element.visible)
                element.visible = true;
            // Disabled externo (SetEnabled(false) em raiz/
            // contêiner/retículo) cai no pseudo-classe :disabled do
            // tema, que pode esmaecer/apagar a árvore com display,
            // opacity e visibility todos "certos" — a mira não é
            // um controle desabilitável.
            if (!element.enabledSelf)
                element.SetEnabled(true);
            IStyle style = element.style;
            // Overflow hidden externo (com raio/clip-box do USS)
            // recorta a pintura da árvore; template é visible nos
            // três e filho duplicado já some pelo isolamento.
            if (style.overflow.keyword != StyleKeyword.Undefined
                || style.overflow.value != Overflow.Visible)
                style.overflow = Overflow.Visible;
            // Material externo (-unity-material do USS/classe ou
            // escrita inline) troca o shader da pintura: tint,
            // discard ou deslocamento apagando/deformando a mira
            // sem nenhum estilo acima divergir. Template não usa
            // material: vazio inline concreto nos três elementos.
            if (style.unityMaterial.keyword
                    != StyleKeyword.Undefined
                || style.unityMaterial.value != null)
                style.unityMaterial = new StyleMaterialDefinition();
            // Exigir inline concreto (Undefined) em tudo: conferir
            // só valor + resolvido-quando-Null deixava keyword
            // Initial/None/Auto escrito por fora devolver a
            // palavra ao USS (opacity 0, translate deslocado)
            // para sempre, porque o valor inline lido era o
            // default inofensivo. Com Undefined exigido, qualquer
            // keyword é reescrito no mesmo frame e o caminho
            // estável (inline certo) não escreve nada.
            // Opacidade/visibilidade: display Flex com opacity 0 ou
            // visibility hidden é mira invisível em hip e ADS.
            if (style.opacity.keyword != StyleKeyword.Undefined
                || style.opacity.value != 1f)
                style.opacity = 1f;
            if (style.visibility.keyword != StyleKeyword.Undefined
                || style.visibility.value != Visibility.Visible)
                style.visibility = Visibility.Visible;
            // Transform é o caminho clássico de "mover" elemento de
            // UI Toolkit sem tocar em left/top (arrastar da
            // personalização usa translate): zerar os três.
            if (style.translate.keyword != StyleKeyword.Undefined
                || IsTranslated(style.translate.value))
                style.translate = new Translate(0f, 0f, 0f);
            if (style.rotate.keyword != StyleKeyword.Undefined
                || style.rotate.value.angle.value != 0f)
                style.rotate = new Rotate(Angle.Degrees(0f));
            if (style.scale.keyword != StyleKeyword.Undefined
                || style.scale.value.value != Vector3.one)
                style.scale = new Scale(Vector3.one);
            // Transição (USS/classe) animaria a correção acima:
            // translate/opacity externos voltariam ao centro/opaco
            // ao longo da duração, com a mira deslocada/apagada
            // visível nesse meio-tempo e o inline já "certo" (sem
            // reescrita que interrompa). Duração inline 0 torna
            // toda correção instantânea; caminho estável só lê a
            // lista, alocação só na escrita divergente.
            StyleList<TimeValue> durations = style.transitionDuration;
            bool instant = durations.keyword == StyleKeyword.Undefined
                && durations.value != null
                && durations.value.Count == 1
                && durations.value[0].value == 0f;
            if (!instant)
            {
                style.transitionDuration = new StyleList<TimeValue>(
                    new List<TimeValue> { new TimeValue(0f) });
            }
            // Delay idem: duração 0 com transition-delay do USS/
            // classe ainda adia a correção (display/translate/
            // opacity certos no inline, desenho antigo na tela até
            // o delay vencer). Delay inline 0 fecha a janela.
            StyleList<TimeValue> delays = style.transitionDelay;
            bool noDelay = delays.keyword == StyleKeyword.Undefined
                && delays.value != null
                && delays.value.Count == 1
                && delays.value[0].value == 0f;
            if (!noDelay)
            {
                style.transitionDelay = new StyleList<TimeValue>(
                    new List<TimeValue> { new TimeValue(0f) });
            }
            // Filter (USS/classe/escrita externa) apaga/borra a
            // árvore sem tocar em opacity/visibility/display —
            // mira invisível ou deformada em hip e ADS com todos
            // os estilos acima "certos". Lista vazia inline, como
            // duração/delay: caminho estável só lê a lista.
            StyleList<FilterFunction> filters = style.filter;
            bool noFilter = filters.keyword == StyleKeyword.Undefined
                && filters.value != null
                && filters.value.Count == 0;
            if (!noFilter)
            {
                style.filter = new StyleList<FilterFunction>(
                    new List<FilterFunction>());
            }
        }

        // Fundo da raiz/contêiner: o isolamento oculta os FILHOS,
        // mas quem pinta a própria caixa tela-inteira é o elemento
        // — background-color externo escurece a tela toda e
        // background-image desenha uma segunda mira atrás da do
        // template, mesmo com filhos ocultos e retículo perfeito.
        // Template não pinta fundo nenhum nos dois (WeaponHUD.uss:
        // #hud-root/#reticle-container sem background-*): cor
        // transparente e imagem vazia inline concreto (keyword
        // Undefined, senão o USS volta a mandar), escrita só em
        // divergência. O retículo NÃO passa aqui: o fundo dele é
        // a própria mira (imagem do reviver, cor já limpa acima).
        private static void EnforceNoBackground(VisualElement element)
        {
            IStyle style = element.style;
            if (style.backgroundColor.keyword
                    != StyleKeyword.Undefined
                || style.backgroundColor.value != Color.clear)
                style.backgroundColor = new StyleColor(Color.clear);
            if (style.backgroundImage.keyword
                    != StyleKeyword.Undefined
                || !style.backgroundImage.value.IsEmpty())
                style.backgroundImage =
                    new StyleBackground(new Background());
        }

        private static bool IsTranslated(Translate translate) =>
            translate.x.value != 0f || translate.y.value != 0f
            || translate.z != 0f;

        // Filhos diretos exceto o keeper: ocultos e sem picking,
        // escrita só em mudança, zero alocação.
        private static void HideChildrenExcept(
            VisualElement parent, VisualElement keeper)
        {
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                VisualElement child = parent[i];
                if (child == keeper) continue;
                HideElement(child);
                if (child.pickingMode != PickingMode.Ignore)
                    child.pickingMode = PickingMode.Ignore;
            }
        }

        // Segundo driver/documento fora da árvore conhecida:
        // WeaponHUD que não é o do jogador local fica desligado
        // (religado, ele dirige o retículo dele só-ADS por cima
        // do único) e qualquer elemento de mira em outro
        // UIDocument fica oculto. O documento/raiz conhecidos
        // não entram: quem os dirige é o caminho principal.
        private void HideForeignReticles()
        {
            WeaponHUD[] huds = FindObjectsByType<WeaponHUD>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < huds.Length; i++)
            {
                if (huds[i] != null && huds[i] != m_WeaponHud
                    && huds[i].enabled)
                    huds[i].enabled = false;
            }
            UIDocument[] documents = FindObjectsByType<UIDocument>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < documents.Length; i++)
            {
                UIDocument document = documents[i];
                if (document == null || document == m_Document)
                    continue;
                VisualElement foreignRoot = document.rootVisualElement;
                if (foreignRoot != null && foreignRoot != m_Root)
                    HideDuplicateReticles(foreignRoot, null);
            }
        }

        // Travessia manual (sem Query/ToList). Nome julgado pelo
        // mesmo critério do legado UGUI, não só
        // "player-reticle" exato: duplicado renomeado/disfarçado
        // ("PlayerReticle"/"player-ret1cle"/"MiraCentral") em
        // outro ramo desenharia a segunda mira igual.
        // "CrosshairIcon"/"Miranda"/"insight" passam pelo mesmo
        // critério. Ancestral do keeper nunca é ocultado (o
        // contêiner "reticle-container" é legado pelo nome, mas
        // contém a mira única).
        private static void HideDuplicateReticles(
            VisualElement node, VisualElement keeper)
        {
            int count = node.childCount;
            for (int i = 0; i < count; i++)
            {
                VisualElement child = node[i];
                if (child != keeper
                    && (keeper == null
                        || !IsAncestorOf(child, keeper))
                    && CrosshairModule.IsLegacyCentralReticle(
                        child.name))
                    HideElement(child);
                HideDuplicateReticles(child, keeper);
            }
        }

        private static bool IsAncestorOf(
            VisualElement ancestor, VisualElement element)
        {
            for (VisualElement parent = element.parent;
                 parent != null; parent = parent.parent)
            {
                if (parent == ancestor) return true;
            }
            return false;
        }

        /// <summary>
        /// Visível só armado, no slot da arma, vivo, fora de qualquer
        /// menu e com imagem de retículo — igual em hip e ADS (sem ler
        /// HudAimState.Aiming). Ordem = custo: gates estáticos antes
        /// de tocar na arma atual.
        /// </summary>
        private bool ShouldShowReticle()
        {
            // Só o caminho que valida a arma repovoa; imagem de
            // frame anterior nunca é reaplicada (e ela só é pintada
            // se o predicado inteiro, rechecagem inclusa, der true).
            m_ReticleImage = null;
            m_ReticleSize = 0f;
            // Menu/pause/sessão do template.
            if (!GameManager.IsGameplayInputAllowed) return false;
            // Menus do HUD mobile (abrem em Playing, então o gate
            // acima não os cobre).
            if (HudCustomizeScreen.IsOpen) return false;
            if (IsBackpackOpen()) return false;
            // Desarmado/punho e item rápido selecionado: sem tiro para
            // indicar no centro. Pin da rodada E estado vivo (mesmo
            // critério do AimButton.CanAimNow): dentro de uma rodada
            // de notificação do card, IsArmed é a foto pinada — punho
            // selecionado por um handler anterior ainda lia armado
            // aqui e a mira ficava desenhada de punho até a rodada
            // final; LatestSnapshot é o vivo. Exigir os dois também
            // não afrouxa a outra janela (rodada do punho com rearme
            // reentrante segue oculta até a rodada final confirmar).
            if (!WeaponCardState.IsArmed
                || !WeaponCardState.LatestSnapshot.IsArmed)
                return false;
            if (HudInputBridge.SelectedSlot != 3) return false;
            // Morto/eliminado/sem jogador local.
            if (ActionButtonsStateGuard.LocalPlayerDeadOrAbsent)
                return false;

            var weapon = m_Controller != null
                ? m_Controller.CurrentWeapon
                : null;
            var data = weapon?.GetWeaponData();
            if (data == null || data.reticleImage == null)
                return false;
            m_ReticleImage = data.reticleImage;
            m_ReticleSize = ComputeReticleSize(weapon, data);

            // Rechecagem final, depois das leituras que podem disparar
            // handler síncrono (reparo do WeaponCardState.IsArmed,
            // Resolve do gate de morte): um handler que abra menu/
            // mochila/personalização, desarme ou troque o slot no meio
            // do predicado não pode deixar a mira visível atrás do
            // menu nem de punho neste frame. Ordem final sem leitura
            // que dispare evento depois dos gates de menu: armado/
            // slot/morto primeiro, menu por último (bools simples).
            // Idem pin+vivo: handler do reparo/notificação pode ter
            // selecionado o punho no meio do predicado.
            if (!WeaponCardState.IsArmed
                || !WeaponCardState.LatestSnapshot.IsArmed)
                return false;
            if (HudInputBridge.SelectedSlot != 3) return false;
            if (ActionButtonsStateGuard.LocalPlayerDeadOrAbsent)
                return false;
            if (!GameManager.IsGameplayInputAllowed) return false;
            if (HudCustomizeScreen.IsOpen) return false;
            if (IsBackpackOpen()) return false;
            return true;
        }

        // Mesma fórmula/saneamento do TemplateReticleReviver
        // (template × ReticleScale, fator de tela larga, quantize
        // 0,5 px): guarda e reviver escrevem o MESMO tamanho, então
        // a última palavra não briga com o driver — só desfaz
        // redimensionamento externo/customização. Aspect de
        // referência lido do painel neste frame (o reviver usa o
        // cache do poll; divergência transitória converge no poll).
        private float ComputeReticleSize(IWeapon weapon, WeaponData data)
        {
            float spread = weapon is ModularWeapon modular
                ? modular.GetCurrentSpreadAngle()
                : 0f;
            if (!(spread > 0f) || float.IsInfinity(spread))
                spread = 0f;
            float baseSize = data.reticleBaseSize;
            if (!(baseSize > 0f) || float.IsInfinity(baseSize))
                baseSize = 80f;
            float spreadMultiplier = data.reticleSpreadMultiplier;
            if (!(spreadMultiplier > 0f)
                || float.IsInfinity(spreadMultiplier))
                spreadMultiplier = 0f;
            float size = (baseSize + spread * spreadMultiplier)
                * TemplateReticleReviver.ReticleScale;
            var settings = m_Document != null
                ? m_Document.panelSettings
                : null;
            float referenceAspect = settings != null
                && settings.referenceResolution.x > 0f
                && settings.referenceResolution.y > 0f
                ? settings.referenceResolution.x
                    / settings.referenceResolution.y
                : 1.5f;
            if (!(referenceAspect > 0f)
                || float.IsInfinity(referenceAspect))
                referenceAspect = 1.5f;
            float aspect = Screen.height > 0
                ? (float)Screen.width / Screen.height
                : 0f;
            if (aspect > 0f)
                size *= Mathf.Min(1f, referenceAspect / aspect);
            size = Mathf.Round(size * 2f) * 0.5f;
            if (!(size > 0f) || float.IsInfinity(size))
                size = m_LastReticleSize > 0f
                    ? m_LastReticleSize
                    : 80f * TemplateReticleReviver.ReticleScale;
            m_LastReticleSize = size;
            return size;
        }

        private bool IsBackpackOpen()
        {
            // Re-procura com throttle mesmo com cache válido (1 s):
            // controlador substituído sem virar fake-null (rebuild
            // do HUD mantendo o antigo vivo) deixaria o gate lendo
            // o IsOpen errado — mochila nova aberta com mira atrás,
            // ou cache preso aberto escondendo a mira em hip/ADS.
            // Busca vazia é resultado válido (nenhum controlador =
            // nenhuma mochila aberta) e substitui o cache: manter o
            // antigo destruído/aberto esconderia a mira à toa.
            // Cache com controlador destruído (fake-null) é troca de
            // HUD já consumada: re-procurar já, sem esperar o throttle
            // — o substituto pode nascer aberto e a mira ficaria atrás
            // da mochila até o próximo tique.
            bool cacheStale = m_Backpacks == null;
            if (!cacheStale)
            {
                for (int i = 0; i < m_Backpacks.Length; i++)
                {
                    if (m_Backpacks[i] == null)
                    {
                        cacheStale = true;
                        break;
                    }
                }
            }
            if (cacheStale
                || Time.unscaledTime >= m_NextBackpackSearchAt)
            {
                m_Backpacks =
                    FindObjectsByType<BackpackController>(
                        FindObjectsInactive.Include,
                        FindObjectsSortMode.None);
                m_NextBackpackSearchAt = Time.unscaledTime
                    + (m_Backpacks.Length == 0 ? 0.5f : 1f);
            }
            if (m_Backpacks == null) return false;
            for (int i = 0; i < m_Backpacks.Length; i++)
            {
                BackpackController backpack = m_Backpacks[i];
                // Aberto mas inativo/desligado é resíduo (disable do
                // controlador fecha e esconde o painel): não esconde
                // a mira em hip/ADS. Aberto+ativo, qualquer um deles,
                // esconde — duplicado fechado não mascara o aberto.
                if (backpack != null && backpack.IsOpen
                    && backpack.isActiveAndEnabled)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// "player-reticle" do WeaponHUD do jogador local, cacheado e
        /// revalidado por identidade da raiz e parentesco (documento
        /// religado/UXML reconstruído/respawn re-consultam). Sem
        /// jogador/documento/elemento: null, e nada é escrito.
        /// </summary>
        private VisualElement ResolveReticle()
        {
            // Snapshot atômico (um único Resolve): ler Object e
            // Generation em sequência pode parear o objeto de um
            // spawn com o token de outro se a troca cair entre as
            // leituras — o guarda seguiria no documento/arma do
            // spawn errado (mira viva no menu/morto, ou morta em
            // hip/ADS) até a próxima transição.
            bool hasPlayer = HudLocalPlayer.TryGetSnapshot(
                out GameObject player, out int generation);
            if (player != m_PlayerObject
                || generation != m_PlayerGeneration)
            {
                // Jogador sumiu/trocou (despawn sem destroy mantém o
                // documento vivo): esconder o retículo antigo ANTES de
                // esquecer — senão ele fica desenhado na tela de
                // menu/respawn, que é exatamente o "some no menu/morto".
                if (m_Reticle != null)
                    HideElement(m_Reticle);
                m_PlayerObject = player;
                m_PlayerGeneration = generation;
                m_Document = null;
                m_WeaponHud = null;
                m_Controller = null;
                m_Root = null;
                m_Container = null;
                m_Reticle = null;
                m_NextRevalidateAt = 0f;
                m_NextDuplicateScanAt = 0f;
                m_NextTreeQueryAt = 0f;
                m_FixedCenterApplied = false;
            }
            // Fail-closed: sem jogador no snapshot, nada é dirigido
            // e o último retículo conhecido é RE-ocultado todo frame
            // (não só na troca acima): template/escrita externa
            // religando o elemento no menu/respawn não ressuscita a
            // mira enquanto não houver jogador local.
            if (!hasPlayer || player == null)
            {
                HideCachedReticle();
                return null;
            }

            // Documento/controlador trocados no mesmo jogador sem o
            // antigo virar fake-null (desligado e substituído): o
            // cache apontaria para a arma/documento errados. Revalidar
            // com throttle; componente destruído (fake-null) re-resolve
            // na hora pelos null-checks abaixo.
            if (Time.unscaledTime >= m_NextRevalidateAt)
            {
                m_NextRevalidateAt = Time.unscaledTime + 0.5f;
                WeaponHUD hud =
                    player.GetComponentInChildren<WeaponHUD>(true);
                m_WeaponHud = hud;
                UIDocument document = hud != null
                    ? hud.GetComponent<UIDocument>()
                    : null;
                if (document != m_Document)
                {
                    if (m_Reticle != null)
                        HideElement(m_Reticle);
                    m_Document = document;
                    m_Root = null;
                    m_Container = null;
                    m_Reticle = null;
                    m_NextTreeQueryAt = 0f;
                    m_FixedCenterApplied = false;
                }
                // Atribuição incondicional: controlador removido/
                // substituído não pode deixar o cache apontando para
                // a arma antiga (retículo de arma que não é mais a
                // atual, inclusive desarmado). Null aqui é
                // fail-closed (sem mira) até a próxima revalidação
                // achar o controlador novo.
                m_Controller = player
                    .GetComponentInChildren<WeaponController>(true);
            }

            if (m_Document == null)
            {
                WeaponHUD hud =
                    player.GetComponentInChildren<WeaponHUD>(true);
                if (hud != null)
                {
                    m_WeaponHud = hud;
                    m_Document = hud.GetComponent<UIDocument>();
                }
            }
            // Documento achado sem o componente (cache de revalidação
            // anterior): o WeaponHUD mora no mesmo objeto dele.
            if (m_WeaponHud == null && m_Document != null)
                m_WeaponHud = m_Document.GetComponent<WeaponHUD>();
            if (m_Controller == null)
                m_Controller =
                    player.GetComponentInChildren<WeaponController>(true);
            if (m_Document == null) return null;

            VisualElement root = m_Document.rootVisualElement;
            if (root == null) return null;

            bool treeValid = root == m_Root
                && m_Container != null && m_Container.parent == root
                && m_Reticle != null && m_Reticle.parent == m_Container;
            // Raiz trocada re-consulta já; estrutura persistentemente
            // inválida (UXML sem contêiner/retículo na forma do
            // template) só re-consulta com throttle — o LateUpdate
            // mantém fail-closed (oculto) nesse meio-tempo, sem Q na
            // árvore inteira todo frame.
            if (!treeValid
                && (root != m_Root
                    || Time.unscaledTime >= m_NextTreeQueryAt))
            {
                m_NextTreeQueryAt = Time.unscaledTime + 0.25f;
                m_Root = root;
                m_FixedCenterApplied = false;
                m_Container = root.Q<VisualElement>("reticle-container");
                m_Reticle = m_Container != null
                    ? m_Container.Q<VisualElement>("player-reticle")
                    : root.Q<VisualElement>("player-reticle");
            }
            return m_Reticle;
        }
    }
}
